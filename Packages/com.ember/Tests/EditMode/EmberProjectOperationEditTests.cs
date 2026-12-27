// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ember.UI.Tests
{
    /// <summary>协议/持久记录的隔离宿主；真实六类事务另以生产入口验证，不把宿主当业务验收。</summary>
    public sealed class EmberProjectOperationEditTests
    {
        #region 内部参数
        private string _root, _input, _id;
        private int _commits;
        private bool _noChange, _blocked;
        #endregion

        #region 内部方法
        private EmberOperationRequest Request(string action = "bump") => new EmberOperationRequest
        {
            schemaVersion = 1, projectRoot = _root, action = action, targetIds = new[] { "fixture" },
            parameters = new EmberOperationParameters(),
            authorization = new EmberOperationAuthorization { source = "isolated test authorization",
                actions = new[] { action }, targetIds = new[] { "fixture" }, paths = new[] { "fixture/data" }, backupSkillIds = Array.Empty<string>() }
        };
        private static EmberOperationResult Result(string json) => JsonUtility.FromJson<EmberOperationResult>(json);
        private EmberOperationRequest Prepare(string action = "bump")
        {
            var request = Request(action);
            var result = Result(EmberProjectOperationService.Preview(JsonUtility.ToJson(request)));
            request.previewToken = result.previewToken; request.operationId = _id;
            return request;
        }
        private EmberOperationResult Apply(EmberOperationRequest request, bool execute = true)
        {
            var result = Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(request)));
            if (execute && result.status == "accepted") EmberProjectOperationService.ExecutePendingForTest(request.operationId);
            return Result(EmberProjectOperationService.GetOperation(request.operationId));
        }
        #endregion

        #region 外部方法
        [SetUp] public void SetUp()
        {
            Assert.IsEmpty(EmberProjectOperationGate.Owner, "不接管真实项目活动操作");
            _root = Path.GetFullPath(Path.Combine("Library", "EO-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(_root); _input = Path.Combine(_root, "input"); File.WriteAllText(_input, "old");
            _id = Guid.NewGuid().ToString("N"); _commits = 0; _noChange = _blocked = false;
            EmberProjectOperationService.TestRoot = _root;
            EmberProjectOperationService.PreviewForTest = request => new EmberOperationResult
            {
                projectRoot = _root, action = request.action, targetIds = request.targetIds,
                inputFingerprint = EmberProjectOperationJournal.Digest(File.ReadAllText(_input) + JsonUtility.ToJson(request.parameters)),
                status = _blocked ? "needs_decision" : _noChange ? "no_change" : "preview",
                differences = _noChange ? Array.Empty<EmberOperationDifference>() : new[] { new EmberOperationDifference { path = "fixture/data", kind = "change" } },
                blockers = _blocked ? new[] { "owned_source_conflict" } : Array.Empty<string>(),
                backupSkillIds = Array.Empty<string>(), dirtyObjects = Array.Empty<string>()
            };
            EmberProjectOperationService.CommitForTest = request => { _commits++; File.WriteAllText(_input, "new"); };
        }
        [TearDown] public void TearDown()
        {
            EmberProjectOperationGate.Release(_id);
            EmberProjectOperationService.TestRoot = null; EmberProjectOperationService.PreviewForTest = null;
            EmberProjectOperationService.CommitForTest = null; EmberProjectOperationService.AfterCommitForTest = null;
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            { TestContext.Out.WriteLine("Retained operation fixture: " + _root); return; }
            Assert.IsTrue(_root.StartsWith(Path.GetFullPath("Library") + Path.DirectorySeparatorChar));
            Directory.Delete(_root, true);
        }
        [Test] public void Preview_LeavesInputAndFormalOutputUntouched()
        {
            var result = Result(EmberProjectOperationService.Preview(JsonUtility.ToJson(Request())));
            Assert.AreEqual("preview", result.status); Assert.AreEqual("old", File.ReadAllText(_input)); Assert.AreEqual(0, _commits);
            Assert.IsNotNull(EmberProjectOperationJournal.Read(_root, result.previewToken, true));
        }
        [Test] public void DerivedOperationReentryAndNoChangeDoNotCommitTwice()
        {
            var request = Prepare("derived_adapt");
            Assert.AreEqual("completed",Apply(request).status);
            Assert.AreEqual("completed",Apply(request).status);
            Assert.AreEqual(1,_commits);
            _id = Guid.NewGuid().ToString("N");
            _noChange = true;
            var repeated = Prepare("derived_adapt");
            Assert.AreEqual("no_change",Apply(repeated).status);
            Assert.AreEqual("no_change",Apply(repeated).status);
            Assert.AreEqual(1,_commits);
        }

        [Test] public void SameId_ReentryCommitsExactlyOnce()
        {
            var request = Prepare(); Apply(request, false);
            Assert.AreEqual("accepted", Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(request))).status);
            EmberProjectOperationService.ExecutePendingForTest(_id);
            Assert.AreEqual("completed", Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(request))).status);
            EmberProjectOperationService.ExecutePendingForTest(_id);
            Assert.AreEqual(1, _commits);
        }
        [Test] public void SameId_DifferentParametersRejected()
        {
            var request = Prepare(); Apply(request);
            request.parameters.bumpField = 1;
            StringAssert.Contains("operation_id_conflict", Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(request))).message);
            Assert.AreEqual(1, _commits);
        }
        [UnityTest] public System.Collections.IEnumerator ScheduledApply_EditorUpdateCompletesWithoutManualDrain()
        {
            var request = Prepare();
            Assert.AreEqual("accepted", Apply(request, false).status);
            for (int frame = 0; frame < 20 && _commits == 0; frame++) yield return null;
            Assert.AreEqual("completed", Result(EmberProjectOperationService.GetOperation(_id)).status);
            Assert.AreEqual(1, _commits);
            yield return null;
            Assert.AreEqual(1, _commits, "后续update或旧回调不能重放提交");
        }
        [Test] public void JournalReaderWithoutDeleteShare_DoesNotBlockCommittedProgress()
        {
            var request = Prepare(); Apply(request, false);
            string path = Path.Combine(_root, ".utmp/ember-project-operations/operations", _id + ".json");
            using (var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                EmberProjectOperationService.ExecutePendingForTest(_id);
                Assert.AreEqual("completed", Result(EmberProjectOperationService.GetOperation(_id)).status);
            }
            Assert.AreEqual(1, _commits);
        }
        [TestCase("before_accept")][TestCase("after_accept")]
        public void StaleInput_RejectsWithoutCommit(string boundary)
        {
            var request = Prepare();
            if (boundary == "after_accept") Apply(request, false);
            File.WriteAllText(_input, "external");
            EmberOperationResult result;
            if (boundary == "after_accept")
            { EmberProjectOperationService.ExecutePendingForTest(_id); result = Result(EmberProjectOperationService.GetOperation(_id)); }
            else result = Apply(request);
            Assert.AreEqual("stale_preview", result.status); Assert.AreEqual(0, _commits); Assert.AreEqual("external", File.ReadAllText(_input));
        }
        [Test] public void SealedSameContent_NoChangeDoesNotCommit()
        {
            _noChange = true; Assert.AreEqual("no_change", Apply(Prepare()).status); Assert.AreEqual(0, _commits);
        }
        [Test] public void Conflict_ReturnsDecisionAndNeverCommits()
        {
            _blocked = true; Assert.AreEqual("needs_decision", Apply(Prepare()).status); Assert.AreEqual(0, _commits);
        }
        [Test] public void MissingPathAuthorization_RejectsBeforeAcceptance()
        {
            var request = Prepare(); request.authorization.paths = Array.Empty<string>();
            var result = Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(request)));
            Assert.AreEqual("needs_decision", result.status); Assert.AreEqual(0, _commits); Assert.IsEmpty(EmberProjectOperationGate.Owner);
        }
        [Test] public void AcceptedOperation_BlocksGuiAndOtherSession()
        {
            var request = Prepare(); Apply(request, false);
            Assert.Throws<InvalidOperationException>(() => EmberProjectOperationGate.EnsureAvailable());
            var other = Prepare(); other.operationId = Guid.NewGuid().ToString("N");
            Assert.AreEqual("needs_decision", Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(other))).status);
            EmberProjectOperationService.ExecutePendingForTest(_id); Assert.AreEqual(1, _commits);
        }
        [Test] public void PostprocessFailure_PreservesCommittedResultAndDoesNotReplay()
        {
            EmberProjectOperationService.AfterCommitForTest = () => throw new IOException("postprocess");
            var request = Prepare(); var result = Apply(request);
            Assert.AreEqual("committed_postprocess_failed", result.status); Assert.IsTrue(result.filesCommitted);
            EmberProjectOperationService.Apply(JsonUtility.ToJson(request)); Assert.AreEqual(1, _commits);
        }
        [TestCase("accepted")][TestCase("committing")]
        public void DomainChangedUnknown_QueryDoesNotReplayOrRelease(string phase)
        {
            var request = Prepare(); Apply(request, false);
            if (phase == "committing") File.WriteAllText(_input, "committed-before-journal");
            var saved = EmberProjectOperationJournal.Read(_root, _id); saved.domainId = "previous-domain"; saved.status = phase;
            EmberProjectOperationJournal.Write(_root, saved);
            var result = Result(EmberProjectOperationService.GetOperation(_id));
            Assert.AreEqual("interrupted_unknown", result.status); Assert.AreEqual(0, _commits); Assert.AreEqual(_id, EmberProjectOperationGate.Owner);
            Assert.AreEqual(phase == "committing" ? "committed-before-journal" : "old", File.ReadAllText(_input));
        }
        [Test] public void CommittedAcrossReload_QueryCompletesWithoutReplaying()
        {
            var request = Prepare(); Apply(request, false); File.WriteAllText(_input, "committed-marker");
            var saved = EmberProjectOperationJournal.Read(_root, _id);
            saved.filesCommitted = true; saved.domainId = "previous-domain"; saved.status = "committed"; saved.cleanupStatus = "completed";
            EmberProjectOperationJournal.Write(_root, saved);
            var result = Result(EmberProjectOperationService.GetOperation(_id));
            Assert.AreEqual("completed", result.status); Assert.AreEqual(0, _commits);
            Assert.AreEqual("committed-marker", File.ReadAllText(_input)); Assert.IsEmpty(EmberProjectOperationGate.Owner);
        }
        [Test] public void ParentSuccessThenLoadFailure_RetainsFirstIndependentResult()
        {
            var first = Prepare("parent_sync"); Assert.AreEqual("completed", Apply(first).status);
            string firstId = _id; _id = Guid.NewGuid().ToString("N");
            EmberProjectOperationService.CommitForTest = _ => throw new IOException("load failed before file commit");
            Assert.AreEqual("failed_rolled_back", Apply(Prepare("load")).status);
            Assert.AreEqual("completed", Result(EmberProjectOperationService.GetOperation(firstId)).status);
            Assert.AreEqual("new", File.ReadAllText(_input)); Assert.AreEqual(1, _commits);
        }
        [TestCase(false)][TestCase(true)] public void UnknownJournalSchema_PreservedWithoutOverwrite(bool missing)
        {
            var request = Prepare(); Apply(request, false);
            string path = Path.Combine(_root, ".utmp/ember-project-operations/operations", _id + ".json");
            string modified = File.ReadAllText(path).Replace("\"schemaVersion\": 1", missing ? "\"otherSchema\": 1" : "\"schemaVersion\": 99"); File.WriteAllText(path, modified);
            Assert.AreEqual("needs_decision", Result(EmberProjectOperationService.GetOperation(_id)).status);
            Assert.AreEqual(modified, File.ReadAllText(path)); Assert.AreEqual(0, _commits);
        }
        [Test] public void PendingRecovery_BlocksNewWritesEvenWithoutSessionOwner()
        {
            var saved = new EmberOperationResult { projectRoot = _root, operationId = Guid.NewGuid().ToString("N"), status = "recovery_required" };
            EmberProjectOperationJournal.Write(_root, saved);
            Assert.AreEqual("needs_decision", Result(EmberProjectOperationService.Apply(JsonUtility.ToJson(Prepare()))).status);
            Assert.AreEqual(0, _commits);
        }
        [Test] public void ErrorJournal_FlattensDeepAggregateWithoutLosingPathsOrSharedChildren()
        {
            Exception leaf = new IOException("native move refused"); leaf.Data["EmberCommitPath"] = "owned/baseline/backup";
            Exception chain = leaf; for (int i = 0; i < 24; i++) chain = new InvalidOperationException("level-" + i, chain);
            var aggregate = new AggregateException("commit and rollback", chain, leaf);
            var result = new EmberOperationResult(); EmberProjectOperationJournal.CaptureError(result, aggregate);
            string json = JsonUtility.ToJson(result); var restored = JsonUtility.FromJson<EmberOperationResult>(json);
            Assert.AreEqual(27, restored.errors.Length); Assert.AreEqual(-1, restored.errors[0].parentIndex);
            Assert.IsTrue(restored.errors.Any(e => e.data.Any(d => d.Contains("owned/baseline/backup"))));
            Assert.IsTrue(restored.errors.Any(e => e.referenceIndex >= 0));
            Assert.IsTrue(restored.errors.All(e => e.type != null && e.hresult != 0));
        }
        #endregion
    }
}
