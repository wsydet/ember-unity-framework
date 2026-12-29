using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Game.HiddenObject.Editor
{
    internal sealed class HiddenObjectClickBuildGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder=>0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (!HiddenObjectAuthoringWindow.Allowed) return;
            Validate(AssetDatabase.FindAssets("t:HiddenObjectLevel", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath));
        }

        internal static void Validate(IEnumerable<string> paths)
        {
            var checkedItems = new HashSet<HiddenObjectItem>();
            foreach (var path in paths.Distinct())
            foreach (var level in AssetDatabase.LoadAllAssetsAtPath(path).OfType<HiddenObjectLevel>())
            {
                if (!level.Catalog) continue;
                foreach (string id in level.Pool)
                {
                    var item = level.Catalog.Items.FirstOrDefault(x => x != null && x.Id == id);
                    if (item != null && !checkedItems.Add(item)) continue;
                    if (item == null || !item.Sprite || !item.VerifyGeometry() || !item.VerifyAssist() ||
                        item.ResourceSignature != HiddenObjectOutlineBaker.Signature(item.Sprite))
                        throw new BuildFailedException($"ClickDataInvalid {path} level/{level.Id} item/{id} 请检查物品资源与辅助配置并重新烘焙");
                }
            }
        }
    }
}
