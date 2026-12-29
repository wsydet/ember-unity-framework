using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>工作台原生 IMGUI 控件。尺寸用 GUI 点，纹理由调用方持有。</summary>
    public static class EmberWorkbenchGUI
    {
        #region 内部参数
        internal static readonly Color Accent = new Color32(124, 237, 208, 255);
        internal static readonly Color Warning = new Color32(255, 207, 102, 255);
        internal static readonly Color Error = new Color32(255, 137, 133, 255);
        private static readonly Color Text = new Color32(237, 242, 249, 255);
        private static readonly Color Muted = new Color32(177, 190, 204, 255);
        private static readonly Color Selected = new Color32(36, 82, 78, 255);
        private static readonly Color Bar = new Color32(39, 43, 50, 255);
        private static readonly Color Row = new Color32(52, 57, 66, 255);
        private static GUIStyle _label, _heading, _button;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Label(Rect area, string title, Color color, bool bold = false, string tip = null, bool center = false)
        {
            var style = center ? (_button ??= new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter })
                : bold ? (_heading ??= new GUIStyle(EditorStyles.boldLabel)) : (_label ??= new GUIStyle(EditorStyles.label));
            style.normal.textColor = style.hover.textColor = color;
            GUI.Label(area, new GUIContent(title, tip ?? title), style);
        }

        private static void Stripe(Rect area, Color color)
        {
            EditorGUI.DrawRect(new Rect(area.x, area.y, 3, area.height), color);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static void Surface(Rect area, bool raised = false)
        {
            EditorGUI.DrawRect(area, EditorGUIUtility.isProSkin ? (raised ? Row : Bar)
                : raised ? new Color(.79f,.81f,.83f) : new Color(.73f,.75f,.77f));
        }

        internal static void Banner(Rect area, string title, MessageType type = MessageType.None, string icon = null, string tip = null)
        {
            Color color = type == MessageType.Error ? Error : type == MessageType.Warning ? Warning : Accent;
            EditorGUI.DrawRect(area, Bar);
            Stripe(area, color);
            area.xMin += 8;
            if (icon != null)
            {
                var image = EditorGUIUtility.IconContent(icon).image;
                if (image) GUI.DrawTexture(new Rect(area.x, area.center.y - 8, 16, 16), image, ScaleMode.ScaleToFit);
                area.xMin += 21;
            }
            Label(area, title, type == MessageType.None ? Text : color, icon != null, tip);
        }

        internal static void Group(string title)
            => Banner(EditorGUILayout.GetControlRect(false, 24), title, MessageType.Info);

        internal static bool Button(Rect area, string title, bool active = false, bool locked = false, string tip = null)
        {
            bool hit = GUI.Button(area, GUIContent.none, GUIStyle.none);
            bool hover = GUI.enabled && area.Contains(Event.current.mousePosition);
            var color = !GUI.enabled ? Muted : locked ? Warning : active ? Accent : Text;
            var face = locked ? new Color(.33f,.26f,.15f) : active ? Selected : new Color(.255f,.28f,.32f);
            EditorGUI.DrawRect(area, hover ? Color.Lerp(face, Color.white, .12f) : face);
            if (active || locked) EditorGUI.DrawRect(new Rect(area.x, area.yMax - 2, area.width, 2), color);
            Label(area, title, color, false, tip, true);
            return hit;
        }

        internal static int Tabs(Rect area, int index, string[] labels)
        {
            float step = (area.width + 3) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
                if (Button(new Rect(area.x + step * i, area.y, step - 3, area.height), labels[i], i == index)) index = i;
            return index;
        }

        internal static void Property(string name, string value)
        {
            var area = EditorGUILayout.GetControlRect(false, 21);
            EditorGUI.DrawRect(area, Row);
            Label(new Rect(area.x + 6, area.y, 70, area.height), name, Muted);
            area.xMin += 78;
            Label(area, value, Text);
        }

        internal static Rect Thumbnail(Rect row, float pixelsPerPoint)
        {
            float Snap(float value) => Mathf.Round(value * pixelsPerPoint) / pixelsPerPoint;
            float edge = Snap(Mathf.Max(0, Mathf.Min(36, Mathf.Min(row.height - 8, row.width - 12))));
            return new Rect(Snap(row.x + 6), Snap(row.center.y - edge / 2), edge, edge);
        }

        /// <summary>绘制两行资源项，建议高度 46 点。由调用方处理点选、禁用与拖动。</summary>
        public static void ResourceRow(Rect area, Texture image, Color tint, string title, string detail,
            bool selected, string unavailable = null, string tooltip = null)
        {
            bool blocked = !string.IsNullOrEmpty(unavailable);
            EditorGUI.DrawRect(area, selected ? Selected : Row);
            if (selected || blocked) Stripe(area, blocked ? Warning : Accent);
            var icon = Thumbnail(area, EditorGUIUtility.pixelsPerPoint);
            EditorGUI.DrawRect(icon, Bar);
            if (image)
            {
                var prior = GUI.color;
                try { GUI.color *= tint; GUI.DrawTexture(icon, image, ScaleMode.ScaleToFit); }
                finally { GUI.color = prior; }
            }
            else Label(icon, "◇", Muted, center: true);
            area.xMin = icon.xMax + 6;
            area.height /= 2;
            Label(area, title, blocked ? Muted : Text, true, tooltip);
            area.y += area.height;
            Label(area, blocked ? unavailable : detail, blocked ? Warning : Muted);
        }
        #endregion
    }
}
