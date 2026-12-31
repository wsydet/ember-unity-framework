using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Ember.LevelAuthoring.Editor.Editing;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public sealed partial class EmberWorkspaceCommands
    {
        internal Func<string[],Vector2,string,string,EmberFragment,EmberFragment> saveFragment;

        /// <summary>仅在编辑态，从本次已确认选区中保存指定成员。不会修改来源房间或历史。</summary>
        public EmberWorkspaceResult SaveFragment(string[] members,Vector2 anchor,string title,
            out EmberFragment saved,string tags="",EmberFragment previous=null)
        {
            saved=null;
            if (saveFragment==null) return Expired();
            try
            {
                saved=saveFragment(members,anchor,title,tags,previous);
                return new EmberWorkspaceResult(nameof(SaveFragment));
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                return new EmberWorkspaceResult(nameof(SaveFragment),
                    string.IsNullOrWhiteSpace(error.Message)?"蓝图保存失败":error.Message);
            }
        }
    }

    public enum EmberDropPhase { Hover, Paint, Exit, Cancel, Accepted, Rejected }

    /// <summary>发起拖动时解析一次。返回 null 沿用普通素材的 Build，蓝图由宿主签发专用命令。</summary>
    public interface IEmberWorkspaceFragmentDrop : IEmberWorkspaceDrop
    {
        EmberFragmentDrop ResolveFragment(string key);
    }

    /// <summary>冻结已保存蓝图及映射选择。预览和放置时仍核对库原文。</summary>
    public sealed class EmberFragmentDrop
    {
        #region 内部参数
        private readonly EmberFragment _fragment;
        private readonly bool _mirror;
        private readonly Dictionary<string,string> _layers,_bindings;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberFragmentDrop(EmberFragment fragment,bool mirror=false,
            Dictionary<string,string> layers=null,Dictionary<string,string> bindings=null)
        {
            if (fragment==null || string.IsNullOrEmpty(fragment.rawHash))
                throw new ArgumentException("请先选择已保存的蓝图");
            _fragment=Codec.Copy(fragment);
            _fragment.rawHash=fragment.rawHash;
            _mirror=mirror;
            _layers=layers==null?null:new Dictionary<string,string>(layers);
            _bindings=bindings==null?null:new Dictionary<string,string>(bindings);
        }

        internal void Begin(Command command) =>
            EmberFragmentPlacement.Begin(command,_fragment,_mirror,_layers,_bindings);
        #endregion
    }

    public sealed class EmberDropPoint
    {
        public string Key { get; internal set; }
        public string Layer { get; internal set; }
        public Vector2 Local { get; internal set; }
        public Vector2Int Cell { get; internal set; }
        public Vector2 Snapped { get; internal set; }
        public string Reason { get; internal set; }
        public bool Allowed => string.IsNullOrEmpty(Reason);

        internal static EmberDropPoint At(EmberWorkspaceContext view,string key,Vector2 mouse)
        {
            Vector2 local=view.LocalToScreen.inverse.MultiplyPoint3x4(mouse);
            var grid=view.LocalToGrid;
            var cell=Vector2Int.FloorToInt(grid.MultiplyPoint3x4(local));
            Vector2 snapped=grid.inverse.MultiplyPoint3x4(new Vector3(cell.x,cell.y));
            return new EmberDropPoint {Key=key,Layer=view.Selection.active,Local=local,Cell=cell,Snapped=snapped,
                Reason=view.Area.Contains(mouse) && view.Clip.Contains(mouse) && new Rect(Vector2.zero,view.Size).Contains(local)
                    && grid.determinant!=0 && view.LocalToScreen.determinant!=0?null:"超出可用画布或网格无效"};
        }
    }

    /// <summary>Check 每次重新判定素材，返回空表示允许。Build 只在落下时修改本次 Snapshot。
    /// 仅在 Paint 绘制，Exit 清除悬停。所有回调均不持有命令或会话。</summary>
    public interface IEmberWorkspaceDrop
    {
        string Check(EmberWorkspaceContext view,EmberDropPoint point);
        Document Build(EmberWorkspaceContext view,EmberDropPoint point);
        void Update(EmberWorkspaceContext view,EmberDropPoint point,EmberDropPhase phase);
    }
}

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部参数
        private const string DragId="Ember.LevelAuthoring.Workspace";
        private sealed class DragToken
        {
            internal readonly string Key;
            internal DragToken(string key) { Key=key; }
        }

        internal sealed class Transfer
        {
            internal EmberWorkspace.Registration Entry;
            internal EmberWorkspaceContext Origin,Target;
            internal EmberLevelWorkbench Tools,Panel;
            internal EmberRoomCanvas Canvas;
            internal string Material,Source;
            internal EmberDropPoint Point;
            internal EmberFragmentDrop Fragment;
            internal Command Placement;
            internal bool InGap;
            internal Func<bool> Live;
            internal bool Consumed;
            internal string Release;
            internal Vector2 Mouse;
            internal bool Sent,Dispatching;
            internal double ReleasedAt;
        }
        private Transfer _drag;
        private EmberRoomCanvas _paintCanvas;
        private long _paintVersion;
        private string _paintRequest,_paintMaterial;
        private DragToken _token;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string Fingerprint(EmberRoomCanvas c)
        {
            using var timing=EmberWorkspaceTiming.Measure("Drop.Fingerprint");
            SourceSnapshot source;
            using (EmberWorkspaceTiming.Measure("Provider.Read")) source=c.Source.Read(c.Key);
            return Codec.Hash(source)+c.Objects.Stamp;
        }

        private void BindFragmentSave(EmberWorkspaceCommands commands,EmberLevelWorkbench window,
            EmberWorkspaceContext context,EmberWorkspace.Registration entry)
        {
            var canvas=Room;
            commands.saveFragment=(members,anchor,title,tags,previous)=>
            {
                using var host=new EmberLevelEditSession.HostScope(canvas.Session);
                var reason=Denied(window,context,entry,EmberWorkspaceAction.Select);
                if (reason!=null) throw new InvalidOperationException(reason);
                if (Room!=canvas || canvas.Making!=null || EmberLevelEditSession.Playing ||
                    context.DraftVersion!=context.Stamp.ConfirmedVersion || canvas.IsInteracting || _drag!=null)
                    throw new InvalidOperationException("请在编辑态结束手势并确认草稿后再保存蓝图");
                var selection=canvas.Scope.selection;
                if (members==null || members.Length==0 || !selection.SequenceEqual(context.Selection.selection) ||
                    members.Except(selection).Any())
                    throw new InvalidOperationException("请从当前选区选择蓝图成员");
                _commandBusy=true;
                try { return EmberFragmentLibrary.Save(canvas.Edit,members.ToArray(),anchor,title,tags,previous); }
                finally { _commandBusy=false; }
            };
        }

        private void BeginDrag(EmberRoomCanvas c,EmberWorkspaceContext origin,EmberWorkspace.Registration entry,string key)
        {
            if (Event.current.type!=EventType.MouseDrag || Event.current.button!=0 || GUIUtility.hotControl!=0 ||
                !entry.Supports<IEmberWorkspaceDrop>() || string.IsNullOrWhiteSpace(key) ||
                !c.Workbench || c.Workbench.Role!=EmberLevelPanelRole.Room || c.Page!="" || _drag!=null)
                throw new InvalidOperationException("请从工具面板拖动有效素材到独立房间画布");
            var tools=(EmberLevelWorkbench)EditorWindow.focusedWindow;
            var target=Context(c.Workbench);
            if (target==null || origin.DraftVersion!=target.DraftVersion)
                throw new InvalidOperationException("房间绑定已失效");
            var drag=Issue(c,tools,origin,target,entry,key);
            DragAndDrop.PrepareStartDrag();
            _token=new DragToken(key);
            DragAndDrop.SetGenericData(DragId,_token);
            DragAndDrop.StartDrag(key);
            drag.Live=()=>Native && EditorApplication.isFocused && FocusAllowed(drag,EditorWindow.focusedWindow);
            Track(drag);
            Event.current.Use();
        }

        internal void Track(Transfer drag)
        {
            _drag=drag;
            EditorApplication.focusChanged+=FocusChanged;
        }

        private void FocusChanged(bool focused)
        {
            if (!focused) EndDrag(EmberDropPhase.Cancel,"编辑器失去焦点");
        }

        private static bool FocusAllowed(Transfer d,EditorWindow current) =>
            current==d.Tools || current==d.Panel || d.InGap && current==null;

        private bool Native => _drag!=null && _token!=null && ReferenceEquals(DragAndDrop.GetGenericData(DragId),_token) &&
            _token.Key==_drag.Material && DragAndDrop.objectReferences is not {Length:>0} && DragAndDrop.paths is not {Length:>0};

        private static bool NotifyDrop(Transfer d,EmberDropPhase phase) =>
            d.Entry.Invoke<IEmberWorkspaceDrop>("Drop."+phase,x=>{x.Update(d.Target,d.Point,phase);return true;});

        private void EndDrag(EmberDropPhase phase,string reason=null)
        {
            var d=_drag;
            if (d==null) return;
            EditorApplication.focusChanged-=FocusChanged;
            _drag=null;
            _token=null;
            d.Consumed=true;
            d.Point??=new EmberDropPoint {Key=d.Material,Layer=d.Origin.Selection.active};
            d.Point.Reason=reason;
            NotifyDrop(d,phase);
            Repaint();
        }

        private bool Bound(Transfer d) => !d.Consumed && !d.Entry.PaletteFailed && d.Entry.Active && Attached(d.Tools) && Attached(d.Panel) &&
            _contexts.TryGetValue(d.Tools,out var from) && d.Origin.Stamp.SameTarget(from.Stamp) &&
            _contexts.TryGetValue(d.Panel,out var to) && d.Target.Stamp.SameTarget(to.Stamp) &&
            d.Canvas==Room && d.Canvas.Workbench==d.Panel && d.Canvas.Alive && HasAccess &&
            ReferenceEquals(d.Canvas.Source,d.Entry.Source) && d.Canvas.Session.Version==d.Origin.DraftVersion &&
            d.Canvas.Making?.Phase==d.Origin.Phase && d.Canvas.Making?.RequestId==d.Origin.Stamp.Request &&
            (d.Canvas.Making?.GameBinding??0)==d.Origin.Stamp.GameBinding && d.Canvas.Page=="";

        private string CheckDrop(Transfer d,EmberWorkspaceContext view,bool perform)
        {
            using var timing=EmberWorkspaceTiming.Measure("Drop.Gate");
            var c=d.Canvas;
            if (!Bound(d) || d.Live?.Invoke()==false || perform && d.Live!=null && EditorWindow.focusedWindow!=d.Panel ||
                !d.Target.Stamp.SameTarget(view.Stamp) || !Codec.Equal(d.Origin.Key,c.Key) ||
                c.Session.Slot!=d.Origin.Stamp.Slot || c.Scope.active!=d.Origin.Selection.active ||
                view.DraftVersion!=view.Stamp.ConfirmedVersion || !view.Visible ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPaused ||
                EditorUtility.scriptCompilationFailed) return "来源、绑定、房槽、图层或版本已过期";
            if (c.Making!=null)
            {
                if (c.Making!=EmberLevelTrialSession.Making) return "制作请求已过期";
                var reason=c.Making.DropDenied(d.Panel,perform);
                if (reason!=null) return reason;
            }
            else
            {
                if (EmberLevelEditSession.Playing) return "运行中只读";
                using (EmberWorkspaceTiming.Measure("Drop.RequireWrite")) EmberLevelAccess.RequireWrite();
            }
            // 蓝图专用命令检查全部实际写入层，不要求无关的活动层可写。
            if (d.Fragment!=null) return null;
            var scope=c.Scope;
            var layer=view.Document.layers.SingleOrDefault(x=>x.id==scope.active);
            if (layer==null || !scope.Includes(layer.id)) return "请选择可编辑的可见层";
            return EmberObjectPanels.LayerBlock(layer,scope,c.Objects.Protection());
        }

        private static string CheckMaterial(Transfer d)
        {
            using var timing=EmberWorkspaceTiming.Measure("Drop.Check");
            string error=null;
            return d.Entry.Invoke<IEmberWorkspaceDrop>("Drop.Check",x=>
            {
                error=x.Check(d.Target,d.Point);
                return true;
            })?error:"素材扩展失效";
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static Transfer Issue(EmberRoomCanvas c,EmberLevelWorkbench tools,EmberWorkspaceContext origin,
            EmberWorkspaceContext target,EmberWorkspace.Registration entry,string key)
        {
            var d=new Transfer {Canvas=c,Tools=tools,Panel=c.Workbench,Entry=entry,Origin=origin,Target=target,
                Material=key,Source=Fingerprint(c)};
            if (entry.Supports<IEmberWorkspaceFragmentDrop>() &&
                !entry.Invoke<IEmberWorkspaceFragmentDrop>("Drop.Resolve",x=>
                {
                    d.Fragment=x.ResolveFragment(key);
                    return true;
                })) throw new InvalidOperationException("蓝图来源已失效");
            return d;
        }

        internal string Place(Transfer d,EmberWorkspaceContext view,Vector2 mouse,bool perform)
        {
            using var timing=EmberWorkspaceTiming.Measure(d.Fragment==null?
                (perform?"Material.Perform":"Material.Hover"):(perform?"Fragment.Perform":"Fragment.Hover"),
                d.Origin.Stamp.Request,d.Material);
            if (d.Consumed || _commandBusy || d.Canvas.IsInteracting) return "拖动已结束或存在其他手势";
            _commandBusy=true;
            var c=d.Canvas;
            try
            {
                using var host=new EmberLevelEditSession.HostScope(c.Session);
                d.Point=EmberDropPoint.At(view,d.Material,mouse);
                var reason=d.Point.Reason??CheckDrop(d,view,perform);
                if (reason!=null) return d.Point.Reason=reason;
                d.Target=view;
                reason=CheckMaterial(d);
                if (!string.IsNullOrEmpty(reason)) return d.Point.Reason=reason;
                if (d.Fragment!=null)
                {
                    if (perform && Fingerprint(c)!=d.Source) return d.Point.Reason="蓝图目标来源已改变";
                    bool repeated=d.Placement!=null;
                    if (d.Placement==null)
                    {
                        var command=c.Begin();
                        d.Fragment.Begin(command);
                        d.Placement=command;
                    }
                    bool same=repeated && d.Placement.to.Equals(d.Point.Snapped);
                    d.Placement.to=d.Point.Snapped;
                    if (!perform)
                    {
                        using var hover=EmberWorkspaceTiming.Measure(same?"Fragment.Same":"Fragment.Moved");
                        // 使用实时校验读取的同一份来源，不额外读取提供者。
                        c.Session.CheckPlacement(d.Placement,source=>Codec.Hash(source)+c.Objects.Stamp==d.Source);
                        return null;
                    }
                    using (EmberWorkspaceTiming.Measure("Drop.Propose")) c.Propose(d.Placement);
                }
                else
                {
                    if (!perform) return null;
                    Document candidate=null;
                    if (Fingerprint(c)!=d.Source) return "来源已改变或素材不可用";
                    using (EmberWorkspaceTiming.Measure("Drop.Build"))
                        if (!d.Entry.Invoke<IEmberWorkspaceDrop>("Drop.Build",x=> (candidate=x.Build(view,d.Point))!=null))
                            return "来源已改变或素材不可用";
                    reason=CheckDrop(d,view,true);
                    if (reason!=null || c.IsInteracting) return reason??"存在其他手势";
                    using (EmberWorkspaceTiming.Measure("Drop.Propose")) Propose(c,view,candidate);
                }
                try
                {
                    var plan=c.Preview;
                    EmberRoomGeometry.RequireSameGeometry(view.Document,plan.After);
                    if (!Codec.Equal(view.Document.properties,plan.After.properties) ||
                        plan.NoChange || plan.Impact.members.Length==0 ||
                        d.Fragment==null && (plan.After.parts.Any(p=>plan.Impact.members.Contains(p.id) && p.layerId!=d.Point.Layer) ||
                        view.Document.parts.Any(p=>plan.Impact.members.Contains(p.id) && p.layerId!=d.Point.Layer)))
                        return "拖动必须在当前层产生有效放置";
                    reason=CheckMaterial(d);
                    if (!string.IsNullOrEmpty(reason)) return reason;
                    reason=CheckDrop(d,view,true);
                    if (reason!=null || c.Preview!=plan || Fingerprint(c)!=d.Source || !Bound(d))
                        return reason??"提交前来源或绑定已变化";
                    d.Consumed=true;
                    c.Confirm();
                    return null;
                }
                finally { if (c.Preview!=null && !c.Session.Closed) c.Cancel(); }
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                string message=string.IsNullOrWhiteSpace(error.Message)?"放置失败":error.Message;
                if (d.Point!=null) d.Point.Reason=message;
                return message;
            }
            finally { if (perform) d.Consumed=true; _commandBusy=false; }
        }

        internal void ObserveDrag(bool focused,EditorWindow current)
        {
            // Confirm 同步通知 Publishing 时，由 DragInput 唯一收尾。
            var d=_drag;
            if (d==null || d.Consumed) return;
            if (!focused) EndDrag(EmberDropPhase.Cancel,"编辑器失去焦点");
            // 等待反馈采用编辑器实时时钟，避免面板隐藏后遗留可执行的旧输入。
            else if (d.Release!=null && EditorApplication.timeSinceStartup-d.ReleasedAt>2)
                EndDrag(EmberDropPhase.Cancel,"放置等待超时");
            else if (d.Release!=null && current!=d.Panel || !FocusAllowed(d,current)) EndDrag(EmberDropPhase.Cancel,"焦点离开拖动窗口");
            else if (!Bound(d)) EndDrag(EmberDropPhase.Cancel,"拖动绑定或权限变化");
            else if (d.Live?.Invoke()==false) EndDrag(EmberDropPhase.Cancel,"素材身份已失效");
            else if (current==d.Panel) d.InGap=false;
        }

        internal void DragLifecycle(EmberLevelWorkbench window,Event e)
        {
            var d=_drag;
            if (d==null || window!=d.Tools && window!=d.Panel) return;
            if (d.Release!=null)
            {
                if (!Bound(d) || !EditorApplication.isFocused || EditorWindow.focusedWindow!=d.Panel ||
                    e.type is EventType.MouseDown or EventType.KeyDown or EventType.DragUpdated or EventType.ScrollWheel)
                    EndDrag(EmberDropPhase.Cancel,"等待放置期间输入或绑定变化");
                return;
            }
            // 浮窗间允许焦点窗口暂空。仍逐帧核验应用焦点、原生令牌和绑定。
            if (window==d.Tools && e.type==EventType.DragExited) { d.InGap=true; return; }
            if (e.type==EventType.MouseDown ||
                e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape || e.type==EventType.MouseUp ||
                e.type==EventType.DragExited && window==d.Panel || !EditorApplication.isFocused || !Bound(d))
            {
                EndDrag(EmberDropPhase.Cancel,"拖动已取消");
                return;
            }
            if (window!=d.Panel) return;
            if (!Native)
            {
                if (e.type is EventType.DragPerform or EventType.DragUpdated)
                    EndDrag(EmberDropPhase.Cancel,"素材身份已失效");
                return;
            }
            if (e.type==EventType.DragPerform && d.Canvas.Viewport.Contains(e.mousePosition) &&
                (EditorWindow.focusedWindow==d.Tools || d.InGap && EditorWindow.focusedWindow==null)) window.Focus();
        }

        internal bool Hovering(EmberLevelWorkbench panel) => _drag?.Panel==panel && Native;

        // 原生拖动结束后不再依赖 Unity 的临时令牌。仅原面板在绘制反馈后可消费一次。
        private void DispatchDrop(Transfer d)
        {
            if (_drag!=d || d.Consumed) return;
            try
            {
                if (!d.Panel || !Bound(d) || !d.Live() || EditorApplication.timeSinceStartup-d.ReleasedAt>2) return;
                d.Dispatching=true;
                d.Panel.SendEvent(new Event {type=EventType.ExecuteCommand,commandName=d.Release});
            }
            finally
            {
                d.Dispatching=false;
                if (_drag==d) EndDrag(EmberDropPhase.Cancel,"未取得房间面板写入权限");
            }
        }

        private bool ReleasedInput(Transfer d,Rect area,Event e)
        {
            if (e.type==EventType.Repaint)
            {
                using var feedback=EmberWorkspaceTiming.Measure("Drop.Feedback",d.Origin.Stamp.Request,d.Material);
                EditorGUI.HelpBox(new Rect(area.x+4,area.y+4,Mathf.Max(1,area.width-8),28),"正在核对放置位置…",MessageType.Info);
                if (!d.Sent)
                {
                    d.Sent=true;
                    EditorApplication.delayCall+=()=>DispatchDrop(d);
                }
                return false;
            }
            if (e.type==EventType.DragPerform) { e.Use(); return true; }
            if (!d.Dispatching || e.type!=EventType.ExecuteCommand || e.commandName!=d.Release) return false;
            var view=Context(d.Panel,area,area,EmberRoomCanvas.Projection(area,Room.Scope),true);
            string error="等待放置期间画布已变化";
            try
            {
                if (view!=null && area.Equals(d.Target.Area) && view.LocalToScreen.Equals(d.Target.LocalToScreen) &&
                    Codec.Equal(view.Selection,d.Target.Selection) && view.White==d.Target.White)
                    error=Place(d,view,d.Mouse,true);
                if (error!=null && Room==d.Canvas) Room.Notice(error,MessageType.Warning);
                if (error==null)
                {
                    _paintCanvas=d.Canvas;
                    _paintVersion=d.Canvas.Session.Version;
                    _paintRequest=d.Origin.Stamp.Request;
                    _paintMaterial=d.Material;
                }
            }
            finally
            {
                if (_drag==d) EndDrag(error==null?EmberDropPhase.Accepted:EmberDropPhase.Rejected,error);
                e.Use();
            }
            return true;
        }

        // 原生令牌和窗口焦点已由 DragInput 确认。门禁可能调用提供者，失败也必须消费事件并结束本次拖动。
        internal bool TryRelease(Transfer d,EmberWorkspaceContext view,Event e)
        {
            if (_drag!=d || d.Consumed || d.Release!=null) return false;
            string denied="房间未取得写焦点或拖动已失效";
            try
            {
                if (view==null || _commandBusy || d.Canvas.IsInteracting) return false;
                using var host=new EmberLevelEditSession.HostScope(d.Canvas.Session);
                denied=CheckDrop(d,view,true);
                if (denied!=null || _drag!=d || d.Consumed) return false;
                d.Mouse=e.mousePosition;
                d.Target=view;
                d.ReleasedAt=EditorApplication.timeSinceStartup;
                d.Release=Guid.NewGuid().ToString("N");
                return true;
            }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                denied=string.IsNullOrWhiteSpace(error.Message)?"放置检查失败":error.Message;
                return false;
            }
            finally
            {
                if (denied!=null && _drag==d)
                {
                    e.Use();
                    if (Room==d.Canvas) Room.Notice(denied,MessageType.Warning);
                    EndDrag(EmberDropPhase.Rejected,denied);
                }
            }
        }

        internal bool DragInput(EmberLevelWorkbench panel,Rect area,Event e)
        {
            if (_paintCanvas!=null && e.type==EventType.Repaint)
            {
                if (_paintCanvas!=Room || !Room.Alive) _paintCanvas=null;
                else if (Room.Workbench==panel && (Room.Making?.ConfirmedVersion??Room.Session.Version)>=_paintVersion)
                {
                    if ((Room.Making?.ConfirmedVersion??Room.Session.Version)==_paintVersion)
                    {
                        using var first=EmberWorkspaceTiming.Measure("Drop.FirstPaint",_paintRequest,_paintMaterial);
                    }
                    _paintCanvas=null;
                }
            }
            if (_drag?.Release!=null && _drag.Panel==panel) return ReleasedInput(_drag,area,e);
            if (!Hovering(panel)) return false;
            var d=_drag;
            if (e.type==EventType.Repaint)
            {
                if (d.Point==null) return false;
                using var paint=EmberWorkspaceTiming.Measure("Drop.Paint",d.Origin.Stamp.Request,d.Material);
                var color=GUI.color;
                var matrix=GUI.matrix;
                var handles=Handles.color;
                GUI.BeginClip(area,-area.position,Vector2.zero,false);
                try { if (!NotifyDrop(d,EmberDropPhase.Paint)) EndDrag(EmberDropPhase.Cancel,"预览失败"); }
                finally
                {
                    GUI.matrix=matrix;
                    GUI.color=color;
                    Handles.color=handles;
                    GUI.EndClip();
                }
                return false;
            }
            if (e.type is not (EventType.DragUpdated or EventType.DragPerform)) return false;
            bool perform=e.type==EventType.DragPerform;
            if (!area.Contains(e.mousePosition))
            {
                if (d.Point!=null) { NotifyDrop(d,EmberDropPhase.Exit); d.Point=null; panel.Repaint(); }
                if (perform) EndDrag(EmberDropPhase.Rejected,"不在画布内");
                return false;
            }
            var view=Context(panel,area,area,EmberRoomCanvas.Projection(area,Room.Scope),true);
            bool focused=EditorApplication.isFocused && EditorWindow.focusedWindow==panel;
            if (perform)
            {
                using var release=EmberWorkspaceTiming.Measure("Drop.Release",d.Origin.Stamp.Request,d.Material);
                DragAndDrop.visualMode=DragAndDropVisualMode.Rejected;
                if (!TryRelease(d,focused && d.Live!=null?view:null,e)) return true;
                d.Live=()=>_drag==d && EditorApplication.isFocused && EditorWindow.focusedWindow==panel;
                DragAndDrop.visualMode=DragAndDropVisualMode.Copy;
                DragAndDrop.AcceptDrag();
                e.Use();
                panel.Repaint();
                return true;
            }
            var error=view==null || !EditorApplication.isFocused?
                "房间未取得写焦点或拖动已失效":Place(d,view,e.mousePosition,false);
            DragAndDrop.visualMode=error==null?DragAndDropVisualMode.Copy:DragAndDropVisualMode.Rejected;
            if (d.Point==null || !NotifyDrop(d,EmberDropPhase.Hover)) EndDrag(EmberDropPhase.Cancel,error??"预览失败");
            e.Use();
            panel.Repaint();
            return true;
        }
        #endregion
    }
}
