using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    /// <summary>具名样例迁移；先构造并校验副本，不自动在导入/重载写入。</summary>
    internal static class HiddenObjectDistributionMigration
    {
        private static string[] Tags(Ember.Basic.LitJson.JsonData item)=>new[]{(string)item["color"],"shape/"+(string)item["shape"],(string)item["function"]};
        private static void Categories(HiddenObjectCatalog catalog,Ember.Basic.LitJson.JsonData metadata)
        {
            if(catalog.PropertySchema!=0)throw new InvalidOperationException("新版属性目录不执行旧分类覆盖；请用属性管理器显式维护，原元数据保留");
            var colors=new HashSet<string>(new[]{"red","blue","yellow","green","purple","teal"},StringComparer.Ordinal);var shapes=new HashSet<string>(new[]{"round","star","gem"},StringComparer.Ordinal);var functions=new HashSet<string>(new[]{"leaf","tool","cup","book"},StringComparer.Ordinal);
            foreach(Ember.Basic.LitJson.JsonData item in metadata){colors.Add((string)item["color"]);shapes.Add("shape/"+(string)item["shape"]);functions.Add((string)item["function"]);}
            catalog.ConfigureTagCategories(catalog.Tags.Select(tag=>new HiddenObjectTagDefinition(tag,colors.Contains(tag)?HiddenObjectTagCategory.Color:shapes.Contains(tag)?HiddenObjectTagCategory.Shape:functions.Contains(tag)?HiddenObjectTagCategory.Function:HiddenObjectTagCategory.Other)).ToArray());
        }
        internal static string ApplyMetadata()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("hidden-object身份/编辑状态无效");
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");if(EditorUtility.IsDirty(source))throw new InvalidOperationException("源目录有未保存内存修改");
            if(source.PropertySchema!=0)throw new InvalidOperationException("新版属性目录不执行旧样例标签迁移，源资产未修改");
            var clone=UnityEngine.Object.Instantiate(source);clone.name=source.name;
            try
            {
                var metadata=Ember.Basic.LitJson.JsonMapper.ToObject(System.IO.File.ReadAllText("Assets/GameResource/HiddenObject/ArtSource/distribution-items.json"));
                using(var so=new SerializedObject(clone))foreach(Ember.Basic.LitJson.JsonData data in metadata)
                {
                    int index=clone.Items.ToList().FindIndex(i=>i.Id==(string)data["id"]);if(index<0)throw new InvalidOperationException("样例物品缺失");var tags=Tags(data);var property=so.FindProperty("_items").GetArrayElementAtIndex(index).FindPropertyRelative("_tags");property.arraySize=tags.Length;for(int i=0;i<tags.Length;i++)property.GetArrayElementAtIndex(i).stringValue=tags[i];so.ApplyModifiedPropertiesWithoutUndo();
                }
                clone.Configure(clone.Items.ToArray(),clone.Items.SelectMany(i=>i.Tags).Distinct(StringComparer.Ordinal).ToArray());Categories(clone,metadata);Undo.RegisterCompleteObjectUndo(source,"修正中性样例显式颜色/形状/功能标签");EditorUtility.CopySerialized(clone,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssetIfDirty(source);return "Updated only explicit neutral sample tag metadata; Sprite geometry and existing task conditions preserved";
            }
            finally{UnityEngine.Object.DestroyImmediate(clone);}
        }
        #region 外部方法
        internal static string Apply()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("hidden-object身份/编辑状态无效");
            const string root="Assets/GameResource/Resources/Config/HiddenObject/";
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>(root+"Catalog.asset");
            if(source.PropertySchema!=0)throw new InvalidOperationException("新版属性目录不执行旧分布样例重建，未修改资产或Importer");
            var levels=new[]{"c01-l01","c01-l02","c02-l01"}.Select(id=>AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(root+id+".asset")).ToArray();
            if(EditorUtility.IsDirty(source)||levels.Any(EditorUtility.IsDirty))throw new InvalidOperationException("源资产有未保存内存修改，拒绝覆盖");
            var catalog=UnityEngine.Object.Instantiate(source);catalog.name=source.name;var copies=levels.Select(UnityEngine.Object.Instantiate).ToArray();for(int i=0;i<copies.Length;i++)copies[i].name=levels[i].name;
            try
            {
                var items=catalog.Items.ToList();
                string Group(string id)=>id.Contains("disc")||id.Contains("button")?"disc":id.Contains("star")?"star":id.Contains("leaf")?"leaf":id.Contains("key")?"key":id.Contains("mug")?"cup":id.Contains("book")?"book":"gem";
                foreach(var item in items)
                {
                    var group=Group(item.Id);var sizeClass=group=="disc"?HiddenObjectSizeClass.Small:group=="book"||group=="gem"?HiddenObjectSizeClass.Large:HiddenObjectSizeClass.Medium;
                    float size=group=="disc"?1.0f:group=="star"?1.65f:group=="leaf"?1.20f:group=="key"?1.20f:group=="cup"?1.10f:group=="book"?1.20f:1.45f;
                    item.ConfigureAppearance(size,sizeClass,new Vector2(.98f,1.15f),group=="disc"?0:new[]{"leaf","key","cup"}.Contains(group)?15:40,new[]{group});
                }
                var json=Ember.Basic.LitJson.JsonMapper.ToObject(System.IO.File.ReadAllText("Assets/GameResource/HiddenObject/ArtSource/distribution-items.json"));
                int index=0;
                foreach(Ember.Basic.LitJson.JsonData data in json)
                {
                    string id=(string)data["id"],path="Assets/GameResource/HiddenObject/Sprites/"+id+".png";
                    var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                    if(importer==null)throw new InvalidOperationException("缺少导入Sprite："+path);
                    importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;importer.spritePixelsPerUnit=128;importer.mipmapEnabled=false;importer.alphaIsTransparency=true;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.filterMode=FilterMode.Bilinear;
                    var options=new TextureImporterSettings();importer.ReadTextureSettings(options);options.spriteMeshType=SpriteMeshType.FullRect;
                    if(id.Contains("hammer")){options.spriteAlignment=(int)SpriteAlignment.Custom;options.spritePivot=new Vector2(.32f,.46f);}importer.SetTextureSettings(options);importer.SaveAndReimport();
                    var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);var item=new HiddenObjectItem(id,(string)data["title"],sprite,Tags(data),Array.Empty<Vector2>());
                    string shape=(string)data["shape"];var sizeClass=index%3==0?HiddenObjectSizeClass.Small:index%3==1?HiddenObjectSizeClass.Medium:HiddenObjectSizeClass.Large;
                    float size=shape=="token"?1.0f:shape=="notch"?1.30f:shape=="key"?1.30f:shape=="hammer"?1.30f:shape=="ring"?1.45f:shape=="flask"?1.15f:sizeClass==HiddenObjectSizeClass.Small?1.15f:sizeClass==HiddenObjectSizeClass.Medium?1.20f:1.45f;
                    if(shape=="ring")sizeClass=HiddenObjectSizeClass.Large;if(shape=="flask"||shape=="hammer")sizeClass=HiddenObjectSizeClass.Small;if(shape=="notch"||shape=="key")sizeClass=HiddenObjectSizeClass.Medium;if(shape=="token"){sizeClass=HiddenObjectSizeClass.Small;}
                    item.ConfigureAppearance(size,sizeClass,new Vector2(.98f,1.15f),shape=="token"?0:new[]{"notch","key","flask","cup"}.Contains(shape)?15:40,new[]{(string)data["group"]});
                    int old=items.FindIndex(i=>i.Id==id);if(old>=0)items[old]=item;else items.Add(item);index++;
                }
                foreach(var item in items)HiddenObjectOutlineBaker.Bake(item);
                catalog.Configure(items.ToArray(),items.SelectMany(i=>i.Tags).Distinct(StringComparer.Ordinal).ToArray());
                Categories(catalog,json);
                for(int i=0;i<copies.Length;i++)
                {
                    copies[i].ConfigureDifficulty((HiddenObjectDifficulty)i);
                    using var so=new SerializedObject(copies[i]);so.FindProperty("_catalog").objectReferenceValue=catalog;
                    var pool=so.FindProperty("_pool");pool.arraySize=items.Count;for(int k=0;k<items.Count;k++)pool.GetArrayElementAtIndex(k).stringValue=items[k].Id;
                    // Explicit sample calibration; all three retain the same 5.5 unit field height.
                    float width=i==0?60:i==1?75:95;so.FindProperty("_region").rectValue=new Rect(-width*.5f,-2.75f,width,5.5f);so.ApplyModifiedPropertiesWithoutUndo();
                }
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[]{source,levels[0],levels[1],levels[2]},"迁移寻物自然分布样例");
                EditorUtility.CopySerialized(catalog,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssetIfDirty(source);
                for(int i=0;i<levels.Length;i++){using(var so=new SerializedObject(copies[i])){so.FindProperty("_catalog").objectReferenceValue=source;so.ApplyModifiedPropertiesWithoutUndo();}EditorUtility.CopySerialized(copies[i],levels[i]);EditorUtility.SetDirty(levels[i]);AssetDatabase.SaveAssetIfDirty(levels[i]);}
                return "Migrated neutral items and 3 levels; stable IDs/GUIDs/chapters/tasks preserved";
            }
            finally{UnityEngine.Object.DestroyImmediate(catalog);foreach(var copy in copies)UnityEngine.Object.DestroyImmediate(copy);}
        }
        #endregion
    }
}
