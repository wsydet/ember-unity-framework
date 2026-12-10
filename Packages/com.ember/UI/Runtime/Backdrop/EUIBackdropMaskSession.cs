using Cysharp.Threading.Tasks;

using UnityEngine;
using UnityEngine.UI;

namespace Ember.UI
{
    /// <summary>每次借用独立所有权；回池不保留 RT、材质或页面回调。</summary>
    /// <para>淡入淡出走蒙版自身的 CanvasGroup，不去改玻璃面颜色：玻璃面颜色一旦随透明度变化，
    /// shader 里「底色与 tint 的混合比例」也会跟着变，模糊会拖到后半段才突然出现。
    /// 同时把模糊强度从 0 拉到目标值（<see cref="IEUIBackdropBlurControl"/>），
    /// 让画面是「逐渐虚化」而不是「清晰画面直接叠一层已经糊好的图」。</para>
    internal sealed class EUIBackdropMaskSession : MonoBehaviour
    {
        #region 内部参数
        private IEUIBackdropLease _lease;
        private EUIBackdropGraphic _surface;
        private EUIBackdropGroup _borrower;
        private Image _image;
        private CanvasGroup _fade;
        private Color _tint;
        private bool _imageCarriesTint;
        private float _alpha = 1f;
        private float _blur = 1f;
        private int _generation;
        public IEUIBackdropLease Lease => _lease;
        /// <summary>当前遮罩不透明度（0~1）。</summary>
        public float Alpha => _alpha;
        private CanvasGroup Fade
        {
            get
            {
                if (_fade) return _fade;
                _fade = GetComponent<CanvasGroup>();
                if (!_fade) _fade = gameObject.AddComponent<CanvasGroup>();
                return _fade;
            }
        }
        #endregion

        #region 生命周期
        private void OnDisable() { Release(); }
        private void OnDestroy() { Release(); }
        #endregion

        #region 外部方法
        public void Configure(Canvas foreground, int boundary, EUIMaskEffect effect, EUIBackdropSettings settings, Color tint)
        {
            Release();
            _image = GetComponent<Image>();
            _tint = tint; _imageCarriesTint = false;
            if (_image) _image.color = tint;
            var group = foreground ? foreground.GetComponent<EUIBackdropGroup>() : null;
            if (effect != EUIMaskEffect.Blur || (settings && settings.UpdateMode == EUIBackdropUpdateMode.Off))
            { group?.UseOwnLease(); _imageCarriesTint = true; ApplyTint(); ApplyFade(); return; }
            _lease = EUIBackdrop.Provider?.Acquire(new EUIBackdropRequest(foreground, boundary, settings, ++_generation));
            if (_lease == null)
            {
                if (settings) _tint = settings.FallbackColor;
                _imageCarriesTint = true; group?.UseOwnLease(); ApplyTint(); ApplyFade(); return;
            }
            if (!_surface)
            {
                var go = new GameObject("Blur Surface", typeof(RectTransform), typeof(CanvasRenderer), typeof(EUIBackdropGraphic));
                go.layer = gameObject.layer; go.transform.SetParent(transform, false);
                var rect = (RectTransform)go.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
                _surface = go.GetComponent<EUIBackdropGraphic>(); _surface.raycastTarget = false; _surface.EdgeLight = 0;
            }
            _surface.gameObject.SetActive(true); _surface.SetLease(_lease);
            if (_image) _image.color = Color.clear;
            _borrower = group;
            group?.SetExternalLease(_lease);
            EUIBackdrop.MarkOrderDirty();
            ApplyTint(); ApplyFade();
        }

        /// <summary>立即设置遮罩不透明度；只动 CanvasGroup，不改玻璃面颜色与模糊强度。</summary>
        public void SetAlpha(float alpha)
        {
            _alpha = float.IsNaN(alpha) || float.IsInfinity(alpha) ? 0f : Mathf.Clamp01(alpha);
            ApplyFade();
        }

        /// <summary>立即设置模糊强度倍率（0 = 不额外扩散）。无模糊面或 provider 不支持时只记录状态。</summary>
        public void SetBlur(float blur)
        {
            _blur = float.IsNaN(blur) || float.IsInfinity(blur) ? 1f : Mathf.Clamp01(blur);
            if (_lease is IEUIBackdropBlurControl control) control.BlurScale = _blur;
        }

        /// <summary>在 duration 秒内淡到 target，并同步把模糊强度从 0（打开）或当前值（关闭）拉到 target。</summary>
        /// <para>时长跟随全局时间缩放（GM 慢放、Time.timeScale），与页面过渡动画同源；
        /// 完全暂停（timeScale=0）时退回真实时间，避免遮罩卡在透明不可见。</para>
        public async UniTask FadeAsync(float target, float duration)
        {
            int generation = _generation;
            target = Mathf.Clamp01(target);
            float fromAlpha = _alpha;
            bool entering = target > fromAlpha;
            float fromBlur = entering ? 0f : _blur;
            if (duration <= 0f || Mathf.Approximately(fromAlpha, target))
            {
                SetAlpha(target);
                SetBlur(target);
                Capture();
                return;
            }
            // 入场第一步之前先把模糊放到 0：此时遮罩还透明，看不到，但抓屏已经按新半径生成。
            SetBlur(fromBlur);
            Capture();
            float elapsed = 0f;
            while (elapsed < duration && generation == _generation)
            {
                await UniTask.Yield(PlayerLoopTiming.Update);
                if (generation != _generation) return;
                elapsed += Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float s = t * t * (3f - 2f * t);
                _alpha = Mathf.LerpUnclamped(fromAlpha, target, s); ApplyFade();
                _blur = Mathf.LerpUnclamped(fromBlur, target, s);
                if (_lease is IEUIBackdropBlurControl control) control.BlurScale = _blur;
                Capture();
            }
            if (generation != _generation) return;
            SetAlpha(target);
            SetBlur(target);
            Capture();
        }

        public void Release()
        {
            _generation++;
            _alpha = 1f; _blur = 1f;
            ApplyFade();
            if (_surface) { _surface.SetLease(null); _surface.gameObject.SetActive(false); }
            if (_borrower) _borrower.RevokeExternalLease(_lease);
            _borrower = null;
            _lease?.Dispose(); _lease = null;
            _imageCarriesTint = false;
        }
        #endregion

        #region 内部方法
        /// <summary>玻璃面/兜底图只落一次完整 tint；透明度由 CanvasGroup 承担，shader 混合比例保持恒定。</summary>
        private void ApplyTint()
        {
            if (_imageCarriesTint) { if (_image) _image.color = _tint; return; }
            if (_surface) _surface.color = _tint;
        }

        private void ApplyFade()
        {
            var group = Fade;
            if (group) group.alpha = _alpha;
        }

        /// <summary>淡变期间按帧重抓，模糊半径的变化才能逐帧看到；结束/回池后恢复原来的节流节奏。</summary>
        private void Capture()
        {
            if (_lease is IEUIBackdropBlurControl) _lease.Invalidate();
        }
        #endregion
    }
}
