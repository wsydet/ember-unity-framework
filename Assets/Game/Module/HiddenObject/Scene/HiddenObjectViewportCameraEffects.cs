using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.HiddenObject
{
    /// <summary>
    /// 借用期仅对该输出相机的私有VolumeStack抑制Bloom；同相机的其他世界内容也受此策略影响。
    /// 不改共享Profile、UI相机或管线资产；未认证的后置扩散/畸变链具名关闭窗口。
    /// </summary>
    public sealed class HiddenObjectViewportCameraEffects : IDisposable
    {
        private static readonly ConditionalWeakTable<Camera,HiddenObjectViewportCameraEffects> OWNERS=new();
        private static readonly Type SSAO=typeof(UniversalAdditionalCameraData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion",false);
        private static readonly HashSet<Type> POINTWISE=new()
        {
            typeof(Tonemapping),typeof(Vignette),typeof(ColorCurves),typeof(ColorAdjustments),typeof(ChannelMixer),
            typeof(ColorLookup),typeof(LiftGammaGain),typeof(ShadowsMidtonesHighlights),typeof(SplitToning),typeof(WhiteBalance)
        };
        private readonly Camera _camera;
        private UniversalAdditionalCameraData _data;
        private VolumeFrameworkUpdateMode _originalMode;
        private VolumeStack _originalStack,_owned;
        private bool _disposed,_installed;
        private CancellationTokenRegistration _dataDestruction;
        public static int ActiveStacks {get;private set;}
        public static int CreatedStacks {get;private set;}
        public static int DisposedStacks {get;private set;}
        public string Diagnostic {get;private set;}
        public bool Ready {get;private set;}
        public float LastMixedBloom {get;private set;}
        public float LastVignette {get;private set;}
        public TonemappingMode LastTonemapping {get;private set;}
        public HiddenObjectViewportCameraEffects(Camera camera)
        {
            _camera=camera??throw new ArgumentNullException(nameof(camera));
            if(OWNERS.TryGetValue(camera,out _))throw new InvalidOperationException("ViewportPostProcessCameraOwned: 相机已被另一个World借用");
            OWNERS.Add(camera,this);
            RenderPipelineManager.beginCameraRendering+=BeforeCameraRendering;
        }
        private void BeforeCameraRendering(ScriptableRenderContext context,Camera camera)
        {if(!_disposed&&ReferenceEquals(camera,_camera))PrepareBeforeRender();}
        private bool Reject(string reason)
        {Ready=false;Diagnostic="ViewportPostProcessUnsupported: "+reason;return false;}
        private static string RendererDiagnostic(UniversalRenderPipelineAsset asset,UniversalAdditionalCameraData data,bool overlay=false)
        {
            var renderers=asset.renderers;var definitions=asset.rendererDataList;
            for(int i=0;i<renderers.Length&&i<definitions.Length;i++)
            {
                if(!ReferenceEquals(renderers[i],data.scriptableRenderer))continue;
                var definition=definitions[i];if(definition==null)return "renderer配置缺失";
                foreach(var feature in definition.rendererFeatures)
                {
                    if(feature==null||!feature.isActive)continue;var type=feature.GetType();
                    // EUI capture reads camera color into separate scratch/output textures;
                    // publish only exposes that texture to bounded UI materials. It does
                    // not blur/blit back into activeColorTexture (Overlay PP remains off).
                    if(type==SSAO||overlay&&type==typeof(Ember.UIRendering.EUIBackdropRendererFeature))continue;
                    return "未认证RendererFeature："+type.AssemblyQualifiedName;
                }
                return null;
            }
            return "未识别当前相机的renderer";
        }
        public bool PrepareBeforeRender()
        {
            if(_disposed)return Reject("lease已释放");
            if(_camera==null||!OWNERS.TryGetValue(_camera,out var owner)||!ReferenceEquals(owner,this))return Reject("相机owner已失效");
            try
            {
                if(GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset asset)return Reject("需要已认证的URP输出链");
                if(!VolumeManager.instance.isInitialized)return Reject("VolumeManager尚未初始化");
                var data=_camera.GetComponent<UniversalAdditionalCameraData>();if(data==null)return Reject("相机缺少URP附加配置");
                if(_installed&&(!ReferenceEquals(data,_data)||!ReferenceEquals(data.volumeStack,_owned)||!_owned.isValid||_camera.GetVolumeFrameworkUpdateMode()!=VolumeFrameworkUpdateMode.ViaScripting))
                {
                    // This callback runs even while the window is hidden, before URP
                    // UpdateVolumeFramework can return our stack to its cache.
                    Dispose();return Reject("相机stack/update mode已由外部owner改变；请交还该相机后重新入场");
                }
                if(data.renderType!=CameraRenderType.Base||data.antialiasing!=AntialiasingMode.None||_camera.allowDynamicResolution||asset.renderScale!=1||asset.msaaSampleCount!=1)
                    return Reject("需要Base相机、原像素比例及无后置AA/动态重采样");
                string renderer=RendererDiagnostic(asset,data);if(renderer!=null)return Reject(renderer);
                foreach(var overlay in data.cameraStack)
                {
                    if(overlay==null||!overlay.isActiveAndEnabled)continue;
                    var overlayData=overlay.GetComponent<UniversalAdditionalCameraData>();
                    if(overlayData==null||overlayData.renderPostProcessing||overlayData.antialiasing!=AntialiasingMode.None)
                        return Reject("Overlay存在未认证后处理/AA："+overlay.name);
                    renderer=RendererDiagnostic(asset,overlayData,true);if(renderer!=null)return Reject(renderer);
                }
                if(!_installed)
                {
                    _data=data;_originalMode=_camera.GetVolumeFrameworkUpdateMode();_originalStack=data.volumeStack;
                    _dataDestruction=data.destroyCancellationToken.Register(()=>Release(true));
                    _owned=VolumeManager.instance.CreateStack();ActiveStacks++;CreatedStacks++;
                    // Never let SetMode's immediate blend touch the borrowed original stack.
                    data.volumeStack=_owned;_installed=true;
                    _camera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
                }
                if(!ReferenceEquals(data,_data)||!ReferenceEquals(data.volumeStack,_owned)||!_owned.isValid||_camera.GetVolumeFrameworkUpdateMode()!=VolumeFrameworkUpdateMode.ViaScripting)
                    return Reject("相机stack/update mode已由外部owner改变");
                _camera.UpdateVolumeStack(data);
                var bloom=_owned.GetComponent<Bloom>();LastMixedBloom=bloom==null?0:bloom.intensity.value;if(bloom!=null)bloom.intensity.value=0;
                LastVignette=_owned.GetComponent<Vignette>()?.intensity.value??0;LastTonemapping=_owned.GetComponent<Tonemapping>()?.mode.value??TonemappingMode.None;
                if(data.renderPostProcessing)
                    foreach(var type in VolumeManager.instance.baseComponentTypeArray)
                    {
                        var component=_owned.GetComponent(type);
                        if(component!=null&&component.active&&component is IPostProcessComponent post&&post.IsActive()&&!POINTWISE.Contains(type))
                            return Reject("未认证空间/时变Volume效果："+type.FullName);
                    }
                Ready=true;Diagnostic=null;return true;
            }
            catch(Exception error){return Reject(error.GetType().Name+"："+error.Message);}
        }
        public void Dispose()=>Release(false);
        private void Release(bool dataDestroying)
        {
            if(_disposed)return;_disposed=true;Ready=false;
            RenderPipelineManager.beginCameraRendering-=BeforeCameraRendering;
            bool owns=!ReferenceEquals(_camera,null)&&OWNERS.TryGetValue(_camera,out var owner)&&ReferenceEquals(owner,this);
            bool restore=owns&&_installed&&!ReferenceEquals(_data,null)&&ReferenceEquals(_data.volumeStack,_owned)
                &&(dataDestroying||_camera!=null&&ReferenceEquals(_camera.GetComponent<UniversalAdditionalCameraData>(),_data));
            bool restoreMode=restore&&!dataDestroying&&_camera!=null&&_camera.GetVolumeFrameworkUpdateMode()==VolumeFrameworkUpdateMode.ViaScripting;
            try
            {
                if(_owned!=null)
                {
                    if(ReferenceEquals(VolumeManager.instance.stack,_owned))VolumeManager.instance.ResetMainStack();
                    // Invalidate before assigning null: URP otherwise caches a valid owned stack.
                    if(_owned.isValid)VolumeManager.instance.DestroyStack(_owned);
                    ActiveStacks--;DisposedStacks++;
                }
                if(restore)
                {
                    _data.volumeStack=_originalStack==null||_originalStack.isValid?_originalStack:null;
                    // A mode-only takeover does not transfer our stack. Remove it,
                    // restore the borrowed reference, and preserve the external mode.
                    if(restoreMode)_camera.SetVolumeFrameworkUpdateMode(_originalMode);
                    if(_originalStack!=null&&!_originalStack.isValid)Diagnostic="ViewportPostProcessOriginalInvalid: 原stack已被外部销毁";
                }
            }
            finally{_dataDestruction.Dispose();if(owns)OWNERS.Remove(_camera);_owned=null;_originalStack=null;}
        }
    }
}
