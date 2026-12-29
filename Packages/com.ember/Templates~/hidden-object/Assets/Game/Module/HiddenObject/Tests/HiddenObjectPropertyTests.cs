using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Fsm;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectPropertyTests
    {
        #region 内部参数
        private HiddenObjectCatalog _catalog;
        private HiddenObjectLevel _level;
        #endregion
        #region 生命周期
        [SetUp] public void Setup()
        {
            _catalog=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset"));
            _level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            _catalog.hideFlags=_level.hideFlags=HideFlags.HideAndDontSave;
            // These compatibility cases explicitly start from legacy data even after
            // the shipped lesson Catalog has been migrated. Only the owned clone changes.
            using(var legacy=new SerializedObject(_catalog))
            {
                legacy.FindProperty("_propertySchema").intValue=0;legacy.FindProperty("_propertyGroups").arraySize=0;
                var definitions=legacy.FindProperty("_tagDefinitions");for(int i=0;i<definitions.arraySize;i++)
                {var d=definitions.GetArrayElementAtIndex(i);foreach(string field in new[]{"_displayName","_groupId","_description","_exampleNote"})d.FindPropertyRelative(field).stringValue="";d.FindPropertyRelative("_icon").objectReferenceValue=null;d.FindPropertyRelative("_exampleItemIds").arraySize=0;}
                legacy.ApplyModifiedPropertiesWithoutUndo();
            }
            _level.Configure(_level.Id,_level.Title,_catalog,_level.Pool.ToArray(),new[]{new HiddenObjectTask("red-property","作者标题不替代真实条件",1,HiddenObjectPropertyConditions.Has("red"))},HiddenObjectQueueMode.Refill,1,60,_level.Region,1001,false);
        }
        [TearDown] public void Cleanup(){UnityEngine.Object.DestroyImmediate(_level);UnityEngine.Object.DestroyImmediate(_catalog);}
        #endregion
        #region 内部方法
        private void Migrate()=>_catalog.MigrateLegacyProperties();
        private HiddenObjectPlan Capture(out List<int> inventory)=>HiddenObjectPlan.Capture(_level,1001,out inventory);
        #endregion
        #region 外部方法
        [Test] public void DuplicatePropertyAndGroupNamesShareUnambiguousAuthorAndPlayerLabels()
        {
            Migrate();_catalog.RegisterPropertyGroup(new("fixture/color","颜色"));_catalog.RegisterPropertyGroup(new("fixture/rarity","稀有度"));
            _catalog.RegisterProperty(new("fixture/a","金色","fixture/color","颜色说明"));_catalog.RegisterProperty(new("fixture/b","金色","fixture/rarity","稀有度说明"));
            var labels=_catalog.GetPropertyLabels();StringAssert.Contains("颜色",labels["fixture/a"]);StringAssert.Contains("稀有度",labels["fixture/b"]);Assert.AreNotEqual(labels["fixture/a"],labels["fixture/b"]);
            _catalog.UpdatePropertyGroup(new("fixture/color","分类"));_catalog.UpdatePropertyGroup(new("fixture/rarity","分类"));
            _catalog.RegisterProperty(new("fixture/c","金色","fixture/color"));labels=_catalog.GetPropertyLabels();
            Assert.AreEqual(labels.Count,labels.Values.Distinct(StringComparer.Ordinal).Count());
            var rule=HiddenObjectPropertyConditions.All(HiddenObjectPropertyConditions.Has("fixture/a"),HiddenObjectPropertyConditions.Has("fixture/b"),HiddenObjectPropertyConditions.Has("fixture/c"));
            var task=new HiddenObjectTask("same-name","同名学习",1,rule);var presentation=new HiddenObjectTaskPresentationPlan(task,_catalog,HiddenObjectPlan.Conditions(_catalog).Compile(rule));
            foreach(string id in new[]{"fixture/a","fixture/b","fixture/c"}){StringAssert.Contains(labels[id],presentation.PlayerRule);StringAssert.Contains(labels[id],presentation.Details);}
            Assert.IsTrue(presentation.Explain(_catalog.Items[0]).Any(t=>t.Rule==labels["fixture/a"]));
        }
        [Test] public void ConsumerExampleUsesPublicApiWithTwoDistinctAnswersAndPartialDistractors()
        {
            var example=Game.HiddenObject.Samples.HiddenObjectPropertyLesson.CreateExample();
            try
            {
                example.ValidatePropertyConfiguration();var compiled=HiddenObjectPlan.Conditions(example).Compile(Game.HiddenObject.Samples.HiddenObjectPropertyLesson.RedAndRound());
                CollectionAssert.AreEqual(new[]{"apple","balloon"},example.Items.Where(i=>compiled.Evaluate(i)).Select(i=>i.Id));
                Assert.IsTrue(example.Items.Single(i=>i.Id=="plate").HasProperty(Game.HiddenObject.Samples.HiddenObjectPropertyLesson.ROUND));
                Assert.IsTrue(example.Items.Single(i=>i.Id=="ribbon").HasProperty(Game.HiddenObject.Samples.HiddenObjectPropertyLesson.RED));
                var notRed=HiddenObjectPlan.Conditions(example).Compile(Game.HiddenObject.Samples.HiddenObjectPropertyLesson.RoundButNotRed());
                CollectionAssert.AreEqual(new[]{"plate"},example.Items.Where(i=>notRed.Evaluate(i)).Select(i=>i.Id));
            }
            finally{UnityEngine.Object.DestroyImmediate(example);}
        }
        [TestCase(-1)] [TestCase(2)] public void UnknownSchemaMigrationRefusesWithoutChangingAnyField(int schema)
        {
            using(var so=new SerializedObject(_catalog)){so.FindProperty("_propertySchema").intValue=schema;so.ApplyModifiedPropertiesWithoutUndo();}
            string before=EditorJsonUtility.ToJson(_catalog);var error=Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.MigrateLegacyProperties());StringAssert.Contains("schema",error.Field);Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
        }
        [Test] public void MixedMutableAndFrozenItemsRefuseWholeAssignmentBeforeFirstWrite()
        {
            var first=_catalog.Items[0];var frozen=_catalog.Items[1].Freeze();_catalog.Configure(new[]{first,frozen},_catalog.Tags.ToArray());Migrate();string before=EditorJsonUtility.ToJson(_catalog);
            Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.AddItemProperties(new[]{first.Id,frozen.Id},new[]{"blue"}));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));Assert.IsFalse(first.HasProperty("blue"));
        }
        [Test] public void LegacyReadIsPureAndExplicitMigrationPreservesIdsAssignmentsAndConditionTruth()
        {
            string before=EditorJsonUtility.ToJson(_catalog),condition=JsonUtility.ToJson(_level.Tasks[0].Condition);
            var oldMatches=HiddenObjectPlan.MatchingItems(_level,0).Select(i=>i.Id).ToArray();var oldTags=_catalog.Items.Select(i=>i.Tags.ToArray()).ToArray();
            Assert.Greater(_catalog.Properties.Count,0);Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));Assert.AreEqual(0,_catalog.PropertySchema);
            Migrate();Assert.AreEqual(1,_catalog.PropertySchema);CollectionAssert.AreEqual(oldMatches,HiddenObjectPlan.MatchingItems(_level,0).Select(i=>i.Id));
            for(int i=0;i<oldTags.Length;i++)CollectionAssert.AreEqual(oldTags[i],_catalog.Items[i].PropertyIds);
            Assert.AreEqual(condition,JsonUtility.ToJson(_level.Tasks[0].Condition));CollectionAssert.AreEqual(_catalog.Tags,_catalog.Properties.Select(p=>p.Id));
        }
        [Test] public void BatchAssignmentIsIncrementalAndUnknownLastItemRollsBackWholeBatch()
        {
            Migrate();_catalog.RegisterPropertyGroup(new("fixture/material","材质"));_catalog.RegisterProperty(new("fixture/soft","柔软","fixture/material","表面可弯曲"));
            string first=_catalog.Items[0].Id,second=_catalog.Items[1].Id;var prior=_catalog.Items[0].Tags.ToArray();string before=EditorJsonUtility.ToJson(_catalog);
            Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.AddItemProperties(new[]{first,"missing-last"},new[]{"fixture/soft"}));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
            _catalog.AddItemProperties(new[]{first,second},new[]{"fixture/soft"});Assert.IsTrue(_catalog.Items[0].HasProperty("fixture/soft"));CollectionAssert.IsSubsetOf(prior,_catalog.Items[0].Tags);
            _catalog.RemoveItemProperties(new[]{first},new[]{"fixture/soft"});CollectionAssert.AreEqual(prior,_catalog.Items[0].Tags);Assert.IsTrue(_catalog.Items[1].HasTag("fixture/soft"));
            _catalog.SetItemProperties(second,new[]{"fixture/soft"});CollectionAssert.AreEqual(new[]{"fixture/soft"},_catalog.Items[1].Tags);
        }
        [Test] public void RenameKeepsStableIdAndDefinitionRegistrationFailuresAreAtomic()
        {
            Migrate();var old=_catalog.Properties.First(p=>p.Id=="red");_catalog.UpdatePropertyMetadata(new("red","红色",old.GroupId,"呈现红色色相"));
            Assert.AreEqual("红色",_catalog.Properties.First(p=>p.Id=="red").DisplayName);Assert.IsTrue(_catalog.Items.Any(i=>i.HasTag("red")));
            string before=EditorJsonUtility.ToJson(_catalog);Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RegisterProperty(new("red","同ID")));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
            Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RegisterProperty(new("new","新属性","missing-group")));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
            Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RegisterProperty(new("new","新属性",description:new string('x',513))));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
        }
        [Test] public void RegisteredPropertyAndGroupCannotBeDeletedWhileReferencedByItemsOrTasks()
        {
            Migrate();Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RemoveProperty("red",new[]{_level}));
            _catalog.RegisterPropertyGroup(new("fixture/group","自定义组"));_catalog.RegisterProperty(new("fixture/p","自定义属性","fixture/group"));
            Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RemovePropertyGroup("fixture/group"));
            var l=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                l.Configure("future","Future",_catalog,_level.Pool.ToArray(),new[]{new HiddenObjectTask("not-p","不具备",1,HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("fixture/p")))},HiddenObjectQueueMode.Refill,1,60,_level.Region,1);
                Assert.Throws<HiddenObjectDiagnostic>(()=>_catalog.RemoveProperty("fixture/p",new[]{l}));
                _catalog.RemoveProperty("fixture/p",Array.Empty<HiddenObjectLevel>());_catalog.RemovePropertyGroup("fixture/group");Assert.IsFalse(_catalog.Tags.Contains("fixture/p"));
            }
            finally{UnityEngine.Object.DestroyImmediate(l);}
        }
        [Test] public void AllAnyNotComposeRepeatedRootIdsDeterministicallyAndUseExistingEvaluator()
        {
            var expression=HiddenObjectPropertyConditions.All(HiddenObjectPropertyConditions.Has("red"),HiddenObjectPropertyConditions.Any(HiddenObjectPropertyConditions.Has("round"),HiddenObjectPropertyConditions.Not(HiddenObjectPropertyConditions.Has("blue"))));
            var again=HiddenObjectPropertyConditions.All(HiddenObjectPlan.TagCondition("red"),HiddenObjectPropertyConditions.Any(HiddenObjectPlan.TagCondition("round"),HiddenObjectPropertyConditions.Not(HiddenObjectPlan.TagCondition("blue"))));
            Assert.AreEqual(JsonUtility.ToJson(expression),JsonUtility.ToJson(again));Assert.AreEqual(expression.Nodes.Count,expression.Nodes.Select(n=>n.Id).Distinct().Count());
            var rule=HiddenObjectPlan.Conditions(_catalog).Compile(expression);
            foreach(var item in _catalog.Items)Assert.AreEqual(item.HasTag("red")&&(item.HasTag("round")||!item.HasTag("blue")),rule.Evaluate(item),item.Id);
        }
        [Test] public void ExpressionHelperRejectsDisconnectedCyclesAndOriginalDepthNodeBudgets()
        {
            var leaf=HiddenObjectPropertyConditions.Has("red");Assert.Throws<ArgumentException>(()=>HiddenObjectPropertyConditions.All());
            Assert.Throws<ArgumentException>(()=>HiddenObjectPropertyConditions.All(Enumerable.Repeat(leaf,64).ToArray()));
            var deep=leaf;for(int i=0;i<7;i++)deep=HiddenObjectPropertyConditions.Not(deep);Assert.Throws<ArgumentException>(()=>HiddenObjectPropertyConditions.Not(deep));
            var disconnected=new EmberConditionExpression("root",new EmberConditionNode("root","tag",new[]{new EmberConditionParameter("id",EmberConditionValueKind.Text,text:"red")}),new EmberConditionNode("unused","tag",new[]{new EmberConditionParameter("id",EmberConditionValueKind.Text,text:"blue")}));
            Assert.Throws<ArgumentException>(()=>HiddenObjectPropertyConditions.Copy(disconnected));
            Assert.Throws<ArgumentException>(()=>HiddenObjectPropertyConditions.Copy(new("root",new EmberConditionNode("root","not",null,"root"))));
        }
        [Test] public void PlanFreezesRuleNamesAssignmentsAndTraceWithoutFirstMatchingAnswerIcon()
        {
            Migrate();_catalog.UpdatePropertyMetadata(new("red","红色",description:"颜色教学说明"));var plan=Capture(out _);var task=plan.Tasks[0];
            Assert.AreEqual("红色",task.Presentation.PlayerRule);Assert.IsNull(task.Presentation.Icon);Assert.IsFalse(task.Presentation.PlayerRule.Contains("root"));
            _catalog.UpdatePropertyMetadata(new("red","更名后的颜色",description:"外部新说明"));_catalog.RemoveItemProperties(_catalog.Items.Select(i=>i.Id),new[]{"red"});
            Assert.AreEqual("红色",task.Presentation.PlayerRule);StringAssert.Contains("颜色教学说明",task.Presentation.Details);
            for(int i=0;i<plan.Items.Count;i++){Assert.AreEqual(plan.Items[i].HasProperty("red"),task.MatchesItem(i));Assert.AreEqual(task.MatchesItem(i),task.Presentation.Explain(plan.Items[i])[0].Satisfied);}
            plan.ValidateResources();
        }
        [Test] public void MetadataChangesIdentityWithoutConsumingInventoryOrOrientationStreams()
        {
            Migrate();var first=Capture(out var before);var profile=first.Items[0].Orientation.Resolve(first.Items[0].Rotation,8);float angle=profile.Sample(1001,first.Items[0].Id,0,0).Rotation;
            _catalog.UpdatePropertyMetadata(new("red","红色|:[]",description:"a|b:c;[]"));var second=Capture(out var after);
            Assert.AreNotEqual(first.ContentHash,second.ContentHash);CollectionAssert.AreEqual(before,after);Assert.AreEqual(angle,second.Items[0].Orientation.Resolve(second.Items[0].Rotation,8).Sample(1001,second.Items[0].Id,0,0).Rotation);
            _catalog.UpdatePropertyMetadata(new("red","红色|",description:":[]a|b:c;[]"));Assert.AreNotEqual(second.ContentHash,Capture(out _).ContentHash);
        }
        [Test] public void MigrationAndGroupRenamePreserveExplicitSimilarityMaskAndManualGroups()
        {
            _catalog.ConfigureTagCategories(new[]{new HiddenObjectTagDefinition("red",HiddenObjectTagCategory.Color),new HiddenObjectTagDefinition("round",HiddenObjectTagCategory.Shape)},1<<(int)HiddenObjectTagCategory.Color);
            var old=Capture(out _);Migrate();var next=Capture(out _);for(int i=0;i<old.Items.Count;i++)CollectionAssert.AreEqual(old.Items[i].SimilarityGroups,next.Items[i].SimilarityGroups);
            var group=_catalog.PropertyGroups.Single(g=>g.UseForSimilarity);_catalog.UpdatePropertyGroup(new(group.Id,"重新命名颜色组",useForSimilarity:true));var renamed=Capture(out _);
            for(int i=0;i<old.Items.Count;i++)CollectionAssert.AreEqual(old.Items[i].SimilarityGroups,renamed.Items[i].SimilarityGroups);
        }
        [Test] public void MigratedCatalogRefusesLegacyReplacementAndMetadataRenameRetainsCompatibilityCategory()
        {
            _catalog.ConfigureTagCategories(new[]{new HiddenObjectTagDefinition("red",HiddenObjectTagCategory.Color)});Migrate();string before=EditorJsonUtility.ToJson(_catalog);
            Assert.Throws<InvalidOperationException>(()=>_catalog.Configure(_catalog.Items.ToArray(),new[]{"other"}));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
            Assert.Throws<InvalidOperationException>(()=>_catalog.ConfigureTagCategories(new[]{new HiddenObjectTagDefinition("red",HiddenObjectTagCategory.Other)}));Assert.AreEqual(before,EditorJsonUtility.ToJson(_catalog));
            var old=_catalog.Properties.Single(p=>p.Id=="red");_catalog.UpdatePropertyMetadata(new("red","红色改名",old.GroupId,"新的说明"));Assert.AreEqual(HiddenObjectTagCategory.Color,_catalog.Properties.Single(p=>p.Id=="red").Category);
        }
        [Test] public void PlayerIndexRoundTripPreservesLegacyCatalogGeometryAndRejectsCorruption()
        {
            var root = new GameObject("index-test");
            root.SetActive(false);
            var previous = HiddenObjectPropertyResources.SignatureProvider;
            try
            {
                var icon = _catalog.Items[0].Sprite;
                _level.Tasks[0].ConfigurePresentation(icon);
                var sprites = new HashSet<Sprite>();
                Editor.HiddenObjectPropertyBuildGuard.Collect(sprites, _catalog, _level);
                Assert.IsTrue(sprites.Contains(icon));
                var before = Capture(out _);
                var index = root.AddComponent<HiddenObjectPropertyIndex>();
                index.Bake(sprites.ToArray());
                var copy = root.AddComponent<HiddenObjectPropertyIndex>();
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(index), copy);
                HiddenObjectPropertyResources.SignatureProvider = copy.CreateProvider();
                Assert.AreEqual(previous(icon), HiddenObjectPropertyResources.Signature(icon));
                before.ValidateResources();
                Assert.AreEqual(before.ContentHash, Capture(out _).ContentHash);
                foreach (var item in _catalog.Items)
                {
                    Assert.IsTrue(item.VerifyGeometry() && item.VerifyAssist(), item.Id);
                    Assert.AreEqual(Editor.HiddenObjectOutlineBaker.Signature(item.Sprite), item.ResourceSignature);
                }
                using var data = new SerializedObject(copy);
                data.FindProperty("_signatures").GetArrayElementAtIndex(0).FindPropertyRelative("signature").stringValue += "changed";
                data.ApplyModifiedPropertiesWithoutUndo();
                Assert.Throws<HiddenObjectDiagnostic>(() => copy.CreateProvider());
            }
            finally
            {
                HiddenObjectPropertyResources.SignatureProvider = previous;
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test] public void PlayerRejectsSwappedSpriteReferencesBeforeInitialization()
        {
            var root = new GameObject("swap-test");
            root.SetActive(false);
            try
            {
                var sprites = _catalog.Items.Select(item => item.Sprite).Distinct().Take(2).ToArray();
                Assert.AreEqual(2, sprites.Length);
                var index = root.AddComponent<HiddenObjectPropertyIndex>();
                index.Bake(sprites);
                var copy = root.AddComponent<HiddenObjectPropertyIndex>();
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(index), copy);
                using var data = new SerializedObject(copy);
                data.FindProperty("_sprites").MoveArrayElement(0, 1);
                data.ApplyModifiedPropertiesWithoutUndo();
                var error = Assert.Throws<HiddenObjectDiagnostic>(() => copy.CreateProvider());
                Assert.AreEqual("PropertyResourceChanged", error.Code);
                Assert.AreEqual("properties/index/0", error.Field);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test] public void PlayerDetectsPixelChangesWithIdenticalSpriteMetadata()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            texture.SetPixel(0, 0, Color.red);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.zero);
            var root = new GameObject("pixel-test");
            root.SetActive(false);
            var previous = HiddenObjectPropertyResources.SignatureProvider;
            try
            {
                var index = root.AddComponent<HiddenObjectPropertyIndex>();
                index.Bake(new[] { sprite });
                HiddenObjectPropertyResources.SignatureProvider = index.CreateProvider();
                Migrate();
                _catalog.UpdatePropertyMetadata(new("red", "红色", icon: sprite));
                var plan = Capture(out _);
                plan.ValidateResources();
                string original = HiddenObjectPropertyResources.PixelSignature(sprite);
                texture.SetPixel(0, 0, Color.blue);
                texture.Apply();
                Assert.AreNotEqual(original, HiddenObjectPropertyResources.PixelSignature(sprite));
                Assert.AreEqual("PropertyResourceChanged", Assert.Throws<HiddenObjectDiagnostic>(() => plan.ValidateResources()).Code);
            }
            finally
            {
                HiddenObjectPropertyResources.SignatureProvider = previous;
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test] public void IconDependencyChangeInvalidatesFrozenPresentationWithoutChangingAnswerTruth()
        {
            Migrate();var icon=_catalog.Items[0].Sprite;var previous=HiddenObjectPropertyResources.SignatureProvider;int revision=0;
            try
            {
                HiddenObjectPropertyResources.SignatureProvider=s=>previous(s)+(ReferenceEquals(s,icon)?"/fixture/"+revision:"");
                _catalog.UpdatePropertyMetadata(new("red","红色",icon:icon));var plan=Capture(out _);bool answer=plan.Tasks[0].MatchesItem(0);plan.ValidateResources();revision++;
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>plan.ValidateResources());Assert.AreEqual("PropertyResourceChanged",error.Code);Assert.AreEqual(answer,plan.Tasks[0].MatchesItem(0));Assert.AreSame(icon,plan.Tasks[0].Presentation.Icon);
            }
            finally{HiddenObjectPropertyResources.SignatureProvider=previous;}
        }
        #endregion
    }
}
