using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.UI.Tests
{
    public sealed class EmberReplacementSceneEditTests
    {
        private string _host;
        private Scene _runnerHost;

        [OneTimeSetUp]
        public void PrepareHost()
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || EmberProjectValidationService.HasUnsavedScenes())
                Assert.Ignore("只在空闲的框架测试环境运行。");
            var active = SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(active.path)) return;
            var type = typeof(UnityEditor.TestTools.TestRunner.Api.TestRunnerApi).Assembly
                .GetType("UnityEditor.TestTools.TestRunner.TestRun.TestJobDataHolder");
            var holder = type.GetProperty("instance", System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy).GetValue(null);
            var run = ((System.Collections.IEnumerable)type.GetField("TestRuns").GetValue(holder)).Cast<object>()
                .Single(r => (bool)r.GetType().GetField("isRunning").GetValue(r));
            Assert.AreEqual(active, (Scene)run.GetType().GetField("InitTestScene").GetValue(run));
            Assert.IsTrue(SceneManager.sceneCount == 1 && !active.isDirty && PrefabStageUtility.GetCurrentPrefabStage() == null);
            _host = "Assets/EmberParkingHost-" + Guid.NewGuid().ToString("N") + ".unity";
            _runnerHost = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Assert.IsTrue(EditorSceneManager.SaveScene(_runnerHost, _host));
        }

        [OneTimeTearDown]
        public void CleanupHost()
        {
            if (_host == null) return;
            Assert.IsTrue(_runnerHost.IsValid() && !_runnerHost.isDirty && SceneManager.sceneCount == 1);
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(_host);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ParkingReopensDiskVersionWithoutClosingOtherScenes(bool committed)
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || EmberProjectValidationService.HasUnsavedScenes())
                Assert.Ignore("只在空闲的框架测试环境运行。");
            var prior = SceneManager.GetActiveScene();
            var path = "Assets/EmberParkingTest-" + Guid.NewGuid().ToString("N") + ".unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                Assert.AreEqual(scene, SceneManager.GetActiveScene());
                var obj = new GameObject("EmberBeforeReplacement");
                SceneManager.MoveGameObjectToScene(obj, scene);
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
                var plan = EmberReplacementScenes.Fixture(path);
                EditorSceneManager.MarkSceneDirty(scene);
                Assert.Throws<IOException>(() => plan.Park());
                Assert.IsTrue(scene.isLoaded && scene.isDirty);
                Assert.IsTrue(EditorSceneManager.SaveScene(scene));
                plan = EmberReplacementScenes.Fixture(path);
                try
                {
                    plan.Park();
                    Assert.IsFalse(SceneManager.GetSceneByPath(path).IsValid());
                    Assert.IsTrue(prior.isLoaded);
                    if (committed)
                    {
                        string yaml = File.ReadAllText(path);
                        StringAssert.Contains("EmberBeforeReplacement", yaml);
                        File.WriteAllText(path, yaml.Replace("EmberBeforeReplacement", "EmberAfterReplacement"));
                    }
                }
                finally { plan.Restore(committed); }
                var restored = SceneManager.GetSceneByPath(path);
                Assert.AreEqual(restored, SceneManager.GetActiveScene());
                Assert.AreEqual(committed ? "EmberAfterReplacement" : "EmberBeforeReplacement",
                    restored.GetRootGameObjects().Single().name);
                Assert.IsTrue(prior.isLoaded);
            }
            finally
            {
                if (prior.IsValid()) SceneManager.SetActiveScene(prior);
                var current = SceneManager.GetSceneByPath(path);
                if (current.IsValid()) EditorSceneManager.CloseScene(current, true);
                else if (scene.IsValid()) EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
