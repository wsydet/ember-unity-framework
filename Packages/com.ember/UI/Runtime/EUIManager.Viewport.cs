using System;
using Ember.Basic;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.UI
{
    public partial class EUIManager
    {
        #region 内部参数
        private EUIViewportController _viewport;
        private GameObject _viewportHost;
        public EUIViewportController Viewport => _viewport;
        #endregion
        #region 外部方法
        /// <summary>显式启用项目的视口系统。未调用的旧消费项目保持原行为。</summary>
        public void SetViewportProjectDefault(EUIViewportProfile profile)
        {
            EnsureViewport(); _viewport.SetProjectDefault(profile);
        }
        public void SetViewportProjectDefault(EUIViewportSettings settings)
        {
            EnsureViewport(); _viewport.SetProjectDefault(settings);
        }
        public IDisposable SetViewportContext(EUIViewportProfile profile)
        {
            EnsureViewport(); return _viewport.SetContext(profile);
        }
        public IDisposable SetViewportContext(EUIViewportSettings settings)
        {
            EnsureViewport(); return _viewport.SetContext(settings);
        }
        /// <summary>明确命名避免与 object args 重载歧义。每次请求存储值快照。</summary>
        public void ShowWithViewport(EUIPageDef pageDef, EUIViewportSettings viewport, object args = null,
            Action<EUIPage> onComplete = null, Func<bool> isCurrent = null, EUIPage parentPage = null)
        {
            EnqueueShow(pageDef, args, onComplete, parentPage, isCurrent, viewport);
        }
        #endregion
        #region 内部方法
        private void EnsureViewport()
        {
            if (!_initialized || _sessionStopped) throw new InvalidOperationException("UI manager is not running.");
            if (_viewport != null) return;
            _viewportHost = new GameObject("EUIViewportContext", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            _viewportHost.transform.SetParent(_viewEngine.UIRoot, false);
            // UIRoot may be on Default while its screen-space pages are on UI.
            // The backdrop provider temporarily assigns capture layers; the ordinary path must be visible too.
            _viewportHost.layer = LayerMask.NameToLayer("UI");
            var canvas = _viewportHost.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = _viewEngine.UICamera;
            canvas.overrideSorting = true; canvas.sortingOrder = -32760;
            var group = _viewportHost.GetComponent<CanvasGroup>(); group.interactable = false; group.blocksRaycasts = false;
            var root = (RectTransform)_viewportHost.transform; Stretch(root);
            var surface = _viewportHost.AddComponent<EUIViewportSurface>();
            var viewportRoot = MakeViewportChild<RectTransform>(root, "Viewport");
            var opaque = MakeViewportChild<Image>(viewportRoot, "OpaqueGuarantee");
            var full = MakeViewportChild<EUIViewportFillGraphic>(viewportRoot, "FullscreenFill");
            var device = MakeViewportChild<EUIViewportFillGraphic>(viewportRoot, "DeviceOutsideFill");
            var aspect = MakeViewportChild<EUIViewportFillGraphic>(viewportRoot, "AspectOutsideFill");
            surface.Configure(default, viewportRoot, opaque, full, device, aspect);
            _viewport = new EUIViewportController(surface);
        }
        private static T MakeViewportChild<T>(RectTransform parent, string name) where T : Component
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            Stretch((RectTransform)go.transform);
            return typeof(T) == typeof(RectTransform) ? go.GetComponent<T>() : go.AddComponent<T>();
        }
        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        private void StopViewport()
        {
            var viewport = _viewport; _viewport = null; viewport?.Dispose();
            if (_viewportHost) UnityEngine.Object.Destroy(_viewportHost);
            _viewportHost = null;
        }
        #endregion
    }
}
