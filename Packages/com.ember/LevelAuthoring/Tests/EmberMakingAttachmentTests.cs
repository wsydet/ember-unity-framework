using System;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberMakingAttachmentTests
    {
        #region 内部方法
        private sealed class World : EmberSampleWorld,IEmberAttachedGameWorld
        {
            public override IEmberMakingStore Store { get; }=new EmberWorkbenchSample.MemoryStore(Guid.NewGuid().ToString("N"));
            public object RoomInstance { get; set; }=new();
            public object Player { get; set; }=new();
            public Vector2 PlayerFeet { get; set; }=Vector2.one;
            internal int releases,checks;
            internal bool replace;
            public override void Verify(Document doc)
            {
                checks++;
                doc.size=Vector2.zero;
                if (replace) Player=new object();
            }
            void IDisposable.Dispose() => releases++;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void LiveMotionKeepsBindingButRecreatedRoomRevokesIt()
        {
            var world=new World();
            var doc=new Document {size=Vector2.one};
            using (var lease=new EmberGameAttachment(world,null))
            {
                lease.Verify(doc);
                Assert.AreEqual(Vector2.one,doc.size);
                world.PlayerFeet+=Vector2.right;
                Assert.IsTrue(lease.Current());
                Assert.Throws<ArgumentException>(()=>new EmberGameAttachment(world,world));
                Assert.IsTrue(world.Store.IsIsolated);
                world.RoomInstance=new object();
                Assert.IsFalse(lease.Current());
                Assert.Throws<InvalidOperationException>(()=>lease.Verify(doc));
                Assert.AreEqual(1,world.checks);
            }
            Assert.AreEqual(1,world.releases);
            Assert.IsFalse(world.Store.IsIsolated);
        }

        [Test]
        public void RebirthDuringVerificationRejectsWorldAndReleasesOnce()
        {
            var world=new World {replace=true};
            var game=new EmberGameAttachment(world,null);
            using (game) Assert.Throws<InvalidOperationException>(()=>game.Verify(new Document()));
            game.Dispose();
            Assert.AreEqual(1,world.releases);
            Assert.IsFalse(world.Store.IsIsolated);
        }

        [Test]
        public void EditModeRejectsGameAndConsumesNewLease()
        {
            var world=new World();
            Assert.Throws<InvalidOperationException>(()=>EmberLevelTrialSession.AttachGame(new RoomKey(),
                Guid.NewGuid().ToString("N"),world));
            Assert.AreEqual(1,world.releases);
            Assert.IsFalse(world.Store.IsIsolated);
        }

        [Test]
        public void LocalSlotCannotAliasDefaultDraft()
        {
            var id=Guid.NewGuid();
            Assert.AreEqual("live-"+id.ToString("N"),EmberLevelTrialSession.GameSlot(id.ToString("N").ToUpperInvariant()));
            Assert.Throws<ArgumentException>(()=>EmberLevelTrialSession.GameSlot("default"));
        }
        #endregion
    }
}
