using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Ember.Core.Fsm;
using Game.PlayerData;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectRuleTests
    {
        private readonly List<UnityEngine.Object> _owned = new();
        private HiddenObjectLevel Fixture(int slots = 1, HiddenObjectQueueMode mode = HiddenObjectQueueMode.Refill, int requirement = 1)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/GameResource/HiddenObject/Sprites/red-disc.png");
            Assert.NotNull(sprite); var outline = new[] { new Vector2(-.4f,-.4f), new Vector2(.4f,-.4f), new Vector2(.4f,.4f), new Vector2(-.4f,.4f) };
            var catalog = ScriptableObject.CreateInstance<HiddenObjectCatalog>();_owned.Add(catalog);
            catalog.Configure(new[] { new HiddenObjectItem("a","A",sprite,new[]{"red","round"},outline),new HiddenObjectItem("b","B",sprite,new[]{"blue","round"},outline),new HiddenObjectItem("c","C",sprite,new[]{"blue","book"},outline)},new[]{"red","blue","round","book"});
            foreach(var it in catalog.Items){it.ConfigureAppearance(1.25f,HiddenObjectSizeClass.Small,Vector2.one,12,Array.Empty<string>());HiddenObjectOutlineBaker.Bake(it);}
            var level = ScriptableObject.CreateInstance<HiddenObjectLevel>();_owned.Add(level);
            level.Configure("fixture","Fixture",catalog,new[]{"a","b","c"},new[] {new HiddenObjectTask("round","Round",requirement,HiddenObjectPlan.TagCondition("round"),0),new HiddenObjectTask("red","Red",requirement,HiddenObjectPlan.TagCondition("red"),mode==HiddenObjectQueueMode.Grouped?1:0),new HiddenObjectTask("red-again","Red again",requirement,HiddenObjectPlan.ItemCondition("a"),mode==HiddenObjectQueueMode.Grouped?1:0)},mode,slots,60,new Rect(-30,-2.75f,60,5.5f),7);
            return level;
        }
        [TearDown] public void Cleanup() { foreach(var asset in _owned) UnityEngine.Object.DestroyImmediate(asset);_owned.Clear(); }
        [TestCase(HiddenObjectQueueMode.Refill)] [TestCase(HiddenObjectQueueMode.Grouped)]
        public void Briefing_UsesSamePlanAndInitialQueue_AndClaimsOnlyOnce(HiddenObjectQueueMode mode)
        {
            var plan=HiddenObjectPlan.Generate(Fixture(2,mode),7);
            var request=new HiddenObjectStartRequest(plan);
            using var session=new HiddenObjectSession(plan,1,prepared:true);
            Assert.AreSame(plan,request.Plan);
            CollectionAssert.AreEqual(Enumerable.Range(0,plan.Tasks.Count).Where(session.IsActive),request.FirstTasks);
            Assert.IsFalse(request.TryClaim());Assert.IsTrue(request.TryConfirm());Assert.IsFalse(request.TryConfirm());
            Assert.IsFalse(request.Cancel());Assert.IsTrue(request.TryClaim());Assert.IsFalse(request.TryClaim());
            var cancelled=new HiddenObjectStartRequest(plan);Assert.IsTrue(cancelled.Cancel());
            Assert.IsFalse(cancelled.TryConfirm());Assert.IsFalse(cancelled.TryClaim());
        }
        [Test] public void PreparedGate_BlocksClockAndActions_IndependentlyOfPauseReasons()
        {
            var plan=HiddenObjectPlan.Generate(Fixture(),7);
            using var session=new HiddenObjectSession(plan,1,prepared:true);
            session.SetPause(HiddenObjectPause.Settings|HiddenObjectPause.Tutorial|HiddenObjectPause.Focus|HiddenObjectPause.ResumeConfirmation,true);
            session.SetPause(HiddenObjectPause.Settings|HiddenObjectPause.Tutorial|HiddenObjectPause.Focus|HiddenObjectPause.ResumeConfirmation,false);
            session.Tick(30);Assert.IsFalse(session.HasStarted);Assert.IsFalse(session.CanInteract);
            Assert.IsFalse(session.TryCollect(1,First(session,"a")).Accepted);
            Assert.IsFalse(session.TryAddTime(1));Assert.IsFalse(session.TryHint(1,0,1,out _));Assert.AreEqual(0,session.TryClear(1));
            Assert.AreEqual(plan.InitialSeconds,session.RemainingSeconds);Assert.AreEqual(0,session.ActiveElapsedSeconds);
            Assert.AreEqual(plan.Hints,session.Hints);Assert.AreEqual(plan.TimeProps,session.TimeProps);Assert.AreEqual(plan.Clears,session.Clears);
            Assert.IsTrue(session.BeginPlay());Assert.AreEqual(0,session.ActiveElapsedSeconds);session.Tick(2);
            Assert.IsFalse(session.BeginPlay());Assert.AreEqual(2,session.ActiveElapsedSeconds);
            session.SetPause(HiddenObjectPause.Settings|HiddenObjectPause.ResumeConfirmation,true);session.Tick(30);
            session.SetPause(HiddenObjectPause.Settings,false);session.Tick(30);Assert.AreEqual(2,session.ActiveElapsedSeconds);
            session.SetPause(HiddenObjectPause.ResumeConfirmation,false);session.Tick(1);Assert.AreEqual(3,session.ActiveElapsedSeconds);
        }
        [Test] public void DisposedPreparedSession_CannotBeginPlay()
        {
            var session=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(),7),1,prepared:true);
            session.Dispose();Assert.IsFalse(session.BeginPlay());Assert.IsFalse(session.IsInputAllowed);
        }
        private int First(HiddenObjectSession session,string id)
        { return Enumerable.Range(0,session.Plan.Spawns.Count).First(i=>session.IsAlive(i)&&session.Plan.Items[session.Plan.Spawns[i].ItemIndex].Id==id); }
        [Test] public void PublishedState_EnablesUIAfterResume_WhileRejectingReentry()
        {
            using var session=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(),7),42);
            bool allowed=false,guarded=false;
            session.Changed+=()=>{allowed=session.IsInputAllowed;guarded=!session.CanInteract;Assert.IsFalse(session.TryAddTime(42));};
            session.SetPause(HiddenObjectPause.Settings,true);Assert.IsFalse(allowed);Assert.IsTrue(guarded);
            session.SetPause(HiddenObjectPause.Settings,false);Assert.IsTrue(allowed);Assert.IsTrue(guarded);
            Assert.IsTrue(session.CanInteract);Assert.IsTrue(session.TryAddTime(42));
        }
        [TestCase(1)] [TestCase(2)] [TestCase(3)]
        public void RefillSlots_ConsumeOnlyPreTransactionTasks(int slots)
        {
            using var session=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(slots),7),42);
            int a=First(session,"a");var delta=session.TryCollect(42,a);Assert.IsTrue(delta.Accepted);Assert.IsFalse(session.IsAlive(a));
            Assert.AreEqual(1,session.Count(0));Assert.AreEqual(slots>=2?1:0,session.Count(1));Assert.AreEqual(slots>=3?1:0,session.Count(2));
            Assert.IsFalse(session.TryCollect(42,a).Accepted);Assert.IsFalse(session.TryCollect(41,First(session,"a")).Accepted);
            Assert.AreEqual(slots*4,delta.Reward);while(session.Outcome==HiddenObjectOutcome.Running){int next=Enumerable.Range(0,session.Plan.Spawns.Count).First(session.MatchesCurrent);session.TryCollect(42,next);}
            Assert.AreEqual(HiddenObjectOutcome.Won,session.Outcome);
        }
        [Test] public void IncompleteSlotProgressSurvivesRefill()
        {
            var level=Fixture(2,requirement:2);using var session=new HiddenObjectSession(HiddenObjectPlan.Generate(level,7),1);
            session.TryCollect(1,First(session,"a"));session.TryCollect(1,First(session,"b"));Assert.AreEqual(1,session.Count(1));Assert.IsTrue(session.IsActive(1));Assert.IsTrue(session.IsActive(2));Assert.AreEqual(0,session.Count(2));
        }
        [Test] public void Grouped_WaitsForWholeGroup_AndDoesNotCreditFuture()
        {
            using var session=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(mode:HiddenObjectQueueMode.Grouped),7),1);
            session.TryCollect(1,First(session,"a"));Assert.AreEqual(0,session.Count(1));Assert.IsTrue(session.IsActive(1));Assert.IsTrue(session.IsActive(2));
            var delta=session.TryCollect(1,First(session,"a"));Assert.AreEqual(6u,delta.CompletedTasks);Assert.AreEqual(8,delta.Reward);Assert.AreEqual(HiddenObjectOutcome.Won,session.Outcome);
        }
        [TestCase(1,HiddenObjectQueueMode.Refill)] [TestCase(2,HiddenObjectQueueMode.Refill)] [TestCase(3,HiddenObjectQueueMode.Refill)] [TestCase(1,HiddenObjectQueueMode.Grouped)]
        public void EveryReachableLegalOrder_PreservesWholeQueueInventory(int slots,HiddenObjectQueueMode mode)
        {
            var plan=HiddenObjectPlan.Generate(Fixture(slots,mode,2),7);var memo=new HashSet<string>();int states=0;
            void Visit(List<int> path)
            {
                using var session=new HiddenObjectSession(plan,1);foreach(int id in path)session.TryCollect(1,id);
                string key=string.Join(",",Enumerable.Range(0,plan.Tasks.Count).Select(session.Count))+"/"+string.Join(",",Enumerable.Range(0,plan.Items.Count).Select(k=>plan.Spawns.Count(s=>s.ItemIndex==k&&session.IsAlive(s.InstanceId))));
                if(!memo.Add(key))return;states++;Assert.Less(states,10000,"bounded state enumeration");
                for(int t=0;t<plan.Tasks.Count;t++)if(session.Count(t)<plan.Tasks[t].Required)
                    Assert.GreaterOrEqual(plan.Spawns.Count(s=>session.IsAlive(s.InstanceId)&&plan.Tasks[t].MatchesItem(s.ItemIndex)),plan.Tasks[t].Required-session.Count(t));
                if(session.Outcome==HiddenObjectOutcome.Won)return;
                var choices=plan.Spawns.Where(s=>session.MatchesCurrent(s.InstanceId)).GroupBy(s=>s.ItemIndex).Select(g=>g.First().InstanceId).ToArray();Assert.IsNotEmpty(choices);
                foreach(int id in choices){path.Add(id);Visit(path);path.RemoveAt(path.Count-1);}
            }
            Visit(new List<int>());Assert.Greater(states,3);
        }
        [Test] public void Pressure_PauseAndActualElapsed_AreIndependentOfRewards()
        {
            using var s=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(),7),1);s.Tick(2);Assert.AreEqual(2,s.ActiveElapsedSeconds);
            s.SetPause(HiddenObjectPause.Settings,true);s.SetPause(HiddenObjectPause.ResumeConfirmation,true);s.Tick(100);s.SetPause(HiddenObjectPause.Settings,false);s.Tick(100);Assert.AreEqual(2,s.ActiveElapsedSeconds);
            s.SetPause(HiddenObjectPause.ResumeConfirmation,false);double before=s.RemainingSeconds;s.TryAddTime(1);Assert.AreEqual(before+s.Plan.ExtraSeconds,s.RemainingSeconds);Assert.AreEqual(2,s.ActiveElapsedSeconds);
            var wrong=s.TryCollect(1,First(s,"c"));Assert.IsTrue(wrong.Misclick);Assert.IsTrue(s.IsAlive(wrong.InstanceId));Assert.AreEqual(1,s.Misclicks);
            s.Tick(10000);Assert.AreEqual(HiddenObjectOutcome.Lost,s.Outcome);Assert.IsFalse(s.TryAddTime(1));Assert.IsFalse(s.TryCollect(1,First(s,"a")).Accepted);
        }
        [Test] public void Props_ProtectAllFutureTargets_AndResetOnNewSession()
        {
            var plan=HiddenObjectPlan.Generate(Fixture(),7);using var s=new HiddenObjectSession(plan,1);
            int targetBefore=plan.Spawns.Count(x=>s.IsNeeded(x.ItemIndex)&&s.IsAlive(x.InstanceId));Assert.Greater(s.TryClear(1),0);
            Assert.AreEqual(targetBefore,plan.Spawns.Count(x=>s.IsNeeded(x.ItemIndex)&&s.IsAlive(x.InstanceId)));
            Assert.IsTrue(s.TryHint(1,-100,1,out int target));Assert.IsTrue(s.MatchesCurrent(target));
            using var restarted=new HiddenObjectSession(plan,2);Assert.AreEqual(plan.Hints,restarted.Hints);Assert.AreEqual(plan.Clears,restarted.Clears);Assert.IsTrue(restarted.IsAlive(target));
        }
        [Test] public void FixedSeed_IsReproducible_AndDoesNotMutateUnityRandom()
        {
            var level=Fixture();var state=UnityEngine.Random.state;var a=HiddenObjectPlan.Generate(level,911);var b=HiddenObjectPlan.Generate(level,911);
            Assert.AreEqual(a.ContentHash,b.ContentHash);for(int i=0;i<a.Spawns.Count;i++){Assert.AreEqual(a.Spawns[i].Position,b.Spawns[i].Position);Assert.AreEqual(a.Spawns[i].ItemIndex,b.Spawns[i].ItemIndex);Assert.AreEqual(a.Spawns[i].Rotation,b.Spawns[i].Rotation);}
            Assert.AreEqual(JsonUtility.ToJson(state),JsonUtility.ToJson(UnityEngine.Random.state));
            long pairs=0;for(int i=0;i<a.Spawns.Count;i++)for(int j=i+1;j<a.Spawns.Count;j++){var x=a.Spawns[i];var y=a.Spawns[j];Assert.GreaterOrEqual(HiddenObjectGeometry.Distance(HiddenObjectGeometry.Transform(a.Items[x.ItemIndex],x.Position,x.Rotation,x.Scale),HiddenObjectGeometry.Transform(a.Items[y.ItemIndex],y.Position,y.Rotation,y.Scale),ref pairs,long.MaxValue)+.00001,a.Settings.Spacing);}
        }
        [TestCase("_slots",0,"BudgetInvalid")] [TestCase("_totalInstances",513,"DifficultyInvalid")]
        public void InvalidBudgets_ProduceLocatedDiagnostics(string field,int value,string code)
        {var l=Fixture();using var so=new SerializedObject(l);so.FindProperty(field).intValue=value;so.ApplyModifiedPropertiesWithoutUndo();var e=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,7));Assert.AreEqual(code,e.Code);Assert.AreEqual("fixture",e.LevelId);}
        [Test] public void NoCandidates_IsBlockedAndLocated()
        {var l=Fixture();using var so=new SerializedObject(l);var pool=so.FindProperty("_pool");pool.arraySize=1;pool.GetArrayElementAtIndex(0).stringValue="c";so.ApplyModifiedPropertiesWithoutUndo();var e=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,7));Assert.AreEqual("TaskNoCandidates",e.Code);StringAssert.Contains("round",e.Field);}
        [Test] public void MissingSprite_AndSelfCrossingOutline_AreBlocked()
        {
            var l=Fixture();using var so=new SerializedObject(l.Catalog);var item=so.FindProperty("_items").GetArrayElementAtIndex(0);var original=item.FindPropertyRelative("_sprite").objectReferenceValue;
            item.FindPropertyRelative("_sprite").objectReferenceValue=null;so.ApplyModifiedPropertiesWithoutUndo();Assert.AreEqual("GeometryNeedsBake",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,7)).Code);
            item.FindPropertyRelative("_sprite").objectReferenceValue=original;var p=item.FindPropertyRelative("_contours").GetArrayElementAtIndex(0).FindPropertyRelative("_points");var points=new[]{new Vector2(-.4f,-.4f),new Vector2(.4f,.4f),new Vector2(-.4f,.4f),new Vector2(.4f,-.4f)};p.arraySize=4;
            for(int i=0;i<4;i++)p.GetArrayElementAtIndex(i).vector2Value=points[i];so.ApplyModifiedPropertiesWithoutUndo();Assert.AreEqual(.4f,l.Catalog.Items[0].Contours[0].Points[1].y);Assert.AreEqual("OutlineInvalid",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,7)).Code);
        }
        [Test] public void ImpossibleLayout_IsBoundedAndLocated()
        {var l=Fixture();using var so=new SerializedObject(l);so.FindProperty("_region").rectValue=new Rect(0,0,2,5.5f);so.ApplyModifiedPropertiesWithoutUndo();var e=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(l,7));CollectionAssert.Contains(new[]{"LayoutCapacity","LayoutBudgetExhausted","DensityOutsideRange"},e.Code);}
        [Test] public void ConditionComposition_UsesSameMatcherAsRuntime()
        {var chapters=AssetDatabase.LoadAssetAtPath<HiddenObjectChapters>("Assets/GameResource/Resources/Config/HiddenObject/Chapters.asset");var level=chapters.Find("c02-l01");var matches=HiddenObjectPlan.MatchingItems(level,4);Assert.IsTrue(matches.Any(i=>i.Id=="red-disc"));Assert.IsFalse(matches.Any(i=>i.Id=="blue-disc"));Assert.IsTrue(matches.Any(i=>i.Id=="green-button"));}
        [Test] public void Pointer_MaxDistanceAndSecondTouchCancelCollection()
        {
            var p=new HiddenObjectPointer();p.Configure(-20,20,0);p.Down(1,Vector2.zero,5,0);p.Move(1,new Vector2(20,0),.05,.01f,1,10);p.Move(1,Vector2.zero,.1,.01f,1,10);Assert.AreEqual(-1,p.Up(1,Vector2.zero,5));
            p.Down(1,Vector2.zero,5,1);p.Down(2,Vector2.one,5,1);Assert.AreEqual(-1,p.Up(1,Vector2.zero,5));p.Down(3,Vector2.zero,5,1);Assert.AreEqual(-1,p.Up(3,Vector2.zero,5));p.Up(2,Vector2.zero,5);
            p.Down(4,Vector2.zero,5,2);Assert.AreEqual(5,p.Up(4,Vector2.zero,5));p.Down(5,Vector2.zero,5,3);Assert.AreEqual(-1,p.Up(5,Vector2.zero,6));
        }
        [Test] public void Pointer_ExponentialInertiaAndBoundary_AreFrameRateStable()
        {
            float Simulate(int rate){var p=new HiddenObjectPointer();p.Configure(-20,20,0);p.Down(1,Vector2.zero,-1,0);for(int i=1;i<=rate;i++)p.Move(1,new Vector2(i*120f/rate,0),i/(double)rate,.01f,1,10);p.Up(1,new Vector2(120,0),-1);for(int i=0;i<rate;i++)p.Tick(1f/rate,12);return p.Center;}
            Assert.That(Simulate(30),Is.EqualTo(Simulate(120)).Within(.015f));Assert.That(Simulate(60),Is.EqualTo(Simulate(120)).Within(.015f));
            var boundary=new HiddenObjectPointer();boundary.Configure(0,1,0);boundary.Down(1,Vector2.zero,-1,0);boundary.Move(1,new Vector2(-10000,0),.1,1,1,1000);boundary.Up(1,new Vector2(-10000,0),-1);for(int i=0;i<10;i++)boundary.Tick(.1f,12);Assert.AreEqual(1,boundary.Center);Assert.AreEqual(0,boundary.Velocity);
        }
        [Test] public void UnlockPolicy_UsesStableIdsAndRetainsUnknownHistory()
        {
            var chapters=AssetDatabase.LoadAssetAtPath<HiddenObjectChapters>("Assets/GameResource/Resources/Config/HiddenObject/Chapters.asset");var progress=new HiddenObjectProgress();var policy=new HiddenObjectSequentialUnlockPolicy();
            Assert.IsTrue(policy.CanEnter(chapters,progress,"c01-l01",out _));Assert.IsFalse(policy.CanEnter(chapters,progress,"c01-l02",out _));
            progress.records.Add(new HiddenObjectRecord{levelId="old-removed",completions=1,bestSeconds=10,fewestMisclicks=0});Assert.IsFalse(policy.CanEnter(chapters,progress,"c02-l01",out _));
            progress.records.Add(new HiddenObjectRecord{levelId="c01-l01",completions=1,bestSeconds=10,fewestMisclicks=0});Assert.IsTrue(policy.CanEnter(chapters,progress,"c01-l02",out _));Assert.IsFalse(policy.CanEnter(chapters,progress,"c02-l01",out _));
            progress.records.Add(new HiddenObjectRecord{levelId="c01-l02",completions=1,bestSeconds=10,fewestMisclicks=0});Assert.IsTrue(policy.CanEnter(chapters,progress,"c02-l01",out _));Assert.NotNull(progress.Find("old-removed"));
        }
        [Test] public void WinSnapshot_IsIdempotent_AndCodecRejectsIncompleteOrInvalidData()
        {
            using var s=new HiddenObjectSession(HiddenObjectPlan.Generate(Fixture(3),7),1);s.Tick(2);s.TryCollect(1,First(s,"a"));var p=new HiddenObjectProgress().WithWin(s);Assert.AreEqual(1,p.WithWin(s).Find("fixture").completions);Assert.AreEqual(2,p.Find("fixture").bestSeconds);
            var codec=new HiddenObjectProgressCodec();var encoded=codec.Encode(p);Assert.AreEqual(DecodeStatus.Decoded,codec.Decode(encoded.Payload,1).Status);
            Assert.AreEqual(DecodeStatus.DecodeFailed,codec.Decode(System.Text.Encoding.UTF8.GetBytes("{\"version\":1}"),1).Status);Assert.AreEqual(DecodeStatus.DataVersionUnsupported,codec.Decode(encoded.Payload,2).Status);
            p.records[0].bestSeconds=double.NaN;Assert.Throws<ArgumentException>(()=>codec.Encode(p));
        }
        [Test] public async Task FormalStorage_IsolatedProfile_NotFoundSaveReadAndDrain()
        {
            string taskTempRoot=Path.Combine(Path.GetTempPath(),"EmberHiddenObjectTests");
            string root=Path.GetFullPath(Path.Combine(taskTempRoot,Guid.NewGuid().ToString("N")));
            var service=new ProgressStorageService(new ProgressStoreOptions(root,"ember.hidden-object.progress",new[]{0}));
            try
            {
                Assert.IsTrue((await service.PrepareAsync()).Succeeded);var codec=new HiddenObjectProgressCodec();Assert.AreEqual(ReadStatus.NotFound,(await service.ReadAsync(0,codec).Completion).Status);
                var p=new HiddenObjectProgress();p.records.Add(new HiddenObjectRecord{levelId="c01-l01",completions=2,bestSeconds=7.5,fewestMisclicks=1});var saved=service.SaveAsync(0,p,new SaveSummary("isolated"),codec);Assert.IsTrue((await saved.Completion).Succeeded);
                var loaded=await service.ReadAsync(0,codec).Completion;Assert.IsTrue(loaded.Succeeded);Assert.AreEqual(2,loaded.Progress.Find("c01-l01").completions);
                service.AcknowledgeResults(new[]{saved.Context.RequestId});var ticket=service.BeginDrain();await service.DrainAsync(ticket);await service.StopAsync();
            }
            finally
            {
                await service.StopAsync();
                if(Directory.Exists(root))
                {
                    Assert.IsTrue(root.StartsWith(Path.GetFullPath(taskTempRoot)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
                    Assert.IsFalse((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0);
                    Assert.IsFalse(Directory.EnumerateDirectories(root,"*",SearchOption.AllDirectories).Any(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0));
                    Directory.Delete(root,true);
                }
            }
        }
    }
}
