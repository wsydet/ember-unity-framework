using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberLevelEditSessionTests : EmberLevelEditSample
    {
        [Test]
        public void PlacementReadsLiveDirtyFlagsAndKeepsItsSnapshotPrivate()
        {
            SourceSnapshot first=null;
            var command=Move();
            session.CheckPlacement(command,s=> { first=s; return true; });
            first.document.Get("support").anchor.x=-512;
            first.files[0].dirty=true;
            session.CheckPlacement(command,s=>!s.files[0].dirty && s.document.Get("support").anchor.x==10);
            dirty=true;
            Assert.Throws<InvalidOperationException>(()=>session.CheckPlacement(command,s=>!s.files[0].dirty));
            Assert.AreEqual(0,session.HistoryCount);
        }

        [Test]
        public void RecheckRunsRulesOnceMoreWithoutEncodingAnotherHistory()
        {
            var command=Move();
            EmberWorkspaceTiming.Sample[] samples;
            EmberWorkspaceTiming.Start();
            try
            {
                var plan=session.Preview(command);
                plan.Impact.members=Array.Empty<string>();
                plan.After.parts=Array.Empty<Part>();
                command.to=Vector2.zero;
                session.Commit(plan);
            }
            finally { samples=EmberWorkspaceTiming.Stop(); }
            Assert.AreEqual(1,samples.Count(x=>x.stage=="Session.Build"));
            Assert.AreEqual(1,samples.Count(x=>x.stage=="Session.Recheck"));
            Assert.AreEqual(2,samples.Count(x=>x.stage=="Rules.Evaluate"));
            Assert.AreEqual(1,samples.Count(x=>x.stage=="History.Record"));
            Assert.AreEqual(3,samples.Count(x=>x.stage=="Provider.Read"));
            Assert.AreEqual(4,samples.Count(x=>x.stage=="Gate.Write"));
            Assert.AreEqual(1,samples.Count(x=>x.stage=="Edit.SourceFreeze"));
            var draft=Codec.Unpack<Draft>(File.ReadAllBytes(EmberLevelDraftStore.DraftPath(key,session.Slot)));
            draft.Validate(key);
            Assert.AreEqual(4,Codec.Parse<Impact>(EmberDraftBlock.Text(draft.history.Single().impact)).members.Length);
            Assert.AreEqual(new Vector2(9,4),draft.current.Get("support").anchor);
            Assert.True(Codec.Equal(draft.current,session.Snapshot()));
        }

        [Test]
        public void FourPartsOneHistoryAndIdempotentReplay()
        {
            string raw = ApplyTransaction.Stamp(source);
            var command = Move();
            var plan = session.Preview(command);
            var after = plan.After;
            var body = after.Get("body");
            Assert.AreEqual(4,plan.Impact.members.Length);
            Assert.AreEqual(0,session.HistoryCount);
            Assert.False(File.Exists(EmberLevelDraftStore.DraftPath(key,session.Slot)));
            Assert.AreEqual(new Vector2(9,4),after.Get("support").anchor);
            Assert.AreEqual(new Vector2(5,1),after.Get("support").size);
            CollectionAssert.AreEqual(Enumerable.Range(9,5),body.cells.Select(c => c.position.x));
            Assert.AreEqual(11,body.cells.Single(c => c.manual=="manual-1" && c.seed==17).position.x);
            Assert.AreEqual(9,plan.Impact.added.Single().cell.x);
            Assert.AreEqual(14,plan.Impact.removed.Single().cell.x);
            Assert.AreEqual(10.25f,after.Get("grass").anchor.x);
            Assert.AreEqual(.125f,after.Get("grass").visualOffset.x);
            Assert.AreEqual(12.5f,after.Get("spring").anchor.x);
            Assert.AreEqual("up",after.Get("spring").fields.Single().value);
            Assert.AreEqual(new Vector2(8,3),after.Get("tree").anchor);
            var hit = plan.Impact.newShapes.Single(s => s.id=="hit-1").paths.Single().points;
            Assert.AreEqual(new Vector2(12,5),hit[0]);
            Assert.AreEqual(new Vector2(13,5.5f),hit[2]);
            var reads = plan.Impact.reads.Select(a => a.cell).ToArray();
            Assert.AreEqual(new Vector2Int(8,3),reads.Aggregate(Vector2Int.Min));
            Assert.AreEqual(new Vector2Int(15,5),reads.Aggregate(Vector2Int.Max));
            after.Get("grass").anchor = Vector2.zero;
            Assert.AreEqual(4,session.Commit(plan).Version);
            Assert.True(session.Commit(plan).Duplicate);
            Assert.True(session.Commit(session.Preview(command)).Duplicate);
            Assert.AreEqual(1,session.HistoryCount);
            Assert.AreEqual(10.25f,session.Snapshot().Get("grass").anchor.x);
            Assert.Catch(() => session.Preview(Move()));
            session.Undo(4);
            Assert.AreEqual(JsonUtility.ToJson(initial),JsonUtility.ToJson(session.Snapshot()));
            Assert.AreEqual(raw,ApplyTransaction.Stamp(source));
        }

        [TestCase("cell")]
        [TestCase("member")]
        [TestCase("stale")]
        [TestCase("external")]
        [TestCase("missing")]
        [TestCase("cancel")]
        [TestCase("disabled")]
        public void RejectBeforeFirstCommit(string reason)
        {
            var p = session.Preview(Move());
            if (reason=="cell") Lock(9,4);
            if (reason=="member") protection.members = new[] {"grass"};
            if (reason=="stale") session.Commit(session.Preview(Move("other")));
            if (reason=="external") {initial.Get("support").anchor.x=2; ResetSource(initial);}
            if (reason=="missing")
            {
                initial.parts = initial.parts.Where(x => x.id!="spring").ToArray();
                initial.groups = Array.Empty<Group>();
                ResetSource(initial);
            }
            if (reason=="cancel") session.Cancel();
            if (reason=="disabled") enabled=false;
            string draft = EmberLevelDraftStore.DraftPath(key,session.Slot);
            string raw = ApplyTransaction.Stamp(source), stamp = ApplyTransaction.Stamp(draft);
            int cursor = session.Cursor;
            var error = Assert.Catch(() => session.Commit(p));
            if (reason=="external") StringAssert.Contains("support",error.Message);
            if (reason=="missing") StringAssert.Contains("spring",error.Message);
            Assert.AreEqual(cursor,session.Cursor);
            Assert.AreEqual(raw,ApplyTransaction.Stamp(source));
            Assert.AreEqual(stamp,ApplyTransaction.Stamp(draft));
        }

        [Test]
        public void SeparateThenLinkedAndWorld()
        {
            session.SetScope(new Scope {mode=SelectionMode.Single,active="grass",linked=true});
            session.Commit(session.Preview(Move("one",.75f,"grass")));
            Assert.AreEqual(10,session.Snapshot().Get("support").anchor.x);
            session.SetScope(new Scope {linked=true});
            session.Commit(session.Preview(Move()));
            var doc = session.Snapshot();
            Assert.AreEqual(11,doc.Get("grass").anchor.x);
            Assert.AreEqual(2,doc.Offset("grass","body").x);
            var world = doc.localToWorld.MultiplyPoint3x4(new Vector3(6,2,0));
            Assert.AreEqual(new Vector3(106,-18,0),world);
            Assert.AreEqual(new Vector3(6,2,0),doc.localToWorld.inverse.MultiplyPoint3x4(world));
            session.Dispose();
            session = Open("original");
            Assert.AreEqual(11,session.Snapshot().Get("grass").anchor.x);
            session.SetScope(new Scope {linked=true,hidden=new[] {"body"}});
            Assert.Catch(() => session.Preview(Move("hidden")));
        }

        [Test]
        public void MultiLayerResizeGroupAndSubcell()
        {
            session.SetScope(new Scope {mode=SelectionMode.Custom,selectedLayers=new[] {"support","grass"}});
            var multi = Move("two");
            multi.ids = new[] {"support","grass"};
            session.Commit(session.Preview(multi));
            Assert.AreEqual(10,session.Snapshot().Get("body").anchor.x);
            Assert.AreEqual(10.25f,session.Snapshot().Get("grass").anchor.x);
            session.Commit(Replace(d => {d.Get("support").size.x=3; d.Get("support").anchor.x=6;}));
            int i=0;
            foreach (float delta in new[] {.75f,.25f,.25f,-.25f,-.25f})
            {
                session.Commit(session.Preview(Move("sub"+i,delta)));
                Assert.AreEqual(new[] {6,7,7,7,6}[i++],session.Snapshot().Get("support").SelectionCell.x);
            }
            session.Undo(session.Version);
            Assert.AreEqual(7,session.Snapshot().Get("support").SelectionCell.x);
            session.SetScope(new Scope());
            session.Commit(Replace(d => d.groups=Array.Empty<Group>()));
            Assert.AreEqual(5,session.Snapshot().parts.Length);
            session.Commit(Replace(d => d.groups=initial.groups));
            Assert.AreEqual(1,session.Snapshot().groups.Length);
        }

        [Test]
        public void HolesSegmentsOverlapsAndOwnerLock()
        {
            bool Tree(float x,float y) => session.Query(new Rect(x,y,0,0),new ViewContext()).Any(h => h.shape.ownerId=="tree");
            Assert.False(Tree(9.5f,4.5f));
            Assert.False(Tree(11.5f,3.5f));
            Assert.True(Tree(12.5f,3.5f));
            Assert.True(Tree(8,3));
            session.Commit(Replace(d =>
            {
                var extra = PartAt("extra",11.25f,5);
                extra.layerId="grass";
                d.parts=d.parts.Append(extra).ToArray();
            }));
            Assert.AreEqual(2,session.Query(new Rect(11.5f,5,.25f,.25f),new ViewContext()).Length);
            protection.layers=new[] {"spring"};
            Assert.False(session.Query(new Rect(13.25f,5,0,0),new ViewContext()).Single().Selectable);
            Assert.Catch(() => session.Preview(Move()));
        }

        [Test]
        public void VisualOffsetOldAndNewFootprint()
        {
            session.SetScope(new Scope());
            session.Commit(Replace(d => d.Get("grass").anchor=new Vector2(13,4)));
            var plan=Replace(d => d.Get("grass").visualOffset=Vector2.zero,true);
            Lock(14,4,"grass");
            Assert.Catch(() => session.Commit(plan));
            Assert.Catch(() => session.SaveCopy("locked"));
            Assert.Catch(() => session.Undo(session.Version));
            Assert.Catch(() => Replace(d => d.Get("spring").anchor.x++,true));
            Lock(15,4,"grass");
            session.Commit(plan);
            session.Undo(session.Version);
            Lock(14,4,"grass");
            Assert.Catch(() => session.Redo(session.Version));
        }

        [Test]
        public void UnchangedCopyChecksDestinationsAndSelectionUsesActualFootprint()
        {
            Lock(12,5,"grass");
            var hit=session.Query(new Rect(12.1f,5.2f,0,0),new ViewContext()).Single();
            Assert.False(hit.Selectable);
            Assert.Catch(() => session.SaveCopy("copy"));
            Assert.False(File.Exists(EmberLevelDraftStore.DraftPath(key,"copy")));
            Lock(14,5,"grass");
            session.SaveCopy("copy");
            var copy=Open("copy");
            Assert.AreEqual(3,copy.Version);
            Assert.AreEqual(11.25f,copy.Snapshot().Get("grass").anchor.x);
            Assert.Catch(() => session.SaveCopy("copy"));
        }

        [Test]
        public void SameHostDistinctLogicalRoomsAndAmbiguousIdentity()
        {
            var other=session.Key;
            other.levelId="b";
            other.contentGuidOrPath=Guid.NewGuid().ToString("N");
            Assert.AreEqual(key.hostGuid,other.hostGuid);
            Assert.AreNotEqual(EmberLevelDraftStore.DraftPath(key,"copy"),EmberLevelDraftStore.DraftPath(other,"copy"));
            Assert.Catch(() => EmberLevelEditSession.Open(other,"copy"));
            other=session.Key;
            other.graphGuid="other";
            Assert.Catch(() => EmberLevelEditSession.Open(other,"copy"));
            Assert.Catch(() => Replace(d => d.parts=d.parts.Append(d.parts[0]).ToArray()));
            Assert.Catch(() => Replace(d => d.Get("body").bindings=Follow("grass")));
        }

        [Test]
        public void SameNameRoomsRejectForeignCommandBeforeTicketAndForeignTicket()
        {
            alternate = session.Key;
            alternate.roomId = "room-b";
            alternate.levelId = "b";
            alternate.definitionGuid = "second";
            alternate.contentGuidOrPath = "Assets/" + Id + "/B/Content.unity";
            var a = session;
            var move = Move();
            var next = a.Snapshot();
            next.Get("tree").anchor.x++;
            var replace = new Command(a) {kind="replace",operationId="replace",candidate=next};
            var plan = a.Preview(move);
            var slot = Open("separate");
            RejectUnchanged(slot,() => slot.Preview(move));
            using var b = EmberLevelEditSession.Open(alternate,a.Slot);
            string file = EmberLevelDraftStore.DraftPath(alternate,a.Slot);
            try
            {
                Assert.AreEqual(a.Version,b.Version);
                Assert.AreEqual(Path.GetFileName(a.Key.contentGuidOrPath),Path.GetFileName(b.Key.contentGuidOrPath));
                RejectUnchanged(b,() => b.Preview(move));
                RejectUnchanged(b,() => b.Preview(replace));
                RejectUnchanged(b,() => b.Commit(plan));
                a.Commit(plan);
                session = b;
                b.Commit(b.Preview(Move("other",1)));
                Assert.AreEqual(9,a.Snapshot().Get("support").anchor.x);
                Assert.AreEqual(11,b.Snapshot().Get("support").anchor.x);
                Assert.AreEqual(10,Read(key).document.Get("support").anchor.x);
            }
            finally
            {
                session = a;
                if (File.Exists(file)) File.Delete(file);
            }
        }

        [Test]
        public void LiveReadOnlyLayerRecheckedOnEveryPath()
        {
            var sender = session;
            sender.Commit(sender.Preview(Move()));
            var exchange = sender.Export();
            session = Open("local");
            var ticket = session.Preview(Move());
            void Restrict(bool on)
            {
                initial.layers.Single(l => l.id=="grass").readOnlyReason = on ? "read only" : "";
                ResetSource(initial);
            }
            Restrict(true);
            RejectUnchanged(session,() => session.Commit(ticket));
            RejectUnchanged(session,() => session.Preview(Move()));
            RejectUnchanged(session,() => session.PreviewImport(exchange,ImportMode.Merge));
            Assert.False(session.Query(new Rect(11.5f,5.2f,0,0),new ViewContext()).Single().Selectable);
            Restrict(false);
            session.Commit(session.Preview(Move()));
            Restrict(true);
            RejectUnchanged(session,() => session.Undo(session.Version));
            Restrict(false);
            session.Undo(session.Version);
            Restrict(true);
            RejectUnchanged(session,() => session.Redo(session.Version));
            Restrict(false);
            session.Redo(session.Version);
            Assert.AreEqual(1,session.Cursor);
        }

        [Test]
        public void VisualOnlyWhitelistIncludesNoRoomMetadata()
        {
            RejectUnchanged(session,() => Replace(d => d.core=new Rect(1,1,5,5),true));
            RejectUnchanged(session,() => Replace(d => d.size.x++,true));
            RejectUnchanged(session,() => Replace(d => d.localToWorld=Matrix4x4.identity,true));
            RejectUnchanged(session,() => Replace(d => d.localToGrid=Matrix4x4.Translate(Vector3.right),true));
            RejectUnchanged(session,() => Replace(d => d.Get("tree").transform=Matrix4x4.Translate(Vector3.right),true));
            session.Commit(Replace(d =>
            {
                var grass=d.Get("grass");
                grass.visualOffset.x=.25f;
                grass.variant="sample";
                grass.visualKey="image";
            },true));
            Assert.AreEqual(.25f,session.Snapshot().Get("grass").visualOffset.x);
            Assert.AreEqual(1,session.Cursor);
        }

        [Test]
        public void IdentityAndSessionOwnership()
        {
            Assert.AreSame(session,EmberLevelEditSession.Open(key,session.Slot));
            var wrong=session.Key;
            wrong.placementId="other";
            Assert.Catch(() => EmberLevelEditSession.Open(wrong,"bad"));
            wrong=session.Key;
            wrong.contentGuidOrPath="Content.unity";
            Assert.Catch(() => EmberLevelEditSession.Open(wrong,"bad"));
            EmberLevelAdapters.Unregister(this);
            Assert.Catch(() => session.Preview(Move()));
        }
    }
}
