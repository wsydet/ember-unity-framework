using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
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
