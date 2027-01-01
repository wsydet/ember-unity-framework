// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;

namespace Ember.UI.Tests
{
    public class EmberTemplateUnloadEditTests
    {
        [Test]
        public void ModuleSkillsRequireMatchingLoadAndNewDomain()
        {
            var current = new EditingTemplateRecord { editingGeneration = "new" };
            Assert.IsFalse(EmberExtensionDiscovery.MatchesLoad("new", "new", current));
            Assert.IsFalse(EmberExtensionDiscovery.MatchesLoad("old", null, current));
            Assert.IsFalse(EmberExtensionDiscovery.MatchesLoad("new", null, null));
            Assert.IsFalse(EmberExtensionDiscovery.MatchesLoad("", null, current));
            Assert.IsTrue(EmberExtensionDiscovery.MatchesLoad("new", null, current));
        }

        [Test]
        public void EditingSwitchUsesIncomingGuidsAndDropsPreviousExtras()
        {
            UnityEditor.EditorBuildSettingsScene[] Rows(string id) =>
                EmberSceneMigration.EditingTarget(EmberProjectSetup.GetTemplateAssetsPath(id), id)
                    .EditingRows(Array.Empty<UnityEditor.EditorBuildSettingsScene>());
            var novel = Rows("visual-novel");
            var jump = Rows("platformer-2d");
            Assert.AreEqual(3, novel.Length);
            Assert.AreEqual(7, jump.Length);
            for (int i = 1; i <= 2; i++)
            {
                Assert.AreEqual(novel[i].path, jump[i].path);
                Assert.AreNotEqual(novel[i].guid, jump[i].guid);
            }
            foreach (var row in jump)
            {
                Assert.IsTrue(row.enabled);
                Assert.AreEqual(EmberProjectSetup.ReadAssetGuid(Path.Combine(
                    EmberProjectSetup.GetTemplateAssetsPath("platformer-2d"), row.path.Substring(7) + ".meta")),
                    row.guid.ToString());
            }
        }

        [Test]
        public void EditingSwitchProtectsSharedScenesAndChecksTargetIdentity()
        {
            var root = EmberProjectSetup.GetTemplateAssetsPath("platformer-2d");
            Assert.Throws<InvalidDataException>(() => EmberSceneMigration.EditingTarget(root, "visual-novel"));
            var migration = EmberSceneMigration.EditingTarget(root, "platformer-2d");
            var shared = new UnityEditor.EditorBuildSettingsScene("Assets/Editor/EmberEmpty.unity", false);
            var rows = migration.EditingRows(new[] { shared });
            Assert.AreSame(shared, rows[1]);
            Assert.IsFalse(shared.enabled);
            shared.enabled = true;
            Assert.Throws<InvalidOperationException>(() => migration.EditingRows(new[] { shared }));
            Assert.IsTrue(shared.enabled);
        }

#if UNITY_EDITOR_WIN
        [Test]
        public void FileProofReadsContentAndIdentityTogether()
        {
            string dir = Path.GetFullPath("Temp/ember-unload-proof-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "input"), old = Path.Combine(dir, "original");
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(path, "abc");
                var stamp = File.GetLastWriteTimeUtc(path);
                string before = EmberTemplateUnload.ReadInput(path, true);
                Assert.AreEqual(EmberTemplateUnload.ReadInput(path), before);
                var tree = EmberTemplateRawTree.Capture(dir);
                File.WriteAllText(path, "xyz");
                File.SetLastWriteTimeUtc(path, stamp);
                Assert.AreNotEqual(before, EmberTemplateUnload.ReadInput(path, true));
                Assert.Throws<IOException>(() => tree.Verify(dir));
                File.Move(path, old);
                File.WriteAllText(path, "abc");
                File.SetLastWriteTimeUtc(path, stamp);
                Assert.AreNotEqual(before, EmberTemplateUnload.ReadInput(path, true));
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert.Catch<IOException>(() => EmberTemplateUnload.ReadInput(path, true));
            }
            finally
            {
                File.Delete(path);
                File.Delete(old);
                Directory.Delete(dir);
            }
        }
#endif

        [Test]
        public void ParkingOnlyAcceptsOwnedEmpty()
        {
            var item = new EmberOperationScene { valid = true, active = true, loaded = true, handle = "42", path = "" };
            Assert.IsTrue(EmberProjectLoadSceneLifecycle.EligibleEmpty(item, 1, 0, "42"));
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.EligibleEmpty(item, 2, 0, "42"));
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.EligibleEmpty(item, 1, 1, "42"));
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.EligibleEmpty(item, 1, 0, ""));
            item.dirty = true;
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.EligibleEmpty(item, 1, 0, "42"));
        }

        [Test]
        public void ParkingFailureMustHaveNoWrites()
        {
            var p = new EmberOperationResult { action = "load", status = "needs_decision", sceneStatus = "scene_prepare_failed",
                backupPaths = Array.Empty<string>(), recoveryPaths = Array.Empty<string>(), closedScenes = Array.Empty<string>(),
                events = Array.ConvertAll(new[] { "requested", "accepted", "validating", "preparing", "scene_parking_started",
                    "needs_decision" }, phase => new EmberOperationEvent { phase = phase }) };
            Assert.IsTrue(EmberProjectLoadSceneLifecycle.UntouchedFailure(p));
            p.parkingHandle = "42";
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.UntouchedFailure(p));
            p.parkingHandle = "";
            p.filesCommitted = true;
            Assert.IsFalse(EmberProjectLoadSceneLifecycle.UntouchedFailure(p));
        }

        [Test]
        public void MissingFolderRequiresBothPathsAbsent()
        {
            Assert.IsTrue(EmberTemplateUnload.NeedsFolderCreation(false, false, false));
            Assert.IsFalse(EmberTemplateUnload.NeedsFolderCreation(true, true, false));
            Assert.Throws<IOException>(() => EmberTemplateUnload.NeedsFolderCreation(true, false, false));
            Assert.Throws<IOException>(() => EmberTemplateUnload.NeedsFolderCreation(false, true, false));
            Assert.Throws<IOException>(() => EmberTemplateUnload.NeedsFolderCreation(false, false, true));
        }

        [Test]
        public void MissingFolderChecksDiskAndIndex()
        {
            const string meta = "Packages/com.ember/Core/Editor/EmberTemplateUnload.cs.meta";
            string guid = EmberProjectSetup.ReadAssetGuid(meta);
            Assert.IsNotEmpty(guid);
            Assert.Throws<IOException>(() => EmberTemplateUnload.CheckNewFolderGuid(guid, "", new[] { meta }));
            Assert.Throws<IOException>(() => EmberTemplateUnload.CheckNewFolderGuid(guid, "Assets/Other", Array.Empty<string>()));
            Assert.DoesNotThrow(() => EmberTemplateUnload.CheckNewFolderGuid(guid, "", Array.Empty<string>()));
        }

        private const string LIGHTING = "Assets/ThirdParty/Feel/FeelDemosHDRP/Falcon/FalconHDRP/FeelFalconLightingData.asset";

        [Test]
        public void SharedFalconRequiresOriginalAndRetainedScene()
        {
            if (!File.Exists(LIGHTING)) Assert.Ignore("无 Falcon 样本");
            byte[] bytes = File.ReadAllBytes(LIGHTING);
            EmberLightingReferences.CheckFalcon(bytes, false);
            Assert.Throws<InvalidDataException>(() => EmberLightingReferences.CheckFalcon(bytes, true));
            foreach (int offset in new[] { 7, 17638, 62202 })
            {
                bytes[offset] ^= 1;
                Assert.Throws<InvalidDataException>(() => EmberLightingReferences.CheckFalcon(bytes, false));
                bytes[offset] ^= 1;
            }
            Array.Resize(ref bytes, bytes.Length + 1);
            Assert.Throws<InvalidDataException>(() => EmberLightingReferences.CheckFalcon(bytes, false));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SharedUnregisteredSkillsRemainReadOnlyOnFirstLoad(bool enabled)
        {
            const string source = "Packages/com.ember/Templates~/platformer-2d/Assets";
            if (!Directory.Exists(source) || !Directory.Exists(".agents/skills/ember-platformer-add-state"))
                Assert.Ignore("无维护端未登记样本");
            var context = new EmberAISkillInstaller.TemplateContext("platformer-2d", "0.14.13",
                "09918b40b503fd5be15e88f0d4d5d206", null, "0.37.1", true, true,
                extensions: new[] { new EmberAISkillInstaller.ExtensionIdentity { id = "ember.fsm.blueprint" } },
                moduleScopes: enabled ? new[] { "platformer.player" } : Array.Empty<string>());
            string root = Directory.GetCurrentDirectory();
            var strict = EmberAISkillInstaller.PreviewTemplateSkills(root, Path.GetFullPath(source), context);
            if (enabled) Assert.IsNotEmpty(strict.Errors);
            var plan = EmberAISkillInstaller.PreviewTemplateSkills(root, Path.GetFullPath(source), context, true);
            EmberAISkillInstaller.ValidateTemplatePreview(plan);
            Assert.IsTrue(plan.HasUnsyncedSkills);
            Assert.AreEqual(4, plan.Differences.Count);
            Assert.IsEmpty(plan.BackupSkillIds);
            Assert.IsFalse(plan.HasChanges);
            Assert.IsEmpty(EmberAISkillInstaller.PrepareTemplateSkills(plan, false, out _));
        }

        [Test]
        public void SharedLightingTruncatedObjectDataBlocked()
        {
            if (!File.Exists(LIGHTING)) Assert.Ignore("当前工程没有该测试数据");
            byte[] bytes = File.ReadAllBytes(LIGHTING);
            if (bytes.Length != 62203) Assert.Ignore("原始截断样本已替换");
            Assert.Throws<InvalidDataException>(() => EmberLightingReferences.Read(bytes));
        }

        [TestCase("Assets/ThirdParty/Feel/FeelDemos/Barbarians/Lighting/LightingData.asset", "1b75a629da2b33344afddc7868b6b810", 5)]
        [TestCase("Assets/ThirdParty/Feel/FeelDemos/Tactical/Tactical/LightingData.asset", "aa587231e6b483c4ebaf5ea1bb49be63", 2)]
        public void SharedLightingExternalTable(string path, string guid, int count)
        {
            if (!File.Exists(path)) Assert.Ignore("当前工程没有该测试数据");
            string[] ids = EmberLightingReferences.Read(File.ReadAllBytes(path));
            Assert.AreEqual(count, ids.Length);
            CollectionAssert.Contains(ids, guid);
            CollectionAssert.DoesNotContain(ids, "0883235081b104e4d9103a4830fa2f5a");
        }

        [TestCase(11)]
        [TestCase(16)]
        [TestCase(27004)]
        [TestCase(73)]
        [TestCase(75)]
        [TestCase(26768)]
        [TestCase(27025)]
        public void SharedLightingMalformedTableBlocked(int offset)
        {
            const string path = "Assets/ThirdParty/Feel/FeelDemos/Tactical/Tactical/LightingData.asset";
            if (!File.Exists(path)) Assert.Ignore("当前工程没有该测试数据");
            var bytes = File.ReadAllBytes(path);
            if (offset == 75) bytes[offset + 2] = 1;
            else if (offset == 26768) Array.Clear(bytes, offset, 4);
            else bytes[offset] ^= 1;
            Assert.Throws<InvalidDataException>(() => EmberLightingReferences.Read(bytes));
        }

        [Test]
        public void SharedFontLiberationSetRequiresAllOrNone()
        {
            Assert.IsFalse(EmberUnloadShared.HasLiberationSet(false, false, false, false));
            Assert.IsTrue(EmberUnloadShared.HasLiberationSet(true, true, true, true));
            for (int mask = 1; mask < 15; mask++)
                Assert.Throws<IOException>(() => EmberUnloadShared.HasLiberationSet(
                    (mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0, (mask & 8) != 0));
        }

        [Test]
        public void SharedFontLicenseRetainedWithoutDirtyException()
        {
            const string folder = EmberUnloadShared.FONT_ROOT + "/DefaultLight";
            const string license = folder + "/OFL.txt";
            if (!Directory.Exists("Packages/com.ember/Templates~") || !File.Exists(folder + "/LiberationSans.ttf"))
                Assert.Ignore("无维护端公共字体样本");
            var retained = new HashSet<string>();
            EmberUnloadShared.IncludeFonts(Directory.GetCurrentDirectory(), retained);
            foreach (string path in new[] { folder, folder + "/LiberationSans.ttf", license })
            {
                Assert.IsTrue(retained.Contains(path), path);
                Assert.IsTrue(retained.Contains(path + ".meta"));
            }
            Assert.IsFalse(EmberUnloadShared.IsSharedFont(license));
            Assert.IsFalse(retained.Contains(folder + "/DefaultLightSans.asset"));
            Assert.IsFalse(retained.Contains(folder + "/Other.txt"));
        }

        [Test]
        public void SharedFontProtectionIsExplicit()
        {
            Assert.IsTrue(EmberUnloadShared.IsSharedFont(EmberUnloadShared.FONT_ROOT + "/DefaultLight/LiberationSans.ttf"));
            Assert.IsFalse(EmberUnloadShared.IsSharedFont(EmberUnloadShared.FONT_ROOT + "/DefaultLight/Private.ttf"));
            Assert.IsFalse(EmberUnloadShared.IsSharedFont(EmberUnloadShared.FONT_ROOT + "/EmberGenerated/Unknown.asset"));
        }

        [TestCase("ffe3f7d49e097634ba79f36d28555096")]
        [TestCase("c537d5a559695e040a310fc39bb5a9dd")]
        public void SharedFontGuidCollisionBlocksBothDirections(string guid)
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes("guid: " + guid + "\nfolderAsset: yes\n");
            Assert.AreEqual(guid, EmberTemplateUnload.FolderGuid(bytes));
            Assert.Throws<IOException>(() => EmberTemplateUnload.RequireAvailableGuid(guid, "Assets/External.asset"));
            Assert.DoesNotThrow(() => EmberTemplateUnload.RequireAvailableGuid(guid, ""));
            var owners = new Dictionary<string, string> { [guid] = EmberUnloadShared.FONT_ROOT };
            var removed = new HashSet<string> { EmberUnloadShared.FONT_ROOT };
            Assert.IsTrue(EmberTemplateUnload.ReferencesRetiredGuid(guid, owners, removed));
            Assert.IsFalse(EmberTemplateUnload.ReferencesRetiredGuid("unrelated", owners, removed));
            Assert.Throws<InvalidDataException>(() => EmberTemplateUnload.FolderGuid(
                System.Text.Encoding.UTF8.GetBytes("guid: " + guid + "\n")));
        }

        [Test]
        public void SharedPipelineRestoresOnlyProvenBytes()
        {
            if (!EmberProjectOperationService.IsSource(false)) Assert.Ignore("仅维护工程");
            string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            byte[] bytes = File.ReadAllBytes("Packages/com.ember/Templates~/base/" + EmberUnloadShared.PIPELINE);
            CollectionAssert.AreEqual(bytes, EmberUnloadShared.RestoreBytes(root, EmberUnloadShared.PIPELINE, Convert.ToBase64String(bytes)));
            bytes[0] ^= 1;
            Assert.Throws<InvalidDataException>(() => EmberUnloadShared.RestoreBytes(root, EmberUnloadShared.PIPELINE, Convert.ToBase64String(bytes)));
        }

        [TestCase(1, false, "new", true)]
        [TestCase(0, false, "new", false)]
        [TestCase(-1, false, "new", false)]
        [TestCase(1, true, "new", false)]
        [TestCase(1, false, "original", false)]
        public void RecoveryRequiresLaterSuccessfulCompilation(int seconds, bool error, string domain, bool allowed)
        {
            DateTime failed = DateTime.UtcNow;
            var result = new EmberOperationResult
            {
                action = "unload", filesCommitted = true, status = "committed_postprocess_failed",
                domainId = "original", cleanupStatus = "backup_retained",
                events = new[]
                {
                    new EmberOperationEvent { phase = "committed", atUTC = failed.AddSeconds(-2).ToString("o") },
                    new EmberOperationEvent { phase = "committed_postprocess_failed", atUTC = failed.ToString("o") }
                }
            };
            bool Check() => EmberUnloadJournal.CanRecheck(result, domain, failed.AddSeconds(seconds),
                failed.AddSeconds(2), failed.AddSeconds(3), error);
            Assert.AreEqual(allowed, Check());
            Assert.AreEqual("committed_postprocess_failed", result.status);
            Assert.IsTrue(EmberUnloadJournal.Pending(result));
            result.filesCommitted = false;
            Assert.IsFalse(Check());
            result.filesCommitted = true;
            result.status = "completed";
            Assert.IsFalse(Check());
        }

        [Test]
        public void RecoveryRejectsMissingProofWithoutCreatingFiles()
        {
            string path = Path.GetFullPath("Temp/ember-unload-missing-" + Guid.NewGuid().ToString("N"));
            var result = new EmberOperationResult
            {
                operationId = Guid.NewGuid().ToString("N"), projectRoot = path,
                action = "unload", filesCommitted = true, status = "committed_postprocess_failed",
                differences = new[]
                {
                    new EmberOperationDifference { path = EmberProjectSetup.EditingRecordPath, kind = "remove_file" },
                    new EmberOperationDifference { path = EmberProjectSetup.EditingRecordPath + ".meta", kind = "remove_file" }
                }
            };
            Assert.Throws<InvalidDataException>(() => EmberUnloadJournal.VerifyCommitted(result, new HashSet<string>()));
            Assert.IsTrue(EmberUnloadJournal.Pending(result));
            Assert.IsFalse(Directory.Exists(path));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator CancelPendingDoesNotPublishLatePreview()
        {
            if (!EmberProjectOperationService.IsSource(false)) Assert.Ignore("仅源码工程提供卸载入口");
            var request = new EmberOperationRequest
            {
                schemaVersion = 1, action = "unload", targetIds = new[] { "base" },
                projectRoot = Directory.GetParent(UnityEngine.Application.dataPath).FullName
            };
            var pending = UnityEngine.JsonUtility.FromJson<EmberOperationResult>(
                EmberProjectOperationService.BeginPreview(UnityEngine.JsonUtility.ToJson(request)));
            Assert.AreEqual("preview_pending", pending.status, pending.message);
            EmberProjectOperationService.CancelUnloadPreview(pending.previewToken);
            yield return null;
            yield return null;
            var late = UnityEngine.JsonUtility.FromJson<EmberOperationResult>(
                EmberProjectOperationService.GetPreview(pending.previewToken));
            Assert.AreEqual("not_found", late.status);
        }

        [Test]
        public void RejectsSubstitutedMetaAcrossGenerations()
        {
            var record = new EditingTemplateRecord();
            Assert.IsTrue(EmberTemplateUnload.HasMetaProof(record, EmberTemplateUnload.LEGACY_META));
            Assert.IsFalse(EmberTemplateUnload.HasMetaProof(record, "other-guid"));
            record.editingGeneration = Guid.NewGuid().ToString("N");
            record.editingMetaHash = "new";
            Assert.IsTrue(EmberTemplateUnload.HasMetaProof(record, "new"));
            Assert.IsFalse(EmberTemplateUnload.HasMetaProof(record, EmberTemplateUnload.LEGACY_META));
        }

        [Test]
        public void ReadsGuidAndNameAssemblyReferences()
        {
            CollectionAssert.AreEqual(new[] { "Game.Test", "GUID:abc" }, EmberTemplateUnload.AssemblyReferences(
                "{\"references\":[\"Game.Test\",\"GUID:abc\"]}", true));
            CollectionAssert.AreEqual(new[] { "Game.Runtime" }, EmberTemplateUnload.AssemblyReferences(
                "{\"reference\":\"Game.Runtime\"}", false));
        }

        [Test]
        public void DoesNotForgetUnknownHistoricalRegistration()
        {
            Assert.Throws<IOException>(() => EmberBuildSceneRegistry.UnloadRows(
                Array.Empty<UnityEditor.EditorBuildSettingsScene>(),
                new[] { new EmberBuildSceneDeclarations.Origin { index = 1, guid = "missing" } }, "", ""));
        }

        [Test]
        public void UnfinishedMoveAndPostprocessRemainBlocked()
        {
            string id = Guid.NewGuid().ToString("N");
            string root = Path.GetFullPath("Temp/ember-unload-receipt-" + id);
            string stage = Path.GetFullPath(Path.Combine(root, EmberUnloadJournal.ROOT, id));
            Directory.CreateDirectory(stage);
            try
            {
                using (var log = new EmberUnloadJournal(stage))
                {
                    log.Record("remove_intent", "file", "original", "absent");
                    log.Record("moved", "file", "original", "absent");
                }
                CollectionAssert.AreEqual(new[] { stage }, EmberUnloadJournal.Unresolved(root));
                var result = new EmberOperationResult { action = "unload", filesCommitted = true, status = "committed_postprocess_failed" };
                Assert.IsTrue(EmberUnloadJournal.Pending(result));
                result.status = "completed";
                Assert.IsFalse(EmberUnloadJournal.Pending(result));
            }
            finally
            {
                File.Delete(Path.Combine(stage, "steps.jsonl"));
                for (string dir = stage; dir != root; dir = Path.GetDirectoryName(dir)) Directory.Delete(dir);
                Directory.Delete(root);
            }
        }

        [Test]
        public void LockedSourceIsNeverMoved()
        {
            string source = Path.GetFullPath("Temp/ember-unload-lock-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (File.Open(source, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                    Assert.Catch<Exception>(() => EmberTemplateUnload.MoveChecked(source, source + ".backup",
                        p => File.ReadAllBytes(p), new Stack<Action>()));
                Assert.IsTrue(File.Exists(source));
                Assert.IsFalse(File.Exists(source + ".backup"));
            }
            finally { File.Delete(source); }
        }

        [TestCase("../base")]
        [TestCase("Assets/Game")]
        [TestCase("")]
        public void RejectsPathsInsteadOfIdentity(string id)
        {
            Assert.Throws<ArgumentException>(() => EmberTemplateUnload.ValidateRequest(
                new EmberOperationRequest { targetIds = new[] { id } }));
        }

        [Test]
        public void RejectsOtherActionsAndSceneOverrides()
        {
            var request = new EmberOperationRequest { targetIds = new[] { "base" } };
            EmberTemplateUnload.ValidateRequest(request);
            request.authorization = new EmberOperationAuthorization { source = "test", actions = new[] { "load" }, targetIds = request.targetIds };
            Assert.Throws<ArgumentException>(() => EmberTemplateUnload.ValidateRequest(request));
            request.authorization = null;
            request.parameters.scenePolicy = "discard";
            Assert.Throws<ArgumentException>(() => EmberTemplateUnload.ValidateRequest(request));
        }

        [Test]
        public void ProjectionChecksCaseExtraHiddenEmptyMissingMetaAndBytes()
        {
            var expected = new Dictionary<string, string> { ["A"] = "D", ["A.meta"] = "F:1", ["b"] = "F:2" };
            var actual = new Dictionary<string, string> { ["a"] = "D", [".hidden"] = "D", ["b"] = "F:3" };
            var conflicts = new List<string>();
            EmberTemplateUnload.Compare("Assets/Game", expected, actual, conflicts);
            Assert.AreEqual(5, conflicts.Count);
            StringAssert.Contains("Assets/Game/A.meta", string.Join(",", conflicts));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MoveRollbackProtectsConcurrentReplacement(bool replace)
        {
            string dir = Path.GetFullPath("Temp/ember-unload-test-" + Guid.NewGuid().ToString("N"));
            string source = Path.Combine(dir, "item"), backup = Path.Combine(dir, "backup");
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(source, "original");
                var undo = new Stack<Action>();
                EmberTemplateUnload.MoveChecked(source, backup, p => Assert.AreEqual("original", File.ReadAllText(p)), undo);
                if (replace)
                {
                    File.WriteAllText(source, "other");
                    Assert.Catch<Exception>(() => undo.Pop()());
                    Assert.AreEqual("other", File.ReadAllText(source));
                    Assert.AreEqual("original", File.ReadAllText(backup));
                }
                else
                {
                    undo.Pop()();
                    Assert.AreEqual("original", File.ReadAllText(source));
                    Assert.IsFalse(File.Exists(backup));
                }
            }
            finally
            {
                File.Delete(source);
                File.Delete(backup);
                Directory.Delete(dir);
            }
        }
    }
}
