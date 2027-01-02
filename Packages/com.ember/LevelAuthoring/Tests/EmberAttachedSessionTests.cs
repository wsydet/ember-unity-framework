using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using Unity.Profiling;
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
            internal readonly System.Collections.Generic.Dictionary<EmberWorkspaceRole, EmberWorkspaceContext> Views = new();

            public void Changed(EmberWorkspaceContext context, EmberWorkspaceEvent change,
                EmberWorkspaceAction? action, EmberWorkspaceResult result)
            {
                if (change is EmberWorkspaceEvent.Bound or EmberWorkspaceEvent.Rebound)
                {
                    BoundPanels++;
                    Views[context.Role] = context;
                    Tracking = context.PlayerFeet.HasValue;
                }
                if (change is EmberWorkspaceEvent.Unbound or EmberWorkspaceEvent.Destroyed)
                {
                    BoundPanels--;
                    Views.Remove(context.Role);
                }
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
                var snapshot = base.Read(key);
                if (key.roomId == B?.roomId) snapshot.initialDraftVersion = 7;
                return snapshot;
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
                string allocations;
                try
                {
                    RunRoute(source, game, out allocations);
                    CollectionAssert.AreEqual(bindings, panels.Select(p => p.Binding).ToArray());
                    Assert.IsTrue(bindings.All(b => b.Active));
                }
                finally { samples = EmberWorkspaceTiming.Stop(); }
                return (temporary ? "temporary panels" : "original panels") + "\n" + allocations + Timings(samples);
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

        private static void RunRoute(Source source, Game game, out string allocations)
        {
            // Mono 线程分配字节计数不可用时，独立记录主线程 GC.Alloc 次数。含计时插桩，不计断言。
            const int CAPACITY = 65536;
            using var recorder = new ProfilerRecorder(ProfilerCategory.Memory, "GC.Alloc", CAPACITY,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            var report = new System.Text.StringBuilder();
            T Measure<T>(string stage, Func<T> operation)
            {
                int gc = GC.CollectionCount(0);
                if (recorder.Valid)
                {
                    recorder.Reset();
                    recorder.Start();
                }
                T result;
                try { result = operation(); }
                finally { if (recorder.Valid) recorder.Stop(); }
                int count = recorder.Valid && recorder.Count < CAPACITY ? recorder.Count : -1;
                report.AppendLine($"{stage} GC.Alloc blocks={count} gen0={GC.CollectionCount(0) - gc}");
                return result;
            }
            var workspace = EmberWorkbenchSession.Shared;
            using var observer = EmberWorkspace.Register(source, "sample", source);
            using var session = Trial.BeginGame(Id());
            var a = Measure("Prepare A", () => session.Prepare(source.A, source.SlotA, new object(), 1, () => "v1"));
            Link link = null;

            EmberMakingSession Enter(EmberPreparedRoom target, float width)
            {
                var previous = link;
                game.Room = target.RoomInstance;
                link = new Link(game, target.Key, game.Room);
                int reads = source.Reads;
                var owner = Measure("Activate " + target.Key.roomId, () => session.Activate(target, link));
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
            string revision = "v1";
            var b = Measure("Prepare B", () => session.Prepare(source.B, source.SlotB, new object(), 1, () => revision ??
                throw new InvalidOperationException("revision")));
            Assert.AreNotEqual(a.Version, b.Version);
            Assert.IsFalse(session.PresentSuspended(first, first.PlayerGeneration, b));
            Assert.AreSame(first.Canvas, workspace.Room);
            Assert.AreSame(a, session.Current);
            Assert.AreEqual(0, link.Releases);
            long generation = first.PlayerGeneration;
            game.Player = null;
            Assert.IsTrue(Measure("Suspend", () => session.Suspend(first, generation)));
            Assert.IsFalse(first.PlayerAvailable);
            Assert.AreEqual(3, source.BoundPanels);
            Assert.IsFalse(source.Tracking);
            Assert.Throws<InvalidOperationException>(() => first.ToggleEdit());
            Assert.IsTrue(link.White && session.White);
            Assert.AreSame(first.Canvas, workspace.Room);
            void Present(EmberMakingSession owner, EmberPreparedRoom room, float width)
            {
                game.Room = room.RoomInstance;
                var prior = source.Views.Values.ToArray();
                int reads = source.Reads, checks = link.Checks;
                bool white = session.White;
                long token = owner.PlayerGeneration;
                Assert.IsTrue(Measure("Present " + room.Key.roomId, () => session.PresentSuspended(owner, token, room)));
                Assert.Greater(owner.PlayerGeneration, token);
                Assert.IsFalse(session.PresentSuspended(owner, token, a));
                Assert.IsFalse(session.Resume(owner, token));
                Assert.AreSame(room, session.Presented);
                Assert.AreSame(owner.Canvas, workspace.Room);
                Assert.IsFalse(owner.PlayerAvailable);
                Assert.Throws<InvalidOperationException>(() => _ = owner.PlayerFeet);
                Assert.Throws<InvalidOperationException>(() => owner.ToggleEdit());
                Assert.Throws<InvalidOperationException>(() => owner.Retry());
                foreach (var action in new[] { EmberWorkspaceAction.Pause, EmberWorkspaceAction.Commit,
                             EmberWorkspaceAction.Preview, EmberWorkspaceAction.Undo, EmberWorkspaceAction.Retry })
                    Assert.IsNotNull(owner.CommandDenied(null, action));
                using (owner.Host())
                {
                    Assert.Throws<InvalidOperationException>(() => owner.Canvas.SetWhite(!white));
                    Assert.Throws<InvalidOperationException>(() => owner.Canvas.Edit.Snapshot());
                }
                Assert.AreEqual(white, link.White);
                Assert.AreEqual(white, session.White);
                Assert.AreEqual(3, source.BoundPanels);
                Assert.AreEqual(3, source.Views.Count);
                foreach (var old in prior)
                {
                    var view = source.Views[old.Role];
                    Assert.IsTrue(Codec.Equal(room.Key, view.Key));
                    Assert.AreEqual(room.Key.roomId, view.Stamp.Room);
                    Assert.AreEqual(room.Key.placementId, view.Stamp.Placement);
                    Assert.AreEqual(room.Key.adapterId, view.Stamp.Source);
                    Assert.AreEqual(room.Slot, view.Stamp.Slot);
                    Assert.AreEqual(room.Version, view.Stamp.ConfirmedVersion);
                    Assert.AreEqual(room.Version, view.DraftVersion);
                    Assert.AreEqual(width, view.Size.x);
                    Assert.IsTrue(Codec.Equal(room.Document, view.Snapshot()));
                    Assert.IsTrue(view.GameBound);
                    Assert.IsNull(view.PlayerFeet);
                    Assert.AreEqual(white, view.White);
                    Assert.AreEqual(owner.RequestId, view.Stamp.Request);
                    Assert.AreEqual(owner.GameBinding, view.Stamp.GameBinding);
                    Assert.AreNotEqual(old.Stamp.GameBinding, view.Stamp.GameBinding);
                    Assert.AreNotEqual(old.Stamp.Binding, view.Stamp.Binding);
                    Assert.Throws<InvalidOperationException>(() => view.CandidateCopy(old.Snapshot()));
                }
                long binding = owner.GameBinding;
                Assert.IsTrue(session.PresentSuspended(owner, owner.PlayerGeneration, room));
                owner.Tick();
                Assert.AreEqual(binding, owner.GameBinding);
                Assert.AreEqual(reads, source.Reads);
                Assert.AreEqual(checks, link.Checks);
            }

            Assert.IsFalse(session.PresentSuspended(first, generation, b));
            long suspended = first.PlayerGeneration;
            revision = "v2";
            Assert.Throws<InvalidOperationException>(() => session.PresentSuspended(first, suspended, b));
            revision = null;
            Assert.Throws<InvalidOperationException>(() => session.PresentSuspended(first, suspended, b));
            revision = "v1";
            string path = EmberLevelDraftStore.DraftPath(source.B, b.Slot);
            Assert.IsFalse(File.Exists(path));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                File.WriteAllText(path, "changed");
                Assert.Throws<InvalidOperationException>(() => session.PresentSuspended(first, suspended, b));
            }
            finally
            {
                File.Delete(path);
                if (!Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)).Any())
                    Directory.Delete(Path.GetDirectoryName(path));
            }
            Assert.AreSame(a, session.Presented);
            Present(first, b, 19);
            Assert.AreSame(a, session.Current);
            Assert.IsFalse(session.Resume(first));
            var rejected = new Link(game, b.Key, b.RoomInstance);
            Assert.Throws<InvalidOperationException>(() => session.Activate(b, rejected));
            Assert.AreEqual(1, rejected.Releases);
            Assert.AreSame(b, session.Presented);
            Present(first, a, 32);
            game.Player = new object();
            Assert.IsTrue(Measure("Resume", () => session.Resume(first, first.PlayerGeneration)));
            Assert.IsTrue(first.PlayerAvailable);
            Assert.IsTrue(source.Tracking);
            Assert.IsFalse(session.Suspend(first, generation));
            first.ToggleEdit();
            Assert.AreEqual(EmberMakingPhase.Editing, first.Phase);
            game.Player = null;
            Assert.IsTrue(session.Suspend(first));
            Assert.AreNotEqual(EmberMakingPhase.Editing, first.Phase);
            Present(first, b, 19);
            var oldB = b;
            Assert.IsTrue(session.Release(b));
            Assert.AreSame(a, session.Presented);
            Assert.IsFalse(first.PlayerAvailable);
            Assert.IsTrue(link.White && session.White);
            b = session.Prepare(source.B, source.SlotB, new object(), 2, () => "v1");
            Assert.IsFalse(session.PresentSuspended(first, first.PlayerGeneration, oldB));
            Present(first, b, 19);
            var stale = source.Views[EmberWorkspaceRole.Room].Snapshot();
            game.Player = new object();
            var second = Enter(b, 19);
            Assert.IsFalse(session.PresentSuspended(first, first.PlayerGeneration, a));
            Assert.Throws<InvalidOperationException>(() => source.Views[EmberWorkspaceRole.Room].CandidateCopy(stale));
            Assert.IsFalse(session.Resume(first));
            game.Player = null;
            Assert.IsTrue(session.Suspend(second));
            Present(second, a, 32);
            game.Player = new object();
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
            Assert.IsTrue(session.Suspend(final));
            Present(final, b, 19);
            session.Dispose();
            Assert.IsNull(session.Presented);
            Assert.IsFalse(session.PresentSuspended(final, final.PlayerGeneration, b));
            Assert.IsNull(workspace.Room);
            Assert.Zero(source.BoundPanels);
            Assert.IsFalse(Trial.Active);
            Assert.AreEqual(1, link.Releases);
            Assert.IsFalse(link.Store.IsIsolated);

            using var restart = Trial.BeginGame(Id());
            var fresh = restart.Prepare(source.A, source.SlotA, game.Room, 1, () => "v1");
            var current = new Link(game, source.A, game.Room);
            var next = restart.Activate(fresh, current);
            var original = next.Canvas;
            var renewed = restart.Prepare(source.A, source.SlotA, game.Room, 1, () => "v1");
            Assert.IsTrue(restart.Suspend(next));
            Assert.IsFalse(restart.PresentSuspended(next, next.PlayerGeneration, b));
            var other = restart.Prepare(source.B, source.SlotB, new object(), 1, () => "v1");
            game.Room = other.RoomInstance;
            Assert.IsTrue(restart.PresentSuspended(next, next.PlayerGeneration, other));
            session.Dispose();
            Assert.AreSame(fresh, restart.Current);

            // 重备原房 A 后卸载展示房 B，保留原接线并在游戏回到 A 后正常恢复。
            game.Room = fresh.RoomInstance;
            int reads = source.Reads;
            Assert.IsTrue(restart.Release(other));
            Assert.AreEqual(reads, source.Reads);
            Assert.AreSame(next, Trial.Making);
            Assert.AreSame(fresh, restart.Presented);
            Assert.AreSame(original, workspace.Room);
            Assert.Zero(current.Releases);
            Assert.IsFalse(next.PlayerAvailable);
            Assert.AreEqual(3, source.BoundPanels);
            Assert.IsTrue(source.Views.Values.All(v => !v.PlayerFeet.HasValue && Codec.Equal(v.Key, fresh.Key)));
            Assert.IsTrue(restart.Resume(next, next.PlayerGeneration));
            Assert.IsTrue(next.PlayerAvailable);

            // A2 已接替 A1 的同代登记，迟到的 Release(A1) 不得撤掉 A2 或原接线。
            Assert.IsTrue(restart.Suspend(next));
            Assert.IsTrue(restart.PresentSuspended(next, next.PlayerGeneration, renewed));
            long binding = next.GameBinding;
            Assert.IsFalse(restart.Release(fresh));
            Assert.AreSame(renewed, restart.Presented);
            Assert.AreSame(next, Trial.Making);
            Assert.AreEqual(binding, next.GameBinding);
            Assert.AreEqual(3, source.BoundPanels);
            Assert.Zero(current.Releases);
            Assert.IsTrue(restart.Release(renewed));
            Assert.IsFalse(restart.Release(renewed));
            Assert.IsNull(restart.Current);
            Assert.IsNull(restart.Presented);
            Assert.IsNull(Trial.Making);
            Assert.AreEqual(1, current.Releases);
            Assert.IsNull(workspace.Room);
            Assert.Zero(source.BoundPanels);
            allocations = report.ToString();
        }

        private static string Timings(EmberWorkspaceTiming.Sample[] samples)
        {
            var stages = new[] { "Game.Prepare", "Game.Activate", "Game.Verify", "Game.Window",
                "Game.Present", "Game.Suspend", "Game.Resume", "Game.Release" };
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
