using System;
using NUnit.Framework;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectAdaptiveTests
    {
        internal static long CertificateUpper,CertificateActual,RollbackVisits,CleanupPaid;
        [Test] public void NativeIncremental_TracksPoseChangesRemovalAndMatchesIndependentRebuild()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                level.ConfigureAdaptive(HiddenObjectDifficulty.Easy);
                var vertices=new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
                var alpha=new byte[64];for(int i=0;i<alpha.Length;i++)alpha[i]=255;
                var hit=new HiddenObjectHitShape(8,8,new Vector2(-1,-1),new Vector2(.25f,.25f),alpha,false,vertices,new[]{0,1,2,0,2,3},Vector2.zero,2);
                var item=new HiddenObjectItem("square","square",null,new string[0],vertices);
                item.SetGeometry(new[]{new HiddenObjectContour(vertices)},hit,"fixture-native-square",0,4);
                var plan=new HiddenObjectPlan{LevelId="incremental",Region=new Rect(-20,-7,40,14),ScrollMode=HiddenObjectScrollMode.Horizontal,Viewport=new HiddenObjectViewportSpec(1920f/756,new Vector2(640,252),14,"fixture",1,HiddenObjectScrollMode.Horizontal,756),Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item.Freeze()})};
                var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,46080);
                var cache=new HiddenObjectContinuity(plan,4,ledger,null,true);
                foreach(var step in cache.PrepareFrozenNative(new[]{0})){}
                var incremental=new HiddenObjectContinuity(plan,4,ledger,cache);
                var first=new HiddenObjectSpawn(0,0,new Vector2(-4,0),0,2,1);
                var second=new HiddenObjectSpawn(1,0,new Vector2(4,0),35,2,.8f);
                foreach(var step in incremental.SetItem(0,first)){}
                foreach(var step in incremental.SetItem(1,second)){}
                foreach(var step in incremental.Measure(plan.Viewport)){}
                long before=ledger.Used;foreach(var step in incremental.SetItem(0,first)){}
                Assert.AreEqual(8,ledger.Used-before,"An exact installed pose lookup is paid; it does not project alpha again.");
                second=new HiddenObjectSpawn(1,0,new Vector2(6,1),80,2,1.1f);
                foreach(var step in incremental.SetItem(1,second)){}
                foreach(var step in incremental.Measure(plan.Viewport)){}
                var fresh=new HiddenObjectContinuity(plan,4,ledger,cache);
                foreach(var step in fresh.SetItem(0,first)){}foreach(var step in fresh.SetItem(1,second)){}foreach(var step in fresh.Measure(plan.Viewport)){}
                AssertNativeSame(incremental.Report,fresh.Report);
                before=ledger.Used;foreach(var step in incremental.RemoveItem(1)){}foreach(var step in incremental.Measure(plan.Viewport)){}
                Assert.Greater(ledger.Used,before,"Rollback never refunds spent work.");
                fresh=new HiddenObjectContinuity(plan,4,ledger,cache);foreach(var step in fresh.SetItem(0,first)){}foreach(var step in fresh.Measure(plan.Viewport)){}
                AssertNativeSame(incremental.Report,fresh.Report);
                // Cancelling a partial projection leaves the installed prior pose unchanged.
                var cancelled=incremental.SetItem(0,new HiddenObjectSpawn(0,0,new Vector2(10,0),14,2,1)).GetEnumerator();cancelled.MoveNext();cancelled.Dispose();
                foreach(var step in incremental.Measure(plan.Viewport)){}AssertNativeSame(incremental.Report,fresh.Report);
                var otherWindow=new HiddenObjectViewportSpec(2,new Vector2(504,252),14,"fixture-window",2,HiddenObjectScrollMode.Horizontal,756);
                foreach(var step in incremental.Measure(otherWindow)){}foreach(var step in fresh.Measure(otherWindow)){}
                AssertNativeSame(incremental.Report,fresh.Report);
                var tooFine=new HiddenObjectViewportSpec(2,new Vector2(1008,504),14,"fixture-finer",3,HiddenObjectScrollMode.Horizontal,756);
                Assert.AreEqual("ContinuityResolutionBudget",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in incremental.Measure(tooFine)){};}).Code);
                // A new Region/grid owns a new cache; changed stride cannot reuse old cell indices.
                plan.Region=new Rect(-20,-7,48,14);fresh=new HiddenObjectContinuity(plan,4,ledger,cache);foreach(var step in fresh.SetItem(0,first)){}foreach(var step in fresh.Measure(plan.Viewport)){}
                Assert.AreNotEqual(incremental.Report.Columns,fresh.Report.Columns);
                var sizing=new HiddenObjectContinuity(plan,4,ledger,cache,true);HiddenObjectContinuity.FullCostBound bound=null;
                foreach(var step in sizing.CertifyFullMeasure(new[]{first},new[]{new[]{new HiddenObjectOrientationChoice(first.Rotation,0,0)}},value=>bound=value,false)){}
                CertificateUpper=bound.total;var token=ledger.ReserveNamed("fixture/final-exact",bound.total);long start=ledger.Used;
                using(ledger.Enter(token)){var final=new HiddenObjectContinuity(plan,4,ledger,cache);foreach(var step in final.SetItem(0,first)){}foreach(var step in final.Measure(plan.Viewport)){}AssertNativeSame(final.Report,fresh.Report);}
                CertificateActual=ledger.Used-start;Assert.LessOrEqual(CertificateActual,CertificateUpper);token.Dispose();RollbackVisits=ledger.Used;
                ledger.OwnCleanup(64);ledger.CompleteCleanup(64,"fixture/cleanup");CleanupPaid=ledger.Used-RollbackVisits;Assert.AreEqual(64,CleanupPaid);Assert.AreEqual(0,ledger.MandatoryRemaining);Assert.AreEqual(0,ledger.CleanupDebt);
                for(int y=2;y<6;y++)for(int x=2;x<6;x++)alpha[y*8+x]=0;
                var changedHit=new HiddenObjectHitShape(8,8,new Vector2(-1,-1),new Vector2(.25f,.25f),alpha,false,vertices,new[]{0,1,2,0,2,3},new Vector2(-.75f,-.75f),.5f);
                var changedItem=new HiddenObjectItem("square","square",null,new string[0],vertices);changedItem.SetGeometry(new[]{new HiddenObjectContour(vertices)},changedHit,"fixture-changed-alpha",0,3);plan.Items=Array.AsReadOnly(new[]{changedItem.Freeze()});
                Assert.AreEqual("NativeCacheSourceMismatch",Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectContinuity(plan,4,ledger,cache)).Code);
                var changedCache=new HiddenObjectContinuity(plan,4,ledger,null,true);foreach(var step in changedCache.PrepareFrozenNative(new[]{0})){}
                var changed=new HiddenObjectContinuity(plan,4,ledger,changedCache);foreach(var step in changed.SetItem(0,first)){}foreach(var step in changed.Measure(plan.Viewport)){}
                var changedIndependent=new HiddenObjectContinuity(plan,4,ledger);foreach(var step in changedIndependent.SetItem(0,first)){}foreach(var step in changedIndependent.Measure(plan.Viewport)){}
                AssertNativeSame(changed.Report,changedIndependent.Report);Assert.AreNotEqual(fresh.Report.GlobalCoverage,changed.Report.GlobalCoverage);

            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void DeferredNativeWorkspace_IsIndependentExactAndCancelledStateIsUnusable()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                level.ConfigureAdaptive(HiddenObjectDifficulty.Easy);
                var vertices=new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
                var alpha=new byte[64];for(int i=0;i<alpha.Length;i++)alpha[i]=255;
                var hit=new HiddenObjectHitShape(8,8,new Vector2(-1,-1),new Vector2(.25f,.25f),alpha,false,vertices,new[]{0,1,2,0,2,3},Vector2.zero,2);
                var item=new HiddenObjectItem("workspace","workspace",null,new string[0],vertices);item.SetGeometry(new[]{new HiddenObjectContour(vertices)},hit,"workspace-fixture",0,4);
                var plan=new HiddenObjectPlan{LevelId="workspace",Region=new Rect(-20,-7,40,14),ScrollMode=HiddenObjectScrollMode.Horizontal,Viewport=new HiddenObjectViewportSpec(1920f/756,new Vector2(640,252),14,"workspace",1,HiddenObjectScrollMode.Horizontal,756),Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item.Freeze()})};
                var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,46080);var cache=new HiddenObjectContinuity(plan,4,ledger,null,true);
                foreach(var step in cache.PrepareFrozenNative(new[]{0})){}
                var pose=new HiddenObjectSpawn(0,0,new Vector2(-4,0),35,2,1);
                var baseline=new HiddenObjectContinuity(plan,4,ledger,cache);foreach(var step in baseline.SetItem(0,pose)){}foreach(var step in baseline.Measure(plan.Viewport)){}
                var deferred=new HiddenObjectContinuity(plan,4,ledger,cache,false,true);long paid=ledger.Used;
                foreach(var step in deferred.InitializeWorkspace()){}Assert.AreEqual(paid,ledger.Used,"All workspace capacity and zero work was paid before construction returned.");
                var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",flags).GetValue(deferred);
                var stamps=(int[])typeof(HiddenObjectContinuity).GetField("_stamps",flags).GetValue(deferred);
                var prefix=(int[])typeof(HiddenObjectContinuity).GetField("_prefix",flags).GetValue(deferred);
                foreach(var value in counts)Assert.AreEqual(0,value);foreach(var value in stamps)Assert.AreEqual(0,value);foreach(var value in prefix)Assert.AreEqual(0,value);
                foreach(var step in deferred.SetItem(0,pose)){}foreach(var step in deferred.Measure(plan.Viewport)){}AssertNativeSame(baseline.Report,deferred.Report);
                // Poison an owned discarded grid. Fresh exact measurement must own independent zeroed arrays.
                for(int i=0;i<counts.Length;i++)counts[i]=ushort.MaxValue;for(int i=0;i<stamps.Length;i++)stamps[i]=int.MaxValue;for(int i=0;i<prefix.Length;i++)prefix[i]=int.MaxValue;
                var fresh=new HiddenObjectContinuity(plan,4,ledger,cache,false,true);foreach(var step in fresh.InitializeWorkspace()){}
                Assert.AreNotSame(counts,typeof(HiddenObjectContinuity).GetField("_counts",flags).GetValue(fresh));Assert.AreNotSame(stamps,typeof(HiddenObjectContinuity).GetField("_stamps",flags).GetValue(fresh));Assert.AreNotSame(prefix,typeof(HiddenObjectContinuity).GetField("_prefix",flags).GetValue(fresh));
                foreach(var step in fresh.SetItem(0,pose)){}foreach(var step in fresh.Measure(plan.Viewport)){}AssertNativeSame(baseline.Report,fresh.Report);
                var partial=new HiddenObjectContinuity(plan,4,ledger,cache,false,true);paid=ledger.Used;
                var initializing=partial.InitializeWorkspace().GetEnumerator();Assert.IsTrue(initializing.MoveNext());Assert.IsTrue(initializing.MoveNext());initializing.Dispose();Assert.AreEqual(paid,ledger.Used);
                Assert.AreEqual("NativeWorkspaceNotReady",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in partial.SetItem(0,pose)){};}).Code);
                Assert.AreEqual("NativeWorkspaceNotReady",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in partial.RemoveItem(0)){};}).Code);
                Assert.AreEqual("NativeWorkspaceNotReady",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in partial.Measure(plan.Viewport)){};}).Code);
                Assert.AreEqual("NativeWorkspaceNotReady",Assert.Throws<HiddenObjectDiagnostic>(()=>partial.Freeze()).Code);
                Assert.AreEqual("NativeWorkspaceCancelled",Assert.Throws<HiddenObjectDiagnostic>(()=>{foreach(var step in partial.InitializeWorkspace()){};}).Code);
                Assert.AreEqual(paid,ledger.Used,"Cancelled initialization does not refund or repay capacity.");ledger.OwnCleanup(64);ledger.CompleteCleanup(64,"fixture/workspace-cleanup");Assert.AreEqual(paid+64,ledger.Used);Assert.AreEqual(0,ledger.CleanupDebt);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        private static void AssertNativeSame(HiddenObjectContinuityReport a,HiddenObjectContinuityReport b)
        {
            Assert.AreEqual(a.GlobalCoverage,b.GlobalCoverage);Assert.AreEqual(a.MaximumDeficit,b.MaximumDeficit);Assert.AreEqual(a.SumDeficit,b.SumDeficit);Assert.AreEqual(a.Windows.Count,b.Windows.Count);
            for(int i=0;i<a.Windows.Count;i++){Assert.AreEqual(a.Windows[i].View,b.Windows[i].View);Assert.AreEqual(a.Windows[i].Coverage,b.Windows[i].Coverage);Assert.AreEqual(a.Windows[i].ThickEmptyFraction,b.Windows[i].ThickEmptyFraction);Assert.AreEqual(a.Windows[i].ThickEmptyRect,b.Windows[i].ThickEmptyRect);}
        }
        [Test] public void SafeTwentyHeight_UsesPlayableFourteen_AndKeepsActualPixels()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                level.ConfigureAdaptive(HiddenObjectDifficulty.Easy);
                var context=new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,7);
                var window=HiddenObjectWindowSnapshot.Resolve(level,null,context);var view=window.Viewport(HiddenObjectScrollMode.Horizontal);
                Assert.AreEqual(new Rect(0,162,1920,756),window.Window.ScreenRect);
                Assert.AreEqual(14,view.VisibleWorldHeight,1e-5f);Assert.AreEqual(35.555556f,view.VisibleWorldWidth,1e-4f);
                Assert.AreEqual(18,view.LogicalPixelsPerWorld,1e-5f);Assert.AreEqual(54,view.ActualPixelsPerWorld,1e-5f);
                Assert.IsFalse(window.MatchesContext(new HiddenObjectWindowContext(new Vector2(1919,1080),context.SafeArea,0,7)));
                Assert.IsFalse(window.Matches(context,new HiddenObjectWindowResult(window.Window.ScreenRect,"other",1)));
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void MissingPagePreflight_RejectsBeforeCatalogOrWorldCreation()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                level.ConfigureAdaptive(HiddenObjectDifficulty.Easy);var settings=new HiddenObjectPlayableWindowSettings();settings.Configure(HiddenObjectWindowSource.InputSurfaceRect,Vector4.zero);
                var options=new HiddenObjectEntryOptions(windowSettings:settings);
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectWindowSnapshot.Resolve(level,options,new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,0)));
                Assert.AreEqual("ViewportPreflightMissing",error.Code);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void LegacyConfigure_RemainsExplicitlyFixed_AndAdaptiveUsesNewPreset()
        {
            var level=ScriptableObject.CreateInstance<HiddenObjectLevel>();
            try
            {
                level.ConfigureDifficulty(HiddenObjectDifficulty.Hard);Assert.AreEqual(HiddenObjectLayoutMode.FixedLegacy,level.LayoutMode);Assert.AreEqual(160,HiddenObjectEffectiveSettings.Resolve(level).Total);
                level.ConfigureAdaptive(HiddenObjectDifficulty.Hard);var settings=HiddenObjectEffectiveSettings.Resolve(level);Assert.AreEqual(180,settings.Total);Assert.AreEqual(4,settings.PresetRevision);Assert.AreEqual(.12f,settings.Spacing,1e-6f);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void AdaptiveDragging_RemainsOneToOne_ReleaseCapsEuclideanVelocity()
        {
            var p=new HiddenObjectPointer();p.Configure(new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-1000,-1000,2000,2000),new Vector2(35.5f,14)),Vector2.zero);p.ConfigureInertia(40);
            p.Down(1,Vector2.zero,-1,0);p.Move(1,new Vector2(20,20),.02,1,1);
            Assert.AreEqual(new Vector2(-20,-20),p.CenterWorld);Assert.Greater(p.VelocityWorld.magnitude,40);
            p.Up(1,new Vector2(20,20),-1);Assert.AreEqual(40,p.VelocityWorld.magnitude,1e-4f);
            p.Tick(.1f,5);Assert.AreEqual(40*Mathf.Exp(-.5f),p.VelocityWorld.magnitude,1e-4f);
        }
    }
}
