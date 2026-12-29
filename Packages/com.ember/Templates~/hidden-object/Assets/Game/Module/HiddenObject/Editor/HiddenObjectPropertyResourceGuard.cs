using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.HiddenObject.Editor
{
    [InitializeOnLoad]
    internal static class HiddenObjectPropertyResourceGuard
    {
        static HiddenObjectPropertyResourceGuard()
        {
            HiddenObjectPropertyResources.SignatureProvider=sprite=>
            {
                string path=AssetDatabase.GetAssetPath(sprite);
                if(string.IsNullOrEmpty(path))return HiddenObjectPropertyResources.NativeSignature(sprite);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long local);
                return guid+":"+local.ToString(CultureInfo.InvariantCulture)+":"+AssetDatabase.GetAssetDependencyHash(path)+":"+HiddenObjectPropertyResources.NativeSignature(sprite);
            };
        }
    }

    internal sealed class HiddenObjectPropertyBuildGuard : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || !BuildPipeline.isBuildingPlayer || !HiddenObjectAuthoringWindow.Allowed ||
                scene.path != EmberBuildSceneRegistry.ResolveBootstrap()) return;

            var sprites = CollectForBuild(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path));
            if (sprites.Count == 0) return;
            var root = new GameObject("HiddenObjectPropertyIndex");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<HiddenObjectPropertyIndex>().Bake(sprites.ToArray());
        }

        internal static HashSet<Sprite> CollectForBuild(IEnumerable<string> scenePaths)
        {
            // The search returns files, not individual objects. Keep chapter roots for
            // dependencies and inspect every level and catalog at each included path.
            var paths = AssetDatabase.FindAssets("t:HiddenObjectLevel t:HiddenObjectCatalog t:HiddenObjectChapters", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("/Editor/")).Distinct().ToArray();
            var roots = scenePaths.Concat(paths.Where(p => p.Contains("/Resources/"))).Distinct().ToArray();
            var dependencies = new HashSet<string>(AssetDatabase.GetDependencies(roots, true));
            var assets = paths.Where(dependencies.Contains).OrderBy(p => p, System.StringComparer.Ordinal)
                .SelectMany(AssetDatabase.LoadAllAssetsAtPath).ToArray();
            // Resolve fallback IDs in the owning catalog, even when unrelated
            // catalogs in the same file use identical item IDs.
            var levels = assets.OfType<HiddenObjectLevel>().Where(l => l.Catalog).ToLookup(l => l.Catalog);
            var catalogs = assets.OfType<HiddenObjectCatalog>().Concat(levels.Select(g => g.Key)).Distinct();
            var sprites = new HashSet<Sprite>();
            foreach (var catalog in catalogs) Collect(sprites, catalog, levels[catalog]);
            return sprites;
        }

        internal static void Collect(HashSet<Sprite> sprites, HiddenObjectCatalog catalog, HiddenObjectLevel level)
            => Collect(sprites, catalog, level ? new[] { level } : System.Array.Empty<HiddenObjectLevel>());

        private static void Collect(HashSet<Sprite> sprites, HiddenObjectCatalog catalog, IEnumerable<HiddenObjectLevel> levels)
        {
            var examples = new HashSet<string>();
            foreach (var property in catalog.Properties)
            {
                if (property.Icon) sprites.Add(property.Icon);
                examples.UnionWith(property.ExampleItemIds);
            }
            foreach (var level in levels)
                foreach (var task in level.Tasks)
                {
                    if (task.Icon) sprites.Add(task.Icon);
                    else if (task.ShowSpecifiedItemIcon && task.Condition?.Nodes.Count == 1)
                    {
                        var node = task.Condition.Nodes[0];
                        if (node.Kind == "item")
                            examples.Add(node.Parameters.Single(p => p.Name == "id").Text);
                    }
                }
            foreach (var item in catalog.Items)
                if (examples.Contains(item.Id) && item.Sprite) sprites.Add(item.Sprite);
        }
    }
}
