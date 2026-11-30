using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectContinuityTrialTests
    {
        #region 内部方法
        private static T Field<T>(HiddenObjectContinuity model,string name)=>(T)typeof(HiddenObjectContinuity).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(model);
        private static void Drain(IEnumerable<bool> work){foreach(var step in work){}}
        #endregion
        #region 外部方法
        [Test] public void FinalistRollbackWithdrawsTheDonorFromIndexBeforeTheNextLocalSafe()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                var args=new object[]{level,1001,null,null};var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
                var plan=(HiddenObjectPlan)typeof(HiddenObjectPlan).GetMethod("Capture",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
                var layout=new HiddenObjectDistribution(plan,(List<int>)args[2]);var type=typeof(HiddenObjectDistribution);
                Drain((IEnumerable<bool>)type.GetMethod("Initialize",flags).Invoke(layout,null));
                var placed=(bool[])type.GetField("_placed",flags).GetValue(layout);Array.Clear(placed,0,placed.Length);
                type.GetField("_uniqueRepresentatives",flags).SetValue(layout,Array.Empty<int>());
                var move=type.GetMethod("Move",flags);var domain=type.GetMethod("Domain",flags);var rebuild=type.GetMethod("RebuildPlacementIndex",flags);var safe=type.GetMethod("PrepareContinuityFinalSafe",flags);
                move.Invoke(layout,new object[]{0,new Vector2(-10,0),plan.Region});
                move.Invoke(layout,new object[]{1,new Vector2(10,0),plan.Region});placed[0]=placed[1]=true;rebuild.Invoke(layout,null);
                Assert.IsFalse((bool)safe.Invoke(layout,new object[]{0,0,0,0,0,new Vector2(10,0)}),"First finalist has a real external blocker");
                placed[0]=false;move.Invoke(layout,new object[]{0,new Vector2(-10,0),plan.Region});placed[0]=true;rebuild.Invoke(layout,null);
                Assert.IsTrue((bool)safe.Invoke(layout,new object[]{0,0,1,0,0,new Vector2(-10,0)}),"Rollback reinserted the donor; the next local finalist must not collide with itself");
                Assert.IsFalse(placed[0]);var near=(HashSet<int>)type.GetField("_near",flags).GetValue(layout);Assert.IsFalse(near.Contains(0));
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void AlternateRepairTargetSkipsDuplicateClippedWindowsAndKeepsWorstFallback()
        {
            var worst=new Rect(0,0,2,3);var second=new Rect(5,0,2,2);var report=new HiddenObjectContinuityReport{WorstEmptyRect=worst,Windows=Array.AsReadOnly(new[]{
                new HiddenObjectWindowCoverage{View=new Rect(0,0,6,6),ThickEmptyFraction=.3f,ThickEmptyRect=worst,Coverage=.3f},
                new HiddenObjectWindowCoverage{View=new Rect(0,1,6,6),ThickEmptyFraction=.29f,ThickEmptyRect=new Rect(0,.1f,2,2.9f),Coverage=.2f},
                new HiddenObjectWindowCoverage{View=new Rect(4,0,6,6),ThickEmptyFraction=.2f,ThickEmptyRect=second,Coverage=.4f}})};
            Assert.AreEqual(worst,HiddenObjectDistribution.SelectRepairRectangle(report,.15f,false));Assert.AreEqual(second,HiddenObjectDistribution.SelectRepairRectangle(report,.15f,true));
            Assert.AreEqual(worst,HiddenObjectDistribution.SelectRepairRectangle(report,.25f,true));report.WorstEmptyRect=default;Assert.AreEqual(report.Windows[1].View,HiddenObjectDistribution.SelectRepairRectangle(report,.15f,true));
        }
        [Test] public void NativeSourceWindowRanksTheJointCurrentMaskWithoutMutationAndInvalidatesOnCommit()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                var item=level.Catalog.Items.Single(i=>i.Id=="silver-dial");var spec=new HiddenObjectViewportSpec(1,Vector2.one*100,5,"fixture.native-source");
                var plan=new HiddenObjectPlan{LevelId="native-source",Region=new Rect(0,0,5,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item})};
                var model=new HiddenObjectContinuity(plan,2);var a=new HiddenObjectSpawn(0,0,new Vector2(2,2),37,1,1.5f);var b=new HiddenObjectSpawn(1,0,new Vector2(4,4),-20,1,1.5f);
                Drain(model.SetItem(0,a));Drain(model.SetItem(1,b));Drain(model.Measure(spec));var counts=Field<ushort[]>(model,"_counts").ToArray();var prefix=Field<int[]>(model,"_prefix").ToArray();var report=model.Report;
                float cost=-1;Drain(model.NativeSourceDeficit(0,a.Position,(d,r,v)=>cost=d));
                var independent=new HiddenObjectContinuity(plan,2);Drain(independent.SetItem(1,b));Drain(independent.Measure(spec));Assert.AreEqual(independent.Report.MaximumDeficit,cost,1e-5f,"The fixture has exactly one view, so the source lower bound equals its complete independent removal measurement");
                CollectionAssert.AreEqual(counts,Field<ushort[]>(model,"_counts"));CollectionAssert.AreEqual(prefix,Field<int[]>(model,"_prefix"));Assert.AreSame(report,model.Report);
                long work=model.Work;float cachedCost=-1;Drain(model.NativeSourceDeficit(0,a.Position,(d,r,v)=>cachedCost=d));Assert.AreEqual(cost,cachedCost);Assert.AreEqual(work,model.Work);Assert.AreEqual(1,model.NativeSourceCacheHits);
                Drain(model.SetItem(1,b.WithPosition(a.Position,-1)));Drain(model.Measure(spec));Drain(model.NativeSourceDeficit(0,a.Position,(d,r,v)=>cost=d));
                var changed=new HiddenObjectContinuity(plan,2);Drain(changed.SetItem(1,b.WithPosition(a.Position,-1)));Drain(changed.Measure(spec));Assert.AreEqual(changed.Report.MaximumDeficit,cost,1e-5f);Assert.AreEqual(2,model.NativeSourceQueries);Assert.AreEqual(0,model.NativeSourceStops);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void ExactSourceEmptyQueryPreservesSharedCellsAndRechecksLaterOccupancyWithoutMutation()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                var item=level.Catalog.Items.Single(i=>i.Id=="silver-dial");var spec=new HiddenObjectViewportSpec(1,Vector2.one*100,5,"fixture.source-witness");
                var plan=new HiddenObjectPlan{LevelId="witness",Region=new Rect(0,0,5,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item})};
                var model=new HiddenObjectContinuity(plan,2);var a=new HiddenObjectSpawn(0,0,new Vector2(2,2),37,1,1.5f);var b=new HiddenObjectSpawn(1,0,new Vector2(2,2),37,1,1.5f);var rectangle=new Rect(1,1,2,2);
                Drain(model.SetItem(0,a));Drain(model.SetItem(1,b));Drain(model.Measure(spec));bool empty=true;
                var counts=Field<ushort[]>(model,"_counts").ToArray();var prefix=Field<int[]>(model,"_prefix").ToArray();var report=model.Report;
                Drain(model.EmptyWithout(0,rectangle,v=>empty=v));Assert.IsFalse(empty,"Another item's shared cells must remain occupied");
                CollectionAssert.AreEqual(counts,Field<ushort[]>(model,"_counts"));CollectionAssert.AreEqual(prefix,Field<int[]>(model,"_prefix"));Assert.AreSame(report,model.Report);
                Drain(model.SetItem(1,b.WithPosition(new Vector2(4,4),-1)));Drain(model.Measure(spec));Drain(model.EmptyWithout(0,rectangle,v=>empty=v));Assert.IsTrue(empty);
                Drain(model.SetItem(1,b));Drain(model.Measure(spec));Drain(model.EmptyWithout(0,rectangle,v=>empty=v));Assert.IsFalse(empty,"A previous epoch's empty witness cannot survive a new external occupant without rechecking");
                Assert.Greater(model.SourceWitnessWork,0);Assert.AreEqual(0,model.SourceWitnessStops);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void WritableTrialKeepsMainOccupancyAndReportOnCancel_AndJointMaskMatchesIndependentRebuild()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                var item=level.Catalog.Items.Single(i=>i.Id=="silver-dial");var spec=new HiddenObjectViewportSpec(1,Vector2.one*100,5,"fixture.trial");
                var plan=new HiddenObjectPlan{LevelId="trial",Region=new Rect(0,0,5,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item})};
                var main=new HiddenObjectContinuity(plan,2);var a=new HiddenObjectSpawn(0,0,new Vector2(2,2),37,1,1.5f);var b=new HiddenObjectSpawn(1,0,new Vector2(2.2f,2.2f),-20,1,1.5f);
                Drain(main.SetItem(0,a));Drain(main.SetItem(1,b));Drain(main.Measure(spec));var report=main.Report;
                var counts=Field<ushort[]>(main,"_counts").ToArray();var prefix=Field<int[]>(main,"_prefix").ToArray();var cells=Field<List<int>[]>(main,"_instanceCells").ToArray();long beforeWork=main.Work;
                using(var copy=main.CreateWritableTrial(_=>Assert.Fail("Incomplete copy must not publish")).GetEnumerator()){Assert.IsTrue(copy.MoveNext());}
                CollectionAssert.AreEqual(counts,Field<ushort[]>(main,"_counts"));Assert.AreSame(report,main.Report);Assert.Greater(main.Work,beforeWork);
                HiddenObjectContinuity trial=null;Drain(main.CreateWritableTrial(v=>trial=v));Assert.NotNull(trial);
                Assert.AreNotSame(Field<ushort[]>(main,"_counts"),Field<ushort[]>(trial,"_counts"));Assert.AreNotSame(Field<List<int>[]>(main,"_instanceCells"),Field<List<int>[]>(trial,"_instanceCells"));
                var movedA=a.WithPosition(new Vector2(1,1),-1);var movedB=b.WithPosition(new Vector2(3.7f,3.5f),-1);
                using(var move=trial.SetItem(0,movedA).GetEnumerator()){Assert.IsTrue(move.MoveNext());main.AbsorbTrialCosts(trial);}
                CollectionAssert.AreEqual(counts,Field<ushort[]>(main,"_counts"));CollectionAssert.AreEqual(prefix,Field<int[]>(main,"_prefix"));Assert.AreSame(report,main.Report);
                Drain(trial.SetItem(0,movedA));Drain(trial.SetItem(1,movedB));Drain(trial.Measure(spec));main.AbsorbTrialCosts(trial);
                var independent=new HiddenObjectContinuity(plan,2);Drain(independent.SetItem(0,movedA));Drain(independent.SetItem(1,movedB));Drain(independent.Measure(spec));
                CollectionAssert.AreEqual(Field<ushort[]>(independent,"_counts"),Field<ushort[]>(trial,"_counts"));
                Assert.AreEqual(independent.Report.MaxThickEmptyRectFraction,trial.Report.MaxThickEmptyRectFraction);Assert.AreEqual(independent.Report.GlobalCoverage,trial.Report.GlobalCoverage);
                CollectionAssert.AreEqual(counts,Field<ushort[]>(main,"_counts"));CollectionAssert.AreEqual(prefix,Field<int[]>(main,"_prefix"));
                var afterCells=Field<List<int>[]>(main,"_instanceCells");for(int i=0;i<2;i++)Assert.AreSame(cells[i],afterCells[i]);Assert.AreSame(report,main.Report);Assert.Greater(main.Work,beforeWork);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        #endregion
    }
}
