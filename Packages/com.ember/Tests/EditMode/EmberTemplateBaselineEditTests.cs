// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Ember.UI.Tests
{
    /// <summary>仅操作临时项目，验证基线 manifest 的写入、校验、过期重建、legacy 转写与修复。</summary>
    public sealed class EmberTemplateBaselineEditTests
    {
        #region 内部参数

        private string _root, _project, _source;
        private const string RecordPath = "Assets/Editor/EmberDeployedTemplates.json";
        private const string CsvPath = "GameResource/Ui.csv";
        private const string ReceiptRoot = ".utmp/ember-upgrade";

        private string BaselineRoot => Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath);
        private string BaselineAssets => Path.Combine(BaselineRoot, "Assets");
        private string ManifestPath => Path.Combine(BaselineRoot, EmberTemplateBaseline.ManifestFileName);
        private string GitAttributesPath => Path.Combine(BaselineRoot, EmberTemplateBaseline.GitAttributesFileName);

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetFullPath("Library"), "EmberBaselineTests-" + Guid.NewGuid().ToString("N"));
            _project = Path.Combine(_root, "Project");
            _source = Path.Combine(_root, "Source");
            Directory.CreateDirectory(_project);
            Asset(_source, "Game/Shared.txt", "old\n");
            Asset(_source, CsvPath, "k,v\n1,2\n");
            Deploy(Info("1.2.0"));
        }

        [TearDown]
        public void TearDown()
        {
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                TestContext.Out.WriteLine("Retained failed baseline fixture: " + _root);
                return;
            }
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test]
        public void B01_Deploy_WritesManifestMatchingDeploymentRecord()
        {
            Assert.IsTrue(File.Exists(ManifestPath), "首次部署必须写 baseline.json。");
            var manifest = ReadManifest();
            Assert.AreEqual(1, manifest.formatVersion);
            Assert.AreEqual(1, manifest.hashVersion, "0.32 只写当前 hashVersion=1。");
            Assert.AreEqual("fixture", manifest.templateId);
            Assert.AreEqual("1.2.0", manifest.templateVersion);
            Assert.AreEqual(Record().contentHash, manifest.treeHash);
            Assert.AreEqual(manifest.treeHash, EmberProjectSetup.ComputeTemplateContentHash(BaselineAssets));
            Assert.AreEqual(manifest.treeHash, EmberTemplateBaseline.ComputeManifestTree(manifest, manifest.hashVersion));
            Assert.IsNotNull(manifest.source);
            Assert.AreEqual(EmberProjectSetup.GetFrameworkVersion(), manifest.source.packageVersion,
                "source.packageVersion 记录写入时的框架包版本。");
            Assert.AreEqual(manifest.treeHash, manifest.source.packageContentHash);

            var csv = manifest.files.Single(file => file.path == CsvPath);
            Assert.AreEqual(new FileInfo(Path.Combine(BaselineAssets, CsvPath)).Length, csv.size);
            Assert.IsFalse(string.IsNullOrEmpty(csv.guid), "文件清单必须记录资产身份 GUID。");
            string csvGuid = File.ReadAllText(Path.Combine(BaselineAssets, CsvPath + ".meta"))
                .Split('\n').Single(line => line.StartsWith("guid: ", StringComparison.Ordinal))
                .Substring("guid: ".Length).Trim();
            Assert.AreEqual(csvGuid, csv.guid);
            CollectionAssert.Contains(manifest.directories, "Game");
            Assert.IsEmpty(manifest.userFiles, "0.32 只落 userFiles 结构；原件写入随用户文件合并切片。");

            // template.json 不因 manifest 引入 hashVersion。
            Assert.IsFalse(File.ReadAllText(Path.Combine(BaselineRoot, "template.json"))
                .Contains("hashVersion", StringComparison.Ordinal));

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsTrue(diagnosis.ok);
            Assert.AreEqual(EmberTemplateBaselineStates.Fresh, diagnosis.manifestStatus);
            Assert.IsEmpty(diagnosis.diffs);
        }

        [Test]
        public void B02_Manifest_TamperedTreeHash_IsRejectedAndNotRebuilt()
        {
            var manifest = ReadManifest();
            manifest.treeHash = new string('0', 32);
            File.WriteAllText(ManifestPath, JsonUtility.ToJson(manifest, true));
            string tampered = File.ReadAllText(ManifestPath);

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch, diagnosis.diagnosisCode);
            Assert.IsFalse(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateRepairKinds.None, diagnosis.repairKind);
            Assert.AreEqual(EmberTemplateBaselineStates.Inconsistent, diagnosis.manifestStatus);
            StringAssert.Contains("篡改", diagnosis.message);

            var repair = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("EMB-2103", repair.Message);
            Assert.AreEqual(tampered, File.ReadAllText(ManifestPath), "不可信的清单不能被静默覆盖。");

            var preview = Assert.Throws<InvalidDataException>(() => Plan(Info("1.2.1")));
            StringAssert.Contains("EMB-2103", preview.Message);
        }

        [Test]
        public void B03_Manifest_LineEndingBaseline_IsRepairedToRecordedHashes()
        {
            string csv = Path.Combine(BaselineAssets, CsvPath);
            File.WriteAllText(csv, "k,v\r\n1,2\r\n");
            string manifestTreeBefore = ReadManifest().treeHash;

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch, diagnosis.diagnosisCode);
            Assert.IsTrue(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateRepairKinds.LineEnding, diagnosis.repairKind);
            Assert.AreEqual(CsvPath, diagnosis.FirstDiff.path);
            Assert.AreEqual(EmberTemplateDiffKinds.LineEndingOnly, diagnosis.FirstDiff.kind);
            Assert.IsNotNull(diagnosis.FirstDiff.expectedHash);
            StringAssert.Contains("仅行尾", diagnosis.message);

            string receipt = EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture");
            Assert.IsTrue(File.Exists(receipt));
            StringAssert.Contains("repair-receipt.json", receipt);
            StringAssert.Contains(CsvPath, File.ReadAllText(receipt));

            Assert.AreEqual("k,v\n1,2\n", File.ReadAllText(csv));
            Assert.AreEqual(Record().contentHash, EmberProjectSetup.ComputeTemplateContentHash(BaselineAssets));
            Assert.IsTrue(EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture").ok);
            Assert.AreEqual(manifestTreeBefore, ReadManifest().treeHash, "行尾修复不能重写清单。");
        }

        [Test]
        public void B04_Manifest_IdentityOnlyDifference_IsReportedAndNotRewritten()
        {
            string metaPath = Path.Combine(BaselineAssets, CsvPath + ".meta");
            string localGuid = Guid.NewGuid().ToString("N");
            File.WriteAllText(metaPath, MetaText(localGuid));
            string before = File.ReadAllText(metaPath);

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable, diagnosis.diagnosisCode);
            Assert.IsFalse(diagnosis.repairable);
            Assert.IsFalse(string.IsNullOrEmpty(diagnosis.FirstDiff.expectedGuid));
            var diff = diagnosis.diffs.Single(item => item.path == CsvPath + ".meta");
            Assert.AreEqual(EmberTemplateDiffKinds.IdentityOnly, diff.kind, "只差 .meta GUID 应归类为仅身份差异。");
            Assert.AreEqual(localGuid, diff.actualGuid);
            StringAssert.Contains("仅身份差异", diagnosis.message);

            var repair = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("仅身份差异", repair.Message);
            Assert.AreEqual(before, File.ReadAllText(metaPath), "身份差异本切片只报告，不自动改写 GUID。");
        }

        [Test]
        public void B05_Manifest_IdentityDifferenceWithLocalReference_IsStillReportOnly()
        {
            string metaPath = Path.Combine(BaselineAssets, CsvPath + ".meta");
            string localGuid = Guid.NewGuid().ToString("N");
            File.WriteAllText(metaPath, MetaText(localGuid));
            Asset(_project, "Assets/Game/Owner.prefab",
                "--- !u!1 &1\nMonoBehaviour:\n  m_Name: Owner\n  sourceAsset: {fileID: 0, guid: " + localGuid + ", type: 2}\n");
            string referenceBefore = Read("Assets/Game/Owner.prefab");

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.IsFalse(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateDiffKinds.IdentityOnly,
                diagnosis.diffs.Single(item => item.path == CsvPath + ".meta").kind);
            StringAssert.Contains("引用检查", diagnosis.message);

            Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            Assert.AreEqual(referenceBefore, Read("Assets/Game/Owner.prefab"), "本地引用不能被自动改写。");
        }

        [Test]
        public void B06_Manifest_MissingBaselineFile_IsReportedAsUnrepairable()
        {
            File.Delete(Path.Combine(BaselineAssets, CsvPath));

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable, diagnosis.diagnosisCode);
            Assert.IsFalse(diagnosis.repairable);
            Assert.IsTrue(diagnosis.diffs.Any(item =>
                item.path == CsvPath && item.kind == EmberTemplateDiffKinds.Missing), "清单必须精确指出缺失文件。");
            StringAssert.Contains("缺失", diagnosis.message);

            var repair = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("EMB-2104", repair.Message);
        }

        [Test]
        public void B07_LegacyBaseline_IsTranscribedWithoutTouchingAssets()
        {
            File.Delete(ManifestPath);
            File.Delete(GitAttributesPath);
            string assetsBefore = RawTree(BaselineAssets);

            var legacy = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsTrue(legacy.ok, "无清单但整份副本与记录一致时诊断应通过。");
            Assert.AreEqual(EmberTemplateBaselineStates.Missing, legacy.manifestStatus);
            StringAssert.Contains("legacy", legacy.message);

            string path = EmberProjectSetup.TranscribeTemplateDeploymentBaseline(_project, "fixture");
            Assert.AreEqual(ManifestPath, path);
            Assert.IsTrue(File.Exists(ManifestPath));
            Assert.AreEqual(Record().contentHash, ReadManifest().treeHash);
            Assert.AreEqual(assetsBefore, RawTree(BaselineAssets), "转写只写清单，不修改基线 Assets。");
            Assert.AreEqual("* -text", File.ReadAllText(GitAttributesPath).Trim());

            var again = Assert.Throws<InvalidOperationException>(() =>
                EmberProjectSetup.TranscribeTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("无需转写", again.Message);
            Assert.IsTrue(EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture").ok);
        }

        [Test]
        public void B09_Deploy_WritesSelfContainedBaselineGitAttributes()
        {
            Assert.IsTrue(File.Exists(GitAttributesPath));
            Assert.AreEqual("* -text", File.ReadAllText(GitAttributesPath).Trim());
        }

        [Test]
        public void B10_StaleManifest_RequiresExplicitRepairBeforePreview()
        {
            var stale = ReadManifest();
            stale.templateVersion = "1.1.0";
            File.WriteAllText(ManifestPath, JsonUtility.ToJson(stale, true));

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch, diagnosis.diagnosisCode);
            Assert.IsTrue(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateRepairKinds.Manifest, diagnosis.repairKind);
            Assert.IsTrue(diagnosis.ManifestStale);
            Assert.AreEqual("1.1.0", ReadManifest().templateVersion, "诊断只读，不能自动写盘。");

            Asset(_source, "Game/Shared.txt", "new\n");
            var next = Info("1.2.1");
            var bytes = File.ReadAllBytes(ManifestPath);
            Assert.Catch(() => Plan(next));
            CollectionAssert.AreEqual(bytes, File.ReadAllBytes(ManifestPath));
            EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture");
            var plan = Plan(next);
            Assert.AreEqual("1.2.0", ReadManifest().templateVersion);
            Assert.AreEqual(Record().contentHash, ReadManifest().treeHash);

            EmberProjectSetup.CommitTemplatePatch(plan, next, null);
            Assert.AreEqual("1.2.1", ReadManifest().templateVersion);
            Assert.AreEqual(Record().contentHash, ReadManifest().treeHash);
            Assert.AreEqual("new\n", Read("Assets/Game/Shared.txt"));
        }

        [Test]
        public void B11_MissingBaselineAndManifest_IsRefusedWithRecoveryPath()
        {
            Directory.Delete(BaselineRoot, true);

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineMissing, diagnosis.diagnosisCode);
            StringAssert.Contains("导入", diagnosis.message);
            StringAssert.Contains("完整部署", diagnosis.message);

            var preview = Assert.Throws<InvalidDataException>(() => Plan(Info("1.2.1")));
            StringAssert.Contains("EMB-2102", preview.Message);
        }

        [Test]
        public void R01_PatchPreviewAndApply_WriteReceiptsWithHashesAndChoices()
        {
            Asset(_source, "Game/Shared.txt", "template edit\n");
            Asset(_project, "Assets/Game/Shared.txt", "local edit\n");
            var next = Info("1.2.1");
            var plan = Plan(next);

            Assert.IsEmpty(ReceiptFiles("preview.json"));
            EmberTemplateUpgradeReceipts.TryWritePreview(plan, next);
            string previewFile = ReceiptFiles("preview.json").Single();
            string preview = File.ReadAllText(previewFile);
            StringAssert.Contains("\"phase\": \"preview\"", preview);
            StringAssert.Contains("\"templateId\": \"fixture\"", preview);
            StringAssert.Contains(plan.SourceHash, preview);
            StringAssert.Contains("\"hashVersion\": 1", preview);
            StringAssert.Contains("\"automaticChoices\"", preview);
            StringAssert.Contains("\"totalChanges\"", preview);
            Assert.IsFalse(preview.Contains("local edit", StringComparison.Ordinal), "回执不写文件正文。");

            var choices = plan.Changes.Where(change => change.IsConflict)
                .ToDictionary(change => change.UnitPath, change => TemplateConflictChoice.KeepChild);
            Assert.IsNotEmpty(choices);
            EmberProjectSetup.CommitTemplatePatch(plan, next, choices);

            string apply = File.ReadAllText(ReceiptFiles("apply.json").Single());
            StringAssert.Contains("\"phase\": \"apply\"", apply);
            StringAssert.Contains("\"result\": \"succeeded\"", apply);
            StringAssert.Contains("Game/Shared.txt=KeepChild", apply);
            StringAssert.Contains("\"writtenFiles\"", apply);
            StringAssert.Contains("\"durationSeconds\"", apply);

            string conflictLog = File.ReadAllText(ReceiptFiles("conflict-log.md").Single());
            StringAssert.Contains("ConflictConcurrentModification", conflictLog);
            StringAssert.Contains("hashVersion: 1", conflictLog);
            Assert.IsFalse(conflictLog.Contains("local edit", StringComparison.Ordinal), "冲突日志不写文件正文。");

            Assert.AreEqual("local edit\n", Read("Assets/Game/Shared.txt"));
            Assert.AreEqual("1.2.1", ReadManifest().templateVersion, "补丁应用必须把基线清单推进到新版本。");
            Assert.AreEqual(Record().contentHash, ReadManifest().treeHash);
            Assert.IsTrue(EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture").ok);
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private TemplateInfo Info(string version)
        {
            string hash = EmberProjectSetup.ComputeTemplateContentHash(_source);
            return new TemplateInfo
            {
                schemaVersion = 2,
                id = "fixture",
                version = version,
                frameworkVersion = "0.14.4",
                contentHash = hash,
                versionedContentHash = hash
            };
        }

        private void Deploy(TemplateInfo info)
        {
            var skills = EmberAISkillInstaller.PreviewTemplateSkills(_project, _source,
                new EmberAISkillInstaller.TemplateContext(
                    info.id, info.version, info.contentHash, "fixture", "0.14.4", true));
            EmberProjectSetup.CommitTemplateDeployment(_project, _source, info, true, skills);
        }

        private TemplatePatchPlan Plan(TemplateInfo next)
            => EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next);

        private DeployedTemplateRecord Record() => EmberProjectSetup.ResolveActiveDeployment(
            JsonUtility.FromJson<DeployedTemplatesData>(Read(RecordPath)));

        private EmberTemplateBaselineManifest ReadManifest()
            => JsonUtility.FromJson<EmberTemplateBaselineManifest>(File.ReadAllText(ManifestPath));

        private IEnumerable<string> ReceiptFiles(string fileName)
        {
            string root = Path.Combine(_project, ReceiptRoot);
            return Directory.Exists(root)
                ? Directory.GetFiles(root, fileName, SearchOption.AllDirectories)
                : Array.Empty<string>();
        }

        private string Read(string path) => File.ReadAllText(Path.Combine(_project, path));

        private static string RawTree(string root)
            => string.Join("\n", Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(path => "D:" + path.Substring(root.Length)))
                + "\n" + string.Join("\n", Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(path => "F:" + path.Substring(root.Length) + ":"
                        + Convert.ToBase64String(File.ReadAllBytes(path))));

        private static string MetaText(string guid)
            => "fileFormatVersion: 2\nguid: " + guid + "\n";

        private static void Asset(string root, string relative, string text)
        {
            Write(root, relative, text);
            if (!File.Exists(Path.Combine(root, relative + ".meta")))
                Write(root, relative + ".meta", MetaText(Guid.NewGuid().ToString("N")));
        }

        private static void Write(string root, string relative, string text)
        {
            string path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        #endregion
    }
}
