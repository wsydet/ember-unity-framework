// Copyright (c) 2026 Ember Unity Framework. All rights reserved.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;

namespace Ember.Core.Editor
{
    // 只兼容已经部署的旧版模板。业务回调来自当前项目，不引用其程序集或写回 Assets。
    public static partial class EmberConditionalMenu
    {
        #region 内部参数
        private const string NOVEL = "Ember/视觉小说/";
        private const string GUIDE = "Ember/引导/引导编辑器";
        internal const string CHECK_BINDINGS = "Ember/UI 工具/检查 UI 多语言 Key（不改动）";
        internal const string RELOAD_PREVIEW = "Ember/UI 工具/刷新 TMPEx 多语言显示";
        private static readonly Dictionary<string, (string source, Action execute, Func<bool> visible)> Supplements = new();
        private const string NARRATIVE = "Game.Narrative.Editor.";
        private const string UI = "Game.UI.Editor.";
        private static readonly Dictionary<string, (string type, string assembly, string root, int priority)> StaticRoutes = new()
        {
            ["Ember/存档/查看存储目录"] = ("Game.Module.Editor.PlayerDataSaveTools", "Game.Module.Editor", "Ember/数据工具", 63),
            ["Ember/存档/选择存储配置"] = ("Game.Module.Editor.PlayerDataSaveTools", "Game.Module.Editor", "Ember/数据工具", 63),
            ["Ember/UI/打开公共UI示例场景"] = (UI + "EUISampleSceneAccess", "Game.UIFoundation.Editor", "Ember/UI 工具", 61),
            [NOVEL + "创建日程与子流程示例"] = (NARRATIVE + "NovelFlowExample", "Game.Narrative.Editor", null, 1000),
            [NOVEL + "导出皮肤可覆盖图片清单"] = (UI + "NovelSkinImageCatalog", "Game.UI.Editor", null, 1000),
            [NOVEL + "UI 皮肤编辑器"] = (UI + "NovelUISkinWindow", "Game.UI.Editor", null, 1000),
            [NOVEL + "检查 UI 多语言 Key（不改动）"] = (UI + "NovelUiTextKeyBinder", "Game.UI.Editor", null, 122),
            [NOVEL + "重刷 TMPEx 多语言显示"] = (UI + "NovelLocalizationEditorPreview", "Game.UI.Editor", null, 123)
        };

        private static readonly (string leaf, string type, string action, string validate)[] NovelCommands =
        {
            ("当前小说", NARRATIVE + "NarrativeLibraryWindow", "Open", null),
            ("图片资源管理", NARRATIVE + "NovelPortraitWindow", "Open", null),
            ("流程编辑与运行观察", NARRATIVE + "NarrativeGraphWindow", "Open", null),
            ("Gameplay 主UI布局", UI + "NovelGameplayLayoutWindow", "Open", "CanOpen"),
            ("从所选入口开始新游戏（Play 主菜单）", NARRATIVE + "NarrativeEntryLauncher", "Start", "CanStart")
        };

        private static readonly HashSet<string> Pending = new();
        private static bool _discovered;
        private static Action _restoreNovel, _restoreGuide;
        private static Func<bool> _novelVisible;
        private static bool _hasLegacyNovel;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static string TemplatePath(string owner, string leaf, EmberProjectSetup.TemplateIdentity identity,
            IReadOnlyList<TemplateInfo> templates)
        {
            if (identity.Id == null || !identity.Ancestors.Contains(owner)) return null;
            foreach (var template in templates)
            {
                if (template.id != identity.Id) continue;
                string root = template.displayName;
                if (string.IsNullOrWhiteSpace(root) || root.Contains("/") || root == "Ember") return null;
                return root + "/" + leaf;
            }
            return null;
        }

        private static Func<string> Destination(string owner, string path)
        {
            string leaf = path.Substring(path.LastIndexOf('/') + 1);
            return () => EmberProjectSetup.IsTemplateActive(owner)
                ? TemplatePath(owner, leaf, EmberProjectSetup.CurrentIdentity, EmberProjectSetup.CachedTemplates)
                : null;
        }

        internal static Func<string> Route(string path, Type origin, ref int priority)
        {
            // 无捕获 lambda 在编译器生成的嵌套类中。
            while (origin?.DeclaringType != null) origin = origin.DeclaringType;
            switch (path, origin?.FullName, origin?.Assembly.GetName().Name)
            {
                case ("Ember/UI/柔光玻璃制作", UI + "SoftGlassUIAuthoringWindow", "Game.UIFoundation.Editor"):
                    priority = 61;
                    return () => "Ember/UI 工具/柔光玻璃制作";
                case ("Ember/HiddenObject/寻物制作中心", "Game.HiddenObject.Editor.HiddenObjectAuthoringWindow", "Game.HiddenObject.Editor"):
                    return Destination("hidden-object", path);
                case ("Ember/LaneDefense/塔防开发工具", "Game.LaneDefense.Editor.LaneDefenseMenus", "Game.LaneDefense.Editor"):
                    return Destination("lane-defense-2d", path);
                case ("Ember/Player/玩家开发工具", "Game.Player.Editor.PlayerEditorAccess", "Game.Player.Editor"):
                case ("Ember/Level/2D 关卡制作工作台", "Game.State.Editor.PlatformerLevelAuthoringAdapter", "Assembly-CSharp-Editor"):
                    return Destination("platformer-2d", path);
                case ("Ember/Player/玩家开发工具", "Game.Player.Editor.PlayerDevelopmentWindow", "Game.Player.Editor"):
                case ("Ember/Player/创建俯视起点", "Game.Player.Editor.PlayerStarterAssets", "Game.Player.Editor"):
                case ("Ember/Level/俯视关卡工作台", "Game.LevelAuthoring.Editor.TopdownLevelAdapter", "Game.LevelAuthoring.Editor"):
                    return Destination("topdown-2d", path);
                default:
                    return () => path;
            }
        }

        private static void DiscoverLegacyMenus()
        {
            if (!_discovered)
            {
                _discovered = true;
                Pending.Add(GUIDE);
                foreach (var command in NovelCommands) Pending.Add(NOVEL + command.leaf);
                var attributes = new Dictionary<string, List<(MethodInfo method, bool validate)>>();
                foreach (var method in TypeCache.GetMethodsWithAttribute<MenuItem>())
                {
                    foreach (var attribute in method.GetCustomAttributes<MenuItem>(false))
                    {
                        string path = attribute.menuItem;
                        Pending.Remove(path); // 静态来源不能当作旧版动态注册。
                        if (!StaticRoutes.ContainsKey(path)) continue;
                        if (!attributes.TryGetValue(path, out var list)) attributes[path] = list = new();
                        list.Add((method, attribute.validate));
                    }
                }
                foreach (var pair in attributes)
                {
                    var route = StaticRoutes[pair.Key];
                    TryMigrate(pair.Key, () =>
                    {
                        var (execute, enabled) = Bind(pair.Value, route.type, route.assembly);
                        if (route.root == null) _hasLegacyNovel = true;
                        if (route.type == UI + "NovelUiTextKeyBinder" || route.type == UI + "NovelLocalizationEditorPreview")
                        {
                            string common = route.type == UI + "NovelUiTextKeyBinder" ? CHECK_BINDINGS : RELOAD_PREVIEW;
                            var available = NovelVisibility(false);
                            Supplements.Add(common, (pair.Key, execute, () => EmberProjectSetup.IsTemplateActive("visual-novel")
                                && available() && (enabled?.Invoke() ?? true)));
                            return;
                        }
                        var target = route.root + pair.Key.Substring(pair.Key.LastIndexOf('/'));
                        Func<string> destination = route.root == null ? Destination("visual-novel", pair.Key) : () => target;
                        Func<bool> visible = route.root == null ? NovelVisibility(false) : () => true;
                        Track(pair.Key, destination, visible, execute, enabled, route.priority, true);
                    });
                }
                PrepareRecovery();
            }
            foreach (var pair in Supplements)
            {
                if (Exists(pair.Key) && Exists(pair.Value.source)) Delete(pair.Value.source);
            }
            // Unity 可以在 delayCall 之后再次重建静态菜单，清掉注册器刚添加的动态项。
            // 全部缺失时让原注册器自己恢复，已迁移的路径由 Entry.Sync 接管。
            if (_restoreNovel != null && EmberProjectSetup.IsTemplateActive("visual-novel") &&
                _novelVisible() && NovelCommands.All(c => Pending.Contains(NOVEL + c.leaf) &&
                    !Exists(NOVEL + c.leaf) && !Exists("视觉小说/" + c.leaf)))
                Recover(ref _restoreNovel, NOVEL);
            if (_restoreGuide != null && Pending.Contains(GUIDE) && !Exists(GUIDE) &&
                ActiveTemplateRoot != null && !Exists(ActiveTemplateRoot + "/引导编辑器"))
                Recover(ref _restoreGuide, GUIDE);
            if (Pending.Contains(GUIDE) && Exists(GUIDE)) TryMigrate(GUIDE, BindGuide);
            if (!_hasLegacyNovel) return;
            foreach (var command in NovelCommands)
            {
                string path = NOVEL + command.leaf;
                if (!Pending.Contains(path) || !Exists(path)) continue;
                TryMigrate(path, () =>
                {
                    string assembly = command.type.StartsWith(UI, StringComparison.Ordinal) ? "Game.UI.Editor" : "Game.Narrative.Editor";
                    var type = Loaded(command.type, assembly);
                    var execute = Callback<Action>(type, command.action);
                    var enabled = command.validate == null ? null : Callback<Func<bool>>(type, command.validate);
                    var visible = NovelVisibility(command.leaf == "图片资源管理");
                    if (!visible()) throw new InvalidOperationException("未确认旧菜单来源");
                    Track(path, Destination("visual-novel", path), visible, execute, enabled, 1000, true);
                });
            }
        }

        // 新版模板自行订阅相同方法。只在旧版没有订阅时附加一次原菜单回调。
        internal static void InvokeWithSupplement(string path, Action subscribers)
        {
            Supplements.TryGetValue(path, out var supplement);
            InvokeDistinct(subscribers, supplement.execute, supplement.visible);
        }

        internal static void InvokeDistinct(Action subscribers, Action extra, Func<bool> visible)
        {
            subscribers?.Invoke();
            if (extra != null && subscribers?.GetInvocationList().Contains(extra) != true && visible()) extra();
        }

        private static void PrepareRecovery()
        {
            var registrar = Type.GetType(NARRATIVE + "NarrativeEditorAvailability, Game.Narrative.Editor");
            if (registrar != null)
            {
                try
                {
                    _novelVisible = NovelVisibility(false);
                    _restoreNovel = Callback<Action>(registrar, "RefreshMenus");
                }
                catch (Exception ex) { Warn(NOVEL, ex.Message); }
            }
            var guide = Type.GetType("Game.Module.Guide.Editor.GuideEditorMenu, Assembly-CSharp-Editor");
            if (guide == null) return;
            try
            {
                if (guide.GetField("MENU_PATH", FLAGS)?.GetRawConstantValue() as string == GUIDE &&
                    Loaded("Game.Module.Guide.GuideModule", "Assembly-CSharp")
                        .GetCustomAttribute<EmberModuleAttribute>(false)?.Enabled == true)
                    _restoreGuide = Callback<Action>(guide, "RefreshMenu");
            }
            catch (Exception ex) { Warn(GUIDE, ex.Message); }
        }

        private static void Recover(ref Action restore, string path)
        {
            try
            {
                restore();
                if (path == GUIDE ? !Exists(GUIDE) : !Exists(NOVEL + "当前小说") && !Exists("视觉小说/当前小说"))
                    restore = null;
            }
            catch (Exception ex)
            {
                restore = null;
                Warn(path, ex.GetBaseException().Message);
            }
        }

        private static void TryMigrate(string path, Action bind)
        {
            Pending.Remove(path);
            try { bind(); }
            catch (Exception ex) { Warn(path, "保留原入口，无法匹配旧版回调 | " + ex.GetBaseException().Message); }
        }

        internal static (Action, Func<bool>) Bind(List<(MethodInfo method, bool validate)> methods, string type, string assembly)
        {
            if (methods.Any(m => m.method.DeclaringType?.FullName != type ||
                m.method.DeclaringType.Assembly.GetName().Name != assembly || !m.method.IsStatic))
                throw new InvalidOperationException("菜单存在其他声明来源");
            var execute = methods.Single(m => !m.validate).method;
            var validate = methods.SingleOrDefault(m => m.validate).method;
            return ((Action)execute.CreateDelegate(typeof(Action)), (Func<bool>)validate?.CreateDelegate(typeof(Func<bool>)));
        }

        private static Type Loaded(string name, string assembly) =>
            AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == assembly).GetType(name, true);

        private static T Callback<T>(Type type, string name) where T : Delegate =>
            (T)type.GetMethod(name, FLAGS, null, Type.EmptyTypes, null).CreateDelegate(typeof(T));

        private static Func<bool> NovelVisibility(bool moduleOnly)
        {
            var registrar = Loaded(NARRATIVE + "NarrativeEditorAvailability", "Game.Narrative.Editor");
            Callback<Action>(registrar, "RefreshMenus");
            return Callback<Func<bool>>(registrar, moduleOnly ? "get_Enabled" : "get_Visible");
        }

        private static void BindGuide()
        {
            const string prefix = "Game.Module.Guide.";
            var registrar = Loaded(prefix + "Editor.GuideEditorMenu", "Assembly-CSharp-Editor");
            if (registrar.GetField("MENU_PATH", FLAGS)?.GetRawConstantValue() as string != GUIDE)
                throw new InvalidOperationException("引导菜单路径不符");
            Callback<Action>(registrar, "RefreshMenu");
            var module = Loaded(prefix + "GuideModule", "Assembly-CSharp").GetCustomAttribute<EmberModuleAttribute>(false);
            var define = Loaded(prefix + "GuideDefine", "Assembly-CSharp");
            var window = Loaded(prefix + "Editor.GuideEditorWindow", "Assembly-CSharp-Editor");
            var open = window.GetMethod("Open", FLAGS, null, new[] { define }, null);
            if (module?.Enabled != true || open?.ReturnType != typeof(void))
                throw new InvalidOperationException("未确认引导模块或窗口签名");
            Track(GUIDE, Destination("base", GUIDE), () => module.Enabled, () =>
            {
                var selection = Selection.activeObject;
                open.Invoke(null, new object[] { define.IsInstanceOfType(selection) ? selection : null });
            }, null, 1000, true);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>供独立菜单校验器按当前正式身份识别模板根。</summary>
        public static string ActiveTemplateRoot => EmberProjectSetup.IsTemplateActive("base")
            ? EmberProjectSetup.CachedTemplates.Find(t => t.id == EmberProjectSetup.CurrentIdentity.Id)?.displayName
            : null;
        #endregion
    }
}
