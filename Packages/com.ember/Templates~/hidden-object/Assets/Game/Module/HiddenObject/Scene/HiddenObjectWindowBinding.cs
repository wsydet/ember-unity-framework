using System;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>可选页面适配：每次新页面创建自己的输入面/lease，不复用旧World绑定。</summary>
    public interface IHiddenObjectPageWindowFactory : IHiddenObjectEntryWindowFactory
    {
        IDisposable Bind(HiddenObjectWorld world,HiddenObjectInputSurface defaultInput);
    }
    public sealed class HiddenObjectPageWindowFactory : IHiddenObjectPageWindowFactory
    {
        private readonly Func<IHiddenObjectPlayableWindowProvider> _create;
        private readonly Func<HiddenObjectWorld,HiddenObjectInputSurface,IHiddenObjectPlayableWindowProvider,IDisposable> _bind;
        public HiddenObjectPageWindowFactory(Func<IHiddenObjectPlayableWindowProvider> create,
            Func<HiddenObjectWorld,HiddenObjectInputSurface,IHiddenObjectPlayableWindowProvider,IDisposable> bind=null)
        {_create=create??throw new ArgumentNullException(nameof(create));_bind=bind;}
        public IHiddenObjectPlayableWindowProvider CreateProvider()=>_create()??throw new InvalidOperationException("ViewportWindowInvalid: 工厂返回null provider");
        public IDisposable Bind(HiddenObjectWorld world,HiddenObjectInputSurface defaultInput)
        {
            var provider=CreateProvider();
            return (_bind==null?world.BindPlayableWindow(provider,defaultInput):_bind(world,defaultInput,provider))
                ??throw new InvalidOperationException("ViewportWindowInvalid: 页面工厂须返回本次绑定lease");
        }
    }

    public sealed class HiddenObjectRectWindowProvider : IHiddenObjectPlayableWindowProvider
    {
        private readonly RectTransform _rect;
        private readonly string _source;
        private readonly int _revision;
        private readonly Vector3[] _corners=new Vector3[4];
        public HiddenObjectRectWindowProvider(RectTransform rect,string sourceId="consumer.ui.rect",int revision=1)
        {_rect=rect;_source=sourceId;_revision=revision;}
        public bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result)
        {
            result=new(default,_source,_revision,context.TargetDisplay,"ViewportWindowInvalid: UI Rect/Canvas未准备");
            if(_rect==null||!_rect.gameObject.activeInHierarchy)return false;
            var canvas=_rect.GetComponentInParent<Canvas>();if(canvas==null||canvas.targetDisplay!=context.TargetDisplay)return false;
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            if(canvas.renderMode!=RenderMode.ScreenSpaceOverlay&&(camera==null||camera.targetDisplay!=context.TargetDisplay))return false;
            _rect.GetWorldCorners(_corners);
            var a=RectTransformUtility.WorldToScreenPoint(camera,_corners[0]);var b=RectTransformUtility.WorldToScreenPoint(camera,_corners[1]);
            var c=RectTransformUtility.WorldToScreenPoint(camera,_corners[2]);var d=RectTransformUtility.WorldToScreenPoint(camera,_corners[3]);
            if(Mathf.Abs(a.x-b.x)>.1f||Mathf.Abs(b.y-c.y)>.1f||Mathf.Abs(c.x-d.x)>.1f||Mathf.Abs(d.y-a.y)>.1f||c.x<=a.x||c.y<=a.y)
            {result=new(default,_source,_revision,context.TargetDisplay,"ViewportWindowInvalid: 仅支持未旋转/倾斜的正向矩形UI");return false;}
            if(camera!=null)
            {
                float z0=camera.WorldToScreenPoint(_corners[0]).z;
                for(int i=1;i<4;i++)if(Mathf.Abs(camera.WorldToScreenPoint(_corners[i]).z-z0)>.001f)return false;
            }
            result=new(Rect.MinMaxRect(a.x,a.y,c.x,c.y),_source,_revision,context.TargetDisplay);return true;
        }
    }

    /// <summary>消费UI自己持有此绑定；不写关卡资产，不创建全局注册。</summary>
    public sealed class HiddenObjectWindowBinding : MonoBehaviour
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectWindowSource _source;
        [SerializeField] private RectTransform _rect;
        [SerializeField] private Vector4 _safeInsets;
        [SerializeField] private string _sourceId="consumer.ui.window";
        [SerializeField] private int _revision=1;
        #endregion
        private IDisposable _lease;
        public IHiddenObjectPlayableWindowProvider CreateProvider()
        {
            if(_source==HiddenObjectWindowSource.ExternalProvider)throw new InvalidOperationException("ExternalProvider请通过公开BindPlayableWindow显式传入");
            return _source==HiddenObjectWindowSource.SafeAreaInsets?new HiddenObjectInsetsWindowProvider(_safeInsets,_sourceId,_revision):new HiddenObjectRectWindowProvider(_rect,_sourceId,_revision);
        }
        public IDisposable Bind(HiddenObjectWorld world,HiddenObjectInputSurface input)
        {_lease?.Dispose();return _lease=world.BindPlayableWindow(CreateProvider(),input);}
        private void OnDisable(){_lease?.Dispose();_lease=null;}
    }
}
