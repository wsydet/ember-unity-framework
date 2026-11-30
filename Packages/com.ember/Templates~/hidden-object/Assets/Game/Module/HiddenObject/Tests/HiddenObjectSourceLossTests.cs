using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectSourceLossTests
    {
        private static T Field<T>(HiddenObjectContinuity value,string name)=>(T)typeof(HiddenObjectContinuity).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(value);
        [TestCase(HiddenObjectScrollMode.Vertical)]
        [TestCase(HiddenObjectScrollMode.Both)]
        public void VirtualRemovalPreservesSharedCellsAndAllOccupancyStateIncludingCancellation(HiddenObjectScrollMode mode)
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var spec=new HiddenObjectViewportSpec(1,Vector2.one*(mode==HiddenObjectScrollMode.Both?300:235),mode==HiddenObjectScrollMode.Both?6.875f:5.5f,"fixture.source-loss",2,mode);
            var region=mode==HiddenObjectScrollMode.Both?new Rect(-11,-7.5f,22,15):new Rect(-2.75f,-30,5.5f,60);
            var plan=HiddenObjectPlan.Capture(source,1001,out _,new HiddenObjectEntryOptions(mode,spec,region));
            int item=Enumerable.Range(0,plan.Items.Count).First(i=>plan.Items[i].Id=="red-disc");
            var donor=new HiddenObjectSpawn(0,item,Vector2.zero,0,1);var shared=new HiddenObjectSpawn(1,item,Vector2.zero,0,1);
            var continuity=new HiddenObjectContinuity(plan,2);
            foreach(var step in continuity.SetItem(0,donor)){}foreach(var step in continuity.SetItem(1,shared)){}foreach(var step in continuity.Measure(spec)){}
            void AssertReadOnly(Action action)
            {
                var counts=(ushort[])Field<ushort[]>(continuity,"_counts").Clone();var prefix=(int[])Field<int[]>(continuity,"_prefix").Clone();var stamps=(int[])Field<int[]>(continuity,"_stamps").Clone();
                var cells=Field<List<int>[]>(continuity,"_instanceCells").Select(v=>v.ToArray()).ToArray();var changed=Field<List<Rect>>(continuity,"_changedBounds").ToArray();var report=continuity.Report;long work=continuity.Work;
                action();
                CollectionAssert.AreEqual(counts,Field<ushort[]>(continuity,"_counts"));CollectionAssert.AreEqual(prefix,Field<int[]>(continuity,"_prefix"));CollectionAssert.AreEqual(stamps,Field<int[]>(continuity,"_stamps"));
                for(int i=0;i<cells.Length;i++)CollectionAssert.AreEqual(cells[i],Field<List<int>[]>(continuity,"_instanceCells")[i]);
                CollectionAssert.AreEqual(changed,Field<List<Rect>>(continuity,"_changedBounds"));Assert.AreSame(report,continuity.Report);Assert.Greater(continuity.Work,work);
            }
            AssertReadOnly(()=>{using var query=continuity.SourceLossExcluding(0,_=>Assert.Fail("Partial query must not publish value")).GetEnumerator();Assert.IsTrue(query.MoveNext());});
            float sharedLoss=-1;AssertReadOnly(()=>{foreach(var step in continuity.SourceLossExcluding(0,v=>sharedLoss=v)){} });Assert.AreEqual(0,sharedLoss);
            float sameMax=-1,sameSum=-1,farMax=-1,farSum=-1;
            AssertReadOnly(()=>{foreach(var step in continuity.CandidateSourceObjective(0,donor,(a,b,k)=>{sameMax=a;sameSum=b;})){} });
            AssertReadOnly(()=>{using var query=continuity.CandidateSourceObjective(0,donor.WithPosition(new Vector2(0,4),-1),(a,b,k)=>Assert.Fail("Cancelled joint query must not publish")).GetEnumerator();Assert.IsTrue(query.MoveNext());});
            AssertReadOnly(()=>{foreach(var step in continuity.CandidateSourceObjective(0,donor.WithPosition(new Vector2(0,4),-1),(a,b,k)=>{farMax=a;farSum=b;})){} });
            Assert.GreaterOrEqual(sameMax,0);Assert.GreaterOrEqual(farMax,0);Assert.Less(farSum,sameSum,"With all original alpha retained by the shared item, a new visible destination must improve the joint coarse windows; a donor-only constant cannot distinguish these candidates");
            foreach(var step in continuity.SetItem(1,shared.WithPosition(new Vector2(0,4),-1))){}foreach(var step in continuity.Measure(spec)){}
            float uniqueLoss=-1;AssertReadOnly(()=>{foreach(var step in continuity.SourceLossExcluding(0,v=>uniqueLoss=v)){} });
            Assert.Greater(uniqueLoss,0,"Removing the independent visible blocker must enlarge an affected source window; old shared summary cannot survive the new committed report");
            Assert.Greater(continuity.SourceRankingWork,0);Assert.LessOrEqual(continuity.SourceRankingWork,4000000);
        }
    }
}
