using System;
using Cysharp.Threading.Tasks;
using Ember.Core;
using Ember.Resource;
using UnityEngine;
using UnityEngine.SceneManagement;
using Ember.Basic;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Ember.RuntimeBlueprint.Editor")]
#endif
namespace Ember.Scene
{
    /// <summary>
    /// 场景管理器 —— 场景异步加载/卸载与过渡控制。
    ///
    /// 参考 burner 的 <c>GameSceneManager</c>，提取核心：
    /// - 异步加载场景（通过 EmberResourceManager 或 Unity SceneManager）
    /// - 激活前回调（场景加载完成后、激活前）
    /// - 场景过渡（加载新场景 → 卸载旧场景）
    /// - 广播生命周期事件（SceneLoaded / SceneUnloading）
    ///
    /// 使用方式：
    /// <code>
    /// // 加载场景
    /// EmberSceneManager.Instance.LoadSceneAsync("Battle", () => {
    ///     EmberDebug.Log(TAG, "战斗场景就绪");
    /// });
    ///
    /// // 过渡切换
    /// EmberSceneManager.Instance.TransitionTo("Battle", "MainMenu");
    /// </code>
    /// </summary>
    [EmberInitOrder(EmberInitOrderAttribute.Scene)]
    public partial class EmberSceneManager : EmberSingleton<EmberSceneManager>, IEmberManager, IEmberTransitionScenes
    {
        private const string TAG = LogTags.SceneManager;
        #region 参数

        /// <summary>当前活跃的场景名</summary>
        public string CurrentScene { get; private set; }
#if UNITY_EDITOR
        internal event System.Action<string, string, long> Publishing;
        private long _publication;
        private void PublishObserved(int key, string name)
        {
            var observer = Publishing;
            if (observer == null) { EmberEventBus.OnNext(key); return; }
            long id = ++_publication;
            observer(name, "Attempt", id);
            try { EmberEventBus.OnNext(key); }
            catch { observer(name, "Exception", id); throw; }
            observer(name, "Returned", id);
        }
#endif

        /// <summary>是否正在加载场景中</summary>
        public bool IsLoading { get; private set; }

        /// <summary>真实加载进度（0.0 ~ 1.0），未加载时为 1.0</summary>
        public float Progress { get; private set; }

        /// <summary>
        /// 场景加载完成、尚未激活时的回调。
        /// 在此阶段可以进行初始化操作（注册服务、加载资源等），
        /// 完成后调用 <c>activate</c> 激活场景。
        /// </summary>
        public event Action<UnityEngine.SceneManagement.Scene, Action> OnBeforeActivate;

        #endregion

        // ============================================================

        #region 外部方法

        // ======== 加载 ========

        /// <summary>
        /// 异步加载场景（Additive 模式，不会自动卸载当前场景）。
        ///
        /// 流程：
        /// 1. 调用 EmberResourceManager.LoadSceneAsync（走 Resource 后端）
        /// 2. 加载到 90% 时触发 OnBeforeActivate
        /// 3. 激活场景
        /// 4. 派发 SceneLoaded 事件
        /// </summary>
        /// <param name="sceneName">场景名（Build Settings 中的名称）</param>
        /// <param name="onComplete">完成回调</param>
        public void LoadSceneAsync(string sceneName, Action onComplete = null)
        {
            if (IsLoading)
            {
                EmberDebug.LogWarning(TAG, $"EmberSceneManager is already loading a scene.");
                onComplete?.Invoke();
                return;
            }

            StartLoad(sceneName, LoadSceneMode.Additive, onComplete);
        }

        /// <summary>
        /// 异步加载场景并设为 Active（Single 模式，会卸载所有已加载的场景）。
        /// </summary>
        public void LoadSceneSingleAsync(string sceneName, Action onComplete = null)
        {
            if (IsLoading)
            {
                EmberDebug.LogWarning(TAG, $"EmberSceneManager is already loading a scene.");
                onComplete?.Invoke();
                return;
            }

            StartLoad(sceneName, LoadSceneMode.Single, onComplete);
        }

        // ======== 卸载 ========

        /// <summary>
        /// 异步卸载场景。
        /// </summary>
        public void UnloadSceneAsync(string sceneName, Action onComplete = null)
        {
            if (ResolveScene(sceneName).isLoaded)
            {
#if UNITY_EDITOR
                PublishObserved(EmberBroadcastEvent.SceneUnloading, "SceneUnloading");
#else
                EmberEventBus.OnNext(EmberBroadcastEvent.SceneUnloading);
#endif

                var op = SceneManager.UnloadSceneAsync(sceneName);
                op.completed += _ =>
                {
                    if (CurrentScene == sceneName)
                        CurrentScene = null;
                    onComplete?.Invoke();
                };
            }
            else
            {
                onComplete?.Invoke();
            }
        }

        // ======== 静默加载 / 卸载（流送系统用） ========

        /// <summary>
        /// 静默异步加载场景（Additive）—— 供无缝流送系统分块后台加载。
        ///
        /// 与 <see cref="LoadSceneAsync"/> 的区别：
        /// - 不广播 SceneLoadStart / SceneLoaded 事件（不触发 Loading 页）
        /// - 不受 <see cref="IsLoading"/> 单加载锁限制（可多块并发）
        /// - 不触发 <see cref="OnBeforeActivate"/>
        /// </summary>
        /// <param name="sceneName">场景名（Build Settings 中的名称）</param>
        public async UniTask LoadSceneSilentlyAsync(string sceneName)
        {
            var op = EmberResourceManager.Instance.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                EmberDebug.LogError(TAG, $"EmberSceneManager: scene '{sceneName}' not found in Build Settings.");
                return;
            }

            op.allowSceneActivation = false;
            while (op.progress < 0.9f)
                await UniTask.Yield(PlayerLoopTiming.Update);

            op.allowSceneActivation = true;
            while (!op.isDone)
                await UniTask.Yield(PlayerLoopTiming.Update);
        }

        /// <summary>
        /// 静默异步卸载场景 —— 供无缝流送系统后台卸载。不广播 SceneUnloading 事件。
        /// </summary>
        public async UniTask UnloadSceneSilentlyAsync(string sceneName)
        {
            if (!ResolveScene(sceneName).isLoaded)
                return;

            var op = SceneManager.UnloadSceneAsync(sceneName);
            if (op == null) return;
            while (!op.isDone)
                await UniTask.Yield(PlayerLoopTiming.Update);
        }

        /// <summary>
        /// 获取已加载场景的根物体（供流送系统做分帧激活）。未加载返回空数组。
        /// </summary>
        public GameObject[] GetSceneRoots(string sceneName)
        {
            var scene = ResolveScene(sceneName);
            return scene.isLoaded ? scene.GetRootGameObjects() : Array.Empty<GameObject>();
        }

        // ======== 过渡 ========

        /// <summary>
        /// 过渡到新场景：加载新场景 → 激活 → 卸载旧场景。
        /// </summary>
        /// <param name="newScene">新场景名</param>
        /// <param name="oldScene">要卸载的旧场景名（可选，null 则保留）</param>
        /// <param name="onComplete">完成回调</param>
        public void TransitionTo(string newScene, string oldScene = null, Action onComplete = null)
        {
            LoadSceneAsync(newScene, () =>
            {
                if (!string.IsNullOrEmpty(oldScene))
                {
                    UnloadSceneAsync(oldScene, onComplete);
                }
                else
                {
                    onComplete?.Invoke();
                }
            });
        }


        // ======== 查询 ========

        /// <summary>检查场景是否已加载。</summary>
        public bool IsSceneLoaded(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            return ResolveScene(sceneName).isLoaded;
        }

        // ======== IEmberManager ========

        /// <summary>
        /// 由 ManagerCollector 自动调用的无参初始化。
        /// SceneManager 在 Init 阶段做最小准备，实际加载由业务层按需触发。
        /// </summary>
        void IEmberManager.Init()
        {
            _transitionGeneration++;
            _transitionRetired = false;
            _transitionLoad = null;
            IsLoading = false;
            Progress = 0;
            CurrentScene = null;
            EmberDebug.LogInit(TAG, "EmberSceneManager initialized.");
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

        private static UnityEngine.SceneManagement.Scene ResolveScene(string sceneName)
        {
            var scene = SceneManager.GetSceneByPath(sceneName);
            return scene.IsValid() ? scene : SceneManager.GetSceneByName(sceneName);
        }

        private void StartLoad(string sceneName, LoadSceneMode mode, Action onComplete)
        {
            if (_transitionRetired) return;
            IsLoading = true;
            Progress = 0f;
            CurrentScene = sceneName;

            var op = EmberResourceManager.Instance.LoadSceneAsync(sceneName, mode);
            if (op == null)
            {
                EmberDebug.LogError(TAG, $"EmberSceneManager: scene '{sceneName}' not found in Build Settings.");
                IsLoading = false;
                Progress = 1f;
                onComplete?.Invoke();
                return;
            }

            // allowSceneActivation = false 时加载停在 0.9，
            // 触发 OnBeforeActivate 后再激活
            op.allowSceneActivation = false;
            _transitionLoad = op;

            // 使用 UniTask 异步驱动加载流程（比协程性能更优）
            LoadAsync(op, sceneName, onComplete).Forget();
        }

        private async UniTask LoadAsync(AsyncOperation op, string sceneName, Action onComplete)
        {
            long generation = _transitionGeneration;
#if UNITY_EDITOR
            PublishObserved(EmberBroadcastEvent.SceneLoadStart, "SceneLoadStart");
#else
            EmberEventBus.OnNext(EmberBroadcastEvent.SceneLoadStart);
#endif

            // Phase 1: 等待加载到 0.9，更新真实进度
            while (op.progress < 0.9f && !IsRetired(generation))
            {
                Progress = op.progress;
                await UniTask.Yield(PlayerLoopTiming.Update);
            }

            if (!IsRetired(generation)) Progress = 0.9f;

            // Phase 2: OnBeforeActivate 回调（使用 TCS 桥接回调到 async/await）
            UnityEngine.SceneManagement.Scene scene = ResolveScene(sceneName);
            if (!IsRetired(generation) && OnBeforeActivate != null)
            {
                var tcs = new UniTaskCompletionSource();
                OnBeforeActivate.Invoke(scene, () =>
                {
                    tcs.TrySetResult();
                });
                while (!tcs.Task.Status.IsCompleted() && !IsRetired(generation))
                    await UniTask.Yield(PlayerLoopTiming.Update);
            }
            op.allowSceneActivation = true;

            // Phase 3: 等待场景激活完成
            while (!op.isDone)
                await UniTask.Yield(PlayerLoopTiming.Update);

            if (IsRetired(generation)) return;
            _transitionLoad = null;
            Progress = 1f;

            IsLoading = false;
#if UNITY_EDITOR
            PublishObserved(EmberBroadcastEvent.SceneLoaded, "SceneLoaded");
#else
            EmberEventBus.OnNext(EmberBroadcastEvent.SceneLoaded);
#endif
#if UNITY_EDITOR
            PublishObserved(EmberBroadcastEvent.SceneLoadDone, "SceneLoadDone");
#else
            EmberEventBus.OnNext(EmberBroadcastEvent.SceneLoadDone);
#endif
            onComplete?.Invoke();
        }

        /// <summary>
        /// EmberSingleton 销毁钩子。
        /// </summary>
        protected override void OnDestroy()
        {
            DestroyInternal();
        }

        /// <summary>
        /// 共享清理逻辑：广播 SceneUnloading 事件。
        /// 同时被 <see cref="IEmberManager.Destroy"/> 和 <see cref="OnDestroy"/> 调用。
        /// </summary>
        private void DestroyInternal()
        {
            RetireTransitions();
#if UNITY_EDITOR
            PublishObserved(EmberBroadcastEvent.SceneUnloading, "SceneUnloading");
#else
            EmberEventBus.OnNext(EmberBroadcastEvent.SceneUnloading);
#endif
        }

        #endregion
    }
}
