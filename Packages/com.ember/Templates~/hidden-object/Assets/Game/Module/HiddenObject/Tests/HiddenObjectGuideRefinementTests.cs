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
    public sealed class HiddenObjectGuideRefinementTests
    {
        private readonly List<UnityEngine.Object> _owned=new();
        private static void Drain(IEnumerable<bool> work){foreach(var step in work){}}
        private HiddenObjectItem Shape(string id,Func<int,int,bool> opaque)
        {
            var texture=new Texture2D(128,128,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point};_owned.Add(texture);
            var pixels=new Color32[16384];for(int y=0;y<128;y++)for(int x=0;x<128;x++)pixels[y*128+x]=new Color32(255,255,255,opaque(x/4,y/4)?(byte)255:(byte)0);texture.SetPixels32(pixels);texture.Apply();
            var sprite=Sprite.Create(texture,new Rect(0,0,128,128),Vector2.one*.5f,128,0,SpriteMeshType.FullRect);_owned.Add(sprite);
            var item=new HiddenObjectItem(id,id,sprite,Array.Empty<string>(),Array.Empty<Vector2>());item.ConfigureAppearance(1,HiddenObjectSizeClass.Large,Vector2.one,180,Array.Empty<string>());HiddenObjectOutlineBaker.Bake(item);return item;
        }
        private HiddenObjectPlan Fixture()
        {
            var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var ring=Shape("ring",(x,y)=>x<5||x>=27||y<5||y>=27);var bar=Shape("bar",(x,y)=>x>=14&&x<18);var sparse=Shape("sparse",(x,y)=>(x>=2&&x<6||x>=26&&x<30)&&(y>=2&&y<6||y>=26&&y<30));
            return new HiddenObjectPlan{LevelId="guide-topology",Seed=1001,Region=new Rect(0,0,1,1),Viewport=new HiddenObjectViewportSpec(1,Vector2.one*100,1,"test.guide",2,HiddenObjectScrollMode.Vertical),Settings=HiddenObjectEffectiveSettings.Resolve(level),Items=Array.AsReadOnly(new[]{ring,bar,sparse})};
        }
        private static HiddenObjectSpawn Spawn(int item)=>new(item,item,Vector2.one*.5f,0,1,1);
        private static Rect Bounds(HiddenObjectPlan plan,HiddenObjectSpawn spawn)=>HiddenObjectGeometry.Bounds(HiddenObjectGeometry.Transform(plan.Items[spawn.ItemIndex],spawn.Position,spawn.Rotation,spawn.Scale));
        private static bool[] Occupied(HiddenObjectPlacementGuide guide)=>(bool[])typeof(HiddenObjectPlacementGuide).GetField("_occupied",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(guide);
        private static HiddenObjectPlacementGuide EmptyGuide(HiddenObjectPlan plan){var guide=new HiddenObjectPlacementGuide(plan);Drain(guide.Refresh(Array.Empty<HiddenObjectSpawn>(),Array.Empty<Rect>(),Array.Empty<bool>()));return guide;}
        [TearDown] public void Cleanup(){for(int i=_owned.Count-1;i>=0;i--)if(_owned[i]!=null)UnityEngine.Object.DestroyImmediate(_owned[i]);_owned.Clear();}
        [Test] public void TrueAlphaResidualReversesOptimisticHollowAndSparseOuterHitScores()
        {
            var plan=Fixture();var guide=EmptyGuide(plan);var occupied=(bool[])Occupied(guide).Clone();string random=JsonUtility.ToJson(UnityEngine.Random.state);
            var ring=Spawn(0);var bar=Spawn(1);var sparse=Spawn(2);float oldBar=guide.SplitScore(bar,Bounds(plan,bar)),oldRing=guide.SplitScore(ring,Bounds(plan,ring)),oldSparse=guide.SplitScore(sparse,Bounds(plan,sparse));
            Assert.IsFalse(plan.Items[0].HitShape.Contains(Vector2.zero),"Real transparent centre must remain empty");Assert.IsFalse(plan.Items[2].HitShape.Contains(Vector2.zero));
            HiddenObjectGuideRefinement first=null;long before=guide.Work;Drain(guide.RefinePair(ring,Bounds(plan,ring),bar,Bounds(plan,bar),guide.Work,v=>first=v));
            Assert.IsNotNull(first);Assert.Greater(oldRing,oldBar);Assert.Less(first.gains[0],first.gains[1]);Assert.Greater(first.alphaHits[0],0);Assert.Greater(first.alphaHits[1],0);Assert.AreEqual(guide.Work-before,first.visits);Assert.LessOrEqual(first.visits,first.upperBound);
            HiddenObjectGuideRefinement second=null;Drain(guide.RefinePair(sparse,Bounds(plan,sparse),bar,Bounds(plan,bar),guide.Work,v=>second=v));Assert.IsNotNull(second);Assert.Greater(oldSparse,oldBar);Assert.Less(second.gains[0],second.gains[1]);
            CollectionAssert.AreEqual(occupied,Occupied(guide));Assert.AreEqual(random,JsonUtility.ToJson(UnityEngine.Random.state));
            var actual=new HiddenObjectRandom(1001,17);var expected=new HiddenObjectRandom(1001,17);Assert.IsTrue(guide.TryPoint(new Rect(0,0,1,1),Vector2.zero,ref actual,out var point));expected.Between(-.35f,.35f);expected.Between(-.35f,.35f);Assert.AreEqual(expected.Unit(),actual.Unit(),"The changed target still consumes exactly the old two position draws");
        }
        [Test] public void IncompletePairPublishesNoPartialScoreAndEpochCannotReuseScratch()
        {
            var plan=Fixture();var guide=EmptyGuide(plan);var mask=(bool[])Occupied(guide).Clone();var a=Spawn(0);var b=Spawn(1);HiddenObjectGuideRefinement result=null;
            var iterator=guide.RefinePair(a,Bounds(plan,a),b,Bounds(plan,b),guide.Work,v=>result=v).GetEnumerator();int steps=0;
            while(iterator.MoveNext()&&guide.PartialScores==0)Assert.Less(++steps,10000);
            Assert.AreEqual(1,guide.PartialScores);Assert.IsNull(result,"One completed score must never escape as a usable pair");long spent=guide.Work;int epoch=guide.Epoch;guide.Invalidate();while(iterator.MoveNext()){}iterator.Dispose();
            Assert.IsNull(result);Assert.Greater(guide.Epoch,epoch);Assert.GreaterOrEqual(guide.Work,spent);Assert.IsFalse(guide.RefinementRunning);Assert.AreEqual("EpochChanged",guide.RefinementReason);CollectionAssert.AreEqual(mask,Occupied(guide));
        }
        [Test] public void CancellationAndBudgetSkipKeepOriginalStateAndMonotonicFees()
        {
            var plan=Fixture();var guide=EmptyGuide(plan);var mask=(bool[])Occupied(guide).Clone();var a=Spawn(0);var b=Spawn(1);HiddenObjectGuideRefinement result=null;long before=guide.Work;
            var iterator=guide.RefinePair(a,Bounds(plan,a),b,Bounds(plan,b),guide.Work,v=>result=v).GetEnumerator();Assert.IsTrue(iterator.MoveNext());iterator.Dispose();Assert.IsNull(result);Assert.Greater(guide.Work,before);Assert.IsFalse(guide.RefinementRunning);CollectionAssert.AreEqual(mask,Occupied(guide));
            long spent=guide.Work;Drain(guide.RefinePair(a,Bounds(plan,a),b,Bounds(plan,b),12000000,v=>result=v));Assert.IsNull(result);Assert.AreEqual(spent,guide.Work);Assert.AreEqual(0,guide.PartialScores);Assert.AreEqual("BudgetReserve",guide.RefinementReason);Assert.AreEqual(1,guide.RefinementBudgetSkips);CollectionAssert.AreEqual(mask,Occupied(guide));
            Drain(guide.RefinePair(a,Bounds(plan,a),b,Bounds(plan,b),guide.Work,v=>result=v));Assert.IsNotNull(result);Assert.LessOrEqual(result.visits,result.upperBound);Assert.Greater(guide.Work,spent);CollectionAssert.AreEqual(mask,Occupied(guide));
        }
    }
}
