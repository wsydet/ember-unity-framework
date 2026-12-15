using System;
using System.IO;
using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.ExternalBake.Tests
{
    public sealed class ExternalBakeTests
    {
        private const string Sample = "Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset";

        [Test]
        public void DefaultCatalogCopySupportsSingleAndBatchBake()
        {
            var copy = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(Sample));
            try
            {
                Assert.AreEqual(128, copy.Items[0].Sprite.pixelsPerUnit);
                var first = copy.Items[0];
                HiddenObjectOutlineBaker.Bake(first, first.BakeLogicalPixelsPerWorld);
                foreach (var item in copy.Items)
                {
                    float density = item.BakeLogicalPixelsPerWorld;
                    HiddenObjectOutlineBaker.Bake(item, density);
                    Assert.IsTrue(item.GeometryCertified, item.Id);
                    Assert.AreEqual(density, item.BakeLogicalPixelsPerWorld);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        private static Sprite Import(string path, bool filled, int width = 128, int height = 128, bool islands = false)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    bool hole = x >= 48 && x < 80 && y >= 48 && y < 80;
                    bool solid = x >= 8 && x < 92 && y >= 8 && y < 120 && (filled || !hole);
                    if (width != 128)
                        solid = islands ? x % 28 < 8 && y < 8 :
                            x < width - 8 && y >= 8 && y < height - 8 &&
                            (Math.Abs(x - width / 2) >= 16 || Math.Abs(y - height / 2) >= 16);
                    texture.SetPixel(x, y, solid ? Color.white : Color.clear);
                }
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            if (!filled)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 256;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        [TestCase(256, 256, 1f)]
        [TestCase(256, 384, 1f)]
        [TestCase(256, 384, 1.2f)]
        [TestCase(384, 256, 1f)]
        [TestCase(576, 320, 1f)]
        [TestCase(320, 576, 1f)]
        [TestCase(314, 256, 1f)]
        [TestCase(315, 256, 1f)]
        [TestCase(832, 256, 1f)]
        [TestCase(1024, 1024, 1f)]
        [TestCase(512, 256, 1f, true)]
        public void ImportedEnvelope(int width, int height, float size, bool islands = false)
        {
            string root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "BakeTest" + Guid.NewGuid().ToString("N")));
            Assert.IsTrue(root.StartsWith("Assets/BakeTest", StringComparison.Ordinal));
            try
            {
                var sprite = Import(root + "/body.png", false, width, height, islands);
                var item = new HiddenObjectItem("body", "body", sprite, null, null);
                Resize(item, size);
                Assert.AreEqual(width, sprite.bounds.size.x * 256);
                Assert.AreEqual(height, sprite.bounds.size.y * 256);
                Assert.AreEqual(FilterMode.Bilinear, sprite.texture.filterMode);
                if (width == 1024 || islands)
                {
                    var failure = Assert.Throws<HiddenObjectDiagnostic>(() => HiddenObjectOutlineBaker.Bake(item));
                    Assert.AreEqual("GeometryComplexityExceeded", failure.Code);
                    StringAssert.Contains(islands ? "17" : "1030", failure.Message);
                    TestContext.WriteLine(failure.Message);
                    Assert.IsFalse(item.GeometryCertified);
                    return;
                }
                var timer = System.Diagnostics.Stopwatch.StartNew();

                HiddenObjectOutlineBaker.Bake(item);

                TestContext.WriteLine($"{width}x{height} size={size} ms={timer.Elapsed.TotalMilliseconds} error={item.BakeError}");
                Assert.AreEqual(size, item.BakeMaxScale);
                Assert.IsTrue(item.GeometryCertified);
                Assert.AreEqual(256, sprite.pixelsPerUnit);
                Assert.AreEqual(235 / 5.5f, item.BakeLogicalPixelsPerWorld);
                bool Rotated(float x) => HiddenObjectGeometry.ContainsVisible(item, Vector2.up * x * size, Vector2.zero, 90, size);
                Assert.IsTrue(Rotated(-.15f));
                Assert.IsFalse(Rotated(0));
                Assert.IsFalse(Rotated((width / 2f - 4) / 256));
                Assert.IsFalse(HiddenObjectGeometry.ContainsVisible(item, Vector2.zero, Vector2.zero, 0, size));
                Assert.IsTrue(HiddenObjectGeometry.ContainsVisible(item, Vector2.left * .15f * size, Vector2.zero, 0, size));
                Assert.AreEqual(1, item.Contours.Count);
                var points = item.Contours[0].Points;
                Assert.AreEqual(4, points.Count);
                Assert.LessOrEqual(item.BakeError, 2f);
                // The rectangular body touches the left edge. All four extreme support corners
                // lie strictly inside a four-corner axis-aligned box, including the filled hole.
                float left = -width / 2f, right = width / 2f - 8;
                float top = height / 2f - 8;
                foreach (var point in points)
                {
                    float dx = point.x * 256 < 0 ? left - point.x * 256 : point.x * 256 - right;
                    float dy = Mathf.Abs(point.y * 256) - top;
                    Assert.AreEqual(2f, dx);
                    Assert.AreEqual(2f, dy);
                    Assert.LessOrEqual(new Vector2(dx, dy).magnitude / 256 * size * 235 / 5.5f, item.BakeError);
                }
                Assert.IsTrue(HiddenObjectGeometry.Contains(points, Vector2.zero));
            }
            finally { AssetDatabase.DeleteAsset(root); }
        }

        [Test]
        public void UnmodifiedSampleGeneratesWithoutRebaking()
        {
            var level = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(
                "Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            Assert.Greater(HiddenObjectPlan.Generate(level, 1001).Spawns.Count, 0);
        }

        [Test]
        public void ReloadLargeItemAndGeneratePlanAfterResize()
        {
            string root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "BakeTest" + Guid.NewGuid().ToString("N")));
            Assert.IsTrue(root.StartsWith("Assets/BakeTest", StringComparison.Ordinal));
            var level = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(
                "Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            var catalog = UnityEngine.Object.Instantiate(level.Catalog);
            try
            {
                const string target = "red-disc";
                Assert.That(level.Pool, Does.Contain(target));
                int index = catalog.Items.ToList().FindIndex(i => i.Id == target);
                Assert.GreaterOrEqual(index, 0);
                foreach (var other in catalog.Items.Where(i => i.Id != target))
                    HiddenObjectOutlineBaker.Bake(other, other.BakeLogicalPixelsPerWorld);
                var sprite = Import(root + "/large.png", false, 256, 384);
                using (var data = new SerializedObject(catalog))
                {
                    data.FindProperty("_items").GetArrayElementAtIndex(index).FindPropertyRelative("_sprite").objectReferenceValue = sprite;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                var item = catalog.Items.Single(i => i.Id == target);
                // At size 1 the short edge is only 17.4375dp, below the 18dp click minimum.
                Resize(item, 1.1f);
                HiddenObjectOutlineBaker.Bake(item);
                string path = root + "/large.asset";
                AssetDatabase.CreateAsset(catalog, path);
                AssetDatabase.SaveAssetIfDirty(catalog);
                Resources.UnloadAsset(catalog);
                catalog = AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(path);
                using (var data = new SerializedObject(level))
                {
                    data.FindProperty("_catalog").objectReferenceValue = catalog;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                item = catalog.Items.Single(i => i.Id == target);
                Assert.AreSame(catalog, level.Catalog);
                Assert.AreEqual(sprite, item.Sprite);
                Assert.Greater(HiddenObjectPlan.Generate(level, 1001).Spawns.Count, 0);
                byte[] before = File.ReadAllBytes(path);
                var draft = new HiddenObjectItem("draft", "draft", sprite, null, null);
                Resize(draft, 10);
                Assert.AreEqual("GeometryErrorExceeded", Assert.Throws<HiddenObjectDiagnostic>(
                    () => HiddenObjectOutlineBaker.Bake(draft)).Code);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                Resize(item, 10);
                var stale = Assert.Throws<HiddenObjectDiagnostic>(() => HiddenObjectPlan.Generate(level, 1001));
                Assert.AreEqual("GeometryNeedsBake", stale.Code);
                Assert.AreEqual("item/" + target, stale.Field);
                Resize(item, 1.2f);
                HiddenObjectOutlineBaker.Bake(item);
                Assert.AreEqual(1.2f, item.BakeMaxScale);
                var plan = HiddenObjectPlan.Generate(level, 1001);
                Assert.Greater(plan.Spawns.Count, 0);
                TestContext.WriteLine($"{plan.PlanHash} spawns={plan.Spawns.Count}");

                var replacement = Import(root + "/large.png", true, 256, 320);
                Assert.AreEqual(replacement, item.Sprite);
                var changed = Assert.Throws<HiddenObjectDiagnostic>(() => HiddenObjectPlan.Generate(level, 1001));
                Assert.AreEqual("GeometrySignatureChanged", changed.Code);
                Assert.AreEqual("item/" + target, changed.Field);
                HiddenObjectOutlineBaker.Bake(item);
                Assert.Greater(HiddenObjectPlan.Generate(level, 1001).Spawns.Count, 0);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(level);
                if (catalog != null && !EditorUtility.IsPersistent(catalog)) UnityEngine.Object.DestroyImmediate(catalog);
                AssetDatabase.DeleteAsset(root);
            }
        }

        private static void Resize(HiddenObjectItem item, float size)
            => item.ConfigureAppearance(size, HiddenObjectSizeClass.Medium, Vector2.one, 90, Array.Empty<string>());

        private static HiddenObjectItem Create(string id, Sprite sprite)
        {
            var item = new HiddenObjectItem(id, id, sprite, null, null);
            Resize(item, 1);
            HiddenObjectOutlineBaker.Bake(item);
            return item;
        }

        private static void CheckHit(HiddenObjectItem item, bool filled)
        {
            Assert.IsTrue(item.GeometryCertified);
            Assert.AreEqual(256, item.Sprite.pixelsPerUnit);
            Assert.AreEqual(HiddenObjectPlan.PLAYFIELD_LOGICAL_HEIGHT / 5.5f, item.BakeLogicalPixelsPerWorld);
            var origin = new Vector2(1, 2);
            bool Hit(float y) => HiddenObjectGeometry.ContainsVisible(item, origin + Vector2.up * y * item.Size, origin, 90, item.Size);
            Assert.IsTrue(Hit(-.15f));
            Assert.IsFalse(Hit(.15f));
            Assert.AreEqual(filled, Hit(0));
        }

        [Test]
        public void SaveReloadRejectInvalidDraftAndRebakeReplacement()
        {
            string root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "BakeTest" + Guid.NewGuid().ToString("N")));
            Assert.IsTrue(root.StartsWith("Assets/BakeTest", StringComparison.Ordinal));
            string png = root + "/shape.png", path = root + "/catalog.asset";
            var catalog = ScriptableObject.CreateInstance<HiddenObjectCatalog>();
            try
            {
                var sprite = Import(png, false);
                var first = Create("first", sprite);
                var second = Create("second", sprite);
                Resize(second, 1.25f);
                HiddenObjectOutlineBaker.Bake(second);
                Assert.AreEqual(1.25f, second.BakeMaxScale);
                catalog.Configure(new[] { first, second }, Array.Empty<string>());
                catalog.MigrateLegacyProperties();
                catalog.RegisterProperty(new HiddenObjectTagDefinition("fixture/test", "Test"));
                foreach (var item in catalog.Items)
                    catalog.SetItemProperties(item.Id, new[] { "fixture/test" });
                catalog.ValidatePropertyConfiguration();
                Assert.Throws<InvalidOperationException>(() => catalog.Configure(Array.Empty<HiddenObjectItem>(), Array.Empty<string>()));
                AssetDatabase.CreateAsset(catalog, path);
                AssetDatabase.SaveAssetIfDirty(catalog);
                Resources.UnloadAsset(catalog);
                catalog = AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(path);
                catalog.ValidatePropertyConfiguration();
                Assert.AreEqual(2, catalog.Items.Count);
                foreach (var item in catalog.Items)
                {
                    Assert.IsTrue(item.HasProperty("fixture/test"));
                    CheckHit(item, false);
                }

                byte[] before = File.ReadAllBytes(path);
                var draft = Create("draft", sprite);
                Resize(draft, 0);
                Assert.AreEqual("TransformRangeInvalid", Assert.Throws<HiddenObjectDiagnostic>(() => HiddenObjectOutlineBaker.Bake(draft)).Code);
                Assert.Throws<ArgumentNullException>(() => HiddenObjectOutlineBaker.Bake(null));
                string signature = catalog.Items[0].ResourceSignature;
                var importer = (TextureImporter)AssetImporter.GetAtPath(png);
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
                Assert.AreEqual("GeometryUnsupportedImport", Assert.Throws<HiddenObjectDiagnostic>(() => Create("bad", AssetDatabase.LoadAssetAtPath<Sprite>(png))).Code);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
                var replacement = Create("replacement", Import(png, true));
                Assert.AreNotEqual(signature, replacement.ResourceSignature);
                CheckHit(replacement, true);
            }
            finally
            {
                if (catalog != null && !EditorUtility.IsPersistent(catalog)) UnityEngine.Object.DestroyImmediate(catalog);
                AssetDatabase.DeleteAsset(root);
            }
        }
    }
}
