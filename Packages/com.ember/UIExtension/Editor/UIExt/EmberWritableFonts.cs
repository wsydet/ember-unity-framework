using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Ember.UIExtension.Editor
{
    /// <summary>将共享字体的动态数据归属到项目资源；按源 GUID 复用，不按 UI 复制字库。</summary>
    public static class EmberWritableFonts
    {
        #region 内部参数
        public const string DefaultOutputFolder = "Assets/GameResource/Resources/UI/Common/Fonts/EmberGenerated";
        private const string SHARED_ROOT = "Packages/com.ember/SharedAssets/Fonts/";
        private const string IDENTITY_PREFIX = "ember-font:";
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string ReadIdentity(string path)
        {
            string data = AssetImporter.GetAtPath(path)?.userData;
            return data != null && data.StartsWith(IDENTITY_PREFIX, StringComparison.Ordinal)
                && Guid.TryParseExact(data.Substring(IDENTITY_PREFIX.Length), "N", out _)
                ? data.Substring(IDENTITY_PREFIX.Length).ToLowerInvariant() : null;
        }

        private static void WriteIdentity(string path, string guid)
        {
            var importer = AssetImporter.GetAtPath(path);
            if (!importer) throw new InvalidOperationException("字体 Importer 不可用：" + path);
            string identity = IDENTITY_PREFIX + guid;
            if (importer.userData == identity) return;
            // CopyAsset 会带入源 userData，必须明确覆盖；不通过重导入整个包持久化。
            importer.userData = identity;
            AssetDatabase.WriteImportSettingsIfDirty(path);
            if (AssetImporter.GetAtPath(path)?.userData != identity)
                throw new InvalidOperationException("字体身份写入后读回不一致：" + path + " / " + identity);
        }

        private static bool TryLegacySource(string path, string folder, out string sourcePath)
        {
            sourcePath = null;
            if (!path.StartsWith(folder + "/", StringComparison.Ordinal)) return false;
            string[] parts = path.Substring(folder.Length + 1).Split('/');
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out _)) return false;
            string candidate = AssetDatabase.GUIDToAssetPath(parts[0]);
            var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(candidate);
            var copy = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            string data = AssetImporter.GetAtPath(path)?.userData;
            if (!source || !copy || candidate.StartsWith(folder + "/", StringComparison.Ordinal)
                || Path.GetFileName(candidate) != parts[1] || !source.sourceFontFile
                || source.sourceFontFile != copy.sourceFontFile
                || AssetDatabase.GetAssetPath(copy.material) != path
                || AssetDatabase.GetAssetPath(copy.atlasTexture) != path
                || (!string.IsNullOrEmpty(data) && data != AssetImporter.GetAtPath(candidate)?.userData
                    && ReadIdentity(path) != parts[0]))
                throw new InvalidOperationException("人工处理：无法确认旧字体副本身份：" + path + " / " + parts[0]);
            sourcePath = candidate;
            return true;
        }

        private static TMP_FontAsset FindCopyBySource(string sourcePath, string folder)
        {
            string identity = AssetDatabase.AssetPathToGUID(sourcePath);
            TMP_FontAsset found = null;
            foreach (string guid in AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                bool matches = ReadIdentity(path) == identity;
                // 旧布局是第二种明确证据；把它也纳入歧义检测，不任意挑选。
                if (!matches && path == folder + "/" + identity + "/" + Path.GetFileName(sourcePath))
                    matches = TryLegacySource(path, folder, out _);
                if (!matches) continue;
                if (found) throw new InvalidOperationException("同源字体副本歧义：" + sourcePath + " / "
                    + identity + " / " + AssetDatabase.GetAssetPath(found) + " / " + path);
                found = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            }
            return found;
        }

        private static string ResolveCopyPath(string sourcePath, string folder)
        {
            string guid = AssetDatabase.AssetPathToGUID(sourcePath);
            string path = folder + "/" + Path.GetFileName(sourcePath);
            if (!Occupied(path)) return path;
            path = folder + "/" + Path.GetFileNameWithoutExtension(sourcePath) + " (" + guid.Substring(0, 8) + ").asset";
            if (!Occupied(path)) return path;
            throw new InvalidOperationException("字体目标冲突：源=" + sourcePath + "，目标=" + path
                + "，源身份=" + IDENTITY_PREFIX + guid + "，目标身份=" + (ReadIdentity(path) ?? "未知身份"));
        }

        private static bool Occupied(string path) => File.Exists(path) || Directory.Exists(path)
            || File.Exists(path + ".meta") || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets));

        private static TMP_FontAsset MigrateLegacy(TMP_FontAsset copy, string sourcePath, string folder)
        {
            string oldPath = AssetDatabase.GetAssetPath(copy);
            if (!TryLegacySource(oldPath, folder, out _)) return copy;
            string path = ResolveCopyPath(sourcePath, folder);
            string error = AssetDatabase.MoveAsset(oldPath, path);
            if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException("字体迁移失败：" + oldPath + " → " + path + " / " + error);
            WriteIdentity(path, AssetDatabase.AssetPathToGUID(sourcePath));
            string oldFolder = Path.GetDirectoryName(oldPath).Replace('\\', '/');
            if (Directory.Exists(oldFolder) && Directory.GetFileSystemEntries(oldFolder).Length == 0)
                AssetDatabase.DeleteAsset(oldFolder);
            return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        }

        private static void MigrateLegacyDependencies(TMP_FontAsset copy, string folder,
            Dictionary<TMP_FontAsset, TMP_FontAsset> copies)
        {
            // MoveAsset 保持引用身份；仅遍历旧副本，不重写已生成的 fallback/字重表。
            foreach (var fallback in copy.fallbackFontAssetTable)
                if (fallback && TryLegacySource(AssetDatabase.GetAssetPath(fallback), folder, out _))
                    CopyFont(fallback, folder, copies);
            foreach (var weight in copy.fontWeightTable)
            {
                if (weight.regularTypeface && TryLegacySource(AssetDatabase.GetAssetPath(weight.regularTypeface), folder, out _))
                    CopyFont(weight.regularTypeface, folder, copies);
                if (weight.italicTypeface && TryLegacySource(AssetDatabase.GetAssetPath(weight.italicTypeface), folder, out _))
                    CopyFont(weight.italicTypeface, folder, copies);
            }
        }

        private static TMP_FontAsset CopyFont(TMP_FontAsset source, string folder,
            Dictionary<TMP_FontAsset, TMP_FontAsset> copies)
        {
            if (!source) return source;
            if (copies.TryGetValue(source, out var known)) return known;
            string sourcePath = AssetDatabase.GetAssetPath(source);
            // Catalog 和 Prefab 可能已经引用旧副本，必须先于普通 Assets 字体的提前返回识别。
            if (TryLegacySource(sourcePath, folder, out string legacySource))
            {
                var unique = FindCopyBySource(legacySource, folder);
                var migrated = MigrateLegacy(unique, legacySource, folder);
                copies.Add(source, migrated);
                MigrateLegacyDependencies(migrated, folder, copies);
                return migrated;
            }
            if (sourcePath.StartsWith(folder + "/", StringComparison.Ordinal))
            {
                string identity = ReadIdentity(sourcePath);
                if (identity == null && (AssetImporter.GetAtPath(sourcePath)?.userData ?? "").StartsWith(IDENTITY_PREFIX, StringComparison.Ordinal))
                    throw new InvalidOperationException("人工处理：生成字体身份标记无效：" + sourcePath);
                if (identity != null)
                {
                    string origin = AssetDatabase.GUIDToAssetPath(identity);
                    var original = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(origin);
                    if (!original || original == source || FindCopyBySource(origin, folder) != source)
                        throw new InvalidOperationException("人工处理：无法确认生成字体来源：" + sourcePath + " / " + identity);
                    if (source.material == original.material || source.atlasTexture == original.atlasTexture)
                        throw new InvalidOperationException("字体生成未隔离材质或 Atlas：" + sourcePath);
                }
                return source;
            }
            if (!sourcePath.StartsWith(SHARED_ROOT, StringComparison.Ordinal))
            {
                // An Assets font may still borrow a mutable shared fallback/weight font.
                // Copy that source rather than rewriting a user's font or its material.
                if (!sourcePath.StartsWith("Assets/", StringComparison.Ordinal)
                    || sourcePath.StartsWith(folder + "/", StringComparison.Ordinal)) return source;
                bool sharedDependency = false;
                foreach (var dependency in AssetDatabase.GetDependencies(sourcePath, true))
                    if (dependency.StartsWith(SHARED_ROOT, StringComparison.Ordinal)
                        && AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(dependency))
                    { sharedDependency = true; break; }
                if (!sharedDependency) return source;
            }
            var copy = FindCopyBySource(sourcePath, folder);
            bool existing = copy;
            string path = existing ? AssetDatabase.GetAssetPath(copy) : ResolveCopyPath(sourcePath, folder);
            if (!copy)
            {
                if (File.Exists(path)) throw new InvalidOperationException("生成路径已被其他资源占用：" + path);
                if (!AssetDatabase.CopyAsset(sourcePath, path)) throw new IOException("无法生成项目字体：" + path);
                copy = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                WriteIdentity(path, AssetDatabase.AssetPathToGUID(sourcePath));
            }
            copies.Add(source, copy); // 先登记，以支持循环 fallback。
            if (copy.material == source.material || copy.atlasTexture == source.atlasTexture)
                throw new InvalidOperationException("字体生成未隔离材质或 Atlas：" + path);
            if (existing)
            {
                copy = MigrateLegacy(copy, sourcePath, folder);
                MigrateLegacyDependencies(copy, folder, copies);
                return copy;
            }
            // CopyAsset 对字体数组与材质的子资源引用不保证同步重映射；显式绑定已复制的 Atlas。
            copy.material.mainTexture = copy.atlasTexture;
            EditorUtility.SetDirty(copy.material);
            AssetDatabase.SaveAssetIfDirty(copy.material);
            var fallbacks = new List<TMP_FontAsset>();
            foreach (var fallback in source.fallbackFontAssetTable) fallbacks.Add(CopyFont(fallback, folder, copies));
            copy.fallbackFontAssetTable = fallbacks;
            var weights = copy.fontWeightTable;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i].regularTypeface = CopyFont(weights[i].regularTypeface, folder, copies);
                weights[i].italicTypeface = CopyFont(weights[i].italicTypeface, folder, copies);
            }
            var serialized = new SerializedObject(copy);
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(copy);
            AssetDatabase.SaveAssetIfDirty(copy);
            return copy;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static string LastBackupPath { get; private set; }

        /// <summary>固定字体和普通 TMP 的定向迁移；不更换组件或 Binding。修改前备份 Prefab 与 meta。</summary>
        public static int MakePrefabsWritable(string folder, string outputFolder = DefaultOutputFolder)
        {
            folder = folder.Replace('\\', '/').TrimEnd('/');
            outputFolder = outputFolder.Replace('\\', '/').TrimEnd('/');
            if (!folder.StartsWith("Assets/", StringComparison.Ordinal) || !AssetDatabase.IsValidFolder(folder) ||
                !Path.GetFullPath(folder).StartsWith(Path.GetFullPath("Assets") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("仅允许迁移 Assets 下的指定 UI 目录。");
            ValidateOutput(outputFolder);
            Directory.CreateDirectory(outputFolder);
            AssetDatabase.Refresh();
            LastBackupPath = Path.GetFullPath("Library/EmberFontSkinBackups/" + Guid.NewGuid().ToString("N"));
            var copies = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool dirty = false;
                    foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                    {
                        var original = text.font;
                        var font = CopyFont(original, outputFolder, copies);
                        if (font == original) continue;
                        var material = text.fontSharedMaterial;
                        if (material && material != original.material)
                        {
                            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(material, out string materialGuid, out long localId);
                            string materialPath = outputFolder + "/" + guid + "-" + materialGuid + "-" + localId + ".mat";
                            var owned = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                            if (!owned)
                            {
                                owned = new Material(material);
                                owned.mainTexture = font.atlasTexture;
                                AssetDatabase.CreateAsset(owned, materialPath);
                            }
                            material = owned;
                        }
                        else material = font.material;
                        text.font = font;
                        text.fontSharedMaterial = material;
                        dirty = true;
                    }
                    if (!dirty) continue;
                    string backup = Path.Combine(LastBackupPath, path);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(path, backup);
                    File.Copy(path + ".meta", backup + ".meta");
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            return changed;
        }

        private static void ValidateOutput(string outputFolder)
        {
            string full = Path.GetFullPath(outputFolder);
            if (!outputFolder.StartsWith("Assets/", StringComparison.Ordinal) ||
                !full.StartsWith(Path.GetFullPath("Assets") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("生成字体必须位于项目 Assets 中。");
        }

        /// <summary>保持皮肤/槽位 ID 与字体参数，仅替换项目库中的共享源引用。项目已有生成字体不会被覆盖。</summary>
        public static int EnsureProjectFonts(EmberFontSkinCatalog catalog, string outputFolder = DefaultOutputFolder)
        {
            string catalogPath = AssetDatabase.GetAssetPath(catalog);
            if (!catalog || !catalogPath.StartsWith("Assets/", StringComparison.Ordinal))
                throw new ArgumentException("只允许更新项目自有字体皮肤库。");
            outputFolder = outputFolder.Replace('\\', '/').TrimEnd('/');
            ValidateOutput(outputFolder);
            Directory.CreateDirectory(outputFolder);
            AssetDatabase.Refresh();
            var copies = new Dictionary<TMP_FontAsset, TMP_FontAsset>();
            bool changed = false;
            foreach (var skin in catalog.Skins)
                foreach (var entry in skin.Fonts)
                {
                    var font = CopyFont(entry.Font, outputFolder, copies);
                    if (entry.Font == font) continue;
                    entry.Font = font;
                    changed = true;
                }
            if (changed)
            {
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssetIfDirty(catalog);
            }
            return new HashSet<TMP_FontAsset>(copies.Values).Count;
        }
        #endregion
    }
}
