using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    public static partial class EmberExtensionProject
    {
        /// <summary>签收前重新取完整契约指纹，不信任上次绘制时的散列。</summary>
        internal static string ReviewContracts()
        {
            ValidateCurrent();
            ContentHashes.Clear();
            return string.Join("\n", All.Select(x => x.Id + "@" + x.ContractVersion + " " + ContentHash(x)));
        }
    }

    /// <summary>仅负责关系视图，所有启停判断由正式求解器完成。</summary>
    internal sealed class ExtensionAssemblyGraph
    {
        #region 内部参数
        private readonly Dictionary<string, Vector2> _offsets = new();
        private string _drag;
        internal string Selected = EmberExtensionProject.Core;
        internal readonly Dictionary<string, EmberExtensionDefinition> Nodes;
        internal readonly string[] Ids;
        #endregion

        #region 外部方法
        internal ExtensionAssemblyGraph(IEnumerable<EmberExtensionDefinition> definitions, IEnumerable<string> roots)
        {
            Nodes = definitions.ToDictionary(x => x.Id);
            Ids = Nodes.Keys.Concat(Nodes.Values.SelectMany(x => x.Dependencies)).Concat(roots).Distinct().ToArray();
        }

        internal string[] Dependencies(string id) => Nodes.TryGetValue(id, out var d) ? d.Dependencies.ToArray() : Array.Empty<string>();
        internal string[] Users(string id) => Nodes.Values.Where(d => d.Dependencies.Contains(id)).Select(d => d.Id).ToArray();
        internal IEnumerable<string> Paths(string id, bool reverse, string[] path = null)
        {
            path ??= Array.Empty<string>();
            var next = path.Append(id).ToArray();
            var edges = reverse ? Users(id) : Dependencies(id);
            if (path.Contains(id) || edges.Length == 0)
                yield return string.Join(reverse ? " ← " : " → ", next) + (path.Contains(id) ? "  循环" : "");
            else foreach (var dep in edges)
                foreach (string chain in Paths(dep, reverse, next)) yield return chain;
        }

        internal void Draw(EmberExtensionResolution draft, EmberExtensionResolution live, string[] roots)
        {
            var groups = Ids.GroupBy(id => Paths(id, false).Max(x => x.Split('→').Length)).OrderByDescending(g => g.Key).ToArray();
            if (groups.Length == 0) return;
            bool compact = EditorGUIUtility.currentViewWidth < 1050;
            float width = Mathf.Max(440, EditorGUIUtility.currentViewWidth - 245);
            float height = compact ? groups.Length * 69 + 16 : groups.Max(g => g.Count()) * 77 + 20;
            Rect canvas = GUILayoutUtility.GetRect(0, height, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Layout) return;
            width = canvas.width;
            EditorGUI.DrawRect(canvas, new Color32(30, 36, 47, 255));
            var boxes = new Dictionary<string, Rect>();
            for (int i = 0; i < groups.Length; i++)
            {
                int j = 0;
                foreach (var id in groups[i])
                {
                    float w = width / (compact ? groups[i].Count() : groups.Length);
                    float h = height / (compact ? groups.Length : groups[i].Count());
                    var offset = _offsets.GetValueOrDefault(id);
                    float size = Mathf.Min(w - 12, 185);
                    float x = ((compact ? j : i) + .5f) * w - size / 2 + offset.x;
                    float y = ((compact ? i : j) + .5f) * h - 24 + offset.y;
                    boxes[id] = new Rect(canvas.x + Mathf.Clamp(x, 0, width - size), canvas.y + Mathf.Clamp(y, 0, height - 48), size, 48);
                    j++;
                }
            }
            var ev = Event.current;
            if (ev.type == EventType.MouseUp) _drag = null;
            if (ev.type == EventType.MouseDrag && _drag != null && GUI.enabled)
            { _offsets[_drag] = _offsets.GetValueOrDefault(_drag) + ev.delta; ev.Use(); }
            foreach (var id in Ids)
            foreach (var dep in Dependencies(id))
            {
                var a = boxes[id];
                var b = boxes[dep];
                Vector2 from = compact ? new Vector2(a.center.x, a.yMax) : new Vector2(a.xMax, a.center.y);
                Vector2 to = compact ? new Vector2(b.center.x, b.y) : new Vector2(b.x, b.center.y);
                Vector2 v = (to - from).normalized;
                Vector2 n = new(-v.y, v.x);
                using var scope = new Handles.DrawingScope(id == Selected || dep == Selected ? new Color32(255, 156, 88, 255) : Color.gray);
                Handles.DrawAAPolyLine(2, from, to);
                Handles.DrawAAConvexPolygon(to, to - v * 7 + n * 4, to - v * 7 - n * 4);
            }
            foreach (var pair in boxes)
            {
                string id = pair.Key;
                Rect r = pair.Value;
                var node = Nodes.GetValueOrDefault(id);
                bool active = live.IsEnabled(id), chosen = draft.IsEnabled(id);
                bool bad = node == null || draft.Problems.ContainsKey(id) || live.Problems.ContainsKey(id);
                if (ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition) && GUI.enabled)
                { Selected = _drag = id; ev.Use(); }
                EditorGUIUtility.AddCursorRect(r, MouseCursor.Pan);
                EditorGUI.DrawRect(r, id == Selected ? new Color32(255, 154, 78, 255) : new Color32(75, 86, 105, 255));
                EditorGUI.DrawRect(new Rect(r.x + 1, r.y + 1, r.width - 2, 46), new Color32(44, 52, 66, 255));
                var style = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
                style.normal.textColor = Color.white;
                GUI.Label(new Rect(r.x, r.y + 3, r.width, 20), new GUIContent(node?.DisplayName ?? id, id), style);
                style.fontSize = 11;
                style.normal.textColor = bad ? new Color(1,.48f,.4f) : chosen != active ? new Color(1,.68f,.32f) :
                    active ? new Color(.4f,.89f,.75f) : Color.gray;
                string role = node?.Kind == EmberExtensionKind.Infrastructure ? "必备" : roots.Contains(id) ? "显式" : chosen ? "隐含" : "";
                GUI.Label(new Rect(r.x, r.y + 23, r.width, 20), role + "  " +
                    (bad ? "异常" : active == chosen ? active ? "生效" : "关闭" : chosen ? "待启用" : "待关闭"), style);
            }
        }
        #endregion
    }
}
