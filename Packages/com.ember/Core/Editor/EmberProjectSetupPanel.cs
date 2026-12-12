// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System.Collections.Generic;
using System.IO;
using System.Linq;

using Ember.Basic;

using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>统一项目中心的消费端初始化页。</summary>
    internal sealed class EmberProjectSetupPanel
    {
        #region 内部参数

        private const string TAG = LogTags.CoreEditor;

        private readonly EmberSetupWindowContext _context;
        private string _lastResult;
        private int _legacyActiveIndex;
        private string _selectedTemplateId;
        private Vector2 _templateScroll;
        private Vector2 _detailScroll;
        private TemplatePatchPlan _patchPlan;
        private readonly Dictionary<string, TemplateConflictChoice> _patchChoices = new();

        /// <summary>预览失效判定的去抖间隔：每次重绘最多 0.5 秒做一次 stat 扫描。</summary>
        private const double PatchStaleDebounceSeconds = 0.5;

        private int _patchPlanToken;
        private string _patchStaleReason;
        private double _patchStaleNextAt;
        private bool _patchStaleKnown;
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

        internal void Draw()
        {
            var packageVersion = GetPackageVersion();
            DrawStatusRow(
                "com.ember（框架）",
                string.IsNullOrEmpty(packageVersion) ? "未安装" : "v" + packageVersion,
                !string.IsNullOrEmpty(packageVersion));

            DrawActiveTemplateState();

            if (GUILayout.Button("检查项目生成物与引用", GUILayout.Width(210)))
                EmberSetupWindow.ShowProjectValidation(true);

            GUILayout.Space(8);
            var templates = EmberProjectSetup.GetCompatibleTemplates();
            if (templates.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "包内没有与当前框架兼容的可部署模板。",
                    MessageType.Warning);
            }
            else
            {
                var editing = EmberProjectSetup.IsEmbeddedPackage() ? EmberProjectSetup.GetEditingTemplate() : null;
                string currentId = editing?.templateId ?? EmberProjectSetup.GetActiveDeployedTemplate()?.templateId;
                if (!templates.Any(t => t.id == _selectedTemplateId))
                    _selectedTemplateId = templates.Any(t => t.id == currentId) ? currentId : templates[0].id;
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.BeginVertical(GUILayout.Width(270));
                EditorGUILayout.LabelField("可用模板", EditorStyles.boldLabel);
                _templateScroll = EditorGUILayout.BeginScrollView(_templateScroll);
                var rowStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, wordWrap = true };
                foreach (var template in templates)
                {
                    string marker = template.id == currentId ? "当前 · " : "";
                    string status = template.id == currentId ? GetCurrentStatus(template) : "可用模板";
                    if (GUILayout.Toggle(_selectedTemplateId == template.id,
                            $"{marker}{template.displayName}\n{template.id} · v{template.version}\n{status}",
                            rowStyle, GUILayout.MinHeight(66)) && _selectedTemplateId != template.id)
                    {
                        _selectedTemplateId = template.id;
                        _patchPlan = null;
                        _patchChoices.Clear();
                        _detailScroll = Vector2.zero;
                    }
                }
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                GUILayout.Space(8);
                EditorGUILayout.BeginVertical();
                _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
                DrawTemplateRow(templates.First(t => t.id == _selectedTemplateId));
                EditorGUILayout.EndScrollView();
                EditorGUILayout.EndVertical();
                EditorGUILayout.EndHorizontal();

                int hidden = EmberProjectSetup.GetTemplates().Count - templates.Count;
                if (hidden > 0)
                {
                    EditorGUILayout.LabelField(
                        $"另有 {hidden} 个模板不兼容或已弃用（已隐藏）。",
                        EditorStyles.miniLabel);
                }
            }

            if (_context.IsBusy)
                EditorGUILayout.LabelField("⏳ 正在部署...", EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(_lastResult))
                EditorGUILayout.HelpBox(_lastResult, MessageType.Info);

            GUILayout.Space(8);
            EditorGUILayout.HelpBox(
                EmberProjectSetup.IsEmbeddedPackage()
                    ? "当前为框架开发仓库。此页展示模板身份与更新状态；模板内容维护统一进入模板开发页。"
                    : "消费项目可从包内模板初始化或进行补丁增量更新，不会修改框架模板。跨前两位版本或切换模板时，先保护本地内容，再完整部署。",
                MessageType.Info);
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void DrawActiveTemplateState()
        {
            var editing = EmberProjectSetup.IsEmbeddedPackage() ? EmberProjectSetup.GetEditingTemplate() : null;
            if (editing != null)
            {
                var template = EmberProjectSetup.GetTemplates().Find(t => t.id == editing.templateId);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"当前正在编辑：{template?.displayName ?? editing.templateId}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"{editing.templateId} · 编辑基线 v{editing.templateVersion} · 包内 v{template?.version ?? "未知"}", EditorStyles.wordWrappedLabel);
                EditorGUILayout.HelpBox(template == null ? "包内未找到当前模板，请检查模板存储。" : GetCurrentStatus(template), MessageType.Info);
                EditorGUILayout.LabelField("框架开发身份；保存、父级同步和切换请使用模板开发页。", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndVertical();
                return;
            }
            var active = EmberProjectSetup.GetActiveDeployedTemplate();
            if (active != null)
            {
                var template = EmberProjectSetup.GetTemplates().Find(t => t.id == active.templateId);
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"当前已部署：{template?.displayName ?? active.templateId}", EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"{active.templateId} · 已部署 v{active.version} · 包内 v{template?.version ?? "未知"}", EditorStyles.wordWrappedLabel);
                EditorGUILayout.HelpBox(template == null ? "包内未找到当前模板，无法判断更新。" : GetCurrentStatus(template), MessageType.Info);
                EditorGUILayout.EndVertical();
                return;
            }

            if (!EmberProjectSetup.HasAmbiguousDeploymentState())
            {
                DrawStatusRow("当前活动模板", "尚未部署", false);
                return;
            }

            EditorGUILayout.HelpBox(
                "检测到旧版多条部署记录，无法自动判断当前项目内容来自哪个模板。请明确认定后再补齐。",
                MessageType.Warning);
            var records = EmberProjectSetup.GetDeployedTemplates();
            if (records.Count == 0) return;
            _legacyActiveIndex = Mathf.Clamp(_legacyActiveIndex, 0, records.Count - 1);
            var options = records
                .Select(record => $"{record.templateId} · v{record.version}")
                .ToArray();
            _legacyActiveIndex = EditorGUILayout.Popup(
                "认定当前模板",
                _legacyActiveIndex,
                options);
            GUI.enabled = !_context.OperationsBlocked;
            if (GUILayout.Button("确认活动模板（只迁移记录，不改项目内容）", GUILayout.Width(300))
                && EditorUtility.DisplayDialog(
                    "确认活动模板",
                    $"确认当前项目业务层来自模板 [{records[_legacyActiveIndex].templateId}]？\n此操作只迁移部署记录，不复制或删除项目文件。",
                    "确认",
                    "取消"))
            {
                RunOperation(() =>
                {
                    EmberProjectSetup.SetActiveDeployedTemplate(
                        records[_legacyActiveIndex].templateId);
                    _lastResult = $"✅ 已认定活动模板 [{records[_legacyActiveIndex].templateId}]。";
                }, "迁移部署记录失败");
            }
            GUI.enabled = true;
        }

        private void DrawTemplateRow(TemplateInfo template)
        {
            var active = EmberProjectSetup.GetActiveDeployedTemplate();
            bool activeTemplate = active != null
                && string.Equals(active.templateId, template.id, System.StringComparison.Ordinal);
            bool replacingActiveTemplate = active != null && !activeTemplate;
            bool ambiguous = EmberProjectSetup.HasAmbiguousDeploymentState();
            var record = EmberProjectSetup.GetDeployedTemplate(template.id);

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(
                (activeTemplate ? "✅ " : "⬜ ") + template.displayName,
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
                EditorGUILayout.LabelField("模板 ID", template.id);
                EditorGUILayout.LabelField("父模板", string.IsNullOrEmpty(template.parentId) ? "独立模板" : $"{template.parentId} · v{template.parentVersion}");
                EditorGUILayout.HelpBox(editing?.templateId == template.id ? GetCurrentStatus(template) : "此模板尚未载入当前编辑副本。", MessageType.Info);
                if (GUILayout.Button("前往模板开发：加载 / 保存 / 父级更新", GUILayout.MinHeight(28)))
                    EmberSetupWindow.ShowTemplateDevelopment();
                EditorGUILayout.EndVertical();
                return;
            }

            if (activeTemplate)
                DrawUpgradeStatus(template, record);
            else if (replacingActiveTemplate)
            {
                EditorGUILayout.HelpBox(
                    $"部署完整模板 [{template.id}] 会替换当前活动模板 [{active.templateId}] 管理的 Game、Resources、Ember/Editor、Settings 和 GameResource；不会把消费项目内容写回框架模板。",
                    MessageType.Warning);
            }

            GUI.enabled = !_context.OperationsBlocked && !ambiguous;
            GUI.enabled &= !activeTemplate || (active.version == template.version && active.contentHash == template.contentHash);
            string buttonText = activeTemplate ? "补齐缺失" : replacingActiveTemplate ? "部署此模板" : "一键部署";
            if (GUILayout.Button(buttonText, GUILayout.Width(180)))
            {
                if (replacingActiveTemplate)
                    DeployReplacingActiveTemplate(template, active);
                else
                    DeployTemplate(template);
            }
            GUI.enabled = true;

            if (activeTemplate)
            {
                GUI.enabled = !_context.OperationsBlocked && !ambiguous;
                if (EmberProjectSetup.IsForwardTemplatePatch(active.version, template.version))
                    DrawPatchUpdate(template);
                GUI.enabled = !_context.OperationsBlocked && !ambiguous
                    && !EmberProjectSetup.IsForwardTemplatePatch(active.version, template.version);
                if (GUILayout.Button("完整重新部署", GUILayout.Width(180)))
                    DeployReplacingActiveTemplate(template, active);
                GUI.enabled = true;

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
            var deployed = editing == null ? EmberProjectSetup.GetActiveDeployedTemplate() : null;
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
            GUI.enabled = !_context.OperationsBlocked;
            if (GUILayout.Button("预览补丁增量更新", GUILayout.Width(180)))
                RunOperation(() =>
                {
                    _patchPlan = null;
                    _patchChoices.Clear();
                    _patchPlan = EmberProjectSetup.PreviewTemplatePatch(template.id);
                    CapturePatchPreviewToken();
                }, "增量预览失败");
            if (GUILayout.Button("从旧模板恢复部署基线", GUILayout.Width(180)))
            {
                string folder = EditorUtility.OpenFolderPanel("选择部署时旧版本模板的 Assets 目录", "", "");
                if (!string.IsNullOrEmpty(folder))
                    RunOperation(() =>
                    {
                        EmberProjectSetup.RestoreTemplateDeploymentBaseline(folder);
                        _patchPlan = null;
                        _lastResult = "部署基线已恢复，项目业务内容未改动。请重新预览。";
                    }, "恢复基线失败");
            }
            GUI.enabled = true;
            if (_patchPlan == null || _patchPlan.TemplateId != template.id) return;

            EditorGUILayout.LabelField($"增量预览：{_patchPlan.FromVersion} → {_patchPlan.ToVersion}", EditorStyles.boldLabel);
            string staleReason = RefreshPatchStaleness();
            if (staleReason != null)
                EditorGUILayout.HelpBox(
                    $"⚠ 预览已过期：{staleReason}。应用已禁用，请重新预览或重新校验。",
                    MessageType.Warning);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = !_context.OperationsBlocked;
                if (GUILayout.Button("重新预览", GUILayout.Width(110)))
                    RunOperation(() =>
                    {
                        _patchChoices.Clear();
                        _patchPlan = EmberProjectSetup.PreviewTemplatePatch(template.id);
                        CapturePatchPreviewToken();
                    }, "增量预览失败");
                if (GUILayout.Button("重新校验", GUILayout.Width(110)))
                    RevalidatePatchPlan();
                if (GUILayout.Button("复制冲突日志", GUILayout.Width(130)))
                {
                    EditorGUIUtility.systemCopyBuffer = EmberProjectSetup.BuildTemplatePatchConflictLog(_patchPlan, _patchChoices);
                    _lastResult = "冲突日志已复制，可交给本地改动恢复 Skill。合并后请重新预览。";
                }
                GUI.enabled = true;
            }

            int adoptCount = 0, keepCount = 0, conflictCount = 0;
            foreach (var change in _patchPlan.Changes)
            {
                if (change.IsConflict) conflictCount++;
                else if (change.RecommendedChoice == TemplateConflictChoice.AcceptParent) adoptCount++;
                else keepCount++;
            }
            EditorGUILayout.LabelField(
                $"自动采用 {adoptCount} · 自动保留 {keepCount} · 需决策 {conflictCount}",
                EditorStyles.miniLabel);

            bool unresolved = false;
            foreach (var change in _patchPlan.Changes)
            {
                if (!change.IsConflict) continue;
                _patchChoices.TryGetValue(change.UnitPath, out var choice);
                int selected = choice == TemplateConflictChoice.KeepChild ? 1
                    : choice == TemplateConflictChoice.AcceptParent ? 2 : 0;
                EditorGUILayout.LabelField("冲突：" + change.UnitPath, EditorStyles.wordWrappedLabel);
                // 路径类型改变不是 patch 契约，仍可保留本地并交给作者发布结构升级。
                string[] choices = change.UnitKind == TemplateChangeUnitKind.PathTypeConflict
                    ? new[] { "请选择", "保留本地" }
                    : new[] { "请选择", "保留本地", "采用新版（覆盖此文件单元）" };
                selected = EditorGUILayout.Popup("处理方式", selected, choices);
                _patchChoices[change.UnitPath] = selected == 1 ? TemplateConflictChoice.KeepChild
                    : selected == 2 ? TemplateConflictChoice.AcceptParent : TemplateConflictChoice.Unresolved;
                unresolved |= selected == 0;
            }

            _patchAutoFoldout = EditorGUILayout.Foldout(
                _patchAutoFoldout,
                $"自动决策明细（{adoptCount + keepCount} 项，默认折叠）",
                true);
            if (_patchAutoFoldout)
            {
                foreach (var change in _patchPlan.Changes)
                {
                    if (change.IsConflict) continue;
                    EditorGUILayout.LabelField(
                        (change.RecommendedChoice == TemplateConflictChoice.AcceptParent ? "采用：" : "保留：")
                        + change.UnitPath + " · " + PatchChangeLabel(change.Kind)
                        + " · " + EmberTemplateOwnership.ReasonCode(change.Kind),
                        EditorStyles.wordWrappedMiniLabel);
                }
            }

            EditorGUILayout.HelpBox("自动应用仅新版改动，保留本地独有内容。冲突选择作用于整个资源及其 .meta；需要合并双方逻辑时，可先编辑本地文件，再重新预览。", MessageType.Info);
            GUI.enabled = !_context.OperationsBlocked && !unresolved && staleReason == null;
            if (GUILayout.Button("应用增量更新", GUILayout.Width(180)))
                RunOperation(() =>
                {
                    int count = EmberProjectSetup.ApplyTemplatePatch(_patchPlan, _patchChoices);
                    _patchPlan = null;
                    _patchChoices.Clear();
                    _lastResult = $"增量更新完成：变更 {count} 个文件，已推进部署基线。";
                }, "增量更新失败");
            GUI.enabled = true;
        }

        /// <summary>预览/重新预览后重新绑定失效令牌：此后只有真实项目变化才推进。</summary>
        private void CapturePatchPreviewToken()
        {
            _patchPlanToken = _context.ProjectChangeToken;
            _patchStaleReason = null;
            _patchStaleKnown = false;
            _patchStaleNextAt = 0;
        }

        /// <summary>
        /// 去抖读取预览失效状态：令牌变化立即重算，否则每 0.5s 最多做一次 stat 扫描。
        /// 只读，不重建暂存、不写盘。
        /// </summary>
        private string RefreshPatchStaleness()
        {
            double now = EditorApplication.timeSinceStartup;
            bool tokenChanged = _patchPlanToken != _context.ProjectChangeToken;
            if (_patchStaleKnown && !tokenChanged && now < _patchStaleNextAt) return _patchStaleReason;
            _patchStaleReason = EmberProjectSetup.DescribeTemplatePatchStaleness(_patchPlan);
            _patchPlanToken = _context.ProjectChangeToken;
            _patchStaleKnown = true;
            _patchStaleNextAt = now + PatchStaleDebounceSeconds;
            return _patchStaleReason;
        }

        /// <summary>重新校验：只重读 stat 指纹与部署记录，不改项目、不重建预览。</summary>
        private void RevalidatePatchPlan()
        {
            _patchStaleReason = EmberProjectSetup.DescribeTemplatePatchStaleness(_patchPlan);
            _patchPlanToken = _context.ProjectChangeToken;
            _patchStaleKnown = true;
            _patchStaleNextAt = EditorApplication.timeSinceStartup + PatchStaleDebounceSeconds;
            _lastResult = _patchStaleReason == null
                ? "重新校验通过：预览仍与当前项目和部署基线一致。"
                : "重新校验失败：预览已过期（" + _patchStaleReason + "）。请重新预览。";
            _context.Repaint();
        }

        private static string PatchChangeLabel(TemplateChangeKind kind)
        {
            switch (kind)
            {
                case TemplateChangeKind.IdentityDrift: return "仅身份不同，保留本地";
                case TemplateChangeKind.KeepChildGenerated: return "项目生成物，保留本地";
                case TemplateChangeKind.KeepChildSeeded: return "模板种子，保留本地";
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

        private void DeployTemplate(TemplateInfo template)
        {
            RunOperation(() =>
            {
                int deployed = EmberProjectSetup.Initialize(template.id);
                _lastResult = deployed > 0
                    ? $"✅ [{template.displayName}] 部署完成：新增 {deployed} 个文件。"
                    : $"✅ [{template.displayName}] 没有缺失文件。";

                if (deployed <= 0) return;
                var scenePath = ToFullPath("Assets/Game/Scenes/FrameworkScene.unity");
                if (File.Exists(scenePath))
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
            }, "部署失败");
        }

        private void DeployReplacingActiveTemplate(
            TemplateInfo template,
            DeployedTemplateRecord active)
        {
            bool redeploying = string.Equals(
                template.id,
                active.templateId,
                System.StringComparison.Ordinal);
            string title = redeploying ? "完整重新部署" : "部署完整模板";
            string action = redeploying ? "重新部署此模板" : "部署此模板";
            string description = redeploying
                ? $"确定完整重新部署 [{template.id}]？\n\n"
                  + "Game、Resources、Ember/Editor、Settings 和 GameResource 会全部替换，"
                  + "这些目录中的项目修改将被覆盖。Assets/Art、Assets/ThirdParty 等非模板目录不受影响。"
                : $"确定部署 [{template.id}] 并替换当前活动模板 [{active.templateId}]？\n\n"
                  + "此操作只把包内目标模板部署到消费项目，不会保存或修改框架模板。"
                  + "Assets/Art、Assets/ThirdParty 等非模板目录不受影响。";
            if (!EditorUtility.DisplayDialog(
                    title,
                    description,
                    action,
                    "取消"))
            {
                return;
            }

            RunOperation(() =>
            {
                int deployed = EmberProjectSetup.DeployReplacingActiveTemplate(template.id, out var result);
                _lastResult = $"✅ [{template.displayName}] 部署完成：写入 {deployed} 个模板文件。"
                    + (result.RetainStage ? "\n文件已提交，清理待办；保留现场：" + result.StageRoot + "；清单："
                        + (result.RecoveryReceiptPath ?? "未生成")
                        + (result.RecoveryReceiptError == null ? "" : "；清单写入失败：" + result.RecoveryReceiptError) : "");

                var scenePath = ToFullPath("Assets/Game/Scenes/FrameworkScene.unity");
                if (File.Exists(scenePath))
                    EmberProjectSetup.RunReplacementPostprocess(
                        () => UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath), "openScene", template, result, scenePath);
            }, "部署失败");
        }

        private void RunOperation(System.Action action, string failureLabel)
        {
            if (_context.OperationsBlocked) return;
            _context.IsBusy = true;
            _lastResult = null;
            _context.Repaint();
            try
            {
                Ember.UPMManager.Editor.EmberProjectOperationGate.EnsureAvailable();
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

        private static string GetPackageVersion()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForPackageName("com.ember");
            return info?.version;
        }

        private static bool HasTemplateScenesRegistered(List<string> scenes)
        {
            if (scenes == null || scenes.Count == 0) return false;
            var paths = new HashSet<string>(EditorBuildSettings.scenes.Select(scene => scene.path));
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
