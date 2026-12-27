// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Linq;
using System.Collections.Generic;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities.Editor;

using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>Ember 项目中心：初始化、项目校验及 embedded 开发仓库的模板开发。</summary>
    public class EmberSetupWindow : EditorWindow
    {
        #region 编辑器面板参数

        [SerializeField] private int _selectedTab = 4;

        #endregion

        // --------------------------------------------------------

        #region 内部参数

        private static readonly string[] Tabs = { "模板中心", "模板开发", "项目校验", "扩展依赖", "项目概览", "部署与升级", "模块装配" };
        private static readonly int[] Routes = { 4, 0, 5, 6, 3, 2, 1 };
        private static readonly string[] Hints =
        {
            "选择模板并查看版本与继承关系", "编辑副本   /   保存模板   /   显式 Bump",
            "检查生成链路、场景与资源引用", "审阅依赖图与实际权限",
            "当前工程与常用任务", "核对基线与目标，再审阅差异", "按阶段比较声明与实际启用状态"
        };
        private Vector2 _homeScroll;
        private EmberProjectCenterReader _model;
        private readonly Dictionary<string, EmberExtensionPanel> _drafts = new();
        private string _block;
        private int _viewRevision;

        private EmberSetupWindowContext _context;
        private EmberProjectSetupPanel _projectSetupPanel;
        private EmberTemplateDevelopmentPanel _templateDevelopmentPanel;
        private EmberProjectValidationPanel _projectValidationPanel;
        private OdinMenuTree _navigation;
        private bool _navigationDevMode;
        private int? _pendingTab;

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        [MenuItem("Ember/项目中心", false, 40)]
        public static void ShowWindow()
        {
            var window = GetWindow<EmberSetupWindow>("Ember 项目中心");
            window.minSize = new Vector2(700, 540);
            window._selectedTab = 4;
            window._navigation = null;
            window._pendingTab = null;
            window.Show();
        }

        internal static void ShowSceneSettings()
        {
            ShowWindow();
            GetWindow<EmberSetupWindow>()._modes.OpenAdvanced();
        }

        /// <summary>供旧模板编辑器兼容入口跳转到统一窗口。</summary>
        public static void ShowTemplateDevelopment()
        {
            var window = GetWindow<EmberSetupWindow>("Ember 项目中心");
            window.minSize = new Vector2(700, 540);
            window._selectedTab = EmberProjectCommandPolicy.Route(1, EmberProjectOperationService.IsSource(false));
            window._navigation = null;
            window._pendingTab = null;
            window.Show();
        }

        /// <summary>面板操作及兼容 API 共用的项目校验入口，无独立校验菜单。</summary>
        public static void ShowProjectValidation(bool runScan = false)
        {
            var window = GetWindow<EmberSetupWindow>("Ember 项目中心");
            window.minSize = new Vector2(700, 540);
            window.EnsurePanels();
            window._selectedTab = 2;
            window._navigation = null;
            window._pendingTab = null;
            if (runScan) window._projectValidationPanel.RequestScan();
            window.Show();
        }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private readonly EmberSceneModeControls _modes = new();
        private void OnEnable()
        {
            minSize = new Vector2(700, 540);
            EnsurePanels();
            _modes.Attach(Repaint, () => !_context.OperationsBlocked && (!_model.Embedded || _model.Source) && !_model.Ambiguous && _model.Error == null);
            EditorApplication.projectChanged += OnProjectChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            _modes.Detach();
            EditorApplication.projectChanged -= OnProjectChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            _projectSetupPanel?.InvalidatePreview();
            _templateDevelopmentPanel?.Dispose();
            _templateDevelopmentPanel = null;
        }

        private void OnProjectChanged()
        {
            // 只有真实项目文件变化才推进失效令牌；聚焦与进出播放模式走 Invalidate（只重绘）。
            _context?.NotifyProjectChanged();
        }

        private void OnFocus()
        {
            _modes.Invalidate();
            _context?.Invalidate();
        }

        private void OnPlayModeChanged(PlayModeStateChange state)
        {
            _context?.NotifyProjectChanged();
        }

        private void OnInspectorUpdate()
        {
            if (_context != null && (_block != EmberProjectCommandPolicy.Reason(_context.IsBusy)
                || _model?.Generation != EmberEditorMetadataCache.Generation))
                Repaint();
        }

        private void OnGUI()
        {
            using var batch = EmberExtensionProject.BeginCheckBatch();
            EnsurePanels();
            if (Event.current.type == EventType.MouseDown)
                _projectSetupPanel.ReleaseKeyboard();
            if (_model == null || Event.current.type == EventType.Layout)
            {
                string block = EmberProjectCommandPolicy.Reason(_context.IsBusy);
                if (_model == null || _model.Generation != EmberEditorMetadataCache.Generation
                    || _viewRevision != _context.Revision || block != _block)
                {
                    var next = new EmberProjectCenterReader();
                    if (_model?.Scope != next.Scope || _block != block || _context.ProjectChangeToken != _context.ViewToken)
                    {
                        _projectSetupPanel.InvalidateContext(_block != block ? block ?? "编辑器占用变化" :
                            _model?.Id != next.Id ? "正式模板身份变化" : "项目或模板目录变化");
                        _templateDevelopmentPanel.InvalidatePlans();
                        _context.Invalidate();
                    }
                    else _projectSetupPanel.ReleaseImages();
                    _model = next;
                    _context.Scope = next.Scope;
                    _context.ViewToken = _context.ProjectChangeToken;
                    _viewRevision = _context.Revision;
                    _block = block;
                }
            }
            bool devMode = _model.Source;
            if (Event.current.type == EventType.Layout && _pendingTab.HasValue)
            {
                _navigation = null;
                _selectedTab = _pendingTab.Value;
                _pendingTab = null;
            }
            _selectedTab = EmberProjectCommandPolicy.Route(_selectedTab, devMode);
            bool compact = position.width < 970;
            float rail = compact ? 0 : 168;
            string identity = devMode ? "框架开发端" : _model.Embedded ? "嵌入副本 · 只读" : "消费项目";
            var header = GUILayoutUtility.GetRect(0, 64, GUILayout.ExpandWidth(true));
            Surface(header, "EMBER    /    项目中心", identity, true);
            Label(new Rect(178, 7, header.width - 400, 25), System.IO.Path.GetFileName(System.IO.Directory.GetParent(Application.dataPath).FullName), 15, Color.white);
            Label(new Rect(178, 31, header.width - 400, 24), _model.Summary, 12, Mist);
            Label(new Rect(header.width - 212, 7, 206, 24), $"Ember  {_model.Package}   ·   {_model.Origin}", 12, Mist);
            if (GUI.Button(new Rect(header.width - 210, 34, 90, 22), "刷新目录"))
            {
                _projectSetupPanel.InvalidatePreview();
                _modes.Invalidate();
                EmberEditorMetadataCache.Invalidate();
                _context.Repaint();
            }
            using (new EditorGUI.DisabledScope(_context.OperationsBlocked))
                if (GUI.Button(new Rect(header.width - 116, 34, 104, 22), "模板 AI Skill")) EmberTemplateSkillsWindow.Open();
            if (compact)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                foreach (int route in Routes)
                    if ((devMode || route != 1) && GUILayout.Toggle(route == _selectedTab, Tabs[route], EditorStyles.toolbarButton)
                        && route != _selectedTab) Navigate(route);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (!compact)
                {
                    using var sidebar = new EditorGUILayout.VerticalScope(GUILayout.Width(rail));
                    GUILayout.Space(14);
                    GUILayout.Label("   工作区", EditorStyles.boldLabel);
                    if (_navigation == null || _navigationDevMode != devMode)
                    {
                        _navigationDevMode = devMode;
                        _navigation = new OdinMenuTree(false);
                        _navigation.DefaultMenuStyle.Height = 36;
                        foreach (int route in Routes)
                            if (devMode || route != 1) _navigation.Add(Tabs[route], route);
                        _navigation.MenuItems.FirstOrDefault(i => i.Value is int value && value == _selectedTab)?.Select();
                        var navigation = _navigation;
                        navigation.Selection.SelectionChanged += change =>
                        {
                            if (ReferenceEquals(_navigation, navigation) && navigation.Selection.SelectedValue is int selected)
                                Navigate(selected);
                        };
                    }
                    _navigation.DrawMenuTree();
                    GUILayout.FlexibleSpace();
                    Surface(GUILayoutUtility.GetRect(0, 64, GUILayout.ExpandWidth(true)), "浏览目标", _projectSetupPanel.Target ?? _model.Id ?? "未选择");
                }
                GUILayout.Space(10);
                using (new EditorGUILayout.VerticalScope(GUILayout.MinWidth(0), GUILayout.ExpandWidth(true)))
                {
                    GUILayout.Space(8);
                    string message = _block ?? _model.Error ?? (_model.Embedded && !devMode ? "未识别为框架源码工程，维护已禁用。" : null);
                    if (message != null) EditorGUILayout.HelpBox(message, MessageType.Warning);
                    SirenixEditorGUI.Title(Tabs[_selectedTab], Hints[_selectedTab], TextAlignment.Left, true);
                    if (_selectedTab == 4 || _selectedTab == 0) _modes.Draw(center: true);
                    if (_selectedTab == 4) Overview();
                    else if (_selectedTab == 3)
                    {
                        string key = $"{_model.Origin}|{_model.Id}|{_model.Version}";
                        if (!_drafts.TryGetValue(key, out var panel)) _drafts[key] = panel = new EmberExtensionPanel();
                        using (new EditorGUI.DisabledScope(_context.OperationsBlocked || _model.Error != null || _model.Ambiguous || _model.Embedded && !devMode))
                            panel.Draw(_context, _projectSetupPanel, _model);
                    }
                    else if (_selectedTab == 1 && devMode)
                        _templateDevelopmentPanel.Draw(position.width - rail - 28);
                    else if (_selectedTab == 2)
                        _projectValidationPanel.Draw();
                    else
                    {
                        _projectSetupPanel.Draw(_model, _selectedTab, position.width - rail - 28, Navigate);
                    }
                }
            }
        }

        private static readonly Color Mist = new Color32(186, 204, 225, 255);
        private static readonly Color Gold = new Color32(255, 165, 88, 255);

        private void Navigate(int route)
        {
            _pendingTab = route;
            GUI.FocusControl(null);
            Repaint();
        }

        private static void Label(Rect rect, string text, int size, Color color)
        {
            var style = new GUIStyle(EditorStyles.boldLabel) { fontSize = size, normal = { textColor = color } };
            GUI.Label(rect, new GUIContent(text, text), style);
        }

        internal static void Surface(Rect rect, string title, string subtitle, bool accent = false)
        {
            EditorGUI.DrawRect(rect, accent ? new Color32(31,39,53,255) : new Color32(45,55,71,255));
            if (accent) EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4, rect.height), Gold);
            Label(new Rect(rect.x+14, rect.y+8, rect.width-22, 24), title, 14, accent ? Gold : Color.white);
            Label(new Rect(rect.x+14, rect.y+32, rect.width-22, 22), subtitle, 12, Mist);
        }

        private void Overview()
        {
            _homeScroll = EditorGUILayout.BeginScrollView(_homeScroll);
            var current = _model.Cards.Find(t => t.id == _model.Id);
            using (new EditorGUILayout.HorizontalScope())
            {
                Surface(GUILayoutUtility.GetRect(0, 70, GUILayout.ExpandWidth(true)), current?.displayName ?? "活动模板", _model.Summary, true);
                Surface(GUILayoutUtility.GetRect(0, 70, GUILayout.ExpandWidth(true)), $"模板目录    {_model.Cards.Count}", $"兼容  {_model.Compatible.Count}    /    目录诊断  {_model.Diagnostics.Count}");
                Surface(GUILayoutUtility.GetRect(0, 70, GUILayout.ExpandWidth(true)), "Unity   " + Application.unityVersion,
                    ModuleAssemblyReview.Pending == "" ? "无模块待办" : "模块待核对");
            }
            GUILayout.Space(12);
            GUILayout.Label("常用任务", EditorStyles.boldLabel);
            int[] tasks = Routes.Where(i => i != 4 && (i != 1 || _model.Source)).ToArray();
            for (int i = 0; i < tasks.Length; i += 2)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                for (int j = i; j < i + 2; j++)
                {
                    Rect r = GUILayoutUtility.GetRect(0, 82, GUILayout.ExpandWidth(true));
                    if (j >= tasks.Length) continue;
                    int route = tasks[j];
                    r.width -= 6;
                    r.height -= 8;
                    Surface(r, Tabs[route], Hints[route], r.Contains(Event.current.mousePosition));
                    Label(new Rect(r.xMax-34, r.y+9, 26, 24), "→", 18, Gold);
                    EditorGUIUtility.AddCursorRect(r, MouseCursor.Link);
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Navigate(route);
                }
            }
            GUILayout.Space(10);
            GUILayout.Label("模板速览    /    选择后查看详情", EditorStyles.boldLabel);
            _projectSetupPanel.QuickCards(_model, Navigate);
            EditorGUILayout.EndScrollView();
        }

        private void EnsurePanels()
        {
            if (_context == null)
                _context = new EmberSetupWindowContext(Repaint);
            _projectSetupPanel ??= new EmberProjectSetupPanel(_context);
            _templateDevelopmentPanel ??= new EmberTemplateDevelopmentPanel(_context);
            _projectValidationPanel ??= new EmberProjectValidationPanel(_context);
        }

        #endregion
    }

    /// <summary>统一窗口的公共忙碌状态与重绘入口。</summary>
    internal sealed class EmberSetupWindowContext
    {
        #region 内部参数

        private readonly Action _repaint;

        internal bool IsBusy { get; set; }
        internal int Revision { get; private set; }

        /// <summary>只在真实项目文件变化时递增；预览计划用它判断是否失效。</summary>
        internal int ProjectChangeToken { get; private set; }

        internal int ViewToken;
        internal string Scope;
        internal bool OperationsBlocked => EmberProjectCommandPolicy.Reason(IsBusy) != null;

        internal void VerifyScope(bool embedded)
        {
            Ember.UPMManager.Editor.EmberProjectOperationGate.EnsureAvailable();
            EmberEditorMetadataCache.ValidateNow();
            var current = new EmberProjectCenterReader();
            if (current.Scope != Scope || current.Embedded != embedded || current.Error != null ||
                embedded && !current.Source || EmberProjectCommandPolicy.Reason(false) != null)
                throw new InvalidOperationException("项目身份、目录或占用状态已改变，请刷新后重新核对。");
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        internal EmberSetupWindowContext(Action repaint)
        {
            _repaint = repaint;
        }

        internal void Repaint()
        {
            _repaint?.Invoke();
        }

        internal void Invalidate()
        {
            Revision++;
            Repaint();
        }

        /// <summary>真实项目文件变化：递增失效令牌并重绘。聚焦/播放模式切换不得调用。</summary>
        internal void NotifyProjectChanged()
        {
            ProjectChangeToken++;
            Invalidate();
        }

        #endregion
    }
}
