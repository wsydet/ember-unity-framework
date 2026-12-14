// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// Console 日志导出工具 —— 抓取控制台日志，支持按 EmberDebug SO 标签过滤后导出为 .txt 文件。
    ///
    /// 使用方式：
    ///   1. Tools → Ember → 控制台日志导出
    ///   2. 窗口打开后自动开始采集日志
    ///   3. 可选加载 EmberDebugConfig 进行标签过滤
    ///   4. 点击导出保存为 .txt
    /// </summary>
    public class ConsoleLogExporter : EmberEditorWindow
    {
        protected override string MenuPath => "Ember/Diagnostics/控制台日志导出";
        protected override string WindowTitle => "控制台日志导出";
        protected override string WindowTitleEN => "Console Log Exporter";
        protected override Vector2 WindowSize => new(600, 700);
        protected override string WindowVersion => "v1.0";

        private readonly List<LogEntry> _logs = new();
        private readonly List<LogEntry> _filteredLogs = new();
        private bool _capturing;
        private bool _showErrors = true;
        private bool _showWarnings = true;
        private bool _showInfo = true;
        private string _textFilter = "";
        private string _tagFilter = "";
        private Vector2 _scrollPos;
        private bool _autoScroll = true;
        private int _maxLogs = 5000;
        private HashSet<string> _disabledTags = new();

        private struct LogEntry
        {
            public string Message;
            public string StackTrace;
            public LogType Type;
            public DateTime Time;
        }

        [MenuItem("Ember/Diagnostics/控制台日志导出", false, 200)]
        public static void ShowWindow()
        {
            var win = GetWindow<ConsoleLogExporter>();
            win.minSize = win.WindowSize;
            win.Show();
        }

        [MenuItem("Ember/Diagnostics/导出最近 100 条日志到桌面", false, 210)]
        public static void QuickExport()
        {
            var lang = EmberEditorWindow.GlobalLang;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string filename = EditorToolUtility.L10n(lang, "Unity_Console_", "Unity_控制台_") + $"{DateTime.Now:yyyyMMdd_HHmmss}.txt";
            string filePath = Path.Combine(desktop, filename);
            ExportLogFile(filePath, ReadEditorLog(tailLines: 100), null);
            EditorUtility.DisplayDialog("Ember",
                EditorToolUtility.L10n(lang,
                    $"Logs exported to:\n{filePath}",
                    $"日志已导出到:\n{filePath}"),
                "OK");
            EditorUtility.RevealInFinder(filePath);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _capturing = true;
            Application.logMessageReceived += OnLogReceived;
            LoadDisabledTagsFromSO();
        }

        protected override void OnDisable()
        {
            Application.logMessageReceived -= OnLogReceived;
            _capturing = false;
            base.OnDisable();
        }

        private const int DISPLAY_LIMIT = 500;
        private readonly List<LogEntry> _visibleLogs = new(DISPLAY_LIMIT);
        private Vector2 _panelScroll;
        private int _matchCount;

        protected override void DrawContent()
        {
            // 日志回调可能发生在 Layout 与 Repaint 之间。本轮只画 Layout 时已确定的行。
            if (Event.current.type == EventType.Layout)
                RefreshVisibleLogs();

            using var panel = new EditorGUILayout.ScrollViewScope(_panelScroll);
            _panelScroll = panel.scrollPosition;
            DrawStatusBar();
            DrawFilters();
            DrawActionButtons();
            DrawLogList();
        }

        private void RefreshVisibleLogs()
        {
            ApplyFilters();
            _matchCount = _filteredLogs.Count;
            _visibleLogs.Clear();
            for (int i = Mathf.Max(0, _matchCount - DISPLAY_LIMIT); i < _matchCount; i++)
                _visibleLogs.Add(_filteredLogs[i]);
        }

        private void DrawStatusBar()
        {
            using var section = new EmberOdinToolGUI.Section(L10n("Log Capture", "日志采集"));
            using (new EditorGUILayout.HorizontalScope())
            {
                string state = _capturing ? L10n("Capturing", "采集中") : L10n("Paused", "已暂停");
                EditorGUILayout.LabelField($"{state} · {_logs.Count}", EditorStyles.boldLabel, GUILayout.MinWidth(40));
                if (GUILayout.Button(_capturing ? L10n("Pause", "暂停") : L10n("Resume", "继续"), GUILayout.Width(70)))
                {
                    _capturing = !_capturing;
                    if (_capturing) Application.logMessageReceived += OnLogReceived;
                    else Application.logMessageReceived -= OnLogReceived;
                }
                if (GUILayout.Button(L10n("Clear", "清空"), GUILayout.Width(60)))
                {
                    _logs.Clear();
                    _filteredLogs.Clear();
                }
            }
            _maxLogs = Mathf.Clamp(EditorGUILayout.IntField(L10n("Max Logs", "最大日志数"), _maxLogs), 100, 50000);
            _autoScroll = EditorGUILayout.ToggleLeft(L10n("Auto Scroll", "自动滚动"), _autoScroll);
        }

        private void DrawFilters()
        {
            using var section = new EmberOdinToolGUI.Section(L10n("Filters", "过滤条件"));
            using (new EditorGUILayout.HorizontalScope())
            {
                _showInfo = EditorGUILayout.ToggleLeft(L10n("Info", "信息"), _showInfo, GUILayout.Width(70));
                _showWarnings = EditorGUILayout.ToggleLeft(L10n("Warning", "警告"), _showWarnings, GUILayout.Width(90));
                _showErrors = EditorGUILayout.ToggleLeft(L10n("Error", "错误"), _showErrors, GUILayout.Width(70));
            }
            _textFilter = EditorGUILayout.TextField(L10n("Text Filter", "文本过滤"), _textFilter);
            _tagFilter = EditorGUILayout.TextField(new GUIContent(L10n("Tag Filter", "标签过滤"),
                L10n("Separate tags with commas, e.g. Audio,UI", "用逗号分隔标签，例如 Audio,UI")), _tagFilter);
            if (GUILayout.Button(L10n("Apply Filters", "应用过滤")))
            {
                ApplyFilters();
                Repaint();
            }
            if (_disabledTags.Count > 0)
                EmberOdinToolGUI.Message(L10n($"EmberDebug disabled tags: {_disabledTags.Count}",
                    $"EmberDebug 已禁用 {_disabledTags.Count} 个标签。"));
        }

        private void DrawActionButtons()
        {
            using var section = new EmberOdinToolGUI.Section(L10n("Export to Desktop", "导出到桌面"));
            using var row = new EditorGUILayout.HorizontalScope();
            if (EmberOdinToolGUI.PrimaryButton(L10n("Export All", "导出全部")))
                QuickExportAll();
            if (EmberOdinToolGUI.PrimaryButton(L10n("Export Filtered", "导出过滤结果")))
                ExportFiltered();
        }

        private void DrawLogList()
        {
            EmberOdinToolGUI.Title(L10n($"Matches: {_matchCount} · Showing latest {_visibleLogs.Count}",
                $"匹配 {_matchCount} 条 · 显示最近 {_visibleLogs.Count} 条"));
            if (_visibleLogs.Count == 0)
            {
                EmberOdinToolGUI.Message(L10n("No matching logs.", "暂无符合条件的日志。"));
                return;
            }

            if (_autoScroll && Event.current.type == EventType.Repaint)
                _scrollPos.y = float.MaxValue;
            using var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos, GUILayout.MinHeight(110), GUILayout.ExpandHeight(true));
            _scrollPos = scroll.scrollPosition;
            foreach (var entry in _visibleLogs)
            {
                var rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
                bool error = entry.Type is LogType.Error or LogType.Exception or LogType.Assert;
                bool warning = entry.Type == LogType.Warning;
                if (error || warning)
                    EditorGUI.DrawRect(rect, error ? new Color(0.4f, 0.15f, 0.15f) : new Color(0.35f, 0.3f, 0.05f));

                var style = error ? ErrorStyle : warning ? WarningStyle : EditorStyles.miniLabel;
                var time = new Rect(rect.x + 3, rect.y, 65, rect.height);
                GUI.Label(time, entry.Time.ToString("HH:mm:ss"), style);
                rect.xMin = time.xMax;
                GUI.Label(rect, new GUIContent(entry.Message, entry.Message), style);
            }
        }

        private void OnLogReceived(string message, string stackTrace, LogType type)
        {
            if (!_capturing) return;
            _logs.Add(new LogEntry { Message = message, StackTrace = stackTrace, Type = type, Time = DateTime.Now });
            while (_logs.Count > _maxLogs) _logs.RemoveAt(0);
            Repaint();
        }

        private void ApplyFilters()
        {
            _filteredLogs.Clear();
            var query = _logs.AsEnumerable();
            if (!_showInfo) query = query.Where(e => e.Type != LogType.Log);
            if (!_showWarnings) query = query.Where(e => e.Type != LogType.Warning);
            if (!_showErrors) query = query.Where(e => e.Type != LogType.Error && e.Type != LogType.Exception && e.Type != LogType.Assert);
            if (!string.IsNullOrEmpty(_textFilter))
                query = query.Where(e => e.Message.IndexOf(_textFilter, StringComparison.OrdinalIgnoreCase) >= 0);
            if (!string.IsNullOrEmpty(_tagFilter))
            {
                var tags = _tagFilter.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
                query = query.Where(e => tags.Any(t => e.Message.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0));
            }
            if (_disabledTags.Count > 0)
                query = query.Where(e => !_disabledTags.Any(tag => !string.IsNullOrEmpty(tag) && e.Message.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0));
            _filteredLogs.AddRange(query);
        }

        private void LoadDisabledTagsFromSO()
        {
            _disabledTags.Clear();
            var guids = AssetDatabase.FindAssets("t:ScriptableObject EmberDebugConfig");
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var so = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (so == null || so.GetType().Name != "EmberDebugConfigSO") continue;
                using var serializedObj = new SerializedObject(so);
                var globalOpen = serializedObj.FindProperty("_globalOpen");
                if (globalOpen != null && !globalOpen.boolValue) { _disabledTags.Add("[ALL]"); break; }
                var disabledTags = serializedObj.FindProperty("_disabledTags");
                if (disabledTags != null && disabledTags.isArray)
                {
                    for (int i = 0; i < disabledTags.arraySize; i++)
                    {
                        string tag = disabledTags.GetArrayElementAtIndex(i).stringValue;
                        if (!string.IsNullOrEmpty(tag)) _disabledTags.Add(tag);
                    }
                }
                break;
            }
        }

        private void QuickExportAll()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string prefix = L10n("Unity_Console_", "Unity_控制台_");
            string filePath = Path.Combine(desktop, $"{prefix}{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            ExportLogFile(filePath, _logs, _disabledTags.Count > 0 ? _disabledTags : null);
            EditorUtility.DisplayDialog("Ember",
                L10n($"Exported {_logs.Count} logs to:\n{filePath}", $"已导出 {_logs.Count} 条日志到:\n{filePath}"),
                "OK");
            EditorUtility.RevealInFinder(filePath);
        }

        private void ExportFiltered()
        {
            ApplyFilters();
            if (_filteredLogs.Count == 0) { EditorUtility.DisplayDialog("Ember", L10n("No logs match current filters.", "没有符合过滤条件的日志。"), "OK"); return; }
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string prefix = L10n("Unity_Console_Filtered_", "Unity_控制台_过滤_");
            string filePath = Path.Combine(desktop, $"{prefix}{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            ExportLogFile(filePath, _filteredLogs, null);
            EditorUtility.DisplayDialog("Ember",
                L10n($"Exported {_filteredLogs.Count} logs to:\n{filePath}", $"已导出 {_filteredLogs.Count} 条日志到:\n{filePath}"),
                "OK");
            EditorUtility.RevealInFinder(filePath);
        }

        private static void ExportLogFile(string filePath, IEnumerable<LogEntry> entries, HashSet<string> disabledTags)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Unity Console Log Export ===");
            sb.AppendLine($"Exported: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Project: {Application.productName}");
            if (disabledTags != null && disabledTags.Count > 0) sb.AppendLine($"Filtered Tags: {string.Join(", ", disabledTags)}");
            sb.AppendLine(new string('-', 80));
            foreach (var entry in entries)
            {
                string typeLabel = entry.Type switch { LogType.Error => "[ERROR]", LogType.Exception => "[EXCEPTION]", LogType.Warning => "[WARNING]", LogType.Assert => "[ASSERT]", _ => "[INFO]" };
                sb.AppendLine($"{entry.Time:HH:mm:ss.fff} {typeLabel} {entry.Message}");
                if (!string.IsNullOrEmpty(entry.StackTrace)) sb.AppendLine($"  {entry.StackTrace}");
            }
            sb.AppendLine(new string('-', 80));
            sb.AppendLine($"Total: {entries.Count()} logs");
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        private static List<LogEntry> ReadEditorLog(int tailLines)
        {
            var entries = new List<LogEntry>();
            try
            {
                string logPath = Application.consoleLogPath;
                if (!File.Exists(logPath)) return entries;
                var allLines = File.ReadAllLines(logPath);
                int start = Mathf.Max(0, allLines.Length - tailLines * 2);
                for (int i = start; i < allLines.Length; i++)
                    if (!string.IsNullOrWhiteSpace(allLines[i]))
                        entries.Add(new LogEntry { Message = allLines[i], Type = LogType.Log, Time = DateTime.Now });
            }
            catch { }
            return entries;
        }

        private static GUIStyle _errorStyle, _warningStyle;
        private static GUIStyle ErrorStyle => _errorStyle ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 0.4f, 0.4f) } };
        private static GUIStyle WarningStyle => _warningStyle ??= new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(1f, 0.85f, 0.3f) } };
    }
}
#endif
