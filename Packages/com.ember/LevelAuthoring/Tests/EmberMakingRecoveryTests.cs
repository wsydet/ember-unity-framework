using System.IO;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>制作后验失败要还原原文，且不得覆盖第三方修改。</summary>
    public sealed class EmberMakingRecoveryTests : EmberLevelEditSample
    {
        #region 外部方法
        [TestCase(false)]
        [TestCase(true)]
        public void MissingIdentityLateRecoveryAndReopen(bool conflict)
        {
            ApplyTransaction.SimulateMissingIdentity=true;
            try
            {
                ExactBeforeImage(conflict);
                session.Dispose();
                session=Open("original");
                Assert.AreEqual(1,session.Cursor);
                TestContext.WriteLine("reopened "+session.MakingStamp());
            }
            finally { ApplyTransaction.SimulateMissingIdentity=false; }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExactBeforeImage(bool conflict)
        {
            session.Commit(session.Preview(Move()));
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            session.Dispose();
            var text=File.ReadAllText(path);
            var alternateLines=text.Contains("\r\n") ? text.Replace("\r\n","\n") : text.Replace("\n","\r\n");
            Assert.AreNotEqual(text,alternateLines);
            File.WriteAllText(path,alternateLines);
            var initial=File.ReadAllBytes(path);
            session=Open("original");
            var saved=session.CaptureMaking();
            session.Commit(session.Preview(Move("second")));
            if (conflict)
            {
                var candidate=File.ReadAllBytes(path);
                File.AppendAllText(path,"   ");
                var external=File.ReadAllBytes(path);
                var error=Assert.Throws<IOException>(()=>session.RestoreMaking(saved));
                Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                CollectionAssert.AreEqual(external,File.ReadAllBytes(path));
                foreach (var suffix in new[]{"before","candidate"})
                {
                    string prefix=(string)error.Data["makingPrefix"];
                    StringAssert.StartsWith(Path.Combine(Codec.Root,"making-"),prefix);
                    StringAssert.Contains(prefix,error.Message);
                    string copy=prefix+"-"+suffix+".json";
                    CollectionAssert.AreEqual(suffix=="before"?initial:candidate,File.ReadAllBytes(copy));
                    File.Delete(copy);
                }
                File.WriteAllBytes(path,initial);
                EmberLevelEditSession.Recover(key);
            }
            else
            {
                session.RestoreMaking(saved);
                CollectionAssert.AreEqual(initial,File.ReadAllBytes(path));
                session.Dispose();
                session=Open("original");
            }
            Assert.AreEqual(1,session.Cursor);
        }

#if UNITY_EDITOR_WIN
        [TestCase(false)]
        [TestCase(true)]
        public void MissingIdentityLateRecoveryAfterUnlock(bool existing)
        {
            ApplyTransaction.SimulateMissingIdentity=true;
            try { LateRollbackBlockedAtEntry(existing,false); }
            finally { ApplyTransaction.SimulateMissingIdentity=false; }
        }

        [TestCase(false,false)]
        [TestCase(false,true)]
        [TestCase(true,false)]
        [TestCase(true,true)]
        public void LateRollbackBlockedAtEntry(bool existing,bool committedMarker)
        {
            const string pending=Codec.Root+"/pending.json";
            if (existing) session.Commit(session.Preview(Move()));
            int cursor=session.Cursor;
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var saved=session.CaptureMaking();
            byte[] before=ApplyTransaction.Read(path);
            FileStream held=null;
            string prefix=null;
            try
            {
                if (committedMarker) ApplyTransaction.AfterCommit=()=>held=File.OpenRead(pending);
                session.Commit(session.Preview(Move("candidate")));
                var candidate=File.ReadAllBytes(path);
                if (!committedMarker) held=File.Open(Codec.Root+"/write.lock",FileMode.Open,FileAccess.ReadWrite,FileShare.None);
                Assert.AreEqual(committedMarker,File.Exists(pending));
                var error=Assert.Throws<IOException>(()=>session.RestoreMaking(saved));
                prefix=(string)error.Data["makingPrefix"];
                StringAssert.Contains(path,error.Message);
                Assert.True(File.Exists(prefix+"-pending.json"));
                Assert.AreEqual(existing,File.Exists(prefix+"-before.json"));
                if (existing) CollectionAssert.AreEqual(before,File.ReadAllBytes(prefix+"-before.json"));
                CollectionAssert.AreEqual(candidate,File.ReadAllBytes(prefix+"-candidate.json"));
                Assert.AreEqual(cursor,session.Cursor);
                session.Dispose();
                Assert.Catch(()=>Open("original"));
                Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                CollectionAssert.AreEqual(candidate,File.ReadAllBytes(path));
                TestContext.WriteLine($"before {Codec.HashBytes(before)} candidate {Codec.HashBytes(candidate)} late {ApplyTransaction.Stamp(prefix+"-pending.json")}");
            }
            finally
            {
                ApplyTransaction.AfterCommit=null;
                held?.Dispose();
            }
            Assert.Catch(()=>Open("original"));
            EmberLevelEditSession.Recover(key);
            Assert.False(File.Exists(pending));
            Assert.False(File.Exists(prefix+"-pending.json"));
            Assert.AreEqual(Codec.HashBytes(before),ApplyTransaction.Stamp(path));
            TestContext.WriteLine("restored "+ApplyTransaction.Stamp(path));
            if (existing) File.Delete(prefix+"-before.json");
            File.Delete(prefix+"-candidate.json");
            session=Open("original");
            Assert.AreEqual(cursor,session.Cursor);
            session.Commit(session.Preview(Move("fresh")));
            EmberLevelEditSession.Recover(key);
            Assert.AreEqual(cursor+1,session.Cursor);
            Assert.AreEqual(session.CaptureMaking().raw,File.ReadAllBytes(path));
        }
#endif
        #endregion
    }
}
