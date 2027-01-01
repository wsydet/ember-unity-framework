using System;
using System.Collections.Generic;
using System.Reflection;
using Ember.Basic;

namespace Ember.Core
{
    /// <summary>
    /// 业务模块收集器 —— 反射扫描所有 <see cref="IEmberModule"/> 实现，按 Phase 分组管理生命周期。
    ///
    /// 与 <see cref="EmberManagerCollector"/>（框架管道，启动即初始化）不同，
    /// 本收集器管理的模块由顶层状态机按阶段驱动：
    ///
    /// <code>
    /// // 进入 Init 状态（InitState.OnEnter）
    /// EmberModuleCollector.Instance.InitPhase(ModulePhase.Global);
    ///
    /// // 若项目需要 Main Phase，在对应状态生命周期中显式接线
    /// EmberModuleCollector.Instance.InitPhase(ModulePhase.Main);
    ///
    /// // 游戏退出（GameLauncher.ShutdownFramework）
    /// EmberModuleCollector.Instance.DestroyAll();
    /// </code>
    ///
    /// 生命周期：
    /// - DiscoverModules：构造并登记所有启用模块，但不调用 OnInit
    /// - InitPhase：首次进入 → OnInit；再次进入（热重启）→ ResetModuleData + OnInit
    /// - DestroyPhase：OnDestroy（对象保留，供热重启复用）
    /// - DestroyAll：销毁全部并清空登记表（游戏退出）
    ///
    /// 模块以单例形式存在（继承 <see cref="EmberSingleton{T}"/>），并必须使用
    /// <see cref="EmberModuleAttribute"/> 声明阶段与启用状态。
    /// Enabled 决定是否装配；Phase 决定已装配模块何时激活。当前内置状态已接入
    /// Global 与 Gameplay，其他阶段由项目显式驱动。
    /// </summary>
    public class EmberModuleCollector : EmberSingleton<EmberModuleCollector>
    {
        private const string TAG = LogTags.CoreModuleCollector;

        #region 内部参数

        /// <summary>Phase → 模块条目列表</summary>
        private readonly Dictionary<int, List<ModuleEntry>> _phaseMap = new();

        /// <summary>所有模块条目（用于 DestroyAll + 计数）</summary>
        private readonly List<ModuleEntry> _all = new();

        private bool _scanned;
        private HashSet<Type> _allowed;
        private Type[] _ordered;

        internal void BindModules(Type[] modules)
        {
            if (_scanned || _allowed != null) throw new InvalidOperationException("模块已发现，无法绑定许可");
            var allowed = new HashSet<Type>(modules);
            if (allowed.Contains(null) || allowed.Count != modules.Length)
                throw new InvalidOperationException("模块许可重复或为空");
            _allowed = allowed;
            _ordered = (Type[])modules.Clone();
        }

        internal void VerifyModules()
        {
            if (_allowed == null) return;
            foreach (var type in _allowed)
                if (!_all.Exists(entry => entry.Module.GetType() == type &&
                    (entry.Phase != ModulePhase.Global || entry.IsActive)))
                    throw new InvalidOperationException("必要模块未就绪：" + type);
        }

        /// <summary>已发现的模块总数</summary>
        public int ModuleCount => _all.Count;

        /// <summary>是否已经完成所有业务模块的发现与实例构造。</summary>
        public bool IsDiscovered => _scanned;

        /// <summary>供同程序集的更新管理器复用，避免再次反射并创建业务模块。</summary>
        internal IReadOnlyList<ModuleEntry> DiscoveredModules => _all;
#if UNITY_EDITOR
        internal event System.Action<object, string> Changed;
        internal readonly List<(Type Type, int Phase, bool Enabled)> Declarations = new();
#endif

        #endregion

        // ============================================================

        #region 外部方法

        /// <summary>
        /// 发现、构造并登记所有启用的业务模块，但不触发任何模块的 OnInit。
        /// 框架在加载业务场景前调用，以保证场景 Awake 只能绑定已存在的模块实例。
        /// </summary>
        public void DiscoverModules()
        {
            EnsureScanned();
        }

        /// <summary>读取模块类型元数据中的启用状态；不会访问或创建模块 Instance。</summary>
        public bool IsModuleEnabled<TModule>()
            where TModule : class, IEmberModule
        {
            var metadata = typeof(TModule).GetCustomAttribute<EmberModuleAttribute>(false);
            return metadata != null && metadata.Enabled && (_allowed == null || _allowed.Contains(typeof(TModule)));
        }

        /// <summary>从已发现模块中取实例；不会扫描，也不会创建任何单例。</summary>
        public bool TryGetModule<TModule>(out TModule module)
            where TModule : class, IEmberModule
        {
            module = null;
            if (!_scanned)
                return false;

            for (int i = 0; i < _all.Count; i++)
            {
                if (_all[i].Module is not TModule typedModule)
                    continue;

                module = typedModule;
                return true;
            }

            return false;
        }

        /// <summary>
        /// 初始化指定阶段的所有模块。
        /// 首次进入调用 OnInit；再次进入（热重启）先 ResetModuleData 再 OnInit。可安全重复调用。
        /// </summary>
        public void InitPhase(int phase)
        {
            EnsureScanned();
            if (!_phaseMap.TryGetValue(phase, out var list)) return;

            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                if (entry.IsActive) continue;   // 已活跃，幂等跳过

                if (entry.EverInitialized)
                {
                    EmberDebug.LogFlow(TAG, $"Hot-restarting module: {entry.Name}");
                    try
                    {
                        entry.Module.ResetModuleData();
#if UNITY_EDITOR
                        entry.ResetResult = "Reset";
#endif
                    }
                    catch (Exception ex)
                    {
#if UNITY_EDITOR
                        entry.ResetResult = "ResetFailed";
#endif
                        EmberDebug.LogError(TAG, $"Error resetting module {entry.Name}: {ex.Message}");
                    }
#if UNITY_EDITOR
                    Changed?.Invoke(entry.Module, entry.ResetResult);
#endif
                }

                EmberDebug.LogInit(TAG, $"Initializing module: {entry.Name}");
                try
                {
#if UNITY_EDITOR
                    entry.Result = "Initializing";
                    EmberDiagnostics.Step(entry.Module, entry.Result);
#endif
                    entry.Module.OnInit();
                    entry.IsActive = true;
                    entry.EverInitialized = true;
#if UNITY_EDITOR
                    entry.Result = "Active";
                    EmberDiagnostics.Step(entry.Module, entry.Result);
                    Changed?.Invoke(entry.Module, entry.Result);
#endif
                }
                catch (Exception ex)
                {
#if UNITY_EDITOR
                    entry.Result = "InitFailed";
                    EmberDiagnostics.Step(entry.Module, entry.Result, ex.Message);
                    Changed?.Invoke(entry.Module, entry.Result);
#endif
                    EmberDebug.LogError(TAG, $"Error initializing module {entry.Name}: {ex.Message}");
                    try
                    {
                        entry.Module.OnDestroy();
#if UNITY_EDITOR
                        EmberDiagnostics.Step(entry.Module, "Rollback");
#endif
                    }
                    catch (Exception cleanup)
                    {
#if UNITY_EDITOR
                        EmberDiagnostics.Step(entry.Module, "RollbackFailed", cleanup.Message);
#endif
                        EmberDebug.LogError(TAG, cleanup.ToString());
                    }
                    throw;
                }
            }
        }

        /// <summary>
        /// 销毁指定阶段的所有模块（对象保留，供热重启复用）。
        /// </summary>
        public void DestroyPhase(int phase)
        {
            EnsureScanned();
            if (!_phaseMap.TryGetValue(phase, out var list)) return;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                var entry = list[i];
                if (!entry.IsActive) continue;

                EmberDebug.LogCleanup(TAG, $"Destroying module: {entry.Name}");
                try
                {
#if UNITY_EDITOR
                    EmberDiagnostics.Step(entry.Module, "Destroying");
#endif
                    entry.Module.OnDestroy();
#if UNITY_EDITOR
                    entry.Result = "Exited";
#endif
                }
                catch (Exception ex)
                {
#if UNITY_EDITOR
                    entry.Result = "ExitFailed";
#endif
                    EmberDebug.LogError(TAG, $"Error destroying module {entry.Name}: {ex.Message}");
                }

                entry.IsActive = false;
#if UNITY_EDITOR
                EmberDiagnostics.Step(entry.Module, entry.Result);
                Changed?.Invoke(entry.Module, entry.Result);
#endif
            }
        }

        /// <summary>
        /// 销毁所有阶段的所有模块并清空登记表（游戏退出时调用）。
        /// </summary>
        public void DestroyAll()
        {
            var failures = new List<Exception>();
            for (int i = _all.Count - 1; i >= 0; i--)
            {
                var entry = _all[i];
                if (!entry.IsActive) continue;

                EmberDebug.LogCleanup(TAG, $"Destroying module: {entry.Name}");
                try
                {
#if UNITY_EDITOR
                    EmberDiagnostics.Step(entry.Module, "Destroying");
#endif
                    entry.Module.OnDestroy();
#if UNITY_EDITOR
                    entry.Result = "Exited";
#endif
                }
                catch (Exception ex)
                {
#if UNITY_EDITOR
                    entry.Result = "ExitFailed";
#endif
                    failures.Add(ex); EmberDebug.LogError(TAG, $"Error destroying module {entry.Name}: {ex.Message}");
                }

                entry.IsActive = false;
#if UNITY_EDITOR
                EmberDiagnostics.Step(entry.Module, entry.Result);
                Changed?.Invoke(entry.Module, entry.Result);
#endif
            }

            _phaseMap.Clear();
            _all.Clear();
#if UNITY_EDITOR
            Declarations.Clear();
#endif
            _scanned = false;
            _allowed = null;
            _ordered = null;
            if (failures.Count != 0) throw new AggregateException(failures);
        }

        #endregion

        // ============================================================

        #region 内部方法

        /// <summary>惰性扫描：反射所有 IEmberModule 实现，按 Phase 分组。不触发 OnInit。</summary>
        private void EnsureScanned()
        {
            if (_scanned) return;
            _scanned = true;

            foreach (var types in Candidates())
                foreach (var type in types)
                    Discover(type);
            EmberDebug.LogInit(TAG, $"Scanned {_all.Count} business module(s) across {_phaseMap.Count} phase(s).");
        }

        private IEnumerable<Type[]> Candidates()
        {
            if (_ordered != null)
            {
                yield return _ordered;
                yield break;
            }
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (IsSystemAssembly(assembly)) continue;

                yield return EmberStartupDiscovery.Types(assembly);
            }
        }

        private void Discover(Type type)
        {
            if (!typeof(IEmberModule).IsAssignableFrom(type)) return;
            if (type.IsAbstract || type.ContainsGenericParameters) return;

            var metadata = type.GetCustomAttribute<EmberModuleAttribute>(false);
            if (metadata == null)
            {
                EmberDebug.LogWarning(
                    TAG,
                    $"IEmberModule type '{type.Name}' has no EmberModuleAttribute. Skipping without creating Instance.");
                return;
            }

#if UNITY_EDITOR
            Declarations.Add((type, metadata.Phase, metadata.Enabled));
#endif
            if (!metadata.Enabled || (_allowed != null && !_allowed.Contains(type)))
                return;

            var module = GetSingletonInstance(type);
            if (module == null) return;

            var entry = new ModuleEntry(module, metadata.Phase);
            _all.Add(entry);

            if (!_phaseMap.TryGetValue(metadata.Phase, out var list))
            {
                list = new List<ModuleEntry>();
                _phaseMap[metadata.Phase] = list;
            }
            list.Add(entry);
        }

        /// <summary>通过反射获取模块单例 Instance（支持 EmberSingleton）。</summary>
        private static IEmberModule GetSingletonInstance(Type type)
        {
            var prop = type.GetProperty("Instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);

            if (prop == null)
            {
                EmberDebug.LogWarning(TAG, $"IEmberModule type '{type.Name}' has no static Instance property. Skipping.");
                return null;
            }

            try
            {
                return prop.GetValue(null) as IEmberModule;
            }
            catch (Exception ex)
            {
                EmberDebug.LogWarning(TAG, $"Failed to get Instance of '{type.Name}': {ex.Message}");
                return null;
            }
        }

        /// <summary>跳过系统/Unity 内部程序集，只扫描项目代码（含 Assembly-CSharp）。</summary>
        private static bool IsSystemAssembly(Assembly assembly)
        {
            var name = assembly.GetName().Name;
            if (string.IsNullOrEmpty(name)) return true;

            return name.StartsWith("System")
                || name.StartsWith("Unity")
                || name.StartsWith("UnityEngine")
                || name.StartsWith("UnityEditor")
                || name.StartsWith("mscorlib")
                || name.StartsWith("netstandard")
                || name.StartsWith("Mono.")
                || name.StartsWith("Sirenix")
                || name.StartsWith("UniTask")
                || name.StartsWith("Cysharp")
                || name.StartsWith("TMPro")
                || name.StartsWith("Autodesk")
                || name.StartsWith("Coffee")
                || name.StartsWith("Feel")
                || name.StartsWith("YooAsset")
                || name.StartsWith("HybridCLR");
        }

        /// <summary>模块条目：模块实例 + 生命周期状态标记。</summary>
        internal sealed class ModuleEntry
        {
            public readonly IEmberModule Module;
            public readonly int Phase;
            public bool IsActive;          // OnInit 已调用且尚未 OnDestroy
            public bool EverInitialized;   // OnInit 至少调用过一次（决定热重启是否 Reset）
#if UNITY_EDITOR
            internal string Result = "Pending";
            internal string ResetResult;
#endif

            public string Name => Module.GetType().Name;

            public ModuleEntry(IEmberModule module, int phase)
            {
                Module = module;
                Phase = phase;
            }
        }

        #endregion
    }
}
