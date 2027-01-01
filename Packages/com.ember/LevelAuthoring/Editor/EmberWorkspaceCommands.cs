using System;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>仅在 Draw 返回前有效。Preview 接收已修改的副本，Commit 使用同一扩展在同一窗口签发的预览。</summary>
    public sealed partial class EmberWorkspaceCommands
    {
        internal Func<EmberWorkspaceAction,bool,Document,string[],RoomKey,string,bool,EmberLayerAction?,EmberWorkspaceResult> dispatch;
        internal EmberWorkspaceCommands() { }

        public EmberWorkspaceResult Layer(EmberLayerAction action,string layer=null,bool enabled=true,
            string[] custom=null) => dispatch?.Invoke(EmberWorkspaceAction.Layer,true,null,custom,null,layer,enabled,action)??Expired();

        /// <summary>仅 Tools 内用户发起的 MouseDrag 有效。成功后宿主消费事件。</summary>
        public EmberWorkspaceResult Drag(string key) => Execute(EmberWorkspaceAction.Drag,slotOrTool:key);
        public EmberWorkspaceResult Query(EmberWorkspaceAction action) =>
            dispatch?.Invoke(action,false,null,null,null,null,false,null)??Expired();

        public EmberWorkspaceResult Execute(EmberWorkspaceAction action,Document candidate=null,
            string[] selection=null,RoomKey target=null,string slotOrTool=null,bool white=false) =>
            dispatch?.Invoke(action,true,candidate,selection,target,slotOrTool,white,null)??Expired();

        private static EmberWorkspaceResult Expired() => new("Binding","命令已离开本次面板回调");
    }
}

namespace Ember.LevelAuthoring.Editor
{
    using Editing;
    using Op=Editing.EmberWorkspaceAction;

    internal sealed partial class EmberWorkbenchSession
    {
        #region 内部参数
        private bool _commandBusy;
        internal Action<EmberRoomCanvas,bool> SetWorkspaceWhite { get; set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private string Denied(EmberLevelWorkbench window,EmberWorkspaceContext context,
            EmberWorkspace.Registration entry,Op action)
        {
            var c=Room;
            var making=c?.Making;
            if (_commandBusy || entry.PaletteFailed || !window || !Attached(window) || c==null || c!=_observed ||
                !ReferenceEquals(c.Source,entry.Source) || !entry.Active || !HasAccess || !c.Alive ||
                !_contexts.TryGetValue(window,out var now) || !now.Stamp.Matches(context.Stamp) ||
                context.Stamp.Request!=making?.RequestId || context.Stamp.GameBinding!=(making?.GameBinding??0) ||
                context.DraftVersion!=c.Session.Version || context.Phase!=making?.Phase ||
                EmberLevelEditSession.Playing && (making==null || making!=EmberLevelTrialSession.Making))
                return "绑定、请求、来源或版本已过期";
            if (action is Op.View or Op.Repaint) return null;
            if (c.DraggingCommand) return "请先结束当前手势";
            if (making?.IsAttached==true && action is (Op.Retry or Op.Jump))
                return "附着期间由游戏负责重试和换房";
            if (!context.Visible || !context.Focused || !EditorApplication.isFocused ||
                EditorWindow.focusedWindow!=window || Event.current==null ||
                Event.current.rawType is not (EventType.MouseUp or EventType.MouseDown or EventType.MouseDrag or
                    EventType.KeyDown or EventType.ExecuteCommand))
                return "需要当前可见面板的焦点和输入";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPaused ||
                EditorUtility.scriptCompilationFailed) return "Unity 暂停或编译状态不可操作";
            if (action==Op.White)
                return SetWorkspaceWhite==null?"尚未接入显示事务":null;
            if (action is Op.Pause or Op.Continue or Op.Retry)
            {
                if (making==null || c.IsInteracting) return "请先开始制作并结束手势";
                return making.CommandDenied(window,action);
            }
            if (action==Op.Jump)
            {
                if (c.IsInteracting) return "请先结束当前手势或预览";
                if (making!=null)
                    return making.World is IEmberMakingRoomSwitch
                        ?making.CommandDenied(window,action):"当前制作世界未提供暂停切房";
                EmberLevelAccess.RequireWrite();
                return null;
            }
            if (window.Role is not (EmberLevelPanelRole.Room or EmberLevelPanelRole.Tools or EmberLevelPanelRole.Legacy)
                || window.Role!=EmberLevelPanelRole.Tools && c.Workbench!=window)
                return "当前面板不支持编辑";
            if (making!=null)
            {
                string reason=making.CommandDenied(window,action);
                if (reason!=null) return reason;
            }
            else EmberLevelAccess.RequireWrite();
            bool own=_owner==entry && _previewBinding==context.Stamp.Binding && _preview!=null && _preview==c.Preview;
            if (action is Op.Cancel or Op.Commit) return own?null:"缺少本窗口的有效预览";
            if (c.IsInteracting && (!own || action!=Op.Preview)) return "请先结束当前手势";
            return action switch
            {
                Op.Undo when c.Session.Cursor==0=>"没有可撤销的历史",
                Op.Redo when c.Session.Cursor>=c.Session.HistoryCount=>"没有可重做的历史",
                Op.Layer or Op.Drag when window.Role!=EmberLevelPanelRole.Tools=>"仅支持工具面板",
                Op.Layer or Op.Drag or Op.Undo or Op.Redo or Op.Tool or Op.Select or Op.Preview=>null,
                _=>"不支持此命令"
            };
        }

        private void Execute(EmberRoomCanvas c,EmberWorkspaceContext context,EmberWorkspace.Registration entry,
            Op action,Document candidate,string[] selection,RoomKey target,string slotOrTool,bool white,EmberLayerAction? layer)
        {
            switch (action)
            {
                case Op.View: break;
                case Op.Layer:
                    ChangeLayer(c,layer??throw new InvalidOperationException("请使用 Layer 命令"),slotOrTool,white,selection);
                    break;
                case Op.Drag: BeginDrag(c,context,entry,slotOrTool); break;
                case Op.Repaint: Repaint(); break;
                case Op.White: SetWorkspaceWhite(c,white); break;
                case Op.Pause:
                case Op.Continue: c.Making.ToggleEdit(); break;
                case Op.Retry: c.Making.Retry(); break;
                case Op.Jump:
                    if (target==null || target.adapterId!=context.Stamp.Source ||
                        Array.FindAll(c.Source.Rooms,r=>r!=null && r.slot==slotOrTool && Codec.Equal(r.key,target)).Length!=1)
                        throw new InvalidOperationException("目标房间、槽位或来源未唯一登记");
                    if (c.Making!=null) c.Making.SwitchRoom(Codec.Copy(target),slotOrTool);
                    else ShowRoom(Codec.Copy(target),slotOrTool,"");
                    break;
                case Op.Select:
                    var scope=c.Scope;
                    scope.selection=selection??Array.Empty<string>();
                    c.SetScope(scope);
                    break;
                case Op.Tool: c.SelectTool(EmberCanvasMode.Move,slotOrTool??""); break;
                case Op.Preview:
                    Propose(c,context,candidate);
                    _preview=c.Preview;
                    _previewBinding=context.Stamp.Binding;
                    _owner=entry;
                    break;
                case Op.Commit:
                case Op.Cancel:
                    _owner=null;
                    _preview=null;
                    if (action==Op.Commit) c.Confirm(); else c.Cancel();
                    break;
                case Op.Undo:
                case Op.Redo: c.History(action==Op.Redo); break;
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        // 焦点和写租约已由派发栈校验。先核对候选来源，再签发本会话命令。
        internal static void Propose(EmberRoomCanvas canvas,EmberWorkspaceContext context,Document candidate)
        {
            if (canvas!=Shared.Room || canvas.Session.Version!=context.DraftVersion ||
                canvas.Session.Slot!=context.Stamp.Slot || canvas.Making?.RequestId!=context.Stamp.Request ||
                (canvas.Making?.GameBinding??0)!=context.Stamp.GameBinding)
                throw new InvalidOperationException("预览目标或版本已变更");
            var copy=context.CandidateCopy(candidate);
            var command=canvas.Begin();
            command.kind="replace";
            command.candidate=copy;
            canvas.Propose(command);
        }

        // P02 仅在实际区块绘制处调用。禁用时同样允许绘制，但不能借用命令。
        internal bool DrawExtension(EmberLevelWorkbench window,EmberWorkspaceContext context,
            EmberWorkspace.Registration entry,EmberWorkspaceBlock block,bool enabled)
        {
            var c=Room;
            var commands=new EmberWorkspaceCommands();
            EmberWorkspaceResult Dispatch(Op action,bool execute,Document doc,string[] selection,
                RoomKey target,string argument,bool white,EmberLayerAction? layer)
            {
                EmberWorkspaceResult result;
                try
                {
                    using var host=new EmberLevelEditSession.HostScope(c.Session);
                    string reason=Denied(window,context,entry,action);
                    if (!execute) return new EmberWorkspaceResult("Permission",reason);
                    if (reason!=null) result=new EmberWorkspaceResult("Permission",reason);
                    else
                    {
                        _commandBusy=true;
                        try { Execute(c,context,entry,action,doc,selection,target,argument,white,layer); }
                        finally { _commandBusy=false; }
                        result=new EmberWorkspaceResult(action.ToString());
                    }
                }
                catch (ExitGUIException) { throw; }
                catch (Exception e) { result=new EmberWorkspaceResult(action.ToString(),e.Message); }
                if (execute && c==Room && _contexts.TryGetValue(window,out var current) &&
                    current.Stamp.Binding==context.Stamp.Binding &&
                    (result.Stage=="Permission" || action is not (Op.Pause or Op.Continue or Op.Retry)))
                    Send(c,current,EmberWorkspaceEvent.Command,action,result);
                return result;
            }

            if (enabled)
            {
                commands.dispatch=Dispatch;
                BindFragmentSave(commands,window,context,entry);
                if (block==EmberWorkspaceBlock.Navigation && window.Role==EmberLevelPanelRole.World)
                    BindTone(commands,window,context,entry);
            }
            try
            {
                int before=entry.InvocationFailures;
                bool drawn=entry.Invoke<IEmberWorkspacePanel>("Draw."+block,x=>x.Draw(context,block,commands));
                if (before!=entry.InvocationFailures)
                {
                    if (block==EmberWorkspaceBlock.ToolsBody) entry.PaletteFailed=true;
                    ReleaseCommands(entry);
                }
                return drawn;
            }
            finally { commands.dispatch=null; commands.saveFragment=null; commands.tone=null; }
        }
        #endregion
    }
}
