using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;
namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectAdaptiveContractTests
    {
        private const BindingFlags PrivateInstance=BindingFlags.Instance|BindingFlags.NonPublic;
        private static IEnumerable<bool> BuilderSteps(HiddenObjectAdaptiveBuilder b,string name,params object[] args)
            =>(IEnumerable<bool>)typeof(HiddenObjectAdaptiveBuilder).GetMethod(name,PrivateInstance).Invoke(b,args);
        [Test] public void StableSchedule_MatchesOriginalKeysTiesDependenciesAndCancellation()
        {
            int cases=0;long maximum=0;
            foreach(int n in new[]{0,1,2,31,120,150,180,512})foreach(int mode in new[]{0,1,2,3})
            {
                var keys=new HiddenObjectAdaptiveBuilder.ScheduleKey[n];var parents=new int[n];
                for(int i=0;i<n;i++){float size=mode==0?1:mode==1?i%3:mode==2?(i%13==0?float.NaN:i%5):i*.125f;keys[i]=new HiddenObjectAdaptiveBuilder.ScheduleKey(i,size,mode==0||i%3==0,mode==0?0:HiddenObjectRandom.Mix((uint)i^2202));parents[i]=n>0&&i%7==0?(i*17+3)%n:-1;}
                var original=Enumerable.Range(0,n).OrderByDescending(i=>keys[i].footprint).ThenByDescending(i=>keys[i].target).ThenBy(i=>keys[i].mix).ToArray();var expected=new List<int>();var available=new HashSet<int>();var expectedDependencies=new Dictionary<int,int>();
                foreach(int largest in original){if(available.Contains(largest))continue;int parent=parents[largest];if(parent>=0&&!available.Contains(parent)){expectedDependencies[parent]=largest;expected.Add(parent);available.Add(parent);}expected.Add(largest);available.Add(largest);}
                var actualDependencies=new Dictionary<int,int>();int[] actual=null;long paid=0;var ledger=new HiddenObjectLayoutLedger("schedule-fixture",32000000,1);long fee=HiddenObjectAdaptiveBuilder.ScheduleUpper(n);ledger.Visit(fee,"schedule/full-upper");
                foreach(var step in HiddenObjectAdaptiveBuilder.StableSchedule(keys,parents,v=>actual=v,(p,c)=>actualDependencies[p]=c))paid++;
                CollectionAssert.AreEqual(expected,actual);CollectionAssert.AreEquivalent(expectedDependencies,actualDependencies);Assert.GreaterOrEqual(fee,(long)n*n);Assert.AreEqual(fee,ledger.Used);maximum=Math.Max(maximum,fee);cases++;
            }
            var input=Enumerable.Range(0,512).Select(i=>new HiddenObjectAdaptiveBuilder.ScheduleKey(i,i%5,i%2==0,(uint)i)).ToArray();var none=Enumerable.Repeat(-1,512).ToArray();
            foreach(int pulses in new[]{1,3,17}){bool published=false;var steps=HiddenObjectAdaptiveBuilder.StableSchedule(input,none,v=>published=true,(p,c)=>{}).GetEnumerator();for(int i=0;i<pulses;i++)Assert.IsTrue(steps.MoveNext());steps.Dispose();Assert.IsFalse(published);}
            var tiny=new HiddenObjectLayoutLedger("schedule-tiny",HiddenObjectAdaptiveBuilder.ScheduleUpper(150)-1,1);Assert.Throws<HiddenObjectDiagnostic>(()=>tiny.Visit(HiddenObjectAdaptiveBuilder.ScheduleUpper(150),"schedule/full-upper"));Assert.AreEqual(0,tiny.Used);
        }

        [Test] public void TargetPrefix_MatchesOriginalIntersectionBandsAreaTiesAndCancellation()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();level.ConfigureAdaptive(HiddenObjectDifficulty.Normal);int cases=0;
            try
            {
                foreach(int n in new[]{0,1,32,120,150,180,240})foreach(bool grouped in new[]{false,true})foreach(bool ties in new[]{false,true})
                {
                    var points=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};var items=Enumerable.Range(0,8).Select(i=>{var item=new HiddenObjectItem("prefix-"+i,"owned",null,Array.Empty<string>(),points);typeof(HiddenObjectItem).GetField("_contours",PrivateInstance).SetValue(item,new[]{new HiddenObjectContour(points)});return item.Freeze();}).ToArray();
                    bool Match(int t,int i)=>t==0?i<2:t==1?i==1||i==2:t==2?i==3:t==3?i==2||i==4:i==4||i==5;
                    var inventory=Enumerable.Range(0,n).Select(i=>i%8).ToList();var tasks=n<32?Array.Empty<HiddenObjectTaskPlan>():Enumerable.Range(0,n<120?3:5).Select(t=>new HiddenObjectTaskPlan(new HiddenObjectTask("task-"+t,"owned",2,null,t>=2?1:0),Enumerable.Range(0,8).Select(i=>Match(t,i)).ToArray(),"owned"){Supply=inventory.Count(i=>Match(t,i))}).ToArray();
                    var plan=new HiddenObjectPlan{LevelId="prefix-fixture",Seed=2202,Settings=HiddenObjectEffectiveSettings.Resolve(level),Adaptive=level.Adaptive,Items=Array.AsReadOnly(items),Tasks=Array.AsReadOnly(tasks),Mode=grouped?HiddenObjectQueueMode.Grouped:HiddenObjectQueueMode.Refill,Slots=2};var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,76800);
                    using(var builder=new HiddenObjectAdaptiveBuilder(plan,inventory,ledger))
                    {
                        var type=typeof(HiddenObjectAdaptiveBuilder);var poses=(IList)type.GetField("_poses",PrivateInstance).GetValue(builder);var poseType=type.GetNestedType("Pose",BindingFlags.NonPublic);Action<object,string,object> set=(o,k,v)=>poseType.GetField(k,PrivateInstance).SetValue(o,v);Func<object,string,object> get=(o,k)=>poseType.GetField(k,PrivateInstance).GetValue(o);
                        for(int i=0;i<n;i++){var p=Activator.CreateInstance(poseType,true);set(p,"band",-77);set(p,"near",-88);set(p,"target",tasks.Any(t=>t.MatchesItem(inventory[i])));set(p,"area",ties?(i%11==0?float.NaN:i%3):i*.125f);set(p,"footprint",i%7+.25f);poses.Add(p);}
                        var zones=new HiddenObjectSearchZones(new HiddenObjectScrollFrame(HiddenObjectScrollMode.Horizontal,new Rect(0,0,50,10),new Vector2(10,10)));type.GetField("_zones",PrivateInstance).SetValue(builder,zones);
                        var bands=Enumerable.Repeat(-1,n).ToArray();var near=Enumerable.Repeat(-1,n).ToArray();var reps=new List<int>();
                        for(int t=0;t<tasks.Length;t++)
                        {
                            var task=tasks[t];var matches=Enumerable.Range(0,n).Where(i=>task.MatchesItem(inventory[i])).ToArray();bool first=grouped?task.Group==0:t<2;int need=first?Math.Min(task.Supply,Math.Max(1,Mathf.CeilToInt(task.Required*plan.Settings[HiddenObjectSetting.FirstScreenFraction]))):0;need-=matches.Count(i=>bands[i]==0);foreach(int i in matches.Where(i=>bands[i]<0).Take(Math.Max(0,need)))bands[i]=0;
                            int required=Math.Min(task.Supply,Math.Min(zones.Count,(int)plan.Settings[HiddenObjectSetting.TargetBands]));for(int b=0;b<required;b++){if(matches.Where(i=>bands[i]>=0).Select(i=>bands[i]).Distinct().Count()>=required)break;int band=required==1?0:Mathf.RoundToInt(b*(zones.Count-1f)/(required-1));if(matches.Any(i=>bands[i]==band))continue;bands[matches.First(i=>bands[i]<0)]=band;}reps.Add(matches.First(i=>bands[i]>=0));
                        }
                        var distractors=Enumerable.Range(0,n).Where(i=>!(bool)get(poses[i],"target")).OrderBy(i=>(float)get(poses[i],"area")).ToArray();int next=0;foreach(int rep in reps.Distinct())for(int k=0;k<(int)plan.Settings[HiddenObjectSetting.NeighbourMin];k++)near[distractors[next++]]=rep;
                        var method=type.GetMethod("AllocateTargets",PrivateInstance);var sequence=(IEnumerable<bool>)method.Invoke(builder,null);if(n>=32){using(var cancel=sequence.GetEnumerator()){Assert.IsTrue(cancel.MoveNext());}Assert.IsTrue(poses.Cast<object>().All(p=>(int)get(p,"band")==-77));Assert.IsNull(type.GetField("_order",PrivateInstance).GetValue(builder));}
                        foreach(bool step in (IEnumerable<bool>)method.Invoke(builder,null)){}CollectionAssert.AreEqual(bands,poses.Cast<object>().Select(p=>(int)get(p,"band")));CollectionAssert.AreEqual(near,poses.Cast<object>().Select(p=>(int)get(p,"near")));CollectionAssert.AreEqual(reps,(IEnumerable<int>)type.GetField("_representatives",PrivateInstance).GetValue(builder));
                        var sorted=Enumerable.Range(0,n).OrderByDescending(i=>(float)get(poses[i],"footprint")).ThenByDescending(i=>(bool)get(poses[i],"target")).ThenBy(i=>HiddenObjectRandom.Mix((uint)i^2202));var expected=new List<int>();var available=new HashSet<int>();var deps=new Dictionary<int,int>();foreach(int id in sorted){if(available.Contains(id))continue;int parent=near[id];if(parent>=0&&!available.Contains(parent)){expected.Add(parent);available.Add(parent);deps[parent]=id;}expected.Add(id);available.Add(id);}CollectionAssert.AreEqual(expected,(int[])type.GetField("_order",PrivateInstance).GetValue(builder));CollectionAssert.AreEquivalent(deps,(Dictionary<int,int>)type.GetField("_dependencyFor",PrivateInstance).GetValue(builder));cases++;
                        if(n==150){long cost=HiddenObjectAdaptiveBuilder.TargetPrefixUpper(n,tasks.Length,zones.Count);ledger.Visit(ledger.Free-cost+1,"fixture/drain");using var rejected=((IEnumerable<bool>)method.Invoke(builder,null)).GetEnumerator();Assert.Throws<HiddenObjectDiagnostic>(()=>rejected.MoveNext());CollectionAssert.AreEqual(bands,poses.Cast<object>().Select(p=>(int)get(p,"band")));}
                    }
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }

        [Test] public void BuilderConstructor_LegalItemSucceedsInvalidVertexCountIsDiagnosticAndPaid()
        {
            var level=UnityEngine.ScriptableObject.CreateInstance<HiddenObjectLevel>();var rows=new List<object>();
            try
            {
                level.ConfigureAdaptive(HiddenObjectDifficulty.Normal);
                foreach(int count in new[]{4,0,513})
                {
                    var points=new UnityEngine.Vector2[count];for(int i=0;i<count;i++)points[i]=new UnityEngine.Vector2(i%2,i/2);
                    var item=new HiddenObjectItem("owned-constructor-item","owned",null,Array.Empty<string>(),points);
                    typeof(HiddenObjectItem).GetField("_contours",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(item,new[]{new HiddenObjectContour(points)});
                    var plan=new HiddenObjectPlan{LevelId="constructor-fixture",Settings=HiddenObjectEffectiveSettings.Resolve(level),Adaptive=level.Adaptive,Items=Array.AsReadOnly(new[]{item.Freeze()})};
                    var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,76800);long before=ledger.Used;
                    if(count==4)
                    {
                        using(var builder=new HiddenObjectAdaptiveBuilder(plan,new List<int>{0},ledger))
                        {Assert.IsNotNull(plan.AdaptiveReport);Assert.AreSame(plan.AdaptiveReport,builder.Report);Assert.AreEqual(4,((int[])typeof(HiddenObjectAdaptiveBuilder).GetField("_itemVertices",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(builder))[0]);}
                        rows.Add(new{count,accepted=true,code="",visits=ledger.Used});
                    }
                    else
                    {
                        var error=Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectAdaptiveBuilder(plan,new List<int>{0},ledger));
                        Assert.AreEqual("ShapeVertexBudget",error.Code);Assert.AreEqual(plan.LevelId,error.LevelId);Assert.AreEqual("item/0",error.Field);Assert.IsNull(plan.AdaptiveReport);
                        rows.Add(new{count,accepted=false,code=error.Code,visits=ledger.Used,exception=error.ToString()});
                    }
                    Assert.Greater(ledger.Used,before);Assert.AreEqual(0,ledger.CleanupDebt);Assert.AreEqual(0,ledger.MandatoryRemaining);
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }

        [Test] public void BuildUpperCache_AllLegalCountsExactPaidIndependentAndCancelledMissUnpublished()
        {
            var ledger=new HiddenObjectLayoutLedger("cache-fixture",32000000,1);long before=ledger.Used;bool cancel=false;
            using(var cache=new HiddenObjectShape.BuildSourceUpperCache(n=>{ledger.Visit(n,"cache/fixture");if(cancel&&n>4)throw new OperationCanceledException();}))
            {
                for(int n=1;n<=512;n++)Assert.AreEqual(HiddenObjectShape.BuildSourceUpper(n),cache.Get(n));
                long missed=ledger.Used;for(int n=1;n<=512;n++)Assert.AreEqual(HiddenObjectShape.BuildSourceUpper(n),cache.Get(n));
                Assert.AreEqual(512,cache.Hits);Assert.AreEqual(512,cache.Misses);Assert.AreEqual(512*4,ledger.Used-missed);
                Assert.Throws<ArgumentOutOfRangeException>(()=>cache.Get(0));Assert.Throws<ArgumentOutOfRangeException>(()=>cache.Get(513));
            }
            var first=new HiddenObjectShape.BuildSourceUpperCache(n=>{ledger.Visit(n,"cache/cancel");if(cancel&&n>4)throw new OperationCanceledException();});
            cancel=true;long spent=ledger.Used;Assert.Throws<OperationCanceledException>(()=>first.Get(97));Assert.AreEqual(0,first.Misses);Assert.Greater(ledger.Used,spent);
            cancel=false;Assert.AreEqual(HiddenObjectShape.BuildSourceUpper(97),first.Get(97));Assert.AreEqual(1,first.Misses);first.Dispose();Assert.Throws<ObjectDisposedException>(()=>first.Get(97));
            using(var second=new HiddenObjectShape.BuildSourceUpperCache(n=>ledger.Visit(n,"cache/new-owner"))){Assert.AreEqual(HiddenObjectShape.BuildSourceUpper(97),second.Get(97));Assert.AreEqual(1,second.Misses);Assert.AreEqual(0,second.Hits);}
            Assert.Greater(ledger.Used,before);var tiny=new HiddenObjectLayoutLedger("tiny",1,1);Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectShape.BuildSourceUpperCache(n=>tiny.Visit(n,"cache/init")));Assert.AreEqual(0,tiny.Used);
        }

        [Test] public void EntryLedger_PrepaidResolveIdentityBudgetAndExclusiveStateWithoutJob()
        {
            var level=UnityEditor.AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l02.asset");var entry=new HiddenObjectLayoutLedger("c01-l02",HiddenObjectGenerationJob.AdaptiveWorkBudget,76800);
            Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76800,entry)).Code);
            entry.Visit(HiddenObjectGenerationJob.ENTRY_PREFLIGHT_UPPER,HiddenObjectGenerationJob.ENTRY_PREFLIGHT_PHASE);
            Assert.AreEqual(4096,entry.Used);Assert.AreEqual(64_000_000-4096,entry.Free);var context=new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,0);var window=HiddenObjectWindowSnapshot.Resolve(level,null,context);
            HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76800,entry);Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("different",76800,entry)).Code);Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76801,entry)).Code);
            entry.OwnCleanup(1);Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76800,entry)).Code);entry.CompleteCleanup(1);Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76800,entry)).Code);
            var low=new HiddenObjectLayoutLedger("low",4095,76800);bool resolved=false;Assert.Throws<HiddenObjectDiagnostic>(()=>{low.Visit(HiddenObjectGenerationJob.ENTRY_PREFLIGHT_UPPER,HiddenObjectGenerationJob.ENTRY_PREFLIGHT_PHASE);resolved=true;});Assert.IsFalse(resolved);Assert.AreEqual(0,low.Used);
            var oldCap=new HiddenObjectLayoutLedger("c01-l02",32_000_000,76800);oldCap.Visit(HiddenObjectGenerationJob.ENTRY_PREFLIGHT_UPPER,HiddenObjectGenerationJob.ENTRY_PREFLIGHT_PHASE);Assert.AreEqual("EntryLedgerOwner",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectGenerationJob.RequirePrepaidEntry("c01-l02",76800,oldCap)).Code);
        }

        [Test] public void AdaptiveWorkBudget_DefaultJobFallbackAndNativeModelRemainSeparate()
        {
            Assert.AreEqual(64_000_000,HiddenObjectGenerationJob.AdaptiveWorkBudget);
            var level=UnityEngine.ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                foreach(var difficulty in new[]{HiddenObjectDifficulty.Easy,HiddenObjectDifficulty.Normal,HiddenObjectDifficulty.Hard})
                {level.ConfigureAdaptive(difficulty);Assert.AreEqual(32_000_000,HiddenObjectEffectiveSettings.Resolve(level)[HiddenObjectSetting.ContinuityCellBudget]);}
                level.ConfigureAdaptive(HiddenObjectDifficulty.Normal);
                HiddenObjectLayoutLedger jobLedger;
                using(var job=new HiddenObjectGenerationJob(level,1))
                {jobLedger=job.ReportLedger;Assert.AreEqual(HiddenObjectGenerationJob.AdaptiveWorkBudget,jobLedger.Limit);Assert.AreEqual(4096,jobLedger.CleanupDebt);Assert.AreEqual(jobLedger.Limit-jobLedger.Used-jobLedger.CleanupDebt,jobLedger.Free);}
                Assert.AreEqual(0,jobLedger.CleanupDebt);Assert.AreEqual(0,jobLedger.MandatoryRemaining);
                var points=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};var item=new HiddenObjectItem("cap-fixture","owned",null,Array.Empty<string>(),points);
                typeof(HiddenObjectItem).GetField("_contours",PrivateInstance).SetValue(item,new[]{new HiddenObjectContour(points)});
                var plan=new HiddenObjectPlan{LevelId="cap-fixture",Settings=HiddenObjectEffectiveSettings.Resolve(level),Adaptive=level.Adaptive,Items=Array.AsReadOnly(new[]{item.Freeze()})};
                using(var builder=new HiddenObjectAdaptiveBuilder(plan,new List<int>{0}))
                {var ledger=(HiddenObjectLayoutLedger)typeof(HiddenObjectAdaptiveBuilder).GetField("_ledger",PrivateInstance).GetValue(builder);Assert.AreEqual(HiddenObjectGenerationJob.AdaptiveWorkBudget,ledger.Limit);}
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }

        [Test] public void ReserveLifecycle_RealInitialNullZonesThenStaleGrowthFillAndFinalWithoutJob()
        {
            var original=UnityEditor.AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l02.asset");var rows=new List<object>();
            foreach(var mode in new[]{HiddenObjectScrollMode.Horizontal,HiddenObjectScrollMode.Vertical,HiddenObjectScrollMode.Both})
            {
                var level=UnityEngine.Object.Instantiate(original);level.hideFlags=HideFlags.HideAndDontSave;
                try
                {
                    level.ConfigureAdaptive(HiddenObjectDifficulty.Normal,mode);var context=new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,0);var window=HiddenObjectWindowSnapshot.Resolve(level,null,context);var plan=HiddenObjectPlan.Capture(level,2202,out var inventory,new HiddenObjectEntryOptions(windowSnapshot:window));var ledger=new HiddenObjectLayoutLedger("reserve-owned-fixture",32000000,76800);
                    using(var builder=new HiddenObjectAdaptiveBuilder(plan,inventory,ledger))
                    {
                        var type=typeof(HiddenObjectAdaptiveBuilder);var zoneField=type.GetField("_zones",PrivateInstance);var random=UnityEngine.Random.state;Assert.IsNull(zoneField.GetValue(builder));
                        foreach(bool pulse in BuilderSteps(builder,"PrepareBase")){}
                        Assert.IsNull(zoneField.GetValue(builder));Assert.Greater(ledger.MandatoryRemaining,0);long first=builder.Report.OwnedBytesUpper;Assert.Greater(first,HiddenObjectAdaptiveBuilder.TargetPrefixBytes(inventory.Count,plan.Tasks.Count,24));Assert.AreEqual(random,UnityEngine.Random.state);
                        var oldZones=new HiddenObjectSearchZones(plan.ScrollFrame);zoneField.SetValue(builder,oldZones);int steps=0;do{plan.Region=(Rect)type.GetMethod("NextRegion",PrivateInstance).Invoke(builder,null);steps++;}while(new HiddenObjectSearchZones(plan.ScrollFrame).Count==oldZones.Count&&steps<6);
                        int current=new HiddenObjectSearchZones(plan.ScrollFrame).Count;Assert.AreNotEqual(oldZones.Count,current);Assert.LessOrEqual(current,24);foreach(bool pulse in BuilderSteps(builder,"ReserveFinal",false)){}Assert.AreSame(oldZones,zoneField.GetValue(builder));long growth=builder.Report.OwnedBytesUpper;
                        int species=Enumerable.Range(0,plan.Items.Count).First(i=>plan.Items[i].SizeClass==HiddenObjectSizeClass.Small&&plan.Tasks.All(t=>!t.MatchesItem(i)));var poses=(IList)type.GetField("_poses",PrivateInstance).GetValue(builder);poses.Add(type.GetMethod("MakePose",PrivateInstance).Invoke(builder,new object[]{species,poses.Count,true}));
                        foreach(bool pulse in BuilderSteps(builder,"ReserveFinal",false)){}long fill=builder.Report.OwnedBytesUpper;Assert.Greater(fill,growth);foreach(bool pulse in BuilderSteps(builder,"ReserveFinal",true)){}Assert.AreSame(oldZones,zoneField.GetValue(builder));Assert.AreEqual(random,UnityEngine.Random.state);Assert.LessOrEqual(builder.Report.OwnedBytesUpper,64L*1024*1024);
                        rows.Add(new{mode=mode.ToString(),initialNullAfterReserve=true,oldZones=oldZones.Count,currentZones=current,regionGrowthSteps=steps,firstOwned=first,growthOwned=growth,fillOwned=fill,finalOwned=builder.Report.OwnedBytesUpper,used=ledger.Used,mandatory=ledger.MandatoryRemaining,visitsNeverRefunded=true});
                    }
                    Assert.AreEqual(0,ledger.MandatoryRemaining);
                }
                finally{UnityEngine.Object.DestroyImmediate(level);}
            }
        }

        [Test] public void ReserveLifecycle_AllLegalZoneCountsBoundedAndEarlyCancelBudgetMonotone()
        {
            int cases=0;var visible=new Vector2(10,10);foreach(var mode in new[]{HiddenObjectScrollMode.Horizontal,HiddenObjectScrollMode.Vertical,HiddenObjectScrollMode.Both})foreach(float x in new[]{1f,1.99999f,2f,2.00001f,2.5f,3f,3.99999f,4f,4.99999f,5f})foreach(float y in new[]{1f,1.99999f,2f,2.00001f,2.5f,3f,4f,5f})
            {if(mode==HiddenObjectScrollMode.Horizontal&&y!=1||mode==HiddenObjectScrollMode.Vertical&&x!=1||mode==HiddenObjectScrollMode.Both&&(x>2.5f||y>2.5f||x*y>5))continue;var zones=new HiddenObjectSearchZones(new HiddenObjectScrollFrame(mode,new Rect(0,0,x*10,y*10),visible));Assert.LessOrEqual(zones.Count,24);Assert.GreaterOrEqual(HiddenObjectAdaptiveBuilder.TargetPrefixBytes(150,5,24),HiddenObjectAdaptiveBuilder.TargetPrefixBytes(150,5,zones.Count));cases++;}
            var level=UnityEditor.AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l02.asset");var context=new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,0);var plan=HiddenObjectPlan.Capture(level,2202,out var inventory,new HiddenObjectEntryOptions(windowSnapshot:HiddenObjectWindowSnapshot.Resolve(level,null,context)));var ledger=new HiddenObjectLayoutLedger("reserve-cancel",32000000,76800);
            using(var builder=new HiddenObjectAdaptiveBuilder(plan,inventory,ledger)){using var steps=BuilderSteps(builder,"PrepareBase").GetEnumerator();Assert.IsTrue(steps.MoveNext());long used=ledger.Used;steps.Dispose();Assert.GreaterOrEqual(ledger.Used,used);}Assert.AreEqual(0,ledger.MandatoryRemaining);
            var low=new HiddenObjectLayoutLedger("reserve-low",32000000,76800);using(var builder=new HiddenObjectAdaptiveBuilder(plan,inventory,low)){low.Visit(low.Free,"fixture/drain");long used=low.Used;using var steps=BuilderSteps(builder,"PrepareBase").GetEnumerator();Assert.Throws<HiddenObjectDiagnostic>(()=>{while(steps.MoveNext()){};});Assert.AreEqual(used,low.Used);}Assert.AreEqual(0,low.MandatoryRemaining);
        }
    }
}
