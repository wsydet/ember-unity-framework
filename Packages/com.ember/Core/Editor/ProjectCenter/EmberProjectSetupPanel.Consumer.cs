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

        private string _expandedReceipt, _expandedResult;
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
            _deploymentScroll = Vector2.zero;
            _expandedReceipt = null;
            QueueReview(() =>
            {
                _consumer = Plans.Preview(template.id, replace);
                _patchPlan = _consumer.Patch;
                _patchStaleNextAt = 0;
            }, "预览失败");
            GUIUtility.ExitGUI();
        }

        private System.Action DrawConsumer(TemplateInfo template, DeployedTemplateRecord active, bool same, bool change, bool ambiguous)
        {
            Plans.Receipt receipt;
            try { receipt = Plans.Latest(Directory.GetParent(Application.dataPath).FullName); }
            catch (System.Exception ex)
            {
                DrawResult("读取回执失败：" + ex, MessageType.Error);
                return null;
            }
            if (receipt != null) DrawReceipt(receipt);
            if (receipt?.Pending == true)
            {
                return () =>
                {
                    if (!receipt.CanResume)
                    {
                        EditorGUILayout.HelpBox(receipt.Progress + "。保留回执及恢复目录，核对现场，禁止重新部署。", MessageType.Warning);
                        return;
                    }
                    using var disabled = new EditorGUI.DisabledScope(_context.OperationsBlocked || _reviewBusy);
                    string label = receipt.WaitingForCompilation
                        ? "编译及域重载完成后继续" : "核对现场并仅续办未完成步骤";
                    if (GUILayout.Button(label + "   ·   " + receipt.templateId, GUILayout.Height(32)))
                        QueueReview(() => ResumeDeployment(receipt.id), "续办失败");
                };
            }
            if (ambiguous) return null;
            bool patch = same && EmberProjectSetup.IsForwardTemplatePatch(active.version, template.version);
            using (new EditorGUI.DisabledScope(_context.OperationsBlocked || _reviewBusy))
            {
                if (_consumer == null)
                {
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
                    return () =>
                    {
                        using var disabled = new EditorGUI.DisabledScope(_context.OperationsBlocked || _reviewBusy);
                        using var row = new EditorGUILayout.HorizontalScope();
                        if (!same || patch || active.version == template.version && active.contentHash == template.contentHash)
                        {
                            string label = change ? "预览更换模板" : patch ? "预览补丁增量更新" : same ? "预览补齐缺失" :
                                CanRetryDeployment(receipt, template.id) ? "重新部署（先预览）" : "预览首次部署";
                            if (GUILayout.Button(label + "   ·   " + template.id, GUILayout.Height(32)))
                                StartPreview(template, change);
                        }
                        if (same && GUILayout.Button("预览全量部署", GUILayout.Height(32))) StartPreview(template, true);
                    };
                }
                DrawReview(template);
                return DrawConfirmation;
            }
        }

        internal static bool CanRetryDeployment(Plans.Receipt receipt, string id) =>
            receipt != null && !receipt.Pending && !receipt.committed && receipt.state == "已回滚" && receipt.templateId == id;

        internal static string FirstLine(string text)
        {
            string value = text?.Trim() ?? "";
            int end = value.IndexOfAny(new[] { '\r', '\n' });
            if (end >= 0) value = value.Substring(0, end);
            return value.Length > 180 ? value.Substring(0, 179) + "…" : value;
        }

        private void DrawLastResult()
        {
            if (!string.IsNullOrEmpty(_lastResult))
                DrawResult(_lastResult, _lastResult.StartsWith("❌") ? MessageType.Error : MessageType.Info);
        }

        private void DrawResult(string text, MessageType type)
        {
            string summary = FirstLine(text);
            EditorGUILayout.HelpBox(summary, type);
            if (summary == text) return;
            bool expanded = EditorGUILayout.Foldout(_expandedResult == text, "完整操作信息", true);
            _expandedResult = expanded ? text : null;
            if (expanded) EditorGUILayout.HelpBox(text, MessageType.None);
        }

        private static void ResumeDeployment(string operationId)
        {
            var result = Plans.Resume(operationId);
            if (!result.Complete || result.Pending || ModuleAssemblyReview.Pending == "") return;
            // 首次部署的编译和域重载也会被模块待核记录捕获，已有证据时不重复触发。
            var ticket = ModuleAssemblyReview.Load();
            if (NeedsModuleCompilation(result, ticket, ModuleAssemblyReview.Status))
                ModuleAssemblyReview.Request();
        }

        internal static bool NeedsModuleCompilation(Plans.Receipt result, ModuleAssemblyReview.Ticket ticket, string status) =>
            result.Complete && !result.Pending && ticket.state == "部署待核" && ticket.id == result.id &&
            ticket.projection == result.expected && status == "等待编译";

        internal static string ReceiptMessage(Plans.Receipt receipt)
        {
            string message = $"最近操作   {FirstLine(receipt.title)}   ·   {receipt.Progress}";
            if (!string.IsNullOrWhiteSpace(receipt.error)) message += "\n" + FirstLine(receipt.error);
            return message;
        }

        private void DrawReceipt(Plans.Receipt receipt)
        {
            bool failed = !string.IsNullOrWhiteSpace(receipt.error);
            string message = ReceiptMessage(receipt);
            if (receipt.Complete && !receipt.Pending && ModuleAssemblyReview.Pending != "")
                message += "\n模块仍有待办，请进入「模块装配」核对编译及结果。";
            EditorGUILayout.HelpBox(message, failed ? MessageType.Error : receipt.Pending ? MessageType.Warning : MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                bool expanded = EditorGUILayout.Foldout(_expandedReceipt == receipt.id, "完整回执与错误详情", true);
                _expandedReceipt = expanded ? receipt.id : null;
                if (GUILayout.Button("复制回执及核对路径")) EditorGUIUtility.systemCopyBuffer = receipt.Summary;
                if (GUILayout.Button("定位回执文件")) EditorUtility.RevealInFinder(receipt.Path);
            }
            if (_expandedReceipt == receipt.id) EditorGUILayout.HelpBox(receipt.Summary, MessageType.None);
        }

        private void DrawReview(TemplateInfo template)
        {
            var plan = _consumer;
            string heading = FirstLine(plan.Title);
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(heading, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("返回", EditorStyles.toolbarButton) || GUILayout.Button("取消计划", EditorStyles.toolbarButton))
                {
                    CancelPlan();
                    GUIUtility.ExitGUI();
                }
            }
            if (heading != plan.Title)
                EditorGUILayout.HelpBox(plan.Title.StartsWith(heading, System.StringComparison.Ordinal)
                    ? plan.Title.Substring(heading.Length).Trim() : plan.Title, MessageType.Warning);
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
        }

        private void DrawConfirmation()
        {
            var plan = _consumer;
            if (plan == null || plan.Closed || plan.Candidate == null) return;
            using (new EditorGUI.DisabledScope(_context.OperationsBlocked ||
                _reviewBusy || !plan.Live || ModuleAssemblyReview.Pending != ""))
            {
                if (GUILayout.Button(plan.Replace ? "全量部署" : "确认应用已审阅的变更", GUILayout.Height(32)) &&
                    (plan.Replace ? Plans.ConfirmReplacement(plan.Title, "\n" + plan.SceneReview + ModuleChanges() +
                        (string.IsNullOrEmpty(plan.Skills) ? "" : "\n同步模板 Skill 并备份旧副本：\n" + plan.Skills), EditorUtility.DisplayDialog)
                    : EditorUtility.DisplayDialog(FirstLine(plan.Title), plan.Title + "\n将提交已审阅的文件及部署记录。" + ModuleChanges(), "确认应用", "取消")))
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
                            if (customize && result.Complete && !result.Pending)
                            {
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
