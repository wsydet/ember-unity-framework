using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Editor
{
    /// <summary>步骤序列的轨道。列顺序与界面一致：台词 → 立绘/舞台 → 音频 → 效果/逻辑。</summary>
    public enum NarrativeStepTrack { Dialogue, Stage, Audio, EffectLogic, Other }

    /// <summary>前置步骤在试播起点前能否被确定性重放。</summary>
    public enum NarrativeStepSeekRisk { None, RandomOnly, CustomStep }

    /// <summary>轨道归属集中在这一个静态类里；新增枚举时覆盖率测试会失败提醒补映射。</summary>
    public static class NarrativeStepTracks
    {
        #region 内部参数
        private static readonly NarrativeStepTrack[] ColumnOrder =
        {
            NarrativeStepTrack.Dialogue, NarrativeStepTrack.Stage, NarrativeStepTrack.Audio, NarrativeStepTrack.EffectLogic
        };
        private static readonly string[] Labels = { "台词", "立绘 / 舞台", "音频", "效果 / 逻辑", "其他" };
        private static readonly Color[] Colors =
        {
            new(.24f, .50f, .75f), new(.30f, .62f, .48f), new(.72f, .58f, .24f), new(.52f, .52f, .58f), new(.45f, .45f, .45f)
        };
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        /// <summary>默认显示的四列；“其他”只在出现未知类型时追加。</summary>
        public static IReadOnlyList<NarrativeStepTrack> Columns => ColumnOrder;
        public static NarrativeStepTrack Other => NarrativeStepTrack.Other;
        public static string Label(NarrativeStepTrack track)
        {
            int index = (int)track;
            return index >= 0 && index < Labels.Length ? Labels[index] : "其他";
        }
        public static Color Color(NarrativeStepTrack track)
        {
            int index = (int)track;
            return index >= 0 && index < Colors.Length ? Colors[index] : Colors[Colors.Length - 1];
        }
        public static bool IsKnown(NovelCommandKind kind) => Enum.IsDefined(typeof(NovelCommandKind), kind);

        /// <summary>不带目标类型的默认归属；目标相关类型按舞台处理，行视图请用带目标的重载。</summary>
        public static NarrativeStepTrack Of(NovelCommandKind kind) => Of(kind, NovelTargetKind.Stage);

        public static NarrativeStepTrack Of(NovelCommandKind kind, NovelTargetKind target)
        {
            switch (kind)
            {
                case NovelCommandKind.Say:
                case NovelCommandKind.DialogueVisibility:
                    return NarrativeStepTrack.Dialogue;
                case NovelCommandKind.Character:
                case NovelCommandKind.Move:
                case NovelCommandKind.Scale:
                case NovelCommandKind.Rotate:
                case NovelCommandKind.Mirror:
                case NovelCommandKind.Layer:
                case NovelCommandKind.Gesture:
                case NovelCommandKind.Emphasis:
                case NovelCommandKind.HideAllCharacters:
                case NovelCommandKind.Background:
                case NovelCommandKind.Camera:
                case NovelCommandKind.Wipe:
                    return NarrativeStepTrack.Stage;
                case NovelCommandKind.Opacity:
                case NovelCommandKind.Shake:
                case NovelCommandKind.CrossFade:
                    // 目标为遮罩/粒子的透明度与震动归“效果/逻辑”，其余归舞台。
                    return target == NovelTargetKind.Mask || target == NovelTargetKind.Effect
                        ? NarrativeStepTrack.EffectLogic : NarrativeStepTrack.Stage;
                case NovelCommandKind.BGM:
                case NovelCommandKind.BGMStop:
                case NovelCommandKind.BGMClimax:
                case NovelCommandKind.SFX:
                case NovelCommandKind.Voice:
                case NovelCommandKind.AmbientPlay:
                case NovelCommandKind.AmbientStop:
                case NovelCommandKind.AmbientVolume:
                    return NarrativeStepTrack.Audio;
                case NovelCommandKind.Cover:
                case NovelCommandKind.Flash:
                case NovelCommandKind.EffectPlay:
                case NovelCommandKind.EffectStop:
                case NovelCommandKind.SetVariable:
                case NovelCommandKind.CalculateVariable:
                case NovelCommandKind.RandomVariable:
                case NovelCommandKind.Wait:
                case NovelCommandKind.WaitActions:
                case NovelCommandKind.CustomStep:
                    return NarrativeStepTrack.EffectLogic;
                default:
                    return NarrativeStepTrack.Other;
            }
        }

        /// <summary>该步骤完成后画面能否被静态缩略图完整表达。不可表达的步骤显示上一帧 + 徽标。</summary>
        public static bool IsStaticPicture(NovelCommandKind kind) => kind switch
        {
            NovelCommandKind.Say or NovelCommandKind.Background or NovelCommandKind.Character or
            NovelCommandKind.Move or NovelCommandKind.Scale or NovelCommandKind.Rotate or NovelCommandKind.Mirror or
            NovelCommandKind.Layer or NovelCommandKind.Opacity or NovelCommandKind.Emphasis or
            NovelCommandKind.HideAllCharacters or NovelCommandKind.Camera or NovelCommandKind.Wipe or
            NovelCommandKind.Cover or NovelCommandKind.CrossFade or NovelCommandKind.Shake or
            NovelCommandKind.DialogueVisibility => true,
            _ => false
        };

        /// <summary>不可静态表达步骤的徽标文字；可表达时返回 null。</summary>
        public static string Badge(NovelCommandKind kind)
        {
            if (IsStaticPicture(kind)) return null;
            return kind switch
            {
                NovelCommandKind.Wait => "等待",
                NovelCommandKind.WaitActions => "等待动作",
                NovelCommandKind.SetVariable => "变量",
                NovelCommandKind.CalculateVariable => "运算",
                NovelCommandKind.RandomVariable => "随机",
                NovelCommandKind.CustomStep => "自定义节点",
                NovelCommandKind.EffectPlay or NovelCommandKind.EffectStop => "粒子",
                NovelCommandKind.BGM or NovelCommandKind.BGMStop or NovelCommandKind.BGMClimax => "BGM",
                NovelCommandKind.SFX => "音效",
                NovelCommandKind.Voice => "配音",
                NovelCommandKind.AmbientPlay or NovelCommandKind.AmbientStop or NovelCommandKind.AmbientVolume => "环境音",
                NovelCommandKind.Flash => "闪光",
                _ => IsKnown(kind) ? "非画面" : "未知类型"
            };
        }
        #endregion
    }

    /// <summary>一行 = 一条 <see cref="NovelCommand"/>。索引与 <c>_commands</c> 一致，不复制第二套数据。</summary>
    public sealed class NarrativeStepRow
    {
        #region 内部参数
        public int Index;
        public string CommandId;
        public string LineId;
        public NovelCommandKind Kind;
        public NovelTargetKind TargetKind;
        public NarrativeStepTrack Track;
        public string KindLabel;
        public string Summary;
        public string GroupId;
        public string GroupName;
        public Color GroupColor = Color.white;
        public bool StablePoint;
        public bool StaticPicture;
        public string Badge;
        public bool HasWarning;
        public string Warning;
        public string TrackLabel => NarrativeStepTracks.Label(Track);
        public bool InGroup => !string.IsNullOrEmpty(GroupId);
        #endregion
    }

    /// <summary>序列视图的数据源与重排/复制/删除入口；只改 <c>_commands</c> 顺序，保留稳定 ID 与二级步骤分组。</summary>
    public static class NarrativeStepSequenceModel
    {
        #region 内部参数
        [Serializable] private sealed class Batch { public List<NovelCommand> _commands; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static List<NarrativeStepRow> Build(NarrativeDialogueSO node, NarrativeTableCatalog catalog)
        {
            var rows = new List<NarrativeStepRow>();
            if (!node) return rows;
            using var data = new SerializedObject(node);
            var list = data.FindProperty("_commands");
            if (list == null) return rows;
            for (int i = 0; i < list.arraySize; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                var kindProperty = item.FindPropertyRelative("_kind");
                var targetProperty = item.FindPropertyRelative("_targetKind");
                var command = i < node.Commands.Count ? node.Commands[i] : null;
                var kind = (NovelCommandKind)(kindProperty != null ? kindProperty.enumValueIndex : 0);
                var target = (NovelTargetKind)(targetProperty != null ? targetProperty.enumValueIndex : 0);
                var row = new NarrativeStepRow
                {
                    Index = i,
                    CommandId = command?.CommandId ?? item.FindPropertyRelative("_commandId")?.stringValue,
                    LineId = command?.LineId ?? item.FindPropertyRelative("_lineId")?.stringValue,
                    Kind = kind,
                    TargetKind = target,
                    Track = NarrativeStepTracks.Of(kind, target),
                    KindLabel = NarrativeContentGUI.KindLabel(kind),
                    Summary = NarrativeContentGUI.Describe(item, catalog),
                    GroupId = item.FindPropertyRelative("_stepGroupId")?.stringValue,
                    GroupName = item.FindPropertyRelative("_stepGroupName")?.stringValue,
                    GroupColor = item.FindPropertyRelative("_stepGroupColor")?.colorValue ?? Color.white,
                    StablePoint = kind == NovelCommandKind.Say,
                    StaticPicture = NarrativeStepTracks.IsStaticPicture(kind),
                    Badge = NarrativeStepTracks.Badge(kind)
                };
                rows.Add(row);
            }
            return rows;
        }

        /// <summary>只移动顺序；<c>_commandId</c>/<c>_lineId</c>/二级步骤分组原样保留。</summary>
        public static void Move(NarrativeDialogueSO node, int from, int to)
        {
            if (!NarrativeGraphModel.CanEdit(node)) throw new InvalidOperationException("当前不能编辑剧情。");
            int count = node.Commands.Count;
            if (from < 0 || from >= count || to < 0 || to >= count || from == to) throw new ArgumentOutOfRangeException(nameof(from));
            var list = node.Commands.ToList();
            var moved = list[from];
            list.RemoveAt(from);
            list.Insert(to, moved);
            Write(node, list, "调整步骤顺序");
        }

        public static void MoveBy(NarrativeDialogueSO node, int index, int delta) => Move(node, index, index + delta);

        public static void Duplicate(NarrativeDialogueSO node, int index)
        {
            if (index < 0 || index >= node.Commands.Count) throw new ArgumentOutOfRangeException(nameof(index));
            NarrativeGraphModel.AddItem(node, "_commands", index);
        }

        public static void Delete(NarrativeDialogueSO node, int index)
        {
            if (!NarrativeGraphModel.CanEdit(node)) throw new InvalidOperationException("当前不能编辑剧情。");
            using var data = new SerializedObject(node);
            var list = data.FindProperty("_commands");
            if (list == null || index < 0 || index >= list.arraySize) throw new ArgumentOutOfRangeException(nameof(index));
            list.DeleteArrayElementAtIndex(index);
            data.FindProperty("_contentRevision").intValue++;
            data.ApplyModifiedProperties();
            EditorUtility.SetDirty(node);
        }

        /// <summary>该索引之前是否存在无法确定性重放的前置步骤。</summary>
        public static NarrativeStepSeekRisk RiskBefore(NarrativeDialogueSO node, int index)
        {
            if (!node) return NarrativeStepSeekRisk.None;
            var commands = node.Commands;
            var risk = NarrativeStepSeekRisk.None;
            for (int i = 0; i < index && i < commands.Count; i++)
            {
                var command = commands[i];
                if (command == null) continue;
                if (command.Kind == NovelCommandKind.CustomStep) return NarrativeStepSeekRisk.CustomStep;
                if (command.Kind == NovelCommandKind.RandomVariable) risk = NarrativeStepSeekRisk.RandomOnly;
            }
            return risk;
        }

        public static string RiskText(NarrativeDialogueSO node, int index) => RiskBefore(node, index) switch
        {
            NarrativeStepSeekRisk.CustomStep => "这一步之前包含自定义节点，预览无法确定它留下的画面与变量；起播会回退到节点开头，静态预览只显示可确定的部分。",
            NarrativeStepSeekRisk.RandomOnly => "这一步之前包含随机整数，起播前置结果可能与正式播放不同。",
            _ => null
        };
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        // 与 NarrativeStepGroups 使用同一条写入路径：先 Undo 记录整份列表，再推进内容修订。
        private static void Write(NarrativeDialogueSO node, List<NovelCommand> commands, string undo)
        {
            if (!NarrativeGraphModel.CanEdit(node)) throw new InvalidOperationException("当前不能编辑剧情。");
            Undo.RecordObject(node, undo);
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new Batch { _commands = commands }), node);
            using var data = new SerializedObject(node);
            data.FindProperty("_contentRevision").intValue++;
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(node);
        }
        #endregion
    }
}
