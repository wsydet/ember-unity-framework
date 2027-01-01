// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using File = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;
using System.Linq;
using Ember.Basic;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部方法
        private static EmberAISkillInstaller.TemplatePreview PreviewSkills(
            string projectRoot, string assets, TemplateInfo template, string previousId, bool editing = false,
            EmberAISkillInstaller.ExtensionIdentity[] extensions = null)
        {
            var preview = EmberAISkillInstaller.PreviewTemplateSkills(projectRoot, assets,
                new EmberAISkillInstaller.TemplateContext(template.id, template.version, template.contentHash,
                    previousId, GetFrameworkVersion(), HasSkillEuiApi(), editing,
                    extensions: extensions ?? EmberExtensionProject.SourceIdentities(assets, projectRoot, template.id, template.version),
                    moduleScopes: template.id == EmberFsmBlueprintAccess.CurrentTemplateId ? EmberExtensionDocuments.EnabledScopes : Array.Empty<string>()),
                preserveUnmanagedOnLoad: editing && string.IsNullOrEmpty(previousId) && EmberProjectOperationService.IsSource(false)
                    && Path.GetFullPath(projectRoot) == Directory.GetParent(Application.dataPath).FullName
                    && Path.GetFullPath(assets) == Path.GetFullPath(GetTemplateAssetsPath(template.id))
                    && !File.Exists(EditingRecordPath) && !File.Exists(EditingRecordPath + ".meta"));
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, EditingRecordPath);
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, DeployedRecordsPath);
            EmberAISkillInstaller.BindReadOnlyInput(preview, Path.Combine(assets, "Game/Config/EmberExtensionDefaults.json"));
            string extensionConfiguration = IsEmbeddedPackage() ? "ProjectSettings/EmberExtensions." + template.id + ".json" : "ProjectSettings/EmberExtensions.json";
            EmberAISkillInstaller.BindReadOnlyInput(preview, Path.Combine(projectRoot, extensionConfiguration));
            return preview;
        }

        private static void EnsureSkillSourceGuids(string projectRoot, string sourceAssets)
        {
            string reason = GetTemplateGuidCollisionBlockReason(projectRoot, sourceAssets, true,
                EmberAISkillInstaller.TemplateSourceDirectory);
            if (!string.IsNullOrEmpty(reason)) throw new InvalidOperationException(reason);
        }

        private static bool HasSkillEuiApi()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("Ember.UIExtension.Editor.EUIBindingCodeGenUtility"))
                .FirstOrDefault(t => t != null);
            return type != null && type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Any(m => m.Name == "TryRegenerateCode" && m.ReturnType == typeof(bool)
                    && m.GetParameters().Length == 2 && m.GetParameters()[1].IsOut
                    && m.GetParameters()[0].ParameterType.FullName == "Ember.UIExtension.EUIBinding"
                    && m.GetParameters()[1].ParameterType == typeof(string).MakeByRefType());
        }

        private static EmberAISkillInstaller.TemplatePreview ConfirmLifecycleSkills(
            string projectRoot, string assets, TemplateInfo template, bool editing)
        {
            string previous = editing ? GetEditingTemplate()?.templateId : GetActiveDeployedTemplate()?.templateId;
            var preview = PreviewSkills(projectRoot, assets, template, previous, editing);
            if (!editing && IsEmbeddedPackage() && preview.Differences.Count > 0)
                throw new InvalidOperationException("框架开发项目请通过加载模板建立编辑身份，不通过消费端部署启用模板技能。");
            EmberAISkillInstaller.ValidateTemplatePreview(preview);
            if (editing && (preview.HasChanges || preview.HasUnsyncedSkills)) EmberTemplateLoadProgress.Hide();
            if ((preview.HasChanges || preview.HasUnsyncedSkills) && !EditorUtility.DisplayDialog("模板 Skill 同步预览",
                    string.Join("\n", preview.Differences) + "\n\n旧副本备份到 .utmp/ember-ai-skills。"
                    + "\nAI 客户端可能需要重新加载会话；已载入的内容不能即时撤回。",
                    !preview.HasChanges ? "保留并加载" : preview.NeedsBackupConfirmation ? "备份并同步" : "同步", "取消"))
                throw new OperationCanceledException("已取消模板和技能操作，项目内容未改动。");
            return preview;
        }

        private static void AddPreparedSkills(List<TemplateTransactionTarget> targets,
            EmberAISkillInstaller.TemplatePreview preview, bool allowBackup, string ownedStageRoot = null)
        {
            var prepared = EmberAISkillInstaller.PrepareTemplateSkills(preview, allowBackup, out var backup);
            for (int i = 0; i < prepared.Count; i++)
            {
                var target = prepared[i];
                string staged = ownedStageRoot == null ? target.StagedPath
                    : RestageTemplateSkillTarget(target, ownedStageRoot, i);
                targets.Add(new TemplateTransactionTarget(staged, target.DestinationPath, target.Remove));
            }
            if (backup != null) EmberDebug.LogData(TAG, "模板技能已暂存；旧副本备份：" + backup);
            // Preparation only copies backups; commit remains owned by the template transaction.
        }

        internal static void SetSceneDeployment(DeployedTemplateRecord record,EmberSceneMigration migration,
            bool upgrade,EmberSceneMigration approved)
        {
            if (upgrade && (approved?.Upgrade != true || approved.LegacyId != migration.LegacyId))
                throw new InvalidDataException("旧关卡缺少对应迁移预览。");
            record.sceneSchema = 1;
            record.sceneProject = migration.project;
            record.sceneUpgrade = upgrade;
            record.sceneLegacyId = upgrade ? migration.LegacyId : "";
            record.sceneLegacyGameplay = upgrade ? approved.ConfirmedGameplay() : null;
            record.sceneLegacySettings = upgrade ? migration.oldSettings : EmberSettingsPresentation.Unspecified;
        }

        private static void AddDeploymentRecord(List<TemplateTransactionTarget> targets, string stageRoot,
            string projectRoot, TemplateInfo template, EmberSceneMigration approved = null,bool replace = false)
        {
            string path = Path.Combine(projectRoot, DeployedRecordsPath);
            var data = File.Exists(path) ? JsonUtility.FromJson<DeployedTemplatesData>(File.ReadAllText(path))
                : new DeployedTemplatesData();
            if (data?.records == null) throw new InvalidDataException("部署记录损坏，不能提交模板技能。");
            var old = ResolveActiveDeployment(data);
            bool upgrade = !replace && old != null && old.templateId == template.id && old.version != template.version;
            UpdateDeploymentRecord(data, template);
            if (EmberSceneMigration.Live(projectRoot))
            {
                var file = Path.Combine(GetTemplateAssetsPath(template.id),EmberSceneMigration.Manifest);
                var record = ResolveActiveDeployment(data);
                if ((replace || record.sceneSchema == 0) && File.Exists(file))
                {
                    var migration = JsonUtility.FromJson<EmberSceneMigration>(File.ReadAllText(file));
                    SetSceneDeployment(record,migration,upgrade,approved);
                }
            }
            string staged = Path.Combine(stageRoot, "deployment.json");
            EmberTemplateTransaction.WriteJson(staged, data);
            targets.Add(new TemplateTransactionTarget(staged, path));
        }
        #endregion

        #region 外部方法
        /// <summary>模板技能执行前调用；开发身份与消费身份按正式模式区分。</summary>
        public static string GetTemplateSkillExecutionBlockReason(string skillId)
        {
            var editing = IsEmbeddedPackage() ? GetEditingTemplate() : null;
            var deployed = IsEmbeddedPackage() ? null : GetActiveDeployedTemplate();
            return EmberAISkillInstaller.GetTemplateSkillExecutionBlockReason(
                Directory.GetParent(Application.dataPath).FullName, skillId,
                editing?.templateId ?? deployed?.templateId,
                editing?.templateVersion ?? deployed?.version,
                editing?.contentHash ?? deployed?.contentHash, editing != null, EmberExtensionProject.EnabledIdentities(), EmberExtensionDocuments.EnabledScopes,
                GetFrameworkVersion(), HasSkillEuiApi());
        }

        /// <summary>查看包内模板技能；此预览不代表项目已获得该模板的使用条件。</summary>
        public static EmberAISkillInstaller.TemplatePreview PreviewSelectedTemplateSkills(string templateId)
        {
            var template = GetTemplates().Find(t => t.id == templateId)
                ?? throw new InvalidOperationException("模板不存在。");
            var root = Directory.GetParent(Application.dataPath).FullName;
            return PreviewSkills(root, Path.Combine(GetResolvedPath(PACKAGE), "Templates~", templateId, "Assets"),
                template, IsEmbeddedPackage() ? GetEditingTemplate()?.templateId : GetActiveDeployedTemplate()?.templateId, IsEmbeddedPackage());
        }

        /// <summary>当前正式编辑/部署模板的技能预览。消费端可独立更新兼容的技能，保留业务部署基线。</summary>
        public static EmberAISkillInstaller.TemplatePreview PreviewCurrentTemplateSkills()
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            var editing = IsEmbeddedPackage() ? GetEditingTemplate() : null;
            var deployed = IsEmbeddedPackage() ? null : GetActiveDeployedTemplate();
            string id = editing?.templateId ?? deployed?.templateId;
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("没有正式编辑/部署模板记录；请先加载或部署模板。");
            var template = GetTemplates().Find(t => t.id == id)
                ?? throw new InvalidOperationException("包内已无当前模板，请恢复对应框架版本。");
            if (editing != null)
            {
                EnsureEditingCopyCanSave(template);
                // Source editing is explicit. Save/Bump do not silently overwrite a modified discovery copy.
                return PreviewSkills(root, Application.dataPath, template, id, true);
            }
            string assets = Path.Combine(GetResolvedPath(PACKAGE), "Templates~", id, "Assets");
            return PreviewDeployedTemplateSkillUpdate(root, assets, template, deployed, GetFrameworkVersion(), HasSkillEuiApi());
        }

        internal static EmberAISkillInstaller.TemplatePreview PreviewDeployedTemplateSkillUpdate(
            string projectRoot, string assets, TemplateInfo template, DeployedTemplateRecord deployed,
            string frameworkVersion, bool hasEuiApi)
        {
            if (deployed == null || deployed.templateId != template.id || string.IsNullOrEmpty(deployed.contentHash))
                throw new InvalidOperationException("没有匹配且带 hash 的正式业务部署记录，不能独立更新技能。");
            if (template.versionedContentHash != template.contentHash)
                throw new InvalidOperationException("包内技能源尚未随模板 Bump 封存，不能分发草稿。");
            EnsureStoredContentMatchesMetadata(template, assets, "技能更新");
            EnsureSkillSourceGuids(projectRoot, assets);
            var preview = EmberAISkillInstaller.PreviewTemplateSkills(projectRoot, assets,
                new EmberAISkillInstaller.TemplateContext(template.id, template.version, template.contentHash,
                    deployed.templateId, frameworkVersion, hasEuiApi, false, deployed.version, deployed.contentHash, true,
                    EmberExtensionProject.SourceIdentities(assets, projectRoot, template.id, deployed.version), EmberExtensionDocuments.EnabledScopes));
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, EditingRecordPath);
            EmberAISkillInstaller.BindTemplateIdentityRecord(preview, DeployedRecordsPath);
            return preview;
        }

        /// <summary>显式刷新当前模板的发现副本；重新核对正式身份，保留本地修改备份。</summary>
        public static void SyncCurrentTemplateSkills(EmberAISkillInstaller.TemplatePreview preview, bool allowBackup)
        {
            EmberProjectOperationGate.EnsureAvailable();
            if (preview == null) throw new ArgumentNullException(nameof(preview));
            var current = PreviewCurrentTemplateSkills();
            EmberAISkillInstaller.ValidateTemplatePreview(current);
            if (Path.GetFullPath(current.ProjectRootPath) != Path.GetFullPath(preview.ProjectRootPath)
                || Path.GetFullPath(current.SourceAssetsPath) != Path.GetFullPath(preview.SourceAssetsPath)
                || current.TemplateId != preview.TemplateId || current.TemplateVersion != preview.TemplateVersion
                || current.IsIndependentUpdate != preview.IsIndependentUpdate || current.IsEditing != preview.IsEditing
                || current.TemplateContentHash != preview.TemplateContentHash || current.BusinessContentHash != preview.BusinessContentHash
                || current.BusinessTemplateVersion != preview.BusinessTemplateVersion
                || !current.Differences.SequenceEqual(preview.Differences))
                throw new IOException("模板身份或技能计划在预览后变化，请重新预览。");
            EmberAISkillInstaller.ValidateTemplatePreview(preview);
            CommitTemplateSkillUpdate(preview, allowBackup);
            AssetDatabase.Refresh();
        }

        /// <summary>技能专用事务；不会提交业务目录或部署记录。隔离测试复用同一入口。</summary>
        internal static void CommitTemplateSkillUpdate(EmberAISkillInstaller.TemplatePreview preview, bool allowBackup,
            Action<int> faultInjector = null)
        {
            if (!preview.IsEditing && !preview.IsIndependentUpdate)
                throw new InvalidOperationException("消费端技能更新需要独立更新计划，不能复用完整部署计划。");
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                if (preview.IsIndependentUpdate) EnsureSkillSourceGuids(preview.ProjectRootPath, preview.SourceAssetsPath);
                var targets = new List<TemplateTransactionTarget>();
                AddPreparedSkills(targets, preview, allowBackup);
                EmberAISkillInstaller.ValidateTemplatePreview(preview);
                if (preview.IsIndependentUpdate) EnsureSkillSourceGuids(preview.ProjectRootPath, preview.SourceAssetsPath);
                if (targets.Count > 0) EmberTemplateTransaction.CommitPreparedTargets(targets, faultInjector);
            }
            finally { AssetDatabase.AllowAutoRefresh(); }
        }

        /// <summary>部署/加载暂存与提交入口，也供隔离夹具验证；必须提供经过确认的技能计划。</summary>
        internal static int CommitTemplateDeployment(string projectRoot, string sourceAssets, TemplateInfo template,
            bool replace, EmberAISkillInstaller.TemplatePreview skills, Action<int> faultInjector = null, bool editing = false,
            bool preserveDirectoriesForLoad = false, Action<EmberTemplateCommitOptions> configureLoadCommit = null,
            ConsumerPlanService.Receipt firstReceipt = null)
        {
            if (preserveDirectoriesForLoad && (!replace || !editing || skills == null
                || !skills.IsEditing || skills.IsIndependentUpdate))
                throw new InvalidOperationException("保留目录策略仅接受显式完整编辑 Load 的生命周期计划。");
            if (!preserveDirectoriesForLoad && configureLoadCommit != null)
                throw new ArgumentException("Load 提交配置必须显式 opt-in。", nameof(configureLoadCommit));
            return CommitTemplateDeploymentCore(projectRoot, sourceAssets, template, replace, skills,
                faultInjector, editing, preserveDirectoriesForLoad ? TemplateDeploymentIntent.EditingLoad : TemplateDeploymentIntent.Default,
                configureLoadCommit, firstReceipt: firstReceipt);
        }

        /// <summary>正式消费完整替换；消费身份与编辑 Load 的入口和生命周期互斥。</summary>
        internal static int CommitConsumerTemplateReplacement(string projectRoot, string sourceAssets, TemplateInfo template,
            EmberAISkillInstaller.TemplatePreview skills, Action<int> faultInjector = null,
            Action<EmberTemplateCommitOptions> configureCommit = null, EmberReplacementScenes replacementScenes = null)
        {
            try
            {
                if (skills == null || skills.IsEditing || skills.IsIndependentUpdate)
                    throw new InvalidOperationException("消费完整替换只接受消费部署生命周期计划。");
                return CommitTemplateDeploymentCore(projectRoot, sourceAssets, template, true, skills, faultInjector,
                    false, TemplateDeploymentIntent.ConsumerReplacement, configureCommit, replacementScenes);
            }
            catch (Exception error)
            {
                if (!error.Data.Contains("EmberFilesCommitted"))
                {
                    error.Data["EmberFilesCommitted"] = false;
                    error.Data["EmberRollbackAttempted"] = false;
                    error.Data["EmberRollbackCompleted"] = false;
                }
                throw;
            }
        }

        private enum TemplateDeploymentIntent { Default, EditingLoad, ConsumerReplacement }

        private static int StageDeployment(string projectRoot, string sourceAssets, TemplateInfo template,
            bool replace, bool editing, string stageRoot, List<TemplateTransactionTarget> targets)
        {
            int count = 0;
            foreach (string relative in TemplateDirNames)
            {
                string source = Path.Combine(sourceAssets, relative);
                string destination = Path.Combine(projectRoot, "Assets", relative);
                string staged = Path.Combine(stageRoot, "Assets", relative);
                if (!replace && Directory.Exists(destination)) EmberTemplateTransaction.CopyDirectory(destination, staged);
                if (Directory.Exists(source))
                {
                    Directory.CreateDirectory(staged);
                    if (replace) count += EmberTemplateTransaction.CopyDirectory(source, staged);
                    else
                    {
                        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                        {
                            string target = Path.Combine(staged, file.Substring(source.Length + 1));
                            if (File.Exists(target)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            File.Copy(file, target); count++;
                        }
                    }
                    if (!editing)
                        foreach (string file in Directory.GetFiles(staged, "*", SearchOption.AllDirectories))
                            if (!IsSkillSourcePath(RelativePath(Path.Combine(stageRoot, "Assets"), file),
                                    EmberAISkillInstaller.TemplateSourceDirectory))
                                RewriteVersionMarker(file, template.version, template.frameworkVersion);
                }
                targets.Add(new TemplateTransactionTarget(staged, destination, true));
            }
            return count;
        }

        private static int CommitTemplateDeploymentCore(string projectRoot, string sourceAssets, TemplateInfo template,
            bool replace, EmberAISkillInstaller.TemplatePreview skills, Action<int> faultInjector, bool editing,
            TemplateDeploymentIntent intent, Action<EmberTemplateCommitOptions> configureCommit,
            EmberReplacementScenes replacementScenes = null, ConsumerPlanService.Receipt firstReceipt = null)
        {
            if (editing) EmberTemplateLoadProgress.Report("核对目录安全与 GUID · 同步提交期间 MCP 可能暂停");
            EmberAISkillInstaller.ValidateTemplateBinding(skills, projectRoot, sourceAssets,
                template.id, template.version, template.contentHash);
            if (skills.IsIndependentUpdate || skills.IsEditing != editing) throw new InvalidOperationException("模板编辑/部署计划模式不一致。");
            EmberTemplateTransaction.ValidateDirectorySafety(sourceAssets);
            foreach (string relative in TemplateDirNames)
            {
                EmberTemplateTransaction.ValidateDirectorySafety(Path.Combine(projectRoot, "Assets", relative));
                if (intent == TemplateDeploymentIntent.ConsumerReplacement
                    && (File.Exists(Path.Combine(sourceAssets, relative)) || File.Exists(Path.Combine(projectRoot, "Assets", relative))))
                    throw new IOException("模板业务根必须为目录或缺失：" + relative);
            }
            EnsureNoTemplateGuidCollisions(projectRoot, sourceAssets, replace);
            var sourceRaw = intent == TemplateDeploymentIntent.ConsumerReplacement ? EmberTemplateRawTree.Capture(sourceAssets) : null;
            string recordPath = Path.Combine(projectRoot, DeployedRecordsPath);
            var previousData = File.Exists(recordPath)
                ? JsonUtility.FromJson<DeployedTemplatesData>(File.ReadAllText(recordPath)) : new DeployedTemplatesData();
            if (!editing && previousData?.records == null)
                throw new InvalidDataException("部署记录损坏，不能部署模板。");
            var previous = ResolveActiveDeployment(previousData);
            bool full = intent == TemplateDeploymentIntent.ConsumerReplacement;
            if (full && EmberSceneMigration.Live(projectRoot) && replacementScenes == null)
                throw new InvalidOperationException("缺少完整替换的场景预览。");
            var sceneInstall = editing ? null : EmberSceneMigration.Preview(projectRoot,sourceAssets,template,false,full);
            bool liveLoad = intent == TemplateDeploymentIntent.EditingLoad && EmberSceneMigration.Live(projectRoot);
            string pendingGeneration = null;
            var switchScenes = liveLoad
                ? EmberBuildSceneRegistry.PlanEditingLoad(sourceAssets, template) : null;
            if (!editing && !replace && previous != null
                && (previous.templateId != template.id || previous.version != template.version || previous.contentHash != template.contentHash))
                throw new InvalidOperationException("补齐缺失不能升级模板；同 major.minor 请使用增量更新，跨 major.minor 请保护本地改动后完整部署。");
            string stageRoot = Path.Combine(projectRoot, "Temp", "EmberTemplateDeploy-" + Guid.NewGuid().ToString("N") + "~");
            var targets = new List<TemplateTransactionTarget>();
            int count = 0;
            var commitOptions = intent == TemplateDeploymentIntent.ConsumerReplacement
                ? EmberTemplateCommitOptions.ForConsumerReplacement(stageRoot, TemplateDirNames.Length)
                : intent == TemplateDeploymentIntent.EditingLoad ? EmberTemplateCommitOptions.ForWindows(stageRoot, TemplateDirNames.Length) : null;
            bool ownsStage = false;
            Exception operationError = null;
            // 默认 caller 保持原宽 scope；Windows Load 只在同步 commit 周围禁刷。
            if (commitOptions == null) AssetDatabase.DisallowAutoRefresh();
            try
            {
                if (commitOptions != null)
                {
                    EmberTemplateTransaction.ValidatePathLinks(stageRoot);
                    if (File.Exists(stageRoot) || Directory.Exists(stageRoot))
                        throw new IOException("模板暂存根已被占用，不能认领：" + stageRoot);
                    Directory.CreateDirectory(stageRoot); ownsStage = true;
                    // 容器存在即可；五个缺失业务根仍保持真正缺失。
                    Directory.CreateDirectory(Path.Combine(stageRoot, "Assets"));
                }
                if (editing) EmberTemplateLoadProgress.Report("准备模板文件");
                count = StageDeployment(projectRoot, sourceAssets, template, replace, editing, stageRoot, targets);
                if (editing) EmberTemplateLoadProgress.Report("验证模板副本与 Skill");
                if (!editing) ConsumerPlanService.VerifyStaging?.Invoke(Path.Combine(stageRoot, "Assets"));
                EnsureStoredContentMatchesMetadata(template, sourceAssets, "部署");
                Action verifyRenderingLayers = editing ? () => { }
                    : PrepareRenderingLayers(targets, stageRoot, projectRoot, Path.Combine(stageRoot, "Assets"));
                Action verifyShared = null;
                if (editing)
                {
                    string stagedRecord = Path.Combine(stageRoot, "editing.json");
                    var record = CreateEditingRecord(template);
                    if (EmberProjectOperationService.IsSource(false) && Path.GetFullPath(projectRoot) == Directory.GetParent(Application.dataPath).FullName)
                    {
                        Action checkOriginal = EmberUnloadShared.Capture(projectRoot, record);
                        verifyShared = () =>
                        {
                            checkOriginal();
                            EmberTemplateUnload.CheckLoadFolder(projectRoot, Path.Combine(stageRoot, "Assets"));
                        };
                    }
                    string meta = Path.Combine(projectRoot, EditingRecordPath + ".meta");
                    EmberTemplateTransaction.ValidatePathLinks(meta);
                    if (!File.Exists(meta))
                    {
                        if (File.Exists(Path.Combine(projectRoot, EditingRecordPath)) || Directory.Exists(meta))
                            throw new IOException("编辑记录与 meta 不配对 " + meta);
                        string stagedMeta = stagedRecord + ".meta";
                        string guid = Guid.NewGuid().ToString("N");
                        File.WriteAllText(stagedMeta, "fileFormatVersion: 2\nguid: " + guid +
                            "\nTextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
                            new System.Text.UTF8Encoding(false));
                        record.editingMetaHash = EmberTemplateRawTree.FileValue(stagedMeta);
                        targets.Add(new TemplateTransactionTarget(stagedMeta, meta));
                    }
                    else
                    {
                        string actual = EmberTemplateRawTree.FileValue(meta);
                        if (!File.Exists(Path.Combine(projectRoot, EditingRecordPath)) ||
                            !EmberTemplateUnload.HasMetaProof(record, actual))
                            throw new IOException("编辑记录 meta 与加载证据不符 " + meta);
                        record.editingMetaHash = actual;
                    }
                    record.editingGeneration = Guid.NewGuid().ToString("N");
                    if (liveLoad && GetEditingTemplate()?.templateId != template.id)
                        pendingGeneration = record.editingGeneration;
                    EmberTemplateTransaction.WriteJson(stagedRecord, record);
                    targets.Add(new TemplateTransactionTarget(stagedRecord, Path.Combine(projectRoot, EditingRecordPath)));
                }
                else if (replace || previous == null)
                {
                    AddDeploymentRecord(targets, stageRoot, projectRoot, template,replace:full);
                    AddDeploymentBaseline(targets, stageRoot, projectRoot, sourceAssets, template);
                }
                if (skills != null)
                {
                    AddPreparedSkills(targets, skills, true, commitOptions?.StageRoot);
                    EmberAISkillInstaller.ValidateTemplatePreview(skills);
                }
                // 全量部署由原文件事务回滚，仅保留本次事务内的场景设置保护，不签发迁移撤回票。
                var journal = sceneInstall == null ? null : EmberSceneMigrationJournal.Capture(
                    full ? Array.Empty<TemplateTransactionTarget>() : targets, fullDeployment: full);
                void InstallScenes()
                {
                    if (journal == null) return;
                    try
                    {
                        replacementScenes?.VerifyParked();
                        bool first = !replace && previous == null && firstReceipt is { schema: 3, simulated: false } &&
                            firstReceipt.seal == ConsumerPlanService.Latest(projectRoot)?.seal && !string.IsNullOrEmpty(firstReceipt.seal);
                        EmberSceneMigration.Install(journal, full, first ? sourceAssets : null, template);
                        if (!full) journal.Seal();
                    }
                    catch { journal.RestoreSettings(); throw; }
                }
                if (commitOptions == null)
                {
                    verifyRenderingLayers();
                    EmberTemplateTransaction.CommitPreparedTargets(targets, i=>
                    {
                        faultInjector?.Invoke(i);
                        if (i == targets.Count-1) InstallScenes();
                    },beforeWrite:()=> { verifyShared?.Invoke(); sceneInstall?.Verify(); });
                }
                else
                {
                    ConfigureTemplateProjection(commitOptions, targets, projectRoot, sourceAssets, template, skills, sourceRaw);
                    configureCommit?.Invoke(commitOptions);
                    if (verifyShared != null) commitOptions.ValidateOriginalData += (index, _) =>
                    {
                        if (index == 0) verifyShared();
                    };
                    if (journal != null)
                    {
                        commitOptions.ValidateOriginalData += (i,_)=>{ if (i==0) sceneInstall.Verify(); };
                        commitOptions.FinalValidation += InstallScenes;
                    }
                    if (switchScenes != null) commitOptions.FinalValidation += switchScenes;
                    verifyRenderingLayers();
                    AssetDatabase.DisallowAutoRefresh();
                    try
                    {
                        // 项目中心写入门禁仍核对原场景。门禁通过后、首次备份移动前再停放。
                        EmberTemplateTransaction.CommitPreparedTargets(targets, faultInjector, commitOptions, () =>
                        {
                            if (replacementScenes != null)
                            {
                                ConsumerPlanService.CheckEditor();
                                replacementScenes.Park();
                            }
                            sceneInstall?.Verify();
                        });
                    }
                    catch (Exception failure)
                    {
                        try
                        {
                            if (!commitOptions.RollbackAttempted || commitOptions.RollbackCompleted)
                                replacementScenes?.Restore(commitOptions.FilesCommitted);
                        }
                        catch (Exception restore)
                        {
                            throw new AggregateException("部署未完成，场景恢复失败，请核对现场。", failure, restore);
                        }
                        throw;
                    }
                    finally { AssetDatabase.AllowAutoRefresh(); }
                    if (pendingGeneration != null) EmberExtensionDiscovery.AfterEditingLoad(pendingGeneration);
                    if (replacementScenes != null)
                        RunReplacementPostprocess(() => replacementScenes.Restore(true), "恢复已打开的场景", template, commitOptions);
                }
                return count;
            }
            catch (Exception error)
            {
                operationError = error;
                commitOptions?.AttachResult(error);
                throw;
            }
            finally
            {
                if (commitOptions == null) TryCleanTransactionPath(stageRoot);
                else if (ownsStage && !commitOptions.RetainStage)
                {
                    try { EmberTemplateTransaction.CleanPath(stageRoot); }
                    catch (Exception cleanup)
                    {
                        commitOptions.RetainStage = true;
                        commitOptions.CleanupStatus = "pending";
                        commitOptions.CleanupError = cleanup;
                        if (operationError != null) commitOptions.AttachResult(operationError);
                        EmberDebug.LogWarning(TAG, "模板暂存清理待办，保留实际残留：" + stageRoot + "；" + cleanup);
                    }
                }
                if (commitOptions == null) AssetDatabase.AllowAutoRefresh();
            }
        }
        #endregion
    }
}
