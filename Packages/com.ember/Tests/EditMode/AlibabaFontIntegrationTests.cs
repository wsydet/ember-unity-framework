using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;

namespace Ember.UI.Tests
{
    public sealed class AlibabaFontIntegrationTests
    {
        private const string ROOT = "Assets/EmberAlibabaFontRegression";
        private const string FOLDER = "Packages/com.ember/SharedAssets/Fonts/AlibabaPuHuiTi3/";

        [Test]
        public void OptionalSkinOwnsCompleteFallbackGraphAndRendersSupplementaryGlyph()
        {
            Assert.IsFalse(AssetDatabase.IsValidFolder(ROOT));
            AssetDatabase.CreateFolder("Assets", "EmberAlibabaFontRegression");
            var paths = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { FOLDER })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var before = paths.Select(File.ReadAllBytes).ToArray();
            GameObject root = null;
            try
            {
                Assert.AreEqual(3, paths.Length);
                var preset = Resources.Load<EmberFontSkinCatalog>(EmberFontSkins.DefaultResourcePath);
                Assert.AreEqual(1, preset.DefaultSkinId);
                Assert.GreaterOrEqual(preset.NextSkinId, 6);
                Assert.IsNull(preset.FindSkin(4), "4 remains reserved for project DefaultLightSans.");
                foreach (var path in paths)
                {
                    var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                    Assert.IsNotNull(source.sourceFontFile);
                    Assert.IsTrue(((TrueTypeFontImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(source.sourceFontFile))).includeFontData);
                    Assert.AreEqual(AtlasPopulationMode.Dynamic, source.atlasPopulationMode);
                    Assert.IsTrue(source.isMultiAtlasTexturesEnabled);
                    Assert.IsFalse(new SerializedObject(source).FindProperty("m_ClearDynamicDataOnBuild").boolValue);
                }
                var catalog = Object.Instantiate(preset);
                AssetDatabase.CreateAsset(catalog, ROOT + "/Catalog.asset");
                EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts");
                Assert.IsTrue(catalog.TryGetFont(5, 1, out var body));
                Assert.IsTrue(catalog.TryGetFont(5, 2, out var title));
                Assert.IsTrue(catalog.TryGetFont(5, 3, out var special));
                Assert.AreSame(body, special);
                Assert.AreNotSame(body, title);
                var supplement = body.fallbackFontAssetTable.Single();
                Assert.AreSame(body, title.fallbackFontAssetTable.Single());
                var symbols = supplement.fallbackFontAssetTable.Single();
                foreach (var font in new[] { body, title, supplement, symbols })
                {
                    Assert.IsTrue(AssetDatabase.GetAssetPath(font).StartsWith(ROOT + "/Fonts/"));
                    string copyPath = AssetDatabase.GetAssetPath(font);
                    Assert.AreEqual(ROOT + "/Fonts", Path.GetDirectoryName(copyPath).Replace('\\', '/'));
                    string identity = AssetImporter.GetAtPath(copyPath).userData;
                    StringAssert.StartsWith("ember-font:", identity);
                    var original = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(identity.Substring("ember-font:".Length)));
                    Assert.IsNotNull(original);
                    Assert.AreNotEqual(original.material, font.material);
                    Assert.AreNotEqual(original.atlasTexture, font.atlasTexture);
                    Assert.IsTrue(font.atlasTexture == font.material.mainTexture, "Compare Unity native texture identity across managed wrappers.");
                    Assert.IsTrue(new SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild").boolValue);
                }
                Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(body.sourceFontFile, 90));
                Assert.IsFalse(FontEngine.TryGetGlyphWithUnicodeValue(0x20000, GlyphLoadFlags.LOAD_DEFAULT, out _));
                Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(supplement.sourceFontFile, 90));
                Assert.IsTrue(FontEngine.TryGetGlyphWithUnicodeValue(0x20000, GlyphLoadFlags.LOAD_DEFAULT, out _));
                Assert.IsFalse(FontEngine.TryGetGlyphWithUnicodeValue('中', GlyphLoadFlags.LOAD_DEFAULT, out _));
                root = new GameObject("SupplementaryText", typeof(RectTransform), typeof(Canvas));
                root.SetActive(false);
                var text = root.AddComponent<TextMeshProUGUI>();
                text.font = body;
                text.fontSharedMaterial = body.material;
                text.rectTransform.sizeDelta = new Vector2(1200, 200);
                text.text = "中文 ABC，。" + char.ConvertFromUtf32(0x20000);
                root.SetActive(true); // TMP must complete Awake before ForceMeshUpdate can generate geometry.
                text.ForceMeshUpdate(true, true);
                var characters = text.textInfo.characterInfo.Take(text.textInfo.characterCount).ToArray();
                Assert.AreSame(body, characters.First(c => c.character == '中').fontAsset);
                Assert.AreSame(supplement, characters.Last().fontAsset);
                Assert.AreEqual(0x20000, characters.Last().textElement.unicode);
                Assert.IsTrue(characters.Last().isVisible);
                Assert.IsFalse(supplement.HasCharacter('中', false, true));
                Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(supplement.sourceFontFile, 90));
                Assert.IsFalse(FontEngine.TryGetGlyphWithUnicodeValue(0x10ffff, GlyphLoadFlags.LOAD_DEFAULT, out _));
                Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
                for (int i = 0; i < paths.Length; i++) CollectionAssert.AreEqual(before[i], File.ReadAllBytes(paths[i]));
            }
            finally
            {
                if (root) Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(ROOT);
            }
        }

        [Test]
        public void DynamicAtlasOverflowAddsPagesWithoutReplacingSourceOrLosingGlyphs()
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(FOLDER + "AlibabaPuHuiTi-3-55-Regular.ttf");
            var font = TMP_FontAsset.CreateFontAsset(source, 90, 9, GlyphRenderMode.SDFAA, 512, 512, AtlasPopulationMode.Dynamic, false);
            try
            {
                Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(source, 90));
                var codes = new List<uint>();
                for (uint c = 0x4e00; c < 0x5000 && codes.Count < 128; c++)
                    if (FontEngine.TryGetGlyphWithUnicodeValue(c, GlyphLoadFlags.LOAD_DEFAULT, out _)) codes.Add(c);
                Assert.AreEqual(128, codes.Count);
                Assert.IsFalse(font.TryAddCharacters(codes.ToArray(), out uint[] missing));
                Assert.IsNotEmpty(missing, "Negative control must overflow its single page.");
                Assert.AreEqual(1, font.atlasTextureCount);
                font.isMultiAtlasTexturesEnabled = true;
                Assert.IsTrue(font.TryAddCharacters(missing, out uint[] stillMissing));
                Assert.IsTrue(stillMissing == null || stillMissing.Length == 0);
                Assert.Greater(font.atlasTextureCount, 1);
                foreach (var code in codes) Assert.IsTrue(font.characterLookupTable.ContainsKey(code));
                Assert.AreSame(source, font.sourceFontFile);
            }
            finally
            {
                foreach (var atlas in font.atlasTextures) if (atlas) Object.DestroyImmediate(atlas);
                Object.DestroyImmediate(font.material);
                Object.DestroyImmediate(font);
            }
        }
    }
}
