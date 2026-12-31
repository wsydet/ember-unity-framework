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
    public sealed class EmberLevelApplyTransactionTests : EmberLevelEditSample
    {
        private const string PENDING=Codec.Root+"/pending.json";

        [Test]
        public void StampAlwaysReadsSameSizeReplacementAndKeepsSnapshotsPrivate()
        {
            var data=new byte[157411];
            data[0]=42;
            File.WriteAllBytes(source,data);
            var time=File.GetLastWriteTimeUtc(source);
            var snapshot=ApplyTransaction.Read(source);
            Assert.AreEqual(Codec.HashBytes(data),ApplyTransaction.Stamp(source));
            data[data.Length-1]=7;
            File.WriteAllBytes(source,data);
            File.SetLastWriteTimeUtc(source,time);
            Assert.AreEqual(Codec.HashBytes(data),ApplyTransaction.Stamp(source));
            Assert.AreEqual(42,snapshot[0]);
            Assert.AreEqual(0,snapshot[snapshot.Length-1]);
            File.WriteAllBytes(second,new byte[data.Length]);
            var hashes=new string[12];
            System.Threading.Tasks.Parallel.For(0,hashes.Length,i =>
                hashes[i]=ApplyTransaction.Stamp(i%2==0 ? source : second));
            for (int i=0;i<hashes.Length;i++)
                Assert.AreEqual(Codec.HashBytes(File.ReadAllBytes(i%2==0 ? source : second)),hashes[i]);
        }

        [Test]
        public void StampDistinguishesEmptyMissingAndInvalidPaths()
        {
            File.WriteAllBytes(second,Array.Empty<byte>());
            Assert.AreEqual(Codec.HashBytes(Array.Empty<byte>()),ApplyTransaction.Stamp(second));
            File.Delete(second);
            Assert.AreEqual("absent",ApplyTransaction.Stamp(second));
            foreach (var prefix in new[]{"../","./","UserSettings//","bad:/","bad./","bad /"})
                Assert.Throws<IOException>(()=>ApplyTransaction.Stamp(prefix+source));
        }

        [Test]
        public void ConcurrentStagingNamesStayShortAndDistinct()
        {
            var path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var directory=Path.GetDirectoryName(path);
            var backup=Path.Combine(directory,"discard-"+Guid.NewGuid().ToString("N")+".json");
            var names=new string[64];
            System.Threading.Tasks.Parallel.For(0,names.Length,i =>
                names[i]=ApplyTransaction.TemporaryPath(i%2==0 ? path : backup));
            Assert.AreEqual(names.Length,names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            foreach (var name in names)
            {
                Assert.AreEqual(directory,Path.GetDirectoryName(name));
                Assert.LessOrEqual(name.Length,backup.Length);
            }
        }

        [Test]
        public void DiscardAfterRedoBacksUpOnceAndReimportsHistory()
        {
            session.Commit(session.Preview(Move()));
            session.Undo(session.Version);
            var edit=Open("import");
            Confirm(edit,edit.PreviewImport(session.Export(),ImportMode.NewSlot));
            edit.Redo(edit.Version);
            edit.Dispose();
            edit=Open("import");
            string path=EmberLevelDraftStore.DraftPath(key,edit.Slot);
            var before=File.ReadAllBytes(path);
            var stale=edit.PreviewDiscard();
            var plan=edit.PreviewDiscard();
            RejectUnchanged(edit,()=>edit.Confirm(plan,"wrong"));
            Assert.IsEmpty(Directory.GetFiles(Path.GetDirectoryName(path),"discard-*.json"));
            Confirm(edit,plan);
            Assert.True(Confirm(edit,plan).Duplicate);
            RejectUnchanged(edit,()=>Confirm(edit,stale));
            var backup=Directory.GetFiles(Path.GetDirectoryName(path),"discard-*.json").Single();
            var bytes=File.ReadAllBytes(backup);
            CollectionAssert.AreEqual(before,bytes);
            try
            {
                edit.Dispose();
                edit=Open("import");
                Assert.Zero(edit.Cursor);
                Assert.Zero(edit.HistoryCount);
                Assert.AreEqual(Codec.Hash(initial),Codec.Hash(edit.Snapshot()));
                var copy=Open("restored");
                Confirm(copy,copy.PreviewImport(bytes,ImportMode.NewSlot));
                copy.Dispose();
                copy=Open("restored");
                Assert.AreEqual(1,copy.Cursor);
                Assert.AreEqual(9,copy.Snapshot().Get("support").anchor.x);
                copy.Undo(copy.Version);
                Assert.AreEqual(10,copy.Snapshot().Get("support").anchor.x);
                Assert.False(File.Exists(PENDING));
            }
            finally { if (!File.Exists(PENDING) && File.ReadAllBytes(backup).SequenceEqual(before)) File.Delete(backup); }
        }

        [TestCase(0,false)]
        [TestCase(0,true)]
        [TestCase(1,true)]
        public void FailedDiscardRestoresOriginalHistory(int stop,bool crash)
        {
            session.Commit(session.Preview(Move()));
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var before=File.ReadAllBytes(path);
            var plan=session.PreviewDiscard();
            ApplyTransaction.AfterReplace=index =>
            {
                if (index!=stop) return;
                if (crash) throw new ApplyTransaction.Interrupted();
                throw new IOException("discard");
            };
            try
            {
                if (crash) Assert.Throws<ApplyTransaction.Interrupted>(()=>Confirm(session,plan));
                else Assert.AreEqual("discard",Assert.Throws<IOException>(()=>Confirm(session,plan)).Message);
                Assert.AreEqual(crash,File.Exists(PENDING));
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                EmberLevelEditSession.Recover(key);
            }
            Assert.False(File.Exists(PENDING));
            Assert.IsEmpty(Directory.GetFiles(Path.GetDirectoryName(path),"discard-*.json"));
            CollectionAssert.AreEqual(before,File.ReadAllBytes(path));
            session.Dispose();
            session=Open("original");
            Assert.AreEqual(1,session.Cursor);
            session.Undo(session.Version);
            session.Redo(session.Version);
            Assert.AreEqual(9,session.Snapshot().Get("support").anchor.x);
        }

        [TestCase(false,false)]
        [TestCase(false,true)]
        [TestCase(true,false)]
        [TestCase(true,true)]
        public void MissingIdentityRequiresConfirmedProgress(bool external,bool crash)
        {
            ApplyTransaction.SimulateMissingIdentity=true;
            try
            {
                if (external) UnattemptedIdenticalCandidateRemainsExternal(false,crash);
                else RollbackOrRecoverAfterReplacement(crash);
                Assert.False(File.Exists(PENDING));
                TestContext.WriteLine($"recovered {ApplyTransaction.Stamp(source)} cursor {session.Cursor}");
            }
            finally { ApplyTransaction.SimulateMissingIdentity=false; }
        }

        [Test]
        public void MissingIdentityInterruptionBeforeProgressKeepsUncertainWrite()
        {
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            byte[] candidate=null;
            ApplyTransaction.SimulateMissingIdentity=true;
            ApplyTransaction.BeforeProgress=()=>
            {
                candidate=File.ReadAllBytes(path);
                throw new ApplyTransaction.Interrupted();
            };
            try
            {
                Assert.Throws<ApplyTransaction.Interrupted>(()=>session.Commit(session.Preview(Move())));
                string marker=ApplyTransaction.Stamp(PENDING);
                StringAssert.Contains("未确认本次落位",Assert.Throws<IOException>(()=>EmberLevelEditSession.Recover(key)).Message);
                Assert.AreEqual(marker,ApplyTransaction.Stamp(PENDING));
                CollectionAssert.AreEqual(candidate,File.ReadAllBytes(path));
                Assert.Zero(session.Cursor);
                TestContext.WriteLine($"uncertain {ApplyTransaction.Stamp(path)} marker {marker}");
            }
            finally
            {
                ApplyTransaction.BeforeProgress=null;
                try
                {
                    // 所有者已确认本随机测试槽的前像缺失，手工恢复再解冻。
                    if (candidate!=null && File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(candidate))
                        File.Delete(path);
                    EmberLevelEditSession.Recover(key);
                }
                finally { ApplyTransaction.SimulateMissingIdentity=false; }
            }
            Assert.False(File.Exists(PENDING));
            Assert.False(File.Exists(path));
        }

#if UNITY_EDITOR_WIN
        [TestCase("release")]
        [TestCase("held")]
        [TestCase("external")]
        [TestCase("candidate")]
        [TestCase("swap")]
        public void WindowsDeleteSharing(string mode)
        {
            session.Commit(session.Preview(Move()));
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var original=File.ReadAllBytes(path);
            var plan=session.Preview(Move("next"));
            string staged=null;
            byte[] candidate=null;
            int conflicts=0;
            using var held=File.OpenRead(path);
            ApplyTransaction.OnConflict=(target,temp,code)=>
            {
                if (target!=path) return;
                conflicts++;
                staged=temp;
                candidate=File.ReadAllBytes(temp);
                TestContext.WriteLine($"{mode} {code:X8} {conflicts} {ApplyTransaction.Stamp(path)} -> {Codec.HashBytes(candidate)}");
                if (mode=="held") return;
                held.Dispose();
                if (mode=="external") File.AppendAllText(path," ");
                if (mode=="candidate")
                {
                    File.Move(path,path+".held");
                    File.WriteAllBytes(path,candidate);
                }
                if (mode=="swap")
                {
                    File.Move(temp,temp+".original");
                    File.WriteAllBytes(temp,candidate);
                }
            };
            try
            {
                if (mode=="release")
                {
                    session.Commit(plan);
                    Assert.AreEqual(2,session.Cursor);
                    CollectionAssert.AreEqual(candidate,File.ReadAllBytes(path));
                }
                else
                {
                    var error=Assert.Catch(()=>session.Commit(plan));
                    TestContext.WriteLine(error.Message);
                    Assert.AreEqual(1,session.Cursor);
                    if (mode=="candidate")
                    {
                        Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                        CollectionAssert.AreEqual(candidate,File.ReadAllBytes(path));
                        CollectionAssert.AreEqual(original,File.ReadAllBytes(path+".held"));
                    }
                    else if (mode=="external")
                    {
                        Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                        CollectionAssert.AreEqual(original.Concat(new byte[]{32}),File.ReadAllBytes(path));
                    }
                    else CollectionAssert.AreEqual(original,File.ReadAllBytes(path));
                    if (mode=="swap")
                    {
                        StringAssert.Contains(staged,error.Message);
                        CollectionAssert.AreEqual(candidate,File.ReadAllBytes(staged));
                    }
                }
                Assert.AreEqual(mode=="held"?3:1,conflicts);
                Assert.AreEqual(mode=="swap",File.Exists(staged));
                Assert.AreEqual(mode=="external" || mode=="candidate",File.Exists(PENDING));
            }
            finally
            {
                ApplyTransaction.OnConflict=null;
                held.Dispose();
                if (mode=="candidate" && File.Exists(path+".held") && File.ReadAllBytes(path).SequenceEqual(candidate))
                {
                    File.Delete(path);
                    File.Move(path+".held",path);
                    EmberLevelEditSession.Recover(key);
                }
                if (mode=="swap" && staged!=null && File.Exists(staged+".original"))
                {
                    File.Delete(staged);
                    File.Delete(staged+".original");
                }
                if (mode=="external" && File.ReadAllBytes(path).SequenceEqual(original.Concat(new byte[]{32})))
                {
                    File.WriteAllBytes(path,original);
                    EmberLevelEditSession.Recover(key);
                }
            }
            if (mode=="held") session.Commit(plan);
            session.Dispose();
            session=Open("original");
            Assert.AreEqual(mode=="held" || mode=="release"?2:1,session.Cursor);
            session.Undo(session.Version);
        }

        [Test]
        public void PublishFailureWithBlockedRollbackNeedsRecovery()
        {
            session.Commit(session.Preview(Move()));
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var before=File.ReadAllBytes(path);
            var after=before.Concat(new byte[]{32}).ToArray();
            var item=ApplyTransaction.Stage(key,path,Codec.HashBytes(before),after,true);
            FileStream held=null;
            try
            {
                var error=Assert.Throws<AggregateException>(()=>ApplyTransaction.Write(key,session.Slot,
                    new List<ApplyTransaction.Item>{item},()=>
                    {
                        held=File.OpenRead(path);
                        throw new IOException("publish");
                    },null));
                TestContext.WriteLine(error.Message);
                CollectionAssert.AreEqual(after,File.ReadAllBytes(path));
                Assert.True(File.Exists(PENDING));
                Assert.Catch(()=>session.Undo(session.Version));
                Assert.Catch(()=>EmberLevelEditSession.Recover(key));
            }
            finally
            {
                held?.Dispose();
                EmberLevelEditSession.Recover(key);
            }
            CollectionAssert.AreEqual(before,File.ReadAllBytes(path));
            Assert.False(File.Exists(PENDING));
            Assert.AreEqual(1,session.Cursor);
            TestContext.WriteLine("recovered "+ApplyTransaction.Stamp(path));
        }
#endif

        [TestCase(false,false)]
        [TestCase(false,true)]
        [TestCase(true,false)]
        [TestCase(true,true)]
        public void UnattemptedIdenticalCandidateRemainsExternal(bool existing,bool crash)
        {
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            if (existing) session.Commit(session.Preview(Move()));
            int cursor=session.Cursor;
            byte[] before=ApplyTransaction.Read(path);
            byte[] first=File.ReadAllBytes(source);
            byte[] candidate={17,33,49};
            var items=new List<ApplyTransaction.Item>
            {
                ApplyTransaction.Stage(key,source,Codec.HashBytes(first),first.Concat(new byte[]{32}).ToArray()),
                ApplyTransaction.Stage(key,path,Codec.HashBytes(before),candidate,true)
            };
            ApplyTransaction.AfterReplace=index=>
            {
                Assert.Zero(index);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (existing) File.Move(path,path+".held");
                File.WriteAllBytes(path,candidate);
                if (crash) throw new ApplyTransaction.Interrupted();
                throw new IOException("external");
            };
            try
            {
                var error=Assert.Catch(()=>ApplyTransaction.Write(key,session.Slot,items,null,null));
                Assert.AreEqual(crash?typeof(ApplyTransaction.Interrupted):typeof(AggregateException),error.GetType());
                Assert.True(File.Exists(PENDING));
                Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                CollectionAssert.AreEqual(candidate,File.ReadAllBytes(path));
                Assert.AreEqual(cursor,session.Cursor);
                TestContext.WriteLine($"untouched {ApplyTransaction.Stamp(path)} pending {ApplyTransaction.Stamp(PENDING)}");
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                if (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(candidate))
                {
                    File.Delete(path);
                    if (existing) File.Move(path+".held",path);
                }
                EmberLevelEditSession.Recover(key);
            }
            CollectionAssert.AreEqual(first,File.ReadAllBytes(source));
            Assert.AreEqual(Codec.HashBytes(before),ApplyTransaction.Stamp(path));
            Assert.False(File.Exists(PENDING));
            session.Dispose();
            session=Open("original");
            Assert.AreEqual(cursor,session.Cursor);
        }

        [Test]
        public void ChangedMarkerSurvivesCommitAndRecovery()
        {
            byte[] marker=null;
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            ApplyTransaction.AfterReplace=_=>
            {
                marker=File.ReadAllBytes(PENDING);
                File.AppendAllText(PENDING,"!");
            };
            try
            {
                Assert.Throws<AggregateException>(()=>session.Commit(session.Preview(Move())));
                var after=File.ReadAllBytes(path);
                Assert.Catch(()=>EmberLevelEditSession.Recover(key));
                CollectionAssert.AreEqual(after,File.ReadAllBytes(path));
                CollectionAssert.AreEqual(marker.Concat(new byte[]{33}),File.ReadAllBytes(PENDING));
                TestContext.WriteLine($"marker {Codec.HashBytes(marker)} damaged {ApplyTransaction.Stamp(PENDING)} after {Codec.HashBytes(after)}");
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                if (marker!=null && File.ReadAllBytes(PENDING).SequenceEqual(marker.Concat(new byte[]{33})))
                {
                    File.WriteAllBytes(PENDING,marker);
                    EmberLevelEditSession.Recover(key);
                }
            }
            Assert.False(File.Exists(path));
            Assert.False(File.Exists(PENDING));
            Assert.Zero(session.Cursor);
        }

        [Test]
        public void RawChangeDirtyAndWrongTicketNeverWrite()
        {
            var edit=session.Preview(Move());
            Assert.Catch(() => Confirm(session,edit));
            session.Commit(edit);
            var plan=session.PreviewApply();
            Assert.Catch(() => session.Commit(plan));
            Assert.Catch(() => session.Confirm(plan,"other"));
            dirty=true;
            Assert.Catch(() => Confirm(session,plan));
            dirty=false;
            File.AppendAllText(source,"\r\n");
            Assert.Catch(() => Confirm(session,plan));
            Assert.AreEqual(7,Read(key).revision);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RollbackOrRecoverAfterReplacement(bool crash)
        {
            session.Commit(session.Preview(Move()));
            var plan=session.PreviewApply();
            string path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            var files=new[] {source,second,path};
            var before=files.Select(ApplyTransaction.Stamp).ToArray();
            ApplyTransaction.AfterReplace=index =>
            {
                if (index==0 && crash) throw new ApplyTransaction.Interrupted();
                if (index==0) throw new IOException("second unavailable");
            };
            try
            {
                Assert.Catch(() => Confirm(session,plan));
                Assert.AreEqual(crash,File.Exists(Codec.Root+"/pending.json"));
                if (crash)
                {
                    Assert.AreNotEqual(before[0],ApplyTransaction.Stamp(source));
                    Assert.Catch(() => session.PreviewApply());
                }
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                EmberLevelEditSession.Recover(key);
            }
            CollectionAssert.AreEqual(before,files.Select(ApplyTransaction.Stamp));
            Assert.AreEqual(1,session.Cursor);
        }

        [Test]
        public void ConfirmAfterLockAndReopenedReverseDifference()
        {
            session.Commit(session.Preview(Move()));
            var p=session.PreviewApply();
            Lock(9,4);
            Assert.Catch(() => Confirm(session,p));
            Lock(16,4);
            Confirm(session,p);
            session.Dispose();
            session=Open("original");
            session.Undo(session.Version);
            Assert.AreEqual(9,session.AppliedSnapshot().Get("support").anchor.x);
            Assert.AreEqual(10,session.PreviewApply().After.Get("support").anchor.x);
            Assert.AreEqual(0,session.Cursor);
        }

        [Test]
        public void MatchingApplicationAdoptsBaselineWithoutRewritingSourceOrLosingUndo()
        {
            var a = session;
            a.Commit(a.Preview(Move()));
            session = Open("second");
            session.Commit(session.Preview(Move()));
            Confirm(session,session.PreviewApply());
            var raw = ApplyTransaction.Stamp(source);
            var revision = ApplyTransaction.Stamp(second);
            var plan = a.PreviewApply();
            Assert.True(plan.LocalSyncOnly);
            Assert.False(plan.NoChange);
            Assert.IsEmpty(plan.Impact.files);
            var version = a.Version;
            int writes = 0;
            ApplyTransaction.AfterReplace = _ => writes++;
            Confirm(a,plan);
            Assert.AreEqual(1,writes);
            Assert.AreEqual(version+1,a.Version);
            Assert.AreEqual(1,a.Cursor);
            Assert.AreEqual(9,a.AppliedSnapshot().Get("support").anchor.x);
            var repeat = a.PreviewApply();
            Assert.True(repeat.NoChange);
            Assert.False(repeat.LocalSyncOnly);
            Confirm(a,repeat);
            Assert.AreEqual(1,writes);
            Assert.AreEqual(version+1,a.Version);
            Assert.AreEqual(raw,ApplyTransaction.Stamp(source));
            Assert.AreEqual(revision,ApplyTransaction.Stamp(second));
            ApplyTransaction.AfterReplace = null;
            a.Dispose();
            a = Open("original");
            Assert.AreEqual(9,a.AppliedSnapshot().Get("support").anchor.x);
            a.Undo(a.Version);
            var reverse = a.PreviewApply();
            Assert.AreEqual(10,reverse.After.Get("support").anchor.x);
            Assert.AreEqual(4,reverse.Impact.members.Length);
            Confirm(a,reverse);
            Assert.AreEqual(10,Read(key).document.Get("support").anchor.x);
        }

        [Test]
        public void ExternalFieldOnlySyncPreservesRedo()
        {
            session.Commit(session.Preview(Move()));
            session.Undo(session.Version);
            initial.Get("tree").variant="other";
            ResetSource(initial);
            var raw=ApplyTransaction.Stamp(source);
            var p=session.PreviewApply();
            Assert.True(p.LocalSyncOnly);
            Confirm(session,p);
            Assert.AreEqual("other",session.AppliedSnapshot().Get("tree").variant);
            Assert.AreEqual("other",session.Snapshot().Get("tree").variant);
            session.Redo(session.Version);
            Assert.AreEqual("other",session.Snapshot().Get("tree").variant);
            Assert.AreEqual(9,session.Snapshot().Get("support").anchor.x);
            Assert.AreEqual(raw,ApplyTransaction.Stamp(source));
        }

        [TestCase(false,false)]
        [TestCase(false,true)]
        [TestCase(true,false)]
        [TestCase(true,true)]
        public void FailedFirstWriteAllowsSameSlotRetryOnlyWhenEmpty(bool import,bool crash)
        {
            session.Commit(session.Preview(Move()));
            const string slot="retry";
            var path=EmberLevelDraftStore.DraftPath(key,slot);
            var receiver=import ? Open(slot) : null;
            var data=session.Export();
            void Save()
            {
                if (import) Confirm(receiver,receiver.PreviewImport(data,ImportMode.NewSlot));
                else session.SaveCopy(slot);
            }
            var before=ApplyTransaction.Stamp(source);
            var original=ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(key,session.Slot));
            ApplyTransaction.AfterReplace = index =>
            {
                Assert.AreEqual(0,index);
                if (crash) throw new ApplyTransaction.Interrupted();
                throw new IOException("rollback");
            };
            try
            {
                Assert.Catch(Save);
                Assert.AreEqual(crash,File.Exists(Codec.Root+"/pending.json"));
                if (crash) Assert.Catch(Save);
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                EmberLevelEditSession.Recover(key);
            }
            Assert.False(File.Exists(path));
            Assert.AreEqual(before,ApplyTransaction.Stamp(source));
            Assert.AreEqual(original,ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(key,session.Slot)));
            Assert.AreEqual(1,session.Cursor);
            if (import) Assert.AreEqual(0,receiver.Cursor);
            foreach (var name in new[] {"backup.json","pending.tmp","external"})
            {
                string marker=Path.Combine(Path.GetDirectoryName(path),name);
                File.WriteAllText(marker,"retain");
                try
                {
                    Assert.Catch(Save);
                    Assert.AreEqual("retain",File.ReadAllText(marker));
                    Assert.False(File.Exists(path));
                }
                finally { File.Delete(marker); }
            }
            Save();
            if (!import) receiver=Open(slot);
            Assert.AreEqual(9,receiver.Snapshot().Get("support").anchor.x);
            Assert.AreEqual(1,receiver.Cursor);
            Assert.AreEqual(before,ApplyTransaction.Stamp(source));
        }

        [Test]
        public void ThirdPartyValueBlocksRestoreAndRefreshFailureDoesNotReplay()
        {
            session.Commit(session.Preview(Move()));
            var plan=session.PreviewApply();
            var before=File.ReadAllBytes(source);
            ApplyTransaction.AfterReplace=index =>
            {
                File.WriteAllText(source,"third party");
                throw new IOException();
            };
            try
            {
                Assert.Catch(() => Confirm(session,plan));
                Assert.Catch(() => EmberLevelEditSession.Recover(key));
                Assert.AreEqual("third party",File.ReadAllText(source));
            }
            finally
            {
                ApplyTransaction.AfterReplace=null;
                File.WriteAllBytes(source,before);
                EmberLevelEditSession.Recover(key);
            }
            session.Changed+=_ => throw new Exception("refresh");
            Assert.True(Confirm(session,plan).RefreshPending);
            Assert.True(Confirm(session,plan).Duplicate);
            Assert.AreEqual(8,Read(key).revision);
        }
    }
}
