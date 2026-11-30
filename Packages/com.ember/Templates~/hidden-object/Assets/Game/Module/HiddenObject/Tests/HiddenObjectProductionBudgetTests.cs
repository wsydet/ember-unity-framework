using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectProductionBudgetTests
    {
        private static readonly BindingFlags PRIVATE=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Drain(IEnumerable<bool> work){foreach(var step in work){}}
        [Test] public void DynamicFreeAndCeilingReleaseUnusedWithoutRefundAndProtectHardVisits()
        {
            var ledger=new HiddenObjectLayoutLedger("tokens",1000,100);var a=ledger.ReserveNamed("a",200);var b=ledger.ReserveNamed("b",300);long initial=ledger.Used;Assert.AreEqual(ledger.Limit-ledger.Used-ledger.MandatoryRemaining-ledger.CleanupDebt,ledger.Free);
            long free=ledger.Free;using(ledger.Enter(a)){ledger.Visit(20,"a/hard");ledger.Visit(10,"a/soft",true);}Assert.AreEqual(free,ledger.Free);Assert.AreEqual(initial+30,ledger.Used);Assert.AreEqual(10,ledger.SoftUsed);
            var before=ledger.Snapshot().Sum(x=>x.visits);Assert.Throws<HiddenObjectDiagnostic>(()=>ledger.Visit(ledger.Free+1,"ordinary-hard"));Assert.AreEqual(before,ledger.Used);
            long spent=ledger.Used,soft=ledger.SoftUsed,unused=a.Remaining;a.Dispose();Assert.AreEqual(spent,ledger.Used);Assert.AreEqual(soft,ledger.SoftUsed);Assert.AreEqual(free+unused,ledger.Free);Assert.AreEqual(ledger.Limit-(ledger.Used-ledger.SoftUsed)-ledger.MandatoryRemaining,ledger.SoftCeiling);b.Dispose();Assert.AreEqual(0,ledger.MandatoryRemaining);Assert.AreEqual(ledger.Used,ledger.Snapshot().Sum(x=>x.visits));
        }
        [Test] public void TokenCannotBorrowNextStageAndCleanupDoesNotChargeActiveTokenTwice()
        {
            var ledger=new HiddenObjectLayoutLedger("isolated",1000,100);var a=ledger.ReserveNamed("native",80);var b=ledger.ReserveNamed("final",200);ledger.OwnCleanup(5);long remaining;
            using(ledger.Enter(a)){ledger.Visit(79,"native");long spent=ledger.Used;Assert.Throws<HiddenObjectDiagnostic>(()=>ledger.Visit(2,"one-over"));Assert.AreEqual(spent,ledger.Used);remaining=a.Remaining;ledger.CompleteCleanup(5);Assert.AreEqual(remaining,a.Remaining);ledger.Visit(1,"exact-final-visit");}
            Assert.AreEqual(0,a.Remaining);Assert.AreEqual(200,b.Remaining);Assert.AreEqual(0,ledger.CleanupDebt);var other=new HiddenObjectLayoutLedger("other",1000,100);Assert.Throws<InvalidOperationException>(()=>other.Enter(b));a.Dispose();b.Dispose();Assert.AreEqual(0,ledger.MandatoryRemaining);
        }
        [Test] public void CancellationExitsOnlyItsOwnReservationScopeAndSpentIsMonotone()
        {
            var ledger=new HiddenObjectLayoutLedger("cancel",1000,100);var a=ledger.ReserveNamed("a",100);IEnumerable<bool> Work(){using(ledger.Enter(a)){ledger.Visit(30,"before-yield",true);yield return false;ledger.Visit(30,"after-yield",true);}}
            var iterator=Work().GetEnumerator();Assert.IsTrue(iterator.MoveNext());long spent=ledger.Used;iterator.Dispose();Assert.AreEqual(spent,ledger.Used);Assert.AreEqual(70,a.Remaining);a.Dispose();Assert.AreEqual(0,ledger.MandatoryRemaining);Assert.IsNull(HiddenObjectWorld.Current);
        }
        [TestCase(false,false)][TestCase(true,false)][TestCase(true,true)]
        public void MembershipAndTouchedCompleteBoundsHoldAtExactAndOneVisitShort(bool hole,bool bilinear)
        {
            var fixture=new HiddenObjectGlobalBuildTests();try
            {
                var plan=(HiddenObjectPlan)typeof(HiddenObjectGlobalBuildTests).GetMethod("Fixture",PRIVATE).Invoke(fixture,new object[]{hole,bilinear});var ledger=new HiddenObjectLayoutLedger("bounds",32000000,1000);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());Drain(graph.CertifyMembership());Assert.Greater(graph.MaximumMembership,0);Assert.LessOrEqual(graph.MaximumMembership,graph.Windows.Length);
                using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger))
                {
                    var summary=graph.Empty();var spawn=new HiddenObjectSpawn(0,0,new Vector2(.13f,-.27f),143,1,.81f);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],spawn.Position,spawn.Rotation,spawn.Scale));HiddenObjectWindowDemand.RasterDelta delta=null;long start=ledger.Used;Drain(graph.RasterizeDelta(mask,summary,plan.Items[0],spawn,bounds,d=>delta=d));Assert.LessOrEqual(ledger.Used-start+1,graph.DeltaUpper(bounds,plan.Items[0]));long upper=graph.CompleteUpper(delta);
                    ledger.ReserveForTests(0,ledger.SoftUsed+ledger.CleanupDebt+graph.Windows.Length+upper-1);HiddenObjectWindowDemand.Patch patch=null;Drain(graph.CompletePatchFromDelta(mask,summary,spawn,bounds,delta,p=>patch=p));Assert.IsNull(patch);Assert.AreEqual(0,summary.occupied);
                    ledger.ReserveForTests(0,ledger.SoftUsed+ledger.CleanupDebt+graph.Windows.Length+upper);start=ledger.Used;Drain(graph.CompletePatchFromDelta(mask,summary,spawn,bounds,delta,p=>patch=p));Assert.IsNotNull(patch);Assert.LessOrEqual(ledger.Used-start,upper+graph.Windows.Length);delta.Dispose();
                }
                Assert.AreEqual(0,ledger.CleanupDebt);Assert.AreEqual(0,ledger.LivePageBytes);
            }
            finally{fixture.Cleanup();}
        }
        [Test] public void ProductionComparatorUsesServiceThenDebtBeforeOriginalQuickAndStableSlot()
        {
            var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");var plan=HiddenObjectPlan.Capture(level,1001,out var inventory);var layout=new HiddenObjectDistribution(plan,inventory);typeof(HiddenObjectDistribution).GetField("_globalLedger",PRIVATE).SetValue(layout,new HiddenObjectLayoutLedger("compare",10000,100));var choice=typeof(HiddenObjectDistribution).GetNestedType("BuildChoice",BindingFlags.NonPublic);
            object Make(float debt,float quick,int slot){var value=Activator.CreateInstance(choice,true);choice.GetField("vector",PRIVATE).SetValue(value,new HiddenObjectWindowDemand.ServiceVector{known=true,maximum=.1f,sum=.2f,debt=debt});choice.GetField("quick",PRIVATE).SetValue(value,quick);choice.GetField("slot",PRIVATE).SetValue(value,slot);return value;}
            var compare=typeof(HiddenObjectDistribution).GetMethod("CompareProduction",PRIVATE);Assert.Less((int)compare.Invoke(layout,new[]{Make(.1f,0,8),Make(.2f,1,0)}),0);Assert.Less((int)compare.Invoke(layout,new[]{Make(.1f,1,2),Make(.1f,1,3)}),0);
        }
        [Test] public void WholeLayerUnknownStopsRoundWithoutCommittingPartialChildrenOrBorrowingTokens()
        {
            var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");var job=new HiddenObjectGenerationJob(level,1001);HiddenObjectLayoutLedger ledger=null;
            try
            {
                var layout=typeof(HiddenObjectGenerationJob).GetField("_layout",PRIVATE).GetValue(job);int steps=0;while((string)layout.GetType().GetField("_stage",PRIVATE).GetValue(layout)!="global/positions"){Assert.Less(steps++,100000);Assert.IsFalse(job.Step(1,100));}
                ledger=(HiddenObjectLayoutLedger)layout.GetType().GetField("_globalLedger",PRIVATE).GetValue(layout);ledger.ReserveForTests(0,ledger.SoftUsed+ledger.CleanupDebt);var error=Assert.Throws<HiddenObjectDiagnostic>(()=>{while(!job.Step(32,100)){} });Assert.AreEqual("GlobalBuildUnreachable",error.Code);Assert.Throws<InvalidOperationException>(()=>{var value=job.Result;});Assert.IsNull(HiddenObjectWorld.Current);
            }
            finally{job.Dispose();}
            Assert.AreEqual(0,ledger.CleanupDebt);Assert.AreEqual(0,ledger.LivePageBytes);Assert.AreEqual(0,ledger.MandatoryRemaining);Assert.AreEqual(ledger.Used,ledger.Snapshot().Sum(x=>x.visits));
        }
    }
}
