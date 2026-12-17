using System;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectLayoutMode { FixedLegacy, AdaptiveLegacy }

    /// <summary>只在未发布的构建阶段增长；最终Plan拥有独立冻结副本。</summary>
    [Serializable]
    public sealed class HiddenObjectAdaptiveLayoutSettings
    {
        #region 编辑器面板参数
        [SerializeField] private float _initialMinimumScreens=2, _initialMaximumScreens=3, _maximumScreens=5;
        [SerializeField] private int _maximumGrowths=12;
        [NonSerialized] private bool _frozen;
        #endregion
        #region 内部参数
        public float InitialMinimumScreens=>_initialMinimumScreens;
        public float InitialMaximumScreens=>_initialMaximumScreens;
        public float MaximumScreens=>_maximumScreens;
        public int MaximumGrowths=>_maximumGrowths;
        public int TotalCap(HiddenObjectDifficulty d)=>d==HiddenObjectDifficulty.Easy?200:d==HiddenObjectDifficulty.Normal?240:300;
        public int FillCap(HiddenObjectDifficulty d)=>d==HiddenObjectDifficulty.Easy?80:d==HiddenObjectDifficulty.Normal?90:120;
        public int CentersPerScreen(HiddenObjectDifficulty d)=>d==HiddenObjectDifficulty.Easy?45:d==HiddenObjectDifficulty.Normal?50:55;
        public int MinimumCenters(HiddenObjectDifficulty d)=>d==HiddenObjectDifficulty.Easy?25:d==HiddenObjectDifficulty.Normal?30:35;
        #endregion
        #region 外部方法
        public void Configure(float initialMinimum=2,float initialMaximum=3,float maximum=5,int maximumGrowths=12)
        {
            if(_frozen)throw new InvalidOperationException("冻结Plan的Adaptive参数不可修改");
            if(!float.IsFinite(initialMinimum)||!float.IsFinite(initialMaximum)||!float.IsFinite(maximum)||initialMinimum<2||initialMaximum<initialMinimum||initialMaximum>3||maximum<initialMaximum||maximum>5||maximumGrowths<0||maximumGrowths>12)
                throw new ArgumentException("AdaptiveBoundsInvalid: 初始2–3屏、最大5屏、增长最多12次");
            _initialMinimumScreens=initialMinimum;_initialMaximumScreens=initialMaximum;_maximumScreens=maximum;_maximumGrowths=maximumGrowths;
        }
        public HiddenObjectAdaptiveLayoutSettings Copy(bool frozen=false)=>new(){_initialMinimumScreens=_initialMinimumScreens,_initialMaximumScreens=_initialMaximumScreens,_maximumScreens=_maximumScreens,_maximumGrowths=_maximumGrowths,_frozen=frozen};
        internal void AppendCanonical(StringBuilder b){HiddenObjectGeometry.Append(b,_initialMinimumScreens);HiddenObjectGeometry.Append(b,_initialMaximumScreens);HiddenObjectGeometry.Append(b,_maximumScreens);b.Append(_maximumGrowths);}
        #endregion
    }

    public interface IHiddenObjectEntryWindowPreflight
    {
        bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result);
    }

    /// <summary>消费方在已有测量阶段提供的值；不创建页面或占有layout lease。</summary>
    public sealed class HiddenObjectWindowPreflightValues : IHiddenObjectEntryWindowPreflight, IHiddenObjectPlayableWindowProvider
    {
        private readonly HiddenObjectWindowContext _context;
        private readonly HiddenObjectWindowResult _result;
        public HiddenObjectWindowPreflightValues(HiddenObjectWindowContext context,HiddenObjectWindowResult result){_context=context;_result=result;}
        public bool TryResolve(in HiddenObjectWindowContext context,out HiddenObjectWindowResult result)
        {result=_result;return context.DisplaySize==_context.DisplaySize&&context.SafeArea==_context.SafeArea&&context.TargetDisplay==_context.TargetDisplay;}
    }

    /// <summary>相机、输入、裁剪与生成共用的纯值窗口证书。</summary>
    public sealed class HiddenObjectWindowSnapshot
    {
        #region 外部方法
        public HiddenObjectWindowContext Context {get;}
        public HiddenObjectWindowResult Window {get;}
        public float SafeWorldHeight {get;}
        public HiddenObjectWindowSnapshot(HiddenObjectWindowContext context,HiddenObjectWindowResult window,float safeWorldHeight=20)
        {Context=context;Window=window;SafeWorldHeight=safeWorldHeight;}
        public HiddenObjectViewportSpec Viewport(HiddenObjectScrollMode mode)=>new(Window.ScreenRect.width/Window.ScreenRect.height,Window.ScreenRect.size*(360/Context.SafeArea.height),Window.ScreenRect.height*SafeWorldHeight/Context.SafeArea.height,Window.SourceId,Window.Revision,mode,Window.ScreenRect.height,Context.SafeArea.height);
        public bool MatchesContext(HiddenObjectWindowContext context)=>context.DisplaySize==Context.DisplaySize&&context.SafeArea==Context.SafeArea&&context.TargetDisplay==Context.TargetDisplay;
        public bool Matches(HiddenObjectWindowContext context,HiddenObjectWindowResult window)=>MatchesContext(context)&&window.ScreenRect==Window.ScreenRect&&window.SourceId==Window.SourceId&&window.Revision==Window.Revision&&window.TargetDisplay==Window.TargetDisplay;
        internal void AppendCanonical(StringBuilder b)
        {HiddenObjectGeometry.Append(b,Context.DisplaySize);HiddenObjectGeometry.Append(b,Context.SafeArea.position);HiddenObjectGeometry.Append(b,Context.SafeArea.size);HiddenObjectGeometry.Append(b,Window.ScreenRect.position);HiddenObjectGeometry.Append(b,Window.ScreenRect.size);HiddenObjectGeometry.Append(b,SafeWorldHeight);b.Append(Window.SourceId).Append('|').Append(Window.Revision).Append('|').Append(Window.TargetDisplay);}
        [HasGC] public static HiddenObjectWindowSnapshot Resolve(HiddenObjectLevel level,HiddenObjectEntryOptions options,HiddenObjectWindowContext context)
        {
            var settings=options?.WindowSettings??level.PlayableWindow;
            IHiddenObjectPlayableWindowProvider provider;
            if(settings.Source==HiddenObjectWindowSource.SafeAreaInsets)provider=settings.CreateInsetsProvider();
            else
            {
                var preflight=options?.WindowPreflight??options?.WindowFactory as IHiddenObjectEntryWindowPreflight;
                if(preflight==null)throw new HiddenObjectDiagnostic("ViewportPreflightMissing",level.Id,"window/preflight","Adaptive的External/pageRect入口需要只读preflight或提前测量值");
                if(!preflight.TryResolve(context,out var value)||!value.Valid)throw new HiddenObjectDiagnostic("ViewportPreflightStale",level.Id,"window/preflight","关前测量值已变化或无效");
                provider=new HiddenObjectWindowPreflightValues(context,value);
            }
            return new HiddenObjectWindowSnapshot(context,HiddenObjectWindowGeometry.Resolve(provider,context));
        }
        #endregion
    }
}
