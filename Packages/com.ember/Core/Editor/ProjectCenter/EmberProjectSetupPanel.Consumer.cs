// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

namespace Ember.Core.Editor
{
    internal sealed partial class EmberProjectSetupPanel
    {
        private Plans.Plan _consumer;
        private int _filter, _page;

        private int _reviewRevision;
        private bool _reviewBusy;

        // 全树比较、正式写入及结果核对移出 IMGUI。导航或销毁窗口后丢弃旧回调。
        private void QueueReview(System.Action action, string failure)
        {
            if (_reviewBusy || _context.OperationsBlocked) return;
            int revision = _reviewRevision;
            _reviewBusy = true;
            EditorApplication.delayCall += () =>
            {
                if (_reviewRevision != revision) return;
                if (_pendingSelection != null && _pendingSelection != _selectedTemplateId) { CancelPlan(); return; }
                _reviewBusy = false;
                RunOperation(action, failure);
                if (_consumer?.Closed == true) _patchChoices.Clear();
            };
        }

        internal void InvalidateContext(string reason)
        {
            var old = _consumer;
            InvalidatePreview();
            if (old == null) return;
            _lastResult = "计划已失效：" + reason + "。请重新预览。";
            int revision = _reviewRevision;
            EditorApplication.delayCall += () =>
            {
                if (revision != _reviewRevision || _context.OperationsBlocked || _reviewBusy) return;
                try
                {
                    string difference = Plans.FirstDifference(old);
                    if (difference != null) _lastResult = "计划已失效，首差：" + difference + "。请重新预览。";
                }
                catch (System.Exception error) { _lastResult = "计划已失效，核对输入失败：" + error.Message; }
                _context.Repaint();
            };
        }

        private void CancelPlan()
        {
            ClearModules();
            _reviewRevision++;
            _reviewBusy = false;
            _patchAutoFoldout = false;
            _consumer?.Cancel();
            _consumer = null;
            _patchPlan = null;
            _patchChoices.Clear();
            _filter = _page = 0;
        }

        private void StartPreview(TemplateInfo template, bool replace)
        {
            CancelPlan();
            QueueReview(() =>
            {
                _consumer = Plans.Preview(template.id, replace);
                _patchPlan = _consumer.Patch;
                _patchStaleNextAt = 0;
            }, "预览失败");
            GUIUtility.ExitGUI();
        }

        private void DrawConsumer(TemplateInfo template, DeployedTemplateRecord active, bool same, bool change, bool ambiguous)
        {
            Plans.Receipt receipt;
            try { receipt = Plans.Latest(Directory.GetParent(Application.dataPath).FullName); }
            catch (System.Exception ex) { EditorGUILayout.HelpBox(ex.Message, MessageType.Error); return; }
            if (receipt != null)
            {
                DrawReceipt(receipt);
                if (receipt.Pending)
                {
                    if (receipt.CanResume && GUILayout.Button("核对现场并仅续办未完成步骤"))
                        QueueReview(() => _lastResult = Plans.Resume(receipt.id).Summary, "续办失败");
                    return;
                }
            }
            if (ambiguous) return;
            bool patch = same && EmberProjectSetup.IsForwardTemplatePatch(active.version, template.version);
            using (new EditorGUI.DisabledScope(_context.OperationsBlocked || _reviewBusy))
            {
                if (_consumer == null)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (!same || patch || active.version == template.version && active.contentHash == template.contentHash)
                            if (GUILayout.Button(change ? "预览更换模板" : patch ? "预览补丁增量更新" : same ? "预览补齐缺失" : "预览首次部署"))
                                StartPreview(template, change);
                        if (same && GUILayout.Button("预览全量部署")) StartPreview(template, true);
                    }
                    if (patch)
                    {
                        if (GUILayout.Button("修复过期原稿清单") && EditorUtility.DisplayDialog("修复原稿清单",
                            "将按部署记录和原稿检查并修复清单。", "确认修复", "取消"))
                            QueueReview(() =>
                            {
                                Plans.CheckEditor();
                                var diagnosis = EmberProjectSetup.DiagnoseTemplateBaseline(template.id);
                                if (diagnosis.repairKind != EmberTemplateRepairKinds.Manifest)
                                    throw new System.InvalidOperationException(diagnosis.message);
                                _lastResult = EmberProjectSetup.RepairTemplateDeploymentBaseline(template.id);
                            }, "清单修复失败");
                        if (GUILayout.Button("从旧模板恢复部署基线"))
                        {
                            string folder = EditorUtility.OpenFolderPanel("选择部署时旧版本模板的 Assets 目录", "", "");
                            if (!string.IsNullOrEmpty(folder)) QueueReview(() =>
                            {
                                Plans.CheckEditor();
                                EmberProjectSetup.RestoreTemplateDeploymentBaseline(folder);
                                _lastResult = "基线已恢复，请重新预览。";
                            }, "恢复基线失败");
                        }
                    }
                    return;
                }
                DrawReview(template);
            }
        }

        internal static void DrawReceipt(Plans.Receipt receipt)
        {
            EditorGUILayout.HelpBox(receipt.Summary, receipt.Pending ? MessageType.Warning : MessageType.Info);
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("复制回执及核对路径")) EditorGUIUtility.systemCopyBuffer = receipt.Summary;
            if (GUILayout.Button("定位回执文件")) EditorUtility.RevealInFinder(receipt.Path);
        }

        internal void DrawReview(TemplateInfo template)
        {
            var plan = _consumer;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(plan.Title, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("返回", EditorStyles.toolbarButton) || GUILayout.Button("取消计划", EditorStyles.toolbarButton))
                {
                    CancelPlan();
                    GUIUtility.ExitGUI();
                }
            }
            if (_patchPlan != null) DrawPatchUpdate(template);
            else if (GUILayout.Button("重新预览", GUILayout.Width(110))) StartPreview(template, plan.Replace);
            if (plan.Closed) return;
            if (!string.IsNullOrWhiteSpace(plan.SceneReview))
                EditorGUILayout.HelpBox(plan.SceneReview, MessageType.Warning);
            if (plan.Candidate == null)
            {
                ClearModules();
                EditorGUILayout.HelpBox("尚无最终候选，请解决冲突或重新预览。", MessageType.Warning);
                return;
            }
            GUILayout.Label($"最终影响    {plan.Candidate.Paths.Count} 个文件    /    {plan.Layers}    /    P  {plan.Candidate.Digest.Substring(0, 16)}", EditorStyles.boldLabel);
            string[] filters = { "全部", "新增", "修改", "删除", "保留", "本地与目标不同" };
            int filter = GUILayout.Toolbar(_filter, filters.Select((x, i) =>
                x + " " + plan.Impact.Count(line => i == 0 || line.Contains(x))).ToArray());
            if (filter != _filter) { _page = 0; _filter = filter; }
            var rows = plan.Impact.Where(x => filter == 0 || x.Contains(filters[filter])).ToArray();
            int last = Mathf.Max(0, (rows.Length - 1) / 10);
            _page = Mathf.Min(last, _page);
            foreach (var row in rows.Skip(_page * 10).Take(10)) GUILayout.Label(row, EditorStyles.wordWrappedMiniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("上一页")) _page = Mathf.Max(0, _page - 1);
                GUILayout.Label($"{_page + 1} / {last + 1}");
                if (GUILayout.Button("下一页")) _page = Mathf.Min(last, _page + 1);
            }
            EditorGUILayout.HelpBox("提交后处理 Build Settings、场景映射、资源刷新" +
                (plan.Patch == null ? "，可能打开 " + EmberBuildSceneRegistry.Describe() : "") + "。\nSkill：" +
                (string.IsNullOrEmpty(plan.Skills) ? "无差异" : plan.Skills), MessageType.Info);
            if (_moduleProjection != null && _moduleProjection != plan.Candidate) ClearModules();
            if (_moduleDelta.Count > 0) EditorGUILayout.HelpBox(ModuleChanges(), MessageType.Warning);
            using (new EditorGUI.DisabledScope(_context.OperationsBlocked ||
                _reviewBusy || !plan.Live || ModuleAssemblyReview.Pending != ""))
            {
                if (GUILayout.Button(plan.Replace ? "全量部署" : "确认应用已审阅的变更", GUILayout.Height(32)) &&
                    (plan.Replace ? Plans.ConfirmReplacement(plan.Title, "\n" + plan.SceneReview + ModuleChanges() +
                        (string.IsNullOrEmpty(plan.Skills) ? "" : "\n同步模板 Skill 并备份旧副本：\n" + plan.Skills), EditorUtility.DisplayDialog)
                    : EditorUtility.DisplayDialog(plan.Title,"将提交已审阅的文件及部署记录。" + ModuleChanges(), "确认应用", "取消")))
                {
                    QueueReview(() =>
                    {
                        try
                        {
                            bool customize = _moduleDelta.Count > 0;
                            if (customize)
                            {
                                if (plan.Final() != _moduleProjection) throw new IOException("候选已变化。");
                                ModuleAssemblyReview.Prepare(_candidateModules, _moduleDelta, plan.Target, plan);
                            }
                            var result = Plans.Apply(plan);
                            _lastResult = result.Summary;
                            if (customize && result.Complete && !result.Pending)
                            {
                                _lastResult += "\n部署已提交，模块未应用。域重载后请进入模块待核。";
                                ModuleAssemblyReview.Request();
                            }
                        }
                        finally { CancelPlan(); }
                    }, "应用失败");
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
