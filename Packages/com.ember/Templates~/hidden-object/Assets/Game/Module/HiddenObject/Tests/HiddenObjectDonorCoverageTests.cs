using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectDonorCoverageTests
    {
        [TestCase(HiddenObjectScrollMode.Vertical)]
        [TestCase(HiddenObjectScrollMode.Both)]
        public void SourceSupportMatchesIndependentMaskWithoutDonorAfterMoveAndRestore(HiddenObjectScrollMode mode)
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var spec=new HiddenObjectViewportSpec(1,Vector2.one*(mode==HiddenObjectScrollMode.Both?300:235),mode==HiddenObjectScrollMode.Both?6.875f:5.5f,"fixture.donor-source",2,mode);
            var region=mode==HiddenObjectScrollMode.Both?new Rect(-11,-7.5f,22,15):new Rect(-2.75f,-30,5.5f,60);
            var plan=HiddenObjectPlan.Capture(source,1001,out _,new HiddenObjectEntryOptions(mode,spec,region));
            int item=Enumerable.Range(0,plan.Items.Count).First(i=>plan.Items[i].Id=="red-disc");
            var donor=new HiddenObjectSpawn(0,item,Vector2.zero,0,1);
            var neighbour=new HiddenObjectSpawn(1,item,Vector2.right*plan.Items[item].HitShape.VisibleBounds.width*.5f,0,1);
            var actual=new HiddenObjectContinuity(plan,2);var independent=new HiddenObjectContinuity(plan,2);
            foreach(var step in actual.SetItem(0,donor)){}
            foreach(var step in actual.SetItem(1,neighbour)){}
            foreach(var step in actual.Measure(spec)){}
            foreach(var step in independent.SetItem(1,neighbour)){}
            foreach(var step in independent.Measure(spec)){}
            var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(actual);
            Assert.IsTrue(counts.Any(n=>n==1),"Fixture must include unique donor cells");
            Assert.IsTrue(counts.Any(n=>n==2),"Fixture must retain cells also occupied by another item");
            float radius=Mathf.Min(spec.VisibleWorldWidth,spec.VisibleWorldHeight)*.45f;
            float expected=1-independent.Vacancy(Vector2.zero,radius);
            Assert.Greater(expected,0);
            Assert.Less(actual.SourceCoverageExcluding(0,Vector2.zero,radius),1-actual.Vacancy(Vector2.zero,radius));
            Assert.AreEqual(expected,actual.SourceCoverageExcluding(0,Vector2.zero,radius),1e-6f);
            foreach(var position in new[]{new Vector2(0,10),donor.Position})
            {
                foreach(var step in actual.SetItem(0,donor.WithPosition(position,-1))){}
                foreach(var step in actual.Measure(spec)){}
                Assert.AreEqual(expected,actual.SourceCoverageExcluding(0,Vector2.zero,radius),1e-6f);
            }
        }
    }
}
