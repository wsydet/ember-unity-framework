using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Ember.Basic;

namespace Ember.Core
{
    /// <summary>
    /// 管理器收集器 —— 反射扫描所有 <see cref="IEmberManager"/> 实现，
    /// 按 <see cref="EmberInitOrderAttribute"/> 排序后自动初始化。
    ///
    /// 参考 burner 的 <c>GameMgrCollector</c>。
    ///
    /// 核心流程：
    /// 1. 扫描所有已加载程序集中实现 IEmberManager 的类
    /// 2. 跳过抽象类；未标注 EmberInitOrder 的类使用 Default 顺序
    /// 3. 通过静态 Instance 属性获取单例实例
    /// 4. 按 InitOrder 升序排序，依次调用 Init()
    /// 5. 销毁时逆序调用 Destroy()
    ///
    /// 使用方式（在游戏入口处调用一次即可）：
    /// <code>
    /// EmberManagerCollector.Instance.InitializeAll();
    /// // ... 游戏运行 ...
    /// EmberManagerCollector.Instance.DestroyAll();
    /// </code>
    /// </summary>
    public class EmberManagerCollector : EmberSingleton<EmberManagerCollector>
    {
        private const string TAG = LogTags.EmberCore;

        #region 参数

        private readonly List<IEmberManager> _managers = new();
        private bool _initialized;
        private bool _destroying;
        private int _enteredCount;
#if UNITY_EDITOR
        internal IReadOnlyList<IEmberManager> ObservedManagers => _managers;
        internal bool BatchInitialized => _initialized;
        private readonly Dictionary<object, string> _outcomes = new(ReferenceEqualityComparer.Instance);
        internal string Outcome(object manager) => _outcomes.TryGetValue(manager, out var value) ? value : "Pending";
        internal event System.Action<object, string> Changed;
        private void Report(object manager, string result) => ReportOutcome(manager, result, null);

        private void ReportOutcome(object manager, string result, string reason)
        {
            _outcomes[manager] = result;
            EmberDiagnostics.Step(manager, result, reason);
            Changed?.Invoke(manager, result);
        }
        private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
        {
            internal static readonly ReferenceEqualityComparer Instance = new();
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
        }
#endif

        /// <summary>已发现的管理器数量</summary>
        public int ManagerCount => _managers.Count;

        #endregion

        // ============================================================

        #region 外部方法

        /// <summary>
        /// 扫描并初始化所有管理器。可安全重复调用（已初始化则跳过）。
        /// </summary>
        public void InitializeAll()
        {
            if (_initialized)
            {
                EmberDebug.LogWarning(TAG, "ManagerCollector is already initialized.");
                return;
            }

            if (_destroying || _managers.Count != 0)
                throw new InvalidOperationException("Finish manager shutdown before starting another batch.");
            InitializeCollected(ScanAndCollect());
        }

        /// <summary>
        /// 逆序销毁已进入 Init 的管理器，包括初始化失败、可能需要部分清理的实例。
        /// </summary>
        public void DestroyAll()
        {
            if (_destroying) return;
            _destroying = true;
            var failures = new List<Exception>();
            // 逆序销毁（先初始化的后销毁）
            while (_enteredCount > 0)
            {
                int i = --_enteredCount;
                try
                {
#if UNITY_EDITOR
                    Report(_managers[i], "Destroying");
#endif
                    _managers[i].Destroy();
#if UNITY_EDITOR
                    Report(_managers[i], "Destroyed");
#endif
                }
                catch (Exception ex)
                {
#if UNITY_EDITOR
                    ReportOutcome(_managers[i], "DestroyFailed", ex.Message);
#endif
                    EmberDebug.LogError(TAG, $"Error destroying manager {_managers[i].GetType().Name}: {ex.Message}");
                    failures.Add(ex);
                }
            }

            _managers.Clear();
#if UNITY_EDITOR
            _outcomes.Clear();
#endif
            _initialized = false;
            _destroying = false;
            if (failures.Count != 0) throw new AggregateException(failures);
        }

        #endregion

        // ============================================================

        #region 内部方法

        private List<(IEmberManager instance, int order)> ScanAndCollect()
        {
            var candidates = new List<(IEmberManager instance, int order)>();

            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                // 跳过系统/Unity 内部程序集
                if (IsSystemAssembly(assembly)) continue;

                foreach (var type in EmberStartupDiscovery.Types(assembly))
                {
                    if (!typeof(IEmberManager).IsAssignableFrom(type)) continue;
                    if (type.IsAbstract || type.IsInterface) continue;

                    var instance = GetSingletonInstance(type);
                    if (instance == null) continue;

                    int order = EmberInitOrderAttribute.Default;
                    if (type.GetCustomAttribute<EmberInitOrderAttribute>() is { } attr)
                        order = attr.Order;

                    candidates.Add((instance, order));
                }
            }

            // 按 InitOrder 排序
            candidates.Sort(CompareManagers);

            return candidates;
        }

        internal static int CompareManagers((IEmberManager instance, int order) a,
            (IEmberManager instance, int order) b)
        {
            int priority = a.order.CompareTo(b.order);
            return priority != 0 ? priority : string.CompareOrdinal(
                a.instance.GetType().AssemblyQualifiedName, b.instance.GetType().AssemblyQualifiedName);
        }

        internal void InitializeCollected(List<(IEmberManager instance, int order)> candidates)
        {
            foreach (var (instance, _) in candidates)
            {
                _managers.Add(instance);
            }

            // 依次初始化
            foreach (var mgr in _managers)
            {
                try
                {
                    EmberDebug.LogInit(TAG, $"Initializing manager: {mgr.GetType().Name}");
#if UNITY_EDITOR
                    Report(mgr, "Initializing");
#endif
                    _enteredCount++;
                    mgr.Init();
                    if (_enteredCount == 0)
                        throw new InvalidOperationException("Manager batch stopped during initialization.");
#if UNITY_EDITOR
                    Report(mgr, "Initialized");
#endif
                }
                catch (Exception ex)
                {
#if UNITY_EDITOR
                    ReportOutcome(mgr, "InitFailed", ex.Message);
#endif
                    EmberDebug.LogError(TAG, $"Error initializing manager {mgr.GetType().Name}: {ex.Message}");
                    throw;
                }
            }
            _initialized = true;
        }

        /// <summary>
        /// 通过反射获取类型的单例 Instance。
        /// 支持 <see cref="EmberSingleton{T}"/> 和 <see cref="EmberMonoSingleton{T}"/>。
        /// </summary>
        private static IEmberManager GetSingletonInstance(Type type)
        {
            // 查找静态属性 "Instance"
            var prop = type.GetProperty("Instance",
                BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy);

            if (prop == null)
            {
                EmberDebug.LogWarning(TAG, $"IEmberManager type '{type.Name}' has no static Instance property. Skipping.");
                return null;
            }

            try
            {
                return prop.GetValue(null) as IEmberManager;
            }
            catch (Exception ex)
            {
                EmberDebug.LogWarning(TAG, $"Failed to get Instance of '{type.Name}': {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 跳过系统/Unity 内部程序集，只扫描项目代码。
        /// </summary>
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

        #endregion
    }
}
