// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System.Collections.Generic;
using System.IO;
using System.Linq;

using Ember.Basic;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>统一项目中心的消费端初始化页。</summary>
    internal sealed partial class EmberProjectSetupPanel
    {
        #region 内部参数

        private const string TAG = LogTags.CoreEditor;

        private readonly EmberSetupWindowContext _context;
        private string _lastResult;
        private string _selectedTemplateId;
        private Vector2 _templateScroll;
        private Vector2 _detailScroll;
        private TemplatePatchPlan _patchPlan;
        private readonly Dictionary<string, TemplateConflictChoice> _patchChoices = new();

        /// <summary>预览失效判定的去抖间隔：每次重绘最多 0.5 秒做一次 stat 扫描。</summary>
        private const double PatchStaleDebounceSeconds = 0.5;

        private double _patchStaleNextAt;
        private bool _patchAutoFoldout;

        private static GUIStyle _patchStyle;
        private static GUIStyle _previewStyle;

        private static GUIStyle PatchStyle
        {
            get
            {
                if (_patchStyle == null)
                    _patchStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = new Color(0.4f, 0.75f, 0.4f) }
                    };
                return _patchStyle;
            }
        }

        private static GUIStyle PreviewStyle
        {
            get
            {
                if (_previewStyle == null)
                    _previewStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        normal = { textColor = new Color(1f, 0.6f, 0.2f) }
                    };
                return _previewStyle;
            }
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal EmberProjectSetupPanel(EmberSetupWindowContext context)
        {
            _context = context;
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void DrawLegacySelection(EmberProjectSetup.LegacyReview review)
        {
            EditorGUILayout.HelpBox("检测到多条旧部署记录，请核对项目来源。仅迁移活动身份，不复制或删除业务文件。", MessageType.Warning);
            foreach (var candidate in review.Candidates)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.helpBox);
                string label = $"{candidate.Id} · v{candidate.Version}";
                GUILayout.Label(label, EditorStyles.boldLabel, GUILayout.Width(210));
                if (candidate.Reason != null)
                {
                    GUILayout.Label("不可认定 · " + candidate.Reason, EditorStyles.wordWrappedLabel);
                    continue;
                }

                using var disabled = new EditorGUI.DisabledScope(_context.OperationsBlocked);
                GUILayout.FlexibleSpace();
                string id = candidate.Id;
                if (GUILayout.Button("认定为当前模板", GUILayout.Width(150))
                    && EditorUtility.DisplayDialog("确认活动模板", $"确认当前项目业务层来自 [{label}]？仅修改活动身份。", "确认", "取消"))
                {
                    RunOperation(() =>
                    {
                        review.Confirm(id);
                        _lastResult = $"已认定活动模板 [{id}]。";
                    }, "迁移部署记录失败");
                }
            }
        }

        private System.Action DrawTemplateRow(TemplateInfo template)
        {
            bool embedded = EmberProjectSetup.IsEmbeddedPackage();
            var active = embedded ? null : EmberProjectSetup.GetActiveDeployedTemplate();
            bool activeTemplate = active != null
                && string.Equals(active.templateId, template.id, System.StringComparison.Ordinal);
            bool replacingActiveTemplate = active != null && !activeTemplate;
            bool ambiguous = !embedded && EmberProjectSetup.HasAmbiguousDeploymentState();
            var record = embedded ? null : EmberProjectSetup.GetDeployedTemplate(template.id);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                template.displayName,
                EditorStyles.boldLabel,
                GUILayout.Width(220));
            if (template.channel == "preview")
                EditorGUILayout.LabelField("🧪 preview", PreviewStyle, GUILayout.Width(80));
            EditorGUILayout.LabelField(
                $"模板 v{template.version} · 框架 v{template.frameworkVersion}",
                EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(template.description))
                EditorGUILayout.LabelField(template.description, EditorStyles.wordWrappedMiniLabel);

            if (EmberProjectSetup.IsEmbeddedPackage())
            {
                var editing = EmberProjectSetup.GetEditingTemplate();
                if (editing?.templateId == template.id)
                {
                    if (!string.IsNullOrEmpty(EmberBuildSceneDeclarations.instance.enrollmentBefore))
                    {
                        if (GUILayout.Button("预览撤回编辑接入及原清单"))
                        {
                            try { EmberBuildSceneRegistry.WithdrawEditing(); }
                            catch (System.Exception ex) { EditorUtility.DisplayDialog("撤回失败",ex.Message,"关闭"); }
                        }
                    }
                    else if (EmberSceneModeService.Declared && GUILayout.Button("核对并接入编辑模板的场景配置"))
                    {
                        try { EmberSceneModeService.EnrollEditing(); }
                        catch (System.Exception ex) { EditorUtility.DisplayDialog("接入失败",ex.Message,"关闭"); }
                    }
                }
                EditorGUILayout.LabelField("模板 ID", template.id);
                EditorGUILayout.LabelField("父模板", string.IsNullOrEmpty(template.parentId) ? "独立模板" : $"{template.parentId} · v{template.parentVersion}");
                EditorGUILayout.HelpBox(editing?.templateId == template.id ? GetCurrentStatus(template) : "此模板尚未载入当前编辑副本。", MessageType.Info);
                if (GUILayout.Button("前往模板开发：加载 / 保存 / 父级更新", GUILayout.MinHeight(28)))
                    EmberSetupWindow.ShowTemplateDevelopment();
                EditorGUILayout.EndVertical();
                return null;
            }

            if (activeTemplate)
                DrawUpgradeStatus(template, record);
            else if (replacingActiveTemplate)
            {
                EditorGUILayout.HelpBox(
                    $"部署完整模板 [{template.id}] 会替换当前活动模板 [{active.templateId}] 管理的 Game、Resources、Ember/Editor、Settings 和 GameResource；不会把消费项目内容写回框架模板。",
                    MessageType.Warning);
            }

            EditorGUILayout.LabelField("启动场景", EmberBuildSceneRegistry.Describe());
            var choice = EditorGUILayout.ObjectField("选择并预览", null, typeof(SceneAsset), false) as SceneAsset;
            try
            {
                if (choice) EmberBuildSceneRegistry.SelectBootstrap(choice);
                if (GUILayout.Button("预览恢复默认入口")) EmberBuildSceneRegistry.SelectBootstrap(null);
            }
            catch (System.Exception error) { EditorUtility.DisplayDialog("启动配置", error.Message, "关闭"); }
            var actions = DrawConsumer(template, active, activeTemplate, replacingActiveTemplate, ambiguous);
            if (activeTemplate)
            {
                GUILayout.Space(2);
                var scenes = EmberProjectSetup.GetTemplateScenes(template.id);
                DrawStatusRow(
                    "Build Settings 场景注册",
                    scenes.Count > 0 ? $"{scenes.Count} 个场景" : "模板未声明场景",
                    HasTemplateScenesRegistered(scenes));
                DrawStatusRow(
                    "场景映射 SO",
                    "Assets/Ember/Editor/SOs/EmberSceneMapping.asset",
                    File.Exists(ToFullPath(
                        "Assets/Ember/Editor/SOs/EmberSceneMapping.asset")));
            }

            EditorGUILayout.EndVertical();
            return actions;
        }

        private static void DrawUpgradeStatus(
            TemplateInfo template,
            DeployedTemplateRecord record)
        {
            if (record == null)
            {
                EditorGUILayout.LabelField("    已部署（无版本记录）", EditorStyles.miniLabel);
                return;
            }

            if (record.version == template.version && record.contentHash != template.contentHash)
            {
                EditorGUILayout.HelpBox("版本号相同，但内容基线不同；请先检查差异，不能按“已是最新”处理。", MessageType.Warning);
                return;
            }
            if (string.IsNullOrEmpty(record.contentHash) || string.IsNullOrEmpty(template.contentHash))
            {
                EditorGUILayout.HelpBox("内容基线记录不完整，请检查项目或恢复部署基线后再判断更新。", MessageType.Warning);
                return;
            }

            if (!EmberProjectSetup.StrictVersion(record.version) || !EmberProjectSetup.StrictVersion(template.version))
            {
                EditorGUILayout.HelpBox("版本必须为三段非负整数。", MessageType.Warning);
                return;
            }
            if (new System.Version(record.version) > new System.Version(template.version))
            {
                EditorGUILayout.HelpBox("目标版本倒退，无法增量升级。完整替换将移除本地改动。", MessageType.Warning);
                return;
            }
            if (template.contentHash != template.versionedContentHash)
                EditorGUILayout.HelpBox("目标尚未封存，禁止 Patch 及模板 Skill 变更。", MessageType.Warning);
            switch (EmberProjectSetup.GetTemplateUpgradeLevel(record.version, template.version))
            {
                case TemplateUpgradeLevel.None:
                    EditorGUILayout.LabelField(
                        record.version == template.version
                            ? $"已部署 v{record.version} · 与包内内容一致"
                            : $"已部署 v{record.version}，包内 v{template.version}；不属于前向升级，请先检查版本来源。",
                        EditorStyles.wordWrappedMiniLabel);
                    break;
                case TemplateUpgradeLevel.Patch:
                    EditorGUILayout.LabelField(
                        $"    可选升级 v{record.version} → v{template.version}（预览增量差异，保留本地开发内容）",
                        PatchStyle);
                    break;
                case TemplateUpgradeLevel.Minor:
                    EditorGUILayout.HelpBox(
                        $"结构升级 v{record.version} → v{template.version}；请先保护本地改动，再完整部署并恢复。",
                        MessageType.Warning);
                    break;
                case TemplateUpgradeLevel.Major:
                    EditorGUILayout.HelpBox(
                        $"重大升级 v{record.version} → v{template.version}；请先保护本地改动，再完整部署并合并恢复。",
                        MessageType.Error);
                    break;
            }
        }

        private static string GetCurrentStatus(TemplateInfo template)
        {
            var editing = EmberProjectSetup.IsEmbeddedPackage() ? EmberProjectSetup.GetEditingTemplate() : null;
            var deployed = !EmberProjectSetup.IsEmbeddedPackage() ? EmberProjectSetup.GetActiveDeployedTemplate() : null;
            string version = editing?.templateVersion ?? deployed?.version;
            string hash = editing?.contentHash ?? deployed?.contentHash;
            if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(template.contentHash))
                return "内容基线记录不完整，暂不能判断是否需要更新。";
            if (version != template.version || hash != template.contentHash)
                return editing != null ? "编辑基线已变化，请到模板开发页比较内容后处理。"
                    : version == template.version ? "同版本内容不同，需要检查差异。"
                    : $"包内版本与部署版本不同：v{version} → v{template.version}，请查看更新方式。";
            if (editing != null)
            {
                var parent = EmberProjectSetup.GetTemplates().Find(t => t.id == template.parentId);
                if (!string.IsNullOrEmpty(template.parentId) && parent == null)
                    return "缺少父模板，无法判断父级更新。";
                if (parent != null && (template.parentVersion != parent.version || template.parentContentHash != parent.contentHash))
                    return "父模板有变化，请到模板开发页预览父级更新。";
                if (template.contentHash != template.versionedContentHash)
                    return "模板已保存，但仍有未封存内容。";
                return "模板基线一致，父级无待同步变化；项目未保存修改请通过校验查看。";
            }
            return "已部署版本与包内内容一致；本地开发改动请通过校验查看。";
        }

        private void DrawPatchUpdate(TemplateInfo template)
        {
            ScheduleStaleCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("重新预览", GUILayout.Width(110))) StartPreview(template, false);
                if (GUILayout.Button("重新校验", GUILayout.Width(110)))
                    QueueReview(() =>
                    {
                        Plans.Verify(_consumer);
                        _lastResult = "原始字节与正式输入校验通过。";
                    }, "校验失败");
                if (GUILayout.Button("复制冲突日志", GUILayout.Width(130)))
                {
                    EditorGUIUtility.systemCopyBuffer = EmberProjectSetup.BuildTemplatePatchConflictLog(_patchPlan, _patchChoices);
                    _lastResult = "冲突日志已复制，合并后请重新预览。";
                }
            }
            if (_consumer.Closed)
            {
                EditorGUILayout.HelpBox(_consumer.StaleReason ?? "计划已失效。", MessageType.Warning);
                return;
            }
            int conflicts = _patchPlan.Changes.Count(c => c.IsConflict);
            int adopt = _patchPlan.Changes.Count(c => !c.IsConflict && c.RecommendedChoice == TemplateConflictChoice.AcceptParent);
            int auto = _patchPlan.Changes.Count - conflicts;
            EditorGUILayout.LabelField($"自动采用 {adopt}   自动保留 {auto - adopt}   冲突 {conflicts}     ·     O 原稿    N 新版    C 本地", EditorStyles.boldLabel);
            foreach (var change in _patchPlan.Changes.Where(c => c.IsConflict))
            {
                _patchChoices.TryGetValue(change.UnitPath, out var choice);
                int current = choice == TemplateConflictChoice.KeepChild ? 1 : choice == TemplateConflictChoice.AcceptParent ? 2 : 0;
                var options = change.UnitKind == TemplateChangeUnitKind.PathTypeConflict
                    ? new[] { "请选择", "保留本地" }
                    : new[] { "请选择", "保留本地", "采用新版（覆盖整个单元）" };
                int selected = EditorGUILayout.Popup("冲突处理", current, options);
                if (current != selected)
                {
                    choice = selected == 1 ? TemplateConflictChoice.KeepChild :
                        selected == 2 ? TemplateConflictChoice.AcceptParent : TemplateConflictChoice.Unresolved;
                    _patchChoices[change.UnitPath] = choice;
                    _consumer.Candidate = null;
                    QueueReview(() => Plans.Resolve(_consumer, _patchChoices), "候选重算失败");
                }
                DrawUnit(template, change, choice);
            }
            _patchAutoFoldout = EditorGUILayout.Foldout(_patchAutoFoldout, $"自动决策明细（{auto} 项）", true);
            if (_patchAutoFoldout)
                foreach (var change in _patchPlan.Changes.Where(c => !c.IsConflict))
                    DrawUnit(template, change, change.RecommendedChoice);
        }

        private static string Choice(TemplateConflictChoice choice) =>
            choice == TemplateConflictChoice.KeepChild ? "保留本地" :
            choice == TemplateConflictChoice.AcceptParent ? "采用新版" : "待选择";

        internal static string Side(string hash, string guid, bool meta) =>
            hash == null ? "缺失 · hash / GUID 不适用" :
            "存在   " + hash + "    GUID " + (!string.IsNullOrEmpty(guid) ? guid : meta ? "缺失" : "不适用（见 meta）");

        private static void DrawUnit(TemplateInfo template, TemplateChange change, TemplateConflictChoice choice)
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            var owner = EmberTemplateOwnership.Describe(EmberTemplateOwnership.Classify(template, change.UnitPath));
            GUILayout.Label($"{change.UnitPath}    ·    {owner}    ·    {PatchChangeLabel(change.Kind)}  /  {EmberTemplateOwnership.ReasonCode(change.Kind)}" +
                $"    ·    建议 {Choice(change.RecommendedChoice)}    实际 {Choice(choice)}", EditorStyles.wordWrappedLabel);
            foreach (var file in change.Files)
            {
                bool meta = file.RelativePath.EndsWith(".meta", System.StringComparison.OrdinalIgnoreCase);
                GUILayout.Label(file.RelativePath, EditorStyles.boldLabel);
                GUILayout.Label("O    " + Side(file.OldHash, file.OldGuid, meta) +
                    "\nN    " + Side(file.ParentHash, file.ParentGuid, meta) +
                    "\nC    " + Side(file.ChildHash, file.ChildGuid, meta), EditorStyles.wordWrappedMiniLabel);
            }
        }

        private void ScheduleStaleCheck()
        {
            var plan = _consumer;
            if (!plan.Live || plan.Closed || _reviewBusy || EditorApplication.timeSinceStartup < _patchStaleNextAt) return;
            _patchStaleNextAt = EditorApplication.timeSinceStartup + PatchStaleDebounceSeconds;
            EditorApplication.delayCall += () =>
            {
                if (plan != _consumer || plan.Closed || _reviewBusy || _context.OperationsBlocked) return;
                string reason;
                try { reason = EmberProjectSetup.DescribeTemplatePatchStaleness(plan.Patch); }
                catch (System.Exception ex) { reason = ex.Message; }
                if (reason == null) return;
                plan.Expire("预览已失效，首差：" + reason);
                _patchChoices.Clear();
                _context.Repaint();
            };
        }

        private static string PatchChangeLabel(TemplateChangeKind kind)
        {
            switch (kind)
            {
                case TemplateChangeKind.ConflictConcurrentAddition: return "双方在同一路径新增";
                case TemplateChangeKind.ConflictConcurrentModification: return "双方均已修改";
                case TemplateChangeKind.ConflictParentDeletionChildModification: return "新版删除，本地修改";
                case TemplateChangeKind.ConflictParentModificationChildDeletion: return "新版修改，本地删除";
                case TemplateChangeKind.ConflictGuidMismatch: return "内容与 GUID 冲突";
                case TemplateChangeKind.ConflictPathTypeChanged: return "文件与目录类型变化，仅保留本地";
                case TemplateChangeKind.IdentityDrift: return "仅身份不同，保留本地";
                case TemplateChangeKind.KeepChildGenerated: return "项目生成物，保留本地";
                case TemplateChangeKind.KeepChildSeeded: return "模板种子，保留本地";
                case TemplateChangeKind.KeepLegacyScene: return "旧版正式场景与 meta，锁定保留本地";
                case TemplateChangeKind.KeepChildModification: return "仅本地修改";
                case TemplateChangeKind.KeepChildAddition: return "仅本地新增";
                case TemplateChangeKind.KeepChildDeletion: return "仅本地删除";
                case TemplateChangeKind.AdoptParentAddition: return "仅新版新增";
                case TemplateChangeKind.AdoptParentModification: return "仅新版修改";
                case TemplateChangeKind.AdoptParentDeletion: return "仅新版删除";
                case TemplateChangeKind.AlreadyMatchesParent: return "双方已一致";
                case TemplateChangeKind.AutoMergeScene: return "场景可自动合并";
                default: return kind.ToString();
            }
        }

        private void RunOperation(System.Action action, string failureLabel)
        {
            if (_context.OperationsBlocked) return;
            _context.IsBusy = true;
            _lastResult = null;
            _context.Repaint();
            try
            {
                _context.VerifyScope(false);
                action();
            }
            catch (System.Exception ex)
            {
                string label = ex.Data["EmberFilesCommitted"] is true ? "文件已提交，后处理失败"
                    : ex.Data["EmberRetainStage"] != null && ex.Data["EmberRollbackCompleted"] is not true ? "提交失败，需要人工恢复"
                    : ex.Data["EmberRollbackAttempted"] is true
                        ? ex.Data["EmberRollbackCompleted"] is true ? "提交失败，已回滚" : "提交失败，需要人工恢复"
                        : failureLabel;
                _lastResult = $"❌ {label}：{ex.Message}"
                    + (ex.Data["EmberCommitPhase"] is string phase ? "\n事务阶段：" + phase + "；HResult：" + ex.HResult : "")
                    + (ex.Data["EmberMoveSource"] is string source ? "\n移动源：" + source + "\n移动目标：" + ex.Data["EmberMoveDestination"] : "")
                    + (ex.Data["EmberRetainStage"] is string stage ? "\n保留现场：" + stage : "")
                    + (ex.Data["EmberRecoveryReceipt"] is string receipt ? "\n恢复清单：" + receipt : "")
                    + (ex.Data["EmberRecoveryReceiptError"] != null ? "\n恢复清单写入失败：" + ex.Data["EmberRecoveryReceiptError"] : "");
                EmberDebug.LogError(TAG, failureLabel + "：" + ex);
            }
            finally
            {
                _context.Invalidate();
                _context.IsBusy = false;
                _context.Repaint();
            }
        }

        private static bool HasTemplateScenesRegistered(List<string> scenes)
        {
            if (scenes == null || scenes.Count == 0) return false;
            if (EmberSceneModeService.Declared) return EmberBuildSceneRegistry.ValidateEffectiveScenes(null).Length == 0;
            var paths = new HashSet<string>(EmberBuildSceneRegistry.GetEffectiveScenes().Select(scene => scene.path));
            return scenes.All(paths.Contains);
        }

        private static string ToFullPath(string assetPath)
        {
            var root = Directory.GetParent(Application.dataPath)?.FullName;
            return root == null
                ? assetPath
                : Path.Combine(
                    root,
                    assetPath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static void DrawStatusRow(string label, string value, bool ok)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField((ok ? "✅ " : "🔴 ") + label, GUILayout.Width(260));
            EditorGUILayout.LabelField(value, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
        }

        #endregion
    }
}
