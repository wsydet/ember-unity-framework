using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

using Ember.LevelAuthoring.Editor.Editing;

namespace Ember.LevelAuthoring.Editor
{
    public partial class EmberLevelWorkbench
    {
        #region 内部参数
        private static EmberWorkbenchSession Workspace => EmberWorkbenchSession.Shared;
        private EmberRoomCanvas _room => Workspace.Attached(this)?Workspace.Room:null;
        [NonSerialized] private Renderer _renderer;
        [NonSerialized] private string _blocked;
        [NonSerialized] private int _entryIndex;
        [NonSerialized] private string _entryError;
        private bool Editing => _room!=null || _blocked!=null;
        [NonSerialized] internal EmberWorkbenchSession.Binding Binding;
        public EmberRoomCanvas Current => Binding?.Current;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static EmberLevelWorkbench FindWindow()
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
            var window=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().FirstOrDefault(w=>w.Role==EmberLevelPanelRole.Legacy && Workspace.Attached(w))
                ?? CreateInstance<EmberLevelWorkbench>();
            window.Show();
            window.Focus();
            return window;
        }

        private void Update()
        {
            if (Dormant) return;
            FollowEditingTemplate();
            if (!VerifyAccess() || !Workspace.Attached(this)) return;
            Workspace.Tick();
            bool bound=_room?.Making?.GameBound==true;
            _renderer?.live.Prune(bound);
            if (!bound && _summaryTarget?.Request!=null)
            {
                _summaryDocument=null;
                _summaryTarget=null;
                _frame=null;
                _directory=null;
            }
            if (_room?.Making is {Independent:true} live && Role==EmberLevelPanelRole.Room)
            {
                using var batch=EmberExtensionProject.BeginCheckBatch();
                try { live.SampleRoom(this); }
                catch (Exception error) { _room?.Notice(error.Message,MessageType.Warning); }
            }
            if (_room==null || _room?.Making!=null) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) _room?.ReleaseTemporary();
            else if (_room!=null)
            {
                try { _room.ValidateTemporary(); }
                catch (Exception error) { _room.Notice(error.Message,MessageType.Error); Repaint(); }
            }
        }

        [NonSerialized] private readonly EmberDisplayKey _displayKey=new();
        private void OnLostFocus()
        {
            _displayKey.Reset();
            _viewDrag=false;
            if (Dormant) return;
            if (_room?.Making is {Independent:true} making) making.ReleasePanel(this);
            else if ((OwnsCanvas || Role==EmberLevelPanelRole.Tools) && _room?.HasHost==true && _room.Making==null) _room.Blur();
        }

        private void IndependentGUI(EmberMakingSession making)
        {
            var c=making.Canvas;
            try
            {
                if (making.DrawPanel(this,()=>
                {
                    _renderer??=new Renderer();
                    if (Role==EmberLevelPanelRole.Tools) _renderer.DrawTools(c,this);
                    else _renderer.DrawWorkbench(c,this);
                })) return;
                if (Role is EmberLevelPanelRole.World or EmberLevelPanelRole.Tools)
                {
                    ViewPanel(c);
                    return;
                }
                EmberWorkbenchGUI.Banner(new Rect(4,2,position.width-8,24),making.Title+" · "+c.Status,c.StatusType);
                float top=ExtraToolbar(c,56);
                if (position.height>top+32) making.DrawRunningRoom(this,new Rect(0,top,position.width,position.height-top));
                if (c.Source is EmberWorkbenchSample && position.width>545)
                    GUI.Label(new Rect(320,28,position.width-324,23),"聚焦 Game · ← → 移动 · 空格跳跃");
                using var disabled=new EditorGUI.DisabledScope(!EditorApplication.isFocused || focusedWindow!=this);
                if (GUI.Button(new Rect(88,28,82,23),c.DisplayTitle)) c.ToggleDisplay();
                if (making.Phase==EmberMakingPhase.Running && making.CommandDenied(this,EmberWorkspaceAction.Pause)==null)
                {
                    if (GUI.Button(new Rect(4,28,80,23),"暂停编辑")) { making.ToggleEdit(); GUIUtility.ExitGUI(); }
                    if (!making.IsAttached && GUI.Button(new Rect(174,28,64,23),"重试")) { making.Retry(); GUIUtility.ExitGUI(); }
                }
                if (!making.IsAttached && GUI.Button(new Rect(242,28,64,23),"结束")) { EmberLevelTrialSession.Stop(); GUIUtility.ExitGUI(); }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                c.Notice(error.Message,MessageType.Error);
                making.ReleasePanel(this);
                if (Event.current.type is EventType.Layout or EventType.Repaint) _blocked="制作绘制失败 · "+error.Message;
                Repaint();
                GUIUtility.ExitGUI();
            }
        }

        private static string Short(string value) => string.IsNullOrEmpty(value)?"无":
            value.Length<=14?value:value.Substring(0,6)+"…"+value.Substring(value.Length-5);

        private static string Point(Vector2 p) => $"{p.x:0.###}, {p.y:0.###}";

        private static string Change(string a,string b)
        {
            if (a!=b && Short(a)==Short(b)) return (a??"未设置")+" → "+(b??"未设置");
            return Short(a)+" → "+Short(b);
        }

        private static IEnumerable<string> Fields(Field[] before,Field[] after)
        {
            var old=before.ToDictionary(f=>f.id);
            foreach (var field in after)
            {
                old.TryGetValue(field.id,out var prev);
                if (prev==null || (prev.type??"")!=(field.type??"") || (prev.value??"")!=(field.value??""))
                {
                    string type=(prev?.type??"")== (field.type??"")?"":" 类型 "+Change(prev?.type,field.type);
                    yield return (prev==null?"新增参数 ":"参数 ")+Short(field.id)+type+"  "+Change(prev?.value,field.value);
                }
                old.Remove(field.id);
            }
            foreach (var field in old.Values) yield return "移除参数 "+Short(field.id)+" · "+Short(field.value);
        }

        private static string CellChange(Cell a,Cell b)
        {
            var p=b??a;
            var label=Short(p.id)+" "+p.position;
            if (a==null || b==null)
                return (a==null?"新增格 ":"删除格 ")+label+" · "+Short(p.material)+" 手工 "+Short(p.manual)+" 种子 "+p.seed;
            var changes=new List<string>();
            if (a.position!=b.position) changes.Add($"位置 {a.position} → {b.position}");
            if ((a.material??"")!=(b.material??"")) changes.Add("材质 "+Change(a.material,b.material));
            if ((a.manual??"")!=(b.manual??"")) changes.Add("手工 "+Change(a.manual,b.manual));
            if (a.seed!=b.seed) changes.Add($"种子 {a.seed} → {b.seed}");
            if ((a.rule??"")!=(b.rule??"")) changes.Add("规则 "+Change(a.rule,b.rule));
            if ((a.resolved??"")!=(b.resolved??"")) changes.Add("解析 "+Change(a.resolved,b.resolved));
            if ((a.connections??"")!=(b.connections??"")) changes.Add("连接 "+Change(a.connections,b.connections));
            if (!a.transform.Equals(b.transform)) changes.Add("变换已改");
            if (!a.clip.Equals(b.clip)) changes.Add("裁切已改");
            return changes.Count==0?null:"修改格 "+label+" · "+string.Join("，",changes);
        }

        private static IEnumerable<string> Relations(Part a,Part b)
        {
            var old=(a?.bindings??Array.Empty<Binding>()).ToDictionary(x=>x.id);
            foreach (var link in b?.bindings??Array.Empty<Binding>())
            {
                string label="绑定 "+Short(link.id)+" · ";
                if (!old.TryGetValue(link.id,out var prev))
                    yield return label+Short(link.ownerId)+" / "+Short(link.socket)+(link.required?" 必需":" 可选")+(link.follow?" 跟随":" 固定");
                else
                {
                    var changes=new List<string>();
                    if ((prev.ownerId??"")!=(link.ownerId??"")) changes.Add("端点 "+Change(prev.ownerId,link.ownerId));
                    if ((prev.socket??"")!=(link.socket??"")) changes.Add("接口 "+Change(prev.socket,link.socket));
                    if ((prev.relation??"")!=(link.relation??"")) changes.Add("关系 "+Change(prev.relation,link.relation));
                    if (prev.follow!=link.follow) changes.Add(link.follow?"固定 → 跟随":"跟随 → 固定");
                    if (prev.required!=link.required) changes.Add(link.required?"可选 → 必需":"必需 → 可选");
                    if (!prev.transform.Equals(link.transform)) changes.Add("变换已改");
                    if (changes.Count>0) yield return label+string.Join("，",changes);
                }
                old.Remove(link.id);
            }
            foreach (var link in old.Values) yield return "解绑 "+Short(link.id)+" · "+Short(link.ownerId)+" / "+Short(link.socket);
        }

        internal static IEnumerable<string> Differences(Document before,Document after,Impact impact)
        {
            var old=before.parts.ToDictionary(p=>p.id);
            var current=after.parts.ToDictionary(p=>p.id);
            int add=impact.members.Count(id=>!old.ContainsKey(id));
            int remove=impact.members.Count(id=>!current.ContainsKey(id));
            yield return $"新增 {add}   删除 {remove}   影响 {impact.members.Length} 项";
            if (before.size!=after.size || before.core!=after.core)
                yield return $"房间 {Point(before.size)} → {Point(after.size)}  核心 {before.core} → {after.core}";
            if (before.localToGrid!=after.localToGrid || before.localToWorld!=after.localToWorld)
                yield return "房间坐标变换已调整";
            foreach (var field in Fields(before.properties,after.properties)) yield return "房间 · "+field;
            var groups=before.groups.ToDictionary(g=>g.id);
            foreach (var g in after.groups)
            {
                if (!groups.TryGetValue(g.id,out var prev))
                    yield return $"新组 {Short(g.id)} · {g.members.Length} 项";
                else if (prev.pivot!=g.pivot || !prev.members.SequenceEqual(g.members))
                {
                    var removed=prev.members.Except(g.members).ToArray();
                    var added=g.members.Except(prev.members).ToArray();
                    string label="组 "+Short(g.id)+" · ";
                    if (prev.pivot!=g.pivot) yield return label+"锚点 "+Point(prev.pivot)+" → "+Point(g.pivot);
                    if (removed.Length+added.Length==0 && !prev.members.SequenceEqual(g.members)) yield return label+"成员顺序调整";
                    foreach (var member in removed) yield return label+"移出 "+(added.Any(x=>Short(x)==Short(member))?member:Short(member));
                    foreach (var member in added) yield return label+"移入 "+(removed.Any(x=>Short(x)==Short(member))?member:Short(member));
                }
                groups.Remove(g.id);
            }
            foreach (var g in groups.Values) yield return $"解组 {Short(g.id)} · {g.members.Length} 项";
            foreach (string id in impact.members)
            {
                old.TryGetValue(id,out var a);
                current.TryGetValue(id,out var b);
                var p=b??a;
                if (p==null) { yield return "关联 · "+Short(id); continue; }
                string action=a==null?"新增":b==null?"删除":"影响";
                yield return $"{action} · {Short(p.layerId)} / {Short(p.kind)} · {Short(id)}";
                if (a!=null && b!=null && (a.kind!=b.kind || a.layerId!=b.layerId))
                    yield return $"原层与类型 {Short(a.layerId)} / {Short(a.kind)}";
                if (a==null || b==null || a.anchor!=b.anchor)
                    yield return "位置 "+(a!=null && b!=null?Point(a.anchor)+" → ":"")+Point(p.anchor);
                if (a!=null && b!=null && a.size!=b.size)
                    yield return $"尺寸 {Point(a.size)} → {Point(b.size)}";
                else if ((a==null || b==null) && p.size!=Vector2.zero) yield return "尺寸 "+Point(p.size);
                if ((a?.visualOffset??Vector2.zero)!=(b?.visualOffset??Vector2.zero))
                    yield return $"美术偏移 {Point(a?.visualOffset??Vector2.zero)} → {Point(b?.visualOffset??Vector2.zero)}";
                if ((a?.variant??"")!=(b?.variant??"")) yield return $"变体 {Short(a?.variant)} → {Short(b?.variant)}";
                if ((a?.visualKey??"")!=(b?.visualKey??"")) yield return "表现 "+Change(a?.visualKey,b?.visualKey);
                if (a!=null && b!=null && ((a.blueprintId??"")!=(b.blueprintId??"") || (a.libraryId??"")!=(b.libraryId??"") || a.blueprintRevision!=b.blueprintRevision))
                    yield return $"蓝图 {Change(a.blueprintId,b.blueprintId)} · v{a.blueprintRevision} → v{b.blueprintRevision} 库 {Change(a.libraryId,b.libraryId)}";
                else if (!string.IsNullOrEmpty(p.blueprintId)) yield return $"蓝图 {Short(p.blueprintId)} · v{p.blueprintRevision}";
                if (a?.blueprintId!=b?.blueprintId && !string.IsNullOrEmpty(a?.blueprintId)) yield return "移除引用 "+Short(a.blueprintId);
                var cells=(a?.cells??Array.Empty<Cell>()).ToDictionary(x=>x.id);
                int count=0;
                foreach (var cell in b?.cells??Array.Empty<Cell>())
                {
                    cells.TryGetValue(cell.id,out var prior);
                    var row=CellChange(prior,cell);
                    cells.Remove(cell.id);
                    if (row!=null && ++count<=4) yield return row;
                }
                foreach (var deleted in cells.Values)
                    if (++count<=4) yield return CellChange(deleted,null);
                if (count>4) yield return $"另有 {count-4} 格变化，展开查阅";
                foreach (var link in Relations(a,b)) yield return link;
                foreach (var field in Fields(a?.fields??Array.Empty<Field>(),b?.fields??Array.Empty<Field>())) yield return field;
            }
        }

        internal void BlockRoom(string message)
        {
            _blocked=message;
            _renderer=null;
            Repaint();
        }

        internal void PrepareRoom()
        {
            _displayKey.Reset();
            _viewDrag=false;
            _renderer=null;
            _summaryDocument=null;
            _summaryTarget=null;
            _frame=null;
            _directory=null;
            CancelStroke();
            _placing=false;
            _blocked=null;
        }

        internal void Leave()
        {
            if (!Workspace.Attached(this) || EmberLevelEditSession.Playing) return;
            Workspace.Close();
            _renderer=null;
            _blocked=null;
        }

        internal void ShowRoom(RoomKey key,string slot,string page)
        {
            if (!Workspace.Attached(this)) throw new InvalidOperationException("窗口绑定已失效");
            Workspace.ShowRoom(key,slot,page);
        }

        internal void OpenExample()
        {
            if (!Workspace.Attached(this)) throw new InvalidOperationException("窗口绑定已失效");
            Workspace.OpenExample();
        }

        private void Entry()
        {
            using var disabled=new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelTrialSession.Active);
            if (_messageError && !EmberLevelAdapters.All.Any()) EditorGUILayout.HelpBox(_message,MessageType.Error);
            if (GUILayout.Button("房间制作   /   打开独立示例"))
            {
                Run(OpenExample);
                if (_room==null) Leave();
                GUIUtility.ExitGUI();
            }
            if (Role==EmberLevelPanelRole.Room)
                EditorGUILayout.HelpBox("平台示例 · 选择示例宿主，在底座顶面放试跳点 (4, 4)，点击独立试玩。暂停后拖动右上方块。",MessageType.Info);
            var entries=new List<EmberRoomEntry>();
            var errors=new List<string>();
            foreach (var source in EmberLevelAdapters.All.OfType<IEmberWorkbenchSource>())
            {
                try { entries.AddRange(source.Rooms.Where(r=>r?.key?.adapterId==source.Id).ToArray()); }
                catch (Exception error) { errors.Add(source.Id+" · "+error.Message); }
            }
            _entryError=string.Join(" / ",errors);
            if (errors.Count!=0) GUILayout.Label(new GUIContent(_entryError,_entryError),EditorStyles.helpBox,GUILayout.Height(36));
            if (entries.Count==0) return;
            _entryIndex=Mathf.Clamp(_entryIndex,0,entries.Count-1);
            using (new EditorGUILayout.HorizontalScope())
            {
                _entryIndex=EditorGUILayout.Popup(_entryIndex,RoomLabels(entries));
                if (GUILayout.Button("制作",GUILayout.Width(60)))
                {
                    var entry=entries[_entryIndex];
                    Run(()=>ShowRoom(entry.key,entry.slot,""));
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static string[] RoomLabels(IReadOnlyList<EmberRoomEntry> entries)
        {
            var titles=entries.Select(r=>(r.label+" · "+r.slot).Replace('/','／')).ToArray();
            var duplicates=titles.GroupBy(t=>t).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
            for (int i=0;i<titles.Length;i++)
                if (duplicates.Contains(titles[i])) titles[i]=$"{i+1} · {titles[i]}";
            return titles;
        }

        internal static bool IsPage(EmberWorkbenchExtension x) => x.panel is EmberPanel.Page or EmberPanel.Graph;
        private void RoomGUI()
        {
            using var batch=EmberExtensionProject.BeginCheckBatch();
            var input=Event.current;
            Workspace.DragLifecycle(this,input);
            if (_blocked==null && _room!=null &&
                (Current!=null || _room.Making!=null && _room.Making==EmberLevelTrialSession.Making) &&
                _room.DisplayInput(_displayKey,input.keyCode,input.type,input.modifiers,focusedWindow==this))
            {
                input.Use();
                return;
            }
            if (_blocked==null && _room?.Making is {Independent:true,GameBound:true} independent &&
                independent==EmberLevelTrialSession.Making)
            {
                IndependentGUI(independent);
                return;
            }
            if (_blocked!=null || Current==null || EmberLevelTrialSession.Active || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (OwnsCanvas && _room?.HasHost==true && _room.Making==null) _room.Blur();
                // 故障可能发生在 Layout 阶段，恢复栏不能依赖中断的 GUILayout 控件树。
                float width=Mathf.Max(100,position.width-8);
                EditorGUI.HelpBox(new Rect(4,2,width,27),_blocked??"房间制作已暂停，请先退出运行或恢复权限。",MessageType.Warning);
                if (EmberLevelTrialSession.Active && GUI.Button(new Rect(4,77,width,20),EmberLevelTrialSession.Making?.IsAttached==true?"解除附着":"停止并恢复")) EmberLevelTrialSession.Stop();
                if (EmberLevelTrialSession.Making is {View:null,IsAttached:false} making && making.Canvas==_room)
                {
                    if (Role==EmberLevelPanelRole.Room && making.Canvas.Making==making &&
                        GUI.Button(new Rect(4,32,92,21),_room.DisplayTitle)) _room.ToggleDisplay();
                    GUI.Label(new Rect(4,103,width,22),"请打开并选择要使用的原生 Game");
                    float y=128;
                    foreach (var game in EmberMakingView.Games())
                    {
                        if (GUI.Button(new Rect(4,y,width,22),$"使用 {game.titleContent.text} · {game.GetEntityId()} · {game.position.position}"))
                        {
                            making.SelectGame(game);
                            GUIUtility.ExitGUI();
                        }
                        y+=25;
                    }
                }
                if (_blocked!=null && Current!=null && !EditorApplication.isPlayingOrWillChangePlaymode &&
                    GUI.Button(new Rect(4,31,width,20),"重试房间")) { _blocked=null; GUIUtility.ExitGUI(); }
                if (!EmberLevelTrialSession.Active && GUI.Button(new Rect(4,54,width,20),Role==EmberLevelPanelRole.Legacy?"返回 Scene":"退出房间")) { Leave(); GUIUtility.ExitGUI(); }
                return;
            }
            try
            {
                _renderer??=new Renderer();
                if (Role==EmberLevelPanelRole.World) DrawWorld(Current);
                else if (Role==EmberLevelPanelRole.Tools) _renderer.DrawTools(Current,this);
                else if (OwnsCanvas) _renderer.DrawWorkbench(Current,this);
                else if (GUILayout.Button("定位房间编辑画布")) Workspace.Window.Focus();
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                string message=error.Message;
                try { _room?.Cancel(); }
                catch (Exception cleanup) { message+=" · "+cleanup.Message; }
                if (_room!=null) _room.Notice(message,MessageType.Error);
                if (Event.current.type==EventType.Layout || Event.current.type==EventType.Repaint)
                {
                    _blocked="房间绘制失败，草稿保留 · "+message;
                    Repaint();
                    if (OwnsCanvas && _room!=null) _room.Page="";
                    GUIUtility.ExitGUI();
                }
                Repaint();
            }
        }

        internal sealed partial class Renderer
        {
            // 完整值只在展开时构造。切房或更换票据时不能沿用上一份展开内容。
            private Plan _displayPlan;
            private EmberRoomCanvas _displayRoom;
            private string[] _summary;
            private string _details;
            private bool _expanded;
            private int _detailPage;

            private void SyncChanges(EmberRoomCanvas c)
            {
                if (_displayPlan!=c.Preview || _displayRoom!=c)
                {
                    _displayPlan=c.Preview;
                    _displayRoom=c;
                    _summary=null;
                    _details=null;
                    _expanded=false;
                    _detailPage=0;
                }
            }

            private void DrawChanges(EmberRoomCanvas c,Document before)
            {
                var p=c.Preview;
                var impact=p.Impact;
                void Line(string text) => GUILayout.Label(text,EditorStyles.wordWrappedLabel);
                GUILayout.Label($"房间 {Short(c.Key.roomId)} · {Short(c.Edit.Slot)}",EditorStyles.boldLabel);
                foreach (var error in impact.applyBlocks) EditorGUILayout.HelpBox("应用阻断 · "+error,MessageType.Error);
                foreach (var warning in impact.warnings) EditorGUILayout.HelpBox("警告 · "+warning,MessageType.Warning);
                foreach (var room in impact.affectedRooms) Line($"目标 {room.levelId} / {room.roomId} · {room.placementId}");
                foreach (var file in impact.files) Line("写入 "+file);
                if (p.NoChange || p.LocalSyncOnly) Line(c.Status);
                if (impact.writes.Length!=0)
                    Line($"写入 {impact.writes.Length} 格 · "+string.Join("、",impact.writes.Take(2).Select(a=>Short(a.layer)+a.cell)));
                _expanded=EditorGUILayout.Foldout(_expanded,"完整字段、标识与摘要",true);
                if (_expanded)
                {
                    _details??="摘要 "+p.Digest+"\n房间 "+Codec.Json(c.Key)+"\n影响 "+Codec.Json(impact)+
                        "\n之前 "+Codec.Json(before)+"\n之后 "+Codec.Json(p.After);
                    const int length=600;
                    int last=(_details.Length-1)/length;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("上一页")) _detailPage=Math.Max(0,_detailPage-1);
                        GUILayout.Label($"{_detailPage+1} / {last+1}");
                        if (GUILayout.Button("下一页")) _detailPage=Math.Min(last,_detailPage+1);
                    }
                    int start=_detailPage*length;
                    Line(_details.Substring(start,Math.Min(length,_details.Length-start)));
                }
                _summary??=Differences(before,p.After,impact).ToArray();
                foreach (var row in _summary) Line(row);
                if (c.Review!=null && c.Source is IEmberRoomGeometry or IEmberEnvironmentSource)
                {
                    Line("定义引用");
                    EmberRoomPanels.References(c.Source.Read(c.Key).references.Prepend(c.Key).GroupBy(k=>Codec.Hash(k)).Select(g=>g.First()));
                }
            }

            private static void Perform(EmberRoomCanvas c,Action action)
            {
                action();
                GUI.FocusControl(null);
                EditorGUIUtility.editingTextField=false;
                GUIUtility.ExitGUI();
            }

            internal void DrawWorkbench(EmberRoomCanvas c,EmberLevelWorkbench panel=null)
            {
                bool split=panel && panel.Role==EmberLevelPanelRole.Room;
                var game=panel?null:c.Making?.View;
                float w=game?.Width??panel.position.width,h=game?.Height??panel.position.height;
                var edit=c.Edit;
                var doc=edit.Snapshot();
                // 分窗只有按下镜头按钮才需要工具条 Frame，画布自行按实际候选取帧。
                var frame=split?null:c.Frame(doc);
                var ex=c.Extensions;
                if (split) ex=ex.Where(x=>x.panel!=EmberPanel.Graph).ToArray();
                if (c.Page!="" && !ex.Any(x=>IsPage(x) && x.id==c.Page)) { c.Cancel(); c.Page=""; }
                if (c.Page!="" && Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Escape &&
                    !EditorGUIUtility.editingTextField) { c.Cancel(); Event.current.Use(); }
                var s=c.Scope;
                if (split) EmberWorkbenchGUI.Surface(new Rect(0,0,w,h));
                float x=5,y=4;
                Rect Next(float width)
                {
                    if (x+width>w-3) { x=5; y+=25; }
                    var rect=new Rect(x,y,width,22);
                    x+=width+3;
                    return rect;
                }
                void Button(string title,Action action,float width=58,bool active=false)
                {
                    bool click=EmberWorkbenchGUI.Button(Next(width),title,active);
                    if (click) Perform(c,action);
                }
                void Page(string id)
                {
                    c.Cancel();
                    c.Page=id;
                    if (ex.Any(x=>x.id==id && x.inspector!=null)) { c.Right=true; c.RightScroll=Vector2.zero; }
                }
                if (c.Making!=null)
                {
                    Button("继续",c.Making.ToggleEdit);
                    Button(c.DisplayTitle,c.ToggleDisplay,82,c.White);
                    if (!c.Making.IsAttached)
                    {
                        Button("重试",c.Making.Retry);
                        Button("结束",EmberLevelTrialSession.Stop);
                    }
                }
                else
                {
                    Button(split?"退出房间":"Scene",panel.Leave);
                    Button(c.DisplayTitle,c.ToggleDisplay,82,c.White);
                }
                Button("房间",()=>Page(""),48,c.Page=="");
                foreach (var ext in ex.Where(IsPage)) Button(ext.title,()=>Page(ext.id),72,c.Page==ext.id);
                var key=edit.Key;
                var rooms=c.Source?.Rooms.Where(r=>r?.key?.adapterId==key.adapterId).ToArray();
                if (c.Making==null && rooms?.Length>0)
                {
                    int i=Array.FindIndex(rooms,r=>r.slot==edit.Slot && Codec.Equal(r.key,key));
                    var roomLabels=RoomLabels(rooms);
                    if (i<0)
                    {
                        // 未列出的另存槽只作为当前值，不改变目录索引，也不冒充首项。
                        i=rooms.Length;
                        roomLabels=roomLabels.Append(("当前 · "+edit.Slot+" · "+key.roomId).Replace('/','／')).ToArray();
                    }
                    int next=EditorGUI.Popup(Next(150),i,roomLabels);
                    if (rooms.Length>1 || i==rooms.Length)
                    {
                        if (GUI.Button(Next(24),new GUIContent("<","上一房槽"))) next=i==0?rooms.Length-1:i-1;
                        if (GUI.Button(Next(24),new GUIContent(">","下一房槽"))) next=i+1>=rooms.Length?0:i+1;
                    }
                    if (i!=next && next>=0 && next<rooms.Length)
                        Perform(c,()=>panel.ShowRoom(rooms[next].key,rooms[next].slot,""));
                }
                Button("判定 H",()=>c.Overlay=!c.Overlay,64,c.Overlay);
                if (ex.Any(a=>a.panel==EmberPanel.Graph && a.id==c.Page))
                    GUI.Label(Next(257),"图操作请用 Unity 的撤销和重做",EditorStyles.boldLabel);
                else
                {
                    using (new EditorGUI.DisabledScope(edit.Cursor==0)) Button("撤销",()=>c.History(false),46);
                    using (new EditorGUI.DisabledScope(edit.Cursor>=edit.HistoryCount)) Button("重做",()=>c.History(true),46);
                    Button("保存草稿",c.Save,76);
                    if (c.Making==null) Button("应用差异",c.ReviewApply,80,c.Review!=null);
                }
                var trial=ex.FirstOrDefault(a=>a.panel==EmberPanel.Trial);
                if (c.Making==null && c.Page=="" && EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial))
                {
                    if (c.Source is IEmberMakingSource)
                    {
                        if (c.Source is EmberWorkbenchSample sample) sample.HostSelector(Next(130));
                        Button("放试跳点",()=>{ c.Cancel(); c.PickStart=true; c.Status="点击稳定支撑面"; },78,c.PickStart);
                        if (split && c.Source is IEmberIndependentMakingSource)
                            Button("独立试玩",()=>EmberLevelTrialSession.StartMaking(c,c.StartPoint??
                                throw new InvalidOperationException("请先放试跳点"),true),78);
                        Button(split?"Game 内制作":"制作试玩",()=>EmberLevelTrialSession.StartMaking(c,c.StartPoint??
                            throw new InvalidOperationException("请先放试跳点")),split?100:78);
                    }
                    else if (trial==null) GUI.Label(Next(160),"未接制作 · 使用完整重开",EditorStyles.centeredGreyMiniLabel);
                    trial?.draw?.Invoke(c,Next(156));
                }

                x=5; y+=26;
                if (!split) Button(c.Left?"收起层":"展开层",()=>{c.Left=!c.Left;if(w<740 && c.Left)c.Right=false;});
                if (!split) Button(c.Right?"收属性":"展属性",()=>{c.Right=!c.Right;if(w<740 && c.Right)c.Left=false;});
                int mode=EmberWorkbenchGUI.Tabs(Next(148),(int)s.mode,new[]{"全部","单层","自选"});
                if (mode!=(int)s.mode) Perform(c,()=>{
                    s.mode=(Ember.LevelAuthoring.Editor.Editing.SelectionMode)mode;
                    if (string.IsNullOrEmpty(s.active)) s.active=doc.layers.First().id;
                    c.SetScope(s);
                });
                using (new EditorGUI.DisabledScope(s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single || c.Mode==EmberCanvasMode.Gameplay))
                    Button("联动",()=>{s.linked=!s.linked;c.SetScope(s);},45,s.linked);
                float[] steps={0,1,.5f,.25f};
                int snap=EditorGUI.Popup(Next(94),Array.IndexOf(steps,c.Snap),new[]{"吸附关","吸附 1","吸附 0.5","吸附 0.25"});
                if (snap>=0 && steps[snap]!=c.Snap) { c.Cancel(); c.Snap=steps[snap]; }
                Button("全房",()=>c.Fit(new Rect(Vector2.zero,doc.size)),48);
                Button("镜头",()=>c.Fit((frame??c.Frame(doc)).camera),48);
                Button("辅助线",()=>c.HideGuides=!c.HideGuides,62,!c.HideGuides);
                string[] labels={"网格","房框","镜头","接口","作用区","测量","对齐"};
                var maskRect=Next(90);
                int mask=EditorGUI.MaskField(maskRect,(int)c.Guides,labels);
                c.Guides=(EmberGuides)(mask&127);
                if (Event.current.type==EventType.Repaint)
                {
                    var label=new Rect(maskRect.x+2,maskRect.y+1,maskRect.width-21,maskRect.height-2);
                    EditorGUI.DrawRect(label,EditorGUIUtility.isProSkin?new Color(.3f,.3f,.3f):new Color(.8f,.8f,.8f));
                    GUI.Label(label,c.Guides==EmberGuides.All?"全部显示":c.Guides==0?"全部隐藏":"分项显示",EditorStyles.centeredGreyMiniLabel);
                }
                Button("取消",c.Cancel,48);
                if (!split && w<740 && c.Left && c.Right)
                {
                    if (c.Review!=null || c.FieldName!=null || ex.Any(a=>a.id==c.Page && a.inspector!=null)) c.Left=false;
                    else c.Right=false;
                }
                float left=!split && c.Left?Mathf.Min(214,w*.42f):0,right=!split && c.Right?Mathf.Min(248,w*.46f):0;

                y+=27;
                if (split) y=panel.ExtraToolbar(c,y);
                float height=Mathf.Max(1,h-y-51);
                var canvas=new Rect(left,y,Mathf.Max(1,w-left-right),height);
                c.SetViewport(canvas);
                game?.Align(canvas);
                var ev=Event.current;
                if (ev.type==EventType.KeyDown && ev.keyCode==KeyCode.Escape && c.FieldName!=null &&
                    string.IsNullOrEmpty(UnityEngine.Input.compositionString))
                { c.Cancel(); GUI.FocusControl(null); ev.Use(); }
                if (c.Page=="")
                {
                    if (split && ev.type!=EventType.Repaint && Workspace.DragInput(panel,canvas,ev)) return;
                    if (split && panel.PointerInput(c,canvas,ev)) return;
                    if (c.Input(ev,game?.Focused??(focusedWindow==panel))) GUIUtility.ExitGUI();
                    c.Draw(split?panel:null);
                    if (split && ev.type==EventType.Repaint) Workspace.DragInput(panel,canvas,ev);
                }
                else ex.Single(a=>IsPage(a) && a.id==c.Page).draw(c,canvas);
                if (game!=null)
                {
                    var shade=new Color(.08f,.1f,.11f,.97f);

                    EditorGUI.DrawRect(new Rect(0,h-51,w,51),shade);
                    if (left>0) EditorGUI.DrawRect(new Rect(0,y,left,height),shade);
                    if (right>0) EditorGUI.DrawRect(new Rect(w-right,y,right,height),shade);
                }
                if (left>0) LeftPanel(c,doc,ex,new Rect(0,y,left,height));
                if (right>0) RightPanel(c,doc,frame,ex,new Rect(w-right,y,right,height));
                string identity=$"{edit.Key.roomId} · v{edit.Version} · {edit.Cursor}/{edit.HistoryCount}";
                string details=$"{identity}    {c.Pointer:F2}    {s.zoom:0.#} 点/格    {string.Join(" ",doc.layers.Where(a=>s.Includes(a.id) && !s.layers.Contains(a.id)).Select(a=>a.id))}";
                if (!string.IsNullOrEmpty(edit.CapacityWarning))
                    EmberWorkbenchGUI.Banner(new Rect(4,h-50,w-8,22),edit.CapacityWarning,MessageType.Warning);
                else EmberWorkbenchGUI.Banner(new Rect(4,h-50,w-8,22),
                    w<555?$"{identity}    {c.Pointer:F2}    {s.zoom:0.#} 点/格":details+"  /  "+Short(edit.Slot),
                    icon:"Prefab Icon",tip:details+" · "+edit.Slot);
                EmberWorkbenchGUI.Banner(new Rect(4,h-26,w-8,23),(game==null?"":"暂停编辑 · ")+c.Status,c.StatusType);
            }

            private static string[] Toggle(string[] list,string id) => list.Contains(id)?list.Where(x=>x!=id).ToArray():list.Append(id).ToArray();

            private static void LeftPanel(EmberRoomCanvas c,Document doc,EmberWorkbenchExtension[] extensions,Rect area,EmberLevelWorkbench panelHost=null)
            {
                GUILayout.BeginArea(area);
                try
                {
                    var tabs=new[]{"图层","画笔","对象","片段"};
                    int index=EmberWorkbenchGUI.Tabs(EditorGUILayout.GetControlRect(false,24),Math.Max(0,Array.IndexOf(tabs,c.Library)),tabs);
                    if (tabs[index]!=c.Library) Perform(c,()=>{c.Cancel();c.Library=tabs[index];});
                    using var scroll=new EditorGUILayout.ScrollViewScope(c.LeftScroll);
                    c.LeftScroll=scroll.scrollPosition;
                    if (panelHost && EmberWorkspace.Active &&
                        panelHost.Body(c,panelHost.ViewContext(area),index==0?EmberWorkspaceBlock.Layers:EmberWorkspaceBlock.Tool)) return;
                    var s=c.Scope;
                    if (index==0)
                    {
                        string[] tools={"移动","仅美术","仅玩法","测量"};
                        int tool=EmberWorkbenchGUI.Tabs(EditorGUILayout.GetControlRect(false,24),
                            string.IsNullOrEmpty(s.tool)?(int)c.Mode:-1,tools);
                        if (tool>=0 && (tool!=(int)c.Mode || !string.IsNullOrEmpty(s.tool))) Perform(c,()=>c.SelectTool((EmberCanvasMode)tool));
                        var protection=c.Objects.Protection();
                        foreach (var layer in doc.layers.OrderByDescending(l=>l.order).ThenBy(l=>l.id,StringComparer.Ordinal))
                        {
                            EditorGUILayout.Space(5);
                            string id=layer.id;
                            bool picked=s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.All || (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single?s.active==id:s.selectedLayers.Contains(id));
                            var block=EmberObjectPanels.LayerBlock(layer,s,protection);
                            bool locked=block!=null;
                            var row=EditorGUILayout.GetControlRect(false,24);
                            if (EmberWorkbenchGUI.Button(row,locked?id+" · 已锁定":id,picked,locked,block))
                            {
                                s.active=id;
                                if (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.All) s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single;
                                else if (s.mode==Ember.LevelAuthoring.Editor.Editing.SelectionMode.Custom) s.selectedLayers=Toggle(s.selectedLayers,id);
                                Perform(c,()=>c.SetScope(s));
                            }
                            using (new EditorGUILayout.HorizontalScope())
                            {
                                void Switch(string name,bool on,Action action)
                                {
                                    if (EmberWorkbenchGUI.Button(EditorGUILayout.GetControlRect(false,21,GUILayout.MinWidth(32)),name,on,name=="锁定" && on))
                                        Perform(c,()=>{action();c.SetScope(s);});
                                }
                                Switch("显示",!s.hidden.Contains(id),()=>s.hidden=Toggle(s.hidden,id));
                                Switch("锁定",s.layers.Contains(id),()=>s.layers=Toggle(s.layers,id));
                                Switch("淡化",s.dimmed.Contains(id),()=>s.dimmed=Toggle(s.dimmed,id));
                                Switch("独显",s.solo==id,()=>s.solo=s.solo==id?"":id);
                            }
                            if (!string.IsNullOrEmpty(layer.readOnlyReason)) EditorGUILayout.HelpBox(layer.readOnlyReason,MessageType.Warning);
                        }
                    }
                    else
                    {
                        var panel=new[]{EmberPanel.Tools,EmberPanel.Tools,EmberPanel.Objects,EmberPanel.Fragments}[index];
                        var tools=extensions.Where(x=>x.panel==panel).ToArray();
                        if (tools.Length==0) GUILayout.Label("尚未提供"+c.Library);
                        foreach (var tool in tools)
                        {
                            if (tool.layout!=null) tool.layout(c);
                            else if (tool.pointer==null) tool.draw?.Invoke(c,EditorGUILayout.GetControlRect(false,100));
                            else if (GUILayout.Button(tool.title)) Perform(c,()=>c.SelectTool(EmberCanvasMode.Move,tool.id));
                        }
                        if (GUILayout.Button("返回选择")) Perform(c,()=>c.SelectTool(EmberCanvasMode.Move));
                    }
                }
                finally { GUILayout.EndArea(); }
            }

            private void RightPanel(EmberRoomCanvas c,Document doc,EmberCanvasFrame frame,EmberWorkbenchExtension[] extensions,Rect area,EmberLevelWorkbench panelHost=null)
            {
                GUILayout.BeginArea(area);
                try
                {
                    if (_displayPlan!=c.Preview || _displayRoom!=c)
                    {
                        if (c.Preview!=null && (_displayPlan==null || _displayRoom!=c || c.Review!=null) && c.FieldName==null)
                            c.RightScroll=Vector2.zero;
                        SyncChanges(c);
                    }
                    using var scroll=new EditorGUILayout.ScrollViewScope(c.RightScroll);
                    c.RightScroll=scroll.scrollPosition;
                    void Act(string title,Action action)
                    {
                        if (EmberWorkbenchGUI.Button(EditorGUILayout.GetControlRect(false,23),title)) Perform(c,action);
                    }
                    void Text(string t) => GUILayout.Label(t,EditorStyles.wordWrappedLabel);
                    if (c.Review!=null)
                    {
                        GUILayout.Label(c.Review,EditorStyles.boldLabel);
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            Act("确认 · "+c.Review,c.Confirm);
                            Act("取消",c.Cancel);
                        }
                        DrawChanges(c,c.Before);
                        return;
                    }
                    if (c.Preview!=null && c.FieldName==null) DrawChanges(c,doc);
                    if (panelHost && EmberWorkspace.Active && c.FieldName==null &&
                        panelHost.Body(c,panelHost.ViewContext(area),EmberWorkspaceBlock.Properties)) return;
                    var inspector=extensions.FirstOrDefault(x=>x.id==c.Page)?.inspector;
                    if (inspector!=null) { inspector(c); return; }
                    var ids=c.Scope.selection;
                    var focus=doc.parts.Where(p=>ids.Contains(p.id)).ToArray();
                    EmberWorkbenchGUI.Group("选择属性  /  "+focus.Length);
                    if (c.HiddenComponents.Count!=0)
                        Act("恢复隐藏组成 · "+c.HiddenComponents.Count,()=>{c.HiddenComponents.Clear();c.Repaint();});
                    if (ids.Length>0) Text(string.Join(" · ",ids));
                    if (focus.Length==1)
                    {
                        var part=focus[0];
                        if (!string.IsNullOrEmpty(part.blueprintId))
                            Text($"蓝图 {part.libraryId} / {part.blueprintId} v{part.blueprintRevision}\n放置 {part.placementId}\n摘要 {part.blueprintHash}");
                        EmberWorkbenchGUI.Property("位置",part.anchor.ToString("F2"));
                        EmberWorkbenchGUI.Property("尺寸",part.size.ToString("F2"));
                        EmberWorkbenchGUI.Property("美术偏移",part.visualOffset.ToString("F3"));
                        c.ShowComponents=EditorGUILayout.Foldout(c.ShowComponents,"组成与绑定 · "+part.layerId,true);
                        if (c.ShowComponents)
                        {
                            var context=c.Objects;
                            var scope=c.Scope;
                            var reason=Ember.LevelAuthoring.Editor.Editing.Selection.Reason(doc,part,scope,context.Protection()) ?? context.Error(part,doc);
                            Text($"数据层 {part.layerId} · {reason ?? "提交时复核占格与联动"}");
                            foreach (var b in part.bindings)
                                Text($"{b.id} → {b.ownerId} / {b.socket} · {(b.follow?"跟随":"引用")} · {(b.required?"必需":"可选")}");
                            bool dynamic=c.Display.Entries.Any(x=>x.Key==part.id);
                            if (dynamic) Text("当前画布使用动态轮廓，下列为静态登记");
                            foreach (var h in context.Components(doc.Copy(),c.View).Where(s=>s.ownerId==part.id))
                            {
                                var layer=h.DisplayLayer(part,doc);
                                if (h.DisplayWarning(part,doc) is { } warning) Text(warning);
                                var role=h.observation?"仅观察":h.visual?"美术":h.primary?"主判定":"轮廓";
                                var state=h.inactive?"失活":!Ember.LevelAuthoring.Editor.Editing.Selection.Visible(layer,scope)?"层隐藏":h.condition;
                                Text($"{h.id} · {h.purpose} · {role}\n显示层 {layer} · {state}");
                                if (dynamic) continue;
                                var key=(part.id,h.id);
                                bool hidden=c.HiddenComponents.Contains(key);
                                if (GUILayout.Button(hidden?"显示组成":"隐藏组成"))
                                {
                                    if (hidden) c.HiddenComponents.Remove(key);
                                    else c.HiddenComponents.Add(key);
                                    c.Repaint();
                                }
                            }
                        }
                        if (c.FieldName==null)
                        {
                            Act(c.Mode==EmberCanvasMode.Visual?"编辑美术偏移":"编辑位置",()=>c.BeginNumber(false));
                            if (c.CanResize(doc,part.id)) Act("编辑尺寸",()=>c.BeginNumber(true));
                        }
                        else
                        {
                            GUILayout.Label(c.FieldName);
                            EditorGUI.BeginChangeCheck();
                            var v=EditorGUILayout.Vector2Field("",c.Value);
                            if (EditorGUI.EndChangeCheck()) c.PreviewNumber(v);
                            Act("确认数值",c.Confirm);
                            Act("取消数值",c.Cancel);
                        }
                        if (c.Mode!=EmberCanvasMode.Visual)
                            foreach (var b in part.bindings) Act("解绑 "+b.id+" → "+b.ownerId,()=>c.Unbind(part.id,b.id));
                    }
                    if (focus.Length>=2 && c.Mode!=EmberCanvasMode.Visual) Act("建立组",c.Group);
                    foreach (var g in doc.groups.Where(x=>x.members.Any(ids.Contains)))
                    {
                        Text("组 · "+string.Join("、",g.members));
                        if (c.Mode!=EmberCanvasMode.Visual) Act("解组（保留绑定）",()=>c.Ungroup(g.id));
                    }
                    foreach (var ext in extensions.Where(x=>x.panel==EmberPanel.Properties))
                        if (ext.layout!=null) ext.layout(c);
                        else ext.draw?.Invoke(c,EditorGUILayout.GetControlRect(false,25));
                    if (c.Preview!=null && c.FieldName!=null) DrawChanges(c,doc);
                    foreach (var issue in frame.issues) Act("定位 · "+issue.message,()=>c.Locate(issue.point,issue.member));
                    EditorGUILayout.Space(8);
                    if (c.Making!=null) return;
                    EmberWorkbenchGUI.Group("草稿与交换");
                    if (c.Edit.CapacityWarning!="") EditorGUILayout.HelpBox(c.Edit.CapacityWarning,MessageType.Warning);
                    c.SlotName=EditorGUILayout.TextField(c.SlotName);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Act("另存槽",()=>{c.Edit.SaveCopy(c.SlotName);c.Status="已另存 "+c.SlotName;});
                        Act("打开槽",()=>c.Jump(c.Key,c.SlotName));
                    }
                    if (area.width<340)
                    {
                        Act("导出含历史 · 复制路径",()=>c.Export(true));
                        Act("导出已应用 · 复制路径",()=>c.Export(false));
                    }
                    else using (new EditorGUILayout.HorizontalScope())
                    {
                        Act("导出含历史 · 复制路径",()=>c.Export(true));
                        Act("导出已应用 · 复制路径",()=>c.Export(false));
                    }
                    void Import(ImportMode mode)
                    {
                        string file=EditorUtility.OpenFilePanel("选择草稿","UserSettings/Ember/LevelExports","json");
                        if (file!="") c.ReviewImport(Codec.ReadExchange(file),mode);
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        Act("导入空槽",()=>Import(ImportMode.NewSlot));
                        Act("合并草稿",()=>Import(ImportMode.Merge));
                        Act("丢弃预览",c.ReviewDiscard);
                    }
                    if (c.StatusType!=MessageType.None) EditorGUILayout.HelpBox(c.Status,c.StatusType);
                }
                finally { GUILayout.EndArea(); }
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberLevelWorkbench OpenRoom(RoomKey key,string slot,string page="")
        {
            var window=FindWindow();
            window.ShowRoom(key,slot,page);
            return window;
        }
        #endregion
    }
}
