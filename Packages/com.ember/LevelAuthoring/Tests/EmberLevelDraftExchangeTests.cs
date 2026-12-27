using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberLevelDraftExchangeTests : EmberLevelEditSample
    {
        [TestCase(false)]
        [TestCase(true)]
        public void TargetBaselineSurvivesExchangeAndReopen(bool crlf)
        {
            session.Commit(session.Preview(Move()));
            Confirm(session,session.PreviewApply());
            session.Commit(session.Preview(Move("second")));
            session.Undo(session.Version);
            var raw=System.Text.Encoding.UTF8.GetString(session.Export()).Replace("\r\n","\n");
            if (crlf) raw=raw.Replace("\n","\r\n");
            ResetSource(initial);
            session=Open("target");
            Confirm(session,session.PreviewImport(System.Text.Encoding.UTF8.GetBytes(raw),ImportMode.NewSlot));
            var plan=session.PreviewApply();
            Assert.AreEqual(4,plan.Impact.members.Length);
            Assert.AreEqual(10,session.AppliedSnapshot().Get("support").anchor.x);
            Assert.AreEqual(9,plan.After.Get("support").anchor.x);
            Confirm(session,plan);
            session.Dispose();
            session=Open("target");
            Assert.AreEqual(9,session.Snapshot().Get("support").anchor.x);
            string stamp=ApplyTransaction.Stamp(second);
            Confirm(session,session.PreviewApply());
            Assert.AreEqual(stamp,ApplyTransaction.Stamp(second));
            session.Redo(session.Version);
            Assert.AreEqual(8,session.Snapshot().Get("support").anchor.x);
            Assert.AreEqual(9,session.AppliedSnapshot().Get("support").anchor.x);
        }

        [Test]
        public void MergeRetainsExternalFieldsRejectsConflictTamperAndWrongRoom()
        {
            session.Commit(session.Preview(Move()));
            var data=session.Export();
            initial.Get("support").variant="independent";
            ResetSource(initial);
            var target=Open("merge");
            var p=target.PreviewImport(data,ImportMode.Merge);
            Assert.AreEqual("independent",p.After.Get("support").variant);
            Confirm(target,p);
            Assert.AreEqual(1,target.Cursor);
            initial.Get("support").anchor.x=7;
            ResetSource(initial);
            var conflict=Assert.Catch(() => target.PreviewApply());
            StringAssert.Contains("support",conflict.Message);
            var wrong=Codec.Unpack<Draft>(data);
            wrong.key.roomId="other";
            Assert.Catch(() => target.PreviewImport(Codec.Pack(wrong),ImportMode.Merge));
            data[data.Length/2]^=1;
            Assert.Catch(() => target.PreviewImport(data,ImportMode.Merge));
            Assert.AreEqual(1,target.Cursor);
        }

        private void Grid()
        {
            var cells = (from x in Enumerable.Range(4,3) from y in Enumerable.Range(4,3)
                select new Cell {id=x+"-"+y,position=new Vector2Int(x,y)}).ToArray();
            initial.Get("body").cells=cells;
            Resolve(initial);
            ResetSource(initial);
            session=Open("grid");
            session.SetScope(new Scope());
        }

        private Plan Clear() => Replace(d =>
        {
            var p=d.Get("body");
            p.cells=p.cells.Where(c => c.id!="5-5").ToArray();
        });

        [Test]
        public void ActualNeighborProtectedDuringCommitHistoryImportAndApply()
        {
            Grid();
            var plan=Clear();
            Lock(4,5);
            StringAssert.Contains("4, 5",Assert.Catch(() => session.Commit(plan)).Message);
            Lock(3,5);
            session.Commit(plan);
            var data=session.Export();
            Lock(4,5);
            Assert.Catch(() => session.PreviewApply());
            Assert.Catch(() => session.Undo(session.Version));
            Assert.Catch(() => Open("merge").PreviewImport(data,ImportMode.Merge));
            Lock(3,5);
            session.Undo(session.Version);
            Assert.AreEqual(9,session.Snapshot().Get("body").cells.Length);
            Lock(4,5);
            Assert.Catch(() => session.Redo(session.Version));
            Assert.AreEqual(0,session.Cursor);
            Lock(3,5);
            session.Redo(session.Version);
            Assert.AreEqual(8,session.Snapshot().Get("body").cells.Length);
        }

        [Test]
        public void LockedImportAndBadDraftPreserveReceiverBytes()
        {
            session.Commit(session.Preview(Move()));
            var data=session.Export();
            var receiver=Open("new");
            var ticket=receiver.PreviewImport(data,ImportMode.NewSlot);
            Lock(9,4);
            Assert.Catch(() => Confirm(receiver,ticket));
            Assert.False(File.Exists(EmberLevelDraftStore.DraftPath(key,"new")));
            var path=EmberLevelDraftStore.DraftPath(key,"original");
            session.Dispose();
            var broken=Codec.Unpack<Draft>(data);
            broken.cursor=99;
            var bytes=Codec.Pack(broken);
            File.WriteAllBytes(path,bytes);
            Assert.Catch(() => Open("original"));
            CollectionAssert.AreEqual(bytes,File.ReadAllBytes(path));
        }

        [Test]
        public void ManualWarningTracksCellIdentityAndConflictingOccupancy()
        {
            Grid();
            session.Commit(Replace(d => d.Get("body").cells.Single(c => c.id=="5-5").manual="manual"));
            var move=Move("isolated",5,"body");
            move.cellIds=new[] {"5-5"};
            var p=session.Preview(move);
            StringAssert.Contains("10, 5",p.Impact.warnings.Single());
            session.SetScope(new Scope {linked=true});
            Assert.IsEmpty(session.Preview(Move("all",5)).Impact.warnings);
            Assert.Catch(() => Replace(d => d.Get("body").cells[0].position=new Vector2Int(5,5)));
        }
    }
}
