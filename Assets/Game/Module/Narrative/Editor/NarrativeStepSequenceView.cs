using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Game.Narrative.Editor
{
    /// <summary>
    /// 内嵌在小说流程窗口里的步骤序列：表格网格。
    /// 第一列预览、第二列文本，其余列是操作轨道（立绘/舞台、音乐、效果/遮罩、逻辑、其他）。
    /// 白键 = 台词行，行距恒定；黑键 = 两句台词之间的操作，错位画在两行之间（不占额外行距）。
    /// 持续类操作（BGM、环境音、遮罩等）用同列色带从起止边界连起来，一眼看出范围。
    /// 全部 UIElements，无 IMGUI 重绘链；缩略图按需渲染、渲染完即停。
    /// </summary>
    public sealed class NarrativeStepSequenceView
    {
        #region 内部参数
        private const float Pitch = 74f;          // 白键行距（恒定）
        private const float HeaderHeight = 26f;
        private const float PreviewWidth = 96f;
        private const float PreviewHeight = 54f;
        private const float OpColumnWidth = 132f;
        private const float OpBoxHeight = 30f;
        private const int RenderWidth = 320;
        private const int RenderHeight = 180;
        private const int RendersPerTick = 3;
        private static readonly Color PanelColor = new(.135f, .135f, .138f);
        private static readonly Color RowColor = new(.19f, .19f, .19f);
        private static readonly Color RowAltColor = new(.175f, .175f, .175f);
        private static readonly Color HeaderColor = new(.2f, .2f, .2f);
        private static readonly Color LineColor = new(1f, 1f, 1f, .12f);
        private static readonly Color CurrentColor = new(.251f, .851f, .549f);
        private static readonly Color RelatedColor = new(1f, .702f, .251f);
        private static readonly Color HelpColor = new(.624f, .655f, .694f);

        private sealed class LineCell
        {
            public NarrativeStepRow Row;
            public VisualElement Root;
            public Image Thumbnail;
            public Label Notice;
            public Label Text;
            public Label Meta;
            public bool PreviewApplied;
        }

        private sealed class OpCell
        {
            public NarrativeStepRow Row;
            public VisualElement Band;
            public VisualElement Box;
        }

        private static readonly (NarrativeStepTrack Track, string Label)[] Tracks =
        {
            (NarrativeStepTrack.Stage, "立绘 / 舞台"),
            (NarrativeStepTrack.Audio, "音乐"),
            (NarrativeStepTrack.EffectLogic, "效果 / 遮罩"),
            (NarrativeStepTrack.Other, "逻辑 / 其他")
        };

        private readonly List<LineCell> _lines = new();
        private readonly List<OpCell> _ops = new();
        private readonly Queue<LineCell> _pending = new();
        private readonly NarrativeStepPreviewCache _cache = new();
        private readonly VisualElement _mainRows;
        private readonly Dictionary<NarrativeStepTrack, VisualElement> _bandAreas = new();
        private readonly Dictionary<NarrativeStepTrack, VisualElement> _columns = new();
        private readonly VisualElement _body;
        private readonly ScrollView _scroll;
        private readonly VisualElement _opsHost;
        private readonly Label _empty;
        private NarrativeStepPreviewStage _stage;
        private bool _stageFailed;
        private SerializedObject _content;
        private NarrativeStorySO _story;
        private NarrativeChapterSO _chapter;
        private NarrativeTableCatalog _catalog;
        private NarrativeDialogueSO _node;
        private IReadOnlyList<NarrativeError> _errors = Array.Empty<NarrativeError>();
        private int _selected;
        private bool _scheduled;
        private bool _showText = false;
        public VisualElement Root { get; }
        public string Message { get; private set; }
        public MessageType MessageType { get; private set; } = MessageType.Info;
        public IReadOnlyList<NarrativeStepRow> Rows { get; private set; } = Array.Empty<NarrativeStepRow>();
        public NarrativeDialogueSO Node => _node;
        public int SelectedIndex => _selected;
        public NarrativeStepRow SelectedRow => _selected >= 0 && _selected < Rows.Count ? Rows[_selected] : null;
        public bool ShowText => _showText;
        public Action SelectionChanged;
        /// <summary>诊断计数：网格重建次数。</summary>
        public static int BuildCount;
        #endregion
        // --------------------------------------------------------
        #region 构造
        public NarrativeStepSequenceView()
        {
            Root = new VisualElement { style = { flexGrow = 1, backgroundColor = PanelColor } };
            _scroll = new ScrollView(ScrollViewMode.Vertical) { style = { flexGrow = 1 } };
            _body = new VisualElement { style = { flexDirection = FlexDirection.Row, flexGrow = 1 } };

            var main = new VisualElement { style = { flexGrow = 1, minWidth = 380, marginRight = 4 } };
            main.Add(HeaderCell("预览 / 文本", 0));
            _mainRows = new VisualElement { style = { flexGrow = 1 } };
            main.Add(_mainRows);
            _body.Add(main);

            _opsHost = new VisualElement { style = { flexDirection = FlexDirection.Row, flexShrink = 0 } };
            foreach (var (track, label) in Tracks)
            {
                var column = new VisualElement { style = { width = OpColumnWidth, flexShrink = 0, marginRight = 2 } };
                column.Add(HeaderCell(label, OpColumnWidth));
                var area = new VisualElement { style = { flexGrow = 1, position = Position.Relative } };
                column.Add(area);
                _columns[track] = column;
                _bandAreas[track] = area;
                _opsHost.Add(column);
            }
            _body.Add(_opsHost);
            _scroll.Add(_body);
            _empty = new Label("选中一个对话段节点后，这里按台词行与操作轨道列出它的全部步骤。")
            { style = { color = HelpColor, fontSize = 11, marginLeft = 8, marginTop = 8, whiteSpace = WhiteSpace.Normal } };
            Root.Add(_scroll);
            Root.Add(_empty);
        }

        private static VisualElement HeaderCell(string text, float width)
        {
            var header = new Label(text)
            {
                style =
                {
                    height = HeaderHeight, backgroundColor = HeaderColor, color = HelpColor, fontSize = 10,
                    unityFontStyleAndWeight = FontStyle.Bold, paddingLeft = 6, unityTextAlign = TextAnchor.MiddleLeft
                }
            };
            if (width > 0) header.style.width = width;
            return header;
        }
        #endregion
        // --------------------------------------------------------
        #region 上下文与刷新
        public void SetContext(NarrativeStorySO story, NarrativeChapterSO chapter, NarrativeTableCatalog catalog, NarrativeNodeSO node)
        {
            var dialogue = node as NarrativeDialogueSO;
            bool changed = _story != story || _chapter != chapter || _catalog != catalog || _node != dialogue;
            _story = story; _chapter = chapter; _catalog = catalog; _node = dialogue;
            if (!changed) return;
            _selected = 0;
            Rebuild(clearPreviews: true);
        }

        public void RebuildRows() => Defer(() => Rebuild(clearPreviews: false));

        public void RefreshPreviews() => Defer(() =>
        {
            Rebuild(clearPreviews: true);
            Message = "已刷新步骤与预览。"; MessageType = MessageType.Info;
        });

        // UIElements 不允许在布局计算期间改动层级；能拿到面板时统一延后执行。
        private void Defer(Action action)
        {
            if (Root.panel == null) { action(); return; }
            Root.schedule.Execute(() => action());
        }

        public void SetShowText(bool show)
        {
            if (_showText == show) return;
            _showText = show;
            _cache.Clear();
            foreach (var line in _lines) line.PreviewApplied = false;
            Defer(QueueVisiblePreviews);
        }

        public void ApplyErrors(IReadOnlyList<NarrativeError> errors)
        {
            _errors = errors ?? Array.Empty<NarrativeError>();
            foreach (var row in Rows)
            {
                row.HasWarning = false; row.Warning = null;
                foreach (var error in _errors)
                    if (!string.IsNullOrEmpty(error.CommandId) && error.CommandId == row.CommandId)
                    { row.HasWarning = true; row.Warning = error.ToString(); break; }
            }
        }

        public void Select(int index)
        {
            if (index < 0 || index >= Rows.Count) return;
            _selected = index;
            Defer(UpdateSelection);
            SelectionChanged?.Invoke();
        }

        public void Dispose()
        {
            _content?.Dispose(); _content = null;
            _cache.Clear();
            _stage?.Dispose(); _stage = null;
            _pending.Clear();
        }
        #endregion
        // --------------------------------------------------------
        #region 网格
        private void Rebuild(bool clearPreviews)
        {
            if (_content != null && _content.targetObject != _node) { _content.Dispose(); _content = null; }
            if (_content == null && _node) _content = new SerializedObject(_node);
            Rows = _node ? NarrativeStepSequenceModel.Build(_node, _catalog) : Array.Empty<NarrativeStepRow>();
            if (_selected >= Rows.Count) _selected = Mathf.Max(0, Rows.Count - 1);
            if (clearPreviews) { _cache.Clear(); _stageFailed = false; }
            ApplyErrors(_errors);
            BuildGrid();
        }

        private void BuildGrid()
        {
            BuildCount++;
            _mainRows.Clear(); _lines.Clear(); _ops.Clear(); _pending.Clear();
            foreach (var area in _bandAreas.Values) area.Clear();
            bool hasNode = _node && Rows.Count > 0;
            _empty.style.display = hasNode ? DisplayStyle.None : DisplayStyle.Flex;
            _scroll.style.display = hasNode ? DisplayStyle.Flex : DisplayStyle.None;
            if (!hasNode) return;

            // 白键：台词行；黑键：两句台词之间的操作（boundary = 已出现的台词行数）。
            int boundary = 0;
            var ops = new List<(NarrativeStepRow Row, int Boundary)>();
            foreach (var row in Rows)
            {
                if (row.Kind == NovelCommandKind.Say)
                {
                    AddLine(row, boundary);
                    boundary++;
                }
                else ops.Add((row, boundary));
            }
            BuildOps(ops, Mathf.Max(1, boundary));

            // 列宽/高度随内容：没有操作类型的轨道也保留表头，避免网格跳动。
            float totalHeight = boundary * Pitch;
            foreach (var area in _bandAreas.Values) area.style.height = Mathf.Max(totalHeight, Pitch);

            UpdateSelection();
            QueueVisiblePreviews();
        }

        private void AddLine(NarrativeStepRow row, int lineIndex)
        {
            var line = new VisualElement();
            line.style.height = Pitch;
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.paddingLeft = 4;
            line.style.paddingRight = 4;
            line.style.backgroundColor = lineIndex % 2 == 0 ? RowColor : RowAltColor;
            line.style.borderBottomWidth = 1;
            line.style.borderBottomColor = LineColor;
            line.userData = row.Index;

            var thumbnail = new Image { scaleMode = ScaleMode.ScaleAndCrop };
            thumbnail.style.width = PreviewWidth; thumbnail.style.height = PreviewHeight;
            thumbnail.style.marginRight = 8; thumbnail.style.backgroundColor = new Color(.10f, .10f, .10f);
            SetBorder(thumbnail, 1, new Color(1f, 1f, 1f, .16f));
            line.Add(thumbnail);

            var notice = new Label { style = { position = Position.Absolute, left = 4, top = 20, right = 108, unityTextAlign = TextAnchor.MiddleCenter, color = HelpColor, fontSize = 10 } };
            thumbnail.Add(notice);
            var badge = new Label { style = { position = Position.Absolute, left = 4, bottom = 2, color = RelatedColor, fontSize = 10, unityFontStyleAndWeight = FontStyle.Bold } };
            thumbnail.Add(badge);

            var text = new Label(row.Summary ?? string.Empty)
            {
                style =
                {
                    flexGrow = 1, fontSize = 11, color = new Color(.9f, .91f, .92f),
                    whiteSpace = WhiteSpace.Normal, unityTextAlign = TextAnchor.MiddleLeft,
                    marginRight = 4, maxHeight = Pitch - 10
                }
            };
            line.Add(text);

            var meta = new Label(row.KindLabel + (row.HasWarning ? " · ⚠" : string.Empty))
            { style = { fontSize = 10, color = HelpColor, width = 76, unityTextAlign = TextAnchor.MiddleRight } };
            line.Add(meta);

            line.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button != 0) return;
                Select(row.Index);
                if (e.clickCount == 2 && _node) NarrativeStepPreviewWindow.Open(_node, row.Index);
                e.StopPropagation();
            });
            thumbnail.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button != 0) return;
                Select(row.Index);
                if (e.clickCount == 2 && _node) NarrativeStepPreviewWindow.Open(_node, row.Index);
                e.StopPropagation();
            });

            _mainRows.Add(line);
            _lines.Add(new LineCell { Row = row, Root = line, Thumbnail = thumbnail, Notice = notice, Text = text, Meta = meta });
        }

        private void BuildOps(List<(NarrativeStepRow Row, int Boundary)> ops, int lineCount)
        {
            if (ops.Count == 0) return;
            var byTrack = new Dictionary<NarrativeStepTrack, List<(NarrativeStepRow Row, int Boundary)>>();
            foreach (var op in ops)
            {
                var track = ColumnOf(op.Row.Track);
                if (!byTrack.TryGetValue(track, out var list)) byTrack[track] = list = new List<(NarrativeStepRow, int)>();
                list.Add(op);
            }
            float totalHeight = lineCount * Pitch;
            foreach (var pair in byTrack)
            {
                if (!_bandAreas.TryGetValue(pair.Key, out var area)) continue;
                area.style.height = totalHeight;
                var list = pair.Value.OrderBy(o => o.Boundary).ToList();
                for (int i = 0; i < list.Count; i++)
                {
                    var (row, boundary) = list[i];
                    int next = i + 1 < list.Count ? list[i + 1].Boundary : lineCount;
                    int span = IsPersistent(row.Kind) ? Mathf.Max(1, next - boundary) : 0;
                    AddOp(area, row, boundary, span, totalHeight);
                }
            }
        }

        private static NarrativeStepTrack ColumnOf(NarrativeStepTrack track)
            => track == NarrativeStepTrack.Dialogue ? NarrativeStepTrack.EffectLogic : track;

        /// <summary>持续类操作：用色带从本次边界连到下一次同列操作（没有下一次就连到结尾）。</summary>
        private static bool IsPersistent(NovelCommandKind kind) => kind switch
        {
            NovelCommandKind.BGM or NovelCommandKind.BGMStop or NovelCommandKind.BGMClimax or
            NovelCommandKind.AmbientPlay or NovelCommandKind.AmbientStop or NovelCommandKind.AmbientVolume or
            NovelCommandKind.Cover or NovelCommandKind.DialogueVisibility => true,
            _ => false
        };

        private void AddOp(VisualElement area, NarrativeStepRow row, int boundary, int span, float totalHeight)
        {
            var color = NarrativeStepTracks.Color(row.Track);
            float maxY = Mathf.Max(0f, totalHeight - OpBoxHeight);
            // 黑键：错位落在两条台词行之间（不占额外行距）。
            float y = Mathf.Clamp(boundary * Pitch - OpBoxHeight / 2f, 0f, maxY);
            float bandHeight = span > 0 ? span * Pitch + OpBoxHeight / 2f : OpBoxHeight;

            // 色带：持续类操作从本次边界连到下一次同列操作，一眼看出范围。
            var band = new VisualElement();
            band.style.position = Position.Absolute;
            band.style.left = 2; band.style.right = 2;
            band.style.top = y;
            band.style.height = bandHeight;
            band.style.backgroundColor = new Color(color.r, color.g, color.b, span > 0 ? .22f : .0f);
            band.style.borderTopLeftRadius = band.style.borderTopRightRadius = 4;
            band.style.borderBottomLeftRadius = band.style.borderBottomRightRadius = 4;
            area.Add(band);

            // 操作节点：和流程画布的节点一样，小框 + 类型色标题条 + 摘要。
            var box = new VisualElement();
            box.style.position = Position.Absolute;
            box.style.left = 5; box.style.right = 5;
            box.style.top = y;
            box.style.height = OpBoxHeight;
            box.style.backgroundColor = new Color(.165f, .165f, .17f);
            box.style.borderTopLeftRadius = box.style.borderTopRightRadius = 3;
            box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 3;
            SetBorder(box, 1, new Color(1f, 1f, 1f, .14f));

            var title = new Label(row.KindLabel)
            {
                style =
                {
                    height = 15, fontSize = 9, color = Color.white, unityFontStyleAndWeight = FontStyle.Bold,
                    backgroundColor = new Color(color.r * .85f, color.g * .85f, color.b * .85f),
                    paddingLeft = 4, unityTextAlign = TextAnchor.MiddleLeft,
                    borderTopLeftRadius = 3, borderTopRightRadius = 3, whiteSpace = WhiteSpace.NoWrap
                }
            };
            box.Add(title);

            var summary = new Label(Short(row.Summary, 20))
            {
                style =
                {
                    height = 13, fontSize = 9, color = HelpColor, paddingLeft = 4,
                    unityTextAlign = TextAnchor.MiddleLeft, whiteSpace = WhiteSpace.NoWrap
                }
            };
            box.Add(summary);
            box.tooltip = row.KindLabel + "\n" + row.Summary;
            box.userData = row.Index;
            box.RegisterCallback<MouseDownEvent>(e =>
            {
                if (e.button != 0) return;
                Select(row.Index);
                if (e.clickCount == 2 && _node) NarrativeStepPreviewWindow.Open(_node, row.Index);
                e.StopPropagation();
            });
            area.Add(box);

            _ops.Add(new OpCell { Row = row, Band = band, Box = box });
        }

        private static string Short(string text, int length)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string single = text.Replace('\n', ' ');
            return single.Length <= length ? single : single.Substring(0, length) + "…";
        }

        private void UpdateSelection()
        {
            foreach (var line in _lines)
            {
                bool selected = line.Row.Index == _selected;
                line.Root.style.borderLeftWidth = selected ? 3 : 0;
                line.Root.style.borderLeftColor = CurrentColor;
                line.Root.style.backgroundColor = selected ? new Color(.24f, .30f, .33f)
                    : (line.Row.Index % 2 == 0 ? RowColor : RowAltColor);
                SetBorder(line.Thumbnail, selected ? 2 : 1, selected ? CurrentColor : new Color(1f, 1f, 1f, .16f));
            }
            foreach (var op in _ops)
            {
                bool selected = op.Row.Index == _selected;
                SetBorder(op.Box, selected ? 2 : 1, selected ? CurrentColor : new Color(1f, 1f, 1f, .14f));
            }
        }

        private static void SetBorder(VisualElement element, float width, Color color)
        {
            element.style.borderLeftWidth = element.style.borderRightWidth = element.style.borderTopWidth = element.style.borderBottomWidth = width;
            element.style.borderLeftColor = element.style.borderRightColor = element.style.borderTopColor = element.style.borderBottomColor = color;
        }
        #endregion
        // --------------------------------------------------------
        #region 缩略图
        private void QueueVisiblePreviews()
        {
            foreach (var line in _lines)
            {
                if (line.PreviewApplied) continue;
                if (TryApplyCached(line)) continue;
                _pending.Enqueue(line);
            }
            Schedule();
        }

        private void Schedule()
        {
            if (_scheduled || _pending.Count == 0) return;
            _scheduled = true;
            Root.schedule.Execute(ProcessQueue);
        }

        private void ProcessQueue()
        {
            _scheduled = false;
            int budget = RendersPerTick;
            while (budget-- > 0 && _pending.Count > 0)
            {
                var line = _pending.Dequeue();
                if (line.PreviewApplied) continue;
                TryRender(line);
            }
            if (_pending.Count > 0) { _scheduled = true; Root.schedule.Execute(ProcessQueue); }
        }

        private bool TryApplyCached(LineCell line)
        {
            if (!_cache.TryGet(Key(line.Row), out var entry)) return false;
            ApplyPreview(line, entry);
            return true;
        }

        private string Key(NarrativeStepRow row)
            => NarrativeStepPreviewCache.BuildKey(_node.NodeId, _node.ContentRevision,
                row.Index + ":" + (row.CommandId ?? string.Empty) + ":" + (_showText ? "t" : "p"),
                NovelLocalization.Localizer?.CurrentLanguage ?? string.Empty, RenderWidth);

        private void TryRender(LineCell line)
        {
            var entry = new NarrativeStepPreviewCache.Entry();
            try
            {
                if (_stage == null && !_stageFailed) _stage = new NarrativeStepPreviewStage();
                if (_stage == null) { entry.Failed = true; entry.Warning = "无法创建静态预览舞台。"; }
                else
                {
                    var state = NarrativeStepPreview.Evaluate(_node, line.Row.Index, _catalog);
                    entry.Badge = string.IsNullOrEmpty(state.Badge) ? line.Row.Badge : state.Badge;
                    entry.Warning = state.Warning;
                    entry.HasPicture = state.HasPicture;
                    entry.Texture = _stage.Render(state, _catalog, RenderWidth, RenderHeight, _showText);
                    entry.Failed = entry.Texture == null;
                }
            }
            catch (Exception exception)
            {
                _stageFailed = true;
                entry.Failed = true; entry.Warning = exception.Message;
            }
            _cache.Store(Key(line.Row), entry);
            ApplyPreview(line, entry);
        }

        private void ApplyPreview(LineCell line, NarrativeStepPreviewCache.Entry entry)
        {
            line.PreviewApplied = true;
            if (entry?.Texture)
            {
                line.Thumbnail.image = entry.Texture;
                line.Thumbnail.scaleMode = ScaleMode.ScaleAndCrop;
                line.Notice.text = entry.HasPicture ? string.Empty : "空舞台";
            }
            else line.Notice.text = entry?.Failed == true ? "无法渲染" : "无预览";
        }
        #endregion
        // --------------------------------------------------------
        #region 右栏详情
        public void DrawSidebar()
        {
            NarrativeStepSequenceStyle.Ensure();
            if (_node == null)
            {
                EditorGUILayout.HelpBox("在图编辑器选中对话段后进入步骤序列。", MessageType.None);
                return;
            }
            if (!string.IsNullOrEmpty(Message)) EditorGUILayout.HelpBox(Message, MessageType);
            var row = SelectedRow;
            if (row == null)
            {
                EditorGUILayout.HelpBox("该节点没有段内步骤。", MessageType.None);
                return;
            }
            EditorGUILayout.LabelField((row.Index + 1) + " / " + Rows.Count + " · " + row.TrackLabel, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(row.KindLabel, EditorStyles.miniBoldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("指令 ID", row.CommandId ?? string.Empty);
                if (row.StablePoint) EditorGUILayout.TextField("台词 ID", row.LineId ?? string.Empty);
            }
            if (row.InGroup) EditorGUILayout.LabelField("二级步骤", row.GroupName, EditorStyles.miniLabel);
            string risk = NarrativeStepSequenceModel.RiskText(_node, row.Index);
            if (!string.IsNullOrEmpty(risk)) EditorGUILayout.HelpBox(risk, MessageType.Warning);
            if (!string.IsNullOrEmpty(row.Warning)) EditorGUILayout.HelpBox(row.Warning, MessageType.Error);
            Sirenix.Utilities.Editor.SirenixEditorGUI.Title("步骤参数", "与原列表编辑器同一份字段与校验", TextAlignment.Left, true);
            EditorGUI.BeginChangeCheck();
            NarrativeContentGUI.DrawStepDetail(_content, _node, _catalog, row.Index);
            if (EditorGUI.EndChangeCheck()) RebuildRows();
            GUILayout.Space(8f);
            bool editable = NarrativeGraphModel.CanEdit(_node);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!editable || row.Index == 0))
                    if (GUILayout.Button("上移")) { Apply(() => NarrativeStepSequenceModel.Move(_node, row.Index, row.Index - 1), row.Index - 1, "已调整步骤顺序。"); return; }
                using (new EditorGUI.DisabledScope(!editable || row.Index >= Rows.Count - 1))
                    if (GUILayout.Button("下移")) { Apply(() => NarrativeStepSequenceModel.Move(_node, row.Index, row.Index + 1), row.Index + 1, "已调整步骤顺序。"); return; }
                using (new EditorGUI.DisabledScope(!editable))
                    if (GUILayout.Button("复制")) { Apply(() => NarrativeStepSequenceModel.Duplicate(_node, row.Index), row.Index, "已复制步骤。"); return; }
                using (new EditorGUI.DisabledScope(!editable))
                    if (GUILayout.Button("删除"))
                    {
                        if (EditorUtility.DisplayDialog("删除步骤", "删除第 " + (row.Index + 1) + " 步？可以撤销，稳定 ID 与其他步骤不变。", "删除", "取消"))
                        { Apply(() => NarrativeStepSequenceModel.Delete(_node, row.Index), Mathf.Max(0, row.Index - 1), "已删除步骤。"); return; }
                    }
            }
            if (GUILayout.Button("放大预览")) NarrativeStepPreviewWindow.Open(_node, row.Index);
            if (!editable)
                EditorGUILayout.HelpBox(EditorApplication.isPlayingOrWillChangePlaymode
                    ? "Play Mode 下只读：可以浏览、预览与试播，不能改字段或调整顺序。"
                    : "当前项目 / 模板只能只读浏览：不能改字段或调整顺序。", MessageType.None);
        }

        private void Apply(Action action, int select, string message)
        {
            try
            {
                action();
                Message = message; MessageType = MessageType.Info;
                Defer(() =>
                {
                    Rebuild(clearPreviews: false);
                    _selected = Mathf.Clamp(select, 0, Mathf.Max(0, Rows.Count - 1));
                    UpdateSelection();
                    QueueVisiblePreviews();
                });
            }
            catch (Exception exception) { Message = exception.Message; MessageType = MessageType.Error; }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部动作
        public void PlaySelected()
        {
            var row = SelectedRow;
            if (row == null || !_node) return;
            var risk = NarrativeStepSequenceModel.RiskBefore(_node, row.Index);
            string start = row.CommandId;
            if (risk == NarrativeStepSeekRisk.CustomStep)
            {
                bool fromStart = EditorUtility.DisplayDialog("无法从该步骤精确起播",
                    "这一步之前包含自定义节点，静态预览与试播都无法确定它留下的画面和变量。\n\n可以从节点开头播放，或取消后改用“放大预览”查看可确定部分。",
                    "从节点开头播放", "取消");
                if (!fromStart) { Message = "已取消：前置自定义节点无法静默快进。"; MessageType = MessageType.Warning; return; }
                start = null;
            }
            Message = string.IsNullOrEmpty(start) ? "已从节点开头播放。"
                : risk == NarrativeStepSeekRisk.RandomOnly
                    ? "已从第 " + (row.Index + 1) + " 步起播；前置随机步骤的结果可能与正式播放不同。"
                    : "已从第 " + (row.Index + 1) + " 步起播（前置步骤静默快进）。";
            MessageType = MessageType.Info;
            Game.UI.Editor.NovelNodePlaybackWindow.Play(_node, _chapter, _story, LocatePlaybackError, false, start);
        }

        private void LocatePlaybackError(NarrativeError error)
        {
            if (error == null) return;
            if (!string.IsNullOrEmpty(error.CommandId))
                for (int i = 0; i < Rows.Count; i++)
                    if (Rows[i].CommandId == error.CommandId) { _selected = i; UpdateSelection(); break; }
            Message = "试播错误：" + error; MessageType = MessageType.Error;
        }
        #endregion
    }
}
