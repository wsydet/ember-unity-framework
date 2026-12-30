#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>建立真实版本绑定的测试前置，结束后恢复原配置；不修改正式权限判定。</summary>
    internal sealed class EmberExtensionTestScope : IDisposable
    {
        #region 内部参数
        private readonly string _path;
        private readonly byte[] _before;
        private bool _disposed;
        private static int _busyWriteScopes;
        [ThreadStatic] private static EmberExtensionTestScope _sample;
        private readonly EmberExtensionTestScope _parent;
        private readonly bool _memory;
        private EmberExtensionProject.Configuration _config;
        private static bool UnassignedEditor => !EditorApplication.isPlayingOrWillChangePlaymode &&
            !EditorApplication.isPlaying && EmberProjectSetup.IsEmbeddedPackage() &&
            string.IsNullOrEmpty(EmberFsmBlueprintAccess.CurrentTemplateId) &&
            string.IsNullOrEmpty(EmberExtensionProject.CurrentTemplateVersion);
        #endregion
        // --------------------------------------------------------
        #region 外部方法

        // 无模板维护仓内限同一编辑器更新的同步关卡样例。正常项目继续沿用原有夹具。
        internal static EmberExtensionTestScope LevelSample() =>
            new(UnassignedEditor, EmberExtensionProject.LevelAuthoring);

        private static EmberExtensionProject.Configuration SampleConfiguration =>
            _sample != null && UnassignedEditor ? _sample._config : null;

        internal static bool IsSample(EmberExtensionProject.Configuration config) =>
            config != null && ReferenceEquals(config, SampleConfiguration);

        internal static EmberExtensionResolution ResolveSample() =>
            SampleConfiguration is { } sample ? EmberExtensionProject.ResolveConfiguration(sample, null, null) : null;

        internal EmberExtensionTestScope(params string[] enabled) : this(_sample != null, enabled) { }

        private EmberExtensionTestScope(bool memory, params string[] enabled)
        {
            _memory = memory;
            if (_memory)
            {
                _parent = _sample;
                Set(enabled);
                _sample = this;
                EditorApplication.update += Dispose;
                return;
            }
            // 作用域存活期间允许在编译/导入中写入，见 EmberExtensionProject.Require 的测试分支。
            System.Threading.Interlocked.Increment(ref _busyWriteScopes);
            EmberExtensionProject.TestAllowsBusyWrites = true;
            _path = EmberExtensionProject.ConfigurationPath;
            _before = File.Exists(_path) ? File.ReadAllBytes(_path) : null;
            try { Set(enabled); }
            catch { Dispose(); throw; }
        }

        internal void Set(params string[] enabled)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EmberExtensionTestScope));
            if (_memory)
            {
                if (!UnassignedEditor || Array.Exists(enabled, id => id != EmberExtensionProject.LevelAuthoring &&
                    id != EmberExtensionProject.RoomGraph))
                    throw new InvalidOperationException("内存组合仅限无模板编辑态的关卡制作样例。");
                _config = EmberExtensionProject.CreateConfiguration(enabled);
                return;
            }
            Write(EmberExtensionProject.CreateConfiguration(enabled));
        }

        /// <summary>测试用写入：不经过面向用户编辑的空闲门禁，测试运行期间编译可能长期 pending。</summary>
        internal static void Write(EmberExtensionProject.Configuration config)
        {
            File.WriteAllText(EmberExtensionProject.ConfigurationPath, JsonUtility.ToJson(config));
            Refresh();
        }

        internal static void Refresh()
        {
            EmberEditorMetadataCache.Invalidate();
            EmberExtensionProject.ValidateCurrent();
            EmberConditionalMenu.Refresh();
        }

        internal static IEnumerator WaitForIdle()
        {
            // 只等待资产导入与播放切换。切换到 Build Profile 等操作会请求一次脚本编译，
            // 测试运行期间该编译被推迟、isCompiling 会一直为 true；把它当作前置条件会让
            // 紧随其后的用例必然超时，而这些用例只依赖资产导入完成。
            const double IDLE_BUDGET_SECONDS = 15;
            double deadline = EditorApplication.timeSinceStartup + IDLE_BUDGET_SECONDS;
            while (EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (EditorApplication.timeSinceStartup >= deadline)
                    throw new TimeoutException("测试前置等待 Editor idle 超时：updating=" + EditorApplication.isUpdating
                        + ", compiling=" + EditorApplication.isCompiling + ", playing=" + EditorApplication.isPlayingOrWillChangePlaymode);
                yield return null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_memory)
            {
                EditorApplication.update -= Dispose;
                while (_sample != null && _sample._disposed) _sample = _sample._parent;
                _config = null;
                return;
            }
            if (_before == null) File.Delete(_path); else File.WriteAllBytes(_path, _before);
            Refresh();
            if (System.Threading.Interlocked.Decrement(ref _busyWriteScopes) <= 0)
            {
                System.Threading.Interlocked.Exchange(ref _busyWriteScopes, 0);
                EmberExtensionProject.TestAllowsBusyWrites = false;
            }
        }
        #endregion
    }
}
#endif
