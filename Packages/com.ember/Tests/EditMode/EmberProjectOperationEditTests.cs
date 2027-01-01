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
        [UnityTest] public System.Collections.IEnumerator Load_AcceptsBeforeValidationAndQueriesBetweenUpdates()
        {
            var request = Prepare("load");
            int builds = 0;
            var preview = EmberProjectOperationService.PreviewForTest;
            EmberProjectOperationService.PreviewForTest = value => { builds++; return preview(value); };
            var accepted = Apply(request, false);
            Assert.AreEqual("accepted", accepted.status);
            Assert.AreEqual(0, builds);
            CollectionAssert.AreEqual(new[] { "requested", "accepted" }, accepted.events.Select(e => e.phase));
            File.WriteAllText(_input, "user edit");
            bool observed = false;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var result = Result(EmberProjectOperationService.GetOperation(_id));
                TestContext.Out.WriteLine($"{DateTime.UtcNow:o} {result.status} query={watch.ElapsedMilliseconds}ms");
                if (result.status == "accepted") continue;
                if (result.status == "validating")
                {
                    observed = true;
                    Assert.AreEqual("fixture", result.progress.target);
                    Assert.IsTrue(File.Exists(result.progress.path));
                    Assert.Throws<InvalidOperationException>(() => EmberProjectOperationGate.EnsureAvailable());
                    Assert.AreEqual("validating", Apply(request, false).status);
                    continue;
                }
                Assert.AreEqual("stale_preview", result.status);
                Assert.IsTrue(observed);
                Assert.AreEqual(1, builds);
                Assert.AreEqual(0, _commits);
                Assert.AreEqual("user edit", File.ReadAllText(_input));
                Assert.IsFalse(EmberTemplateLoadProgress.IsActive);
                yield break;
            }
            Assert.Fail("加载未按预期结束。");
        }

        [Test] public void Load_PostprocessFailureRetainsCommitAndProgressHistory()
        {
            EmberProjectOperationService.AfterCommitForTest = () => throw new IOException("import failed");
            var request = Prepare("load");
            var result = Apply(request);
            Assert.AreEqual("committed_postprocess_failed", result.status);
            Assert.IsTrue(result.filesCommitted);
            Assert.IsFalse(EmberTemplateLoadProgress.IsActive);
            Assert.IsTrue(File.ReadAllLines(result.progress.path).Length >= 2);
            Assert.AreEqual(result.status, Apply(request, false).status);
            Assert.AreEqual(1, _commits);
        }

        [Test] public void Load_ReloadDuringReadOnlyValidationReleasesOnlyBeforeParking()
        {
            var request = Prepare("load");
            Apply(request, false);
            var saved = EmberProjectOperationJournal.Read(_root, _id);
            saved.domainId = "previous-domain";
            saved.sceneStatus = "planned";
            EmberProjectOperationJournal.Phase(saved, "validating");
            Assert.AreEqual("stale_preview", Apply(request, false).status);
            Assert.IsEmpty(EmberProjectOperationGate.Owner);
            Assert.AreEqual(0, _commits);
            _id = Guid.NewGuid().ToString("N");
            Assert.AreEqual("accepted", Apply(Prepare("load"), false).status);
            saved = EmberProjectOperationJournal.Read(_root, _id);
            saved.domainId = "previous-domain";
            saved.sceneStatus = "planned";
            EmberProjectOperationJournal.Phase(saved, "validating");
            EmberProjectOperationJournal.Phase(saved, "preparing");
            Assert.AreEqual("interrupted_unknown", Result(EmberProjectOperationService.GetOperation(_id)).status);
            Assert.AreEqual(_id, EmberProjectOperationGate.Owner);
            Assert.AreEqual(0, _commits);
        }

        [Test] public void Load_ParkedImportFailureNeedsFreshCompilationThenSceneRestore()
        {
            var request = Prepare("load");
            EmberProjectOperationService.AfterCommitForTest = () => throw new IOException("import failed");
            var parent = Apply(request);
            parent.domainId = "previous-domain";
            parent.parkingHandle = "fixture-parking";
            parent.sceneStatus = "awaiting_import_compile";
            EmberProjectOperationGate.Reserve(_id);
            EmberProjectOperationJournal.Write(_root, parent);
            Assert.AreEqual("committed_postprocess_failed", Apply(request, false).status);
            Assert.AreEqual(_id, EmberProjectOperationGate.Owner);

            // 只模拟编译事件时间，不开关用户场景，也不覆盖真实编译会话。
            var now = DateTime.UtcNow;
            foreach (var e in parent.events) e.atUTC = now.AddMinutes(-5).ToString("o");
            EmberProjectOperationJournal.Write(_root, parent);
            // SessionState 中的 UTC 字符串经 DateTime.TryParse 后为本地时间，注入相同时间基准。
            DateTime Parsed(int minutes) => DateTime.Parse(now.AddMinutes(minutes).ToString("o"));
            EmberProjectOperationService.CompileForTest = (Parsed(-3), Parsed(-2), Parsed(-1));
            try
            {
                var observed = Apply(request, false);
                Assert.AreEqual("awaiting_scene_restore", observed.status);
                Assert.AreEqual("completed_observed", observed.compileStatus);
                Assert.AreEqual("import failed", observed.error.message);
                Assert.AreEqual(_id, EmberProjectOperationGate.Owner);
                Assert.AreEqual(1, _commits);
                observed.sceneStatus = "completed";
                EmberProjectOperationJournal.Phase(observed, "completed");
                Assert.AreEqual("completed", Apply(request, false).status);
                Assert.IsEmpty(EmberProjectOperationGate.Owner);
                Assert.AreEqual(1, _commits);
            }
            finally { EmberProjectOperationService.CompileForTest = null; }
        }

        [UnityTest] public System.Collections.IEnumerator RestoreScan_IncrementalPreviewOnlyPublishesCompletedToken()
        {
            var request = Request("scene_restore");
            var pending = Result(EmberProjectOperationService.BeginPreview(JsonUtility.ToJson(request)));
            Assert.AreEqual("preview_pending", pending.status);
            Assert.IsNull(EmberProjectOperationJournal.Read(_root, pending.previewToken, true));
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                var result = Result(EmberProjectOperationService.GetPreview(pending.previewToken));
                if (result.status == "preview_pending") continue;
                Assert.AreEqual("preview", result.status);
                Assert.AreEqual(pending.previewToken, result.previewToken);
                Assert.AreEqual("fixture", result.progress.target);
                Assert.IsFalse(EmberTemplateLoadProgress.IsActive);
                Assert.AreEqual(0, _commits);
                yield break;
            }
            Assert.Fail("预览未结束。");
        }

        [Test] public void RestoreScan_UsesRawBytesAndDoesNotReusePriorRound()
        {
            string tree = Path.Combine(_root, "skills");
            Directory.CreateDirectory(Path.Combine(tree, "empty"));
            string file = Path.Combine(tree, "Skill.md");
            File.WriteAllText(file, "abc");
            var stamp = File.GetLastWriteTimeUtc(file);
            var inputs = new[] { tree, _input, Path.Combine(tree, "missing"), tree };
            var snapshot = new EmberOperationInputScan(inputs).Read();
            Assert.AreEqual(3, snapshot.Count);
            foreach (string path in inputs)
                Assert.AreEqual(string.Join("\n", EmberTemplateRawTree.Capture(path).Nodes.Select(n => n.Key + "\t" + n.Value)), snapshot[path]);
            File.WriteAllText(file, "def");
            File.SetLastWriteTimeUtc(file, stamp);
            Assert.AreNotEqual(snapshot[tree], new EmberOperationInputScan(inputs).Read()[tree]);
        }

        [Test] public void RestoreScan_RejectsChangedIdentityAfterBackgroundCheckWithoutOpeningScenes()
        {
            string file = Path.Combine(_root, "Assets/Editor/EmberEditingTemplate.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, "old");
            var stamp = File.GetLastWriteTimeUtc(file);
            var scan = new EmberOperationInputScan(EmberProjectLoadSceneLifecycle.BusinessPaths(_root));
            var snapshot = scan.Read();
            var parent = new EmberOperationResult
            {
                projectRoot = _root, operationId = _id, action = "load", sceneStatus = "awaiting_scene_restore",
                loadedBusinessFingerprint = EmberProjectLoadSceneLifecycle.BusinessState(_root, snapshot)
            };
            File.WriteAllText(file, "new");
            File.SetLastWriteTimeUtc(file, stamp);
            EmberProjectOperationGate.Reserve(_id);
            var error = Assert.Throws<InvalidOperationException>(() => EmberProjectLoadSceneLifecycle.Restore(parent));
            StringAssert.Contains("scene_business_changed", error.Message);
            Assert.AreEqual("awaiting_scene_restore", parent.sceneStatus);
            Assert.AreEqual(_id, EmberProjectOperationGate.Owner);
            Assert.IsEmpty(parent.events);
            Assert.AreEqual(0, _commits);
        }

        [Test] public void RestoreScan_ReloadBeforeSceneWorkReturnsGateToParent()
        {
            string parentId = Guid.NewGuid().ToString("N");
            var parent = new EmberOperationResult { action = "load", projectRoot = _root, operationId = parentId,
                sceneStatus = "awaiting_scene_restore", sceneRestoreOperationId = _id };
            var child = new EmberOperationResult { action = "scene_restore", projectRoot = _root, operationId = _id,
                sceneStatus = "restore_planned", parentOperationId = parentId, domainId = "previous-domain" };
            EmberProjectOperationJournal.Phase(parent, "awaiting_scene_restore");
            EmberProjectOperationJournal.Phase(child, "requested");
            EmberProjectOperationJournal.Phase(child, "accepted");
            EmberProjectOperationJournal.Phase(child, "validating");
            EmberProjectOperationGate.Reserve(_id);
            try
            {
                var result = Result(EmberProjectOperationService.GetOperation(_id));
                Assert.AreEqual("stale_preview", result.status);
                Assert.AreEqual(parentId, EmberProjectOperationGate.Owner);
                Assert.AreEqual(0, _commits);
            }
            finally { EmberProjectOperationGate.Release(parentId); }
        }

        [Test] public void Load_ProgressDisposesOnConfirmationCancel()
        {
            Assert.Throws<OperationCanceledException>(() =>
            {
                using var progress = EmberTemplateLoadProgress.Begin("fixture");
                EmberTemplateLoadProgress.Report("检查模板");
                EmberTemplateLoadProgress.Hide();
                throw new OperationCanceledException();
            });
            Assert.IsFalse(EmberTemplateLoadProgress.IsActive);
            Assert.AreEqual("old", File.ReadAllText(_input));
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
        [Test] public void ScanBytes_ExactDigestAndExclusiveAccess()
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            foreach (int length in new[] { 0, 1, 4097, 1048577, 16777217 })
            {
                var bytes = new byte[length];
                if (length != 0) bytes[length - 1] = 123;
                File.WriteAllBytes(_input, bytes);
                string expected = "F:" + length + ":" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                Assert.AreEqual(expected, EmberTemplateRawTree.FileValue(_input));
                Assert.AreEqual(expected, EmberOperationInputScan.InputValue(_input.Replace('\\', '/')));
                using var stream = File.OpenRead(_input);
                Assert.AreEqual(expected, EmberTemplateRawTree.StreamValue(stream));
            }
            using var locked = File.Open(_input, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.Throws<IOException>(() => EmberTemplateRawTree.FileValue(_input));
            Assert.Throws<IOException>(() => EmberOperationInputScan.InputValue(_input));
        }

        [Test] public void ScanMeta_UsesSameGuidForBomAndLineEndings()
        {
            foreach (var encoding in new System.Text.Encoding[] { System.Text.Encoding.UTF8, System.Text.Encoding.Unicode })
            {
                File.WriteAllText(_input, "fileFormatVersion: 2\rguid: ABCDEF1234567890ABCDEF1234567890\r\n", encoding);
                var guid = EmberProjectSetup.ReadAssetGuidText(EmberProjectSetup.ReadScanText(_input));
                Assert.AreEqual("abcdef1234567890abcdef1234567890", guid);
                Assert.AreEqual(EmberProjectSetup.ReadAssetGuid(_input), guid);
            }
        }

        [Test] public void Gate_RechecksEarlierRevisionAndPreservesLatestPendingState()
        {
            var saved = new EmberOperationResult { projectRoot = _root, operationId = _id, action = "unload", status = "accepted" };
            EmberProjectOperationJournal.Write(_root, saved);
            saved.status = "awaiting_compile";
            saved.filesCommitted = true;
            EmberProjectOperationJournal.Write(_root, saved);
            string directory = Path.Combine(_root, ".utmp/ember-project-operations/operations");
            Assert.IsTrue(EmberUnloadJournal.Pending(EmberProjectOperationJournal.ReadForGate(_root, directory).Single()));
            string path = Path.Combine(directory, _id + ".json");
            var stamp = File.GetLastWriteTimeUtc(path);
            File.WriteAllText(path, File.ReadAllText(path).Replace(_id, Guid.NewGuid().ToString("N")));
            File.SetLastWriteTimeUtc(path, stamp);
            Assert.Throws<InvalidDataException>(() => EmberProjectOperationJournal.ReadForGate(_root, directory).ToArray());
        }

        [Test] public void Topology_TracksEmptyDirectoriesAndFilesWithoutWeakeningByteVerification()
        {
            var path = Path.Combine(_root, "tree");
            Directory.CreateDirectory(Path.Combine(path, "empty"));
            string file = Path.Combine(path, "file");
            File.WriteAllText(file, "a");
            var before = EmberTemplateRawTree.Capture(path);
            CollectionAssert.AreEqual(new[] { "", "empty", "file" }, EmberTemplateRawTree.Paths(path));
            before.Subtree("file").Verify(file);
            File.WriteAllText(file, "b");
            Assert.Throws<IOException>(() => before.Verify(path));
            Assert.Throws<IOException>(() => before.Subtree("file").Verify(file));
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
