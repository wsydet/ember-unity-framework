using System;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public sealed partial class HiddenObjectAuthoringWindow
    {
        #region 内部方法
        private void LevelEditor()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.LabelField(_draftLevel.Title + " · " + _draftLevel.Id, EditorStyles.boldLabel);
            DifficultyEditor();
            EffectsEditor();
            PropertyTaskComposer();
            using var so = new SerializedObject(_draftLevel);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(so.FindProperty("_title"), new GUIContent("关卡名称"));
            EditorGUILayout.HelpBox("稳定ID用于存档；修改ID视为新关卡，未知历史保留但不会自动迁移。", MessageType.Info);
            EditorGUILayout.PropertyField(so.FindProperty("_id"), new GUIContent("稳定ID"));
            EditorGUILayout.PropertyField(so.FindProperty("_mode"), new GUIContent("推进方式"));
            using (new EditorGUILayout.HorizontalScope())
            { EditorGUILayout.PrefixLabel("同时开放槽数"); for (int s = 1; s <= 3; s++) if (GUILayout.Toggle(so.FindProperty("_slots").intValue == s, s.ToString(), "Button")) so.FindProperty("_slots").intValue = s; }
            if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); Dirty(); }
            EditorGUILayout.HelpBox("模式切换保留原任务顺序/组号草稿；分组模式需要连续0起每组1~3条。切换后先预览，不会自动重写任务。", MessageType.None);
            var tasks = so.FindProperty("_tasks");
            for (int i = 0; i < tasks.arraySize; i++)
            {
                using (new EditorGUILayout.VerticalScope("box"))
                {
                    var task = tasks.GetArrayElementAtIndex(i);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField((i + 1) + ". " + task.FindPropertyRelative("_title").stringValue, EditorStyles.boldLabel);
                        if (i > 0 && GUILayout.Button("↑", GUILayout.Width(30))) { tasks.MoveArrayElement(i, i - 1); so.ApplyModifiedProperties(); Dirty(); GUIUtility.ExitGUI(); }
                        if (i + 1 < tasks.arraySize && GUILayout.Button("↓", GUILayout.Width(30))) { tasks.MoveArrayElement(i, i + 1); so.ApplyModifiedProperties(); Dirty(); GUIUtility.ExitGUI(); }
                        if (GUILayout.Button("移除", GUILayout.Width(50))) { tasks.DeleteArrayElementAtIndex(i); so.ApplyModifiedProperties(); Dirty(); GUIUtility.ExitGUI(); }
                    }
                    EditorGUI.BeginChangeCheck();
                    var oldTaskIcon=_draftLevel.Tasks[i].Icon;bool oldSpecifiedIcon=_draftLevel.Tasks[i].ShowSpecifiedItemIcon;
                    foreach (string field in new[] { "_id", "_title", "_count", "_reward", "_group", "_intentionalOverlap" }) EditorGUILayout.PropertyField(task.FindPropertyRelative(field));
                    EditorGUILayout.PropertyField(task.FindPropertyRelative("_icon"),new GUIContent("显式任务图标（可空）"));
                    EditorGUILayout.PropertyField(task.FindPropertyRelative("_showSpecifiedItemIcon"),new GUIContent("纯指定物品兼容：显示指定图"));
                    if(EditorGUI.EndChangeCheck())
                    {string conflict=PropertyDependencyConflict();if(conflict.Length>0){_message=conflict;so.Update();}else{so.ApplyModifiedProperties();if(oldTaskIcon!=_draftLevel.Tasks[i].Icon||oldSpecifiedIcon!=_draftLevel.Tasks[i].ShowSpecifiedItemIcon)CapturePropertyDependency();Dirty();}}
                    string taskKey=task.FindPropertyRelative("_id").stringValue;bool advanced=_advancedPropertyTasks.Contains(taskKey);bool nextAdvanced=EditorGUILayout.Foldout(advanced,"高级：指定物品 / 嵌套原条件树",true);
                    if(nextAdvanced!=advanced){if(nextAdvanced)_advancedPropertyTasks.Add(taskKey);else _advancedPropertyTasks.Remove(taskKey);}
                    if(nextAdvanced){EditorGUI.BeginChangeCheck();EmberConditionEditor.Draw(task.FindPropertyRelative("_condition"), HiddenObjectPlan.Conditions(_draftCatalog));if(EditorGUI.EndChangeCheck()){string conflict=PropertyDependencyConflict();if(conflict.Length>0){_message=conflict;so.Update();}else{so.ApplyModifiedProperties();CapturePropertyDependency();Dirty();}}}
                    using(new EditorGUI.DisabledScope(_propertyRuleIds.Count==0))if(GUILayout.Button("把上方属性组合用于本任务")){ApplyPropertyRule(i);GUIUtility.ExitGUI();}
                    try
                    {
                        var matches = HiddenObjectPlan.MatchingItems(_draftLevel, i);
                        PropertyTaskDiagnostics(i);
                        EditorGUILayout.LabelField("池内匹配 " + matches.Count + " 种 · 需求 " + _draftLevel.Tasks[i].Count + (_plan == null ? "" : " · 保证B+冗余=" + _plan.Tasks[i].Guarantee + " / 实际N=" + _plan.Tasks[i].Supply));
                        using (new EditorGUILayout.HorizontalScope()) foreach (var item in matches.Take(14)) GUILayout.Label(new GUIContent(Thumbnail(item), item.Title), GUILayout.Width(34), GUILayout.Height(34));
                        for (int j = 0; j < i; j++)
                        {
                            var other = HiddenObjectPlan.MatchingItems(_draftLevel, j); var overlap = matches.Where(m => other.Any(o => o.Id == m.Id)).ToArray();
                            if (overlap.Length == 0) continue;
                            EditorGUILayout.LabelField("与任务 " + (j + 1) + " 交集 " + overlap.Length + " 种" + (_draftLevel.Tasks[i].IntentionalOverlap ? "（有意重叠）" : "（未标记的重叠，请核对）"), EditorStyles.wordWrappedMiniLabel);
                            using (new EditorGUILayout.HorizontalScope()) foreach (var item in overlap) GUILayout.Label(new GUIContent(Thumbnail(item), item.Title), GUILayout.Width(30), GUILayout.Height(30));
                        }
                    }
                        catch (Exception e) { if (GUILayout.Button("! " + e.Message + " · 定位物品池", EditorStyles.wordWrappedLabel)) { _tab = 0; _search = ""; _tagFilters.Clear(); Selection.activeObject = _sourceLevel; } }
                }
            }
            _legacyTaskCreate=EditorGUILayout.Foldout(_legacyTaskCreate,"高级兼容：添加指定物品任务",true);
            if (_legacyTaskCreate && GUILayout.Button("添加指定物品任务（默认稳定ID）"))
            {
                var source = _draftLevel.Tasks.ToList(); string itemId = _draftLevel.Pool.FirstOrDefault() ?? _draftCatalog.Items[0].Id;
                source.Add(new HiddenObjectTask("task-" + Guid.NewGuid().ToString("N").Substring(0, 10), "寻找 " + itemId, 1, HiddenObjectPlan.ItemCondition(itemId), _draftLevel.Tasks.Count == 0 ? 0 : _draftLevel.Tasks[_draftLevel.Tasks.Count - 1].Group));
                string json = UnityEngine.JsonUtility.ToJson(new TaskContainer { tasks = source.ToArray() });
                using var temp = new SerializedObject(_draftLevel); var arr = temp.FindProperty("_tasks"); arr.arraySize++;
                var added = arr.GetArrayElementAtIndex(arr.arraySize - 1); added.FindPropertyRelative("_id").stringValue = source.Last().Id;
                added.FindPropertyRelative("_title").stringValue = source.Last().Title; added.FindPropertyRelative("_count").intValue = 1;
                var expression = added.FindPropertyRelative("_condition"); SetSimpleCondition(expression, "item", itemId);
                temp.ApplyModifiedProperties(); Dirty();
            }
            EditorGUILayout.Space(); EditorGUILayout.LabelField("时间 / 库存 / 布局 / 道具 / 手感", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            foreach (string field in new[] { "_sensitivity", "_damping", "_tutorial" }) EditorGUILayout.PropertyField(so.FindProperty(field));
            if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); Dirty(); }
            EditorGUILayout.HelpBox("属性目录和赋予在物品库的“属性：创建 / 管理 / 赋予”维护；这里不另编辑Tags投影。",MessageType.None);
            if (GUILayout.Button("生成 / 校验完整关卡")) { _tab = 3; Generate(); }
            EditorGUILayout.EndScrollView();
        }
        [Serializable] private sealed class TaskContainer { public HiddenObjectTask[] tasks; }
        private void SetSimpleCondition(SerializedProperty expression, string kind, string value)
        {
            expression.FindPropertyRelative("_root").stringValue = "root"; var nodes = expression.FindPropertyRelative("_nodes"); nodes.arraySize = 1;
            var node = nodes.GetArrayElementAtIndex(0); node.FindPropertyRelative("_id").stringValue = "root"; node.FindPropertyRelative("_kind").stringValue = kind;
            node.FindPropertyRelative("_children").arraySize = 0; var parameters = node.FindPropertyRelative("_parameters"); parameters.arraySize = 1;
            var parameter = parameters.GetArrayElementAtIndex(0); parameter.FindPropertyRelative("_name").stringValue = "id";
            parameter.FindPropertyRelative("_type").intValue = (int)Ember.Core.Fsm.EmberConditionValueKind.Text; parameter.FindPropertyRelative("_text").stringValue = value;
        }
        private void ChaptersEditor()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox("章节与关卡引用按列表顺序开放。可展开章节、修改名称、调整数组顺序；ID保持稳定。左侧可复制创建新关卡，再在此调整引用。", MessageType.Info);
            using var so = new SerializedObject(_draftChapters); EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(so.FindProperty("_chapters"), new GUIContent("章节 → 关卡（有序）"), true);
            if (EditorGUI.EndChangeCheck()) { so.ApplyModifiedProperties(); Dirty(); }
            if(GUILayout.Button("新增章节草稿"))
            {
                var chapters=so.FindProperty("_chapters");chapters.arraySize++;var chapter=chapters.GetArrayElementAtIndex(chapters.arraySize-1);
                chapter.FindPropertyRelative("_id").stringValue="chapter-"+Guid.NewGuid().ToString("N").Substring(0,10);chapter.FindPropertyRelative("_title").stringValue="新章节";chapter.FindPropertyRelative("_levels").arraySize=0;
                so.ApplyModifiedProperties();Dirty();_message="已新增稳定ID章节草稿；引用至少一个关卡后再校验。";
            }
            if (GUILayout.Button("校验章节唯一ID和开放链"))
            { try { RequireEffectDependency();_draftChapters.Validate(); _message = "章节链合法；首章首关开放，按以上顺序推进。"; } catch (Exception e) { _message = e.Message; } }
            EditorGUILayout.EndScrollView();
        }
        private void Generate()
        {
            if (!Allowed || _draftLevel == null) return;
            CheckClickWindow();
            CancelGeneration();_preview?.Dispose(); _preview = null; _plan = null;
            try { RequireEffectDependency();RequirePropertyDependency();_draftChapters.Validate();_generationJob=new HiddenObjectGenerationJob(_draftLevel,_seed);_diagnostic="正在有界分片生成，可修改参数取消……";EditorApplication.update+=GenerateStep; }
            catch (Exception e) { GenerationFailed(e); }
            Repaint();
        }
        private void PreviewEditor()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                _interactionPreview=GUILayout.Toggle(_interactionPreview,"辅助命中",GUILayout.Width(85));
                if(_motionPreview!=null)_motionPreview.UseAssist=_interactionPreview;
                int nextSeed=EditorGUILayout.IntField("固定 Seed",_seed);if(nextSeed!=_seed){CancelGeneration();_preview?.Dispose();_preview=null;_plan=null;_diagnostic="Seed已变更，请重新生成";_seed=nextSeed;} if (GUILayout.Button("生成", GUILayout.Width(80))) Generate();
                if (GUILayout.Button("下一个 Seed", GUILayout.Width(100))) { _seed++; Generate(); }
                if (GUILayout.Button("任务 / 参数", GUILayout.Width(100))) _tab = 1;
            }
            if (_diagnostic.Length > 0)
            {
                EditorGUILayout.HelpBox(_diagnostic, _generationJob!=null?MessageType.Info:MessageType.Error);
                if(_failureDetails.Length>0)
                {
                    EditorGUILayout.SelectableLabel(_failureDetails,EditorStyles.textArea,GUILayout.Height(180));
                    if(GUILayout.Button("导出失败轮次/实例/分布域与拒绝统计"))
                    {
                        string root="Library/HiddenObjectPreviews/failure-"+Guid.NewGuid().ToString("N");System.IO.Directory.CreateDirectory(root);
                        System.IO.File.WriteAllText(root+"/details.json",_failureDetails);System.IO.File.WriteAllText(root+"/level.json",JsonUtility.ToJson(_draftLevel,true));System.IO.File.WriteAllText(root+"/catalog.json",JsonUtility.ToJson(_draftCatalog,true));System.IO.File.WriteAllText(root+"/seed.txt",_seed.ToString());_message="失败诊断已导出 "+root;
                    }
                }
                if (GUILayout.Button("定位关卡与字段")) { Selection.activeObject = _sourceLevel; EditorGUIUtility.PingObject(_sourceLevel); _tab = 1; }
                using (new EditorGUI.DisabledScope(true)) GUILayout.Button("进入正式试玩（先修正以上错误并保存）"); return;
            }
            if (_plan == null) { EditorGUILayout.HelpBox("生成冻结计划后，可查看完整供给、布局和任务预演。预演只改临时会话，不写进度或资产。", MessageType.Info); return; }
            EditorGUILayout.LabelField("算法v" + HiddenObjectPlan.ALGORITHM_VERSION + " · " + _plan.Spawns.Count + "实例 · 密度" + _plan.Density.ToString("F3") + " · 最小" + _plan.MinimumLogicalPixels.ToString("F1") + "px · " + _plan.GenerationMilliseconds.ToString("F2") + "ms · 尝试" + _plan.Attempts);
            EditorGUILayout.LabelField("冻结可玩规格："+_plan.Viewport);
            if(_plan.Continuity!=null){var c=_plan.Continuity;EditorGUILayout.LabelField("真实alpha窗口：最差/全局="+c.WindowCoverageRatio.ToString("F3")+" · 厚空矩形="+c.MaxThickEmptyRectFraction.ToString("P1")+" · 栅格="+c.Columns+"×"+c.Rows+" · 量化≈"+c.QuantizationLogicalPixels+"逻辑px");}
            DistributionControls();
            MotionControls();
            using (new EditorGUILayout.HorizontalScope())
            {
                _zoom = EditorGUILayout.Slider("缩放", _zoom, .5f, 4);
                if (GUILayout.Button("重置预演")) { StopMotionPreview();_preview.Dispose(); _preview = new HiddenObjectSession(_plan, 1); }
                if (GUILayout.Button("预演 +1秒")) _preview.Tick(1);
                if (GUILayout.Button("预演加时")) _preview.TryAddTime(1);
                if (GUILayout.Button("预演清除干扰")) _preview.TryClear(1);
            }
            var canvas = GUILayoutUtility.GetRect(400, 310, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)); EditorGUI.DrawRect(canvas, new Color(.075f, .12f, .19f));
            Rect? selectedView=null;
            if(_representativeView>0){var views=HiddenObjectPreviewExport.RepresentativeViews(_plan);selectedView=views[Mathf.Clamp(_representativeView-1,0,views.Count-1)].view;}
            if(_motionPreview!=null)selectedView=_plan.ScrollFrame.View(_motionPreview.CenterWorld);
            if(selectedView.HasValue){var size=selectedView.Value.size;float fit=Mathf.Min(canvas.width/size.x,canvas.height/size.y);var fitted=size*fit;canvas=new Rect(canvas.center-fitted*.5f,fitted);}
            GUI.BeginClip(canvas);float scale=Mathf.Min(canvas.width/_plan.Region.width,canvas.height/_plan.Region.height)*_zoom;
            var offset=canvas.size*.5f+_pan;
            if(selectedView.HasValue){var view=selectedView.Value;scale=Mathf.Min(canvas.width/view.width,canvas.height/view.height);var delta=view.center-_plan.Region.center;offset=canvas.size*.5f-new Vector2(delta.x,-delta.y)*scale;}
            Vector2 Point(Vector2 world) => HiddenObjectPreviewGeometry.ToCanvas(world, _plan.Region.center, offset, scale);
            Handles.BeginGUI(); Handles.color = Color.gray; var a = Point(_plan.Region.min); var b = Point(_plan.Region.max); Handles.DrawWireCube((a + b) * .5f, new Vector3(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y))); Handles.EndGUI();
            if(_showBsp||_showDensity)foreach(var leaf in _plan.Report.Leaves)
            {var p=Point(leaf.Region.min);var q=Point(leaf.Region.max);var r=Rect.MinMaxRect(Mathf.Min(p.x,q.x),Mathf.Min(p.y,q.y),Mathf.Max(p.x,q.x),Mathf.Max(p.y,q.y));if(_showDensity){EditorGUI.DrawRect(r,new Color(.8f,.3f,.05f,Mathf.Clamp01(leaf.VisibleCoverage)*.65f));GUI.Label(new Rect(r.x+3,r.y+3,150,20),leaf.VisibleCoverage.ToString("P0")+" · "+leaf.Actual+"/"+leaf.Quota,EditorStyles.whiteMiniLabel);}if(_showBsp){Handles.BeginGUI();Handles.color=Color.cyan;Handles.DrawWireCube(r.center,r.size);Handles.EndGUI();}}
            _previewSprites ??= new HiddenObjectPreviewSprites();
            foreach (var spawn in _plan.Spawns)
            {
                var player=_motionPreview?.Players[spawn.InstanceId];
                if (player==null?!_preview.IsAlive(spawn.InstanceId):player.Hidden) continue;
                var currentMatrix=player?.WorldMatrix??HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);
                float currentAngle=Mathf.Atan2(currentMatrix.m10,currentMatrix.m00)*Mathf.Rad2Deg,currentScale=new Vector2(currentMatrix.m00,currentMatrix.m10).magnitude;
                var item = _plan.Items[spawn.ItemIndex]; var center = Point(currentMatrix.MultiplyPoint3x4(Vector2.zero));
                var rect = HiddenObjectPreviewGeometry.SpriteRect(item.Sprite, center, currentScale, scale);
                GUI.color = !_showTargetColors?Color.white:_preview.MatchesCurrent(spawn.InstanceId)?Color.white:_plan.Tasks.Any(t=>t.MatchesItem(spawn.ItemIndex))?new Color(.6f,.9f,1f):new Color(.55f,.62f,.7f);
                if(player!=null)GUI.color*=player.Pose.Tint;
                var matrix = GUI.matrix;
                try
                {
                    GUIUtility.RotateAroundPivot(-currentAngle, center);
                    GUI.DrawTexture(rect, _previewSprites.Get(item.Sprite), ScaleMode.StretchToFill, true);
                }
                finally { GUI.matrix = matrix; }
                if(_showContours){Handles.BeginGUI(); Handles.color = new Color(.9f, .7f, .2f, .7f);
                foreach(var contour in item.Contours)for (int v = 0; v < contour.Points.Count; v++)
                { var p = Point(currentMatrix.MultiplyPoint3x4(contour.Points[v])); var q = Point(currentMatrix.MultiplyPoint3x4(contour.Points[(v + 1) % contour.Points.Count])); Handles.DrawLine(p, q); }
                Handles.EndGUI();}
                if(player!=null&&_motionOverlay)
                {
                    Handles.BeginGUI();Handles.color=new Color(.2f,.8f,1,.5f);
                    var basis=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);
                    Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);
                    foreach(var contour in item.Contours)for(int v=0;v<contour.Points.Count;v++)
                    {var w=(Vector2)basis.MultiplyPoint3x4(contour.Points[v]);min=Vector2.Min(min,w);max=Vector2.Max(max,w);Handles.DrawLine(Point(w),Point(basis.MultiplyPoint3x4(contour.Points[(v+1)%contour.Points.Count])));}
                    Handles.color=new Color(.25f,1,.45f,.7f);foreach(var contour in item.Contours)for(int v=0;v<contour.Points.Count;v++)Handles.DrawLine(Point(currentMatrix.MultiplyPoint3x4(contour.Points[v])),Point(currentMatrix.MultiplyPoint3x4(contour.Points[(v+1)%contour.Points.Count])));
                    min-=Vector2.one*spawn.MotionPadding;max+=Vector2.one*spawn.MotionPadding;
                    var aabbA=Point(min);var aabbB=Point(max);Handles.color=new Color(.8f,.5f,1,.35f);Handles.DrawWireCube((aabbA+aabbB)*.5f,new Vector3(Mathf.Abs(aabbA.x-aabbB.x),Mathf.Abs(aabbA.y-aabbB.y)));
                    if(player.Pinned){var pin=Point(player.Pin);Handles.color=Color.green;Handles.DrawLine(pin-Vector2.right*5,pin+Vector2.right*5);Handles.DrawLine(pin-Vector2.up*5,pin+Vector2.up*5);}
                    Handles.EndGUI();
                }
            }
            GUI.color = Color.white;
            bool inside=new Rect(0,0,canvas.width,canvas.height).Contains(Event.current.mousePosition);
            if(_motionPreview!=null)
            {
                var ev=Event.current;var logical=new Vector2(ev.mousePosition.x,-ev.mousePosition.y)/scale*(2*_plan.Viewport.LogicalPixelsPerWorld);
                var world=HiddenObjectPreviewGeometry.FromCanvas(ev.mousePosition,_plan.Region.center,offset,scale);
                if(ev.type is EventType.MouseDown or EventType.MouseDrag or EventType.MouseUp)TraceMotionInput(ev,logical,world);
                if(ev.type==EventType.MouseDown&&ev.button==0&&inside){_motionPreview.Down(0,logical,world,EditorApplication.timeSinceStartup);WakeMotionPreview();ev.Use();}
                else if(ev.type==EventType.MouseDrag&&ev.button==0){if(inside)_motionPreview.Move(0,logical,EditorApplication.timeSinceStartup,1/(2*_plan.Viewport.LogicalPixelsPerWorld));else _motionPreview.Cancel();WakeMotionPreview();ev.Use();}
                else if(ev.type==EventType.MouseUp&&ev.button==0){if(inside)_motionPreview.Up(0,logical,world);else _motionPreview.Cancel();WakeMotionPreview();ev.Use();}
                else if(ev.type is EventType.MouseLeaveWindow or EventType.Ignore){_motionPreview.Cancel();WakeMotionPreview();}
            }
            else
            {
            if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && new Rect(0, 0, canvas.width, canvas.height).Contains(Event.current.mousePosition))
            {
                var world = HiddenObjectPreviewGeometry.FromCanvas(Event.current.mousePosition, _plan.Region.center, offset, scale);
                int selected = HiddenObjectPreviewGeometry.Hit(_plan, _preview, world,_interactionPreview);
                if (selected >= 0) { var delta = _preview.TryCollect(1, selected); _message = InstanceDetails(selected)+" · 当前推进mask=" + delta.AdvancedTasks + " · 完成mask=" + delta.CompletedTasks; }
                Event.current.Use();
            }
            }
            if (Event.current.type == EventType.MouseDrag && Event.current.button == 1) { _pan += Event.current.delta; Event.current.Use(); Repaint(); }
            GUI.EndClip();
            EditorGUILayout.LabelField((_motionPreview==null?"静态：左键收集；右键平移。状态 ":"动态：左键按压/抬起收集，按所选模式拖动相机；辅助命中按开关判定。状态 ") + _preview.Outcome + " · 剩余 " + _preview.RemainingSeconds.ToString("F1"));
            _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, GUILayout.Height(150));
            for (int i = 0; i < _plan.Tasks.Count; i++)
            { var t = _plan.Tasks[i]; EditorGUILayout.LabelField((_preview.IsActive(i) ? "▶ " : _preview.Count(i) == t.Required ? "✓ " : "· ") + t.Title + " · " + _preview.Count(i) + "/" + t.Required + " · 保证=" + t.Guarantee + " 实际=" + t.Supply + " · 带="+_plan.Report.TargetBands[i]+" 首屏="+_plan.Report.FirstScreen[i]+" 代表邻域="+_plan.Report.Neighbours[i]+" · " + t.Id); }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("正式试玩从 FrameworkScene 启动；预览使用同一Generate/Session核心。先保存配置，再用首页选择关卡。", MessageType.None);
        }
        #endregion
    }

    [CustomEditor(typeof(HiddenObjectLevel))]
    internal sealed class HiddenObjectLevelInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var level = (HiddenObjectLevel)target; EditorGUILayout.LabelField(level.Title + " · " + level.Id);
            EditorGUILayout.LabelField(level.Mode + " · " + level.Tasks.Count + "任务 · " + level.Pool.Count + "物品种类");
            using (new EditorGUI.DisabledScope(!HiddenObjectAuthoringWindow.Allowed))
                if (GUILayout.Button("在寻物制作中心定位")) HiddenObjectAuthoringWindow.Open(level);
        }
    }
}
