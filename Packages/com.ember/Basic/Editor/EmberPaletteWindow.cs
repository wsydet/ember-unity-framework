// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.Basic.Editor
{
    /// <summary>双色对照、取色与批量应用。个人记录只写入本机编辑器偏好。</summary>
    internal sealed class EmberPaletteWindow : EmberEditorWindow
    {
        private const string MENU = "Ember/UI 工具/配色板";
        private const string KEY = "Ember.Basic.Palette.v1";
        protected override string MenuPath => MENU;
        protected override string WindowTitle => "配色板";
        protected override string WindowTitleEN => "Color Palette";
        protected override Vector2 WindowSize => new(440, 480);

        [Serializable]
        internal sealed class Pair
        {
            public string first, second;
            public Color a, b;
            public bool favorite;

            public Pair(string left, string right)
            {
                first = left;
                second = right;
            }

            public Pair(string left, string x, string right, string y) : this(left, right)
            {
                ColorUtility.TryParseHtmlString("#" + x, out a);
                ColorUtility.TryParseHtmlString("#" + y, out b);
            }

            public Pair Copy() => (Pair)MemberwiseClone();
        }

        [Serializable]
        internal sealed class Library
        {
            public List<Pair> custom = new();
            public List<string> stars = new();
        }

        internal static Pair[] Defaults() => new Pair[]
        {
            new("淡青绿色","5BCEFA","玫瑰红","F5A9B8"),
            new("海盐蓝","B3D7ED","黑可可","643521"),
            new("乌木色","555D50","茶玫瑰","F4C2C3"),
            new("西瓜红","F16258","浅果绿","A6CF7E"),
            // 原图色号对调，按色相归位。
            new("湖蓝","1ABFD5","落日橙","FE8B43"),
            new("墨黑色","0A0C0F","香芋紫","C88FFF"),
            new("浅蓝色","93B5DB","樱桃红","74070E"),
            new("珊瑚粉","E3ADBF","深灰色","43454A"),
            new("极夜黑","000000","瀑布蓝","50C4D3"),
            new("麦秆黄","E5BF67","草茵绿","4A7C4D"),
            new("酒红色","9B1C22","宝蓝色","11599D"),
            // 原图米白误标为宝蓝，使用截图取样值。
            new("木子紫","6F3B57","米白色","F5EACC"),
            new("雾蓝","7AA6C7","深咖","3D221C"),
            new("克莱因蓝","012DA6","琉璃黄","FBD53C")
        };

        private readonly Pair[] _defaults = Defaults();
        private readonly List<Graphic> _targets = new();
        private Library _library;
        private Pair _draft, _editing;
        private Vector2 _scroll;
        private string _query = "";
        private bool _favorites;
        private int _format;

        [MenuItem(MENU, false, 61)]
        private static void Open()
        {
            var window = GetWindow<EmberPaletteWindow>("配色板");
            window.minSize = window.WindowSize;
            window.Show();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _library = JsonUtility.FromJson<Library>(EditorPrefs.GetString(KEY, "{}")) ?? new Library();
            _library.custom ??= new List<Pair>();
            _library.stars ??= new List<string>();
            foreach (var pair in _defaults)
                pair.favorite = _library.stars.Contains(Id(pair));
            _draft = _defaults[1].Copy();
            Undo.undoRedoPerformed += Repaint;
        }

        protected override void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            base.OnDisable();
        }

        private void OnSelectionChange() => Repaint();

        private static string Id(Pair pair) => ColorUtility.ToHtmlStringRGB(pair.a) + ColorUtility.ToHtmlStringRGB(pair.b);

        private void Save()
        {
            _library.stars.Clear();
            foreach (var pair in _defaults)
                if (pair.favorite) _library.stars.Add(Id(pair));
            EditorPrefs.SetString(KEY, JsonUtility.ToJson(_library));
        }

        internal static Graphic Target(GameObject go)
        {
            if (!go || !go.scene.IsValid() || EditorUtility.IsPersistent(go) ||
                (go.hideFlags & HideFlags.NotEditable) != 0) return null;
            var graphic = go.GetComponent<Graphic>();
            return (graphic is Image || graphic is TMP_Text) &&
                   (graphic.hideFlags & HideFlags.NotEditable) == 0 ? graphic : null;
        }

        internal static int Apply(List<Graphic> targets, Color color)
        {
            int changed = 0;
            foreach (var graphic in targets)
            {
                color.a = graphic.color.a;
                if (graphic.color == color) continue;
                Undo.RecordObject(graphic, "应用配色板颜色");
                graphic.color = color;
                if (PrefabUtility.IsPartOfPrefabInstance(graphic))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(graphic);
                changed++;
            }
            return changed;
        }

        internal static string Format(Color32 c, int format)
        {
            return format switch
            {
                1 => $"rgb({c.r}, {c.g}, {c.b})",
                2 => $"new Color32({c.r}, {c.g}, {c.b}, 255)",
                _ => "#" + ColorUtility.ToHtmlStringRGB(c)
            };
        }

        private void Copy(string text)
        {
            EditorGUIUtility.systemCopyBuffer = text;
            ShowNotification(new GUIContent(L10n("Copied", "已复制")));
        }

        protected override void DrawContent()
        {
            _targets.Clear();
            foreach (var go in Selection.gameObjects)
            {
                var target = Target(go);
                if (target) _targets.Add(target);
            }

            EmberOdinToolGUI.Message(_targets.Count == 0
                ? L10n("Click a swatch to copy. Select an Image or TMP text to apply color.", "点击色块复制，选中 Image 或 TMP 文字后点击色块应用颜色。")
                : L10n($"Apply to {_targets.Count} components · Keep alpha", $"点击色块应用到 {_targets.Count} 个组件 · 保留透明度"));

            // 高度不足时草稿与列表一起滚动，避免列表被挤出窗口。
            bool pinDraft = position.height >= 580;
            if (pinDraft) DrawDraftAndFilters();
            using var scroll = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = scroll.scrollPosition;
            if (!pinDraft) DrawDraftAndFilters();
            var query = _query.Trim().TrimStart('#');
            bool custom = DrawList(_library.custom, true, query);
            bool builtIn = DrawList(_defaults, false, query);
            if (!custom && !builtIn)
                EmberOdinToolGUI.Message(L10n("No matching pairs.", "没有符合条件的配色。"));
        }

        private void DrawDraftAndFilters()
        {
            DrawPreview();
            using (new EmberOdinToolGUI.Section(L10n("Find Pairs", "筛选配色")))
            using (new EditorGUILayout.HorizontalScope())
            {
                _query = EditorGUILayout.TextField(_query, EditorStyles.toolbarSearchField);
                _favorites = GUILayout.Toggle(_favorites, L10n("★ Saved", "★ 收藏"), "Button", GUILayout.Width(72));
                _format = EditorGUILayout.Popup(_format, new[] { "HEX", "RGB", "Color32" }, GUILayout.Width(85));
            }
        }

        private void DrawPreview()
        {
            using (new EmberOdinToolGUI.Section(_editing == null
                ? L10n("Color Pair", "配色草稿") : L10n("Edit Pair", "编辑配色")))
            {
                var rect = GUILayoutUtility.GetRect(1, 56, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(rect, _draft.a);
                var style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 21 };
                style.normal.textColor = _draft.b;
                GUI.Label(rect, L10n("Aa  Color preview", "Aa  文字效果预览"), style);
                var source = Target(Selection.activeGameObject);
                DrawField(L10n("Base", "背景"), ref _draft.first, ref _draft.a, source);
                DrawField(L10n("Text", "文字"), ref _draft.second, ref _draft.b, source);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(L10n("Swap", "互换")))
                    {
                        (_draft.a, _draft.b) = (_draft.b, _draft.a);
                        (_draft.first, _draft.second) = (_draft.second, _draft.first);
                    }
                    if (GUILayout.Button(L10n("Copy pair", "复制整组")))
                        Copy(Format(_draft.a, _format) + "\n" + Format(_draft.b, _format));
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (EmberOdinToolGUI.PrimaryButton(L10n("Save as new", "另存为新组")))
                    {
                        _draft.favorite = true;
                        _library.custom.Insert(0, _draft.Copy());
                        _editing = _library.custom[0];
                        _query = "";
                        _scroll = Vector2.zero;
                        Save();
                        GUIUtility.ExitGUI();
                    }
                    if (_editing != null && EmberOdinToolGUI.PrimaryButton(L10n("Update", "更新当前组")))
                    {
                        _draft.favorite = _editing.favorite;
                        int index = _library.custom.IndexOf(_editing);
                        _editing = _draft.Copy();
                        _library.custom[index] = _editing;
                        Save();
                        GUIUtility.ExitGUI();
                    }
                }
            }
        }

        private void DrawField(string label, ref string name, ref Color color, Graphic source)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, GUILayout.Width(36));
                name = EditorGUILayout.TextField(name, GUILayout.MinWidth(60));
                color = EditorGUILayout.ColorField(GUIContent.none, color, true, false, false, GUILayout.Width(68));
                using (new EditorGUI.DisabledScope(!source))
                {
                    if (GUILayout.Button(L10n("Sample", "选中取色"), GUILayout.Width(74)))
                    {
                        color = source.color;
                        color.a = 1;
                        name = source.name;
                    }
                }
                if (position.width >= 485) DrawSwatch(color);
            }
            if (position.width < 485)
            {
                using var row = new EditorGUILayout.HorizontalScope();
                DrawSwatch(color);
            }
        }

        private void DrawSwatch(Color color)
        {
            var rect = GUILayoutUtility.GetRect(86, 26, GUILayout.ExpandWidth(true));
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                if (_targets.Count == 0) Copy(Format(color, _format));
                else
                {
                    int count = Apply(_targets, color);
                    ShowNotification(new GUIContent(L10n($"Changed {count}", $"已修改 {count} 个组件")));
                }
            }
            EditorGUI.DrawRect(rect, color);
            var style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
            style.normal.textColor = color.linear.grayscale > .18f ? Color.black : Color.white;
            GUI.Label(rect, Format(color, 0), style);
            if (GUILayout.Button(L10n("Copy", "复制"), GUILayout.Width(46), GUILayout.Height(26)))
                Copy(Format(color, _format));
        }

        private bool DrawList(IList<Pair> pairs, bool custom, string query)
        {
            bool shown = false;
            Pair toDelete = null;
            foreach (var pair in pairs)
            {
                if (_favorites && !pair.favorite) continue;
                if (!pair.first.Contains(query) && !pair.second.Contains(query) &&
                    !Id(pair).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                if (!shown)
                {
                    EmberOdinToolGUI.Title(custom ? L10n("My pairs", "我的配色") : L10n("Built-in", "内置配色"));
                    shown = true;
                }
                using (new EmberOdinToolGUI.Section(null))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(pair.favorite ? "★" : "☆", GUILayout.Width(28)))
                        {
                            pair.favorite = !pair.favorite;
                            Save();
                            GUIUtility.ExitGUI();
                        }
                        string names = pair.first + "  ×  " + pair.second;
                        GUILayout.Label(new GUIContent(names, names), EditorStyles.wordWrappedLabel, GUILayout.MinWidth(40));
                        if (GUILayout.Button(custom ? L10n("Edit", "编辑") : L10n("Preview", "对比"), GUILayout.Width(60)))
                        {
                            GUI.FocusControl(null);
                            _draft = pair.Copy();
                            _editing = custom ? pair : null;
                            if (position.height < 580) _scroll = Vector2.zero;
                            GUIUtility.ExitGUI();
                        }
                        if (custom && GUILayout.Button(L10n("Delete", "删除"), GUILayout.Width(60)) &&
                            EditorUtility.DisplayDialog(L10n(WindowTitleEN, WindowTitle),
                                L10n($"Delete {names}?", $"删除 {names}？"), L10n("Delete", "删除"), L10n("Cancel", "取消")))
                            toDelete = pair;
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        DrawSwatch(pair.a);
                        DrawSwatch(pair.b);
                    }
                }
            }
            if (toDelete != null)
            {
                _library.custom.Remove(toDelete);
                if (_editing == toDelete) _editing = null;
                Save();
                GUIUtility.ExitGUI();
            }
            return shown;
        }
    }
}
