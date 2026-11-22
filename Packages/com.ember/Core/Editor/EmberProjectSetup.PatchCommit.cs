// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UPMManager.Editor;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部方法
        private static string[] PatchOutsidePaths(string projectRoot) => TemplateDirNames.Select(p => Path.Combine(projectRoot, "Assets", p) + ".meta")
            .Concat(new[] { Path.Combine(projectRoot, "Assets/Ember.meta") }).ToArray();
        private static void ConfigurePatchProjection(EmberTemplateCommitOptions options,
            IReadOnlyList<TemplateTransactionTarget> targets, TemplatePatchPlan plan,
            TemplateInfo template, EmberAISkillInstaller.TemplatePreview skills)
        {
            var expected = targets.Take(options.DataTargetCount)
                .Select(t => EmberTemplateRawTree.Capture(t.StagedPath)).ToArray();
            var sidecars = PatchOutsidePaths(plan.ProjectRoot);
            var outside = sidecars.Select(EmberTemplateRawTree.Capture).ToArray();
            var source = EmberTemplateRawTree.Capture(plan.SourceAssets);
            var projectedRoots = TemplateDirNames.Select(p =>
                EmberTemplateRawTree.Capture(Path.Combine(options.StageRoot, "Assets", p))).ToArray();
            void VerifyOutside()
            {
                source.Verify(plan.SourceAssets);
                for (int i = 0; i < sidecars.Length; i++) outside[i].Verify(sidecars[i]);
            }
            options.ValidateOriginalData = (index, path) =>
            {
                if (index != 0) return;
                ValidatePatchPlan(plan, template);
                VerifyOutside();
                EmberAISkillInstaller.ValidateTemplatePreview(skills);
            };
            options.ValidateData = (index, path) =>
            {
                expected[index].Verify(path);
                if (index != options.DataTargetCount - 1) return;
                VerifyOutside();
                for (int i = 0; i < TemplateDirNames.Length; i++)
                    projectedRoots[i].Verify(Path.Combine(plan.ProjectRoot, "Assets", TemplateDirNames[i]));
                if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(
                    Path.Combine(plan.ProjectRoot, "Assets"), out _, out string error))
                    throw new InvalidDataException("Patch 最终数据投影校验失败：" + error);
                EnsureStoredContentMatchesMetadata(template,
                    Path.Combine(plan.ProjectRoot, DeploymentBaselinePath, "Assets"), "Patch 最终基线");
            };
        }
        #endregion
    }
}
