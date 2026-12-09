// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace Ember.Resource.Editor
{
    [Serializable]
    public sealed class EmberAtlasTarget
    {
        public string group;
        public string folder;
        public string path;
        public string guid;
        public string[] members;
        public string[] retainedPackables;
        public string[] invalidPackables;
        public bool create;
    }

    [Serializable]
    public sealed class EmberAtlasPlan
    {
        public int schemaVersion = 1;
        public string[] scope;
        public string fingerprint;
        public string mode;
        public List<EmberArtImportPlan> pendingImports = new List<EmberArtImportPlan>();
        public string[] allowedNewPaths = Array.Empty<string>();
        public List<EmberAtlasTarget> targets = new List<EmberAtlasTarget>();
        public List<EmberArtIssue> issues = new List<EmberArtIssue>();
        public bool CanApply => !issues.Any(i => i.blocking);
    }

    [Serializable]
    public sealed class EmberAtlasReceipt
    {
        public string operationId, intent, status, error;
        public List<string> saved = new List<string>();
        public bool packed, packRequested;
    }

    /// <summary>写入前完整复核的不可变导入边界，仅供同次 Apply 使用，不是重放令牌。</summary>
    public sealed class EmberAtlasImportBoundary
    {
        internal readonly string json;
        internal EmberAtlasImportBoundary(EmberAtlasPlan plan) { json = JsonUtility.ToJson(plan); }
    }

    /// <summary>只读预览与显式当前平台打包；既有图集仅增补组目录，不重置平台设置。</summary>
    public static class EmberAtlasService
    {
        #region 内部方法
        private static string Identity(Object asset)
        {
            if (!asset) return "null";
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string guid, out long localId) ? guid + ":" + localId : "unresolved";
        }

        private static IEnumerable<Sprite> Expand(Object packable)
        {
            if (!packable) return Array.Empty<Sprite>();
            string path = AssetDatabase.GetAssetPath(packable);
            if (AssetDatabase.IsValidFolder(path))
                return AssetDatabase.FindAssets("t:Texture2D", new[] { path }).Select(AssetDatabase.GUIDToAssetPath)
                    .SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>());
            if (packable is Sprite sprite) return new[] { sprite };
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>();
        }

        private static string Fingerprint(string[] scope, string[] ignored = null)
        {
            var paths = AssetDatabase.GetAllAssetPaths().Where(p => (ignored == null || !ignored.Contains(p)) && (scope.Any(r => EmberArtRules.Contains(r, p)) || p.Contains("/Resources/") || p.EndsWith(".spriteatlas", StringComparison.Ordinal) || p.EndsWith(".spriteatlasv2", StringComparison.Ordinal)))
                .Append(EmberArtRules.CONFIG_PATH).OrderBy(p => p, StringComparer.Ordinal);
            return EmberArtRules.HashText(EmberArtRules.ReadSnapshot().fingerprint + EditorUserBuildSettings.activeBuildTarget + string.Join("\n", paths.Select(p =>
                p + ":" + EmberArtRules.FileHash(p) + ":" + EmberArtRules.FileHash(p + ".meta") + ":" + EditorUtility.IsDirty(AssetDatabase.LoadMainAssetAtPath(p))))
                + "\nphysical-assets:" + string.Join("\n", scope.SelectMany(PhysicalFiles).Distinct(StringComparer.Ordinal).Where(p => ignored == null || !ignored.Any(i => p == i || p == i + ".meta")).OrderBy(p => p, StringComparer.Ordinal).Select(p => p + ":" + EmberArtRules.FileHash(p))));
        }

        private static IEnumerable<string> PhysicalFiles(string directory)
        {
            if (!Directory.Exists(directory)) yield break;
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                string path = entry.Replace('\\', '/');
                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("REPARSE_ASSET_PATH: " + path);
                if ((attributes & FileAttributes.Directory) != 0)
                { foreach (string child in PhysicalFiles(path)) yield return child; }
                else yield return path;
            }
        }

        private static void AddIssue(EmberAtlasPlan plan, string code, string path, string message, bool blocking = true)
            => plan.issues.Add(new EmberArtIssue(code, path, message, blocking));
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberAtlasPlan Preview(string[] scope, bool repackOnly = false)
            => PreviewCore(scope, repackOnly, Array.Empty<EmberArtImportPlan>());

        /// <summary>只读合并待导入图片。组目录必须已显式登记，不为预览创建目录或导入图片。</summary>
        public static EmberAtlasPlan PreviewWithImports(string[] scope, IEnumerable<EmberArtImportPlan> imports)
            => PreviewCore(scope, false, imports?.Where(p => !p.existing).ToArray() ?? Array.Empty<EmberArtImportPlan>());

        private static EmberAtlasPlan PreviewCore(string[] scope, bool repackOnly, EmberArtImportPlan[] pending)
        {
            var plan = new EmberAtlasPlan { scope = scope?.Select(EmberArtRules.Normalize).Distinct().OrderBy(s => s).ToArray() ?? Array.Empty<string>(), mode = repackOnly ? "repack" : "update" };
            if (plan.scope.Length == 0 || plan.scope.Any(string.IsNullOrWhiteSpace)) { AddIssue(plan, "SCOPE_REQUIRED", "", "Select explicit registered group folders."); return plan; }
            plan.pendingImports = pending.Select(p => JsonUtility.FromJson<EmberArtImportPlan>(JsonUtility.ToJson(p))).OrderBy(p => p.path, StringComparer.Ordinal).ToList();
            var allowed = new HashSet<string>();
            foreach (var image in plan.pendingImports)
            {
                if (!EmberArtRules.IsAssetsPath(image.path)) AddIssue(plan, "IMPORT_PATH_INVALID", image.path, "Expected a canonical Assets destination.");
                try
                {
                    var fresh = EmberArtImportService.Preview(image.source, image.path, image.sprite, image.border);
                    if (JsonUtility.ToJson(fresh) != JsonUtility.ToJson(image)) AddIssue(plan, "PLAN_STALE", image.path, "Import subplan changed.");
                }
                catch (Exception e) { AddIssue(plan, "IMPORT_PLAN_BLOCKED", image.path, e.Message); }
                if (File.Exists(image.path) || File.Exists(image.path + ".meta") || AssetDatabase.LoadMainAssetAtPath(image.path))
                    AddIssue(plan, "PENDING_OUTPUT_OCCUPIED", image.path, "Only explicitly absent images can be admitted after import.");
                if (image.sourceHash != EmberArtRules.FileHash(image.source)) AddIssue(plan, "PLAN_STALE", image.source, "Pending source changed.");
                allowed.Add(image.path);
                for (string dir = Path.GetDirectoryName(image.path)?.Replace('\\', '/'); !string.IsNullOrEmpty(dir) && !Directory.Exists(dir); dir = Path.GetDirectoryName(dir)?.Replace('\\', '/')) allowed.Add(dir);
            }
            plan.allowedNewPaths = allowed.OrderBy(p => p, StringComparer.Ordinal).ToArray();
            var snapshot = EmberArtRules.ReadSnapshot();
            plan.issues.AddRange(snapshot.issues);
            var config = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH);
            if (!config) { AddIssue(plan, "CONFIG_REQUIRED", EmberArtRules.CONFIG_PATH, "Explicitly initialize rules before generating atlases."); return plan; }
            var groups = config.atlasGroups.Where(g => plan.scope.Any(s => EmberArtRules.Contains(s, g.folder.Resolve()))).ToArray();
            if (groups.Length == 0) AddIssue(plan, "GROUP_REQUIRED", "", "Scope contains no registered group.");
            foreach (string s in plan.scope)
                if (!EmberArtRules.IsAssetsPath(s) || !AssetDatabase.IsValidFolder(s)) AddIssue(plan, "ROOT_INVALID", s, "Scope must be an imported Assets folder.");
            // Reverse-check the explicit scope, including Atlas textures omitted from every group.
            var validScope = plan.scope.Where(AssetDatabase.IsValidFolder).ToArray();
            var candidates = validScope.Length == 0 ? Array.Empty<string>() : AssetDatabase.FindAssets("t:Texture2D", validScope)
                .Select(AssetDatabase.GUIDToAssetPath).Distinct(StringComparer.Ordinal)
                .Where(p => p.Contains("/Atlas/") && EmberArtRules.Category(p) == EmberArtCategory.Atlas).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            foreach (string candidate in candidates)
            {
                var declared = config.atlasGroups.Where(g => EmberArtRules.Contains(g.folder.Resolve(), candidate)).ToArray();
                string ownership = string.Join(", ", declared.Select(g => g.owner + "/" + g.group + "@" + g.folder.Resolve()));
                if (declared.Length == 0)
                    AddIssue(plan, "ATLAS_SOURCE_UNASSIGNED", candidate, "Atlas source has no registered owner/group; matchedGroups=[]. Register its actual lifetime group or explicitly migrate to an independent category.");
                else if (declared.Length > 1)
                    AddIssue(plan, "ATLAS_SOURCE_MULTIPLE_GROUPS", candidate, "Atlas source has multiple registered owners: " + ownership);
                else if (!groups.Contains(declared[0]))
                    AddIssue(plan, "ATLAS_GROUP_OUTSIDE_SCOPE", candidate, "Declared owner is outside the selected complete-group scope: " + ownership);
            }
            var atlasPaths = AssetDatabase.GetAllAssetPaths().Where(p => p.EndsWith(".spriteatlas", StringComparison.Ordinal) || p.EndsWith(".spriteatlasv2", StringComparison.Ordinal)).ToArray();
            var membership = new Dictionary<string, HashSet<string>>();
            foreach (string path in atlasPaths)
            {
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
                if (!atlas || path.EndsWith(".spriteatlasv2", StringComparison.Ordinal) || atlas.isVariant)
                { AddIssue(plan, "UNSUPPORTED_ATLAS", path, "Variant/V2 or unloaded atlas needs explicit adaptation."); continue; }
                foreach (string id in atlas.GetPackables().SelectMany(Expand).Select(Identity).Distinct())
                {
                    if (!membership.TryGetValue(id, out var owners)) membership[id] = owners = new HashSet<string>();
                    owners.Add(path);
                }
                foreach (var image in plan.pendingImports.Where(image => atlas.GetPackables().Any(p => p && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(p)) && EmberArtRules.Contains(AssetDatabase.GetAssetPath(p), image.path))))
                {
                    string id = "pending:" + image.path;
                    if (!membership.TryGetValue(id, out var owners)) membership[id] = owners = new HashSet<string>();
                    owners.Add(path);
                }
            }
            foreach (var group in groups)
            {
                string folder = EmberArtRules.Normalize(group.folder.Resolve());
                if (string.IsNullOrEmpty(group.owner) || string.IsNullOrEmpty(group.group) || string.IsNullOrEmpty(group.lifetime))
                    AddIssue(plan, "OWNER_CONFLICT", folder, "Owner, group and lifetime are required.");
                if (!AssetDatabase.IsValidFolder(folder) || !snapshot.scanRoots.Any(r => EmberArtRules.Contains(r, folder)))
                { AddIssue(plan, "ROOT_INVALID", folder, "Group is missing or outside registered roots."); continue; }
                if (!folder.Contains("/Atlas/")) AddIssue(plan, "CATEGORY_MISMATCH", folder, "Only explicitly grouped Atlas subfolders can be packed.");
                foreach (var other in config.atlasGroups.Where(g => g != group))
                    if (EmberArtRules.Contains(folder, other.folder.Resolve()) || EmberArtRules.Contains(other.folder.Resolve(), folder))
                        AddIssue(plan, "ATLAS_OVERLAP", folder, "Registered group folders overlap.");
                var textures = AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath).ToArray();
                var sprites = textures.SelectMany(p => AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()).ToArray();
                var incoming = plan.pendingImports.Where(p => EmberArtRules.Contains(folder, p.path)).ToArray();
                foreach (var image in incoming)
                {
                    if (!image.sprite) AddIssue(plan, "CATEGORY_MISMATCH", image.path, "Atlas source must be a Sprite.");
                    byte[] bytes = File.ReadAllBytes(image.source);
                    if (bytes.Length < 24 || BitConverter.ToString(bytes, 0, 8) != "89-50-4E-47-0D-0A-1A-0A")
                        AddIssue(plan, "SOURCE_INVALID", image.source, "Pending atlas source must be a PNG.");
                    else
                    {
                        int Size(int offset) => (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
                        if (Math.Max(Size(16), Size(20)) > group.sourceSizeWarning)
                            AddIssue(plan, "SOURCE_OVERSIZE", image.path, "Pending source exceeds group size policy.", !group.allowOversize);
                    }
                }
                foreach (string path in textures)
                {
                    var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer && EditorUtility.IsDirty(importer)) AddIssue(plan, "IMPORTER_DIRTY", path, "Preserve unsaved importer edits.");
                    if (!importer || importer.textureType != TextureImporterType.Sprite) AddIssue(plan, "CATEGORY_MISMATCH", path, "Atlas source must already be a Sprite; no implicit conversion.");
                    if (importer)
                    {
                        importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                        if (Math.Max(width, height) > group.sourceSizeWarning)
                            AddIssue(plan, "SOURCE_OVERSIZE", path, width + "x" + height + "; independent Static/DynamicTexture or documented exception required.", !group.allowOversize);
                    }
                }
                if (sprites.Length == 0 && incoming.Length == 0) { AddIssue(plan, "EMPTY_GROUP", folder, "Empty group skipped.", false); continue; }
                string[] owners = sprites.Select(Identity).Concat(incoming.Select(p => "pending:" + p.path)).Where(membership.ContainsKey).SelectMany(id => membership[id]).Distinct().ToArray();
                string output = group.atlasPath;
                if (string.IsNullOrEmpty(output)) output = owners.Length == 1 ? owners[0] : folder + "/Ember_" + group.owner + "_" + group.group + ".spriteatlas";
                if (!EmberArtRules.IsAssetsPath(output) || !output.EndsWith(".spriteatlas", StringComparison.Ordinal))
                { AddIssue(plan, "OUTPUT_INVALID", output, "Expected Assets .spriteatlas path."); continue; }
                if (owners.Any(o => o != output)) AddIssue(plan, "ATLAS_OVERLAP", output, string.Join(", ", owners));
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(output);
                if (!AssetDatabase.IsValidFolder(Path.GetDirectoryName(output)?.Replace('\\', '/'))) AddIssue(plan, "OUTPUT_FOLDER_INVALID", output, "Atlas output directory must already be imported.");
                if (!File.Exists(output) && File.Exists(output + ".meta")) AddIssue(plan, "OUTPUT_OCCUPIED", output, "Orphan metadata must be reviewed by its author.");
                if (repackOnly && !atlas) AddIssue(plan, "REPACK_REQUIRES_EXISTING_ATLAS", output, "Generate and save before repacking.");
                if (File.Exists(output) && !atlas) { AddIssue(plan, "OUTPUT_OCCUPIED", output, "Output is not a supported atlas."); continue; }
                if (atlas && (atlas.isVariant || EditorUtility.IsDirty(atlas))) AddIssue(plan, "ASSET_DIRTY_OR_VARIANT", output, "Preserve author changes and master relationship.");
                if (atlas && !atlas.IsIncludeInBuild()) AddIssue(plan, "ATLAS_NOT_INCLUDED", output, "Resources backend requires explicit include-in-build decision.");
                var packables = atlas ? atlas.GetPackables() : Array.Empty<Object>();
                var target = new EmberAtlasTarget { group = group.owner + "/" + group.group, folder = folder, path = output, guid = AssetDatabase.AssetPathToGUID(output), create = !atlas,
                    members = sprites.Select(Identity).Concat(incoming.Select(p => "pending:" + p.path)).Distinct().OrderBy(x => x).ToArray(), retainedPackables = packables.Where(o => o).Select(Identity).ToArray(), invalidPackables = packables.Where(o => !o).Select(Identity).ToArray() };
                foreach (string id in target.members)
                    if (membership.TryGetValue(id, out var atlasOwners) && atlasOwners.Count > 1) AddIssue(plan, "ATLAS_OVERLAP", output, id + " belongs to multiple atlases.");
                if (atlas && !packables.Any(p => p && AssetDatabase.GetAssetPath(p) == folder)) AddIssue(plan, "MEMBER_MISSING", output, "Group directory will be added; valid existing packables retained.", false);
                if (target.invalidPackables.Length > 0) AddIssue(plan, "PACKABLE_INVALID", output, "Null entries require explicit author repair; no implicit deletion.");
                if (sprites.Select(s => s.name).Concat(incoming.Select(p => Path.GetFileNameWithoutExtension(p.path))).GroupBy(s => s, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) AddIssue(plan, "SPRITE_NAME_CONFLICT", folder, "Atlas.GetSprite names are ambiguous.");
                plan.targets.Add(target);
            }
            // Resources addresses are global, including installed packages. Editor-only paths are excluded.
            foreach (var collision in plan.targets.GroupBy(t => t.path, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)) AddIssue(plan, "ATLAS_OVERLAP", collision.Key, "Multiple groups target the same atlas.");
            foreach (var image in plan.pendingImports.Where(p => EmberArtRules.Category(p.path) == EmberArtCategory.Atlas))
                if (!groups.Any(g => EmberArtRules.Contains(g.folder.Resolve(), image.path))) AddIssue(plan, "PENDING_GROUP_OUTSIDE_SCOPE", image.path, "Every pending Atlas source needs one explicitly scoped registered group.");
            foreach (var duplicates in AssetDatabase.GetAllAssetPaths().Where(p => !AssetDatabase.IsValidFolder(p) && !p.Contains("/Editor/") && p.Contains("/Resources/")).Concat(plan.pendingImports.Select(p => p.path).Concat(plan.targets.Where(t => t.create).Select(t => t.path)).Where(p => p.Contains("/Resources/") && !p.Contains("/Editor/")))
                         .GroupBy(EmberArtRules.ResourcesAddress, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                AddIssue(plan, "ADDRESS_CONFLICT", duplicates.Key, string.Join(", ", duplicates));
            plan.fingerprint = Fingerprint(plan.scope);
            return plan;
        }

        public static string Apply(EmberAtlasPlan plan, bool pack = false)
        {
            if (plan == null || !plan.CanApply) throw new InvalidOperationException("PLAN_BLOCKED");
            if (plan.pendingImports.Count > 0) throw new InvalidOperationException("PENDING_IMPORTS_REQUIRE_BOUNDARY");
            if (plan.fingerprint != Fingerprint(plan.scope)) throw new InvalidOperationException("PLAN_STALE");
            // Reconstruct the immutable intent instead of trusting caller-mutated target arrays.
            var current = Preview(plan.scope, plan.mode == "repack");
            if (!current.CanApply || JsonUtility.ToJson(current) != JsonUtility.ToJson(plan)) throw new InvalidOperationException("PLAN_STALE");
            return ApplyChecked(plan, pack, Guid.NewGuid().ToString("N"), JsonUtility.ToJson(plan));
        }

        public static EmberAtlasImportBoundary PrepareImports(EmberAtlasPlan plan)
        {
            if (plan == null || !plan.CanApply) throw new InvalidOperationException("PLAN_BLOCKED");
            var fresh = PreviewWithImports(plan.scope, plan.pendingImports);
            if (!fresh.CanApply || JsonUtility.ToJson(fresh) != JsonUtility.ToJson(plan)) throw new InvalidOperationException("PLAN_STALE");
            return new EmberAtlasImportBoundary(plan);
        }

        /// <summary>只接纳写前计划列明的新图及新目录；其他源图、图集、规则与 Resources 指纹必须保持。</summary>
        public static string ApplyImported(EmberAtlasImportBoundary boundary, bool pack, string operationId)
        {
            if (boundary == null) throw new InvalidOperationException("IMPORT_BOUNDARY_REQUIRED");
            var original = JsonUtility.FromJson<EmberAtlasPlan>(boundary.json);
            if (original.fingerprint != Fingerprint(original.scope, original.allowedNewPaths)) throw new InvalidOperationException("UNEXPECTED_IMPORT_CHANGE");
            foreach (var image in original.pendingImports)
            {
                var importer = AssetImporter.GetAtPath(image.path) as TextureImporter;
                if (image.sourceHash != EmberArtRules.FileHash(image.source) || image.sourceHash != EmberArtRules.FileHash(image.path)
                    || !File.Exists(image.path + ".meta") || !importer || EditorUtility.IsDirty(importer)
                    || image.sprite != (importer.textureType == TextureImporterType.Sprite)
                    || image.sprite && (importer.spriteImportMode != SpriteImportMode.Single || importer.spriteBorder != image.border))
                    throw new InvalidOperationException("IMPORTED_SOURCE_CHANGED: " + image.path);
            }
            var current = Preview(original.scope);
            if (!current.CanApply || current.targets.Count != original.targets.Count) throw new InvalidOperationException("POST_IMPORT_PLAN_BLOCKED");
            foreach (var target in original.targets)
            {
                var actual = current.targets.SingleOrDefault(t => t.path == target.path && t.folder == target.folder && t.group == target.group);
                var expectedMembers = target.members.SelectMany(id => id.StartsWith("pending:", StringComparison.Ordinal)
                    ? AssetDatabase.LoadAllAssetsAtPath(id.Substring(8)).OfType<Sprite>().Select(Identity) : new[] { id }).OrderBy(id => id).ToArray();
                if (actual == null || actual.create != target.create || actual.guid != target.guid
                    || !actual.members.SequenceEqual(expectedMembers) || !actual.retainedPackables.SequenceEqual(target.retainedPackables))
                    throw new InvalidOperationException("POST_IMPORT_INTENT_CHANGED: " + target.path);
            }
            return ApplyChecked(current, pack, operationId, boundary.json);
        }

        public static EmberAtlasReceipt GetReceipt(string operationId)
        {
            ValidateOperationId(operationId);
            string path = ".utmp/EmberArt/" + operationId + "/receipt.json";
            return File.Exists(path) ? JsonUtility.FromJson<EmberAtlasReceipt>(File.ReadAllText(path)) : null;
        }

        private static void ValidateOperationId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 128 || id.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
                throw new InvalidOperationException("OPERATION_ID_INVALID");
        }

        private static void WriteReceipt(string directory, EmberAtlasReceipt receipt)
        {
            string path = directory + "/receipt.json";
            string json = JsonUtility.ToJson(receipt, true);
            File.WriteAllText(path + ".pending", json);
            if (!File.Exists(path)) { File.Move(path + ".pending", path); return; }
            string expected = EmberArtRules.FileHash(path);
            // Windows 杀毒/索引器可能短暂拒绝 Replace。只重试同一原子替换，
            // 最多额外等待 25+50+75ms；不删除旧回执，不降级为覆盖复制。
            for (int attempt = 0; ; attempt++)
            {
                if (EmberArtRules.FileHash(path) != expected) throw new IOException("ATLAS_RECEIPT_CHANGED: " + path);
                try { File.Replace(path + ".pending", path, null); return; }
                catch (IOException error)
                {
                    // ReplaceFile 可能已提交后才报告错误；先读回，再决定是否仍可重试。
                    if (File.Exists(path) && File.ReadAllText(path) == json) return;
                    int code = error.HResult & 0xffff;
                    if (Application.platform != RuntimePlatform.WindowsEditor || attempt >= 3
                        || !File.Exists(path + ".pending") || EmberArtRules.FileHash(path) != expected
                        || (code != 32 && code != 33 && code != 1175 && code != 1176 && code != 1177)) throw;
                    System.Threading.Thread.Sleep(25 * (attempt + 1));
                }
            }
        }

        private static string ApplyChecked(EmberAtlasPlan plan, bool pack, string id, string intent)
        {
            ValidateOperationId(id);
            string directory = ".utmp/EmberArt/" + id;
            var previous = GetReceipt(id);
            string intentHash = EmberArtRules.HashText(intent + "\npack=" + pack);
            if (previous != null)
            {
                if (previous.intent != intentHash) throw new InvalidOperationException("OPERATION_IDENTITY_CHANGED: " + id);
                if (previous.status == "completed") return id;
                throw new InvalidOperationException("ATLAS_RESUME_REQUIRED: " + id + ":" + previous.status);
            }
            if (Directory.Exists(directory)) throw new InvalidOperationException("OPERATION_DIRECTORY_OCCUPIED: " + id);
            Directory.CreateDirectory(directory);
            var receipt = new EmberAtlasReceipt { operationId = id, intent = intentHash, status = "reserved", packRequested = pack };
            WriteReceipt(directory, receipt);
            try
            {
            File.WriteAllText(directory + "/plan.json", JsonUtility.ToJson(plan, true));
            foreach (var target in plan.targets)
            {
                string backup = directory + "/before/" + target.path;
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                if (File.Exists(target.path)) File.Copy(target.path, backup);
                if (File.Exists(target.path + ".meta")) File.Copy(target.path + ".meta", backup + ".meta");
            }
            var atlases = new List<SpriteAtlas>();
            foreach (var target in plan.targets)
            {
                receipt.status = "writing:" + target.path; WriteReceipt(directory, receipt);
                var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(target.path);
                if (plan.mode != "repack")
                {
                    if (!atlas)
                    {
                        atlas = new SpriteAtlas();
                        atlas.SetPackingSettings(new SpriteAtlasPackingSettings { padding = 4, enableRotation = false, enableTightPacking = false });
                        atlas.SetTextureSettings(new SpriteAtlasTextureSettings { readable = false, generateMipMaps = false, sRGB = true, filterMode = FilterMode.Bilinear });
                        var settings = atlas.GetPlatformSettings("DefaultTexturePlatform");
                        settings.maxTextureSize = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(EmberArtRules.CONFIG_PATH).newAtlasMaxSize;
                        atlas.SetPlatformSettings(settings);
                        atlas.SetIncludeInBuild(true);
                        AssetDatabase.CreateAsset(atlas, target.path);
                    }
                    var before = atlas.GetPackables().SelectMany(Expand).Select(Identity).ToHashSet();
                    if (!atlas.GetPackables().Any(p => p && AssetDatabase.GetAssetPath(p) == target.folder))
                    {
                        atlas.Add(new[] { AssetDatabase.LoadMainAssetAtPath(target.folder) });
                        EditorUtility.SetDirty(atlas);
                        AssetDatabase.SaveAssetIfDirty(atlas);
                    }
                    if (!before.IsSubsetOf(atlas.GetPackables().SelectMany(Expand).Select(Identity))) throw new InvalidOperationException("VALID_MEMBER_LOST");
                    if (!target.create && AssetDatabase.AssetPathToGUID(target.path) != target.guid) throw new InvalidOperationException("ATLAS_GUID_CHANGED");
                }
                else if (!atlas) throw new InvalidOperationException("REPACK_REQUIRES_EXISTING_ATLAS");
                atlases.Add(atlas);
                receipt.saved.Add(target.path); receipt.status = "saved"; WriteReceipt(directory, receipt);
            }
            File.WriteAllText(directory + "/saved.json", JsonUtility.ToJson(plan, true));
            if (pack) SpriteAtlasUtility.PackAtlases(atlases.ToArray(), EditorUserBuildSettings.activeBuildTarget, false);
            receipt.packed = pack; receipt.status = "completed"; WriteReceipt(directory, receipt);
            File.WriteAllText(directory + "/result.json", "{\"status\":\"completed\",\"packed\":" + (pack ? "true" : "false") + "}");
            return id;
            }
            catch (Exception e)
            {
                receipt.error = e.ToString();
                if (!receipt.status.StartsWith("writing:", StringComparison.Ordinal)) receipt.status = "partial";
                try { WriteReceipt(directory, receipt); } catch { /* 原 operation 目录保留，禁止盲目重放。 */ }
                throw new InvalidOperationException("ATLAS_OPERATION_FAILED: " + id, e);
            }
        }
        #endregion
    }
}
