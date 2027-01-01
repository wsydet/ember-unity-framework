using System;
using Selection=UnityEditor.Selection;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>跨域保存描述符和编辑现场；实际初始化/隔离由明确的适配器拥有。</summary>
    [InitializeOnLoad]
    public static partial class EmberLevelTrialSession
    {
        #region 内部参数
        private const string KEY = "Ember.LevelAuthoring.Trial";
        private const string RESTORE = "Ember.LevelAuthoring.OwnsSceneRestore";
        [Serializable] private sealed class Snapshot
        {
            public SceneSetup[] scenes;
            public string selection;
            public Vector3 pivot;
            public Quaternion rotation;
            public float size;
            public bool mode2D, orthographic;
            public EmberLevelTrialRequest request;
            public bool making, entered;
            public bool returning;
        }
        private static Snapshot _state;
        public static EmberMakingSession Making { get; private set; }
        private static bool _starting,_arrival;
        private static readonly ShutdownWait Shutdown=new();
        private static long _playGeneration;

        // 等待只控制发起停止的那一轮。Unity 原生退出后不再写入诊断或触碰 Play。
        internal sealed class ShutdownWait
        {
            private string _owner;
            private long _generation;
            private System.Threading.Tasks.Task _task;
            private double _limit;

            internal void Begin(string owner,long generation,System.Threading.Tasks.Task task,double now)
            {
                _owner=owner;
                _generation=generation;
                _task=task;
                _limit=now+5;
            }

            internal void Revoke()
            {
                _owner=null;
                _task=null;
            }

            internal bool Poll(string returningOwner,long generation,double now,Action<string> finish)
            {
                if (_task==null) return false;
                if (string.IsNullOrEmpty(returningOwner) || _owner!=returningOwner || _generation!=generation)
                {
                    Revoke();
                    return false;
                }
                if (!_task.IsCompleted && now<_limit) return true;
                var task=_task;
                Revoke();
                finish(task.IsCompletedSuccessfully?null:"等待退出超时或异常 "+task.Exception?.GetBaseException().Message);
                return true;
            }
        }
        public static EmberLevelTrialRequest Request => _state == null ? null : JsonUtility.FromJson<EmberLevelTrialRequest>(JsonUtility.ToJson(_state.request));
        public static bool Active => _state != null || Game!=null || Making?.IsAttached==true;
        public static string LastError { get; private set; }
        public static string Status => Making!=null ? "制作 · "+Making.Title : _state == null ? LastError ?? "编辑" : EmberLevelAdapters.GetForCleanup(_state.request.adapterId)?.TrialStatus ?? "缺少试玩适配器；可停止并恢复编辑现场。";
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static EmberLevelTrialSession()
        {
            string json = SessionState.GetString(KEY, "");
            if (!string.IsNullOrEmpty(json)) _state = JsonUtility.FromJson<Snapshot>(json);
            if (_state?.making==true && !EmberMakingTransfer.Find(_state.request))
            {
                _state=null;
                SessionState.EraseString(KEY);
                SessionState.EraseBool(RESTORE);
            }
            string error = SessionState.GetString(KEY + ".Error", ""); LastError = string.IsNullOrEmpty(error) ? null : error;
            EditorApplication.playModeStateChanged += OnPlay;
            EditorApplication.update += Tick;
        }
        private static void OnPlay(PlayModeStateChange state)
        {
            ++_playGeneration;
            if (state==PlayModeStateChange.EnteredEditMode) GameIds.Clear();
            if (state is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode)
            {
                if (Game!=null) Game.Dispose();
                else if (Making?.IsAttached==true) DetachGame();
            }
            Shutdown.Revoke();
            if (_state == null) return;
            if (_state.making)
            {
                if (state==PlayModeStateChange.ExitingEditMode) Making?.LeavingEditor();
                if (state==PlayModeStateChange.EnteredPlayMode)
                {
                    _arrival=Making==null && !_state.entered && !_state.returning;
                    Making?.Entered();
                }
                if (state==PlayModeStateChange.ExitingPlayMode) { _state.returning=true; Save(); }
                if (state is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode)
                    ReleaseMaking();
            }
            if (state == PlayModeStateChange.EnteredPlayMode) { _state.entered = true; Save(); }
            if (state == PlayModeStateChange.EnteredEditMode) { _state.returning = true; Save(); EditorApplication.delayCall += TryRestore; }
        }
        private static void Save() => SessionState.SetString(KEY, JsonUtility.ToJson(_state));
        private static void Tick()
        {
            using var batch = EmberExtensionProject.BeginCheckBatch();
            if (Game!=null && (!NormalPlay || !Game.Valid)) { Game.Dispose(); return; }
            if (Making?.IsAttached==true)
            {
                TickGame();
                return;
            }
            string returningOwner=_state is {making:true,returning:true} && EditorApplication.isPlaying
                ? _state.request.requestId : null;
            if (Shutdown.Poll(returningOwner,_playGeneration,EditorApplication.timeSinceStartup,FinishShutdown)) return;
            static void FinishShutdown(string error)
            {
                if (error!=null) ReportFailure(error);
                EditorApplication.isPlaying=false;
            }
            if (_state?.making==true && !_state.returning && Making==null)
            {
                try
                {
                    var t=EmberMakingTransfer.Find(_state.request);
                    if (!t || !t.Bound || !t.departed || t.claimed || t.returning ||
                        EditorApplication.timeSinceStartup>=t.deadline || EditorApplication.isCompiling)
                        throw new InvalidOperationException(!t?"制作移交已释放":
                            $"制作移交已失效，凭据 {t.Bound}，离域 {t.departed}，已领取 {t.claimed}，已退出 {t.returning}，剩余 {t.deadline-EditorApplication.timeSinceStartup:F1} 秒");
                    if (!_arrival || EditorApplication.isUpdating) return;
                    EmberWorkbenchSession.Shared.RestoreSample(t);
                    if (!EmberLevelAdapters.IsAvailable(_state.request.adapterId)) return;
                    _arrival=false;
                    Making=new EmberMakingSession(t);
                    Making.Resume();
                }
                catch (Exception e) { ReportFailure(e.Message); StopCurrent(); return; }
            }
            if (_state != null && !_state.returning && (!EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial) || !EmberLevelAdapters.IsAvailable(_state.request.adapterId)))
            { StopCurrent(); return; }
            if (_state?.making==true && !_state.returning)
            {
                try
                {
                    if (Making==null) throw new InvalidOperationException("制作凭据因域重载失效。");
                    Making.Tick();
                }
                catch (Exception ex) { ReportFailure(ex.Message); StopCurrent(); }
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (_state != null) { if (_state.returning) TryRestore(); return; }
            string retry = SessionState.GetString(KEY + ".Retry", "");
            if (string.IsNullOrEmpty(retry)) return;
            var request = JsonUtility.FromJson<EmberLevelTrialRequest>(retry);
            var adapter = EmberLevelAdapters.Get(request.adapterId);
            if (adapter?.IsCleaning == true) return;
            SessionState.EraseString(KEY + ".Retry");
            try
            {
                var level = ResolveRetry(adapter, request);
                Start(level, request.mode, request.position, request.checkpointId);
            }
            catch (Exception error) { ReportFailure(error.Message); }
        }
        private static EmberLevelDescriptor ResolveRetry(IEmberLevelAdapter adapter, EmberLevelTrialRequest request)
        {
            if (adapter == null) throw new InvalidOperationException("重试适配器已失效，请重新选择启动。");
            string config = AssetDatabase.GUIDToAssetPath(request.configurationGuid);
            if (string.IsNullOrEmpty(config) || AssetDatabase.GetAssetDependencyHash(config).ToString() != request.configurationHash)
                throw new InvalidOperationException("冻结配置已变化，请重新选择启动；重试不会静默捕获新配置。");
            var level = adapter.Discover().Single(l => l.id == request.levelId && l.sceneGuid == request.sceneGuid);
            if (level.adapterId != request.adapterId || AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level.configuration)) != request.configurationGuid)
                throw new InvalidOperationException("关卡发现结果已换绑配置或适配器，请重新选择启动。");
            return level;
        }
        private static void TryRestore()
        {
            if (_state == null || !_state.returning || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || EmberLevelAdapters.GetForCleanup(_state.request.adapterId)?.IsCleaning == true) return;
            try
            {
                Shutdown.Revoke();
                EditorSceneManager.RestoreSceneManagerSetup(_state.scenes);
                if (GlobalObjectId.TryParse(_state.selection, out var selected)) Selection.activeObject = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(selected);
                var view = SceneView.lastActiveSceneView;
                if (view != null) { view.in2DMode = _state.mode2D; view.LookAt(_state.pivot, _state.rotation, _state.size, _state.orthographic, true); }
                var transfer=_state.making?EmberMakingTransfer.Find(_state.request):null;
                _state = null; SessionState.EraseString(KEY); SessionState.EraseBool(RESTORE);
                if (transfer)
                {
                    try { transfer.Restore(); }
                    catch (Exception e) { ReportFailure("恢复工作台失败 "+e.Message); }
                }
            }
            catch (Exception error) { LastError = "编辑现场恢复失败；已保存内容保留：" + error.Message; EditorApplication.update -= Tick; }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void Start(EmberLevelDescriptor level, EmberLevelStartMode mode, Vector2 position, string checkpoint = "")
            => Launch(level,mode,position,checkpoint,null);

        public static void StartMaking(EmberRoomCanvas canvas, Vector2 feet)
            => StartMaking(canvas,feet,false);

        /// <summary>独立制作需要声明输入隔离的来源及房间面板。两参数入口仍在 Game 内编辑。</summary>
        public static void StartMaking(EmberRoomCanvas canvas,Vector2 feet,bool independent)
        {
            if (_starting || Active || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("已有运行请求");
            _starting=true;
            try
            {
                var owner=new EmberMakingSession(canvas,feet,independent);
                Launch(owner.Level,EmberLevelStartMode.Position,owner.Start.feet,"",owner);
            }
            finally { _starting=false; }
        }

        private static void ReleaseMaking()
        {
            var session=Making;
            Making=null;
            session?.Dispose();
            var t=EmberMakingTransfer.Find(Request);
            if (t && !t.returning)
            {
                try { t.Return(null,null); }
                catch (Exception e) { ReportFailure(e.Message); }
            }
        }

        private static void Launch(EmberLevelDescriptor level,EmberLevelStartMode mode,Vector2 position,string checkpoint,EmberMakingSession making)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial, true);
            if (Ember.Core.Editor.EmberBuildSceneRegistry.RequiresBootstrap)
                throw new System.InvalidOperationException("独立启动项目尚未接入关卡试玩。");
            if ((_starting && making==null) || Active || !string.IsNullOrEmpty(SessionState.GetString(KEY + ".Retry", ""))
                || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorUtility.scriptCompilationFailed)
                throw new InvalidOperationException("请等待上一轮试玩、导入或编译结束，并修复编译错误。");
            making?.RequireTransfer();
            if (making==null && EditorSettings.enterPlayModeOptionsEnabled && (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) != 0)
                throw new InvalidOperationException("本版试玩要求启用 Domain Reload；请在项目设置中恢复域重载。");
            var adapter = EmberLevelAdapters.Get(level?.adapterId) ?? throw new InvalidOperationException("缺少关卡适配器。");
            if (!EmberLevelAdapters.IsAvailable(adapter.Id)) throw new InvalidOperationException("关卡适配器所属模板或模块不可用。");
            if (!string.IsNullOrEmpty(adapter.UnavailableReason)) throw new InvalidOperationException(adapter.UnavailableReason);
            var request = new EmberLevelTrialRequest { requestId = Guid.NewGuid().ToString("N"), adapterId = level.adapterId,
                levelId = level.id, sceneGuid = level.sceneGuid, configurationGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(level.configuration)),
                mode = mode, position = position, checkpointId = checkpoint };
            var errors = adapter.Validate(level, making==null?request:Codec.Copy(request)).Where(d => d.Severity == EmberLevelSeverity.Error).ToArray();
            if (errors.Length != 0) throw new InvalidOperationException(string.Join("\n", errors.Select(d => d.Message)));
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
                if (EditorSceneManager.GetSceneAt(i).isDirty || string.IsNullOrEmpty(EditorSceneManager.GetSceneAt(i).path))
                    throw new InvalidOperationException("试玩前必须保存所有编辑场景；选择不保存时不会启动。");
            var dependencies = AssetDatabase.GetDependencies(new[] { level.ScenePath, AssetDatabase.GetAssetPath(level.configuration) }, true)
                .Select(AssetDatabase.LoadMainAssetAtPath).Where(asset => asset != null && EditorUtility.IsDirty(asset)).ToArray();
            if (dependencies.Length > 0 && !EditorUtility.DisplayDialog("保存试玩依赖", "本次试玩需要保存以下依赖：\n" +
                string.Join("\n", dependencies.Select(AssetDatabase.GetAssetPath)), "保存并试玩", "取消")) return;
            foreach (var asset in dependencies) AssetDatabase.SaveAssetIfDirty(asset);
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial, true);
            if (!ReferenceEquals(EmberLevelAdapters.Get(level.adapterId), adapter))
                throw new InvalidOperationException("试玩适配器或资格在准备期间变化，请重新选择启动。");
            request.configurationHash = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(level.configuration)).ToString();
            var view = SceneView.lastActiveSceneView;
            _state = new Snapshot { making=making!=null, scenes = EditorSceneManager.GetSceneManagerSetup(), request = request,
                selection = Selection.activeObject != null ? GlobalObjectId.GetGlobalObjectIdSlow(Selection.activeObject).ToString() : "",
                pivot = view != null ? view.pivot : Vector3.zero, rotation = view != null ? view.rotation : Quaternion.identity,
                size = view != null ? view.size : 10, mode2D = view != null && view.in2DMode, orthographic = view != null && view.orthographic };
            SessionState.SetBool(RESTORE, true); Save(); LastError = null; SessionState.EraseString(KEY + ".Error");
            try
            {
                Making=making;
                making?.Prepare(Request);
                EditorSceneManager.OpenScene(Ember.Core.Editor.EmberBuildSceneRegistry.ResolveBootstrap(), OpenSceneMode.Single);
                if (making!=null) making.EnterPlay();
                else adapter.BeginTrial(JsonUtility.FromJson<EmberLevelTrialRequest>(JsonUtility.ToJson(request)));
            }
            catch (Exception error)
            {
                ReportFailure("试玩准备失败：" + error.Message); _state.returning = true; Save();
                try { if (making!=null) ReleaseMaking(); else adapter.StopTrial(); }
                catch (Exception cleanup) { ReportFailure(LastError + "；清理失败：" + cleanup.Message); }
                TryRestore(); throw;
            }
        }
        public static void Stop()
        { SessionState.EraseString(KEY + ".Retry"); StopCurrent(); }
        private static void StopCurrent()
        {
            if (Game!=null) { Game.Dispose(); return; }
            if (Making?.IsAttached==true) { DetachGame(); return; }
            if (_state == null || _state.making && _state.returning) return;
            if (_state.making)
            {
                var owner=_state;
                long generation=_playGeneration;
                _state.returning=true;
                Save();
                ReleaseMaking();
                if (_state!=owner || generation!=_playGeneration) return;
                if (EditorApplication.isPlaying)
                {
                    var launchers=UnityEngine.Object.FindObjectsByType<Ember.Core.GameLauncher>();
                    if (launchers.Length==1)
                    {
                        try
                        {
                            var task=launchers[0].ShutdownFrameworkAsync();
                            if (_state!=owner || generation!=_playGeneration) return;
                            if (task!=null)
                            {
                                Shutdown.Begin(owner.request.requestId,generation,task,EditorApplication.timeSinceStartup);
                                return;
                            }
                        }
                        catch (Exception e)
                        {
                            if (_state!=owner || generation!=_playGeneration) return;
                            ReportFailure("停止异常 "+e.Message);
                        }
                    }
                }
                if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.isPlaying=false;
                return;
            }
            // 进入Play前取消可能没有EnteredEditMode事件；停止请求本身即进入恢复阶段。
            _state.returning = true; Save();
            var adapter = EmberLevelAdapters.GetForCleanup(_state.request.adapterId);
            try { if (adapter != null) adapter.StopTrial(); else EditorApplication.isPlaying = false; }
            catch (Exception error)
            {
                SessionState.EraseString(KEY + ".Retry");
                ReportFailure("试玩停止失败：" + error.Message);
                EditorApplication.isPlaying = false;
            }
        }
        /// <summary>适配器报告自己的启动/清理错误；恢复编辑现场后仍保留可行动诊断。</summary>
        public static void ReportFailure(string message)
        { LastError = message; SessionState.SetString(KEY + ".Error", message ?? ""); }
        /// <summary>异步回调必须带请求所有权；旧会话不得覆盖新会话诊断。</summary>
        public static void ReportFailure(string requestId, string message)
        { if (Active && (_state?.request.requestId ?? Making?.RequestId)==requestId) ReportFailure(message); }
        /// <summary>仅停止该请求；旧窗口或迟到回调不影响新会话。</summary>
        public static void Stop(string requestId)
        { if (requestId!=null && Active && (_state?.request.requestId ?? Making?.RequestId)==requestId) Stop(); }
        /// <summary>仅重试该请求；旧会话请求不能重启当前试玩。</summary>
        public static void Retry(string requestId)
        { if (_state != null && _state.request.requestId == requestId) Retry(); }
        public static void Retry()
        {
            EmberExtensionProject.ValidateCurrent();
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
            if (_state == null) throw new InvalidOperationException("当前没有试玩会话。");
            if (_state.making)
            {
                if (Making==null) throw new InvalidOperationException("制作请求已失效");
                Making.Retry();
                return;
            }
            SessionState.SetString(KEY + ".Retry", JsonUtility.ToJson(_state.request)); StopCurrent();
        }
        #endregion
    }
}
