using System;
using System.IO;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberDraftRecoveryTests : EmberLevelEditSample, IEditRule
    {
        #region 内部参数
        private bool _sawRestore;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        void IEditRule.Evaluate(Document before,Document after,Impact impact)
        {
            if (!impact.members.Contains("spring") || after.Get("spring").anchor.x+.5f<=after.size.x) return;
            if (!impact.RestoresDraftPart("spring")) throw new InvalidDataException("机关越界");
            _sawRestore = true;
            impact.applyBlocks = impact.applyBlocks.Append("机关越界").ToArray();
        }

        private string Install(byte[] bytes)
        {
            var path = EmberLevelDraftStore.DraftPath(key,session.Slot);
            session.Dispose();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path,bytes);
            return path;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void SnapshotCopiesIsolateEveryNestedArray()
        {
            var source = new Document
            {
                groups = new[] { new Group { members = new[] { "a" } } },
                layers = new[] { new Layer() },
                properties = new[] { new Field() },
                parts = new[] { new Part
                {
                    fields = new[] { new Field() }, cells = new[] { new Cell() },
                    bindings = new[] { new Binding() }, path = new[] { Vector2.one }
                } }
            }.Copy();
            string before = Codec.Json(source);
            var copy = source.CloneSnapshot();
            Assert.AreEqual(before,Codec.Json(copy));
            copy.parts[0].cells[0].manual = "changed";
            copy.parts[0].fields[0].value = "changed";
            copy.parts[0].bindings[0].socket = "changed";
            copy.parts[0].path[0] = Vector2.zero;
            copy.groups[0].members[0] = "changed";
            copy.groups[0].id = "changed";
            copy.layers[0].order++;
            copy.properties[0].type = "changed";
            copy.parts[0].version++;
            Assert.AreEqual(before,Codec.Json(source));
        }

        [Test]
        public void CommitRechecksPreviewBlocksAndBranchesAfterUndo()
        {
            var plan = Replace(d=>d.size.x=48);
            plan.After.size.x = 36;
            session.Commit(plan);
            Assert.AreEqual(48,session.Snapshot().size.x);
            session.Undo(session.Version);
            session.Commit(Replace(d=>d.size.x=40));
            var saved = Codec.Unpack<Draft>(File.ReadAllBytes(EmberLevelDraftStore.DraftPath(key,session.Slot)));
            saved.Validate(key);
            Assert.AreEqual(1,saved.history.Length);
            Assert.AreEqual(2,saved.receipts.Length);
            var preview = saved.history[0];
            var next = saved.Fork();
            next.cursor = 0;
            next.current = Codec.Parse<Document>(saved.SnapshotAt(0));
            next.RecordCandidate("new","digest",session.Snapshot(),new Impact { members = new[] { "changed" } },preview);
            Assert.AreSame(preview.after,next.history[0].after);
            Assert.AreNotEqual(preview.impact,next.history[0].impact);
            next.Validate(key);
        }

        [TestCase("grass")]
        [TestCase("spring")]
        public void TrustedCopyUndoAndRedoRespectLocksAndRejectForeignOverflow(string id)
        {
            var home = session.Snapshot().Get(id).anchor;
            Vector2 away = new(37.5f,5);
            RejectUnchanged(session,()=>Replace(d=>d.Get(id).anchor=away));
            RejectUnchanged(session,()=>Replace(d=>{ d.size.x=25; d.Get(id).anchor=away; }));
            session.Commit(Replace(d=>d.size.x=48));
            session.Commit(Replace(d=>d.Get(id).anchor=away));
            session.Commit(Replace(d=>d.size.x=24));
            var overflow = Codec.Json(session.Snapshot());
            RejectUnchanged(session,()=>session.PreviewApply());
            Lock(37,5,id);
            RejectUnchanged(session,()=>session.SaveCopy("locked"));
            Assert.False(File.Exists(EmberLevelDraftStore.DraftPath(key,"locked")));
            protection = new Protection();
            session.SaveCopy("copy");
            Assert.AreEqual(3,session.Cursor);
            session = Open("copy");
            Assert.AreEqual(overflow,Codec.Json(session.Snapshot()));
            Assert.AreEqual(3,session.Cursor);
            RejectUnchanged(session,()=>session.PreviewApply());
            var foreign = session.Export();
            var receiver = Open("receiver");
            foreach (ImportMode mode in new[]{ImportMode.NewSlot,ImportMode.Merge})
                RejectUnchanged(receiver,()=>receiver.PreviewImport(foreign,mode));
            session.Commit(Replace(d=>d.Get(id).anchor=home));
            session.Dispose();
            session = Open("copy");
            Lock(37,5,id);
            RejectUnchanged(session,()=>session.Undo(session.Version));
            protection = new Protection();
            _sawRestore = false;
            session.Undo(session.Version);
            if (id=="spring") Assert.True(_sawRestore);
            Assert.AreEqual(overflow,Codec.Json(session.Snapshot()));
            RejectUnchanged(session,()=>session.PreviewApply());
            session.Redo(session.Version);
            Assert.AreEqual(home,session.Snapshot().Get(id).anchor);
            var hidden = session.Export();
            RejectUnchanged(receiver,()=>receiver.PreviewImport(hidden,ImportMode.NewSlot));
        }

        [Test]
        public void ForeignMiddleAndRedoFramesCannotHideStationaryOutsideShape()
        {
            session.Commit(Replace(d=>d.size.x=48));
            session.Commit(Replace(d=>d.Get("spring").anchor.x=23.75f));
            session.Commit(Replace(d=>d.size.x=24));
            session.Commit(Replace(d=>d.Get("spring").anchor.x=13.5f));
            var receiver = Open("receiver");
            void Reject()
            {
                var raw = session.Export();
                RejectUnchanged(receiver,()=>receiver.PreviewImport(raw,ImportMode.NewSlot));
                StringAssert.Contains("机关越界",Assert.Catch(()=>receiver.PreviewImport(raw,ImportMode.NewSlot)).Message);
            }
            Reject();
            session.Undo(session.Version);
            session.Undo(session.Version);
            Assert.AreEqual(2,session.Cursor);
            Reject();
        }

        [Test]
        public void FormalResizeChecksStationaryShapeWithoutWritingUnrelatedLocks()
        {
            session.Commit(Replace(d=>d.size.x=48));
            session.Commit(Replace(d=>d.Get("spring").anchor.x=23.75f));
            Confirm(session,session.PreviewApply());
            session.Commit(Replace(d=>d.size.x=24));
            RejectUnchanged(session,()=>session.PreviewApply());
            StringAssert.Contains("机关越界",Assert.Catch(()=>session.PreviewApply()).Message);
            Assert.AreEqual(48,session.AppliedSnapshot().size.x);
            session.Commit(Replace(d=>d.size.x=36));
            Lock(23,5,"spring");
            var valid = session.PreviewApply();
            CollectionAssert.DoesNotContain(valid.Impact.members,"spring");
            Confirm(session,valid);
            Assert.AreEqual(36,session.AppliedSnapshot().size.x);
        }

        [Test]
        public void ForeignFirstFrameCannotHideOutsideShapeBehindValidAnchor()
        {
            session.Commit(session.Preview(Move()));
            var forged = Codec.Unpack<Draft>(session.Export());
            var root = Codec.Parse<Document>(forged.SnapshotAt(0));
            root.Get("spring").anchor.x = root.size.x-.25f;
            forged.history[0].before = EmberDraftBlock.Encode(Codec.Json(root));
            var receiver = Open("first");
            var error = Assert.Catch(()=>receiver.PreviewImport(Codec.Pack(forged),ImportMode.NewSlot));
            StringAssert.Contains("机关越界",error.Message);
            Assert.AreEqual(0,receiver.Cursor);
        }

        [Test]
        public void NearLimitLegacyRollbackMigrateAndReplay()
        {
            var draft = Draft.Start(Read(key),session.Slot);
            draft.schema = 1;
            var next = initial.Copy();
            next.Get("tree").variant = "legacy";
            draft.history = new[] {new Step {id="legacy",digest="hash",cursor=1,version=4,
                before=Codec.Json(initial),after=Codec.Json(next),impact=Codec.Json(new Impact())}};
            draft.receipts = new[] {new Step {id="legacy",digest="hash",cursor=1,version=4}};
            draft.current = next;
            draft.cursor = 1;
            draft.version = 4;
            draft.imports = new[]{Convert.ToBase64String(new byte[18950000])};
            byte[] raw = Codec.Pack(draft);
            Assert.That(raw.Length,Is.InRange(25200000,25500000));
            var path = Install(raw);
            var backup = Codec.LegacyBackup(Codec.HashBytes(raw));
            Assert.False(File.Exists(backup));
            try
            {
                session = Open("original");
                StringAssert.Contains("预警",session.CapacityWarning);
                var plan = Replace(d=>d.Get("tree").variant="first");
                ApplyTransaction.AfterReplace = i=>{ if (i==1) throw new ApplyTransaction.Interrupted(); };
                Assert.Throws<ApplyTransaction.Interrupted>(()=>session.Commit(plan));
                ApplyTransaction.AfterReplace = null;
                EmberLevelEditSession.Recover(key);
                Assert.AreEqual(Codec.HashBytes(raw),ApplyTransaction.Stamp(path));
                Assert.AreEqual(1,session.Cursor);
                Assert.False(File.Exists(backup));
                session.Commit(plan);
                Assert.AreEqual(Codec.HashBytes(raw),ApplyTransaction.Stamp(backup));
                for (int i=0;i<12;i++) session.Commit(Replace(d=>d.Get("tree").variant="edit-"+i));
                Assert.IsEmpty(session.CapacityWarning);
                Assert.Less(new FileInfo(path).Length,raw.Length/4);
                session.Dispose();
                session = Open("original");
                Assert.AreEqual(14,session.HistoryCount);
                for (int i=0;i<14;i++) session.Undo(session.Version);
                Assert.True(Codec.Equal(initial,session.Snapshot()));
                for (int i=0;i<14;i++) session.Redo(session.Version);
                Assert.AreEqual("edit-11",session.Snapshot().Get("tree").variant);
                var saved = Codec.Unpack<Draft>(session.Export());
                Assert.AreEqual(2,saved.schema);
                Assert.AreEqual(14,saved.receipts.Length);
                Assert.AreEqual(18950000,EmberDraftBlock.Decode(saved.imports.Single()).Length);
                Assert.AreEqual("",saved.history.Last().before);
            }
            finally
            {
                if (!File.Exists(Codec.Root+"/pending.json") && ApplyTransaction.Stamp(backup)==Codec.HashBytes(raw))
                    File.Delete(backup);
            }
        }

        [Test]
        public void DamagedUnknownAndOversizedInputsPreserveLastGoodDraft()
        {
            session.Commit(session.Preview(Move()));
            var raw = session.Export();
            var bad = Codec.Unpack<Draft>(raw);
            bad.history[0].after = "00000001"+bad.history[0].after.Substring(8);
            RejectUnchanged(session,()=>session.PreviewImport(Codec.Pack(bad),ImportMode.Merge));
            bad.schema = 99;
            RejectUnchanged(session,()=>session.PreviewImport(Codec.Pack(bad),ImportMode.Merge));
            RejectUnchanged(session,()=>session.PreviewImport(new byte[Codec.LIMIT+1],ImportMode.Merge));
            var large = Codec.Unpack<Draft>(raw);
            large.imports = Enumerable.Repeat("02000000"+new string('0',64),5).ToArray();
            StringAssert.Contains("容量",Assert.Catch(()=>large.Validate(key)).Message);
            var error = Assert.Catch(()=>Replace(d=>d.Get("tree").variant=new string('草',11200000)));
            StringAssert.Contains("容量",error.Message);
            Assert.AreEqual(1,session.Cursor);
            session.Dispose();
            session = Open("original");
            Assert.AreEqual(Codec.HashBytes(raw),Codec.HashBytes(session.Export()));
            var bytes = Codec.Pack(bad);
            var path = Install(bytes);
            Assert.Catch(()=>Open("original"));
            Assert.AreEqual(Codec.HashBytes(bytes),ApplyTransaction.Stamp(path));
        }
        #endregion
    }
}
