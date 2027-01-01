using System;
using System.Collections.Generic;
using Ember.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Ember.Basic;

namespace Ember.Resource
{
    /// <summary>
    /// 基于 Unity Resources 目录的资源后端。
    ///
    /// 这是最简实现，适合小型项目、原型开发和编辑器工具。
    /// 资源必须放在 Assets/Resources/ 目录下，路径相对于 Resources 目录。
    ///
    /// 用法：
    /// <code>
    /// EmberResourceManager.Instance.Initialize(new ResourcesProvider(), success => {
    ///     if (success) EmberDebug.Log(TAG, "资源系统就绪（Resources 模式）");
    /// });
    ///
    /// // 加载 Resources/Config/PlayerStates/IdleState.asset
    /// EmberResourceManager.Instance.LoadAssetAsync&lt;PlayerStateSO&gt;(
    ///     "Config/PlayerStates/IdleState", state => { ... });
    /// </code>
    ///
    /// 注意：
    /// - Resources 目录会全部打进包体，不支持热更新
    /// - 无参构造保持同步加载。传入 useAsync: true 启用 Resources.LoadAsync
    /// - 大项目建议换成 AddressablesProvider 或 YooAssetProvider
    /// </summary>
    public class ResourcesProvider : IResourceProvider
    {
        private const string TAG = LogTags.ResourceProvider;
        #region 内部参数

        private readonly Dictionary<(string path, Type type), Request> _pending;

        #endregion

        // --------------------------------------------------------
        #region 内部方法

        private sealed class Request
        {
            internal readonly List<Action<Object>> Listeners = new();
        }

        private Action Enqueue<T>(string path, Action<Object> listener, object handle = null) where T : Object
        {
            var key = (path, typeof(T));
            bool start = !_pending.TryGetValue(key, out var request);
            if (start) _pending.Add(key, request = new Request());
            request.Listeners.Add(listener);
#if UNITY_EDITOR
            if (start && EmberDiagnostics.Enabled)
                EmberDiagnostics.Resource(request, path, "异步后端 " + typeof(T).Name, begin: true);
            EmberDiagnostics.Resource(handle, path, start ? "关联" : "合并", request);
#endif
            if (start)
            {
                try
                {
                    StartedRequestCount++;
                    var operation = Resources.LoadAsync<T>(path);
                    operation.completed += _ =>
                    {
                        T asset = null;
                        try { asset = operation.asset as T; }
                        catch (Exception error) { EmberDebug.LogException(TAG, error); }
                        Finish(key, request, asset);
                    };
                }
                catch (Exception error)
                {
                    EmberDebug.LogException(TAG, error);
                    Finish(key, request, null);
                }
            }

            return () =>
            {
                if (!IsCurrent(key, request)) return;
                request.Listeners.Remove(listener);
                // ResourceRequest 没有原生取消。最后一个订阅者离开后允许新请求立即重试。
                if (request.Listeners.Count == 0)
                {
                    _pending.Remove(key);
#if UNITY_EDITOR
                    EmberDiagnostics.Resource(request, path, "无订阅者 · 原生操作仍可继续");
#endif
                }
            };
        }

        private bool IsCurrent((string path, Type type) key, Request request)
            => _pending.TryGetValue(key, out var current) && ReferenceEquals(current, request);

        private void Finish((string path, Type type) key, Request request, Object asset)
        {
#if UNITY_EDITOR
            EmberDiagnostics.Resource(request, key.path, !IsCurrent(key, request) ? "迟到" : asset ? "后端完成" : "后端失败");
#endif
            if (!IsCurrent(key, request)) return;
            _pending.Remove(key);
            foreach (var listener in request.Listeners)
            {
                try { listener(asset); }
                catch (Exception error)
                {
                    EmberDebug.LogWarning(TAG, $"资源回调异常，继续通知其他请求 | Path={key.path} | Type={key.type} | {error}");
                }
            }
        }

        #endregion

        // ============================================================

        #region 外部方法

        public ResourcesProvider() : this(false) { }

        /// <summary>启用后在本实例内合并同路径同类型的进行中请求。限主线程。</summary>
        public ResourcesProvider(bool useAsync)
        {
            if (useAsync) _pending = new Dictionary<(string, Type), Request>();
        }

        public bool UseAsync => _pending != null;
        /// <summary>仍有订阅者的后端请求数，不含已全部取消但引擎尚未完成的请求。</summary>
        public int PendingRequestCount => _pending?.Count ?? 0;
        /// <summary>本实例累计发起的 Resources.LoadAsync 调用次数。</summary>
        public int StartedRequestCount { get; private set; }

        /// <summary>后端初始化仍同步完成。</summary>
        public void Initialize(Action<bool> onComplete)
        {
            onComplete?.Invoke(true);
        }

        /// <summary>
        /// 默认同步交付。异步模式下需要取消时，请使用句柄。
        /// </summary>
        public void LoadAssetAsync<T>(string path, Action<T> onComplete) where T : Object
        {
            if (string.IsNullOrEmpty(path))
            {
                onComplete?.Invoke(null);
                return;
            }

            if (UseAsync)
            {
                Enqueue<T>(path, value => onComplete?.Invoke(value as T));
                return;
            }
            T asset = Resources.Load<T>(path);
            onComplete?.Invoke(asset);
        }

        /// <summary>
        /// 异步加载场景。底层走 Unity SceneManager.LoadSceneAsync，返回句柄供上层控制激活/进度。
        /// </summary>
        public AsyncOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Additive)
        {
            if (string.IsNullOrEmpty(sceneName))
                return null;

#if UNITY_EDITOR
            // 明确的资产路径可作为编辑器开发场景；仍把原生句柄交给公共加载/转场流程。
            // 不按短名称搜索资产，不改发行列表，不在资源后端广播场景事件。
            if (sceneName.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                && SceneUtility.GetBuildIndexByScenePath(sceneName) < 0)
            {
                if (!Application.isPlaying || UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(sceneName) == null)
                    return null;
                return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    sceneName, new LoadSceneParameters(mode));
            }
#endif
            var op = SceneManager.LoadSceneAsync(sceneName, mode);
            if (op == null)
                EmberDebug.LogError(TAG, $"LoadSceneAsync failed: scene '{sceneName}' not found.");
            return op;
        }

        /// <summary>
        /// Resources 模式下不强制卸载共享资源。
        /// 调用 Resources.UnloadUnusedAssets 统一释放。
        /// </summary>
        public void UnloadAsset(string path)
        {
            // 由 UnloadUnusedAssets 统一处理
        }

        /// <summary>
        /// 释放所有未使用的资源。
        /// </summary>
        public void UnloadUnusedAssets()
        {
            Resources.UnloadUnusedAssets();
        }

        // ======== Handle API ========

        /// <summary>
        /// 每次返回独立句柄，异步模式下仅复用后端加载。
        /// </summary>
        public EmberAssetHandle<T> LoadAssetHandle<T>(string path) where T : Object
        {
            // Resources.Load 返回共享资产。释放句柄只放下引用，不能 Destroy/UnloadAsset。
            var handle = EmberAssetHandle<T>.Create(path);
            if (string.IsNullOrEmpty(path))
            {
                handle.Complete(null, false, "Asset path is null or empty.");
                return handle;
            }

            if (UseAsync)
            {
                handle.SetCancellation(Enqueue<T>(path, value =>
                    handle.TryComplete(value as T, value != null,
                        value == null ? $"Resource not found at path: {path}" : null), handle));
                return handle;
            }

#if UNITY_EDITOR
            EmberDiagnostics.Resource(handle, path, "同步后端 Resources.Load");
#endif
            T asset = Resources.Load<T>(path);
            if (asset != null)
                handle.Complete(asset, true, null);
            else
                handle.Complete(null, false, $"Resource not found at path: {path}");

            return handle;
        }

        /// <summary>
        /// Resources 模式下通过 TextAsset 加载文件内容。
        /// </summary>
        public EmberFileHandle LoadFileAsync(string path)
        {
            var handle = new EmberFileHandle(path);
            if (string.IsNullOrEmpty(path))
            {
                handle.Complete(null, null, false, "File path is null or empty.");
                return handle;
            }

            if (UseAsync)
            {
                handle.SetCancellation(Enqueue<TextAsset>(path, value =>
                {
                    if (handle.IsDone) return;
                    if (value == null)
                    {
                        handle.Complete(null, null, false, $"File not found at path: {path}");
                        return;
                    }

                    byte[] bytes;
                    try { bytes = ((TextAsset)value).bytes; }
                    catch (Exception error)
                    {
                        handle.Complete(null, null, false, error.Message);
                        return;
                    }
                    handle.Complete(bytes, null, true, null);
                }, handle));
                return handle;
            }

#if UNITY_EDITOR
            EmberDiagnostics.Resource(handle, path, "同步后端 Resources.Load");
#endif
            var asset = Resources.Load<TextAsset>(path);
            if (asset != null)
                handle.Complete(asset.bytes, null, true, null);
            else
                handle.Complete(null, null, false, $"File not found at path: {path}");

            return handle;
        }

        /// <summary>
        /// Resources 模式下同步读取 TextAsset 的 bytes。
        /// </summary>
        public byte[] LoadFileSync(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                EmberDebug.LogError(TAG, "LoadFileSync: path is null or empty.");
                return null;
            }

            var asset = Resources.Load<TextAsset>(path);
            return asset?.bytes;
        }

        /// <summary>
        /// Resources 后端没有下载进度，始终返回 1。
        /// </summary>
        public float Progress => 1f;

        #endregion
    }
}
