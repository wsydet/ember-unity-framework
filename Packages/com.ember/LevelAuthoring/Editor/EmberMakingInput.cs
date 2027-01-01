using System;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>可选声明。制作期间关闭旁路玩家输入，仅消费 World.Run，ClearInput 同步丢弃所有缓存。</summary>
    public interface IEmberIndependentMakingSource : IEmberMakingSource { }

    public sealed partial class EmberMakingSession
    {
        #region 内部参数
        internal bool Independent { get; }
        internal long GameBinding { get; private set; }
        internal long ConfirmedVersion { get; private set; }
        internal Document ConfirmedDocument => _current;
        private EmberLevelWorkbench _panel;
        private EmberWorkbenchSession.Binding _binding;
        private bool _dispatching;
        private bool FocusedPanel => _panel && _panel.Binding==_binding && _binding?.Active==true &&
            EditorApplication.isFocused && EditorWindow.focusedWindow==_panel;
        private bool PanelWrite => !Independent || _dispatching && FocusedPanel && GameBound;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Paused() => !EditorApplication.isPaused && HoldsPause(_world,_pause) && Live() && Owns(_request);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal string DropDenied(EmberLevelWorkbench panel,bool perform)
        {
            if (perform) return CommandDenied(panel,EmberWorkspaceAction.Preview);
            return RoomAvailable(panel) && Editable()?null:"缺少独占暂停或世界未就绪";
        }

        internal string CommandDenied(EmberLevelWorkbench panel,EmberWorkspaceAction action)
        {
            if (IsAttached && action==EmberWorkspaceAction.Retry) return "由游戏负责重生与读档";
            bool ready=Independent && !_disposed && !_busy && !_pendingFrame && GameBound &&
                Owns(_request) && Live() && !_world.Busy && !EditorApplication.isPaused &&
                Canvas.Workspace?.Room==Canvas;
            return Denied(action,Phase,ready,_edit.Version,ConfirmedVersion,ready && Editable(),
                PanelWrite && _panel==panel);
        }

        internal static string Denied(EmberWorkspaceAction action,EmberMakingPhase phase,bool ready,
            long version,long confirmed,bool editable,bool panelWrite)
        {
            if (!ready || version!=confirmed) return "制作绑定、世界或确认版本不可用";
            if (phase==EmberMakingPhase.Running)
                return action is EmberWorkspaceAction.Pause or EmberWorkspaceAction.Retry?null:"运行中只允许暂停或重试";
            if (phase!=EmberMakingPhase.Editing || !editable) return "没有独占暂停或正在同步";
            if (action is EmberWorkspaceAction.Continue or EmberWorkspaceAction.Retry) return null;
            if (action==EmberWorkspaceAction.Pause) return "已暂停";
            return panelWrite?null:"缺少本次面板写租约";
        }

        internal static bool HoldsPause(IEmberMakingWorld world,IDisposable lease) =>
            lease!=null && !world.Busy && world.OwnsPause(lease);

        internal static void ResetPaused(IEmberMakingWorld world,IDisposable lease,Document document,EmberMakingStart start)
        {
            Require(HoldsPause(world,lease),"复位前暂停已失效");
            world.Reset(document,start);
            Require(HoldsPause(world,lease),"复位期间暂停已失效");
        }

        internal bool CanPlay(EmberMakingView view) => !_busy && view==_view && view.Bound &&
            Phase==EmberMakingPhase.Running && !_world.Busy && _pause==null && _panel==null &&
            Owns(_request) && Live();

        internal void BlurPanels() => ReleasePanel(_panel);

        internal void ReleasePanel(EmberLevelWorkbench panel)
        {
            if (ReferenceEquals(_panel,null) || !ReferenceEquals(panel,_panel)) return;
            _panel=null;
            _binding=null;
            _dispatching=false;
            // Changed 回调可能同步关闭窗口。立刻撤销派发资格，在命令锁释放后再取消手势。
            if (!EmberLevelEditSession.DeferWhileBusy(CancelPanelInput)) CancelPanelInput();
        }

        private void CancelPanelInput()
        {
            if (_disposed || _panel || Canvas.Making!=this) return;
            using var host=Host();
            Canvas.DetachInput();
        }

        private bool RoomAvailable(EmberLevelWorkbench panel) =>
            Independent && !_busy && !_disposed && GameBound && panel &&
            panel.Role==EmberLevelPanelRole.Room && Canvas.Workbench==panel && panel.Binding?.Active==true &&
            Canvas.Workspace.Room==Canvas && Owns(_request) && (Following || Live());

        // 未安装扩展时 ObservePanels 会撤销绑定。只给内部绘制复用窗口本地身份，不签发外部命令。
        private EmberWorkspaceContext RoomView(EmberLevelWorkbench panel,Rect area,Scope camera)
        {
            var projection=EmberRoomCanvas.Projection(area,camera);
            if (EmberWorkspace.For(Canvas.Source).Length!=0)
                return Canvas.Workspace.Context(panel,area,area,projection,true);
            var key=Canvas.Key;
            return new EmberWorkspaceContext
            {
                Document=_current,Selection=Canvas.Scope,LocalToScreen=projection,Area=area,Clip=area,
                Role=EmberWorkspaceRole.Room,White=Canvas.White,Phase=Phase,
                Stamp=new EmberWorkspaceStamp
                {
                    Request=RequestId,GameBinding=GameBinding,ConfirmedVersion=ConfirmedVersion,
                    Source=key.adapterId,Room=key.roomId,Placement=key.placementId,Slot=_edit.Slot,Frame=Time.frameCount
                }
            };
        }

        internal void SampleRoom(EmberLevelWorkbench panel)
        {
            if (Phase is not (EmberMakingPhase.Running or EmberMakingPhase.Editing) || !RoomAvailable(panel)) return;
            using var host=Host();
            bool running=Phase==EmberMakingPhase.Running;
            var live=panel.Live;
            var area=running?live.Area:Canvas.Viewport;
            if (area.width<1 || area.height<1) area=new Rect(Vector2.zero,panel.position.size);
            if (running) live.SetArea(Canvas,area,_current);
            var view=RoomView(panel,area,running?live.Camera:Canvas.Scope);
            if (live.Sample(Canvas,view,running)) panel.Repaint();
        }

        internal void DrawRunningRoom(EmberLevelWorkbench panel,Rect area)
        {
            if (Phase!=EmberMakingPhase.Running || !RoomAvailable(panel)) return;
            using var host=Host();
            var live=panel.Live;
            live.SetArea(Canvas,area,_current);
            panel.ViewInput(area,_current.size);
            if (Event.current.type!=EventType.Repaint) return;
            var view=RoomView(panel,area,live.Camera);
            if (view==null) return;
            // 首次显示或换目标可在这里引导采样。正常帧由窗口 Update 推进。
            if (!live.Ready(view)) live.Sample(Canvas,view,true);
            if (live.SampleError!=null)
            {
                EditorGUI.HelpBox(new Rect(area.x+4,area.y+4,Mathf.Max(1,area.width-8),32),
                    live.SampleError,MessageType.Warning);
                return;
            }
            live.Draw(Canvas,view);
        }

        // 只在同步绘制栈内借用主机。非焦点面板可绘制，不能通过副本提交。
        internal bool DrawPanel(EmberLevelWorkbench panel,Action draw)
        {
            if (!Independent || !_entered || _disposed || _dispatching || !GameBound || EditorApplication.isPaused ||
                !panel || panel.Binding?.Active!=true || panel.Role is not (EmberLevelPanelRole.Room or EmberLevelPanelRole.Tools) ||
                panel.Role==EmberLevelPanelRole.Room && Canvas.Workbench!=panel ||
                Canvas.Workspace.Room!=Canvas) return false;
            using var host=Host();
            if (!Editable()) return false;
            bool focused=EditorApplication.isFocused && EditorWindow.focusedWindow==panel;
            if (focused && (_panel!=panel || _binding!=panel.Binding))
            {
                ReleasePanel(_panel);
                _panel=panel;
                _binding=panel.Binding;
            }
            var input=Event.current;
            if (!focused && input.type is not (EventType.Layout or EventType.Repaint) &&
                !(input.type==EventType.DragUpdated && Canvas.Workspace.Hovering(panel))) return true;
            _dispatching=focused && input.type is not (EventType.Layout or EventType.Repaint or EventType.Ignore);
            try { draw(); }
            finally { _dispatching=false; }
            return true;
        }
        #endregion
    }
}
