using NUnit.Framework;
using UnityEngine;
using System;
using UnityEditor;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectScrollFrameTests
    {
        #region 外部方法
        [Test] public void ClickLimits_DefaultsAndProjection()
        {
            var limits=default(HiddenObjectClickLimits).Resolve("test");
            var view=new HiddenObjectViewportSpec(2,new Vector2(200,100),10,"test",actualPixelHeight:100);
            Assert.IsNull(limits.Evaluate(false,3.2f,2,view));
            StringAssert.Contains("logicalShort",limits.Evaluate(false,3.199f,2,view));
            StringAssert.Contains("logicalCore",limits.Evaluate(false,3.2f,1.999f,view));
            Assert.IsNull(limits.Evaluate(true,2.4f,1.2f,view));
            StringAssert.Contains("actualShort actualCore",limits.Evaluate(true,2.399f,1.199f,view));
            var large=new HiddenObjectViewportSpec(2,new Vector2(200,100),10,"test",actualPixelHeight:200);
            Assert.IsNull(limits.Evaluate(true,1.8f,.8f,large));
            StringAssert.Contains("logicalShort logicalCore",limits.Evaluate(true,1.799f,.799f,large));
            var screen=HiddenObjectViewportSpec.FromScreenRect(new Rect(0,0,1920,754),1080,10,"screen");
            Assert.AreEqual(25.13333f,screen.LogicalPixelsPerWorld,.0001f);
            Assert.AreEqual(75.4f,screen.ActualPixelsPerWorld,.0001f);
            var missing=new HiddenObjectViewportSpec(2,new Vector2(200,100),10,"test");
            Assert.IsNull(limits.Evaluate(false,4,3,missing));
            StringAssert.Contains("未提供",limits.Evaluate(true,4,3,missing));
        }

        [Test] public void ClickLimits_ResizeRestoreAndAdjacentFloat()
        {
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
            var project=typeof(HiddenObjectWorld).GetMethod("ProjectWindow",flags);
            var key=typeof(HiddenObjectWorld).GetMethod("WindowKey",flags);
            var plan=new HiddenObjectPlan{LayoutMode=HiddenObjectLayoutMode.AdaptiveLegacy};
            HiddenObjectViewportSpec ScreenView(float height)
            {
                var rect=new Rect(0,0,height*16/9,height);
                var context=new HiddenObjectWindowContext(rect.size,rect,0,1);
                return (HiddenObjectViewportSpec)project.Invoke(null,new object[]{plan,context,new HiddenObjectWindowResult(rect,"resize")});
            }
            plan.Viewport=ScreenView(720);
            var limits=HiddenObjectClickLimits.Defaults;
            float below=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(1f)-1);
            Assert.IsNull(limits.Evaluate(true,1,.5f,plan.Viewport));
            StringAssert.Contains("logicalShort",limits.Evaluate(true,below,.5f,plan.Viewport));
            plan.RecordClickSize("probe",-1,new HiddenObjectOrientationProfile().Resolve(0,0),1,.5f);
            var cache=new System.Collections.Generic.HashSet<object>();
            foreach(int height in new[]{720,360,720,360})
            {
                var view=ScreenView(height);
                var token=key.Invoke(null,new object[]{view});
                if(height==720)
                {
                    if(cache.Add(token))plan.ValidateClickViewport(view);
                }
                else
                {
                    Assert.IsFalse(cache.Contains(token));
                    var error=Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectViewportValidationJob(plan,view));
                    StringAssert.Contains("actualShort actualCore",error.Message);
                    StringAssert.Contains("safeH=360",error.Message);
                    StringAssert.Contains("池预检",error.Message);
                }
            }
            Assert.AreEqual(1,cache.Count);
            plan.WindowSnapshot=new HiddenObjectWindowSnapshot(default,default,15);
            Assert.AreEqual(15,ScreenView(720).VisibleWorldHeight);
        }

        [Test] public void ClickLimits_InvalidValues()
        {
            var limits=HiddenObjectClickLimits.Defaults;
            foreach(float value in new[]{0,-1,.99f,16385,float.NaN,float.PositiveInfinity,float.NegativeInfinity})
            {
                limits.adaptiveActualCore=value;
                Assert.AreEqual("clickLimits/adaptiveActualCore",Assert.Throws<HiddenObjectDiagnostic>(()=>limits.Resolve("test")).Field);
            }
            limits.adaptiveActualCore=16384;
            limits.fixedLogicalShort=1;
            Assert.AreEqual(limits,limits.Resolve("test"));
            foreach(int schema in new[]{0,2})
            {
                limits.schema=schema;
                Assert.Throws<HiddenObjectDiagnostic>(()=>limits.Resolve("test"));
            }
        }

        [Test] public void ClickLimits_FrozenSourceAndWitnesses()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.ConfigureClickLimits(default);
                var legacy=HiddenObjectPlan.Capture(level,1001,out _);
                var limits=HiddenObjectClickLimits.Defaults;
                level.ConfigureClickLimits(limits);
                Assert.AreEqual(legacy.ContentHash,HiddenObjectPlan.Capture(level,1001,out _).ContentHash);
                HiddenObjectStartRequest Prepare()
                {
                    var captured=HiddenObjectPlan.Capture(level,1001,out _);
                    captured.Spawns=Array.Empty<HiddenObjectSpawn>();
                    return new HiddenObjectStartRequest(captured);
                }
                var stale=Prepare();
                var pending=Prepare();
                var claimed=Prepare();
                Assert.IsTrue(pending.TryConfirm());
                Assert.IsTrue(claimed.TryConfirm()&&claimed.TryClaim());
                limits.adaptiveLogicalCore=10.5f;
                level.ConfigureClickLimits(limits);
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
                var navigation=Array.Find(AppDomain.CurrentDomain.GetAssemblies(),a=>a.GetType("Game.UI.HiddenObjectNavigation")!=null).GetType("Game.UI.HiddenObjectNavigation");
                var message=navigation.GetField("LastError",flags);
                var prior=message.GetValue(null);
                try
                {
                    Action<HiddenObjectStartRequest,bool> cancel=(request,back)=>{Assert.IsTrue(back);Assert.IsTrue(request.Cancel());};
                    var confirm=navigation.GetMethod("ConfirmCurrent",flags);
                    Assert.IsFalse((bool)confirm.Invoke(null,new object[]{stale,cancel}));
                    Assert.IsTrue(stale.IsCancelled);
                    StringAssert.Contains("ClickLimitsChanged",(string)message.GetValue(null));
                    Assert.IsTrue((bool)confirm.Invoke(null,new object[]{Prepare(),cancel}));
                }
                finally{message.SetValue(null,prior);}
                Assert.AreEqual("ClickLimitsChanged",Assert.Throws<HiddenObjectDiagnostic>(()=>pending.TryClaim()).Code);
                var retry=new HiddenObjectStartRequest(claimed.Plan);
                Assert.IsTrue(retry.TryConfirm()&&retry.TryClaim());
                var plan=HiddenObjectPlan.Capture(level,1001,out _);
                Assert.AreNotEqual(legacy.ContentHash,plan.ContentHash);
                Assert.AreEqual("ClickLimitsChanged",Assert.Throws<HiddenObjectDiagnostic>(()=>legacy.ValidateClickSource(level)).Code);
                Assert.AreEqual(20,legacy.ClickLimits.fixedLogicalCore);
                var range=new HiddenObjectOrientationProfile().Resolve(0,0);
                float unit=1/plan.Viewport.LogicalPixelsPerWorld;
                plan.RecordClickSize("short",1,range,40*unit,25*unit);
                plan.RecordClickSize("core",2,range,50*unit,12*unit);
                Assert.AreEqual("short",plan.MinimumShortItemId);
                Assert.AreEqual("core",plan.MinimumCoreItemId);
                var v=plan.Viewport;
                var smaller=new HiddenObjectViewportSpec(v.ReferenceAspect,v.LogicalPlayableSize*.85f,v.VisibleWorldHeight,"smaller",actualPixelHeight:v.ActualPixelHeight);
                var error=Assert.Throws<HiddenObjectDiagnostic>(()=>plan.ValidateClickViewport(smaller));
                Assert.AreEqual("ViewportClickSize",error.Code);
                StringAssert.Contains("item/core",error.Field);
                Assert.AreEqual("RotationClickSizeConflict",Assert.Throws<HiddenObjectDiagnostic>(()=>plan.RecordClickSize("tiny",3,range,unit,unit)).Code);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }

        [Test] public void OrientationStream_RetainsR3GoldenProposalsIndependentlyOfLayoutVersion()
        {
            var profile=new HiddenObjectOrientationProfile();profile.ConfigureRange(true,new Vector2(-180,180));var range=profile.Resolve(12,8);
            Assert.AreEqual(4,HiddenObjectOrientationSnapshot.RANDOM_STREAM_REVISION);Assert.AreEqual(5,HiddenObjectPlan.ALGORITHM_VERSION);
            Assert.AreEqual(-127.606972f,range.Sample(1001,"gold-key",0,0).Rotation);Assert.AreEqual(117.904327f,range.Sample(1001,"gold-key",1,0).Rotation);
            Assert.AreNotEqual(range.Sample(1001,"gold-key",0,0).Rotation,range.Sample(1001,"gold-key",0,1).Rotation);
        }
        [Test] public void ClockEventBeforeUpdate_FailsClosedOnInvalidWindowAndKeepsOtherPauseBits()
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");var plan=HiddenObjectPlan.Capture(source,1001,out _);plan.Spawns=Array.Empty<HiddenObjectSpawn>();
            var root=new GameObject("owned-clock-before-update");var world=root.AddComponent<HiddenObjectWorld>();var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
            using var session=new HiddenObjectSession(plan,11);var property=typeof(HiddenObjectWorld).GetProperty("Session");
            try
            {
                property.SetValue(world,session);typeof(HiddenObjectWorld).GetField("_started",flags).SetValue(world,true);typeof(HiddenObjectWorld).GetField("_sample",flags).SetValue(world,Time.realtimeSinceStartupAsDouble-30);
                session.SetPause(HiddenObjectPause.Settings,true);double remaining=session.RemainingSeconds;world.SampleClock();Assert.AreEqual(remaining,session.RemainingSeconds);Assert.AreEqual(0,session.ActiveElapsedSeconds);
                Assert.AreEqual(HiddenObjectPause.Settings|HiddenObjectPause.Viewport,session.PauseReasons);
            }
            finally{property.SetValue(world,null);UnityEngine.Object.DestroyImmediate(root);}
        }
        [TestCase(HiddenObjectScrollMode.Vertical)] [TestCase(HiddenObjectScrollMode.Both)]
        public void IncrementalAlphaWindows_MatchIndependentFullScanAfterMovesAndRollback(HiddenObjectScrollMode mode)
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var spec=new HiddenObjectViewportSpec(1,Vector2.one*(mode==HiddenObjectScrollMode.Both?300:235),mode==HiddenObjectScrollMode.Both?6.875f:5.5f,"fixture.incremental",2,mode);
            var plan=HiddenObjectPlan.Capture(source,1001,out _,new HiddenObjectEntryOptions(mode,spec,mode==HiddenObjectScrollMode.Both?new Rect(-11,-7.5f,22,15):new Rect(-2.75f,-30,5.5f,60)));
            var mask=new HiddenObjectContinuity(plan,2);var initial=plan.ScrollFrame.InitialCenter;
            var first=new HiddenObjectSpawn(0,0,initial,33,1);var second=new HiddenObjectSpawn(1,1,Vector2.zero,-41,1);
            foreach(var step in mask.SetItem(0,first)){}foreach(var step in mask.SetItem(1,second)){}foreach(var step in mask.Measure(spec)){}
            var before=mask.Report;
            foreach(var position in new[]{new Vector2(1,-2),new Vector2(-1,3),second.Position})
            {
                foreach(var step in mask.SetItem(1,second.WithPosition(position,-1))){}foreach(var step in mask.Measure(spec)){}
                var full=mask.CreateMeasurement();foreach(var step in full.Measure(spec)){}
                Assert.AreEqual(full.Report.GlobalCoverage,mask.Report.GlobalCoverage);Assert.AreEqual(full.Report.MaximumDeficit,mask.Report.MaximumDeficit);Assert.AreEqual(full.Report.SumDeficit,mask.Report.SumDeficit);
                for(int i=0;i<full.Report.Windows.Count;i++){Assert.AreEqual(full.Report.Windows[i].Coverage,mask.Report.Windows[i].Coverage);Assert.AreEqual(full.Report.Windows[i].ThickEmptyRect,mask.Report.Windows[i].ThickEmptyRect);}
            }
            Assert.AreEqual(before.GlobalCoverage,mask.Report.GlobalCoverage);Assert.AreEqual(before.MaxThickEmptyRectFraction,mask.Report.MaxThickEmptyRectFraction);
        }
        [Test] public void BothSearchZones_AreTwoDimensionalBoundedAndOnlyAnchorCentersObeyInternalEdges()
        {
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-11,-7.5f,22,15),Vector2.one*6.875f);var zones=new HiddenObjectSearchZones(frame);
            Assert.AreEqual(4,zones.Columns);Assert.AreEqual(3,zones.Rows);Assert.AreEqual(12,zones.Count);
            Assert.AreEqual(0,zones.Index(new Vector2(-10,7)));Assert.AreEqual(11,zones.Index(new Vector2(10,-7)));
            var local=new Rect(-1,-.7f,2,1.4f);var domain=zones.LegalCenters(5,local,.1f);var zone=zones[5];
            Assert.AreEqual(zone.xMin,domain.xMin);Assert.AreEqual(zone.xMax,domain.xMax);Assert.AreEqual(zone.yMin,domain.yMin);Assert.AreEqual(zone.yMax,domain.yMax);
            var first=zones.LegalCenters(0,local,.1f);var view=zones.FirstView;
            Assert.GreaterOrEqual(first.xMin+local.xMin-.1f,view.xMin-1e-5f);Assert.LessOrEqual(first.yMax+local.yMax+.1f,view.yMax+1e-5f);
            var many=new HiddenObjectSearchZones(new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(0,0,100,100),Vector2.one));Assert.LessOrEqual(many.Count,24);Assert.GreaterOrEqual(many.Columns,2);Assert.GreaterOrEqual(many.Rows,2);
        }
        [Test] public void CartesianContinuityWindows_IncludeAllFourCornersAndRefuseExcessInsteadOfSkipping()
        {
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-11,-7.5f,22,15),Vector2.one*6.875f);var views=HiddenObjectContinuity.WindowViews(frame);
            Assert.Greater(views.Count,4);Assert.LessOrEqual(views.Count,512);Assert.AreEqual(frame.View(frame.InitialCenter),views[0]);
            Assert.AreEqual(frame.View(new Vector2(frame.CenterBounds.xMax,frame.CenterBounds.yMin)),views[views.Count-1]);
            Assert.IsTrue(System.Linq.Enumerable.Any(views,v=>v.center.x==frame.CenterBounds.xMax&&v.center.y==frame.CenterBounds.yMax));
            Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectContinuity.WindowViews(new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(0,0,100,100),Vector2.one)));
        }
        [Test] public void Hint_ChoosesCompleteVisibleFootprintBeforeNearCenterAndUsesTwoAxes()
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");
            var plan=HiddenObjectPlan.Capture(source,1001,out _);int item=-1;
            for(int i=0;i<plan.Items.Count;i++)if(plan.Tasks[0].MatchesItem(i)){item=i;break;}Assert.GreaterOrEqual(item,0);
            plan.Spawns=new[]{new HiddenObjectSpawn(0,item,new Vector2(0,0),0,1),new HiddenObjectSpawn(1,item,new Vector2(2,2),0,1)};
            plan.SafetyBounds=new[]{new Rect(-4,-.2f,8,.4f),new Rect(1.8f,1.8f,.4f,.4f)};
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-10,-10,20,20),Vector2.one*6);
            using(var session=new HiddenObjectSession(plan,9))
            {int hints=session.Hints;Assert.IsTrue(session.TryHint(9,frame,Vector2.zero,out int id,out var target));Assert.AreEqual(1,id);Assert.AreEqual(Vector2.zero,target);Assert.AreEqual(hints-1,session.Hints);}
            plan.SafetyBounds=new[]{new Rect(8,-9,1,1),new Rect(2,8,1,1)};
            using(var session=new HiddenObjectSession(plan,10))
            {Assert.IsTrue(session.TryHint(10,frame,new Vector2(7,-7),out int id,out var target));Assert.AreEqual(0,id);Assert.AreEqual(new Vector2(7,-7),target);}
        }
        [TestCase(HiddenObjectScrollMode.Vertical)] [TestCase(HiddenObjectScrollMode.Both)]
        public void DefaultAndConsumerEffects_UseBoundedTwoDimensionalMotionAndKeepPressPin(HiddenObjectScrollMode mode)
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];
            var settings=new HiddenObjectItemEffectSettings();var recipe=new HiddenObjectDefaultEffectRecipe(settings);int baseline=HiddenObjectEffectPlayer.ActiveDrivers;
            float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1.7f);
            var spawn=new HiddenObjectSpawn(0,0,new Vector2(2,3),53,1,1.7f,motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,recipe));
            var velocity=mode==HiddenObjectScrollMode.Vertical?Vector2.down:new Vector2(.6f,-.8f);
            using(var player=new HiddenObjectEffectPlayer(item,spawn,recipe,settings.Copy(),9,1001,mode))
            {
                for(int i=0;i<60;i++)player.Step(1f/60,velocity*20,velocity);
                Assert.Less(Vector2.Dot(player.Pose.WorldOffset,velocity),0);Assert.LessOrEqual(player.Pose.WorldOffset.magnitude,recipe.Limits.Capture.TranslationMax+1e-5f);
                if(mode==HiddenObjectScrollMode.Vertical)Assert.AreEqual(0,player.Pose.WorldOffset.x,1e-6f);
                var pin=(Vector2)player.WorldMatrix.MultiplyPoint3x4(item.HitShape.Core);Assert.IsTrue(player.Press(pin,1));
                for(int i=0;i<10;i++){player.Step(1f/60,velocity*20,velocity);Assert.Less(Vector2.Distance(player.WorldMatrix.MultiplyPoint3x4(item.HitShape.Core),pin),4e-5f);}
                player.Cancel();for(int i=0;i<30;i++)player.Step(1f/60,Vector2.zero,Vector2.zero);Assert.IsNull(player.LastDiagnostic);
            }
            Assert.AreEqual(baseline,HiddenObjectEffectPlayer.ActiveDrivers);
            var definition=ScriptableObject.CreateInstance<Game.HiddenObject.Samples.GentleBobEffectDefinition>();
            try
            {
                var custom=definition.Freeze(settings);using var driver=custom.Create(new HiddenObjectEffectContext(0,"fixture",.5f,1,Vector2.zero,settings,custom.Limits,mode));HiddenObjectVisualPose pose=default;
                for(int i=0;i<60;i++)pose=driver.Step(new HiddenObjectEffectFrame(1f/60,i/60f,velocity*20,velocity,mode,HiddenObjectEffectPhase.Drag,i/60f));
                Assert.Greater(pose.WorldOffset.magnitude,.015f);Assert.AreEqual(0,Vector2.Dot(pose.WorldOffset,velocity),1e-6f);Assert.IsTrue(custom.Limits.Capture.Contains(pose));
            }
            finally{UnityEngine.Object.DestroyImmediate(definition);}
        }
        [Test] public void ThreeModes_UseWorldBoundsAndDeclaredInitialCornersWithoutRotatingWorld()
        {
            var horizontal=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Horizontal,new Rect(-30,-2.75f,60,5.5f),new Vector2(12,5.5f));
            Assert.AreEqual(new Vector2(-24,0),horizontal.InitialCenter);Assert.AreEqual(new Vector2(24,0),horizontal.Clamp(new Vector2(100,100)));
            var vertical=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Vertical,new Rect(-2.75f,-30,5.5f,60),new Vector2(5.5f,12));
            Assert.AreEqual(new Vector2(0,24),vertical.InitialCenter);Assert.AreEqual(new Vector2(0,-24),vertical.Clamp(new Vector2(100,-100)));
            var both=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-11,-7.5f,22,15),Vector2.one*6.875f);
            Assert.AreEqual(new Vector2(-7.5625f,4.0625f),both.InitialCenter);Assert.AreEqual(new Vector2(7.5625f,-4.0625f),both.Clamp(new Vector2(100,-100)));
            Assert.AreEqual(Vector2.zero,both.AxisDirectionWorld);Assert.Throws<InvalidOperationException>(()=>{var unused=both.VisibleSpanS;});
            var p=new Vector2(-3,2);Assert.AreEqual(p,vertical.FromSearch(vertical.SearchPosition(p)));Assert.AreEqual(p,both.FromSearch(both.SearchPosition(p)));
        }
        [Test] public void ViewportMapping_CrossFitsChosenAxisAndBothUsesExplicitHeight()
        {
            var rect=new Rect(100,120,300,300);var map=new Rect(-2.75f,-30,5.5f,60);
            var vertical=HiddenObjectViewportSpec.FromScreenRect(rect,360,map,HiddenObjectScrollMode.Vertical,9,"fixture.v");
            Assert.AreEqual(new Vector2(300,300),vertical.LogicalPlayableSize);Assert.AreEqual(new Vector2(5.5f,5.5f),vertical.VisibleWorldSize);
            var both=HiddenObjectViewportSpec.FromScreenRect(rect,360,new Rect(-11,-7.5f,22,15),HiddenObjectScrollMode.Both,6.875f,"fixture.both");
            Assert.AreEqual(Vector2.one*6.875f,both.VisibleWorldSize);Assert.AreEqual(300/6.875f,both.LogicalPixelsPerWorld,1e-5f);
            var settings=new HiddenObjectViewportSettings();settings.Configure(1,Vector2.one*235,.8f,"fixture.legacy");
            Assert.Throws<HiddenObjectDiagnostic>(()=>settings.Freeze(map,HiddenObjectScrollMode.Vertical));settings.ConfigureFixedWorldHeight(6.875f);Assert.AreEqual(6.875f,settings.Freeze(map,HiddenObjectScrollMode.Both).VisibleWorldHeight);
        }
        [Test] public void FullFootprint_NearestCenterAndFixedAxisAreReachableOrExplicitlyRejected()
        {
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-11,-7.5f,22,15),Vector2.one*6.875f);
            var footprint=new Rect(10,-7,.7f,.7f);Assert.IsTrue(frame.TryNearestCenter(footprint,frame.InitialCenter,out var nearest));var view=frame.View(nearest);
            Assert.LessOrEqual(view.xMin,footprint.xMin+1e-5f);Assert.GreaterOrEqual(view.xMax,footprint.xMax-1e-5f);Assert.LessOrEqual(view.yMin,footprint.yMin+1e-5f);Assert.GreaterOrEqual(view.yMax,footprint.yMax-1e-5f);
            Assert.IsFalse(frame.TryNearestCenter(new Rect(0,0,8,1),Vector2.zero,out _));
            var fixedX=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-2,-10,4,20),Vector2.one*6);Assert.AreEqual(0,fixedX.CenterBounds.width);Assert.AreEqual(0,fixedX.Clamp(new Vector2(100,5)).x);
            Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectScrollFrame(HiddenObjectScrollMode.Vertical,new Rect(0,0,5.5f,60),new Vector2(5,5)));
        }
        [Test] public void BothPointer_DiagonalSpeedIsNormBoundedAndOneBoundaryKeepsOtherInertia()
        {
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-10,-10,20,20),Vector2.one*6);var pointer=new HiddenObjectPointer();pointer.Configure(frame,new Vector2(6.9f,0));
            pointer.Down(1,Vector2.zero,-1,0);pointer.Move(1,new Vector2(-9,-9),.08,.1f,1);Assert.AreEqual(7,pointer.CenterWorld.x);Assert.Greater(pointer.VelocityWorld.y,0);Assert.AreEqual(0,pointer.VelocityWorld.x);
            Assert.LessOrEqual(new Vector2(pointer.VelocityWorld.x/6,pointer.VelocityWorld.y/6).magnitude,1.000001f);float before=pointer.CenterWorld.y;
            pointer.Up(1,new Vector2(-9,-9),-1);pointer.Tick(.05f,12);Assert.AreEqual(7,pointer.CenterWorld.x);Assert.Greater(pointer.CenterWorld.y,before);
        }
        [Test] public void InactiveAxisTravelStillCancelsClick_AndEffectVectorPreservesWorldDirection()
        {
            var frame=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Vertical,new Rect(-2.75f,-30,5.5f,60),Vector2.one*5.5f);var pointer=new HiddenObjectPointer();pointer.Configure(frame,Vector2.zero);
            pointer.Down(1,Vector2.zero,7,0);pointer.Move(1,new Vector2(20,0),.08,.1f,1);Assert.AreEqual(Vector2.zero,pointer.CenterWorld);Assert.AreEqual(-1,pointer.Up(1,Vector2.zero,7));
            var down=frame.NormalizeEffectVelocity(new Vector2(30,-20));Assert.AreEqual(0,down.x);Assert.AreEqual(1,frame.LegacyNormalizedSpeed(down),1e-6f);
            var both=new HiddenObjectScrollFrame(HiddenObjectScrollMode.Both,new Rect(-10,-10,20,20),new Vector2(8,6));var diagonal=both.NormalizeEffectVelocity(new Vector2(100,-100));
            Assert.AreEqual(1,diagonal.magnitude,1e-6f);Assert.AreEqual(diagonal.x,-diagonal.y,1e-6f);
        }
        [Test] public void EntryOptions_FreezeNumericModeAndMapWithoutEditingSourceOrChangingCompositionStream()
        {
            var source=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");string before=EditorJsonUtility.ToJson(source);
            var horizontal=HiddenObjectPlan.Capture(source,1001,out var inventoryH);
            var vertical=HiddenObjectPlan.Capture(source,1001,out var inventoryV,new HiddenObjectEntryOptions(HiddenObjectScrollMode.Vertical,
                new HiddenObjectViewportSpec(1,Vector2.one*235,5.5f,"owned.vertical",2,HiddenObjectScrollMode.Vertical),new Rect(-2.75f,-30,5.5f,60)));
            var both=HiddenObjectPlan.Capture(source,1001,out var inventoryB,new HiddenObjectEntryOptions(HiddenObjectScrollMode.Both,
                new HiddenObjectViewportSpec(1,Vector2.one*300,6.875f,"owned.both",2,HiddenObjectScrollMode.Both),new Rect(-11,-7.5f,22,15)));
            CollectionAssert.AreEqual(inventoryH,inventoryV);CollectionAssert.AreEqual(inventoryH,inventoryB);Assert.AreEqual(before,EditorJsonUtility.ToJson(source));
            Assert.AreEqual(HiddenObjectScrollMode.Vertical,vertical.ScrollMode);Assert.AreEqual(new Vector2(0,27.25f),vertical.ScrollFrame.InitialCenter);
            Assert.AreEqual(HiddenObjectScrollMode.Both,both.ScrollMode);Assert.AreNotEqual(horizontal.ContentHash,vertical.ContentHash);Assert.AreNotEqual(vertical.ContentHash,both.ContentHash);
            var a=new HiddenObjectPlayableWindowSettings();a.Configure(HiddenObjectWindowSource.SafeAreaInsets,new Vector4(.1f,.2f,.1f,.2f));
            var b=new HiddenObjectPlayableWindowSettings();b.Configure(HiddenObjectWindowSource.SafeAreaInsets,new Vector4(.2f,.1f,.2f,.1f));
            Assert.AreEqual(HiddenObjectPlan.Capture(source,1001,out _,new HiddenObjectEntryOptions(windowSettings:a)).ContentHash,HiddenObjectPlan.Capture(source,1001,out _,new HiddenObjectEntryOptions(windowSettings:b)).ContentHash,"Runtime absolute window placement is not a layout random input");
        }
        [Test] public void EntryPresentation_RetryKeepsDescriptorAndFactory_WithoutCreatingProviderBeforePageBinding()
        {
            int creates=0;var factory=new HiddenObjectWindowProviderFactory(()=>{creates++;return new HiddenObjectInsetsWindowProvider(new Vector4(.1f,.1f,.1f,.1f));});
            var options=new HiddenObjectEntryOptions(windowFactory:factory);var presentation=new HiddenObjectEntryPresentation(options.WindowSettings,options.WindowFactory);
            var plan=new HiddenObjectPlan{Items=Array.Empty<HiddenObjectItem>(),Tasks=Array.Empty<HiddenObjectTaskPlan>(),Spawns=Array.Empty<HiddenObjectSpawn>()};
            var first=new HiddenObjectStartRequest(plan,presentation);Assert.AreEqual(0,creates);Assert.IsTrue(first.TryConfirm());Assert.IsTrue(first.TryClaim());
            var retry=new HiddenObjectStartRequest(plan,first.Presentation);Assert.AreSame(plan,retry.Plan);Assert.AreSame(presentation,retry.Presentation);Assert.AreSame(factory,retry.Presentation.WindowFactory);
            var providerA=factory.CreateProvider();var providerB=factory.CreateProvider();Assert.AreEqual(2,creates);Assert.AreNotSame(providerA,providerB);
            Assert.Throws<InvalidOperationException>(()=>presentation.WindowSettings.Configure(HiddenObjectWindowSource.InputSurfaceRect,Vector4.zero));
        }
        #endregion
    }
}
