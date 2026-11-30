using System;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectWindowSource { InputSurfaceRect, SafeAreaInsets, ExternalProvider }

    [Serializable]
    public sealed class HiddenObjectPlayableWindowSettings
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectWindowSource _source;
        [SerializeField] private float _left, _right, _bottom, _top;
        [NonSerialized] private bool _frozen;
        #endregion
        #region 外部方法
        public HiddenObjectWindowSource Source => _source;
        public Vector4 Insets => new(_left,_right,_bottom,_top);
        public void Configure(HiddenObjectWindowSource source,Vector4 insets)
        {if(_frozen)throw new InvalidOperationException("冻结的入口窗口值不可修改");_source=source;_left=insets.x;_right=insets.y;_bottom=insets.z;_top=insets.w;}
        public HiddenObjectPlayableWindowSettings Copy(bool frozen=true)=>new(){_source=_source,_left=_left,_right=_right,_bottom=_bottom,_top=_top,_frozen=frozen};
        public HiddenObjectInsetsWindowProvider CreateInsetsProvider(string sourceId="author.safe-area-insets",int revision=1)
            =>new(Insets,sourceId,revision);
        #endregion
    }

    public readonly struct HiddenObjectWindowContext
    {
        public Vector2 DisplaySize {get;}
        public Rect SafeArea {get;}
        public int TargetDisplay {get;}
        public long OwnerGeneration {get;}
        public float UiLogicalPerPixel=>720f/SafeArea.height;
        public float GameplayLogicalPerPixel=>360f/SafeArea.height;
        public HiddenObjectWindowContext(Vector2 displaySize,Rect safeArea,int targetDisplay,long ownerGeneration)
        {DisplaySize=displaySize;SafeArea=safeArea;TargetDisplay=targetDisplay;OwnerGeneration=ownerGeneration;}
    }

    public readonly struct HiddenObjectWindowResult
    {
        public Rect RawRect {get;}
        public Rect ScreenRect {get;}
        public string SourceId {get;}
        public int Revision {get;}
        public int TargetDisplay {get;}
        public string Diagnostic {get;}
        public bool Valid=>string.IsNullOrEmpty(Diagnostic);
        public HiddenObjectWindowResult(Rect rect,string sourceId,int revision=1,int targetDisplay=0,string diagnostic=null)
            :this(rect,rect,sourceId,revision,targetDisplay,diagnostic){}
        internal HiddenObjectWindowResult(Rect raw,Rect effective,string sourceId,int revision,int display,string diagnostic)
        {RawRect=raw;ScreenRect=effective;SourceId=sourceId;Revision=revision;TargetDisplay=display;Diagnostic=diagnostic;}
    }

    /// <summary>消费端只解析屏幕矩形，不获得会话或业务事务。</summary>
    public interface IHiddenObjectPlayableWindowProvider
    {
        bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result);
    }

    public sealed class HiddenObjectInsetsWindowProvider : IHiddenObjectPlayableWindowProvider
    {
        private readonly Vector4 _insets;
        private readonly string _source;
        private readonly int _revision;
        public HiddenObjectInsetsWindowProvider(Vector4 insets,string sourceId="consumer.safe-area-insets",int revision=1)
        {_insets=insets;_source=sourceId;_revision=revision;}
        public bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result)
        {
            var i=_insets;var s=context.SafeArea;
            if(!HiddenObjectWindowGeometry.Finite(i.x)||!HiddenObjectWindowGeometry.Finite(i.y)||!HiddenObjectWindowGeometry.Finite(i.z)||!HiddenObjectWindowGeometry.Finite(i.w)
                ||i.x<0||i.y<0||i.z<0||i.w<0||i.x+i.y>=1||i.z+i.w>=1)
            {result=new(default,_source,_revision,context.TargetDisplay,"ViewportWindowInvalid: 安全区归一边距须非负且各向和<1");return false;}
            result=new(new Rect(s.x+i.x*s.width,s.y+i.z*s.height,(1-i.x-i.y)*s.width,(1-i.z-i.w)*s.height),_source,_revision,context.TargetDisplay);return true;
        }
    }

    public static class HiddenObjectWindowGeometry
    {
        public static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        public static bool Finite(Rect rect)=>Finite(rect.x)&&Finite(rect.y)&&Finite(rect.width)&&Finite(rect.height);
        public static HiddenObjectWindowResult Resolve(IHiddenObjectPlayableWindowProvider provider,in HiddenObjectWindowContext context)
        {
            if(provider==null)throw new HiddenObjectDiagnostic("ViewportWindowInvalid","?","window/provider","可玩窗口尚未绑定");
            if(!provider.TryResolve(context,out var result)||!result.Valid)
                throw new HiddenObjectDiagnostic("ViewportWindowInvalid","?","window/provider",result.Diagnostic??"provider未提供有效窗口");
            var raw=result.RawRect;var safe=context.SafeArea;
            if(!Finite(raw)||raw.width<=1||raw.height<=1||!Finite(safe)||safe.width<=1||safe.height<=1||string.IsNullOrWhiteSpace(result.SourceId)||result.Revision<0
                ||result.TargetDisplay!=context.TargetDisplay||context.TargetDisplay!=0)
                throw new HiddenObjectDiagnostic("ViewportWindowInvalid","?","window/rect","需要同一主display、有限正矩形与稳定来源/版本");
            // Round inward once; input and shader use this exact half-open pixel rectangle.
            float x0=Mathf.Ceil(Mathf.Max(0,Mathf.Max(raw.xMin,safe.xMin))),y0=Mathf.Ceil(Mathf.Max(0,Mathf.Max(raw.yMin,safe.yMin)));
            float x1=Mathf.Floor(Mathf.Min(context.DisplaySize.x,Mathf.Min(raw.xMax,safe.xMax))),y1=Mathf.Floor(Mathf.Min(context.DisplaySize.y,Mathf.Min(raw.yMax,safe.yMax)));
            if(x1-x0<=1||y1-y0<=1)throw new HiddenObjectDiagnostic("ViewportWindowInvalid","?","window/intersection","窗口与display/安全区交集为空");
            return new(raw,Rect.MinMaxRect(x0,y0,x1,y1),result.SourceId,result.Revision,result.TargetDisplay,null);
        }
    }
}
