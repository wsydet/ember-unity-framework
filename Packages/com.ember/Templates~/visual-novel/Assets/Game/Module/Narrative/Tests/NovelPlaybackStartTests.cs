using System.Collections.Generic;
using System.Linq;
using Game.Narrative;
using Game.UI.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Tests
{
    /// <summary>“从这里开始播放”的起点裁剪与停止行为；只改临时副本，不写源 SO 与正式 runner。</summary>
    public sealed partial class NovelSessionTests
    {
        #region 内部参数
        private sealed class SeekView : INovelView
        {
            public int TextLength => 10;
            public void Render(NarrativeSnapshot snapshot, NovelCommand command, string speaker, int visibleCharacters, string status) { }
            public void Visual(NovelCommand command, Sprite sprite, float progress) { }
            public void ClearVisuals() { }
        }
        #endregion
        // --------------------------------------------------------
        #region 裁剪规则
        [Test]
        public void SeekTrimSkipsDialogueWaitsAndOneShotAudioButKeepsPersistentContext()
        {
            var commands = new List<NovelCommand>
            {
                new("bg", NovelCommandKind.Background, resourceKey: "room"),
                new("say", NovelCommandKind.Say, text: "one", lineId: "l1"),
                new("bgm", NovelCommandKind.BGM, resourceKey: "theme", duration: 2f),
                new("sfx", NovelCommandKind.SFX, resourceKey: "door"),
                new("wait", NovelCommandKind.Wait, duration: 3f),
                new("fade", NovelCommandKind.Opacity, targetKind: NovelTargetKind.Stage, duration: 2f, actionId: "fade", opacity: .5f),
                new("target", NovelCommandKind.Say, text: "two", lineId: "l2"),
                new("after", NovelCommandKind.Say, text: "three", lineId: "l3")
            };
            string before = string.Concat(commands.Select(JsonUtility.ToJson));
            var result = NovelPlaybackSeek.Trim(commands, "target");
            Assert.AreEqual(6, result.StartIndex);
            Assert.IsTrue(result.Trimmed);
            Assert.IsFalse(result.Blocked);
            CollectionAssert.AreEqual(new[] { "bg", "bgm", "fade", "target", "after" },
                result.Commands.Select(c => c.CommandId).ToArray());
            Assert.AreEqual(0f, result.Commands[1].Duration, .0001f, "前置 BGM 渐变必须清零为即时。");
            Assert.AreEqual(0f, result.Commands[2].Duration, .0001f, "前置动作时长必须清零。");
            Assert.IsFalse(result.Commands[2].Parallel, "前置动作改为等待，才能在起点前全部收束。");
            Assert.AreEqual(2f, commands[2].Duration, .0001f, "源列表不能被改写。");
            Assert.AreEqual(before, string.Concat(commands.Select(JsonUtility.ToJson)));
            StringAssert.Contains("第 7 步", result.Notice);
            StringAssert.Contains("一次性音效", result.Notice);
        }

        [Test]
        public void SeekTrimRefusesToSkipPrecedingCustomStep()
        {
            var commands = new List<NovelCommand>
            {
                new("step", NovelCommandKind.CustomStep, customStepId: "mini-game"),
                new("target", NovelCommandKind.Say, text: "after", lineId: "l2")
            };
            var result = NovelPlaybackSeek.Trim(commands, "target");
            Assert.IsTrue(result.Blocked);
            Assert.IsFalse(result.Trimmed);
            CollectionAssert.AreEqual(new[] { "step", "target" }, result.Commands.Select(c => c.CommandId).ToArray());
            Assert.AreEqual("mini-game", result.Commands[0].CustomStepId);
            StringAssert.Contains("自定义节点", result.Notice);
        }

        [Test]
        public void SeekTrimReportsRandomPrefixAndKeepsWholeListForUnusableStart()
        {
            var commands = new List<NovelCommand>
            {
                new("roll", NovelCommandKind.RandomVariable, variableId: "score", randomMin: 1, randomMax: 6),
                new("target", NovelCommandKind.Say, text: "after", lineId: "l2")
            };
            var random = NovelPlaybackSeek.Trim(commands, "target");
            StringAssert.Contains("随机", random.Notice);
            Assert.AreEqual(2, random.Commands.Count);
            var missing = NovelPlaybackSeek.Trim(commands, "missing");
            Assert.AreEqual(-1, missing.StartIndex);
            Assert.IsFalse(missing.Blocked);
            Assert.AreEqual(2, missing.Commands.Count);
            StringAssert.Contains("未找到", missing.Notice);
            var first = NovelPlaybackSeek.Trim(commands, "roll");
            Assert.AreEqual(0, first.StartIndex);
            Assert.IsFalse(first.Trimmed);
            Assert.IsNull(first.Notice);
            var none = NovelPlaybackSeek.Trim(commands, null);
            Assert.IsNull(none.Notice);
            Assert.IsFalse(none.Trimmed);
            Assert.AreEqual(2, none.Commands.Count);
        }
        #endregion
        // --------------------------------------------------------
        #region 停止行为
        [Test]
        public void EditorPlaybackFromSaySkipsEarlierWaitAndStopsOnSelectedLine()
        {
            Commands(
                new NovelCommand("slow", NovelCommandKind.Wait, duration: 5f),
                new NovelCommand("first", NovelCommandKind.Say, text: "一", lineId: "l1"),
                new NovelCommand("second", NovelCommandKind.Say, text: "二", lineId: "l2"));
            using var data = new NovelPlaybackStory(ReadingTalk, _story.Entry, _story, startCommandId: "second");
            StringAssert.Contains("第 3 步", data.SeekNotice);
            using var session = new NovelSession(new NovelNewGameRequest("preview"), () => _tables, data, new ReadingAudio());
            session.AttachView(new SeekView());
            int frame = 0;
            for (; frame < 20; frame++) if (session.Snapshot.CommandId != "second") session.Tick(.01f, frame); else break;
            Assert.IsNull(session.Snapshot.Error, session.Snapshot.Error?.ToString());
            Assert.AreEqual("second", session.Snapshot.CommandId, "起点是 Say 时必须停在所选台词，且 5 秒前置等待已被跳过。");
            Assert.AreNotEqual(NarrativeState.Ended, session.Snapshot.State);
        }

        [Test]
        public void EditorPlaybackFromNonSayStepKeepsRunningToTheNextLine()
        {
            Commands(
                new NovelCommand("slow", NovelCommandKind.Wait, duration: 9f),
                new NovelCommand("target", NovelCommandKind.Wait, duration: 1f),
                new NovelCommand("line", NovelCommandKind.Say, text: "到", lineId: "l1"));
            using var data = new NovelPlaybackStory(ReadingTalk, _story.Entry, _story, startCommandId: "target");
            StringAssert.Contains("第 2 步", data.SeekNotice);
            using var session = new NovelSession(new NovelNewGameRequest("preview"), () => _tables, data, new ReadingAudio());
            session.AttachView(new SeekView());
            int frame = 0;
            for (; frame < 400; frame++)
            {
                if (session.Snapshot.CommandId == "line") break;
                session.Tick(.01f, frame);
            }
            Assert.IsNull(session.Snapshot.Error, session.Snapshot.Error?.ToString());
            Assert.AreEqual("line", session.Snapshot.CommandId, "非 Say 起点必须从该步继续执行到下一句；9 秒前置等待已被跳过。");
        }

        [Test]
        public void SeekNeverWritesTheSourceNodeAndLeavesOriginalCommands()
        {
            Commands(
                new NovelCommand("slow", NovelCommandKind.Wait, duration: 5f),
                new NovelCommand("first", NovelCommandKind.Say, text: "一", lineId: "l1"),
                new NovelCommand("second", NovelCommandKind.Say, text: "二", lineId: "l2"));
            string before = EditorJsonUtility.ToJson(ReadingTalk);
            using var data = new NovelPlaybackStory(ReadingTalk, _story.Entry, _story, startCommandId: "second");
            CollectionAssert.AreEqual(new[] { "slow", "first", "second" }, ReadingTalk.Commands.Select(c => c.CommandId).ToArray());
            Assert.AreEqual(before, EditorJsonUtility.ToJson(ReadingTalk));
            Assert.AreEqual(1, data.Dialogue.Commands.Count);
            Assert.AreEqual("second", data.Dialogue.Commands[0].CommandId);
            Assert.AreEqual(0f, data.Dialogue.Commands[0].Duration, .0001f);
        }

        [Test]
        public void FlowPlaybackIgnoresStartStepAndExplainsWhy()
        {
            Commands(new NovelCommand("line", NovelCommandKind.Say, text: "一", lineId: "l1"));
            string before = EditorJsonUtility.ToJson(ReadingTalk);
            using var data = NovelPlaybackStory.ForFlow(ReadingTalk, _story.Entry, _story, startCommandId: "line");
            Assert.IsNotNull(data.SeekNotice);
            StringAssert.Contains("流程入口", data.SeekNotice);
            // 第一版不扩大内部节点语义：起点被忽略，源节点保持原样。
            CollectionAssert.AreEqual(new[] { "line" }, ReadingTalk.Commands.Select(c => c.CommandId).ToArray());
            Assert.AreEqual(before, EditorJsonUtility.ToJson(ReadingTalk));
        }
        #endregion
    }
}
