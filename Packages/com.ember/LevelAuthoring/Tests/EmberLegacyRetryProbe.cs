using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using NUnit.Framework;
using Ember.LevelAuthoring.Editor.Editing;
using UnityEditor;
using UnityEngine;
using Trial=Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>已保存现场的同步协议短测。仅替身适配器，不进入播放或触发异步加载。</summary>
    public sealed class EmberLegacyRetryProbe : IEmberLevelAdapter
    {
        #region 内部参数
        private readonly List<string> _events=new();
        private EmberLevelDescriptor _level;
        public string Id { get; }="legacy-"+Guid.NewGuid().ToString("N");
        public string UnavailableReason=>null;
        public string TrialStatus=>"fixture";
        public bool TrialReady=>true;
        public bool IsCleaning { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public IEnumerable<EmberLevelDescriptor> Discover() { yield return _level; }
        public IEnumerable<EmberLevelDiagnostic> Validate(EmberLevelDescriptor level,EmberLevelTrialRequest request) =>
            Array.Empty<EmberLevelDiagnostic>();
        public EmberLevelDescriptor Create(string folder,string name,EmberLevelDescriptor source)=>throw new NotSupportedException();
        public void BeginTrial(EmberLevelTrialRequest request) => _events.Add("start "+request.requestId);
        public void StopTrial() { IsCleaning=true; _events.Add("stop "+Trial.Request.requestId); }

        public static string Probe()
        {
            if (Trial.Active || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || !EditorSettings.enterPlayModeOptionsEnabled ||
                UnityEngine.SceneManagement.SceneManager.sceneCount!=1 ||
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=EmberBuildSceneRegistry.ResolveBootstrap() ||
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any()) throw new InvalidOperationException();
            var mode=EmberSceneModeService.Resolve();
            var host=EmberWorkbenchSample.Hosts().First();
            if (EditorUtility.IsDirty(mode.Proof.Config) || AssetDatabase.GetDependencies(new[]{host.path,
                    AssetDatabase.GetAssetPath(mode.Proof.Config)},true).Any(p=>EditorUtility.IsDirty(AssetDatabase.LoadMainAssetAtPath(p))))
                throw new InvalidOperationException("请保留未存依赖");
            var adapter=new EmberLegacyRetryProbe();
            adapter._level=host.Level(adapter.Id);
            var error=Trial.LastError;
            var options=EditorSettings.enterPlayModeOptions;
            var tick=typeof(Trial).GetMethod("Tick",BindingFlags.NonPublic|BindingFlags.Static);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.LevelTrial);
            EmberLevelAdapters.Register(adapter,"",()=>true);
            try
            {
                EditorSettings.enterPlayModeOptionsEnabled=false;
                Trial.Start(adapter._level,EmberLevelStartMode.Entrance,Vector2.zero);
                string first=Trial.Request.requestId;
                Trial.Retry(first);
                tick.Invoke(null,null);
                Assert.AreEqual(first,Trial.Request.requestId);
                Assert.IsNull(Trial.Making);
                adapter._events.Add("cleanup held");
                adapter.IsCleaning=false;
                tick.Invoke(null,null);
                Assert.IsFalse(Trial.Active);
                adapter._events.Add("restored");
                tick.Invoke(null,null);
                string second=Trial.Request.requestId;
                Assert.AreNotEqual(first,second);
                Assert.AreEqual(5,adapter._events.Count);
                Trial.Stop(second);
                adapter.IsCleaning=false;
                tick.Invoke(null,null);
                Assert.IsFalse(Trial.Active);
                return string.Join(" / ",adapter._events);
            }
            finally
            {
                EditorSettings.enterPlayModeOptionsEnabled=true;
                EditorSettings.enterPlayModeOptions=options;
                if (Trial.Request?.adapterId==adapter.Id)
                {
                    Trial.Stop();
                    adapter.IsCleaning=false;
                    tick.Invoke(null,null);
                }
                EmberLevelAdapters.Unregister(adapter);
                Trial.ReportFailure(error);
            }
        }
        #endregion
    }
}
