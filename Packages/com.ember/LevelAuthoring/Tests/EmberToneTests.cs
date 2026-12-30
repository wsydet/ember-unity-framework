using System;
using System.IO;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberToneTests : EmberLevelEditSample
    {
        private static EmberToneSettings Choice(string id) =>
            new() {mode=EmberToneMode.Explicit,toneId=id};

        [Test]
        public void ChapterChangeOnlyAffectsInheritedFields()
        {
            using var sample=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            var catalog=((IEmberToneWorld)sample).Catalog;
            var chapter=Choice("T-A");
            var first=new EmberToneSettings {background="沙丘"};
            var second=Choice("T-B");
            second.effect=EmberTone.OFF;
            var third=new EmberToneSettings {mode=EmberToneMode.None};
            Assert.AreEqual("金光",catalog.Resolve(chapter,first).Effect);
            chapter.background="沙丘";
            Assert.AreEqual("雪原",catalog.Resolve(chapter,second).Background);
            Assert.AreEqual(EmberTone.OFF,catalog.Resolve(chapter,second).Effect);
            chapter=Choice("T-B");
            var changed=catalog.Resolve(chapter,first);
            Assert.AreEqual("夜色",changed.Effect);
            Assert.AreEqual("沙丘",changed.Background);
            Assert.AreEqual("房间",changed.BackgroundSource);
            first.background="";
            Assert.AreEqual("雪原",catalog.Resolve(chapter,first).Background);
            Assert.IsNull(catalog.Resolve(chapter,third).ToneId);
            Assert.IsNull(catalog.Resolve(chapter,third).Background);
            Assert.AreEqual(EmberTone.OFF,catalog.Resolve(chapter,second).Effect);
            second.effect="missing";
            StringAssert.Contains("missing",catalog.Resolve(chapter,second).Warning);
            StringAssert.Contains("lost",catalog.Resolve(chapter,Choice("lost")).Warning);
            Assert.True(catalog.Resolve(chapter,null).Legacy);
        }

        [Test]
        public void RoomDraftPreservesLegacyUndoRedoReopenAndMixedParts()
        {
            var before=session.Snapshot();
            Assert.IsNull(EmberTone.Read(before));
            var value=Choice("T-B");
            value.effect=EmberTone.OFF;
            session.Commit(Replace(doc=>EmberTone.Write(doc,value)));
            Assert.AreEqual(1,session.HistoryCount);
            var saved=session.Snapshot();
            Assert.AreEqual("manual-1",saved.Get("body").cells[2].manual);
            Assert.AreEqual(Codec.Json(before.Get("spring")),Codec.Json(saved.Get("spring")));
            session.Undo(session.Version);
            Assert.True(Codec.Equal(before,session.Snapshot()));
            session.Redo(session.Version);
            session.Dispose();
            session=Open("original");
            Assert.True(Codec.Equal(saved,session.Snapshot()));
            Assert.AreEqual(EmberTone.OFF,EmberTone.Read(session.Snapshot()).effect);
            Assert.False(new EmberWorkspaceCommands().SetRoomTone(value).Accepted);
        }

        [Test]
        public void CatalogUsesConcreteVariantAndKeepsUnrelatedReferences()
        {
            using var sample=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            var catalog=((IEmberToneWorld)sample).Catalog;
            Assert.True(catalog.Query("地形","T-B").Single().Universal);
            var a=catalog.Query("交互物","T-A").Single();
            var b=catalog.Query("交互物","T-B").Single();
            Assert.AreEqual(a.FamilyId,b.FamilyId);
            Assert.AreNotEqual(a.VariantId,b.VariantId);
            Assert.AreEqual(b,catalog.Find(b.Key));
            Assert.AreEqual(2,catalog.Query("交互物",null).Length);
            Assert.AreEqual(b,catalog.Query("交互物",null,"BLUE").Single());
            var doc=Example();
            var item=doc.Get("spring");
            item.variant=b.VariantId;
            item.blueprintId="shared";
            item.blueprintHash="original";
            var frozen=Codec.Json(item);
            EmberTone.Write(doc,Choice("T-A"));
            Assert.AreEqual(frozen,Codec.Json(item));
        }

        [Test]
        public void ChapterUndoRedoCreateAndReopenRejectStaleWrite()
        {
            string suffix="-"+Guid.NewGuid().ToString("N");
            string folder="UserSettings/Ember/LevelWorkbenchSample"+suffix;
            string file=folder+"/chapters.settings";
            Assert.False(Directory.Exists(folder));
            try
            {
                using var sample=new EmberWorkbenchSample(suffix);
                var world=(IEmberToneWorld)sample;
                var view=new EmberWorkspaceContext {Stamp=new EmberWorkspaceStamp {Room="arc",Source=sample.Id}};
                var original=world.Chapter(view);
                void Change(EmberToneOperation op) => world.Change(view,world.Chapter(view),op,Choice("T-B"));
                Change(EmberToneOperation.Chapter);
                Assert.Throws<InvalidOperationException>(()=>world.Change(view,original,EmberToneOperation.Chapter,Choice("T-A")));
                Change(EmberToneOperation.UndoChapter);
                Assert.AreEqual("T-A",world.Chapter(view).Settings.toneId);
                Change(EmberToneOperation.RedoChapter);
                Change(EmberToneOperation.Create);
                using var reopened=new EmberWorkbenchSample(suffix);
                Assert.AreEqual("T-B",((IEmberToneWorld)reopened).Chapter(view).Settings.toneId);
                Assert.AreEqual("T-B",EmberTone.Read(reopened.Read(reopened.Rooms.Last().key).document).toneId);
                view.Stamp.Room="deck";
                Assert.AreEqual("2",world.Chapter(view).Id);
                Assert.IsNull(EmberTone.Read(reopened.Read(reopened.Rooms.First().key).document));
            }
            finally
            {
                if (!File.Exists(Codec.Root+"/pending.json") && File.Exists(file)) File.Delete(file);
                if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            }
        }
    }
}
