// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.UPMManager.Editor
{
    /// <summary>通用技能下载/安装的薄门面；沿用原单技能事务，不覆盖维护源或其他 owner。</summary>
    public static class EmberAISkillOperationService
    {
        #region 内部参数
        private const string REPOSITORY = "https://github.com/wsydet/ember-unity-framework.git";
        private sealed class Check
        {
            internal string Revision;
            internal EmberAISkillDownload Download;
            internal string FixtureRoot, FixtureCommit;
            internal string SkillsRoot => Download?.SkillsRoot ?? FixtureRoot;
            internal string Commit => Download?.Commit ?? FixtureCommit;
        }
        [Serializable] private sealed class Result
        {
            public string ticket, status, commit, revision, message, backup;
            public Row[] skills;
        }
        [Serializable] private sealed class Row
        {
            public string id, status, blocker, fingerprint;
            public bool needsBackup;
            public string[] differences;
        }
        private static readonly Dictionary<string, Check> _checks = new Dictionary<string, Check>();
        #endregion

        #region 生命周期
        static EmberAISkillOperationService()
        {
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                foreach (var check in _checks.Values) check.Download?.Dispose();
                _checks.Clear();
            };
        }
        #endregion

        #region 内部方法
        internal static string TestRoot;
        private static string Root => TestRoot ?? Directory.GetParent(Application.dataPath).FullName;
        private static Check Find(string ticket)
        {
            if (!Guid.TryParseExact(ticket, "N", out _) || !_checks.TryGetValue(ticket, out var check))
                throw new InvalidOperationException("技能下载会话已过期（可能发生域重载），请重新检查；不会自动重放安装。");
            return check;
        }
        private static List<EmberAISkillInstaller.Package> Packages(Check check)
        {
            if (check.Download != null && !check.Download.IsCompleted) throw new InvalidOperationException("技能下载尚未完成。");
            if (check.Download?.Error != null) throw new IOException(check.Download.Error);
            return EmberAISkillInstaller.ReadCatalog(check.SkillsRoot);
        }
        private static Row Inspect(EmberAISkillInstaller.Package package, string version)
        {
            var preview = EmberAISkillInstaller.Inspect(Root, package);
            string reason = EmberAISkillInstaller.IsSourceProject(Root) ? "框架维护源不能由通用安装器覆盖。"
                : preview.InstalledTemplateId != null ? "模板 owner 不能由通用安装器覆盖。"
                : preview.Status == EmberAISkillInstaller.Status.Unmanaged ? "手工同名技能无安装 owner，需先明确迁移。"
                : EmberAISkillInstaller.Incompatibility(package.Definition, version, EmberAISkillCapabilities.Supports);
            return new Row
            {
                id = package.Definition.id, status = preview.Status.ToString(), blocker = reason,
                needsBackup = preview.NeedsOverwrite,
                differences = EmberAISkillInstaller.DescribeFileDifferences(preview).ToArray(),
                fingerprint = JsonUtility.ToJson(package.Definition) + "\n" + JsonUtility.ToJson(new Files { files = package.Files })
                    + "\n" + preview.StateHash + "\n" + JsonUtility.ToJson(new Files { files = preview.LocalFiles })
            };
        }
        [Serializable] private sealed class Files { public EmberAISkillInstaller.Fingerprint[] files; }
        #endregion

        #region 外部方法
        public static string BeginCheck(string revision)
        {
            string ticket = Guid.NewGuid().ToString("N");
            _checks.Add(ticket, new Check { Revision = revision, Download = new EmberAISkillDownload(
                REPOSITORY, revision, Path.Combine(Root, "Library/EmberAISkills")) });
            return ticket;
        }
        public static string GetCheck(string ticket, string frameworkVersion)
        {
            var check = Find(ticket); check.Download.Poll();
            return JsonUtility.ToJson(new Result
            {
                ticket = ticket, revision = check.Revision, commit = check.Download.Commit,
                status = !check.Download.IsCompleted ? "downloading" : check.Download.Error != null ? "failed" : "completed",
                message = check.Download.Error,
                skills = check.Download.IsCompleted && check.Download.Error == null
                    ? Packages(check).Select(p => Inspect(p, frameworkVersion)).ToArray() : Array.Empty<Row>()
            });
        }
        public static string PreviewInstall(string ticket, string id, string frameworkVersion)
        {
            var check = Find(ticket);
            var package = Packages(check).Single(p => p.Definition.id == id);
            return JsonUtility.ToJson(new Result { ticket = ticket, commit = check.Commit,
                revision = check.Revision, status = "preview", skills = new[] { Inspect(package, frameworkVersion) } });
        }
        public static string GetInstallBlockReason(string ticket, string id, string frameworkVersion)
            => Inspect(Packages(Find(ticket)).Single(p => p.Definition.id == id), frameworkVersion).blocker;
        public static bool NeedsBackup(string ticket, string id, string frameworkVersion)
            => Inspect(Packages(Find(ticket)).Single(p => p.Definition.id == id), frameworkVersion).needsBackup;
        public static string Install(string ticket, string id, string expectedPreview, string frameworkVersion, bool allowBackup)
        {
            EmberProjectOperationGate.EnsureAvailable();
            string current = PreviewInstall(ticket, id, frameworkVersion);
            if (current != expectedPreview) throw new IOException("通用技能预览已过期。");
            var check = Find(ticket); var package = Packages(check).Single(p => p.Definition.id == id);
            var row = Inspect(package, frameworkVersion);
            if (row.blocker != null) throw new InvalidOperationException(row.blocker);
            string backup = EmberAISkillInstaller.Install(Root, EmberAISkillInstaller.Inspect(Root, package),
                REPOSITORY, check.Revision, check.Commit, allowBackup);
            return JsonUtility.ToJson(new Result { ticket = ticket, commit = check.Commit, status = "completed", backup = backup });
        }
        public static void ReleaseCheck(string ticket)
        {
            var check = Find(ticket); _checks.Remove(ticket); check.Download?.Dispose();
        }
        internal static string RegisterFixture(string sourceRoot, string commit)
        {
            if (TestRoot == null) throw new InvalidOperationException("测试宿主未设置。");
            string ticket = Guid.NewGuid().ToString("N");
            _checks.Add(ticket, new Check { Revision = "test-only", FixtureRoot = sourceRoot, FixtureCommit = commit });
            return ticket;
        }
        #endregion
    }
}
