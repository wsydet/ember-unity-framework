using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectAuthoringTests
    {
        #region 内部参数
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<UnityEngine.Object> _owned = new();
        private readonly List<string> _backups = new();
        private string _root;
        private HiddenObjectAuthoringWindow _window;
        private HiddenObjectCatalog _catalog;
        private HiddenObjectLevel _level;
        private HiddenObjectChapters _chapters;
        private T Get<T>(string field) => (T)typeof(HiddenObjectAuthoringWindow).GetField(field, PRIVATE).GetValue(_window);
        private void Set(string field, object value) => typeof(HiddenObjectAuthoringWindow).GetField(field, PRIVATE).SetValue(_window, value);
        private object Call(string name)
        {
            try { return typeof(HiddenObjectAuthoringWindow).GetMethod(name, PRIVATE).Invoke(_window, null); }
            finally { var backup = Get<string>("_lastBackupDirectory"); if (!string.IsNullOrEmpty(backup)) _backups.Add(backup); }
        }
        private string Disk(UnityEngine.Object asset) => File.ReadAllText(AssetDatabase.GetAssetPath(asset));
        private static string Json(UnityEngine.Object value) => EditorJsonUtility.ToJson(value);
        private static void Title(UnityEngine.Object value, string title)
        { using var so = new SerializedObject(value); so.FindProperty("_title").stringValue = title; so.ApplyModifiedPropertiesWithoutUndo(); }
        #endregion
        // --------------------------------------------------------
        #region 生命周期
        [SetUp] public void Setup()
        {
            _root = "Assets/Editor/HiddenObjectI5Tests-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(_root); AssetDatabase.Refresh();
            _catalog = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset"));
            _level = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            Assert.NotNull(_level);
            _chapters = ScriptableObject.CreateInstance<HiddenObjectChapters>();
            _chapters.Configure(new HiddenObjectChapter("fixture", "Fixture", new[] { _level }));
            using (var so = new SerializedObject(_level)) { so.FindProperty("_catalog").objectReferenceValue = _catalog; so.ApplyModifiedPropertiesWithoutUndo(); }
            Title(_level, "fixture-original");
            var sources = new UnityEngine.Object[] { _catalog, _level, _chapters };
            for (int i = 0; i < sources.Length; i++) { sources[i].name = "source-" + i; AssetDatabase.CreateAsset(sources[i], _root + "/" + i + ".asset"); AssetDatabase.SaveAssetIfDirty(sources[i]); }
            _window = ScriptableObject.CreateInstance<HiddenObjectAuthoringWindow>();
            Set("_sourceCatalog", _catalog); Set("_sourceLevel", _level); Set("_sourceChapters", _chapters);
            Call("SyncDraftsFromSources"); Call("CaptureSourceBaselines");
            _owned.AddRange(new UnityEngine.Object[] { Get<HiddenObjectCatalog>("_draftCatalog"), Get<HiddenObjectLevel>("_draftLevel"), Get<HiddenObjectChapters>("_draftChapters") });
            Assert.IsTrue(HiddenObjectAuthoringWindow.Allowed);
        }
        [Test] public void SameLevelInspectorSelectionKeepsDraft()
        {
            var level=Get<HiddenObjectLevel>("_draftLevel");
            var limits=HiddenObjectClickLimits.Defaults;
            limits.fixedLogicalShort=37;
            level.ConfigureClickLimits(limits);
            Call("Dirty");
            string baseline=Get<string>("_levelMemoryHash");
            // 调用 Inspector Open 定位同关时使用的实例方法，避免接管用户已开的窗口。
            typeof(HiddenObjectAuthoringWindow).GetMethod("SelectLevel",PRIVATE).Invoke(_window,new object[]{_level});
            Assert.AreSame(level,Get<HiddenObjectLevel>("_draftLevel"));
            Assert.AreEqual(baseline,Get<string>("_levelMemoryHash"));
            Call("SaveDrafts");
            Assert.IsFalse(Get<bool>("_sourceConflict"),Get<string>("_message"));
            Call("ReloadFromDiskWithBackup");
            Assert.AreEqual(limits,Get<HiddenObjectLevel>("_draftLevel").ClickLimits);
        }

        [Test] public void ClickInputRejectsReplacementAndReimport()
        {
            var catalog=Get<HiddenObjectCatalog>("_draftCatalog");
            int index=catalog.Items.ToList().FindIndex(i=>i.Id=="yellow-star");
            var item=catalog.Items[index];
            string source=AssetDatabase.GetAssetPath(item.Sprite);
            string path=_root+"/copy"+Path.GetExtension(source);
            Assert.IsTrue(AssetDatabase.CopyAsset(source,path));
            _window.SyncClickInput(item);
            var input=new HiddenObjectAssistSettings{width=2};
            Set("_clickEdit",input);
            void AssignCopy()
            {
                using var so=new SerializedObject(catalog);
                so.FindProperty("_items").GetArrayElementAtIndex(index).FindPropertyRelative("_sprite")
                    .objectReferenceValue=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                so.ApplyModifiedPropertiesWithoutUndo();
                Call("Dirty");
            }
            void CheckRejected()
            {
                Call("Changed");
                _window.SyncClickInput(catalog.Items[index]);
                _window.ApplyClick(index,Get<HiddenObjectAssistSettings>("_clickEdit"));
                StringAssert.Contains("AssistSourceChanged",Get<string>("_clickReport"));
                Assert.IsFalse(catalog.Items[index].HasAssist);
                Assert.IsFalse(HiddenObjectClickAuthoring.TryBuildDraft(catalog.Items[index],input).Success);
                _window.ApplyClick(index,default);
                Assert.AreEqual(HiddenObjectOutlineBaker.Signature(catalog.Items[index].Sprite),catalog.Items[index].ResourceSignature);
            }
            AssignCopy();
            CheckRejected();
            Set("_clickEdit",input);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.filterMode=importer.filterMode==FilterMode.Point?FilterMode.Bilinear:FilterMode.Point;
            importer.SaveAndReimport();
            AssignCopy();
            CheckRejected();
            _window.ApplyClick(index,input);
            Assert.IsTrue(catalog.Items[index].HasAssist,Get<string>("_clickReport"));
        }

        [Test] public void ClickInputUndoPreservesEarlierSeedAndTracksAppliedDraft()
        {
            var catalog=Get<HiddenObjectCatalog>("_draftCatalog");
            int index=catalog.Items.ToList().FindIndex(i=>i.Id=="yellow-star");
            HiddenObjectAssistSettings Input()
            {
                _window.SyncClickInput(catalog.Items[index]);
                return Get<HiddenObjectAssistSettings>("_clickEdit");
            }
            void Step(Action action)
            {
                Undo.IncrementCurrentGroup();
                action();
                Undo.FlushUndoRecordObjects();
            }
            Input();
            Step(()=>_window.AddClickSeed(Vector2Int.one,true));
            Step(()=>_window.AddClickSeed(new Vector2Int(2,2),true));
            Undo.PerformUndo();
            CollectionAssert.AreEqual(new[]{Vector2Int.one},Input().fill);
            Call("Changed");
            Assert.AreEqual(1,Input().fill.Length);
            Undo.PerformRedo();
            Assert.AreEqual(2,Input().fill.Length);
            Step(()=>_window.ApplyClick(index,new HiddenObjectAssistSettings{width=2}));
            Assert.AreEqual(2,Input().width);
            Undo.PerformUndo();
            Assert.IsTrue(Input().Empty);
            Undo.PerformRedo();
            Assert.AreEqual(2,Input().width);
            Step(()=>_window.ApplyClick(index,default));
            Assert.IsTrue(Input().Empty);
            Undo.PerformUndo();
            Assert.AreEqual(2,Input().width);
            Undo.PerformRedo();
            Assert.IsTrue(Input().Empty);
        }

        [Test] public void ClickDraftPreviewSaveReloadClear()
        {
            var catalog=Get<HiddenObjectCatalog>("_draftCatalog");
            var level=Get<HiddenObjectLevel>("_draftLevel");
            var limits=HiddenObjectClickLimits.Defaults;
            limits.fixedLogicalCore=22.5f;
            limits.adaptiveActualShort=31;
            level.ConfigureClickLimits(limits);
            int index=catalog.Items.ToList().FindIndex(i=>i.Id=="yellow-star");
            _window.ApplyClick(index,new HiddenObjectAssistSettings{width=2});
            Assert.IsTrue(catalog.Items[index].HasAssist,Get<string>("_clickReport"));
            Assert.NotNull(Get<Texture2D>("_overlay"));
            StringAssert.Contains("有效核",Get<string>("_clickReport"));
            Assert.IsFalse(_catalog.Items[index].HasAssist);
            Call("SaveDrafts");
            Assert.IsFalse(Get<bool>("_sourceConflict"),Get<string>("_message"));
            Call("ReloadFromDiskWithBackup");
            Assert.AreEqual(limits,Get<HiddenObjectLevel>("_draftLevel").ClickLimits);
            Assert.IsTrue(Get<HiddenObjectCatalog>("_draftCatalog").Items[index].HasAssist);
            _window.ApplyClick(index,default);
            Call("SaveDrafts");
            Assert.IsFalse(Get<bool>("_sourceConflict"),Get<string>("_message"));
            Assert.IsFalse(_catalog.Items[index].HasAssist);
        }

        [Test] public void BakeSingleAndAllUseDraftViewportWithoutWritingSources()
        {
            var catalog = Get<HiddenObjectCatalog>("_draftCatalog");
            var level = Get<HiddenObjectLevel>("_draftLevel");
            Assert.AreSame(catalog, level.Catalog);
            string before = Disk(_catalog);
            int index = catalog.Items.ToList().FindIndex(i => i.Id == "yellow-star");
            Assert.GreaterOrEqual(index, 0);
            typeof(HiddenObjectAuthoringWindow).GetMethod("BakeOutline", PRIVATE).Invoke(_window, new object[] { index });
            StringAssert.StartsWith("已认证", Get<string>("_message"));
            Call("BakeAllOutlines");
            StringAssert.StartsWith("已认证 " + catalog.Items.Count + " 种", Get<string>("_message"));
            foreach (var item in catalog.Items)
            {
                Assert.AreEqual(level.Viewport.LogicalPixelsPerWorld, item.BakeLogicalPixelsPerWorld);
                Assert.AreEqual(HiddenObjectOutlineBaker.Signature(item.Sprite), item.ResourceSignature);
                Assert.IsTrue(item.GeometryCertified);
            }
            Assert.AreEqual(before, Disk(_catalog));
        }
        [TearDown] public void Cleanup()
        {
            if (_window != null) { var backup = Get<string>("_lastBackupDirectory"); if (!string.IsNullOrEmpty(backup)) _backups.Add(backup); UnityEngine.Object.DestroyImmediate(_window); }
            foreach (var obj in _owned) if (obj != null) { Undo.ClearUndo(obj); UnityEngine.Object.DestroyImmediate(obj); }
            foreach (var obj in new UnityEngine.Object[] { _catalog, _level, _chapters }) if (obj != null) Undo.ClearUndo(obj);
            if (_root != null) { Assert.That(_root, Does.StartWith("Assets/Editor/HiddenObjectI5Tests-")); AssetDatabase.DeleteAsset(_root); }
            foreach (var backup in _backups.Distinct())
            {
                var full = Path.GetFullPath(backup); var parent = Path.GetFullPath("Library/HiddenObjectDrafts") + Path.DirectorySeparatorChar;
                Assert.IsTrue(full.StartsWith(parent, StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0);
                Assert.IsFalse(Directory.EnumerateDirectories(full, "*", SearchOption.AllDirectories).Any(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0));
                Directory.Delete(full, true);
            }
            _owned.Clear(); _backups.Clear();
        }
        #endregion
        [Test] public void GroupDeleteProtectsOtherCatalogDraftAndIndependentCatalogDiskReferences()
        {
            _catalog.MigrateLegacyProperties();_catalog.RegisterPropertyGroup(new("fixture/group","组"));EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
            Call("SyncDraftsFromSources");Call("CaptureSourceBaselines");var draft=Get<HiddenObjectCatalog>("_draftCatalog");
            var other=ScriptableObject.CreateInstance<HiddenObjectAuthoringWindow>();var otherCatalog=UnityEngine.Object.Instantiate(_catalog);_owned.Add(otherCatalog);
            try
            {
                typeof(HiddenObjectAuthoringWindow).GetField("_sourceCatalog",PRIVATE).SetValue(other,_catalog);typeof(HiddenObjectAuthoringWindow).GetField("_draftCatalog",PRIVATE).SetValue(other,otherCatalog);
                otherCatalog.RegisterProperty(new("fixture/new","属性","fixture/group"));
                typeof(HiddenObjectAuthoringWindow).GetMethod("DeletePropertyGroup",PRIVATE).Invoke(_window,new object[]{"fixture/group"});Assert.IsTrue(draft.PropertyGroups.Any(g=>g.Id=="fixture/group"));StringAssert.Contains("物品草稿",Get<string>("_message"));
                otherCatalog.RemoveProperty("fixture/new",Array.Empty<HiddenObjectLevel>());
                _catalog.RegisterProperty(new("fixture/disk","磁盘属性","fixture/group"));_catalog.AddItemProperties(new[]{_catalog.Items[0].Id},new[]{"fixture/disk"});EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
                _catalog.RemoveItemProperties(new[]{_catalog.Items[0].Id},new[]{"fixture/disk"});_catalog.RemoveProperty("fixture/disk",Array.Empty<HiddenObjectLevel>());
                var references=HiddenObjectPropertyReferences.Build(_catalog,draft,_level,Array.Empty<HiddenObjectLevel>());
                Assert.IsTrue(references.For("fixture/disk").Any(u=>u.Location.Contains("物品库磁盘")));Assert.IsTrue(references.GroupFor("fixture/group").Any(u=>u.Location.Contains("物品库磁盘")));
                typeof(HiddenObjectAuthoringWindow).GetMethod("DeletePropertyGroup",PRIVATE).Invoke(_window,new object[]{"fixture/group"});Assert.IsTrue(draft.PropertyGroups.Any(g=>g.Id=="fixture/group"));StringAssert.Contains("物品库磁盘",Get<string>("_message"));
            }
            finally{UnityEngine.Object.DestroyImmediate(other);}
        }
        [Test] public void LevelSelectionCannotSilentlyAdoptChangedPropertyResourceDependency()
        {
            var draft=Get<HiddenObjectCatalog>("_draftCatalog");draft.MigrateLegacyProperties();var texture=new Texture2D(8,8);_owned.Add(texture);var sprite=Sprite.Create(texture,new Rect(0,0,8,8),Vector2.one*.5f);_owned.Add(sprite);
            draft.RegisterProperty(new("fixture/icon","图标",icon:sprite));Call("CapturePropertyDependency");string before=Get<string>("_propertyDependencyHash");sprite.name="External icon memory change";
            var next=UnityEngine.Object.Instantiate(_level);_owned.Add(next);typeof(HiddenObjectAuthoringWindow).GetMethod("SelectLevel",PRIVATE).Invoke(_window,new object[]{next});
            Assert.AreSame(_level,Get<HiddenObjectLevel>("_sourceLevel"));Assert.AreEqual(before,Get<string>("_propertyDependencyHash"));StringAssert.Contains("切关前",Get<string>("_message"));
        }
        // --------------------------------------------------------
        #region 外部方法
        [Test] public void PropertyDelete_ProtectsOtherActiveCatalogDraftAndCurrentSourceLevel()
        {
            _catalog.MigrateLegacyProperties();_catalog.RegisterProperty(new HiddenObjectTagDefinition("fixture/unused","属性引用"));EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
            Call("SyncDraftsFromSources");Call("CaptureSourceBaselines");
            var draft=Get<HiddenObjectCatalog>("_draftCatalog");var other=ScriptableObject.CreateInstance<HiddenObjectAuthoringWindow>();
            var otherCatalog=UnityEngine.Object.Instantiate(_catalog);_owned.Add(otherCatalog);otherCatalog.AddItemProperties(new[]{otherCatalog.Items[0].Id},new[]{"fixture/unused"});
            try
            {
                typeof(HiddenObjectAuthoringWindow).GetField("_sourceCatalog",PRIVATE).SetValue(other,_catalog);
                typeof(HiddenObjectAuthoringWindow).GetField("_draftCatalog",PRIVATE).SetValue(other,otherCatalog);
                typeof(HiddenObjectAuthoringWindow).GetMethod("DeleteProperty",PRIVATE).Invoke(_window,new object[]{"fixture/unused"});
                Assert.IsTrue(draft.Tags.Contains("fixture/unused"));StringAssert.Contains("物品草稿",Get<string>("_message"));
                otherCatalog.RemoveItemProperties(new[]{otherCatalog.Items[0].Id},new[]{"fixture/unused"});
                _level.Configure(_level.Id,_level.Title,_catalog,_level.Pool.ToArray(),new[]{new HiddenObjectTask("source-only","Source",1,HiddenObjectPropertyConditions.Has("fixture/unused"))},_level.Mode,_level.Slots,60,_level.Region,1);
                EditorUtility.SetDirty(_level);AssetDatabase.SaveAssetIfDirty(_level);
                typeof(HiddenObjectAuthoringWindow).GetMethod("DeleteProperty",PRIVATE).Invoke(_window,new object[]{"fixture/unused"});
                Assert.IsTrue(draft.Tags.Contains("fixture/unused"));StringAssert.Contains("关卡源内存",Get<string>("_message"));
            }
            finally{UnityEngine.Object.DestroyImmediate(other);}
        }
        [Test] public void PartialPropertyDiagnostic_RespectsNotScopeAndDoubleNegation()
        {
            var red=new HiddenObjectItem("r","Red",null,new[]{"red"},Array.Empty<Vector2>());
            var edible=new HiddenObjectItem("e","Green edible",null,new[]{"edible"},Array.Empty<Vector2>());
            var plain=new HiddenObjectItem("p","Plain",null,Array.Empty<string>(),Array.Empty<Vector2>());
            var both=new HiddenObjectItem("b","Red edible",null,new[]{"red","edible"},Array.Empty<Vector2>());
            var catalog=ScriptableObject.CreateInstance<HiddenObjectCatalog>();_owned.Add(catalog);catalog.Configure(new[]{red,edible,plain,both},new[]{"red","edible"});
            var notRed=HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("red"));
            Assert.IsFalse(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,notRed,red));
            var mixed=HiddenObjectPropertyConditions.All(HiddenObjectPropertyConditions.Has("red"),HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("edible")));
            Assert.IsFalse(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,mixed,edible));
            Assert.IsTrue(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,mixed,both));
            Assert.IsTrue(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,mixed,plain));
            var doubleNot=HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("red")));
            Assert.IsFalse(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,doubleNot,edible));
            Assert.IsFalse(HiddenObjectPropertyDiagnostics.PartiallySatisfies(catalog,doubleNot,red),"完整满足不属于部分符合");
        }
        [Test] public void PropertyReferencesProtectLocalDiskCatalogAndBlockAmbiguousDeletion()
        {
            string path=AssetDatabase.GetAssetPath(_catalog);
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            level.Configure("local","Local",_catalog,_level.Pool.ToArray(),
                new[]{new HiddenObjectTask("local","Local",1,HiddenObjectPropertyConditions.Has("fixture/local"))},
                HiddenObjectQueueMode.Refill,1,60,_level.Region,1);
            AssetDatabase.AddObjectToAsset(level,path);
            EditorUtility.SetDirty(_catalog);
            AssetDatabase.SaveAssetIfDirty(_catalog);
            AssetDatabase.ImportAsset(path);
            HiddenObjectPropertyReferences Index()=>HiddenObjectPropertyReferences.Build(_catalog,null,_level,Array.Empty<HiddenObjectLevel>());
            Assert.IsTrue(Index().For("fixture/local").Any(u=>u.Location.Contains("关卡磁盘")));
            AssetDatabase.AddObjectToAsset(ScriptableObject.CreateInstance<HiddenObjectCatalog>(),path);
            EditorUtility.SetDirty(_catalog);
            AssetDatabase.SaveAssetIfDirty(_catalog);
            AssetDatabase.ImportAsset(path);
            StringAssert.Contains("无法唯一定位",Assert.Throws<InvalidOperationException>(()=>Index()).Message);
        }
        [Test] public void PropertyReferencesScanSiblingLevelsWithoutMixingCatalogs()
        {
            var path=_root+"/siblings.asset";
            var other=ScriptableObject.CreateInstance<HiddenObjectCatalog>();
            AssetDatabase.CreateAsset(other,path);
            HiddenObjectLevel Add(string id,HiddenObjectCatalog catalog)
            {
                var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
                level.name=id;
                level.Configure(id,id,catalog,_level.Pool.ToArray(),
                    new[]{new HiddenObjectTask(id,id,1,HiddenObjectPropertyConditions.Has("fixture/"+id))},
                    HiddenObjectQueueMode.Refill,1,60,_level.Region,1);
                AssetDatabase.AddObjectToAsset(level,path);
                return level;
            }
            Add("other",other);
            Add("one",_catalog);
            Add("two",_catalog);
            EditorUtility.SetDirty(other);
            AssetDatabase.SaveAssetIfDirty(other);
            AssetDatabase.ImportAsset(path);
            var refs=HiddenObjectPropertyReferences.Build(_catalog,null,_level,Array.Empty<HiddenObjectLevel>());
            foreach(string id in new[]{"one","two"})
            {
                var uses=refs.For("fixture/"+id);
                Assert.IsTrue(uses.Any(u=>u.Location.Contains("关卡源内存")),id);
                Assert.IsTrue(uses.Any(u=>u.Location.Contains("关卡磁盘")),id);
            }
            Assert.IsEmpty(refs.For("fixture/other"));
        }
        [Test] public void PropertyDelete_MapsSourceCatalogProjectReferencesAndRefreshesBeforeEveryAttempt()
        {
            _catalog.MigrateLegacyProperties();_catalog.RegisterProperty(new HiddenObjectTagDefinition("fixture/unused","属性引用"));EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
            var outside=ScriptableObject.CreateInstance<HiddenObjectLevel>();outside.Configure("outside-property-reference","Outside",_catalog,_level.Pool.ToArray(),new[]{new HiddenObjectTask("outside","Outside",1,HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("fixture/unused")))},HiddenObjectQueueMode.Refill,1,60,_level.Region,1);
            AssetDatabase.CreateAsset(outside,_root+"/outside.asset");AssetDatabase.SaveAssetIfDirty(outside);Call("SyncDraftsFromSources");Call("CaptureSourceBaselines");
            var draft=Get<HiddenObjectCatalog>("_draftCatalog");string disk=Disk(_catalog),before=Json(draft);
            typeof(HiddenObjectAuthoringWindow).GetMethod("DeleteProperty",PRIVATE).Invoke(_window,new object[]{"fixture/unused"});
            Assert.AreEqual(before,Json(draft));Assert.AreEqual(disk,Disk(_catalog));StringAssert.Contains("outside-property-reference",Get<string>("_message"));
            outside.Configure(outside.Id,outside.Title,_catalog,outside.Pool.ToArray(),new[]{new HiddenObjectTask("outside","Other",1,HiddenObjectPropertyConditions.Has("blue"))},outside.Mode,outside.Slots,60,outside.Region,1);
            typeof(HiddenObjectAuthoringWindow).GetMethod("DeleteProperty",PRIVATE).Invoke(_window,new object[]{"fixture/unused"});
            Assert.IsTrue(draft.Tags.Contains("fixture/unused"),"磁盘旧引用仍在，不能只读新的未保存源内存就删除");
            EditorUtility.SetDirty(outside);AssetDatabase.SaveAssetIfDirty(outside);
            typeof(HiddenObjectAuthoringWindow).GetMethod("DeleteProperty",PRIVATE).Invoke(_window,new object[]{"fixture/unused"});
            Assert.IsFalse(draft.Tags.Contains("fixture/unused"));Assert.IsTrue(_catalog.Tags.Contains("fixture/unused"));Assert.AreEqual(disk,Disk(_catalog));
        }
        [Test] public void BatchRotation_UpdatesEffectiveRangeWithoutTouchingUnselectedProfilesOrGeometry()
        {
            var draft=Get<HiddenObjectCatalog>("_draftCatalog");string unselected=JsonUtility.ToJson(draft.Items[2].Orientation),geometry=draft.Items[0].ResourceSignature;string disk=Disk(_catalog);
            Set("_selection",new List<int>{0,1});Set("_changeRotation",true);Set("_rotation",140f);Call("ApplySelectedScalarFields");
            foreach(int i in new[]{0,1}){Assert.AreEqual(2,draft.Items[i].Orientation.Schema);Assert.IsTrue(draft.Items[i].Orientation.AllowRandomRotation);Assert.AreEqual(new Vector2(-140,140),draft.Items[i].Orientation.Resolve(draft.Items[i].Rotation,8).EffectiveRange);}
            Assert.AreEqual(unselected,JsonUtility.ToJson(draft.Items[2].Orientation));Assert.AreEqual(geometry,draft.Items[0].ResourceSignature);Assert.AreEqual(disk,Disk(_catalog));
        }
        [Test] public void EffectDependency_UnmarkedMemoryMutationBlocksSaveWithoutOverwritingThreeDrafts()
        {
            var definition=ScriptableObject.CreateInstance<Game.HiddenObject.Samples.GentleBobEffectDefinition>();
            AssetDatabase.CreateAsset(definition,_root+"/effect.asset");AssetDatabase.SaveAssetIfDirty(definition);
            _catalog.ConfigureEffectDefinition(definition);EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
            Call("SyncDraftsFromSources");Call("CaptureSourceBaselines");
            var draft=Get<HiddenObjectLevel>("_draftLevel");Title(draft,"effect-own-draft");Set("_dirty",true);
            string definitionDisk=Disk(definition),catalogDisk=Disk(_catalog),levelDisk=Disk(_level),own=Json(draft);
            typeof(Game.HiddenObject.Samples.GentleBobEffectDefinition).GetField("_verticalAmplitude",PRIVATE).SetValue(definition,.04f);
            Assert.IsFalse(EditorUtility.IsDirty(definition),"Direct serialized field mutation deliberately has no dirty notification");
            Call("SaveDrafts");Assert.IsTrue(Get<bool>("_sourceConflict"));StringAssert.Contains("效果依赖",Get<string>("_message"));
            Assert.AreEqual(own,Json(draft));Assert.AreEqual(catalogDisk,Disk(_catalog));Assert.AreEqual(levelDisk,Disk(_level));Assert.AreEqual(definitionDisk,Disk(definition));
        }
        [Test] public void EffectDependency_PersistedReferenceCanSaveWithoutWritingFourthAsset()
        {
            var definition=ScriptableObject.CreateInstance<Game.HiddenObject.Samples.GentleBobEffectDefinition>();
            AssetDatabase.CreateAsset(definition,_root+"/effect.asset");AssetDatabase.SaveAssetIfDirty(definition);
            _catalog.ConfigureEffectDefinition(definition);EditorUtility.SetDirty(_catalog);AssetDatabase.SaveAssetIfDirty(_catalog);
            Call("SyncDraftsFromSources");Call("CaptureSourceBaselines");string original=Disk(definition);
            var draft=Get<HiddenObjectLevel>("_draftLevel");Title(draft,"effect-save");Set("_dirty",true);
            Call("SaveDrafts");Assert.IsFalse(Get<bool>("_sourceConflict"),Get<string>("_message"));Assert.AreEqual("effect-save",_level.Title);Assert.AreEqual(original,Disk(definition));
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void UnsavedExternalMemory_IsPreservedAlongsideDraftAndDisk(int source)
        {
            var sources = new UnityEngine.Object[] { _catalog, _level, _chapters };
            string disk = Disk(sources[source]); var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "author-draft"); Set("_dirty", true);
            // Deliberately do not SetDirty: comparing only the dirty bit is insufficient.
            if (source == 0) _catalog.Configure(_catalog.Items.ToArray(), _catalog.Tags.Concat(new[] { "external-memory" }).ToArray());
            else if (source == 1) _level.Configure(_level.Id, "external-memory", _catalog, _level.Pool.ToArray(), _level.Tasks.ToArray(), _level.Mode, _level.Slots, _level.TotalInstances, _level.Region, _level.Seed);
            else _chapters.Configure(new HiddenObjectChapter("fixture", "external-memory", new[] { _level }));
            string memory = Json(sources[source]), own = Json(draft);
            Call("SaveDrafts"); Assert.IsTrue(Get<bool>("_sourceConflict"));
            Assert.AreEqual(memory, Json(sources[source])); Assert.AreEqual(own, Json(draft)); Assert.AreEqual(disk, Disk(sources[source]));
        }
        [Test] public void ExternalSavedDisk_AndUnsavedMemoryResolution_PreserveAllVersions()
        {
            var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "author-draft"); Set("_dirty", true);
            Title(_level, "external-saved"); EditorUtility.SetDirty(_level); AssetDatabase.SaveAssetIfDirty(_level);
            string disk = Disk(_level); Title(_level, "external-unsaved"); EditorUtility.SetDirty(_level);
            Call("SaveDrafts"); Assert.IsTrue(Get<bool>("_sourceConflict")); Assert.AreEqual(disk, Disk(_level));
            Call("ReloadFromDiskWithBackup"); _backups.Add(Get<string>("_lastBackupDirectory"));
            Assert.AreEqual("external-unsaved", _level.Title); Assert.AreEqual("author-draft", draft.Title);
            Call("ReloadWithBackup"); var backup = Get<string>("_lastBackupDirectory");
            StringAssert.Contains("author-draft", File.ReadAllText(backup + "/draft-1.json"));
            StringAssert.Contains("external-unsaved", File.ReadAllText(backup + "/source-memory-1.json"));
            Assert.AreEqual(disk, File.ReadAllText(backup + "/disk-1.asset"));
            Assert.AreEqual("external-unsaved", draft.Title); Assert.IsTrue(EditorUtility.IsDirty(_level)); Assert.AreEqual(disk, Disk(_level));
            for (int i = 0; i < 3; i++) Assert.IsTrue(File.Exists(backup + "/draft-" + i + ".json") && File.Exists(backup + "/source-memory-" + i + ".json") && File.Exists(backup + "/disk-" + i + ".asset"));
        }
        [Test] public void RawDiskConflict_IsBlockedAndExplicitlyImportedAfterBackup()
        {
            var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "author-draft"); Set("_dirty", true);
            string path = AssetDatabase.GetAssetPath(_level); string disk = Disk(_level).Replace("fixture-original", "external-disk"); File.WriteAllText(path, disk);
            Call("SaveDrafts"); Assert.IsTrue(Get<bool>("_sourceConflict")); Assert.AreEqual("author-draft", draft.Title); Assert.AreEqual(disk, Disk(_level));
            Assert.IsFalse(EditorUtility.IsDirty(_level)); Call("ReloadFromDiskWithBackup");
            Assert.AreEqual("external-disk", Get<HiddenObjectLevel>("_draftLevel").Title); Assert.IsFalse(Get<bool>("_sourceConflict"));
        }
        [Test] public void NoConflictSave_ThenOwnUndo_CanBeSavedWithoutLosingReferences()
        {
            string originalName = _level.name;
            var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "author-draft"); Set("_dirty", true);
            Call("SaveDrafts"); Assert.AreEqual("author-draft", _level.Title); Assert.AreEqual(_catalog, _level.Catalog);
            Assert.AreEqual(Get<HiddenObjectCatalog>("_draftCatalog"), draft.Catalog); Assert.AreEqual(originalName, _level.name); Assert.AreEqual(HideFlags.None, _level.hideFlags);
            Undo.PerformUndo(); Assert.AreEqual("fixture-original", _level.Title); Assert.AreEqual("fixture-original", draft.Title);
            Call("SaveDrafts"); Assert.IsFalse(Get<bool>("_sourceConflict")); StringAssert.Contains("fixture-original", Disk(_level));
        }

        [TestCase(0)] [TestCase(1)] [TestCase(2)]
        public void SameBytesRestoredWithoutImport_SavePersistsCandidateAndCanUndo(int changedSource)
        {
            var sources = new UnityEngine.Object[] { _catalog, _level, _chapters };
            string path = AssetDatabase.GetAssetPath(sources[changedSource]); byte[] original = File.ReadAllBytes(path);
            string changed = new System.Text.RegularExpressions.Regex("(?m)^  m_Name: .*?$").Replace(System.Text.Encoding.UTF8.GetString(original), "  m_Name: I6-external", 1);
            var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "I6-own-draft"); Set("_dirty", true);
            File.WriteAllText(path, changed); Call("SaveDrafts"); Assert.IsTrue(Get<bool>("_sourceConflict"));
            File.WriteAllBytes(path, original); // No Import/Refresh or baseline recapture here.
            Call("SaveDrafts"); Assert.IsFalse(Get<bool>("_sourceConflict"), Get<string>("_message")); Assert.IsFalse(Get<bool>("_dirty"));
            Assert.AreEqual("I6-own-draft", _level.Title); StringAssert.Contains("I6-own-draft", Disk(_level));
            var backup = Get<string>("_lastBackupDirectory");
            CollectionAssert.AreEqual(original, File.ReadAllBytes(backup + "/disk-" + changedSource + ".asset"));
            StringAssert.Contains("I6-own-draft", File.ReadAllText(backup + "/draft-1.json"));
            StringAssert.Contains("fixture-original", File.ReadAllText(backup + "/source-memory-1.json"));
            Undo.PerformUndo(); Assert.AreEqual("fixture-original", _level.Title); Assert.AreEqual("fixture-original", draft.Title);
            Call("SaveDrafts"); Assert.IsFalse(Get<bool>("_sourceConflict"), Get<string>("_message"));
            AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(_level), ImportAssetOptions.ForceSynchronousImport);
            Assert.AreEqual("fixture-original", AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(AssetDatabase.GetAssetPath(_level)).Title);
        }

        [Test] public void ImportCreatesNewMemoryChange_SaveFailsWithDraftAndThreeVersionsRecoverable()
        {
            var draft = Get<HiddenObjectLevel>("_draftLevel"); Title(draft, "I6-own-draft"); Set("_dirty", true);
            string path = AssetDatabase.GetAssetPath(_level); byte[] original = File.ReadAllBytes(path);
            File.WriteAllText(path, System.Text.Encoding.UTF8.GetString(original).Replace("fixture-original", "external-disk"));
            Call("SaveDrafts"); Assert.IsTrue(Get<bool>("_sourceConflict")); File.WriteAllBytes(path, original);
            HiddenObjectSaveConflictTestImporter.SourcePath = path; HiddenObjectSaveConflictTestImporter.Fired = false;
            try { Call("SaveDrafts"); }
            finally { HiddenObjectSaveConflictTestImporter.SourcePath = null; }
            Assert.IsTrue(HiddenObjectSaveConflictTestImporter.Fired, "Fixture must exercise a real named import callback");
            Assert.IsTrue(Get<bool>("_dirty")); Assert.IsTrue(Get<bool>("_sourceConflict"));
            StringAssert.Contains("保存未通过核验", Get<string>("_message")); Assert.AreEqual("I6-own-draft", draft.Title);
            Assert.AreEqual("I6-import-memory", _level.Title); CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
            string backup = Get<string>("_lastBackupDirectory");
            StringAssert.Contains("I6-own-draft", File.ReadAllText(backup + "/draft-1.json"));
            StringAssert.Contains("fixture-original", File.ReadAllText(backup + "/source-memory-1.json"));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(backup + "/disk-1.asset"));
            Call("ReloadWithBackup"); backup = Get<string>("_lastBackupDirectory");
            StringAssert.Contains("I6-own-draft", File.ReadAllText(backup + "/draft-1.json"));
            StringAssert.Contains("I6-import-memory", File.ReadAllText(backup + "/source-memory-1.json"));
            Title(draft, "I6-recovered"); Set("_dirty", true); Call("SaveDrafts");
            Assert.IsFalse(Get<bool>("_sourceConflict"), Get<string>("_message")); StringAssert.Contains("I6-recovered", Disk(_level));
        }

        [Test] public void PreviewPolygon_RotatedAndNonSquare_MatchesPhysicsAndCanvasEdges()
        {
            Vector2[] outline = { new(-.72f, -.4f), new(2.88f, -.4f), new(1.2f, 1.6f) };
            var position = new Vector2(13, -4); const float rotation = 37, size = 1.7f;
            var host = new GameObject("I5-owned-collider"); _owned.Add(host); var collider = host.AddComponent<PolygonCollider2D>(); collider.points = outline;
            host.transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, rotation)); host.transform.localScale = Vector3.one * size; Physics2D.SyncTransforms();
            Vector2[] probes = { Vector2.zero, new(2.6f, 1.4f), outline[0] + new Vector2(.0001f, .0001f), new(0, -.4001f), new(0, -.3999f) };
            foreach (var local in probes)
            {
                var world = HiddenObjectPreviewGeometry.ToWorld(local, position, rotation, size);
                var canvas = HiddenObjectPreviewGeometry.ToCanvas(world, new(3, 4), new(200, 100), 19);
                Assert.That(Vector2.Distance(world, HiddenObjectPreviewGeometry.FromCanvas(canvas, new(3, 4), new(200, 100), 19)), Is.LessThan(.00001f));
                Assert.AreEqual(collider.OverlapPoint(world), HiddenObjectPreviewGeometry.Contains(outline, world, position, rotation, size), local.ToString());
            }
            // Exact transformed boundaries can round outside Physics2D at the last float bit.
            // Preview treats the mathematical edge as inclusive, with a one-millionth local-unit tolerance.
            foreach (var edge in new[] { outline[0], (outline[0] + outline[1]) * .5f })
                Assert.IsTrue(HiddenObjectPreviewGeometry.Contains(outline, HiddenObjectPreviewGeometry.ToWorld(edge, position, rotation, size), position, rotation, size));
            var texture = new Texture2D(32, 24); _owned.Add(texture); var sprite = Sprite.Create(texture, new Rect(4, 5, 18, 10), new Vector2(.2f, .8f), 5); _owned.Add(sprite);
            var rect = HiddenObjectPreviewGeometry.SpriteRect(sprite, new(200, 100), size, 19);
            Assert.That(rect.width / rect.height, Is.EqualTo(1.8f).Within(.0001f));
            Assert.That(rect.x, Is.EqualTo(200 + sprite.bounds.min.x * size * 19).Within(.0001f));
            Assert.That(rect.y, Is.EqualTo(100 - sprite.bounds.max.y * size * 19).Within(.0001f));
            var formal = AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items.First(i => i.Id == "red-disc");
            Assert.IsFalse(HiddenObjectPreviewGeometry.Contains(formal.Outline, HiddenObjectPreviewGeometry.ToWorld(new(.45f, .45f), position, -6.9603f, formal.Size), position, -6.9603f, formal.Size));
        }
        [Test] public void SpritePreview_PreservesNonSquareUvOrientationTransparencyAndReleasesCache()
        {
            var texture = new Texture2D(24, 20, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point }; _owned.Add(texture);
            for (int y = 0; y < 20; y++) for (int x = 0; x < 24; x++) texture.SetPixel(x, y, y >= 10 ? Color.red : Color.blue); texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(4, 5, 16, 10), new Vector2(.25f, .8f), 5, 0, SpriteMeshType.Tight); _owned.Add(sprite);
            using var cache = new HiddenObjectPreviewSprites(); var rt = cache.Get(sprite); Assert.AreSame(rt, cache.Get(sprite)); Assert.AreEqual(16, rt.width); Assert.AreEqual(10, rt.height);
            var read = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true); _owned.Add(read); var previous = RenderTexture.active;
            try { RenderTexture.active = rt; read.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); read.Apply(); }
            finally { RenderTexture.active = previous; }
            Assert.Greater(read.GetPixel(8, 8).r, .9f, "top must stay red"); Assert.Greater(read.GetPixel(8, 1).b, .9f, "bottom must stay blue");
            cache.Clear(); Assert.IsTrue(rt == null);
            // OverrideGeometry is restricted outside import/player-loop in this Editor.
            // Import an owned opaque texture with a triangle mesh: corner transparency can
            // only come from mesh clipping, not texture alpha or a rectangle thumbnail.
            string path = _root + "/mesh.png"; File.WriteAllBytes(path, texture.EncodeToPNG()); AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path); importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single; importer.spritePixelsPerUnit = 5; importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
            var triangle = AssetDatabase.LoadAssetAtPath<Sprite>(path); Assert.AreEqual(3, triangle.vertices.Length);
            rt = cache.Get(triangle); var clipped = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, true); _owned.Add(clipped);
            RenderTexture.active = rt;
            try { clipped.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); clipped.Apply(); } finally { RenderTexture.active = previous; }
            Assert.Less(clipped.GetPixel(1, rt.height - 2).a, .01f); Assert.Less(clipped.GetPixel(rt.width - 2, rt.height - 2).a, .01f);
            Assert.Greater(clipped.GetPixel(rt.width / 2, rt.height / 2).a, .9f);
        }
        #endregion
    }

    // Scoped exclusively to the per-test owned path. Does not alter project sprites.
    internal sealed class HiddenObjectPreviewTestImporter : AssetPostprocessor
    {
        private void OnPostprocessSprites(Texture2D texture, Sprite[] sprites)
        {
            if (!assetPath.StartsWith("Assets/Editor/HiddenObjectI5Tests-", StringComparison.Ordinal) || !assetPath.EndsWith("/mesh.png", StringComparison.Ordinal)) return;
            foreach (var sprite in sprites)
                sprite.OverrideGeometry(new[] { Vector2.zero, new Vector2(sprite.rect.width, 0), new Vector2(sprite.rect.width * .5f, sprite.rect.height) }, new ushort[] { 0, 1, 2 });
        }
    }

    internal sealed class HiddenObjectSaveConflictTestImporter : AssetPostprocessor
    {
        internal static string SourcePath;
        internal static bool Fired;
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] previous)
        {
            string path = SourcePath;
            if (path == null || !path.StartsWith("Assets/Editor/HiddenObjectI5Tests-", StringComparison.Ordinal) || !imported.Contains(path)) return;
            SourcePath = null; Fired = true;
            var level = AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(path);
            using var so = new SerializedObject(level); so.FindProperty("_title").stringValue = "I6-import-memory"; so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
