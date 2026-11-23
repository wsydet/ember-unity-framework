// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Core.Editor;
using Ember.UPMManager.Editor;
using NUnit.Framework;

namespace Ember.UI.Tests
{
    public class EmberTemplateRenderingLayerEditTests
    {
        #region 内部参数
        private static readonly string[] NAMES = { "EUIBackdrop0", "EUIBackdrop1", "EUIBackdrop2", "EUIBackdrop3" };
        private string _root;
        private string _project;
        private string _assets;
        #endregion

        #region 内部方法
        private static string Settings(params (int index, string name)[] custom)
        {
            var layers = new string[32];
            layers[0] = "Default"; layers[1] = "TransparentFX"; layers[2] = "Ignore Raycast";
            layers[4] = "Water"; layers[5] = "UI";
            foreach (var pair in custom) layers[pair.index] = pair.name;
            return "%YAML 1.1\r\n--- !u!78 &1\r\nTagManager:\r\n  tags: [KeepMe]\r\n  layers:\r\n"
                + string.Concat(layers.Select(n => "  - " + n + "\r\n"))
                + "  m_SortingLayers:\r\n  - name: Farm\r\n    uniqueID: 123\r\n  m_RenderingLayers:\r\n  - Default\r\n";
        }

        private void Write(string root, string path, string text)
        {
            string full = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, text, new UTF8Encoding(false));
        }

        private TemplateInfo Prepare(bool installation = true)
        {
            Write(_assets, "Game/Local.txt", "incoming");
            if (installation)
            {
                Write(_assets, "GameResource/Resources/Config/UIFoundation/EUIBackdropInstallation.asset",
                    "MonoBehaviour:\n  _reservedLayers:\n" + string.Concat(NAMES.Select(n => "  - " + n + "\n"))
                    + "  _originalUiRendererIndex: -1\n");
                Write(_assets, "Game/Scenes/FrameworkScene.unity",
                    "--- !u!20 &1\nCamera:\n  m_CullingMask:\n    serializedVersion: 2\n    m_Bits: 55\n");
            }
            foreach (string path in Directory.GetFiles(_assets, "*", SearchOption.AllDirectories))
                Write(_assets, path.Substring(_assets.Length + 1) + ".meta", "guid: " + Guid.NewGuid().ToString("N") + "\n");
            foreach (string path in Directory.GetDirectories(_assets, "*", SearchOption.AllDirectories))
                Write(_assets, path.Substring(_assets.Length + 1) + ".meta", "guid: " + Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
            var template = new TemplateInfo { id = "base", schemaVersion = EmberTemplateInheritanceEngine.CurrentSchemaVersion,
                version = "0.1.0", frameworkVersion = "0.28.2" };
            template.contentHash = EmberTemplateInheritanceEngine.ComputeTemplateContentHash(_assets);
            template.versionedContentHash = template.contentHash;
            return template;
        }

        private EmberAISkillInstaller.TemplatePreview Preview(TemplateInfo template) =>
            EmberAISkillInstaller.PreviewTemplateSkills(_project, _assets,
                new EmberAISkillInstaller.TemplateContext(template.id, template.version, template.contentHash, null, "0.28.2", true));
        #endregion

        #region 外部方法
        [SetUp] public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "EmberRenderingLayers-" + Guid.NewGuid().ToString("N"));
            _project = Path.Combine(_root, "Project"); _assets = Path.Combine(_root, "Template", "Assets");
        }

        [TearDown] public void TearDown()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        [Test] public void Allocation_PreservesBusinessLayersAndOtherSettings_AndIsIdempotent()
        {
            string original = Settings((8, "Farm"), (29, "FarmFx"));
            string result = EmberProjectSetup.AddRenderingLayerNames(original, NAMES, 55);
            Assert.AreEqual(original.Replace("  - FarmFx\r\n  - \r\n  - \r\n",
                    "  - FarmFx\r\n  - EUIBackdrop2\r\n  - EUIBackdrop3\r\n")
                .Replace("  - \r\n  - \r\n  - FarmFx", "  - EUIBackdrop0\r\n  - EUIBackdrop1\r\n  - FarmFx"), result);
            Assert.AreEqual(result, EmberProjectSetup.AddRenderingLayerNames(result, NAMES, 55));
        }

        [Test] public void Allocation_ReusesExistingNamesAndSkipsCameraVisibleSlots()
        {
            string result = EmberProjectSetup.AddRenderingLayerNames(Settings((12, NAMES[0])), NAMES, 55u | (1u << 31));
            StringAssert.Contains("  - EUIBackdrop0\r\n", result);
            Assert.AreEqual(1, result.Split(new[] { "EUIBackdrop0" }, StringSplitOptions.None).Length - 1);
            StringAssert.Contains("  - EUIBackdrop1\r\n  - EUIBackdrop2\r\n  - EUIBackdrop3\r\n  - \r\n", result);
        }

        [Test] public void Allocation_InsufficientSlotsAndNameConflictsFailBeforeWriting()
        {
            string occupied = Settings(Enumerable.Range(8, 24).Select(i => (i, "Farm" + i)).ToArray());
            Assert.Throws<InvalidOperationException>(() => EmberProjectSetup.AddRenderingLayerNames(occupied, NAMES, 55));
            Assert.Throws<InvalidOperationException>(() => EmberProjectSetup.AddRenderingLayerNames(Settings((5, NAMES[0])), NAMES, 0));
            Assert.Throws<InvalidOperationException>(() => EmberProjectSetup.AddRenderingLayerNames(Settings((10, NAMES[0])), NAMES, 1u << 10));
            Assert.Throws<InvalidOperationException>(() => EmberProjectSetup.AddRenderingLayerNames(Settings((10, NAMES[0]), (11, NAMES[0])), NAMES, 0));
        }

        [Test] public void Deployment_FirstDeployAndRepairConfigureLayersWithoutChangingTemplateBaseline()
        {
            var template = Prepare();
            string settings = Settings((8, "Farm"));
            Write(_project, "ProjectSettings/TagManager.asset", settings);
            EmberProjectSetup.CommitTemplateDeployment(_project, _assets, template, false, Preview(template));
            string configured = File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset"));
            StringAssert.Contains("  - EUIBackdrop0\r\n  - EUIBackdrop1\r\n  - EUIBackdrop2\r\n  - EUIBackdrop3\r\n", configured);
            Assert.AreEqual(template.contentHash, EmberTemplateInheritanceEngine.ComputeTemplateContentHash(_assets));
            // Existing projects can explicitly repair missing settings without replacing business files.
            Write(_project, "ProjectSettings/TagManager.asset", settings);
            Write(_project, "Assets/Game/Local.txt", "consumer custom UI");
            EmberProjectSetup.CommitTemplateDeployment(_project, _assets, template, false, Preview(template));
            Assert.AreEqual(configured, File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
            Assert.AreEqual("consumer custom UI", File.ReadAllText(Path.Combine(_project, "Assets/Game/Local.txt")));
        }

        [Test] public void Deployment_FailureAfterSettingsCommitRollsBackSettingsBusinessAndIdentity()
        {
            var template = Prepare();
            string settings = Settings((8, "Farm"));
            Write(_project, "ProjectSettings/TagManager.asset", settings);
            Write(_project, "Assets/Game/Keep.txt", "original");
            Assert.Throws<IOException>(() => EmberProjectSetup.CommitTemplateDeployment(_project, _assets, template,
                false, Preview(template), index => { if (index == 6) throw new IOException("injected after settings"); }));
            Assert.AreEqual(settings, File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
            Assert.AreEqual("original", File.ReadAllText(Path.Combine(_project, "Assets/Game/Keep.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "Assets/Game/Local.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "Assets/Editor/EmberDeployedTemplates.json")));
        }

        [Test] public void Deployment_WithoutBackdropDoesNotRequireOrCreateTagManager()
        {
            var template = Prepare(false);
            EmberProjectSetup.CommitTemplateDeployment(_project, _assets, template, false, Preview(template));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
        }

        [Test] public void Replacement_ConfiguresLayersAndRollsBackWithBusinessFiles()
        {
            var template = Prepare();
            string settings = Settings((8, "Farm"));
            Write(_project, "ProjectSettings/TagManager.asset", settings);
            Write(_project, "Assets/Game/Keep.txt", "original");
            Assert.Throws<IOException>(() => EmberProjectSetup.CommitConsumerTemplateReplacement(_project, _assets,
                template, Preview(template), index => { if (index == 6) throw new IOException("injected after settings"); }));
            Assert.AreEqual(settings, File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
            Assert.AreEqual("original", File.ReadAllText(Path.Combine(_project, "Assets/Game/Keep.txt")));
            EmberProjectSetup.CommitConsumerTemplateReplacement(_project, _assets, template, Preview(template));
            StringAssert.Contains("EUIBackdrop3", File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "Assets/Game/Keep.txt")));
        }

        [Test] public void Deployment_ExhaustedLayersBlocksBeforeBusinessOrIdentityChanges()
        {
            var template = Prepare();
            string settings = Settings(Enumerable.Range(8, 24).Select(i => (i, "Farm" + i)).ToArray());
            Write(_project, "ProjectSettings/TagManager.asset", settings);
            Write(_project, "Assets/Game/Keep.txt", "original");
            Assert.Throws<InvalidOperationException>(() => EmberProjectSetup.CommitTemplateDeployment(
                _project, _assets, template, false, Preview(template)));
            Assert.AreEqual(settings, File.ReadAllText(Path.Combine(_project, "ProjectSettings/TagManager.asset")));
            Assert.AreEqual("original", File.ReadAllText(Path.Combine(_project, "Assets/Game/Keep.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "Assets/Game/Local.txt")));
            Assert.IsFalse(File.Exists(Path.Combine(_project, "Assets/Editor/EmberDeployedTemplates.json")));
        }
        #endregion
    }
}
