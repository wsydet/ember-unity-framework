using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Reader = Ember.Core.Editor.ModuleDeclarationReader;
using Review = Ember.Core.Editor.ModuleAssemblyReview;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

namespace Ember.Core.Editor
{
    internal sealed partial class EmberProjectSetupPanel
    {
        #region 内部参数
        private bool _modulesOpen;
        private Reader _candidateModules, _localModules, _targetModules;
        private Plans.Projection _moduleProjection;
        private readonly Dictionary<string, bool> _moduleDelta = new();
        private Dictionary<string, Type> _types;
        private string _detail, _moduleProblem, _verified, _moduleResult;
        private Vector2 _moduleScroll;
        private Review.Ticket _ticket;
        private Reader Basis => _candidateModules ?? _localModules;
        #endregion

        #region 内部方法
        private void ClearModules()
        {
            _sourceStamp = null;
            _sourceText = null;
            _modulesOpen = false;
            _moduleProjection = null;
            _targetModules = _localModules = _candidateModules = null;
            _moduleDelta.Clear();
            _verified = _moduleProblem = _detail = null;
            _ticket = null;
        }

        private void OpenModules(EmberProjectCenterReader model)
        {
            _modulesOpen = true;
            if (Basis != null && _moduleProjection == _consumer?.Candidate) return;
            ClearModules();
            _modulesOpen = true;
            var target = model.Cards.SingleOrDefault(x => x.id == _selectedTemplateId);
            try
            {
                if (Review.Pending != "") _ticket = Review.Load();
                _types = Review.Types();
                var local = model.Cards.SingleOrDefault(x => x.id == model.Id);
                _localModules = Reader.Disk(Application.dataPath, local);
                if (target == null) throw new IOException("无目标模板");
                string path = EmberProjectSetup.GetTemplateAssetsPath(target.id);
                _targetModules = Reader.Disk(path, target);
                if (_consumer != null)
                {
                    _moduleProjection = _consumer.Final();
                    _candidateModules = new Reader(_moduleProjection.Paths, _moduleProjection.Read, target);
                }
                if (!model.Compatible.Contains(target.id) || target.versionedContentHash != target.contentHash ||
                    !EmberProjectSetup.DiagnoseTemplateSource(target.id).ok)
                    _moduleProblem = "目标不兼容或未通过封存校验";
                else if (!string.IsNullOrEmpty(target.parentId) && EmberProjectSetup.ComputeTemplateContentHash(
                    Path.Combine(Path.GetDirectoryName(path), "ParentSnapshot~", "Assets")) != target.parentContentHash)
                    _moduleProblem = "父快照待核";
                if (_consumer == null && (local == null || local.id != target.id || local.version != model.Version))
                    _moduleProblem = "仅比较。调整本地请选当前同版模板，消费部署请先完成候选预览。";
            }
            catch (Exception ex) { _moduleProblem = ex.Message; }
        }

        private string ModuleChanges() => _moduleDelta.Count == 0 ? "" :
            "\n仅修改本地 · 最多两轮编译，部署后重新核对并再次确认。请先保存外部编辑器缓冲。\n" +
            string.Join("\n", _moduleDelta.Select(x => Basis.Rows[x.Key].Diff(x.Value))) +
            "\n关闭可能破坏直接业务调用，工具、文档和 Skill 按实际条件重算。请审查引用。";

        private static string State(Reader.Declaration r) => r == null ? "—" : !r.Known ? "未知" : r.Enabled ? "开" : "关";
        private static string Phase(int p) => p switch { 0 => "Framework", 1 => "Global", 2 => "Main", 3 => "Gameplay", _ => p.ToString() };

        private void DrawModules(EmberProjectCenterReader model, System.Action<int> navigate)
        {
            if (_consumer != null && (_consumer.Closed || _consumer.Candidate != _moduleProjection) && _candidateModules != null)
            { ClearModules(); return; }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("返回模板", EditorStyles.toolbarButton)) { navigate(0); return; }
                GUILayout.Label("模块装配   /   " + _selectedTemplateId + (_consumer == null ? "   ·   本地" : "   ·   候选 P"));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("放弃预选并重读", EditorStyles.toolbarButton)) { ClearModules(); OpenModules(model); }
            }
            _moduleScroll = EditorGUILayout.BeginScrollView(_moduleScroll);
            if (_moduleProblem != null) EditorGUILayout.HelpBox(_moduleProblem, MessageType.Warning);
            if (_moduleResult != null) EditorGUILayout.HelpBox(_moduleResult, MessageType.Info);
            if (Review.Pending != "") DrawTicket();
            DrawExtensionSources(model);
            if (_localModules != null && _targetModules != null)
            {
                var keys = _targetModules.Rows.Keys.Union(_localModules.Rows.Keys).Union(Basis.Rows.Keys).Union(_types.Keys);
                Reader.Declaration First(string k) => Basis.Rows.GetValueOrDefault(k) ?? _targetModules.Rows.GetValueOrDefault(k) ?? _localModules.Rows.GetValueOrDefault(k);
                var groups = keys.GroupBy(k => First(k)?.Phase ?? _types.GetValueOrDefault(k)?.GetCustomAttribute<EmberModuleAttribute>()?.Phase ?? -1);
                GUILayout.Label("目标默认与本地独立比较    ·    — 无对应项    ·    P 仅在正式部署预览后可选    ·    只调整 Enabled，Manager 不参与装配", EditorStyles.wordWrappedMiniLabel);
                if (_moduleProjection != null)
                    GUILayout.Label($"P  {_moduleProjection.Digest}   ·   目标扩展、模块条件及 Skill 待部署重载后核验", EditorStyles.wordWrappedMiniLabel);
                foreach (var group in groups.OrderBy(g => g.Key))
                {
                    Rect bar = GUILayoutUtility.GetRect(0, 26, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(bar, Ink);
                    EditorGUI.DrawRect(new Rect(bar.x, bar.y, 3, 26), Accent);
                    GUI.Label(new Rect(bar.x + 10, bar.y + 3, bar.width - 12, 22), Phase(group.Key) + "    /    " +
                        (group.Key == 1 ? "常驻 · 可选" : group.Key == 3 ? "玩法进入与退出" : "需核对驱动") + "     ·     " + group.Count(), new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } });
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("选择模块查看来源", EditorStyles.miniLabel);
                        foreach (string col in new[] { "目标", "P", "本地", "编译", "运行", "预选" }) Cell(col, col == "运行" ? 64 : 44);
                    }
                    foreach (string k in group.OrderBy(x => x)) DrawModule(k, First(k), model);
                }
                foreach (string issue in _targetModules.Issues.Concat(Basis.Issues).Concat(_localModules.Issues).Distinct())
                    GUILayout.Label(issue, EditorStyles.wordWrappedMiniLabel);
                if (_moduleDelta.Count > 0) EditorGUILayout.HelpBox(ModuleChanges(), MessageType.Warning);
            }
            EditorGUILayout.EndScrollView();
            if (_moduleDelta.Count == 0) return;
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("取消调整")) { _moduleDelta.Clear(); return; }
            using var disabled = new EditorGUI.DisabledScope(_context.OperationsBlocked || Review.Pending != "" || _moduleProblem != null);
            if (_consumer != null)
            {
                if (GUILayout.Button($"返回部署确认   ·   {_moduleDelta.Count} 项待核")) navigate(5);
            }
            else if (GUILayout.Button("生成本地核对清单") && EditorUtility.DisplayDialog("核对局部差异", ModuleChanges(), "继续核对", "取消"))
                Attempt(() =>
                {
                    _context.VerifyScope(model.Embedded);
                    if (EditorUtility.scriptCompilationFailed) throw new IOException("请先修复编译错误。");
                    var template = model.Cards.Single(x => x.id == model.Id);
                    if (Reader.Disk(Application.dataPath, template).FirstChange(Basis) != null)
                        throw new IOException("本地输入已变化，请重新读取。");
                    _ticket = Review.Prepare(Basis, _moduleDelta, template, null);
                    _moduleDelta.Clear();
                    _moduleScroll = Vector2.zero;
                    Review.Request();
                    return "尚未写入，已请求核对编译。";
                });
        }

        private static void Cell(string text, int width = 44)
        {
            var style = new GUIStyle(EditorStyles.centeredGreyMiniLabel) { fontSize = 12 };
            style.normal.textColor = text == "开" || text == "已激活" ? new Color32(98, 220, 180, 255) : Color.lightGray;
            GUILayout.Label(text, style, GUILayout.Width(width));
        }

        private void DrawModule(string key, Reader.Declaration first, EmberProjectCenterReader model)
        {
            var local = _localModules.Rows.GetValueOrDefault(key);
            var target = _targetModules.Rows.GetValueOrDefault(key);
            var candidate = _candidateModules?.Rows.GetValueOrDefault(key);
            var source = Basis.Rows.GetValueOrDefault(key);
            var type = _types.GetValueOrDefault(key);
            var attr = type?.GetCustomAttribute<EmberModuleAttribute>(false);
            bool changed = _moduleDelta.TryGetValue(key, out bool choice);
            string problem = source?.Reason;
            if (_consumer == null && (attr == null || attr.Enabled != source?.Enabled || attr.Phase != source?.Phase))
                problem ??= "源码与编译特性待核";
            using (new EditorGUILayout.HorizontalScope())
            {
                string mark = changed ? "待改  " : problem != null ? "只读  " : State(local) != State(target) ? "差异  " : "";
                var label = new GUIStyle(EditorStyles.miniButton) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 4, 2, 2) };
                if (changed) label.normal.textColor = Accent;
                if (GUILayout.Button(new GUIContent(mark + key.Split('/').Last().Split('.').Last(), key + "\n" + first?.Path + " " + problem), label, GUILayout.ExpandWidth(true), GUILayout.Height(23)))
                    _detail = key == _detail ? null : key;
                Cell(State(target)); Cell(State(candidate)); Cell(State(local));
                Cell(attr == null ? "—" : attr.Enabled ? "开" : "关");
                Cell(Review.Runtime(type), 64);
                using var disabled = new EditorGUI.DisabledScope(problem != null || source == null || !source.Known ||
                    _moduleProblem != null || Review.Pending != "" || model.Error != null || model.Ambiguous ||
                    model.Embedded && !model.Source || _context.OperationsBlocked || _reviewBusy);
                bool value = changed ? choice : source?.Enabled == true;
                if (GUILayout.Toggle(value, value ? "开" : "关", EditorStyles.miniButton, GUILayout.Width(44)) != value)
                {
                    if (changed) _moduleDelta.Remove(key);
                    else _moduleDelta[key] = !value;
                }
            }
            if (_detail != key) return;
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            GUILayout.Label(key + "   ·   编译 Phase " + attr?.Phase + "   ·   " + type?.Module.ModuleVersionId, EditorStyles.wordWrappedLabel);
            void Show(string label, Reader.Declaration r)
            {
                if (r != null) GUILayout.Label($"{label}   {r.Path}:{r.Line}  ·  {r.Owner}   {Phase(r.Phase)}  {State(r)} {(r.Length == 0 && r.Known ? "缺省" : "")}  {r.Reason}\nGUID {r.Guid}    SHA-256 {r.Raw}", EditorStyles.wordWrappedMiniLabel);
            }
            Show("目标", target); Show("P", candidate); Show("本地", local);
            if (problem != null) GUILayout.Label(problem, EditorStyles.wordWrappedLabel);
            GUILayout.Label("直接业务调用需人工审查。当前有效模块条件  " + string.Join(", ", EmberExtensionDocuments.EnabledScopes), EditorStyles.wordWrappedMiniLabel);
            if (changed) GUILayout.Label(source.Diff(choice), EditorStyles.wordWrappedLabel);
            if (local != null && GUILayout.Button("定位本地脚本")) EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<MonoScript>("Assets/" + local.Path));
        }

        private void Attempt(Func<string> action)
        {
            try { _moduleResult = action(); }
            catch (Exception ex) { _verified = null; _moduleResult = ex.Message + "\n" + ex.Data["EmberRecoveryReceipt"] + " " + ex.Data["EmberRetainStage"]; }
        }

        private void DrawTicket()
        {
            if (_ticket?.FileName != Review.Pending)
            {
                _ticket = null;
                _verified = null;
                Attempt(() => { _ticket = Review.Load(); return _moduleResult; });
            }
            var t = _ticket;
            if (Review.Block != "") EditorGUILayout.HelpBox(Review.Block, MessageType.Error);
            if (t != null)
            {
                EditorGUILayout.HelpBox(t.Summary + "\n" + Review.Status + "\n" + Review.Pending, MessageType.Info);
                if (GUILayout.Button("定位核对清单与原字节备份")) EditorUtility.RevealInFinder(Path.GetFullPath(Review.Pending));
            }
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button("放弃待办") && EditorUtility.DisplayDialog("仅放弃后续操作", "不撤销已提交的文件。备份保留在 Library。", "放弃", "返回"))
            { Review.Forget(); ClearModules(); return; }
            if (t == null || Review.Block != "" || _context.OperationsBlocked) return;
            if (GUILayout.Button("核对编译及结果")) Attempt(() =>
            {
                string report = Review.Review(_context, t.FileName, false, false);
                _verified = Review.Pending;
                return report;
            });
            bool restore = t.state == "已写待核";
            if (GUILayout.Button("请求编译")) Attempt(() => { Review.Request(); return "已请求编译"; });
            if (Review.Pending == "" || t.state == "还原待核" || !restore && _verified != t.FileName) return;
            string label = restore ? "还原本次修改" : $"应用已核的 {t.edits.Length} 项";
            if (GUILayout.Button(label) && EditorUtility.DisplayDialog(label,
                (restore ? "按下列差异反向还原，仅允许写后字节仍匹配的文件。\n" : "请确认 Console 无编译错误且外部代码已保存。\n") + t.Summary, label, "取消"))
                Attempt(() => Review.Review(_context, t.FileName, true, restore));
        }
        #endregion
    }
}
