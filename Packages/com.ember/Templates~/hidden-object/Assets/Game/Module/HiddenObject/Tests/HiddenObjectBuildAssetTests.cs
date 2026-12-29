using System;
using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectBuildAssetTests
    {
        #region 内部参数
        private string _root;
        private Sprite[] _icons;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Save(string path)
        {
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssetIfDirty(main);
            AssetDatabase.ImportAsset(path);
        }

        private static HiddenObjectCatalog Catalog(string name, Sprite fallback, Sprite property = null, Sprite example = null)
        {
            var catalog = ScriptableObject.CreateInstance<HiddenObjectCatalog>();
            catalog.name = name;
            catalog.Configure(new[]
            {
                new HiddenObjectItem("target", "Target", fallback, null, null),
                new HiddenObjectItem("example", "Example", example, null, null)
            }, Array.Empty<string>());
            catalog.MigrateLegacyProperties();
            if (property)
                catalog.RegisterProperty(new HiddenObjectTagDefinition("color", "Color", icon: property,
                    exampleItemIds: example ? new[] { "example" } : Array.Empty<string>()));
            return catalog;
        }

        private static HiddenObjectLevel Level(string id, HiddenObjectCatalog catalog, Sprite icon, bool fallback = false)
        {
            var level = ScriptableObject.CreateInstance<HiddenObjectLevel>();
            level.name = id;
            var direct = new HiddenObjectTask("direct", "Direct", 1, HiddenObjectPlan.ItemCondition("target"));
            direct.ConfigurePresentation(icon, true);
            var specified = new HiddenObjectTask("specified", "Specified", 1, HiddenObjectPlan.ItemCondition("target"));
            specified.ConfigurePresentation(null, true);
            level.Configure(id, id, catalog, new[] { "target" }, fallback ? new[] { direct, specified } : new[] { direct },
                HiddenObjectQueueMode.Refill, 1, 4, level.Region, 1);
            return level;
        }

        private void AssertIcons(int[] expected, params string[] roots)
        {
            var collected = HiddenObjectPropertyBuildGuard.CollectForBuild(roots);
            CollectionAssert.AreEquivalent(expected.Select(i => _icons[i]), collected.Where(icon => _icons.Contains(icon)));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void SetUp()
        {
            _root = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "HiddenObjectBuild-" + Guid.NewGuid().ToString("N")));
            Assert.IsNotEmpty(_root);
            AssetDatabase.CreateFolder(_root, "Resources");
            AssetDatabase.CreateFolder(_root, "Editor");
            var texture = new Texture2D(16, 2);
            string path = _root + "/icons.asset";
            AssetDatabase.CreateAsset(texture, path);
            for (int i = 0; i < 8; i++)
            {
                var icon = Sprite.Create(texture, new Rect(2 * i, 0, 2, 2), Vector2.zero);
                icon.name = "icon-" + i;
                AssetDatabase.AddObjectToAsset(icon, path);
            }
            Save(path);
            _icons = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().OrderBy(i => i.name).ToArray();
            Assert.AreEqual(8, _icons.Length);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_root)) Assert.IsTrue(AssetDatabase.DeleteAsset(_root));
        }

        [Test]
        public void SingleLevelUsesItsCatalogDependencyAndExcludesEditorAndUnreferencedLevels()
        {
            var catalog = Catalog("library", _icons[0], _icons[1], _icons[2]);
            AssetDatabase.CreateAsset(catalog, _root + "/library.asset");
            string path = _root + "/single.asset";
            string editor = _root + "/Editor/ignored.asset";
            AssetDatabase.CreateAsset(Level("single", catalog, _icons[3], true), path);
            AssetDatabase.CreateAsset(Level("excluded", catalog, _icons[4]), _root + "/excluded.asset");
            AssetDatabase.CreateAsset(Level("editor", catalog, _icons[5]), editor);
            AssertIcons(new[] { 0, 1, 2, 3 }, path, editor);
        }

        [Test]
        public void ClickGuardValidatesSublevelsEvenWhenMainLevelHasAnEmptyPool()
        {
            string path = _root + "/click.asset";
            var main = ScriptableObject.CreateInstance<HiddenObjectLevel>();
            AssetDatabase.CreateAsset(main, path);
            var catalog = Catalog("library", _icons[0]);
            AssetDatabase.AddObjectToAsset(catalog, path);
            AssetDatabase.AddObjectToAsset(Level("unbaked", catalog, _icons[1]), path);
            Save(path);
            var error = Assert.Throws<BuildFailedException>(() => HiddenObjectClickBuildGuard.Validate(new[] { path }));
            StringAssert.Contains("level/unbaked item/target", error.Message);
        }

        [Test]
        public void ResourcesFileWithUnrelatedMainAssetCollectsAllLevelsAndCatalogs()
        {
            string path = _root + "/Resources/compound.asset";
            AssetDatabase.CreateAsset(new Texture2D(2, 2), path);
            var shared = Catalog("shared", _icons[0]);
            var other = Catalog("other", _icons[1], _icons[2], _icons[3]);
            var standalone = Catalog("standalone", _icons[7], _icons[4]);
            AssetDatabase.AddObjectToAsset(shared, path);
            AssetDatabase.AddObjectToAsset(other, path);
            AssetDatabase.AddObjectToAsset(standalone, path);
            AssetDatabase.AddObjectToAsset(Level("first", shared, _icons[5]), path);
            AssetDatabase.AddObjectToAsset(Level("second", shared, _icons[6]), path);
            AssetDatabase.AddObjectToAsset(Level("third", other, _icons[5], true), path);
            Save(path);
            Assert.IsInstanceOf<Texture2D>(AssetDatabase.LoadMainAssetAtPath(path));
            AssertIcons(new[] { 1, 2, 3, 4, 5, 6 });
        }
        #endregion
    }
}
