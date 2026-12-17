using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectMotionTests
    {
        #region 内部参数
        private static readonly string EVIDENCE=System.IO.Path.Combine(TestContext.CurrentContext.WorkDirectory ?? "Temp","HiddenObjectTests","HiddenObjectMotionTests")+System.IO.Path.DirectorySeparatorChar;
        #endregion
        #region 外部方法
        [Test] public void VisualPose_WorldOffsetsAndPivotComposition()
        {
            var pivot=new Vector2(.4f,-.2f);var offset=new Vector2(.018f,0);int checkedVertices=0;
            foreach(float angle in new[]{0,37,90,-135})foreach(float scale in new[]{.5f,1,2.5f})
            {
                var root=new GameObject("I2-MatrixFixture");var child=new GameObject("VisualRoot");child.transform.SetParent(root.transform,false);
                try
                {
                    root.transform.position=new Vector3(11,-3);root.transform.rotation=Quaternion.Euler(0,0,angle);root.transform.localScale=Vector3.one*scale;
                    var basis=HiddenObjectMotionEnvelope.Base(new Vector2(11,-3),angle,scale);var q=(Vector2)basis.MultiplyPoint3x4(pivot);
                    if(angle==90&&scale==2.5f)Assert.Less(Vector2.Distance(q,new Vector2(11.5f,-2)),1e-5f);
                    foreach(float delta in new[]{0,4,-6})foreach(float ratio in new[]{1,1.02f})
                    {
                        var pose=new HiddenObjectVisualPose(offset,delta,ratio,Color.white);var current=HiddenObjectMotionEnvelope.Compose(basis,pivot,pose);
                        HiddenObjectMotionEnvelope.ApplyLocal(child.transform,basis,current);
                        foreach(var v in new[]{new Vector2(-.7f,-.4f),new Vector2(.8f,-.4f),new Vector2(.8f,.6f),pivot})
                        {
                            var b=(Vector2)basis.MultiplyPoint3x4(v);float rad=delta*Mathf.Deg2Rad;var w=b-q;
                            var expected=q+offset+ratio*new Vector2(Mathf.Cos(rad)*w.x-Mathf.Sin(rad)*w.y,Mathf.Sin(rad)*w.x+Mathf.Cos(rad)*w.y);
                            Assert.Less(Vector2.Distance(current.MultiplyPoint3x4(v),expected),2e-5f);
                            Assert.Less(Vector2.Distance(child.transform.localToWorldMatrix.MultiplyPoint3x4(v),expected),2e-5f);
                            if(delta==0&&ratio==1)Assert.Less(Vector2.Distance((Vector2)current.MultiplyPoint3x4(v)-b,offset),2e-5f);
                            checkedVertices++;
                        }
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            Directory.CreateDirectory(EVIDENCE+"geometry");File.WriteAllText(EVIDENCE+"geometry/matrix-slice.txt","independent vertices="+checkedVertices+"; base angles0/37/90/-135; scales.5/1/2.5; offset worldX=.018; pivot(.4,-.2); actual child world matrix verified");
        }

        [Test] public void PressPin_UsesCapturedFullMatrixAndNeverAccumulates()
        {
            foreach(float baseAngle in new[]{37,90,-135})foreach(float scale in new[]{.5f,2.5f})
            {
                var basis=HiddenObjectMotionEnvelope.Base(new Vector2(11,-3),baseAngle,scale);
                var captured=HiddenObjectMotionEnvelope.Compose(basis,new Vector2(.4f,-.2f),new HiddenObjectVisualPose(new Vector2(.018f,-.007f),4,1.01f,Color.white));
                var localPoint=new Vector2(.71f,-.29f);var pin=(Vector2)captured.MultiplyPoint3x4(localPoint);
                for(int i=0;i<=120;i++)
                {
                    float ratio=1+.02f*Mathf.Sin(i*Mathf.PI/120);var matrix=HiddenObjectMotionEnvelope.Press(captured,pin,ratio);
                    Assert.Less(Vector2.Distance(matrix.MultiplyPoint3x4(localPoint),pin),2e-5f);
                    Assert.Less(Vector2.Distance(matrix.inverse.MultiplyPoint3x4(pin),localPoint),2e-5f);
                }
                Assert.AreEqual(captured,HiddenObjectMotionEnvelope.Press(captured,pin,1));
            }
        }

        [Test] public void MotionEnvelope_AnalyticBoundCoversCaptureAndArbitraryPressPins()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
            var limits=new HiddenObjectEffectLimits(new HiddenObjectPoseLimits(.025f,2,1,1),1,1.02f);int samples=0;float maxFraction=0;
            foreach(var item in catalog.Items)foreach(float scale in new[]{.5f,1,2.5f})
            {
                var pivot=HiddenObjectMotionEnvelope.Pivot(item);var basis=HiddenObjectMotionEnvelope.Base(new Vector2(11,-3),37,scale);
                float padding=HiddenObjectMotionEnvelope.Padding(HiddenObjectMotionEnvelope.Radius(item,pivot,scale),limits);
                foreach(int sign in new[]{-1,1})
                {
                    var capture=HiddenObjectMotionEnvelope.Compose(basis,pivot,new HiddenObjectVisualPose(new Vector2(sign*.025f,0),sign*2,1,Color.white));
                    foreach(var path in item.Contours)foreach(var pinVertex in path.Points)
                    {
                        var pin=(Vector2)capture.MultiplyPoint3x4(pinVertex);var press=HiddenObjectMotionEnvelope.Press(capture,pin,1.02f);
                        foreach(var contour in item.Contours)foreach(var v in contour.Points)
                        {
                            float d=Vector2.Distance(press.MultiplyPoint3x4(v),basis.MultiplyPoint3x4(v));Assert.LessOrEqual(d,padding+1e-5f);maxFraction=Mathf.Max(maxFraction,d/padding);samples++;
                        }
                    }
                }
            }
            Directory.CreateDirectory(EVIDENCE+"geometry");File.WriteAllText(EVIDENCE+"geometry/envelope-slice.txt","samples="+samples+";maxObserved/padding="+maxFraction+"; every contour pin and vertex; capture translation+rotation, nonunit base scale");
        }

        [Test] public void AnimatedHit_RealRendererAndStaticPhysicsCandidateUseCurrentFullMatrix()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
            var item=catalog.Items.Single(i=>i.Id=="silver-dial");var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameResource/HiddenObject/Prefabs/HiddenObjectWorldItem.prefab");
            var instance=UnityEngine.Object.Instantiate(prefab);try
            {
                var body=instance.GetComponent<HiddenObjectWorldItem>();var limits=new HiddenObjectEffectLimits(new HiddenObjectPoseLimits(.025f,2,1,1.02f),1,1.02f);
                float padding=HiddenObjectMotionEnvelope.Padding(HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),2.5f),limits);
                body.Configure(new HiddenObjectSpawn(0,0,new Vector2(11,-3),37,1,2.5f),item,padding,limits);Physics2D.SyncTransforms();
                var basis=body.BaseWorldMatrix;body.ApplyPose(new HiddenObjectVisualPose(new Vector2(.018f,0),2,1,Color.white));
                var core=(Vector2)body.CurrentWorldMatrix.MultiplyPoint3x4(item.HitShape.Core);
                var holeLocal=item.HitShape.Origin+Vector2.Scale(item.HitShape.Step,new Vector2(82,93));Assert.IsFalse(item.HitShape.Contains(holeLocal),"Native off-centre ring hole");
                var hole=(Vector2)body.CurrentWorldMatrix.MultiplyPoint3x4(holeLocal);Assert.IsTrue(body.Collider.OverlapPoint(hole));Assert.IsFalse(body.ContainsVisible(hole));Assert.IsTrue(body.ContainsVisible(core));
                body.CapturePress(core);for(int f=0;f<=30;f++)
                {
                    body.ApplyPress(1+.02f*f/30,Color.white);Assert.IsTrue(body.ContainsVisible(core));
                    foreach(var contour in item.Contours)foreach(var v in contour.Points)Assert.Less(Vector3.Distance(body.Visual.localToWorldMatrix.MultiplyPoint3x4(v),body.CurrentWorldMatrix.MultiplyPoint3x4(v)),2e-5f);
                }
                Assert.AreEqual(basis,body.BaseWorldMatrix);body.ResetPose();Assert.AreEqual(basis,body.CurrentWorldMatrix);
                Directory.CreateDirectory(EVIDENCE+"geometry");File.WriteAllText(EVIDENCE+"geometry/actual-renderer-alpha-slice.txt","nonunit2.5/base37/offcentre-ring-hole; static Physics candidate=true/current alpha=false; core press pin remained visible31samples; actual Renderer matrix equals host matrix");
            }
            finally{UnityEngine.Object.DestroyImmediate(instance);}
        }

        [Test] public void DefaultDriver_IsFrozenDeterministicBoundedAndReturnsToRest()
        {
            var source=new HiddenObjectItemEffectSettings();var recipe=new HiddenObjectDefaultEffectRecipe(source);var frozen=source.Copy();source.Set(HiddenObjectEffectSetting.MaxDragOffset,.08f);
            Assert.AreNotEqual(recipe.ContentHash,new HiddenObjectDefaultEffectRecipe(source).ContentHash);
            foreach(float dt in new[]{1f/30,1f/60,1f/120})
            {
                using var driver=recipe.Create(new HiddenObjectEffectContext(1,"tool",.7f,1,Vector2.zero,frozen,recipe.Limits));
                for(int i=0;i<(int)(1/dt);i++){var pose=driver.Step(new HiddenObjectEffectFrame(dt,i*dt,1,HiddenObjectEffectPhase.Drag,i*dt));Assert.IsTrue(recipe.Limits.Capture.Contains(pose));}
                HiddenObjectVisualPose last=HiddenObjectVisualPose.Identity;for(int i=0;i<Mathf.CeilToInt(.6f/dt);i++)last=driver.Step(new HiddenObjectEffectFrame(dt,1+i*dt,0,HiddenObjectEffectPhase.Rest,i*dt));
                Assert.Less(last.WorldOffset.magnitude,.001f);Assert.Less(Mathf.Abs(last.DeltaAngleDegrees),.05f);
                var pin=driver.Step(new HiddenObjectEffectFrame(dt,2,0,HiddenObjectEffectPhase.Pressed,.2f,maxPressRatio:1.005f));Assert.AreEqual(1.005f,pin.UniformScaleRatio,1e-6f);
                driver.Notify(new HiddenObjectEffectEvent(HiddenObjectEffectEventKind.Correct,1,1,1,1,pin.UniformScaleRatio));
                var tail=driver.Step(new HiddenObjectEffectFrame(dt,2.3f,0,HiddenObjectEffectPhase.CorrectTail,.18f));Assert.AreEqual(0,tail.Tint.a,1e-5f);
            }
            Assert.Throws<InvalidOperationException>(()=>frozen.Set(HiddenObjectEffectSetting.Enabled,0));
            source.Set(HiddenObjectEffectSetting.Enabled,0);Assert.IsTrue(new HiddenObjectDefaultEffectRecipe(source).IsIdentity);
        }

        [Test] public void Orientation_WeightedBagSemanticBasesLegacyAndInvalidRanges()
        {
            var profile=new HiddenObjectOrientationProfile();profile.Configure(HiddenObjectOrientationMode.WeightedBases,HiddenObjectOrientationIntent.Diagonal,HiddenObjectVisualRole.Slender,
                new[]{new HiddenObjectOrientationBase(-32,8,-6,6),new HiddenObjectOrientationBase(25,1,-4,4)});
            var resolved=profile.Resolve(40,8);var a=resolved.SampleBag(20,1101,"tool");var b=resolved.SampleBag(20,1101,"tool");
            Assert.AreEqual(a.Select(x=>x.Rotation),b.Select(x=>x.Rotation));Assert.AreEqual(2,a.Select(x=>x.Choice).Distinct().Count());
            foreach(var c in a){Assert.AreEqual(c.Choice==0?-32:25,c.BaseAngle);Assert.LessOrEqual(Mathf.Abs(c.JitterAngle),c.Choice==0?6:4);Assert.AreEqual(c.BaseAngle+c.JitterAngle,c.Rotation);}
            profile.Configure(HiddenObjectOrientationMode.Fixed,HiddenObjectOrientationIntent.Horizontal,HiddenObjectVisualRole.Wide,new[]{new HiddenObjectOrientationBase(90)});
            Assert.AreEqual(90,profile.Resolve(12,0).SampleBag(1,1,"fixed")[0].Rotation);
            string before=JsonUtility.ToJson(new HiddenObjectOrientationProfile());var legacy=new HiddenObjectOrientationProfile();Assert.IsTrue(legacy.Resolve(12,8).SampleBag(20,3,"old").All(x=>Mathf.Abs(x.Rotation)<=8));Assert.AreEqual(before,JsonUtility.ToJson(legacy));
            profile.Configure(HiddenObjectOrientationMode.WeightedBases,HiddenObjectOrientationIntent.Custom,HiddenObjectVisualRole.MainBody,new[]{new HiddenObjectOrientationBase(0,1,20,30)});
            Assert.AreEqual("OrientationRangeEmpty",Assert.Throws<HiddenObjectDiagnostic>(()=>profile.Resolve(40,8)).Code);
            profile.Configure(HiddenObjectOrientationMode.WeightedBases,HiddenObjectOrientationIntent.Custom,HiddenObjectVisualRole.MainBody,new[]{new HiddenObjectOrientationBase(0,0)});
            Assert.AreEqual("OrientationInvalid",Assert.Throws<HiddenObjectDiagnostic>(()=>profile.Resolve(40,8)).Code);
        }
        #endregion
    }
}
