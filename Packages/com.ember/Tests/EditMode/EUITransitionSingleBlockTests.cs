// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using DG.Tweening;
using Ember.UIExtension;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EUITransitionSingleBlockTests
    {
        private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject _parent;
        private EUITransitionBlock _block;

        [SetUp]
        public void SetUp()
        {
            _parent = new GameObject("Single block test viewport", typeof(RectTransform));
            ((RectTransform)_parent.transform).sizeDelta = new Vector2(1280f, 720f);
            var go = new GameObject("Single block", typeof(RectTransform));
            go.transform.SetParent(_parent.transform, false);
            _block = go.AddComponent<EUITransitionBlock>();
            Set("_preset", EUIBlockPreset.SingleBlockRotation);
            Invoke("ApplyPreset");
            Invoke("EditorInitialize");
        }

        [TearDown]
        public void TearDown() { if (_parent != null) Object.DestroyImmediate(_parent); }

        [TestCase(1920f, 1080f, 90f)]
        [TestCase(1080f, 1920f, 37f)]
        [TestCase(2560f, 1080f, 45f)]
        [TestCase(1080f, 1080f, 0f)]
        [TestCase(1920f, 1080f, 450f)]
        public void Covered_AllViewportCornersInsideRotatedRectangle_AndResize(float w, float h, float angle)
        {
            Set("_singleEnterAngle", angle);
            foreach (var size in new[] { new Vector2(w, h), new Vector2(h, w) })
            {
                ((RectTransform)_parent.transform).sizeDelta = size;
                _block.PlayEnterAsync(0f).GetAwaiter().GetResult();
                Assert.That(_block.transform.childCount, Is.EqualTo(1));
                AssertCovered(size);
                // Holding also responds to layout changes without restarting the animation.
                var resized = size * 1.15f;
                ((RectTransform)_parent.transform).sizeDelta = resized;
                // EditMode does not dispatch the component's runtime layout/LateUpdate callbacks.
                Invoke("OnRectTransformDimensionsChange");
                AssertCovered(resized);
                _block.PlayExitAsync(0f).GetAwaiter().GetResult();
                Assert.That(_block.HasActiveBlocks, Is.False);
                Assert.That(_block.transform.GetChild(0).gameObject.activeSelf, Is.False);
            }
        }

        [Test]
        public void Preview_AnglesDirectionsDurations_TextureAndRuntimeEndpointsAgree()
        {
            Set("_singleEnterAngle", 120f);
            Set("_singleExitAngle", 35f);
            Set("_singleEnterClockwise", false);
            Set("_singleExitClockwise", true);
            Set("_transitionDuration", 0.5f);
            Set("_exitDuration", 0.25f);
            Set("_useBlockTexture", true);
            Set("_blockTexture", Texture2D.whiteTexture);
            var curves = new EUIBlockCurves { Rotation = AnimationCurve.Linear(0, 0, 1, 1) };
            Set("_curveAnimation", curves);
            _block.EditorPlayEnterPreview();
            var rect = Child;
            var tween = DOTween.TweensByTarget(rect)[0];
            Assert.That(tween.Duration(), Is.EqualTo(0.5f).Within(0.001f));
            tween.Goto(0.25f);
            Assert.That(Mathf.DeltaAngle(rect.localEulerAngles.z, 60f), Is.EqualTo(0f).Within(0.01f));
            Assert.That(rect.localScale.x, Is.EqualTo(0.5f).Within(0.01f));
            var raw = rect.GetComponent<RawImage>();
            Assert.That(raw.uvRect, Is.EqualTo(new Rect(0, 0, 1, 1)));
            Assert.That(raw.texture, Is.SameAs(Texture2D.whiteTexture));
            Assert.That(raw.raycastTarget, Is.False);
            tween.Goto(0.5f);
            var coveredSize = rect.sizeDelta;
            _block.PlayEnterAsync(0f).GetAwaiter().GetResult();
            Assert.That(rect.sizeDelta, Is.EqualTo(coveredSize));
            AssertCovered(new Vector2(1280, 720));
            _block.EditorPlayExitPreview();
            tween = DOTween.TweensByTarget(rect)[0];
            Assert.That(tween.Duration(), Is.EqualTo(0.25f).Within(0.001f));
            tween.Goto(0.125f);
            Assert.That(Mathf.DeltaAngle(rect.localEulerAngles.z, 102.5f), Is.EqualTo(0f).Within(0.01f));
            tween.Goto(0.25f);
            Assert.That(_block.HasActiveBlocks, Is.False);
            Assert.That(rect.gameObject.activeSelf, Is.False);
            _block.EditorPreviewStop();
            Assert.That(_block.transform.childCount, Is.Zero);
        }

        [Test]
        public void EndpointGuards_IgnoreMalformedCurveEndpoints_AndPreserveOldPresetIdentity()
        {
            Set("_curveAnimation", new EUIBlockCurves {
                XScale = AnimationCurve.Constant(0, 1, 0.2f), YScale = AnimationCurve.Constant(0, 1, 0.1f),
                XPosition = AnimationCurve.Constant(0, 1, 10), Alpha = AnimationCurve.Constant(0, 1, 0),
                Rotation = AnimationCurve.Constant(0, 1, 0.4f) });
            _block.PlayEnterAsync(0f).GetAwaiter().GetResult();
            AssertCovered(new Vector2(1280, 720));
            Assert.That(Child.GetComponent<RawImage>().color.a, Is.EqualTo(1));
            _block.PlayExitAsync(0f).GetAwaiter().GetResult();
            Assert.That(_block.HasActiveBlocks, Is.False);
            Assert.That((int)EUIBlockPreset.Teeth, Is.EqualTo(13));
            Assert.That((int)EUIBlockPreset.Spiral, Is.EqualTo(7));
            Set("_preset", EUIBlockPreset.Spiral);
            Invoke("ApplyPreset");
            _block.PlayEnterAsync(0f).GetAwaiter().GetResult();
            Assert.That(_block.transform.childCount, Is.GreaterThan(1));
            Assert.That(Get<bool>("_singleBlockRotation"), Is.False);
        }

        [UnityTest]
        public IEnumerator ControlledClock_PausesCancelsReentersAndDisablesWithoutOldOwnerHidingNew()
        {
            Object.DestroyImmediate(_parent);
            yield return new EnterPlayMode();
            SetUp();
            using (var cancellation = new CancellationTokenSource())
            {
                var playback = new EUITransitionPlayback(cancellation: cancellation.Token) { IsPaused = true };
                var pending = _block.PlayEnterAsync(playback, 0.08f);
                yield return null;
                yield return null;
                Assert.That(Child.localScale, Is.EqualTo(Vector3.zero));
                playback.IsPaused = false;
                double deadline = EditorApplication.timeSinceStartup + 3;
                while (pending.Status == Cysharp.Threading.Tasks.UniTaskStatus.Pending && EditorApplication.timeSinceStartup < deadline)
                    yield return null;
                Assert.That(pending.Status, Is.EqualTo(Cysharp.Threading.Tasks.UniTaskStatus.Succeeded));
                pending.GetAwaiter().GetResult();
                AssertCovered(new Vector2(1280, 720));
                ((RectTransform)_parent.transform).sizeDelta = new Vector2(720, 1280);
                yield return null;
                AssertCovered(new Vector2(720, 1280));
                ((RectTransform)_parent.transform).sizeDelta = new Vector2(1280, 720);
                yield return null;
                playback.IsPaused = true;
                var exiting = _block.PlayExitAsync(playback, 0.08f);
                yield return null;
                AssertCovered(new Vector2(1280, 720));
                cancellation.Cancel();
                deadline = EditorApplication.timeSinceStartup + 3;
                while (exiting.Status == Cysharp.Threading.Tasks.UniTaskStatus.Pending && EditorApplication.timeSinceStartup < deadline)
                    yield return null;
                Assert.Throws<OperationCanceledException>(() => exiting.GetAwaiter().GetResult());
                Assert.That(_block.HasActiveBlocks, Is.False);
                var old = _block.PlayEnterAsync(new EUITransitionPlayback { IsPaused = true }, 1f);
                _block.PlayEnterAsync(0f).GetAwaiter().GetResult();
                yield return null;
                Assert.Throws<OperationCanceledException>(() => old.GetAwaiter().GetResult());
                AssertCovered(new Vector2(1280, 720));
                var disabled = _block.PlayExitAsync(new EUITransitionPlayback { IsPaused = true }, 1f);
                _block.gameObject.SetActive(false);
                yield return null;
                Assert.Throws<OperationCanceledException>(() => disabled.GetAwaiter().GetResult());
                Assert.That(_block.HasActiveBlocks, Is.False);
                _block.gameObject.SetActive(true);
                var destroyed = _block.PlayEnterAsync(new EUITransitionPlayback { IsPaused = true }, 1f);
                Object.DestroyImmediate(_block.gameObject);
                yield return null;
                Assert.Throws<OperationCanceledException>(() => destroyed.GetAwaiter().GetResult());
            }
            TearDown();
            yield return new ExitPlayMode();
        }

        [Test]
        public void DurationResolution_ExitFallbackOverridesAndAverageSpeed()
        {
            Assert.That(Invoke("ResolveDuration", true, -1f), Is.EqualTo(0.5f));
            Assert.That(Invoke("ResolveDuration", false, -1f), Is.EqualTo(0.4f));
            Set("_exitDuration", -1f);
            Assert.That(Invoke("ResolveDuration", false, -1f), Is.EqualTo(0.5f));
            Assert.That(Invoke("ResolveDuration", false, 0.2f), Is.EqualTo(0.2f));
            Assert.That(typeof(EUITransitionBlock).GetProperty("SingleAngularSpeedDisplay", FLAGS).GetValue(_block).ToString(), Does.Contain("180°/秒"));
        }

        [TestCase(640, 360, 90f)]
        [TestCase(360, 640, 37f)]
        [TestCase(840, 360, 45f)]
        public void RenderPreview_EnterHoldExit_FullCoverageAndNoResidue(int width, int height, float angle)
        {
            string output = System.IO.Path.GetFullPath(".utmp/ember-task-archives/20261124-transition-single-block-rotation/render");
            System.IO.Directory.CreateDirectory(output);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var canvasObject = new GameObject("Single block render canvas", typeof(RectTransform), typeof(Canvas));
            var cameraObject = new GameObject("Single block render camera", typeof(Camera));
            var rt = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(canvasObject, scene);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cameraObject, scene);
                _parent.transform.SetParent(canvasObject.transform, false);
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
                ((RectTransform)_parent.transform).sizeDelta = new Vector2(width, height);
                Set("_singleEnterAngle", angle);
                var camera = cameraObject.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = height / 2f;
                camera.aspect = (float)width / height;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.25f, 0.65f, 0.85f);
                camera.targetTexture = rt;
                camera.scene = scene;
                canvas.worldCamera = camera;
                var report = new System.Text.StringBuilder("phase,step,blackPixels,totalPixels\n");
                foreach (bool enter in new[] { true, false })
                {
                    if (enter) _block.EditorPlayEnterPreview(); else _block.EditorPlayExitPreview();
                    var tween = DOTween.TweensByTarget(Child)[0];
                    for (int step = 0; step <= 4; step++)
                    {
                        tween.Goto(tween.Duration() * step / 4f);
                        Canvas.ForceUpdateCanvases();
                        foreach (var graphic in canvas.GetComponentsInChildren<Graphic>()) graphic.Rebuild(CanvasUpdate.PreRender);
                        camera.Render();
                        RenderTexture.active = rt;
                        pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        pixels.Apply();
                        string phase = enter ? "enter" : "exit";
                        string prefix = width + "x" + height + "-" + angle;
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(output, prefix + "-" + phase + "-" + step + ".png"), pixels.EncodeToPNG());
                        int black = 0;
                        foreach (var color in pixels.GetPixels32()) if (color.r < 8 && color.g < 8 && color.b < 8) black++;
                        report.AppendLine(phase + "," + step + "," + black + "," + width * height);
                        if (enter && step == 4 || !enter && step == 0)
                            Assert.That(black, Is.EqualTo(width * height), "Every rendered pixel must be covered, including corners.");
                        if (enter && step == 0 || !enter && step == 4)
                            Assert.That(black, Is.Zero, "Hidden phase must have no residual block pixels.");
                    }
                }
                System.IO.File.WriteAllText(System.IO.Path.Combine(output, width + "x" + height + "-samples.csv"), report.ToString());
            }
            finally
            {
                RenderTexture.active = previous;
                cameraObject.GetComponent<Camera>().targetTexture = null;
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(rt);
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private RectTransform Child => (RectTransform)_block.transform.GetChild(0);
        private void AssertCovered(Vector2 size)
        {
            var rect = Child;
            Assert.That(rect.localScale, Is.EqualTo(Vector3.one));
            Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.zero));
            foreach (float x in new[] { -0.5f, 0.5f })
            foreach (float y in new[] { -0.5f, 0.5f })
            {
                var corner = _block.transform.TransformPoint(new Vector3(x * size.x, y * size.y));
                var local = rect.InverseTransformPoint(corner);
                Assert.That(Mathf.Abs(local.x), Is.LessThanOrEqualTo(rect.rect.width * 0.5f + 0.01f));
                Assert.That(Mathf.Abs(local.y), Is.LessThanOrEqualTo(rect.rect.height * 0.5f + 0.01f));
            }
        }
        private void Set(string name, object value) => typeof(EUITransitionBlock).GetField(name, FLAGS).SetValue(_block, value);
        private T Get<T>(string name) => (T)typeof(EUITransitionBlock).GetField(name, FLAGS).GetValue(_block);
        private object Invoke(string name, params object[] args) => typeof(EUITransitionBlock).GetMethod(name, FLAGS).Invoke(_block, args);
    }
}
