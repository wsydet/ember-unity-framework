// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Basic;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Ember.UI.Tests
{
    /// <summary>仅操作临时项目，验证模板/基线诊断、行尾等价证明与修复的自助路径。</summary>
    public sealed class EmberTemplateDiagnosticsEditTests
    {
        #region 内部参数

        private string _root, _project, _source;
        private const string RecordPath = "Assets/Editor/EmberDeployedTemplates.json";
        private const string CsvPath = "GameResource/Ui.csv";

        private string BaselineAssets =>
            Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets");

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetFullPath("Library"), "EmberDiagnosticsTests-" + Guid.NewGuid().ToString("N"));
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
                TestContext.Out.WriteLine("Retained failed diagnostics fixture: " + _root);
                return;
            }
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test]
        public void ContentHash_V1TreeFormat_IsFrozen()
        {
            string fixture = Path.Combine(_root, "Frozen");
            Asset(fixture, "Game/Line.txt", "a\r\nb");
            Asset(fixture, "Game/Data.csv", "x,y\n");

            var files = Directory.GetFiles(fixture, "*", SearchOption.AllDirectories)
                .Select(path => new
                {
                    Relative = ToRelative(fixture, path),
                    Bytes = File.ReadAllBytes(path)
                })
                .OrderBy(file => file.Relative, StringComparer.Ordinal)
                .ToList();

            var sequence = new StringBuilder();
            foreach (var file in files)
            {
                sequence.Append(file.Relative.Length.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(file.Relative).Append(':')
                    .Append(V1FileHash(file.Relative, file.Bytes)).Append('\n');
            }

            Assert.AreEqual(EmberProjectSetup.ComputeTemplateContentHash(fixture),
                CryptographyUtils.GetMD5(sequence.ToString()), "v1 树序列化必须与历史实现逐字节一致。");
            Assert.AreEqual(1, EmberContentHash.CurrentVersion);
            Assert.IsTrue(EmberContentHash.IsV1LineEndingNormalizedExtension("a.txt"));
            Assert.IsFalse(EmberContentHash.IsV1LineEndingNormalizedExtension("a.csv"));
        }

        [TestCase(null, 1)]
        [TestCase(0, 1)]
        [TestCase(1, 1)]
        public void ContentHash_ResolveVersion_DefaultsToV1(int? declared, int expected)
        {
            Assert.AreEqual(expected, EmberContentHash.ResolveVersion(declared, out string error));
            Assert.IsNull(error);
        }

        [Test]
        public void ContentHash_RejectsUnsupportedVersion()
        {
            int resolved = EmberContentHash.ResolveVersion(2, out string error);
            Assert.AreEqual(2, resolved);
            StringAssert.Contains("EMB-2105", error);
            Assert.Throws<InvalidOperationException>(() =>
                EmberContentHash.ComputeFile("x.txt", Encoding.UTF8.GetBytes("a"), 2));
            Assert.Throws<InvalidOperationException>(() => EmberContentHash.ComputeTree(
                new List<KeyValuePair<string, string>>(), 2));
        }

        [Test]
        public void ContentHash_ClassifiesTextByContentNotExtension()
        {
            Assert.IsTrue(EmberContentHash.TryClassifyText(Encoding.UTF8.GetBytes("k,v\r\n1,2\r\n"), out _));
            Assert.IsFalse(EmberContentHash.TryClassifyText(new byte[] { 1, 0, 2 }, out string reason));
            StringAssert.Contains("NUL", reason);
            Assert.IsFalse(EmberContentHash.TryClassifyText(new byte[] { 0xC3, 0x28 }, out _));

            Assert.IsTrue(EmberContentHash.TryNormalizeText(Encoding.UTF8.GetBytes("a\r\nb"), out byte[] normalized));
            Assert.AreEqual("a\nb", Encoding.UTF8.GetString(normalized));
            Assert.IsFalse(EmberContentHash.TryNormalizeText(Encoding.UTF8.GetBytes("a\nb"), out _));
        }

        [Test]
        public void Baseline_CrlfOnlyDifference_IsProvenRepairable_AndRepairs()
        {
            string baselineFile = Path.Combine(BaselineAssets, CsvPath);
            Assert.AreEqual("k,v\n1,2\n", File.ReadAllText(baselineFile));
            File.WriteAllText(baselineFile, "k,v\r\n1,2\r\n");
            string expected = Record().contentHash;

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineMismatch, diagnosis.diagnosisCode);
            Assert.IsTrue(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateRepairKinds.LineEnding, diagnosis.repairKind);
            Assert.AreEqual(CsvPath, diagnosis.FirstDiff.path);
            Assert.AreEqual(EmberTemplateDiffKinds.LineEndingOnly, diagnosis.FirstDiff.kind);
            Assert.AreEqual(expected, diagnosis.expectedHash);
            Assert.AreNotEqual(expected, diagnosis.actualHash);
            Assert.AreEqual(1, diagnosis.hashVersion);
            StringAssert.Contains("仅行尾", diagnosis.message);

            string receipt = EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture");
            Assert.IsTrue(File.Exists(receipt));
            StringAssert.Contains("repair-receipt.json", receipt);
            StringAssert.Contains(expected, File.ReadAllText(receipt));
            StringAssert.Contains(CsvPath, File.ReadAllText(receipt));

            Assert.AreEqual("k,v\n1,2\n", File.ReadAllText(baselineFile));
            Assert.AreEqual(expected, EmberProjectSetup.ComputeTemplateContentHash(BaselineAssets));
            Assert.IsTrue(EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture").ok);

            string backupFile = Directory.GetFiles(Path.GetDirectoryName(receipt), "*", SearchOption.AllDirectories)
                .FirstOrDefault(path => path.EndsWith("Ui.csv", StringComparison.Ordinal));
            Assert.IsNotNull(backupFile, "修复必须保留原始字节备份。");
            Assert.AreEqual("k,v\r\n1,2\r\n", File.ReadAllText(backupFile));
        }

        [Test]
        public void Baseline_ContentChange_IsNotRepairable_AndRepairRefuses()
        {
            string baselineFile = Path.Combine(BaselineAssets, CsvPath);
            File.WriteAllText(baselineFile, "k,v\n9,9\n");

            var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(_project, "fixture");
            Assert.IsFalse(diagnosis.ok);
            Assert.IsFalse(diagnosis.repairable);
            Assert.AreEqual(EmberTemplateRepairKinds.None, diagnosis.repairKind);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable, diagnosis.diagnosisCode);
            Assert.AreEqual(EmberTemplateDiffKinds.Content, diagnosis.FirstDiff.kind);
            StringAssert.Contains("内容变化", diagnosis.message);

            var error = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("EMB-2104", error.Message);
            Assert.AreEqual("k,v\n9,9\n", File.ReadAllText(baselineFile));
            Assert.IsFalse(Directory.Exists(Path.Combine(_project, "Library", "EmberTemplateBaselineRepairs")));
        }

        [Test]
        public void Baseline_Consistent_RepairRefusesWithoutWrites()
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.RepairTemplateDeploymentBaseline(_project, "fixture"));
            StringAssert.Contains("无需修复", error.Message);
            Assert.IsFalse(Directory.Exists(Path.Combine(_project, "Library", "EmberTemplateBaselineRepairs")));
        }

        [Test]
        public void TemplateSourceMismatch_CarriesEmb2101AndFirstLocatableDiff()
        {
            var next = Info("1.2.1");
            File.WriteAllText(Path.Combine(_source, CsvPath), "k,v\r\n1,2\r\n");

            var error = Assert.Throws<InvalidOperationException>(() =>
                EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next));
            StringAssert.Contains("EMB-2101", error.Message);
            Assert.AreEqual(EmberTemplateDiagnosticCodes.TemplateContentMismatch,
                error.Data[EmberTemplateDiagnostics.DataDiagnosticCode]);
            Assert.AreEqual(next.contentHash, error.Data[EmberTemplateDiagnostics.DataExpectedHash]);
            Assert.AreEqual(CsvPath, error.Data[EmberTemplateDiagnostics.DataFirstDiff]);
            Assert.AreEqual(1, error.Data[EmberTemplateDiagnostics.DataHashVersion]);
            Assert.AreEqual(nameof(EmberTemplateArtifactKind.Template),
                error.Data[EmberTemplateDiagnostics.DataArtifact]);
        }

        [Test]
        public void TemplateSourceContentChange_ReportsNoLocatableDiff()
        {
            var next = Info("1.2.1");
            Asset(_source, "Game/Shared.txt", "changed after hash\n");

            var error = Assert.Throws<InvalidOperationException>(() =>
                EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next));
            StringAssert.Contains("EMB-2101", error.Message);
            StringAssert.Contains("无法定位", error.Message);
            Assert.IsFalse(error.Data.Contains(EmberTemplateDiagnostics.DataFirstDiff));
        }

        [Test]
        public void PatchPreview_SurfacesBaselineDiagnosticCode()
        {
            File.WriteAllText(Path.Combine(BaselineAssets, CsvPath), "k,v\n9,9\n");
            var next = Info("1.2.1");

            var error = Assert.Throws<InvalidOperationException>(() =>
                EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next));
            Assert.AreEqual(EmberTemplateDiagnosticCodes.DeploymentBaselineUnrepairable,
                error.Data[EmberTemplateDiagnostics.DataDiagnosticCode]);
            Assert.AreEqual(nameof(EmberTemplateArtifactKind.DeploymentBaseline),
                error.Data[EmberTemplateDiagnostics.DataArtifact]);
            StringAssert.Contains("部署基线", error.Message);
        }

        [Test]
        public void PatchReport_ExportsPlanIdentityAndChanges()
        {
            Asset(_source, "Game/New.txt", "new\n");
            var next = Info("1.2.1");
            var plan = EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next);

            string report = EmberProjectSetup.ExportTemplatePatchReport(plan);
            StringAssert.Contains("\"templateId\": \"fixture\"", report);
            StringAssert.Contains("\"fromVersion\": \"1.2.0\"", report);
            StringAssert.Contains("\"toVersion\": \"1.2.1\"", report);
            StringAssert.Contains("Game/New.txt", report);
            StringAssert.Contains(plan.SourceHash, report);
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private static string ToRelative(string root, string path)
            => path.Substring(root.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');

        /// <summary>独立复刻 v1 规则：仅 .txt/.meta 在测试夹具中按文本归一化，其余按原始字节。</summary>
        private static string V1FileHash(string relative, byte[] bytes)
        {
            string extension = Path.GetExtension(relative);
            bool text = extension.Equals(".txt", StringComparison.OrdinalIgnoreCase)
                || extension.Equals(".meta", StringComparison.OrdinalIgnoreCase);
            if (!text) return CryptographyUtils.GetMD5(bytes);
            string content = Encoding.UTF8.GetString(bytes);
            return CryptographyUtils.GetMD5(content.Replace("\r\n", "\n"));
        }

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

        private DeployedTemplateRecord Record() => EmberProjectSetup.ResolveActiveDeployment(
            JsonUtility.FromJson<DeployedTemplatesData>(
                File.ReadAllText(Path.Combine(_project, RecordPath))));

        private static string Meta(bool folder = false)
            => "fileFormatVersion: 2\nguid: " + Guid.NewGuid().ToString("N") + "\n"
               + (folder ? "folderAsset: yes\n" : "");

        private static void Asset(string root, string relative, string text)
        {
            Write(root, relative, text);
            if (!File.Exists(Path.Combine(root, relative + ".meta")))
                Write(root, relative + ".meta", Meta());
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
