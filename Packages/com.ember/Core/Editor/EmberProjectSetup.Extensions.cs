using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Project = Ember.Core.Editor.EmberExtensionProject;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部方法
        private const string DEFAULTS_FILE = "Game/Config/EmberExtensionDefaults.json";

        private static string DefaultsStamp(string path) =>
            File.Exists(path) ? ModuleDeclarationReader.Hash(File.ReadAllBytes(path)) : "missing";

        private static void CheckAuthorDefaultsFile()
        {
            if (BuildPipeline.isBuildingPlayer || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isUpdating || EditorApplication.isCompiling ||
                !File.Exists(Project.DefaultsPath + ".meta") ||
                AssetDatabase.LoadAllAssetsAtPath(Project.DefaultsPath).Any(o => o && EditorUtility.IsDirty(o)))
                throw new InvalidOperationException("请先核对默认组合、meta 和未保存内容，并等待编辑器空闲。");
        }

        private static byte[] DefaultsBytes(Project.Configuration value) =>
            Encoding.UTF8.GetBytes(JsonUtility.ToJson(value, true));

        internal static string PreviewAuthorDefaults() => AuthorDefaults(out _);

        private static string AuthorDefaults(out byte[] bytes)
        {
            EmberExtensionPanel.RequireCleanDraft();
            EnsureTemplateDevelopmentAllowed();
            CheckAuthorDefaultsFile();
            var edit = GetEditingTemplate() ?? throw new InvalidDataException("请先加载待维护的模板。");
            var template = GetTemplates().Single(t => t.id == edit.templateId);
            EnsureEditingCopyCanSave(template);
            var stored = GetTemplateAssetsPath(template.id);
            EnsureStoredContentMatchesMetadata(template, stored, "签收扩展默认组合");
            if (DefaultsStamp(Project.DefaultsPath + ".meta") != DefaultsStamp(Path.Combine(stored, DEFAULTS_FILE + ".meta")))
                throw new InvalidDataException("默认组合 meta 与原稿不符。");
            var old = JsonUtility.FromJson<Project.Configuration>(File.ReadAllText(Project.DefaultsPath));
            var target = Project.ReviewDefaults(old, template.id, template.version, false)
                ?? throw new InvalidDataException("当前默认组合未选择蓝图、关卡制作或试玩。");
            bytes = DefaultsBytes(target);
            var lines = target.bindings.Select(binding =>
            {
                var previous = old.bindings?.SingleOrDefault(b => b?.id == binding.id);
                var deps = Project.All.Single(d => d.Id == binding.id).Dependencies;
                return binding.id + " [" + string.Join(", ", deps) + "]\n" +
                    previous?.contractVersion + "/" + previous?.contentHash + " → " + binding.contractVersion + "/" + binding.contentHash;
            });
            return $"{template.id} {old.ownerTemplateVersion} → {template.version}  {template.contentHash}\n" +
                $"仅写 {Project.DefaultsPath}，不保存模板，不改项目覆盖或 Skill。\n显式项 {string.Join(", ", target.enabled)}\n" +
                string.Join("\n", lines) + "\n覆盖 " + DefaultsStamp(Project.ConfigurationPath) +
                "\n身份 " + DefaultsStamp(EditingRecordPath) + " meta " + DefaultsStamp(Project.DefaultsPath + ".meta") +
                "\n文件 " + DefaultsStamp(Project.DefaultsPath) + " → " + ModuleDeclarationReader.Hash(bytes);
        }

        internal static void ApplyAuthorDefaults(string reviewed)
        {
            if (AuthorDefaults(out var bytes) != reviewed) throw new IOException("默认组合已变化，请重新预览。");
            var stage = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp", "EmberDefaults-" + Guid.NewGuid().ToString("N") + "~");
            var staged = Path.Combine(stage, "defaults.json");
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                Directory.CreateDirectory(stage);
                File.WriteAllBytes(staged, bytes);
                EmberTemplateTransaction.CommitPreparedTargets(new[] { new TemplateTransactionTarget(staged, ToFullPath(Project.DefaultsPath)) },
                    beforeWrite: () =>
                    {
                        if (AuthorDefaults(out _) != reviewed || !File.ReadAllBytes(staged).SequenceEqual(bytes))
                            throw new IOException("默认组合确认后发生变化，已中止。");
                    });
            }
            finally { TryCleanTransactionPath(stage); AssetDatabase.AllowAutoRefresh(); }
            AssetDatabase.ImportAsset(Project.DefaultsPath, ImportAssetOptions.ForceSynchronousImport);
            EmberEditorMetadataCache.Invalidate();
            EmberConditionalMenu.Refresh();
        }

        internal static Project.Configuration CheckSignedDefaults(string assets, TemplateInfo template)
        {
            var path = Path.Combine(assets, DEFAULTS_FILE);
            if (!File.Exists(path)) return null;
            var value = JsonUtility.FromJson<Project.Configuration>(File.ReadAllText(path));
            return Project.ReviewDefaults(value, template.id, template.version, true);
        }

        // 结构校验与维护校验仍检查原保存树。此处只投影唯一的已签收文件。
        internal static string ReviewVersionDefaults(TemplateInfo original, TemplateInfo updated)
            => VersionDefaults(GetTemplateAssetsPath(original.id), original, updated, out _, out _);

        private static string VersionDefaults(string assets, TemplateInfo original, TemplateInfo updated,
            out byte[] bytes, out EmberTemplateBaselineManifest manifest)
        {
            bytes = null;
            manifest = null;
            var current = CheckSignedDefaults(assets, original);
            if (current == null || original.version == updated.version) return null;
            if (original.contentHash == original.versionedContentHash)
                throw new InvalidDataException("默认组合不能单独触发空升版，请先保存实际内容。");
            EnsureEditingCopyCanSave(original);
            CheckAuthorDefaultsFile();
            var stored = Path.Combine(assets, DEFAULTS_FILE);
            if (DefaultsStamp(stored) != DefaultsStamp(Project.DefaultsPath) ||
                DefaultsStamp(stored + ".meta") != DefaultsStamp(Project.DefaultsPath + ".meta"))
                throw new InvalidDataException("默认组合作者稿与已保存原件不一致，请先保护并保存。");
            current.ownerTemplateVersion = updated.version;
            Project.ReviewDefaults(current, original.id, updated.version, true);
            bytes = DefaultsBytes(current);
            manifest = EmberTemplateBaseline.Capture(assets, updated);
            var row = manifest.files.Single(f => f.path == DEFAULTS_FILE);
            row.hash = EmberContentHash.ComputeFile(DEFAULTS_FILE, bytes, manifest.hashVersion);
            row.size = bytes.Length;
            manifest.treeHash = EmberTemplateBaseline.ComputeManifestTree(manifest, manifest.hashVersion);
            manifest.source.packageContentHash = manifest.treeHash;
            return $"{original.id} {original.version} → {updated.version}，同步模板和作者 {Project.DefaultsPath}\n" +
                $"已审文件 {DefaultsStamp(stored)} → {ModuleDeclarationReader.Hash(bytes)}，meta {DefaultsStamp(stored + ".meta")}\n" +
                $"树与封存 {original.contentHash} → {manifest.treeHash}，保留已有迁移声明。首次迁移请先核对原目标版本。";
        }

        internal static void CommitExtensionDiscoveryPruning(EmberAISkillInstaller.TemplatePreview preview)
        {
            var targets = new List<TemplateTransactionTarget>();
            AddPreparedSkills(targets, preview, true);
            EmberAISkillInstaller.ValidateTemplatePreview(preview);
            if (targets.Count > 0) EmberTemplateTransaction.CommitPreparedTargets(targets);
        }
        internal static EmberAISkillInstaller.TemplatePreview PreviewExtensionSkills(EmberExtensionProject.Configuration config)
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            var editing = IsEmbeddedPackage() ? GetEditingTemplate() : null;
            var deployed = IsEmbeddedPackage() ? null : GetActiveDeployedTemplate();
            string id = editing?.templateId ?? deployed?.templateId;
            if (string.IsNullOrEmpty(id))
            {
                if (EmberAISkillInstaller.HasTemplateSkillOwnership(root)) throw new InvalidOperationException("缺少正式模板身份，请先恢复模板记录。");
                return null;
            }
            var preview = EmberAISkillInstaller.PreviewExtensionComposition(root, Application.dataPath,
                new EmberAISkillInstaller.TemplateContext(id, editing?.templateVersion ?? deployed.version,
                    editing?.contentHash ?? deployed.contentHash, id, GetFrameworkVersion(), HasSkillEuiApi(), editing != null,
                    extensions: EmberExtensionProject.Identities(EmberExtensionProject.ResolveConfiguration(config, id, EmberExtensionProject.CurrentTemplateVersion)),
                    moduleScopes: EmberExtensionDocuments.EnabledScopes));
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, EditingRecordPath);
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, DeployedRecordsPath);
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, EmberExtensionProject.ConfigurationPath);
            EmberAISkillInstaller.BindReadOnlyInput(preview, EmberExtensionProject.DefaultsPath);
            return preview;
        }

        internal static void CommitExtensionConfiguration(EmberExtensionProject.Configuration config)
        {
            var preview = PreviewExtensionSkills(config);
            if (preview != null) EmberAISkillInstaller.ValidateTemplatePreview(preview);
            string root = Directory.GetParent(Application.dataPath).FullName;
            string stage = Path.Combine(root, "Temp", "EmberExtension-" + Guid.NewGuid().ToString("N") + "~");
            var targets = new List<TemplateTransactionTarget>();
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                string file = Path.Combine(stage, "configuration.json");
                EmberTemplateTransaction.WriteJson(file, config);
                targets.Add(new TemplateTransactionTarget(file, Path.Combine(root, EmberExtensionProject.ConfigurationPath)));
                if (preview != null) AddPreparedSkills(targets, preview, true);
                if (preview != null) EmberAISkillInstaller.ValidateTemplatePreview(preview);
                EmberTemplateTransaction.CommitPreparedTargets(targets);
            }
            finally { TryCleanTransactionPath(stage); AssetDatabase.AllowAutoRefresh(); }
        }
        #endregion
    }
}
