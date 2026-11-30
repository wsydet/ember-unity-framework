using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectGlobalBuildTests
    {
        private readonly List<UnityEngine.Object> _owned=new();
        private static readonly BindingFlags PRIVATE=BindingFlags.Instance|BindingFlags.NonPublic;
        private static void Drain(IEnumerable<bool> work){foreach(var step in work){}}
        private HiddenObjectPlan Fixture(bool hole=false,bool bilinear=false)
        {
            var texture=new Texture2D(128,128,TextureFormat.RGBA32,false,true){filterMode=bilinear?FilterMode.Bilinear:FilterMode.Point};_owned.Add(texture);texture.SetPixels32(Enumerable.Repeat(new Color32(255,255,255,255),16384).ToArray());if(hole){var pixels=texture.GetPixels32();for(int y=40;y<88;y++)for(int x=40;x<88;x++)pixels[y*128+x]=new Color32(0,0,0,0);texture.SetPixels32(pixels);}texture.Apply();
            var sprite=Sprite.Create(texture,new Rect(0,0,128,128),new Vector2(.2f,.7f),128,0,SpriteMeshType.FullRect);_owned.Add(sprite);var item=new HiddenObjectItem("global-square","Square",sprite,Array.Empty<string>(),Array.Empty<Vector2>());item.ConfigureAppearance(1,HiddenObjectSizeClass.Small,Vector2.one,180,Array.Empty<string>());HiddenObjectOutlineBaker.Bake(item);
            return new HiddenObjectPlan{LevelId="global-unit",Seed=1001,ScrollMode=HiddenObjectScrollMode.Vertical,Region=new Rect(-1.5f,-3,3,6),Viewport=new HiddenObjectViewportSpec(1,Vector2.one*128,3,"test.global",2,HiddenObjectScrollMode.Vertical),Settings=HiddenObjectEffectiveSettings.Resolve(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset")),Items=Array.AsReadOnly(new[]{item})};
        }
        private static int[] References(HiddenObjectPrefixMask mask)
        {var pages=(Array)typeof(HiddenObjectPrefixMask).GetField("_pages",PRIVATE).GetValue(mask);return pages.Cast<object>().Select(p=>(int)p.GetType().GetField("references",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(p)).ToArray();}
        [TearDown] public void Cleanup(){for(int i=_owned.Count-1;i>=0;i--)if(_owned[i]!=null)UnityEngine.Object.DestroyImmediate(_owned[i]);_owned.Clear();}

        [TestCase(5,"header-copy")][TestCase(6,"cleanup-owner")][TestCase(8,"patch")][TestCase(9,"page-copy")]
        public void EveryCowChargeBoundaryFailsAtomicallyWithoutMaskingOriginalDiagnostic(int cap,string boundary)
        {
            var ledger=new HiddenObjectLayoutLedger("cow-"+boundary,100,20);ledger.ReserveForTests(0,100);using(var parent=new HiddenObjectPrefixMask(128,ledger))
            {
                long bytes=ledger.LivePageBytes,used=ledger.Used;var references=References(parent);ledger.ReserveForTests(0,cap);
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>parent.Fork(new[]{1}));Assert.AreEqual("GlobalBuildSoftBudget",error.Code,boundary);Assert.GreaterOrEqual(ledger.Used,used);Assert.AreEqual(bytes,ledger.LivePageBytes);Assert.AreEqual(2,ledger.CleanupDebt);Assert.IsFalse(parent.Contains(1));CollectionAssert.AreEqual(references,References(parent));
            }
            Assert.AreEqual(0,ledger.LivePageBytes);Assert.AreEqual(0,ledger.CleanupDebt);
        }
        [Test] public void CowBranchesKeepParentsAndSiblingsImmutableAndReleaseExactlyOnce()
        {
            var ledger=new HiddenObjectLayoutLedger("cow",10000,20);ledger.ReserveForTests(0,9000);var parent=new HiddenObjectPrefixMask(130,ledger);var a=parent.Fork(new[]{1,65});var b=parent.Fork(new[]{2,129});
            Assert.IsFalse(parent.Contains(1));Assert.IsFalse(parent.Contains(2));Assert.IsTrue(a.Contains(1));Assert.IsFalse(a.Contains(2));Assert.IsTrue(b.Contains(2));Assert.IsFalse(b.Contains(1));long spent=ledger.Used;
            parent.Dispose();Assert.IsTrue(a.Contains(65));Assert.IsTrue(b.Contains(129));a.Dispose();a.Dispose();b.Dispose();Assert.AreEqual(0,ledger.LivePageBytes);Assert.AreEqual(0,ledger.CleanupDebt);Assert.Greater(ledger.Used,spent);
        }
        [Test] public void OneLedgerChargesDiscardedNativeMeasuresAndHonoursCertifiedUpper()
        {
            var plan=Fixture();var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,768);var cache=new HiddenObjectContinuity(plan,1,ledger,null,true);Drain(cache.PrepareFrozenNative(new[]{0}));
            var spawn=new HiddenObjectSpawn(0,0,Vector2.zero,37,.8f,.8f);var proposals=new[]{new[]{new HiddenObjectOrientationChoice(37,0,0),new HiddenObjectOrientationChoice(-151,0,1)}};HiddenObjectContinuity.FullCostBound bound=null;Drain(cache.CertifyFullMeasure(new[]{spawn},proposals,v=>bound=v));Assert.IsNotNull(bound);Assert.Greater(bound.total,0);ledger.ReserveForTests(2*bound.total,0);
            long previous=ledger.Used;for(int k=0;k<2;k++){ledger.ReleaseMandatoryForTests(bound.total);ledger.BeginFullMeasure();long before=ledger.Used;var occupancy=new HiddenObjectContinuity(plan,1,ledger,cache);var pose=new HiddenObjectSpawn(0,0,new Vector2(.471f,-.213f),proposals[0][k].Rotation,.8f,.8f);Drain(occupancy.SetItem(0,pose));Drain(occupancy.Measure(plan.Viewport));Assert.LessOrEqual(ledger.Used-before,bound.total);Assert.Greater(ledger.Used,previous);previous=ledger.Used;}
            Assert.AreEqual(2,ledger.FullMeasures);Assert.AreEqual(0,ledger.MandatoryRemaining);Assert.Throws<InvalidOperationException>(()=>new HiddenObjectContinuity(plan,1,ledger,cache).Measure(plan.Viewport,true).GetEnumerator().MoveNext());
        }
        [Test] public void WindowPatchCancellationLeavesParentWitnessAndFeesIntactAndJobsAreIsolated()
        {
            var plan=Fixture();var ledger=new HiddenObjectLayoutLedger(plan.LevelId,32000000,768);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());ledger.ReserveForTests(1000000,12000000);using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger))
            {
                var before=graph.Empty();var witnesses=before.windows.Select(w=>w.witness).ToArray();var spawn=new HiddenObjectSpawn(0,0,new Vector2(.2f,.1f),31,.8f,.8f);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],spawn.Position,spawn.Rotation,spawn.Scale));HiddenObjectWindowDemand.Patch patch=null;
                long spent=ledger.Used;var iterator=graph.BuildPatch(mask,before,plan.Items[0],spawn,bounds,p=>patch=p).GetEnumerator();Assert.IsTrue(iterator.MoveNext());iterator.Dispose();Assert.IsNull(patch);Assert.Greater(ledger.Used,spent);CollectionAssert.AreEqual(witnesses,before.windows.Select(w=>w.witness).ToArray());Assert.AreEqual(0,before.occupied);
                Drain(graph.BuildPatch(mask,before,plan.Items[0],spawn,bounds,p=>patch=p));Assert.IsNotNull(patch);Assert.Greater(patch.summary.epoch,before.epoch);Assert.Greater(patch.cells.Length,0);Assert.IsTrue(patch.cells.All(c=>!mask.Contains(c)));using(var child=mask.Fork(patch.cells))Assert.IsTrue(patch.cells.All(child.Contains));
                var other=new HiddenObjectLayoutLedger("other",32000000,768);var otherGraph=new HiddenObjectWindowDemand(plan,other);Drain(otherGraph.BuildAssociations());other.ReserveForTests(0,12000000);using(var otherMask=new HiddenObjectPrefixMask(otherGraph.Columns*otherGraph.Rows,other))Assert.IsFalse(patch.cells.Any(otherMask.Contains));CollectionAssert.AreEqual(witnesses,before.windows.Select(w=>w.witness).ToArray());
            }
            Assert.AreEqual(0,ledger.LivePageBytes);
        }
        [Test] public void CoarseKernelResultsAndCostsAreIndependentOfIteratorBatchSize()
        {
            var plan=Fixture();Func<int,Tuple<int[],float[],long>> run=batch=>{var ledger=new HiddenObjectLayoutLedger("slicing",32000000,768);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());ledger.ReserveForTests(0,12000000);using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger)){var before=graph.Empty();var spawn=new HiddenObjectSpawn(0,0,new Vector2(-.3f,-1.1f),-49,1,.9f);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],spawn.Position,spawn.Rotation,spawn.Scale));HiddenObjectWindowDemand.Patch result=null;using(var iterator=graph.BuildPatch(mask,before,plan.Items[0],spawn,bounds,p=>result=p).GetEnumerator()){bool active=true;while(active)for(int i=0;i<batch&&active;i++)active=iterator.MoveNext();}return Tuple.Create(result.cells,result.summary.windows.Select(w=>w.empty).ToArray(),ledger.Used);}};
            var one=run(1);var many=run(19);CollectionAssert.AreEqual(one.Item1,many.Item1);CollectionAssert.AreEqual(one.Item2,many.Item2);Assert.AreEqual(one.Item3,many.Item3);
        }
        [Test] public void AlphaLedgerAdapterUsesTheExactExistingPredicate()
        {
            var plan=Fixture();var ledger=new HiddenObjectLayoutLedger("alpha",32000000,768);ledger.ReserveForTests(0,12000000);for(int y=-2;y<=34;y++)for(int x=-2;x<=34;x++){var point=new Vector2(x/32f-.5f,y/32f-.5f);Assert.AreEqual(plan.Items[0].HitShape.Contains(point),plan.Items[0].HitShape.ContainsForLayout(point,ledger,true));}Assert.Greater(ledger.Used,0);
        }
        [Test] public void PrefixActivationRebuildsWorldBoundsAndSelfIndexAcrossDifferentParents()
        {
            var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");var plan=HiddenObjectPlan.Capture(level,1001,out var inventory);var layout=new HiddenObjectDistribution(plan,inventory);Drain((IEnumerable<bool>)typeof(HiddenObjectDistribution).GetMethod("Initialize",PRIVATE).Invoke(layout,null));
            var type=typeof(HiddenObjectDistribution);var spawns=(HiddenObjectSpawn[])type.GetField("_spawns",PRIVATE).GetValue(layout);var frozenType=type.GetNestedType("FrozenLayoutInput",BindingFlags.NonPublic);var frozen=Activator.CreateInstance(frozenType,true);frozenType.GetField("spawns",PRIVATE).SetValue(frozen,(HiddenObjectSpawn[])spawns.Clone());type.GetField("_frozenLayout",PRIVATE).SetValue(layout,frozen);var ledger=new HiddenObjectLayoutLedger("activation",32000000,768);ledger.ReserveForTests(0,12000000);type.GetField("_globalLedger",PRIVATE).SetValue(layout,ledger);var nodeType=type.GetNestedType("Prefix",BindingFlags.NonPublic);
            object Make(int id){var node=Activator.CreateInstance(nodeType,true);nodeType.GetField("depth",PRIVATE).SetValue(node,1);nodeType.GetField("spawn",PRIVATE).SetValue(node,spawns[id].WithPosition(new Vector2(id*3,1),0));return node;}
            Drain((IEnumerable<bool>)type.GetMethod("ActivatePrefix",PRIVATE).Invoke(layout,new[]{Make(0)}));Drain((IEnumerable<bool>)type.GetMethod("ActivatePrefix",PRIVATE).Invoke(layout,new[]{Make(1)}));var placed=(bool[])type.GetField("_placed",PRIVATE).GetValue(layout);Assert.IsFalse(placed[0]);Assert.IsTrue(placed[1]);Assert.AreEqual(1,placed.Count(p=>p));var grid=(Dictionary<(int,int),List<int>>)type.GetField("_grid",PRIVATE).GetValue(layout);Assert.IsFalse(grid.Values.Any(ids=>ids.Contains(0)));Assert.IsTrue(grid.Values.Any(ids=>ids.Contains(1)));
            var local=(Vector2[][][])type.GetField("_local",PRIVATE).GetValue(layout);var world=(Vector2[][][])type.GetField("_world",PRIVATE).GetValue(layout);for(int p=0;p<local[1].Length;p++)for(int v=0;v<local[1][p].Length;v++)Assert.AreEqual(local[1][p][v]+spawns[1].Position,world[1][p][v]);
            var error=Assert.Throws<TargetInvocationException>(()=>type.GetMethod("BuildSafe",PRIVATE).Invoke(layout,new object[]{1,spawns[1].Position,new Rect(-30,-3,60,6)}));Assert.AreEqual("GlobalBuildSelfIndex",((HiddenObjectDiagnostic)error.InnerException).Code);Assert.IsNull(HiddenObjectWorld.Current);
        }
        [Test] public void InterleavedJobsCancelWithoutPublishingOrMutatingGlobalRandom()
        {
            string random=JsonUtility.ToJson(UnityEngine.Random.state);var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");using(var a=new HiddenObjectGenerationJob(level,1001))using(var b=new HiddenObjectGenerationJob(level,1010))
            {for(int i=0;i<12;i++){Assert.IsFalse(a.Step(1,.1));Assert.IsFalse(b.Step(1,.1));}Assert.Throws<InvalidOperationException>(()=>{var value=a.Result;});Assert.Throws<InvalidOperationException>(()=>{var value=b.Result;});}
            Assert.AreEqual(random,JsonUtility.ToJson(UnityEngine.Random.state));Assert.IsNull(HiddenObjectWorld.Current);
        }
        [Test] public void PrefixDeduplicationComparesGeometryEvenWhenHashAndAlphaKeysCouldCollide()
        {
            var type=typeof(HiddenObjectDistribution);var node=type.GetNestedType("Prefix",BindingFlags.NonPublic);var compare=type.GetMethod("SamePrefix",BindingFlags.Static|BindingFlags.NonPublic);
            object Make(float x,int proposal){var value=Activator.CreateInstance(node,true);node.GetField("depth",PRIVATE).SetValue(value,1);node.GetField("key",PRIVATE).SetValue(value,(uint)7);node.GetField("spawn",PRIVATE).SetValue(value,new HiddenObjectSpawn(0,0,new Vector2(x,0),17,1,1,0,0,17,0,HiddenObjectVisualRole.SmallAccent,0,0,proposal,17));return value;}
            Assert.IsFalse((bool)compare.Invoke(null,new[]{Make(0,0),Make(.001f,0)}));Assert.IsTrue((bool)compare.Invoke(null,new[]{Make(0,0),Make(0,1)}),"Different proposal metadata with identical physical pose is not a second geometric prefix");
        }
        private static IEnumerable<bool> LegacyPatch(HiddenObjectWindowDemand graph,HiddenObjectPrefixMask parent,HiddenObjectWindowDemand.Summary before,HiddenObjectItem item,HiddenObjectSpawn spawn,Rect bounds,Action<HiddenObjectWindowDemand.Patch> complete)
        {
            var plan=(HiddenObjectPlan)typeof(HiddenObjectWindowDemand).GetField("_plan",PRIVATE).GetValue(graph);
            var ledger=(HiddenObjectLayoutLedger)typeof(HiddenObjectWindowDemand).GetField("_ledger",PRIVATE).GetValue(graph);
            var members=(int[][])typeof(HiddenObjectWindowDemand).GetField("_members",PRIVATE).GetValue(graph);
            var windows=graph.Windows;int columns=graph.Columns,rows=graph.Rows;float dx=graph.Dx,dy=graph.Dy;
            float minimum=(float)typeof(HiddenObjectWindowDemand).GetProperty("MinimumSide",PRIVATE).GetValue(graph);
            Rect CellRect(int c)=>new Rect(plan.Region.xMin+(c%columns)*dx,plan.Region.yMin+(c/columns)*dy,dx,dy);
            Rect Intersect(Rect a,Rect b)=>Rect.MinMaxRect(Mathf.Max(a.xMin,b.xMin),Mathf.Max(a.yMin,b.yMin),Mathf.Min(a.xMax,b.xMax),Mathf.Min(a.yMax,b.yMax));
            long upper=graph.PatchUpper(bounds,item);if(!ledger.CanSoft(upper)){complete(null);yield break;}
            var cells=new List<int>();var touched=new bool[windows.Length];var added=new int[windows.Length];ledger.Visit(2L*windows.Length,"coarse/patch-array-zero",true);
            int x0=Mathf.Clamp(Mathf.FloorToInt((bounds.xMin-plan.Region.xMin)/dx),0,columns-1),x1=Mathf.Clamp(Mathf.FloorToInt((bounds.xMax-plan.Region.xMin)/dx),0,columns-1),y0=Mathf.Clamp(Mathf.FloorToInt((bounds.yMin-plan.Region.yMin)/dy),0,rows-1),y1=Mathf.Clamp(Mathf.FloorToInt((bounds.yMax-plan.Region.yMin)/dy),0,rows-1);
            for(int y=y0;y<=y1;y++)
            {
                for(int x=x0;x<=x1;x++)
                {
                    int cell=y*columns+x;ledger.Visit(1,"coarse/patch-cell",true);if(parent.Contains(cell))continue;
                    var world=plan.Region.min+new Vector2((x+.5f)*dx,(y+.5f)*dy);var local=HiddenObjectGeometry.Transform(world-spawn.Position,Vector2.zero,-spawn.Rotation,1/spawn.Scale);
                    if(!item.HitShape.ContainsForLayout(local,ledger,true))continue;cells.Add(cell);ledger.Visit(1,"coarse/sparse-append",true);
                    foreach(int w in members[cell]){ledger.Visit(1,"coarse/window-delta",true);added[w]++;if(CellRect(cell).Overlaps(before.windows[w].witness))touched[w]=true;}
                }
                yield return false;
            }
            var patch=cells.ToArray();var set=new HashSet<int>(patch);ledger.Visit(patch.Length*2L,"coarse/sparse-freeze",true);
            var summary=new HiddenObjectWindowDemand.Summary{windows=new HiddenObjectWindowDemand.State[windows.Length],occupied=before.occupied+patch.Length,epoch=0};var heights=new int[columns];var stack=new int[columns+1];ledger.Visit(windows.Length+2L*columns+1,"coarse/summary-init",true);
            for(int w=0;w<windows.Length;w++)
            {
                var previous=before.windows[w];var state=new HiddenObjectWindowDemand.State{occupied=previous.occupied+added[w],empty=previous.empty,witness=previous.witness};summary.windows[w]=state;ledger.Visit(1,"coarse/window-copy",true);
                // Adding cells cannot enlarge an empty rectangle. A surviving witness certifies reuse on THIS parent only.
                if(!touched[w])continue;var window=windows[w];Array.Clear(heights,0,heights.Length);ledger.Visit(heights.Length,"coarse/heights-clear",true);float largest=0;Rect witness=default;
                for(int y=window.y0;y<=window.y1;y++)
                {
                    for(int x=window.x0;x<=window.x1;x++){ledger.Visit(1,"coarse/histogram-cell",true);int c=y*columns+x;heights[x]=parent.Contains(c)||set.Contains(c)?0:heights[x]+1;}
                    int top=-1;for(int x=window.x0;x<=window.x1+1;x++)
                    {
                        int current=x<=window.x1?heights[x]:0;while(top>=0&&heights[stack[top]]>current){ledger.Visit(1,"coarse/histogram-pop",true);int h=heights[stack[top--]],left=top<0?window.x0:stack[top]+1;var rect=Intersect(new Rect(plan.Region.xMin+left*dx,plan.Region.yMin+(y-h+1)*dy,(x-left)*dx,h*dy),window.view);if(rect.width+1e-6f<minimum||rect.height+1e-6f<minimum)continue;float fraction=rect.width*rect.height/(window.view.width*window.view.height);if(fraction>largest){largest=fraction;witness=rect;}}
                        ledger.Visit(1,"coarse/histogram-push",true);stack[++top]=x;
                    }
                    yield return false;
                }
                state.empty=largest;state.witness=witness;
            }
            typeof(HiddenObjectWindowDemand).GetMethod("CompleteSummary",PRIVATE).Invoke(graph,new object[]{summary});complete(new HiddenObjectWindowDemand.Patch{cells=patch,summary=summary});
        }

        [TestCase(false,false)][TestCase(true,false)][TestCase(true,true)]
        public void DeltaSplitMatchesPreviousRasterCellsWindowsAndWitnesses(bool hole,bool bilinear)
        {
            var plan=Fixture(hole,bilinear);var ledger=new HiddenObjectLayoutLedger("delta",32000000,768);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());ledger.ReserveForTests(0,12000000);
            using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger))
            {
                var before=graph.Empty();var spawn=new HiddenObjectSpawn(0,0,new Vector2(.13f,-.27f),-137,1,.83f);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],spawn.Position,spawn.Rotation,spawn.Scale));
                HiddenObjectWindowDemand.Patch old=null,current=null;Drain(LegacyPatch(graph,mask,before,plan.Items[0],spawn,bounds,p=>old=p));Drain(graph.BuildPatch(mask,before,plan.Items[0],spawn,bounds,p=>current=p));
                CollectionAssert.AreEqual(old.cells,current.cells);Assert.AreEqual(old.summary.occupied,current.summary.occupied);Assert.AreEqual(old.summary.maximum,current.summary.maximum);Assert.AreEqual(old.summary.sum,current.summary.sum);Assert.AreEqual(old.summary.debt,current.summary.debt);
                for(int w=0;w<graph.Windows.Length;w++){Assert.AreEqual(old.summary.windows[w].occupied,current.summary.windows[w].occupied);Assert.AreEqual(old.summary.windows[w].empty,current.summary.windows[w].empty);Assert.AreEqual(old.summary.windows[w].witness,current.summary.windows[w].witness);}Assert.AreEqual(0,before.occupied);Assert.IsFalse(current.cells.Any(mask.Contains));
            }
            Assert.AreEqual(0,ledger.CleanupDebt);Assert.AreEqual(0,ledger.LivePageBytes);
        }
        [Test] public void DeltaOwnerEpochPoseAndGraphAreStrictAndReleaseIsIdempotent()
        {
            var plan=Fixture(true,true);var ledger=new HiddenObjectLayoutLedger("delta-owner",32000000,768);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());ledger.ReserveForTests(0,12000000);
            using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger))
            {
                var before=graph.Empty();var pose=new HiddenObjectSpawn(0,0,Vector2.zero,39,1,.8f);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],pose.Position,pose.Rotation,pose.Scale));HiddenObjectWindowDemand.RasterDelta delta=null;long start=ledger.Used;
                Drain(graph.RasterizeDelta(mask,before,plan.Items[0],pose,bounds,d=>delta=d));Assert.IsNotNull(delta);Assert.LessOrEqual(ledger.Used-start+1,graph.DeltaUpper(bounds,plan.Items[0]));
                Assert.Throws<InvalidOperationException>(()=>graph.ValidateDelta(mask,before,pose.WithPosition(Vector2.one,0),bounds,delta));before.epoch++;Assert.Throws<InvalidOperationException>(()=>graph.ValidateDelta(mask,before,pose,bounds,delta));before.epoch--;
                using(var other=mask.Fork(Array.Empty<int>()))Assert.Throws<InvalidOperationException>(()=>graph.ValidateDelta(other,before,pose,bounds,delta));
                var otherGraph=new HiddenObjectWindowDemand(plan,ledger);Assert.Throws<InvalidOperationException>(()=>otherGraph.ValidateDelta(mask,before,pose,bounds,delta));
                delta.Dispose();long spent=ledger.Used;delta.Dispose();Assert.AreEqual(spent,ledger.Used);Assert.Throws<InvalidOperationException>(()=>graph.ValidateDelta(mask,before,pose,bounds,delta));Assert.AreEqual(0,before.occupied);
            }
            Assert.AreEqual(0,ledger.CleanupDebt);
        }
        [Test] public void DeltaCancellationBudgetThrowAndCallbackThrowKeepOriginalParentAndCleanup()
        {
            var plan=Fixture();var ledger=new HiddenObjectLayoutLedger("delta-cancel",32000000,768);var graph=new HiddenObjectWindowDemand(plan,ledger);Drain(graph.BuildAssociations());ledger.ReserveForTests(0,12000000);
            using(var mask=new HiddenObjectPrefixMask(graph.Columns*graph.Rows,ledger))
            {
                var before=graph.Empty();long parentDebt=ledger.CleanupDebt;var pose=new HiddenObjectSpawn(0,0,Vector2.zero,0,1,1);var bounds=HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[0],pose.Position,pose.Rotation,pose.Scale));
                var iterator=graph.RasterizeDelta(mask,before,plan.Items[0],pose,bounds,d=>Assert.Fail("Cancelled delta must not complete")).GetEnumerator();Assert.IsTrue(iterator.MoveNext());long spent=ledger.Used;iterator.Dispose();Assert.Greater(ledger.Used,spent);Assert.AreEqual(parentDebt,ledger.CleanupDebt);
                iterator=graph.RasterizeDelta(mask,before,plan.Items[0],pose,bounds,d=>{}).GetEnumerator();Assert.IsTrue(iterator.MoveNext());ledger.ReserveForTests(0,ledger.SoftUsed+ledger.CleanupDebt);Assert.Throws<HiddenObjectDiagnostic>(()=>iterator.MoveNext());iterator.Dispose();Assert.AreEqual(parentDebt,ledger.CleanupDebt);ledger.ReserveForTests(0,12000000);
                var error=Assert.Throws<InvalidOperationException>(()=>Drain(graph.RasterizeDelta(mask,before,plan.Items[0],pose,bounds,d=>throw new InvalidOperationException("callback-original"))));Assert.AreEqual("callback-original",error.Message);Assert.AreEqual(parentDebt,ledger.CleanupDebt);Assert.AreEqual(0,before.occupied);
            }
            Assert.AreEqual(0,ledger.CleanupDebt);Assert.AreEqual(0,ledger.LivePageBytes);
        }
        [Test] public void UnknownServiceCannotMasqueradeAsZeroAndLexicographicOrderIsUnweighted()
        {
            var a=new HiddenObjectWindowDemand.ServiceVector{known=true,maximum=.1f,sum=10,debt=30};var b=new HiddenObjectWindowDemand.ServiceVector{known=true,maximum=.2f,sum=0,debt=0};Assert.Less(HiddenObjectWindowDemand.CompareService(a,b),0);Assert.Throws<InvalidOperationException>(()=>HiddenObjectWindowDemand.CompareService(default,a));a.maximum=b.maximum;a.sum=b.sum;a.debt=1;Assert.Greater(HiddenObjectWindowDemand.CompareService(a,b),0);
        }
    }
}
