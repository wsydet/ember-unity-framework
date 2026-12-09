using System;
using System.Collections.Generic;
using Game.Narrative;
using UnityEngine;

namespace Game.UI.Editor
{
    /// <summary>
    /// 预览专用的起点 seek 副本：把目标步骤之前的指令改成“静默快进”形式
    /// （时长/延迟清零、对白与等待跳过、一次性音效跳过），目标步骤及后续保持原样。
    /// 只构造临时副本，从不修改源 SO、存档或正式 <see cref="NarrativeRunner"/> 的默认起点。
    /// </summary>
    public static class NovelPlaybackSeek
    {
        #region 内部参数
        [Serializable] private sealed class Stamp
        {
            public float _duration, _delay;
            public bool _parallel;
        }

        /// <summary>一次起点裁剪的结果：副本列表、原始索引、提示与是否被前置自定义节点阻断。</summary>
        public sealed class Result
        {
            public List<NovelCommand> Commands = new();
            public int StartIndex = -1;
            public bool Trimmed;
            public bool Blocked;
            public string Notice;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static Result Trim(IReadOnlyList<NovelCommand> commands, string startCommandId)
        {
            var result = new Result();
            var source = commands ?? Array.Empty<NovelCommand>();
            if (string.IsNullOrEmpty(startCommandId)) { result.Commands.AddRange(source); return result; }
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null && source[i].CommandId == startCommandId) { result.StartIndex = i; break; }
            if (result.StartIndex < 0)
            {
                result.Commands.AddRange(source);
                result.Notice = "未找到起点步骤（可能已被删除或改名），已从节点开头播放。";
                return result;
            }
            if (result.StartIndex == 0) { result.Commands.AddRange(source); return result; }
            for (int i = 0; i < result.StartIndex; i++)
            {
                var command = source[i];
                if (command != null && command.Kind == NovelCommandKind.CustomStep)
                {
                    result.Commands.AddRange(source);
                    result.Blocked = true;
                    result.Notice = "这一步之前包含自定义节点，无法静默快进；已从节点开头播放。";
                    return result;
                }
            }
            var prefix = new List<NovelCommand>();
            bool random = false, skippedOneShot = false;
            for (int i = 0; i < result.StartIndex; i++)
            {
                var command = source[i];
                if (command == null) { result.Trimmed = true; continue; }
                switch (command.Kind)
                {
                    // 对白只表现文本，前置句没有需要保留的画面副作用。
                    case NovelCommandKind.Say:
                    case NovelCommandKind.Wait:
                    case NovelCommandKind.WaitActions:
                        result.Trimmed = true;
                        continue;
                    // 一次性声音在快进阶段不播放，避免起播瞬间叠一堆音效；BGM / 环境音保留以重建持久音频。
                    case NovelCommandKind.SFX:
                    case NovelCommandKind.Voice:
                        result.Trimmed = true; skippedOneShot = true;
                        continue;
                    case NovelCommandKind.RandomVariable:
                        random = true;
                        break;
                }
                var copy = JsonUtility.FromJson<NovelCommand>(JsonUtility.ToJson(command));
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new Stamp { _duration = 0, _delay = 0, _parallel = false }), copy);
                prefix.Add(copy);
            }
            result.Commands = prefix;
            for (int i = result.StartIndex; i < source.Count; i++) result.Commands.Add(source[i]);
            result.Trimmed = true;
            result.Notice = "已静默快进到第 " + (result.StartIndex + 1) + " 步：前置对白、等待"
                + (skippedOneShot ? "与一次性音效" : string.Empty) + "已跳过，画面与持久音频按顺序重建。";
            if (random) result.Notice += " 前置随机步骤的结果可能与正式播放不同。";
            return result;
        }
        #endregion
    }
}
