using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Game.Narrative.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Narrative.Tests
{
    /// <summary>序列/轨道模型与静态预览求值的定向测试；不启动会话、不渲染正式阅读页。</summary>
    public sealed class NarrativeStepSequenceTests
    {
        #region 内部方法
        private static void Set(NarrativeDialogueSO node, params NovelCommand[] commands)
            => typeof(NarrativeDialogueSO).GetField("_commands", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(node, new List<NovelCommand>(commands));

        private static NarrativeDialogueSO NewNode(out string folder)
        {
            folder = "Assets/Game/Module/Narrative/Tests/StepTemp_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets/Game/Module/Narrative/Tests", System.IO.Path.GetFileName(folder));
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            AssetDatabase.CreateAsset(node, folder + "/Node.asset");
            return node;
        }
        #endregion
        // --------------------------------------------------------
        #region 轨道映射
        [Test]
        public void TrackMappingCoversEveryCommandKindAndEveryTarget()
        {
            foreach (NovelCommandKind kind in Enum.GetValues(typeof(NovelCommandKind)))
            {
                Assert.IsTrue(Enum.IsDefined(typeof(NarrativeStepTrack), NarrativeStepTracks.Of(kind)), "未映射的指令类型：" + kind);
                foreach (NovelTargetKind target in Enum.GetValues(typeof(NovelTargetKind)))
                    Assert.IsTrue(Enum.IsDefined(typeof(NarrativeStepTrack), NarrativeStepTracks.Of(kind, target)),
                        "未映射的指令 / 目标组合：" + kind + " / " + target);
                Assert.IsTrue(Enum.IsDefined(typeof(NovelCommandKind), kind));
                _ = NarrativeStepTracks.Badge(kind);
            }
        }

        [Test]
        public void UnknownKindFallsIntoOtherAndKeepsRawValue()
        {
            var unknown = (NovelCommandKind)999;
            Assert.IsFalse(NarrativeStepTracks.IsKnown(unknown));
            Assert.AreEqual(NarrativeStepTrack.Other, NarrativeStepTracks.Of(unknown));
            Assert.AreEqual(NarrativeStepTrack.Other, NarrativeStepTracks.Of(unknown, NovelTargetKind.Mask));
            Assert.IsFalse(NarrativeStepTracks.IsStaticPicture(unknown));
            Assert.IsNotNull(NarrativeStepTracks.Badge(unknown));
        }

        [Test]
        public void EveryColumnHasOneLabelAndOneColorAndAppearsOnce()
        {
            var columns = NarrativeStepTracks.Columns;
            Assert.AreEqual(4, columns.Count, "界面固定四列：台词 / 立绘舞台 / 音频 / 效果逻辑；其他列按需追加。");
            CollectionAssert.AllItemsAreUnique(columns.ToArray());
            CollectionAssert.DoesNotContain(columns.ToArray(), NarrativeStepTrack.Other);
            foreach (var track in columns)
            {
                Assert.IsFalse(string.IsNullOrEmpty(NarrativeStepTracks.Label(track)));
                Assert.AreEqual(NarrativeStepTracks.Color(track).a, 1f, .001f);
            }
            Assert.AreEqual(NarrativeStepTrack.Stage, NarrativeStepTracks.Of(NovelCommandKind.Opacity, NovelTargetKind.Character));
            Assert.AreEqual(NarrativeStepTrack.Stage, NarrativeStepTracks.Of(NovelCommandKind.Opacity, NovelTargetKind.Background));
            Assert.AreEqual(NarrativeStepTrack.EffectLogic, NarrativeStepTracks.Of(NovelCommandKind.Shake, NovelTargetKind.Mask));
            Assert.AreEqual(NarrativeStepTrack.Audio, NarrativeStepTracks.Of(NovelCommandKind.BGMClimax));
            Assert.AreEqual(NarrativeStepTrack.EffectLogic, NarrativeStepTracks.Of(NovelCommandKind.CustomStep));
            Assert.AreEqual(NarrativeStepTrack.Stage, NarrativeStepTracks.Of(NovelCommandKind.Background));
            Assert.AreEqual(NarrativeStepTrack.Stage, NarrativeStepTracks.Of(NovelCommandKind.Camera));
            Assert.AreEqual(NarrativeStepTrack.Dialogue, NarrativeStepTracks.Of(NovelCommandKind.Say));
            Assert.AreEqual(NarrativeStepTrack.EffectLogic, NarrativeStepTracks.Of(NovelCommandKind.Cover));
            Assert.AreEqual(NarrativeStepTrack.Other, NarrativeStepTracks.Of((NovelCommandKind)999));
        }
        #endregion
        // --------------------------------------------------------
        #region 序列模型
        [Test]
        public void RowsFollowCommandOrderAndKeepStableIds()
        {
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            try
            {
                Set(node,
                    new NovelCommand("a", NovelCommandKind.Say, text: "一", lineId: "line-a"),
                    new NovelCommand("b", NovelCommandKind.Background, resourceKey: "room"),
                    new NovelCommand("c", NovelCommandKind.Wait, duration: 1));
                var rows = NarrativeStepSequenceModel.Build(node, null);
                CollectionAssert.AreEqual(new[] { "a", "b", "c" }, rows.Select(r => r.CommandId).ToArray());
                CollectionAssert.AreEqual(new[] { 0, 1, 2 }, rows.Select(r => r.Index).ToArray());
                Assert.AreEqual("line-a", rows[0].LineId);
                Assert.AreEqual(NarrativeStepTrack.Dialogue, rows[0].Track);
                Assert.AreEqual(NarrativeStepTrack.Stage, rows[1].Track);
                Assert.AreEqual(NarrativeStepTrack.EffectLogic, rows[2].Track);
                Assert.IsTrue(rows[0].StablePoint);
                Assert.IsFalse(rows[2].StaticPicture);
                Assert.IsNotNull(rows[2].Badge);
                Assert.IsFalse(rows[1].StablePoint);
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        [Test]
        public void ReorderOnlyChangesOrderAndUndoKeepsStableIds()
        {
            var node = NewNode(out string folder);
            try
            {
                Assert.IsTrue(NarrativeGraphModel.CanEdit(node), "定向测试需要已部署的 visual-novel 模板与可写 Assets。");
                Set(node,
                    new NovelCommand("a", NovelCommandKind.Say, text: "一", lineId: "line-a"),
                    new NovelCommand("b", NovelCommandKind.Say, text: "二", lineId: "line-b"),
                    new NovelCommand("c", NovelCommandKind.Say, text: "三", lineId: "line-c"));
                var lines = node.Commands.Select(c => c.LineId).ToArray();
                Undo.FlushUndoRecordObjects(); Undo.IncrementCurrentGroup();
                NarrativeStepSequenceModel.Move(node, 0, 2);
                CollectionAssert.AreEqual(new[] { "b", "c", "a" }, node.Commands.Select(c => c.CommandId).ToArray());
                CollectionAssert.AreEqual(new[] { "line-b", "line-c", "line-a" }, node.Commands.Select(c => c.LineId).ToArray());
                Undo.PerformUndo();
                CollectionAssert.AreEqual(new[] { "a", "b", "c" }, node.Commands.Select(c => c.CommandId).ToArray());
                CollectionAssert.AreEqual(lines, node.Commands.Select(c => c.LineId).ToArray());
            }
            finally
            {
                // 资产由 DeleteAsset 一并移除；不要在资产上 DestroyImmediate。
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void DuplicateKeepsIdsUniqueAndDeleteIsUndoable()
        {
            var node = NewNode(out string folder);
            try
            {
                Set(node, new NovelCommand("a", NovelCommandKind.Say, text: "一", lineId: "line-a"));
                NarrativeStepSequenceModel.Duplicate(node, 0);
                Assert.AreEqual(2, node.Commands.Count);
                Assert.AreNotEqual(node.Commands[0].CommandId, node.Commands[1].CommandId);
                Assert.AreNotEqual(node.Commands[0].LineId, node.Commands[1].LineId);
                Undo.PerformUndo();
                Assert.AreEqual(1, node.Commands.Count);
                Undo.PerformRedo();
                Assert.AreEqual(2, node.Commands.Count);
                NarrativeStepSequenceModel.Delete(node, 0);
                Assert.AreEqual(1, node.Commands.Count);
                Undo.PerformUndo();
                Assert.AreEqual(2, node.Commands.Count);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void RiskBeforeReportsCustomStepAndRandomOnly()
        {
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            try
            {
                Set(node,
                    new NovelCommand("say", NovelCommandKind.Say, text: "一", lineId: "l1"),
                    new NovelCommand("random", NovelCommandKind.RandomVariable, variableId: "score"),
                    new NovelCommand("say2", NovelCommandKind.Say, text: "二", lineId: "l2"),
                    new NovelCommand("step", NovelCommandKind.CustomStep, customStepId: "step-id"),
                    new NovelCommand("say3", NovelCommandKind.Say, text: "三", lineId: "l3"));
                Assert.AreEqual(NarrativeStepSeekRisk.None, NarrativeStepSequenceModel.RiskBefore(node, 0));
                Assert.AreEqual(NarrativeStepSeekRisk.None, NarrativeStepSequenceModel.RiskBefore(node, 1));
                Assert.AreEqual(NarrativeStepSeekRisk.RandomOnly, NarrativeStepSequenceModel.RiskBefore(node, 2));
                Assert.AreEqual(NarrativeStepSeekRisk.CustomStep, NarrativeStepSequenceModel.RiskBefore(node, 4));
                Assert.IsNull(NarrativeStepSequenceModel.RiskText(node, 0));
                StringAssert.Contains("随机", NarrativeStepSequenceModel.RiskText(node, 2));
                StringAssert.Contains("自定义节点", NarrativeStepSequenceModel.RiskText(node, 4));
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }
        #endregion
        // --------------------------------------------------------
        #region 静态预览求值
        [Test]
        public void PreviewAccumulatesBackgroundCharacterMotionAndText()
        {
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            try
            {
                Set(node,
                    new NovelCommand("bg", NovelCommandKind.Background, resourceKey: "room"),
                    new NovelCommand("show", NovelCommandKind.Character, resourceKey: "wan_smile", slot: NovelPortraitSlot.Left, instanceId: "wan"),
                    new NovelCommand("move", NovelCommandKind.Move, instanceId: "wan", slot: NovelPortraitSlot.Right, duration: .5f),
                    new NovelCommand("say", NovelCommandKind.Say, text: "你好", lineId: "l1", characterId: "wan"),
                    new NovelCommand("wait", NovelCommandKind.Wait, duration: 2));
                var state = NarrativeStepPreview.Evaluate(node, 3, null);
                Assert.AreEqual("room", state.BackgroundKey);
                Assert.AreEqual(1, state.Actors.Count);
                Assert.AreEqual("wan", state.Actors[0].InstanceId);
                Assert.AreEqual(NovelPortraitSlot.Right, state.Actors[0].Slot);
                Assert.AreEqual("你好", state.Text);
                Assert.IsTrue(state.Exact);
                Assert.IsNull(state.Badge);
                var wait = NarrativeStepPreview.Evaluate(node, 4, null);
                Assert.AreEqual("room", wait.BackgroundKey);
                Assert.AreEqual("你好", wait.Text);
                Assert.IsFalse(wait.Exact, "等待不能算作可静态表达的画面步骤。");
                Assert.AreEqual("等待", wait.Badge);
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        [Test]
        public void PreviewKeepsLastFrameAndWarnsOnCustomStepAndMissingActor()
        {
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            try
            {
                Set(node,
                    new NovelCommand("bg", NovelCommandKind.Background, resourceKey: "room"),
                    new NovelCommand("move", NovelCommandKind.Move, instanceId: "ghost", slot: NovelPortraitSlot.Right),
                    new NovelCommand("step", NovelCommandKind.CustomStep, customStepId: "step-id"));
                var state = NarrativeStepPreview.Evaluate(node, 2, null);
                Assert.AreEqual("room", state.BackgroundKey);
                Assert.IsTrue(string.IsNullOrEmpty(state.Text));
                Assert.IsFalse(state.Exact);
                Assert.AreEqual("自定义节点", state.Badge);
                StringAssert.Contains("自定义节点", state.Warning);
                StringAssert.Contains("ghost", state.Warning);
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        [Test]
        public void PreviewResolvesSpeakerVariableAndCalculatedInteger()
        {
            var node = ScriptableObject.CreateInstance<NarrativeDialogueSO>();
            try
            {
                Set(node,
                    new NovelCommand("name", NovelCommandKind.SetVariable, variableId: "playerName",
                        value: new NovelValue("林晚"), scope: NovelVariableScope.Global),
                    new NovelCommand("say", NovelCommandKind.Say, text: "你好", lineId: "l1",
                        speakerVariableId: "playerName", speakerVariableScope: NovelVariableScope.Global),
                    new NovelCommand("math", NovelCommandKind.CalculateVariable, variableId: "score", scope: NovelVariableScope.Chapter,
                        integerOperation: NovelIntegerOperation.Assign, integerOperand: 7));
                var state = NarrativeStepPreview.Evaluate(node, 2, null);
                Assert.AreEqual("林晚", state.Speaker);
                Assert.AreEqual(7, state.Variables["0:score"].Int);
            }
            finally { UnityEngine.Object.DestroyImmediate(node); }
        }

        [Test]
        public void CacheKeyChangesWithContentLanguageStepAndSize()
        {
            string baseline = NarrativeStepPreviewCache.BuildKey("node", 1, "3:cmd", "zh", 320);
            Assert.AreNotEqual(baseline, NarrativeStepPreviewCache.BuildKey("node", 2, "3:cmd", "zh", 320));
            Assert.AreNotEqual(baseline, NarrativeStepPreviewCache.BuildKey("node", 1, "3:cmd", "en", 320));
            Assert.AreNotEqual(baseline, NarrativeStepPreviewCache.BuildKey("node", 1, "4:cmd", "zh", 320));
            Assert.AreNotEqual(baseline, NarrativeStepPreviewCache.BuildKey("node", 1, "3:cmd", "zh", 1280));
            Assert.AreEqual(baseline, NarrativeStepPreviewCache.BuildKey("node", 1, "3:cmd", "zh", 320));
        }

        [Test]
        public void CacheEvictsOldestEntriesAndClears()
        {
            var cache = new NarrativeStepPreviewCache();
            // 缓存上限要能覆盖一个长节点的全部步骤（示例 CH01_intro 有 74 步），
            // 否则最上面的卡片会拿到已销毁的纹理而显示黑图。
            for (int i = 0; i < 600; i++) cache.Store("key-" + i, new NarrativeStepPreviewCache.Entry());
            Assert.LessOrEqual(cache.Count, 512);
            Assert.IsFalse(cache.TryGet("key-0", out _), "最早的条目应被淘汰。");
            Assert.IsTrue(cache.TryGet("key-599", out _));
            cache.Clear();
            Assert.AreEqual(0, cache.Count);
        }
        #endregion
    }
}
