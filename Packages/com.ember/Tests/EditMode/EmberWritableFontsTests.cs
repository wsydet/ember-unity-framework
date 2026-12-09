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
        private bool _ownsFixture;

        [SetUp]
        public void SetUp()
        {
            Assert.IsFalse(AssetDatabase.IsValidFolder(ROOT), "不覆盖已有测试目录。");
            AssetDatabase.CreateFolder("Assets", "EmberWritableFontsRegression");
            _ownsFixture = true;
        }

        [TearDown]
        public void TearDown()
        {
            if (_ownsFixture) AssetDatabase.DeleteAsset(ROOT);
            _ownsFixture = false;
        }

        private static TMP_FontAsset Shared => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Packages/com.ember/SharedAssets/Fonts/NotoSansSymbols2/NotoSansSymbols2-Regular SDF.asset");

        private static EmberFontSkinCatalog Catalog(params TMP_FontAsset[] fonts)
        {
            var catalog = ScriptableObject.CreateInstance<EmberFontSkinCatalog>();
            var skin = new EmberFontSkinCatalog.FontSkin { Id = 1, Name = "Test", EnumName = "Test" };
            for (int i = 0; i < fonts.Length; i++)
            {
                catalog.Slots.Add(new EmberFontSkinCatalog.FontSlot { Id = i + 1, Name = "Slot" + i, EnumName = "Slot" + i });
                skin.Fonts.Add(new EmberFontSkinCatalog.FontEntry { SlotId = i + 1, Font = fonts[i] });
            }
            catalog.Skins.Add(skin);
            AssetDatabase.CreateAsset(catalog, ROOT + "/Catalog.asset");
            return catalog;
        }

        private static void Mark(string path, string data)
        {
            AssetImporter.GetAtPath(path).userData = data;
            AssetDatabase.WriteImportSettingsIfDirty(path);
            Assert.AreEqual(data, AssetImporter.GetAtPath(path).userData);
        }

        [Test]
        public void FlatCopiesKeepNamesOverwriteInheritedUserDataAndReuseAcrossSlotsWithoutWrites()
        {
            string sourcePath = ROOT + "/A Font SDF.asset";
            Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(Shared), sourcePath));
            var source = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(sourcePath);
            source.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { Shared };
            EditorUtility.SetDirty(source); AssetDatabase.SaveAssetIfDirty(source);
            Mark(sourcePath, "author metadata");
            var sourceBytes = File.ReadAllBytes(sourcePath);
            var sourceMeta = File.ReadAllBytes(sourcePath + ".meta");
            var catalog = Catalog(source, source, source);
            Assert.AreEqual(2, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            string path = ROOT + "/Fonts/A Font SDF.asset";
            var copy = catalog.Skins[0].Fonts[0].Font;
            Assert.AreEqual(path, AssetDatabase.GetAssetPath(copy));
            Assert.IsTrue(catalog.Skins[0].Fonts.All(e => e.Font == copy));
            Assert.AreEqual("ember-font:" + AssetDatabase.AssetPathToGUID(sourcePath), AssetImporter.GetAtPath(path).userData);
            var files = Directory.GetFiles(ROOT + "/Fonts", "*", SearchOption.AllDirectories)
                .Concat(new[] { ROOT + "/Catalog.asset", ROOT + "/Catalog.asset.meta" }).ToArray();
            var bytes = files.Select(File.ReadAllBytes).ToArray();
            var times = files.Select(File.GetLastWriteTimeUtc).ToArray();
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            for (int i = 0; i < files.Length; i++)
            {
                CollectionAssert.AreEqual(bytes[i], File.ReadAllBytes(files[i]), files[i]);
                Assert.AreEqual(times[i], File.GetLastWriteTimeUtc(files[i]), files[i]);
            }
            CollectionAssert.AreEqual(sourceBytes, File.ReadAllBytes(sourcePath));
            CollectionAssert.AreEqual(sourceMeta, File.ReadAllBytes(sourcePath + ".meta"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OccupiedNamesUseShortGuidAndNeverReuseUnknownAssets(bool blockFallback)
        {
            AssetDatabase.CreateFolder(ROOT, "Fonts");
            string sourcePath = AssetDatabase.GetAssetPath(Shared);
            string guid = AssetDatabase.AssetPathToGUID(sourcePath);
            string preferred = ROOT + "/Fonts/" + Path.GetFileName(sourcePath);
            AssetDatabase.CreateAsset(new Material(Shared.material), preferred);
            string alternate = ROOT + "/Fonts/" + Path.GetFileNameWithoutExtension(sourcePath) + " (" + guid.Substring(0, 8) + ").asset";
            if (blockFallback) AssetDatabase.CreateAsset(new Material(Shared.material), alternate);
            var catalog = Catalog(Shared);
            var before = File.ReadAllBytes(preferred);
            if (blockFallback)
            {
                var error = Assert.Throws<System.InvalidOperationException>(() => EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
                StringAssert.Contains(sourcePath, error.Message);
                StringAssert.Contains(alternate, error.Message);
                StringAssert.Contains(guid, error.Message);
                StringAssert.Contains("未知身份", error.Message);
            }
            else
            {
                EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts");
                Assert.AreEqual(alternate, AssetDatabase.GetAssetPath(catalog.Skins[0].Fonts[0].Font));
            }
            CollectionAssert.AreEqual(before, File.ReadAllBytes(preferred));
        }

        [Test]
        public void DifferentSourcesWithSameNameUseSeparateIdentitiesAndDuplicateLabelsFail()
        {
            foreach (string name in new[] { "A", "B" })
            {
                AssetDatabase.CreateFolder(ROOT, name);
                string path = ROOT + "/" + name + "/Same SDF.asset";
                Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(Shared), path));
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
                font.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { Shared };
                EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font);
            }
            var a = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ROOT + "/A/Same SDF.asset");
            var b = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(ROOT + "/B/Same SDF.asset");
            var catalog = Catalog(a, b);
            Assert.AreEqual(3, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            Assert.AreEqual(ROOT + "/Fonts/Same SDF.asset", AssetDatabase.GetAssetPath(catalog.Skins[0].Fonts[0].Font));
            string bGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(b));
            Assert.AreEqual(ROOT + "/Fonts/Same SDF (" + bGuid.Substring(0, 8) + ").asset", AssetDatabase.GetAssetPath(catalog.Skins[0].Fonts[1].Font));
            string first = AssetDatabase.GetAssetPath(catalog.Skins[0].Fonts[0].Font);
            Assert.IsTrue(AssetDatabase.CopyAsset(first, ROOT + "/Fonts/Duplicate.asset"));
            Mark(ROOT + "/Fonts/Duplicate.asset", AssetImporter.GetAtPath(first).userData);
            StringAssert.Contains("歧义", Assert.Throws<System.InvalidOperationException>(() =>
                EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts")).Message);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CatalogAlreadyReferencingLegacyCopyMovesWithAllReferencesAndSubassetIdentities(bool occupied)
        {
            AssetDatabase.CreateFolder(ROOT, "Fonts");
            string sourcePath = AssetDatabase.GetAssetPath(Shared);
            string sourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);
            AssetDatabase.CreateFolder(ROOT + "/Fonts", sourceGuid);
            string oldPath = ROOT + "/Fonts/" + sourceGuid + "/" + Path.GetFileName(sourcePath);
            Assert.IsTrue(AssetDatabase.CopyAsset(sourcePath, oldPath));
            var copy = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(oldPath);
            copy.material.mainTexture = copy.atlasTexture;
            EditorUtility.SetDirty(copy.material); AssetDatabase.SaveAssetIfDirty(copy.material);
            var catalog = Catalog(copy);
            var root = new GameObject("Legacy", typeof(RectTransform)); root.SetActive(false);
            try
            {
                var text = root.AddComponent<TextMeshProUGUI>(); text.text = ""; text.font = copy; text.fontSharedMaterial = copy.material;
                PrefabUtility.SaveAsPrefabAsset(root, ROOT + "/Legacy.prefab");
            }
            finally { Object.DestroyImmediate(root); }
            string guid = AssetDatabase.AssetPathToGUID(oldPath);
            var identities = AssetDatabase.LoadAllAssetsAtPath(oldPath).Select(UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow).ToArray();
            var sourceBytes = File.ReadAllBytes(sourcePath);
            var prefabBytes = File.ReadAllBytes(ROOT + "/Legacy.prefab");
            string target = ROOT + "/Fonts/" + Path.GetFileName(sourcePath);
            if (occupied)
            {
                AssetDatabase.CreateAsset(new Material(Shared.material), target);
                target = ROOT + "/Fonts/" + Path.GetFileNameWithoutExtension(sourcePath) + " (" + sourceGuid.Substring(0, 8) + ").asset";
            }
            Assert.AreEqual(1, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            Assert.AreEqual(target, AssetDatabase.GUIDToAssetPath(guid));
            Assert.IsFalse(AssetDatabase.IsValidFolder(ROOT + "/Fonts/" + sourceGuid));
            CollectionAssert.AreEqual(identities, AssetDatabase.LoadAllAssetsAtPath(target).Select(UnityEditor.GlobalObjectId.GetGlobalObjectIdSlow).ToArray());
            CollectionAssert.AreEqual(prefabBytes, File.ReadAllBytes(ROOT + "/Legacy.prefab"));
            Assert.AreEqual(copy, AssetDatabase.LoadAssetAtPath<GameObject>(ROOT + "/Legacy.prefab").GetComponent<TMP_Text>().font);
            Assert.AreEqual(copy, catalog.Skins[0].Fonts[0].Font);
            var meta = File.ReadAllBytes(target + ".meta"); var time = File.GetLastWriteTimeUtc(target + ".meta");
            var copyBytes = File.ReadAllBytes(target); var copyTime = File.GetLastWriteTimeUtc(target);
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            Assert.AreEqual(0, EmberWritableFonts.MakePrefabsWritable(ROOT, ROOT + "/Fonts"));
            CollectionAssert.AreEqual(meta, File.ReadAllBytes(target + ".meta"));
            Assert.AreEqual(time, File.GetLastWriteTimeUtc(target + ".meta"));
            CollectionAssert.AreEqual(copyBytes, File.ReadAllBytes(target));
            Assert.AreEqual(copyTime, File.GetLastWriteTimeUtc(target));
            CollectionAssert.AreEqual(sourceBytes, File.ReadAllBytes(sourcePath));
        }

        [Test]
        public void OrdinaryOutputFontIsUntouchedAndUnverifiableLegacyIsReportedForManualWork()
        {
            AssetDatabase.CreateFolder(ROOT, "Fonts");
            string path = ROOT + "/Fonts/User.asset";
            Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(Shared), path));
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            var catalog = Catalog(font);
            var meta = File.ReadAllBytes(path + ".meta");
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            CollectionAssert.AreEqual(meta, File.ReadAllBytes(path + ".meta"));
            string unknown = "11111111111111111111111111111111";
            AssetDatabase.CreateFolder(ROOT + "/Fonts", unknown);
            Assert.IsEmpty(AssetDatabase.MoveAsset(path, ROOT + "/Fonts/" + unknown + "/User.asset"));
            StringAssert.Contains("人工处理", Assert.Throws<System.InvalidOperationException>(() =>
                EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts")).Message);
        }

        [Test]
        public void UnknownFontAtPreferredNameIsNotReusedAndIdentitySurvivesNamedImport()
        {
            AssetDatabase.CreateFolder(ROOT, "Fonts");
            string preferred = ROOT + "/Fonts/" + Path.GetFileName(AssetDatabase.GetAssetPath(Shared));
            Assert.IsTrue(AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(Shared), preferred));
            Mark(preferred, "user-owned");
            var unknown = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(preferred);
            var bytes = File.ReadAllBytes(preferred); var meta = File.ReadAllBytes(preferred + ".meta");
            var catalog = Catalog(Shared);
            Assert.AreEqual(1, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            var copy = catalog.Skins[0].Fonts[0].Font;
            Assert.AreNotEqual(unknown, copy);
            string path = AssetDatabase.GetAssetPath(copy);
            string identity = AssetImporter.GetAtPath(path).userData;
            StringAssert.StartsWith("ember-font:", identity);
            // 仅对夹具副本请求一次具名导入，验证真实导入流程不会覆盖身份。
            AssetDatabase.ImportAsset(path);
            Assert.AreEqual(identity, AssetImporter.GetAtPath(path).userData);
            StringAssert.Contains(identity, File.ReadAllText(path + ".meta"));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(preferred));
            CollectionAssert.AreEqual(meta, File.ReadAllBytes(preferred + ".meta"));
            Mark(path, "ember-font:invalid");
            StringAssert.Contains("人工处理", Assert.Throws<System.InvalidOperationException>(() =>
                EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts")).Message);
        }

        [Test]
        public void LegacyCopyAndSourceShareOneCopyAndNonemptyLegacyDirectoryIsKept()
        {
            AssetDatabase.CreateFolder(ROOT, "Fonts");
            string sourcePath = AssetDatabase.GetAssetPath(Shared);
            string guid = AssetDatabase.AssetPathToGUID(sourcePath);
            string folder = ROOT + "/Fonts/" + guid;
            AssetDatabase.CreateFolder(ROOT + "/Fonts", guid);
            string path = folder + "/" + Path.GetFileName(sourcePath);
            Assert.IsTrue(AssetDatabase.CopyAsset(sourcePath, path));
            File.WriteAllText(folder + "/keep.txt", "user-owned"); AssetDatabase.Refresh();
            var copy = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            var catalog = Catalog(copy, Shared);
            Assert.AreEqual(1, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            Assert.AreEqual(copy, catalog.Skins[0].Fonts[0].Font);
            Assert.AreEqual(copy, catalog.Skins[0].Fonts[1].Font);
            Assert.IsTrue(AssetDatabase.IsValidFolder(folder));
            Assert.AreEqual("user-owned", File.ReadAllText(folder + "/keep.txt"));
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
        }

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
            a.fontWeightTable[4].regularTypeface = b;
            a.fontWeightTable[7].italicTypeface = shared;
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
            Assert.AreEqual(ownedB, ownedA.fontWeightTable[4].regularTypeface);
            Assert.AreEqual(ownedB.fallbackFontAssetTable[1], ownedA.fontWeightTable[7].italicTypeface);
            Assert.AreEqual(0, EmberWritableFonts.EnsureProjectFonts(catalog, ROOT + "/Fonts"));
            CollectionAssert.AreEqual(aBytes, File.ReadAllBytes(ROOT + "/A.asset"));
            CollectionAssert.AreEqual(bBytes, File.ReadAllBytes(ROOT + "/B.asset"));
        }
    }
}
