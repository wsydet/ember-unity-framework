using Ember.UIExtension;
using Ember.UIExtension.Editor;
using System;
using System.Reflection;
using Ember.Core;
using Ember.Resource;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EUIViewportEditTests
    {
        [Test]
        public void FieldsResolveIndependentlyAndTransparentIsFinal()
        {
            var project = EUIViewportSettings.Opaque(Color.blue);
            project.DeviceOutside = new EUIViewportFill { Mode = EUIViewportFillMode.Solid, Color = Color.red };
            var mode = EUIViewportSettings.Scene();
            mode.OverrideAspect = true; mode.DesignAspect = 16f / 9;
            var page = new EUIViewportSettings { Schema = 1, DeviceOutside = new EUIViewportFill { Mode = EUIViewportFillMode.Image, ImagePath = "image" } };
            var request = new EUIViewportSettings { Schema = 1, DeviceOutside = new EUIViewportFill { Mode = EUIViewportFillMode.Transparent } };
            var result = EUIViewportSettings.Resolve(project, mode, page, request);
            Assert.That(result.Coverage, Is.EqualTo(EUIViewportCoverage.AllowScene));
            Assert.That(result.DeviceOutside.Mode, Is.EqualTo(EUIViewportFillMode.Transparent));
            Assert.That(result.DesignAspect, Is.EqualTo(16f / 9));
            Assert.That(result.OpaqueColor, Is.EqualTo(Color.blue));
        }

        [Test]
        public void LegacySchemaIgnoresNewValuesAndOpaqueGuaranteeKeepsAlphaOne()
        {
            var legacy = new EUIViewportSettings { Coverage = EUIViewportCoverage.RequireOpaque, Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Image } };
            Assert.That(EUIViewportSettings.Resolve(default, legacy, default, default).Coverage, Is.EqualTo(EUIViewportCoverage.AllowScene));
            var opaque = EUIViewportSettings.Opaque(new Color(1, 0, 0, 0));
            opaque.Fullscreen.Mode = EUIViewportFillMode.Transparent;
            var result = EUIViewportSettings.Resolve(opaque, default, default, default);
            Assert.That(result.Coverage, Is.EqualTo(EUIViewportCoverage.RequireOpaque));
            Assert.That(result.OpaqueColor.a, Is.EqualTo(1));
            Assert.That(result.Fullscreen.Mode, Is.EqualTo(EUIViewportFillMode.Transparent));
        }

        [Test]
        public void ResolvedSnapshotCanBecomeNextContextWithoutLosingAspectOrOpaqueColor()
        {
            var input = EUIViewportSettings.Opaque(Color.cyan);
            input.OverrideAspect = true; input.DesignAspect = 4f / 3;
            var first = EUIViewportSettings.Resolve(default, input, default, default);
            var next = EUIViewportSettings.Resolve(default, first, default, default);
            Assert.That(next.DesignAspect, Is.EqualTo(input.DesignAspect));
            Assert.That(next.OpaqueColor, Is.EqualTo(Color.cyan));
        }

        [Test]
        public void FloatingEntryBoundsIntersectOptInContentInsteadOfPhysicalScreenOnly()
        {
            var root = new GameObject("Root", typeof(RectTransform), typeof(Canvas));
            try
            {
                var safeObject = new GameObject("Safe", typeof(RectTransform)); safeObject.transform.SetParent(root.transform, false);
                var safe = safeObject.AddComponent<EUISafeArea>(); safe.ConfigureViewport(1);
                safe.SetViewportSafeAreaOverride(new Rect(Screen.width * .1f, Screen.height * .1f, Screen.width * .7f, Screen.height * .8f));
                var entryObject = new GameObject("Entry", typeof(RectTransform)); entryObject.transform.SetParent(safe.transform, false);
                var rect = entryObject.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(20, 20);
                var entry = entryObject.AddComponent<EUIFloatingEntry>();
                var bounds = (Rect)typeof(EUIFloatingEntry).GetMethod("Bounds", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(entry, null);
                Assert.That(safe.TryGetViewportContentRect((RectTransform)safe.transform, out var content), Is.True);
                Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(content.xMin));
                Assert.That(bounds.xMax, Is.LessThanOrEqualTo(content.xMax));
                Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(content.yMin));
                Assert.That(bounds.yMax, Is.LessThanOrEqualTo(content.yMax));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(3440, 1440, 16f / 9)]
        [TestCase(1080, 2400, 9f / 16)]
        [TestCase(720, 1280, 9f / 16)]
        public void DeviceAndAspectBandsAreDisjointAndExactlyCoverOutsideContent(float width, float height, float aspect)
        {
            var full = new Rect(-width / 2, -height / 2, width, height);
            var safe = new Rect(full.x + 60, full.y + 30, width - 90, height - 50);
            var geometry = new EUIViewportGeometry(full, safe, safe, aspect);
            var bands = new Rect[8];
            float area = 0;
            for (int i = 0; i < 4; i++)
            {
                bands[i] = EUIViewportGeometry.OutsideBand(full, safe, i);
                bands[i + 4] = EUIViewportGeometry.OutsideBand(safe, geometry.Content, i);
            }
            for (int i = 0; i < 8; i++)
            {
                area += bands[i].width * bands[i].height;
                for (int j = 0; j < i; j++)
                {
                    var overlap = EUIViewportGeometry.Intersect(bands[i], bands[j]);
                    Assert.That(overlap.width * overlap.height, Is.EqualTo(0).Within(.01f));
                }
            }
            Assert.That(area + geometry.Content.width * geometry.Content.height, Is.EqualTo(width * height).Within(2));
        }

        [Test]
        public void OldContextReleaseCannotRestoreAnExpiredMode()
        {
            using var controller = new EUIViewportController(null);
            controller.SetProjectDefault(EUIViewportSettings.Opaque(Color.black));
            var old = controller.SetContext(EUIViewportSettings.Opaque(Color.red));
            var latest = controller.SetContext(EUIViewportSettings.Scene());
            old.Dispose(); Assert.That(controller.Current.Coverage, Is.EqualTo(EUIViewportCoverage.AllowScene));
            latest.Dispose(); Assert.That(controller.Current.OpaqueColor, Is.EqualTo(Color.black));
            Assert.That(controller.Current.Coverage, Is.EqualTo(EUIViewportCoverage.RequireOpaque));
        }

        [Test]
        public void SnapshotNullableViewportPatchPreservesExistingSlotsAndMode()
        {
            var root = new GameObject("Snapshot", typeof(RectTransform), typeof(EUIBinding));
            try
            {
                var binding = root.GetComponent<EUIBinding>();
                var snapshot = EUIBindingEditorUtility.GetBindingSnapshot(binding);
                snapshot.Viewport = EUIViewportSettings.Opaque(Color.green);
                EUIBindingEditorUtility.ApplyBindingSnapshot(binding, snapshot);
                var surface = root.GetComponent<EUIViewportSurface>();
                var viewport = surface.ViewportRoot;
                snapshot = EUIBindingEditorUtility.GetBindingSnapshot(binding); snapshot.Viewport = null;
                EUIBindingEditorUtility.ApplyBindingSnapshot(binding, snapshot);
                Assert.That(surface.Settings.Coverage, Is.EqualTo(EUIViewportCoverage.RequireOpaque));
                Assert.That(surface.ViewportRoot, Is.SameAs(viewport));
            }
            finally { Object.DestroyImmediate(root); }
        }
    }

    public sealed class EUIViewportLifecycleTests
    {
        [TestCase(RenderMode.ScreenSpaceOverlay)]
        [TestCase(RenderMode.ScreenSpaceCamera)]
        public void TakeoverGuaranteeSurvivesRootFadeAndTransformOutsideItsCaptureBoundary(RenderMode mode)
        {
            var host = new GameObject("Host", typeof(RectTransform), typeof(EUIBinding), typeof(Canvas));
            var root = new GameObject("NoAnimator", typeof(RectTransform), typeof(EUIBinding));
            var camera = new GameObject("UICamera", typeof(Camera));
            try
            {
                host.GetComponent<Canvas>().worldCamera = camera.GetComponent<Camera>();
                host.GetComponent<Canvas>().renderMode = mode;
                var basis = EUIViewportEditorUtility.Apply(host, new EUIViewportSettings { Schema = 1 });
                var settings = EUIViewportSettings.Opaque(Color.magenta); settings.Ownership = EUIViewportOwnership.TakeOver;
                settings.Fullscreen.Mode = EUIViewportFillMode.Transparent;
                EUIViewportEditorUtility.Apply(root, settings);
                var page = new EUIPage(root) { EUIPageDef = new EUIPageDef("takeover", UILayer.Normal, PageType.MainPage) };
                page.Init(null); root.transform.SetParent(null, false);
                // Prefab preparation precedes engine camera registration.
                page.Canvas.worldCamera = null; page.Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                using var controller = new EUIViewportController(basis);
                controller.SetContext(EUIViewportSettings.Scene()); controller.Prepare(page); page.PlayShow();
                Assert.That(host.GetComponent<Canvas>().renderMode, Is.EqualTo(mode), "do not follow a transient prefab Overlay mode");
                page.Canvas.worldCamera = camera.GetComponent<Camera>(); page.Canvas.renderMode = mode;
                Canvas.ForceUpdateCanvases();
                var basisScale = host.transform.localScale;
                page.CanvasGroup.alpha = 0; root.transform.localScale = Vector3.one * .1f; root.transform.localPosition = new Vector3(500, 300);
                Canvas.ForceUpdateCanvases();
                var image = host.transform.Find("Viewport/OpaqueGuarantee").GetComponent<UnityEngine.UI.Image>();
                Assert.That(image.enabled, Is.True); Assert.That(image.color, Is.EqualTo(Color.magenta));
                Assert.That(image.canvasRenderer.GetInheritedAlpha(), Is.EqualTo(1));
                Assert.That(host.transform.localScale, Is.EqualTo(basisScale));
                Assert.That(host.GetComponent<Canvas>().sortingOrder, Is.LessThan(page.Canvas.sortingOrder));
                Assert.That(basis.CaptureBoundaryOwner, Is.SameAs(page.Canvas));
                Assert.That(host.GetComponent<Canvas>().renderMode, Is.EqualTo(mode));
                page.HideViewOnly(); Assert.That(image.enabled, Is.False);
                page.RestoreViewOnly(); Assert.That(image.enabled, Is.True);
                page.PlayHide(); Assert.That(image.enabled, Is.False);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(host); Object.DestroyImmediate(camera); }
        }

        [Test]
        public void NewSceneMainDoesNotKeepPreviousTakeoverGuaranteeAndContextRestoresOnClose()
        {
            var host = new GameObject("Host", typeof(RectTransform), typeof(EUIBinding));
            var oldRoot = new GameObject("Old", typeof(RectTransform), typeof(EUIBinding));
            var newRoot = new GameObject("New", typeof(RectTransform), typeof(EUIBinding));
            try
            {
                var basis = EUIViewportEditorUtility.Apply(host, new EUIViewportSettings { Schema = 1 });
                using var controller = new EUIViewportController(basis);
                controller.SetContext(EUIViewportSettings.Opaque(Color.blue));
                var settings = EUIViewportSettings.Scene(); settings.Ownership = EUIViewportOwnership.TakeOver;
                EUIViewportEditorUtility.Apply(oldRoot, settings);
                var old = new EUIPage(oldRoot) { EUIPageDef = new EUIPageDef("old", UILayer.Normal, PageType.MainPage) };
                old.Init(null); controller.Prepare(old); old.PlayShow();
                var image = host.transform.Find("Viewport/OpaqueGuarantee").GetComponent<UnityEngine.UI.Image>();
                Assert.That(image.enabled, Is.False, "scene takeover removes the opaque context");
                old.PlayHide(); Assert.That(image.enabled, Is.True, "close restores current context");
                settings = EUIViewportSettings.Opaque(Color.magenta); settings.Ownership = EUIViewportOwnership.TakeOver;
                EUIViewportEditorUtility.Apply(oldRoot, settings); old.Init(null); controller.Prepare(old); old.PlayShow();
                controller.SetContext(EUIViewportSettings.Scene());
                EUIViewportEditorUtility.Apply(newRoot, new EUIViewportSettings { Schema = 1 });
                var next = new EUIPage(newRoot) { EUIPageDef = new EUIPageDef("new", UILayer.Normal, PageType.MainPage) };
                next.Init(null); controller.Prepare(next); next.PlayShow();
                Assert.That(image.enabled, Is.False, "covered old Main cannot keep its independent guarantee");
                Assert.That(old.CanvasGroup.alpha, Is.EqualTo(0));
                next.PlayHide(); Assert.That(image.enabled, Is.True);
            }
            finally { Object.DestroyImmediate(newRoot); Object.DestroyImmediate(oldRoot); Object.DestroyImmediate(host); }
        }

        [Test]
        public void RoundedHitShapeIsOptInAndMatchesCircleContour()
        {
            var root = new GameObject("Circle", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(EUIRoundedImageModifier));
            try
            {
                var rect = (RectTransform)root.transform; rect.sizeDelta = new Vector2(76, 76);
                var shape = root.GetComponent<EUIRoundedImageModifier>(); shape.Radius = 38;
                Assert.That(shape.IsRaycastLocationValid(new Vector2(37, 37), null), Is.True, "legacy rectangle remains default");
                shape.MatchRaycastShape = true;
                Assert.That(shape.IsRaycastLocationValid(Vector2.zero, null), Is.True);
                Assert.That(shape.IsRaycastLocationValid(new Vector2(37, 0), null), Is.True);
                Assert.That(shape.IsRaycastLocationValid(new Vector2(37, 37), null), Is.False);
                Assert.That(shape.IsRaycastLocationValid(new Vector2(50, 0), null), Is.False);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ContextGuaranteeAndBandsRemainOnUiCameraLayerWithoutBackdropProvider()
        {
            var root = new GameObject("DefaultLayerRoot", typeof(RectTransform));
            var cameraObject = new GameObject("UICamera", typeof(Camera));
            var manager = new EUIManager();
            try
            {
                var camera = cameraObject.GetComponent<Camera>(); camera.cullingMask = 1 << LayerMask.NameToLayer("UI");
                var engine = new EUIViewEngine();
                typeof(EUIViewEngine).GetField("_uiRoot", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(engine, root.transform);
                typeof(EUIViewEngine).GetField("_uiCamera", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(engine, camera);
                typeof(EUIManager).GetField("_viewEngine", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(manager, engine);
                typeof(EUIManager).GetField("_initialized", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(manager, true);
                var settings = EUIViewportSettings.Opaque(Color.magenta);
                settings.OverrideAspect = true; settings.DesignAspect = 1;
                settings.AspectOutside = new EUIViewportFill { Mode = EUIViewportFillMode.Backdrop, Color = Color.blue };
                manager.SetViewportProjectDefault(settings);
                var surface = root.GetComponentInChildren<EUIViewportSurface>(true);
                Assert.That(surface.IsPresenting, Is.True);
                foreach (var transform in surface.GetComponentsInChildren<Transform>(true))
                    Assert.That(camera.cullingMask & (1 << transform.gameObject.layer), Is.Not.Zero, transform.name);
                var guarantee = surface.transform.Find("Viewport/OpaqueGuarantee").GetComponent<UnityEngine.UI.Image>();
                Assert.That(guarantee.enabled, Is.True); Assert.That(guarantee.color.a, Is.EqualTo(1));
            }
            finally { manager.Viewport?.Dispose(); Object.DestroyImmediate(root); Object.DestroyImmediate(cameraObject); }
        }

        private sealed class ReadingGeometry : IEmberViewportGeometryProvider
        {
            public Action Reading;
            public EUIViewportGeometry Value;
            public EUIViewportGeometry Geometry { get { var callback = Reading; Reading = null; callback?.Invoke(); return Value; } }
            public event Action ViewportGeometryChanged { add { } remove { } }
            public void SetViewportAspect(float aspect) { }
            public void RefreshViewportGeometry() { }
        }

        [Test]
        public void ReentrantGeometryReadCannotOverwriteReplacementPresentationGeometry()
        {
            var root = new GameObject("GeometryReentry", typeof(RectTransform), typeof(EUIBinding));
            try
            {
                var surface = EUIViewportEditorUtility.Apply(root, EUIViewportSettings.Opaque(Color.red));
                var full = new Rect(0, 0, 100, 100);
                var inset = new Rect(10, 10, 80, 80);
                var old = new ReadingGeometry { Value = new EUIViewportGeometry(full, inset, inset, 0) };
                var next = new ReadingGeometry { Value = new EUIViewportGeometry(full, full, full, 0) };
                surface.Present(EUIViewportSettings.Opaque(Color.red), old);
                old.Reading = () => surface.Present(EUIViewportSettings.Opaque(Color.green), next);
                surface.RefreshGeometry();
                Assert.That(surface.Resolved.OpaqueColor, Is.EqualTo(Color.green));
                Assert.That(surface.Geometry.Safe, Is.EqualTo(surface.Geometry.Full));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ChangingProjectDefaultKeepsCurrentContextHandleOwnership()
        {
            using var controller = new EUIViewportController(null);
            controller.SetProjectDefault(EUIViewportSettings.Opaque(Color.blue));
            var context = controller.SetContext(EUIViewportSettings.Scene());
            controller.SetProjectDefault(EUIViewportSettings.Opaque(Color.green));
            Assert.That(controller.Current.Coverage, Is.EqualTo(EUIViewportCoverage.AllowScene));
            context.Dispose();
            Assert.That(controller.Current.Coverage, Is.EqualTo(EUIViewportCoverage.RequireOpaque));
            Assert.That(controller.Current.OpaqueColor, Is.EqualTo(Color.green));
        }

        [Test]
        public void ContextReplacementDuringOldPresenterReleaseIsNotPresentedAgainByOldOperation()
        {
            var root = new GameObject("ContextReentry", typeof(RectTransform), typeof(EUIBinding));
            using var controller = new EUIViewportController(EUIViewportEditorUtility.Apply(root, EUIViewportSettings.Opaque(Color.white)));
            try
            {
                var oldFactory = new Factory(); var nextFactory = new Factory();
                controller.RegisterCustom("old", oldFactory); controller.RegisterCustom("next", nextFactory);
                controller.SetProjectDefault(EUIViewportSettings.Opaque(Color.white));
                var old = EUIViewportSettings.Opaque(Color.red); old.Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Custom, CustomId = "old" };
                var next = EUIViewportSettings.Opaque(Color.green); next.Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Custom, CustomId = "next" };
                controller.SetContext(old);
                IDisposable latest = null; bool replaced = false;
                oldFactory.Session.DuringDispose = () => { if (replaced) return; replaced = true; latest = controller.SetContext(next); };
                var stale = controller.SetContext(EUIViewportSettings.Scene());
                Assert.That(replaced, Is.True);
                Assert.That(controller.Current.OpaqueColor, Is.EqualTo(Color.green));
                Assert.That(nextFactory.Creates, Is.EqualTo(1), "the old operation must stop after its release callback replaces the context");
                stale.Dispose(); Assert.That(controller.Current.OpaqueColor, Is.EqualTo(Color.green));
                latest.Dispose(); Assert.That(controller.Current.OpaqueColor, Is.EqualTo(Color.white));
            }
            finally { controller.Dispose(); Object.DestroyImmediate(root); }
        }

        private sealed class Session : IDisposable
        {
            public int Disposals;
            public Action DuringDispose;
            public void Dispose() { Disposals++; DuringDispose?.Invoke(); }
        }
        private sealed class Factory : IEUIViewportPresenterFactory
        {
            public Action DuringCreate;
            public int Creates;
            public readonly Session Session = new();
            public IDisposable Create(in EUIViewportPresenterContext context) { Creates++; DuringCreate?.Invoke(); return Session; }
        }

        [Test]
        public void CustomCreateReentrantReleaseDisposesLateSessionWithoutRevivingSurface()
        {
            var root = new GameObject("Reentrant", typeof(RectTransform), typeof(EUIBinding));
            try
            {
                var settings = EUIViewportSettings.Opaque(Color.black);
                settings.Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Custom, CustomId = "fixture" };
                var surface = EUIViewportEditorUtility.Apply(root, settings);
                var factory = new Factory { DuringCreate = surface.ReleasePresentation };
                surface.CustomFactory = id => factory;
                surface.Present(settings, null);
                Assert.That(surface.IsPresenting, Is.False);
                Assert.That(factory.Session.Disposals, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void PendingFailureLateImageAndBorrowedAssetReleaseKeepOpaqueGuarantee()
        {
            var instance = typeof(EmberSingleton<EmberResourceManager>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            var old = instance.GetValue(null);
            var resource = new EmberResourceManager();
            var provider = new EUIViewportTestResourceProvider();
            typeof(EmberResourceManager).GetField("_provider", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(resource, provider);
            typeof(EmberResourceManager).GetField("_initialized", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(resource, true);
            instance.SetValue(null, resource);
            var root = new GameObject("Async", typeof(RectTransform), typeof(EUIBinding));
            var texture = new Texture2D(2, 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f);
            try
            {
                var settings = EUIViewportSettings.Opaque(Color.blue);
                settings.Fullscreen = new EUIViewportFill { Mode = EUIViewportFillMode.Image, ImagePath = "__viewport_preview/A", Color = Color.white };
                var surface = EUIViewportEditorUtility.Apply(root, settings);
                surface.Present(settings, null);
                var guarantee = root.transform.Find("Viewport/OpaqueGuarantee").GetComponent<UnityEngine.UI.Image>();
                var graphic = root.transform.Find("Viewport/FullscreenFill").GetComponent<EUIViewportFillGraphic>();
                Assert.That(guarantee.enabled && guarantee.color.a == 1, Is.True);
                settings.Fullscreen.ImagePath = "__viewport_preview/B"; surface.Present(settings, null);
                Assert.That(provider.Complete("__viewport_preview/A", sprite), Is.False);
                Assert.That(graphic.mainTexture, Is.Not.SameAs(texture));
                Assert.That(provider.Complete("__viewport_preview/B", sprite), Is.True);
                Assert.That(graphic.mainTexture, Is.SameAs(texture));
                settings.Fullscreen.ImagePath = "__viewport_preview/fail"; surface.Present(settings, null, keepPrevious: true);
                provider.Complete("__viewport_preview/fail", null, false);
                Assert.That(graphic.mainTexture, Is.SameAs(texture));
                Assert.That(guarantee.enabled && guarantee.color.a == 1, Is.True);
                surface.ReleasePresentation();
                Assert.That(graphic.mainTexture, Is.Not.SameAs(texture));
                Assert.That(provider.Releases, Is.EqualTo(3));
                settings.Fullscreen.ImagePath = "__viewport_preview/release-A";
                surface.Present(settings, null); provider.Complete("__viewport_preview/release-A", sprite);
                var replacement = settings;
                replacement.Fullscreen.ImagePath = "__viewport_preview/reentrant-C";
                replacement.DeviceOutside = new EUIViewportFill { Mode = EUIViewportFillMode.Image, ImagePath = "__viewport_preview/reentrant-D", Color = Color.white };
                bool replaced = false;
                provider.Released = () =>
                {
                    if (replaced) return;
                    replaced = true; surface.Present(replacement, null);
                };
                surface.ReleasePresentation();
                Assert.That(surface.IsPresenting, Is.True);
                Assert.That(provider.Complete("__viewport_preview/reentrant-C", sprite), Is.True);
                Assert.That(provider.Complete("__viewport_preview/reentrant-D", sprite), Is.True, "old release must not cancel the replacement region request");
                provider.Released = null; surface.ReleasePresentation();
                Assert.That(provider.Releases, Is.EqualTo(6));
                Assert.That(sprite, Is.Not.Null);
                Assert.That(sprite.texture, Is.SameAs(texture));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(sprite); UnityEngine.Object.DestroyImmediate(texture);
                instance.SetValue(null, old);
            }
        }

        [Test]
        public void RealPageHideRestoreAndDestroyReleaseOnlyOwnPresentation()
        {
            var root = new GameObject("Lifecycle", typeof(RectTransform), typeof(EUIBinding));
            using var controller = new EUIViewportController(null);
            try
            {
                var settings = EUIViewportSettings.Opaque(Color.magenta); settings.Ownership = EUIViewportOwnership.TakeOver;
                var surface = EUIViewportEditorUtility.Apply(root, settings);
                var page = new EUIPage(root) { EUIPageDef = new EUIPageDef("test", UILayer.Normal) };
                page.Init(null); controller.Prepare(page); page.PlayShow();
                Assert.That(surface.IsPresenting, Is.True);
                page.HideViewOnly(); Assert.That(surface.IsPresenting, Is.False);
                var current = controller.SetContext(EUIViewportSettings.Scene());
                page.RestoreViewOnly(); Assert.That(surface.IsPresenting, Is.True);
                Assert.That(surface.Resolved.OpaqueColor, Is.EqualTo(Color.magenta));
                Object.DestroyImmediate(root); controller.Tick(); Assert.That(controller.PageCount, Is.EqualTo(0));
                Assert.That(controller.Current.Coverage, Is.EqualTo(EUIViewportCoverage.AllowScene));
                current.Dispose();
            }
            finally { if (root) Object.DestroyImmediate(root); }
        }

        [Test]
        public void FullscreenAndViewportCoversHaveIndependentRelease()
        {
            var root = new GameObject("Cover", typeof(RectTransform));
            try
            {
                var page = new EUIPage(root); page.Init(null); page.PlayShow();
                page.SetViewportCovered(true); page.SetFullscreenCovered(true);
                page.SetViewportCovered(false); Assert.That(page.CanvasGroup.alpha, Is.EqualTo(0));
                page.SetFullscreenCovered(false); Assert.That(page.CanvasGroup.alpha, Is.EqualTo(1));
                page.SetFullscreenCovered(true); page.SetViewportCovered(true);
                page.SetFullscreenCovered(false); Assert.That(page.CanvasGroup.alpha, Is.EqualTo(0));
                page.SetViewportCovered(false); Assert.That(page.CanvasGroup.alpha, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SceneMainCommitCoversOldMainAndItsPopupButOrdinaryPopupKeepsLowerVisible()
        {
            var roots = new GameObject[3];
            using var controller = new EUIViewportController(null);
            try
            {
                var pages = new EUIPage[3];
                for (int i = 0; i < 3; i++)
                {
                    roots[i] = new GameObject("Page" + i, typeof(RectTransform), typeof(EUIBinding));
                    EUIViewportEditorUtility.Apply(roots[i], new EUIViewportSettings { Schema = 1 });
                    pages[i] = new EUIPage(roots[i]) { EUIPageDef = new EUIPageDef("test" + i, i == 1 ? UILayer.Popup : UILayer.Normal, i == 1 ? PageType.Popup : PageType.MainPage) };
                    pages[i].Init(null);
                }
                controller.Prepare(pages[0]); pages[0].PlayShow();
                controller.Prepare(pages[1], pages[0]); pages[1].PlayShow();
                Assert.That(pages[0].CanvasGroup.alpha, Is.EqualTo(1));
                controller.SetContext(EUIViewportSettings.Scene());
                Assert.That(pages[0].CanvasGroup.alpha, Is.EqualTo(1));
                controller.Prepare(pages[2]); pages[2].PlayShow();
                Assert.That(pages[0].CanvasGroup.alpha, Is.EqualTo(0));
                Assert.That(pages[1].CanvasGroup.alpha, Is.EqualTo(0));
                Assert.That(pages[2].CanvasGroup.alpha, Is.EqualTo(1));
                pages[2].PlayHide();
                Assert.That(pages[0].CanvasGroup.alpha, Is.EqualTo(1));
                Assert.That(pages[1].CanvasGroup.alpha, Is.EqualTo(1));
            }
            finally { foreach (var root in roots) if (root) Object.DestroyImmediate(root); }
        }

        [Test]
        public void QueuedReopensKeepEachRequestSnapshotUntilItsOwnCallback()
        {
            var root = new GameObject("Queued", typeof(RectTransform));
            try
            {
                var page = new EUIPage(root) { EUIPageDef = new EUIPageDef("queued", UILayer.Normal) };
                page.Init(null); page.PlayShow();
                var engine = new EUIViewEngine();
                var observed = new System.Collections.Generic.List<Color>();
                engine.ReopenPageWithViewport(page, "A", EUIViewportSettings.Opaque(Color.red), () => observed.Add(page.ViewportOverride.OpaqueColor));
                engine.ReopenPageWithViewport(page, "B", EUIViewportSettings.Opaque(Color.green), () => observed.Add(page.ViewportOverride.OpaqueColor));
                ((IEmberUpdate)engine).Update();
                CollectionAssert.AreEqual(new[] { Color.red, Color.green }, observed);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
