using System;
using Ember.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Ember.Basic;

namespace Ember.Resource
{
    /// <summary>
    /// 资源管理器 —— 框架资源加载的统一入口。
    ///
    /// 设计参考了 burner 项目的 <c>ResManager</c>，核心职责：
    /// - 接收一个 <see cref="IResourceProvider"/> 实现并初始化它
    /// - 将所有资源操作委托给 Provider，自身不做加载逻辑
    /// - 管理资源生命周期（初始化/销毁广播事件）
    ///
    /// 使用方式：
    /// <code>
    /// // 启动时
    /// EmberResourceManager.Instance.Initialize(new AddressablesProvider(), onComplete: success => {
    ///     if (success) EmberDebug.Log(TAG, "资源系统就绪");
    /// });
    ///
    /// // 运行时
    /// EmberResourceManager.Instance.LoadAssetAsync&lt;Sprite&gt;("ui/icons/coin", sprite => {
    ///     image.sprite = sprite;
    /// });
    /// </code>
    /// </summary>
    [EmberInitOrder(EmberInitOrderAttribute.Resource)]
    public class EmberResourceManager : EmberSingleton<EmberResourceManager>, IEmberManager
    {
        private const string TAG = LogTags.ResourceManager;
        #region 参数

        private Initialization _active;
        private Initialization _pending;
        private bool _destroying;

        private sealed class Initialization
        {
            internal IResourceProvider Provider;
            internal Action<bool> Complete;
        }


        /// <summary>
        /// 资源系统是否已完成初始化。
        /// </summary>
        public bool IsInitialized => _active != null && EmberServiceLocator.IsOwner<IResourceProvider>(_active);

        /// <summary>
        /// 当前加载/下载进度（0.0 ~ 1.0）。
        /// 初始化中读取候选后端进度，无后端时返回 0。
        /// </summary>
        public float Progress => IsInitialized ? _active.Provider.Progress : _pending?.Provider.Progress ?? 0f;

        #endregion

        // ============================================================

        #region 外部方法

        // ======== 初始化 ========

        /// <summary>
        /// 初始化资源管理器，传入一个具体的 <see cref="IResourceProvider"/> 实现。
        ///
        /// 初始化过程中会：
        /// 1. 调用 Provider 的 Initialize 方法（可能耗时，涉及版本检查/下载）
        /// 2. 成功注册服务后派发 <see cref="EmberBroadcastEvent.ResourceReady"/> 事件
        /// </summary>
        /// <param name="provider">资源后端实现</param>
        /// <param name="onComplete">初始化完成回调，true 表示成功</param>
        public void Initialize(IResourceProvider provider, Action<bool> onComplete = null)
        {
            if (IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is already initialized.");
                onComplete?.Invoke(true);
                return;
            }

            if (provider == null)
            {
                EmberDebug.LogError(TAG, "EmberResourceManager.Initialize: provider is null.");
                onComplete?.Invoke(false);
                return;
            }

            // 失去注册后需先关闭旧生命周期，不能在原轮次上重新宣告就绪。
            if (_active != null || _pending != null || _destroying || EmberServiceLocator.IsRegistered<IResourceProvider>())
            {
                onComplete?.Invoke(false);
                return;
            }

            var attempt = new Initialization { Provider = provider, Complete = onComplete };
            _pending = attempt;
            try
            {
                provider.Initialize(success => FinishInitialization(attempt, success));
            }
            catch (Exception error) when (ReferenceEquals(_pending, attempt))
            {
                _pending = null;
                EmberDebug.LogError(TAG, $"Resource provider {provider.GetType().Name} threw during initialization: {error}");
                onComplete?.Invoke(false);
            }
        }

        private void FinishInitialization(Initialization attempt, bool success)
        {
            if (!ReferenceEquals(_pending, attempt)) return;
            _pending = null;
            if (!success || !EmberServiceLocator.TryRegisterOwned(attempt.Provider, attempt))
            {
                if (!success)
                    EmberDebug.LogError(TAG, $"Resource system initialization failed: {attempt.Provider.GetType().Name}");
                attempt.Complete?.Invoke(false);
                return;
            }

            var complete = attempt.Complete;
            attempt.Complete = null;
            _active = attempt;
            try
            {
                EmberEventBus.OnNext(EmberBroadcastEvent.ResourceReady);
                if (ReferenceEquals(_active, attempt) && IsInitialized)
                    EmberDebug.LogInit(TAG, "Resource system initialized successfully.");
            }
            finally
            {
                complete?.Invoke(ReferenceEquals(_active, attempt) && IsInitialized);
            }
        }

        // ======== 资源加载 ========

        /// <summary>
        /// 异步加载资源。完成后回调在主线程执行。
        /// 若未初始化或 Provider 为空，回调返回 null。
        /// </summary>
        /// <typeparam name="T">资源类型</typeparam>
        /// <param name="path">资源路径</param>
        /// <param name="onComplete">完成回调，加载失败时参数为 null</param>
        public void LoadAssetAsync<T>(string path, Action<T> onComplete) where T : UnityEngine.Object
        {
            if (!IsProviderReady(onComplete)) return;

            _active.Provider.LoadAssetAsync(path, onComplete);
        }

        /// <summary>
        /// 异步加载场景，返回 AsyncOperation（供上层控制 allowSceneActivation / 进度）。
        /// 未初始化或 Provider 为空时返回 null。
        /// </summary>
        /// <param name="sceneName">场景名</param>
        /// <param name="mode">加载模式（默认 Additive）</param>
        public AsyncOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Additive)
        {
            if (!IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is not initialized. Call Initialize() first.");
                return null;
            }

            return _active.Provider.LoadSceneAsync(sceneName, mode);
        }

        // ======== 资源卸载 ========

        /// <summary>
        /// 释放指定路径的资源引用。
        /// </summary>
        public void UnloadAsset(string path)
        {
            if (!IsInitialized) return;
            _active.Provider.UnloadAsset(path);
        }

        /// <summary>
        /// 释放所有未使用的资源。通常在场景切换后调用。
        /// </summary>
        public void UnloadUnusedAssets()
        {
            if (IsInitialized) _active.Provider.UnloadUnusedAssets();
        }

        // ======== Handle API ========

        /// <summary>
        /// 异步加载资源并返回可追踪的句柄（支持取消和状态查询）。
        ///
        /// 与 LoadAssetAsync 的区别：返回 EmberAssetHandle《T》，
        /// 调用方可以在加载过程中 Cancel 或查询 IsDone / Succeeded。
        ///
        /// 如果 Provider 未就绪，返回已完成但失败的 Handle（IsDone=true, Succeeded=false）。
        /// </summary>
        public EmberAssetHandle<T> LoadAssetHandle<T>(string path) where T : UnityEngine.Object
        {
            if (!IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is not initialized. Call Initialize() first.");
                var failedHandle = new EmberAssetHandle<T>(path);
                failedHandle.Complete(null, false, "ResourceManager not initialized.");
                return failedHandle;
            }

            return _active.Provider.LoadAssetHandle<T>(path);
        }

        /// <summary>
        /// 异步加载原始文件并返回文件句柄。
        ///
        /// 完成后通过 EmberFileHandle.Completed 事件获取通知，
        /// 通过 GetBytes / GetText / GetFilePath 获取内容。
        ///
        /// 如果 Provider 未就绪，返回已完成但失败的 Handle。
        /// </summary>
        public EmberFileHandle LoadFileAsync(string path)
        {
            if (!IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is not initialized. Call Initialize() first.");
                return EmberFileHandle.Failed(path, "ResourceManager not initialized.");
            }

            return _active.Provider.LoadFileAsync(path);
        }

        /// <summary>
        /// 同步加载原始文件（直接返回 byte[]）。
        /// 仅用于小文件（配置表等），大文件请用 LoadFileAsync。
        /// </summary>
        [HasGC]
        public byte[] LoadFileSync(string path)
        {
            if (!IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is not initialized. Call Initialize() first.");
                return null;
            }

            return _active.Provider.LoadFileSync(path);
        }

        // ======== IEmberManager ========

        /// <summary>
        /// 由 ManagerCollector 自动调用的无参初始化。
        /// 自定义后端须提前完成初始化，否则由默认同步后端接入。
        /// </summary>
        void IEmberManager.Init()
        {
            if (IsInitialized) return;

            // 默认注册 ResourcesProvider（开箱即用，无需额外配置）
            Initialize(new ResourcesProvider());
            if (!IsInitialized)
                throw new InvalidOperationException("Resource provider was not ready during manager startup.");
        }

        /// <summary>
        /// 由 ManagerCollector 逆序调用的销毁逻辑。
        /// </summary>
        void IEmberManager.Destroy()
        {
            DestroyInternal();
        }

        #endregion

        // ============================================================

        #region 内部方法

        /// <summary>
        /// EmberSingleton 销毁钩子：当 <c>EmberSingleton&lt;T&gt;.Destroy()</c> 被调用时触发。
        /// </summary>
        protected override void OnDestroy()
        {
            DestroyInternal();
        }

        /// <summary>
        /// 共享清理逻辑：广播 Shutdown 事件、释放 Provider、重置状态。
        /// 同时被 <see cref="IEmberManager.Destroy"/> 和 <see cref="OnDestroy"/> 调用。
        /// </summary>
        private void DestroyInternal()
        {
            if (_destroying || (_pending == null && _active == null)) return;
            _destroying = true;
            var pending = _pending;
            var active = _active;
            _pending = null;
            _active = null;
            try
            {
                if (pending != null)
                {
                    pending.Complete?.Invoke(false);
                    return;
                }

                try
                {
                    EmberEventBus.OnNext(EmberBroadcastEvent.ResourceShutdown);
                }
                finally
                {
                    if (EmberServiceLocator.UnregisterOwned<IResourceProvider>(active))
                        active.Provider.UnloadUnusedAssets();
                }
            }
            finally
            {
                _destroying = false;
            }
        }

        /// <summary>
        /// 检查 Provider 是否就绪。就绪返回 true；
        /// 未就绪时自动回调 null 并打 Warning，返回 false。
        /// </summary>
        private bool IsProviderReady<T>(Action<T> onComplete) where T : UnityEngine.Object
        {
            if (!IsInitialized)
            {
                EmberDebug.LogWarning(TAG, "EmberResourceManager is not initialized. Call Initialize() first.");
                onComplete?.Invoke(null);
                return false;
            }

            return true;
        }

        #endregion
    }
}
