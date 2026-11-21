using System.IO;
using System.Linq;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberWritableFontsTests
    {
        private const string ROOT = "Assets/EmberWritableFontsRegression";

        [SetUp]
        public void SetUp()
        {
            Assert.IsFalse(AssetDatabase.IsValidFolder(ROOT), "不覆盖已有测试目录。");
            AssetDatabase.CreateFolder("Assets", "EmberWritableFontsRegression");
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(ROOT);

        [Test]
        public void GeneratedFontsOwnAtlasMaterialAndFallbackAndDoNotModifySources()
        {
            var preset = Resources.Load<EmberFontSkinCatalog>(EmberFontSkins.DefaultResourcePath);
            var sources = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Packages/com.ember/SharedAssets/Fonts" })
                .Select(AssetDatabase.GUIDToAssetPath).ToArray();
            var bytes = sources.Select(File.ReadAllBytes).ToArray();
            var counts = sources.Select(p => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(p).characterTable.Count).ToArray();
            var catalog = Object.Instantiate(preset);
            AssetDatabase.CreateAsset(catalog, ROOT + "/Catalog.asset");
            Assert.AreEqual(sources.Length, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            foreach (var skin in catalog.Skins)
            {
                var font = skin.Fonts[0].Font;
                var original = preset.FindSkin(skin.Id).Fonts[0].Font;
                Assert.IsTrue(original != font);
                Assert.AreEqual(original.faceInfo, font.faceInfo);
                Assert.AreEqual(original.atlasPopulationMode, font.atlasPopulationMode);
                Assert.AreEqual(original.isMultiAtlasTexturesEnabled, font.isMultiAtlasTexturesEnabled);
                Assert.IsTrue(original.material != font.material);
                Assert.IsTrue(original.atlasTexture != font.atlasTexture);
                Assert.IsTrue(font.atlasTexture == font.material.mainTexture, "比较 Unity 原生纹理身份，避免托管包装对象差异。");
                Assert.IsTrue(font.TryAddCharacters("验收中文", out string missing, false), missing);
                Assert.Greater(font.characterTable.Count, 0);
                foreach (var fallback in font.fallbackFontAssetTable)
                {
                    Assert.IsTrue(AssetDatabase.GetAssetPath(fallback).StartsWith(ROOT));
                    Assert.IsTrue(fallback.HasCharacter('★', true, true), "符号允许由项目自有回退链解析。");
                }
            }
            for (int i = 0; i < sources.Length; i++)
            {
                CollectionAssert.AreEqual(bytes[i], File.ReadAllBytes(sources[i]), sources[i]);
                var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sources[i]);
                Assert.AreEqual(counts[i], source.characterTable.Count);
                Assert.IsFalse(EditorUtility.IsDirty(source));
            }
        }

        [Test]
        public void FixedPrefabMigrationPreservesComponentIdentityAndMaterialAppearance()
        {
            var preset = Resources.Load<EmberFontSkinCatalog>(EmberFontSkins.DefaultResourcePath);
            var source = preset.Skins[0].Fonts[0].Font;
            var root = new GameObject("FontReference", typeof(RectTransform));
            root.SetActive(false);
            try
            {
                var text = root.AddComponent<TextMeshProUGUI>();
                text.font = source;
                text.text = "验收中文";
                text.fontSize = 31;
                text.color = Color.cyan;
                var material = new Material(source.material);
                material.SetFloat("_OutlineWidth", .17f);
                AssetDatabase.CreateAsset(material, ROOT + "/Preset.mat");
                text.fontSharedMaterial = material;
                var input = root.AddComponent<TMP_InputField>();
                input.textComponent = text;
                string path = ROOT + "/Text.prefab";
                PrefabUtility.SaveAsPrefabAsset(root, path);
                var before = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<TMP_Text>();
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(before, out string guid, out long localId);
                Assert.AreEqual(1, EmberWritableFonts.MakePrefabsWritable(ROOT, ROOT + "/Fonts"));
                var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var after = saved.GetComponent<TMP_Text>();
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(after, out string afterGuid, out long afterId);
                Assert.AreEqual(guid, afterGuid);
                Assert.AreEqual(localId, afterId);
                Assert.AreSame(after, saved.GetComponent<TMP_InputField>().textComponent);
                Assert.AreEqual("验收中文", after.text);
                Assert.AreEqual(31, after.fontSize);
                Assert.AreEqual(Color.cyan, after.color);
                Assert.AreEqual(.17f, after.fontSharedMaterial.GetFloat("_OutlineWidth"));
                Assert.IsTrue(after.font.atlasTexture == after.fontSharedMaterial.mainTexture);
                Assert.IsTrue(AssetDatabase.GetAssetPath(after.font).StartsWith(ROOT));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ProjectFontWithSharedFallbackIsIsolatedWithoutOverwritingOriginalOrExistingCopy()
        {
            var shared = Resources.Load<EmberFontSkinCatalog>(EmberFontSkins.DefaultResourcePath).Skins[0].Fonts[0].Font;
            string path = ROOT + "/UserFont.asset";
            Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(shared), path));
            var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            source.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { shared };
            EditorUtility.SetDirty(source); AssetDatabase.SaveAssetIfDirty(source);
            var before = File.ReadAllBytes(path);
            var catalog = ScriptableObject.CreateInstance<EmberFontSkinCatalog>();
            catalog.Slots.Add(new EmberFontSkinCatalog.FontSlot { Id = 1, Name = "Body", EnumName = "Body" });
            catalog.Skins.Add(new EmberFontSkinCatalog.FontSkin { Id = 1, Name = "Test", EnumName = "Test",
                Fonts = { new EmberFontSkinCatalog.FontEntry { SlotId = 1, Font = source } } });
            AssetDatabase.CreateAsset(catalog, ROOT + "/Catalog.asset");
            Assert.Greater(EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"), 0);
            var owned = catalog.Skins[0].Fonts[0].Font;
            Assert.AreNotEqual(source, owned);
            Assert.AreNotEqual(source.material, owned.material);
            Assert.AreNotEqual(source.atlasTexture, owned.atlasTexture);
            Assert.IsTrue(owned.material.mainTexture == owned.atlasTexture);
            Assert.IsTrue(AssetDatabase.GetAssetPath(owned.fallbackFontAssetTable[0]).StartsWith(ROOT + "/Fonts/"));
            Assert.IsTrue(new SerializedObject(owned).FindProperty("m_ClearDynamicDataOnBuild").boolValue);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            var ownedBytes = File.ReadAllBytes(AssetDatabase.GetAssetPath(owned));
            // Reintroducing the source proves that an existing generated destination is reused as-is.
            catalog.Skins[0].Fonts[0].Font = source;
            EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts");
            Assert.AreSame(owned, catalog.Skins[0].Fonts[0].Font);
            CollectionAssert.AreEqual(ownedBytes, File.ReadAllBytes(AssetDatabase.GetAssetPath(owned)));
        }

        [Test]
        public void IndirectSharedDependencyAndCyclesReuseOneCopyPerSource()
        {
            var shared = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Packages/com.ember/SharedAssets/Fonts/NotoSansSymbols2/NotoSansSymbols2-Regular SDF.asset");
            foreach (var name in new[] { "A", "B" })
                Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(shared), ROOT + "/" + name + ".asset"));
            var a = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ROOT + "/A.asset");
            var b = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ROOT + "/B.asset");
            a.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { b };
            b.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { a, shared };
            EditorUtility.SetDirty(a); EditorUtility.SetDirty(b);
            AssetDatabase.SaveAssetIfDirty(a); AssetDatabase.SaveAssetIfDirty(b);
            var aBytes = File.ReadAllBytes(ROOT + "/A.asset"); var bBytes = File.ReadAllBytes(ROOT + "/B.asset");
            var catalog = ScriptableObject.CreateInstance<EmberFontSkinCatalog>();
            catalog.Slots.Add(new EmberFontSkinCatalog.FontSlot { Id = 1, Name = "Body", EnumName = "Body" });
            catalog.Skins.Add(new EmberFontSkinCatalog.FontSkin { Id = 1, Name = "Test", EnumName = "Test",
                Fonts = { new EmberFontSkinCatalog.FontEntry { SlotId = 1, Font = a } } });
            AssetDatabase.CreateAsset(catalog, ROOT + "/Catalog.asset");
            Assert.AreEqual(3, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            var ownedA = catalog.Skins[0].Fonts[0].Font;
            var ownedB = ownedA.fallbackFontAssetTable[0];
            Assert.AreNotEqual(a, ownedA); Assert.AreNotEqual(b, ownedB);
            Assert.AreSame(ownedA, ownedB.fallbackFontAssetTable[0]);
            Assert.AreNotEqual(shared, ownedB.fallbackFontAssetTable[1]);
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            CollectionAssert.AreEqual(aBytes, File.ReadAllBytes(ROOT + "/A.asset"));
            CollectionAssert.AreEqual(bBytes, File.ReadAllBytes(ROOT + "/B.asset"));
        }
    }
}
