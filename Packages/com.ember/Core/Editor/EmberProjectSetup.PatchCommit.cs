// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UPMManager.Editor;
using Directory = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部方法
        internal static void FinishSceneInstall(Action install, Action verify, Action seal, Action restore)
        {
            try
            {
                install();
                verify();
                seal();
            }
            catch
            {
                restore();
                throw;
            }
        }
        private static string[] PatchOutsidePaths(string projectRoot) => TemplateDirNames.Select(p => Path.Combine(projectRoot, "Assets", p) + ".meta")
            .Concat(new[] { Path.Combine(projectRoot, "Assets/Ember.meta"),
                Path.Combine(projectRoot, DeployedRecordsPath) + ".meta" }).ToArray();
        private static void ConfigurePatchProjection(EmberTemplateCommitOptions options,
            IReadOnlyList<TemplateTransactionTarget> targets, TemplatePatchPlan plan,
            TemplateInfo template, EmberAISkillInstaller.TemplatePreview skills)
        {
            var journal = plan.Migration == null ? null : EmberSceneMigrationJournal.Capture(targets,plan.ProtectedScenes);
            var expected = targets
                .Select(t => EmberTemplateRawTree.Capture(t.StagedPath)).ToArray();
            var sidecars = PatchOutsidePaths(plan.ProjectRoot);
            var outside = sidecars.Select(EmberTemplateRawTree.Capture).ToArray();
            var source = EmberTemplateRawTree.Capture(plan.SourceAssets);
            var projectedRoots = TemplateDirNames.Select(p =>
                EmberTemplateRawTree.Capture(Path.Combine(options.StageRoot, "Assets", p))).ToArray();
            void VerifyOutside()
            {
                plan.ParentSnapshotRaw?.Verify(plan.ParentSnapshot);
                plan.ProtectedScenes?.Verify(Path.Combine(plan.ProjectRoot,"Assets"));
                source.Verify(plan.SourceAssets);
                for (int i = 0; i < sidecars.Length; i++) outside[i].Verify(sidecars[i]);
            }
            void VerifyProjection()
            {
                var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < TemplateDirNames.Length; i++)
                {
                    string root = Path.Combine(plan.ProjectRoot, "Assets", TemplateDirNames[i]);
                    projectedRoots[i].Verify(root);
                    if (!Directory.Exists(root)) continue;
                    if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(root, out _, out string error))
                        throw new InvalidDataException("Patch 最终数据投影校验失败：" + root + " " + error);
                    foreach (string meta in Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories))
                        if (!guids.Add(ReadAssetGuid(meta)))
                            throw new InvalidDataException("Patch 最终数据投影跨根 GUID 重复：" + meta);
                }
            }
            options.ValidateOriginalData = (index, path) =>
            {
                if (index != 0) return;
                plan.Migration?.Verify();
                ValidatePatchPlan(plan, template);
                VerifyOutside();
                EmberAISkillInstaller.ValidateTemplatePreview(skills);
            };
            options.ValidateData = (index, path) =>
            {
                expected[index].Verify(path);
                if (index != options.DataTargetCount - 1) return;
                VerifyOutside();
                VerifyProjection();
            };
            options.FinalValidation = () =>
            {
                VerifyOutside();
                VerifyProjection();
                for (int i = 0; i < targets.Count; i++) expected[i].Verify(targets[i].DestinationPath);
                var record = ReadPatchDeploymentData(plan.ProjectRoot);
                var active = ResolveActiveDeployment(record);
                plan.ProtectedScenes?.RequireRecord(active);
                var baseline = UnityEngine.JsonUtility.FromJson<TemplateInfo>(
                    Ember.UPMManager.Editor.EmberTemplateFileSystem.File.ReadAllText(
                        Path.Combine(plan.ProjectRoot, DeploymentBaselinePath, "template.json")));
                if (record.activeTemplateId != template.id || active.version != template.version || active.contentHash != template.contentHash
                    || baseline.id != template.id || baseline.version != template.version || baseline.contentHash != template.contentHash)
                    throw new InvalidDataException("Patch 部署记录/原稿基线身份不一致。");
                EnsureStoredContentMatchesMetadata(template,
                    Path.Combine(plan.ProjectRoot, DeploymentBaselinePath, "Assets"), "Patch 最终基线",
                    EmberTemplateArtifactKind.DeploymentBaseline);
                var manifest = EmberTemplateBaseline.Read(
                    Path.Combine(plan.ProjectRoot, DeploymentBaselinePath), active);
                if (!manifest.Fresh || !string.Equals(manifest.Manifest.treeHash, template.contentHash, StringComparison.Ordinal))
                    throw new InvalidDataException("Patch 最终基线清单不可用（" + manifest.Status + "）："
                        + (manifest.Error ?? "treeHash 与部署记录不一致") + "。");
                if (journal != null)
                {
                    FinishSceneInstall(() => EmberSceneMigration.Install(journal),
                        () => plan.ProtectedScenes?.Verify(Path.Combine(plan.ProjectRoot,"Assets")),
                        () => journal.Seal(), () => journal.RestoreSettings());
                }
            };
        }
        #endregion
    }
}
