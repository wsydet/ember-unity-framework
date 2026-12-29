using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;
using Op=Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceAction;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberWorkspaceTests
    {
        #region 内部方法
        private sealed class Probe : IEmberWorkspaceObserver,IEmberWorkspacePanel,IEmberWorkspaceDisplay
        {
            internal readonly List<EmberWorkspaceEvent> changes=new();
            internal EmberWorkspaceCommands saved;
            internal EmberWorkspaceResult write,read;
            internal int restored;
            internal bool fail;
            internal Action<EmberWorkspaceContext,EmberWorkspaceEvent> onChange;
            public void Changed(EmberWorkspaceContext context,EmberWorkspaceEvent change,Op? action,EmberWorkspaceResult result)
            {
                changes.Add(change);
                onChange?.Invoke(context,change);
                if (fail) throw new InvalidOperationException("observer");
            }
            public EmberWorkspaceItem Describe(EmberWorkspaceContext context,EmberWorkspaceBlock block) => new("test");
            public bool Draw(EmberWorkspaceContext context,EmberWorkspaceBlock block,EmberWorkspaceCommands commands)
            {
                saved=commands;
                read=commands.Query(Op.View);
                write=commands.Execute(Op.Undo);
                if (fail) throw new InvalidOperationException("draw");
                return true;
            }
            public IDisposable Apply(EmberWorkspaceContext context,bool white) => new Lease {owner=this};
            private sealed class Lease : IDisposable
            {
                internal Probe owner;
                public void Dispose() { owner.restored++; }
            }
        }

        private static void WithRoom(Action<EmberWorkbenchSample,EmberLevelWorkbench> test)
        {
            var workspace=EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.IsFalse(EmberLevelEditSession.Playing);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(source,"",()=>true);
            var panel=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            try
            {
                panel.ShowRoom(source.Rooms.First().key,"original","");
                test(source,panel);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(panel);
                workspace.Close();
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void ConfirmedVersionLeaseAndPhaseAreIndependent()
        {
            string Denied(Op action,EmberMakingPhase phase,bool ready=true,long confirmed=4,
                bool editable=true,bool panel=true) => EmberMakingSession.Denied(action,phase,ready,4,confirmed,editable,panel);
            foreach (var action in new[]{Op.Commit,Op.Preview,Op.Undo,Op.Redo,Op.Select,Op.Tool})
            {
                Assert.NotNull(Denied(action,EmberMakingPhase.Running));
                Assert.NotNull(Denied(action,EmberMakingPhase.Editing,panel:false));
                Assert.NotNull(Denied(action,EmberMakingPhase.Editing,editable:false));
                Assert.IsNull(Denied(action,EmberMakingPhase.Editing));
            }
            foreach (var action in new[]{Op.Commit,Op.Retry,Op.Continue})
            {
                Assert.NotNull(Denied(action,EmberMakingPhase.Publishing));
                Assert.NotNull(Denied(action,EmberMakingPhase.Faulted));
                Assert.NotNull(Denied(action,EmberMakingPhase.Editing,confirmed:3));
                Assert.NotNull(Denied(action,EmberMakingPhase.Editing,ready:false));
            }
            Assert.IsNull(Denied(Op.Pause,EmberMakingPhase.Running));
            Assert.IsNull(Denied(Op.Continue,EmberMakingPhase.Editing));
            Assert.IsNull(Denied(Op.Retry,EmberMakingPhase.Running));
        }

        [Test]
        public void ContextIsDetachedAndOldSlotLosesCommands() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            var probe=new Probe();
            using var token=EmberWorkspace.Register(source,"example",probe);
            var entry=EmberWorkspace.For(source).Single();
            var first=workspace.Context(panel);
            Assert.AreEqual("original",first.Stamp.Slot);
            Assert.AreEqual(EmberWorkspaceRole.Room,first.Role);
            first.Key.roomId="forged";
            first.Scope.selection=new[]{"forged"};
            first.Snapshot().parts[0].id="forged";
            Assert.AreEqual("arc",first.Key.roomId);
            Assert.IsEmpty(first.Scope.selection);
            Assert.AreNotEqual("forged",first.Snapshot().parts[0].id);
            Assert.IsTrue(workspace.DrawExtension(panel,first,entry,EmberWorkspaceBlock.Tool,true));
            Assert.IsTrue(probe.read.Accepted);
            Assert.IsFalse(probe.write.Accepted);
            Assert.IsFalse(probe.saved.Query(Op.View).Accepted);
            using var lease=entry.Apply(first,true);
            panel.ShowRoom(first.Key,"other","");
            Assert.AreEqual(1,probe.restored);
            lease.Dispose();
            Assert.AreEqual(1,probe.restored);
            var second=workspace.Context(panel);
            Assert.IsFalse(first.Stamp.SameTarget(second.Stamp));
            Assert.AreEqual("other",second.Stamp.Slot);
            workspace.DrawExtension(panel,first,entry,EmberWorkspaceBlock.Tool,true);
            Assert.IsFalse(probe.read.Accepted);
            Assert.Zero(panel.Current.Edit.Cursor);
            Assert.AreEqual(1,probe.changes.Count(x=>x==EmberWorkspaceEvent.Unbound));
        });

        [Test]
        public void RebindingRejectsOldFrameAndDisposesWindowLease() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            var probe=new Probe();
            using var token=EmberWorkspace.Register(source,"frame",probe);
            var before=workspace.Context(panel);
            using var lease=EmberWorkspace.For(source).Single().Apply(before,true);
            var older=workspace.Context(panel);
            older.Stamp.Frame--;
            Assert.IsTrue(before.Stamp.SameTarget(older.Stamp));
            Assert.IsFalse(before.Stamp.Matches(older.Stamp));
            workspace.Attach(panel);
            var after=workspace.Context(panel);
            Assert.IsFalse(before.Stamp.SameTarget(after.Stamp));
            Assert.AreEqual(1,probe.restored);
            Assert.AreEqual(1,probe.changes.Count(x=>x==EmberWorkspaceEvent.Destroyed));
        });

        [Test]
        public void RevocationPrecedesTerminationInBothUpdateOrders()
        {
            foreach (bool tickFirst in new[]{true,false})
            {
                WithRoom((source,panel)=>
                {
                    var workspace=EmberWorkbenchSession.Shared;
                    var probe=new Probe();
                    using var token=EmberWorkspace.Register(source,"revoked",probe);
                    workspace.Context(panel);
                    probe.changes.Clear();
                    EmberLevelAdapters.Unregister(source);
                    if (tickFirst) workspace.Tick();
                    EmberWorkspace.CheckSources();
                    if (!tickFirst) workspace.Tick();
                    CollectionAssert.AreEqual(new[]{EmberWorkspaceEvent.Revoked,EmberWorkspaceEvent.Destroyed},probe.changes);
                    Assert.IsFalse(token.Active);
                });
            }
        }

        [Test]
        public void OrdinaryDetachDoesNotRevokeSource() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            var probe=new Probe();
            using var token=EmberWorkspace.Register(source,"close",probe);
            workspace.Context(panel);
            probe.changes.Clear();
            panel.Binding.Dispose();
            EmberWorkspace.CheckSources();
            CollectionAssert.AreEqual(new[]{EmberWorkspaceEvent.Destroyed},probe.changes);
            Assert.IsTrue(token.Active);
        });

        [Test]
        public void SelfRemovalFinishesEachBindingAfterSelectionReturns() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            var tools=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
            try
            {
                var probe=new Probe();
                using var token=EmberWorkspace.Register(source,"two",probe);
                var room=workspace.Context(panel);
                var other=workspace.Context(tools);
                var terminated=new List<long>();
                bool inside=false,nested=false;
                probe.onChange=(context,change)=>
                {
                    if (change==EmberWorkspaceEvent.Selection)
                    {
                        inside=true;
                        token.Dispose();
                        token.Dispose();
                        inside=false;
                    }
                    if (change==EmberWorkspaceEvent.Destroyed)
                    {
                        nested|=inside;
                        terminated.Add(context.Stamp.Binding);
                        token.Dispose();
                    }
                };
                var scope=panel.Current.Scope;
                scope.selection=new[]{"独立方块"};
                panel.Current.SetScope(scope);
                workspace.Context(panel);
                Assert.IsFalse(token.Active);
                Assert.IsFalse(nested);
                CollectionAssert.AreEquivalent(new[]{room.Stamp.Binding,other.Stamp.Binding},terminated);
                Assert.IsFalse(probe.changes.Contains(EmberWorkspaceEvent.Revoked));
            }
            finally { UnityEngine.Object.DestroyImmediate(tools); }
        });

        [Test]
        public void CurrentCommandRejectsForeignAndStaleDocumentsBeforePreview() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            using var token=EmberWorkspace.Register(source,"candidate",new Probe());
            var first=workspace.Context(panel);
            var foreign=first.Snapshot();
            foreign.Get("独立方块").anchor+=Vector2.left;
            panel.ShowRoom(first.Key,"other","");
            var current=workspace.Context(panel);
            var canvas=panel.Current;
            var edit=canvas.Edit;
            string path=EmberLevelDraftStore.DraftPath(current.Key,current.Stamp.Slot);
            Assert.IsFalse(System.IO.File.Exists(path));
            try
            {
                // 直接走派发器完成焦点校验后使用的真实预览分支，传的是新窗的当前上下文。
                void Reject(Document doc)
                {
                    var version=edit.Version;
                    int cursor=edit.Cursor;
                    Assert.Throws<InvalidOperationException>(()=>EmberWorkbenchSession.Propose(canvas,current,doc));
                    Assert.IsNull(canvas.Preview);
                    Assert.AreEqual(version,edit.Version);
                    Assert.AreEqual(cursor,edit.Cursor);
                }
                Reject(foreign);
                Reject(foreign.Copy());
                Assert.IsFalse(System.IO.File.Exists(path));
                var stale=current.Snapshot();
                stale.Get("独立方块").anchor+=Vector2.left;
                var fresh=current.Snapshot();
                fresh.Get("独立方块").anchor+=Vector2.left*2;
                EmberWorkbenchSession.Propose(canvas,current,fresh);
                Assert.NotNull(canvas.Preview);
                Assert.Zero(edit.Cursor);
                canvas.Confirm();
                Assert.AreEqual(1,edit.Cursor);
                var updated=workspace.Context(panel);
                Assert.AreEqual(current.Stamp.Binding,updated.Stamp.Binding);
                Assert.AreEqual(current.Stamp.ConfirmedVersion+1,updated.Stamp.ConfirmedVersion);
                current=updated;
                Reject(stale);
                Assert.AreEqual(fresh.Get("独立方块").anchor,edit.Snapshot().Get("独立方块").anchor);
            }
            finally
            {
                workspace.Close();
                if (!System.IO.File.Exists(Codec.Root+"/pending.json") && System.IO.File.Exists(path))
                    System.IO.File.Delete(path);
            }
        });

        [Test]
        public void FailureIsolatedAndRemovalReleasesOnlyItsOwnLease() => WithRoom((source,panel)=>
        {
            var workspace=EmberWorkbenchSession.Shared;
            var bad=new Probe {fail=true};
            var good=new Probe();
            Assert.Throws<InvalidOperationException>(()=>EmberWorkspace.Register(source,"old",bad,version:0));
            Assert.Throws<InvalidOperationException>(()=>EmberWorkspace.Register(source,"legacy",new EmberWorkbenchExtension()));
            using var first=EmberWorkspace.Register(source,"a",bad);
            using var second=EmberWorkspace.Register(source,"b",good);
            Assert.Throws<InvalidOperationException>(()=>EmberWorkspace.Register(source,"a",good));
            Assert.IsTrue(first.Supports<IEmberWorkspacePanel>());
            Assert.IsFalse(first.Supports<IEmberWorkspaceFrames>());
            var context=workspace.Context(panel);
            Assert.Contains(EmberWorkspaceEvent.Bound,good.changes);
            var entries=EmberWorkspace.For(source);
            Assert.IsFalse(workspace.DrawExtension(panel,context,entries[0],EmberWorkspaceBlock.Toolbar,true));
            Assert.AreEqual("Draw.Toolbar",first.LastFailure.Stage);
            Assert.IsTrue(workspace.DrawExtension(panel,context,entries[1],EmberWorkspaceBlock.Toolbar,true));
            using var lease=entries[0].Apply(context,true);
            first.Dispose();
            first.Dispose();
            lease.Dispose();
            Assert.AreEqual(1,bad.restored);
            Assert.AreEqual(1,bad.changes.Count(x=>x==EmberWorkspaceEvent.Destroyed));
            Assert.IsTrue(second.Active);
            EmberLevelAdapters.Unregister(source);
            EmberWorkspace.CheckSources();
            Assert.IsFalse(second.Active);
            Assert.Contains(EmberWorkspaceEvent.Revoked,good.changes);
            Assert.AreEqual(1,good.changes.Count(x=>x==EmberWorkspaceEvent.Destroyed));
        });
        #endregion
    }
}
