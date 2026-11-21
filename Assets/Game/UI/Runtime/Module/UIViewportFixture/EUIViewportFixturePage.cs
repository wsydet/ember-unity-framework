/*=============================================================
 * author       : Bingo
 * prefab name  : EUIViewportFixturePage
 * ui role      : Page (EUIViewportFixturePage)
 * create date  : 2026/11/20 19:06:45
==============================================================*/
using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Game.UI
{
    /// <summary>Git保留的视口夹具参数；不纳入正式base模板。</summary>
    public sealed class EUIViewportFixtureTransitionRequest
    {
        public float Duration = .65f;
        public Action<Ember.UI.EUIPage> OnFrame;
    }

    public partial class EUIViewportFixturePage
    {
        private EUIViewportFixtureTransitionRequest _transitionRequest;
        // ── UI 配置 ──



        // ── 生命周期钩子（在此文件中填充业务逻辑） ──

        public override void OnInit()
        {
            // 在此处初始化业务数据和事件绑定
            base.OnInit();
        }

        public override void OnOpen(object param)
        {
            // UI 开始一次使用，处理传入参数
            base.OnOpen(param);
            _transitionRequest = param as EUIViewportFixtureTransitionRequest;
        }

        public override async UniTask OnCustomEnter()
        {
            var request = _transitionRequest;
            if (request == null) return;
            var rect = (RectTransform)Page.Transform;
            var originalPosition = rect.anchoredPosition; var originalScale = rect.localScale;
            float elapsed = 0;
            try
            {
                while (Page.GameObject && Page.State == Ember.UI.PageState.Showing && elapsed < request.Duration)
                {
                    float t = Mathf.Clamp01(elapsed / Mathf.Max(.01f, request.Duration));
                    Page.CanvasGroup.alpha = t;
                    rect.localScale = originalScale * Mathf.Lerp(.1f, 1, t);
                    rect.anchoredPosition = originalPosition + new Vector2(300, 180) * (1 - t);
                    request.OnFrame?.Invoke(Page);
                    await UniTask.NextFrame(); elapsed += Time.unscaledDeltaTime;
                }
            }
            finally
            {
                if (Page.GameObject && ReferenceEquals(_transitionRequest, request))
                {
                    rect.anchoredPosition = originalPosition; rect.localScale = originalScale;
                    if (Page.State == Ember.UI.PageState.Showing || Page.State == Ember.UI.PageState.Opened)
                        Page.CanvasGroup.alpha = 1;
                }
            }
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
            _transitionRequest = null;
            base.OnDispose();
        }
    }
}
