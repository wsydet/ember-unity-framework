using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        // 草稿仅供作者回载，不能把它当成新的消费端基线。
        internal static bool IsStructureDraft(TemplateInfo item) =>
            item.contentHash != item.versionedContentHash && item.structureDraftHash == item.contentHash;

        internal static string GuardAuthorSave(TemplateInfo item, bool structure)
        {
            if (!structure && !IsStructureDraft(item)) return GuardDerivedSave(item);
            EnsureEditingCopyCanSave(item);
            var seal = GuardDerivedStored(item, true);
            var live = DerivedProjection(item);
            if (IsStructureDraft(item))
            {
                if (live.treeHash == item.contentHash) return live.treeHash;
                if (!structure) throw new InvalidDataException("脚本路径引用修正请使用结构迁移，其他修改须先封存。");
                var storedDraft = GetTemplateAssetsPath(item.id);
                CheckReferenceUpdate(EmberTemplateBaseline.Capture(storedDraft, item), live);
                VerifyStructure(item, seal, StructureComparison(live), Application.dataPath, storedDraft);
                return live.treeHash;
            }
            if (item.contentHash != item.versionedContentHash)
                throw new InvalidDataException("请先处理已有未封存草稿，再执行结构迁移。");
            var source = GetTemplateAssetsPath(item.id);
            var stored = EmberTemplateBaseline.Capture(source, item);
            seal ??= EmberTemplateBaseline.ReadSeal(Path.GetDirectoryName(source), out _);
            RequireDerivedSeal(item, seal, stored, null);
            VerifyStructure(item, seal, StructureComparison(live), Application.dataPath, source);
            return live.treeHash;
        }

        internal static void CheckReferenceUpdate(EmberTemplateBaselineManifest stored, EmberTemplateBaselineManifest live)
        {
            var previous = stored.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            if (live.files.Count != previous.Count ||
                !stored.directories.OrderBy(x => x).SequenceEqual(live.directories.OrderBy(x => x)))
                throw new InvalidDataException("路径修正不得改变目录或增删文件。");
            foreach (var f in live.files)
            {
                if (!previous.TryGetValue(f.path, out var prior) || prior.guid != f.guid ||
                    prior.hash != f.hash && f.path != DEFAULTS_FILE &&
                    !f.path.StartsWith("Game/Documentation/", StringComparison.Ordinal))
                    throw new InvalidDataException("路径修正不得更改其他文件：" + f.path);
            }
        }

        // 校验要还原旧路径与哈希，提交必须始终使用还原前的候选树。
        internal static EmberTemplateBaselineManifest StructureComparison(EmberTemplateBaselineManifest live) =>
            new EmberTemplateBaselineManifest
            {
                templateId = live.templateId, templateVersion = live.templateVersion,
                hashVersion = live.hashVersion, treeHash = live.treeHash,
                directories = live.directories.ToList(),
                files = live.files.Select(f => new EmberTemplateBaselineFile
                    { path = f.path, guid = f.guid, hash = f.hash, size = f.size }).ToList()
            };

        // 只在本次捕获的清单上反演变化。旧封存、磁盘内容和父指针均保持原样。
        internal static void VerifyStructure(TemplateInfo item, EmberTemplateBaselineManifest seal,
            EmberTemplateBaselineManifest actual, string root, string originalRoot = null)
        {
            if (seal == null || seal.treeHash != item.versionedContentHash ||
                seal.hashVersion != EmberContentHash.CurrentVersion ||
                EmberTemplateBaseline.ComputeManifestTree(seal, seal.hashVersion) != seal.treeHash)
                throw new InvalidDataException("结构迁移缺少有效封存。");
            VerifyMaintenanceDeclaration(item);
            EmberSceneMigration.CheckRetainedSource(root, item, item);
            CheckDerivedSource(root, item);
            var old = seal.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            var scripts = actual.files.Where(f => f.path.EndsWith(".cs", StringComparison.Ordinal))
                .ToDictionary(f => f, f => f.path);
            EmberModuleMigration.Restore(seal, actual, root);
            var moved = scripts.Where(p => p.Key.path != p.Value).Select(p => p.Value).ToArray();
            foreach (var f in actual.files)
            {
                if (!old.TryGetValue(f.path, out var prior) || prior.guid != f.guid)
                    throw new InvalidDataException("结构迁移出现未授权路径或 GUID：" + f.path);
                if (prior.hash == f.hash) continue;
                var file = Path.Combine(root, f.path);
                // 二次保存只能修正本次迁移的路径引用，不能借机撤回移动、场景标识或改动脚本。
                if (f.path.StartsWith("Game/Documentation/", StringComparison.Ordinal) &&
                    (f.path.EndsWith(".md", StringComparison.Ordinal) ||
                     f.path.StartsWith("Game/Documentation/TemplateSkills/", StringComparison.Ordinal) &&
                     Path.GetFileName(f.path).StartsWith("test_", StringComparison.Ordinal) &&
                     f.path.EndsWith(".py", StringComparison.Ordinal)))
                {
                    var bytes = File.ReadAllBytes(file);
                    if (EmberContentHash.ComputeFile(f.path, bytes, seal.hashVersion) != f.hash)
                        throw new InvalidDataException("文档内容已变化：" + f.path);
                    var original = RestoreScriptReferences(bytes, moved, f.path.EndsWith(".py", StringComparison.Ordinal));
                    f.hash = EmberContentHash.ComputeFile(f.path, original, seal.hashVersion);
                }
                else if (f.path.StartsWith("Game/Scenes/", StringComparison.Ordinal) &&
                    f.path.EndsWith(".unity", StringComparison.Ordinal))
                {
                    var bytes = File.ReadAllBytes(file);
                    if (EmberContentHash.ComputeFile(f.path, bytes, seal.hashVersion) != f.hash)
                        throw new InvalidDataException("场景投影与原件不符：" + f.path);
                    f.hash = EmberContentHash.ComputeFile(f.path, EmberHierarchyMigration.Original(bytes), seal.hashVersion);
                }
                else if (f.path == DEFAULTS_FILE && (originalRoot != null || IsStructureDraft(item)))
                {
                    var oldBytes = IsStructureDraft(item) && !string.IsNullOrEmpty(item.structureDefaultsSource)
                        ? Convert.FromBase64String(item.structureDefaultsSource)
                        : originalRoot != null ? File.ReadAllBytes(Path.Combine(originalRoot, f.path)) : Array.Empty<byte>();
                    if (EmberContentHash.ComputeFile(f.path, oldBytes, seal.hashVersion) != prior.hash)
                        throw new InvalidDataException("原扩展组合与封存不匹配。");
                    var before = JsonUtility.FromJson<EmberExtensionProject.Configuration>(
                        System.Text.Encoding.UTF8.GetString(oldBytes).TrimStart('\uFEFF'));
                    var signed = JsonUtility.FromJson<EmberExtensionProject.Configuration>(File.ReadAllText(file));
                    if (originalRoot != null) CheckSignedDefaults(root, item);
                    if (before.ownerTemplateId != item.id || signed.ownerTemplateId != item.id ||
                        signed.ownerTemplateVersion != item.version || signed.schemaVersion != before.schemaVersion ||
                        !before.enabled.SequenceEqual(signed.enabled) ||
                        !before.bindings.Select(x => (x.id, x.contractVersion)).SequenceEqual(
                            signed.bindings.Select(x => (x.id, x.contractVersion))) ||
                        !DefaultsBytes(signed).SequenceEqual(File.ReadAllBytes(file)))
                        throw new InvalidDataException("仅允许原有作者组合重新签收。");
                    f.hash = prior.hash;
                }
                if (f.hash != prior.hash)
                    throw new InvalidDataException("结构迁移不能修改原文件内容：" + f.path);
            }
            actual.files.Sort((a,b) => string.CompareOrdinal(a.path,b.path));
            actual.directories.Sort(StringComparer.Ordinal);
            actual.treeHash = EmberTemplateBaseline.ComputeManifestTree(actual, actual.hashVersion);
            var baseline = EmberTemplateInheritanceEngine.Clone(item);
            baseline.contentHash = item.versionedContentHash;
            RequireDerivedSeal(baseline, seal, actual, null);
        }

        // 仅反演已验证移动产生的目录前缀。调用方仍要求还原后的整个文件匹配旧封存。
        internal static byte[] RestoreScriptReferences(byte[] bytes, string[] moved, bool testScript)
        {
            var utf8 = new System.Text.UTF8Encoding(false, true);
            var text = utf8.GetString(bytes);
            foreach (var path in moved)
            {
                var name = Path.GetFileName(path);
                var folder = path.Substring(0, path.LastIndexOf('/'));
                var module = folder.Substring(0, folder.LastIndexOf('/'));
                if (testScript)
                {
                    var literal = "'Assets/" + path + "'";
                    if (!text.Contains(literal)) continue;
                    text = text.Replace(literal, "'Assets/" + module + "/" + name + "'")
                        .Replace("'Assets/" + folder + "').mkdir(parents=True)",
                            "'Assets/" + module + "').mkdir(parents=True)");
                }
                else
                {
                    var suffix = path.Substring(module.Length + 1);
                    text = text.Replace(suffix, name);
                }
            }
            return utf8.GetBytes(text);
        }

        static EmberTemplateBaselineManifest ReadStructureDraft(TemplateInfo item, string root)
        {
            EnsureStoredContentMatchesMetadata(item, root, "读取结构草稿");
            var seal = EmberTemplateBaseline.ReadSeal(Path.GetDirectoryName(root), out _);
            VerifyStructure(item, seal, EmberTemplateBaseline.Capture(root, item), root);
            return seal;
        }

        static bool KeepHierarchyRules(byte[] bytes)
        {
            if (!System.Text.Encoding.UTF8.GetString(bytes).Contains("848a85510b808ee4994e553f35ca73bd")) return false;
            EmberHierarchyMigration.Original(bytes);
            return true;
        }
    }
}
