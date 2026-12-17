using System;
using System.Reflection;
using Game.HiddenObject;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;

namespace Game.HiddenObject.Tests
{
    public sealed class HiddenObjectWindowTests
    {
        private const BindingFlags PRIVATE=BindingFlags.Instance|BindingFlags.NonPublic;
        private GameObject _root;
        private Camera _camera;
        private SpriteRenderer _renderer;
        private Material _original;
        private HiddenObjectViewportClipHost _host;
        private HiddenObjectViewportCameraEffects _cameraEffects;
        [SetUp] public void Setup()
        {
            _root=new GameObject("Owned.Window.Tests");
            var camera=new GameObject("Owned.Camera");camera.transform.SetParent(_root.transform);camera.transform.position=new Vector3(0,0,-10);
            _camera=camera.AddComponent<Camera>();_camera.orthographic=true;_camera.rect=new Rect(0,0,1,1);
            var visual=new GameObject("Owned.Visual");visual.transform.SetParent(_root.transform);_renderer=visual.AddComponent<SpriteRenderer>();
            _original=new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"));_renderer.sharedMaterial=_original;
        }
        [TearDown] public void Cleanup(){_host?.Dispose();_host=null;_cameraEffects?.Dispose();_cameraEffects=null;if(_root!=null)UnityEngine.Object.DestroyImmediate(_root);if(_original!=null)UnityEngine.Object.DestroyImmediate(_original);}
        [Test] public void Insets_IntersectSafeArea_AndRoundInwardOnce()
        {
            var context=new HiddenObjectWindowContext(new Vector2(1000,800),new Rect(10,20,900,700),0,71);
            var provider=new HiddenObjectInsetsWindowProvider(new Vector4(.1f,.2f,.1f,.2f));
            var result=HiddenObjectWindowGeometry.Resolve(provider,context);
            Assert.AreEqual(new Rect(100,90,630,490),result.ScreenRect);Assert.AreEqual(71,context.OwnerGeneration);
        }
        [Test] public void InvalidInsets_HaveNamedDiagnostic_WithoutSilentFallback()
        {
            var context=new HiddenObjectWindowContext(new Vector2(1000,800),new Rect(0,0,1000,800),0,1);
            var error=Assert.Throws<HiddenObjectDiagnostic>(()=>HiddenObjectWindowGeometry.Resolve(new HiddenObjectInsetsWindowProvider(new Vector4(.5f,.5f,0,0)),context));
            Assert.AreEqual("ViewportWindowInvalid",error.Code);
        }
        [Test] public void RectProvider_RejectsRotatedRectangleRatherThanItsAabb()
        {
            var canvasObject=new GameObject("Owned.Canvas",typeof(RectTransform),typeof(Canvas));canvasObject.transform.SetParent(_root.transform);
            var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            var rectObject=new GameObject("Owned.Rect",typeof(RectTransform));rectObject.transform.SetParent(canvasObject.transform,false);
            var rect=(RectTransform)rectObject.transform;rect.sizeDelta=new Vector2(100,80);rect.localRotation=Quaternion.Euler(0,0,20);
            var context=new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,1);
            Assert.IsFalse(new HiddenObjectRectWindowProvider(rect).TryResolve(context,out var result));Assert.IsNotEmpty(result.Diagnostic);
        }
        [Test] public void SecondHost_PreflightsAllRenderers_ThenOriginalRemainsStableAcrossReleaseOrders()
        {
            _host=new HiddenObjectViewportClipHost(_camera,new[]{_renderer});var first=_renderer.sharedMaterial;
            var other=new GameObject("Owned.Other");other.transform.SetParent(_root.transform);var renderer=other.AddComponent<SpriteRenderer>();renderer.sharedMaterial=_original;
            var error=Assert.Throws<InvalidOperationException>(()=>new HiddenObjectViewportClipHost(_camera,new[]{renderer,_renderer}));
            StringAssert.Contains("ViewportClipRendererOwned",error.Message);Assert.AreSame(first,_renderer.sharedMaterial);Assert.AreSame(_original,renderer.sharedMaterial);
            _host.Dispose();Assert.AreSame(_original,_renderer.sharedMaterial);Assert.IsTrue(_original!=null);
            using(var second=new HiddenObjectViewportClipHost(_camera,new[]{_renderer}))Assert.AreNotSame(_original,_renderer.sharedMaterial);
            Assert.AreSame(_original,_renderer.sharedMaterial);Assert.IsTrue(_original!=null);
            _host.Dispose();Assert.AreSame(_original,_renderer.sharedMaterial);
        }
        private sealed class ThrowingAdapter : IHiddenObjectViewportClipAdapter
        {
            public bool Armed;public int Calls;
            public bool Supports(Material original)=>true;
            public Material CreateOwnedMaterial(Material original)=>new(original);
            public void SetClip(Material owned,Rect worldRect,bool visible){Calls++;if(Armed)throw new InvalidOperationException("deliberate clip adapter failure");}
        }
        [Test] public void AdapterFailure_OnSetWindow_FailsClosedWithoutCallingAdapterAgain_ThenRestores()
        {
            var adapter=new ThrowingAdapter();_host=new HiddenObjectViewportClipHost(_camera,new[]{_renderer},adapter);adapter.Armed=true;
            Assert.DoesNotThrow(()=>_host.SetWindow(new Rect(0,0,100,100),false,7));int calls=adapter.Calls;
            Assert.IsTrue(_renderer.forceRenderingOff);Assert.IsFalse(_host.ProjectionReady);StringAssert.Contains("ViewportClipAdapterFault",_host.Diagnostic);
            _host.SetWindow(new Rect(0,0,100,100),false,8);Assert.AreEqual(calls,adapter.Calls);
            _host.Dispose();Assert.AreSame(_original,_renderer.sharedMaterial);Assert.IsFalse(_renderer.forceRenderingOff);
        }
        [Test] public void AdapterFailure_InRenderCallback_DoesNotEscapeOrRecurse()
        {
            var adapter=new ThrowingAdapter();_host=new HiddenObjectViewportClipHost(_camera,new[]{_renderer},adapter);adapter.Armed=true;
            _host.SetWindow(new Rect(0,0,100,100),true,11);
            Assert.DoesNotThrow(()=>Render());int calls=adapter.Calls;Assert.IsTrue(_renderer.forceRenderingOff);Assert.IsFalse(_host.ProjectionReady);
            Render();Assert.AreEqual(calls,adapter.Calls);_host.Dispose();Assert.IsFalse(_renderer.forceRenderingOff);
        }
        private void Render()=>typeof(HiddenObjectViewportClipHost).GetMethod("BeforeRender",PRIVATE).Invoke(_host,new object[]{default(ScriptableRenderContext),_camera});
        [Test] public void ProjectionReadiness_RequiresActualRenderOfRequestedVisibleVersion_AndRecoversCamera()
        {
            _host=new HiddenObjectViewportClipHost(_camera,new[]{_renderer});_host.SetWindow(new Rect(0,0,100,100),true,37);
            Assert.IsFalse(_host.ProjectionReady);Render();Assert.IsTrue(_host.ProjectionReady);Assert.AreEqual(37,_host.PreparedVersion);
            _camera.orthographic=false;Render();Assert.IsFalse(_host.ProjectionReady);StringAssert.Contains("ViewportCameraUnsupported",_host.Diagnostic);
            _camera.orthographic=true;Render();Assert.IsTrue(_host.ProjectionReady);Assert.IsNull(_host.Diagnostic);
            _host.SetWindow(new Rect(0,0,100,100),false,37);Assert.IsFalse(_host.ProjectionReady);
            _host.SetWindow(new Rect(0,0,100,100),true,38);Assert.IsFalse(_host.ProjectionReady);Render();Assert.AreEqual(38,_host.PreparedVersion);
        }
        [Test] public void OldInputSurface_LateMoveUpCancel_CannotCancelNewOwnerCapture()
        {
            Assert.IsNull(HiddenObjectWorld.Current);
            var worldObject=new GameObject("Owned.World");worldObject.transform.SetParent(_root.transform);var world=worldObject.AddComponent<HiddenObjectWorld>();
            var oldObject=new GameObject("Owned.OldInput",typeof(RectTransform));oldObject.transform.SetParent(_root.transform);var old=oldObject.AddComponent<HiddenObjectInputSurface>();
            var activeObject=new GameObject("Owned.NewInput",typeof(RectTransform));activeObject.transform.SetParent(_root.transform);var active=activeObject.AddComponent<HiddenObjectInputSurface>();
            var current=typeof(HiddenObjectWorld).GetField("<Current>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
            try
            {
                current.SetValue(null,world);typeof(HiddenObjectWorld).GetField("_inputSurface",PRIVATE).SetValue(world,active);typeof(HiddenObjectWorld).GetField("_capture",PRIVATE).SetValue(world,77);
                var pointer=new PointerEventData(null){pointerId=4,position=Vector2.one,button=PointerEventData.InputButton.Left};
                old.OnDrag(pointer);old.OnPointerUp(pointer);old.OnCancel(new BaseEventData(null));Assert.AreEqual(77,world.CapturedInstance);
                active.OnCancel(new BaseEventData(null));Assert.AreEqual(-1,world.CapturedInstance);
            }
            finally{current.SetValue(null,null);}
        }
        [Test] public void WindowValidation_CancellationAndInterleavedRequestsPreserveFrozenOccupancyReport()
        {
            var level=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<HiddenObjectLevel>("Assets/GameResource/Resources/Config/HiddenObject/c01-l01.asset"));
            try
            {
                level.Overrides.Set(HiddenObjectSetting.ContinuityEnabled,true,0);
                var reference=new HiddenObjectViewportSpec(2,new Vector2(200,100),5,"owned.reference");
                var plan=new HiddenObjectPlan{LevelId="owned.window-validation",Region=new Rect(0,0,30,5),Viewport=reference,Settings=HiddenObjectEffectiveSettings.Resolve(level),Spawns=Array.Empty<HiddenObjectSpawn>(),SafetyBounds=Array.Empty<Rect>(),Tasks=Array.Empty<HiddenObjectTaskPlan>()};
                plan.RecordClickSize("test",0,new HiddenObjectOrientationProfile().Resolve(0,0),2,1.25f);
                var occupancy=new HiddenObjectContinuity(plan,0);var counts=(ushort[])typeof(HiddenObjectContinuity).GetField("_counts",PRIVATE).GetValue(occupancy);
                for(int i=0;i<counts.Length;i++)counts[i]=(ushort)(i%7==0?0:1);
                foreach(var step in occupancy.Measure(reference)){}plan.VisualOccupancy=occupancy;plan.Continuity=occupancy.Report;var frozen=occupancy.Report;
                var a=new HiddenObjectViewportSpec(2.2f,new Vector2(220,100),5,"owned.a");var b=new HiddenObjectViewportSpec(2.4f,new Vector2(240,100),5,"owned.b");
                var canceled=new HiddenObjectViewportValidationJob(plan,a);Assert.IsFalse(canceled.Step(1));canceled.Dispose();Assert.Throws<ObjectDisposedException>(()=>canceled.Step());
                using var first=new HiddenObjectViewportValidationJob(plan,a);using var second=new HiddenObjectViewportValidationJob(plan,b);
                bool one=false,two=false;int iterations=0;
                while(!one||!two){if(!one)one=first.Step(1);if(!two)two=second.Step(1);Assert.Less(++iterations,20000);}
                Assert.AreSame(frozen,occupancy.Report);Assert.AreSame(frozen,plan.Continuity);
                Assert.AreSame(a,first.Result.Viewport);Assert.AreSame(b,second.Result.Viewport);
                Assert.AreEqual(plan.ValidateViewport(a).MaxThickEmptyRectFraction,first.Result.MaxThickEmptyRectFraction);
                Assert.AreEqual(plan.ValidateViewport(b).WindowCoverageRatio,second.Result.WindowCoverageRatio);
                Assert.AreSame(frozen,occupancy.Report);
            }
            finally{UnityEngine.Object.DestroyImmediate(level);}
        }
        [Test] public void CameraEffects_RejectSecondOwnerBeforeBorrowingAnyStack()
        {
            _cameraEffects=new HiddenObjectViewportCameraEffects(_camera);
            StringAssert.Contains("ViewportPostProcessCameraOwned",Assert.Throws<InvalidOperationException>(()=>new HiddenObjectViewportCameraEffects(_camera)).Message);
            _cameraEffects.Dispose();using var next=new HiddenObjectViewportCameraEffects(_camera);
        }
        [Test] public void CameraEffects_NullOriginalStackRestoresWithoutCachingDestroyedOwnedStack_OverRepeatedLeases()
        {
            Assert.IsTrue(VolumeManager.instance.isInitialized);
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var mode=_camera.GetVolumeFrameworkUpdateMode();Assert.IsNull(data.volumeStack);int active=HiddenObjectViewportCameraEffects.ActiveStacks;
            for(int i=0;i<3;i++)
            {
                using var lease=new HiddenObjectViewportCameraEffects(_camera);
                Assert.IsTrue(lease.PrepareBeforeRender(),lease.Diagnostic);var owned=data.volumeStack;Assert.IsNotNull(owned);Assert.IsTrue(owned.isValid);
                Assert.AreEqual(0,owned.GetComponent<Bloom>().intensity.value);lease.Dispose();
                Assert.IsNull(data.volumeStack);Assert.IsFalse(owned.isValid);Assert.AreEqual(mode,_camera.GetVolumeFrameworkUpdateMode());
                var cached=(System.Collections.IList)typeof(UniversalAdditionalCameraData).GetField("s_CachedVolumeStacks",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                Assert.IsTrue(cached==null||!cached.Contains(owned));Assert.AreEqual(active,HiddenObjectViewportCameraEffects.ActiveStacks);
            }
        }
        [Test] public void CameraEffects_ViaScriptingOriginalIsNeverMixedOrOverwritten_AndExternalOwnerIsNotRestoredOver()
        {
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var original=VolumeManager.instance.CreateStack();var displaced=VolumeManager.instance.CreateStack();
            try
            {
                data.volumeStack=original;_camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
                original.GetComponent<Bloom>().intensity.value=7;string before=JsonUtility.ToJson(original.GetComponent<Bloom>());
                using(var lease=new HiddenObjectViewportCameraEffects(_camera))
                {
                    Assert.IsTrue(lease.PrepareBeforeRender(),lease.Diagnostic);Assert.AreNotSame(original,data.volumeStack);
                    Assert.AreEqual(before,JsonUtility.ToJson(original.GetComponent<Bloom>()));lease.Dispose();Assert.AreSame(original,data.volumeStack);
                    Assert.AreEqual(VolumeFrameworkUpdateMode.ViaScripting,_camera.GetVolumeFrameworkUpdateMode());Assert.AreEqual(before,JsonUtility.ToJson(original.GetComponent<Bloom>()));
                }
                using(var lease=new HiddenObjectViewportCameraEffects(_camera))
                {
                    Assert.IsTrue(lease.PrepareBeforeRender(),lease.Diagnostic);data.volumeStack=displaced;
                    Assert.IsFalse(lease.PrepareBeforeRender());lease.Dispose();Assert.AreSame(displaced,data.volumeStack);Assert.IsTrue(displaced.isValid);Assert.IsTrue(original.isValid);
                }
            }
            finally
            {
                if(ReferenceEquals(VolumeManager.instance.stack,original)||ReferenceEquals(VolumeManager.instance.stack,displaced))VolumeManager.instance.ResetMainStack();
                VolumeManager.instance.DestroyStack(original);VolumeManager.instance.DestroyStack(displaced);data.volumeStack=null;
            }
        }
        [Test] public void CameraEffects_DynamicVolumeAndOverlayPolicyFailClosedThenRecover_WithoutChangingSharedProfile()
        {
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var volumeObject=new GameObject("Owned.PolicyVolume");volumeObject.transform.SetParent(_root.transform);var volume=volumeObject.AddComponent<Volume>();volume.isGlobal=true;volume.priority=100000;
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();volume.sharedProfile=profile;
            var bloom=profile.Add<Bloom>(true);bloom.intensity.value=4;
            var vignette=profile.Add<Vignette>(true);vignette.intensity.value=.37f;
            var distortion=profile.Add<LensDistortion>(true);distortion.intensity.value=.4f;distortion.active=false;
            try
            {
                _cameraEffects=new HiddenObjectViewportCameraEffects(_camera);Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);
                Assert.AreEqual(4,_cameraEffects.LastMixedBloom,1e-5f);Assert.AreEqual(.37f,_cameraEffects.LastVignette,1e-5f);Assert.AreEqual(4,bloom.intensity.value);
                distortion.active=true;Assert.IsFalse(_cameraEffects.PrepareBeforeRender());StringAssert.Contains("LensDistortion",_cameraEffects.Diagnostic);
                distortion.active=false;bloom.intensity.value=2;Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);Assert.AreEqual(2,_cameraEffects.LastMixedBloom);
                var overlayObject=new GameObject("Owned.Overlay");overlayObject.transform.SetParent(_root.transform);var overlay=overlayObject.AddComponent<Camera>();var overlayData=overlayObject.AddComponent<UniversalAdditionalCameraData>();overlayData.renderType=CameraRenderType.Overlay;overlayData.renderPostProcessing=true;data.cameraStack.Add(overlay);
                Assert.IsFalse(_cameraEffects.PrepareBeforeRender());StringAssert.Contains("Overlay",_cameraEffects.Diagnostic);
                overlayData.renderPostProcessing=false;Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);Assert.AreEqual(2,bloom.intensity.value);Assert.IsFalse(distortion.active);
            }
            finally{_cameraEffects?.Dispose();foreach(var component in profile.components)UnityEngine.Object.DestroyImmediate(component);UnityEngine.Object.DestroyImmediate(profile);}
        }
        private static void AssertNotCached(VolumeStack stack)
        {
            var cached=(System.Collections.IList)typeof(UniversalAdditionalCameraData).GetField("s_CachedVolumeStacks",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            Assert.IsTrue(cached==null||!cached.Contains(stack));
        }
        [Test] public void CameraEffects_ModeOnlyTakeoverRemovesOwnedStackAndPreservesExternalMode()
        {
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;int active=HiddenObjectViewportCameraEffects.ActiveStacks;
            _cameraEffects=new HiddenObjectViewportCameraEffects(_camera);Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);var owned=data.volumeStack;
            _camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.EveryFrame);Assert.AreSame(owned,data.volumeStack);
            Assert.IsFalse(_cameraEffects.PrepareBeforeRender());Assert.IsNull(data.volumeStack);Assert.IsFalse(owned.isValid);AssertNotCached(owned);
            Assert.AreEqual(VolumeFrameworkUpdateMode.EveryFrame,_camera.GetVolumeFrameworkUpdateMode());Assert.AreEqual(active,HiddenObjectViewportCameraEffects.ActiveStacks);
        }
        [Test] public void CameraEffects_DataDestroyedFirst_ReleasesAtPublicDestructionTokenBeforeUrpCaches()
        {
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;int active=HiddenObjectViewportCameraEffects.ActiveStacks;
            _cameraEffects=new HiddenObjectViewportCameraEffects(_camera);Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);var owned=data.volumeStack;
            Assert.DoesNotThrow(()=>UnityEngine.Object.DestroyImmediate(data));Assert.IsFalse(owned.isValid);AssertNotCached(owned);Assert.AreEqual(active,HiddenObjectViewportCameraEffects.ActiveStacks);
            Assert.IsNull(_camera.GetComponent<UniversalAdditionalCameraData>(),"The destruction callback must not add a replacement data component");_cameraEffects.Dispose();Assert.AreEqual(active,HiddenObjectViewportCameraEffects.ActiveStacks);
        }
        [Test] public void CameraEffects_CameraGameObjectDestroyedFirst_ReleasesOwnedStackWithoutTouchingOtherCameras()
        {
            var data=_camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;int active=HiddenObjectViewportCameraEffects.ActiveStacks;
            _cameraEffects=new HiddenObjectViewportCameraEffects(_camera);Assert.IsTrue(_cameraEffects.PrepareBeforeRender(),_cameraEffects.Diagnostic);var owned=data.volumeStack;
            Assert.DoesNotThrow(()=>UnityEngine.Object.DestroyImmediate(_camera.gameObject));Assert.IsFalse(owned.isValid);AssertNotCached(owned);Assert.AreEqual(active,HiddenObjectViewportCameraEffects.ActiveStacks);_cameraEffects.Dispose();
        }
    }
}
