using System;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Editor
{
    /// <summary>
    /// 双击缩略图的放大预览：按可用区域等比显示 16:9 静态完成态。
    /// 不启动播放、不写资产、不改变步骤序列的选中项。
    /// </summary>
    public sealed class NarrativeStepPreviewWindow : EditorWindow
    {
        #region 编辑器面板参数
        [SerializeField] private NarrativeNodeSO _node;
        [SerializeField] private int _index;
        #endregion
        // --------------------------------------------------------
        #region 内部参数
        private const int RenderWidth = 1280, RenderHeight = 720;
        private NarrativeStepPreviewStage _stage;
        private Texture2D _texture;
        private string _kindLabel = string.Empty;
        private string _summary = string.Empty;
        private string _warning;
        private string _message;
        private bool _failed, _summaryLoaded;
        private int _rendered = -1;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void OnEnable()
        {
            titleContent = new GUIContent("步骤画面预览");
            minSize = new Vector2(480, 320);
            wantsMouseMove = false;
        }

        private void OnDisable()
        {
            ReleaseTexture();
            _stage?.Dispose(); _stage = null;
        }

        private void ReleaseTexture()
        {
            if (_texture) DestroyImmediate(_texture);
            _texture = null;
        }

        private void LoadSummary()
        {
            if (_summaryLoaded) return;
            _summaryLoaded = true;
            if (_node is not NarrativeDialogueSO dialogue) return;
            var catalog = NarrativeStepPreviewTables.Load();
            var rows = NarrativeStepSequenceModel.Build(dialogue, catalog);
            if (_index < 0 || _index >= rows.Count) return;
            _kindLabel = rows[_index].KindLabel;
            _summary = rows[_index].Summary ?? string.Empty;
        }

        private void Render()
        {
            if (_node is not NarrativeDialogueSO dialogue) { _failed = true; _message = "该节点没有段内步骤。"; return; }
            if (_rendered == _index && _texture) return;
            if (_rendered == _index && _failed) return;
            _rendered = _index;
            try
            {
                if (_stage == null) _stage = new NarrativeStepPreviewStage();
                var catalog = NarrativeStepPreviewTables.Load();
                var state = NarrativeStepPreview.Evaluate(dialogue, _index, catalog);
                _warning = state.Warning;
                ReleaseTexture();
                _texture = _stage.Render(state, catalog, RenderWidth, RenderHeight, false);
                _failed = _texture == null;
                _message = _failed ? "渲染返回空纹理，缩略图可能仍可用。" : null;
            }
            catch (Exception exception)
            {
                _failed = true; _message = exception.Message;
            }
            Repaint();
        }

        private void OnGUI()
        {
            NarrativeStepSequenceStyle.Ensure();
            if (!NarrativeEditorAvailability.Visible) { Close(); return; }
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            { Event.current.Use(); Close(); return; }
            EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), NarrativeStepSequenceStyle.Window);
            LoadSummary();
            DrawHeader();
            DrawImage();
            DrawFooter();
        }

        private void DrawHeader()
        {
            var header = new Rect(0, 0, position.width, 52f);
            EditorGUI.DrawRect(header, NarrativeStepSequenceStyle.Header);
            string title = _node ? _node.name : "未选择节点";
            GUI.Label(new Rect(12f, 6f, position.width - 24f, 20f), title + " · 第 " + (_index + 1) + " 步 · " + _kindLabel, NarrativeStepSequenceStyle.Title);
            GUI.Label(new Rect(12f, 28f, position.width - 24f, 20f), _summary, NarrativeStepSequenceStyle.Breadcrumb);
        }

        private void DrawImage()
        {
            var area = new Rect(12f, 60f, Mathf.Max(32f, position.width - 24f), Mathf.Max(18f, position.height - 128f));
            float unit = Mathf.Min(area.width / 16f, area.height / 9f);
            var image = new Rect(area.center.x - unit * 8f, area.center.y - unit * 4.5f, unit * 16f, unit * 9f);
            EditorGUI.DrawRect(image, NarrativeStepSequenceStyle.ThumbBackground);
            if (_texture) GUI.DrawTexture(image, _texture, ScaleMode.ScaleToFit, false);
            else if (_failed) GUI.Label(image, "无法渲染：" + (_message ?? "未知原因"), NarrativeStepSequenceStyle.ThumbnailPlaceholder);
            else
            {
                GUI.Label(image, "渲染中…", NarrativeStepSequenceStyle.ThumbnailPlaceholder);
                if (Event.current.type == EventType.Repaint) Render();
            }
            NarrativeStepSequenceStyle.Border(image, NarrativeStepSequenceStyle.Current);
            if (!string.IsNullOrEmpty(_warning))
            {
                GUI.Label(new Rect(12f, area.yMax + 4f, area.width, 32f), _warning, NarrativeStepSequenceStyle.RowSummary);
            }
        }

        private void DrawFooter()
        {
            float y = position.height - 46f;
            if (GUI.Button(new Rect(12f, y, 96f, 22f), "重新渲染")) { ReleaseTexture(); _rendered = -1; _failed = false; Render(); }
            if (GUI.Button(new Rect(116f, y, 104f, 22f), "关闭 (Esc)")) Close();
            GUI.Label(new Rect(232f, y + 3f, Mathf.Max(0f, position.width - 248f), 18f),
                "静态完成态 · 不启动播放、不写资产、不改变步骤选择", NarrativeStepSequenceStyle.Meta);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void Open(NarrativeDialogueSO node, int index)
        {
            if (!NarrativeEditorAvailability.Visible) return;
            var window = GetWindow<NarrativeStepPreviewWindow>();
            window.SetTarget(node, index);
            window.Show(); window.Focus(); window.Repaint();
        }

        public void SetTarget(NarrativeDialogueSO node, int index)
        {
            bool changed = _node != node || _index != index;
            _node = node; _index = index;
            if (!changed) return;
            ReleaseTexture();
            _rendered = -1; _failed = false; _summaryLoaded = false;
            _warning = null; _message = null; _summary = string.Empty; _kindLabel = string.Empty;
        }
        #endregion
    }
}
