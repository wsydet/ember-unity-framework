using System;
using System.Collections.Generic;
using System.Reflection;

namespace Ember.Core
{
    /// <summary>启动器持有，仅在配置状态和进入 Init 的同步调用栈共享类型。永不缓存实例。</summary>
    internal sealed class EmberStartupDiscovery
    {
        #region 内部参数

        [ThreadStatic] private static EmberStartupDiscovery _active;
        private readonly Dictionary<Assembly, Type[]> _types = new();
        private readonly Dictionary<Assembly, Type[]> _states = new();
        internal int ScanCount { get; private set; }

        #endregion

        // --------------------------------------------------------
        #region 内部方法

        private Type[] Read(Assembly assembly, bool states)
        {
            if (states && _states.TryGetValue(assembly, out var known)) return known;
            if (!_types.TryGetValue(assembly, out var types))
            {
                ScanCount++;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException failure)
                {
                    // 不缓存失败，依赖在本轮稍后加载时仍能重新发现。
                    types = Available(failure);
                    return states ? StateTypes(types) : types;
                }
                catch when (states) { return Type.EmptyTypes; }
                if (!assembly.IsDynamic) _types.Add(assembly, types);
            }
            if (!states) return types;
            var result = StateTypes(types);
            if (!assembly.IsDynamic) _states.Add(assembly, result);
            return result;
        }

        private static Type[] StateTypes(Type[] types)
            => Array.FindAll(types, type => type.IsSubclassOf(typeof(EmberGameState)));

        #endregion

        // --------------------------------------------------------
        #region 外部方法

        internal static Type[] Available(ReflectionTypeLoadException failure)
            => Array.FindAll(failure.Types ?? Type.EmptyTypes, type => type != null);

        internal static Type[] Types(Assembly assembly, bool states = false)
        {
            if (_active != null) return _active.Read(assembly, states);
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException failure) { return Available(failure); }
            catch when (states) { return Type.EmptyTypes; }
        }

        internal Scope Enter() => new Scope(this);

        internal readonly struct Scope : IDisposable
        {
            private readonly EmberStartupDiscovery _previous;

            internal Scope(EmberStartupDiscovery current)
            {
                _previous = _active;
                _active = current;
            }

            public void Dispose() => _active = _previous;
        }

        #endregion
    }
}
