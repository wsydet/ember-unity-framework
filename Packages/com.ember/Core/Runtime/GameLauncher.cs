using System;
using System.Linq;
using Sirenix.OdinInspector;
using System.Threading.Tasks;
using UnityEngine;
using Ember.Basic;

#if UNITY_EDITOR
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Ember.RuntimeBlueprint.Editor")]
#endif
namespace Ember.Core
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class ExplicitBootstrapAttribute : Attribute { }

    /// <summary>
    /// 游戏启动器 —— 框架的集中入口点。
    ///
    /// 挂在初始场景的 GameBoot GameObject 上。在 Inspector 中拖入宿主节点：
    ///
    /// <b>Inspector 赋值（手动拖拽，零运行时开销）：</b>
    /// <code>
    /// GameBoot (挂 GameLauncher)
    /// ├── UIRoot      → 拖到 UIRoot 字段   (UI 宿主，RectTransform)
    /// ├── AudioHost   → 拖到 AudioHost 字段 (音频宿主)
    /// ├── InputHost   → 拖到 InputHost 字段 (输入宿主)
    /// ├── EventSystem → Unity EventSystem（可选）
    /// └── MainCamera  → 主摄像机（可选）
    /// </code>
    ///
    /// <b>启动流程：</b>
    /// 1. Awake:  ConfigureStateMachine() 注册 Init / Main / Gameplay 三个核心状态
    /// 2. Start:  InitState.OnEnter → DiscoverModules → InitializeAll → CoreReady → TransitionTo&lt;MainState&gt;
    /// 3. Update / LateUpdate / FixedUpdate: 驱动 EmberUpdateManager + 状态机 Tick
    ///
    /// 使用方式：
    /// - 创建 GameBoot GameObject，挂载此脚本
    /// - 在 GameBoot 下创建 UIRoot / AudioHost / InputHost 子节点
    /// - 拖入 Inspector 对应字段（不要用字符串查找）
    ///
    /// 参考 burner 的入口模式。
    /// </summary>
    public class GameLauncher : EmberBootBase<GameLauncher>
    {
        private const string ODIN_GROUP = "Game Launcher";

        #region 编辑器面板参数

        [FoldoutGroup(ODIN_GROUP, Expanded = true)]
        [BoxGroup(ODIN_GROUP + "/配置", ShowLabel = false)]
        [Title("宿主节点")]
        [Required("请拖入 UI 根节点")]
        [SerializeField] private GameObject _uiRoot;

        [BoxGroup(ODIN_GROUP + "/配置")]
        [Required("请拖入音频宿主")]
        [SerializeField] private GameObject _audioHost;

        [BoxGroup(ODIN_GROUP + "/配置")]
        [Required("请拖入输入宿主")]
        [SerializeField] private GameObject _inputHost;

        [BoxGroup(ODIN_GROUP + "/配置")]
        [Title("相机")]
        [Required("请拖入 UI 相机")]
        [SerializeField] private Camera _uiCamera;

        [BoxGroup(ODIN_GROUP + "/配置")]
        [Required("请拖入主相机")]
        [SerializeField] private Camera _mainCamera;

        #endregion

        // ============================================================

        #region 内部参数

        private const string TAG = LogTags.CoreGameLauncher;

        [FoldoutGroup(ODIN_GROUP)]
        [BoxGroup(ODIN_GROUP + "/运行时", ShowLabel = false)]
        [Title("运行时状态")]
        /// <summary>游戏状态机实例。</summary>
        [ShowInInspector, ReadOnly]
        [field: NonSerialized] public EmberStateMachine Fsm { get; private set; }

        [BoxGroup(ODIN_GROUP + "/运行时")]
        /// <summary>启动器是否已完成初始化。</summary>
        [ShowInInspector, ReadOnly, LabelText("已初始化")]
        public bool IsInitialized => Lifetime != null && Lifetime.IsReady && Fsm != null &&
            (_session == null || _session.IsCurrent);

        /// <summary>当前会话；跨脚本重载不会恢复。</summary>
        [field: NonSerialized] public EmberLifetime Lifetime { get; private set; }
        internal static GameLauncher Active { get; private set; }
        /// <summary>只查询现有会话，不创建启动器。</summary>
        public static EmberLifetime CurrentLifetime => Active != null ? Active.Lifetime : null;
        private Task _shutdownTask;

        [BoxGroup(ODIN_GROUP + "/运行时")]
        /// <summary>当前活跃的状态名。</summary>
        [ShowInInspector, ReadOnly, LabelText("当前状态")]
        private string CurrentState => Fsm?.Current?.Name ?? "—";

        public GameObject UIRoot => _uiRoot;
        public GameObject AudioHost => _audioHost;
        public GameObject InputHost => _inputHost;
        public Camera UICamera => _uiCamera;
        public Camera MainCamera => _mainCamera;

        /// <summary>是否已经开始退出流程（防止退出按钮连点重复封屏与重复清理）。</summary>
        private bool _isQuitting;

        #endregion

        // ============================================================

        #region 生命周期

        // ======== Awake / Start / Destroy ========

        /// <inheritdoc />
        private static Type _expected;
        private bool _booted;
        private EmberStartupDiscovery _discovery;
        internal int LastDiscoveryScanCount { get; private set; }
        [SerializeField] private bool _modeRequired;
        [SerializeField] private int _modeSchema;
        [SerializeField] private string _modeProject;
        [SerializeField] private EmberSceneModeConfig _modeConfig;
        [SerializeField, HideInInspector] private string _buildProof;
        [SerializeField, HideInInspector] private GameLauncher _buildLauncher;
        [SerializeField, HideInInspector] private EmberSceneModeConfig _buildConfig;
        private EmberModeSession _session;
        private EmberModeFactories _factories;
        private bool UsesModes => _modeRequired || _modeSchema != 0 || !string.IsNullOrEmpty(_modeProject) ||
            _modeConfig != null || EmberSceneModeBootstrap.Declared;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetExpectation()
        {
            _expected = null;
            EmberSceneModeBootstrap.Reset();
        }

        public static void ExpectLauncher<T>() where T : GameLauncher
            => _expected = _expected == null || _expected == typeof(T) ? typeof(T) : typeof(void);

        private static bool HasSingleLauncher()
        {
#if UNITY_6000_5_OR_NEWER
            return FindObjectsByType<GameLauncher>(FindObjectsInactive.Include).Length == 1;
#else
            return FindObjectsByType<GameLauncher>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 1;
#endif
        }

        protected override void OnBootAwake()
        {
            _booted = false;
            try
            {
                if (UsesModes && (GetType() != typeof(GameLauncher) || !isActiveAndEnabled ||
                    Active != null || !HasSingleLauncher()))
                    throw new InvalidOperationException("场景模式需要唯一默认启动器");
                bool marked = GetType().IsDefined(typeof(ExplicitBootstrapAttribute), false);
                if ((_expected != null || marked) && (!marked || _expected != GetType() || !isActiveAndEnabled ||
                    !HasSingleLauncher()))
                    throw new InvalidOperationException("启动器重复或类型不符：" + _expected);
                InitializeLauncher(gameObject.scene.path);
                if (marked)
                    foreach (var role in new[] { typeof(InitState), typeof(MainState), typeof(GameplayState), typeof(SettingsState) })
                    {
                        var state = Fsm.RegisteredStates.Single(role.IsInstanceOfType);
                        if ((state is MainState || state is GameplayState) &&
                            (!state.GetType().IsDefined(typeof(ExplicitBootstrapAttribute), false) || string.IsNullOrWhiteSpace(state.ScenePath)))
                            throw new InvalidOperationException("显式状态未标注或场景为空：" + role);
                    }
                _booted = true;
            }
            catch (Exception error)
            {
                EmberSceneModeBootstrap.ClearPending();
                _factories = null;
                EmberDebug.LogError(TAG, error.ToString());
                ShutdownFramework(EmberStopReason.InitializationFailed);
            }
        }

        private void InitializeLauncher(string startupPath)
        {
            Active = this;
            Lifetime = new EmberLifetime();
#if UNITY_EDITOR
            EmberDiagnostics.Reset(true);
            EmberDiagnostics.Startup.Add("Launcher · Starting");
#endif
            _shutdownTask = null;
            if (UsesModes)
            {
#if !UNITY_EDITOR
                if (string.IsNullOrEmpty(_buildProof)) throw new InvalidOperationException("启动场景缺少构建证明");
                var source = JsonUtility.FromJson<EmberPlayerSceneProof>(_buildProof);
                source.launcher = _buildLauncher;
                source.config = _buildConfig;
                EmberSceneModeBootstrap.RegisterProof(source);
#endif
                _session = EmberSceneModeBootstrap.Open(this, startupPath, _modeConfig, _modeRequired, _modeProject, _modeSchema, out _factories);
                EmberModuleCollector.Instance.BindModules(_factories.Modules);
                _session.Validate();
            }
            _isQuitting = false;
            EmberQuitCurtain.Reset();  // 同域重进 Play Mode 时清掉上一次的封屏标记
            EmberDebug.LoadConfig();  // 自动同步 SO 配置到 EmberFileLog
            EmberFileLog.Start();     // 启动后台写线程

            EmberDebug.LogInit(TAG, "GameLauncher: initializing framework...");

            // 创建状态机并注册所有游戏状态
            Fsm = new EmberStateMachine();
            _discovery = new EmberStartupDiscovery();
            using (_discovery.Enter())
                ConfigureStateMachine(Fsm);
            _factories = null;
            if (_session != null)
            {
                if (EmberSceneModeBootstrap.HasConflict) throw new InvalidOperationException("工厂重复登记");
                Fsm.BindMode(_session);
            }

            // Manager 初始化推迟到 InitState.OnEnter() 中执行（对齐 burner InitProcedure 模式）
            EmberDebug.LogFlow(TAG, "GameLauncher: state machine ready. Entering InitState...");
        }

        /// <inheritdoc />
        protected override void OnBootStart()
        {
            if (!_booted || Active != this || Lifetime == null || Lifetime.Cancellation.IsCancellationRequested) return;
            // InitState.OnEnter → InitializeAll → CoreReady → TransitionTo<MainState>
            try
            {
                _session?.Validate();
                using (_discovery.Enter())
                    Fsm.Start<InitState>(args: Fsm);
            }
            catch (Exception failure)
            {
                EmberDebug.LogError(TAG, failure.ToString());
                ShutdownFramework(EmberStopReason.InitializationFailed);
                return;
            }
            finally
            {
                if (_discovery != null) LastDiscoveryScanCount = _discovery.ScanCount;
#if UNITY_EDITOR
                EmberDiagnostics.Startup.Add($"发现 GetTypes ×{LastDiscoveryScanCount}");
#endif
                _discovery = null;
            }
            EmberDebug.LogInit(TAG, "GameLauncher: InitState complete, ticking...");
        }

        /// <inheritdoc />
        protected override void OnBootDestroy()
        {
            ShutdownFramework();
        }

        // ======== Update / LateUpdate / FixedUpdate ========

        /// <inheritdoc />
        protected override void OnBootUpdate()
        {
            if (!_booted || Active != this || Lifetime == null || Lifetime.Cancellation.IsCancellationRequested) return;
            if (!IsInitialized) return;

#if UNITY_EDITOR
            using (new EmberDiagnostics.Measure("EmberEventBus.FlushPostQueue()"))
#endif
                EmberEventBus.FlushPostQueue();  // 消费上一帧 PostNext 的延迟事件
            if (!IsInitialized) return;
#if UNITY_EDITOR
            using (new EmberDiagnostics.Measure("EmberUpdateManager.Instance.DoUpdate()"))
#endif
                EmberUpdateManager.Instance.DoUpdate();
            if (!IsInitialized) return;
#if UNITY_EDITOR
            using (new EmberDiagnostics.Measure("Fsm.Current?.OnUpdate()"))
#endif
                Fsm.Current?.OnUpdate();
        }

        /// <inheritdoc />
        protected override void OnBootLateUpdate()
        {
            if (!_booted || Active != this || Lifetime == null || Lifetime.Cancellation.IsCancellationRequested) return;
            if (!IsInitialized) return;

            EmberUpdateManager.Instance.DoLateUpdate();
        }

        /// <inheritdoc />
        protected override void OnBootFixedUpdate()
        {
            if (!_booted || Active != this || Lifetime == null || Lifetime.Cancellation.IsCancellationRequested) return;
            if (!IsInitialized) return;

            EmberUpdateManager.Instance.DoFixedUpdate();
        }

        // ======== Application 生命周期 ========

        /// <summary>应用获得/失去焦点。当前无需处理。</summary>
        protected override void OnBootApplicationFocus(bool hasFocus) { }

        /// <summary>应用暂停/恢复。当前无需处理。</summary>
        protected override void OnBootApplicationPause(bool pauseStatus) { }

        /// <summary>
        /// 应用退出。与 OnBootDestroy 形成双保险：部分平台 OnDestroy 不保证调用。
        /// 这里同样先封屏，覆盖「系统/窗口关闭」等不经过 <see cref="Quit"/> 的退出路径：
        /// 清理之后 Unity 仍可能渲染若干帧，没有封屏就会露出 3D 场景。
        /// </summary>
        protected override void OnBootApplicationQuit()
        {
            EmberQuitCurtain.Show();
            ShutdownFramework();
        }

        #endregion

        // ============================================================

        #region 内部方法

        /// <summary>
        /// 框架清理：先销毁可选业务 Module，再逆序销毁所有必要 Manager，
        /// 最后停止文件日志并重置初始化标志。
        /// 编辑器退出 Play Mode 和游戏代码调用 Quit() 共用此方法。
        /// </summary>
        internal void ShutdownFramework(EmberStopReason reason = EmberStopReason.Quit)
        {
            if (Lifetime == null || !Lifetime.BeginStop(reason)) return;
            bool success = true;
            try
            {
                Fsm?.StopTransitions();
                EmberEventBus.OnNext(EmberBroadcastEvent.CoreShutdown);
            }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            success &= Lifetime.AbortOwners();
            // Forced teardown cannot claim that Unity-context cleanup has completed.
            if (!Lifetime.WhenOwnersStopped.IsCompleted || Lifetime.WhenOwnersStopped.IsFaulted || Fsm?.IsTransitioning == true ||
                (_session != null && _session.Initial.Status != TaskStatus.RanToCompletion))
            {
                success = false;
                EmberDebug.LogWarning(TAG, "同步停止仍有异步所有权未确认；Unity 场景由退出接管，不能将此状态视为清理完成。");
            }
            try { if (EmberModuleCollector.TryGetInstance(out var modules)) modules.DestroyAll(); }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            try { if (EmberManagerCollector.TryGetInstance(out var managers)) managers.DestroyAll(); }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            finally
            {
                ReleaseMode();
                Fsm = null;
                EmberEventBus.ClearAllSubscribers();
                EmberBootSplashBridge.WaitForFadeOut = null;
                EmberFileLog.Stop();
                Lifetime.FinishStop(success);
                if (Active == this) Active = null;
            }
        }
        #endregion

        // ============================================================

        #region 外部方法

        /// <summary>
        /// 退出应用。顺序为：先执行退出封屏（3D 主相机转纯黑 + UI 不透明遮罩），
        /// 再执行框架清理（逆序销毁 Manager、刷写文件日志），
        /// 最后调用 <see cref="ApplicationQuitUtil.Quit"/> 退出应用或停止编辑器 Play Mode。
        ///
        /// 业务层应通过此方法退出，而不是直接调用 Application.Quit()。
        ///
        /// <para><b>为什么封屏必须在清理之前：</b>Unity 的 <c>Object.Destroy</c> 在
        /// 「当前 Update 之后、渲染之前」生效，而 PC 等平台的 <c>Application.Quit()</c> 之后仍会继续出帧。
        /// 若先清理再退出，就会出现「UI 已销毁、只剩 3D 场景」的穿帮帧
        /// （视觉小说等以 3D 场景承载 2D 画面的项目尤其明显）。
        /// 封屏与相机黑屏同帧生效，因此之后渲染的任何一帧都是全黑。</para>
        ///
        /// 编辑器中调用此方法会停止 Play Mode；手动停止 Play Mode 时，
        /// 由 <see cref="OnSingletonDestroy"/> 执行相同的框架清理。
        /// </summary>
        public void Quit()
        {
            if (_isQuitting) return;
            _isQuitting = true;

            EmberDebug.LogShutdown(TAG, $"GameLauncher: quit requested (exit branch: {ApplicationQuitUtil.DescribeBranch()}).");

            EmberQuitCurtain.Show();       // ① 封屏：3D 主相机纯黑 + UI 不透明遮罩（同帧生效）
            _ = QuitAfterStopAsync();
        }

        private void ReleaseMode()
        {
            if (_discovery != null) LastDiscoveryScanCount = _discovery.ScanCount;
            _discovery = null;
            if (_session == null) return;
            EmberSceneModeBootstrap.Close(_session, Fsm?.StopTransitionsAsync());
            _session = null;
        }

        private async Task QuitAfterStopAsync()
        {
            try { await ShutdownFrameworkAsync(); ApplicationQuitUtil.Quit(); }
            catch (Exception error) { EmberDebug.LogError(TAG, error.ToString()); }
        }

        /// <summary>正常停止入口；先撤销资格，等待转场及已登记所有者，再销毁 Module/Manager。不自动保存。</summary>
        public Task ShutdownFrameworkAsync(EmberStopReason reason = EmberStopReason.Quit)
        {
            if (_shutdownTask != null) return _shutdownTask;
            if (Lifetime == null) return Task.CompletedTask;
            if (!Lifetime.BeginStop(reason))
                return Lifetime.State == EmberLifetimeState.Stopped ? Task.CompletedTask
                    : Task.FromException(new InvalidOperationException("同步停止未确认异步所有权，不能报告停止成功。"));
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _shutdownTask = completion.Task;
            _ = ShutdownCoreAsync(completion);
            return _shutdownTask;
        }

        private async Task ShutdownCoreAsync(TaskCompletionSource<bool> completion)
        {
            bool success = true;
            var transitions = Fsm?.StopTransitionsAsync();
            try { EmberEventBus.OnNext(EmberBroadcastEvent.CoreShutdown); }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            success &= Lifetime.AbortOwners(false);
            try
            {
                // Await both even when one faults; never destroy managers while another owner is running.
                await Task.WhenAll(transitions ?? Task.CompletedTask, Lifetime.WhenOwnersStopped, _session?.Initial ?? Task.CompletedTask);
                if (transitions != null && transitions.Result != null &&
                    (transitions.Result.Status == EmberTransitionStatus.CleanupFailed ||
                     transitions.Result.Status == EmberTransitionStatus.CommitFailed))
                    success = false;
            }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            try { if (EmberModuleCollector.TryGetInstance(out var modules)) modules.DestroyAll(); }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            try { if (EmberManagerCollector.TryGetInstance(out var managers)) managers.DestroyAll(); }
            catch (Exception error) { success = false; EmberDebug.LogError(TAG, error.ToString()); }
            ReleaseMode();
            Fsm = null;
            EmberEventBus.ClearAllSubscribers();
            EmberBootSplashBridge.WaitForFadeOut = null;
            EmberFileLog.Stop();
            Lifetime.FinishStop(success);
            if (Active == this) Active = null;
            if (success) completion.TrySetResult(true);
            else completion.TrySetException(new InvalidOperationException("框架停止存在所有权清理失败。"));
        }

        /// <summary>
        /// 配置状态机 —— 注册所有游戏状态。
        ///
        /// 这是状态注册的<b>唯一入口</b>。未来可视化编辑器只需修改此方法内部的代码，
        /// 无需触碰 GameLauncher 的核心驱动逻辑（初始化顺序、Update 循环、销毁流程）。
        ///
        /// 扩展方式：
        /// <list type="bullet">
        ///   <item>手写：直接在此方法中调用 <c>fsm.Register(...)</c></item>
        ///   <item>可视化编辑器：代码生成器修改此方法体</item>
        ///   <item>继承：子类 override 此方法，调用 <c>base.ConfigureStateMachine(fsm)</c> 后追加自定义状态</item>
        /// </list>
        /// </summary>
        /// <param name="fsm">已创建的状态机实例</param>
        /// <summary>
        /// 创建 InitState 实例。自动发现游戏层的 GameInitState 子类；
        /// 如果不存在则返回框架默认 InitState。用户只需在游戏层创建
        /// <c>GameInitState : InitState</c>，无需修改任何框架代码。
        /// </summary>
        protected virtual InitState CreateInitState()
        {
            if (_session != null) return _factories.Init() ?? throw new InvalidOperationException("Init 工厂返回空");
            var found = FindSubclass<InitState>();
            return found != null ? (InitState)Activator.CreateInstance(found) : new InitState();
        }

        /// <summary>
        /// 创建 MainState 实例。自动发现游戏层的 GameMainState 子类；
        /// 如果不存在则返回框架默认 MainState。用户只需在游戏层创建
        /// <c>GameMainState : MainState</c>，无需修改任何框架代码。
        /// </summary>
        protected virtual MainState CreateMainState()
        {
            if (_session != null) return _factories.Main() ?? throw new InvalidOperationException("Main 工厂返回空");
            var found = FindSubclass<MainState>();
            return found != null ? (MainState)Activator.CreateInstance(found) : new MainState();
        }

        /// <summary>
        /// 创建 GameplayState 实例。自动发现游戏层的 GameGameplayState 子类；
        /// 如果不存在则返回框架默认 GameplayState。用户只需在游戏层创建
        /// <c>GameGameplayState : GameplayState</c>，无需修改任何框架代码。
        /// </summary>
        protected virtual GameplayState CreateGameplayState()
        {
            if (_session != null) return _factories.Gameplay() ?? throw new InvalidOperationException("Gameplay 工厂返回空");
            var found = FindSubclass<GameplayState>();
            return found != null ? (GameplayState)Activator.CreateInstance(found) : new GameplayState();
        }

        /// <summary>
        /// 创建 SettingsState 实例。自动发现游戏层的 GameSettingsState 子类；
        /// 如果不存在则返回框架默认 SettingsState。
        /// </summary>
        protected virtual SettingsState CreateSettingsState()
        {
            if (_session != null) return _factories.Settings() ?? throw new InvalidOperationException("Settings 工厂返回空");
            var found = FindSubclass<SettingsState>();
            return found != null ? (SettingsState)Activator.CreateInstance(found) : new SettingsState();
        }

        /// <summary>
        /// 在所有已加载的程序集中查找指定基类的非抽象子类。
        /// 安全处理 ReflectionTypeLoadException（缺失引用导致 GetTypes 抛出异常）。
        /// </summary>
        /// <typeparam name="T">基类类型</typeparam>
        /// <returns>找到的 Type，未找到返回 null</returns>
        private static Type FindSubclass<T>() where T : EmberGameState
        {
            var baseType = typeof(T);
            var candidates = new System.Collections.Generic.List<Type>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                foreach (var t in EmberStartupDiscovery.Types(asm, states: true))
                {
                    if (t != null && t.IsSubclassOf(baseType) && !t.IsAbstract && !t.IsDefined(typeof(ExplicitBootstrapAttribute), false))
                        candidates.Add(t);
                }
            }
            if (candidates.Count > 1)
                EmberDebug.LogWarning(TAG, $"{baseType.Name} 有多个候选，沿用首个：{string.Join(", ", candidates.Select(t => t.FullName))}");
            return candidates.FirstOrDefault();
        }

        protected virtual void ConfigureStateMachine(EmberStateMachine fsm)
        {
            // ============================================================
            // 框架核心三状态（始终注册，不可删除）
            // Init → Main → Gameplay，单机/网游通用
            // ============================================================
            if (_session != null)
            {
                var states = new EmberGameState[] { CreateInitState(), CreateMainState(), CreateGameplayState(), CreateSettingsState() };
                foreach (var state in states) fsm.Register(state);
                return;
            }
            fsm.Register(CreateInitState());
            fsm.Register(CreateMainState());
            fsm.Register(CreateGameplayState());
            fsm.Register(CreateSettingsState());

            // --- 业务状态注册 ---
            // 在下方注册自定义状态，例如：
            // fsm.Register(new LoginState());    // 网游：Init → Login → Main
            // fsm.Register(new BattleState());   // 玩法：Main → Battle → Main
            // --- 可视化编辑器生成区域 ---
        }

        #endregion
    }
}
