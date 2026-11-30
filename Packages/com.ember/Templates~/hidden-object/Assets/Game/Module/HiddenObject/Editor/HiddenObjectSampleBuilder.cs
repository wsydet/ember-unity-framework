using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.Core.Fsm;
using Game.Module;
using Game.SceneFlow;
using Ember.Camera;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Game.HiddenObject.Editor
{
    /// <summary>具名示例制作入口；只创建缺失资产，不在域重载自动运行。</summary>
    public static class HiddenObjectSampleBuilder
    {
        #region 内部参数
        private const string CONFIG = "Assets/GameResource/Resources/Config/HiddenObject/";
        private const string ART = "Assets/GameResource/HiddenObject/";
        [Serializable] private sealed class ArtData { public ArtItem[] items; }
        [Serializable] private sealed class ArtItem { public string id; public string title; public string[] tags; public float[][] outline; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static T Create<T>(string path) where T : ScriptableObject
        {
            if (File.Exists(path)) throw new InvalidOperationException("不覆盖已有资源：" + path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)); var asset = ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset, path); return asset;
        }
        private static void Save(UnityEngine.Object asset) { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset); }
        private static EmberConditionExpression Composite(string kind, string a, string b, bool exclude = false)
        {
            var nodes = new List<EmberConditionNode> { new("root", kind, null, "a", exclude ? "not-b" : "b"),
                new("a", "tag", new[] {new EmberConditionParameter("id", EmberConditionValueKind.Text, text:a)}),
                new("b", "tag", new[] {new EmberConditionParameter("id", EmberConditionValueKind.Text, text:b)}) };
            if (exclude) nodes.Add(new EmberConditionNode("not-b", "not", null, "b"));
            return new EmberConditionExpression("root", nodes.ToArray());
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static object CreateConfiguration()
        {
            if (!HiddenObjectAuthoringWindow.Allowed) throw new InvalidOperationException("hidden-object身份/模块门禁未满足");
            if (File.Exists(CONFIG + "Chapters.asset")) throw new InvalidOperationException("示例已存在；检查或使用制作中心修改，不重复生成");
            AssetDatabase.Refresh();
            var json = Ember.Basic.LitJson.JsonMapper.ToObject(File.ReadAllText(ART + "ArtSource/items.json"));
            var items = new List<HiddenObjectItem>();
            foreach (Ember.Basic.LitJson.JsonData entry in json)
            {
                string id = (string)entry["id"]; string path = ART + "Sprites/" + id + ".png";
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite; importer.spriteImportMode = SpriteImportMode.Single; importer.spritePixelsPerUnit = 128;
                importer.alphaIsTransparency = true; importer.mipmapEnabled = false; importer.textureCompression = TextureImporterCompression.Uncompressed;
                var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings); settings.spriteMeshType = SpriteMeshType.FullRect; importer.SetTextureSettings(settings); importer.SaveAndReimport();
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path); var vertices = new List<Vector2>(); var tags = new List<string>();
                foreach (Ember.Basic.LitJson.JsonData p in entry["outline"]) vertices.Add(new Vector2(Convert.ToSingle((double)p[0]), Convert.ToSingle((double)p[1])));
                foreach (Ember.Basic.LitJson.JsonData tag in entry["tags"]) tags.Add((string)tag);
                items.Add(new HiddenObjectItem(id, (string)entry["title"], sprite, tags.ToArray(), vertices.ToArray()));
            }
            var catalog = Create<HiddenObjectCatalog>(CONFIG + "Catalog.asset"); catalog.Configure(items.ToArray(), items.SelectMany(i => i.Tags).Distinct(StringComparer.Ordinal).ToArray()); Save(catalog);
            string[] pool = items.Select(i => i.Id).ToArray();
            var first = Create<HiddenObjectLevel>(CONFIG + "c01-l01.asset");
            first.Configure("c01-l01", "初次寻找", catalog, pool, new[] {
                new HiddenObjectTask("first-key", "寻找金钥匙", 1, HiddenObjectPlan.ItemCondition("gold-key")),
                new HiddenObjectTask("first-blue", "寻找蓝圆片", 2, HiddenObjectPlan.ItemCondition("blue-disc")),
                new HiddenObjectTask("first-leaf", "寻找绿叶片", 2, HiddenObjectPlan.ItemCondition("mint-leaf")) }, HiddenObjectQueueMode.Refill, 1, 60, new Rect(-30,-2.75f,60,5.5f), 1101, true);
            var second = Create<HiddenObjectLevel>(CONFIG + "c01-l02.asset");
            second.Configure("c01-l02", "一起找", catalog, pool, new[] {
                new HiddenObjectTask("red", "红色物品", 2, HiddenObjectPlan.TagCondition("red")),
                new HiddenObjectTask("round", "圆形物品", 2, HiddenObjectPlan.TagCondition("round")),
                new HiddenObjectTask("key", "金钥匙", 1, HiddenObjectPlan.ItemCondition("gold-key")),
                new HiddenObjectTask("future-red-round", "红色圆片", 2, Composite("and","red","round")),
                new HiddenObjectTask("leaf", "任意叶片", 2, HiddenObjectPlan.TagCondition("leaf")) }, HiddenObjectQueueMode.Refill, 3, 100, new Rect(-48,-2.75f,96,5.5f), 2202);
            var third = Create<HiddenObjectLevel>(CONFIG + "c02-l01.asset");
            third.Configure("c02-l01", "分组挑战", catalog, pool, new[] {
                new HiddenObjectTask("group-red", "红色物品", 2, HiddenObjectPlan.TagCondition("red"),0),
                new HiddenObjectTask("group-round", "圆形物品", 2, HiddenObjectPlan.TagCondition("round"),0),
                new HiddenObjectTask("group-and", "红色圆片", 2, Composite("and","red","round"),1),
                new HiddenObjectTask("group-or", "叶片或书本", 2, Composite("or","leaf","book"),1),
                new HiddenObjectTask("group-not", "非蓝色圆形", 2, Composite("and","round","blue",true),1),
                new HiddenObjectTask("group-key", "最后的金钥匙", 1, HiddenObjectPlan.ItemCondition("gold-key"),2) }, HiddenObjectQueueMode.Grouped, 3, 160, new Rect(-75,-2.75f,150,5.5f), 3303);
            foreach (var level in new[] {first,second,third})
            {
                using var so = new SerializedObject(level); so.FindProperty("_initialSeconds").floatValue = level == first ? 75 : level == second ? 90 : 110;
                so.FindProperty("_misclickPenalty").floatValue = level == first ? 5 : 6;
                // 默认红圆交集明确展示为有意重叠。
                if (level != first) for (int i = 0; i < level.Tasks.Count; i++) so.FindProperty("_tasks").GetArrayElementAtIndex(i).FindPropertyRelative("_intentionalOverlap").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo(); Save(level);
            }
            var chapters = Create<HiddenObjectChapters>(CONFIG + "Chapters.asset"); chapters.Configure(new HiddenObjectChapter("chapter-01","第一章 · 观察",first,second),new HiddenObjectChapter("chapter-02","第二章 · 组合",third)); Save(chapters); chapters.Validate();
            var saveConfig = AssetDatabase.LoadAssetAtPath<PlayerDataConfig>("Assets/GameResource/Resources/Config/PlayerData/PlayerDataConfig.asset");
            if (saveConfig == null) throw new InvalidOperationException("缺少继承的PlayerDataConfig");
            saveConfig.Configure("HiddenObjectProgress","ember.hidden-object.progress",new[]{0}); Save(saveConfig);
            return new[] { first, second, third }.Select(l => { var plan = HiddenObjectPlan.Generate(l,l.Seed); return new {level=l.Id,instances=plan.Spawns.Count,planMs=plan.GenerationMilliseconds,density=plan.Density,minPixels=plan.MinimumLogicalPixels}; }).ToArray();
        }
        public static void ConfigureGameplayScene()
        {
            if (!HiddenObjectAuthoringWindow.Allowed) throw new InvalidOperationException("制作门禁未满足");
            const string prefabPath = ART + "Prefabs/HiddenObjectWorldItem.prefab";
            if (File.Exists(prefabPath)) throw new InvalidOperationException("物品Prefab已存在，拒绝重建");
            Directory.CreateDirectory(Path.GetDirectoryName(prefabPath));
            var item = new GameObject("HiddenObjectWorldItem",typeof(PolygonCollider2D),typeof(HiddenObjectWorldItem));
            var visual = new GameObject("VisualRoot",typeof(SpriteRenderer));visual.transform.SetParent(item.transform,false);
            try
            {
                using var so = new SerializedObject(item.GetComponent<HiddenObjectWorldItem>()); so.FindProperty("_visual").objectReferenceValue=visual.GetComponent<SpriteRenderer>(); so.FindProperty("_collider").objectReferenceValue=item.GetComponent<PolygonCollider2D>(); so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(item,prefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(item); }
            var current=EditorSceneManager.GetSceneManagerSetup();
            var scene=EditorSceneManager.OpenScene("Assets/Game/Scenes/GameplayScene.unity",OpenSceneMode.Additive);
            try
            {
                var scope=GameSceneScope.Require(scene);
                var host=new GameObject("HiddenObjectScene");SceneManager.MoveGameObjectToScene(host,scene);
                var participant=host.AddComponent<HiddenObjectSceneParticipant>();
                var cameraObject=new GameObject("HiddenObjectCamera");SceneManager.MoveGameObjectToScene(cameraObject,scene);
                var vcam=cameraObject.AddComponent<CinemachineCamera>();var lens=vcam.Lens;lens.ModeOverride=LensSettings.OverrideModes.Orthographic;lens.OrthographicSize=4;lens.NearClipPlane=.1f;lens.FarClipPlane=100;vcam.Lens=lens;vcam.Priority=0;
                cameraObject.transform.position=new Vector3(-18,0,-10);
                var registration=cameraObject.AddComponent<EmberCameraRegistration>();
                using(var rs=new SerializedObject(registration)){rs.FindProperty("_cameraKey").stringValue="hidden-object";rs.FindProperty("_activateOnAwake").boolValue=false;rs.ApplyModifiedPropertiesWithoutUndo();}
                using(var ps=new SerializedObject(participant)){ps.FindProperty("_itemPrefab").objectReferenceValue=AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<HiddenObjectWorldItem>();ps.FindProperty("_virtualCamera").objectReferenceValue=vcam;ps.FindProperty("_registration").objectReferenceValue=registration;ps.ApplyModifiedPropertiesWithoutUndo();}
                using(var ss=new SerializedObject(scope)){var p=ss.FindProperty("_participants");p.arraySize=1;p.GetArrayElementAtIndex(0).objectReferenceValue=participant;ss.ApplyModifiedPropertiesWithoutUndo();}
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
            finally { EditorSceneManager.CloseScene(scene,true); }
        }
        #endregion
    }
}
