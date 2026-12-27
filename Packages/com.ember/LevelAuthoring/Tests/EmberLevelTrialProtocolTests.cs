using System;
using System.Collections.Generic;
using System.Reflection;
using Ember.LevelAuthoring.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>独立时钟和未完成任务模拟 Unity 原生退出与稍后进入的新轮。</summary>
    public sealed class EmberTrialShutdownTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void LateCompletionOrTimeoutCannotStopNextPlay(bool complete)
        {
            var wait=new EmberLevelTrialSession.ShutdownWait();
            var pending=new System.Threading.Tasks.TaskCompletionSource<bool>();
            bool playing=true;
            string diagnostic="new";
            void Stop(string error) { playing=false; diagnostic=error; }
            wait.Begin("old",4,pending.Task,10);
            Assert.IsTrue(wait.Poll("old",4,11,Stop));
            wait.Revoke();
            if (complete) pending.SetResult(true);
            Assert.IsFalse(wait.Poll(null,8,16,Stop));
            Assert.IsFalse(wait.Poll("new",8,16,Stop));
            foreach (var next in new[]{(owner:"old",generation:8),(owner:"new",generation:4),(owner:(string)null,generation:4)})
            {
                wait.Begin("old",4,pending.Task,10);
                Assert.IsFalse(wait.Poll(next.owner,next.generation,16,Stop));
                Assert.IsFalse(wait.Poll("old",4,17,Stop));
            }
            Assert.IsTrue(playing);
            Assert.AreEqual("new",diagnostic);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CurrentOwnerStopsOnce(bool complete)
        {
            var wait=new EmberLevelTrialSession.ShutdownWait();
            var pending=new System.Threading.Tasks.TaskCompletionSource<bool>();
            int stops=0;
            string diagnostic=null;
            void Stop(string error) { stops++; diagnostic=error; }
            wait.Begin("current",7,pending.Task,10);
            Assert.IsTrue(wait.Poll("current",7,14,Stop));
            Assert.Zero(stops);
            if (complete) pending.SetResult(true);
            Assert.IsTrue(wait.Poll("current",7,complete?14:15,Stop));
            Assert.IsFalse(wait.Poll("current",7,16,Stop));
            Assert.AreEqual(1,stops);
            if (complete) Assert.IsNull(diagnostic);
            else StringAssert.Contains("超时",diagnostic);
        }
    }

    /// <summary>不进入 Play、不切模板；使用纯协议适配器核验冻结身份、所有权和停止恢复。</summary>
    public sealed class EmberLevelTrialProtocolTests
    {
        #region 内部参数
        private const string Key = "Ember.LevelAuthoring.Trial";
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        private string _folder, _error;
        private Adapter _adapter;
        private UnityEngine.Object _selection;
        private sealed class Adapter : IEmberLevelAdapter
        {
            public string Id => "test.trial-protocol";
            public string UnavailableReason => null;
            public EmberLevelDescriptor level;
            public bool failStop;
            public int stops;
            public IEnumerable<EmberLevelDescriptor> Discover() { yield return level; }
            public IEnumerable<EmberLevelDiagnostic> Validate(EmberLevelDescriptor descriptor, EmberLevelTrialRequest request) { yield break; }
            public EmberLevelDescriptor Create(string folder, string name, EmberLevelDescriptor source) => throw new NotSupportedException();
            public void BeginTrial(EmberLevelTrialRequest frozen) => throw new NotSupportedException();
            public string TrialStatus => "fixture";
            public bool TrialReady => false;
            public bool IsCleaning => false;
            public void StopTrial() { stops++; if (failStop) throw new InvalidOperationException("injected-stop"); }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp] public void Setup()
        {
            if (EmberLevelTrialSession.Active || EditorApplication.isPlayingOrWillChangePlaymode
                || !string.IsNullOrEmpty(SessionState.GetString(Key + ".Retry", ""))) Assert.Ignore("用户试玩会话正在进行。");
            _error = SessionState.GetString(Key + ".Error", ""); _selection = Selection.activeObject;
            string root = Ember.Core.Editor.EmberProjectSetup.IsEmbeddedPackage()
                ? "Packages/com.ember/LevelAuthoring/Tests" : "Assets";
            string name = "EmberTrialProtocol-" + Guid.NewGuid().ToString("N");
            _folder = root + "/" + name;
            AssetDatabase.CreateFolder(root, name);
            var config = ScriptableObject.CreateInstance<EmberLevelMaterial>();
            AssetDatabase.CreateAsset(config, _folder + "/Config.asset");
            _adapter = new Adapter { level = new EmberLevelDescriptor { id = "fixture", adapterId = "test.trial-protocol",
                sceneGuid = "fixture-scene", configuration = config } };
            EmberLevelAdapters.Register(_adapter, "", () => true);
        }
        [TearDown] public void Teardown()
        {
            if (_adapter == null) return;
            typeof(EmberLevelTrialSession).GetField("_state", Private).SetValue(null, null);
            EmberLevelAdapters.Unregister(_adapter);
            SessionState.EraseString(Key); SessionState.EraseString(Key + ".Retry"); SessionState.EraseBool("Ember.LevelAuthoring.OwnsSceneRestore");
            EmberLevelTrialSession.ReportFailure(_error); Selection.activeObject = _selection;
            AssetDatabase.DeleteAsset(_folder);
        }
        [Test] public void GraphRequiresUniqueFreshIdentityAndTrialPolicy()
        {
            var selected = _adapter.level;
            var candidate = new EmberLevelDescriptor { id = selected.id, adapterId = selected.adapterId,
                sceneGuid = selected.sceneGuid, configuration = selected.configuration };
            var method = typeof(EmberRoomGraphService).GetMethod("UniqueTrial", Private);
            object ResolveGraph(params EmberLevelDescriptor[] rows) => method.Invoke(null, new object[] { rows, selected });
            Assert.AreSame(candidate, ResolveGraph(candidate));
            Assert.IsInstanceOf<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => ResolveGraph(candidate, selected)).InnerException);
            candidate.sceneGuid = "other";
            Assert.IsInstanceOf<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => ResolveGraph(candidate)).InnerException);
            Assert.Throws<InvalidOperationException>(() => EmberTrialSceneAccess.Capture(Request(), "", null));
            Assert.Throws<InvalidOperationException>(() => EmberTrialSceneAccess.Capture(Request(), "", (_, _) => true));
        }

        [Test] public void FrozenRetryRejectsReboundConfigurationAndChangedSource()
        {
            var request = Request();
            Assert.AreSame(_adapter.level, Resolve(request));
            var second = ScriptableObject.CreateInstance<EmberLevelMaterial>();
            AssetDatabase.CreateAsset(second, _folder + "/Second.asset");
            var first = _adapter.level.configuration; _adapter.level.configuration = second;
            var rebound = Assert.Throws<TargetInvocationException>(() => Resolve(request));
            StringAssert.Contains("换绑", rebound.InnerException.Message);
            _adapter.level.configuration = first;
            var serialized = new SerializedObject(first);
            serialized.FindProperty("_description").stringValue = "changed frozen configuration";
            serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(first);
            var changed = Assert.Throws<TargetInvocationException>(() => Resolve(request));
            StringAssert.Contains("冻结配置", changed.InnerException.Message);
        }
        [Test] public void RequestCopiesAndLateCallbacksCannotChangeCurrentOwner()
        {
            InstallState(Request());
            var copy = EmberLevelTrialSession.Request; copy.requestId = "tampered";
            Assert.AreEqual("current", EmberLevelTrialSession.Request.requestId);
            EmberLevelTrialSession.ReportFailure("current", "current-error");
            EmberLevelTrialSession.ReportFailure("old", "late-error");
            EmberLevelTrialSession.Stop("old");
            EmberLevelTrialSession.Retry("old");
            Assert.AreEqual("", SessionState.GetString(Key + ".Retry", ""));
            Assert.AreEqual("current-error", EmberLevelTrialSession.LastError);
            Assert.AreEqual(0, _adapter.stops); Assert.IsTrue(EmberLevelTrialSession.Active);
        }
        [Test] public void StopExceptionCancelsRetryAndQueuesEditorRestore()
        {
            InstallState(Request()); _adapter.failStop = true;
            SessionState.SetString(Key + ".Retry", "pending");
            Assert.DoesNotThrow(() => EmberLevelTrialSession.Stop("current"));
            Assert.AreEqual(1, _adapter.stops); StringAssert.Contains("injected-stop", EmberLevelTrialSession.LastError);
            Assert.AreEqual("", SessionState.GetString(Key + ".Retry", ""));
            // The EditMode runner owns its temporary unsaved scene; restoring it is not a legal Start precondition.
            // Actual saved-editor snapshot restoration is checked separately outside the test runner.
            var state = typeof(EmberLevelTrialSession).GetField("_state", Private).GetValue(null);
            Assert.IsTrue((bool)state.GetType().GetField("returning").GetValue(state));
            Assert.IsTrue(SessionState.GetBool("Ember.LevelAuthoring.OwnsSceneRestore", false));
        }
        [Test] public void InvalidatedTrialTickStopsThroughCurrentOwnerAndPreservesRestoreOwnership()
        {
            InstallState(Request());
            EmberLevelAdapters.Register(_adapter, "", () => false);
            typeof(EmberLevelTrialSession).GetMethod("Tick", Private).Invoke(null, null);
            Assert.AreEqual(1, _adapter.stops);
            var state = typeof(EmberLevelTrialSession).GetField("_state", Private).GetValue(null);
            Assert.IsTrue((bool)state.GetType().GetField("returning").GetValue(state));
            Assert.IsTrue(SessionState.GetBool("Ember.LevelAuthoring.OwnsSceneRestore", false));
            EmberLevelTrialSession.Stop("old-owner");
            Assert.AreEqual(1, _adapter.stops);
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberLevelTrialRequest Request() => new EmberLevelTrialRequest { requestId = "current", adapterId = _adapter.Id,
            levelId = _adapter.level.id, sceneGuid = _adapter.level.sceneGuid,
            configurationGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_adapter.level.configuration)),
            configurationHash = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(_adapter.level.configuration)).ToString() };
        private object Resolve(EmberLevelTrialRequest request) => typeof(EmberLevelTrialSession).GetMethod("ResolveRetry", Private).Invoke(null, new object[] { _adapter, request });
        private static void InstallState(EmberLevelTrialRequest request)
        {
            var type = typeof(EmberLevelTrialSession).GetNestedType("Snapshot", BindingFlags.NonPublic);
            var state = Activator.CreateInstance(type, true);
            type.GetField("request").SetValue(state, request);
            type.GetField("scenes").SetValue(state, EditorSceneManager.GetSceneManagerSetup());
            type.GetField("selection").SetValue(state, "");
            var view = SceneView.lastActiveSceneView;
            type.GetField("pivot").SetValue(state, view != null ? view.pivot : Vector3.zero);
            type.GetField("rotation").SetValue(state, view != null ? view.rotation : Quaternion.identity);
            type.GetField("size").SetValue(state, view != null ? view.size : 10f);
            type.GetField("mode2D").SetValue(state, view != null && view.in2DMode);
            type.GetField("orthographic").SetValue(state, view != null && view.orthographic);
            typeof(EmberLevelTrialSession).GetField("_state", Private).SetValue(null, state);
            SessionState.SetBool("Ember.LevelAuthoring.OwnsSceneRestore", true);
        }
        #endregion
    }
}
