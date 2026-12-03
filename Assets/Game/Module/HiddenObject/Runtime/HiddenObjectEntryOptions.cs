using System;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>运行绑定工厂由消费owner持有；每次新页面生成provider，不能把Scene对象放入Plan。</summary>
    public interface IHiddenObjectEntryWindowFactory
    {
        IHiddenObjectPlayableWindowProvider CreateProvider();
    }
    public sealed class HiddenObjectWindowProviderFactory : IHiddenObjectEntryWindowFactory
    {
        private readonly Func<IHiddenObjectPlayableWindowProvider> _create;
        public HiddenObjectWindowProviderFactory(Func<IHiddenObjectPlayableWindowProvider> create)=>_create=create??throw new ArgumentNullException(nameof(create));
        public IHiddenObjectPlayableWindowProvider CreateProvider()=>_create()??throw new InvalidOperationException("ViewportWindowInvalid: 工厂返回null provider");
    }
    /// <summary>新Entry之前的值覆盖；地图不会因模式选择自动交换宽高或扩张。</summary>
    public sealed class HiddenObjectEntryOptions
    {
        #region 内部参数
        public HiddenObjectScrollMode? ScrollMode {get;}
        public HiddenObjectViewportSpec Viewport {get;}
        public Rect? Region {get;}
        public HiddenObjectPlayableWindowSettings WindowSettings {get;}
        public IHiddenObjectEntryWindowFactory WindowFactory {get;}
        public IHiddenObjectEntryWindowPreflight WindowPreflight {get;}
        public HiddenObjectWindowSnapshot WindowSnapshot {get;}
        #endregion
        #region 外部方法
        public HiddenObjectEntryOptions(HiddenObjectScrollMode? scrollMode=null,HiddenObjectViewportSpec viewport=null,Rect? region=null,
            HiddenObjectPlayableWindowSettings windowSettings=null,IHiddenObjectEntryWindowFactory windowFactory=null,
            IHiddenObjectEntryWindowPreflight windowPreflight=null,HiddenObjectWindowSnapshot windowSnapshot=null)
        {
            ScrollMode=scrollMode;Viewport=viewport;Region=region;WindowFactory=windowFactory;WindowPreflight=windowPreflight;WindowSnapshot=windowSnapshot;
            if(windowFactory!=null&&windowSettings==null){windowSettings=new();windowSettings.Configure(HiddenObjectWindowSource.ExternalProvider,Vector4.zero);}
            WindowSettings=windowSettings?.Copy();
            if(windowFactory!=null&&WindowSettings.Source!=HiddenObjectWindowSource.ExternalProvider)
                throw new ArgumentException("ViewportWindowInvalid: 窗口工厂须显式选择ExternalProvider来源");
        }
        #endregion
    }
    /// <summary>一次入口/重试的运行描述；不参与布局hash、不存入进度，World只拥有由其创建的当次lease。</summary>
    public sealed class HiddenObjectEntryPresentation
    {
        public HiddenObjectPlayableWindowSettings WindowSettings {get;}
        public IHiddenObjectEntryWindowFactory WindowFactory {get;}
        public HiddenObjectEntryPresentation(HiddenObjectPlayableWindowSettings settings=null,IHiddenObjectEntryWindowFactory factory=null)
        {
            WindowSettings=(settings??new HiddenObjectPlayableWindowSettings()).Copy();WindowFactory=factory;
            if(factory!=null&&WindowSettings.Source!=HiddenObjectWindowSource.ExternalProvider)
                throw new ArgumentException("ViewportWindowInvalid: 外部工厂与所选来源不一致");
        }
    }
}
