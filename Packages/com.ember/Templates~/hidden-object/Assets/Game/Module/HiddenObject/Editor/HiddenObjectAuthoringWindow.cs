using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ember.Basic;
using Ember.Core;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    [InitializeOnLoad]
    public sealed partial class HiddenObjectAuthoringWindow : EditorWindow
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectCatalog _sourceCatalog;
        [SerializeField] private HiddenObjectCatalog _draftCatalog;
        [SerializeField] private HiddenObjectLevel _sourceLevel;
        [SerializeField] private HiddenObjectLevel _draftLevel;
        [SerializeField] private HiddenObjectChapters _sourceChapters;
        [SerializeField] private HiddenObjectChapters _draftChapters;
        [SerializeField] private string _catalogHash, _levelHash, _chaptersHash;
        [SerializeField] private string _catalogMemoryHash, _levelMemoryHash, _chaptersMemoryHash;
        [SerializeField] private string _ownSaveBefore, _ownSaveAfter, _followingUndoDraftHash;
        [SerializeField] private bool _sourceConflict;
        [SerializeField] private string _lastBackupDirectory;
        [SerializeField] private bool _dirty;
        [SerializeField] private string _search = "";
        [SerializeField] private List<string> _tagFilters = new();
        [SerializeField] private bool _matchAllTags = true;
        [SerializeField] private int _page;
        [SerializeField] private List<int> _selection = new();
        [SerializeField] private int _tab, _seed = 1101;
        #endregion
        #region 内部参数
        private Vector2 _scroll, _detailScroll, _navigationScroll;
        private int _lastSelected = -1;
        private bool _listMode;
        private string _batchTags = "";
        private bool _changeSize, _changeRotation, _changeWeight;
        private float _size = 1, _rotation = 12;
        private int _weight = 1;
        private string _message = "";
        private HiddenObjectPlan _plan;
        private HiddenObjectSession _preview;
        private string _diagnostic = "";
        private float _zoom = 1;
        private Vector2 _pan;
        private readonly Dictionary<string, Texture> _thumbnails = new(StringComparer.Ordinal);
        private HiddenObjectPreviewSprites _previewSprites;
        // HideAndDontSave includes NotEditable, which disables SerializedProperty controls.
        private const HideFlags DRAFT_FLAGS = HideFlags.HideAndDontSave & ~HideFlags.NotEditable;
        private sealed class DraftEditabilityScope : IDisposable
        {
            private readonly UnityEngine.Object[] _drafts;
            private readonly HideFlags[] _flags;
            internal DraftEditabilityScope(UnityEngine.Object[] drafts)
            {
                _drafts=drafts;_flags=new HideFlags[drafts.Length];
                for(int i=0;i<drafts.Length;i++)
                {
                    var draft=drafts[i];if(draft==null||EditorUtility.IsPersistent(draft))continue;
                    _flags[i]=draft.hideFlags;draft.hideFlags&=~HideFlags.NotEditable;
                }
            }
            public void Dispose()
            {
                for(int i=0;i<_drafts.Length;i++)
                {var draft=_drafts[i];if(draft!=null&&!EditorUtility.IsPersistent(draft))draft.hideFlags=_flags[i];}
            }
        }
        private static bool ModuleEnabled => typeof(HiddenObjectModule).GetCustomAttribute<EmberModuleAttribute>()?.Enabled == true;
        public static bool Visible => EmberProjectSetup.IsTemplateActive("hidden-object");
        public static bool Allowed => Visible && ModuleEnabled && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        static HiddenObjectAuthoringWindow()
        { EmberConditionalMenu.Register("Ember/HiddenObject/寻物制作中心", () => Visible && ModuleEnabled, () => Open(), () => Allowed, 140); }
        private void OnEnable() { minSize = new Vector2(1000, 680); EditorApplication.projectChanged += Changed; Undo.undoRedoPerformed += UndoPerformed; }
        private void OnDisable() { ReleaseClickPreview(); CancelGeneration(); EditorApplication.projectChanged -= Changed; Undo.undoRedoPerformed -= UndoPerformed; _preview?.Dispose(); _preview = null; _previewSprites?.Dispose(); _previewSprites = null; }
        private void Changed() { ReleaseClickPreview(); ClearPropertyCaches();CancelGeneration();_preview?.Dispose();_preview=null;_plan=null;_diagnostic="配置或资源已变更，请重新预览";_thumbnails.Clear(); _previewSprites?.Clear(); Repaint(); }
        private void UndoPerformed()
        {
            FollowOwnSourceUndo();
            if(CurrentDefinition!=_effectDependencyDefinition)CaptureEffectDependency();
            _plan=null;Changed();
        }
        private void OnGUI()
        {
            EditorGUILayout.LabelField("寻物制作中心", EditorStyles.largeLabel);
            EditorGUILayout.LabelField("hidden-object → ui-game · " + (_dirty ? "有未保存制作草稿" : SourcesHavePendingChanges() ? "源资产有未保存修改" : "与源基线同步") + " · " + (_diagnostic.Length == 0 ? "预览无错误" : "存在诊断"), EditorStyles.miniLabel);
            if (!Allowed) { StopMotionPreview();_preview?.Dispose(); _preview = null; _plan = null; EditorGUILayout.HelpBox("当前模板身份、模块或编辑器状态不允许操作。草稿保留，返回有效身份后继续。", MessageType.Warning); return; }
            if (_sourceChapters == null) LoadDefaults();
            CheckClickWindow();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _tab = GUILayout.Toolbar(_tab, new[] { "物品库", "关卡任务", "章节", "种子预览 / 诊断" }, EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("保存草稿", EditorStyles.toolbarButton)) SaveDrafts();
                if (GUILayout.Button("备份双方", EditorStyles.toolbarButton)) BackupForConflict();
                if (GUILayout.Button("备份后采用源内存", EditorStyles.toolbarButton)) ReloadWithBackup();
                if (GUILayout.Button("备份后导入磁盘", EditorStyles.toolbarButton)) ReloadFromDiskWithBackup();
            }
            if(_tab!=3)StopMotionPreview();
            if (_message.Length > 0) EditorGUILayout.HelpBox(_message, _sourceConflict ? MessageType.Warning : MessageType.Info);
            if (_draftChapters == null || _draftCatalog == null) { EditorGUILayout.HelpBox("缺少正式示例配置，请先检查 Config/HiddenObject。", MessageType.Error); return; }
            // Legacy in-memory drafts retain their original flags outside this content draw.
            // Toolbar persistence and conflict hashes run before this temporary scope.
            using var editableDrafts = new DraftEditabilityScope(Drafts);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(220))) Navigation();
                using (new EditorGUILayout.VerticalScope())
                {
                    if (_tab == 0) Library();
                    else if (_tab == 1) LevelEditor();
                    else if (_tab == 2) ChaptersEditor();
                    else PreviewEditor();
                }
                if (_tab == 0) using (new EditorGUILayout.VerticalScope(GUILayout.Width(270))) BatchEditor();
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private string Hash(UnityEngine.Object source) => source == null || !System.IO.File.Exists(AssetDatabase.GetAssetPath(source)) ? "" : CryptographyUtils.GetMD5File(AssetDatabase.GetAssetPath(source));
        private void LoadDefaults()
        {
            _sourceChapters = AssetDatabase.LoadAssetAtPath<HiddenObjectChapters>("Assets/GameResource/Resources/Config/HiddenObject/Chapters.asset");
            _sourceCatalog = AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
            if (_sourceChapters == null || _sourceCatalog == null) return;
            _draftChapters = Instantiate(_sourceChapters); _draftChapters.hideFlags = DRAFT_FLAGS; _chaptersHash = Hash(_sourceChapters);
            _draftCatalog = Instantiate(_sourceCatalog); _draftCatalog.hideFlags = DRAFT_FLAGS; _catalogHash = Hash(_sourceCatalog);
            SelectLevel(_sourceChapters.Chapters[0].Levels[0]);
            CaptureSourceBaselines();
        }
        private void SelectLevel(HiddenObjectLevel level)
        {
            if (_sourceLevel == level && _draftLevel != null) return;
            if (_dirty && _sourceLevel != null && _sourceLevel != level) { _message = "切关前请保存草稿，或保留备份后重载。"; return; }
            if(_sourceLevel!=null){string conflict=PropertyDependencyConflict();if(conflict.Length>0){_message="切关前请先备份并处理属性资源依赖："+conflict;return;}}
            ReleaseClickPreview();
            if (_draftLevel != null) DestroyImmediate(_draftLevel);
            _sourceLevel = level; _draftLevel = Instantiate(level); _draftLevel.name = level.name; _draftLevel.hideFlags = DRAFT_FLAGS; _levelHash = Hash(level); _levelMemoryHash = MemoryHash(level); _seed = level.Seed;
            using var so = new SerializedObject(_draftLevel); so.FindProperty("_catalog").objectReferenceValue = _draftCatalog; so.ApplyModifiedPropertiesWithoutUndo();
            CaptureEffectDependency();
            CapturePropertyDependency();
            _plan = null; _preview?.Dispose(); _preview = null;
        }
        private void Navigation()
        {
            EditorGUILayout.LabelField("章节与关卡", EditorStyles.boldLabel);
            _navigationScroll = EditorGUILayout.BeginScrollView(_navigationScroll);
            foreach (var chapter in _draftChapters.Chapters)
            {
                EditorGUILayout.LabelField(chapter.Title + " · " + chapter.Id, EditorStyles.wordWrappedMiniLabel);
                foreach (var level in chapter.Levels)
                {
                    if (level == null) continue;
                    if (GUILayout.Toggle(_sourceLevel == level, level.Title + "\n" + level.Id, "Button", GUILayout.Height(44)))
                        if (_sourceLevel != level) SelectLevel(level);
                }
                GUILayout.Space(8);
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.LabelField("开放顺序：上一关完成 → 下一关；章完成 → 下一章", EditorStyles.wordWrappedMiniLabel);
            if(GUILayout.Button("复制当前关卡为新关卡"))CreateLevel();
            if (_sourceLevel != null && GUILayout.Button("定位关卡资产")) { Selection.activeObject = _sourceLevel; EditorGUIUtility.PingObject(_sourceLevel); }
        }
        private void CreateLevel()
        {
            if(!Allowed)return;if(_dirty){_message="先保存现有草稿，再创建新关卡。";return;}
            string id="level-"+Guid.NewGuid().ToString("N").Substring(0,10);var level=Instantiate(_sourceLevel);
            using(var so=new SerializedObject(level)){so.FindProperty("_id").stringValue=id;so.FindProperty("_title").stringValue="新的寻找";so.ApplyModifiedPropertiesWithoutUndo();}
            AssetDatabase.CreateAsset(level,"Assets/GameResource/Resources/Config/HiddenObject/"+id+".asset");AssetDatabase.SaveAssetIfDirty(level);SelectLevel(level);
            using(var so=new SerializedObject(_draftChapters)){var levels=so.FindProperty("_chapters").GetArrayElementAtIndex(0).FindPropertyRelative("_levels");levels.arraySize++;levels.GetArrayElementAtIndex(levels.arraySize-1).objectReferenceValue=level;so.ApplyModifiedProperties();}
            Dirty();_message="已创建稳定ID "+id+"，加入首章草稿。保存草稿后正式生效；可在章节页调整归属。";
        }
        private List<int> Filtered()
        {
            var result = new List<int>();
            for (int i = 0; i < _draftCatalog.Items.Count; i++)
            {
                var item = _draftCatalog.Items[i];
                if ((_search.Length == 0 || item.Id.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 || item.Title.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0)
                    && (_tagFilters.Count == 0 || (_matchAllTags ? _tagFilters.All(item.HasTag) : _tagFilters.Any(item.HasTag)))) result.Add(i);
            }
            return result;
        }
        private Texture Thumbnail(HiddenObjectItem item)
        {
            if (!_thumbnails.TryGetValue(item.Id, out var texture)) { texture = item.Sprite == null ? null : AssetPreview.GetAssetPreview(item.Sprite); if (texture != null) _thumbnails[item.Id] = texture; }
            return texture ?? (item.Sprite == null ? null : item.Sprite.texture);
        }
        private void SelectItem(int index, List<int> visible)
        {
            if (Event.current.shift && _lastSelected >= 0)
            {
                int a = visible.IndexOf(_lastSelected), b = visible.IndexOf(index);
                if (a >= 0 && b >= 0) for (int i = Mathf.Min(a, b); i <= Mathf.Max(a, b); i++) if (!_selection.Contains(visible[i])) _selection.Add(visible[i]);
            }
            else if (Event.current.control || Event.current.command) { if (!_selection.Remove(index)) _selection.Add(index); }
            else { _selection.Clear(); _selection.Add(index); }
            _lastSelected = index;
        }
        private void Library()
        {
            _libraryPanel=GUILayout.Toolbar(_libraryPanel,new[]{"浏览 / 勾选物品","属性：创建 / 管理 / 赋予"});
            if(_libraryPanel==1){PropertiesEditor();return;}
            using (new EditorGUILayout.HorizontalScope())
            { _search = EditorGUILayout.TextField("名称 / ID", _search); _listMode = GUILayout.Toggle(_listMode, "列表", "Button", GUILayout.Width(50));
                if (GUILayout.Button("清空筛选", GUILayout.Width(75))) { _search = ""; _tagFilters.Clear(); _page=0; } }
            using (new EditorGUILayout.HorizontalScope())
            {
                _matchAllTags=GUILayout.Toggle(_matchAllTags,"全部满足", "Button",GUILayout.Width(90));
                if(GUILayout.Toggle(!_matchAllTags,"任一满足", "Button",GUILayout.Width(90)))_matchAllTags=false;
                if(GUILayout.Button("清空标签",GUILayout.Width(90)))_tagFilters.Clear();
            }
            for(int row=0;row*6<_draftCatalog.Tags.Count;row++)using(new EditorGUILayout.HorizontalScope())
                for(int col=0;col<6&&row*6+col<_draftCatalog.Tags.Count;col++)
                {string tag=_draftCatalog.Tags[row*6+col];bool was=_tagFilters.Contains(tag);bool next=GUILayout.Toggle(was,new GUIContent(PropertyName(tag),tag),"Button",GUILayout.Width(80));if(next!=was){if(next)_tagFilters.Add(tag);else _tagFilters.Remove(tag);_page=0;}}
            var filtered = Filtered();int pages=Mathf.Max(1,Mathf.CeilToInt(filtered.Count/24f));_page=Mathf.Clamp(_page,0,pages-1);var visible=filtered.Skip(_page*24).Take(24).ToList();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("筛选 " + filtered.Count + " / " + _draftCatalog.Items.Count + " · 已选 " + _selection.Count + "（跨筛选保留）");
                if(GUILayout.Button("<",GUILayout.Width(25)))_page=Mathf.Max(0,_page-1);GUILayout.Label((_page+1)+" / "+pages,GUILayout.Width(50));if(GUILayout.Button(">",GUILayout.Width(25)))_page=Mathf.Min(pages-1,_page+1);
                if (GUILayout.Button("全选可见", GUILayout.Width(80))) foreach (int i in visible) if (!_selection.Contains(i)) _selection.Add(i);
                if (GUILayout.Button("清选", GUILayout.Width(50))) _selection.Clear();
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            int columns = _listMode ? 1 : Mathf.Max(1, (int)((position.width - 540) / 142));
            for (int row = 0; row * columns < visible.Count; row++)
                using (new EditorGUILayout.HorizontalScope())
                    for (int col = 0; col < columns && row * columns + col < visible.Count; col++)
                    {
                        int index = visible[row * columns + col]; var item = _draftCatalog.Items[index];
                        using (new EditorGUILayout.VerticalScope(_selection.Contains(index) ? "SelectionRect" : "box", GUILayout.Width(_listMode ? position.width - 560 : 134)))
                        {
                            if (GUILayout.Button(new GUIContent(Thumbnail(item)), GUILayout.Height(_listMode ? 45 : 80))) SelectItem(index, visible);
                            if (GUILayout.Button(item.Title + "\n" + item.Id, EditorStyles.wordWrappedLabel)) SelectItem(index, visible);
                            EditorGUILayout.LabelField(string.Join(" · ", item.Tags.Select(PropertyName)), EditorStyles.wordWrappedMiniLabel);
                            EditorGUILayout.LabelField(_draftLevel.Pool.Contains(item.Id) ? "● 在关卡池中" : "○ 不在池中", EditorStyles.miniLabel);
                            if (item.Sprite == null || item.Outline.Count < 3) if (GUILayout.Button("! 缺图或轮廓 · 定位")) { Selection.activeObject = _sourceCatalog; _message = "物品 " + item.Id + " > Sprite / outline；在右侧修正。"; }
                        }
                    }
            EditorGUILayout.EndScrollView();
            ImportDropArea();
        }
        private void BatchEditor()
        {
            EditorGUILayout.LabelField("精确批量调整 · " + _selection.Count + " 项", EditorStyles.boldLabel);
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
            if (_selection.Count > 0)
            {
                var selected = _selection.Select(i => _draftCatalog.Items[i]).ToArray();
                EditorGUILayout.LabelField("共同标签：" + string.Join(", ", selected[0].Tags.Where(t => selected.All(i => i.HasTag(t)))), EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("尺寸：" + (selected.All(i => i.Size == selected[0].Size) ? selected[0].Size.ToString() : "混合值"));
                PropertyAssignmentEditor();
                _legacyPropertyText=EditorGUILayout.Foldout(_legacyPropertyText,"高级兼容：按ID逗号增删",true);
                if(_legacyPropertyText){_batchTags = EditorGUILayout.TextField("属性ID（逗号分隔）", _batchTags);
                    using (new EditorGUILayout.HorizontalScope()) { if (GUILayout.Button("增加属性ID")) BatchTags(true); if (GUILayout.Button("移除属性ID")) BatchTags(false); }}
                _changeSize = EditorGUILayout.ToggleLeft("修改尺寸", _changeSize); if (_changeSize) _size = EditorGUILayout.FloatField(_size);
                _changeRotation = EditorGUILayout.ToggleLeft("随机区间 ±角度（替代原旋转策略）", _changeRotation); if (_changeRotation) _rotation = EditorGUILayout.FloatField(_rotation);
                _changeWeight = EditorGUILayout.ToggleLeft("修改选择权重", _changeWeight); if (_changeWeight) _weight = EditorGUILayout.IntField(_weight);
                EditorGUILayout.HelpBox("将仅修改已勾选字段，作用于 " + _selection.Count + " 项；不会修改ID。", MessageType.Info);
                if (GUILayout.Button("应用勾选字段到草稿"))
                {
                    ApplySelectedScalarFields();
                }
                if (GUILayout.Button("所选加入当前关卡池（去重）")) ChangePool(true);
                if (GUILayout.Button("所选移出当前关卡池")) ChangePool(false);
                if (_selection.Count == 1)
                {
                    EditClick(_selection[0]);
                    OrientationEditor(_selection[0]);
                    using var so = new SerializedObject(_draftCatalog); var item = so.FindProperty("_items").GetArrayElementAtIndex(_selection[0]);
                    EditorGUI.BeginChangeCheck(); EditorGUILayout.PropertyField(item, new GUIContent("物品详情 / Sprite / 轮廓"), true);
                    if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); Dirty(); }
                    var current=_draftCatalog.Items[_selection[0]];
                    EditorGUILayout.LabelField("认证几何",current.GeometryCertified?current.Contours.Count+"外环 / "+current.Contours.Sum(c=>c.Points.Count)+"顶点 · 外扩≤"+current.BakeError.ToString("F2")+"px · 保守额外面积 "+current.FilledArea.ToString("F4"):"需要烘焙");
                    if (GUILayout.Button("从 Sprite 烘焙点击轮廓")) BakeOutline(_selection[0]);
                }
            }
            else EditorGUILayout.HelpBox("点击缩略图选择；Ctrl多选、Shift范围。筛选不会丢失选择。", MessageType.Info);
            EditorGUILayout.EndScrollView();
        }
        private void ApplySelectedScalarFields()
        {
            Undo.RecordObject(_draftCatalog,"寻物批量字段");using var so=new SerializedObject(_draftCatalog);
            foreach(int i in _selection)
            {
                var item=so.FindProperty("_items").GetArrayElementAtIndex(i);
                if(_changeSize)item.FindPropertyRelative("_size").floatValue=_size;
                if(_changeRotation)
                {
                    item.FindPropertyRelative("_rotation").floatValue=_rotation;var rotation=item.FindPropertyRelative("_orientation");
                    rotation.FindPropertyRelative("_schema").intValue=2;rotation.FindPropertyRelative("_mode").intValue=(int)HiddenObjectOrientationMode.Range;
                    rotation.FindPropertyRelative("_allowRandomRotation").boolValue=true;rotation.FindPropertyRelative("_rotationRange").vector2Value=new Vector2(-_rotation,_rotation);
                }
                if(_changeWeight)item.FindPropertyRelative("_weight").intValue=_weight;
            }
            so.ApplyModifiedProperties();Dirty();
        }
        private void Dirty() { ReleaseClickPreview(); ClearPropertyCaches();CancelGeneration();_preview?.Dispose();_preview=null;_dirty = true; _followingUndoDraftHash = null; _plan = null; _diagnostic = "配置已变更，请重新预览"; Repaint(); }
        private void BatchTags(bool add)
        {
            var tags = _batchTags.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
            if (tags.Any(t => !_draftCatalog.Tags.Contains(t))) { _message = "先在物品库标签表登记新标签（关卡任务页可编辑目录）。"; return; }
            Undo.RecordObject(_draftCatalog, "寻物批量标签"); using var so = new SerializedObject(_draftCatalog);
            foreach (int i in _selection)
            {
                var p = so.FindProperty("_items").GetArrayElementAtIndex(i).FindPropertyRelative("_tags");
                var values = _draftCatalog.Items[i].Tags.ToList();
                foreach (var tag in tags) { if (add && !values.Contains(tag)) values.Add(tag); if (!add) values.Remove(tag); }
                p.arraySize = values.Count; for (int j = 0; j < values.Count; j++) p.GetArrayElementAtIndex(j).stringValue = values[j];
            }
            so.ApplyModifiedProperties(); Dirty();
        }
        private void ChangePool(bool add)
        {
            Undo.RecordObject(_draftLevel, "寻物关卡池"); var pool = _draftLevel.Pool.ToList(); int before = pool.Count;
            foreach (int i in _selection) { string id = _draftCatalog.Items[i].Id; if (add && !pool.Contains(id)) pool.Add(id); if (!add) pool.Remove(id); }
            using var so = new SerializedObject(_draftLevel); var p = so.FindProperty("_pool"); p.arraySize = pool.Count;
            for (int i = 0; i < pool.Count; i++) p.GetArrayElementAtIndex(i).stringValue = pool[i]; so.ApplyModifiedProperties(); Dirty();
            _message = "物品池 " + before + " → " + pool.Count + "；请检查任务匹配和保证。"; Generate();
        }
        private void BakeDraftItem(HiddenObjectItem item)
        {
            if (_draftLevel == null || _draftLevel.Catalog != _draftCatalog)
            {
                HiddenObjectOutlineBaker.Bake(item);
                return;
            }

            // 同一目录可能供多个关卡使用，重烘不能降低已有认证密度。
            float density = _draftLevel.Viewport.LogicalPixelsPerWorld;
            if (item.GeometryCertified) density = Mathf.Max(density, item.BakeLogicalPixelsPerWorld);
            HiddenObjectOutlineBaker.Bake(item, density);
        }
        private void BakeOutline(int index)
        {
            var item = _draftCatalog.Items[index]; if (item.Sprite == null) return;
            Undo.RecordObject(_draftCatalog,"烘焙可见几何");
            try{BakeDraftItem(item);EditorUtility.SetDirty(_draftCatalog);Dirty();_message="已认证摆放包络、原生 Alpha 与配置的辅助区域。";}
            catch(Exception error){_message=error.Message;}
        }
        private void ImportDropArea()
        {
            var rect = GUILayoutUtility.GetRect(200, 46, GUILayout.ExpandWidth(true)); GUI.Box(rect, "拖入自有 Sprite：预览稳定ID / 去重后添加到草稿");
            if (!rect.Contains(Event.current.mousePosition) || (Event.current.type != EventType.DragUpdated && Event.current.type != EventType.DragPerform)) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (Event.current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag(); var sprites = DragAndDrop.objectReferences.OfType<Sprite>().ToArray(); int added = 0;
                foreach (var sprite in sprites)
                {
                    string id = "item-" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sprite)).Substring(0, 12) + "-" + sprite.name.ToLowerInvariant().Replace(' ', '-');
                    if (_draftCatalog.Items.Any(i => i.Id == id)) continue;
                    using var so = new SerializedObject(_draftCatalog); var p = so.FindProperty("_items"); int n = p.arraySize++; var item = p.GetArrayElementAtIndex(n);
                    item.FindPropertyRelative("_id").stringValue = id; item.FindPropertyRelative("_title").stringValue = sprite.name; item.FindPropertyRelative("_sprite").objectReferenceValue = sprite;
                    item.FindPropertyRelative("_tags").arraySize = 0; item.FindPropertyRelative("_weight").intValue = 1; item.FindPropertyRelative("_size").floatValue = 1;
                    var rotation=item.FindPropertyRelative("_orientation");rotation.FindPropertyRelative("_schema").intValue=2;rotation.FindPropertyRelative("_mode").intValue=(int)HiddenObjectOrientationMode.Range;
                    rotation.FindPropertyRelative("_allowRandomRotation").boolValue=true;rotation.FindPropertyRelative("_rotationRange").vector2Value=new Vector2(-180,180);rotation.FindPropertyRelative("_fixedAngle").floatValue=0;
                    rotation.FindPropertyRelative("_role").intValue=0;rotation.FindPropertyRelative("_motionMultiplier").floatValue=1;
                    so.ApplyModifiedProperties(); BakeOutline(n); added++;
                }
                _message = "导入预览：新增 " + added + " 项；ID采用资源GUID+Sprite名。尚未保存。"; Dirty();
            }
            Event.current.Use();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static HiddenObjectAuthoringWindow Open(HiddenObjectLevel level = null)
        {
            if (!Allowed) throw new InvalidOperationException("仅启用的hidden-object模板可操作");
            var window = GetWindow<HiddenObjectAuthoringWindow>("寻物制作中心"); window.position = new Rect(80, 80, 1280, 800);
            if (window._sourceChapters == null) window.LoadDefaults(); if (level != null) window.SelectLevel(level); window.Show(); return window;
        }
        #endregion
    }
}
