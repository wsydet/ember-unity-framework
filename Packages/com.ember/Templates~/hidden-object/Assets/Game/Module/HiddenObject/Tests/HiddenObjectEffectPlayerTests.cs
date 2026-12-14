using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectEffectPlayerTests
    {
        #region 外部方法
        [Test] public void PageHide_InvalidatesResultOwnerBeforeSynchronousTerminalSignalCompletion()
        {
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("Game.UI.EUIHiddenObjectPlayPage")).First(t=>t!=null);var page=Activator.CreateInstance(type);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;var root=new GameObject("owned-terminal-hide-probe");var world=root.AddComponent<HiddenObjectWorld>();
            try
            {
                type.GetField("_open",flags).SetValue(page,true);type.GetField("_viewVisible",flags).SetValue(page,true);type.GetField("_resultOwner",flags).SetValue(page,17);type.GetField("_world",flags).SetValue(page,world);
                typeof(HiddenObjectWorld).GetField("_terminal",flags).SetValue(world,true);bool completed=false,invalidated=false;
                world.WhenTerminalFeedbackFinished.GetAwaiter().OnCompleted(()=>{completed=true;invalidated=!(bool)type.GetField("_viewVisible",flags).GetValue(page)&&(int)type.GetField("_resultOwner",flags).GetValue(page)!=17;});
                type.GetMethod("OnHide",BindingFlags.Instance|BindingFlags.Public).Invoke(page,null);
                Assert.IsTrue(completed,"Exercise the synchronous completion inside SetPresentationReady(false)");Assert.IsTrue(invalidated,"A terminal continuation must observe an invalid owner before it can route the old result");
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        [Test] public void DefaultCertificate_ActualMatricesRecaptureDuringRecoveryAndWrong()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
            var settings=new HiddenObjectItemEffectSettings();var recipe=new HiddenObjectDefaultEffectRecipe(settings);
            int samples=0,captures=0;float maximumFraction=0,maximumPinError=0,maximumDrift=0;
            int baseline=HiddenObjectEffectPlayer.ActiveDrivers;
            foreach(var item in catalog.Items.Where(i=>new[]{"silver-dial","gold-key","blue-book","red-flask","teal-spool"}.Contains(i.Id)))
            foreach(float scale in new[]{.5f,1,2.5f})foreach(float dt in new[]{1f/30,1f/60,1f/120})
            {
                var pivot=HiddenObjectMotionEnvelope.Pivot(item);float radius=HiddenObjectMotionEnvelope.Radius(item,pivot,scale),padding=HiddenObjectMotionEnvelope.PaddingForRecipe(radius,recipe);
                var spawn=new HiddenObjectSpawn(0,0,new Vector2(11,-3),37,1,scale,motionPadding:padding);
                using var player=new HiddenObjectEffectPlayer(item,spawn,recipe,settings.Copy(),1701,1001);
                var basis=HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,spawn.Scale);
                var alpha=item.HitShape;var pins=new System.Collections.Generic.List<Vector2>{alpha.Core};
                for(int y=0;y<alpha.Height;y+=7)for(int x=0;x<alpha.Width;x+=7)
                {var local=alpha.Origin+Vector2.Scale(alpha.Step,new Vector2(x+.5f,y+.5f));if(alpha.Contains(local))pins.Add(local);}
                var endpoints=new[]{pins.OrderBy(p=>p.x).First(),pins.OrderByDescending(p=>p.x).First(),pins.OrderBy(p=>p.y).First(),pins.OrderByDescending(p=>p.y).First()};
                Action check=()=>
                {
                    Assert.IsNull(player.LastDiagnostic);var current=player.WorldMatrix;
                    float a=new Vector2(current.m00,current.m10).magnitude/scale;
                    float drift=Vector2.Distance(current.MultiplyPoint3x4(pivot),basis.MultiplyPoint3x4(pivot));maximumDrift=Mathf.Max(maximumDrift,drift);
                    Assert.That(a,Is.InRange(1-1e-4f,recipe.Limits.PressScaleMax+1e-4f));
                    Assert.LessOrEqual(drift,recipe.Limits.Capture.TranslationMax+(a-1)*radius+3e-4f);
                    foreach(var contour in item.Contours)foreach(var v in contour.Points)
                    {float distance=Vector2.Distance(current.MultiplyPoint3x4(v),basis.MultiplyPoint3x4(v));Assert.LessOrEqual(distance,padding+3e-4f);maximumFraction=Mathf.Max(maximumFraction,distance/padding);samples++;}
                };
                for(int f=0;f<20;f++){player.Step(dt,1);check();}
                for(int cycle=0;cycle<24;cycle++)
                {
                    // Alternate distant native-alpha pins while the previous recovery is still in progress.
                    var local=endpoints[cycle%4];var pin=(Vector2)player.WorldMatrix.MultiplyPoint3x4(local);
                    Assert.IsTrue(player.Press(pin,cycle+1));captures++;
                    var down=player.WorldMatrix;
                    for(int f=0;f<Mathf.CeilToInt(.12f/dt);f++)
                    {player.Step(dt,-1);float error=Vector2.Distance(player.WorldMatrix.MultiplyPoint3x4(local),pin);maximumPinError=Mathf.Max(maximumPinError,error);Assert.Less(error,4e-5f);Assert.IsTrue(player.Contains(pin));check();}
                    if(cycle%3==0)player.Wrong();else player.Cancel(cycle%2==0);
                    player.Step(dt,cycle%2==0?1:-1);check();
                    if(cycle%5==0)
                    {var frozen=player.WorldMatrix;float elapsed=player.Elapsed;player.Suspend();player.Step(100,1);Assert.AreEqual(frozen,player.WorldMatrix);Assert.AreEqual(elapsed,player.Elapsed);player.Resume();player.Step(dt,0);check();}
                }
                player.Terminal(false);Assert.AreEqual(basis,player.WorldMatrix);Assert.IsTrue(player.Sleeping);
                player.Dispose();player.Dispose();
            }
            Assert.Greater(captures,0);Assert.AreEqual(baseline,HiddenObjectEffectPlayer.ActiveDrivers);
            var workDirectory = TestContext.CurrentContext.WorkDirectory;
            if (string.IsNullOrWhiteSpace(workDirectory)) workDirectory = Path.GetTempPath();
            var reportDirectory = Path.Combine(workDirectory, "HiddenObjectTests", nameof(HiddenObjectEffectPlayerTests));
            Directory.CreateDirectory(reportDirectory);
            File.WriteAllText(Path.Combine(reportDirectory, "default-certificate-recapture.txt"),"samples="+samples+"; captures="+captures+"; maximumFraction="+maximumFraction+"; maximumPinError="+maximumPinError+"; maximumDrift="+maximumDrift+"; scales=.5/1/2.5; rates=30/60/120; certificate="+recipe.EnvelopeCertificate+"; recipe="+HiddenObjectEffects.RecipeSignature(recipe));
        }

        [Test] public void CorrectTail_LogicalDeathIsImmediateAndTerminalDisposalBounded()
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];
            var settings=new HiddenObjectItemEffectSettings();var recipe=new HiddenObjectDefaultEffectRecipe(settings);float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1);
            var spawn=new HiddenObjectSpawn(0,0,new Vector2(2,3),-37,1,motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,recipe));
            int before=HiddenObjectEffectPlayer.ActiveDrivers;using var player=new HiddenObjectEffectPlayer(item,spawn,recipe,settings.Copy(),99,1001);
            var point=(Vector2)player.WorldMatrix.MultiplyPoint3x4(item.HitShape.Core);Assert.IsTrue(player.Press(point,1));player.Step(.05f,0);player.ReleaseForCollection();player.Correct();
            Assert.IsFalse(player.Alive);Assert.IsFalse(player.Contains(point));Assert.IsFalse(player.Hidden);player.Terminal(true);
            for(int f=0;f<30;f++)player.Step(1f/120,0);
            Assert.IsTrue(player.Hidden);Assert.AreEqual(before,HiddenObjectEffectPlayer.ActiveDrivers);Assert.IsNull(player.LastDiagnostic);
        }
        [Test] public void DisabledEffects_CancelWrongResumeRemainAtRestWithoutDrivers()
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];
            var settings=new HiddenObjectItemEffectSettings();settings.Set(HiddenObjectEffectSetting.Enabled,0);var recipe=new HiddenObjectDefaultEffectRecipe(settings);int baseline=HiddenObjectEffectPlayer.ActiveDrivers;
            using var player=new HiddenObjectEffectPlayer(item,new HiddenObjectSpawn(0,0,Vector2.zero,0,1),recipe,settings.Copy(),1,1001);
            Assert.AreEqual(0,HiddenObjectMotionEnvelope.PaddingForRecipe(1,recipe));
            Assert.IsTrue(player.Press(item.HitShape.Core,1));player.Cancel();Assert.AreEqual(HiddenObjectEffectPhase.Rest,player.Phase);
            player.Wrong();Assert.AreEqual(HiddenObjectEffectPhase.Rest,player.Phase);player.Suspend();player.Resume();Assert.AreEqual(HiddenObjectEffectPhase.Rest,player.Phase);
            Assert.IsFalse(player.Step(.1f,1));Assert.AreEqual(HiddenObjectVisualPose.Identity.WorldOffset,player.Pose.WorldOffset);Assert.AreEqual(baseline,HiddenObjectEffectPlayer.ActiveDrivers);
        }

        [Test] public void ConsumerResetFault_IsContainedOnCancelAndResumeAndDisposesOnce()
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];
            var settings=new HiddenObjectItemEffectSettings();int baseline=HiddenObjectEffectPlayer.ActiveDrivers;
            foreach(bool resume in new[]{false,true})
            {
                var recipe=new ResetFaultRecipe();float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1);
                var spawn=new HiddenObjectSpawn(0,0,Vector2.zero,0,1,motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,recipe));
                using var player=new HiddenObjectEffectPlayer(item,spawn,recipe,settings.Copy(),81,1001);
                if(resume){player.Suspend();Assert.DoesNotThrow(()=>player.Resume());}
                else{Assert.IsTrue(player.Press(item.HitShape.Core,1));Assert.DoesNotThrow(()=>player.Cancel());}
                StringAssert.Contains("Reset:",player.LastDiagnostic);Assert.AreEqual(HiddenObjectMotionEnvelope.Base(Vector2.zero,0,1),player.WorldMatrix);
                Assert.AreEqual(baseline,HiddenObjectEffectPlayer.ActiveDrivers);Assert.AreEqual(1,recipe.Driver.Disposals);
                player.Dispose();Assert.AreEqual(1,recipe.Driver.Disposals);
            }
        }
        [Test] public void ConsumerSample_FreezeIsIndependentAndReplacementActuallyMovesVertically()
        {
            var definition=ScriptableObject.CreateInstance<Game.HiddenObject.Samples.GentleBobEffectDefinition>();
            try
            {
                var settings=new HiddenObjectItemEffectSettings();var first=definition.Freeze(settings.Copy());var signature=HiddenObjectEffects.DefinitionSignature(definition);string frozen=first.ContentHash;
                using(var so=new SerializedObject(definition)){so.FindProperty("_verticalAmplitude").floatValue=.035f;so.ApplyModifiedPropertiesWithoutUndo();}
                Assert.AreNotEqual(signature,HiddenObjectEffects.DefinitionSignature(definition));Assert.AreEqual(frozen,first.ContentHash);Assert.AreNotEqual(frozen,definition.Freeze(settings.Copy()).ContentHash);
                Assert.AreEqual("generic.v1",first.EnvelopeCertificate);
                using var a=first.Create(new HiddenObjectEffectContext(1,"test",.5f,1,Vector2.zero,settings.Copy(),first.Limits));
                using var b=first.Create(new HiddenObjectEffectContext(2,"test",.5f,1,Vector2.zero,settings.Copy(),first.Limits));
                HiddenObjectVisualPose pose=default;for(int i=0;i<60;i++)pose=a.Step(new HiddenObjectEffectFrame(1f/60,i/60f,1,HiddenObjectEffectPhase.Drag,i/60f));
                Assert.Greater(pose.WorldOffset.y,.015f);Assert.AreEqual(0,pose.WorldOffset.x);Assert.IsTrue(first.Limits.Capture.Contains(pose));
                Assert.AreEqual(Vector2.zero,b.Step(new HiddenObjectEffectFrame(1f/60,0,0,HiddenObjectEffectPhase.Rest,0)).WorldOffset);
                settings.Set(HiddenObjectEffectSetting.Enabled,0);Assert.IsTrue(definition.Freeze(settings).IsIdentity);
            }
            finally{UnityEngine.Object.DestroyImmediate(definition);}
        }

        [Test] public void ConsumerInvalidOutput_IsNeverAppliedAndDisposesWithoutSessionAccess()
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];int baseline=HiddenObjectEffectPlayer.ActiveDrivers;
            foreach(bool throwing in new[]{false,true})
            {
                var recipe=new InvalidOutputRecipe(throwing);var settings=new HiddenObjectItemEffectSettings();float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1);
                var spawn=new HiddenObjectSpawn(0,0,new Vector2(11,-3),37,1,motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,recipe));
                using var player=new HiddenObjectEffectPlayer(item,spawn,recipe,settings.Copy(),1,1001);
                Assert.DoesNotThrow(()=>player.Step(.016f,1));Assert.IsNotNull(player.LastDiagnostic);Assert.AreEqual(HiddenObjectMotionEnvelope.Base(spawn.Position,spawn.Rotation,1),player.WorldMatrix);Assert.AreEqual(baseline,HiddenObjectEffectPlayer.ActiveDrivers);
            }
        }
        [Test] public void ConsumerDependency_NestedSerializedMemoryMutationIsDetectedWithoutDirty()
        {
            var definition=ScriptableObject.CreateInstance<NestedDefinition>();var child=ScriptableObject.CreateInstance<NestedSettings>();definition.Child=child;
            try
            {
                string before=HiddenObjectEffects.DefinitionSignature(definition);child.Amplitude=.04f;
                Assert.AreNotEqual(before,HiddenObjectEffects.DefinitionSignature(definition));
                child.Amplitude=.02f;Assert.AreEqual(before,HiddenObjectEffects.DefinitionSignature(definition));
            }
            finally{UnityEngine.Object.DestroyImmediate(definition);UnityEngine.Object.DestroyImmediate(child);}
        }
        private sealed class NestedDefinition:HiddenObjectItemEffectDefinition
        {
            public NestedSettings Child;
            public override HiddenObjectItemEffectRecipe Freeze(HiddenObjectItemEffectSettings settings)=>new HiddenObjectDefaultEffectRecipe(settings);
        }
        private sealed class NestedSettings:ScriptableObject {public float Amplitude=.02f;}
        [Test] public void FirstResetFault_ConstructorDisposesReturnedDriverAndBalancesCounters()
        {
            var item=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset").Items[0];
            var recipe=new FirstResetRecipe();int active=HiddenObjectEffectPlayer.ActiveDrivers,created=HiddenObjectEffectPlayer.CreatedDrivers,disposed=HiddenObjectEffectPlayer.DisposedDrivers;
            Assert.Throws<HiddenObjectDiagnostic>(()=>new HiddenObjectEffectPlayer(item,new HiddenObjectSpawn(0,0,Vector2.zero,0,1),recipe,new HiddenObjectItemEffectSettings().Copy(),1,1001));
            Assert.AreEqual(active,HiddenObjectEffectPlayer.ActiveDrivers);Assert.AreEqual(created+1,HiddenObjectEffectPlayer.CreatedDrivers);Assert.AreEqual(disposed+1,HiddenObjectEffectPlayer.DisposedDrivers);Assert.AreEqual(1,recipe.Driver.Disposals);
        }
        [Test] public void PresentationApplyFailure_DuringPartialPreparationDisposesCreatedDriver()
        {
            var level=AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset");var plan=HiddenObjectPlan.Capture(level,1001,out var inventory);var item=plan.Items[0];
            float radius=HiddenObjectMotionEnvelope.Radius(item,HiddenObjectMotionEnvelope.Pivot(item),1);var spawn=new HiddenObjectSpawn(0,0,Vector2.zero,37,1,motionPadding:HiddenObjectMotionEnvelope.PaddingForRecipe(radius,plan.EffectRecipe));
            var root=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/GameResource/HiddenObject/Prefabs/HiddenObjectWorldItem.prefab"));int active=HiddenObjectEffectPlayer.ActiveDrivers;
            try
            {
                var body=root.GetComponent<HiddenObjectWorldItem>();body.Configure(spawn,item,spawn.MotionPadding,plan.EffectRecipe.Limits,plan.EffectRecipe);UnityEngine.Object.DestroyImmediate(body.Collider);
                Assert.Catch<Exception>(()=>new HiddenObjectItemPresentation(body,item,spawn,plan,1));Assert.AreEqual(active,HiddenObjectEffectPlayer.ActiveDrivers);
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        private sealed class FirstResetRecipe:HiddenObjectItemEffectRecipe
        {
            public FirstResetDriver Driver;
            public override string Id=>"tests.first-reset";public override int Revision=>1;public override string ContentHash=>"1";public override HiddenObjectEffectLimits Limits=>HiddenObjectEffectLimits.Identity;
            public override IHiddenObjectItemEffect Create(HiddenObjectEffectContext context)=>Driver=new FirstResetDriver();
        }
        private sealed class FirstResetDriver:IHiddenObjectItemEffect
        {
            public int Disposals;public void Reset()=>throw new InvalidOperationException("intentional first Reset fault");public void Notify(in HiddenObjectEffectEvent e){}public void Dispose(){Disposals++;}public HiddenObjectVisualPose Step(in HiddenObjectEffectFrame f)=>HiddenObjectVisualPose.Identity;
        }
        private sealed class InvalidOutputRecipe:HiddenObjectItemEffectRecipe
        {
            private readonly bool _throwing;public InvalidOutputRecipe(bool throwing){_throwing=throwing;}
            public override string Id=>"tests.invalid-output";public override int Revision=>1;public override string ContentHash=>"1";
            public override HiddenObjectEffectLimits Limits=>HiddenObjectEffectLimits.Identity;
            public override IHiddenObjectItemEffect Create(HiddenObjectEffectContext context)=>new InvalidOutputDriver(_throwing);
        }
        private sealed class InvalidOutputDriver:IHiddenObjectItemEffect
        {
            private readonly bool _throwing;public InvalidOutputDriver(bool throwing){_throwing=throwing;}
            public void Reset(){}public void Notify(in HiddenObjectEffectEvent e){}public void Dispose(){}
            public HiddenObjectVisualPose Step(in HiddenObjectEffectFrame f){if(_throwing)throw new InvalidOperationException("intentional step fault");return new HiddenObjectVisualPose(new Vector2(float.NaN,100),0,-1,Color.white);}
        }
        private sealed class ResetFaultRecipe:HiddenObjectItemEffectRecipe
        {
            public ResetFaultDriver Driver;
            public override string Id=>"tests.reset-fault";
            public override int Revision=>1;
            public override string ContentHash=>"reset-fault-v1";
            public override HiddenObjectEffectLimits Limits=>HiddenObjectEffectLimits.Identity;
            public override IHiddenObjectItemEffect Create(HiddenObjectEffectContext context)=>Driver=new ResetFaultDriver();
        }
        private sealed class ResetFaultDriver:IHiddenObjectItemEffect
        {
            private int _resets;public int Disposals;
            public void Reset(){if(++_resets>1)throw new InvalidOperationException("intentional reset fault");}
            public void Notify(in HiddenObjectEffectEvent effectEvent){}
            public HiddenObjectVisualPose Step(in HiddenObjectEffectFrame frame)=>HiddenObjectVisualPose.Identity;
            public void Dispose(){Disposals++;}
        }
        #endregion
    }
}
