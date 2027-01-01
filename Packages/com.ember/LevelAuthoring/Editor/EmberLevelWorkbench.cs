using System;
using System.Linq;
using System.Collections.Generic;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>以 Scene 视图为画布。窗口不拥有运行会话，关闭后仍可重新连接。</summary>
    public partial class EmberLevelWorkbench : EditorWindow
    {
        #region 内部参数
        private EmberLevelDescriptor[] _levels = Array.Empty<EmberLevelDescriptor>();
        [SerializeField] private string _templateScope;
        [SerializeField] private string _extensionScope;
        [SerializeField] private bool _reviewReboundDrafts;
        internal bool ReviewReboundDrafts => _reviewReboundDrafts;
        internal bool HasAccess => EmberLevelAccess.Available && _templateScope == (EmberFsmBlueprintAccess.CurrentTemplateId ?? "")
            && EmberExtensionProject.AllowsScope(EmberExtensionProject.LevelAuthoring, _extensionScope);
        private EmberLevelMaterial[] _materials = Array.Empty<EmberLevelMaterial>();
        private EmberLevelDiagnostic[] _diagnostics = Array.Empty<EmberLevelDiagnostic>();
        [SerializeField] private int _levelIndex, _category;
        [SerializeField] private string _search = "", _message = "", _newName = "Level", _sizeId = "custom-size";
        [SerializeField] private Vector2 _scroll, _size = Vector2.one, _testPosition;
        [SerializeField] private Vector2Int _anchor;
        [SerializeField] private string _checkpoint = "";
        [SerializeField] private EmberLevelMaterial _material;
        [SerializeField] private EmberTerrainTile _style;
        [SerializeField] private EmberTerrainPreset _sizePreset;
        [SerializeField] private Tilemap _map;
        [SerializeField] private bool _placing, _erase, _rectangle, _favoritesOnly;
        [SerializeField] private bool _snap = true, _materialPhysics, _allowRotation, _allowScale, _allowMirror;
        [SerializeField] private float _snapStep = .5f, _rotation;
        [SerializeField] private Vector3 _placementScale = Vector3.one;
        [SerializeField] private string _objectAdapter = "";
        private string _objectError = "";
        private bool _messageError;
        private Vector2 _cameraPreview;
        [NonSerialized] private TerrainStroke _stroke;
        private UnityEditor.Editor _inspector;
        [NonSerialized] private bool _sceneToolsReady;
        private EmberLevelDescriptor Level => _levels.Length > 0 ? _levels[Mathf.Clamp(_levelIndex, 0, _levels.Length - 1)] : null;
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        private void OnEnable() { if (string.IsNullOrEmpty(_templateScope)) _templateScope = EmberFsmBlueprintAccess.CurrentTemplateId ?? "";
            if (string.IsNullOrEmpty(_extensionScope)) _extensionScope = EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
            titleContent = new GUIContent(PanelTitle(Role)); if (HasAccess) Reenter(); }
        private void OnDisable()
        {
            if (Binding!=null) Workspace.BeforePanelDisable(this);
            Binding?.Dispose();
            Binding=null;
            _renderer=null;
            CancelStroke();
            SceneView.duringSceneGui -= SceneGUI;
            if (_inspector != null) DestroyImmediate(_inspector);
        }
        private void OnSelectionChange() { if (_inspector != null) DestroyImmediate(_inspector); _inspector = null; _objectError = ""; if (!Dormant) Repaint(); }
        private bool Dormant => Role!=EmberLevelPanelRole.Legacy && EmberWorkbenchSession.PanelsHidden;

        private void OnGUI()
        {
            if (Dormant) return;
            if (!VerifyAccess())
            {
                DrawRebind();
                if (_messageError) EditorGUILayout.HelpBox(_message,MessageType.Error);
                return;
            }
            if (!Workspace.Attached(this))
            {
                EditorGUILayout.HelpBox("原工作台绑定已失效。请重新进入并检查当前草稿。",MessageType.Info);
                if (GUILayout.Button("重新进入关卡制作")) { Reenter(); GUIUtility.ExitGUI(); }
                return;
            }
            if (Role is EmberLevelPanelRole.World or EmberLevelPanelRole.Room or EmberLevelPanelRole.Tools &&
                Workspace.DrawReload(this)) return;
            if (Editing) { RoomGUI(); return; }
            if (Role != EmberLevelPanelRole.Legacy && UsesSceneTools())
            {
                var tools = Role == EmberLevelPanelRole.Tools ? this :
                    Resources.FindObjectsOfTypeAll<EmberLevelToolsWindow>().FirstOrDefault(w => Workspace.Attached(w));
                if (!tools) { EditorGUILayout.HelpBox("请先打开并核对制作工具与属性窗口。", MessageType.Info); return; }
                if (!tools._sceneToolsReady)
                {
                    tools.Reload();
                    SceneView.duringSceneGui -= tools.SceneGUI;
                    SceneView.duringSceneGui += tools.SceneGUI;
                    tools._sceneToolsReady = true;
                }
                tools.DrawScenePanel(Role);
                return;
            }
            Entry();
            if (Role!=EmberLevelPanelRole.Legacy)
            {
                if (_messageError) EditorGUILayout.HelpBox(_message,MessageType.Error);
                return;
            }
            if (!EmberLevelAdapters.All.Any(a => string.IsNullOrEmpty(a.UnavailableReason)))
            { EditorGUILayout.HelpBox("缺少当前模板和模块允许的关卡适配器。请登记项目接线。", MessageType.Warning); return; }
            DrawScenePanel(Role);
        }

        private static bool UsesSceneTools()
        {
            var adapters = EmberLevelAdapters.All.ToArray();
            return adapters.Length > 0 && adapters.All(a => a is IEmberSceneLevelAdapter);
        }

        private void DrawScenePanel(EmberLevelPanelRole role)
        {
            if (role == EmberLevelPanelRole.Tools) { DrawSceneMaterials(); return; }
            if (role == EmberLevelPanelRole.Room)
            {
                EditorGUILayout.LabelField(Level?.displayName ?? "请在世界窗口选择关卡", EditorStyles.boldLabel);
                DrawSceneTrial();
                DrawSceneDiagnostics();
                return;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("刷新", EditorStyles.toolbarButton)) Reload();
                if (_levels.Length > 0) _levelIndex = EditorGUILayout.Popup(_levelIndex, _levels.Select(l => l.displayName).ToArray());
                if (GUILayout.Button("打开", EditorStyles.toolbarButton)) Run(() => { if (Level != null && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Level.ScenePath); });
                if (GUILayout.Button("保存", EditorStyles.toolbarButton)) Run(() => { EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets(); });
                if (GUILayout.Button("检查", EditorStyles.toolbarButton)) Run(Validate);
            }
            if (role == EmberLevelPanelRole.World)
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    DrawSceneCreation();
                EditorGUILayout.HelpBox("在 Scene 视图放置对象，在房间窗口检查与试玩。", MessageType.Info);
                return;
            }
            DrawSceneTrial();
            DrawSceneMaterials();
        }

        private void DrawSceneTrial()
        {
            EditorGUILayout.LabelField(EmberLevelTrialSession.Status, EditorStyles.wordWrappedLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Level == null || EmberLevelTrialSession.Active || !EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial)))
                {
                    if (GUILayout.Button("入口试玩")) Run(() => EmberLevelTrialSession.Start(Level, EmberLevelStartMode.Entrance, Vector2.zero));
                    if (GUILayout.Button("位置试玩")) Run(() => EmberLevelTrialSession.Start(Level, EmberLevelStartMode.Position, _testPosition));
                    if (GUILayout.Button("检查点试玩")) Run(() => EmberLevelTrialSession.Start(Level, EmberLevelStartMode.Checkpoint, _testPosition, _checkpoint));
                }
                if (GUILayout.Button("停止")) Run(EmberLevelTrialSession.Stop);
                if (GUILayout.Button("重试")) Run(EmberLevelTrialSession.Retry);
            }
            _testPosition = EditorGUILayout.Vector2Field("测试位置（不改出生配置）", _testPosition);
            _checkpoint = EditorGUILayout.TextField("已登记检查点ID", _checkpoint);
            if (!string.IsNullOrEmpty(_objectError)) EditorGUILayout.HelpBox(_objectError, MessageType.Error);
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageError ? MessageType.Error : MessageType.Info);
        }

        private void DrawSceneCreation()
        {
            _newName = EditorGUILayout.TextField("新关名称", _newName);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("从模板新建")) Create(false);
                if (GUILayout.Button("复制当前关")) Create(true);
            }
        }

        private void DrawSceneMaterials()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (Role == EmberLevelPanelRole.Legacy) DrawSceneCreation();
                _category = GUILayout.Toolbar(_category, new[] { "地形", "机关", "背景", "装饰" });
                if (_category > 0)
                {
                    var adapters = EmberLevelAdapters.ObjectAdapters.Select(a => a.Id).ToArray();
                    if (_category == 1 && adapters.Length > 0)
                        _objectAdapter = adapters[EditorGUILayout.Popup("机关适配器", Mathf.Max(0, Array.IndexOf(adapters, _objectAdapter)), adapters)];
                    _materialPhysics = EditorGUILayout.Toggle("素材声明物理交互", _materialPhysics);
                    _allowRotation = EditorGUILayout.Toggle("允许旋转", _allowRotation);
                    _allowScale = EditorGUILayout.Toggle("允许缩放", _allowScale);
                    _allowMirror = EditorGUILayout.Toggle("允许镜像", _allowMirror);
                }
                if (_category > 0 && GUILayout.Button("将选中的 Prefab / Sprite 登记为素材")) Run(() =>
                {
                    var prefab = Selection.activeObject as GameObject; var sprite = Selection.activeObject as Sprite;
                    if (prefab != null && !PrefabUtility.IsPartOfPrefabAsset(prefab)) throw new InvalidOperationException("请选择项目中的 Prefab 资产。");
                    if (prefab == null && sprite == null) throw new InvalidOperationException("请先在 Project 中选择 Prefab 或 Sprite。");
                    string path = EditorUtility.SaveFilePanelInProject("登记素材", Selection.activeObject.name + "Material", "asset", "更新时选择原目录项，保持ID");
                    if (string.IsNullOrEmpty(path)) return;
                    var existing = AssetDatabase.LoadAssetAtPath<EmberLevelMaterial>(path); string id = existing != null ? existing.Id : Guid.NewGuid().ToString("N");
                    if (_category == 1 && EmberLevelAdapters.GetObject(_objectAdapter) == null) throw new InvalidOperationException("请先登记并选择支持该机关的编辑适配器。");
                    EmberLevelAssetService.SaveMaterial(path, id, m => m.Configure(id, Selection.activeObject.name, (EmberLevelMaterialKind)_category, prefab, sprite, null, adapterId: _category == 1 ? _objectAdapter : "", rotation: _allowRotation, scale: _allowScale, mirror: _allowMirror, hasPhysics: _materialPhysics)); Reload();
                });
                _search = EditorGUILayout.TextField("搜索素材", _search);
                _favoritesOnly = EditorGUILayout.Toggle("仅收藏", _favoritesOnly);
                foreach (var material in _materials.Where(m => (int)m.Kind == _category &&
                    (m.DisplayName + m.Description).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0 && (!_favoritesOnly || Favorite(m))))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(Favorite(material) ? "★" : "☆", GUILayout.Width(28))) EditorPrefs.SetBool(Key(material), !Favorite(material));
                        if (GUILayout.Button(new GUIContent(material.DisplayName, AssetPreview.GetMiniThumbnail(material.Prefab != null ? material.Prefab : material.Sprite), material.Description)))
                        { _material = material; _placing = true; EditorPrefs.SetString("Ember.Level.Recent." + Application.dataPath, material.Id); SceneView.RepaintAll(); }
                    }
                }
                if (_material != null) EditorGUILayout.HelpBox(_material.DisplayName + " — " + _material.Description + "\nScene点击放置，Esc取消。", MessageType.Info);
                _placing = EditorGUILayout.Toggle("启用 Scene 放置", _placing);
                if (_category > 0)
                {
                    _snap = EditorGUILayout.Toggle("网格吸附", _snap);
                    _snapStep = EditorGUILayout.FloatField("吸附步长", _snapStep);
                    _rotation = EditorGUILayout.FloatField("放置旋转 Z", _rotation);
                    _placementScale = EditorGUILayout.Vector3Field("放置缩放/镜像", _placementScale);
                }
                if (_category == 0)
                {
                    _map = (Tilemap)EditorGUILayout.ObjectField("目标 Tilemap", _map, typeof(Tilemap), true);
                    _erase = EditorGUILayout.Toggle("擦除", _erase); _rectangle = EditorGUILayout.Toggle("拖拽矩形", _rectangle);
                    if (GUILayout.Button("打开原生 Tile Palette")) Run(() => { if (!EditorApplication.ExecuteMenuItem("Window/2D/Tile Palette")) throw new InvalidOperationException("未安装/启用 Tile Palette 编辑包；可继续使用工作台绘制，不会自动安装依赖。"); });
                    if (GUILayout.Button("重建当前 Tilemap 接缝")) Run(() => { if (_map != null) _map.RefreshAllTiles(); });
                    DrawSize();
                }
                DrawSelection();
            }
            if (Role == EmberLevelPanelRole.Legacy) DrawSceneDiagnostics();
            EditorGUILayout.EndScrollView();
        }

        private void DrawSceneDiagnostics()
        {
            foreach (var diagnostic in _diagnostics)
                if (GUILayout.Button(diagnostic.RuleId + " · " + diagnostic.Message, EditorStyles.helpBox)) { Selection.activeObject = diagnostic.Target; EditorGUIUtility.PingObject(diagnostic.Target); }
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string Key(EmberLevelMaterial material) => "Ember.Level.Favorite." + Application.dataPath + "." + material.Id;
        private static bool Favorite(EmberLevelMaterial material) => EditorPrefs.GetBool(Key(material));
        private void Run(Action action) { try { action(); _message = ""; _messageError = false; } catch (Exception error) { _message = error.Message; _messageError = true; } Repaint(); }
        private void Reload()
        {
            _levels = EmberLevelAdapters.All.Where(a => string.IsNullOrEmpty(a.UnavailableReason)).SelectMany(a => a.Discover()).ToArray();
            _materials = EmberLevelAssetService.Find<EmberLevelMaterial>();
            string recent = EditorPrefs.GetString("Ember.Level.Recent." + Application.dataPath, "");
            if (_material == null) _material = _materials.FirstOrDefault(m => m.Id == recent);
        }
        private void Validate()
        {
            var list = Level == null ? new System.Collections.Generic.List<EmberLevelDiagnostic>() : EmberLevelAdapters.Get(Level.adapterId).Validate(Level, null).ToList();
            foreach (var duplicate in _materials.GroupBy(m => m.Id).Where(g => g.Count() > 1))
                list.Add(new EmberLevelDiagnostic("material.duplicate", "重复素材ID：" + duplicate.Key, EmberLevelSeverity.Error, duplicate.First()));
            if (_material?.Terrain?.Terrain != null)
                list.AddRange(EmberTerrainEditing.ValidateRules(_material.Terrain.Terrain).Select(m => new EmberLevelDiagnostic("terrain.rules", m, EmberLevelSeverity.Warning, _material.Terrain.Terrain)));
            _diagnostics = list.ToArray(); _message = _diagnostics.Length == 0 ? "本次检查未发现问题。" : "";
        }
        private void Create(bool duplicate)
        {
            Run(() =>
            {
                var adapter = Level != null ? EmberLevelAdapters.Get(Level.adapterId) : EmberLevelAdapters.All.First();
                string folder = EditorUtility.OpenFolderPanel("选择新关目录", Application.dataPath, "");
                if (string.IsNullOrEmpty(folder)) return;
                string relative = FileUtil.GetProjectRelativePath(folder);
                adapter.Create(relative, _newName, duplicate ? Level : null); Reload();
            });
        }
        private void DrawSize()
        {
            EditorGUILayout.Space(); EditorGUILayout.LabelField("制作尺寸预设（宽×高，世界单位）", EditorStyles.boldLabel);
            var selected = (EmberTerrainPreset)EditorGUILayout.ObjectField("更新已有预设", _sizePreset, typeof(EmberTerrainPreset), false);
            if (selected != _sizePreset)
            { _sizePreset = selected; if (selected != null) { _sizeId = selected.Id; _size = selected.Size; _anchor = selected.Anchor; _style = selected.Terrain; } }
            _sizeId = EditorGUILayout.TextField("稳定ID", _sizeId); _size = EditorGUILayout.Vector2Field("尺寸", _size);
            _anchor = EditorGUILayout.Vector2IntField("锚点（格偏移）", _anchor);
            _style = (EmberTerrainTile)EditorGUILayout.ObjectField("地形样式/网格/物理类型", _style, typeof(EmberTerrainTile), false);
            if (_style != null) RunSizePreview();
            if (GUILayout.Button("保存并登记尺寸")) Run(() =>
            {
                string path = _sizePreset != null ? AssetDatabase.GetAssetPath(_sizePreset) : EditorUtility.SaveFilePanelInProject("保存尺寸预设", _sizeId, "asset", "选择项目自有目录");
                if (string.IsNullOrEmpty(path)) return;
                _sizePreset = EmberLevelAssetService.SaveSize(path, _sizeId, _size, _anchor, _style);
                string catalogPath = System.IO.Path.ChangeExtension(path, null) + "Material.asset";
                EmberLevelAssetService.SaveMaterial(catalogPath, _sizeId, m => m.Configure(_sizeId, $"{_size.x}×{_size.y} {_style.Physics}", EmberLevelMaterialKind.Terrain, null, null, _sizePreset)); Reload();
            });
        }
        private void RunSizePreview()
        {
            try { var cell = _map != null ? EmberTerrainEditing.GetWorldCellSize(_map) : _style.CellSize; var count = EmberTerrainEditing.GetCellCount(_size, cell); EditorGUILayout.LabelField($"{(_map != null ? "目标世界格" : "未缩放参考格")} {cell} · 占格 {count.x}×{count.y} · {_style.Physics}"); }
            catch (Exception error) { EditorGUILayout.HelpBox(error.Message, MessageType.Warning); }
        }
        private void DrawSelection()
        {
            var selected = Selection.activeGameObject;
            if (selected == null || !selected.scene.IsValid()) return;
            EditorGUILayout.Space(); EditorGUILayout.LabelField("所选对象：" + selected.name, EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                // 对象/选择变化或 Undo 回滚会使当前 Inspector 与布局失效，下一帧重新绘制。
                if (GUILayout.Button("复制")) { Run(DuplicateSelection); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("删除")) { Run(DeleteSelection); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("锁定")) EmberLevelObjectEditing.SetEditorVisibility(selected, true, true);
                if (GUILayout.Button("解锁")) EmberLevelObjectEditing.SetEditorVisibility(selected, true, false);
                if (GUILayout.Button("隐藏")) EmberLevelObjectEditing.SetEditorVisibility(selected, false, false);
                if (GUILayout.Button("显示全部")) SceneVisibilityManager.instance.ShowAll();
            }
            var renderer = selected.GetComponent<SpriteRenderer>();
            if (renderer != null)
            {
                EditorGUI.BeginChangeCheck();
                var color = EditorGUILayout.ColorField("色调/透明度", renderer.color);
                var layers = SortingLayer.layers; int index = Array.FindIndex(layers, l => l.id == renderer.sortingLayerID);
                index = EditorGUILayout.Popup("Sorting Layer", Mathf.Max(0, index), layers.Select(l => l.name).ToArray());
                int order = EditorGUILayout.IntField("排序", renderer.sortingOrder);
                bool tiled = EditorGUILayout.Toggle("平铺覆盖", renderer.drawMode == SpriteDrawMode.Tiled);
                var size = EditorGUILayout.Vector2Field("覆盖尺寸", renderer.size);
                if (EditorGUI.EndChangeCheck()) Run(() => EmberLevelObjectEditing.ConfigureRenderer(renderer, color, layers[index].id, order, size, tiled));
                if (_category == 2 && GUILayout.Button("添加基础视差（默认关闭）")) Run(() =>
                { var layer = selected.GetComponent<EmberParallaxLayer>() ?? Undo.AddComponent<EmberParallaxLayer>(selected); Undo.RecordObject(layer, "视差基准"); layer.Configure(null, Vector2.zero, selected.transform.position); });
            }
            if (_inspector == null) _inspector = UnityEditor.Editor.CreateEditor(selected.transform);
            var parallax = selected.GetComponent<EmberParallaxLayer>();
            if (parallax != null)
            {
                EditorGUI.BeginChangeCheck();
                var camera = (Camera)EditorGUILayout.ObjectField("视差参考相机", parallax.ReferenceCamera, typeof(Camera), true);
                var factor = EditorGUILayout.Vector2Field("视差系数", parallax.Factor);
                var baseline = EditorGUILayout.Vector3Field("编辑基准位置", parallax.Baseline);
                if (EditorGUI.EndChangeCheck()) Run(() => { Undo.RecordObject(parallax, "配置视差"); parallax.Configure(camera, factor, baseline); PrefabUtility.RecordPrefabInstancePropertyModifications(parallax); EditorSceneManager.MarkSceneDirty(selected.scene); });
                _cameraPreview = EditorGUILayout.Vector2Field("预览相机位移（不落盘）", _cameraPreview);
                if (GUILayout.Button("重置预览")) _cameraPreview = Vector2.zero;
            }
            _inspector.OnInspectorGUI();
            EditorGUILayout.HelpBox("机关参数与Collider范围使用原生Inspector/Scene手柄；读取实际组件，支持Prefab覆写与Undo。", MessageType.None);
        }
        // 拖动时仅收集格子，切房、失权或取消时不触碰其他工具的全局 Undo。
        private sealed class TerrainStroke
        {
            internal Tilemap map;
            internal EmberTerrainPreset preset;
            internal bool erase,rectangle;
            internal SceneView view;
            internal int control;
            internal readonly List<Vector3Int> cells=new();
        }

        private void CancelStroke()
        {
            var stroke=_stroke;
            _stroke=null;
            if (stroke!=null && stroke.control!=0 && GUIUtility.hotControl==stroke.control)
                GUIUtility.hotControl=0;
        }

        private bool CheckStroke(SceneView view,EventType type,bool alt,int button,int capture)
        {
            if (_stroke==null) return false;
            bool same=_stroke.view==view;
            if (type==EventType.MouseDown || alt ||
                same && (capture!=_stroke.control ||
                    type is EventType.MouseLeaveWindow or EventType.Ignore ||
                    (type==EventType.MouseDrag || type==EventType.MouseUp) && button!=0))
            {
                CancelStroke();
                return false;
            }
            return same;
        }

        internal bool ContinueStroke(SceneView view,EventType type,bool alt,int button,int capture,
            Vector3Int cell,Action<Vector3Int> submit)
        {
            if (!CheckStroke(view,type,alt,button,capture)) return false;
            if (type==EventType.MouseDrag)
            {
                if (!_stroke.rectangle && cell!=_stroke.cells.Last()) _stroke.cells.Add(cell);
                return true;
            }
            if (type!=EventType.MouseUp || button!=0) return false;
            try { submit(cell); }
            finally { CancelStroke(); }
            return true;
        }

        private void CommitStroke(Vector3Int cell)
        {
            var stroke=_stroke;
            CancelStroke();
            if (stroke==null) return;
            if (stroke.rectangle)
            {
                var min=Vector3Int.Min(stroke.cells[0],cell);
                var max=Vector3Int.Max(stroke.cells[0],cell);
                EmberTerrainEditing.Paint(stroke.map,new BoundsInt(min,max-min+Vector3Int.one),stroke.preset.Terrain,stroke.erase);
                return;
            }

            // Stamp 每次同步创建一组。只合并本次 MouseUp 内连续的自有组。
            int first=-1,previous=Undo.GetCurrentGroup();
            bool contiguous=true;
            try
            {
                foreach (var point in stroke.cells)
                {
                    EmberTerrainEditing.Stamp(stroke.map,point,stroke.preset,stroke.erase);
                    int current=Undo.GetCurrentGroup();
                    contiguous &= current==previous+1;
                    if (first<0) first=current;
                    previous=current;
                }
            }
            finally
            {
                if (contiguous && first>=0 && first<previous && Undo.GetCurrentGroup()==previous)
                    Undo.CollapseUndoOperations(first);
            }
        }
        private void DuplicateSelection() => Selection.activeGameObject = EmberLevelObjectEditing.Duplicate(Selection.activeGameObject);
        private void DeleteSelection() => EmberLevelObjectEditing.Delete(Selection.activeGameObject);
        private void DrawSelectedScene()
        {
            var selected = Selection.activeGameObject;
            if (selected != null) EmberLevelAdapters.ResolveObject(selected)?.DrawScene(selected);
        }
        internal bool VerifyAccess()
        {
            if (HasAccess) return true;
            if (Binding!=null)
            {
                SceneView.duringSceneGui-=SceneGUI;
                CancelStroke();
                Workspace.CheckRevocation();
                Binding.Dispose();
                Binding=null;
                _renderer=null;
            }
            return false;
        }

        internal void Reenter()
        {
            if (!this || !HasAccess) throw new InvalidOperationException("工作台授权不可用");
            Workspace.Attach(this);
            SceneView.duringSceneGui-=SceneGUI;
            _sceneToolsReady = false;
            _blocked=null;
            if (Role!=EmberLevelPanelRole.Legacy) return;
            SceneView.duringSceneGui+=SceneGUI;
            Reload();
        }

        private void SceneGUI(SceneView view)
        {
            if (!VerifyAccess() || !Workspace.Attached(this) || Editing ||
                Role != EmberLevelPanelRole.Legacy && !UsesSceneTools())
            { CancelStroke(); return; }
            if (Selection.activeGameObject != null)
            {
                var selected = Selection.activeGameObject;
                try { DrawSelectedScene(); if (_objectError.Length > 0) { _objectError = ""; Repaint(); } }
                catch (Exception error) { if (_objectError != error.Message) { _objectError = error.Message; Repaint(); } Handles.Label(selected.transform.position, error.Message); }
                var layer = selected.GetComponent<EmberParallaxLayer>(); var renderer = selected.GetComponent<SpriteRenderer>();
                if (layer != null && renderer != null)
                {
                    Handles.color = Color.yellow;
                    var delta = layer.Evaluate(_cameraPreview, Vector3.zero) - selected.transform.position;
                    Handles.DrawWireCube(renderer.bounds.center + delta, renderer.bounds.size);
                    Handles.Label(renderer.bounds.center + delta, "视差预览 · 不修改场景");
                    var camera = layer.ReferenceCamera;
                    if (camera != null && camera.orthographic)
                        Handles.DrawWireCube(camera.transform.position + (Vector3)_cameraPreview, new Vector3(camera.orthographicSize * 2 * camera.aspect, camera.orthographicSize * 2, 0));
                }
            }
            if (!_placing || _material == null || EditorApplication.isPlayingOrWillChangePlaymode || !EmberLevelAdapters.All.Any(a => string.IsNullOrEmpty(a.UnavailableReason)))
            { CancelStroke(); return; }
            if (_stroke!=null && (_stroke.map!=_map || !_map || _stroke.preset!=_material.Terrain ||
                _stroke.erase!=_erase || _stroke.rectangle!=_rectangle))
                CancelStroke();
            var ev = Event.current;
            if (ev.rawType==EventType.MouseDown || ev.rawType==EventType.MouseLeaveWindow ||
                ev.type==EventType.Used && ev.rawType==EventType.MouseUp) CancelStroke();
            else CheckStroke(view,ev.type,ev.alt,ev.button,GUIUtility.hotControl);
            if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { CancelStroke(); _placing = false; ev.Use(); Repaint(); return; }
            var ray = HandleUtility.GUIPointToWorldRay(ev.mousePosition);
            var normal = _map != null && _material.Kind == EmberLevelMaterialKind.Terrain ? _map.transform.forward : Vector3.forward;
            var plane = new Plane(normal, _map != null ? _map.transform.position : Vector3.zero);
            if (!plane.Raycast(ray, out float distance))
            {
                if (ev.type==EventType.MouseUp) CancelStroke();
                return;
            }
            Vector3 position = ray.GetPoint(distance);
            if (_material.Kind != EmberLevelMaterialKind.Terrain && _snap && float.IsFinite(_snapStep) && _snapStep > 0)
            { position.x = Mathf.Round(position.x / _snapStep) * _snapStep; position.y = Mathf.Round(position.y / _snapStep) * _snapStep; }
            Vector3Int cell = _map != null ? _map.WorldToCell(position) : Vector3Int.zero;
            if (_material.Kind == EmberLevelMaterialKind.Terrain && _map != null && _material.Terrain != null)
            {
                Vector2Int count;
                try { count = EmberTerrainEditing.GetCellCount(_material.Terrain.Size, EmberTerrainEditing.GetWorldCellSize(_map)); }
                catch (Exception error) { CancelStroke(); Handles.Label(position, error.Message); return; }
                Handles.color = _erase ? Color.red : Color.cyan;
                var origin = cell - new Vector3Int(_material.Terrain.Anchor.x, _material.Terrain.Anchor.y, 0);
                var start = _map.CellToWorld(origin);
                var corners = new[] { start, _map.CellToWorld(origin + new Vector3Int(count.x,0,0)), _map.CellToWorld(origin + new Vector3Int(count.x,count.y,0)), _map.CellToWorld(origin + new Vector3Int(0,count.y,0)), start };
                Handles.DrawAAPolyLine(corners);
                if (_stroke!=null && _stroke.view==view && Event.current.type==EventType.Repaint)
                {
                    foreach (var point in _stroke.cells)
                    {
                        var prior=_map.CellToWorld(point-new Vector3Int(_material.Terrain.Anchor.x,_material.Terrain.Anchor.y,0));
                        Handles.DrawAAPolyLine(corners.Select(p=>p+prior-start).ToArray());
                    }
                }
                Handles.Label(start, $"{_material.Terrain.Size.x}×{_material.Terrain.Size.y} · {count.x}×{count.y}格");
            }
            else { Handles.color = Color.cyan; Handles.DrawWireDisc(position, normal, .3f); Handles.Label(position, _material.DisplayName); }
            int control=GUIUtility.GetControlID("EmberTerrainStroke".GetHashCode(),FocusType.Passive);
            HandleUtility.AddDefaultControl(control);
            if (ev.button == 0 && !ev.alt && ev.type == EventType.MouseDown && GUIUtility.hotControl==0)
            {
                CancelStroke();
                Run(() =>
                {
                    if (_material.Kind != EmberLevelMaterialKind.Terrain) { EmberLevelObjectEditing.Place(_material, SceneManager.GetActiveScene(), position, Quaternion.Euler(0, 0, _rotation), _placementScale); return; }
                    EmberTerrainEditing.Validate(_map,_material.Terrain.Terrain);
                    _stroke=new TerrainStroke { view=view,map=_map,preset=_material.Terrain,erase=_erase,rectangle=_rectangle,control=control };
                    GUIUtility.hotControl=control;
                    _stroke.cells.Add(cell);
                }); ev.Use();
            }
            else if (_stroke!=null && ContinueStroke(view,ev.type,ev.alt,ev.button,GUIUtility.hotControl,
                cell,p=>Run(()=>CommitStroke(p))))
                ev.Use();
            view.Repaint();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void Open() => FindWindow();
        #endregion
    }
}
