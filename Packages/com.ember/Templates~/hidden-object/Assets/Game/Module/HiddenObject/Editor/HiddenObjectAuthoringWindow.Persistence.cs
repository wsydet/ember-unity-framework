using System;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部参数
        private UnityEngine.Object[] Sources => new UnityEngine.Object[] { _sourceCatalog, _sourceLevel, _sourceChapters };
        private UnityEngine.Object[] Drafts => new UnityEngine.Object[] { _draftCatalog, _draftLevel, _draftChapters };
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        [HasGC]
        private static string MemoryHash(UnityEngine.Object value) => value == null ? "" : CryptographyUtils.GetMD5(EditorJsonUtility.ToJson(value));
        [HasGC]
        private static string Signature(UnityEngine.Object[] values) => string.Join("|", values.Select(MemoryHash));
        private bool SourcesHavePendingChanges() => Sources.Any(s => s != null && EditorUtility.IsDirty(s));

        private void CaptureSourceBaselines()
        {
            _catalogHash = Hash(_sourceCatalog); _levelHash = Hash(_sourceLevel); _chaptersHash = Hash(_sourceChapters);
            _catalogMemoryHash = MemoryHash(_sourceCatalog); _levelMemoryHash = MemoryHash(_sourceLevel); _chaptersMemoryHash = MemoryHash(_sourceChapters);
            CaptureEffectDependency();
            CapturePropertyDependency();ClearPropertyCaches();
        }

        private string SourceConflicts()
        {
            var names = new[] { "物品库", "关卡", "章节" };
            var disk = new[] { _catalogHash, _levelHash, _chaptersHash };
            var memory = new[] { _catalogMemoryHash, _levelMemoryHash, _chaptersMemoryHash };
            var reasons = new System.Collections.Generic.List<string>();
            var sources = Sources;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] == null || string.IsNullOrEmpty(disk[i]) || string.IsNullOrEmpty(memory[i]))
                { reasons.Add(names[i] + "缺少有效基线"); continue; }
                if (Hash(sources[i]) != disk[i]) reasons.Add(names[i] + "磁盘已变化");
                if (MemoryHash(sources[i]) != memory[i]) reasons.Add(names[i] + "源内存已变化");
            }
            string effectConflict=EffectDependencyConflict(true);if(effectConflict.Length>0)reasons.Add(effectConflict);
            string propertyConflict=PropertyDependencyConflict(true);if(propertyConflict.Length>0)reasons.Add(propertyConflict);
            return string.Join("；", reasons);
        }

        [HasGC]
        private static void CopyContent(UnityEngine.Object from, UnityEngine.Object to)
        {
            string name = to.name; var flags = to.hideFlags;
            EditorUtility.CopySerialized(from, to);
            to.name = name; to.hideFlags = flags;
        }

        private void SyncDraftsFromSources()
        {
            _editingItem=null;
            if (_draftCatalog == null) _draftCatalog = Instantiate(_sourceCatalog);
            else CopyContent(_sourceCatalog, _draftCatalog);
            if (_draftLevel == null) _draftLevel = Instantiate(_sourceLevel);
            else CopyContent(_sourceLevel, _draftLevel);
            if (_draftChapters == null) _draftChapters = Instantiate(_sourceChapters);
            else CopyContent(_sourceChapters, _draftChapters);
            var drafts = Drafts; var sources = Sources;
            for (int i = 0; i < drafts.Length; i++) { drafts[i].name = sources[i].name; drafts[i].hideFlags = DRAFT_FLAGS; }
            using var so = new SerializedObject(_draftLevel);
            so.FindProperty("_catalog").objectReferenceValue = _draftCatalog; so.ApplyModifiedPropertiesWithoutUndo();
        }

        private void SaveDrafts()
        {
            if (!Allowed) return;
            string conflict = SourceConflicts();
            if (conflict.Length > 0)
            {
                _sourceConflict = true;
                _message = conflict + "。未写入任何源资产；制作草稿和源内存均保留。可备份双方后采用源内存，或在外部处理未保存内容后导入磁盘版本。";
                return;
            }
            string backup = null; int group = -1; bool writing = false;
            UnityEngine.Object[] before = null, candidates = null;
            try
            {
                // Freeze both memory versions before ImportAsset can replace a source object.
                RequireEffectDependency(true);
                RequirePropertyDependency(true);_draftCatalog.ValidatePropertyConfiguration();
                _=_draftLevel.ClickLimits;

                backup = BackupBothVersions();
                var paths = Sources.Select(AssetDatabase.GetAssetPath).ToArray();
                var disk = Sources.Select(Hash).ToArray();
                var guids = paths.Select(AssetDatabase.AssetPathToGUID).ToArray();
                before = Snapshots(Sources); candidates = Snapshots(Drafts);
                for (int i = 0; i < candidates.Length; i++)
                { candidates[i].name = before[i].name; candidates[i].hideFlags = before[i].hideFlags; }
                using(var check=new SerializedObject(candidates[1]))
                {
                    check.FindProperty("_catalog").objectReferenceValue=_sourceCatalog;
                    check.ApplyModifiedPropertiesWithoutUndo();
                }
                if(!SourcesHavePendingChanges()&&Signature(candidates)==Signature(before))
                {
                    _dirty=false;
                    _message="内容未变，未改写源资产";
                    return;
                }
                foreach (string path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ReloadSourceReferences(paths);
                var sources = Sources;
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i] == null || Hash(sources[i]) != disk[i] || AssetDatabase.AssetPathToGUID(paths[i]) != guids[i])
                        throw new InvalidOperationException("具名导入期间源文件或身份变化：" + paths[i]);
                    string memory = MemoryHash(sources[i]);
                    if (memory != MemoryHash(before[i]) && memory != DiskMemoryHash(paths[i], sources[i].GetType()))
                        throw new InvalidOperationException("具名导入后出现新的源内存修改：" + paths[i]);
                }
                // Import may reload disk while an own Undo is intentionally still unsaved.
                // Restore its captured memory state before recording the save's Undo boundary.
                for (int i = 0; i < sources.Length; i++)
                { CopyContent(before[i], sources[i]); sources[i].name = before[i].name; sources[i].hideFlags = before[i].hideFlags; }
                using (var so = new SerializedObject(candidates[1]))
                { so.FindProperty("_catalog").objectReferenceValue = _sourceCatalog; so.ApplyModifiedPropertiesWithoutUndo(); }
                RequireEffectDependency(true);
                RequirePropertyDependency(true);
                var expected = candidates.Select(MemoryHash).ToArray();
                _ownSaveBefore = Signature(sources);
                Undo.IncrementCurrentGroup(); group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("保存寻物制作草稿");
                Undo.RegisterCompleteObjectUndo(sources, "保存寻物制作草稿");
                writing = true;
                for (int i = 0; i < sources.Length; i++)
                {
                    if(expected[i]==MemoryHash(before[i])&&expected[i]==DiskMemoryHash(paths[i],candidates[i].GetType())) continue;
                    CopyContent(candidates[i], sources[i]);
                    EditorUtility.SetDirty(sources[i]); AssetDatabase.SaveAssetIfDirty(sources[i]);
                }
                ReloadSourceReferences(paths); sources = Sources;
                // Read the serialized files independently; a clean cached SO is not proof of a write.
                for (int i = 0; i < sources.Length; i++)
                    if (MemoryHash(sources[i]) != expected[i] || DiskMemoryHash(paths[i], candidates[i].GetType()) != expected[i])
                        throw new InvalidOperationException("源内存或落盘内容与保存候选不一致：" + paths[i]);
                RequireEffectDependency(true);
                RequirePropertyDependency(true);
                CaptureSourceBaselines(); _ownSaveAfter = Signature(sources);
                _dirty = false; _sourceConflict = false; _followingUndoDraftHash = null;
                _message = "已保存修改并独立回读核验三份资产；Undo可恢复。备份：" + backup + "。本操作不保存模板快照。";
                Generate();
            }
            catch (Exception error)
            {
                _dirty = true; _sourceConflict = true;
                _ownSaveBefore = _ownSaveAfter = _followingUndoDraftHash = null;
                _message = "保存未通过核验，制作草稿仍保留。" + (writing ? "部分资产可能已写入；" : "未写入制作候选；")
                    + "请先备份并显式恢复/合并后重试。" + (backup == null ? "" : "三版本备份：" + backup + "。") + error.Message;
            }
            finally
            {
                if (group >= 0) Undo.CollapseUndoOperations(group);
                if (before != null) foreach (var value in before) if (value != null) DestroyImmediate(value);
                if (candidates != null) foreach (var value in candidates) if (value != null) DestroyImmediate(value);
            }
        }

        private static UnityEngine.Object[] Snapshots(UnityEngine.Object[] values)
            => values.Select(value => { var copy = Instantiate(value); copy.name = value.name; copy.hideFlags = value.hideFlags; return copy; }).ToArray();

        private static string DiskMemoryHash(string path, Type type)
        {
            string hash = CryptographyUtils.GetMD5File(path);
            var loaded = UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path);
            try
            {
                var main = loaded.Single(value => value != null && value.GetType() == type);
                string memory = MemoryHash(main);
                if (CryptographyUtils.GetMD5File(path) != hash) throw new InvalidOperationException("回读期间文件变化：" + path);
                return memory;
            }
            finally
            {
                foreach (var value in loaded)
                    if (value != null && !AssetDatabase.Contains(value)) DestroyImmediate(value);
            }
        }

        private void ReloadSourceReferences(string[] paths)
        {
            _sourceCatalog = AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(paths[0]);
            _sourceLevel = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(paths[1]);
            _sourceChapters = AssetDatabase.LoadAssetAtPath<HiddenObjectChapters>(paths[2]);
        }

        private void FollowOwnSourceUndo()
        {
            if (Sources.Any(s => s == null) || Drafts.Any(d => d == null)) return;
            if (_dirty && (string.IsNullOrEmpty(_followingUndoDraftHash) || Signature(Drafts) != _followingUndoDraftHash)) return;
            string now = Signature(Sources);
            string baseline = string.Join("|", _catalogMemoryHash, _levelMemoryHash, _chaptersMemoryHash);
            if (now == baseline || (now != _ownSaveBefore && now != _ownSaveAfter)) return;
            SyncDraftsFromSources(); CaptureSourceBaselines();
            _dirty = true; _sourceConflict = false; _followingUndoDraftHash = Signature(Drafts);
            _message = "已跟随本窗口保存的Undo/Redo恢复草稿；保存草稿可持久化当前状态。其他入口的Undo不会自动重置本窗口基线。";
        }

        private string BackupBothVersions()
        {
            if (Sources.Any(s => s == null) || Drafts.Any(d => d == null)) throw new InvalidOperationException("缺少源或草稿，不能建立完整备份。");
            string dir = "Library/HiddenObjectDrafts/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(dir); var manifest = new StringBuilder("寻物制作冲突备份：制作草稿 / 源内存 / 磁盘原字节\n");
            var sources = Sources; var drafts = Drafts;
            for (int i = 0; i < sources.Length; i++)
            {
                string path = AssetDatabase.GetAssetPath(sources[i]);
                File.WriteAllText(dir + "/draft-" + i + ".json", EditorJsonUtility.ToJson(drafts[i], true));
                File.WriteAllText(dir + "/source-memory-" + i + ".json", EditorJsonUtility.ToJson(sources[i], true));
                if (File.Exists(path)) File.Copy(path, dir + "/disk-" + i + ".asset");
                if (File.Exists(path + ".meta")) File.Copy(path + ".meta", dir + "/disk-" + i + ".asset.meta");
                manifest.Append(i).Append(": ").Append(path).Append("\ndisk=").Append(Hash(sources[i])).Append("\nmemory=").Append(MemoryHash(sources[i]))
                    .Append("\nsourceDirty=").Append(EditorUtility.IsDirty(sources[i])).Append('\n');
            }
            File.WriteAllText(dir + "/conflict.txt", manifest.ToString()); _lastBackupDirectory = dir; return dir;
        }

        private void BackupForConflict()
        { if (Allowed) _message = "三版本备份已保留：" + BackupBothVersions() + "。源资产和制作草稿未改变。"; }

        private void ReloadWithBackup()
        {
            if (!Allowed) return;
            string dir = BackupBothVersions();
            SyncDraftsFromSources(); FinishSourceReload();
            _message = "三版本已备份到 " + dir + "；新制作草稿采用当前源内存。未写入磁盘，也未清除源资产的未保存状态。";
        }

        private void ReloadFromDiskWithBackup()
        {
            if (!Allowed) return;
            string dir = BackupBothVersions();
            if (SourcesHavePendingChanges())
            {
                _sourceConflict = true;
                _message = "已备份到 " + dir + "，但源内存仍有未保存/外部变化，未导入磁盘。请先在原Inspector处理保存/撤销，或选择采用源内存。"; return;
            }
            var paths = Sources.Select(AssetDatabase.GetAssetPath).ToArray();
            foreach (string path in paths) AssetDatabase.ImportAsset(path);
            ReloadSourceReferences(paths);
            SyncDraftsFromSources(); FinishSourceReload();
            _message = "三版本已备份到 " + dir + "；已具名导入磁盘版本并重建制作草稿，未全局保存。";
        }

        private void FinishSourceReload()
        {
            CaptureSourceBaselines(); _dirty = false; _sourceConflict = false;
            _ownSaveBefore = _ownSaveAfter = _followingUndoDraftHash = null;
            _selection.Clear(); _lastSelected = -1; _page = 0;
            _tagFilters.RemoveAll(t => !_draftCatalog.Tags.Contains(t));
            _preview?.Dispose(); _preview = null; _plan = null; _diagnostic = ""; Changed();
        }
        #endregion
    }
}
