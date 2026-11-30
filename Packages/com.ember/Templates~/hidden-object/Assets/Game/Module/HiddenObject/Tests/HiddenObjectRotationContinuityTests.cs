using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectRotationContinuityTests
    {
        [Serializable] private sealed class ReplayDetails {public ReplayTrace[] residual;public ReplayAngle[] angleAttempts;}
        [Serializable] private sealed class ReplayTrace {public int edgesBefore,edgesAfter,candidatesBefore,candidatesAfter;public float deficitBefore,deficitAfter;public int[] active;public string reason;}
        [Serializable] private sealed class ReplayAngle {public string result;}
        #region 外部方法
        [Test] public void ResidualReplay_ReachesBoundedSubsetWhenGlobalCoverExceedsEight_AndRollsBackOrReducesGlobalConflict()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.ConfigureDifficulty(HiddenObjectDifficulty.Normal);var plan=HiddenObjectPlan.Generate(level,1010);
                var distribution=new HiddenObjectDistribution(plan,plan.Spawns.Select(spawn=>spawn.ItemIndex).ToList());
                var flags=BindingFlags.Instance|BindingFlags.NonPublic;var type=typeof(HiddenObjectDistribution);
                foreach(var unused in (System.Collections.Generic.IEnumerable<bool>)type.GetMethod("Initialize",flags).Invoke(distribution,null)){}
                var spawns=(HiddenObjectSpawn[])type.GetField("_spawns",flags).GetValue(distribution);
                var placed=(bool[])type.GetField("_placed",flags).GetValue(distribution);
                var reps=(int[])type.GetField("_uniqueRepresentatives",flags).GetValue(distribution);
                var neighbours=(int[])type.GetField("_neighbourOf",flags).GetValue(distribution);
                var bands=(int[])type.GetField("_band",flags).GetValue(distribution);
                var fixedItems=Enumerable.Range(0,spawns.Length).Select(i=>reps.Contains(i)||neighbours[i]>=0).ToArray();
                var select=type.GetMethod("SelectVariant",flags);var move=type.GetMethod("Move",flags);var domain=type.GetMethod("Domain",flags);
                for(int i=0;i<spawns.Length;i++){select.Invoke(distribution,new object[]{i,plan.Spawns[i].SelectedProposal});move.Invoke(distribution,new object[]{i,plan.Spawns[i].Position,(Rect)domain.Invoke(distribution,new object[]{i})});placed[i]=true;}
                var jammed=Enumerable.Range(0,spawns.Length).Where(i=>!fixedItems[i]&&bands[i]<0).Take(20).ToArray();Assert.AreEqual(20,jammed.Length);
                foreach(int id in jammed)move.Invoke(distribution,new object[]{id,Vector2.zero,(Rect)domain.Invoke(distribution,new object[]{id})});
                type.GetMethod("RebuildPlacementIndex",flags).Invoke(distribution,null);var before=spawns.ToArray();
                int steps=0;foreach(var unused in (System.Collections.Generic.IEnumerable<bool>)type.GetMethod("RelocateResidual",flags).Invoke(distribution,new object[]{fixedItems,0,31,100000,0,16384}))Assert.Less(++steps,200000);
                var details=JsonUtility.FromJson<ReplayDetails>(distribution.FailureDetails());var trace=details.residual.Last();
                Assert.Greater(trace.edgesBefore,8,"A large global cover must no longer block the local replay path");
                var active=trace.active;Assert.That(active.Length,Is.InRange(1,8));
                Assert.LessOrEqual(trace.candidatesAfter-trace.candidatesBefore,2048);
                Assert.IsTrue(details.angleAttempts.Any(a=>a.result.StartsWith("Residual")),"Existing angle proposals must actually be reachable");
                if(trace.reason=="Accepted")
                {
                    Assert.Less(trace.edgesAfter,trace.edgesBefore);Assert.Less(trace.deficitAfter,trace.deficitBefore);
                    foreach(int id in active.Where(i=>spawns[i].Position!=before[i].Position||spawns[i].SelectedProposal!=before[i].SelectedProposal))
                    {
                        var legal=(Rect)domain.Invoke(distribution,new object[]{id});Assert.That(spawns[id].Position.x,Is.InRange(legal.xMin-1e-5f,legal.xMax+1e-5f));Assert.That(spawns[id].Position.y,Is.InRange(legal.yMin-1e-5f,legal.yMax+1e-5f));
                        var item=plan.Items[spawns[id].ItemIndex];var shape=new HiddenObjectShape(HiddenObjectGeometry.Transform(item,Vector2.zero,spawns[id].Rotation,spawns[id].Scale));
                        for(int other=0;other<spawns.Length;other++)if(other!=id)
                        {var b=spawns[other];var obstacle=new HiddenObjectShape(HiddenObjectGeometry.Transform(plan.Items[b.ItemIndex],Vector2.zero,b.Rotation,b.Scale));long pairs=0;float clearance=plan.Settings.Spacing+spawns[id].MotionPadding+b.MotionPadding;Assert.GreaterOrEqual(shape.Distance(obstacle,spawns[id].Position,b.Position,clearance+.001f,ref pairs,20000000),clearance);}
                    }
                }
                else for(int i=0;i<spawns.Length;i++){Assert.AreEqual(before[i].Position,spawns[i].Position);Assert.AreEqual(before[i].Rotation,spawns[i].Rotation);Assert.AreEqual(before[i].SelectedProposal,spawns[i].SelectedProposal);}
                Assert.AreEqual(plan.Spawns[0].Position,before[0].Position,"The fixture must not mutate the frozen Plan");
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void Range_UsesAuthorIntervalAndIndependentInstanceProposals()
        {
            var profile=new HiddenObjectOrientationProfile();profile.ConfigureRange(true,new Vector2(-180,180));
            var a=profile.Resolve(12,8);var b=profile.Resolve(12,18);var global=JsonUtility.ToJson(UnityEngine.Random.state);
            var first=Enumerable.Range(0,80).Select(i=>a.Sample(1001,"wide-cup",i,0).Rotation).ToArray();
            Assert.Greater(first.Max()-first.Min(),300);Assert.AreEqual(80,first.Distinct().Count());
            for(int i=0;i<80;i++){Assert.AreEqual(first[i],b.Sample(1001,"wide-cup",i,0).Rotation);Assert.AreNotEqual(first[i],a.Sample(1001,"wide-cup",i,1).Rotation);Assert.AreEqual(first[i],a.Sample(1001,"wide-cup",i,0).Rotation);}
            Assert.AreEqual(global,JsonUtility.ToJson(UnityEngine.Random.state));
            var frozen=profile.Copy(true);Assert.Throws<InvalidOperationException>(()=>frozen.ConfigureRange(false,Vector2.zero));
        }
        [Test] public void Range_AsymmetricFixedAndExplicitDifficultyLimitAreDistinct()
        {
            var profile=new HiddenObjectOrientationProfile();profile.ConfigureRange(true,new Vector2(20,160));
            var range=profile.Resolve(12,8);Assert.AreEqual(new Vector2(20,160),range.EffectiveRange);
            for(int i=0;i<100;i++)Assert.That(range.Sample(1010,"tool",i,0).Rotation,Is.InRange(20,160));
            Assert.AreEqual("OrientationRangeEmpty",Assert.Throws<HiddenObjectDiagnostic>(()=>profile.Resolve(12,8,HiddenObjectRotationDifficultyPolicy.LimitByDifficulty)).Code);
            Assert.AreEqual(new Vector2(20,50),profile.Resolve(12,50,HiddenObjectRotationDifficultyPolicy.LimitByDifficulty).EffectiveRange);
            profile.ConfigureRange(false,new Vector2(-180,180),-35);Assert.AreEqual(-35,profile.Resolve(12,0,HiddenObjectRotationDifficultyPolicy.LimitByDifficulty).Sample(1001,"fixed",1,0).Rotation);
            profile.ConfigureRange(true,new Vector2(45,45));Assert.AreEqual(45,profile.Resolve(12,8).Sample(1001,"degenerate",8,0).Rotation);Assert.IsFalse(profile.Resolve(12,8).Variable);
            profile.ConfigureRange(true,new Vector2(160,20));Assert.AreEqual("OrientationInvalid",Assert.Throws<HiddenObjectDiagnostic>(()=>profile.Resolve(12,8)).Code);
        }
        [Test] public void Range_WorstCorePreflightCoversWholeIntervalAndExtraMotion()
        {
            var profile=new HiddenObjectOrientationProfile();profile.ConfigureRange(true,new Vector2(20,160));var snapshot=profile.Resolve(12,8);
            float denominator=snapshot.WorstCoreDenominator(2);Assert.AreEqual(Mathf.Sqrt(2),denominator,1e-6f);
            for(float angle=18;angle<=162;angle+=.25f)Assert.LessOrEqual(Mathf.Abs(Mathf.Cos(angle*Mathf.Deg2Rad))+Mathf.Abs(Mathf.Sin(angle*Mathf.Deg2Rad)),denominator+1e-6f);
        }
        [Test] public void ViewportSpec_ActualPlayableRectUsesLogicalUnitsAndNoExportPixelInput()
        {
            var spec=HiddenObjectViewportSpec.FromScreenRect(new Rect(18,156,1050,470),720,5.5f,"fixture.actual");
            Assert.AreEqual(new Vector2(525,235),spec.LogicalPlayableSize);Assert.AreEqual(1050f/470,spec.ReferenceAspect,1e-6f);Assert.AreEqual(5.5f*1050/470,spec.VisibleWorldWidth,1e-5f);
            Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectViewportSpec(2,new Vector2(525,235),5.5f,"bad"));
        }
        [Test] public void ThickEmptyRectangle_FindsValidBlockEvenWhenLargerThinStripIsRejected()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);var spec=new HiddenObjectViewportSpec(2,new Vector2(200,100),5,"fixture.mask");
                var plan=new HiddenObjectPlan{LevelId="fixture",Region=new Rect(0,0,10,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level)};
                var model=new HiddenObjectContinuity(plan,0);var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(model);
                int columns=counts.Length/96;Array.Fill(counts,(ushort)1);
                for(int y=0;y<96;y++)for(int x=0;x<columns;x++)
                {float px=(x+.5f)*10/columns,py=(y+.5f)*5/96;if(py<.5f||px>=4&&px<5.5f&&py>=2&&py<3.5f)counts[y*columns+x]=0;}
                foreach(var unused in model.Measure(spec)){}
                Assert.That(model.Report.MaxThickEmptyRectFraction,Is.InRange(.04f,.06f),"Find a thick interior block even though the unconstrained largest empty rectangle is the thin edge strip");
                Assert.That(model.Report.WorstEmptyRect.width,Is.GreaterThan(1.1f));Assert.That(model.Report.WorstEmptyRect.height,Is.GreaterThan(1.1f));
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void Continuity_TotalWindowDeficitRecognizesImprovementWhenAnotherWorstHoleRemains()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);level.Overrides.Set(HiddenObjectSetting.MaxThickEmptyRectFraction,true,.05f);
                var spec=new HiddenObjectViewportSpec(2,new Vector2(200,100),5,"fixture.equal-holes");var plan=new HiddenObjectPlan{LevelId="fixture",Region=new Rect(0,0,20,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level)};
                var model=new HiddenObjectContinuity(plan,0);var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(model);int columns=counts.Length/96;Array.Fill(counts,(ushort)1);
                for(int y=28;y<68;y++)for(int x=40;x<80;x++){counts[y*columns+x]=0;counts[y*columns+columns-1-x]=0;}
                foreach(var unused in model.Measure(spec)){}var before=model.Report;Assert.Greater(before.MaximumDeficit,0);
                for(int y=28;y<68;y++)for(int x=40;x<80;x++)counts[y*columns+x]=1;
                foreach(var unused in model.Measure(spec)){}var after=model.Report;
                Assert.AreEqual(before.MaximumDeficit,after.MaximumDeficit,1e-5f);Assert.Less(after.SumDeficit,before.SumDeficit);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void AlphaOccupancy_UsesActualRingHoleAndMeshAtRotatedNonunitScale()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);var item=level.Catalog.Items.Single(i=>i.Id=="silver-dial");
                var spec=new HiddenObjectViewportSpec(2,new Vector2(200,100),5,"fixture.alpha");var plan=new HiddenObjectPlan{LevelId="fixture",Region=new Rect(0,0,10,5),Viewport=spec,Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{item})};
                var model=new HiddenObjectContinuity(plan,1);var spawn=new HiddenObjectSpawn(0,0,new Vector2(5,2.5f),37,1,2.5f);foreach(var unused in model.SetItem(0,spawn)){}foreach(var unused in model.Measure(spec)){}
                var holeLocal=item.HitShape.Origin+Vector2.Scale(item.HitShape.Step,new Vector2(82,93));Assert.IsFalse(item.HitShape.Contains(holeLocal));
                var hole=(Vector2)HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale).MultiplyPoint3x4(holeLocal);
                var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(model);int x=Mathf.FloorToInt(hole.x/10*model.Report.Columns),y=Mathf.FloorToInt(hole.y/5*96);
                Assert.AreEqual(0,counts[y*model.Report.Columns+x],"Native offcentre transparent hole must remain empty in continuity mask");Assert.Greater(model.Report.GlobalCoverage,0);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        #endregion
    }
}
