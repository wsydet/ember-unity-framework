using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.HiddenObject
{
    public interface IHiddenObjectViewportClipAdapter
    {
        bool Supports(Material original);
        Material CreateOwnedMaterial(Material original);
        void SetClip(Material owned,Rect worldRect,bool visible);
    }

    /// <summary>每World独立材质/渲染订阅；从最终输出相机映射同一屏幕矩形。</summary>
    public sealed class HiddenObjectViewportClipHost : IDisposable
    {
        public const string SHADER_NAME="Ember/HiddenObject/ViewportSprite";
        private static readonly int CLIP=Shader.PropertyToID("_HiddenObjectClipWorld"),GATE=Shader.PropertyToID("_HiddenObjectRenderGate");
        private static readonly ConditionalWeakTable<SpriteRenderer,HiddenObjectViewportClipHost> OWNERS=new();
        private readonly Camera _camera;
        private readonly IHiddenObjectViewportClipAdapter _adapter;
        private readonly Func<string> _prepareCameraEffects;
        private readonly Dictionary<Material,Material> _materials=new();
        private readonly List<(SpriteRenderer renderer,Material original,Material owned,bool forceOff)> _renderers=new();
        private Rect _screen;
        private bool _visible,_disposed,_faulted;
        private long _requestedVersion;
        private HiddenObjectScrollFrame? _certifiedFrame;
        public Rect WorldRect {get;private set;}
        public bool ProjectionReady {get;private set;}
        public long PreparedVersion {get;private set;}=-1;
        public int LastRenderedFrame {get;private set;}=-1;
        public int MaterialCount=>_materials.Count;
        public string Diagnostic {get;private set;}
        public HiddenObjectViewportClipHost(Camera camera,IEnumerable<SpriteRenderer> renderers,IHiddenObjectViewportClipAdapter adapter=null,Func<string> prepareCameraEffects=null)
        {
            _camera=camera??throw new ArgumentNullException(nameof(camera));_adapter=adapter;_prepareCameraEffects=prepareCameraEffects;
            var borrowed=renderers.Where(r=>r!=null).Distinct().ToArray();
            // A second owner must not borrow a material that the first owner will destroy.
            // Preflight the entire list before changing any renderer or allocating materials.
            foreach(var renderer in borrowed)if(OWNERS.TryGetValue(renderer,out _))throw new InvalidOperationException("ViewportClipRendererOwned: Renderer已经属于另一个clip host");
            try
            {
                foreach(var renderer in borrowed)
                {
                    if(renderer==null)continue;var original=renderer.sharedMaterial;
                    if(original==null||adapter==null&&original.shader.name!="Universal Render Pipeline/2D/Sprite-Unlit-Default"&&original.shader.name!=SHADER_NAME||adapter!=null&&!adapter.Supports(original))
                        throw new InvalidOperationException("ViewportClipUnsupportedMaterial: "+(original==null?"null":original.shader.name));
                    if(!_materials.TryGetValue(original,out var owned))
                    {
                        if(adapter!=null)owned=adapter.CreateOwnedMaterial(original);
                        else
                        {
                            var prototype=Resources.Load<Material>("Config/HiddenObject/ViewportClip");
                            if(prototype==null||prototype.shader==null||!prototype.shader.isSupported)throw new InvalidOperationException("ViewportClipUnsupportedMaterial: 缺少受支持的ViewportClip材质");
                            owned=new Material(prototype);owned.CopyPropertiesFromMaterial(original);owned.renderQueue=original.renderQueue;
                        }
                        if(owned==null||ReferenceEquals(owned,original))throw new InvalidOperationException("ViewportClipUnsupportedMaterial: adapter须返回独立owned材质");
                        owned.hideFlags=HideFlags.DontSave;_materials.Add(original,owned);ApplyUnsafe(owned,default,false);
                    }
                    _renderers.Add((renderer,original,owned,renderer.forceRenderingOff));OWNERS.Add(renderer,this);renderer.sharedMaterial=owned;
                }
                RenderPipelineManager.beginCameraRendering+=BeforeRender;
            }
            catch{Dispose();throw;}
        }
        public void SetWindow(Rect screenRect,bool visible,long geometryVersion=0,HiddenObjectScrollFrame? certifiedFrame=null)
        {
            if(_disposed)return;
            if(_screen!=screenRect||_requestedVersion!=geometryVersion||!visible){ProjectionReady=false;PreparedVersion=-1;}
            _screen=screenRect;_requestedVersion=geometryVersion;_visible=visible;_certifiedFrame=certifiedFrame;
            if(!visible&&!_faulted)try{foreach(var m in _materials.Values)ApplyUnsafe(m,WorldRect,false);}catch(Exception error){Fault(error);}
        }
        private void ApplyUnsafe(Material material,Rect rect,bool visible)
        {
            if(_adapter!=null){_adapter.SetClip(material,rect,visible);return;}
            material.SetVector(CLIP,new Vector4(rect.xMin,rect.yMin,rect.xMax,rect.yMax));material.SetFloat(GATE,visible?1:0);
        }
        private void Fault(Exception error)
        {
            _faulted=true;ProjectionReady=false;PreparedVersion=-1;Diagnostic="ViewportClipAdapterFault: "+error.Message;
            // Never call the failed adapter again. This native renderer gate is independent of its shader.
            foreach(var entry in _renderers)if(entry.renderer!=null&&OWNERS.TryGetValue(entry.renderer,out var owner)&&ReferenceEquals(owner,this))entry.renderer.forceRenderingOff=true;
        }
        public static bool CameraSupported(Camera camera)
            =>camera!=null&&camera.isActiveAndEnabled&&camera.orthographic&&camera.targetTexture==null&&camera.rect==new Rect(0,0,1,1)
                &&Mathf.Abs(camera.transform.forward.x)<=.00001f&&Mathf.Abs(camera.transform.forward.y)<=.00001f&&Mathf.Abs(camera.transform.up.x)<=.00001f&&camera.transform.up.y>=.99999f;
        private void BeforeRender(ScriptableRenderContext context,Camera camera)
        {
            if(_disposed||_faulted||camera!=_camera)return;
            try
            {
                if(!CameraSupported(_camera))
                {ProjectionReady=false;PreparedVersion=-1;Diagnostic="ViewportCameraUnsupported: 需要轴对齐正交全屏输出相机";foreach(var m in _materials.Values)ApplyUnsafe(m,default,false);return;}
                if(!_visible||_screen.width<=1||_screen.height<=1){ProjectionReady=false;PreparedVersion=-1;foreach(var m in _materials.Values)ApplyUnsafe(m,default,false);return;}
                string effects=_prepareCameraEffects?.Invoke();
                if(effects!=null){ProjectionReady=false;PreparedVersion=-1;Diagnostic=effects;foreach(var m in _materials.Values)ApplyUnsafe(m,default,false);return;}
                float depth=_camera.WorldToScreenPoint(Vector3.zero).z;
                var min=_camera.ScreenToWorldPoint(new Vector3(_screen.xMin,_screen.yMin,depth));var max=_camera.ScreenToWorldPoint(new Vector3(_screen.xMax,_screen.yMax,depth));
                WorldRect=Rect.MinMaxRect(min.x,min.y,max.x,max.y);
                if(_certifiedFrame.HasValue)
                {
                    var frame=_certifiedFrame.Value;var size=frame.VisibleWorldSize;var center=WorldRect.center;var bounds=frame.CenterBounds;
                    if(Mathf.Abs(WorldRect.width-size.x)>1e-5f||Mathf.Abs(WorldRect.height-size.y)>1e-5f||center.x<bounds.xMin-1e-5f||center.x>bounds.xMax+1e-5f||center.y<bounds.yMin-1e-5f||center.y>bounds.yMax+1e-5f)
                    {ProjectionReady=false;PreparedVersion=-1;Diagnostic="ViewportProjectionMismatch: 实际相机窗口尺寸或中心超出当前认证范围";foreach(var m in _materials.Values)ApplyUnsafe(m,default,false);return;}
                }
                foreach(var m in _materials.Values)ApplyUnsafe(m,WorldRect,true);
                ProjectionReady=true;PreparedVersion=_requestedVersion;LastRenderedFrame=Time.frameCount;Diagnostic=null;
            }
            catch(Exception error){Fault(error);}
        }
        public void Dispose()
        {
            if(_disposed)return;_disposed=true;RenderPipelineManager.beginCameraRendering-=BeforeRender;
            foreach(var entry in _renderers)if(entry.renderer!=null&&OWNERS.TryGetValue(entry.renderer,out var owner)&&ReferenceEquals(owner,this))
            {if(entry.renderer.sharedMaterial==entry.owned){entry.renderer.sharedMaterial=entry.original;entry.renderer.forceRenderingOff=entry.forceOff;}OWNERS.Remove(entry.renderer);}
            foreach(var material in _materials.Values)if(material!=null){if(Application.isPlaying)UnityEngine.Object.Destroy(material);else UnityEngine.Object.DestroyImmediate(material);}
            _renderers.Clear();_materials.Clear();ProjectionReady=false;
        }
    }
}
