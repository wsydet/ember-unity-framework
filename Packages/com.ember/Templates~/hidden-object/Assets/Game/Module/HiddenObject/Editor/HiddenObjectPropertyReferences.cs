using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;

namespace Game.HiddenObject.Editor
{
    internal sealed class HiddenObjectPropertyReferences
    {
        internal readonly struct Use
        {
            internal readonly string PropertyId,Location;
            internal readonly UnityEngine.Object Owner;
            internal Use(string property,string location,UnityEngine.Object owner){PropertyId=property;Location=location;Owner=owner;}
        }
        private readonly List<Use> _uses=new();
        private readonly List<Use> _groupUses=new();
        internal IReadOnlyList<Use> For(string property)=>_uses.Where(u=>u.PropertyId==property).ToArray();
        internal IReadOnlyList<Use> GroupFor(string group)=>_groupUses.Where(u=>u.PropertyId==group).ToArray();
        internal static HiddenObjectPropertyReferences Build(HiddenObjectCatalog source,HiddenObjectCatalog draft,HiddenObjectLevel sourceLevel,IEnumerable<HiddenObjectLevel> drafts,IEnumerable<HiddenObjectCatalog> catalogDrafts=null)
        {
            var result=new HiddenObjectPropertyReferences();
            void ScanCatalog(HiddenObjectCatalog catalog,string context,UnityEngine.Object owner)
            {
                foreach(var item in catalog.Items)foreach(string property in item.PropertyIds)result._uses.Add(new(property,context+" / "+item.Title+" ("+item.Id+")",owner));
                foreach(var definition in catalog.Properties)if(definition.GroupId.Length>0)result._groupUses.Add(new(definition.GroupId,context+" / 属性 "+definition.DisplayName+" ("+definition.Id+")",owner));
            }
            foreach(var catalog in new[]{source,draft}.Concat(catalogDrafts??Array.Empty<HiddenObjectCatalog>()).Where(c=>c!=null).Distinct())
                ScanCatalog(catalog,ReferenceEquals(catalog,source)?"物品源":"物品草稿",catalog);
            string catalogPath=AssetDatabase.GetAssetPath(source);
            if(!string.IsNullOrEmpty(catalogPath))
            {
                var loadedCatalog=UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(catalogPath);
                try
                {
                    // Detached disk copies have no persistent identity. Never guess by name or array order.
                    var catalogs=loadedCatalog.OfType<HiddenObjectCatalog>().ToArray();
                    var sources=AssetDatabase.LoadAllAssetsAtPath(catalogPath).OfType<HiddenObjectCatalog>().ToArray();
                    if(catalogs.Length!=1 || sources.Length!=1 || sources[0]!=source)
                        throw new InvalidOperationException("无法唯一定位磁盘物品库，已阻止删除："+catalogPath);
                    ScanCatalog(catalogs[0],"物品库磁盘",source);
                }
                finally{foreach(var obj in loadedCatalog)if(obj!=null&&!EditorUtility.IsPersistent(obj))UnityEngine.Object.DestroyImmediate(obj);}
            }
            var ids=AssetDatabase.FindAssets("t:HiddenObjectLevel").Distinct();
            int levelCount=0;
            int nodes=0;
            void Scan(HiddenObjectLevel level,string context,UnityEngine.Object owner)
            {
                foreach(var task in level.Tasks)
                {
                    if(task?.Condition==null)continue;nodes+=task.Condition.Nodes.Count;if(nodes>32768)throw new InvalidOperationException("属性引用索引超过32768节点预算；删除已阻止。");
                    foreach(var node in task.Condition.Nodes)
                    {if(node==null||node.Kind!="tag")continue;foreach(var p in node.Parameters)if(p!=null&&p.Name=="id")result._uses.Add(new(p.Text,context+" / "+level.Id+" / 任务 "+task.Id,owner));}
                }
            }
            foreach(string guid in ids)
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                var levels=AssetDatabase.LoadAllAssetsAtPath(path).OfType<HiddenObjectLevel>().ToArray();
                foreach(var level in levels)
                    if(level.Catalog==source)Scan(level,"关卡源内存",level);
                var loaded=UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path);
                try
                {
                    var disks=loaded.OfType<HiddenObjectLevel>().ToArray();
                    if(disks.Length==0)throw new InvalidOperationException("关卡磁盘引用索引不可读："+path);
                    levelCount+=Math.Max(levels.Length,disks.Length);
                    if(levelCount>1024)throw new InvalidOperationException("属性引用索引超过1024关卡预算；删除已阻止，不能猜作无引用。");
                    var localCatalog=path==catalogPath ? loaded.OfType<HiddenObjectCatalog>().Single() : null;
                    foreach(var disk in disks)
                        if(disk.Catalog==source || (localCatalog!=null && disk.Catalog==localCatalog))
                            Scan(disk,"关卡磁盘 "+path,levels.Length==1 ? levels[0] : AssetDatabase.LoadMainAssetAtPath(path));
                }
                finally{foreach(var obj in loaded)if(obj!=null&&!EditorUtility.IsPersistent(obj))UnityEngine.Object.DestroyImmediate(obj);}
            }
            foreach(var level in drafts.Where(l=>l!=null).Distinct())Scan(level,"制作草稿",level);
            return result;
        }
    }
}
