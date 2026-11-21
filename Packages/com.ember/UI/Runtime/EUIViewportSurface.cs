using System;
using Ember.Resource;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.UI
{
    /// <summary>由 EUI 展示事务激活，OnEnable 不取得模式所有权。</summary>
    [DisallowMultipleComponent]
    public sealed class EUIViewportSurface : MonoBehaviour
    {
        #region 编辑器面板参数
        [SerializeField] private EUIViewportSettings _settings;
        [SerializeField] private RectTransform _viewportRoot;
        [SerializeField] private Image _opaque;
        [SerializeField] private EUIViewportFillGraphic _fullscreen;
        [SerializeField] private EUIViewportFillGraphic _deviceOutside;
        [SerializeField] private EUIViewportFillGraphic _aspectOutside;
        #endregion
        #region 内部参数
        private readonly EmberAssetHandleSlot<Sprite>[] _slots = { new(), new(), new() };
        private readonly Sprite[] _sprites = new Sprite[3];
        private readonly IDisposable[] _customSessions = new IDisposable[3];
        internal Func<string, IEUIViewportPresenterFactory> CustomFactory;
        private EUIViewportSettings _resolved;
        private IEmberViewportGeometryProvider _geometry;
        private EUIBackdropGroup _group;
        private int _generation;
        private bool _presenting;
        public EUIViewportSettings Settings => _settings;
        public EUIViewportSettings Resolved => _resolved;
        public RectTransform ViewportRoot => _viewportRoot;
        public string Diagnostic { get; private set; }
        public IEUIBackdropLease Lease => _group ? _group.Lease : null;
        public bool IsPresenting => _presenting;
        /// <summary>独立保证层所属的捕获前景；后端将其排在该边界之后，避免采入自身兜底。</summary>
        public Canvas CaptureBoundaryOwner { get; internal set; }
        public EUIViewportGeometry Geometry { get; private set; }
        public event Action Unavailable;
        #endregion
        #region 生命周期
        private void OnDisable() { ReleasePresentation(); Unavailable?.Invoke(); }
        private void OnDestroy() { ReleasePresentation(); foreach (var slot in _slots) slot.Dispose(); }
        private void OnRectTransformDimensionsChange() { if (_presenting) RefreshGeometry(); }
        #endregion
        #region 外部方法
        public void Configure(EUIViewportSettings settings, RectTransform root, Image opaque,
            EUIViewportFillGraphic fullscreen, EUIViewportFillGraphic deviceOutside, EUIViewportFillGraphic aspectOutside)
        {
            _settings = settings; _viewportRoot = root; _opaque = opaque;
            _fullscreen = fullscreen; _deviceOutside = deviceOutside; _aspectOutside = aspectOutside;
            ReleasePresentation();
        }

        public void Present(EUIViewportSettings settings, IEmberViewportGeometryProvider geometry, bool keepPrevious = false)
        {
            if (!_viewportRoot || !_opaque || !_fullscreen || !_deviceOutside || !_aspectOutside)
                throw new InvalidOperationException("Viewport slots are incomplete.");
            int generation = ++_generation;
            var previousGeometry = _geometry; _geometry = null;
            if (previousGeometry != null) previousGeometry.ViewportGeometryChanged -= RefreshGeometry;
            if (generation != _generation) return;
            _resolved = settings; _geometry = geometry; _presenting = true;
            Diagnostic = settings.Coverage == EUIViewportCoverage.RequireOpaque && settings.Fullscreen.Mode == EUIViewportFillMode.Transparent
                ? "Transparent decoration retains RequireOpaque guarantee." : null;
            _viewportRoot.gameObject.SetActive(true);
            if (generation != _generation || !_presenting) return;
            _opaque.raycastTarget = false;
            _opaque.enabled = settings.Coverage == EUIViewportCoverage.RequireOpaque;
            _opaque.color = new Color(settings.OpaqueColor.r, settings.OpaqueColor.g, settings.OpaqueColor.b, 1);
            if (_geometry != null)
            {
                _geometry.SetViewportAspect(settings.DesignAspect);
                if (generation != _generation || !_presenting) return;
                _geometry.ViewportGeometryChanged += RefreshGeometry;
            }
            for (int index = 0; index < 3; index++)
            {
                if (generation != _generation || !_presenting) return;
                int captured = index;
                var fill = GetFill(index);
                if (!keepPrevious || fill.Mode != EUIViewportFillMode.Image) _sprites[index] = null;
                if (!keepPrevious)
                {
                    RefreshGeometry();
                    if (generation != _generation || !_presenting) return;
                    _slots[index].Clear();
                }
                if (generation != _generation || !_presenting) return;
                if (fill.Mode == EUIViewportFillMode.Image && !string.IsNullOrEmpty(fill.ImagePath))
                    _slots[index].LoadAsync(fill.ImagePath, sprite =>
                    {
                        if (generation != _generation || !_presenting) return;
                        if (sprite) _sprites[captured] = sprite;
                        else Diagnostic = _slots[captured].LastError ?? "Image unavailable; opaque guarantee retained.";
                        RefreshGeometry();
                    });
                else { _sprites[index] = fill.Sprite; _slots[index].Clear(); }
            }
            if (generation != _generation || !_presenting) return;
            RefreshGeometry();
            if (generation != _generation || !_presenting) return;
            bool blur = settings.Fullscreen.Mode == EUIViewportFillMode.Backdrop || settings.DeviceOutside.Mode == EUIViewportFillMode.Backdrop || settings.AspectOutside.Mode == EUIViewportFillMode.Backdrop;
            _group = GetComponent<EUIBackdropGroup>();
            if (blur)
            {
                if (!_group) _group = gameObject.AddComponent<EUIBackdropGroup>();
                _group.PrepareViewportLease(settings.Fullscreen.Backdrop ? settings.Fullscreen.Backdrop :
                    settings.DeviceOutside.Backdrop ? settings.DeviceOutside.Backdrop : settings.AspectOutside.Backdrop);
                Diagnostic = _group.Lease?.Diagnostic ?? "Backdrop provider unavailable; Solid fallback.";
            }
            else if (_group) _group.RefreshSurfaces();
        }

        public void RefreshGeometry()
        {
            if (!_presenting || !_viewportRoot) return;
            int generation = _generation;
            var full = _viewportRoot.rect;
            if (_geometry != null)
            {
                var source = _geometry.Geometry;
                if (generation != _generation || !_presenting) return;
                Geometry = new EUIViewportGeometry(full, Remap(source.Safe, source.Full, full),
                    Remap(source.Applied, source.Full, full), _resolved.DesignAspect);
            }
            else Geometry = new EUIViewportGeometry(full, full, full, _resolved.DesignAspect);
            ConfigureGraphic(_fullscreen, 0, Geometry.Full, Geometry.Full, false);
            if (generation != _generation || !_presenting) return;
            ConfigureGraphic(_deviceOutside, 1, Geometry.Full, Geometry.Safe, true);
            if (generation != _generation || !_presenting) return;
            ConfigureGraphic(_aspectOutside, 2, Geometry.Safe, EUIViewportGeometry.Intersect(Geometry.Safe, Geometry.Design), true);
        }
        internal void CommitPresentation() { if (_group) _group.CompleteViewportPreparation(); }

        public void ReleasePresentation()
        {
            int generation = ++_generation; _presenting = false;
            var geometry = _geometry; _geometry = null;
            var oldSessions = (IDisposable[])_customSessions.Clone();
            for (int i = 0; i < 3; i++) { _customSessions[i] = null; _sprites[i] = null; }
            if (geometry != null) geometry.ViewportGeometryChanged -= RefreshGeometry;
            if (generation != _generation) { DisposeSessions(oldSessions); return; }
            if (_opaque) _opaque.enabled = false;
            if (_fullscreen) _fullscreen.enabled = false;
            if (_deviceOutside) _deviceOutside.enabled = false;
            if (_aspectOutside) _aspectOutside.enabled = false;
            if (_fullscreen) _fullscreen.ClearDisplay();
            if (_deviceOutside) _deviceOutside.ClearDisplay();
            if (_aspectOutside) _aspectOutside.ClearDisplay();
            for (int i = 0; i < 3 && generation == _generation; i++) _slots[i].Clear();
            DisposeSessions(oldSessions);
            // Local glass may still be consuming this group; release only after checking all consumers.
            if (generation == _generation && _group) _group.ReleaseIfNoVisibleConsumers();
        }
        #endregion
        #region 内部方法
        private void DisposeSessions(IDisposable[] sessions)
        {
            foreach (var session in sessions)
                try { session?.Dispose(); } catch (Exception error) { if (!_presenting) Diagnostic = error.Message; }
        }
        private EUIViewportFill GetFill(int index) => index == 0 ? _resolved.Fullscreen : index == 1 ? _resolved.DeviceOutside : _resolved.AspectOutside;
        private Rect Remap(Rect rect, Rect source, Rect target)
        {
            if (source.width <= 0 || source.height <= 0) return target;
            return Rect.MinMaxRect(target.xMin + (rect.xMin - source.xMin) / source.width * target.width,
                target.yMin + (rect.yMin - source.yMin) / source.height * target.height,
                target.xMin + (rect.xMax - source.xMin) / source.width * target.width,
                target.yMin + (rect.yMax - source.yMin) / source.height * target.height);
        }
        private void ConfigureGraphic(EUIViewportFillGraphic graphic, int index, Rect outer, Rect inner, bool outside)
        {
            if (!graphic) return;
            var fill = GetFill(index);
            if (fill.Mode != EUIViewportFillMode.Custom && _customSessions[index] != null)
            {
                var session = _customSessions[index]; _customSessions[index] = null;
                int generation = _generation;
                try { session.Dispose(); } catch (Exception error) { Diagnostic = error.Message; }
                if (generation != _generation || !_presenting) return;
            }
            graphic.enabled = fill.Mode != EUIViewportFillMode.Inherit && fill.Mode != EUIViewportFillMode.Transparent;
            if (fill.Mode == EUIViewportFillMode.Custom)
            {
                var previous = _customSessions[index]; _customSessions[index] = null;
                int generation = _generation;
                try { previous?.Dispose(); } catch (Exception error) { Diagnostic = error.Message; }
                if (generation != _generation || !_presenting) return;
                var factory = CustomFactory?.Invoke(fill.CustomId);
                try
                {
                    if (factory != null)
                    {
                        var session = factory.Create(new EUIViewportPresenterContext(graphic.rectTransform, Geometry, fill, index, Lease));
                        if (generation != _generation || !_presenting) { session?.Dispose(); return; }
                        if (session != null) { _customSessions[index] = session; graphic.enabled = false; return; }
                    }
                    Diagnostic = "Custom presenter unavailable; Solid fallback.";
                }
                catch (Exception error) { Diagnostic = "Custom presenter failed: " + error.Message; }
                if (generation != _generation || !_presenting) return;
                fill.Mode = EUIViewportFillMode.Solid;
            }
            graphic.Configure(fill, _sprites[index], Geometry.Full, outer, inner, outside);
        }
        #endregion
    }
}
