using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>工作台和宿主复用同一房的输入、绘制及编辑会话。坐标使用宿主 GUI 点。</summary>
    public sealed partial class EmberRoomCanvas
    {
        #region 内部参数
        private readonly IEmberLevelEditProvider _provider;
        private EmberLevelEditSession _edit;
        private Func<bool> _current;
        private readonly Action _paint;
        private readonly Action<RoomKey,string,string> _jump;
        private Vector2 _start, _last, _pan;
        private string _gesture;
        private Command _command;
        private Document _original;
        private EmberWorkbenchExtension _tool;
        private readonly EmberTerrainBrush _terrain=new();
        private bool _space, _hold, _fit = true, _disposed;
        private string _sourceStamp;
        private int _control,_button;
        private string _digest;
        private IDisposable _temporary;
        internal EmberLevelEditSession Session => _edit;
        internal bool HasHost => _edit.HasHost;
        internal EmberWorkbenchSession Workspace;
        internal EmberLevelWorkbench Workbench => Workspace?.Window;
        internal Func<EmberLevelDescriptor,string> TrialGraph;
        internal EmberMakingSession Making;
        internal bool PickStart;
        internal Vector2? StartPoint;
        internal bool IsInteracting => _gesture!=null || Preview!=null || FieldName!=null || _libraryControl!=0 || AppearancePreview!=null;
        public EmberResizeIntent ResizeCandidate { get; internal set; }
        internal readonly EmberRoomPanels.State PanelState=new();
        private readonly EmberFragmentPanel _fragments=new();
        internal Func<EmberRoomEntry,Document> Lookup;
        internal Document Thumbnail() => Alive?_edit.Snapshot():null;
        internal Document RoomSnapshot(EmberRoomEntry entry) => Codec.Equal(entry.key,Key) && entry.slot==Edit.Slot?Edit.Snapshot():Lookup?.Invoke(entry);

        internal void OwnPreview(IDisposable preview)
        {
            Require();
            ReleaseTemporary();
            _temporary=preview;
        }

        // 外部接入和属性页共用同一份实际租约，不能从当前可见面板推断所有者。
        internal void ValidateTemporary()
        {
            if (_temporary is not EmberEnvironment environment) return;
            try { environment.Validate(); }
            finally
            {
                if (!environment.Active && ReferenceEquals(_temporary,environment)) _temporary=null;
            }
        }

        internal void ReleaseTemporary()
        {
            var old=_temporary;
            _temporary=null;
            old?.Dispose();
        }
        internal Vector2 LeftScroll, RightScroll;
        internal bool Left = true, Right = true;
        internal string Page = "", Library = "图层", SlotName = "copy", Review;
        internal Document Before;
        internal Vector2 Value;
        internal string FieldName;
        private string _status = "拖动移动 · 空白框选 · 空格平移 · H 按住看判定";
        private string _previewStatus;
        internal MessageType StatusType => _previewStatus!=null || Making?.Phase==EmberMakingPhase.Publishing
            ? MessageType.Info : _statusType;
        private MessageType _statusType;
        internal string Status
        {
            get => Making?.Phase==EmberMakingPhase.Publishing ? "正在复核制作副本，请稍候" : _previewStatus ?? _status;
            set { _previewStatus=null; _status=value; _statusType=MessageType.None; }
        }
        internal void Notice(string message, MessageType type)
        {
            Status=message;
            _statusType=type;
        }
        internal IEmberWorkbenchSource Source => _provider as IEmberWorkbenchSource;
        internal bool Alive => !_disposed && !_edit.Closed && ReferenceEquals(EmberLevelAdapters.Get(_edit.Key.adapterId),_provider);
        internal EmberWorkbenchExtension[] Extensions
        {
            get
            {
                var items = Source?.Extensions(Key) ?? Array.Empty<EmberWorkbenchExtension>();
                if (_provider is IEmberObjectSource or IEmberAppearanceSource) items=items.Concat(_objects.Extensions).ToArray();
                if (_provider is IEmberFragmentSource && Objects.Fragments is { } fragments &&
                    (Making==null || fragments.making)) items=items.Append(_fragments.Tool).ToArray();
                if (_provider is IEmberTerrainSource && Objects.Terrain is { } terrain &&
                    (Making==null || terrain.Policy.Making)) items=items.Append(_terrain.Tool).ToArray();
                if (items.Any(x=>string.IsNullOrWhiteSpace(x.id)) || items.GroupBy(x=>x.id).Any(g=>g.Count()>1))
                    throw new InvalidOperationException("扩展 ID 缺失或重复");
                return items.Where(x=>(Making==null || x.allowInMaking) && (x.panel!=EmberPanel.Graph || EmberRoomGraphService.Available)
                    && (x.panel!=EmberPanel.Trial || EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial))
                    && (x.available?.Invoke() ?? true)).ToArray();
            }
        }
        public EmberCanvasDisplay Display { get; private set; } = new();
        public EmberLevelEditSession Edit { get { Require(); return _edit; } }
        public RoomKey Key => _edit.Key;
        public Scope Scope => _drawing ?? Edit.CurrentScope;
        public Rect Viewport { get; private set; }
        public EmberCanvasMode Mode { get; private set; }
        public EmberGuides Guides { get; set; } = EmberGuides.All;
        public bool HideGuides { get; set; }
        public bool White { get; private set; }
        public bool Overlay { get; set; }
        public float Snap { get; set; } = 1;
        public Plan Preview { get; private set; }
        public Vector2 Pointer { get; private set; }
        public Func<Vector2,Vector2> Project, Unproject;
        public ViewContext View => new() {mode=White?"white":"art",phase=Phase,tolerance=4/Scope.zoom,
            query=Mode==EmberCanvasMode.Visual ? ShapeQuery.Visual :
                Mode==EmberCanvasMode.Gameplay ? ShapeQuery.Gameplay : ShapeQuery.Default};
        public string Phase { get; set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Require()
        {
            _edit.RequireHost();
            if (!_current() || !Alive) throw new InvalidOperationException("当前房间或授权已失效");
        }

        private void Changed(Impact _) => _paint();

        internal void Prune()
        {
            var s=Scope;
            var ids=Edit.Snapshot().parts.Select(p=>p.id).ToHashSet();
            if (s.selection.Any(id=>!ids.Contains(id)))
            {
                s.selection=s.selection.Where(ids.Contains).ToArray();
                ApplyScope(s);
            }
        }

        private void ClearPreview()
        {
            if (Preview != null) _edit.Cancel(Preview);
            Preview = null;
            _previewStatus = null;
            Review = _digest = null;
            Before = null;
        }

        private void Release()
        {
            if (_control != 0 && GUIUtility.hotControl == _control) GUIUtility.hotControl = 0;
            _control = 0;
            _gesture = FieldName = null;
            _command = null;
            _sourceStamp = null;
            _tool = null;
            _original = null;
            _stroke = null;
        }

        // 静态形状沿用会话查询。动态形状替换同 owner 的整组静态轮廓，沿用相同权限和层排序。
        internal Hit[] VisibleHits(Rect area)
        {
            var view=View;
            var doc=Edit.Snapshot();
            var declarations=new List<Shape>();
            var inks=Inks(doc,declarations);
            var visible=inks.Where(i=>!i.dynamic).Select(i=>(i.shape.ownerId,i.shape.id)).ToHashSet();
            var hits=Edit.Query(area,view).Where(h=>visible.Contains((h.shape.ownerId,h.shape.id))).ToList();
            var primary=Selection.PrimaryOwners(declarations);
            foreach (var ink in inks.Where(i=>i.dynamic && Selection.Matches(i.shape,view,primary)
                && Selection.Hits(i.shape,area,view.tolerance)))
            {
                var owner=doc.parts.FirstOrDefault(p=>p.id==ink.shape.ownerId);
                if (owner==null) continue;
                hits.Add(new Hit {shape=ink.shape,reason=DynamicReason(doc,ink.shape),
                    displayWarning=ink.shape.DisplayWarning(owner,doc)});
            }
            var drawOrder=inks.Select((ink,index)=>(ink,index)).ToDictionary(
                x=>(x.ink.shape.ownerId,x.ink.shape.id),x=>x.index);
            if (EmberWorkspace.Active && Workbench is { } panel)
            {
                var context=Workspace.Context(panel,Viewport,Viewport,Projection(Viewport,Scope),true);
                if (context!=null)
                    foreach (var entry in EmberWorkspace.For(Source))
                        if (entry.Supports<IEmberWorkspacePick>())
                            hits.RemoveAll(h=>h.Selectable && entry.Invoke<IEmberWorkspacePick>("Pick",
                                x=>!x.Include(context,h.shape.ownerId,h.shape.id)));
            }
            return hits.OrderByDescending(h=>drawOrder[(h.shape.ownerId,h.shape.id)]).ToArray();
        }

        private string DynamicReason(Document doc,Shape shape)
        {
            var p=doc.Get(shape.ownerId);
            var context=Objects;
            var protection=context.Protection();
            var scope=Scope;
            var live=_provider.Read(Key).document;
            var reason=Selection.Reason(live,p,scope,protection) ?? Selection.Reason(doc,p,scope,protection)
                ?? context.Error(p,doc);
            if (reason!=null) return reason;
            foreach (var cell in Selection.Footprint(shape))
            {
                var address=new Address(p.layerId,cell);
                if (scope.cells.Contains(address) || protection.cells.Contains(address)) return "锁格 "+address;
            }
            return null;
        }

        private void CheckDynamic(Plan plan)
        {
            if (!Display.Entries.Any()) return;
            var doc=Edit.Snapshot();
            var declarations=new List<Shape>();
            var inks=Inks(doc,declarations);
            var targets=Changes.BindingTargets(doc,plan.After);
            foreach (var pair in Display.Entries.Where(x=>plan.Impact.members.Contains(x.Key) || targets.Contains(x.Key)))
            {
                if (!inks.Any(x=>x.dynamic && !x.shape.inactive && !x.shape.observation && x.shape.ownerId==pair.Key))
                    throw new InvalidOperationException("动态轮廓已失效 "+pair.Key);
                foreach (var shape in declarations.Where(h=>h.ownerId==pair.Key && !h.inactive && !h.observation && !h.marker))
                {
                    var reason=DynamicReason(doc,shape);
                    if (reason!=null) throw new InvalidOperationException(reason);
                }
            }
        }

        private void ApplyScope(Scope scope)
        {
            Dictionary<string,EmberCanvasDisplay.Item> entries=null;
            bool Eligible(Document doc,Part owner,Scope next,HashSet<Address> locks)
            {
                entries??=Display.Entries.ToDictionary(pair=>pair.Key,pair=>pair.Value);
                if (!entries.TryGetValue(owner.id,out var item)) return true;
                var shapes=item.read().Where(h=>h.ownerId==owner.id).ToArray();
                var primary=Selection.PrimaryOwners(shapes);
                var view=View;
                bool visible=false;
                foreach (var shape in shapes)
                {
                    if (shape.inactive || shape.marker || shape.observation) continue;
                    // 隐藏的有效段仍受整组锁格保护，图框不能取代被隐藏的主段。
                    if (locks.Count!=0 && Selection.Footprint(shape).Any(cell=>locks.Contains(new Address(owner.layerId,cell))))
                        return false;
                    if (!visible && Selection.Matches(shape,view,primary) && Selection.Visible(shape.DisplayLayer(owner,doc),next))
                        visible=Visible(new Ink {shape=shape,style=item.style(shape)});
                }
                return visible;
            }
            Edit.SetCanvasScope(scope,Eligible);
        }

        private void UpdateSelection(Rect area,bool point,bool add,bool subtract)
        {
            _box=null;
            var hits = VisibleHits(area);
            var ids = hits.Where(h=>h.Selectable).Select(h=>h.shape.ownerId).Distinct().ToArray();
            var scope = Scope;
            if (point && ids.Length > 0) ids = new[] {ids[0]};
            if (ids.Length == 0 && hits.Length != 0) Notice(hits[0].reason,MessageType.Warning);
            scope.selection = subtract ? scope.selection.Except(ids).ToArray()
                : add ? scope.selection.Union(ids).ToArray()
                : point && ids.Length == 1 && scope.selection.Contains(ids[0]) ? scope.selection : ids;
            ApplyScope(scope);
        }

        private Command StartCommand()
        {
            var cmd=Begin();
            _sourceStamp=Codec.Hash(_provider.Read(Key))+Objects.Stamp;
            return cmd;
        }

        internal void Down(Event e,Vector2 local)
        {
            Cancel();
            _button=e.button;
            _start = _last = Pointer=local;
            _pan = Scope.pan;
            if (_space || e.button == 2) { _gesture="pan"; _start=e.mousePosition; return; }
            if (Mode == EmberCanvasMode.Measure) { Measure(Pointer); return; }
            _original = Edit.Snapshot();
            if (!string.IsNullOrEmpty(Scope.tool))
            {
                _tool = Extensions.Single(x=>x.id==Scope.tool && x.pointer!=null);
                _gesture="tool";
                _command=StartCommand();
                _tool.pointer(this,EventType.MouseDown,Pointer);
                return;
            }
            var visible=Inks(_original).Where(i=>!i.shape.inactive && !i.shape.observation).Select(i=>i.shape.ownerId).ToHashSet();
            var selected=Scope.selection.Where(visible.Contains).ToArray();
            if (selected.Length!=Scope.selection.Length)
            {
                var s=Scope;
                s.selection=selected;
                ApplyScope(s);
            }
            if (selected.Length==1 && CanResize(_original,selected[0]) &&
                Vector2.Distance(ToScreen(_original.Get(selected[0]).anchor+_original.Get(selected[0]).size),e.mousePosition)<8)
                _gesture="resize";
            else
            {
                float margin=1.5f/Scope.zoom;
                UpdateSelection(new Rect(Pointer-Vector2.one*margin,Vector2.one*(2*margin)),true,e.shift,e.control || e.command);
                _gesture = Scope.selection.Length==0 || e.shift || e.command || e.control ? "box" : "move";
            }
            if (_gesture!="box") _command=StartCommand();
        }

        internal void Drag(Event e,Vector2 local)
        {
            Pointer=local;
            if (_gesture=="pan")
            {
                if (Project!=null) return;
                Edit.Pan(_pan + Vector2.Scale(_start-e.mousePosition,new Vector2(1,-1))/Scope.zoom);
                return;
            }
            _last = Pointer;
            if (_gesture=="box") return;
            if (_tool!=null) { ToolEvent(EventType.MouseDrag); return; }
            var delta = Pointer-_start;
            if (_gesture=="resize") Resize(_original.Get(_command.ids[0]).size + Rounded(delta));
            else Translate(delta);
        }

        private Vector2 Rounded(Vector2 v) => Snap>0 ? (Vector2)Vector2Int.RoundToInt(v/Snap)*Snap : v;

        private void ToolEvent(EventType type)
        {
            if (!Extensions.Contains(_tool)) throw new InvalidOperationException("工具已失效");
            _tool.pointer(this,type,Pointer);
        }

        internal bool CancelOutside(Event e)
        {
            if (!e.isMouse || Viewport.Contains(e.mousePosition)) return false;
            Blur();
            return true;
        }

        internal void Up(Event e,Vector2 local)
        {
            Pointer=local;
            if (_gesture=="box")
            {
                if (Pointer!=_start)
                {
                    var area=Bounds(_start,Pointer);
                    UpdateSelection(area,false,e.shift,e.control || e.command);
                    _box=area;
                    _boxVersion=_edit.Version;
                }
            }
            else if (_tool!=null)
            {
                if (_tool==_fragments.Tool && (!Viewport.Contains(e.mousePosition) || _last!=Pointer))
                {
                    Cancel();
                    Status="释放位置与预览不同，已取消";
                    return;
                }
                if (_last!=Pointer) Drag(e,Pointer);
                ToolEvent(EventType.MouseUp);
            }
            else if (_gesture!="pan" && _last!=Pointer) Drag(e,Pointer);
            if (Preview!=null) Confirm();
            Release();
        }

        internal bool KeyEvent(Event e)
        {
            bool down=e.type==EventType.KeyDown;
            if (!down && e.type!=EventType.KeyUp) return false;
            if (down && (e.alt || (e.control || e.command) && e.keyCode is KeyCode.Space or KeyCode.H or KeyCode.B)) return false;
            if (e.keyCode==KeyCode.Space) _space=down;
            else if (e.keyCode==KeyCode.H) _hold=down;
            else if (!down) return false;
            else if (e.keyCode==KeyCode.Escape) Cancel();
            else if (_gesture!=null) return false;
            else if (e.control || e.command)
            {
                if (e.keyCode==KeyCode.Z) History(e.shift);
                else if (e.keyCode==KeyCode.Y) History(true);
                else if (e.keyCode==KeyCode.S) Save();
                else return false;
            }
            else return false;
            return true;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal EmberRoomCanvas(EmberLevelEditSession edit,IEmberLevelEditProvider provider,Func<bool> current,
            Action paint,Action<RoomKey,string,string> jump)
        {
            _edit=edit; _provider=provider; _current=current; _paint=paint; _jump=jump;
            edit.Changed+=Changed;
        }

        // 只转移已结束手势的状态。保留工具、面板、显示租约和视口，不重新打开磁盘草稿。
        internal EmberRoomCanvas Rebind()
        {
            Suspend();
            _edit.Changed-=Changed;
            var next=(EmberRoomCanvas)MemberwiseClone();
            next._displayLeases=new();
            next.Display=Display.Transfer();
            next._edit=_edit.Rebind();
            next._current=()=>next.Workspace.CurrentEdit(next._edit);
            next._edit.Changed+=next.Changed;
            _disposed=true;
            return next;
        }

        internal void Close()
        {
            if (_disposed) return;
            using var host=new EmberLevelEditSession.HostScope(_edit);
            try { try { Suspend(); } finally { Display.Dispose(); } }
            finally { _disposed=true; _edit.Changed-=Changed; _edit.Close(); }
        }

        internal void Suspend()
        {
            try { Blur(); Cancel(); }
            finally { EndDisplay(White); Project=Unproject=null; }
        }

        public void Repaint() { Require(); _paint(); }
        public void Jump(RoomKey key,string slot,string page="") { Require(); _jump(key,slot,page); }
        public void Locate(Vector2 point,string member=null)
        {
            var s=Scope;
            s.pan=point;
            s.selection=string.IsNullOrEmpty(member)?Array.Empty<string>():new[]{Edit.Snapshot().Get(member).id};
            SetScope(s);
        }

        internal void SetPresentationWhite(bool white) => White=white;

        public void SetWhite(bool value)
        {
            Require();
            if (Making?.Following==true && !Making.PlayerAvailable)
                throw new InvalidOperationException("等待玩家恢复后再切换显示");
            if (Making==null && EmberLevelEditSession.Playing) { White=value; return; }
            bool reset=!value && HasPalette && EmberWorkspace.For(Source).Any(entry=>
                !entry.PaletteFailed && entry.Invoke<IEmberWorkspacePalette>("ResetArtVisibility",x=>x.ResetArtVisibility));
            var old=reset?Scope:null;
            reset=reset && (!string.IsNullOrEmpty(old.solo) || old.hidden.Length!=0 || old.dimmed.Length!=0);
            if (reset && IsInteracting) throw new InvalidOperationException("请先结束当前手势再恢复全层显示");
            if (reset)
            {
                var next=Scope;
                next.solo="";
                next.hidden=next.dimmed=Array.Empty<string>();
                ApplyScope(next);
            }
            try { ChangeDisplay(value,reset); }
            catch { if (reset) ApplyScope(old); throw; }
            _paint();
        }

        public void SetScope(Scope s)
        {
            Require();
            Cancel();
            if (s.mode==SelectionMode.Single || Mode==EmberCanvasMode.Gameplay) s.linked=false;
            var old=Scope;
            if (!old.selection.SequenceEqual(s.selection)) _box=null;
            ApplyScope(s);
            if (HasPalette && Making?.Independent==true && (old.solo!=s.solo ||
                !old.hidden.SequenceEqual(s.hidden) || !old.dimmed.SequenceEqual(s.dimmed)))
                RefreshDisplay(true);
            _paint();
        }

        internal bool AutoFit { get => _fit; set => _fit=value; }

        internal void RestoreTool(EmberCanvasMode mode) => Mode=mode;

        public void SelectTool(EmberCanvasMode mode,string id="")
        {
            if (!string.IsNullOrEmpty(id)) Extensions.Single(x=>x.id==id && x.pointer!=null);
            Cancel();
            Mode=mode;
            var s=Scope;
            s.tool=id;
            SetScope(s);
        }

        public Command Gesture => _command;
        // 数值编辑也会创建命令，只有画布按下后由 Up 收尾的命令才属于拖动。
        internal bool DraggingCommand => _gesture!=null && Gesture!=null;
        internal bool HasPendingTransaction => FieldName!=null || Review!=null || (Preview!=null && !DraggingCommand);
        public Command Begin() => new(Edit) {operationId=Guid.NewGuid().ToString("N"),ids=Scope.selection};

        public void Propose(Command command)
        {
            _edit.RequireHost();
            ClearPreview();
            if (_sourceStamp!=null && _sourceStamp!=Codec.Hash(_provider.Read(Key))+Objects.Stamp)
                throw new InvalidOperationException("手势期间来源已变化，请重新操作");
            Preview=Edit.Preview(command);
            try
            {
                if (Mode==EmberCanvasMode.Visual && Changes.BindingTargets(Edit.Snapshot(),Preview.After).Count!=0)
                    throw new InvalidOperationException("仅美术模式不可更改关联");
                CheckDynamic(Preview);
            }
            catch { ClearPreview(); throw; }
            _previewStatus=Summary(Preview);
            _paint();
        }

        public void ReviewPlan(string label,Plan plan,Document before)
        {
            Cancel();
            Require();
            Review=label;
            Before=before.Copy();
            Preview=plan;
            _digest=plan.Digest;
            Right=true;
            _previewStatus=Summary(plan);
        }

        public void Confirm()
        {
            _edit.RequireHost();
            if (Preview==null) throw new InvalidOperationException("请先预览");
            try
            {
                CheckDynamic(Preview);
                var result=Review==null ? Edit.Commit(Preview) : Edit.Confirm(Preview,_digest);
                if (_disposed) return; // Changed 内解绑，提交已完成。
                if (Making==null) Prune();
                Status=Preview.LocalSyncOnly ? "仅同步本地基准" : Preview.NoChange ? "无变化" :
                    $"已完成 · 版本 {result.Version} · 游标 {result.Cursor}";
            }
            finally { ClearPreview(); Release(); _paint(); }
        }

        public void Cancel()
        {
            _edit.RequireHost();
            ReleaseLibrary();
            AppearancePreview=null;
            PickStart=false;
            var old=_tool;
            _tool=null;
            try { old?.cancel?.Invoke(this); }
            finally
            {
                try { ReleaseTemporary(); }
                finally { ClearPreview(); Release(); _paint(); }
            }
        }

        internal void DetachInput()
        {
            _edit.RequireHost();
            _space=_hold=false;
            try { Cancel(); }
            finally { _edit.InvalidatePlans(); }
        }

        public void Blur()
        {
            _edit.RequireHost();
            _space=_hold=false;
            ReleaseTemporary();
            if (Review==null && (_libraryControl!=0 || AppearancePreview!=null || _control!=0 || FieldName!=null || Preview!=null)) Cancel();
        }

        public void SetViewport(Rect viewport)
        {
            _edit.RequireHost();
            Viewport=viewport;
            if (_fit && viewport.width>32 && viewport.height>32)
            {
                var doc=Edit.Snapshot();
                Fit(new Rect(Vector2.zero,doc.size));
            }
        }

        public Vector2 ToScreen(Vector2 p)
        {
            if (Project!=null) return Project(p);
            var s=_drawing??_edit.CurrentScope;
            return Viewport.center + Vector2.Scale(p-s.pan,new Vector2(s.zoom,-s.zoom));
        }

        public Vector2 ToLocal(Vector2 p)
        {
            if (Unproject!=null) return Unproject(p);
            var s=_drawing??_edit.CurrentScope;
            return s.pan + Vector2.Scale(p-Viewport.center,new Vector2(1,-1))/s.zoom;
        }

        public Vector3 World(Vector2 p) => Edit.Snapshot().localToWorld.MultiplyPoint3x4(p);
        public Vector2 FromWorld(Vector3 p) => Edit.Snapshot().localToWorld.inverse.MultiplyPoint3x4(p);

        public void Fit(Rect frame)
        {
            if (frame.width<=0 || frame.height<=0) throw new InvalidOperationException("缺少有效取景");
            var s=Scope;
            s.pan=frame.center;
            s.zoom=Mathf.Clamp(Mathf.Min((Viewport.width-32)/frame.width,(Viewport.height-32)/frame.height),.01f,512);
            _fit=false;
            SetScope(s);
        }

        /// <summary>宿主在绘制其他控件前调用，使用相同视口和投影。返回是否消费事件。</summary>
        public bool Input(Event e,bool focused)
        {
            Require();
            int id=GUIUtility.GetControlID("EmberRoomCanvas".GetHashCode(),FocusType.Keyboard,Viewport);
            if (!focused)
            {
                if (_control!=0 || _space || _hold || _libraryControl!=0) Blur();
                return false;
            }
            bool inside=Viewport.Contains(e.mousePosition);
            if ((inside || _control!=0) && (e.isMouse || e.type==EventType.ScrollWheel)) Pointer=ToLocal(e.mousePosition);
            try
            {
                if (Transfer(e,id,inside)) { e.Use(); _paint(); return true; }
                if (_control!=0 && (e.type is EventType.Ignore or EventType.MouseLeaveWindow or EventType.MouseDown ||
                    e.type is EventType.MouseUp or EventType.MouseDrag && e.button!=_button ||
                    e.rawType==EventType.MouseUp && e.type!=EventType.MouseUp ||
                    GUIUtility.hotControl!=_control))
                { Blur(); return false; }
                if (_control!=0 && CancelOutside(e)) return false;
                if (e.type==EventType.KeyUp)
                {
                    if (e.keyCode==KeyCode.Space) _space=false;
                    if (e.keyCode==KeyCode.H) _hold=false;
                }
                if (e.type==EventType.MouseDown && !inside) _hold=_space=false;
                if (GUIUtility.hotControl!=0 && GUIUtility.hotControl!=_control) return false;
                if (e.type==EventType.MouseDown && inside && (e.button==0 || e.button==2 || e.button==1 && CanErase()))
                {
                    if (Scope.tool==_fragments.Tool.id && (EditorGUIUtility.editingTextField ||
                        !string.IsNullOrEmpty(UnityEngine.Input.compositionString)))
                    {
                        GUI.FocusControl(null);
                        EditorGUIUtility.editingTextField=false;
                        e.Use();
                        return true;
                    }
                    GUI.FocusControl(null);
                    EditorGUIUtility.editingTextField=false;
                    GUIUtility.keyboardControl=id;
                    if (PickStart && Making==null)
                    {
                        StartPoint=Pointer;
                        PickStart=false;
                        Status="候选脚点 "+Pointer.ToString("F2")+" · 点击制作试玩校验";
                    }
                    else Down(e,Pointer);
                    if (_gesture!=null) { GUIUtility.hotControl=_control=id; }
                }
                else if (_control!=0 && e.type==EventType.MouseDrag) Drag(e,Pointer);
                else if (_control!=0 && e.type==EventType.MouseUp) Up(e,Pointer);
                else if (inside && e.type==EventType.ScrollWheel && _control==0 && Project==null)
                {
                    var s=Scope;
                    s.zoom=Mathf.Clamp(s.zoom*Mathf.Pow(1.12f,-e.delta.y),.01f,512);
                    s.pan=Pointer-Vector2.Scale(e.mousePosition-Viewport.center,new Vector2(1,-1))/s.zoom;
                    SetScope(s);
                }
                else if (focused && (GUIUtility.keyboardControl==id || _control==id) && !EditorGUIUtility.editingTextField &&
                    string.IsNullOrEmpty(UnityEngine.Input.compositionString))
                {
                    if (e.type==EventType.ValidateCommand || e.type==EventType.ExecuteCommand)
                    {
                        if (e.commandName!="UndoRedoPerformed" && e.commandName!="Undo" && e.commandName!="Redo") return false;
                        if (e.type==EventType.ExecuteCommand && e.commandName!="UndoRedoPerformed" && _gesture==null)
                            History(e.commandName=="Redo");
                    }
                    else if (!KeyEvent(e)) return false;
                }
                else return false;
                e.Use();
                _paint();
                return true;
            }
            catch { Cancel(); throw; }
        }
        #endregion
    }
}
