// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>小型同卷原子结果记录；不声称跨正式事务与 journal 的崩溃原子性。</summary>
    internal static class EmberProjectOperationJournal
    {
        [Serializable] private sealed class Header { public int schemaVersion; }
        #region 内部方法
        private static string PathFor(string root, string id, bool preview)
        {
            if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("ID 必须为 N 格式 GUID。");
            string parent = Path.Combine(root, ".utmp/ember-project-operations", preview ? "previews" : "operations");
            EmberTemplateTransaction.ValidatePathLinks(parent);
            string path = Path.Combine(parent, id + ".json");
            EmberTemplateTransaction.ValidatePathLinks(path);
            return path;
        }
        private static EmberOperationResult ReadValue(string path, string root, string id, bool preview)
        {
            string json = File.ReadAllText(path);
            if (JsonUtility.FromJson<Header>(json)?.schemaVersion != 1)
                throw new InvalidDataException("未知或缺失的 operation journal schema，保留原件。");
            var value = JsonUtility.FromJson<EmberOperationResult>(json);
            if (value == null || value.schemaVersion != 1 || value.projectRoot != root
                || (preview ? value.previewToken : value.operationId) != id)
                throw new InvalidDataException("未知或不匹配的 operation journal，保留原件。");
            return value;
        }
        private static string History(string path, string id) => Path.Combine(Path.GetDirectoryName(path), "History~", id);
        private static string[] Revisions(string directory)
        {
            EmberTemplateTransaction.ValidatePathLinks(directory);
            if (!Directory.Exists(directory)) return Array.Empty<string>();
            EmberTemplateTransaction.ValidateDirectorySafety(directory);
            var files = Directory.GetFiles(directory, "*.json").OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (files.Any(p => !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p), @"^\d{10}\.json$")))
                throw new InvalidDataException("未知journal修订文件，保留现场。");
            return files;
        }
        #endregion

        #region 外部方法
        internal static string Digest(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant();
        }
        internal static EmberOperationResult Read(string root, string id, bool preview = false)
        {
            string path = PathFor(root, id, preview);
            if (!File.Exists(path)) return null;
            var value = ReadValue(path, root, id, preview);
            foreach (string revision in Revisions(History(path, id))) value = ReadValue(revision, root, id, preview);
            return value;
        }
        internal static void Write(string root, EmberOperationResult value, bool preview = false)
        {
            string id = preview ? value.previewToken : value.operationId;
            string path = PathFor(root, id, preview);
            // 不覆盖未知 schema / 归属；已有记录先完整验证。
            Read(root, preview ? value.previewToken : value.operationId, preview);
            if (File.Exists(path))
            {
                // 写前选择不可变修订；不对被读者/OS持有的旧结果做delete/replace，也不重放正式事务。
                string history = History(path, id); var revisions = Revisions(history);
                long next = revisions.Length == 0 ? 1 : long.Parse(Path.GetFileNameWithoutExtension(revisions.Last())) + 1;
                if (next > 9999999999) throw new IOException("journal修订数量越界。");
                path = Path.Combine(history, next.ToString("D10") + ".json");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(value, true));
                output.Write(bytes, 0, bytes.Length); output.Flush(true);
            }
            File.Move(temporary, path);
        }
        internal static void Phase(EmberOperationResult value, string phase)
        {
            value.status = phase;
            value.events = value.events.Concat(new[] { new EmberOperationEvent { phase = phase, atUTC = DateTime.UtcNow.ToString("o") } }).ToArray();
            Write(value.projectRoot, value);
        }
        internal static EmberOperationError Error(Exception error)
        {
            return new EmberOperationError
            {
                type = error.GetType().FullName, message = error.Message, stack = error.StackTrace, hresult = error.HResult,
                data = error.Data.Keys.Cast<object>().Select(k => k + "=" + error.Data[k]).ToArray(),
                index = 0, parentIndex = -1, referenceIndex = -1
            };
        }
        internal static EmberOperationError[] Errors(Exception error)
        {
            var result = new List<EmberOperationError>();
            var seen = new Dictionary<Exception, int>();
            var queue = new Queue<(Exception error, int parent)>(); queue.Enqueue((error, -1));
            while (queue.Count > 0)
            {
                var item = queue.Dequeue(); var node = Error(item.error);
                node.index = result.Count; node.parentIndex = item.parent; result.Add(node);
                if (seen.TryGetValue(item.error, out int reference)) { node.referenceIndex = reference; continue; }
                seen.Add(item.error, node.index);
                var children = item.error is AggregateException aggregate ? aggregate.InnerExceptions
                    : item.error.InnerException == null ? Enumerable.Empty<Exception>() : new[] { item.error.InnerException };
                foreach (var child in children) queue.Enqueue((child, node.index));
            }
            return result.ToArray();
        }
        internal static void CaptureError(EmberOperationResult result, Exception error)
        { result.errors = Errors(error); result.error = result.errors[0]; }
        #endregion
    }
}
