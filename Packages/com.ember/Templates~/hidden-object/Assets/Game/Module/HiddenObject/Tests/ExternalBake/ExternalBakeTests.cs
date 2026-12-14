using System;
using System.IO;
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

        private static Sprite Import(string path, bool filled)
        {
            var texture = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            try
            {
                for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    bool hole = x >= 48 && x < 80 && y >= 48 && y < 80;
                    bool solid = x >= 8 && x < 92 && y >= 8 && y < 120 && (filled || !hole);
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
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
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
