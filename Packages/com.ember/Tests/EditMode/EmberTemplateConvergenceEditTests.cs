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
    /// <summary>
    /// 0.32-C 行为收敛：计划失效（P）、身份漂移与所有权默认值（C）、封存结构检查（S）。
    /// 只操作 Library 下的临时工程与临时模板目录，不触碰包内已封存模板与真实项目。
    /// </summary>
    public sealed class EmberTemplateConvergenceEditTests
    {
        #region 内部参数

        private string _root;
        private string _project;
        private string _source;
        private string _packageRoot;
        private string _templateRoot;

        private const string RecordPath = "Assets/Editor/EmberDeployedTemplates.json";
        private const string GeneratedFontPath =
            "GameResource/Resources/UI/Common/Fonts/EmberGenerated/Font.asset";
        private const string SeededConfigPath = "Resources/EmberDebugConfig.asset";

        #endregion

        // --------------------------------------------------------

        #region 生命周期

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetFullPath("Library"), "EmberConvergenceTests-" + Guid.NewGuid().ToString("N"));
            _project = Path.Combine(_root, "Project");
            _source = Path.Combine(_root, "Source");
            _packageRoot = Path.Combine(_root, "Package");
            _templateRoot = Path.Combine(_packageRoot, "Templates~", "fixture");
            Directory.CreateDirectory(_project);
            Asset(_source, "Game/Shared.txt", "old");
            Asset(_source, "Game/Local.txt", "local base");
            Deploy(Info("1.2.0"));
        }

        [TearDown]
        public void TearDown()
        {
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                TestContext.Out.WriteLine("Retained failed convergence fixture: " + _root);
                return;
            }
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        #endregion

        // --------------------------------------------------------

        #region P：计划失效与提交 guard

        [Test]
        public void P01_LocalChangeAfterPreview_SealsOnlyWarnBlockApplyAndAllowRePreview()
        {
            Asset(_source, "Game/Shared.txt", "new");
            var next = Info("1.2.1");
            var plan = Plan(next);
            Assert.IsNull(EmberProjectSetup.DescribeTemplatePatchStaleness(plan), "未变动的项目不应被判过期。");

            Asset(_project, "Assets/Game/Shared.txt", "after preview");

            string first = EmberProjectSetup.DescribeTemplatePatchStaleness(plan);
            Assert.IsNotNull(first, "预览后本地变化必须被识别。");
            StringAssert.Contains("Assets/Game/Shared.txt", first);

            string before = Fingerprint();
            var error = Assert.Throws<IOException>(() =>
                EmberProjectSetup.CommitTemplatePatch(plan, next, null));
            StringAssert.Contains("EMB-2107", error.Message);
            StringAssert.Contains("已写入 0 个文件", error.Message);
            StringAssert.Contains("Assets/Game/Shared.txt", error.Message);
            Assert.AreEqual(before, Fingerprint(), "过期计划不得写入任何文件。");

            var refreshed = Plan(next);
            Assert.IsNull(EmberProjectSetup.DescribeTemplatePatchStaleness(refreshed), "重新预览后应可再次应用。");
            var choices = refreshed.Changes.Where(change => change.IsConflict)
                .ToDictionary(change => change.UnitPath, change => TemplateConflictChoice.KeepChild);
            EmberProjectSetup.CommitTemplatePatch(refreshed, next, choices);
            Assert.AreEqual("after preview", Read("Assets/Game/Shared.txt"), "重新预览应基于当前本地内容。");
            Assert.AreEqual("1.2.1", Record().version);
        }

        [TestCase("baseline")]
        [TestCase("record")]
        public void P02_BaselineOrRecordChangeAfterPreview_IsStale(string input)
        {
            Asset(_source, "Game/Shared.txt", "new");
            var next = Info("1.2.1");
            var plan = Plan(next);

            if (input == "baseline")
                Asset(Path.Combine(_project, EmberProjectSetup.DeploymentBaselinePath, "Assets"),
                    "Game/Shared.txt", "damaged baseline");
            else
                File.WriteAllText(Path.Combine(_project, RecordPath), "{broken");

            string first = EmberProjectSetup.DescribeTemplatePatchStaleness(plan);
            Assert.IsNotNull(first);
            StringAssert.Contains(
                input == "baseline" ? "EmberTemplateBaseline~" : "EmberDeployedTemplates.json", first);

            string before = Fingerprint();
            var error = Assert.Throws<IOException>(() =>
                EmberProjectSetup.CommitTemplatePatch(plan, next, null));
            StringAssert.Contains("EMB-2107", error.Message);
            Assert.AreEqual(before, Fingerprint());
        }

        [Test]
        public void P03_CommitGuardStaysAuthoritativeWhenStatFingerprintLooksUnchanged()
        {
            Asset(_source, "Game/Shared.txt", "abcd");
            var next = Info("1.2.1");
            var plan = Plan(next);

            // 等长改写 + 复原最后写入时间：stat 级指纹刻意看不到，只有字节 guard 能拦。
            string local = Path.Combine(_project, "Assets/Game/Shared.txt");
            DateTime mtime = File.GetLastWriteTimeUtc(local);
            File.WriteAllText(local, "abce");
            File.SetLastWriteTimeUtc(local, mtime);
            TestContext.Out.WriteLine("stat 级判定：" + (EmberProjectSetup.DescribeTemplatePatchStaleness(plan) ?? "<未发现变化>"));

            string before = Fingerprint();
            var error = Assert.Throws<IOException>(() =>
                EmberProjectSetup.CommitTemplatePatch(plan, next, null));
            StringAssert.Contains("EMB-2107", error.Message);
            StringAssert.Contains("已写入 0 个文件", error.Message);
            Assert.AreEqual(before, Fingerprint(), "绕过 UI 直接提交也必须零写入。");
            Assert.AreEqual("abce", Read("Assets/Game/Shared.txt"), "本地内容不得被 guard 改动。");
        }

        [Test]
        public void P04_FocusAndPlayModeDoNotAdvanceProjectChangeToken()
        {
            var context = new EmberSetupWindowContext(null);
            context.Invalidate();
            context.Invalidate();
            Assert.AreEqual(0, context.ProjectChangeToken, "聚焦/重绘/播放模式切换不得推进失效令牌。");
            context.NotifyProjectChanged();
            Assert.AreEqual(1, context.ProjectChangeToken, "真实项目变化才推进令牌。");

            Asset(_source, "Game/Shared.txt", "new");
            var next = Info("1.2.1");
            var plan = Plan(next);
            context.Invalidate();
            Assert.IsNull(EmberProjectSetup.DescribeTemplatePatchStaleness(plan));
            Assert.IsNull(EmberProjectSetup.DescribeTemplatePatchStaleness(plan), "重复校验必须稳定。");
        }

        #endregion

        // --------------------------------------------------------

        #region C：身份漂移与文件所有权

        [Test]
        public void C01_IdentityDriftIsKeptLocalWithoutWritingBusinessFile()
        {
            Asset(_source, "Game/Drift.txt", "same");
            Deploy(Info("1.2.0"));
            string localAsset = Path.Combine(_project, "Assets/Game/Drift.txt");
            string localMeta = localAsset + ".meta";
            // 内容完全一致，只有本地 .meta 的 GUID 与模板不同。
            Write(_project, "Assets/Game/Drift.txt", "same");
            Write(_project, "Assets/Game/Drift.txt.meta", Meta());
            string localGuid = ReadGuid(localMeta);
            string localMetaText = File.ReadAllText(localMeta);

            var next = Info("1.2.1");
            var plan = Plan(next);
            var drift = plan.Changes.Single(change => change.UnitPath == "Game/Drift.txt");
            Assert.AreEqual(TemplateChangeKind.IdentityDrift, drift.Kind);
            Assert.IsFalse(drift.IsConflict, "身份漂移不是冲突，不应要求手选。");
            Assert.AreEqual(TemplateConflictChoice.KeepChild, drift.RecommendedChoice);
            Assert.IsFalse(drift.WillChangeChildContent);

            int written = EmberProjectSetup.CommitTemplatePatch(plan, next, null);
            Assert.AreEqual(0, written, "身份漂移不写任何业务文件。");
            Assert.AreEqual("same", Read("Assets/Game/Drift.txt"));
            Assert.AreEqual(localMetaText, File.ReadAllText(localMeta), "本地 .meta 必须原样保留。");
            Assert.AreEqual(localGuid, ReadGuid(localMeta));

            string receipt = File.ReadAllText(LatestReceipt("preview.json"));
            StringAssert.Contains("IdentityDrift", receipt, "回执必须记录 IdentityDrift 自动决策。");
        }

        [Test]
        public void C08_GeneratedAndSeededFilesAreKeptLocalWithoutPromptOrBlock()
        {
            Asset(_source, SeededConfigPath, "seed v1");
            Asset(_source, GeneratedFontPath, "font v1");
            Deploy(Info("1.2.0"));

            // 双方都改：模板改默认值，本地也改；约定分类应零询问、零阻断、保留本地。
            Asset(_source, SeededConfigPath, "seed v2");
            Asset(_source, GeneratedFontPath, "font v2");
            Asset(_project, "Assets/" + SeededConfigPath, "local seed");
            Asset(_project, "Assets/" + GeneratedFontPath, "local font");

            var next = Info("1.2.1");
            var plan = Plan(next);
            var seeded = plan.Changes.Single(change => change.UnitPath == SeededConfigPath);
            var generated = plan.Changes.Single(change => change.UnitPath == GeneratedFontPath);
            Assert.AreEqual(TemplateChangeKind.KeepChildSeeded, seeded.Kind);
            Assert.AreEqual(TemplateChangeKind.KeepChildGenerated, generated.Kind);
            Assert.AreEqual(TemplateConflictChoice.KeepChild, seeded.RecommendedChoice);
            Assert.AreEqual(TemplateConflictChoice.KeepChild, generated.RecommendedChoice);
            Assert.IsFalse(seeded.IsConflict);
            Assert.IsFalse(generated.IsConflict);
            Assert.IsFalse(plan.Changes.Any(change => change.IsConflict), "约定分类不应产生需决策项。");

            int written = EmberProjectSetup.CommitTemplatePatch(plan, next, null);
            Assert.AreEqual(0, written);
            Assert.AreEqual("local seed", Read("Assets/" + SeededConfigPath));
            Assert.AreEqual("local font", Read("Assets/" + GeneratedFontPath));

            string receipt = File.ReadAllText(LatestReceipt("preview.json"));
            StringAssert.Contains("SeededKept", receipt);
            StringAssert.Contains("GeneratedKept", receipt);
        }

        [Test]
        public void C09_IdentityDriftNeverAdoptsParentIdentity()
        {
            Asset(_source, "Game/Drift.txt", "same");
            Deploy(Info("1.2.0"));
            Write(_project, "Assets/Game/Drift.txt.meta", Meta());

            var next = Info("1.2.1");
            var plan = Plan(next);
            Assert.IsTrue(plan.Changes.Any(change => change.Kind == TemplateChangeKind.IdentityDrift));
            Assert.IsFalse(
                plan.Changes.Any(change => change.ApplyMode == TemplateChangeApplyMode.AcceptParent),
                "0.32 不启用“采用模板身份”。");
            Assert.IsFalse(plan.Changes.Any(change => change.WillChangeChildContent));
        }

        [Test]
        public void C10_ClonePreservesOwnershipAndMigrationDeclarations()
        {
            var source = new TemplateInfo
            {
                schemaVersion = 2,
                id = "fixture",
                version = "1.0.0",
                contentHash = "hash",
                versionedContentHash = "hash",
                migrations = { new TemplateMigrationDeclaration { id = "ember.sample", version = 1, introducedIn = "1.0.0" } },
                generatedFiles = { "GameResource/**/EmberGenerated/**" },
                seededFiles = { SeededConfigPath }
            };

            var clone = EmberTemplateInheritanceEngine.Clone(source);
            Assert.AreEqual(1, clone.migrations.Count);
            Assert.AreEqual("ember.sample", clone.migrations[0].id);
            Assert.AreEqual(1, clone.generatedFiles.Count);
            Assert.AreEqual(1, clone.seededFiles.Count);

            clone.migrations[0].id = "changed";
            clone.generatedFiles.Add("extra");
            Assert.AreEqual("ember.sample", source.migrations[0].id, "拷贝必须是深拷贝，不能共享声明实例。");
            Assert.AreEqual(1, source.generatedFiles.Count);
        }

        #endregion

        // --------------------------------------------------------

        #region S：封存结构检查

        [Test]
        public void S01_PatchSealWithStructuralChangeIsBlockedAndWritesNothing()
        {
            CreateSealedFixture("1.2.0");
            var original = ReadTemplateInfo();
            RenameAsset(TemplateAssets, "Game/Keep.txt", "Game/Renamed.txt");
            var updated = SealInfo("1.2.1");

            var error = Assert.Throws<InvalidDataException>(() =>
                EmberProjectSetup.CommitVersionMetadata(_packageRoot, original, updated));
            StringAssert.Contains("EMB-2113", error.Message);
            StringAssert.Contains("minor", error.Message);
            StringAssert.Contains("migrations", error.Message);
            Assert.AreEqual("1.2.0", ReadTemplateInfo().version, "被阻断时不得写入 template.json。");
            Assert.AreEqual("1.2.0", ReadSeal().templateVersion, "被阻断时不得改写 seal-manifest。");
            Assert.IsTrue(File.Exists(Path.Combine(TemplateAssets, "Game/Renamed.txt")));
        }

        [Test]
        public void S02_PatchSealWithDeclaredMigrationIsAllowed()
        {
            CreateSealedFixture("1.2.0");
            var original = ReadTemplateInfo();
            RenameAsset(TemplateAssets, "Game/Keep.txt", "Game/Renamed.txt");
            var updated = SealInfo("1.2.1");
            updated.migrations.Add(new TemplateMigrationDeclaration
            {
                id = "ember.font-layout-flat",
                version = 1,
                introducedIn = "1.2.1"
            });

            var check = EmberProjectSetup.EnsureTemplateSealStructure(_packageRoot, original, updated);
            Assert.IsTrue(check.HasComparison);
            Assert.IsTrue(check.PatchLevel);
            Assert.IsTrue(check.MigrationDeclared);
            Assert.IsFalse(check.Blocked);
            Assert.AreEqual(2, check.RemovedPaths, "资源与其 .meta 各算一处删除。");
            Assert.AreEqual(2, check.AddedPaths);

            EmberProjectSetup.CommitVersionMetadata(_packageRoot, original, updated);
            Assert.AreEqual("1.2.1", ReadTemplateInfo().version);
            Assert.AreEqual("ember.font-layout-flat", ReadTemplateInfo().migrations.Single().id);
            var seal = ReadSeal();
            Assert.AreEqual("1.2.1", seal.templateVersion);
            Assert.AreEqual(updated.contentHash, seal.treeHash);
        }

        [Test]
        public void S03_FirstSealOnlyWritesManifestWithoutComparison()
        {
            Write(TemplateAssets, "Game/Keep.txt", "keep");
            Write(TemplateAssets, "Game/Keep.txt.meta", Meta());
            var original = SealInfo("1.2.0");
            EmberTemplateTransaction.WriteTemplateJson(Path.Combine(_templateRoot, "template.json"), original);
            Assert.IsFalse(File.Exists(Path.Combine(_templateRoot, EmberTemplateBaseline.SealManifestFileName)));

            var updated = SealInfo("1.2.1");
            var check = EmberProjectSetup.EnsureTemplateSealStructure(_packageRoot, original, updated);
            Assert.IsFalse(check.HasComparison, "首次封存只生成清单，不做对比。");
            Assert.IsFalse(check.Blocked);

            EmberProjectSetup.CommitVersionMetadata(_packageRoot, original, updated);
            var seal = ReadSeal();
            Assert.IsNotNull(seal);
            Assert.AreEqual("1.2.1", seal.templateVersion);
            Assert.AreEqual(updated.contentHash, seal.treeHash);
            Assert.IsTrue(seal.files.Any(file => file.path == "Game/Keep.txt"));
            Assert.IsTrue(seal.files.Any(file => file.path == "Game/Keep.txt.meta"));
        }

        [Test]
        public void S04_PatchSealWithContentOnlyChangePasses()
        {
            CreateSealedFixture("1.2.0");
            var original = ReadTemplateInfo();
            Write(TemplateAssets, "Game/Keep.txt", "keep fixed");
            var updated = SealInfo("1.2.1");

            var check = EmberProjectSetup.EnsureTemplateSealStructure(_packageRoot, original, updated);
            Assert.IsTrue(check.HasComparison);
            Assert.IsTrue(check.PatchLevel);
            Assert.AreEqual(0, check.StructuralChanges, "内容变化不属于结构变化。");
            Assert.IsFalse(check.Blocked);

            EmberProjectSetup.CommitVersionMetadata(_packageRoot, original, updated);
            Assert.AreEqual("1.2.1", ReadTemplateInfo().version);
            Assert.AreEqual(updated.contentHash, ReadSeal().treeHash);
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private string TemplateAssets => Path.Combine(_templateRoot, "Assets");

        private void CreateSealedFixture(string version)
        {
            Write(TemplateAssets, "Game/Keep.txt", "keep");
            Write(TemplateAssets, "Game/Keep.txt.meta", Meta());
            var info = SealInfo(version);
            EmberTemplateTransaction.WriteTemplateJson(
                Path.Combine(_templateRoot, "template.json"), info);
            EmberTemplateBaseline.WriteSeal(
                _templateRoot, EmberTemplateBaseline.Capture(TemplateAssets, info));
        }

        private TemplateInfo SealInfo(string version)
        {
            string hash = EmberProjectSetup.ComputeTemplateContentHash(TemplateAssets);
            return new TemplateInfo
            {
                schemaVersion = EmberTemplateInheritanceEngine.CurrentSchemaVersion,
                id = "fixture",
                version = version,
                frameworkVersion = "0.31.0",
                contentHash = hash,
                versionedContentHash = hash
            };
        }

        private TemplateInfo ReadTemplateInfo() =>
            JsonUtility.FromJson<TemplateInfo>(
                File.ReadAllText(Path.Combine(_templateRoot, "template.json")));

        private EmberTemplateBaselineManifest ReadSeal()
        {
            var seal = EmberTemplateBaseline.ReadSeal(_templateRoot, out string error);
            Assert.IsNull(error, error);
            return seal;
        }

        private static void RenameAsset(string assetsRoot, string from, string to)
        {
            string source = Path.Combine(assetsRoot, from);
            string destination = Path.Combine(assetsRoot, to);
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.Move(source, destination);
            File.Move(source + ".meta", destination + ".meta");
        }

        private TemplatePatchPlan Plan(TemplateInfo next) =>
            EmberProjectSetup.BuildTemplatePatchPlan(_project, _source, next);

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
            JsonUtility.FromJson<DeployedTemplatesData>(Read(RecordPath)));

        private string Read(string path) => File.ReadAllText(Path.Combine(_project, path));

        private string LatestReceipt(string fileName)
        {
            string root = Path.Combine(_project, ".utmp", "ember-upgrade");
            Assert.IsTrue(Directory.Exists(root), "回执目录未生成。");
            return Directory.GetDirectories(root)
                .OrderBy(path => path, StringComparer.Ordinal)
                .Select(path => Path.Combine(path, fileName))
                .Last(path => File.Exists(path));
        }

        private static string ReadGuid(string metaPath)
        {
            foreach (string line in File.ReadAllLines(metaPath))
                if (line.StartsWith("guid: ", StringComparison.Ordinal))
                    return line.Substring("guid: ".Length).Trim();
            return null;
        }

        private string Fingerprint() => RawTree(_project, true);

        private static string RawTree(string root, bool excludeTemp = false)
        {
            bool Include(string path) => !excludeTemp
                || (!path.StartsWith(Path.Combine(root, "Temp") + Path.DirectorySeparatorChar)
                    && !path.StartsWith(Path.Combine(root, ".utmp") + Path.DirectorySeparatorChar));
            var directories = Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                .Where(Include).Select(path => "D:" + path.Substring(root.Length));
            var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(Include)
                .Select(path => "F:" + path.Substring(root.Length) + ":"
                    + Convert.ToBase64String(File.ReadAllBytes(path)));
            return string.Join("\n", directories.Concat(files).OrderBy(path => path, StringComparer.Ordinal));
        }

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
