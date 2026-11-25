using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Ember.BuildPipeline.Editor.Tests
{
    public sealed class EmberBuildTransactionTests
    {
        private string _root;
        private sealed class Fields : IEmberBuildFields
        {
            internal readonly Dictionary<string, string> values = new() { { "a", "original" }, { "b", "original" } };
            internal string failField;
            public string Read(string name) => values[name];
            public void Write(string name, string value) { if (name == failField) throw new IOException("injected field write failure"); values[name] = value; }
        }

        private sealed class Executor : IEmberPlayerExecutor
        {
            internal string mode;
            internal bool invoked;
            internal string statePath;
            // The external Player boundary includes platform/scene validation; this fixture tests the transaction.
            // Real scene/Profile preflight is exercised separately and never claimed by these synthetic artifacts.
            public void Validate(EmberBuildRequest request) => Directory.CreateDirectory(Path.GetDirectoryName(request.playerPath));
            public EmberPlayerOutcome Execute(EmberBuildRequest request)
            {
                invoked = true;
                if (mode == "throw") throw new IOException("injected executor exception");
                if (mode == "drift") File.WriteAllText(statePath, "external");
                if (mode == "cancel") return new EmberPlayerOutcome { result = BuildResult.Cancelled };
                EmberBuildRunner.ActiveResult.prepared = true; // simulated Prepare witness; never a Player claim
                File.WriteAllText(request.playerPath, "simulated test artifact");
                return new EmberPlayerOutcome { result = BuildResult.Succeeded, options = request.options };
            }
        }

        [SetUp] public void SetUp() { _root = Path.Combine(EmberBuildStateStore.WorkRoot, "test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_root); }
        [TearDown] public void TearDown() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

        [Test]
        public void PartialApplyAndRestoreFailuresDoNotSkipOtherFields()
        {
            var fields = new Fields(); var journal = new EmberBuildJournal();
            var transaction = new EmberBuildTransaction(Path.Combine(_root, "journal.json"), journal, fields);
            transaction.Add("a", "applied"); transaction.Add("b", "applied"); transaction.Save();
            fields.failField = "b"; Assert.Throws<IOException>(transaction.Apply);
            fields.failField = null; Assert.That(transaction.Restore(false), Is.Empty); Assert.That(fields.values["a"], Is.EqualTo("original"));
            transaction.Apply(); fields.failField = "a";
            Assert.That(transaction.Restore(false), Has.Length.EqualTo(1)); Assert.That(fields.values["b"], Is.EqualTo("original"));
            fields.failField = null; Assert.That(transaction.Restore(false), Is.Empty); transaction.Complete();
        }

        [Test]
        public void DurableJournalRestoresOnlyExpectedAppliedValue()
        {
            var fields = new Fields(); string path = Path.Combine(_root, "journal.json");
            var transaction = new EmberBuildTransaction(path, new EmberBuildJournal(), fields);
            transaction.Add("a", "applied"); transaction.Add("b", "applied"); transaction.Save(); transaction.Apply();
            fields.values["a"] = "user change";
            var resumed = new EmberBuildTransaction(path, EmberBuildStateStore.Read<EmberBuildJournal>(path), fields, true);
            Assert.That(resumed.Restore(false), Has.Length.EqualTo(1)); Assert.That(fields.values["a"], Is.EqualTo("user change")); Assert.That(fields.values["b"], Is.EqualTo("original"));
            Assert.That(File.Exists(path), Is.True);
        }

        [TestCase("success", "Succeeded", 1)] [TestCase("throw", "Failed", 0)] [TestCase("cancel", "Cancelled", 0)] [TestCase("drift", "Failed", 0)]
        public void ActualRunnerWithSimulatedExecutorRestoresAndCommitsOnce(string mode, string status, int number)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.StandaloneWindows64) Assert.Ignore("This fixture never switches the active target.");
            var fields = new EmberUnityBuildFields(); var before = new Dictionary<string, string>();
            foreach (string name in new[] { "bundleVersion", "development", "debugging", "profiler", "deep", "waitDebugger" }) before[name] = fields.Read(name);
            string statePath = Path.Combine(_root, "state.json");
            var executor = new Executor { mode = mode, statePath = statePath };
            string output = Path.Combine(EmberBuildStateStore.ProjectRoot, ".utmp/build-pipeline-tests", Path.GetFileName(_root));
            try
            {
                var result = EmberBuildRunner.RunWithExecutor(new EmberBuildSettings { appVersion = "1.2.3" }, new EmberBuildSelection { outputRoot = output }, executor, default, statePath, _root);
                Assert.That(executor.invoked, Is.True, string.Join("\n", result.errors));
                Assert.That(result.status, Is.EqualTo(status), string.Join("\n", result.errors));
                Assert.That(result.committedBuildNo, Is.EqualTo(number));
                Assert.That(result.recoveryRequired, Is.False, string.Join("\n", result.restorationErrors));
                foreach (var field in before) Assert.That(fields.Read(field.Key), Is.EqualTo(field.Value), field.Key);
                if (mode == "success")
                {
                    var state = EmberBuildStateStore.LoadState(statePath);
                    Assert.That(state.lastSuccessfulAttemptId, Is.EqualTo(result.request.attemptId)); Assert.That(state.lastSuccessfulResult.status, Is.EqualTo("Succeeded"));
                    Assert.That(state.lastSuccessfulBuildNo, Is.EqualTo(1));
                    Assert.That(EmberBuildStateStore.Next(state), Is.EqualTo(2));
                }
                else if (mode != "drift") Assert.That(File.Exists(statePath), Is.False);
            }
            finally { if (Directory.Exists(output)) Directory.Delete(output, true); }
        }

        [Test]
        public void PreflightFailureHasResultAndDoesNotInvokePlayer()
        {
            var executor = new Executor(); string statePath = Path.Combine(_root, "state.json");
            var result = EmberBuildRunner.RunWithExecutor(new EmberBuildSettings { appVersion = "invalid" }, new EmberBuildSelection(), executor, default, statePath, _root);
            Assert.That(result.status, Is.EqualTo("Failed")); Assert.That(executor.invoked, Is.False); Assert.That(File.Exists(result.resultPath), Is.True); Assert.That(File.Exists(statePath), Is.False);
        }
    }
}
