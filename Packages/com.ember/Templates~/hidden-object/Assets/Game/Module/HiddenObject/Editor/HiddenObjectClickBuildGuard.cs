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
            if(!HiddenObjectAuthoringWindow.Allowed)return;
            var checkedItems=new HashSet<HiddenObjectItem>();
            foreach(string guid in AssetDatabase.FindAssets("t:HiddenObjectLevel",new[]{"Assets"}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(path);
                if(level==null||level.Catalog==null)continue;
                foreach(string id in level.Pool)
                {
                    var item=level.Catalog.Items.FirstOrDefault(x=>x!=null&&x.Id==id);
                    if(item!=null&&!checkedItems.Add(item))continue;
                    if(item==null||!item.Sprite||!item.VerifyGeometry()||!item.VerifyAssist()||
                        item.ResourceSignature!=HiddenObjectOutlineBaker.Signature(item.Sprite))
                        throw new BuildFailedException($"ClickDataInvalid {path} item/{id} 请检查物品资源与辅助配置并重新烘焙");
                }
            }
        }
    }
}
