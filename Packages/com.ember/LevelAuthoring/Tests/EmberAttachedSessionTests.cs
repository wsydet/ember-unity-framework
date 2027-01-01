using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Trial = Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberAttachedSessionTests
    {
        #region 内部方法
        private static string Id() => Guid.NewGuid().ToString("N");

        private static T WithExtensions<T>(Func<T> run)
        {
            string path = EmberExtensionProject.ConfigurationPath;
            byte[] before = File.Exists(path) ? File.ReadAllBytes(path) : null;
            try
            {
                using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,
                    EmberExtensionProject.LevelTrial);
                return run();
            }
            finally
            {
                Assert.AreEqual(before != null, File.Exists(path));
                if (before != null) CollectionAssert.AreEqual(before, File.ReadAllBytes(path));
            }
        }

        // PrepareRoom 会清除手势、放置和错误信息，已有交互或待恢复现场时拒绝借用。
        private static void RequireIdle(EmberWorkbenchSession workspace, EmberLevelWorkbench[] originals)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            object State(string name) => typeof(EmberWorkbenchSession).GetField(name, flags).GetValue(workspace);
            Assert.IsTrue((bool)typeof(EmberWorkbenchSession).GetProperty("CanSnapshot", flags).GetValue(workspace));
            Assert.IsNull(State("_scope"));
            Assert.IsNull(State("_reload"));
            Assert.IsNull(State("_sample"));
            Assert.Zero(((System.Collections.IDictionary)State("_rooms")).Count);
            var registered = (System.Collections.IDictionary)State("_windows");
            Assert.AreEqual(originals.Count(p => p.Binding != null), registered.Count);
            foreach (var panel in originals)
            {
                Assert.AreSame(panel.Binding, registered[panel]);
                object Field(string name) => typeof(EmberLevelWorkbench).GetField(name, flags).GetValue(panel);
                Assert.IsNull(Field("_stroke"));
                Assert.IsNull(Field("_blocked"));
                Assert.IsFalse((bool)Field("_placing"));
                Assert.IsFalse((bool)Field("_viewDrag"));
                Assert.AreEqual(KeyCode.None, typeof(EmberDisplayKey).GetField("_held", flags).GetValue(Field("_displayKey")));
            }
        }

        private sealed class Source : EmberWorkbenchSample, IEmberWorkspaceObserver
        {
            internal readonly RoomKey A, B;
            internal readonly string SlotA = EmberAttachedSessionTests.Id(), SlotB = EmberAttachedSessionTests.Id();
            internal int Reads;
            internal int BoundPanels;
            internal bool Tracking;

            public void Changed(EmberWorkspaceContext context, EmberWorkspaceEvent change,
                EmberWorkspaceAction? action, EmberWorkspaceResult result)
            {
                if (change is EmberWorkspaceEvent.Bound or EmberWorkspaceEvent.Rebound)
                {
                    BoundPanels++;
                    Tracking = context.PlayerFeet.HasValue;
                }
                if (change is EmberWorkspaceEvent.Unbound or EmberWorkspaceEvent.Destroyed) BoundPanels--;
            }

            internal Source() : base("-" + EmberAttachedSessionTests.Id())
            {
                A = Rooms[0].key;
                B = Rooms[1].key;
                EmberLevelAdapters.Register(this, "", () => true);
            }

            public override SourceSnapshot Read(RoomKey key)
            {
                Reads++;
                return base.Read(key);
            }

            public override EmberCanvasStyle Style(RoomKey key, Part part, Shape shape) =>
                part.id == "提示" && !shape.visual
                    ? new EmberCanvasStyle { role = EmberCanvasRole.Hazard, tint = Color.red, gameplay = true }
                    : base.Style(key, part, shape);
        }

        // 一个游戏实例提供所有房间的当前状态，接线释放时只回收本次编辑资源。
        private sealed class Game
        {
            internal Camera Camera;
            internal object Room, Player = new();
        }

        private sealed class Link : EmberSampleWorld, IEmberAttachedGameWorld
        {
            private readonly Game _game;
            private readonly RoomKey _key;
            internal int Releases, Checks;
            internal bool White, ReplacePlayer;
            internal float Width;

            internal Link(Game game, RoomKey key, object instance)
            {
                _game = game;
                _key = key;
                RoomInstance = instance;
            }

            Camera IEmberMakingWorld.Camera => _game.Camera;
            public override IEmberMakingStore Store { get; } = new EmberWorkbenchSample.MemoryStore(Id());
            public object RoomInstance { get; }
            public object Player => _game.Player;
            public Vector2 PlayerFeet => new(3, 4);
            public override bool Current(string id, RoomKey key) =>
                Releases == 0 && id == Store.RequestId && Codec.Equal(_key, key) &&
                ReferenceEquals(_game.Room, RoomInstance) && Player != null;
            public override void Display(Scope scope, bool white) => White = white;
            public override void Verify(Document document)
            {
                Checks++;
                Width = document.size.x;
                if (ReplacePlayer) _game.Player = new object();
            }
            void IDisposable.Dispose() => Releases++;
        }

        private static string RunWithPanels(EmberLevelWorkbench[] originals)
        {
            using var source = new Source();
            var workspace = EmberWorkbenchSession.Shared;
            bool temporary = originals.All(p => p.Binding == null);
            if (!temporary) Assert.IsTrue(originals.All(workspace.Attached), "原三窗绑定不完整或已失效");
            var panels = temporary ? new EmberLevelWorkbench[3] : originals;
            var camera = new GameObject("Attached sample camera") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var game = new Game { Camera = camera.AddComponent<Camera>() };
                if (temporary)
                {
                    panels[0] = ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
                    panels[1] = ScriptableObject.CreateInstance<EmberLevelWorldWindow>();
                    panels[2] = ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
                }
                var bindings = panels.Select(p => p.Binding).ToArray();
                EmberWorkspaceTiming.Start(2048);
                EmberWorkspaceTiming.Sample[] samples;
                try
                {
                    RunRoute(source, game);
                    CollectionAssert.AreEqual(bindings, panels.Select(p => p.Binding).ToArray());
                    Assert.IsTrue(bindings.All(b => b.Active));
                }
                finally { samples = EmberWorkspaceTiming.Stop(); }
                return (temporary ? "temporary panels" : "original panels") + "\n" + Timings(samples);
            }
            finally
            {
                if (temporary)
                    foreach (var panel in panels)
                        if (panel) UnityEngine.Object.DestroyImmediate(panel);
                UnityEngine.Object.DestroyImmediate(camera);
                if (!Trial.Active && workspace.Room == null) workspace.Close();
            }
        }

        private static void RunRoute(Source source, Game game)
        {
            var workspace = EmberWorkbenchSession.Shared;
            using var observer = EmberWorkspace.Register(source, "sample", source);
            using var session = Trial.BeginGame(Id());
            var a = session.Prepare(source.A, source.SlotA, new object(), 1, () => "v1");
            Link link = null;

            EmberMakingSession Enter(EmberPreparedRoom target, float width)
            {
                var previous = link;
                game.Room = target.RoomInstance;
                link = new Link(game, target.Key, game.Room);
                int reads = source.Reads;
                var owner = session.Activate(target, link);
                Assert.AreEqual(reads, source.Reads, "已预备的房间在切换时重复读取来源");
                Assert.AreSame(target, session.Current);
                Assert.AreSame(owner.Canvas, workspace.Room);
                Assert.AreEqual(target.Slot, owner.Canvas.Session.Slot);
                Assert.AreEqual(width, link.Width);
                Assert.AreEqual(3, source.BoundPanels);
                Assert.IsTrue(source.Tracking);
                Assert.IsTrue(owner.PlayerAvailable);
                if (previous != null)
                {
                    Assert.AreEqual(1, previous.Releases);
                    Assert.IsFalse(previous.Store.IsIsolated);
                    Assert.IsTrue(session.White && link.White && owner.Canvas.White);
                }
                return owner;
            }

            var first = Enter(a, 32);
            using (first.Host()) first.Canvas.SetWhite(true);
            var b = session.Prepare(source.B, source.SlotB, new object(), 1, () => "v1");
            Assert.AreSame(first.Canvas, workspace.Room);
            Assert.AreSame(a, session.Current);
            Assert.AreEqual(0, link.Releases);
            long generation = first.PlayerGeneration;
            game.Player = null;
            Assert.IsTrue(session.Suspend(first, generation));
            Assert.IsFalse(first.PlayerAvailable);
            Assert.AreEqual(3, source.BoundPanels);
            Assert.IsFalse(source.Tracking);
            Assert.Throws<InvalidOperationException>(() => first.ToggleEdit());
            Assert.IsTrue(link.White && session.White);
            Assert.AreSame(first.Canvas, workspace.Room);
            game.Player = new object();
            Assert.IsTrue(session.Resume(first, first.PlayerGeneration));
            Assert.IsTrue(first.PlayerAvailable);
            Assert.IsTrue(source.Tracking);
            Assert.IsFalse(session.Suspend(first, generation));
            first.ToggleEdit();
            Assert.AreEqual(EmberMakingPhase.Editing, first.Phase);
            game.Player = null;
            Assert.IsTrue(session.Suspend(first));
            Assert.AreNotEqual(EmberMakingPhase.Editing, first.Phase);
            game.Player = new object();
            Enter(b, 19);
            Assert.IsFalse(session.Resume(first));
            Enter(a, 32);
            Enter(b, 19);
            Assert.IsTrue(session.Release(a));
            var replacement = session.Prepare(source.A, source.SlotA, new object(), 2, () => "v1");
            var final = Enter(replacement, 32);
            var late = new Link(game, a.Key, a.RoomInstance);
            Assert.Throws<InvalidOperationException>(() => session.Activate(a, late));
            Assert.AreEqual(1, late.Releases);
            Assert.IsFalse(session.Release(a));
            Assert.AreSame(replacement, session.Current);
            using (final.Host()) final.Canvas.SetWhite(false);
            Assert.IsFalse(session.White || link.White);
            session.Dispose();
            Assert.IsNull(workspace.Room);
            Assert.Zero(source.BoundPanels);
            Assert.IsFalse(Trial.Active);
            Assert.AreEqual(1, link.Releases);
            Assert.IsFalse(link.Store.IsIsolated);

            using var restart = Trial.BeginGame(Id());
            var fresh = restart.Prepare(source.A, source.SlotA, game.Room, 1, () => "v1");
            var current = new Link(game, source.A, game.Room);
            restart.Activate(fresh, current);
            session.Dispose();
            Assert.AreSame(fresh, restart.Current);
            Assert.IsTrue(restart.Release(fresh));
            Assert.AreEqual(1, current.Releases);
            Assert.IsNull(workspace.Room);
            Assert.Zero(source.BoundPanels);
        }

        private static string Timings(EmberWorkspaceTiming.Sample[] samples)
        {
            var stages = new[] { "Game.Prepare", "Game.Activate", "Game.Verify", "Game.Window" };
            foreach (var stage in stages) Assert.IsTrue(samples.Any(s => s.stage == stage), stage);
            return string.Join("\n", samples.Where(s => stages.Contains(s.stage)).Select(s =>
                $"{s.stage} {s.request} {s.detail} frame={s.frame} total={s.milliseconds:F4}ms " +
                $"self={s.selfMilliseconds:F4}ms allocated={s.bytes}B"));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void ResumeChecksNewPlayerAndRejectsReplacementDuringVerification()
        {
            var game = new Game();
            var link = new Link(game, new RoomKey(), new object());
            using var lease = new EmberGameAttachment(link, null);
            game.Player = null;
            lease.Suspend();
            game.Player = new object();
            Assert.IsFalse(lease.Current());
            link.ReplacePlayer = true;
            Assert.Throws<InvalidOperationException>(() => lease.Resume(new Document()));
            Assert.IsFalse(lease.Current());
            link.ReplacePlayer = false;
            lease.Resume(new Document());
            Assert.IsTrue(lease.Current());
            Assert.AreEqual(2, link.Checks);
        }

        [Test]
        public void PreparingDoesNotBindAndInvalidatesOnlyTheChangedDraft() => WithExtensions(() =>
        {
            using var source = new Source();
            using var session = new EmberAttachedSession(Id());
            var prior = EmberWorkbenchSession.Shared.Room;
            var a = session.Prepare(source.A, source.SlotA, new object(), 1, () => "v1");
            string revision = "v1";
            var b = session.Prepare(source.B, source.SlotB, new object(), 1, () => revision);
            Assert.IsNull(session.Current);
            Assert.AreSame(prior, EmberWorkbenchSession.Shared.Room);
            Assert.AreNotEqual(a.Key.definitionGuid, b.Key.definitionGuid);
            Assert.AreNotEqual(a.Slot, b.Slot);
            string path = EmberLevelDraftStore.DraftPath(source.A, a.Slot);
            Assert.IsFalse(File.Exists(path));
            try
            {
                using (var edit = EmberLevelEditSession.Open(source.A, a.Slot))
                {
                    var next = edit.Snapshot();
                    next.Get("独立方块").anchor += Vector2.left;
                    edit.Commit(edit.Preview(new Command(edit) { kind = "replace", operationId = Id(), candidate = next }));
                }
                Assert.IsTrue(File.Exists(path));
                Assert.IsFalse(File.Exists(EmberLevelDraftStore.DraftPath(source.B, b.Slot)));
                Assert.Throws<InvalidOperationException>(() => a.Check());
                b.Check();
                revision = "v2";
                Assert.Throws<InvalidOperationException>(() => b.Check());
                var fresh = session.Prepare(source.A, source.SlotA, new object(), 2, () => "v1");
                Assert.Greater(fresh.Version, a.Version);
                Assert.IsFalse(session.Release(a));
                fresh.Check();
                Assert.IsTrue(session.Release(fresh));
                Assert.Throws<InvalidOperationException>(() => session.Prepare(source.A, source.SlotA, a.RoomInstance, 1, () => "v1"));
            }
            finally
            {
                File.Delete(path);
                string folder = Path.GetDirectoryName(path);
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
            return true;
        });

        [Test]
        public void HazardKeepsProjectTintWithoutColoringSolids()
        {
            using var source = new Source();
            var doc = source.Read(source.A).document;
            var hazard = source.Style(source.A, doc.Get("提示"), new Shape());
            Assert.AreEqual(EmberCanvasRole.Hazard, hazard.role);
            Assert.AreEqual(Color.red, EmberRoomCanvas.FillColor(hazard.role, hazard.tint, true));
            Assert.AreNotEqual(Color.red, EmberRoomCanvas.FillColor(EmberCanvasRole.Solid, hazard.tint, true));
        }

        /// <summary>正常 Play 的同步短测。仅借用空闲且授权有效的整组三窗，不重绑、不移动、不关闭用户窗口。</summary>
        public static string RunPlaySample()
        {
            Assert.IsTrue(EditorApplication.isPlaying);
            Assert.IsFalse(Trial.Active);
            var workspace = EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            var originals = Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>();
            if (originals.Length != 0)
            {
                Assert.AreEqual(3, originals.Length);
                originals = EmberLevelWorkbench.ExistingPanels();
            }
            RequireIdle(workspace, originals);
            var positions = originals.Select(p => p.position).ToArray();
            var bindings = originals.Select(p => p.Binding).ToArray();
            var selected = UnityEditor.Selection.objects;
            var active = UnityEditor.Selection.activeObject;
            const string white = "Ember.LevelAuthoring.Workbench.Reload.Game.White";
            bool previous = SessionState.GetBool(white, false);
            bool existed = previous == SessionState.GetBool(white, true);
            try { return WithExtensions(() => RunWithPanels(originals)); }
            finally
            {
                if (existed) SessionState.SetBool(white, previous);
                else SessionState.EraseBool(white);
                CollectionAssert.AreEquivalent(originals, Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
                CollectionAssert.AreEqual(positions, originals.Select(p => p.position).ToArray());
                CollectionAssert.AreEqual(bindings, originals.Select(p => p.Binding).ToArray());
                CollectionAssert.AreEqual(selected, UnityEditor.Selection.objects);
                Assert.AreEqual(active, UnityEditor.Selection.activeObject);
                Assert.AreEqual(previous, workspace.GameWhite);
            }
        }
        #endregion
    }
}
