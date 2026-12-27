/*=============================================================
 * author       : Bingo
 * prefab name  : EUIProductionSettingsPage
 * ui role      : Page (EUIProductionSettingsPage)
 * create date  : 2026/12/21 21:48:14
==============================================================*/
using Ember.Core;

namespace Game.UI
{
    public partial class EUIProductionSettingsPage
    {
        // ── UI 配置 ──



        // ── 生命周期钩子（在此文件中填充业务逻辑） ──

        public override void OnInit()
        {
            // 在此处初始化业务数据和事件绑定
            base.OnInit();
            Btn_Back.onClick.AddListener(OnBack);
        }

        private void OnBack()
        {
            var fsm = GameLauncher.Instance.Fsm;
            if (fsm?.ModeSession?.IsCurrent == true) fsm.RequestPop();
        }

        public override void OnOpen(object param)
        {
            // UI 开始一次使用，处理传入参数
            base.OnOpen(param);
        }

        public override void OnShow()
        {
            // UI 变为可见
            base.OnShow();
        }

        public override void OnHide()
        {
            // UI 被隐藏
            base.OnHide();
        }

        public override void OnClose()
        {
            // UI 结束本次使用
            base.OnClose();
        }

        public override void OnDispose()
        {
            // 清理：注销事件、释放引用
            Btn_Back.onClick.RemoveListener(OnBack);
            base.OnDispose();
        }
    }
}
