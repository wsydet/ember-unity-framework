using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Project = Ember.Core.Editor.EmberExtensionProject;
using Skills = Ember.UPMManager.Editor.EmberAISkillInstaller;
using Gate = Ember.UPMManager.Editor.EmberProjectOperationGate;

namespace Ember.Core.Editor
{
    internal sealed class EmberExtensionPanel
    {
        #region 内部参数
        private Project.Configuration _draft, _defaults, _project;
        private string _input, _scope, _error, _impact, _session, _preview, _stamp;
        private ExtensionAssemblyGraph _graph;
        private Skills.TemplatePreview _skills;
        private Vector2 _scroll;
        #endregion

        #region 外部方法
        internal void Draw(EmberSetupWindowContext context, EmberProjectSetupPanel setup, EmberProjectCenterReader model)
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            try
            {
                if (_draft == null) Read(context);
                DrawGraph(context, setup, model);
            }
            catch (Exception ex) when (ex is not ExitGUIException) { _error = ex.Message; _stamp = null; }
            if (!string.IsNullOrEmpty(EmberExtensionDiscovery.Error)) EditorGUILayout.HelpBox(EmberExtensionDiscovery.Error, MessageType.Error);
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            EditorGUILayout.EndScrollView();
            using var row = new EditorGUILayout.HorizontalScope();
            using (new EditorGUI.DisabledScope(_draft == null || _scope != context.Scope || context.OperationsBlocked ||
                !string.IsNullOrEmpty(EmberExtensionDiscovery.Error)))
            {
                if (model.Embedded && model.Source && GUILayout.Button("核对作者默认组合", GUILayout.Height(27)))
                    Attempt(() =>
                    {
                        if (_input != Input()) throw new IOException("项目输入已变化，请先核对草稿并重新读取。");
                        RequireCleanDraft(_input);
                        var review = EmberProjectSetup.PreviewAuthorDefaults();
                        if (!EditorUtility.DisplayDialog("仅更新作者默认组合", review, "签收作者默认组合", "取消")) return;
                        EmberProjectSetup.ApplyAuthorDefaults(review);
                        _draft = null;
                        _stamp = _preview = _impact = _error = null;
                    });
                if (GUILayout.Button("预览绑定与 Skill", GUILayout.Height(27))) Attempt(() => Preview(context));
                using (new EditorGUI.DisabledScope(_stamp == null))
                    if (GUILayout.Button("确认保存项目组合", GUILayout.Height(27)) &&
                        EditorUtility.DisplayDialog("签收版本与同步 Skill", _preview + "\n保留内容资产与窗口草稿，运行能力不会热卸载。", "签收并保存", "取消"))
                        Attempt(() => Save(context));
            }
            if (GUILayout.Button("放弃并重读", GUILayout.Height(27)))
            {
                if (_session != null) SessionState.EraseString(_session);
                _draft = null; _stamp = _preview = _impact = _error = null;
            }
        }
        #endregion

        #region 内部方法
        private static string Raw(string path) => File.Exists(path) ? ModuleDeclarationReader.Hash(File.ReadAllBytes(path)) : "missing";
        private static string Input() => Project.ConfigurationPath + "|" + Raw(Project.ConfigurationPath) + "|" + Raw(Project.DefaultsPath)
            + "|" + Raw("Assets/Editor/EmberEditingTemplate.json") + "|" + Raw("Assets/Editor/EmberDeployedTemplates.json");
        private static string DraftKey(string input) => "Ember.Extensions.Draft." +
            ModuleDeclarationReader.Hash(Encoding.UTF8.GetBytes(Application.dataPath + input));

        internal static void RequireCleanDraft(string input = null)
        {
            if (SessionState.GetString(DraftKey(input ?? Input()), "") != "")
                throw new IOException("项目组合尚有未保存草稿。请先签收项目组合或明确放弃草稿，再更新作者默认组合。");
        }
        private static string List(System.Collections.Generic.IEnumerable<string> items) => items != null && items.Any() ? string.Join(", ", items) : "无";
        private static string Source(Project.Configuration c) => c == null ? "无文件" :
            $"{c.ownerTemplateId}  v{c.ownerTemplateVersion}    schema {c.schemaVersion}    显式项  {List(c.enabled)}";
        private static Project.Configuration Config(string path) => File.Exists(path)
            ? JsonUtility.FromJson<Project.Configuration>(File.ReadAllText(path)) ?? throw new IOException("损坏配置 " + path) : null;

        private void Read(EmberSetupWindowContext context)
        {
            _scope = context.Scope;
            _input = Input();
            _defaults = Config(Project.DefaultsPath);
            _project = Config(Project.ConfigurationPath);
            var current = Project.Load();
            if (JsonUtility.ToJson(current) != JsonUtility.ToJson(_project ?? _defaults ?? current))
                throw new IOException("磁盘配置与正式读取结果不一致，请刷新后重读。");
            _session = DraftKey(_input);
            string saved = SessionState.GetString(_session, "");
            _draft = saved == "" ? current : JsonUtility.FromJson<Project.Configuration>(saved);
            if (saved != "") _impact = "已恢复同一身份的未保存草稿，请重新预览。";
            _graph = null;
            SyncCatalog();
        }

        private System.Collections.Generic.IReadOnlyList<EmberExtensionDefinition> _catalog;
        private string _conditions;
        internal ExtensionAssemblyGraph SyncCatalog()
        {
            var catalog = Project.All;
            if (_graph != null && ReferenceEquals(_catalog, catalog)) return _graph;
            var selected = _graph?.Selected;
            _catalog = catalog;
            _graph = new ExtensionAssemblyGraph(catalog, _draft.enabled);
            if (selected != null)
            {
                if (_graph.Nodes.ContainsKey(selected)) _graph.Selected = selected;
                InvalidatePreview("扩展登记已变化，已重算依赖，请重新预览。");
            }
            return _graph;
        }

        private void InvalidatePreview(string reason)
        {
            _preview = _stamp = null;
            _skills = null;
            _impact = reason;
        }

        private static string Conditions(EmberExtensionResolution live, EmberExtensionResolution draft) =>
            List(live.Enabled) + "|" + List(draft.Enabled) + "|" + List(draft.Problems.Values)
            + "|" + List(live.Problems.Values) + "|" + List(EmberExtensionDocuments.EnabledScopes);

        private void DrawGraph(EmberSetupWindowContext context, EmberProjectSetupPanel setup, EmberProjectCenterReader model)
        {
            SyncCatalog();
            var live = Project.Resolve();
            var draft = EmberExtensionCatalog.Resolve(Project.All, _draft.enabled);
            if (_stamp != null && (_conditions != Conditions(live, draft) || _scope != context.Scope))
                InvalidatePreview("身份、兼容性或模块条件已变化，请重新预览。");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                setup.DrawExtensionSources(model);
                GUILayout.Label("当前默认     " + Source(_defaults), EditorStyles.wordWrappedLabel);
                GUILayout.Label("项目配置     " + Source(_project) + "    ·    " + Project.ConfigurationPath, EditorStyles.wordWrappedLabel);
                GUILayout.Label("编辑草稿     " + List(_draft.enabled) + "     /     实际生效    " + List(live.Enabled), EditorStyles.wordWrappedLabel);
            }
            if (_scope != context.Scope) EditorGUILayout.HelpBox("输入变化，草稿冻结，请重新读取。", MessageType.Warning);
            if (_draft.schemaVersion != 2 || _draft.ownerTemplateId != EmberProjectSetup.CurrentIdentity.Id ||
                _draft.ownerTemplateVersion != Project.CurrentTemplateVersion || live.Problems.Count > 0)
                EditorGUILayout.HelpBox("来源未精确签收本模板或存在失效绑定。父级默认值不能授予可选权限。", MessageType.Warning);
            GUILayout.Label("使用方 → 依赖     ·     点击查详情，拖动仅调整本页布局", EditorStyles.miniLabel);
            bool split = EditorGUIUtility.currentViewWidth >= 1230;
            using (var layout = split ? new EditorGUILayout.HorizontalScope() : null)
            {
                _graph.Draw(draft, live, _draft.enabled);
                using var inspector = new EditorGUILayout.VerticalScope(split ? GUILayout.Width(320) : GUILayout.ExpandWidth(true));
                GUILayout.Label("节点详情与变更影响", EditorStyles.boldLabel);
                DrawDependencyDetails();
            }
            foreach (var p in live.Problems) EditorGUILayout.HelpBox("实际 · " + p.Key + " " + p.Value, MessageType.Error);
            foreach (var p in draft.Problems) EditorGUILayout.HelpBox("草稿 · " + p.Key + " " + p.Value, MessageType.Error);
            if (_impact != null) EditorGUILayout.HelpBox(_impact, MessageType.Info);
            if (_preview != null) EditorGUILayout.HelpBox(_preview, MessageType.Info);
            EmberExtensionDocuments.DrawIndex();

            void DrawDependencyDetails()
            {
                string id = _graph.Selected;
                _graph.Nodes.TryGetValue(id, out var node);
                var users = _graph.Users(id);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label($"{node?.DisplayName ?? "未登记"}    /    {id}     ·     {node?.Kind}    ·    契约 {node?.ContractVersion}   {node?.Compatibility}", EditorStyles.wordWrappedLabel);
                    GUILayout.Label($"直接依赖  {List(_graph.Dependencies(id))}      {(users.Length > 1 ? "共享" : "")}使用方  {List(users)}", EditorStyles.wordWrappedLabel);
                    GUILayout.Label(string.Join("\n", _graph.Paths(id, false).Concat(_graph.Paths(id, true)).Where(x => x != id)), EditorStyles.wordWrappedMiniLabel);
                    GUILayout.Label("已登记模块条件  " + List(EmberExtensionDocuments.RegisteredScopes) + "    /    通过  " +
                        List(EmberExtensionDocuments.EnabledScopes), EditorStyles.wordWrappedMiniLabel);
                    GUILayout.Label(ExtensionImpactReview.Describe(live.Enabled, draft.Enabled,
                        p => ExtensionImpactReview.Read(Path.Combine(Application.dataPath, p)), true, id), EditorStyles.wordWrappedMiniLabel);
                    var docs = EmberExtensionDocuments.Available().Where(d => d.requiredExtensions.Contains(id));
                    GUILayout.Label("已授权文档  " + List(docs.Select(d => d.title + " " + d.moduleScope)) +
                        "     ·     Skill 影响请预览组合，未通过模块条件的条目不开放。", EditorStyles.wordWrappedMiniLabel);
                    if (id == Project.FsmBlueprint && EmberFsmBlueprintAccess.IsAvailable)
                    {
                        if (GUILayout.Button(EmberFsmBlueprintAccess.MenuPath) && EmberFsmBlueprintAccess.IsAvailable) EmberFsmBlueprintWindow.OpenSelected();
                    }
                    else GUILayout.Label(id == Project.FsmBlueprint ? "蓝图观察器未授权" : "未提供专属工具跳转", EditorStyles.miniLabel);
                    if (node?.Kind != EmberExtensionKind.Infrastructure)
                    using (new EditorGUI.DisabledScope(_scope != context.Scope))
                    {
                        var affected = EmberExtensionCatalog.PreviewDisable(Project.All, _draft.enabled, id);
                        bool remove = affected.Length > 0;
                        var roots = remove ? _draft.enabled.Except(affected).ToArray() : _draft.enabled.Append(id).Distinct().ToArray();
                        var after = EmberExtensionCatalog.Resolve(Project.All, roots);
                        string impact = "移除显式项 " + List(affected) + "   /   新增 " + List(after.Enabled.Except(draft.Enabled)) +
                            "   /   关闭 " + List(draft.Enabled.Except(after.Enabled)) + "   /   保留 " + List(draft.Enabled.Intersect(after.Enabled));
                        GUILayout.Label(impact, EditorStyles.wordWrappedLabel);
                        if (GUILayout.Button(remove ? "将关闭影响加入草稿" : "在草稿中启用及包含依赖"))
                        {
                            _draft.enabled = roots;
                            SessionState.SetString(_session, JsonUtility.ToJson(_draft));
                            _impact = "尚未应用   ·   " + impact;
                            _stamp = _preview = _error = null;
                        }
                    }
                }
            }
        }

        private void Attempt(Action action)
        {
            try { _error = null; action(); }
            catch (Exception ex) { _error = ex.Message + "\n" + ex.Data["EmberRecoveryReceipt"]; _stamp = null; }
        }

        private string Binding(out Project.Configuration config)
        {
            if (!ReferenceEquals(_catalog, Project.All)) throw new IOException("扩展已重新登记，请重新预览。");
            if (Input() != _input || EditorUtility.scriptCompilationFailed) throw new IOException("配置原始字节变化或存在编译失败。");
            string contracts = Project.ReviewContracts();
            var owner = EmberProjectSetup.CurrentIdentity;
            if (string.IsNullOrEmpty(owner.Id) || string.IsNullOrEmpty(owner.Version)) throw new IOException("缺少正式模板身份。");
            config = Project.CreateConfiguration(_draft.enabled);
            var proposed = Project.ResolveConfiguration(config, owner.Id, owner.Version);
            if (proposed.Problems.Count > 0) throw new IOException(List(proposed.Problems.Values));
            return contracts + "\n" + JsonUtility.ToJson(config) + "\n" + List(EmberExtensionDocuments.EnabledScopes)
                + "\n" + Raw(EmberExtensionDocuments.CatalogPath) + "\n" + List(Project.Resolve().Enabled);
        }

        private void Preview(EmberSetupWindowContext context)
        {
            context.VerifyScope(EmberProjectSetup.IsEmbeddedPackage());
            string stamp = Binding(out var config);
            _skills = EmberProjectSetup.PreviewExtensionSkills(config);
            if (_skills != null) Skills.ValidateTemplatePreview(_skills);
            var before = Project.Resolve();
            var after = Project.ResolveConfiguration(config, config.ownerTemplateId, config.ownerTemplateVersion);
            _preview = $"签收 {config.ownerTemplateId}  v{config.ownerTemplateVersion}\n" +
                ExtensionImpactReview.Describe(before.Enabled, after.Enabled,
                    p => ExtensionImpactReview.Read(Path.Combine(Application.dataPath, p)), true) +
                $"\nSkill 实际预览  {List(_skills?.Differences)}\n" +
                string.Join("\n", config.bindings.Select(b => $"{b.id}  v{b.contractVersion}  {b.contentHash}"));
            _conditions = Conditions(before, after);
            _stamp = stamp;
            _scroll.y = 100000;
        }

        private void Save(EmberSetupWindowContext context)
        {
            context.VerifyScope(EmberProjectSetup.IsEmbeddedPackage());
            void Check()
            {
                if (_stamp == null || Binding(out _) != _stamp || !string.IsNullOrEmpty(EmberExtensionDiscovery.Error))
                    throw new IOException("契约、身份或模块条件变化，请重新预览。");
                if (_skills != null) Skills.ValidateTemplatePreview(_skills);
            }
            Check();
            var expected = Project.CreateConfiguration(_draft.enabled);
            string token = Guid.NewGuid().ToString("N");
            Gate.Reserve(token);
            try
            {
                Gate.Enter(token);
                try { Gate.ConfigureWriteGuard(Check); Project.Save(expected); }
                finally { Gate.Exit(); }
            }
            finally { Gate.Release(token); }
            _stamp = _preview = null;
            _draft = null;
            SessionState.EraseString(_session);
            _impact = "已提交，须核对实际生效结果。";
            var actual = Project.Resolve();
            if (JsonUtility.ToJson(Project.Load()) != JsonUtility.ToJson(expected) || actual.Problems.Count > 0 ||
                !actual.Enabled.SequenceEqual(expected.bindings.Select(b => b.id)))
                throw new IOException("已提交但重读不一致，检查正式配置与 Skill。");
            var remaining = EmberProjectSetup.PreviewExtensionSkills(Project.Load());
            _impact = "配置与 Skill 已提交，实际生效  " + List(actual.Enabled) + "\n重读 Skill 差异  " + List(remaining?.Differences);
        }
        #endregion
    }
}
