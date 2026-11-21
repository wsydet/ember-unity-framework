using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EUIViewportRenderingTests
    {
        #region 外部方法
        [TestCase(2560, 1440)]
        [TestCase(3440, 1440)]
        [TestCase(720, 1280)]
        [TestCase(1080, 2400)]
        public void UnavailableBackdropCoversEveryOutsidePixelRegardlessOfUnderlyingColor(int width, int height)
        {
            var full = new Rect(-width * .5f, -height * .5f, width, height);
            var failures = new List<string>();
            foreach (var safeEnabled in new[] { false, true })
            foreach (var aspectEnabled in new[] { false, true })
            {
                var safe = safeEnabled ? new Rect(full.x + width * .08f, full.y + height * .04f, width * .86f, height * .9f) : full;
                var design = aspectEnabled ? EUIViewportGeometry.Contain(full, 4f / 3) : full;
                var content = EUIViewportGeometry.Intersect(safe, design);
                bool fullscreen = !safeEnabled && !aspectEnabled;
                using var scene = new RenderFixture(width, height);
                scene.AddFill(full, safe, content, fullscreen);
                var cyan = scene.Render(Color.cyan);
                var yellow = scene.Render(Color.yellow);
                int checkedPixels = 0, changedPixels = 0;
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    // ReadPixels is bottom-up. Exclude only the content boundary, never internal band joins or screen edges.
                    var point = new Vector2(full.x + x + .5f, full.y + y + .5f);
                    if (!fullscreen && point.x >= content.xMin - 2 && point.x <= content.xMax + 2
                        && point.y >= content.yMin - 2 && point.y <= content.yMax + 2) continue;
                    checkedPixels++;
                    if (Difference(cyan[y * width + x], yellow[y * width + x]) > 2) changedPixels++;
                }
                Assert.That(checkedPixels, Is.GreaterThan(0));
                if (changedPixels != 0) failures.Add($"safe={safeEnabled}, aspect={aspectEnabled}: {changedPixels}/{checkedPixels}");
            }
            Assert.That(failures, Is.Empty, $"{width}x{height} exposed the lower color: {string.Join("; ", failures)}");
        }

        [Test]
        public void OrdinaryRoundedGlassRetainsTransparentCornersAntialiasingAndEdgeLight()
        {
            using var scene = new RenderFixture(320, 240);
            var glass = scene.AddRoundedGlass(new Vector2(240, 160), 37.3f);
            glass.EdgeLight = 0;
            var cyan = scene.Render(Color.cyan);
            var yellow = scene.Render(Color.yellow);
            Assert.That(Difference(cyan[120 * 320 + 160], yellow[120 * 320 + 160]), Is.LessThanOrEqualTo(2), "The interior must be opaque fallback.");
            Assert.That(Difference(cyan[41 * 320 + 41], yellow[41 * 320 + 41]), Is.GreaterThan(100), "Rounded corners must retain the lower scene.");
            int intermediate = 0;
            for (int y = 40; y < 200; y++)
            for (int x = 40; x < 280; x++)
            {
                int delta = Difference(cyan[y * 320 + x], yellow[y * 320 + x]);
                if (delta > 8 && delta < 200) intermediate++;
            }
            Assert.That(intermediate, Is.GreaterThan(8), "The rounded arc must keep fractional coverage, not a binary cutout.");
            glass.EdgeLight = .8f;
            var lit = scene.Render(Color.cyan);
            int lightChanges = 0;
            for (int i = 0; i < lit.Length; i++) if (Difference(lit[i], cyan[i]) > 4) lightChanges++;
            Assert.That(lightChanges, Is.GreaterThan(20), "Normal glass edge lighting must remain active.");
        }
        #endregion

        #region 内部方法
        private static int Difference(Color32 a, Color32 b) => Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b));

        private sealed class RenderFixture : IDisposable
        {
            private readonly Scene _scene;
            private readonly Camera _camera;
            private readonly RenderTexture _target;
            private readonly List<GameObject> _objects = new();
            private readonly List<Mesh> _meshes = new();
            private readonly List<Graphic> _graphics = new();
            private readonly int _width, _height;

            internal RenderFixture(int width, int height)
            {
                _width = width; _height = height;
                _scene = EditorSceneManager.NewPreviewScene();
                var host = NewObject("Viewport pixel camera", typeof(Camera));
                _camera = host.GetComponent<Camera>(); _camera.scene = _scene;
                _camera.orthographic = true; _camera.orthographicSize = height * .5f; _camera.aspect = (float)width / height;
                _camera.transform.position = new Vector3(0, 0, -10); _camera.nearClipPlane = .1f; _camera.farClipPlane = 100;
                _camera.clearFlags = CameraClearFlags.SolidColor; _camera.allowHDR = false; _camera.allowMSAA = false;
                _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32); _target.Create(); _camera.targetTexture = _target;
            }

            internal void AddFill(Rect full, Rect safe, Rect content, bool fullscreen)
            {
                for (int region = 0; region < (fullscreen ? 1 : 2); region++)
                {
                    var go = NewObject("Viewport fill", typeof(RectTransform));
                    var graphic = go.AddComponent<EUIViewportFillGraphic>();
                    graphic.Configure(new EUIViewportFill { Mode = EUIViewportFillMode.Backdrop, Color = new Color(.06f, .12f, .2f, .15f) },
                        null, full, region == 0 ? full : safe, region == 0 ? safe : content, !fullscreen);
                    AddGraphic(graphic, region);
                }
            }

            internal EUIBackdropGraphic AddRoundedGlass(Vector2 size, float radius)
            {
                var go = NewObject("Ordinary rounded glass", typeof(RectTransform));
                ((RectTransform)go.transform).sizeDelta = size;
                var graphic = go.AddComponent<EUIBackdropGraphic>(); graphic.Radius = radius;
                graphic.color = new Color(.06f, .12f, .2f, .15f); AddGraphic(graphic, 0); return graphic;
            }

            internal Color32[] Render(Color background)
            {
                for (int i = 0; i < _graphics.Count; i++)
                {
                    using var vh = new VertexHelper();
                    _graphics[i].GetType().GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Invoke(_graphics[i], new object[] { vh });
                    vh.FillMesh(_meshes[i]);
                }
                _camera.backgroundColor = background; _camera.Render();
                var previous = RenderTexture.active; Texture2D pixels = null;
                try
                {
                    RenderTexture.active = _target; pixels = new Texture2D(_width, _height, TextureFormat.RGB24, false);
                    pixels.ReadPixels(new Rect(0, 0, _width, _height), 0, 0); pixels.Apply(); return pixels.GetPixels32();
                }
                finally { RenderTexture.active = previous; if (pixels) Object.DestroyImmediate(pixels); }
            }

            public void Dispose()
            {
                foreach (var go in _objects) if (go) Object.DestroyImmediate(go);
                foreach (var mesh in _meshes) if (mesh) Object.DestroyImmediate(mesh);
                _target.Release(); Object.DestroyImmediate(_target); EditorSceneManager.ClosePreviewScene(_scene);
            }

            private GameObject NewObject(string name, params Type[] types)
            {
                var go = new GameObject(name, types); _objects.Add(go); SceneManager.MoveGameObjectToScene(go, _scene); return go;
            }

            private void AddGraphic(Graphic graphic, int order)
            {
                _graphics.Add(graphic); var go = graphic.gameObject;
                var filter = go.AddComponent<MeshFilter>(); var renderer = go.AddComponent<MeshRenderer>();
                var mesh = new Mesh(); _meshes.Add(mesh); filter.sharedMesh = mesh;
                renderer.sharedMaterial = graphic.material; renderer.sortingOrder = order;
            }
        }
        #endregion
    }
}
