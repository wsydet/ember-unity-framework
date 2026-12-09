// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed partial class EmberTemplatePatchEditTests
    {
        #region 内部方法
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        private static SafeFileHandle HoldPatchPath(string path)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows 文件共享语义");
            var handle = CreateFileW(PatchObservation.Native(path), 0x80000000, 3, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), path);
            return handle;
        }
        private TemplateInfo ChangedPatch()
        {
            Asset(_source, "Game/Shared.txt", "new");
            return Info("1.2.1");
        }
        private void SeedPatchSkills(string body)
        {
            string relative = EmberAISkillInstaller.TemplateSourceDirectory;
            var definitions = Enumerable.Range(0, 9).Select(i => new EmberAISkillInstaller.Definition
                { id = "ember-patch-" + i, templateId = "fixture", minimumFrameworkVersion = "0.14.4", minimumTemplateVersion = "1.2.0" }).ToArray();
            foreach (var definition in definitions)
                Asset(_source, relative + "/" + definition.id + "/SKILL.md", "---\nname: " + definition.id + "\ndescription: patch lifecycle fixture\n---\n" + body);
            Asset(_source, relative + "/catalog.json", JsonUtility.ToJson(new EmberAISkillInstaller.Catalog { schemaVersion = 2, skills = definitions }));
            foreach (string directory in Directory.GetDirectories(Path.Combine(_source, "Game"), "*", SearchOption.AllDirectories))
                if (!File.Exists(directory + ".meta")) File.WriteAllText(directory + ".meta", Meta(true));
        }
        private static Exception PatchFailure(TestDelegate action)
        {
            try { action(); } catch (Exception error) { return error; }
            Assert.Fail("预期事务失败。"); return null;
        }
        #endregion

        #region 外部方法
        [TestCase(true)]
        [TestCase(false)]
        public void PatchDeploymentRecordMeta_DefaultWindowsCommitPreservesBytes(bool withMeta)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows projection");
            string meta = Meta(false);
            if (withMeta) Write(_project, RecordPath + ".meta", meta);
            var metaRaw = EmberTemplateRawTree.Capture(Path.Combine(_project, RecordPath + ".meta"));
            var next = ChangedPatch();
            EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null);
            metaRaw.Verify(Path.Combine(_project, RecordPath + ".meta"));
            Assert.AreEqual("new", Read("Assets/Game/Shared.txt"));
            Assert.AreEqual(next.contentHash, Record().contentHash);
            if (withMeta) Assert.AreEqual(meta, Read(RecordPath + ".meta"));
            else Assert.IsFalse(File.Exists(Path.Combine(_project, RecordPath + ".meta")));
        }

        [TestCase("Game")][TestCase("Resources")][TestCase("Ember/Editor")]
        [TestCase("Settings")][TestCase("GameResource")]
        public void PatchBusinessRootOrphanMeta_IsRejected(string root)
        {
            Write(_project, "Assets/" + root + "/Orphan.txt.meta", Meta(false));
            var next = ChangedPatch(); string before = Fingerprint();
            var error = PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null));
            StringAssert.Contains("孤立", error.ToString());
            Assert.AreEqual(before, Fingerprint());
        }

        [TestCase("record")][TestCase("baseline")]
        public void PatchFinalAuxiliaryProjection_DetectsIncorrectPlacementAndRetainsRecovery(string kind)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows projection");
            Write(_project, RecordPath + ".meta", Meta(false));
            string relative = kind == "record" ? RecordPath : EmberProjectSetup.DeploymentBaselinePath + "/template.json";
            byte[] original = File.ReadAllBytes(Path.Combine(_project, relative));
            var next = ChangedPatch(); var plan = Plan(next); bool hit = false;
            EmberTemplateCommitOptions options = null;
            var error = PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o =>
            {
                options = o;
                var validate = o.FinalValidation;
                o.FinalValidation = () =>
                {
                    hit = true;
                    Write(_project, relative, "{}");
                    validate();
                };
            }));
            Assert.IsTrue(hit); StringAssert.Contains("原始字节", error.ToString());
            // 外部改写的新内容不能由回滚静默删除；旧原稿必须保存在 Recovery。
            Assert.IsTrue(options.RetainStage);
            Assert.IsTrue(File.Exists(options.RecoveryReceiptPath));
            Assert.IsTrue(Directory.GetFiles(Path.Combine(options.StageRoot, "Recovery~"), "*", SearchOption.AllDirectories)
                .Any(p => File.ReadAllBytes(p).SequenceEqual(original)));
        }

        [Test]
        public void PatchCommonBaselineDirectory_NoDeleteHandleRemainsInPlace()
        {
            var next = ChangedPatch(); var plan = Plan(next);
            using var held = HoldPatchPath(Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath));
            EmberTemplateCommitOptions options = null;
            EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o => options = o);
            Assert.AreEqual("new", Read("Assets/Game/Shared.txt"));
            Assert.AreEqual(next.contentHash, Record().contentHash);
            StringAssert.Contains("PreserveCommonDirectories", options.Summary);
            Assert.IsFalse(options.RetainStage);
        }

        [TestCase("baselineFile")]
        [TestCase("deletedSubtree")]
        public void PatchLockedChangedTarget_FailsAndRestoresRawTopology(string kind)
        {
            if (kind == "deletedSubtree")
            {
                Asset(_source, "Game/Removed/file.txt", "remove");
                Write(_source, "Game/Removed.meta", Meta(true)); Deploy(Info("1.2.0"));
                Directory.Delete(Path.Combine(_source, "Game/Removed"), true); File.Delete(Path.Combine(_source, "Game/Removed.meta"));
            }
            else Asset(_source, "Game/Shared.txt", "new");
            var next = Info("1.2.1"); var plan = Plan(next); string before = Fingerprint();
            string path = kind == "baselineFile"
                ? Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets/Game/Shared.txt")
                : Path.Combine(_project, "Assets/Game/Removed");
            using var held = HoldPatchPath(path);
            PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null));
            Assert.AreEqual(before, Fingerprint());
        }

        [TestCase("data")]
        [TestCase("baseline")]
        [TestCase("record")]
        public void PatchProjectedGroupFault_RestoresOriginalBytesAndIdentity(string group)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows opt-in");
            Write(_project, RecordPath + ".meta", Meta(false));
            var next = ChangedPatch(); var plan = Plan(next); string before = Fingerprint();
            EmberTemplateCommitOptions options = null;
            PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o =>
            {
                options = o; o.Hook = (phase, logical, physical, path) =>
                {
                    int index = group == "data" ? 0 : group == "baseline" ? o.DataTargetCount - 1 : o.DataTargetCount;
                    if (phase == TemplateCommitPhase.AfterPlace && logical == index) throw new IOException("group-fault:" + group);
                };
            }));
            Assert.AreEqual(before, Fingerprint()); Assert.IsFalse(options.RetainStage);
            Assert.IsFalse(Directory.Exists(options.StageRoot));
        }

        [Test]
        public void PatchRollbackOSRefusal_RetainsOwnedStageAndRecoveryReceipt()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows recovery");
            Write(_project, RecordPath + ".meta", Meta(false));
            var oldRecord = EmberTemplateRawTree.Capture(Path.Combine(_project, RecordPath));
            var oldMeta = EmberTemplateRawTree.Capture(Path.Combine(_project, RecordPath + ".meta"));
            var next = ChangedPatch(); var plan = Plan(next);
            SafeFileHandle held = null; EmberTemplateCommitOptions options = null;
            try
            {
                var error = PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o =>
                {
                    options = o; o.Hook = (phase, logical, physical, path) =>
                    {
                        if (phase == TemplateCommitPhase.AfterPlace && path.EndsWith("Shared.txt", StringComparison.Ordinal))
                        { held = HoldPatchPath(path); throw new IOException("rollback-lock"); }
                    };
                }));
                Assert.IsTrue(options.RetainStage); Assert.IsTrue(Directory.Exists(options.StageRoot));
                Assert.IsTrue(File.Exists(Path.Combine(options.StageRoot, ".ember-owner")));
                Assert.IsTrue(Directory.GetFiles(options.StageRoot, "commit-recovery-*.json").Any());
                StringAssert.Contains("AggregateException", error.ToString());
                Assert.IsNotNull(error.Data["EmberRecoveryReceipt"]);
                oldRecord.Verify(Path.Combine(_project, RecordPath));
                oldMeta.Verify(Path.Combine(_project, RecordPath + ".meta"));
            }
            finally { held?.Dispose(); }
        }

        [Test]
        public void PatchUnchangedFileMutatedDuringCommit_FinalProjectionRejectsIt()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows projection");
            var next = ChangedPatch(); var plan = Plan(next); bool changed = false;
            var error = PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o =>
            {
                o.Hook = (phase, logical, physical, path) =>
                {
                    if (!changed && phase == TemplateCommitPhase.AfterPlace)
                    { changed = true; File.WriteAllText(Path.Combine(_project, "Assets/Game/Local.txt"), "external"); }
                };
            }));
            Assert.IsTrue(changed); StringAssert.Contains("原始字节", error.ToString());
            Assert.AreEqual("external", Read("Assets/Game/Local.txt"));
            Assert.AreEqual("old", Read("Assets/Game/Shared.txt")); Assert.AreEqual("1.2.0", Record().version);
        }

        [Test]
        public void PatchCleanupFailure_ReturnsCommittedAndRetainsReceipt()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows recovery");
            var next = ChangedPatch(); EmberTemplateCommitOptions options = null;
            EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null, configureCommitForTest: o =>
            {
                options = o; o.Hook = (phase, logical, physical, path) => { if (phase == TemplateCommitPhase.Cleanup) throw new IOException("cleanup-fault"); };
            });
            Assert.IsTrue(options.RetainStage); Assert.AreEqual("1.2.1", Record().version);
            Assert.IsTrue(Directory.GetFiles(options.StageRoot, "commit-recovery-*.json").Any());
        }

        [Test]
        public void PatchUnknownRecoveryOwner_RefusesBeforeWriting()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows recovery");
            var next = ChangedPatch(); string before = Fingerprint(); string stage = null;
            PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null, configureCommitForTest: o =>
            {
                stage = o.StageRoot; Write(stage, "Recovery~/.ember-owner", "foreign");
            }));
            Assert.AreEqual(before, Fingerprint()); Assert.AreEqual("foreign", File.ReadAllText(Path.Combine(stage, "Recovery~/.ember-owner")));
        }

        [Test]
        public void PatchDefaultCommitCompatibility_RollsBackOrRetainsRefusedBackup()
        {
            var next = ChangedPatch(); string before = Fingerprint();
            string baseline = Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath);
            var oldBaseline = EmberTemplateRawTree.Capture(baseline);
            var oldAssets = EmberTemplateRawTree.Capture(Path.Combine(_project, "Assets"));
            var error = PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null,
                faultInjector: _ => throw new IOException("legacy-fault"), defaultCommitForTest: true));
            if (before == Fingerprint()) return;
            // Windows上刻意复用旧默认整根策略仍可被OS拒绝；本次不更换全局默认策略。
            StringAssert.Contains("模板提交与回滚均失败", error.ToString());
            StringAssert.Contains("legacy-fault", error.ToString());
            oldBaseline.Verify(baseline + ".ember-backup~"); oldAssets.Verify(Path.Combine(_project, "Assets"));
            Assert.AreEqual("1.2.0", Record().version);
            TestContext.Out.WriteLine("Legacy null-policy OS refusal retained exact original baseline: " + baseline + ".ember-backup~");
        }

        [TestCase("discovery")][TestCase("state")]
        public void PatchNineSkills_AuxiliaryFaultRollsBackBusinessBaselineRecordAndOwners(string boundary)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows restage");
            SeedPatchSkills("old"); Deploy(Info("1.2.0")); SeedPatchSkills("new");
            var next = ChangedPatch(); var plan = Plan(next); string before = Fingerprint(); bool hit = false;
            PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null, configureCommitForTest: o =>
            {
                o.Hook = (phase, logical, physical, path) =>
                {
                    string normalized = path.Replace('\\', '/');
                    if (phase == TemplateCommitPhase.AfterPlace && (boundary == "state"
                        ? normalized.EndsWith("/.agents/ember-ai-skills.json", StringComparison.Ordinal)
                        : normalized.Contains("/.agents/skills/")))
                    { hit = true; throw new IOException("skill-stage-fault:" + boundary); }
                };
            }));
            Assert.IsTrue(hit); Assert.AreEqual(before, Fingerprint());
        }

        [Test]
        public void PatchNineSkills_SuccessUsesOwnedStageAndOneConsistentIdentity()
        {
            SeedPatchSkills("old"); Deploy(Info("1.2.0")); SeedPatchSkills("new"); var next = ChangedPatch();
            EmberProjectSetup.CommitTemplatePatch(Plan(next), next, null);
            var state = JsonUtility.FromJson<EmberAISkillInstaller.State>(Read(".agents/ember-ai-skills.json"));
            Assert.AreEqual(9, state.skills.Count);
            Assert.IsTrue(state.skills.All(s => s.ownerKind == "template" && s.templateId == "fixture" && s.templateContentHash == next.contentHash));
            for (int i = 0; i < 9; i++) StringAssert.Contains("new", Read(".agents/skills/ember-patch-" + i + "/SKILL.md"));
            Assert.AreEqual(next.contentHash, Record().contentHash);
        }

        [TestCase("source")][TestCase("project")][TestCase("baseline")][TestCase("rootMeta")]
        public void PatchRawNewlineDrift_RejectsEvenWhenNormalizedHashIsSame(string input)
        {
            if (input == "rootMeta") Write(_project, "Assets/Game.meta", Meta(true));
            var next = ChangedPatch(); var plan = Plan(next);
            string path = input == "source" ? Path.Combine(_source, "Game/Local.txt")
                : input == "project" ? Path.Combine(_project, "Assets/Game/Local.txt")
                : input == "rootMeta" ? Path.Combine(_project, "Assets/Game")
                : Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets/Game/Local.txt");
            // 修改 .meta 的换行，模板归一化hash仍相同，但raw预览应过期。
            path += ".meta"; string normalized = File.ReadAllText(path).Replace("\r\n", "\n"); File.WriteAllText(path, normalized.Replace("\n", "\r\n"));
            string before = Fingerprint(); PatchFailure(() => EmberProjectSetup.CommitTemplatePatch(plan, next, null));
            Assert.AreEqual(before, Fingerprint());
        }

        [Test] public void PatchCaseOnlyAlias_IsRejectedBeforeCommit()
        {
            var next = ChangedPatch(); string before = Fingerprint();
            File.Move(Path.Combine(_source, "Game/Shared.txt"), Path.Combine(_source, "Game/shared.txt"));
            File.Move(Path.Combine(_source, "Game/Shared.txt.meta"), Path.Combine(_source, "Game/shared.txt.meta"));
            next = Info("1.2.1"); PatchFailure(() => Plan(next)); Assert.AreEqual(before, Fingerprint());
        }
        #endregion
    }
}
