using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using Ember.Core;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Game.Module;
using Game.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.LevelAuthoring.Editor
{
    [InitializeOnLoad]
    internal static class TopdownLevelTrial
    {
        #region 内部参数
        internal static string Status {get;private set;}="编辑";
        internal static bool Ready {get;private set;}
        internal static bool Cleaning {get;private set;}
        private const string OWNER = "Game.Topdown.Trial.Owner";
        private const string SIGNATURE = "Game.Topdown.Trial.Signature";

        internal static string CheckTarget(EmberLevelTrialRequest request, string path)
        {
            var mode = EmberSceneModeService.Resolve();
            mode.Check();
            if (request == null || request.adapterId != "topdown.level" ||
                !Guid.TryParseExact(request.requestId, "N", out _) || !Enum.IsDefined(typeof(EmberLevelStartMode), request.mode) ||
                mode.State != SceneModeState.Ready || mode.Proof.ProjectId != "topdown-2d" ||
                mode.Proof.Mode != EmberSceneMode.Example || !TopdownLevelAdapter.Available ||
                !mode.Required.Contains(path) || AssetDatabase.GUIDToAssetPath(request.sceneGuid) != path ||
                EditorUtility.IsDirty(mode.Proof.Config))
                throw new InvalidOperationException("试玩需要已接入的俯视示例和本组关卡。");
            var config = mode.Proof.Config;
            string scene = Path.GetFileNameWithoutExtension(path);
            if (request.levelId == "starter"
                ? config.Example.Gameplay.SceneName != scene || path != TopdownLevelIdentity.ExamplePath
                : !config.Extras.Any(x => x.Scope == EmberSceneScope.Example && x.Usage == EmberExtraUsage.Gameplay &&
                    x.Id == request.levelId && x.Scene.SceneName == scene))
                throw new InvalidOperationException("试玩目标未登记为示例玩法关卡。");
            return mode.Signature;
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static TopdownLevelTrial()
        {
            PlayerTrialBridge.HasRequest = () => EmberLevelTrialSession.Request?.adapterId == "topdown.level" ||
                SessionState.GetString(OWNER, "") != "";
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) PlayerTrialBridge.Cancel();
                if (state == PlayModeStateChange.EnteredEditMode) Finish();
            };
            var request=EmberLevelTrialSession.Request;
            if(request?.adapterId=="topdown.level"&&EditorApplication.isPlayingOrWillChangePlaymode)
                try { Configure(request); }
                catch (Exception e)
                {
                    Fail(e);
                    EditorApplication.delayCall += () =>
                    {
                        if (EmberLevelTrialSession.Request?.requestId == request.requestId) Stop();
                    };
                }
        }
        private static void Fail(Exception e){Status="试玩失败："+e.Message;EmberLevelTrialSession.ReportFailure(Status);}
        private static void Finish()
        {
            Ready = false;
            PlayerTrialBridge.Cancel();
            if (PlayerTrialBridge.RequestId != null && !PlayerDataModule.Instance.WhenStopped.IsCompleted)
            {
                Cleaning = true;
                long generation = PlayerTrialBridge.Generation;
                EditorApplication.delayCall += () =>
                {
                    if (Cleaning && generation == PlayerTrialBridge.Generation) Finish();
                };
                return;
            }
            PlayerTrialBridge.Clear();
            SessionState.EraseString(OWNER);
            SessionState.EraseString(SIGNATURE);
            Cleaning = false;
        }

        private static void Configure(EmberLevelTrialRequest request)
        {
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
            if(!TopdownLevelAdapter.Available)throw new InvalidOperationException("试玩模板或模块已失效。");
            var configPath=AssetDatabase.GUIDToAssetPath(request.configurationGuid);var config=AssetDatabase.LoadAssetAtPath<TopdownLevelDefinition>(configPath);
            if(config==null||config.Id!=request.levelId||AssetDatabase.AssetPathToGUID(config.ScenePath)!=request.sceneGuid||
                AssetDatabase.GetAssetDependencyHash(configPath).ToString()!=request.configurationHash)throw new InvalidOperationException("冻结的关卡身份或配置已改变，请重新发起试玩。");
            string path = AssetDatabase.GUIDToAssetPath(request.sceneGuid);
            string signature = CheckTarget(request, path);
            string payload = JsonUtility.ToJson(request);
            if (SessionState.GetString(OWNER, "") != payload || SessionState.GetString(SIGNATURE, "") != signature ||
                EditorUtility.IsDirty(config) || !config.Scheme)
                throw new InvalidOperationException("试玩请求代次或配置已变化。");
            Vector2? position=request.mode==EmberLevelStartMode.Position?request.position:null;
            if(request.mode==EmberLevelStartMode.Checkpoint)
            {
                var preview=EditorSceneManager.OpenPreviewScene(config.ScenePath);
                try{position=preview.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<TopdownInteraction>(true)).Single(i=>i.IsCheckpoint&&i.StableId==request.checkpointId).transform.position;}
                finally{EditorSceneManager.ClosePreviewScene(preview);}
            }
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TopdownTrials"));
            var root = Path.Combine(folder, request.requestId);
            if (Directory.Exists(root) || File.Exists(root) ||
                (File.GetAttributes(Path.GetDirectoryName(folder)) & FileAttributes.ReparsePoint) != 0 ||
                Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("试玩目录必须为本次独占的新目录。");
            var storage = ScriptableObject.CreateInstance<PlayerDataConfig>();
            storage.hideFlags = HideFlags.HideAndDontSave;
            storage.Configure("Progress", "ember.topdown2d.progress", new[] { 0 });
            long generation = PlayerTrialBridge.Generation + 1;
            void Validate(EmberSceneModeSnapshot snapshot)
            {
                EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
                if (!PlayerTrialBridge.Owns(generation) || PlayerTrialBridge.RequestId != request.requestId ||
                    SessionState.GetString(OWNER, "") != payload || SessionState.GetString(SIGNATURE, "") != signature ||
                    Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
                    JsonUtility.ToJson(EmberLevelTrialSession.Request) != payload || snapshot.Fingerprint != signature ||
                    CheckTarget(request, path) != signature || !config || EditorUtility.IsDirty(config) ||
                    AssetDatabase.GetAssetDependencyHash(configPath).ToString() != request.configurationHash ||
                    AssetDatabase.GUIDToAssetPath(request.configurationGuid) != configPath || config.Id != request.levelId ||
                    config.Scheme != PlayerTrialBridge.Scheme || Directory.Exists(root) || File.Exists(root))
                    throw new InvalidOperationException("试玩身份、配置或场景已变化，拒绝注入存档。");
            }
            PlayerTrialBridge.Configure(request.requestId, path, config.Scheme, position, storage, root, Validate,
                current => StartAfterIdle(current, request.levelId).Forget());
            Status="经 Framework 正式启动 · 开发存档："+root;Ready=false;
        }
        private static async UniTask Observe(long generation, EmberTransitionOperation operation)
        {
            try
            {
                var result=await operation.WhenInteractive;await UniTask.SwitchToMainThread();
                if (!PlayerTrialBridge.Owns(generation)) return;
                if(result.Status!=EmberTransitionStatus.Completed)throw new InvalidOperationException(result.Status+" "+result.Error);
                Ready=PlayerModule.Instance.HasSession;Status=Ready?"试玩可交互 · 存档与正式进度隔离":"试玩未交接玩家";
            }
            catch(Exception e){if(PlayerTrialBridge.Owns(generation))Fail(e);}
        }
        private static async UniTask StartAfterIdle(long generation, string levelId)
        {
            try
            {
                await UniTask.WaitUntil(()=>!EditorApplication.isPlaying||!PlayerTrialBridge.Owns(generation)||!GameLauncher.Instance.Fsm.IsTransitioning);
                if(!EditorApplication.isPlaying||!PlayerTrialBridge.Owns(generation))return;
                EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
                var flow = GameLauncher.Instance.Fsm;
                var pending = EmberLevelTrialSession.Request;
                if (pending?.requestId != PlayerTrialBridge.RequestId || pending.levelId != levelId ||
                    JsonUtility.ToJson(pending) != SessionState.GetString(OWNER, "") ||
                    CheckTarget(pending, PlayerTrialBridge.ScenePath) != flow.ModeSession.Snapshot.Fingerprint)
                    throw new InvalidOperationException("试玩准备期间请求已变化。");
                var operation = levelId == "starter" ? flow.RequestTransitionTo<GameplayState>()
                    : flow.RequestGameplayExtra(flow.ModeSession, levelId, null);
                await Observe(generation, operation);
            }
            catch(Exception e){if(PlayerTrialBridge.Owns(generation))Fail(e);}
        }
        private static async UniTask StopAsync()
        {
            long generation = PlayerTrialBridge.Generation;
            PlayerTrialBridge.Cancel();
            Cleaning=true;Ready=false;Status="等待试玩运行与已接受 I/O 停止…";
            try{if(GameLauncher.CurrentLifetime!=null)await GameLauncher.Instance.ShutdownFrameworkAsync();}
            catch(Exception e){if(PlayerTrialBridge.Generation == generation)Fail(e);}
            finally{await UniTask.SwitchToMainThread();if(generation == PlayerTrialBridge.Generation){Finish();EditorApplication.isPlaying=false;}}
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static void Begin(EmberLevelTrialRequest request)
        {EmberExtensionProject.Require(EmberExtensionProject.LevelTrial,true);TopdownLevelAdapter.RequireWrite();
            if (Cleaning || PlayerTrialBridge.RequestId != null || SessionState.GetString(OWNER, "") != "" ||
                JsonUtility.ToJson(request) != JsonUtility.ToJson(EmberLevelTrialSession.Request))
                throw new InvalidOperationException("上轮试玩仍在清理或请求已过期。");
            var signature = CheckTarget(request, AssetDatabase.GUIDToAssetPath(request.sceneGuid));
            SessionState.SetString(OWNER, JsonUtility.ToJson(request));
            SessionState.SetString(SIGNATURE, signature);
            try { Configure(request); EditorApplication.isPlaying = true; }
            catch { Finish(); throw; }
        }
        internal static void Stop()
        {
            if(Cleaning)return;
            if(!EditorApplication.isPlaying){Finish();EditorApplication.isPlaying=false;return;}
            StopAsync().Forget();
        }
        #endregion
    }
}
