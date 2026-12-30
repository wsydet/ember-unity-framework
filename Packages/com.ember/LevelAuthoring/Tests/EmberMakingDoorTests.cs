using System;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberMakingDoorTests
    {
        #region 内部方法
        private static RoomKey Room(string placement) => new()
        {
            adapterId="source",levelId="level",hostGuid="host",definitionGuid="definition",
            roomId="shared",placementId=placement
        };

        // A、B 双向，B 至下一章起始房 C 单向。实际项目按几何、方向及当前位置产生连接。
        private sealed class World : IEmberMakingDoorWorld
        {
            internal string RoomId="A",Target="B",Error;
            internal bool Blocked,Changed,FailAfter,ThrowOnFinish;
            internal int Reads,Finishes;
            internal EmberDoorContact Contact=EmberDoorContact.Enter;

            public EmberDoorContact ReadDoor(long gameBinding,out EmberDoorRequest request)
            {
                Reads++;
                request=Contact==EmberDoorContact.Enter
                    ? new EmberDoorRequest("run",Room(RoomId),"slot",3,gameBinding,Room(Target),RoomId+Target)
                    : null;
                return Contact;
            }

            public bool ValidateDoor(EmberDoorRequest request,bool entered) =>
                !Changed && !(entered && FailAfter) && request.EntryId is "AB" or "BA" or "BC" &&
                request.EntryId==request.Source.placementId+request.Target.placementId &&
                RoomId==(entered?request.Target:request.Source).placementId;

            public Vector2 Entry(string requestId,RoomKey target,string slot,Document document) =>
                Blocked?throw new InvalidOperationException("blocked"):new Vector2(4.5f,19);

            public Action EnterRoom(string requestId,RoomKey target,string slot,Document document,EmberMakingStart start)
            {
                string previous=RoomId;
                RoomId=target.placementId;
                return ()=>RoomId=previous;
            }

            public void FinishDoor(bool committed,string error)
            {
                Finishes++;
                Error=error;
                if (ThrowOnFinish) throw new InvalidOperationException("cleanup");
            }
        }

        private static void Cross(World world,EmberDoorRequest request)
        {
            request.Verify(world,false);
            var point=world.Entry(request.RequestId,request.Target,request.Slot,null);
            EmberMakingSession.VerifyRoomSwitch(
                ()=>world.EnterRoom(request.RequestId,request.Target,request.Slot,null,new EmberMakingStart {feet=point}),
                ()=>request.Verify(world,true),
                ()=>Assert.AreEqual(request.Source.placementId,world.RoomId));
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void UnregisteredTargetDoesNotCreateOrActivateRoom()
        {
            var workspace=EmberWorkbenchSession.Shared;
            var original=workspace.Room;
            var missing=Room(Guid.NewGuid().ToString("N"));
            Assert.Throws<InvalidOperationException>(()=>workspace.MakingTarget(null,null,missing,"slot",null));
            Assert.AreSame(original,workspace.Room);
        }

        [Test]
        public void ANewSessionRejectsThePreviousRequestEvenWithSameDraftVersion()
        {
            var world=new World();
            var oldSession=new EmberDoorGate();
            Assert.IsTrue(oldSession.Take(world,1,9,out var prior));
            var newSession=new EmberDoorGate();
            Assert.IsTrue(newSession.Take(world,1,10,out var current));
            Assert.IsFalse(prior.Matches("run",Room("A"),"slot",3,10));
            Assert.IsTrue(current.Matches("run",Room("A"),"slot",3,10));
            Assert.IsFalse(prior.Matches("new request",Room("A"),"slot",3,9));
        }

        [Test]
        public void RequestFreezesBothRoomsAndRejectsStaleOrForeignIdentity()
        {
            var a=Room("A");
            var b=Room("B");
            var request=new EmberDoorRequest("run",a,"slot",3,9,b,"AB");
            a.placementId="other";
            b.hostGuid="foreign";
            request.Source.roomId="other";
            request.Target.placementId="other";
            Assert.AreEqual("B",request.Target.placementId);
            Assert.IsTrue(request.Matches("run",Room("A"),"slot",3,9));
            Assert.IsFalse(request.Matches("prior",Room("A"),"slot",3,9));
            Assert.IsFalse(request.Matches("run",a,"slot",3,9));
            Assert.IsFalse(request.Matches("run",Room("A"),"other",3,9));
            Assert.IsFalse(request.Matches("run",Room("A"),"slot",4,9));
            Assert.IsFalse(request.Matches("run",Room("A"),"slot",3,10));
            foreach (var target in new[] {b,Room("A"),null})
                Assert.IsFalse(new EmberDoorRequest("run",Room("A"),"slot",3,9,target,"AB")
                    .Matches("run",Room("A"),"slot",3,9));
            Assert.IsFalse(new EmberDoorRequest("run",Room("A"),"slot",3,9,Room("B")," ")
                .Matches("run",Room("A"),"slot",3,9));
        }

        [Test]
        public void SameFrameAndHeldDirectionDoNotBounceEvenAcrossBindingChanges()
        {
            var world=new World();
            var gate=new EmberDoorGate();
            Assert.IsTrue(gate.Take(world,1,9,out var request));
            Cross(world,request);
            world.Target="A";
            Assert.IsFalse(gate.Take(world,1,10,out _));
            Assert.AreEqual(1,world.Reads);
            Assert.IsFalse(gate.Take(world,2,10,out _));
            world.Contact=EmberDoorContact.Hold;
            Assert.IsFalse(gate.Take(world,3,10,out _));
            world.Contact=EmberDoorContact.Enter;
            Assert.IsFalse(gate.Take(world,4,10,out _));
            world.Contact=EmberDoorContact.Outside;
            Assert.IsFalse(gate.Take(world,5,10,out _));
            world.Contact=EmberDoorContact.Enter;
            Assert.IsTrue(gate.Take(world,6,10,out request));
            Cross(world,request);
            Assert.AreEqual("A",world.RoomId);
        }

        [Test]
        public void CrossChapterConnectionRejectsReverseDirection()
        {
            var world=new World {RoomId="B",Target="C"};
            world.ReadDoor(9,out var next);
            Cross(world,next);
            world.Target="B";
            world.ReadDoor(10,out var reverse);
            Assert.Throws<InvalidOperationException>(()=>Cross(world,reverse));
            Assert.AreEqual("C",world.RoomId);
        }

        [TestCase("blocked")]
        [TestCase("changed")]
        [TestCase("postcheck")]
        public void RejectionKeepsSourceAndAllowsRetryAfterLeaving(string reason)
        {
            var world=new World {Blocked=reason=="blocked",Changed=reason=="changed",FailAfter=reason=="postcheck"};
            var gate=new EmberDoorGate();
            Assert.IsTrue(gate.Take(world,1,9,out var request));
            var error=Assert.Throws<InvalidOperationException>(()=>Cross(world,request));
            bool resumed=false;
            EmberDoorGate.Complete(world,error.Message,()=>resumed=true);
            Assert.IsTrue(resumed);
            Assert.AreEqual(error.Message,world.Error);
            Assert.AreEqual("A",world.RoomId);
            world.Blocked=world.Changed=world.FailAfter=false;
            Assert.IsFalse(gate.Take(world,2,9,out _));
            world.Contact=EmberDoorContact.Outside;
            Assert.IsFalse(gate.Take(world,3,9,out _));
            world.Contact=EmberDoorContact.Enter;
            Assert.IsTrue(gate.Take(world,4,9,out request));
            Cross(world,request);
            Assert.AreEqual("B",world.RoomId);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FailedRollbackOrMissingUndoRequiresStop(bool missing)
        {
            bool stopped=false;
            Action undo=()=>throw new InvalidOperationException("rollback");
            Assert.Throws<InvalidOperationException>(()=>EmberMakingSession.VerifyRoomSwitch(
                ()=>missing?null:undo,()=>throw new InvalidOperationException("verify"),()=>{},()=>stopped=true));
            Assert.IsTrue(stopped);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CleanupOrResumeFailurePropagatesWithoutSecondDecision(bool cleanup)
        {
            var world=new World {ThrowOnFinish=cleanup};
            int resumes=0;
            Assert.Throws<InvalidOperationException>(()=>EmberDoorGate.Complete(world,null,()=>
            {
                resumes++;
                throw new InvalidOperationException("resume");
            }));
            Assert.AreEqual(1,world.Finishes);
            Assert.AreEqual(cleanup?0:1,resumes);
        }
        #endregion
    }
}
