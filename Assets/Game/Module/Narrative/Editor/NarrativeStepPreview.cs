using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Editor
{
    /// <summary>静态缩略图里的一个立绘槽状态；只描述完成态，不推进动画。</summary>
    public sealed class NarrativeStepPreviewActor
    {
        #region 内部参数
        public string InstanceId;
        public NovelPortraitSlot Slot;
        public string ResourceKey;
        public string CharacterId;
        public float Opacity = 1;
        public Vector3 Scale = Vector3.one;
        public float Rotation;
        public bool Mirror;
        public int Layer;
        public float Brightness = 1;
        public NovelPositionMode PositionMode = NovelPositionMode.Named;
        public Vector2 Position;
        #endregion
    }

    /// <summary>从节点开头累积到目标步骤的静态画面状态；不含会话、音频与随机状态。</summary>
    public sealed class NarrativeStepPreviewState
    {
        #region 内部参数
        public string BackgroundKey;
        public bool BackgroundCleared;
        public readonly List<NarrativeStepPreviewActor> Actors = new();
        public float StageOpacity = 1;
        public float BackgroundOpacity = 1;
        public Vector2 CameraOffset;
        public float CameraZoom = 1;
        public bool CoverVisible;
        public Color CoverColor = Color.clear;
        public bool CoverWholeReader;
        /// <summary>已经提示过“遮罩不进入静态缩略图”，避免逐条刷警告。</summary>
        public bool CoverNoted;
        public bool DialogueVisible = true;
        public string Speaker = string.Empty;
        public string SpeakerCharacterId;
        public string Text = string.Empty;
        public NovelTextMode TextMode;
        public readonly Dictionary<string, NovelValue> Variables = new(StringComparer.Ordinal);
        /// <summary>完成态是否真的有可见画面（背景 / 立绘）。用于区分“空舞台”与“渲染失败”。</summary>
        public bool HasPicture => Actors.Count > 0 || !BackgroundCleared && !string.IsNullOrEmpty(BackgroundKey);
        /// <summary>目标步骤的完成态能否被静态画面完整表达。</summary>
        public bool Exact = true;
        public string Badge;
        public string Warning;
        #endregion
    }

    /// <summary>
    /// 逐步静态求值：只读取 SO 与配表，不启动 <see cref="NovelSession"/>、不播放音频、不执行自定义节点。
    /// 无法静态表达的步骤保留上一帧并带轨道徽标，不伪造画面。
    /// </summary>
    public static class NarrativeStepPreview
    {
        #region 外部方法
        public static NarrativeStepPreviewState Evaluate(NarrativeDialogueSO node, int targetIndex, NarrativeTableCatalog catalog)
        {
            var state = new NarrativeStepPreviewState();
            if (!node)
            {
                state.Exact = false; state.Badge = "没有节点"; state.Warning = "没有可预览的节点。";
                return state;
            }
            var commands = node.Commands;
            if (commands.Count == 0)
            {
                state.Exact = false; state.Badge = "没有步骤";
                return state;
            }
            int last = Mathf.Clamp(targetIndex, 0, commands.Count - 1);
            for (int i = 0; i <= last; i++)
            {
                var command = commands[i];
                if (command == null) { Append(state, "第 " + (i + 1) + " 步内容为空，已跳过。"); continue; }
                Apply(state, command, catalog, i);
            }
            var target = commands[last];
            if (target == null || !NarrativeStepTracks.IsStaticPicture(target.Kind))
            {
                state.Exact = false;
                var kind = target == null ? NovelCommandKind.Say : target.Kind;
                state.Badge = target == null ? "空步骤" : NarrativeStepTracks.Badge(kind);
            }
            if (target is { Kind: NovelCommandKind.Say } && target.TextBeats.Count > 0)
                Append(state, "本句有结构化文字节奏：静态预览显示整句完成态，分页与节奏请用“从这里开始播放”确认。");
            while (state.Actors.Count > 3) state.Actors.RemoveAt(state.Actors.Count - 1);
            return state;
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string VariableKey(NovelVariableScope scope, string id) => (int)scope + ":" + (id ?? string.Empty);

        private static NovelValue? Variable(NarrativeStepPreviewState state, NovelVariableScope scope, string id)
            => !string.IsNullOrEmpty(id) && state.Variables.TryGetValue(VariableKey(scope, id), out var value) ? value : null;

        private static void Append(NarrativeStepPreviewState state, string warning)
            => state.Warning = string.IsNullOrEmpty(state.Warning) ? warning : state.Warning + "\n" + warning;

        private static NarrativeStepPreviewActor Find(NarrativeStepPreviewState state, NovelCommand command)
        {
            string instance = command.InstanceId;
            if (!string.IsNullOrEmpty(instance))
            {
                foreach (var actor in state.Actors) if (actor.InstanceId == instance) return actor;
                return null;
            }
            foreach (var actor in state.Actors)
                if (string.IsNullOrEmpty(actor.InstanceId) && actor.Slot == command.Slot) return actor;
            return null;
        }

        private static NarrativeStepPreviewActor Ensure(NarrativeStepPreviewState state, NovelCommand command, NarrativeTableCatalog catalog)
        {
            var actor = Find(state, command);
            if (actor != null) return actor;
            actor = new NarrativeStepPreviewActor { InstanceId = command.InstanceId, Slot = command.Slot };
            state.Actors.Add(actor);
            string key = command.ResourceKey;
            if (!string.IsNullOrEmpty(key) && catalog != null)
                foreach (var portrait in catalog.Portraits)
                    if (portrait.Id == key) { actor.CharacterId = portrait.CharacterId; break; }
            return actor;
        }

        private static void Hide(NarrativeStepPreviewState state, NovelCommand command)
        {
            string instance = command.InstanceId;
            state.Actors.RemoveAll(actor => !string.IsNullOrEmpty(instance)
                ? actor.InstanceId == instance
                : string.IsNullOrEmpty(actor.InstanceId) && actor.Slot == command.Slot);
        }

        private static void Apply(NarrativeStepPreviewState state, NovelCommand command, NarrativeTableCatalog catalog, int index)
        {
            string at = "第 " + (index + 1) + " 步（" + NarrativeContentGUI.KindLabel(command.Kind) + "）";
            switch (command.Kind)
            {
                case NovelCommandKind.Say:
                    state.Speaker = SpeakerName(state, command, catalog);
                    state.SpeakerCharacterId = command.CharacterId;
                    state.Text = Text(command);
                    state.TextMode = command.TextMode;
                    if (command.TextBindings.Count > 0) Append(state, at + "含正文变量绑定：静态预览显示原文占位符。");
                    break;
                case NovelCommandKind.Background:
                    if (command.VisualAction == NovelVisualAction.Hide)
                    { state.BackgroundKey = null; state.BackgroundCleared = true; state.BackgroundOpacity = 1; }
                    else { state.BackgroundKey = command.ResourceKey; state.BackgroundCleared = false; }
                    if (command.VisualAction != NovelVisualAction.Hide && string.IsNullOrEmpty(command.ResourceKey))
                        Append(state, at + "没有图片资源键。");
                    break;
                case NovelCommandKind.Character:
                    if (command.VisualAction == NovelVisualAction.Hide) { Hide(state, command); break; }
                    var shown = Ensure(state, command, catalog);
                    shown.ResourceKey = command.ResourceKey;
                    shown.Slot = command.Slot;
                    shown.Opacity = 1;
                    shown.PositionMode = command.PositionMode;
                    shown.Position = command.Position;
                    if (string.IsNullOrEmpty(command.ResourceKey)) Append(state, at + "没有图片资源键。");
                    break;
                case NovelCommandKind.Move:
                {
                    var actor = Find(state, command);
                    if (actor == null) { Append(state, at + "要移动的人物实例不存在：" + command.InstanceId + "（前文没有显示）。"); break; }
                    actor.PositionMode = command.PositionMode;
                    actor.Position = command.Position;
                    if (command.PositionMode == NovelPositionMode.Named) actor.Slot = command.Slot;
                    if (command.ExitAfterMove) state.Actors.Remove(actor);
                    break;
                }
                case NovelCommandKind.Scale:
                {
                    var actor = Find(state, command);
                    if (actor == null) { Append(state, at + "要缩放的人物实例不存在：" + command.InstanceId + "。"); break; }
                    actor.Scale = new Vector3(command.Scale.x, command.Scale.y, 1);
                    break;
                }
                case NovelCommandKind.Rotate:
                {
                    var actor = Find(state, command);
                    if (actor == null) { Append(state, at + "要旋转的人物实例不存在：" + command.InstanceId + "。"); break; }
                    actor.Rotation = command.Rotation;
                    break;
                }
                case NovelCommandKind.Mirror:
                {
                    var actor = Find(state, command);
                    if (actor == null) { Append(state, at + "要镜像的人物实例不存在：" + command.InstanceId + "。"); break; }
                    actor.Mirror = command.Mirror;
                    break;
                }
                case NovelCommandKind.Layer:
                {
                    var actor = Find(state, command);
                    if (actor == null) { Append(state, at + "要调层级的人物实例不存在：" + command.InstanceId + "。"); break; }
                    actor.Layer = command.Layer;
                    break;
                }
                case NovelCommandKind.Opacity:
                    if (command.TargetKind == NovelTargetKind.Character)
                    {
                        var actor = Find(state, command);
                        if (actor == null) { Append(state, at + "要改透明度的人物实例不存在：" + command.InstanceId + "。"); break; }
                        actor.Opacity = command.Opacity;
                    }
                    else if (command.TargetKind == NovelTargetKind.Background) state.BackgroundOpacity = command.Opacity;
                    else if (command.TargetKind == NovelTargetKind.Stage) state.StageOpacity = command.Opacity;
                    break;
                case NovelCommandKind.Emphasis:
                    ApplyEmphasis(state, command);
                    break;
                case NovelCommandKind.HideAllCharacters:
                    state.Actors.Clear();
                    break;
                case NovelCommandKind.Camera:
                    state.CameraOffset = command.Position;
                    if (command.CameraZoom > 0) state.CameraZoom = command.CameraZoom;
                    break;
                case NovelCommandKind.Wipe:
                    state.BackgroundKey = command.ResourceKey;
                    state.BackgroundCleared = false;
                    if (string.IsNullOrEmpty(command.ResourceKey)) Append(state, at + "没有新背景资源键。");
                    break;
                case NovelCommandKind.Cover:
                {
                    // 全屏遮罩（尤其“从黑场淡入”）会把后面所有步骤都盖成纯黑，静态缩略图改画遮罩下的画面，
                    // 只用文字说明这一步是遮罩；否则整段序列看起来全是黑图。
                    if (!state.CoverNoted)
                    {
                        state.CoverNoted = true;
                        Append(state, "序列里含遮罩（如黑场淡入）：静态缩略图不画全屏遮罩，显示遮罩下的画面。");
                    }
                    break;
                }
                case NovelCommandKind.CrossFade:
                    if (command.TargetKind == NovelTargetKind.Character)
                    {
                        var actor = Find(state, command);
                        if (actor == null) { Append(state, at + "要淡化的人物实例不存在：" + command.InstanceId + "。"); break; }
                        actor.ResourceKey = command.ResourceKey;
                        SetCharacter(state, actor, command.ResourceKey, catalog);
                    }
                    else state.BackgroundKey = command.ResourceKey;
                    break;
                case NovelCommandKind.DialogueVisibility:
                    state.DialogueVisible = command.DialogueVisible;
                    break;
                case NovelCommandKind.SetVariable:
                    state.Variables[VariableKey(command.Scope, command.VariableId)] = command.Value;
                    break;
                case NovelCommandKind.CalculateVariable:
                    ApplyCalculate(state, command);
                    break;
                case NovelCommandKind.RandomVariable:
                    state.Variables[VariableKey(command.Scope, command.VariableId)] = new NovelValue(command.RandomMin);
                    Append(state, at + "是随机整数：静态预览取下限，起播结果可能与正式播放不同。");
                    break;
                case NovelCommandKind.CustomStep:
                    Append(state, at + "是自定义节点：静态预览不执行脚本；请用“从这里开始播放”确认。");
                    break;
                case NovelCommandKind.Wait:
                case NovelCommandKind.WaitActions:
                case NovelCommandKind.Flash:
                case NovelCommandKind.Shake:
                case NovelCommandKind.EffectPlay:
                case NovelCommandKind.EffectStop:
                case NovelCommandKind.BGM:
                case NovelCommandKind.BGMStop:
                case NovelCommandKind.BGMClimax:
                case NovelCommandKind.SFX:
                case NovelCommandKind.Voice:
                case NovelCommandKind.AmbientPlay:
                case NovelCommandKind.AmbientStop:
                case NovelCommandKind.AmbientVolume:
                    break;
                default:
                    Append(state, at + "是未知类型（原始值 " + (int)command.Kind + "）：缩略图保留上一帧。");
                    break;
            }
        }

        private static void SetCharacter(NarrativeStepPreviewState state, NarrativeStepPreviewActor actor, string key, NarrativeTableCatalog catalog)
        {
            actor.CharacterId = null;
            if (string.IsNullOrEmpty(key) || catalog == null) return;
            foreach (var portrait in catalog.Portraits)
                if (portrait.Id == key) { actor.CharacterId = portrait.CharacterId; return; }
        }

        private static void ApplyEmphasis(NarrativeStepPreviewState state, NovelCommand command)
        {
            if (command.EmphasisMode == NovelEmphasisMode.Off)
            {
                foreach (var actor in state.Actors) actor.Brightness = 1;
                return;
            }
            string target = command.EmphasisMode == NovelEmphasisMode.Manual
                ? command.InstanceId
                : state.SpeakerCharacterId;
            bool manual = command.EmphasisMode == NovelEmphasisMode.Manual;
            foreach (var actor in state.Actors)
            {
                bool match = manual ? actor.InstanceId == target : !string.IsNullOrEmpty(target) && actor.CharacterId == target;
                actor.Brightness = match || string.IsNullOrEmpty(target) ? 1 : Mathf.Clamp01(command.DimFactor);
            }
        }

        private static void ApplyCalculate(NarrativeStepPreviewState state, NovelCommand command)
        {
            string key = VariableKey(command.Scope, command.VariableId);
            int current = state.Variables.TryGetValue(key, out var value) && value.Type == NovelValueType.Int ? value.Int : 0;
            int operand = command.IntegerOperand;
            if (!string.IsNullOrEmpty(command.OperandVariableId))
            {
                var source = Variable(state, command.OperandScope, command.OperandVariableId);
                operand = source is { Type: NovelValueType.Int } ? source.Value.Int : 0;
            }
            int result = command.IntegerOperation switch
            {
                NovelIntegerOperation.Assign => operand,
                NovelIntegerOperation.Add => current + operand,
                NovelIntegerOperation.Subtract => current - operand,
                NovelIntegerOperation.Multiply => current * operand,
                NovelIntegerOperation.Divide => operand == 0 ? current : current / operand,
                NovelIntegerOperation.Modulo => operand == 0 ? current : current % operand,
                _ => current
            };
            state.Variables[key] = new NovelValue(result);
        }

        private static string SpeakerName(NarrativeStepPreviewState state, NovelCommand command, NarrativeTableCatalog catalog)
        {
            if (!string.IsNullOrEmpty(command.SpeakerVariableId))
            {
                var value = Variable(state, command.SpeakerVariableScope, command.SpeakerVariableId);
                return value is { Type: NovelValueType.String } ? value.Value.String : "{" + command.SpeakerVariableId + "}";
            }
            string fallback = string.IsNullOrEmpty(command.CharacterId) ? string.Empty
                : catalog != null && catalog.TryGetCharacter(command.CharacterId, out var character) ? character.DisplayName : command.CharacterId;
            return NovelLocalization.SpeakerName(command.CharacterId, command.SpeakerNameKey, fallback);
        }

        private static string Text(NovelCommand command)
        {
            if (!string.IsNullOrEmpty(command.TextKey) && NovelLocalization.TryGetContent(command.TextKey, out string localized)) return localized;
            return command.Text ?? string.Empty;
        }
        #endregion
    }

    /// <summary>内存缩略图缓存；不写业务 Assets，失效时销毁纹理。</summary>
    public sealed class NarrativeStepPreviewCache
    {
        #region 内部参数
        public sealed class Entry
        {
            public Texture2D Texture;
            public string Badge;
            public string Warning;
            public bool Failed;
            /// <summary>该步骤完成态是否真的有画面（背景 / 立绘 / 遮罩）；为空时缩略图会加“空舞台”提示。</summary>
            public bool HasPicture;
        }
        private const int LIMIT = 512;
        private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
        private readonly List<string> _order = new();
        public int Count => _entries.Count;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static string BuildKey(string nodeId, int contentSignature, string commandId, string language, int width)
            => (nodeId ?? string.Empty) + "|" + contentSignature + "|" + (commandId ?? string.Empty) + "|" + (language ?? string.Empty) + "|" + width;

        public bool TryGet(string key, out Entry entry) => _entries.TryGetValue(key, out entry);

        public void Store(string key, Entry entry)
        {
            if (entry == null) return;
            if (_entries.TryGetValue(key, out var previous)) Release(previous);
            _entries[key] = entry; _order.Add(key);
            while (_order.Count > LIMIT)
            {
                string oldest = _order[0]; _order.RemoveAt(0);
                if (oldest == key) continue;
                if (_entries.TryGetValue(oldest, out var stale)) { Release(stale); _entries.Remove(oldest); }
            }
        }

        public void Clear()
        {
            foreach (var entry in _entries.Values) Release(entry);
            _entries.Clear(); _order.Clear();
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static void Release(Entry entry)
        {
            if (entry?.Texture) UnityEngine.Object.DestroyImmediate(entry.Texture);
            if (entry != null) entry.Texture = null;
        }
        #endregion
    }
}
