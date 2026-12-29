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
        private EmberLevelWorkbench _panel;
        private EmberWorkbenchSession.Binding _binding;
        private bool _dispatching;
        private bool FocusedPanel => _panel && _panel.Binding==_binding && _binding?.Active==true &&
            EditorApplication.isFocused && EditorWindow.focusedWindow==_panel;
        private bool PanelWrite => !Independent || _dispatching && FocusedPanel && _view?.Bound==true;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private bool Paused() => HoldsPause(_world,_pause) && Live() && Owns(_request);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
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

        internal void DrawRunningRoom(EmberLevelWorkbench panel,Rect area)
        {
            if (!Independent || Phase!=EmberMakingPhase.Running || _busy || _disposed ||
                Event.current.type!=EventType.Repaint || panel.Role!=EmberLevelPanelRole.Room ||
                Canvas.Workbench!=panel || panel.Binding?.Active!=true || !Owns(_request) || !Live()) return;
            using var host=Host();
            Canvas.DrawRunning(area,_current.Copy());
        }

        // 只在同步绘制栈内借用主机。非焦点面板可绘制，不能通过副本提交。
        internal bool DrawPanel(EmberLevelWorkbench panel,Action draw)
        {
            if (!Independent || !_entered || _disposed || _dispatching || _view?.Bound!=true ||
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
            if (!focused && input.type is not (EventType.Layout or EventType.Repaint)) return true;
            _dispatching=focused && input.type is not (EventType.Layout or EventType.Repaint or EventType.Ignore);
            try { draw(); }
            finally { _dispatching=false; }
            return true;
        }
        #endregion
    }
}
