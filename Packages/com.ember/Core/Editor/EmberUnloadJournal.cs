// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;

namespace Ember.Core.Editor
{
    /// <summary>备份有意保留，只有可核对的终态可以从未决恢复清单移出。</summary>
    internal sealed class EmberUnloadJournal : IDisposable
    {
        internal const string ROOT = ".utmp/ember-project-operations/Recovery~";
        private readonly FileStream _stream;
        private int _sequence;

        [Serializable] private sealed class Step
        {
            public int index;
            public string utc, phase, path, before, after;
        }

        internal EmberUnloadJournal(string stage)
        {
            string path = Path.Combine(stage, "steps.jsonl");
            EmberTemplateTransaction.ValidatePathLinks(path);
            _stream = F.CreateNewLease(path);
        }

        internal void Record(string phase, string path, string before = null, string after = null)
        {
            var step = new Step { index = ++_sequence, utc = DateTime.UtcNow.ToString("o"),
                phase = phase, path = path, before = before, after = after };
            byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(step) + "\n");
            _stream.Write(bytes, 0, bytes.Length);
            _stream.Flush(true);
        }

        public void Dispose() => _stream.Dispose();

        internal static bool Pending(EmberOperationResult result) => result.action == "unload" &&
            result.filesCommitted && result.status != "completed";

        // 查询只观察失败之后的另一轮成功编译。未放行时保留原错误、占用与全部恢复凭据。
        internal static bool CanRecheck(EmberOperationResult result, string domain, DateTime start,
            DateTime finish, DateTime reload, bool compileError)
        {
            if (!Pending(result) || result.status != "committed_postprocess_failed" ||
                result.cleanupStatus != "backup_retained" || result.events == null ||
                string.IsNullOrEmpty(result.domainId) || result.domainId == domain || compileError ||
                start == default || finish < start || reload < finish) return false;
            var failed = result.events.LastOrDefault();
            var committed = result.events.LastOrDefault(e => e.phase == "committed");
            return failed?.phase == "committed_postprocess_failed" &&
                DateTime.TryParse(committed?.atUTC, out var commitTime) &&
                DateTime.TryParse(failed.atUTC, out var failureTime) &&
                commitTime <= failureTime && start.ToUniversalTime() > failureTime.ToUniversalTime();
        }

        internal static void VerifyCommitted(EmberOperationResult result, HashSet<string> imported)
        {
            string id = result.operationId;
            if (!Guid.TryParseExact(id, "N", out _) || result.differences == null ||
                !result.differences.Any(d => d.path == EmberProjectSetup.EditingRecordPath && d.kind == "remove_file") ||
                !result.differences.Any(d => d.path == EmberProjectSetup.EditingRecordPath + ".meta" && d.kind == "remove_file"))
                throw new InvalidDataException("缺少原卸载计划或编辑身份记录对。");
            string stage = Path.GetFullPath(Path.Combine(result.projectRoot, ROOT, id));
            EmberTemplateTransaction.ValidateDirectorySafety(stage);
            if (result.backupPaths?.Length != 2 || result.backupPaths[0] != stage)
                throw new InvalidDataException("卸载备份归属不匹配 " + stage);
            var before = JsonUtility.FromJson<EmberOperationResult>(F.ReadAllText(Path.Combine(stage, "before.json")));
            if (before?.operationId != id || before.action != "unload" || before.projectRoot != result.projectRoot ||
                string.IsNullOrEmpty(result.inputFingerprint) || before.inputFingerprint != result.inputFingerprint ||
                before.requestFingerprint != result.requestFingerprint || before.differences.Length != result.differences.Length ||
                before.differences.Where((d, index) => JsonUtility.ToJson(d) != JsonUtility.ToJson(result.differences[index])).Any())
                throw new InvalidDataException("卸载计划与提交前凭据不一致。");
            var steps = F.ReadLines(Path.Combine(stage, "steps.jsonl")).Select(line => JsonUtility.FromJson<Step>(line)).ToArray();
            if (steps.Length == 0 || steps.Where((s, index) => s == null || s.index != index + 1).Any() ||
                steps[0].phase != "preparing" || steps[0].path != id ||
                steps.Last().phase != "committed" || steps.Last().path != id)
                throw new InvalidDataException("卸载提交日志不完整 " + stage);
            var outcomes = steps.Where(s => s.phase == "moved" || s.phase == "directory_removed" ||
                s.phase == "registration_written" || s.phase == "replaced")
                .GroupBy(s => s.path).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
            foreach (var change in result.differences)
            {
                string path = change.path;
                if (Path.IsPathRooted(path) || path.Contains("\\") || path.Split('/').Any(p => p == "" || p == "." || p == "..") ||
                    !outcomes.TryGetValue(path, out var step)) throw new InvalidDataException("缺少卸载后像 " + path);
                string full = EmberTemplateRawTree.At(result.projectRoot, path);
                EmberTemplateTransaction.ValidatePathLinks(full);
                if (change.kind == "restore_registration" || change.kind == "update_skills" || change.kind == "restore_shared")
                {
                    if (step.phase != (change.kind == "restore_registration" ? "registration_written" : "replaced") ||
                        EmberTemplateRawTree.FileValue(full) != step.after) throw new IOException("卸载后设置变化 " + path);
                    continue;
                }
                if (step.phase != (change.kind == "remove_file" ? "moved" : "directory_removed") ||
                    step.after != "absent" || F.Exists(full) || D.Exists(full) || imported.Contains(path))
                    throw new IOException("卸载目标仍存在或导入尚未完成 " + path);
                if (change.kind == "remove_file" &&
                    EmberTemplateRawTree.FileValue(EmberTemplateRawTree.At(stage, path)) != change.oldHash)
                    throw new IOException("卸载备份变化 " + path);
            }
        }

        internal static IEnumerable<string> Unresolved(string project)
        {
            string root = Path.GetFullPath(Path.Combine(project, ROOT));
            EmberTemplateTransaction.ValidatePathLinks(root);
            if (!D.Exists(root)) yield break;
            foreach (string stage in D.GetFileSystemEntries(root))
            {
                EmberTemplateTransaction.ValidatePathLinks(stage);
                string id = Path.GetFileName(stage);
                if (!Guid.TryParseExact(id, "N", out _) || !D.Exists(stage))
                {
                    yield return stage;
                    continue;
                }
                string steps = Path.Combine(stage, "steps.jsonl");
                EmberTemplateTransaction.ValidatePathLinks(steps);
                string last = F.Exists(steps) ? F.ReadLines(steps).LastOrDefault() : null;
                Step tail = null;
                if (!string.IsNullOrEmpty(last))
                {
                    try { tail = JsonUtility.FromJson<Step>(last); }
                    catch (ArgumentException) { }
                }
                if (tail?.path != id || tail.phase != "committed" && tail.phase != "rolled_back")
                    yield return stage;
            }
        }
    }
}
