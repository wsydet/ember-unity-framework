// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Resource.Editor
{
    [Serializable]
    public sealed class EmberArtMove
    {
        public string guid;
        public string from;
        public string to;
        public string purpose;
        public string consumerEvidence;
        public bool addressChangeReviewed;
        public string fingerprint;
        public string[] subAssets;
    }

    [Serializable]
    public sealed class EmberArtFileChange
    {
        public string path;
        public string beforeHash;
        public string afterBase64;
        public string review;
    }

    [Serializable]
    public sealed class EmberArtMigrationPlan
    {
        public int schemaVersion = 1;
        public string projectRoot;
        public string operationId;
        public string rulesFingerprint;
        public List<EmberArtMove> moves = new List<EmberArtMove>();
        public List<string> manualItems = new List<string>();
        public List<EmberArtFileChange> fileChanges = new List<EmberArtFileChange>();
        public List<EmberArtIssue> issues = new List<EmberArtIssue>();
        public bool CanApply => !issues.Any(i => i.blocking);
    }

    /// <summary>经人工确认消费者后的 GUID 移动事务。未知字符串消费者必须作为人工项保留。</summary>
    public static class EmberArtMigrationService
    {
        #region 内部方法
        private static string Fingerprint(string path) => EmberArtRules.HashText(EmberArtRules.FileHash(path) + EmberArtRules.FileHash(path + ".meta"));
        private static string[] SubAssets(string path) => AssetDatabase.LoadAllAssetsAtPath(path).Select(o =>
        { AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out string guid, out long id); return guid + ":" + id; }).OrderBy(s => s).ToArray();
        private static string DirectoryFor(string id)
        {
            if (!Guid.TryParseExact(id, "N", out _)) throw new ArgumentException("Operation ID must be a GUID in N format.");
            return ".utmp/EmberArt/" + id;
        }
        private static void Move(string from, string to)
        {
            string error = AssetDatabase.MoveAsset(from, to);
            if (!string.IsNullOrEmpty(error)) throw new IOException(error);
        }
        private static void ValidatePath(string path)
        {
            if (!EmberArtRules.IsAssetsPath(path) || Directory.Exists(path)) throw new InvalidOperationException("Only explicit Assets files are supported: " + path);
            if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("SYMLINK_PATH: " + path);
            string current = Path.GetDirectoryName(Path.GetFullPath(path));
            while (current != null && current.Length >= Application.dataPath.Length)
            {
                if (Directory.Exists(current) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("SYMLINK_PATH: " + path);
                current = Path.GetDirectoryName(current);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberArtMigrationPlan Preview(IEnumerable<EmberArtMove> requests, string operationId, IEnumerable<EmberArtFileChange> fileChanges = null)
        {
            DirectoryFor(operationId); // syntax only; no directory creation
            var plan = new EmberArtMigrationPlan { operationId = operationId, projectRoot = Path.GetFullPath("."), rulesFingerprint = EmberArtRules.ReadSnapshot().fingerprint };
            foreach (var request in requests)
            {
                var move = JsonUtility.FromJson<EmberArtMove>(JsonUtility.ToJson(request));
                ValidatePath(move.from); ValidatePath(move.to);
                string current = AssetDatabase.GUIDToAssetPath(move.guid);
                if (current == move.to) continue;
                if (current != move.from || !File.Exists(move.from)) plan.issues.Add(new EmberArtIssue("SOURCE_CHANGED", move.from, move.guid));
                if (File.Exists(move.to) || File.Exists(move.to + ".meta") || !AssetDatabase.IsValidFolder(Path.GetDirectoryName(move.to).Replace('\\', '/')))
                    plan.issues.Add(new EmberArtIssue("OUTPUT_OCCUPIED_OR_PARENT_MISSING", move.to, "Destination must be absent and parent imported."));
                if (EditorUtility.IsDirty(AssetDatabase.LoadMainAssetAtPath(move.from)) || EditorUtility.IsDirty(AssetImporter.GetAtPath(move.from)))
                    plan.issues.Add(new EmberArtIssue("ASSET_DIRTY", move.from, "Preserve author changes."));
                if (string.IsNullOrWhiteSpace(move.purpose) || string.IsNullOrWhiteSpace(move.consumerEvidence))
                    plan.issues.Add(new EmberArtIssue("CONSUMER_REVIEW_REQUIRED", move.from, "Record source, purpose and consumers; serialized GUID references alone do not prove string safety."));
                if (EmberArtRules.ResourcesAddress(move.from) != EmberArtRules.ResourcesAddress(move.to) && !move.addressChangeReviewed)
                    plan.issues.Add(new EmberArtIssue("ADDRESS_REVIEW_REQUIRED", move.from, "Address-changing moves require reviewed caller updates; no implicit fallback."));
                move.fingerprint = Fingerprint(move.from); move.subAssets = SubAssets(move.from);
                plan.moves.Add(move);
            }
            if (plan.moves.GroupBy(m => m.to, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1) || plan.moves.GroupBy(m => m.guid).Any(g => g.Count() > 1))
                plan.issues.Add(new EmberArtIssue("OWNER_CONFLICT", "", "Duplicate source or destination."));
            foreach (var change in fileChanges ?? Array.Empty<EmberArtFileChange>())
            {
                ValidatePath(change.path);
                var bytes = Convert.FromBase64String(change.afterBase64);
                if (EmberArtRules.FileHash(change.path) == EmberArtRules.HashBytes(bytes)) continue;
                if (change.path.EndsWith(".meta", StringComparison.Ordinal) || change.path.EndsWith(".Binding.cs", StringComparison.Ordinal) || change.path.Contains("/Generated/"))
                    plan.issues.Add(new EmberArtIssue("GENERATED_SOURCE_REQUIRES_OWNER", change.path, "Use the owning table/catalog/binding generator, not a generic file replacement."));
                if (!File.Exists(change.path) || EmberArtRules.FileHash(change.path) != change.beforeHash || string.IsNullOrWhiteSpace(change.review))
                    plan.issues.Add(new EmberArtIssue("CALLER_CHANGE_STALE_OR_UNREVIEWED", change.path, "Provide exact original SHA256, reviewed full replacement bytes, and consumer evidence."));
                if (EditorUtility.IsDirty(AssetDatabase.LoadMainAssetAtPath(change.path))) plan.issues.Add(new EmberArtIssue("ASSET_DIRTY", change.path, "Caller has author changes."));
                if (EmberArtRules.HashBytes(bytes) == change.beforeHash) continue;
                if (plan.moves.Any(m => m.from == change.path || m.to == change.path)) plan.issues.Add(new EmberArtIssue("OWNER_CONFLICT", change.path, "Caller file cannot also be moved."));
                plan.fileChanges.Add(JsonUtility.FromJson<EmberArtFileChange>(JsonUtility.ToJson(change)));
            }
            if (plan.fileChanges.GroupBy(c => c.path, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                plan.issues.Add(new EmberArtIssue("OWNER_CONFLICT", "", "Duplicate caller replacement."));
            plan.manualItems.Add("Review concatenated/reflective addresses, persistent saves, DLC/server/external sources and binary tables; no absence-of-hit proof is claimed.");
            return plan;
        }

        public static string Apply(EmberArtMigrationPlan plan)
        {
            string directory = DirectoryFor(plan.operationId);
            if (File.Exists(directory + "/request.json"))
            {
                if (File.ReadAllText(directory + "/request.json") != JsonUtility.ToJson(plan, true)) throw new InvalidOperationException("OPERATION_ID_CONFLICT");
                return File.ReadAllText(directory + "/status.json");
            }
            if (!plan.CanApply || plan.projectRoot != Path.GetFullPath(".")) throw new InvalidOperationException("PLAN_BLOCKED");
            var current = Preview(plan.moves, plan.operationId, plan.fileChanges);
            if (JsonUtility.ToJson(current) != JsonUtility.ToJson(plan)) throw new InvalidOperationException("PLAN_STALE");
            if (plan.moves.Count == 0 && plan.fileChanges.Count == 0) return "no_change";
            Directory.CreateDirectory(directory);
            File.WriteAllText(directory + "/request.json", JsonUtility.ToJson(plan, true));
            File.WriteAllText(directory + "/status.json", "preparing");
            var completed = new List<EmberArtMove>();
            var written = new List<EmberArtFileChange>();
            try
            {
                for (int i = 0; i < plan.moves.Count; ++i)
                {
                    var move = plan.moves[i];
                    File.Copy(move.from, directory + "/" + i + ".asset");
                    File.Copy(move.from + ".meta", directory + "/" + i + ".meta");
                    File.AppendAllText(directory + "/journal.txt", "before " + move.guid + " " + move.from + " -> " + move.to + "\n");
                    Move(move.from, move.to); completed.Add(move);
                    if (AssetDatabase.GUIDToAssetPath(move.guid) != move.to || !SubAssets(move.to).SequenceEqual(move.subAssets) || Fingerprint(move.to) != move.fingerprint)
                        throw new InvalidOperationException("IDENTITY_OR_BYTES_CHANGED: " + move.guid);
                    File.AppendAllText(directory + "/journal.txt", "after " + move.guid + "\n");
                }
                for (int i = 0; i < plan.fileChanges.Count; ++i)
                {
                    var change = plan.fileChanges[i];
                    File.Copy(change.path, directory + "/caller-" + i + ".before");
                    File.AppendAllText(directory + "/journal.txt", "before caller " + change.path + "\n");
                    File.WriteAllBytes(change.path, Convert.FromBase64String(change.afterBase64)); written.Add(change);
                    File.AppendAllText(directory + "/journal.txt", "after caller " + change.path + "\n");
                }
                File.WriteAllText(directory + "/status.json", "completed"); return "completed";
            }
            catch
            {
                File.WriteAllText(directory + "/status.json", "partial");
                foreach (var change in written.AsEnumerable().Reverse())
                    if (EmberArtRules.FileHash(change.path) == EmberArtRules.HashBytes(Convert.FromBase64String(change.afterBase64)))
                        File.Copy(directory + "/caller-" + plan.fileChanges.IndexOf(change) + ".before", change.path, true);
                foreach (var move in completed.AsEnumerable().Reverse())
                    if (AssetDatabase.GUIDToAssetPath(move.guid) == move.to && Fingerprint(move.to) == move.fingerprint && !File.Exists(move.from)) Move(move.to, move.from);
                bool restored = completed.All(m => AssetDatabase.GUIDToAssetPath(m.guid) == m.from && Fingerprint(m.from) == m.fingerprint) && written.All(c => EmberArtRules.FileHash(c.path) == c.beforeHash);
                File.WriteAllText(directory + "/status.json", restored ? "failed_rolled_back" : "recovery_required"); throw;
            }
        }

        public static EmberArtMigrationPlan PreviewRollback(string operationId)
        {
            string directory = DirectoryFor(operationId);
            var original = JsonUtility.FromJson<EmberArtMigrationPlan>(File.ReadAllText(directory + "/request.json"));
            if (File.ReadAllText(directory + "/status.json") != "completed") throw new InvalidOperationException("RECEIPT_NOT_COMPLETED");
            var reverse = Preview(original.moves.AsEnumerable().Reverse().Select(m => new EmberArtMove { guid = m.guid, from = m.to, to = m.from,
                purpose = "rollback", consumerEvidence = m.consumerEvidence, addressChangeReviewed = m.addressChangeReviewed }), Guid.NewGuid().ToString("N"),
                original.fileChanges.Select((c, index) => new EmberArtFileChange { path = c.path, beforeHash = EmberArtRules.HashBytes(Convert.FromBase64String(c.afterBase64)),
                    afterBase64 = Convert.ToBase64String(File.ReadAllBytes(directory + "/caller-" + index + ".before")), review = "rollback: " + c.review }));
            foreach (var move in original.moves)
                if (Fingerprint(move.to) != move.fingerprint) reverse.issues.Add(new EmberArtIssue("ROLLBACK_AUTHOR_CONFLICT", move.to, "Changed after migration; will not overwrite."));
            return reverse;
        }

        public static string GetReceipt(string operationId)
        { string path = DirectoryFor(operationId) + "/status.json"; return File.Exists(path) ? File.ReadAllText(path) : "not_found"; }
        #endregion
    }
}
