using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectLocalGroupTests
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private sealed class Fixture:IDisposable
        {
            internal readonly HiddenObjectLevel Level;
            internal readonly HiddenObjectDistribution Layout;
            internal readonly HiddenObjectSpawn[] Spawns;
            internal readonly bool[] Placed;
            internal readonly Type Type=typeof(HiddenObjectDistribution);
            internal T Field<T>(string name)=>(T)Type.GetField(name,Private).GetValue(Layout);
            internal Fixture(int count=3)
            {
                Level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
                Level.Overrides.Set(HiddenObjectSetting.DensityMin,true,0);Level.Overrides.Set(HiddenObjectSetting.DensityMax,true,1);
                var plan=HiddenObjectPlan.Capture(Level,1001,out _,new HiddenObjectEntryOptions(region:new Rect(-10,-2.75f,20,5.5f)));
                // A private three-body geometry fixture, not a generated/published playable Plan.
                plan.Tasks=Array.Empty<HiddenObjectTaskPlan>();int item=Enumerable.Range(0,plan.Items.Count).First(i=>plan.Items[i].Id=="red-disc");
                Layout=new HiddenObjectDistribution(plan,Enumerable.Repeat(item,count).ToList());
                foreach(var step in (IEnumerable<bool>)Type.GetMethod("Initialize",Private).Invoke(Layout,null)){}
                Spawns=Field<HiddenObjectSpawn[]>("_spawns");Placed=Field<bool[]>("_placed");
                for(int id=0;id<count;id++)
                {
                    var domain=(Rect)Type.GetMethod("Domain",Private).Invoke(Layout,new object[]{id});
                    Type.GetMethod("Move",Private).Invoke(Layout,new object[]{id,new Vector2(-4,0),domain});Placed[id]=true;
                }
                Type.GetMethod("RebuildPlacementIndex",Private).Invoke(Layout,null);
            }
            internal IEnumerator<bool> Replay(bool[] fixedItems)
            {
                foreach(var step in (IEnumerable<bool>)Type.GetMethod("MeasureConflicts",Private).Invoke(Layout,new object[]{fixedItems})){}
                return ((IEnumerable<bool>)Type.GetMethod("ReplayGuidedLocalGroup",Private).Invoke(Layout,new[]{fixedItems,Field<object>("_conflictGraph"),(object)0,63,2000})).GetEnumerator();
            }
            public void Dispose()=>UnityEngine.Object.DestroyImmediate(Level);
        }
        [Test] public void LocalReplay_CanSeparateThreeFreeBodiesAndStrictlyReduceActualGlobalGraph()
        {
            using var f=new Fixture();var fixedItems=new bool[3];using var replay=f.Replay(fixedItems);int steps=0;
            while(replay.MoveNext())Assert.Less(++steps,10000);
            Assert.IsTrue(f.Field<bool>("_groupReplaySucceeded"));
            var graph=f.Field<object>("_conflictGraph");var edges=(System.Collections.ICollection)graph.GetType().GetField("edges").GetValue(graph);
            Assert.AreEqual(0,edges.Count);Assert.LessOrEqual(f.Field<int>("_attempts"),768);
            var shape=new HiddenObjectShape[3];for(int i=0;i<3;i++)shape[i]=new HiddenObjectShape(HiddenObjectGeometry.Transform(f.Field<HiddenObjectPlan>("_plan").Items[f.Spawns[i].ItemIndex],Vector2.zero,f.Spawns[i].Rotation,f.Spawns[i].Scale));
            for(int i=0;i<3;i++)for(int j=0;j<i;j++)
            {long pairs=0;float clearance=f.Field<HiddenObjectPlan>("_plan").Settings.Spacing+f.Spawns[i].MotionPadding+f.Spawns[j].MotionPadding;Assert.GreaterOrEqual(shape[i].Distance(shape[j],f.Spawns[i].Position,f.Spawns[j].Position,clearance+.001f,ref pairs,20000000),clearance);}
        }
        [Test] public void LocalReplay_DisposeMidPrefixRestoresAllActiveCachesAndDoesNotRefundLedger()
        {
            using var f=new Fixture();var before=f.Spawns.ToArray();var local=f.Field<Vector2[][][]>("_local").ToArray();var world=f.Field<Vector2[][][]>("_world").ToArray();var bounds=f.Field<Rect[]>("_bounds").ToArray();var shapes=f.Field<HiddenObjectShape[]>("_shapes").ToArray();
            var replay=f.Replay(new bool[3]);Assert.IsTrue(replay.MoveNext());Assert.Greater(f.Field<int>("_attempts"),0);replay.Dispose();
            for(int i=0;i<3;i++)
            {
                Assert.AreEqual(before[i],f.Spawns[i]);Assert.IsTrue(f.Placed[i]);Assert.AreSame(local[i],f.Field<Vector2[][][]>("_local")[i]);Assert.AreSame(world[i],f.Field<Vector2[][][]>("_world")[i]);Assert.AreSame(shapes[i],f.Field<HiddenObjectShape[]>("_shapes")[i]);Assert.AreEqual(bounds[i],f.Field<Rect[]>("_bounds")[i]);
            }
            Assert.AreEqual(3,f.Field<List<int>>("_placedIds").Count);Assert.Greater(f.Field<int>("_attempts"),0);
        }
        [Test] public void LocalReplay_FixedMemberIsNotRemovedOrUsedToMergeFreeComponents()
        {
            using var f=new Fixture();var before=f.Spawns.ToArray();using var replay=f.Replay(new[]{true,false,false});while(replay.MoveNext()){}
            Assert.IsFalse(f.Field<bool>("_groupReplaySucceeded"));Assert.AreEqual(0,f.Field<int>("_attempts"));
            for(int i=0;i<3;i++){Assert.AreEqual(before[i],f.Spawns[i]);Assert.IsTrue(f.Placed[i]);}
        }
        [Test] public void LocalReplay_ReservesFreeComponentAlongsideHigherRankedBlockerTriples()
        {
            using var f=new Fixture(5);var fixedItems=new bool[5];
            foreach(var step in (IEnumerable<bool>)f.Type.GetMethod("MeasureConflicts",Private).Invoke(f.Layout,new object[]{fixedItems})){}
            var rows=f.Field<System.Collections.IList>("_pairRejects");var rowType=f.Type.GetNestedType("PairReject",BindingFlags.NonPublic);
            for(int blocker=2;blocker<5;blocker++)for(int i=0;i<6-blocker;i++)
            {
                var row=Activator.CreateInstance(rowType,true);rowType.GetField("a").SetValue(row,0);rowType.GetField("b").SetValue(row,1);rowType.GetField("blocker").SetValue(row,blocker);rowType.GetField("kind").SetValue(row,"geometry");rows.Add(row);
            }
            var selected=(System.Collections.IEnumerable)f.Type.GetMethod("GuidedReplayGroups",Private).Invoke(f.Layout,new[]{fixedItems,f.Field<object>("_conflictGraph"),(object)0,63});
            var lengths=selected.Cast<object>().Select(v=>((int[])v.GetType().GetField("Item1").GetValue(v)).Length).ToArray();
            Assert.AreEqual(3,lengths.Length);Assert.AreEqual(1,lengths.Count(n=>n==5));Assert.AreEqual(2,lengths.Count(n=>n==3));
            Assert.AreEqual(0,f.Field<int>("_attempts"),"Selection does not spend or refund candidate charges");
        }
    }
}
