using System;
using System.Linq;
using Game.HiddenObject.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectAssistTests
    {
        private const string LEVEL="Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset";
        private static HiddenObjectLevel Sample=>AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>(LEVEL);

        private static HiddenObjectItem Shape(Func<int,int,int> alpha,string id="fixture")
        {
            var a=new byte[256];
            for(int i=0;i<256;i++)a[i]=(byte)alpha(i%16,i/16);
            var corners=new Vector2[]{new(0,0),new(16,0),new(16,16),new(0,16)};
            var item=new HiddenObjectItem(id,"test",Sample.Catalog.Items[0].Sprite,null,corners);
            var hit=new HiddenObjectHitShape(16,16,Vector2.zero,Vector2.one,a,false,corners,new[]{0,1,2,0,2,3},new Vector2(3,3),1);
            item.SetGeometry(new[]{new HiddenObjectContour(corners)},hit,"fixture",0,0);
            return item;
        }

        private static void WithCatalog(Action<HiddenObjectLevel,HiddenObjectCatalog> test)
        {
            var level=UnityEngine.Object.Instantiate(Sample);
            var catalog=UnityEngine.Object.Instantiate(level.Catalog);
            try
            {
                using var so=new SerializedObject(level);
                so.FindProperty("_catalog").objectReferenceValue=catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
                test(level,catalog);
            }
            finally{UnityEngine.Object.DestroyImmediate(catalog);UnityEngine.Object.DestroyImmediate(level);}
        }

        [Test] public void BakeIsAtomicAndIgnoresMissingDerivedVersionWhenCheckingSource()
        {
            WithCatalog((level,catalog)=>
            {
                using var data=new SerializedObject(catalog);
                var entry=data.FindProperty("_items").GetArrayElementAtIndex(0);
                var seeds=entry.FindPropertyRelative("_assistSettings").FindPropertyRelative("fill");
                seeds.arraySize=1;
                seeds.GetArrayElementAtIndex(0).vector2IntValue=Vector2Int.zero;
                data.ApplyModifiedPropertiesWithoutUndo();
                var item=catalog.Items[0];
                var snapshot=JsonUtility.ToJson(item);
                var hit=item.HitShape;
                StringAssert.Contains("AssistSeedInvalid",Assert.Throws<ArgumentException>(()=>HiddenObjectOutlineBaker.Bake(item,17)).Message);
                Assert.AreEqual(snapshot,JsonUtility.ToJson(item));
                Assert.AreSame(hit,item.HitShape);
                data.Update();
                seeds.arraySize=0;
                entry.FindPropertyRelative("_assistSettings").FindPropertyRelative("width").floatValue=2;
                entry.FindPropertyRelative("_sprite").objectReferenceValue=catalog.Items[1].Sprite;
                data.ApplyModifiedPropertiesWithoutUndo();
                item=catalog.Items[0];
                Assert.IsFalse(item.HasAssist);
                Assert.IsFalse(item.AssistSettings.Empty);
                snapshot=JsonUtility.ToJson(item);
                Assert.AreEqual("AssistSourceChanged",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectOutlineBaker.Bake(item,17)).Code);
                Assert.AreEqual(snapshot,JsonUtility.ToJson(item));
                HiddenObjectAssistBaker.Build(item,default);
                HiddenObjectOutlineBaker.Bake(item,17);
                Assert.IsTrue(item.VerifyGeometry()&&item.VerifyAssist());
            });
        }

        [Test] public void SameSourceDifferentAssistAccounting()
        {
            WithCatalog((level,catalog)=>
            {
                var items=catalog.Items.Where(i=>level.Pool.Contains(i.Id)).Take(3).ToArray();
                var source=items[0];
                foreach(var item in items.Skip(1))
                {
                    // 模拟同图不同 ID，保留各自标签和属性。
                    var field=typeof(HiddenObjectItem).GetField("_sprite",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                    field.SetValue(item,source.Sprite);
                    item.ConfigureAppearance(source.Size,item.SizeClass,source.ScaleRange,item.Rotation,item.SimilarityGroups.ToArray(),item.Weight);
                    item.SetGeometry(source.Contours.ToArray(),source.HitShape,source.ResourceSignature,source.BakeError,source.FilledArea,source.BakeLogicalPixelsPerWorld);
                }
                var plain=HiddenObjectPlan.Capture(level,1001,out _);
                for(int i=0;i<items.Length;i++)HiddenObjectAssistBaker.Build(items[i],new HiddenObjectAssistSettings{width=i<2?2:3});
                var plan=HiddenObjectPlan.Capture(level,1001,out _);
                var copies=items.Select(a=>plan.Items.Single(b=>b.Id==a.Id)).ToArray();
                Assert.AreSame(copies[0].HitShape,copies[2].HitShape);
                Assert.AreSame(copies[0].AssistData.bits,copies[1].AssistData.bits);
                Assert.AreNotSame(copies[0].AssistData.bits,copies[2].AssistData.bits);
                Assert.AreEqual(plain.HitDataBytes+items[0].AssistBytes+items[2].AssistBytes,plan.HitDataBytes);
            });
        }

        [Test] public void AnisotropicSweepClippingAndExhaustiveSquare()
        {
            var item=Shape((x,y)=>y==7&&x>=2&&x<=13?255:0);
            var corners=new Vector2[]{new(0,0),new(32,0),new(32,16),new(0,16)};
            var alpha=Enumerable.Range(0,256).Select(i=>item.HitShape.AlphaByte(i)).ToArray();
            var hit=new HiddenObjectHitShape(16,16,Vector2.zero,new Vector2(2,1),alpha,false,corners,new[]{0,1,2,0,2,3},new Vector2(5,7.5f),1);
            var contour=new HiddenObjectContour(new Vector2[]{new(4,7),new(28,7),new(28,8),new(4,8)});
            item.SetGeometry(new[]{contour},hit,"wide",0,0);
            var result=HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{angle=45,width=4});
            // ±4 法线终点网格偏移 (±1.414,∓2.828)，依次跨 y、x、y、y 边界。
            var cells=new bool[16,16];
            int clipped=0;
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)
            {
                int dy=y-7,dx=Math.Abs(dy)<=1?0:-Math.Sign(dy);
                bool swept=Math.Abs(dy)<=3&&x-dx>=2&&x-dx<=13&&2*x+dy>=4&&2*x+dy<=26;
                bool safe=Math.Pow(Math.Abs(2*x+1-16)+1,2)+Math.Pow(Math.Abs(dy)+.5,2)<=144.25;
                if(swept&&!safe){clipped++;Assert.IsTrue(result.Clipped(x,y));}
                cells[x,y]=swept&&safe;
                Assert.AreEqual(cells[x,y],item.ClassifyLocal(new Vector2(2*x+1,y+.5f))!=HiddenObjectHitKind.None,$"{x},{y}");
            }
            Assert.Greater(clipped,0);
            Assert.AreEqual(clipped,item.AssistClipped);
            int best=0;
            for(int y=0;y<16;y++)for(int x=0;x<16;x++)for(int n=1;n<=16-Math.Max(x,y);n++)
            {
                bool solid=true;
                for(int u=x;u<x+n;u++)for(int v=y;v<y+n;v++)solid&=cells[u,v];
                if(solid)best=Math.Max(best,n);
            }
            Assert.AreEqual(best-.002f,item.EffectiveCoreSide,.0001f);
        }

        [TestCase(false)] [TestCase(true)]
        public void RequiredAssistInFinalLayout(bool adaptive)
        {
            WithCatalog((level,catalog)=>
            {
                if(!adaptive)
                {
                    level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);
                    using var so=new SerializedObject(level);
                    so.FindProperty("_region").rectValue=new Rect(-30,-2.75f,60,5.5f);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    float core=20.5f*Mathf.Sqrt(2)/level.Viewport.LogicalPixelsPerWorld;
                    foreach(var entry in catalog.Items)
                        entry.ConfigureAppearance(Mathf.Max(1.2f,core/entry.HitShape.CoreSide),entry.SizeClass,Vector2.one,
                            entry.Rotation,entry.SimilarityGroups.ToArray(),entry.Weight);
                }
                var limits=HiddenObjectClickLimits.Defaults;
                limits.adaptiveLogicalCore=10.75f;
                level.ConfigureClickLimits(limits);
                var item=catalog.Items.First(x=>x.Id=="mint-leaf");
                item.ConfigureAppearance(item.Size*(adaptive?.91f:.97f),item.SizeClass,item.ScaleRange,item.Rotation,item.SimilarityGroups.ToArray(),item.Weight);
                HiddenObjectOutlineBaker.Bake(item,adaptive?18:level.Viewport.LogicalPixelsPerWorld);
                var context=new HiddenObjectWindowContext(new Vector2(1920,1080),new Rect(0,0,1920,1080),0,0);
                var options=adaptive?new HiddenObjectEntryOptions(windowSnapshot:HiddenObjectWindowSnapshot.Resolve(level,null,context)):null;
                Assert.AreEqual("RotationClickSizeConflict",Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectPlan.Generate(level,1001,options)).Code);
                HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{width=10});
                var plan=HiddenObjectPlan.Generate(level,1001,options);
                Assert.IsTrue(plan.Spawns.Any(s=>plan.Items[s.ItemIndex].Id==item.Id));
                var size=plan.ClickWorldSizes[item.Id];
                Assert.IsNotNull(limits.Evaluate(adaptive,size.side,size.core*item.HitShape.CoreSide/item.EffectiveCoreSide,plan.Viewport));
                Assert.IsNull(limits.Evaluate(adaptive,size.side,size.core,plan.Viewport));
                if(adaptive)
                {
                    // 合成窗口夹具需要独立的最差尺寸见证，不能沿用完整生成池中的其他最小物品。
                    var window=HiddenObjectPlan.Capture(level,1001,out _,options);
                    window.Region=plan.Region;
                    window.Continuity=plan.Continuity;
                    CheckResizeAndOrder(window);
                }
            });
        }

        private static void CheckResizeAndOrder(HiddenObjectPlan plan)
        {
            var large=plan.Viewport;
            var small=new HiddenObjectViewportSpec(large.ReferenceAspect,large.LogicalPlayableSize,large.VisibleWorldHeight,
                "reduced",mode:large.Mode,actualPixelHeight:16*large.VisibleWorldHeight);
            var fixture=Shape((x,y)=>y==7?255:0);
            HiddenObjectAssistBaker.Build(fixture,new HiddenObjectAssistSettings{width=2});
            var other=Shape((x,y)=>y==7?255:0,"other");
            HiddenObjectAssistBaker.Build(other,new HiddenObjectAssistSettings{width=2});
            plan.Items=new[]{fixture.Freeze(),other.Freeze()};
            plan.Tasks=Array.Empty<HiddenObjectTaskPlan>();
            var center=large.Frame(plan.Region).InitialCenter;
            var lower=center-fixture.EffectiveCore*.2f;
            var upper=lower+Vector2.up*.85f;
            plan.RecordClickSize(fixture.Id,0,new HiddenObjectOrientationProfile().Resolve(0,0),2,1,.65f);
            plan.RecordClickSize(other.Id,1,new HiddenObjectOrientationProfile().Resolve(0,0),2,1,1);
            Assert.IsNull(plan.ClickLimits.Evaluate(true,2,.65f,large));
            Assert.IsNotNull(plan.ClickLimits.Evaluate(true,2,.65f,small));
            void Validate(HiddenObjectViewportSpec view)
            {
                using var job=new HiddenObjectViewportValidationJob(plan,view);
                while(!job.Step(1000,5)){}
            }
            foreach(bool reverse in new[]{false,true})
            {
                var low=new HiddenObjectSpawn(reverse?1:0,0,lower,0,2,.2f);
                var high=new HiddenObjectSpawn(reverse?0:1,1,upper,0,2,.2f);
                var a=new Rect(center-new Vector2(1.6f,.1f),new Vector2(3.2f,.2f));
                var b=new Rect(a.position+Vector2.up*.85f,a.size);
                plan.Spawns=reverse?new[]{high,low}:new[]{low,high};
                plan.SafetyBounds=reverse?new[]{b,a}:new[]{a,b};
                Assert.DoesNotThrow(()=>Validate(large));
                if(reverse){Assert.DoesNotThrow(()=>Validate(small));continue;}
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>Validate(small));
                Assert.AreEqual("AssistOccluded",error.Code);
                StringAssert.Contains("instance/0",error.Field);
                StringAssert.Contains("instance=1",error.Message);
            }
        }

        [TestCase(false,true,0)]
        [TestCase(true,true,1)]
        [TestCase(false,false,1)]
        public void WorldArbitratesVisibleBeforeAssistEvenWithFullBuffer(bool rearAssist,bool frontAssist,int winner)
        {
            var plan=HiddenObjectPlan.Generate(Sample,1001);
            using var session=new HiddenObjectSession(plan,7);
            var root=new GameObject("Owned.Arbitration");
            try
            {
                root.layer=30;
                var world=root.AddComponent<HiddenObjectWorld>();
                var camera=root.AddComponent<Camera>();
                camera.orthographic=true;
                camera.transform.position=new Vector3(0,0,-10);
                camera.pixelRect=new Rect(0,0,256,256);
                var bodies=new HiddenObjectWorldItem[2];
                var shapes=new HiddenObjectItem[2];
                var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
                void Set(string name,object value)=>typeof(HiddenObjectWorld).GetField(name,flags).SetValue(world,value);
                Set("_items",bodies);
                Set("_output",camera);
                Set("_viewport",camera.pixelRect);
                typeof(HiddenObjectWorld).GetProperty("Session").SetValue(world,session);
                var query=typeof(HiddenObjectWorld).GetMethod("Hit",flags);
                int Hit()=> (int)query.Invoke(world,new object[]{camera.pixelRect.center});
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameResource/HiddenObject/Prefabs/HiddenObjectWorldItem.prefab");
                for(int id=0;id<2;id++)
                {
                    var item=shapes[id]=Shape((x,y)=>Math.Max(Math.Abs(x-7),Math.Abs(y-7))==5?255:0);
                    HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(7,7)}});
                    var body=bodies[id]=UnityEngine.Object.Instantiate(prefab).GetComponent<HiddenObjectWorldItem>();
                    body.gameObject.layer=root.layer;
                    var local=new Vector2((id==0?rearAssist:frontAssist)?7.5f:2.5f,7.5f);
                    float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1);
                    var spawn=new HiddenObjectSpawn(id,0,-(Vector2)(Quaternion.Euler(0,0,37)*(Vector3)local),37,1,
                        motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,plan.EffectRecipe));
                    body.Configure(spawn,item,spawn.MotionPadding,plan.EffectRecipe.Limits,plan.EffectRecipe);
                    body.transform.SetParent(root.transform,true);
                    body.BindPresentation(plan,7);
                }
                Physics2D.SyncTransforms();
                Assert.AreEqual(!rearAssist,bodies[0].ContainsVisible(Vector2.zero));
                Assert.AreEqual(!frontAssist,bodies[1].ContainsVisible(Vector2.zero));
                Assert.AreEqual(winner,Hit());
                var front=bodies[1];
                if(frontAssist&&!rearAssist)
                {
                    var shape=shapes[1];
                    Vector2 local=front.CurrentInverse.MultiplyPoint3x4(Vector2.zero);
                    Assert.Less(Vector2.Distance(local,new Vector2(7.5f,7.5f)),.001f);
                    Assert.AreEqual(0,shape.HitShape.AlphaByte(7*16+7));
                    HiddenObjectAssistBaker.Build(shape,new HiddenObjectAssistSettings());
                    Assert.AreEqual(HiddenObjectHitKind.None,front.Classify(Vector2.zero));
                    Assert.AreEqual(0,Hit());
                    Assert.Throws<InvalidOperationException>(()=>front.CapturePress(Vector2.zero));
                    Assert.IsFalse(front.Presentation.TryPress(Vector2.zero,1));
                    HiddenObjectAssistBaker.Build(shape,new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(7,7)}});
                }
                front.CapturePress(Vector2.zero);
                Assert.IsTrue(front.Presentation.TryPress(Vector2.zero,1));
                Assert.IsFalse(front.Presentation.TryPress(Vector2.zero,1));
                front.Presentation.Step(.03f,0);
                Assert.AreEqual(frontAssist?HiddenObjectHitKind.Assist:HiddenObjectHitKind.Visible,front.Classify(Vector2.zero));
                Assert.AreEqual(winner,Hit());
                var clutter=new GameObject("Owned.Clutter");
                clutter.transform.SetParent(root.transform);
                clutter.layer=root.layer;
                for(int i=0;i<512;i++)clutter.AddComponent<BoxCollider2D>();
                Physics2D.SyncTransforms();
                Assert.AreEqual(winner,Hit());
                Assert.AreEqual(1,world.HitOverflowCount);
                bodies[0].SetVisible(false);
                Assert.AreEqual(1,Hit());
                front.Presentation.Correct();
                Assert.AreEqual(-1,Hit());
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test] public void RingCoreSealAndClear()
        {
            var item=Shape((x,y)=>Math.Max(Math.Abs(x-7),Math.Abs(y-7))==5?255:0);
            var config=new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(7,7)}};
            Assert.IsTrue(item.VerifyAssist());
            HiddenObjectAssistBaker.Build(item,config);
            Assert.AreEqual(10.998f,item.EffectiveCoreSide,.0001f);
            for(int i=0;i<256;i++)
            {
                int x=i%16,y=i/16,r=Math.Max(Math.Abs(x-7),Math.Abs(y-7));
                Assert.AreEqual(r>5?HiddenObjectHitKind.None:r==5?HiddenObjectHitKind.Visible:HiddenObjectHitKind.Assist,
                    item.ClassifyLocal(new Vector2(x+.5f,y+.5f)));
            }
            var frozen=item.Freeze();
            var seal=item.AssistSeal;
            HiddenObjectAssistBaker.Build(item,config);
            Assert.AreEqual(seal,item.AssistSeal);
            item.AssistData.bits[0]^=1;
            Assert.IsFalse(item.VerifyAssist());
            Assert.IsTrue(frozen.VerifyAssist());
            Assert.IsFalse(item.HitShape.Contains(new Vector2(7,7)));
            HiddenObjectAssistBaker.Build(item,default);
            Assert.AreEqual(HiddenObjectHitKind.None,item.ClassifyLocal(new Vector2(7,7)));
            Assert.AreEqual(0,item.AssistBytes);
            Assert.IsTrue(HiddenObjectPlan.FitsHitBudget(1L<<25));
            Assert.IsFalse(HiddenObjectPlan.FitsHitBudget((1L<<25)+1));
        }

        [Test] public void HolesConcavityOpenSeamAndWeakEdge()
        {
            var item=Shape((x,y)=>x>=1&&x<=14&&y>=2&&y<=13&&(x==1||x==7||x==14||y==2||y==13)?255:0);
            HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(4,5)},
                protect=new[]{new Vector2Int(9,5)},width=2,angle=90});
            Assert.AreEqual(HiddenObjectHitKind.Assist,item.ClassifyLocal(new Vector2(4,5)));
            Assert.AreEqual(HiddenObjectHitKind.None,item.ClassifyLocal(new Vector2(8,5)));
            foreach(int weak in new[]{0,15})
            {
                var open=Shape((x,y)=>x==2&&y==2?weak:Math.Max(Math.Abs(x-7),Math.Abs(y-7))==5?255:0);
                Assert.Throws<ArgumentException>(()=>HiddenObjectAssistBaker.Build(open,
                    new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(7,7)}}));
            }
            var ring=Shape((x,y)=>{int d=(x-7)*(x-7)+(y-7)*(y-7);return d>=12&&d<=36?255:0;});
            HiddenObjectAssistBaker.Build(ring,new HiddenObjectAssistSettings{fill=new[]{new Vector2Int(7,7)}});
            Assert.AreEqual(HiddenObjectHitKind.Assist,ring.ClassifyLocal(new Vector2(7,7)));
            Assert.AreEqual(HiddenObjectHitKind.None,ring.ClassifyLocal(new Vector2(2,2)));
        }

        [TestCase(0)] [TestCase(90)] [TestCase(45)] [TestCase(27)] [TestCase(135)]
        public void AxisEndpointsAndTransforms(int angle)
        {
            var axis=new Vector2(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
            float min=100,max=-100;
            var item=Shape((x,y)=>
            {
                var p=new Vector2(x-8,y-8);
                if(Mathf.Abs(Vector2.Dot(p,axis))>5.1f||Mathf.Abs(Vector2.Dot(p,Vector2.Perpendicular(axis)))>.6f)return 0;
                float d=Vector2.Dot(p,axis);
                min=Mathf.Min(min,d);max=Mathf.Max(max,d);return 255;
            });
            HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{angle=angle,width=2});
            var matrix=Matrix4x4.TRS(Vector3.one,Quaternion.Euler(0,0,37),new Vector3(-2,2,1));
            for(int y=-3;y<19;y++)for(int x=-3;x<19;x++)
            {
                Vector2 p=new(x+.5f,y+.5f);
                if(item.ClassifyLocal(p)!=HiddenObjectHitKind.Assist)continue;
                Assert.That(Vector2.Dot(p-Vector2.one*8.5f,axis),Is.InRange(min-.001f,max+.001f));
                Assert.AreEqual(HiddenObjectHitKind.Assist,item.ClassifyLocal(matrix.inverse.MultiplyPoint3x4(matrix.MultiplyPoint3x4(p))));
            }
            if(angle==0)Assert.AreEqual(4.998f,item.EffectiveCoreSide,.0001f);
        }

        [Test] public void ManualBranchesAndLimits()
        {
            var item=Shape((x,y)=>x==4||x==10||y==3&&x>=4&&x<=10?255:0);
            HiddenObjectCapsule Arm(float x)=>new(){start=new Vector2(x,4.5f),end=new Vector2(x,9.5f),radius=1.5f};
            HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{capsules=new[]{Arm(4.5f),Arm(10.5f)}});
            Assert.AreEqual(HiddenObjectHitKind.Assist,item.ClassifyLocal(new Vector2(5.5f,7.5f)));
            Assert.AreEqual(HiddenObjectHitKind.None,item.ClassifyLocal(new Vector2(7.5f,7.5f)));
            Assert.Throws<ArgumentException>(()=>HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{width=5}));
            Assert.Throws<ArgumentException>(()=>HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{capsules=new[]{Arm(14.5f)}}));
        }

        [Test] public void CaptureAndWindowOcclusion()
        {
            var level=UnityEngine.Object.Instantiate(Sample);
            var catalog=UnityEngine.Object.Instantiate(level.Catalog);
            try
            {
                var so=new SerializedObject(level);
                so.FindProperty("_catalog").objectReferenceValue=catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
                var before=HiddenObjectPlan.Capture(level,1001,out _);
                var item=catalog.Items.First(x=>level.Pool.Contains(x.Id));
                HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{width=2});
                var plan=HiddenObjectPlan.Capture(level,1001,out _);
                Assert.AreNotEqual(before.ContentHash,plan.ContentHash);
                Assert.AreEqual(before.HitDataBytes+item.AssistBytes,plan.HitDataBytes);
                Assert.Throws<HiddenObjectDiagnostic>(()=>before.ValidateClickSource(level));
                var generated=HiddenObjectPlan.Generate(level,1001);
                Assert.IsTrue(generated.Spawns.Count>0);
                generated.ValidateResources();
                HiddenObjectAssistBaker.Build(item,default);
                Assert.AreEqual("ClickSourceChanged",Assert.Throws<HiddenObjectDiagnostic>(()=>plan.ValidateClickSource(level)).Code);
                var fixture=Shape((x,y)=>y==7?255:0);
                HiddenObjectAssistBaker.Build(fixture,new HiddenObjectAssistSettings{width=2});
                plan.Items=new[]{fixture.Freeze()};
                plan.Tasks=Array.Empty<HiddenObjectTaskPlan>();
                plan.Region=generated.Region;
                var center=plan.Viewport.Frame(plan.Region).InitialCenter;
                var position=center-fixture.EffectiveCore*.1f;
                plan.Spawns=new[]{new HiddenObjectSpawn(0,0,position,0,1,.1f),new HiddenObjectSpawn(1,0,position,0,1,.1f)};
                plan.SafetyBounds=new[]{new Rect(center-Vector2.one*.1f,Vector2.one*.2f),new Rect(center-Vector2.one*.1f,Vector2.one*.2f)};
                plan.RecordClickSize(fixture.Id,0,new HiddenObjectOrientationProfile().Resolve(0,0),2,1,.001f);
                Assert.AreEqual("AssistOccluded",Assert.Throws<HiddenObjectDiagnostic>(()=>plan.ProveClicks(plan.Viewport,null).ToList()).Code);
                plan.RecordClickSize(fixture.Id,0,new HiddenObjectOrientationProfile().Resolve(0,0),2,1,1);
                Assert.DoesNotThrow(()=>plan.ProveClicks(plan.Viewport,null).ToList());

                level.ConfigureDifficulty(HiddenObjectDifficulty.Easy);
                so.Update();
                so.FindProperty("_region").rectValue=new Rect(-30,-2.75f,60,5.5f);
                so.ApplyModifiedPropertiesWithoutUndo();
                float core=20.5f*Mathf.Sqrt(2)/level.Viewport.LogicalPixelsPerWorld;
                foreach(var entry in catalog.Items)
                    entry.ConfigureAppearance(Mathf.Max(1.2f,core/entry.HitShape.CoreSide),entry.SizeClass,Vector2.one,
                        entry.Rotation,entry.SimilarityGroups.ToArray(),entry.Weight);
                HiddenObjectOutlineBaker.Bake(item,level.Viewport.LogicalPixelsPerWorld);
                HiddenObjectAssistBaker.Build(item,new HiddenObjectAssistSettings{width=2});
                var fixedPlan=HiddenObjectPlan.Generate(level,1010);
                Assert.AreEqual(60,fixedPlan.Spawns.Count);
                Assert.IsTrue(fixedPlan.Items.Any(x=>x.HasAssist));
            }
            finally{UnityEngine.Object.DestroyImmediate(catalog);UnityEngine.Object.DestroyImmediate(level);}
        }
    }
}
