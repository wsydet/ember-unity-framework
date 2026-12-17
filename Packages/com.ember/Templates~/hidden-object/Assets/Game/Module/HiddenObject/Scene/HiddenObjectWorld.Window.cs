using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.HiddenObject
{
    public sealed partial class HiddenObjectWorld
    {
        #region 内部参数
        private IHiddenObjectPlayableWindowProvider _windowProvider;
        private IDisposable _pageWindowLease;
        private long _windowOwner;
        private long _windowGeometry;
        private HiddenObjectViewportClipHost _viewportClip;
        private HiddenObjectViewportCameraEffects _viewportCameraEffects;
        private HiddenObjectWindowResult _resolvedWindow;
        private Rect _windowSafe;
        private Vector2 _windowDisplay;
        private bool _windowValid,_awaitWindowNeutral=true;
        private bool _hasWindowAttempt;
        private HiddenObjectWindowResult _lastWindowAttempt;
        private Rect _lastAttemptSafe;
        private Rect _lastAttemptInputRoute,_windowInputRoute;
        private bool _lastAttemptHasInputRoute;
        private Vector2 _lastAttemptDisplay;
        private long _lastAttemptOwner;
        private readonly Dictionary<(float aspect,float logicalHeight,float worldHeight,float actualHeight,float safeHeight,HiddenObjectScrollMode mode),HiddenObjectContinuityReport> _windowValidationCache=new();
        private HiddenObjectViewportValidationJob _windowValidation;
        private WindowCandidate _windowCandidate;
        private sealed class WindowCandidate
        {
            internal long Owner;
            internal HiddenObjectWindowResult Resolved;
            internal HiddenObjectViewportSpec Spec;
            internal Rect Safe;
            internal Rect InputRoute;
            internal Vector2 Display;
            internal (float aspect,float logicalHeight,float worldHeight,float actualHeight,float safeHeight,HiddenObjectScrollMode mode) Key;
        }
        private string _windowDiagnostic;
        public Rect PlayableScreenRect=>_viewport;
        public HiddenObjectWindowResult ResolvedWindow=>_resolvedWindow;
        public long WindowOwner=>_windowOwner;
        public string WindowDiagnostic=>_windowDiagnostic??_viewportClip?.Diagnostic;
        public bool WindowValid=>_windowValid&&_presentationReady&&_viewportClip!=null&&_viewportClip.ProjectionReady&&_viewportClip.PreparedVersion==_windowGeometry&&HiddenObjectViewportClipHost.CameraSupported(_output)&&Time.frameCount-_viewportClip.LastRenderedFrame<=1&&_viewportCameraEffects!=null&&_viewportCameraEffects.Ready;
        public bool AwaitNeutral=>_awaitWindowNeutral;
        public int ClipMaterialCount=>_viewportClip?.MaterialCount??0;
        public string CameraEffectsPolicy=>"camera.private-stack.suppress-bloom.v1";
        private bool WindowInputReady=>WindowValid&&!_awaitWindowNeutral;
        #endregion
        #region 外部方法
        public bool OwnsInputSurface(HiddenObjectInputSurface input)=>!_released&&input!=null&&ReferenceEquals(input,_inputSurface);
        public IDisposable BindPlayableWindow(IHiddenObjectPlayableWindowProvider provider,HiddenObjectInputSurface input,IHiddenObjectViewportClipAdapter adapter=null)
        {
            if(_released||provider==null||input==null)throw new ArgumentException("ViewportWindowInvalid: 指定当前World的provider和输入面");
            if(adapter!=null)throw new InvalidOperationException("自定义材质adapter须在Prepare时提供，不能热换已冻结World的材质合同");
            CancelGesture();_windowOwner++;_windowProvider=provider;_inputSurface=input;_awaitWindowNeutral=true;
            Canvas.ForceUpdateCanvases();RefreshWindow(true);return new WindowLease(this,_windowOwner);
        }
        private sealed class WindowLease : IDisposable
        {
            private HiddenObjectWorld _owner;private readonly long _version;
            internal WindowLease(HiddenObjectWorld owner,long version){_owner=owner;_version=version;}
            public void Dispose(){var owner=_owner;_owner=null;if(owner==null||owner._released||owner._windowOwner!=_version)return;owner._windowProvider=null;owner._inputSurface=null;owner._windowOwner++;owner.RejectWindow("ViewportWindowInvalid: 当前窗口绑定已释放");}
        }
        #endregion
        #region 内部方法
        private void CreateViewportClip(IHiddenObjectViewportClipAdapter adapter=null)
        {_viewportCameraEffects=new HiddenObjectViewportCameraEffects(_output);_viewportClip=new HiddenObjectViewportClipHost(_output,_items.Select(i=>i.Visual),adapter,()=>_viewportCameraEffects.Ready?null:_viewportCameraEffects.Diagnostic??"ViewportPostProcessPreparing: 等待当前相机渲染准备");}
        private void ReleaseViewportClip()
        {CancelWindowValidation();_viewportClip?.SetWindow(default,false);_viewportClip?.Dispose();_viewportClip=null;_viewportCameraEffects?.Dispose();_viewportCameraEffects=null;_windowProvider=null;_pageWindowLease?.Dispose();_pageWindowLease=null;_windowValidationCache.Clear();_windowValid=false;}
        private static bool DevicesNeutral()
        {
            foreach(var device in InputSystem.devices)
            {
                if(device is Mouse mouse&&(mouse.leftButton.isPressed||mouse.rightButton.isPressed||mouse.middleButton.isPressed))return false;
                if(device is Pen pen&&pen.tip.isPressed)return false;
                if(device is Touchscreen touch)foreach(var contact in touch.touches)if(contact.press.isPressed)return false;
            }
            return true;
        }
        private void AfterCanvasLayout(){if(_started&&!_released&&_presentationReady)RefreshWindow(false);}
        private void PollWindow()
        {
            if(_presentationReady){RefreshWindow(false);AdvanceWindowValidation();}
            bool projected=WindowValid&&HiddenObjectViewportClipHost.CameraSupported(_output)&&Time.frameCount-_viewportClip.LastRenderedFrame<=1;
            bool routed=projected&&_inputSurface!=null&&_inputSurface.IsReadyForPlay();
            if(!routed)
            {
                if((Session.PauseReasons&HiddenObjectPause.Viewport)==0){SampleClock();CancelGesture();SuspendEffects();_awaitWindowNeutral=true;Session.SetPause(HiddenObjectPause.Viewport,true);}
                return;
            }
            if(_awaitWindowNeutral&&DevicesNeutral())_awaitWindowNeutral=false;
            if(_awaitWindowNeutral){_sample=Time.realtimeSinceStartupAsDouble;return;}
            if((Session.PauseReasons&HiddenObjectPause.Viewport)!=0){_sample=Time.realtimeSinceStartupAsDouble;Session.SetPause(HiddenObjectPause.Viewport,false);}
        }
        private void RejectWindow(string diagnostic)
        {
            CancelWindowValidation();
            _windowDiagnostic=diagnostic;_windowValid=false;_awaitWindowNeutral=true;_viewportClip?.SetWindow(default,false);
            CancelGesture();SuspendEffects();Session?.SetPause(HiddenObjectPause.Viewport,true);
        }
        private static (float aspect,float logicalHeight,float worldHeight,float actualHeight,float safeHeight,HiddenObjectScrollMode mode) WindowKey(HiddenObjectViewportSpec view)
            =>(view.ReferenceAspect,view.LogicalPlayableSize.y,view.VisibleWorldHeight,view.ActualPixelHeight,view.SafePixelHeight,view.Mode);

        private static HiddenObjectViewportSpec ProjectWindow(HiddenObjectPlan plan,HiddenObjectWindowContext context,HiddenObjectWindowResult resolved)
        {
            if(plan.LayoutMode!=HiddenObjectLayoutMode.AdaptiveLegacy)
                return HiddenObjectViewportSpec.FromScreenRect(resolved.ScreenRect,context.SafeArea.height,plan.Region,plan.ScrollMode,plan.Viewport.VisibleWorldHeight,resolved.SourceId);
            var snapshot=plan.WindowSnapshot;
            return (snapshot==null?new HiddenObjectWindowSnapshot(context,resolved):
                new HiddenObjectWindowSnapshot(context,resolved,snapshot.SafeWorldHeight)).Viewport(plan.ScrollMode);
        }

        private void RefreshWindow(bool force)
        {
            if(_released||Session==null||_output==null)return;
            bool resolvedProvider=false;
            try
            {
                var display=new Vector2(Screen.width,Screen.height);var safe=Screen.safeArea;
                var context=new HiddenObjectWindowContext(display,safe,_output.targetDisplay,_windowOwner);
                var resolved=HiddenObjectWindowGeometry.Resolve(_windowProvider,context);var rect=resolved.ScreenRect;
                if(!Session.HasStarted&&Session.Plan.WindowSnapshot!=null&&!Session.Plan.WindowSnapshot.Matches(context,resolved))throw new HiddenObjectDiagnostic("ViewportPreflightMismatch",Session.Plan.LevelId,"window/bind","首次Bind的Display/SafeArea/R/来源/版本与关前证书不一致");
                resolvedProvider=true;Rect route=default;bool hasRoute=_inputSurface!=null&&_inputSurface.TryGetRawScreenRect(out route);
                if(!force&&_windowValid&&hasRoute&&route==_windowInputRoute&&rect==_viewport&&safe==_windowSafe&&display==_windowDisplay&&resolved.SourceId==_resolvedWindow.SourceId&&resolved.Revision==_resolvedWindow.Revision)return;
                if(!force&&!_windowValid&&_hasWindowAttempt&&_lastAttemptOwner==_windowOwner&&hasRoute==_lastAttemptHasInputRoute&&route==_lastAttemptInputRoute&&rect==_lastWindowAttempt.ScreenRect&&safe==_lastAttemptSafe&&display==_lastAttemptDisplay&&resolved.SourceId==_lastWindowAttempt.SourceId&&resolved.Revision==_lastWindowAttempt.Revision)return;
                _hasWindowAttempt=true;_lastAttemptOwner=_windowOwner;_lastWindowAttempt=resolved;_lastAttemptSafe=safe;_lastAttemptDisplay=display;
                _lastAttemptInputRoute=route;_lastAttemptHasInputRoute=hasRoute;
                SampleClock();Session.SetPause(HiddenObjectPause.Viewport,true);CancelGesture();SuspendEffects();_awaitWindowNeutral=true;
                CancelWindowValidation();_viewportClip?.SetWindow(default,false);_windowValid=false;
                if(!hasRoute||route.xMin>rect.xMin+.1f||route.yMin>rect.yMin+.1f||route.xMax<rect.xMax-.1f||route.yMax<rect.yMax-.1f)
                    throw new HiddenObjectDiagnostic("ViewportInputCoverage",Session.Plan.LevelId,"window/input","输入Graphic须完整覆盖所选窗口，窗外由同一raycast filter放行HUD");
                var actual=ProjectWindow(Session.Plan,context,resolved);
                var key=WindowKey(actual);
                var candidate=new WindowCandidate{Owner=_windowOwner,Resolved=resolved,Spec=actual,Safe=safe,InputRoute=route,Display=display,Key=key};
                if(_windowValidationCache.TryGetValue(key,out var report))PublishWindow(candidate,report);
                else {_windowCandidate=candidate;_windowValidation=new HiddenObjectViewportValidationJob(Session.Plan,actual);_windowDiagnostic="ViewportValidating: 正在分片复核当前窗口";}
            }
            catch(Exception error){if(!resolvedProvider)_hasWindowAttempt=false;_sample=Time.realtimeSinceStartupAsDouble;RejectWindow(error.Message);}
        }
        private void CancelWindowValidation()
        {_windowValidation?.Dispose();_windowValidation=null;_windowCandidate=null;}
        private void AdvanceWindowValidation()
        {
            var job=_windowValidation;var candidate=_windowCandidate;if(job==null||candidate==null)return;
            if(candidate.Owner!=_windowOwner||!_presentationReady||_released){CancelWindowValidation();return;}
            try
            {
                if(!job.Step(4096,4))return;
                var report=job.Result;
                if(_windowValidationCache.Count>=16)_windowValidationCache.Clear();_windowValidationCache[candidate.Key]=report;
                CancelWindowValidation();PublishWindow(candidate,report);
            }
            catch(Exception error){_sample=Time.realtimeSinceStartupAsDouble;RejectWindow(error.Message);}
        }
        private void PublishWindow(WindowCandidate candidate,HiddenObjectContinuityReport report)
        {
                if(candidate.Owner!=_windowOwner||_released)return;
                var rect=candidate.Resolved.ScreenRect;var display=candidate.Display;var actual=candidate.Spec;
                _viewport=rect;_windowSafe=candidate.Safe;_windowInputRoute=candidate.InputRoute;_windowDisplay=display;_width=Screen.width;_height=Screen.height;_resolvedWindow=candidate.Resolved;ActualViewportSpec=actual;ActualContinuity=report;
                _output.rect=new Rect(0,0,1,1);float halfHeight=actual.VisibleWorldHeight*.5f;
                var lens=_camera.Lens;lens.OrthographicSize=halfHeight*Screen.height/rect.height;_camera.Lens=lens;
                float units=actual.VisibleWorldHeight/rect.height;_cameraOffset=(display*.5f-rect.center)*units;
                ActualScrollFrame=actual.Frame(Session.Plan.Region);
                _pointer.ConfigureInertia(Session.Plan.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy?40:0);
                // World activation precedes the Play UI binding. Only an already begun
                // Session has a camera center to preserve across a window change.
                _pointer.Configure(ActualScrollFrame,Session.HasStarted?_pointer.CenterWorld:ActualScrollFrame.InitialCenter);ApplyCamera();ResetEffectSample();
                _windowDiagnostic=null;_windowValid=true;_windowGeometry++;_viewportClip?.SetWindow(rect,_presentationReady,_windowGeometry,ActualScrollFrame);
                // The render callback and the active input surface must certify this exact version.
                // PollWindow alone releases our pause after a rendered, routed, visible publication.
                _sample=Time.realtimeSinceStartupAsDouble;
        }
        #endregion
    }
}
