// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    internal sealed partial class EmberProjectSetupPanel
    {
        #region 内部参数
        private const float ROW = 126;
        private readonly Dictionary<string, EmberCardPreview> _images = new();
        private bool _expanded = true;
        private string _query = "";
        private int _category;
        internal string Target => _selectedTemplateId;
        private bool _keyboard;
        private string _pendingSelection;
        private static readonly Color Accent = new Color32(255, 151, 84, 255);
        private static readonly Color Ink = new Color32(35, 41, 53, 255);
        #endregion

        #region 外部方法
        internal void ReleaseKeyboard() => _keyboard = false;

        internal void ReleaseImages()
        {
            foreach (var image in _images.Values) image.Dispose();
            _images.Clear();
        }

        internal void InvalidatePreview()
        {
            CancelPlan();
            _patchChoices.Clear();
            _pendingSelection = null;
            ReleaseImages();
        }

        internal void QuickCards(EmberProjectCenterReader model, System.Action<int> navigate)
        {
            if (model.Cards.Count == 0) return;
            int columns = Columns(EditorGUIUtility.currentViewWidth - 200);
            var view = GUILayoutUtility.GetRect(0, ROW * Mathf.Ceil((float)model.Cards.Count / columns), GUILayout.ExpandWidth(true));
            DrawGrid(view, model, model.Cards, navigate);
        }

        internal void Draw(EmberProjectCenterReader model, int route, float width, System.Action<int> navigate)
        {
            var cards = model.Cards;
            if (Event.current.type == EventType.Layout)
            {
                string id = _pendingSelection ?? _selectedTemplateId;
                if (!cards.Any(t => t.id == id))
                    id = cards.FirstOrDefault(t => t.id == model.Id)?.id ?? cards.FirstOrDefault()?.id;
                _pendingSelection = null;
                if (id != _selectedTemplateId)
                {
                    _selectedTemplateId = id;
                    CancelPlan();
                    _patchChoices.Clear();
                    _detailScroll = _deploymentScroll = Vector2.zero;
                }
            }

            if (route == 6)
            {
                if (!_modulesOpen) OpenModules(model);
                DrawModules(model, navigate);
                return;
            }
            var selected = cards.Find(t => t.id == _selectedTemplateId);
            if (route == 5)
            {
                Deployment(model, selected, navigate);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                _query = EditorGUILayout.TextField(_query, EditorStyles.toolbarSearchField, GUILayout.MinWidth(100));
                _category = GUILayout.Toolbar(_category, new[] { "全部", "兼容", "独立", "派生" }, GUILayout.Width(260));
                GUILayout.Label($"兼容  {model.Compatible.Count} / {cards.Count}", GUILayout.Width(94));
            }
            var filtered = cards.Where(t => (_category switch
                {
                    1 => model.Compatible.Contains(t.id), 2 => string.IsNullOrEmpty(t.parentId),
                    3 => !string.IsNullOrEmpty(t.parentId), _ => true
                }) && $"{t.displayName} {t.id} {t.channel}".IndexOf(_query, System.StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            GUILayout.Space(8);
            using var body = new EditorGUILayout.HorizontalScope();
            Rect view = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (filtered.Count > 0) DrawGrid(view, model, filtered, null);
            else GUI.Label(view, "没有匹配的模板", EditorStyles.centeredGreyMiniLabel);
            using var side = new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(width < 800 ? 236 : 292));
            _expanded = EditorGUILayout.Foldout(_expanded, "目标详情", true);
            if (!_expanded) return;
            using var details = new EditorGUILayout.ScrollViewScope(_detailScroll);
            _detailScroll = details.scrollPosition;
            if (selected == null) EditorGUILayout.HelpBox("未选择模板", MessageType.Info);
            else
            {
                DrawTargetHeading(selected);
                GUILayout.Label(selected.description ?? "", EditorStyles.wordWrappedLabel);
                GUILayout.Space(8);
                GUILayout.Label("版本与依赖", EditorStyles.boldLabel);
                GUILayout.Label($"渠道    {selected.channel}    /    Ember {selected.frameworkVersion}", EditorStyles.wordWrappedLabel);
                GUILayout.Label(string.IsNullOrEmpty(selected.parentId) ? "独立模板" : $"继承   {selected.parentId}   v{selected.parentVersion}", EditorStyles.wordWrappedLabel);
                bool compatible = model.Compatible.Contains(selected.id);
                EditorGUILayout.HelpBox(!compatible ? "不兼容或已弃用" : selected.id == model.Id ? GetCurrentStatus(selected) :
                    "仅浏览目标，当前项目未切换。", compatible ? MessageType.Info : MessageType.Warning);
                if (!filtered.Contains(selected)) GUILayout.Label("所选目标不在筛选结果中", EditorStyles.wordWrappedMiniLabel);
            }
            if (GUILayout.Button("部署与升级   →", GUILayout.Height(30))) navigate(5);
            if (GUILayout.Button("查看模块装配", GUILayout.Height(26))) navigate(6);
            if (model.Diagnostics.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", model.Diagnostics), MessageType.Warning);
        }

        private static void DrawTargetHeading(TemplateInfo target)
        {
            GUILayout.Label(target.displayName, new GUIStyle(EditorStyles.boldLabel) { fontSize = 16, wordWrap = true });
            GUILayout.Label($"{target.id}    /    v{target.version}", EditorStyles.wordWrappedLabel);
            GUILayout.Space(8);
        }

        private Vector2 _deploymentScroll;

        private void Deployment(EmberProjectCenterReader model, TemplateInfo selected, System.Action<int> navigate)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("←   更换目标", GUILayout.Width(118))) navigate(0);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("模块装配   →", GUILayout.Width(118))) navigate(6);
            }
            System.Action actions;
            using (var scroll = new EditorGUILayout.ScrollViewScope(_deploymentScroll))
            {
                _deploymentScroll = scroll.scrollPosition;
                actions = DrawDeploymentDetails(model, selected);
                DrawLastResult();
            }
            actions?.Invoke();
        }

        private System.Action DrawDeploymentDetails(EmberProjectCenterReader model, TemplateInfo selected)
        {
            GUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                EmberSetupWindow.Surface(GUILayoutUtility.GetRect(0, 66, GUILayout.ExpandWidth(true)), "01    当前基线", model.Summary);
                EmberSetupWindow.Surface(GUILayoutUtility.GetRect(0, 66, GUILayout.ExpandWidth(true)), "02    目标模板", selected == null ? "未选择" : $"{selected.id}    v{selected.version}", true);
                EmberSetupWindow.Surface(GUILayoutUtility.GetRect(0, 66, GUILayout.ExpandWidth(true)), "03    差异审阅",
                    model.Embedded ? "消费项目可用" : _consumer == null ? "等待预览" : "核对冲突与影响");
            }
            GUILayout.Space(12);
            if (model.Diagnostics.Count > 0) EditorGUILayout.HelpBox(string.Join(" / ", model.Diagnostics), MessageType.Warning);
            if (model.Legacy != null) DrawLegacySelection(model.Legacy);
            if (selected != null)
            {
                GUILayout.Label("版本与影响范围", EditorStyles.boldLabel);
                GUILayout.Label($"父级   {selected.parentId ?? "—"}   {selected.parentVersion}    /    " +
                    (selected.contentHash == selected.versionedContentHash && !string.IsNullOrEmpty(selected.contentHash) ? "封存记录一致" : "封存记录待核"));
                if (model.Embedded) EditorGUILayout.HelpBox("当前为嵌入包。部署和三方升级预览仅在消费项目开放，源码仓可从模板开发核对父级更新。", MessageType.Info);
                if (model.Error == null && model.Compatible.Contains(selected.id) && (!model.Embedded || model.Source))
                    return DrawTemplateRow(selected);
                else EditorGUILayout.HelpBox(model.Error ?? (model.Embedded && !model.Source ? "仅源码工程可维护" : "已弃用或框架版本不兼容"), MessageType.Warning);
            }
            return null;
        }
        #endregion

        #region 内部方法
        private static int Columns(float width) => Mathf.Clamp((int)((width - 18) / 218), 1, 4);

        private void DrawGrid(Rect view, EmberProjectCenterReader model, List<TemplateInfo> cards, System.Action<int> navigate)
        {
            int columns = Columns(view.width);
            float width = (view.width - 18) / columns;
            int rows = (cards.Count + columns - 1) / columns;
            var evt = Event.current;
            if (evt.type == EventType.MouseDown) _keyboard = view.Contains(evt.mousePosition);
            if (navigate == null && _keyboard && evt.type == EventType.KeyDown && !EditorGUIUtility.editingTextField)
            {
                int i = cards.FindIndex(t => t.id == _selectedTemplateId);
                switch (evt.keyCode)
                {
                    case KeyCode.LeftArrow: i--; break;
                    case KeyCode.RightArrow: i++; break;
                    case KeyCode.UpArrow: i -= columns; break;
                    case KeyCode.DownArrow: i += columns; break;
                    case KeyCode.Escape:
                        _query = "";
                        _category = 0;
                        _pendingSelection = model.Id;
                        _templateScroll = Vector2.zero;
                        evt.Use();
                        _context.Repaint();
                        return;
                    case KeyCode.Return: _expanded = !_expanded; break;
                    default: return;
                }
                i = Mathf.Clamp(i, 0, cards.Count - 1);
                _pendingSelection = cards[i].id;
                float y = i / columns * ROW;
                _templateScroll.y = Mathf.Clamp(_templateScroll.y, Mathf.Max(0, y + ROW - view.height), y);
                evt.Use();
                _context.Repaint();
            }
            var scroll = GUI.BeginScrollView(view, navigate == null ? _templateScroll : Vector2.zero, new Rect(0, 0, view.width - 18, rows * ROW));
            if (navigate == null) _templateScroll = scroll;
            for (int i = 0; i < cards.Count; i++)
            {
                var rect = new Rect(i % columns * width, i / columns * ROW, width - 8, ROW - 8);
                if (rect.yMax < scroll.y || rect.y > scroll.y + view.height) continue;
                var template = cards[i];
                if (GUI.Button(rect, new GUIContent("", template.id), GUIStyle.none))
                {
                    _pendingSelection = template.id;
                    _expanded = true;
                    navigate?.Invoke(0);
                    GUI.FocusControl(null);
                    _context.Repaint();
                }
                if (evt.type == EventType.Repaint)
                    PaintCard(rect, template, template.id == model.Id, model.Compatible.Contains(template.id), i);
            }
            GUI.EndScrollView();
        }

        private void PaintCard(Rect rect, TemplateInfo template, bool current, bool compatible, int index)
        {
            if (!_images.TryGetValue(template.id, out var preview))
            {
                string path = EmberProjectSetup.GetTemplateAssetsPath(template.id);
                _images[template.id] = preview = new EmberCardPreview(template, Path.Combine(Path.GetDirectoryName(path), "Preview~"));
            }
            bool selected = _selectedTemplateId == template.id;
            EditorGUI.DrawRect(rect, selected ? Accent : rect.Contains(Event.current.mousePosition) ? Color.gray : Ink);
            Rect art = new(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4);
            EditorGUI.DrawRect(art, Ink);
            art.height -= 43;
            if (preview.Image != null) GUI.DrawTexture(art, preview.Image, ScaleMode.ScaleToFit);
            else DrawIllustration(art, index, template.id);
            var title = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = Color.white } };
            var caption = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.8f, 0.88f, 1) } };
            GUI.Label(new Rect(rect.x + 9, art.yMax + 2, rect.width - 76, 21), template.displayName, title);
            GUI.Label(new Rect(rect.xMax - 64, art.yMax + 3, 60, 20), "v" + template.version, caption);
            GUI.Label(new Rect(rect.x + 9, art.yMax + 21, rect.width - 14, 20),
                (compatible ? "兼容" : "不可用") + "   ·   " + template.channel + "   ·   " + (string.IsNullOrEmpty(template.parentId) ? "独立" : template.parentId), caption);
            GUI.Label(new Rect(rect.xMax - 79, art.y + 3, 76, 18), preview.Status, caption);
            if (current || selected)
            {
                Rect badge = new(art.x + 5, art.y + 5, current && selected ? 88 : 48, 20);
                EditorGUI.DrawRect(badge, Ink);
                title.normal.textColor = selected ? Accent : Color.cyan;
                title.alignment = TextAnchor.MiddleCenter;
                GUI.Label(badge, current ? selected ? "当前 · 已选" : "当前" : "已选", title);
            }
        }

        private static void DrawIllustration(Rect rect, int index, string id)
        {
            var sky = Color.HSVToRGB((0.59f + index * 0.137f) % 1, 0.52f, 0.64f);
            EditorGUI.DrawRect(rect, sky);
            Vector3 Point(float x, float y) => new(rect.x + x * rect.width, rect.y + y * rect.height);
            using var scope = new Handles.DrawingScope(Color.white);
            var light = new Color(1, 0.87f, 0.63f);
            var shadow = Color.Lerp(sky, Ink, 0.75f);
            Vector3 P(float x, float y) => rect.center + new Vector2(x, y);
            void Box(float x, float y, float w, float h, Color color) =>
                EditorGUI.DrawRect(new Rect(rect.center.x + x, rect.center.y + y, w, h), color);
            void Shape(Color color, params Vector3[] points)
            {
                Handles.color = color;
                Handles.DrawAAConvexPolygon(points);
            }

            // 只影响示意图，未知 ID 使用通用山景。
            switch (id)
            {
                case "base":
                    Shape(light, P(-31,-13), P(0,-27), P(31,-13), P(0,1));
                    Shape(shadow, P(-31,-11), P(-1,3), P(-1,30), P(-31,16));
                    Shape(Color.white, P(31,-11), P(1,3), P(1,30), P(31,16));
                    return;
                case "hidden-object":
                    Handles.color = shadow;
                    Handles.DrawAAPolyLine(10, P(6,8), P(27,27));
                    Handles.color = light;
                    Handles.DrawSolidDisc(P(-7,-5), Vector3.forward, 22);
                    Handles.color = shadow;
                    Handles.DrawSolidDisc(P(-7,-5), Vector3.forward, 17);
                    Shape(Color.white, P(-7,-15), P(-3,-5), P(-7,5), P(-11,-5));
                    Shape(Color.white, P(-16,-5), P(-7,-8), P(2,-5), P(-7,-2));
                    return;
                case "ui-game":
                    Box(-46,-26,92,52,shadow);
                    Box(-42,-22,84,9,light);
                    Box(-41,-8,32,28,sky);
                    Box(-4,-8,43,6,Color.white);
                    Box(-4,4,30,5,light);
                    return;
                case "visual-novel":
                    foreach (int sign in new[] { -1, 1 })
                    {
                        Shape(light, P(sign,-14), P(sign*42,-24), P(sign*38,16), P(sign,26));
                        Handles.color = sky;
                        for (int line = -4; line < 14; line += 8)
                            Handles.DrawAAPolyLine(3, P(sign*6,line), P(sign*32,line-7));
                    }
                    return;
                case "platformer-2d":
                    for (int i = -2; i <= 2; i++)
                    {
                        Box(i*36-16, 10-i*10, 32, 25+i*10, shadow);
                        Box(i*36-16, 10-i*10, 32, 4, light);
                    }
                    Box(-8,-12,14,17,Color.white);
                    Box(0,-9,4,4,shadow);
                    return;
                case "topdown-2d":
                    Shape(shadow, P(0,-25), P(62,3), P(0,31), P(-62,3));
                    Shape(light, P(0,-29), P(62,-1), P(0,27), P(-62,-1));
                    for (int i = -1; i <= 1; i++)
                        Shape(shadow, P(i*24,-23), P(i*24-10,1), P(i*24+10,1));
                    return;
                case "lane-defense-2d":
                    Box(-36,0,72,24,shadow);
                    for (int i = -1; i <= 1; i++)
                    {
                        Box(i*29-10,-10,20,34,shadow);
                        Shape(light, P(i*29,-28), P(i*29-15,-10), P(i*29+15,-10));
                        Box(i*29-3,-4,6,11,light);
                    }
                    return;
            }
            Handles.color = light;
            Handles.DrawSolidDisc(Point(0.38f + index % 4 * 0.08f, 0.47f), Vector3.forward, 15);
            for (int j = 0; j < 3; j++)
            {
                float x = j * 0.24f;
                Handles.color = Color.Lerp(sky, Ink, 0.3f + j * 0.27f);
                Handles.DrawAAConvexPolygon(Point(x, 1), Point(x + 0.26f, 0.24f + (index + j) % 3 * 0.18f), Point(x + 0.52f, 1));
            }
        }
        #endregion
    }
}
