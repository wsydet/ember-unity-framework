using System;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HiddenObject.Samples
{
    /// <summary>消费端示例：新Entry选择独立方窗；每次页面创建独立输入面和lease，不改默认Prefab。</summary>
    public sealed class HiddenObjectSquareWindowFactory : IHiddenObjectPageWindowFactory,IHiddenObjectEntryWindowPreflight
    {
        private readonly float _logicalSide;
        public int ActivePageLeases {get;private set;}
        public HiddenObjectSquareWindowFactory(float gameplayLogicalSide)
        {if(!float.IsFinite(gameplayLogicalSide)||gameplayLogicalSide<=0||gameplayLogicalSide>360)throw new ArgumentOutOfRangeException(nameof(gameplayLogicalSide));_logicalSide=gameplayLogicalSide;}
        public IHiddenObjectPlayableWindowProvider CreateProvider()=>new Provider(_logicalSide);
        public bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result)=>new Provider(_logicalSide).TryResolve(context,out result);
        public IDisposable Bind(HiddenObjectWorld world,HiddenObjectInputSurface defaultInput)
        {
            if(world==null||defaultInput==null)throw new ArgumentNullException();
            var canvas=defaultInput.GetComponentInParent<Canvas>();if(canvas==null)throw new InvalidOperationException("消费窗口缺少Canvas");
            var root=new GameObject("ConsumerSquareWindow.Input",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            root.hideFlags=HideFlags.DontSave;root.transform.SetParent(canvas.rootCanvas.transform,false);
            var rect=(RectTransform)root.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            var graphic=root.GetComponent<Image>();graphic.color=Color.clear;graphic.raycastTarget=true;
            IDisposable binding=null,layout=null;
            try{var surface=root.AddComponent<HiddenObjectInputSurface>();layout=new HiddenObjectSquareWindowLayout(world,defaultInput);binding=world.BindPlayableWindow(CreateProvider(),surface);ActivePageLeases++;return new Lease(this,binding,layout,root);}
            catch{binding?.Dispose();layout?.Dispose();DestroyOwned(root);throw;}
        }
        private static void DestroyOwned(GameObject root)
        {if(root==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(root);else UnityEngine.Object.DestroyImmediate(root);}
        private sealed class Lease:IDisposable
        {
            private HiddenObjectSquareWindowFactory _owner;private IDisposable _binding,_layout;private GameObject _root;
            internal Lease(HiddenObjectSquareWindowFactory owner,IDisposable binding,IDisposable layout,GameObject root){_owner=owner;_binding=binding;_layout=layout;_root=root;}
            public void Dispose(){if(_owner==null)return;var owner=_owner;_owner=null;try{_binding?.Dispose();}finally{_binding=null;try{_layout?.Dispose();}finally{_layout=null;DestroyOwned(_root);_root=null;owner.ActivePageLeases--;}}}
        }
        private sealed class Provider:IHiddenObjectPlayableWindowProvider
        {
            private readonly float _logicalSide;
            internal Provider(float logicalSide)=>_logicalSide=logicalSide;
            public bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result)
            {
                var safe=context.SafeArea;float side=_logicalSide*safe.height/360,left=safe.xMin+safe.height*.025f;
                if(side>safe.height||left+side>safe.xMax){result=new(default,"sample.square-window.v1",1,context.TargetDisplay,"ViewportWindowInvalid: 当前安全区不能容纳声明的方形逻辑窗口");return false;}
                if((safe.xMax-left-side)*720/safe.height-32<550)
                {result=new(default,"sample.square-window.v1",1,context.TargetDisplay,"ViewportWindowInvalid: 方窗示例右侧HUD至少需要550个UI逻辑单位及两侧留边，可缩小声明方窗或使用消费端自有排版");return false;}
                result=new(new Rect(left,safe.center.y-side*.5f,side,side),"sample.square-window.v1",1,context.TargetDisplay);return true;
            }
        }
    }
}
