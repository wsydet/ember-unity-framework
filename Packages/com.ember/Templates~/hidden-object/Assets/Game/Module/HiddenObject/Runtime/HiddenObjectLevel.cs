using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    [Serializable]
    public struct HiddenObjectClickLimits
    {
        public int schema;
        public float fixedLogicalShort,fixedLogicalCore,adaptiveLogicalShort,adaptiveLogicalCore,adaptiveActualShort,adaptiveActualCore;

        public static HiddenObjectClickLimits Defaults=>new()
        {
            schema=1,fixedLogicalShort=32,fixedLogicalCore=20,adaptiveLogicalShort=18,adaptiveLogicalCore=8,
            adaptiveActualShort=24,adaptiveActualCore=12
        };

        internal HiddenObjectClickLimits Resolve(string level)
        {
            if(schema==0&&Equals(default(HiddenObjectClickLimits)))return Defaults;
            if(schema!=1)throw new HiddenObjectDiagnostic("ClickLimitsInvalid",level,"clickLimits/schema","仅支持空旧配置或完整版本 1");
            void Check(float value,string field)
            {
                if(!float.IsFinite(value)||value<1||value>16384)
                    throw new HiddenObjectDiagnostic("ClickLimitsInvalid",level,"clickLimits/"+field,$"要求有限值 [1,16384]，收到 {value:R}");
            }
            Check(fixedLogicalShort,nameof(fixedLogicalShort));
            Check(fixedLogicalCore,nameof(fixedLogicalCore));
            Check(adaptiveLogicalShort,nameof(adaptiveLogicalShort));
            Check(adaptiveLogicalCore,nameof(adaptiveLogicalCore));
            Check(adaptiveActualShort,nameof(adaptiveActualShort));
            Check(adaptiveActualCore,nameof(adaptiveActualCore));
            return this;
        }

        internal string Evaluate(bool adaptive,float shortWorld,float coreWorld,HiddenObjectViewportSpec view)
        {
            float side=adaptive?adaptiveLogicalShort:fixedLogicalShort,core=adaptive?adaptiveLogicalCore:fixedLogicalCore;
            float logical=view.LogicalPixelsPerWorld,actual=view.ActualPixelsPerWorld;
            static bool Meets(float value,float limit)=>float.IsFinite(value)&&value>=limit;
            string failures="";
            if(!Meets(shortWorld*logical,side))failures+=" logicalShort";
            if(!Meets(coreWorld*logical,core))failures+=" logicalCore";
            if(adaptive&&!Meets(shortWorld*actual,adaptiveActualShort))failures+=" actualShort";
            if(adaptive&&!Meets(coreWorld*actual,adaptiveActualCore))failures+=" actualCore";
            if(failures.Length==0)return null;
            string screen=view.ActualPixelHeight>0?$"{shortWorld*actual:R}/{coreWorld*actual:R}px playableH={view.ActualPixelHeight:R}px safeH={view.SafePixelHeight:R}px":"未提供";
            string required=adaptive?$"{adaptiveActualShort:R}/{adaptiveActualCore:R}px":"固定模式不限制";
            return $"失败项={failures}；短边/有效内核={shortWorld:R}/{coreWorld:R}U，{shortWorld*logical:R}/{coreWorld*logical:R}dp360 要求 {side:R}/{core:R}dp360；实际={screen} 要求 {required}；{view}";
        }
    }

    public sealed class HiddenObjectLevel : EmberBaseSO
    {
        #region 编辑器面板参数
        [SerializeField] private int _schema;
        [SerializeField] private HiddenObjectLayoutMode _layoutMode;
        [SerializeField] private HiddenObjectAdaptiveLayoutSettings _adaptive=new();
        [SerializeField] private HiddenObjectDifficulty _difficulty;
        [SerializeField] private HiddenObjectRotationDifficultyPolicy _rotationDifficultyPolicy;
        [SerializeField] private HiddenObjectViewportSettings _viewport=new();
        [SerializeField] private HiddenObjectScrollMode _scrollMode;
        [SerializeField] private HiddenObjectPlayableWindowSettings _playableWindow=new();
        [SerializeField] private HiddenObjectDifficultyOverrides _overrides = new();
        [SerializeField] private HiddenObjectEffectOverrides _effectOverrides = new();
        [SerializeField] private string _id;
        [SerializeField] private string _title;
        [SerializeField] private HiddenObjectCatalog _catalog;
        [SerializeField] private string[] _pool = Array.Empty<string>();
        [SerializeField] private HiddenObjectTask[] _tasks = Array.Empty<HiddenObjectTask>();
        [SerializeField] private HiddenObjectQueueMode _mode;
        [SerializeField] private int _slots = 1;
        [SerializeField] private float _initialSeconds = 90;
        [SerializeField] private float _misclickPenalty = 5;
        [SerializeField] private float _redundancy = .2f;
        [SerializeField] private int _totalInstances = 60;
        [SerializeField] private Rect _region = new(-30, -2.75f, 60, 5.5f);
        [SerializeField] private Vector2 _density = new(.15f, .4f);
        [SerializeField] private float _spacing = .15f;
        [SerializeField] private int _seed = 1101;
        [SerializeField] private int _hints = 2;
        [SerializeField] private int _timeProps = 1;
        [SerializeField] private int _clears = 1;
        [SerializeField] private float _extraSeconds = 20;
        [SerializeField] private int _clearCount = 12;
        [SerializeField] private float _sensitivity = 1;
        [SerializeField] private float _damping = 12;
        [SerializeField] private bool _tutorial;
        #endregion
        #region 内部参数
        public int Schema => _schema;
        public HiddenObjectLayoutMode LayoutMode=>_schema>=5?_layoutMode:HiddenObjectLayoutMode.FixedLegacy;
        public HiddenObjectAdaptiveLayoutSettings Adaptive=>_adaptive??=new();
        public HiddenObjectDifficulty Difficulty => _difficulty;
        public HiddenObjectRotationDifficultyPolicy RotationDifficultyPolicy=>_rotationDifficultyPolicy;
        public HiddenObjectScrollMode ScrollMode=>_scrollMode;
        public HiddenObjectPlayableWindowSettings PlayableWindow=>_playableWindow??new HiddenObjectPlayableWindowSettings();
        public HiddenObjectViewportSpec Viewport=>ViewportFor(_scrollMode,_region);
        public HiddenObjectViewportSpec ViewportFor(HiddenObjectScrollMode mode,Rect region)=>LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy
            ?new HiddenObjectViewportSpec(1920f/756,new Vector2(640,252),14,"author.safe-area-insets",1,mode,756)
            :(_viewport??new HiddenObjectViewportSettings()).Freeze(region,mode);
        public HiddenObjectDifficultyOverrides Overrides => _overrides;
        public HiddenObjectEffectOverrides EffectOverrides => _effectOverrides ??= new();
        [SerializeField] private HiddenObjectClickLimits _clickLimits;
        public HiddenObjectClickLimits ClickLimits=>_clickLimits.Resolve(Id);
        public bool UsesLegacyClickLimits=>_clickLimits.schema==0;
        public void ConfigureClickLimits(HiddenObjectClickLimits limits)
        {
            limits.Resolve(Id);
            _clickLimits=limits;
        }
        public string Id => _id;
        public string Title => _title;
        public HiddenObjectCatalog Catalog => _catalog;
        public IReadOnlyList<string> Pool => _pool;
        public IReadOnlyList<HiddenObjectTask> Tasks => _tasks;
        public HiddenObjectQueueMode Mode => _mode;
        public int Slots => _slots;
        public float InitialSeconds => _initialSeconds;
        public float MisclickPenalty => _misclickPenalty;
        public float Redundancy => _redundancy;
        public int TotalInstances => _totalInstances;
        public Rect Region => _region;
        public Vector2 Density => _density;
        public float Spacing => _spacing;
        public int Seed => _seed;
        public int Hints => _hints;
        public int TimeProps => _timeProps;
        public int Clears => _clears;
        public float ExtraSeconds => _extraSeconds;
        public int ClearCount => _clearCount;
        public float Sensitivity => _sensitivity;
        public float Damping => _damping;
        public bool Tutorial => _tutorial;
        #endregion
        #region 外部方法
        public void Configure(string id, string title, HiddenObjectCatalog catalog, string[] pool, HiddenObjectTask[] tasks,
            HiddenObjectQueueMode mode, int slots, int total, Rect region, int seed, bool tutorial = false)
        { _id = id; _title = title; _catalog = catalog; _pool = pool; _tasks = tasks; _mode = mode; _slots = slots;
            _totalInstances = total; _region = region; _seed = seed; _tutorial = tutorial; }
        public void ConfigureDifficulty(HiddenObjectDifficulty difficulty) { _schema=4; _difficulty=difficulty; }
        public void ConfigureAdaptive(HiddenObjectDifficulty difficulty,HiddenObjectScrollMode mode=HiddenObjectScrollMode.Horizontal)
        {_schema=5;_layoutMode=HiddenObjectLayoutMode.AdaptiveLegacy;_difficulty=difficulty;_scrollMode=mode;_adaptive??=new();_playableWindow=new();_playableWindow.Configure(HiddenObjectWindowSource.SafeAreaInsets,new Vector4(0,0,.15f,.15f));_sensitivity=1;_damping=5;}
        public void ConfigureScroll(HiddenObjectScrollMode mode,float bothWorldHeight=6.875f)
        {_schema=4;_scrollMode=mode;_viewport??=new();_viewport.ConfigureFixedWorldHeight(bothWorldHeight);}
        public void ConfigureRotationPolicy(HiddenObjectRotationDifficultyPolicy policy)=>_rotationDifficultyPolicy=policy;
        public void ConfigureViewport(float aspect,Vector2 logical,float heightFraction,string source)
        {_viewport??=new HiddenObjectViewportSettings();_viewport.Configure(aspect,logical,heightFraction,source);}
        #endregion
    }
}
