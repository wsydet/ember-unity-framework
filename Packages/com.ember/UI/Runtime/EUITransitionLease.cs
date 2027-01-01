using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Ember.UI
{
    /// <summary>映射主视觉的覆盖契约。须与 IEUIControlledTransitionEffect 位于同一组件。</summary>
    public interface IEUITransitionLifecycle
    {
        /// <summary>页面尚隐藏时设置透明初态，清除上次播放留下的视觉。</summary>
        void PrepareTransition(EUITransitionPlayback playback);
        /// <summary>从主遮入完成到主揭开前，必须保持完全覆盖。</summary>
        bool IsCovered { get; }
        /// <summary>仅按传入的播放时钟更新保持动画，静态效果可以留空。</summary>
        void TickCovered(EUITransitionPlayback playback);
        /// <summary>取消、错误或正常结束时回收本次使用的临时资源。</summary>
        void ResetTransition();
    }

    [Serializable]
    public sealed class EUITransitionSlot
    {
        public string Id;
        public MonoBehaviour Effect;
    }

    /// <summary>由页面根节点提供。背景和效果必须为独立子节点。</summary>
    public interface IEUITransitionHost
    {
        RectTransform TransitionRoot { get; }
        GameObject TransitionBackground { get; }
        EUITransitionSlot[] TransitionSlots { get; }
    }

    /// <summary>一次持幕独占的视觉、输入拦截及异步资源引用。</summary>
    internal sealed class EUITransitionLease : IDisposable
    {
        #region 内部参数
        private readonly IEUIResourceProvider _provider;
        private readonly EUITransitionDefinition _definition;
        private readonly Dictionary<GameObject, bool> _original = new();
        private GameObject _background, _instance, _blocker;
        private MonoBehaviour _component;
        private IEUITransitionLifecycle _lifecycle;
        private Canvas _pageCanvas;
        private CanvasGroup _canvas;
        private bool _ownsPrefab, _disposed, _holding;
        private UniTaskCompletionSource<GameObject> _pending;
        internal TransitionEffectId Id => _definition.Id;
        internal float EnterDuration => _definition.EnterDuration;
        internal float ExitDuration => _definition.ExitDuration;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private InvalidOperationException Invalid(string message)
            => new($"转场效果 {_definition.Name} ({_definition.PrefabPath}{_definition.Slot}) {message}");

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new OperationCanceledException();
        }

        private void SaveAndHide(GameObject node, Transform page)
        {
            ThrowIfDisposed();
            if (node.transform == page || !node.transform.IsChildOf(page))
                throw Invalid("背景和效果必须位于宿主的独立子节点。");
            if (!_original.TryAdd(node, node.activeSelf)) return;
            node.SetActive(false);
            // OnDisable 可能同步取消并销毁页面，不可再修改其他节点或发起加载。
            ThrowIfDisposed();
        }

        private MonoBehaviour FindSlot(IEUITransitionHost host, Transform page)
        {
            MonoBehaviour selected = null;
            var slots = host.TransitionSlots;
            ThrowIfDisposed();
            foreach (var slot in slots ?? Array.Empty<EUITransitionSlot>())
            {
                if (slot == null || slot.Id != _definition.Slot) continue;
                if (selected || !slot.Effect || slot.Effect.transform == page || !slot.Effect.transform.IsChildOf(page))
                    throw Invalid("宿主槽重复、组件缺失或不在页面内。");
                selected = slot.Effect;
            }
            if (!selected || selected.GetComponents<IEUITransitionEffect>().Length != 1)
                throw Invalid("宿主槽需要独立的效果节点。");
            return selected;
        }

        private async UniTask<MonoBehaviour> InstantiateAsync(RectTransform root)
        {
            ThrowIfDisposed();
            if (!root || !root.gameObject.activeInHierarchy) throw Invalid("缺少可用的挂点。");
            if (_definition.ShowBackground)
                EUITransitionSettings.ValidateBackgroundOrder(_pageCanvas.transform, _background, root, true);
            var pending = _pending = new UniTaskCompletionSource<GameObject>();
            bool received = false;
            _provider.LoadPrefabAsync(_definition.PrefabPath, prefab =>
            {
                if (received) return;
                received = true;
                if (_disposed)
                {
                    if (prefab) _provider.Release(_definition.PrefabPath);
                    return;
                }
                _ownsPrefab = prefab != null;
                pending.TrySetResult(prefab);
            });
            var asset = await pending.Task;
            _pending = null;
            if (_disposed || !root) throw new OperationCanceledException();
            if (!asset) throw Invalid("加载失败。");
            _instance = Object.Instantiate(asset, root, false);
            if (_disposed)
            {
                DestroyNode(_instance);
                throw new OperationCanceledException();
            }
            var effects = _instance.GetComponents<IEUIControlledTransitionEffect>();
            if (effects.Length != 1) throw Invalid("预制体根节点需要唯一受控组件。");
            return effects[0] as MonoBehaviour;
        }

        private void AddInputBlocker(Transform page)
        {
            // 透明模式不依赖宿主背景的 Image；即使资源未就绪也要拦住下层点击。
            _blocker = new GameObject("Curtain Input", typeof(RectTransform), typeof(Image));
            _blocker.layer = page.gameObject.layer;
            var rect = (RectTransform)_blocker.transform;
            rect.SetParent(page, false);
            ThrowIfDisposed();
            rect.SetAsFirstSibling();
            ThrowIfDisposed();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _blocker.GetComponent<Image>().color = Color.clear;
        }

        private static void DestroyNode(GameObject node)
        {
            if (!node) return;
            node.SetActive(false);
            node.transform.SetParent(null, false);
            Object.Destroy(node);
        }

        private void RequireActive()
        {
            if (_disposed) throw new OperationCanceledException();
            if (!_component || !_component.isActiveAndEnabled || !_canvas || _canvas.alpha != 1f
                || !_pageCanvas || !_pageCanvas.isActiveAndEnabled)
                throw Invalid("主效果已销毁、停用或页面不可见。");
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal EUITransitionLease(EUITransitionDefinition definition, IEUIResourceProvider provider)
        {
            _definition = definition;
            _provider = provider;
        }

        internal async UniTask EnterAsync(EUIPage page, EUICurtainSession session)
        {
            var root = page.GameObject.transform;
            var host = root.GetComponent<IEUITransitionHost>() ?? throw Invalid("页面根节点未声明转场宿主。");
            _pageCanvas = page.Canvas;
            _canvas = page.CanvasGroup;
            _canvas.alpha = 0f;
            AddInputBlocker(root);
            ThrowIfDisposed();
            var background = host.TransitionBackground;
            ThrowIfDisposed();
            _background = background;
            if (_background) SaveAndHide(_background, root);
            else if (_definition.ShowBackground) throw Invalid("未指定要显示的背景。");
            foreach (var effect in root.GetComponentsInChildren<IEUITransitionEffect>(true))
                if (effect is Component component) SaveAndHide(component.gameObject, root);

            var mount = host.TransitionRoot;
            ThrowIfDisposed();
            if (!mount) mount = root as RectTransform;
            if (mount && mount != root && !mount.IsChildOf(root)) throw Invalid("挂点不在宿主页面内。");
            _component = string.IsNullOrWhiteSpace(_definition.Slot)
                ? await InstantiateAsync(mount)
                : FindSlot(host, root);
            session.Playback.Cancellation.ThrowIfCancellationRequested();
            if (!_component || _component is not IEUIControlledTransitionEffect controlled
                || _component is not IEUITransitionLifecycle lifecycle || _component.gameObject == _background)
                throw Invalid("需要独立的受控组件和覆盖契约。");
            if (_definition.ShowBackground)
                EUITransitionSettings.ValidateBackgroundOrder(root, _background, _component.transform, false);
            _lifecycle = lifecycle;
            _component.gameObject.SetActive(true);
            session.Playback.Cancellation.ThrowIfCancellationRequested();
            lifecycle.PrepareTransition(session.Playback);
            session.Playback.Cancellation.ThrowIfCancellationRequested();
            _canvas.alpha = 1f;
            RequireActive();
            await controlled.PlayEnterAsync(session.Playback, session.EnterDuration);
            session.Playback.Cancellation.ThrowIfCancellationRequested();
            _holding = true;
            RequireCovered();
            if (_definition.ShowBackground)
            {
                _background.SetActive(true);
                ThrowIfDisposed();
                EUITransitionSettings.ValidateBackgroundOrder(root, _background, _component.transform, false);
                if (!_background.activeInHierarchy) throw Invalid("背景父节点未激活。");
            }
        }

        internal void RequireCovered()
        {
            RequireActive();
            if (!_holding || !_lifecycle.IsCovered) throw Invalid("主效果未能保持完整覆盖。");
            ThrowIfDisposed();
            if (_definition.ShowBackground)
                EUITransitionSettings.CheckBackgroundHierarchy(_pageCanvas.transform, _background,
                    _component.transform, false);
        }

        internal void Monitor(EUITransitionPlayback playback)
        {
            if (_disposed || _lifecycle == null) return;
            RequireActive();
            if (!_holding) return;
            // 沿用会话播放时钟，时间缩放与暂停策略和进入、退出一致。
            if (playback.DeltaTime > 0f) _lifecycle.TickCovered(playback);
            RequireCovered();
        }

        internal async UniTask ExitAsync(EUICurtainSession session)
        {
            RequireCovered();
            _holding = false;
            if (_background) _background.SetActive(false);
            ThrowIfDisposed();
            await ((IEUIControlledTransitionEffect)_component).PlayExitAsync(session.Playback, session.ExitDuration);
            session.Playback.Cancellation.ThrowIfCancellationRequested();
            if (!_component) throw Invalid("揭开时主效果已销毁。");
            _canvas.alpha = 0f;
        }

        public void Dispose() => Release(true);

        internal void Release(bool restoreNodes)
        {
            if (_disposed) return;
            _disposed = true;
            if (_canvas) _canvas.alpha = 0f;
            _pending?.TrySetCanceled();
            _pending = null;
            try
            {
                if (_component && _lifecycle != null)
                {
                    try { ((IEUIControlledTransitionEffect)_component).HideAllImmediate(); }
                    finally { _lifecycle.ResetTransition(); }
                }
            }
            finally
            {
                try
                {
                    DestroyNode(_blocker);
                    DestroyNode(_instance);
                    // 放弃时宿主将直接销毁。同步 OnDisable 内再次激活同一节点会触发 Unity 重入错误。
                    if (restoreNodes)
                    {
                        foreach (var pair in _original)
                            if (pair.Key) pair.Key.SetActive(pair.Value);
                    }
                    _original.Clear();
                }
                finally
                {
                    _lifecycle = null;
                    _component = null;
                    _canvas = null;
                    _pageCanvas = null;
                    _background = _instance = _blocker = null;
                    if (_ownsPrefab) _provider.Release(_definition.PrefabPath);
                }
            }
        }
        #endregion
    }
}
