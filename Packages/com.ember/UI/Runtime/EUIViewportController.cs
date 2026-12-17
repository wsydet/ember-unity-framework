using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ember.UI
{
    /// <summary>由 EUIManager 持有的展示实例。旧上下文释放只撤销自己的代次。</summary>
    public sealed class EUIViewportController : IDisposable
    {
        #region 内部参数
        private sealed class Entry
        {
            internal EUIPage Page;
            internal EUIPage MainOwner;
            internal EUIViewportSurface Surface;
            internal EUIViewportSettings Request;
            internal IEmberViewportGeometryProvider Geometry;
            internal bool Committed;
            internal long Sequence;
        }
        private sealed class ContextHandle : IDisposable
        {
            private EUIViewportController _owner;
            private readonly long _version;
            internal ContextHandle(EUIViewportController owner, long version) { _owner = owner; _version = version; }
            public void Dispose() { var owner = _owner; _owner = null; owner?.ReleaseContext(_version); }
        }
        private readonly Dictionary<EUIPage, Entry> _pages = new();
        private readonly Dictionary<string, IEUIViewportPresenterFactory> _factories = new(StringComparer.Ordinal);
        private readonly EUIViewportSurface _basis;
        private readonly Canvas _basisCanvas;
        private readonly RenderMode _basisRenderMode;
        private readonly Camera _basisCamera;
        private readonly int _basisOrder, _basisLayer, _basisDisplay;
        private readonly List<Entry> _snapshot = new();
        private EUIViewportSettings _project, _context;
        private long _generation, _contextVersion, _sequence;
        private bool _disposed, _updating, _dirty;
        public long Generation => _generation;
        public int PageCount => _pages.Count;
        public EUIViewportSettings Current => EUIViewportSettings.Resolve(_project, _context, default, default);
        #endregion
        #region 外部方法
        public EUIViewportController(EUIViewportSurface basis)
        {
            _basis = basis;
            if (!_basis) return;
            _basis.CustomFactory = FindFactory;
            _basisCanvas = _basis.GetComponent<Canvas>();
            if (!_basisCanvas) return;
            _basisRenderMode = _basisCanvas.renderMode; _basisCamera = _basisCanvas.worldCamera;
            _basisOrder = _basisCanvas.sortingOrder; _basisLayer = _basisCanvas.sortingLayerID;
            _basisDisplay = _basisCanvas.targetDisplay;
        }
        public void RegisterCustom(string id, IEUIViewportPresenterFactory factory)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EUIViewportController));
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A stable custom ID is required.", nameof(id));
            if (factory == null) _factories.Remove(id); else _factories[id] = factory;
            Refresh();
        }
        public void SetProjectDefault(EUIViewportProfile profile) => SetProjectDefault(profile ? profile.Settings : default);
        public void SetProjectDefault(EUIViewportSettings settings)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EUIViewportController));
            _project = settings; ++_generation; Refresh();
        }
        public IDisposable SetContext(EUIViewportProfile profile) => SetContext(profile ? profile.Settings : default);
        public IDisposable SetContext(EUIViewportSettings settings)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EUIViewportController));
            _context = settings; long version = ++_contextVersion; long generation = ++_generation;
            if (_basis) _basis.ReleasePresentation();
            if (_disposed || generation != _generation) return new ContextHandle(this, version);
            foreach (var entry in Snapshot())
            {
                if (entry.Surface) entry.Surface.ReleasePresentation();
                if (_disposed || generation != _generation) return new ContextHandle(this, version);
            }
            Refresh(); return new ContextHandle(this, version);
        }
        internal void Prepare(EUIPage page, EUIPage mainOwner = null)
        {
            long generation = _generation;
            if (_disposed || page.IsDisposed || !page.GameObject) return;
            var surface = page.GetComponent<EUIViewportSurface>();
            if (!surface || surface.Settings.Schema == 0) return;
            surface.CustomFactory = FindFactory;
            if (!_pages.TryGetValue(page, out var entry))
            {
                entry = new Entry { Page = page, Surface = surface, Sequence = ++_sequence };
                _pages.Add(page, entry);
                page.ViewportPresentationChanged = OnPagePresentation;
                surface.Unavailable += () => OnPagePresentation(page, false);
            }
            entry.Request = page.ViewportOverride;
            if (page.EUIPageDef?.PageType == PageType.MainPage) entry.MainOwner = page;
            else if (mainOwner != null && (page.EUIPageDef?.PageType == PageType.Popup || page.EUIPageDef?.PageType == PageType.FullScreenPopup)) entry.MainOwner = mainOwner;
            entry.Geometry = surface.Settings.PreserveContentGeometry ? null : page.GameObject.GetComponentInChildren<IEmberViewportGeometryProvider>(true);
            var settings = Resolve(entry);
            entry.Geometry?.SetViewportAspect(settings.DesignAspect);
            if (_disposed || generation != _generation || page.IsDisposed || page.CloseRequested || !page.GameObject) return;
            entry.Geometry?.RefreshViewportGeometry();
            if (_disposed || generation != _generation || page.IsDisposed || page.CloseRequested || !page.GameObject) return;
            if (IsTakeOver(entry)) surface.Present(settings, entry.Geometry);
            else surface.ReleasePresentation();
        }
        internal void Commit(EUIPage page)
        {
            if (_pages.TryGetValue(page, out var entry))
            {
                entry.Committed = true; entry.Sequence = ++_sequence; Refresh();
                if (entry.Surface) entry.Surface.CommitPresentation();
            }
        }
        internal void Tick()
        {
            if (_disposed) return;
            bool changed = false;
            foreach (var entry in Snapshot())
            {
                if (!entry.Page.GameObject || entry.Page.IsDisposed)
                {
                    entry.Page.ViewportPresentationChanged = null;
                    _pages.Remove(entry.Page); changed = true;
                }
            }
            if (changed) Refresh();
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true; ++_generation;
            foreach (var entry in Snapshot())
            {
                entry.Page.ViewportPresentationChanged = null;
                entry.Page.SetViewportCovered(false);
                if (entry.Surface) entry.Surface.ReleasePresentation();
            }
            _pages.Clear();
            _factories.Clear();
            if (_basis) _basis.ReleasePresentation();
        }
        #endregion
        #region 内部方法
        private void OnPagePresentation(EUIPage page, bool visible)
        {
            if (_disposed || !_pages.TryGetValue(page, out var entry)) return;
            if (!visible)
            {
                entry.Committed = false;
                if (entry.Surface) entry.Surface.ReleasePresentation();
                if (page.IsDisposed) { _pages.Remove(page); page.ViewportPresentationChanged = null; }
                Refresh(); return;
            }
            Prepare(page); Commit(page);
        }
        private void ReleaseContext(long version)
        {
            if (_disposed || version != _contextVersion) return;
            _context = default; ++_contextVersion; ++_generation; Refresh();
        }
        private IEUIViewportPresenterFactory FindFactory(string id) => id != null && _factories.TryGetValue(id, out var factory) ? factory : null;
        private EUIViewportSettings Resolve(Entry entry) => EUIViewportSettings.Resolve(_project, _context, entry.Surface.Settings, entry.Request);
        private bool IsTakeOver(Entry entry) => entry.Request.Ownership == EUIViewportOwnership.TakeOver ||
            (entry.Request.Ownership == EUIViewportOwnership.Inherit && entry.Surface.Settings.Ownership == EUIViewportOwnership.TakeOver);
        private Entry[] Snapshot()
        {
            _snapshot.Clear(); foreach (var entry in _pages.Values) _snapshot.Add(entry);
            return _snapshot.ToArray();
        }
        private bool Visible(Entry entry) => entry.Committed && !entry.Page.IsDisposed && entry.Page.GameObject &&
            entry.Page.GameObject.activeInHierarchy && entry.Page.State != PageState.ViewHidden && entry.Page.State != PageState.Closed;
        private bool IsAbove(Entry entry, Entry lower) => entry.Page.Canvas.sortingOrder > lower.Page.Canvas.sortingOrder ||
            (entry.Page.Canvas.sortingOrder == lower.Page.Canvas.sortingOrder && entry.Sequence > lower.Sequence);
        private void AlignBasis(Entry owner)
        {
            if (!_basisCanvas) return;
            var source = owner?.Page.Canvas;
            // The page may still have its prefab's Overlay mode before engine registration.
            // Keep the independent host in its established render pipeline throughout preparation.
            bool changed = _basisCanvas.renderMode != _basisRenderMode ||
                _basisCanvas.worldCamera != _basisCamera ||
                _basisCanvas.sortingLayerID != (source ? source.sortingLayerID : _basisLayer) ||
                _basisCanvas.sortingOrder != (source ? source.sortingOrder - 1 : _basisOrder) ||
                _basis.CaptureBoundaryOwner != source ||
                _basisCanvas.targetDisplay != (source ? source.targetDisplay : _basisDisplay);
            _basisCanvas.renderMode = _basisRenderMode;
            _basisCanvas.worldCamera = _basisCamera;
            _basisCanvas.sortingLayerID = source ? source.sortingLayerID : _basisLayer;
            _basisCanvas.targetDisplay = source ? source.targetDisplay : _basisDisplay;
            // Strictly behind content; explicit boundary ownership excludes it from its own capture.
            _basisCanvas.sortingOrder = source ? source.sortingOrder - 1 : _basisOrder;
            _basis.CaptureBoundaryOwner = source;
            if (source && _basis.transform.parent == source.transform.parent)
            {
                int target = source.transform.GetSiblingIndex();
                if (_basis.transform.GetSiblingIndex() < target) target--;
                changed |= _basis.transform.GetSiblingIndex() != target;
                _basis.transform.SetSiblingIndex(target);
            }
            if (changed) EUIBackdrop.MarkOrderDirty();
        }
        private void Refresh()
        {
            if (_disposed) return;
            _dirty = true;
            if (_updating) return;
            _updating = true;
            try
            {
                int passes = 0;
                while (_dirty && !_disposed && ++passes <= 16)
                {
                    _dirty = false;
                    long generation = _generation;
                    Entry main = null, owner = null;
                    var snapshot = Snapshot();
                    foreach (var entry in snapshot)
                    {
                        if (!Visible(entry)) continue;
                        if (entry.Page.EUIPageDef?.PageType == PageType.MainPage && (main == null || IsAbove(entry, main))) main = entry;
                    }
                    foreach (var entry in snapshot)
                    {
                        if (!Visible(entry)) continue;
                        if (main != null && entry.MainOwner != null && entry.MainOwner != main.Page &&
                            _pages.TryGetValue(entry.MainOwner, out var previousMain) && IsAbove(main, previousMain)) continue;
                        if (IsTakeOver(entry) && (owner == null || entry.Page.Canvas.sortingOrder > owner.Page.Canvas.sortingOrder ||
                            (entry.Page.Canvas.sortingOrder == owner.Page.Canvas.sortingOrder && entry.Sequence > owner.Sequence))) owner = entry;
                    }
                    var current = Current;
                    // Keep coverage outside the page's alpha/transform hierarchy.
                    // Takeover decorations remain on their page, without a second resource lease.
                    var basis = current;
                    if (owner != null)
                    {
                        var owned = Resolve(owner);
                        basis = EUIViewportSettings.Scene();
                        basis.Coverage = owned.Coverage;
                        basis.OverrideOpaqueColor = true; basis.OpaqueColor = owned.OpaqueColor;
                        basis.OverrideAspect = true; basis.DesignAspect = owned.DesignAspect;
                    }
                    AlignBasis(owner);
                    if (_disposed || generation != _generation) { _dirty = true; continue; }
                    if (_basis && (_project.Schema > 0 || _context.Schema > 0 || owner != null))
                        _basis.Present(basis, owner?.Geometry ?? main?.Geometry, keepPrevious: true);
                    else if (_basis) _basis.ReleasePresentation();
                    if (_disposed || generation != _generation) { _dirty = true; continue; }
                    foreach (var entry in snapshot)
                    {
                        if (!_pages.ContainsKey(entry.Page) || !entry.Surface) continue;
                        if (Visible(entry))
                        {
                            var settings = Resolve(entry);
                            entry.Geometry?.SetViewportAspect(settings.DesignAspect);
                            if (_disposed || generation != _generation) { _dirty = true; break; }
                            if (IsTakeOver(entry)) entry.Surface.Present(settings, entry.Geometry, keepPrevious: true);
                        }
                        // Only committed scene Main or explicit takeover owns lower Main render culling.
                        // FullScreenPopup maintains an independent cover in EUIPage.
                        bool covered = Visible(entry) && ((owner != null && entry != owner &&
                            entry.Page.Canvas.sortingOrder < owner.Page.Canvas.sortingOrder && entry.Page.EUIPageDef?.PageType != PageType.Background) ||
                            (current.Coverage == EUIViewportCoverage.AllowScene && main != null && entry != main &&
                            entry.MainOwner != null && entry.MainOwner != main.Page &&
                            _pages.TryGetValue(entry.MainOwner, out var lowerMain) && IsAbove(main, lowerMain)));
                        entry.Page.SetViewportCovered(covered);
#if UNITY_EDITOR
                        entry.Page.ViewportOwner = owner == entry;
#endif
                        if (_disposed || generation != _generation) { _dirty = true; break; }
                    }
                }
            }
            finally { _updating = false; }
        }
        #endregion
    }
}
