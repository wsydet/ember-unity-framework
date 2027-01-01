// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using Ember.UPMManager.Editor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 外部方法
        internal static EmberAISkillInstaller.TemplatePreview PreviewLoadSkills(string id)
        {
            EmberTemplateLoadProgress.Report("核对模板开发权限与包路径");
            EnsureTemplateDevelopmentAllowed();
            EmberTemplateLoadProgress.Report("读取模板与封存状态");
            var template = GetTemplates().Find(t => t.id == id) ?? throw new InvalidOperationException("模板不存在。");
            if (template.contentHash != template.versionedContentHash && GuardDerivedStored(template) == null)
                throw new InvalidOperationException("Load 需要已封存模板。");
            string assets = GetTemplateAssetsPath(id);
            EmberTemplateLoadProgress.Report("核对模板封存内容");
            EnsureStoredContentMatchesMetadata(template, assets, "加载预览");
            EmberTemplateLoadProgress.Report("预览 Skill 与扩展身份");
            return PreviewSkills(Directory.GetParent(Application.dataPath).FullName,
                assets, template, GetEditingTemplate()?.templateId, true);
        }

        internal static int CommitLoadOperation(string id, EmberAISkillInstaller.TemplatePreview preview)
        {
            EnsureTemplateDevelopmentAllowed();
            var template = GetTemplates().Find(t => t.id == id) ?? throw new InvalidOperationException("模板不存在。");
            return CommitTemplateDeployment(Directory.GetParent(Application.dataPath).FullName,
                GetTemplateAssetsPath(id), template, true, preview, editing: true, preserveDirectoriesForLoad: true);
        }

        internal static void CommitSkillOperation(EmberAISkillInstaller.TemplatePreview preview, bool allowBackup)
        {
            EmberProjectOperationGate.EnsureAvailable();
            var current = PreviewCurrentTemplateSkills();
            EmberAISkillInstaller.ValidateTemplatePreview(current);
            EmberAISkillInstaller.ValidateTemplatePreview(preview);
            CommitTemplateSkillUpdate(preview, allowBackup);
        }
        #endregion
    }
}
