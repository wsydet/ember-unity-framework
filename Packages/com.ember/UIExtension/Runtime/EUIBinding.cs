// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;

using Ember.UI;

using Sirenix.OdinInspector;
using Sirenix.Utilities;

using UnityEngine;

namespace Ember.UIExtension
{
    /// <summary>
    /// EUI 预制体角色。Page 由 EUIManager 管理；Item 必须由宿主页面或业务模块创建和持有。
    /// </summary>
    public enum EUIBindingRole
    {
        [LabelText("Item（宿主持有）")]
        Item = 0,

        [LabelText("Page（页面栈管理）")]
        Page = 1,
    }

    /// <summary>
    /// UI 页面旧版标记。仅用于读取 v0.9.x 及更早版本的 EUIBinding 序列化数据。
    /// 新配置统一使用互斥的 <see cref="PageType"/>。
    /// </summary>
    [Flags]
    public enum PageFlags
    {
        None = 0,
        MainPage = 1 << 0,
        Popup = 1 << 1,
        TopMost = 1 << 2,
        SubPage = 1 << 3,
        FreePage = 1 << 4,
        Background = 1 << 5,

        /// <summary>
        /// 全屏弹窗（仅与 Popup 组合有意义）：完全遮盖下层页面，
        /// 打开时下层推裁剪面远端；普通弹窗不隐藏下层（下层保持渲染，靠遮罩拦截交互）。
        /// </summary>
        FullScreen = 1 << 6,
    }

    /// <summary>
    /// UI 控件绑定组件 —— 挂载到 UI 预制体根节点上，记录每个子控件的名称、类型和 GameObject 引用。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    [AddComponentMenu("EUI/EUIBinding")]
    public class EUIBinding : MonoBehaviour, ISerializationCallbackReceiver, IEUITransitionHost
    {
        #region 嵌套类型

        /// <summary>
        /// 代码生成路径模式：框架 (Framework) 或业务 (Business)。
        /// </summary>
        public enum CodePathMode
        {
            Framework = 0,
            Business = 1,
        }

        /// <summary>普通 UI 的单一过渡驱动方式。方块过渡使用独立开关，不属于本枚举。</summary>
        public enum RegularTransitionMode
        {
            [LabelText("无")]
            None = 0,

            [LabelText("预设渐入渐出")]
            PresetFade = 1,

            [LabelText("Animator 动画")]
            Animator = 2,

            [LabelText("自定义代码")]
            CustomCode = 3,
        }

        public enum WidgetTypes
        {
            Component   = 0,
            Text        = 1,
            Toggle      = 2,
            Button      = 3,
            ProgressBar = 4,
            Image       = 5,
            UIContainer = 6,
            UILogic     = 7,
            InputField  = 8,
            ToggleGroup = 9,
            ScrollRect  = 10,
            RawImage    = 11,
            Canvas      = 12,
            TabLoader   = 13,
            CanvasGroup = 14,
            // 新加类型一定要写在这行上面
            End,
            Extension = 65535,
        }

        [Serializable]
        public struct BindingEntry
        {
            [LabelText("变量名")]
            public string Name;

            [LabelText("节点")]
            public GameObject GameObject;

            [LabelText("类型")]
            public WidgetTypes Type;

            [LabelText("类名")]
            public string ClassName;

            /// <summary>框架子组件标记：框架模式生成时自动置位；清除/重收集操作跳过该条目（用户无法清除框架子组件）。</summary>
            [HideInInspector]
            public bool IsFramework;
        }

        #endregion

        // --------------------------------------------------------

        #region 内部参数

        private const string GROUP = "EUI Binding";

        #endregion

        // --------------------------------------------------------

        #region 编辑器面板参数

        [PropertyOrder(-110)]
        [FoldoutGroup("$GROUP", Expanded = true)]
        [BoxGroup("$GROUP/UI 信息", ShowLabel = false)]
        [SerializeField, LabelText("UI 用途"), TextArea(2, 4)]
        [Tooltip("用中文说明这个 UI 的用途，例如：游戏模式主UI。保存 Prefab 后显示在 UI 开发中心，也可以按用途筛选；不影响类名和代码生成。")]
        private string uiDescription;

        [PropertyOrder(-109)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/UI 信息")]
        [SerializeField, ReadOnly, LabelText("禁止删除")]
        [ShowIf("@deletionProtected")]
        [Tooltip("受保护的基础 UI，UI 开发中心及其删除服务均禁止删除；不提供面板解锁入口。")]
        private bool deletionProtected;

        // ═══════════════════════════════════════
        // P1: 模板
        // ═══════════════════════════════════════

        // (editor-only, see #if UNITY_EDITOR below)

        // ═══════════════════════════════════════
        // P2: 继承
        // ═══════════════════════════════════════

        [PropertyOrder(-90)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/继承")]
        [SerializeField, HideInInspector]
        private string baseBindingUUID;

        // ═══════════════════════════════════════
        // P3: 输出设置
        // ═══════════════════════════════════════

        [PropertyOrder(-80)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置", ShowLabel = false)]
        [Title("输出设置")]
        [SerializeField, LabelText("生成模式")]
        [Tooltip("用户（默认）：生成到业务层，整文件可自由修改。框架：同样生成到业务层，但 .cs 含 [EmberManaged] 管理块与块外 XxxUser 用户钩子；仅框架开发仓库（embedded）可见。")]
        [ValueDropdown("GetCodePathModeOptions")]
        private CodePathMode codePathMode;

        [FoldoutGroup("$GROUP"), BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("资源交付职责")]
        private Ember.Resource.EmberArtDelivery delivery;
        [FoldoutGroup("$GROUP"), BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("交付归属模板")]
        private string deliveryOwner;
        [FoldoutGroup("$GROUP"), BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("示例用途组")]
        private string deliveryGroup;

#if UNITY_EDITOR
        [PropertyOrder(-79)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [ShowInInspector, ReadOnly, LabelText("输出根目录")]
        [Tooltip("统一生成到业务层根目录（在 Project Settings 中配置）")]
        private string CodeRootPath => OnGetCodeRootPath?.Invoke(codePathMode) ?? "（未配置）";
#endif

        [PropertyOrder(-78)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("输出子目录")]
        [Tooltip("相对于根目录的子目录，如 MainMenu 或 Battle/UI")]
        private string classPath;

        [PropertyOrder(-77)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("类名")]
        [Tooltip("生成的 partial class 名称，如 UIMainMenu")]
        [Required("请输入类名（如 UIMainMenu）")]
        private string className;

        [PropertyOrder(-77)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("预制体名")]
        [Tooltip("生成的 .prefab 文件名。留空则使用类名。")]
        [ShowIf("@!noCodeGen")]
        private string prefabName;

        [PropertyOrder(-77)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("不生成代码到文件")]
        [Tooltip("勾选后代码只复制到剪贴板，不写入文件")]
        private bool noCodeGen;

        [PropertyOrder(-76)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [SerializeField, LabelText("生成自定义参数")]
        [Tooltip("勾选后生成 {类名}Settings.cs 模板文件，用于定义页面专属的可视化参数")]
        [ShowIf("@!noCodeGen")]
        private bool generateCustomSettings;

        // ═══════════════════════════════════════
        // P4: 页面配置（含自身控件）
        // ═══════════════════════════════════════

        [SerializeField, HideInInspector]
        private bool isPage;

        [PropertyOrder(-70)]
        [FoldoutGroup("$GROUP", Expanded = true)]
        [BoxGroup("$GROUP/页面配置", ShowLabel = false)]
        [Title("UI 角色")]
        [ShowInInspector, LabelText("角色")]
        [Tooltip("Page 进入页面栈并生成 EUIPageDef；Item 只能由宿主页或业务模块创建和持有。")]
        [ShowIf("@!noCodeGen")]
        private EUIBindingRole InspectorRole
        {
            get => isPage ? EUIBindingRole.Page : EUIBindingRole.Item;
            set => isPage = value == EUIBindingRole.Page;
        }

        [PropertyOrder(-69)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [SerializeField, LabelText("页面名称")]
        [Tooltip("EUIPageDef 常量名，如 MainMenu、Settings")]
        [ShowIf("@isPage && !noCodeGen"), Required("请输入页面名称")]
        private string pageName;

        [PropertyOrder(-68)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [SerializeField, LabelText("页面类型")]
        [Tooltip("页面行为类型，所有选项互斥。全屏弹窗会沿用 Popup 栈并隐藏下层页面。")]
        [ShowIf("@isPage && !noCodeGen")]
        [ValueDropdown("GetPageTypeOptions")]
        [OnValueChanged("OnPageTypeChanged")]
        [InfoBox("检测到旧 PageFlags 的非法组合，请重新选择唯一的页面类型。", InfoMessageType.Error, "HasInvalidLegacyPageFlags")]
        private PageType pageType = PageType.MainPage;

        [PropertyOrder(-67.95f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [SerializeField, LabelText("FreePage 渲染层级")]
        [Tooltip("数值越大越靠前。点击生成代码后，该值会写入 EUIPageDef 的 freePageSortingOrder 参数。")]
        [InfoBox("请为 FreePage 填写渲染层级；生成代码时会自动写入页面定义。数值越大越靠前。")]
        [ShowIf("@isPage && !noCodeGen && IsFreePage")]
        private int fixedSortingOrder = 30000;

        [SerializeField, HideInInspector]
        private PageFlags pageFlags;

        [PropertyOrder(-67.9f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [SerializeField, LabelText("使用 UIUpdate")]
        [Tooltip("勾选后生成 NeedUpdate、OnUpdate 和 OnUpdateUser。取消勾选并重新生成时同步移除默认空钩子；若钩子含用户代码则先确认。")]
        [ShowIf("@isPage && !noCodeGen")]
        private bool useUIUpdate;

        // -- 遮罩设置（仅弹窗显示，每弹窗独立配置，解决多弹窗遮罩叠加变黑） --

        [PropertyOrder(-67.5f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/遮罩设置")]
        [SerializeField, LabelText("创建遮罩")]
        [Tooltip("打开本弹窗时是否创建半透明遮罩（拦截下层点击）。关闭则本弹窗无遮罩。")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private bool useMask = true;

        [PropertyOrder(-67.5f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/遮罩设置")]
        [SerializeField, LabelText("遮罩颜色")]
        [Tooltip("本弹窗专属遮罩颜色（上层弹窗可设透明，避免与次级弹窗遮罩叠加变黑）。")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private Color maskColor = new Color(0f, 0f, 0f, 0.5f);

        [SerializeField, LabelText("遮罩效果"), FoldoutGroup("$GROUP"), BoxGroup("$GROUP/遮罩设置")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private EUIMaskEffect maskEffect = EUIMaskEffect.Inherit;
        [SerializeField, LabelText("覆盖遮罩染色"), FoldoutGroup("$GROUP"), BoxGroup("$GROUP/遮罩设置")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private bool overrideMaskTint;
        [SerializeField, LabelText("背景质量覆盖"), FoldoutGroup("$GROUP"), BoxGroup("$GROUP/遮罩设置")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private EUIBackdropSettings backdropSettingsOverride;
        [SerializeField, HideInInspector] private int backdropSchema;

        [PropertyOrder(-67.5f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/遮罩设置")]
        [SerializeField, LabelText("点击遮罩关闭")]
        [Tooltip("点击遮罩是否关闭本弹窗。Framework 模式的附加行为写在 OnClickMaskUser；Business 模式仍可直接 override OnClickMask。")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private bool clickMaskToClose = true;

        [PropertyOrder(-67.4f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/遮罩设置")]
        [SerializeField, LabelText("生成遮罩创建覆写")]
        [Tooltip("勾选后生成 AutoCreateClickableMask 覆写，供代码编写条件式遮罩逻辑。普通开关遮罩请直接使用上方「创建遮罩」。")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private bool generateAutoCreateClickableMaskOverride;

        [PropertyOrder(-67.3f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/遮罩设置")]
        [SerializeField, LabelText("生成遮罩点击钩子")]
        [Tooltip("勾选后生成 OnClickMask 覆写。Framework 模式下覆写位于框架块，自定义逻辑写在块外 OnClickMaskUser 钩子。")]
        [ShowIf("@isPage && !noCodeGen && IsPopupPage")]
        private bool generateOnClickMaskOverride;

        // 保留原有 bool 序列化字段，确保旧 prefab 无需数据迁移。
        // Inspector 通过 RegularTransition 统一编辑，普通 UI 始终只有一个过渡负责人。
        [SerializeField, HideInInspector]
        private bool usePresetFade = true;

        [PropertyOrder(-1f)]
        [FoldoutGroup("过渡动画")]
        [SerializeField, LabelText("使用受控过渡")]
        [Tooltip("直接指定页面持幕时使用方块或自定义受控组件。按情况播放时由映射指定主效果。普通页面动画需实现 IEUITransitionHandler。")]
        [ShowIf("@isPage && !noCodeGen && HasTransitionBlock")]
        [OnValueChanged("OnTransitionBlockChanged")]
        private bool useTransitionBlock;

        [FoldoutGroup("转场宿主"), ShowIf("isPage")]
        [SerializeField, LabelText("效果挂点"), Tooltip("留空时挂到页面根。挂点应全屏且独立于旧效果和背景。")]
        private RectTransform _transitionRoot;

        [FoldoutGroup("转场宿主"), ShowIf("isPage")]
        [SerializeField, LabelText("背景节点"), Tooltip("仅登记受转场管理的独立背景，透明方案会暂时隐藏它。")]
        private GameObject _transitionBackground;

        [FoldoutGroup("转场宿主"), ShowIf("isPage")]
        [SerializeField, LabelText("组件槽"), Tooltip("每个槽填写唯一标识及独立子节点上的受控组件。")]
        private EUITransitionSlot[] _transitionSlots = Array.Empty<EUITransitionSlot>();

        [SerializeField, HideInInspector]
        private bool useAnimator;

        [SerializeField, HideInInspector]
        private bool useCustomTransition;

        [PropertyOrder(0)]
        [FoldoutGroup("过渡动画")]
        [ShowInInspector, LabelText("普通过渡模式")]
        [Tooltip("普通 UI 四选一：无 / 预设渐入渐出 / Animator / 自定义代码。不再隐式串联多种动画。")]
        [ShowIf("@isPage && !noCodeGen && !useTransitionBlock")]
        private RegularTransitionMode RegularTransition
        {
            get
            {
                if (useCustomTransition) return RegularTransitionMode.CustomCode;
                if (useAnimator) return RegularTransitionMode.Animator;
                if (usePresetFade) return RegularTransitionMode.PresetFade;
                return RegularTransitionMode.None;
            }
            set
            {
                useTransitionBlock = false;
                usePresetFade = value == RegularTransitionMode.PresetFade;
                useAnimator = value == RegularTransitionMode.Animator;
                useCustomTransition = value == RegularTransitionMode.CustomCode;
                CheckCustomTransitionMethods();
            }
        }

        [PropertyOrder(1)]
        [FoldoutGroup("过渡动画")]
        [SerializeField, LabelText("进入时长 (秒)")]
        [ShowIf("@isPage && usePresetFade && !useTransitionBlock && !noCodeGen")]
        private float fadeInTime = 0.3f;

        [PropertyOrder(2)]
        [FoldoutGroup("过渡动画")]
        [SerializeField, LabelText("退出时长 (秒)")]
        [ShowIf("@isPage && usePresetFade && !useTransitionBlock && !noCodeGen")]
        private float fadeOutTime = 0.2f;

        [PropertyOrder(3)]
        [FoldoutGroup("过渡动画")]
        [ShowInInspector, LabelText("使用自定义阶段")]
        [Tooltip("在主效果遮入后、揭开前执行 Loading 现有的 OnCustomEnter / OnCustomExit 阶段。")]
        [ShowIf("@isPage && !noCodeGen && useTransitionBlock")]
        [OnValueChanged("CheckCustomTransitionMethods")]
        [InfoBox("已勾选自定义动画，但业务脚本中缺少 OnCustomEnter / OnCustomExit 方法。\n请点击下方的\"重新生成\"按钮添加。", InfoMessageType.Warning, "_needCustomTransitionMethods")]
        private bool UseBlockCustomTransition
        {
            get => useCustomTransition;
            set
            {
                useCustomTransition = value;
                CheckCustomTransitionMethods();
            }
        }

        // -- 自身控件（归入页面配置） --

        [PropertyOrder(-64)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [ValidateInput("ValidateSelfWidgetType", "自身控件类型不能为 UI Logic")]
        [SerializeField, LabelText("自身控件类型")]
        private WidgetTypes selfWidgetType;

        [PropertyOrder(-63)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [SerializeField, LabelText("自身控件类名")]
        [ShowIf("@selfWidgetType == WidgetTypes.Extension")]
        private string selfWidgetClassName;

        /// <summary>
        /// 自定义页面参数。由生成的代码定义具体类型（如 EUILoadingSettings），
        /// 通过 SerializeReference 序列化到预制体上，Odin InlineProperty 内联显示。
        /// 为 null 时不显示自定义折叠框。
        /// </summary>
        [PropertyOrder(10)]
        [FoldoutGroup("$className")]
        [ShowIf("HasCustomSettings")]
        [SerializeField, SerializeReference, InlineProperty, HideLabel]
        private object _pageSettings;

#if UNITY_EDITOR
        [PropertyOrder(-62)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [ShowInInspector, ReadOnly, LabelText("可用控件类型")]
        [ShowIf("@selfWidgetType != WidgetTypes.UILogic")]
        private string AvailableWidgetTypeHint
        {
            get
            {
                var types = OnGetAvailableSelfWidgetTypes?.Invoke(this);
                if (types == null || types.Length == 0) return "（检测中...）";
                return string.Join("、", types);
            }
        }

        [PropertyOrder(-61)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/页面配置")]
        [Button("自动识别类型", ButtonSizes.Small), GUIColor(0.4f, 0.7f, 0.9f)]
        private void AutoDetectSelfWidgetType()
        {
            OnAutoDetectSelfWidgetType?.Invoke(this);
        }
#endif

        // ═══════════════════════════════════════
        // P5: 搜索
        // ═══════════════════════════════════════

        // (editor-only, see #if UNITY_EDITOR below)

        // ═══════════════════════════════════════
        // P6: 控件绑定
        // ═══════════════════════════════════════

        [PropertyOrder(-50)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/绑定列表", ShowLabel = false)]
        [Title("控件绑定")]
        [EUIBindingList]
        [SerializeField, HideLabel]
        private BindingEntry[] bindings = Array.Empty<BindingEntry>();

        // ═══════════════════════════════════════
        // P7: 代码生成
        // ═══════════════════════════════════════

        // (editor-only, see #if UNITY_EDITOR below)

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        /// <summary>自定义页面参数（生成的代码中通过此属性读取）</summary>
        public object PageSettings => _pageSettings;

        public BindingEntry[] Bindings => bindings;
        public WidgetTypes SelfWidgetType => selfWidgetType;
        public string SelfWidgetClassName => selfWidgetClassName;
        public EUIBindingRole Role => isPage ? EUIBindingRole.Page : EUIBindingRole.Item;
        public bool IsPage => isPage;
        public string PageName => pageName;
        public string ClassName => className;
        /// <summary>面向编辑者的 UI 用途说明，与类名及页面标识独立。</summary>
        public string UIDescription => uiDescription ?? string.Empty;
        /// <summary>禁止通过 UI 开发中心及其维护服务删除该 UI。</summary>
        public bool IsDeletionProtected => deletionProtected;
        public string PrefabName => !string.IsNullOrEmpty(prefabName) ? prefabName : ClassName;
        public CodePathMode PathMode => codePathMode;
        public Ember.Resource.EmberArtDelivery Delivery => delivery;
        public string DeliveryOwner => deliveryOwner;
        public string DeliveryGroup => deliveryGroup;
#if UNITY_EDITOR
        public string CodePath => OnGetCodeRootPath?.Invoke(codePathMode);
#endif
        public string ClassPath => classPath;
        public bool NoCodeGeneration => noCodeGen;
        public bool GenerateCustomSettings => generateCustomSettings;
        public PageType PageType => pageType;
        public int FixedSortingOrder => fixedSortingOrder;

        [Obsolete("PageFlags 已废弃，请改用互斥的 PageType。")]
        public PageFlags PageFlags => PageTypeToLegacyFlags(pageType);
        public bool UseUIUpdate => useUIUpdate;
        public bool GenerateAutoCreateClickableMaskOverride => generateAutoCreateClickableMaskOverride;
        public bool GenerateOnClickMaskOverride => generateOnClickMaskOverride;
        public bool UsePresetFade => usePresetFade;
        public bool UseTransitionBlock => useTransitionBlock;
        public RectTransform TransitionRoot => _transitionRoot;
        public GameObject TransitionBackground => _transitionBackground;
        public EUITransitionSlot[] TransitionSlots => _transitionSlots;
        public bool UseAnimator => useAnimator;
        public bool UseCustomTransition => useCustomTransition;
        public float FadeInTime => fadeInTime;
        public float FadeOutTime => fadeOutTime;

        public void OnBeforeSerialize()
        {
        }

        public void OnAfterDeserialize()
        {
            MigrateLegacyPageFlags();
        }

        // Custom 过渡方法缺失警告缓存（非序列化，由 OnValueChanged 和代码生成工具设置）
        private bool _needCustomTransitionMethods;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        /// <summary>
        /// 过渡模式切换时校验业务脚本是否包含 OnCustomEnter/OnCustomExit。
        /// 作为 [OnValueChanged] 回调，仅在 Inspector 中修改 transitionMode 时触发。
        /// </summary>
        private void CheckCustomTransitionMethods()
        {
#if UNITY_EDITOR
            _needCustomTransitionMethods = false;
            if (!useCustomTransition) return;

            var path = OnGetGeneratedPath?.Invoke(this);
            if (string.IsNullOrEmpty(path) || path == "—") return;

            var fullPath = System.IO.Path.GetFullPath(
                System.IO.Path.Combine(Application.dataPath, "..", path));
            if (!System.IO.File.Exists(fullPath)) return;

            var content = System.IO.File.ReadAllText(fullPath);
            _needCustomTransitionMethods = !content.Contains("OnCustomEnter") || !content.Contains("OnCustomExit");
#endif
        }

        /// <summary>
        /// 刷新 Custom 过渡方法状态（由代码生成工具在注入/移除方法后调用）。
        /// </summary>
        public void RefreshCustomTransitionCheck()
        {
            CheckCustomTransitionMethods();
        }

        /// <summary>
        /// 方块过渡是独立特殊通道：只排除普通预设/Animator，
        /// 保留 Loading 已有的自定义阶段。
        /// </summary>
        private void OnTransitionBlockChanged()
        {
            if (useTransitionBlock) { usePresetFade = false; useAnimator = false; }
            CheckCustomTransitionMethods();
        }

        private bool HasTransitionBlock => useTransitionBlock ||
            GetComponentInChildren<IEUIControlledTransitionEffect>(true) != null;

        private bool ValidateSelfWidgetType(WidgetTypes type)
        {
            return type != WidgetTypes.UILogic;
        }

        private bool HasInvalidLegacyPageFlags => pageFlags != PageFlags.None;

        private bool IsPopupPage =>
            pageType == PageType.Popup || pageType == PageType.FullScreenPopup;

        private void MigrateLegacyPageFlags()
        {
            if (pageFlags == PageFlags.None) return;

            var primaryFlags = pageFlags & ~PageFlags.FullScreen;
            bool isFullScreen = (pageFlags & PageFlags.FullScreen) != 0;
            switch (primaryFlags)
            {
                case PageFlags.Background:
                    if (isFullScreen) return;
                    pageType = PageType.Background;
                    break;
                case PageFlags.MainPage:
                    if (isFullScreen) return;
                    pageType = PageType.MainPage;
                    break;
                case PageFlags.Popup:
                    pageType = isFullScreen ? PageType.FullScreenPopup : PageType.Popup;
                    break;
                case PageFlags.TopMost:
                    if (isFullScreen) return;
                    pageType = PageType.TopMost;
                    break;
                case PageFlags.SubPage:
                    if (isFullScreen) return;
                    pageType = PageType.SubPage;
                    break;
                case PageFlags.FreePage:
                    if (isFullScreen) return;
                    pageType = PageType.FreePage;
                    break;
                default:
                    return;
            }

            pageFlags = PageFlags.None;
        }

        private static PageFlags PageTypeToLegacyFlags(PageType type)
        {
            return type switch
            {
                PageType.Background => PageFlags.Background,
                PageType.MainPage => PageFlags.MainPage,
                PageType.Popup => PageFlags.Popup,
                PageType.FullScreenPopup => PageFlags.Popup | PageFlags.FullScreen,
                PageType.TopMost => PageFlags.TopMost,
                PageType.SubPage => PageFlags.SubPage,
                PageType.FreePage => PageFlags.FreePage,
                _ => PageFlags.None,
            };
        }

        /// <summary>是否创建遮罩（数据层开关，与页面逻辑代码层 AutoCreateClickableMask 并存：任一 false 则不创建）。</summary>
        public bool UseMask => useMask;

        /// <summary>本弹窗专属遮罩颜色（注入 EUIPage.MaskColorOverride，缺省回退 EUIManager.PopupMaskColor 全局色）。</summary>
        public Color MaskColor => maskColor;
        public EUIMaskEffect MaskEffect => maskEffect;
        public bool OverrideMaskTint => overrideMaskTint;
        public bool HasExplicitMaskTint => backdropSchema == 0 || overrideMaskTint;
        public EUIBackdropSettings BackdropSettingsOverride => backdropSettingsOverride;
        public int BackdropSchema => backdropSchema;

        /// <summary>点击遮罩是否关闭本弹窗（页面逻辑 override OnClickMask 时优先于本开关）。</summary>
        public bool ClickMaskToClose => clickMaskToClose;

        /// <summary>
        /// 组件添加时自动从 GameObject 名称推断脚本名和页面名。
        /// 移除常见 UI 尾缀（Panel/Page/PopUp 等）作为脚本名，保留原名作为页面名。
        /// </summary>
        private void Reset()
        {
            // 只在首次添加时自动填充（className 为空）
            if (!string.IsNullOrEmpty(className)) return;

            var goName = gameObject.name;

            // 去除常见的 UI 尾缀
            var scriptName = goName;
            string[] suffixes = { "Panel", "Page", "PopUp", "Popup", "Window", "Dialog", "View", "Tab", "Menu", "Screen" };
            foreach (var suffix in suffixes)
            {
                if (scriptName.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase)
                    && scriptName.Length > suffix.Length)
                {
                    scriptName = scriptName.Substring(0, scriptName.Length - suffix.Length);
                    break;
                }
            }

            className = scriptName;
            pageName = goName;
            isPage = true;
            codePathMode = CodePathMode.Business; // 默认用户模式（「框架」选项仅 embedded dev 可见）
        }

        #endregion

        // --------------------------------------------------------

#if UNITY_EDITOR
        #region 编辑器：警告

        public static System.Func<EUIBinding, bool> OnIsOnPrefab;

        private bool NotOnPrefab => !(OnIsOnPrefab?.Invoke(this) ?? true);

        private static ValueDropdownList<PageType> GetPageTypeOptions()
        {
            return new ValueDropdownList<PageType>
            {
                { "背景页 (Background)", PageType.Background },
                { "主页面 (MainPage)", PageType.MainPage },
                { "弹窗 (Popup)", PageType.Popup },
                { "全屏弹窗 (FullScreenPopup)", PageType.FullScreenPopup },
                { "置顶页 (TopMost)", PageType.TopMost },
                { "子页面 (SubPage)", PageType.SubPage },
                { "覆盖层 (Overlay)", PageType.Overlay },
                { "独立页 (FreePage)", PageType.FreePage },
            };
        }

        private void OnPageTypeChanged()
        {
            pageFlags = PageFlags.None;
            if (pageType == PageType.Overlay)
                fixedSortingOrder = 20000;
            else if (pageType == PageType.FreePage)
                fixedSortingOrder = 30000;
        }

        private bool IsFreePage => pageType == PageType.FreePage;

        [PropertyOrder(-110)]
        [FoldoutGroup("$GROUP")]
        [InfoBox("当前 UI 不在预制体上，生成代码时会自动创建预制体到 Prefabs 目录下。", InfoMessageType.Warning, "NotOnPrefab")]

        #endregion

        // --------------------------------------------------------

        #region 编辑器：生成模式（框架/用户）

        /// <summary>是否为框架开发仓库（embedded 安装）——消费端隐藏「框架」生成模式。由 Editor 程序集注册。</summary>
        public static System.Func<bool> OnIsEmbeddedPackage;

        private bool IsEmbeddedPackage => OnIsEmbeddedPackage?.Invoke() ?? false;

        private bool IsFrameworkMode => codePathMode == CodePathMode.Framework;

        private ValueDropdownList<CodePathMode> GetCodePathModeOptions()
        {
            var list = new ValueDropdownList<CodePathMode>();
            if (IsEmbeddedPackage)
                list.Add("框架（Framework，生成 [EmberManaged] 块标记）", CodePathMode.Framework);
            list.Add("用户（User，默认）", CodePathMode.Business);
            return list;
        }

        [PropertyOrder(-79.5f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/输出设置")]
        [ShowIf("IsFrameworkMode")]
        [ShowInInspector, DisplayAsString, HideLabel]
        private string FrameworkModeHint =>
            "框架模式：生成的 .cs 为混合文件——[EmberManaged] Lifecycle 块由框架/面板管理，块外 XxxUser 钩子由用户编写。";

        #endregion

        // --------------------------------------------------------

        #region 编辑器：模板（P1）

        public static System.Action<EUIBinding> OnSaveAsTemplate;
        public static System.Action<EUIBinding> OnLoadTemplate;
        public static System.Action<EUIBinding> OnCopyTemplate;
        public static System.Action<EUIBinding> OnPasteTemplate;
        public static bool HasCopiedTemplate { get; set; }
        private bool HasTemplateCopied => HasCopiedTemplate;

        // 标题占位：Title + DisplayAsString 空行，防止分割线与下方按钮渲染冲突
        [PropertyOrder(-100)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/模板", ShowLabel = false)]
        [Title("模板")]
        [ShowInInspector, DisplayAsString, HideLabel]
        private string _templateTitleDummy => "";

        // 4 按钮同一行
        [PropertyOrder(-100)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/模板")]
        [HorizontalGroup("$GROUP/模板/Buttons")]
        [Button("加载", ButtonSizes.Medium), GUIColor(0.4f, 0.6f, 0.9f)]
        private void LoadTemplate() => OnLoadTemplate?.Invoke(this);

        [PropertyOrder(-100)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/模板")]
        [HorizontalGroup("$GROUP/模板/Buttons")]
        [Button("保存", ButtonSizes.Medium), GUIColor(0.3f, 0.7f, 0.3f)]
        private void SaveAsTemplate() => OnSaveAsTemplate?.Invoke(this);

        [PropertyOrder(-100)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/模板")]
        [HorizontalGroup("$GROUP/模板/Buttons")]
        [Button("复制", ButtonSizes.Medium), GUIColor(0.5f, 0.5f, 0.8f)]
        private void CopyTemplate() => OnCopyTemplate?.Invoke(this);

        [PropertyOrder(-100)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/模板")]
        [HorizontalGroup("$GROUP/模板/Buttons")]
        [Button("粘贴", ButtonSizes.Medium), GUIColor(0.5f, 0.8f, 0.5f)]
        [EnableIf("HasTemplateCopied")]
        private void PasteTemplate()
        {
            if (!HasCopiedTemplate) return;
            OnPasteTemplate?.Invoke(this);
        }

        /// <summary>自动检测自身控件类型回调</summary>
        public static System.Action<EUIBinding> OnAutoDetectSelfWidgetType;

        /// <summary>获取 GO 上可用的组件类型名列表</summary>
        public static System.Func<EUIBinding, string[]> OnGetAvailableSelfWidgetTypes;

        #endregion

        // --------------------------------------------------------

        #region 编辑器：继承（P2）

        public static System.Func<EUIBinding, GameObject> OnGetBasePrefabObject;
        public static System.Action<EUIBinding, GameObject> OnSetBasePrefabObject;
        public static System.Func<string, string> OnGetBaseInfoSummary;
        public static System.Action<EUIBinding> OnAutoFixMissingBindings;
        public static System.Func<EUIBinding, int> OnGetMissingFieldCount;
        public static System.Func<EUIBinding, bool> OnHasInheritanceConflict;

        private bool HasMissingFields => (OnGetMissingFieldCount?.Invoke(this) ?? 0) > 0;
        private bool HasInheritanceConflict => OnHasInheritanceConflict?.Invoke(this) ?? false;

        [PropertyOrder(-89)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/继承", ShowLabel = false)]
        [Title("继承")]
        [InfoBox("Page 和 Item 无法相互继承。请检查基类与当前对象的 UI 角色。", InfoMessageType.Error, "HasInheritanceConflict")]
        [ShowInInspector, LabelText("基类 Prefab")]
        private GameObject BasePrefabObject
        {
            get => OnGetBasePrefabObject?.Invoke(this);
            set => OnSetBasePrefabObject?.Invoke(this, value);
        }

        [PropertyOrder(-88)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/继承")]
        [ShowInInspector, ReadOnly, LabelText("基类信息")]
        [ShowIf("@!string.IsNullOrEmpty(baseBindingUUID)")]
        private string BaseInfoSummary
        {
            get
            {
                if (string.IsNullOrEmpty(baseBindingUUID)) return "（未设置）";
                return OnGetBaseInfoSummary?.Invoke(baseBindingUUID) ?? "...";
            }
        }

        [PropertyOrder(-87)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/继承")]
        [Button("自动添加缺失的绑定", ButtonSizes.Medium), GUIColor(0.9f, 0.6f, 0.2f)]
        [ShowIf("HasMissingFields")]
        private void AutoFixMissingBindings()
        {
            OnAutoFixMissingBindings?.Invoke(this);
        }

        #endregion

        // --------------------------------------------------------

        #region 编辑器：搜索（P5）

        public static string BindingSearchText { get; set; }
        public static GameObject BindingSearchObject { get; set; }

        [PropertyOrder(-60)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/搜索", ShowLabel = false)]
        [Title("搜索绑定")]
        [ShowInInspector, LabelText("按名称")]
        private string SearchText
        {
            get => BindingSearchText;
            set => BindingSearchText = value;
        }

        [PropertyOrder(-59)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/搜索")]
        [ShowInInspector, LabelText("按节点")]
        private GameObject SearchObject
        {
            get => BindingSearchObject;
            set => BindingSearchObject = value;
        }

        [PropertyOrder(-58)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/搜索")]
        [Button("清除搜索条件", ButtonSizes.Small), GUIColor(0.6f, 0.6f, 0.6f)]
        [ShowIf("@!string.IsNullOrEmpty(BindingSearchText) || BindingSearchObject")]
        private void ClearSearch()
        {
            BindingSearchText = string.Empty;
            BindingSearchObject = null;
        }

        #endregion

        // --------------------------------------------------------

        #region 编辑器：扫描子组件

        public static System.Action<EUIBinding> OnScanUnboundChildren;
        public static string ScanUnboundResult { get; set; }

        private bool HasUnboundWarning => !string.IsNullOrEmpty(ScanUnboundResult);
        private string UnboundWarningMessage => ScanUnboundResult;

        [PropertyOrder(-45)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/绑定列表")]
        [Button("扫描子组件", ButtonSizes.Medium), GUIColor(0.9f, 0.7f, 0.2f)]
        private void ScanUnboundChildren() => OnScanUnboundChildren?.Invoke(this);

        [PropertyOrder(-44)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/绑定列表")]
        [InfoBox("$UnboundWarningMessage", InfoMessageType.Warning, "HasUnboundWarning")]
        [ShowInInspector, DisplayAsString, HideLabel, HideIf("@true")]
        private string _scanResultDummy => ScanUnboundResult;

        #endregion

        // --------------------------------------------------------

        #region 编辑器：代码生成（P7）

        /// <summary>根据路径模式获取根目录（由 settings 提供）</summary>
        public static System.Func<CodePathMode, string> OnGetCodeRootPath;

        public static int CodeGenLogicIndex { get; set; }
        public static System.Func<string[]> OnGetLogicNames;
        public static System.Func<EUIBinding, string> OnGetGeneratedPath;
        public static System.Func<EUIBinding, string> OnGetGeneratedPrefabPath;
        public static System.Func<EUIBinding, bool> OnHasGeneratedFile;
        public static System.Func<EUIBinding, UnityEngine.Object> OnGetGeneratedScript;
        public static System.Action<EUIBinding> OnGenerateCode;
        public static System.Action<EUIBinding> OnGenerateToClipboard;
        public static System.Action<EUIBinding> OnAutoCollectBindings;
        public static System.Action<EUIBinding> OnClearAndRecollect;
        public static System.Action<EUIBinding> OnClearAllBindings;
        public static System.Action<EUIBinding> OnCopyGeneratedPath;
        public static System.Action OnOpenCodeGenSettings;

        private bool CanGenerate => OnGenerateCode != null;
        private bool HasGeneratedFile => OnHasGeneratedFile?.Invoke(this) ?? false;

        private string CurrentLogicName
        {
            get
            {
                var names = OnGetLogicNames?.Invoke();
                if (names == null || names.Length == 0) return "（未配置）";
                var idx = CodeGenLogicIndex;
                if (idx < 0 || idx >= names.Length) idx = 0;
                return names[idx];
            }
        }

        [PropertyOrder(-40)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成", ShowLabel = false)]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/TitleRow")]
        [Title("代码生成", bold: true, horizontalLine: true), HideLabel]
        [ShowInInspector, DisplayAsString]
        private string _genTitleDummy => "";

        [PropertyOrder(-40)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/TitleRow", Width = 25)]
        [Button("⚙", ButtonSizes.Small), GUIColor(0.6f, 0.6f, 0.6f)]
        private void OpenSettings() => OnOpenCodeGenSettings?.Invoke();

        // ── noCodeGen 模式 ──

        [PropertyOrder(-39)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@noCodeGen")]
        [Button("生成到剪贴板", ButtonSizes.Large), GUIColor(0.7f, 0.4f, 0.7f)]
        private void GenerateToClipboard()
        {
            OnGenerateToClipboard?.Invoke(this);
        }

        // ── 逻辑实现下拉 ──

        public static System.Action<EUIBinding> OnShowLogicMenu;

        [PropertyOrder(-38)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/LogicRow")]
        [ShowInInspector, DisplayAsString, GUIColor(0.8f, 0.8f, 0.8f)]
        [LabelText("逻辑实现"), LabelWidth(55)]
        private string _logicLabelDummy => "";

        [PropertyOrder(-38)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/LogicRow")]
        [Button("$CurrentLogicButtonLabel", ButtonSizes.Medium), GUIColor(0.8f, 0.8f, 0.8f)]
        private void ShowLogicMenu() => OnShowLogicMenu?.Invoke(this);

        private string CurrentLogicButtonLabel
        {
            get
            {
                var name = CurrentLogicName;
                return string.IsNullOrEmpty(name) ? "选择..." : $"{name} ▾";
            }
        }

        // ── 生成路径 + 复制 ──

        [PropertyOrder(-37)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/PathRow")]
        [ShowInInspector, ReadOnly, LabelText("生成路径")]
        private string GeneratedPath => OnGetGeneratedPath?.Invoke(this) ?? "—";

        [PropertyOrder(-37)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/PathRow", Width = 60)]
        [Button("复制", ButtonSizes.Small), GUIColor(0.5f, 0.5f, 0.5f)]
        private void CopyPath() => OnCopyGeneratedPath?.Invoke(this);

        [PropertyOrder(-36.9f)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [ShowInInspector, ReadOnly, LabelText("预制体路径")]
        private string GeneratedPrefabPath => OnGetGeneratedPrefabPath?.Invoke(this) ?? "—";

        // ── 逻辑脚本 ──

        [PropertyOrder(-36)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [ShowInInspector, LabelText("逻辑脚本")]
        [InlineButton("SelectScript", "定位")]
        private UnityEngine.Object GeneratedScript
        {
            get => OnGetGeneratedScript?.Invoke(this);
            set
            {
                // 自动修正：点击选择框时定位到真正的生成脚本
                var script = OnGetGeneratedScript?.Invoke(this);
                if (script) { UnityEditor.Selection.activeObject = script; }
            }
        }

        private void SelectScript()
        {
            var script = OnGetGeneratedScript?.Invoke(this);
            if (script) { UnityEditor.Selection.activeObject = script; }
        }

        // ── 操作按钮行 ──

        [PropertyOrder(-35)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/ActionRow")]
        [Button("自动收集子控件", ButtonSizes.Medium), GUIColor(0.4f, 0.7f, 0.9f)]
        private void AutoCollectBindings() => OnAutoCollectBindings?.Invoke(this);

        [PropertyOrder(-35)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/ActionRow")]
        [Button("清除并重新收集", ButtonSizes.Medium), GUIColor(0.7f, 0.5f, 0.3f)]
        private void ClearAndRecollect() => OnClearAndRecollect?.Invoke(this);

        [PropertyOrder(-35)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen")]
        [HorizontalGroup("$GROUP/代码生成/ActionRow")]
        [Button("清除用户绑定", ButtonSizes.Medium), GUIColor(0.8f, 0.3f, 0.3f)]
        private void ClearUserBindings() => OnClearAllBindings?.Invoke(this);

        // ── 生成代码按钮 ──

        [PropertyOrder(-34)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen && !HasGeneratedFile")]
        [Button("生成代码", ButtonSizes.Large), GUIColor(0.2f, 0.7f, 0.2f)]
        [EnableIf("CanGenerate")]
        private void GenerateCode() => OnGenerateCode?.Invoke(this);

        [PropertyOrder(-34)]
        [FoldoutGroup("$GROUP")]
        [BoxGroup("$GROUP/代码生成")]
        [ShowIf("@!noCodeGen && HasGeneratedFile")]
        [Button("重新生成", ButtonSizes.Large), GUIColor(0.9f, 0.6f, 0.2f)]
        [EnableIf("CanGenerate")]
        private void RegenerateCode() => OnGenerateCode?.Invoke(this);

        #endregion

        // --------------------------------------------------------

        #region 编辑器：自定义参数

        /// <summary>根据 className 创建自定义 settings 实例的回调</summary>
        public static System.Func<string, object> OnCreateCustomSettings;

        private bool HasCustomSettings =>
            _pageSettings != null && _pageSettings.GetType().Name == $"{ClassName}Settings";

        #endregion
#endif
    }
}
