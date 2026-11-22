// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UPMManager.Editor;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        #region 内部方法
        // Installer owns its incoming/backup roots. Only clone candidates into this transaction's stage.
        private static string RestageTemplateSkillTarget(EmberAISkillInstaller.PreparedSkillTarget target,
            string stageRoot, int index)
        {
            string staged = Path.Combine(stageRoot, "PreparedSkills", index.ToString());
            EmberTemplateTransaction.ValidateDirectorySafety(target.StagedPath);
            EmberTemplateTransaction.ValidatePathLinks(staged);
            if (F.Exists(staged) || D.Exists(staged)) throw new IOException("模板技能候选已被占用：" + staged);
            var original = EmberTemplateRawTree.Capture(target.StagedPath);
            if (target.Remove)
            {
                if (original.Nodes.Count != 0) throw new IOException("删除技能目标的候选必须缺失：" + target.StagedPath);
                return staged;
            }
            if (original.Nodes.Count == 0) throw new IOException("模板技能候选缺失：" + target.StagedPath);
            foreach (var node in original.Nodes)
            {
                string destination = EmberTemplateRawTree.At(staged, node.Key);
                if (node.Value == "D") D.CreateDirectory(destination);
                else
                {
                    D.CreateDirectory(Path.GetDirectoryName(destination));
                    F.Copy(EmberTemplateRawTree.At(target.StagedPath, node.Key), destination);
                }
            }
            // Strict physical topology: unlike CopyDirectory, do not materialize folder-meta-only paths.
            original.Verify(target.StagedPath);
            original.Verify(staged);
            return staged;
        }

        private static void ConfigureTemplateProjection(EmberTemplateCommitOptions options,
            IReadOnlyList<TemplateTransactionTarget> targets, string projectRoot, string sourceAssets,
            TemplateInfo template, EmberAISkillInstaller.TemplatePreview skills, EmberTemplateRawTree sourceRaw = null)
        {
            bool consumer = sourceRaw != null;
            // Freeze fields as well as normalized metadata: callers must not silently re-sign a changed source.
            string identity = UnityEngine.JsonUtility.ToJson(template);
            string stagedAssets = Path.Combine(options.StageRoot, "Assets");
            if (!EmberTemplateInheritanceEngine.TryValidateTemplateAssets(stagedAssets, out _, out var validationError))
                throw new InvalidOperationException("模板候选资源/.meta/GUID 校验失败：" + validationError);
            var expected = targets.Take(TemplateDirNames.Length)
                .Select(t => EmberTemplateRawTree.Capture(t.StagedPath)).ToArray();
            var hashes = targets.Take(TemplateDirNames.Length).Select(t =>
                D.Exists(t.StagedPath) ? ComputeTemplateContentHash(t.StagedPath) : null).ToArray();
            var sidecars = TemplateDirNames.Select(p => Path.Combine(projectRoot, "Assets", p) + ".meta")
                .Concat(new[] { Path.Combine(projectRoot, "Assets/Ember.meta") }).ToArray();
            var protectedTrees = sidecars.Select(EmberTemplateRawTree.Capture).ToArray();
            void VerifySourceAndOutside()
            {
                sourceRaw?.Verify(sourceAssets);
                if (consumer && identity != UnityEngine.JsonUtility.ToJson(template))
                    throw new IOException("消费完整替换模板身份在准备后变化。");
                EnsureStoredContentMatchesMetadata(template, sourceAssets, "模板提交");
                EnsureNoTemplateGuidCollisions(projectRoot, sourceAssets, true);
                for (int i = 0; i < sidecars.Length; i++) protectedTrees[i].Verify(sidecars[i]);
            }
            // Validate the combined legal candidate before any part can be moved out of stage.
            EnsureNoTemplateGuidCollisions(projectRoot, Path.Combine(options.StageRoot, "Assets"), true);
            options.ValidateOriginalData = (index, path) =>
            {
                if (index != 0) return;
                VerifySourceAndOutside();
                EmberAISkillInstaller.ValidateTemplateBinding(skills, projectRoot, sourceAssets,
                    template.id, template.version, template.contentHash);
                EmberAISkillInstaller.ValidateTemplatePreview(skills);
            };
            options.ValidateData = (index, path) =>
            {
                expected[index].Verify(path);
                string actual = D.Exists(path) ? ComputeTemplateContentHash(path) : null;
                if (actual != hashes[index]) throw new IOException("模板数据投影 hash 不一致：" + path);
                // New data is now present. Never revalidate the old local skills preview here.
                if (index == TemplateDirNames.Length - 1)
                {
                    if (consumer)
                        foreach (string relative in TemplateDirNames)
                        {
                            string root = Path.Combine(projectRoot, "Assets", relative);
                            if (D.Exists(root) && !EmberTemplateInheritanceEngine.TryValidateTemplateAssets(root, out _, out var error))
                                throw new IOException("消费完整替换落位资源/.meta/GUID 校验失败：" + root + " " + error);
                        }
                    VerifySourceAndOutside();
                }
            };
            if (consumer)
            {
                var auxiliary = targets.Skip(TemplateDirNames.Length).Select(t => EmberTemplateRawTree.Capture(t.StagedPath)).ToArray();
                options.FinalValidation = () =>
                {
                    VerifySourceAndOutside();
                    for (int i = 0; i < auxiliary.Length; i++) auxiliary[i].Verify(targets[i + TemplateDirNames.Length].DestinationPath);
                    var record = UnityEngine.JsonUtility.FromJson<DeployedTemplatesData>(F.ReadAllText(Path.Combine(projectRoot, DeployedRecordsPath)));
                    var active = ResolveActiveDeployment(record);
                    var baseline = UnityEngine.JsonUtility.FromJson<TemplateInfo>(F.ReadAllText(Path.Combine(projectRoot, DeploymentBaselinePath, "template.json")));
                    if (record.activeTemplateId != template.id || active == null || active.version != template.version || active.contentHash != template.contentHash
                        || baseline.id != template.id || baseline.version != template.version || baseline.contentHash != template.contentHash)
                        throw new IOException("消费完整替换部署记录/原稿基线身份不一致。");
                    EnsureStoredContentMatchesMetadata(template, Path.Combine(projectRoot, DeploymentBaselinePath, "Assets"), "消费原稿基线");
                };
            }
        }
        #endregion
    }
}
