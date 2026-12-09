using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Editor
{
    /// <summary>
    /// 步骤序列与放大预览的样式常量。配色沿用 NarrativeGraphWindow / NarrativeGraph.uss 的
    /// Unity 深色编辑器体系（#2D2D2D / #252526 / #333333 与既有强调色），不另造主题。
    /// </summary>
    public static class NarrativeStepSequenceStyle
    {
        #region 内部参数
        public static readonly Color Window = new(.176f, .176f, .176f);          // #2D2D2D
        public static readonly Color Panel = new(.145f, .145f, .149f);           // #252526
        public static readonly Color PanelAlt = new(.165f, .165f, .165f);
        public static readonly Color Header = new(.2f, .2f, .2f);                // #333333
        public static readonly Color RowA = new(.172f, .172f, .172f);
        public static readonly Color RowB = new(.188f, .188f, .188f);
        public static readonly Color RowSelected = new(.235f, .30f, .33f);
        public static readonly Color Divider = new(1f, 1f, 1f, .08f);
        public static readonly Color Current = new(.251f, .851f, .549f);         // #40D98C
        public static readonly Color Related = new(1f, .702f, .251f);            // #FFB340
        public static readonly Color Error = new(.88f, .36f, .32f);
        public static readonly Color Help = new(.624f, .655f, .694f);            // rgb(159, 167, 177)
        public static readonly Color ThumbBackground = new(.12f, .12f, .12f);
        public static readonly Color ThumbBorder = new(1f, 1f, 1f, .12f);
        private static GUIStyle _title, _columnHeader, _rowTitle, _rowTitleSelected, _rowSummary, _meta, _blockTitle, _blockSummary, _placeholder, _breadcrumb;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>GUIStyle 依赖 GUI.skin，只能在 OnGUI 内首次构建。</summary>
        public static void Ensure()
        {
            if (_title != null) return;
            _title = With(EditorStyles.boldLabel, 13);
            _columnHeader = With(EditorStyles.miniBoldLabel, 11);
            _rowTitle = With(EditorStyles.label, 11); _rowTitle.fontStyle = FontStyle.Bold;
            _rowTitleSelected = With(_rowTitle, 11); _rowTitleSelected.normal.textColor = Current;
            _rowSummary = With(EditorStyles.miniLabel, 10); _rowSummary.wordWrap = true;
            _meta = With(EditorStyles.miniLabel, 10); _meta.normal.textColor = Help;
            _blockTitle = With(EditorStyles.miniBoldLabel, 10); _blockTitle.normal.textColor = new Color(.92f, .93f, .94f);
            _blockSummary = With(EditorStyles.miniLabel, 10); _blockSummary.wordWrap = true; _blockSummary.normal.textColor = new Color(.85f, .86f, .87f);
            _placeholder = With(EditorStyles.miniLabel, 10); _placeholder.alignment = TextAnchor.MiddleCenter; _placeholder.normal.textColor = Help;
            _breadcrumb = With(EditorStyles.miniLabel, 11); _breadcrumb.normal.textColor = Help;
        }
        public static GUIStyle Title => _title;
        public static GUIStyle ColumnHeader => _columnHeader;
        public static GUIStyle RowTitle(bool selected) => selected ? _rowTitleSelected : _rowTitle;
        public static GUIStyle RowSummary => _rowSummary;
        public static GUIStyle Meta => _meta;
        public static GUIStyle BlockTitle => _blockTitle;
        public static GUIStyle BlockSummary => _blockSummary;
        public static GUIStyle ThumbnailPlaceholder => _placeholder;
        public static GUIStyle Breadcrumb => _breadcrumb;
        public static void Border(Rect rect, Color color, float thickness = 1f)
        {
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, thickness, rect.height), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static GUIStyle With(GUIStyle source, int size) => new(source) { fontSize = size };
        #endregion
    }
}
