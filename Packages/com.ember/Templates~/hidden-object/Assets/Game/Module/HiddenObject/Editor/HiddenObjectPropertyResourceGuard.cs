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

            var sprites = new HashSet<Sprite>();
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                .Concat(AssetDatabase.FindAssets("t:HiddenObjectLevel t:HiddenObjectCatalog t:HiddenObjectChapters", new[] { "Assets" })
                    .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("/Resources/") && !p.Contains("/Editor/")));
            var dependencies = new HashSet<string>(AssetDatabase.GetDependencies(roots.ToArray(), true));
            foreach (var path in AssetDatabase.FindAssets("t:HiddenObjectCatalog t:HiddenObjectLevel", new[] { "Assets" })
                         .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, System.StringComparer.Ordinal))
            {
                if (!dependencies.Contains(path) || path.Contains("/Editor/")) continue;
                var level = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(path);
                var catalog = level ? level.Catalog : AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(path);
                if (catalog) Collect(sprites, catalog, level);
            }
            if (sprites.Count == 0) return;
            var root = new GameObject("HiddenObjectPropertyIndex");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<HiddenObjectPropertyIndex>().Bake(sprites.ToArray());
        }

        internal static void Collect(HashSet<Sprite> sprites, HiddenObjectCatalog catalog, HiddenObjectLevel level)
        {
            var examples = new HashSet<string>();
            foreach (var property in catalog.Properties)
            {
                if (property.Icon) sprites.Add(property.Icon);
                examples.UnionWith(property.ExampleItemIds);
            }
            if (level)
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
