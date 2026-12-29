using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Ember.LevelAuthoring.Editor.Editing;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberDropPhase { Hover, Paint, Exit, Cancel, Accepted, Rejected }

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
            internal Func<bool> Live;
            internal bool Consumed;
        }
        private Transfer _drag;
        private DragToken _token;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string Fingerprint(EmberRoomCanvas c) => Codec.Hash(c.Source.Read(c.Key))+c.Objects.Stamp;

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
            drag.Live=()=>Native && EditorApplication.isFocused &&
                (EditorWindow.focusedWindow==tools || EditorWindow.focusedWindow==drag.Panel);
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
                EmberLevelAccess.RequireWrite();
            }
            var scope=c.Scope;
            var layer=view.Document.layers.SingleOrDefault(x=>x.id==scope.active);
            if (layer==null || !scope.Includes(layer.id)) return "请选择可编辑的可见层";
            return EmberObjectPanels.LayerBlock(layer,scope,c.Objects.Protection());
        }

        private static string CheckMaterial(Transfer d)
        {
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
            EmberWorkspaceContext target,EmberWorkspace.Registration entry,string key) =>
            new() {Canvas=c,Tools=tools,Panel=c.Workbench,Entry=entry,Origin=origin,Target=target,
                Material=key,Source=Fingerprint(c)};

        internal string Place(Transfer d,EmberWorkspaceContext view,Vector2 mouse,bool perform)
        {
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
                if (!perform) return null;
                Document candidate=null;
                if (Fingerprint(c)!=d.Source ||
                    !d.Entry.Invoke<IEmberWorkspaceDrop>("Drop.Build",x=> (candidate=x.Build(view,d.Point))!=null))
                    return "来源已改变或素材不可用";
                reason=CheckDrop(d,view,true);
                if (reason!=null || c.IsInteracting) return reason??"存在其他手势";
                Propose(c,view,candidate);
                try
                {
                    var plan=c.Preview;
                    EmberRoomGeometry.RequireSameGeometry(view.Document,plan.After);
                    if (!Codec.Equal(view.Document.properties,plan.After.properties) ||
                        plan.NoChange || plan.Impact.members.Length==0 ||
                        plan.After.parts.Any(p=>plan.Impact.members.Contains(p.id) && p.layerId!=d.Point.Layer) ||
                        view.Document.parts.Any(p=>plan.Impact.members.Contains(p.id) && p.layerId!=d.Point.Layer))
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
            if (!focused || current!=d.Tools && current!=d.Panel || !Bound(d) || d.Live?.Invoke()==false)
                EndDrag(EmberDropPhase.Cancel,"素材身份、焦点、权限或目标已变化");
        }

        internal void DragLifecycle(EmberLevelWorkbench window,Event e)
        {
            var d=_drag;
            if (d==null || window!=d.Tools && window!=d.Panel) return;
            // 跨窗口时源窗也收到 DragExited。等编辑器下一次更新再核验宿主签发的身份。
            if (window==d.Tools && e.type==EventType.DragExited) return;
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
                EditorWindow.focusedWindow==d.Tools) window.Focus();
        }

        internal bool Hovering(EmberLevelWorkbench panel) => _drag?.Panel==panel && Native;

        internal bool DragInput(EmberLevelWorkbench panel,Rect area,Event e)
        {
            if (!Hovering(panel)) return false;
            var d=_drag;
            if (e.type==EventType.Repaint)
            {
                if (d.Point==null) return false;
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
            var error=view==null || !EditorApplication.isFocused || perform && EditorWindow.focusedWindow!=panel?
                "房间未取得写焦点":Place(d,view,e.mousePosition,perform);
            DragAndDrop.visualMode=error==null?DragAndDropVisualMode.Copy:DragAndDropVisualMode.Rejected;
            if (perform)
            {
                try
                {
                    if (error==null) DragAndDrop.AcceptDrag();
                    else if (Room==d.Canvas) Room.Notice(error,MessageType.Warning);
                }
                finally { EndDrag(error==null?EmberDropPhase.Accepted:EmberDropPhase.Rejected,error); }
            }
            else if (d.Point==null || !NotifyDrop(d,EmberDropPhase.Hover)) EndDrag(EmberDropPhase.Cancel,error??"预览失败");
            e.Use();
            panel.Repaint();
            return true;
        }
        #endregion
    }
}
