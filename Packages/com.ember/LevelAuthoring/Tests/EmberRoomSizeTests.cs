using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Edge = Ember.LevelAuthoring.Editor.EmberRoomGraphConnection;
using Service = Ember.LevelAuthoring.Editor.EmberRoomGraphService;
using Asset = Ember.LevelAuthoring.Tests.EmberRoomGraphTestAsset;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberRoomSizeTests : EmberLevelEditSample,IEmberWorkbenchSource,IEmberRoomGeometry
    {
        private bool _block,_old,_restrict;
        private EmberRoomGeometry Rule => new(this,key);
        public EmberRoomEntry[] Rooms => new[] {new EmberRoomEntry {key=key}};
        public EmberWorkbenchExtension[] Extensions(RoomKey room) => Array.Empty<EmberWorkbenchExtension>();
        public EmberCanvasStyle Style(RoomKey room,Part part,Shape shape) => new();
        public EmberCanvasFrame Frame(RoomKey room,Document doc) => new();
        IEditRule[] IEmberLevelEditProvider.Rules(RoomKey room) => _restrict
            ? new IEditRule[] {this,Rule,new SameGeometry()} : new IEditRule[] {this,Rule};
        SourceSnapshot IEmberLevelEditProvider.Read(RoomKey room)
        {
            var result=Read(room);
            var reference=Codec.Copy(room);
            reference.graphGuid="second";
            result.references=new[]{reference};
            return result;
        }
        public EmberRoomSizes Sizes(RoomKey room,string version,Document doc) => new() {
            current=EmberRoomGeometry.Stored(doc)??new EmberRoomModel {id="single",screens=Vector2Int.one},
            version=_old?"legacy":version,minimum=Vector2Int.one,maximum=new Vector2Int(4,3),
            customId="size",choices=new[]{new EmberRoomModel {id="single",screens=Vector2Int.one}}};
        public Rect Core(RoomKey room,string version,EmberRoomModel model,out Vector2 size)
        {
            size=Vector2.Scale(model.screens,new Vector2(24,12));
            return model.screens==Vector2Int.one ? new Rect(0,0,24,12) : new Rect(Vector2.one,size-Vector2.one*2);
        }
        public Field[] Remap(RoomKey room,Document doc,EmberRoomModel model,Vector2 delta) => Array.Empty<Field>();
        public bool AbsolutePath(RoomKey room,Part part) => false;
        public EmberCanvasIssue[] Inspect(RoomKey room,Document doc) => _block && room.graphGuid=="second"
            ? new[]{new EmberCanvasIssue {message="相邻冲突"}}:Array.Empty<EmberCanvasIssue>();

        private sealed class SameGeometry : IEditRule
        {
            public void Expand(Document before, Command command, Document candidate) { }
            public void Resolve(Document candidate) { }
            public void Evaluate(Document before, Document after, Impact impact) =>
                EmberRoomGeometry.RequireSameGeometry(before,after);
        }

        [Test]
        public void CandidateOnlyBoundary()
        {
            var cmd=Rule.Resize(session,"size",new Vector2Int(2,1));
            var plan=session.Preview(cmd);
            // 只在 EditMode 额外施加同一限制，不替换编辑器状态或制作授权。
            _restrict=true;
            try
            {
                RejectUnchanged(session,()=>session.Commit(plan));
                RejectUnchanged(session,()=>session.Preview(cmd));
                RejectUnchanged(session,()=>Replace(d=>EmberRoomGeometry.Set(d,EmberRoomGeometry.MODEL,
                    Codec.Json(new EmberRoomModel {id="single",screens=Vector2Int.one}))));
                RejectUnchanged(session,()=>Replace(d=>d.localToWorld=Matrix4x4.identity));
                Assert.AreEqual(new Vector2Int(2,1),Rule.Remember(session,"size",new Vector2Int(2,1)).screens);
            }
            finally { _restrict=false; }
            session.Commit(session.Preview(cmd));
            _restrict=true;
            try
            {
                RejectUnchanged(session,()=>session.Undo(session.Version));
                session.Commit(session.Preview(Move()));
                session.Undo(session.Version);
                Assert.AreEqual(1,session.Cursor);
                RejectUnchanged(session,()=>session.Undo(session.Version));
            }
            finally { _restrict=false; }
            session.Undo(session.Version);
            _restrict=true;
            try { RejectUnchanged(session,()=>session.Redo(session.Version)); }
            finally { _restrict=false; }
            TestContext.WriteLine("EditMode additional geometry restriction. Draft "+session.Version+" cursor "+session.Cursor);
        }

        [Test]
        public void AnchorAndProtection()
        {
            _block=_old=false;
            session.Commit(session.Preview(Move()));
            var old=session.Snapshot();
            var saved=Codec.Copy(Rule.Remember(session,"size",new Vector2Int(1,2)));
            Assert.AreEqual(1,session.Cursor);
            TestContext.WriteLine("intent "+Codec.Json(saved));
            var next=Rule.Resize(session,saved);
            var plan=session.Preview(next);
            Lock(11,16);
            RejectUnchanged(session,()=>session.Commit(plan));
            protection.cells=Array.Empty<Address>();
            _block=true;
            plan=session.Preview(next);
            StringAssert.Contains("second",plan.Impact.applyBlocks.Single());
            session.Commit(plan);
            RejectUnchanged(session,()=>Rule.Resize(session,saved));
            RejectUnchanged(session,()=>session.PreviewApply());
            var doc=session.Snapshot();
            foreach (var part in old.parts)
            {
                var current=doc.Get(part.id);
                Assert.AreEqual(old.localToWorld.MultiplyPoint3x4(part.anchor),doc.localToWorld.MultiplyPoint3x4(current.anchor));
                Assert.IsTrue(Codec.Equal(part.bindings,current.bindings));
            }
            var manual=doc.Get("body").cells.Single(c=>c.id=="c12");
            Assert.AreEqual(new Vector2Int(11,16),manual.position);
            Assert.AreEqual("manual-1",manual.manual);
            Assert.AreEqual(17,manual.seed);
            Assert.AreEqual(10.25f,doc.Get("grass").anchor.x);
            Assert.AreEqual(.125f,doc.Get("grass").visualOffset.x);
            Assert.AreEqual(12.5f,doc.Get("spring").anchor.x);
            Assert.AreEqual(new Vector2(14,17),doc.groups.Single().pivot);
            TestContext.WriteLine("translated "+Codec.Json(doc));
            _block=false;
            session.Undo(session.Version);
            Assert.IsTrue(Codec.Equal(old,session.Snapshot()));
            session.Redo(session.Version);
            Assert.IsTrue(Codec.Equal(doc,session.Snapshot()));
            session.Undo(session.Version);
            Assert.AreEqual(default(Rect),session.Snapshot().core);
            RejectUnchanged(session,()=>Rule.Resize(session,"size",new Vector2Int(int.MaxValue,2)));
            _old=true;
            RejectUnchanged(session,()=>Rule.Resize(session,"size",Vector2Int.one));
            _old=false;
        }
    }
}
