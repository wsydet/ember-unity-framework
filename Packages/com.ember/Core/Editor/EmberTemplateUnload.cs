// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Scene = UnityEngine.SceneManagement.Scene;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;

namespace Ember.Core.Editor
{
    /// <summary>只接受可由正式快照逐字节重建的编辑副本。所有根和根的 sidecar 均保留。</summary>
    internal sealed class EmberTemplateUnload
    {
        #region 内部参数
        private const string RECORD = EmberProjectSetup.EditingRecordPath;
        private const string HISTORY = EmberProjectSetup.DeployedRecordsPath;
        private const string STATE = ".agents/ember-ai-skills.json";
        private const string GLOBAL = "ProjectSettings/EditorBuildSettings.asset";
        private const string REGISTRY = "ProjectSettings/EmberBuildScenes.asset";
        internal const string EMPTY_HANDLE = "Ember.Unload.EmptyHandle";
        private readonly EmberOperationResult _result;
        private readonly List<string> _protected = new();
        private readonly Dictionary<string, string> _inputs = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _guids = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _owned = new();
        private readonly HashSet<string> _parsed = new(StringComparer.Ordinal);
        private readonly Dictionary<string, byte[]> _restore = new(StringComparer.Ordinal);
        private EditingTemplateRecord _editing;
        private string _incomingFolderGuid;
        private string _skillState, _source, _registry, _global;
        private TemplateInfo _info;
        private string Root => _result.projectRoot;
        private string At(string path) => EmberTemplateRawTree.At(Root, path);
        internal static bool EmptySource => EmberProjectOperationService.IsSource(false) &&
            !File.Exists(RECORD) && !File.Exists(EmberBuildSceneRegistry.DefaultPath);

        [Serializable] private sealed class Details
        {
            public string[] preserved;
            public string protectedDamage;
            public string inputProof;
            public int files, directories;
        }

        [Serializable] private sealed class History
        {
            public string activeTemplateId;
            public Legacy[] records;
            [Serializable] internal sealed class Legacy
            {
                public string templateId, version, frameworkVersion, deployedAt;
            }
        }

#if UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME creation, access, write;
            public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle,
            out FileInformation information);
#endif
        #endregion

        #region 外部方法
        internal EmberTemplateUnload(EmberOperationResult result) => _result = result;

        internal static void ValidateRequest(EmberOperationRequest request)
        {
            if (request.targetIds?.Length != 1 || !Regex.IsMatch(request.targetIds[0] ?? "", @"\A[a-z0-9][a-z0-9._-]*\z") ||
                JsonUtility.ToJson(request.parameters) != JsonUtility.ToJson(new EmberOperationParameters()))
                throw new ArgumentException("卸载只接受一个正式模板 ID，不接受覆盖、场景或保护路径参数。");
            var auth = request.authorization;
            if (auth != null && !string.IsNullOrEmpty(auth.source) && (auth.actions?.Length != 1 || auth.actions[0] != "unload" ||
                auth.targetIds?.Length != 1 || auth.targetIds[0] != request.targetIds[0] || auth.backupSkillIds?.Length > 0))
                throw new ArgumentException("卸载须单独授权当前模板。");
        }

        // 首次加入维护仓库的 9696f6e7c7eebf8a44240593f5034e8451f677a4，完整原件含 GUID 和导入配置。
        internal const string LEGACY_META = "F:158:979A1E1B846117568FBE108CBF6C04409F436975AF0991730F128734ECF54C23";

        [Serializable] private sealed class LegacyEditing
        {
            public string templateId, templateVersion, contentHash, loadedAt;
        }

        internal static bool HasMetaProof(EditingTemplateRecord record, string actual)
        {
            if (record == null || string.IsNullOrEmpty(actual)) return false;
            if (string.IsNullOrEmpty(record.editingGeneration) && string.IsNullOrEmpty(record.editingMetaHash))
                return actual == LEGACY_META;
            return Guid.TryParseExact(record.editingGeneration, "N", out _) && record.editingMetaHash == actual;
        }

        internal long ScanMs { get; private set; }
        internal long DependenciesMs { get; private set; }
        internal long GuidMs { get; private set; }
        internal long UnityDependenciesMs => DependenciesMs - GuidMs;

        internal IEnumerable<string> Preview(List<string> blockers, List<EmberOperationDifference> changes, bool incremental)
        {
            EmberTemplateTransaction.ValidatePathLinks(At(RECORD));
            EmberTemplateTransaction.ValidatePathLinks(At(HISTORY));
            if (F.Exists(At(HISTORY)))
            {
                string json = F.ReadAllText(At(HISTORY)).Replace("\r\n", "\n").TrimEnd('\n');
                var legacy = JsonUtility.FromJson<History>(json);
                var row = legacy?.records?.Length == 1 ? legacy.records[0] : null;
                if (row == null || legacy.activeTemplateId != row.templateId ||
                    !Version.TryParse(row.version, out _) || !Version.TryParse(row.frameworkVersion, out _) ||
                    !DateTime.TryParse(row.deployedAt, out _) || JsonUtility.ToJson(legacy, true) != json ||
                    !EmberProjectSetup.GetTemplates().Any(t => t.id == row.templateId) || !F.Exists(At(HISTORY + ".meta")))
                    throw new InvalidDataException("部署身份或历史记录有歧义，保留 " + HISTORY);

            }
            if (!F.Exists(At(RECORD)))
            {
                var shared = PipelineDependencies();
                foreach (string dir in EmberProjectSetup.BusinessDirectories)
                {
                    string path = At("Assets/" + dir);
                    EmberTemplateTransaction.ValidateDirectorySafety(path);
                    if (F.Exists(path) || D.Exists(path) && EmberTemplateRawTree.Paths(path).Any(p => p != "" && !shared.Contains("Assets/" + dir + "/" + p))) blockers.Add(path);
                }
                if (D.Exists(At(RECORD)) || F.Exists(At(RECORD + ".meta")) || EmberSceneModeService.Declared ||
                    EmberAISkillInstaller.HasTemplateSkillOwnership(Root) ||
                    EditorBuildSettings.globalScenes.Any(s => EmberSceneMigration.ManagedScene(s.path)))
                    blockers.Add("无编辑身份但有残留登记，请核对 " + RECORD);
                yield break;
            }

            string id = _result.targetIds.Single();
            _source = EmberProjectSetup.GetTemplateAssetsPath(id);
            _info = EmberProjectSetup.GetTemplates().Single(t => t.id == id);
            string jsonRecord = F.ReadAllText(At(RECORD));
            var edit = JsonUtility.FromJson<EditingTemplateRecord>(jsonRecord);
            _editing = edit;
            if (edit == null || edit.templateId != id || edit.templateVersion != _info.version ||
                string.IsNullOrEmpty(edit.contentHash) || edit.contentHash != _info.contentHash ||
                !DateTime.TryParse(edit.loadedAt, out _) ||
                EmberProjectSetup.ValidateTemplateGraph().Any(issue => issue.TemplateId == id))
                throw new InvalidDataException("编辑记录与正式快照不匹配 " + RECORD);
            EmberTemplateTransaction.ValidatePathLinks(At(RECORD + ".meta"));
            if (!HasMetaProof(edit, EmberTemplateRawTree.FileValue(At(RECORD + ".meta"))))
                blockers.Add("缺少正式加载代次或原始 meta 不符，禁止补签 " + RECORD + ".meta");
            else if (jsonRecord != JsonUtility.ToJson(edit, true) && (!string.IsNullOrEmpty(edit.editingGeneration) ||
                jsonRecord != JsonUtility.ToJson(JsonUtility.FromJson<LegacyEditing>(jsonRecord), true)))
                blockers.Add("编辑记录存在未知字段或格式变化 " + RECORD);
            _result.identities = new[] { jsonRecord, JsonUtility.ToJson(_info) };
            _result.scenePlan = EmberProjectLoadSceneLifecycle.Capture(Root);
            _result.sceneEpoch = EmberProjectLoadSceneLifecycle.Epoch;
            _result.sceneSession = EmberProjectLoadSceneLifecycle.Session;
            foreach (var scene in _result.scenePlan)
                if (scene.dirty || !scene.valid || string.IsNullOrEmpty(scene.path)) blockers.Add("场景待处理 " + scene.path);
            if (EmberProjectLoadSceneLifecycle.PrefabPath != null) blockers.Add("请先退出 Prefab 编辑");
            if (EditorSceneManager.playModeStartScene && EmberSceneMigration.ManagedScene(
                AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene))) blockers.Add("playModeStartScene 仍引用模板场景");
            _registry = JsonUtility.ToJson(EmberBuildSceneDeclarations.instance);
            _global = EmberBuildSceneRegistry.GlobalSceneFingerprint();
            try
            {
                var restored = EmberBuildSceneRegistry.CheckUnload(id);
                _result.targetScenes = restored.Select(row => new EmberOperationScene
                    { path = row.path, guid = row.guid.ToString(), active = row.enabled }).ToArray();
            }
            catch (Exception error) { blockers.Add(error.Message); }
            var timer = System.Diagnostics.Stopwatch.StartNew();
            if (incremental)
            {
                EmberTemplateLoadProgress.Report("扫描卸载文件与保留项引用");
                var scan = Task.Run(() => Scan(blockers, changes));
                while (!scan.IsCompleted) yield return null;
                scan.GetAwaiter().GetResult();
            }
            else Scan(blockers, changes);
            ScanMs = timer.ElapsedMilliseconds;
            timer.Restart();
            EmberTemplateLoadProgress.Report("复核 GUID 索引");
            foreach (var pair in _guids)
                if (AssetDatabase.GUIDToAssetPath(pair.Key) != pair.Value || AssetDatabase.AssetPathToGUID(pair.Value) != pair.Key)
                    blockers.Add("项目索引 GUID 冲突 " + pair.Value);
            GuidMs = timer.ElapsedMilliseconds;
            EmberTemplateLoadProgress.Report("复核 Unity 依赖索引");
            CheckUnityDependencies(blockers);
            DependenciesMs = timer.ElapsedMilliseconds;
            _result.detailJson = JsonUtility.ToJson(new Details
            {
                preserved = _protected.ToArray(),
                protectedDamage = _parsed.Contains(EmberLightingReferences.Falcon)
                    ? "Falcon 对象区损坏，原件受保护。仅核验完整外部引用表，未加载对象。" : "",
                files = changes.Count(c => c.kind == "remove_file"),
                directories = changes.Count(c => c.kind == "remove_empty_directory"),
                inputProof = EmberProjectOperationJournal.Digest(_registry + _global +
                    string.Join("\n", _inputs.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "\t" + p.Value)))
            });
        }
        #endregion

        #region 内部方法
        private static string Identity(string path)
        {
            using var stream = F.OpenRead(path);
            return Identity(path, stream);
        }

        private static string Identity(string path, FileStream stream)
        {
#if UNITY_EDITOR_WIN
            return Identity(path, stream.SafeFileHandle);
#else
            throw new IOException("硬链接或无法确认文件身份 " + path);
#endif
        }

#if UNITY_EDITOR_WIN
        private static string Identity(string path, Microsoft.Win32.SafeHandles.SafeFileHandle handle)
        {
            if (GetFileInformationByHandle(handle, out var info) && info.links == 1)
                return $"{info.volume}:{info.indexHigh}:{info.indexLow}:{info.write.dwHighDateTime}:{info.write.dwLowDateTime}";
            throw new IOException("硬链接或无法确认文件身份 " + path);
        }
#endif

        internal static void Compare(string prefix, IDictionary<string, string> source, IDictionary<string, string> local,
            List<string> blockers)
        {
            foreach (var key in source.Keys.Union(local.Keys, StringComparer.Ordinal))
            {
                string path = prefix + "/" + key;
                if (!source.TryGetValue(key, out string expected)) blockers.Add("额外项 " + path);
                else if (!local.TryGetValue(key, out string actual)) blockers.Add("缺失 " + path);
                else if (actual != expected) blockers.Add("内容或类型变化 " + path);
            }
        }

        private void Track(string path, string value)
        {
            string full = At(path);
            EmberTemplateTransaction.ValidatePathLinks(full);
            _inputs.Add(path, value == "D" ? value : value + "|" + Identity(full));
        }

        private void Add(string path, string value, List<EmberOperationDifference> changes, string kind = null)
        {
            Track(path, value);
            string guid = null;
            if (path.StartsWith("Assets/", StringComparison.Ordinal) && path.EndsWith(".meta", StringComparison.Ordinal))
            {
                guid = EmberProjectSetup.ReadAssetGuid(At(path));
                if (string.IsNullOrEmpty(guid) || !_guids.TryAdd(guid, path.Substring(0, path.Length - 5)))
                    throw new IOException("GUID 无效或重复 " + path);
            }
            changes.Add(new EmberOperationDifference { path = path, oldHash = value, oldGuid = guid,
                kind = kind ?? (value == "D" ? "remove_empty_directory" : "remove_file") });
        }

        private void Preserve(string path)
        {
            EmberTemplateTransaction.ValidatePathLinks(At(path));
            _protected.Add(path);
            if (F.Exists(At(path))) Track(path, EmberTemplateRawTree.FileValue(At(path)));
            else if (D.Exists(At(path))) Track(path, "D");
            else _inputs.Add(path, "absent");
        }

        private void Scan(List<string> blockers, List<EmberOperationDifference> changes)
        {
            EmberTemplateTransaction.ValidateDirectorySafety(At("Assets"));
            EmberTemplateTransaction.ValidateDirectorySafety(At(".agents"));
            EmberTemplateTransaction.ValidateDirectorySafety(At("ProjectSettings"));
            if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(_source, out var live, out var problem) ||
                live != _info.contentHash) throw new InvalidDataException("快照哈希或元数据不匹配 " + _source + " " + problem);
            Preserve("Packages/com.ember/Templates~/" + _info.id + "/template.json");
            Preserve(HISTORY);
            Preserve(HISTORY + ".meta");
            foreach (string dir in EmberProjectSetup.BusinessDirectories)
            {
                string path = "Assets/" + dir;
                var expected = EmberTemplateRawTree.Capture(EmberTemplateRawTree.At(_source, dir)).Nodes;
                var actual = EmberTemplateRawTree.Capture(At(path)).Nodes;
                expected.Remove("");
                actual.Remove("");
                Compare(path, expected, actual, blockers);
                foreach (var pair in actual)
                    if (expected.TryGetValue(pair.Key, out var value) && value == pair.Value)
                        Add(path + "/" + pair.Key, pair.Value, changes);
            }
            foreach (string dir in EmberProjectSetup.BusinessDirectories.Concat(new[] { "Ember", "Editor" }))
            {
                string path = "Assets/" + dir;
                Preserve(path);
                Preserve(path + ".meta");
                if (F.Exists(At(path)) || D.Exists(At(path + ".meta")) || D.Exists(At(path)) != F.Exists(At(path + ".meta")))
                    blockers.Add("根目录及 sidecar 不配对 " + path);
                else if (D.Exists(At(path))) _guids.Add(EmberProjectSetup.ReadAssetGuid(At(path + ".meta")), path);
            }
            Preserve(".agents/skills/catalog.json");
            _skillState = EmberAISkillInstaller.PreviewEditingSkillRemoval(Root, _info.id, _info.version, _info.contentHash,
                out var managed, out var protectedCopies);
            foreach (string name in protectedCopies)
            {
                string path = ".agents/skills/" + name;
                _protected.Add(path);
                foreach (var node in EmberTemplateRawTree.Capture(At(path)).Nodes)
                    Track(node.Key == "" ? path : path + "/" + node.Key, node.Value);
            }
            foreach (string name in managed)
            {
                string path = ".agents/skills/" + name;
                _owned.Add(path);
                foreach (var node in EmberTemplateRawTree.Capture(At(path)).Nodes)
                    Add(node.Key == "" ? path : path + "/" + node.Key, node.Value, changes);
            }
            if (_skillState != null) Add(STATE, EmberTemplateRawTree.FileValue(At(STATE)), changes, "update_skills");
            else Preserve(STATE);
            Add(GLOBAL, EmberTemplateRawTree.FileValue(At(GLOBAL)), changes, "restore_registration");
            Add(REGISTRY, EmberTemplateRawTree.FileValue(At(REGISTRY)), changes, "restore_registration");
            if (!Regex.IsMatch(F.ReadAllText(At(RECORD + ".meta")).Replace("\r\n", "\n"),
                @"\AfileFormatVersion: 2\nguid: [0-9a-f]{32}\nTextScriptImporter:\n  externalObjects: \{\}\n  userData: *\n  assetBundleName: *\n  assetBundleVariant: *\n?\z"))
                blockers.Add("编辑记录导入设置有变化 " + RECORD + ".meta");
            Add(RECORD + ".meta", EmberTemplateRawTree.FileValue(At(RECORD + ".meta")), changes);
            Add(RECORD, EmberTemplateRawTree.FileValue(At(RECORD)), changes);
            var shared = PipelineDependencies();
            foreach (var path in shared)
                if (_inputs.ContainsKey(path)) _protected.Add(path);
            changes.RemoveAll(c => shared.Contains(c.path));
            void Restore(string path, string encoded)
            {
                byte[] before = EmberUnloadShared.RestoreBytes(Root, path, encoded);
                if (before == null || F.ReadAllBytes(At(path)).SequenceEqual(before)) return;
                if (!_protected.Contains(path)) throw new IOException("公共路径失去依据 " + path);
                if (path == EmberUnloadShared.FONT_META) PrepareFolderChange(before);
                _restore.Add(path, before);
                changes.Add(new EmberOperationDifference { path = path, kind = "restore_shared",
                    oldHash = EmberTemplateRawTree.FileValue(At(path)), incomingHash = EmberProjectOperationJournal.Digest(encoded) });
            }
            Restore(EmberUnloadShared.PIPELINE, _editing.pipelineBefore);
            Restore(EmberUnloadShared.FONT_META, _editing.fontFolderBefore);
            CheckReferences(blockers);
        }

        // 图形与质量设置是项目级引用。保留管线、渲染器、依赖和对应目录，不生成空引用。
        private HashSet<string> PipelineDependencies()
        {
            var retained = new HashSet<string>(StringComparer.Ordinal);
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in EmberProjectSetup.BusinessDirectories)
            {
                string root = At("Assets/" + dir);
                EmberTemplateTransaction.ValidateDirectorySafety(root);
                if (!D.Exists(root)) continue;
                foreach (string meta in D.GetFiles(root, "*.asset.meta", SearchOption.AllDirectories))
                {
                    string guid = EmberProjectSetup.ReadAssetGuid(meta);
                    if (guid != null) ids.Add(guid, meta.Substring(Root.Length + 1, meta.Length - Root.Length - 6).Replace('\\', '/'));
                }
            }
            var queue = new Queue<string>(new[] { "ProjectSettings/GraphicsSettings.asset", "ProjectSettings/QualitySettings.asset" });
            while (queue.Count > 0)
            {
                string file = At(queue.Dequeue());
                EmberTemplateTransaction.ValidatePathLinks(file);
                foreach (Match match in Regex.Matches(F.ReadAllText(file), @"(?i)\bguid:\s*([a-f0-9]{32})\b"))
                {
                    if (!ids.TryGetValue(match.Groups[1].Value, out var target) || retained.Contains(target)) continue;
                    if (!target.StartsWith("Assets/Settings/", StringComparison.Ordinal) &&
                        !target.StartsWith("Assets/GameResource/Settings/", StringComparison.Ordinal)) continue;
                    queue.Enqueue(target);
                    while (!EmberProjectSetup.BusinessDirectories.Any(dir => "Assets/" + dir == target))
                    {
                        retained.Add(target);
                        retained.Add(target + ".meta");
                        target = target.Substring(0, target.LastIndexOf('/'));
                    }
                }
            }
            EmberUnloadShared.IncludeFonts(Root, retained);
            return retained;
        }

        internal static string FolderGuid(byte[] bytes)
        {
            string text = new UTF8Encoding(false, true).GetString(bytes);
            var matches = Regex.Matches(text, @"(?m)^guid: ([a-f0-9]{32})\r?$");
            if (matches.Count != 1 || !Regex.IsMatch(text, @"(?m)^folderAsset: yes\r?$"))
                throw new InvalidDataException("公共字体目录 meta 身份无效");
            return matches[0].Groups[1].Value;
        }

        internal static void RequireAvailableGuid(string guid, string owner)
        {
            if (!string.IsNullOrEmpty(owner)) throw new IOException("字体目录 GUID 已占用 " + guid + " / " + owner);
        }

        private void PrepareFolderChange(byte[] incoming)
        {
            string full = At(EmberUnloadShared.FONT_META);
            EmberTemplateTransaction.ValidatePathLinks(full);
            string current = FolderGuid(F.ReadAllBytes(full));
            string next = FolderGuid(incoming);
            if (current == next) return;
            _guids.TryGetValue(next, out var owner);
            RequireAvailableGuid(next, owner);
            _incomingFolderGuid = next;
            _guids[current] = EmberUnloadShared.FONT_ROOT;
        }

        internal static bool NeedsFolderCreation(bool directory, bool meta, bool wrongType)
        {
            if (wrongType || directory != meta)
                throw new IOException("公共字体目录与 meta 缺失或类型不符 " + EmberUnloadShared.FONT_META);
            return !directory;
        }

        internal static void CheckNewFolderGuid(string guid, string indexedOwner, IEnumerable<string> metadata)
        {
            RequireAvailableGuid(guid, indexedOwner);
            foreach (string path in metadata)
                if (EmberProjectSetup.ReadAssetGuid(path) == guid) RequireAvailableGuid(guid, path);
        }

        internal static void CheckLoadFolder(string project, string assets)
        {
            string current = EmberTemplateRawTree.At(project, EmberUnloadShared.FONT_META);
            string incoming = EmberTemplateRawTree.At(assets, EmberUnloadShared.FONT_META.Substring(7));
            EmberTemplateTransaction.ValidatePathLinks(current);
            EmberTemplateTransaction.ValidatePathLinks(incoming);
            string folder = EmberTemplateRawTree.At(project, EmberUnloadShared.FONT_ROOT);
            EmberTemplateTransaction.ValidatePathLinks(folder);
            bool create = NeedsFolderCreation(D.Exists(folder), F.Exists(current), F.Exists(folder) || D.Exists(current));
            if (!F.Exists(incoming)) throw new IOException("模板缺失公共字体目录 meta " + incoming);
            if (create)
            {
                string guid = FolderGuid(F.ReadAllBytes(incoming));
                if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(EmberUnloadShared.FONT_ROOT)))
                    throw new IOException("字体目录索引尚未清理 " + EmberUnloadShared.FONT_ROOT);
                foreach (string relative in new[] { "Assets", "Packages/com.ember" })
                {
                    string root = EmberTemplateRawTree.At(project, relative);
                    EmberTemplateTransaction.ValidateDirectorySafety(root);
                    CheckNewFolderGuid(guid, AssetDatabase.GUIDToAssetPath(guid),
                        D.GetFiles(root, "*.meta", SearchOption.AllDirectories)
                            .Where(path => relative == "Assets" || !path.Replace('\\', '/').Contains("~/")));
                }
                return;
            }
            var inspection = new EmberTemplateUnload(new EmberOperationResult { projectRoot = project });
            inspection.PrepareFolderChange(F.ReadAllBytes(incoming));
            if (inspection._incomingFolderGuid == null) return;
            var blockers = new List<string>();
            inspection.CheckReferences(blockers);
            inspection.CheckUnityDependencies(blockers);
            if (blockers.Count != 0) throw new IOException(string.Join("\n", blockers));
        }

        private HashSet<string> RemovalPaths()
        {
            var removed = new HashSet<string>(_inputs.Keys.Where(p =>
                p.StartsWith("Assets/", StringComparison.Ordinal) && !_protected.Contains(p)), StringComparer.Ordinal);
            // 目录仍在原位，但旧 GUID 不再有效，须像删除目标一样检查全部保留引用。
            if (_incomingFolderGuid != null) removed.Add(EmberUnloadShared.FONT_ROOT);
            return removed;
        }

        internal static bool ReferencesRetiredGuid(string guid, IDictionary<string, string> owners, ISet<string> removed)
            => owners.TryGetValue(guid, out var path) && removed.Contains(path);

        private void CheckUnityDependencies(List<string> blockers)
        {
            if (_parsed.Contains(EmberLightingReferences.Falcon) &&
                (AssetDatabase.GUIDToAssetPath(EmberLightingReferences.SceneGuid) != EmberLightingReferences.Scene ||
                 AssetDatabase.AssetPathToGUID(EmberLightingReferences.Scene) != EmberLightingReferences.SceneGuid))
                blockers.Add("Falcon 外部场景 GUID 索引不符");
            if (_incomingFolderGuid != null)
            {
                string owner = AssetDatabase.GUIDToAssetPath(_incomingFolderGuid);
                RequireAvailableGuid(_incomingFolderGuid, owner);
                if (!_guids.TryGetValue(AssetDatabase.AssetPathToGUID(EmberUnloadShared.FONT_ROOT), out var path) ||
                    path != EmberUnloadShared.FONT_ROOT) blockers.Add("字体目录 GUID 索引不符");
            }
            var removed = RemovalPaths();
            var paths = AssetDatabase.GetAllAssetPaths().Where(p =>
                (p.StartsWith("Assets/", StringComparison.Ordinal) || p.StartsWith("Packages/", StringComparison.Ordinal))
                && !removed.Contains(p) && !_parsed.Contains(p) && p != EmberLightingReferences.Falcon
                && !AssetDatabase.IsValidFolder(p)).ToArray();
            void Observe(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    blockers.Add("Unity 未完成依赖核验 " + message);
            }
            Application.logMessageReceived += Observe;
            try
            {
                const int batchSize = 2048;
                for (int index = 0; index < paths.Length; index += batchSize)
                {
                    var batch = new string[Math.Min(batchSize, paths.Length - index)];
                    Array.Copy(paths, index, batch, 0, batch.Length);
                    if (!AssetDatabase.GetDependencies(batch, false).Any(removed.Contains)) continue;
                    foreach (string path in batch)
                    foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                        if (removed.Contains(dependency)) blockers.Add("Unity 依赖 " + path + " → " + dependency);
                }
            }
            finally { Application.logMessageReceived -= Observe; }
        }

        internal static string[] AssemblyReferences(string json, bool definition)
        {
            var data = Ember.Basic.LitJson.JsonMapper.ToObject(json);
            if (!data.IsObject) throw new InvalidDataException("程序集文件格式错误");
            if (!definition) return new[] { (string)data["reference"] };
            if (!data.ContainsKey("references")) return Array.Empty<string>();
            var array = data["references"];
            if (!array.IsArray) throw new InvalidDataException("程序集引用格式错误");
            return Enumerable.Range(0, array.Count).Select(i => (string)array[i]).ToArray();
        }

        private void CheckReferences(List<string> blockers)
        {
            _parsed.Clear();
            const string falcon = EmberLightingReferences.Falcon;
            const string scene = EmberLightingReferences.Scene;
            const string sceneGuid = EmberLightingReferences.SceneGuid;
            bool hasFalcon = F.Exists(At(falcon));
            string[] proof = { falcon, falcon + ".meta", scene + ".meta" };
            if (hasFalcon)
            {
                foreach (string input in proof)
                {
                    if (!F.Exists(At(input))) throw new IOException("缺少 Falcon 依据 " + input);
                    if (!_inputs.ContainsKey(input)) Preserve(input);
                    else Verify(input, At(input));
                }
                if (!F.Exists(At(scene)) || EmberProjectSetup.ReadAssetGuid(At(scene + ".meta")) != sceneGuid)
                    blockers.Add("Falcon 外部场景或其 GUID 不符");
            }
            EmberTemplateTransaction.ValidateDirectorySafety(At("Assets"));
            EmberTemplateTransaction.ValidateDirectorySafety(At("ProjectSettings"));
            var removed = RemovalPaths();
            var assemblies = removed.Where(p => p.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase))
                .Select(p => (string)Ember.Basic.LitJson.JsonMapper.ToObject(F.ReadAllText(At(p)))["name"])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var references = new Regex(@"(?i)\bguid:\s*([a-f0-9]{32})\b");
            foreach (string folder in new[] { "Assets", "ProjectSettings", "Packages/com.ember" })
            {
                var files = D.GetFiles(At(folder), "*", SearchOption.AllDirectories);
                const int batchSize = 128;
                var batches = EmberTemplateTransaction.ReadOrdered((files.Length + batchSize - 1) / batchSize, index =>
                {
                    var issues = new List<string>();
                    var parsed = new List<string>();
                    int end = Math.Min(files.Length, (index + 1) * batchSize);
                    for (int i = index * batchSize; i < end; i++) Inspect(folder, files[i], issues, parsed);
                    return (issues, parsed);
                });
                foreach (var batch in batches)
                {
                    blockers.AddRange(batch.issues);
                    _parsed.UnionWith(batch.parsed);
                }
            }

            void Inspect(string folder, string file, List<string> issues, List<string> parsed)
            {
                string path = file.Substring(Root.Length + 1).Replace('\\', '/');
                if (path == falcon)
                {
                    parsed.Add(path);
                    EmberLightingReferences.CheckFalcon(F.ReadAllBytes(file), _guids.ContainsKey(sceneGuid)
                        || _incomingFolderGuid == sceneGuid || removed.Contains(scene));
                    return;
                }
                if (_incomingFolderGuid != null && path == EmberUnloadShared.FONT_META) return;
                if (removed.Contains(path) || path == REGISTRY) return;
                if (folder == "Packages/com.ember" && (path.Contains("~/") ||
                    _incomingFolderGuid == null && !(hasFalcon && path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    && !Regex.IsMatch(path, @"(?i)\.(asmdef|asmref)$"))) return;
                // GUID 声明与保留项引用必须来自同一份文本。
                if (Regex.IsMatch(path, @"(?i)\.(png|jpe?g|bmp|gif|ttf|otf|wav|mp3|ogg|mp4|dll|pdb|fbx|psd|exr|tga|zip)$")) return;
                string text = EmberProjectSetup.ReadScanText(file);
                if (path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    string guid = EmberProjectSetup.ReadAssetGuidText(text);
                    if (hasFalcon && guid == sceneGuid && path != scene + ".meta")
                        issues.Add("Falcon 外部场景 GUID 重复 " + path);
                    if (_incomingFolderGuid != null && guid == _incomingFolderGuid)
                        issues.Add("待写入字体目录 GUID 冲突 " + path);
                    if (guid != null && _guids.TryGetValue(guid, out var asset) && asset + ".meta" != path)
                        issues.Add("GUID 冲突 " + path + " / " + asset);
                }
                if (path == GLOBAL)
                {
                    int config = text.IndexOf("  m_configObjects:", StringComparison.Ordinal);
                    if (config < 0) throw new InvalidDataException("无法定位全局配置 " + path);
                    text = text.Substring(config);
                }
                if (Regex.IsMatch(path, @"(?i)\.(asmdef|asmref)$"))
                {
                    lock (assemblies)
                        foreach (var name in AssemblyReferences(text, path.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase)))
                            if (assemblies.Contains(name)) issues.Add("程序集依赖 " + path + " → " + name);
                }
                if (text.IndexOf('\0') >= 0)
                {
                    int bundle = path.IndexOf(".framework/", StringComparison.Ordinal);
                    if (bundle >= 0)
                    {
                        string importer = At(path.Substring(0, bundle + ".framework".Length) + ".meta");
                        if (F.Exists(importer) && F.ReadAllLines(importer).Contains("PluginImporter:"))
                            return; // Apple 原生插件内部文件没有独立的 Unity 对象或导入记录。
                    }
                    if (folder == "ProjectSettings" || !F.Exists(file + ".meta") ||
                        F.ReadAllLines(file + ".meta").Contains("  mainObjectFileID: 0"))
                    {
                        // 未知或损坏的原生资产直接阻断，不交由 Unity 尝试加载。
                        parsed.Add(path);
                        try
                        {
                            var ids = EmberLightingReferences.Read(F.ReadAllBytes(file));
                            foreach (string guid in ids)
                                if (ReferencesRetiredGuid(guid, _guids, removed))
                                    issues.Add("二进制引用 " + path + " → " + _guids[guid]);
                        }
                        catch (Exception error) { issues.Add("无法核验二进制引用 " + path + " " + error.Message); }
                    }
                }
                foreach (Match match in references.Matches(text))
                    if (ReferencesRetiredGuid(match.Groups[1].Value, _guids, removed))
                        issues.Add("保留项引用模板 " + path + " → " + _guids[match.Groups[1].Value]);
            }
            if (hasFalcon != _parsed.Contains(falcon)) throw new IOException("Falcon 原件在扫描中变化");
            if (hasFalcon) foreach (string input in proof) Verify(input, At(input));
        }

        internal static string ReadInput(string full, bool expectedFile = false)
        {
#if UNITY_EDITOR_WIN
            if (expectedFile)
            {
                var bytes = F.ReadScanBytesWithoutLinks(full, Identity, out var identity);
                if (bytes != null) return EmberTemplateRawTree.BytesValue(bytes) + "|" + identity;
            }
#endif
            EmberTemplateTransaction.ValidatePathLinks(full);
            string value;
            if (F.Exists(full))
            {
                using var stream = F.OpenRead(full);
                value = EmberTemplateRawTree.StreamValue(stream) + "|" + Identity(full, stream);
            }
            else value = D.Exists(full) ? "D" : "absent";
            return value;
        }

        private string ReadExpected(string path, string full)
            => ReadInput(full, _inputs[path].StartsWith("F:", StringComparison.Ordinal));

        private void Verify(string path, string full) => VerifyValue(path, ReadExpected(path, full));

        private void VerifyValue(string path, string value)
        {
            if (_inputs[path] != value) throw new IOException("stale_preview:路径或文件身份变化 " + path);
        }

        private void VerifyRoots(bool after)
        {
            foreach (string dir in EmberProjectSetup.BusinessDirectories.Select(d => "Assets/" + d).Concat(_owned))
            {
                var wanted = _inputs.Keys.Where(p => p.StartsWith(dir + "/", StringComparison.Ordinal) &&
                    (!after || _protected.Contains(p))).ToHashSet(StringComparer.Ordinal);
                var actual = EmberTemplateRawTree.Paths(At(dir)).Where(p => p != "").Select(p => dir + "/" + p);
                if (!wanted.SetEquals(actual)) throw new IOException("目录拓扑变化 " + dir + " " + string.Join(", ", actual.Except(wanted)));
            }
        }

        private void VerifyBefore(Func<string[]> dirty)
        {
            if (!EmberProjectOperationService.IsSource() || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer ||
                EmberProjectLoadSceneLifecycle.PrefabPath != null || !dirty().SequenceEqual(_result.readOnlyDirtyObjects) ||
                _registry != JsonUtility.ToJson(EmberBuildSceneDeclarations.instance) ||
                _global != EmberBuildSceneRegistry.GlobalSceneFingerprint())
                throw new IOException("stale_preview:工程、场景登记或未保存内容变化");
            var paths = _inputs.Keys.ToArray();
            var checks = EmberTemplateTransaction.ReadOrdered(paths.Length, i =>
                (path: paths[i], value: ReadExpected(paths[i], At(paths[i]))));
            foreach (var check in checks) VerifyValue(check.path, check.value);
            VerifyRoots(false);
            EmberUnloadShared.IncludeFonts(Root, new HashSet<string>());
            var blockers = new List<string>();
            EmberTemplateLoadProgress.Report("复核保留项对模板的引用");
            CheckReferences(blockers);
            EmberTemplateLoadProgress.Report("复核 Unity 依赖索引");
            if (blockers.Count == 0) CheckUnityDependencies(blockers);
            if (blockers.Count > 0) throw new IOException(string.Join("\n", blockers));
        }

        internal static void MoveChecked(string from, string to, Action<string> verify, Stack<Action> undo)
        {
            EmberTemplateTransaction.ValidatePathLinks(to);
            D.CreateDirectory(Path.GetDirectoryName(to));
            EmberTemplateTransaction.ValidatePathLinks(to);
            verify(from);
            F.Move(from, to);
            undo.Push(() =>
            {
                EmberTemplateTransaction.ValidatePathLinks(from);
                verify(to);
                F.Move(to, from);
                verify(from);
            });
            verify(to);
        }

        private void CloseScenes(Stack<Action> undo)
        {
            if (EmberProjectLoadSceneLifecycle.Epoch != _result.sceneEpoch ||
                EmberProjectLoadSceneLifecycle.Session != _result.sceneSession) throw new IOException("场景布局变化");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var closing = setup.Where(s => EmberSceneMigration.ManagedScene(s.path)).ToArray();
            if (closing.Length == 0) return;
            Scene empty = default;
            undo.Push(() =>
            {
                if (Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                    .Any(s => s.isDirty || !setup.Any(item => item.path == s.path) && (s != empty || s.rootCount != 0)))
                    throw new IOException("场景现场变化，保留布局等待人工恢复");
                EditorSceneManager.RestoreSceneManagerSetup(setup);
                SessionState.EraseString(EMPTY_HANDLE);
            });
            if (setup.All(s => !s.isLoaded || EmberSceneMigration.ManagedScene(s.path)))
            {
                empty = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SessionState.SetString(EMPTY_HANDLE, EmberProjectLoadSceneLifecycle.Handle(empty));
            }
            foreach (var item in closing)
            {
                Scene scene = SceneManager.GetSceneByPath(item.path);
                if (!scene.IsValid() || scene.isDirty || !EditorSceneManager.CloseScene(scene, true))
                    throw new InvalidOperationException("无法安全关闭 " + item.path);
            }
        }
        #endregion

        #region 外部方法
        internal void Commit(EmberOperationResult result, Func<string[]> dirty)
        {
            EmberProjectOperationGate.EnsureAvailable();
            EmberTemplateLoadProgress.Report("卸载前核对输入与目录");
            VerifyBefore(dirty);
            string stage = At(EmberUnloadJournal.ROOT + "/" + result.operationId);
            EmberTemplateTransaction.ValidatePathLinks(stage);
            if (D.Exists(stage) || F.Exists(stage)) throw new IOException("恢复目录已存在 " + stage);
            D.CreateDirectory(stage);
            result.cleanupStatus = "recovery_pending";
            using var journal = new EmberUnloadJournal(stage);
            journal.Record("preparing", result.operationId);
            var settings = EmberSceneMigrationJournal.Capture(Array.Empty<TemplateTransactionTarget>(), fullDeployment: true);
            result.backupPaths = new[] { stage, "Library/EmberSceneMigration/" + settings.id };
            EmberProjectOperationJournal.Write(Root, result);
            string manifest = Path.Combine(stage, "before.json");
            using (var output = F.CreateNewLease(manifest))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(result, true));
                output.Write(bytes, 0, bytes.Length);
                output.Flush(true);
            }
            var undo = new Stack<Action>();
            void WrapUndo(string path)
            {
                var restore = undo.Pop();
                undo.Push(() =>
                {
                    try { journal.Record("undo_intent", path); }
                    finally { restore(); }
                    journal.Record("undone", path);
                });
            }
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                journal.Record("close_scenes_intent", "@scenes");
                CloseScenes(undo);
                if (undo.Count > 0) WrapUndo("@scenes");
                journal.Record("scenes_closed", "@scenes", after: EmberProjectLoadSceneLifecycle.Context(Root));
                EmberTemplateLoadProgress.Report("关闭场景后复核输入与目录");
                VerifyBefore(dirty);
                settings.VerifyBefore();
                journal.Record("registration_intent", REGISTRY, _registry, settings.id);
                undo.Push(settings.RestoreSettings);
                WrapUndo(REGISTRY);
                EmberBuildSceneRegistry.Unload(_info.id, settings);
                settings.VerifyProgress();
                journal.Record("registration_written", REGISTRY, _inputs[REGISTRY], EmberTemplateRawTree.FileValue(At(REGISTRY)));
                journal.Record("registration_written", GLOBAL, _inputs[GLOBAL], EmberTemplateRawTree.FileValue(At(GLOBAL)));
                EmberTemplateLoadProgress.Report("转移文件并写入恢复日志");
                foreach (var change in _result.differences.Where(c => c.kind != "restore_registration")
                    .OrderBy(c => c.path == RECORD ? 3 : c.path == RECORD + ".meta" ? 2 : c.oldHash == "D" ? 1 : 0)
                    .ThenByDescending(c => c.path.Length))
                {
                    string path = change.path;
                    string full = At(path);
                    journal.Record("remove_intent", path, _inputs[path], "absent");
                    if (change.oldHash == "D")
                    {
                        Verify(path, full);
                        D.Delete(full, false);
                        undo.Push(() =>
                        {
                            EmberTemplateTransaction.ValidatePathLinks(full);
                            if (D.Exists(full) || F.Exists(full)) throw new IOException("目录回退碰撞 " + path);
                            D.CreateDirectory(full);
                        });
                        WrapUndo(path);
                        journal.Record("directory_removed", path, "D", "absent");
                    }
                    else
                    {
                        MoveChecked(full, EmberTemplateRawTree.At(stage, path), p => Verify(path, p), undo);
                        WrapUndo(path);
                        journal.Record("moved", path, _inputs[path], "absent");
                        if (path == STATE || _restore.ContainsKey(path))
                        {
                            string next = Path.Combine(stage, Guid.NewGuid().ToString("N") + ".next");
                            F.WriteAllBytes(next, path == STATE ? new UTF8Encoding(false).GetBytes(_skillState) : _restore[path]);
                            string hash = EmberTemplateRawTree.FileValue(next);
                            journal.Record("replace_intent", path, "absent", hash);
                            F.Move(next, full);
                            undo.Push(() =>
                            {
                                EmberTemplateTransaction.ValidatePathLinks(full);
                                if (EmberTemplateRawTree.FileValue(full) != hash) throw new IOException("技能状态被外部修改");
                                F.Move(full, next);
                            });
                            WrapUndo(path);
                            if (EmberTemplateRawTree.FileValue(full) != hash) throw new IOException("技能状态后像不符");
                            journal.Record("replaced", path, "absent", hash);
                        }
                    }
                }
                EmberTemplateLoadProgress.Report("核对卸载后目录与保留文件");
                VerifyRoots(true);
                foreach (string path in _protected)
                    if (!_restore.TryGetValue(path, out var expected)) Verify(path, At(path));
                    else if (!F.ReadAllBytes(At(path)).SequenceEqual(expected)) throw new IOException("公共资源后像变化 " + path);
                settings.VerifyProgress();
                if (F.Exists(At(RECORD)) || F.Exists(At(RECORD + ".meta"))) throw new IOException("编辑记录再次出现");
                result.actualScenes = EmberProjectLoadSceneLifecycle.Capture(Root);
                journal.Record("committed", result.operationId);
                result.cleanupStatus = "backup_retained";
                result.filesCommitted = true;
                result.compileStatus = "pending_verification";
                result.importStatus = "pending";
                EmberProjectOperationJournal.Phase(result, "committed");
            }
            catch (Exception error)
            {
                if (result.filesCommitted) throw;
                var failures = new List<Exception>();
                while (undo.Count != 0)
                {
                    try { undo.Pop()(); }
                    catch (Exception failure) { failures.Add(failure); }
                }
                try
                {
                    foreach (var path in _inputs.Keys) Verify(path, At(path));
                    VerifyRoots(false);
                    if (failures.Count == 0)
                    {
                        journal.Record("rolled_back", result.operationId);
                        result.cleanupStatus = "backup_retained";
                    }
                }
                catch (Exception failure) { failures.Add(failure); }
                if (failures.Count == 0) throw;
                var aggregate = new AggregateException("卸载回滚未完成，保留 " + stage, failures.Prepend(error));
                aggregate.Data["EmberRetainStage"] = stage;
                throw aggregate;
            }
            finally { AssetDatabase.AllowAutoRefresh(); }
        }
        #endregion
    }
}
