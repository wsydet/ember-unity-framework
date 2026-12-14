using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ember.Basic
{
    // ============================================================
    // 日志标签常量（两级分层：父标签.子标签）
    // ============================================================

    /// <summary>
    /// 日志标签常量表 —— 两级分层（Parent.Child）。
    /// 父标签可一键关闭所有子标签，子标签也可单独开关。
    /// 用法：<c>EmberDebug.Log(LogTags.CoreEventBus, "msg");</c>
    /// </summary>
    public static class LogTags
    {
        // 父标签
        public const string EmberBasic    = nameof(EmberBasic);
        public const string EmberCore     = nameof(EmberCore);
        public const string EmberResource = nameof(EmberResource);
        public const string EmberUI       = nameof(EmberUI);
        public const string EmberScene    = nameof(EmberScene);
        public const string EmberAudio    = nameof(EmberAudio);
        public const string EmberInput     = nameof(EmberInput);
        public const string EmberExtension = nameof(EmberExtension);
        public const string Game      = nameof(Game);

        // Basic 子标签
        public const string BasicCrypto      = EmberBasic + ".Crypto";
        public const string BasicPerformance  = EmberBasic + ".Performance";
        public const string BasicAppQuit      = EmberBasic + ".AppQuit";

        // Core 子标签
        public const string CoreEventBus      = EmberCore + ".EventBus";
        public const string CoreServiceLocator = EmberCore + ".ServiceLocator";
        public const string CoreSingleton      = EmberCore + ".Singleton";
        public const string CoreObjectPool     = EmberCore + ".ObjectPool";
        public const string CoreManagerCollector = EmberCore + ".ManagerCollector";
        public const string CoreModuleCollector = EmberCore + ".ModuleCollector";
        public const string CoreUpdateManager  = EmberCore + ".UpdateManager";
        public const string CoreStateMachine   = EmberCore + ".StateMachine";
        public const string CoreGameLauncher   = EmberCore + ".GameLauncher";
        public const string CoreQuitCurtain    = EmberCore + ".QuitCurtain";
        public const string CoreCameraManager  = EmberCore + ".CameraManager";
        public const string CoreTimeManager    = EmberCore + ".TimeManager";
        public const string CoreTimer          = EmberCore + ".Timer";
        public const string CoreEditor         = EmberCore + ".Editor";

        // Resource 子标签
        public const string ResourceManager = EmberResource + ".Manager";
        public const string ResourceProvider = EmberResource + ".Provider";

        // UI 子标签
        public const string UIManager = EmberUI + ".Manager";

        // Scene 子标签
        public const string SceneManager = EmberScene + ".Manager";

        // Audio 子标签
        public const string AudioManager = EmberAudio + ".Manager";

        // Input 子标签
        public const string InputManager = EmberInput + ".Manager";

        // Extension 子标签
        public const string ExtensionJsonUtils = EmberExtension + ".JsonUtils";
        public const string ExtensionCacheLRU  = EmberExtension + ".CacheLRU";

        /// <summary>所有预定义标签的集合，用于编辑器判断是否锁住</summary>
        public static readonly HashSet<string> All = new()
        {
            // 父标签
            EmberBasic, EmberCore, EmberResource, EmberUI, EmberScene, EmberAudio, EmberInput, EmberExtension, Game,
            // Basic 子
            BasicCrypto, BasicPerformance, BasicAppQuit,
            // Core 子
            CoreEventBus, CoreServiceLocator, CoreSingleton, CoreObjectPool,
            CoreManagerCollector, CoreModuleCollector, CoreUpdateManager, CoreStateMachine, CoreGameLauncher, CoreQuitCurtain, CoreCameraManager, CoreTimeManager, CoreTimer, CoreEditor,
            // Extension 子
            ExtensionJsonUtils, ExtensionCacheLRU,
            // 其他子
            ResourceManager, ResourceProvider, UIManager, SceneManager, AudioManager, InputManager,
        };

        /// <summary>获取父标签名（无父级返回 null）</summary>
        public static string GetParent(string tag)
        {
            int dot = tag.LastIndexOf('.');
            return dot > 0 ? tag[..dot] : null;
        }
    }

    // ============================================================
    // 标签颜色（子标签继承父级颜色）
    // ============================================================

    /// <summary>
    /// 预定义标签的专属颜色。子标签继承父标签颜色。
    /// </summary>
    public static class LogTagColors
    {
        public static readonly Color Basic    = new(0.55f, 0.75f, 0.90f); // 天蓝
        public static readonly Color Core     = new(0.25f, 0.85f, 0.40f); // 绿色
        public static readonly Color Resource = new(0.42f, 0.65f, 0.85f); // 蓝色
        public static readonly Color UI       = new(0.90f, 0.55f, 0.30f); // 橙色
        public static readonly Color Scene    = new(0.65f, 0.50f, 0.85f); // 紫色
        public static readonly Color Audio    = new(0.90f, 0.75f, 0.25f); // 金色
        public static readonly Color Input     = new(0.45f, 0.80f, 0.80f); // 青色
        public static readonly Color Extension = new(0.78f, 0.62f, 0.45f); // 铜色
        public static readonly Color Game      = new(0.80f, 0.40f, 0.60f); // 粉色

        /// <summary>
        /// 获取标签的预定义颜色。
        /// 先精确匹配，没有则查父级，都没有返回 null。
        /// </summary>
        public static Color? GetColor(string tag)
        {
            if (TryGetExact(tag, out var color))
                return color;

            var parent = LogTags.GetParent(tag);
            if (parent != null)
                return GetColor(parent);

            return null;
        }

        /// <summary>检查是否为预定义标签（含子标签）</summary>
        public static bool IsPredefined(string tag)
        {
            return LogTags.All.Contains(tag) || LogTags.All.Contains(LogTags.GetParent(tag) ?? "");
        }

        private static bool TryGetExact(string tag, out Color color)
        {
            color = tag switch
            {
                nameof(LogTags.EmberBasic)    => Basic,
                nameof(LogTags.EmberCore)     => Core,
                nameof(LogTags.EmberResource) => Resource,
                nameof(LogTags.EmberUI)       => UI,
                nameof(LogTags.EmberScene)    => Scene,
                nameof(LogTags.EmberAudio)    => Audio,
                nameof(LogTags.EmberInput)     => Input,
                nameof(LogTags.EmberExtension) => Extension,
                nameof(LogTags.Game)      => Game,
                _                         => default
            };
            return color != default;
        }
    }

    // ============================================================
    // 消息级别颜色
    // ============================================================

    /// <summary>控制台类别颜色，同时用于符号和正文。</summary>
    public static class LogColors
    {
        public static string Info      = "#DDDDDD";
        public static string Init      = "#A7F57A";
        public static string Success   = "#50E3A4";
        public static string Flow      = "#64B5FF";
        public static string State     = "#56DCE8";
        public static string Event     = "#BE95FF";
        public static string Data      = "#E6B980";
        public static string Resource  = "#91BFFF";
        public static string Cleanup   = "#999999";
        public static string Shutdown  = "#FC6BA7";
        public static string Warning   = "#FFD166";
        public static string Error     = "#FF6868";
        public static string Exception = "#FF4545";
        public static string FileInfo  = "#888888";
    }

    /// <summary>控制台前缀。由 EmberDebug 统一添加分隔空格。</summary>
    public static class LogIcons
    {
        public const string Info      = "●";
        public const string Init      = "▲";
        public const string Success   = "✔";
        public const string Flow      = "▶";
        public const string State     = "⇄";
        // 用文本样式选择符避免 Unity 将闪电和警告渲染为固定颜色的 Emoji。
        public const string Event     = "⚡\uFE0E";
        public const string Data      = "◆";
        public const string Resource  = "▣";
        public const string Cleanup   = "▽";
        public const string Shutdown  = "■";
        public const string Warning   = "⚠\uFE0E";
        public const string Error     = "✖";
        public const string Exception = "‼";
    }
}
