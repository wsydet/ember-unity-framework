using System;
using System.IO;
using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectBoundaryTests
    {
        internal static Sprite Import(string path)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 256;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = importer.isReadable = false;
            importer.sRGBTexture = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        internal static HiddenObjectItem Draft(Sprite sprite)
        {
            var item = new HiddenObjectItem("test", "test", sprite, null, null);
            item.ConfigureAppearance(1, HiddenObjectSizeClass.Medium, Vector2.one, 0, Array.Empty<string>());
            item.Orientation.ConfigureRange(false, Vector2.zero);
            return item;
        }

        [Test]
        public void RejectInvalidEdges()
        {
            var graph = new HiddenObjectBoundaryTracer(2, 2);
            graph.Edge(0, 0, 0);
            Assert.Throws<InvalidOperationException>(() => graph.Rings(1));
            Assert.Throws<InvalidOperationException>(() => graph.Edge(0, 0, 0));
            Assert.Throws<InvalidOperationException>(() => graph.Edge(1, 0, 2));
            Assert.Throws<InvalidOperationException>(() => graph.Edge(0, 0, 3));
            graph.Edge(1, 0, 1);
            graph.Edge(1, 1, 2);
            graph.Edge(0, 1, 3);
            graph.Edge(1, 1, 0);
            Assert.Throws<InvalidOperationException>(() => graph.Rings(1));
        }

        [Test]
        public void ExhaustSmallGrids()
        {
            var cells = new bool[9];
            for (int mask = 0; mask < 512; mask++)
            {
                for (int i = 0; i < 9; i++) cells[i] = (mask & (1 << i)) != 0;
                var rings = HiddenObjectBoundaryTracer.Trace(cells, 3, 3);
                var edges = new System.Collections.Generic.HashSet<(int, int)>();
                foreach (var ring in rings)
                {
                    Assert.AreEqual(ring.Length, ring.Distinct().Count());
                    for (int i = 0; i < ring.Length; i++)
                        Assert.IsTrue(edges.Add((ring[i], ring[(i + 1) % ring.Length])));
                }
                // 3×3 只有中央格可能是被填充的孔。
                for (int i = 0; i < 9; i++)
                {
                    int a = i % 3 + 4 * (i / 3);
                    bool hole = !cells[4] && cells[1] && cells[3] && cells[5] && cells[7] &&
                                new[] { cells[0], cells[2], cells[6], cells[8] }.Count(c => c) >= 3;
                    if (!cells[i]) continue;
                    void Check(int b, int c, int neighbor)
                    {
                        if (neighbor < 0 || !cells[neighbor] && !(neighbor == 4 && hole))
                            Assert.IsTrue(edges.Remove((b, c)), mask.ToString());
                    }
                    Check(a, a + 1, i < 3 ? -1 : i - 3);
                    Check(a + 1, a + 5, i % 3 == 2 ? -1 : i + 1);
                    Check(a + 5, a + 4, i >= 6 ? -1 : i + 3);
                    Check(a + 4, a, i % 3 == 0 ? -1 : i - 1);
                }
                Assert.IsEmpty(edges);
            }
        }

        [Test]
        public void RejectExcessiveEdges()
        {
            var grid = Enumerable.Range(0, 256 * 256).Select(i => (i % 2) == (i / 256 % 2)).ToArray();
            StringAssert.Contains("65536", Assert.Throws<InvalidOperationException>(
                () => HiddenObjectBoundaryTracer.Trace(grid, 256, 256)).Message);
        }

        [TestCase(1021, 2, 8, 512)]
        [TestCase(1022, 2, 8, 513)]
        [TestCase(1100, 1, 6, 370)]
        public void SegmentLimit(int width, int depth, int period, int expected)
        {
            var cells = new bool[width * 20];
            for (int x = 0; x < width; x++)
            for (int y = 0; y < 10 + (x % period < 5 ? depth : 0); y++)
                cells[x + y * width] = true;
            Vector2[] Run(out string report) => HiddenObjectOutlineBaker.TraceMeasured(
                cells, width, 20, Vector2.zero, Vector2.one, .8, out report).Single();
            if (expected > 512)
            {
                var reason = Assert.Throws<InvalidOperationException>(() => Run(out _)).Message;
                StringAssert.Contains("513顶点", reason);
                StringAssert.Contains("候选外环顶点超过512", reason);
                return;
            }
            var first = Run(out string status);
            Assert.AreEqual(expected, first.Length);
            StringAssert.Contains(expected == 512 ? "RDP0" : "DAG K=32", status);
            CollectionAssert.AreEqual(first, Run(out string repeat));
            Assert.AreEqual(status, repeat);
        }

        [Test]
        public void BakeCombWithTransparentHole()
        {
            const int width = 1096, height = 16;
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            for (int y = 0; y < 6 + (x % 6 == 0 ? 1 : 0); y++)
                if (x != 50 || y != 3) pixels[x + width * y].a = 1;
            string root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "BakeTest" + Guid.NewGuid().ToString("N")));
            Assert.IsTrue(root.StartsWith("Assets/BakeTest", StringComparison.Ordinal));
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply();
                string path = root + "/comb.png";
                File.WriteAllBytes(path, texture.EncodeToPNG());
                var item = Draft(Import(path));
                HiddenObjectOutlineBaker.Bake(item);
                Assert.IsTrue(item.GeometryCertified);
                var points = item.Contours.Single().Points.ToArray();
                // 最后一齿止于第 1092 列，扩张后的右端比完整周期短。
                Assert.AreEqual(367, points.Length);
                string signature = item.ResourceSignature;
                HiddenObjectOutlineBaker.Bake(item);
                CollectionAssert.AreEqual(points, item.Contours.Single().Points);
                Assert.AreEqual(signature, item.ResourceSignature);
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = new Vector2(i % width + .5f - width / 2, i / width + .5f - height / 2) / 256;
                    Assert.AreEqual(pixels[i].a > 0, HiddenObjectGeometry.ContainsVisible(item, p, Vector2.zero, 0, 1));
                    if (pixels[i].a == 0) continue;
                    for (int j = 0; j < 4; j++)
                        Assert.IsTrue(HiddenObjectGeometry.Contains(points, p + new Vector2(j % 2 * 3 - 1.5f, j / 2 * 3 - 1.5f) / 256));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.DeleteAsset(root);
            }
        }

        [TestCase("pixels", 2)]
        [TestCase("rectangles", 2)]
        [TestCase("arms", 1)]
        [TestCase("mirror", 1)]
        [TestCase("rotate", 1)]
        [TestCase("double", 1)]
        [TestCase("checker", 8)]
        [TestCase("nested", 2)]
        [TestCase("limit", 16)]
        [TestCase("over", 17)]
        public void BakeContact(string shape, int count)
        {
            const int side = 128;
            var pixels = new Color32[side * side];
            void Dot(int x, int y)
            {
                if (shape == "mirror") x = side - 1 - x;
                if (shape == "rotate") (x, y) = (y, side - 1 - x);
                pixels[x + y * side] = new Color32(255, 255, 255, 1);
            }
            void Arms(int dx)
            {
                for (int i = 8; i <= 40; i++)
                {
                    Dot(dx + i, 8);
                    Dot(dx + 8, i);
                    if (i <= 35) Dot(dx + i, 40);
                    if (i <= 35) Dot(dx + 40, i);
                }
            }
            switch (shape)
            {
                case "pixels": Dot(10, 10); Dot(15, 15); break;
                case "rectangles":
                    for (int i = 0; i < 9; i++) { Dot(10 + i % 3, 10 + i / 3); Dot(17 + i % 3, 17 + i / 3); }
                    break;
                case "checker":
                    for (int i = 0; i < 16; i++)
                        if ((i % 4 + i / 4) % 2 == 0) Dot(10 + i % 4 * 5, 10 + i / 4 * 5);
                    break;
                case "nested":
                    for (int i = 5; i <= 60; i++) { Dot(i, 5); Dot(i, 60); Dot(5, i); Dot(60, i); }
                    Dot(30, 30);
                    break;
                case "limit":
                case "over":
                    for (int i = 0; i < count; i++) Dot(4 + i * 7, 4);
                    break;
                default:
                    Arms(0);
                    if (shape == "double") { Arms(50); for (int i = 40; i <= 58; i++) Dot(i, 8); }
                    break;
            }
            string root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "BakeTest" + Guid.NewGuid().ToString("N")));
            Assert.IsTrue(root.StartsWith("Assets/BakeTest", StringComparison.Ordinal));
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply();
                string path = root + "/contact.png";
                File.WriteAllBytes(path, texture.EncodeToPNG());
                var item = Draft(Import(path));
                void Bake() => HiddenObjectOutlineBaker.Bake(item, HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT / 5.5f);
                if (count > 16)
                {
                    StringAssert.Contains("17", Assert.Throws<HiddenObjectDiagnostic>(Bake).Reason);
                    return;
                }
                Bake();
                Assert.IsTrue(item.GeometryCertified);
                Assert.LessOrEqual(item.BakeError, 2);
                Assert.AreEqual(count, item.Contours.Count);
                var rings = item.Contours.Select(c => c.Points.ToArray()).ToArray();
                Assert.LessOrEqual(rings.Sum(r => r.Length), 512);
                foreach (var ring in rings)
                {
                    Assert.IsTrue(HiddenObjectGeometry.IsSimple(ring));
                    Assert.Greater(HiddenObjectGeometry.Area(ring), 0);
                }
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = new Vector2(i % side - 63.5f, i / side - 63.5f) / 256;
                    Assert.AreEqual(pixels[i].a > 0, HiddenObjectGeometry.ContainsVisible(item, p, Vector2.zero, 0, 1));
                    if (pixels[i].a == 0) continue;
                    for (int j = 0; j < 4; j++)
                    {
                        var corner = p + new Vector2(j % 2 * 3 - 1.5f, j / 2 * 3 - 1.5f) / 256;
                        Assert.IsTrue(rings.Any(r => HiddenObjectGeometry.Contains(r, corner)));
                    }
                }
                Bake();
                Assert.AreEqual(count, item.Contours.Count);
                for (int i = 0; i < count; i++) CollectionAssert.AreEqual(rings[i], item.Contours[i].Points);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.DeleteAsset(root);
            }
        }
    }
}
