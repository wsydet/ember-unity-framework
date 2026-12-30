using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberWorkspaceTimingTests : EmberLevelEditSample,IEmberLevelEditProvider
    {
        #region 内部参数
        private SourceSnapshot _fixed;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private sealed class StaticSource : EmberWorkbenchSample,IEmberCanvasRevision
        {
            internal string revision="1";
            internal StaticSource():base("-"+Guid.NewGuid().ToString("N")) { }
            public string CanvasRevision(RoomKey room,string slot) => revision;
        }

        SourceSnapshot IEmberLevelEditProvider.Read(RoomKey room) => _fixed??Read(room);

        private static void Fields<T>(string fields)
        {
            var actual=typeof(T).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                .Where(f=>!f.IsNotSerialized && (f.IsPublic || f.IsDefined(typeof(UnityEngine.SerializeField))))
                .Select(f=>f.Name);
            CollectionAssert.AreEquivalent(fields.Split(' '),actual,"请同步 Codec.Exact 和字段覆盖测试 "+typeof(T).Name);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void DraftDigestMatchesManagedSha256AtBoundaries()
        {
            Assert.AreEqual("absent",EmberLevelDraftStore.Digest(null));
            using var managed=System.Security.Cryptography.SHA256.Create();
            var random=new Random(1230);
            foreach (int length in new[]{0,1,55,56,63,64,65,127,128,129,4095,4096,4097,588640,1048577})
            {
                var bytes=new byte[length];
                random.NextBytes(bytes);
                var expected=managed.ComputeHash(bytes);
                var digest=EmberLevelDraftStore.Digest(bytes);
                Assert.AreEqual(BitConverter.ToString(expected).Replace("-",""),digest,"长度 "+length);
                for (int i=0;i<expected.Length;i++)
                    Assert.AreEqual(expected[i],Convert.ToByte(digest.Substring(2*i,2),16));
            }
        }

        [Test]
        public void DrawingRequiresSameBindingVersionScopeAndProjection()
        {
            using var provider=new StaticSource();
            EmberLevelAdapters.Register(provider,"",()=>true);
            using var edit=EmberLevelEditSession.Open(provider.Rooms.First().key,"perf");
            var canvas=new EmberRoomCanvas(edit,provider,()=>true,()=>{},null);
            var view=new EmberWorkspaceContext {Visible=true,DraftVersion=edit.Version,
                Stamp=new EmberWorkspaceStamp {Binding=1,ConfirmedVersion=edit.Version}};
            var draw=typeof(EmberRoomCanvas).GetMethod("Drawing",BindingFlags.NonPublic|BindingFlags.Instance);
            object ReadDrawing() => draw.Invoke(canvas,new object[]{edit.Snapshot(),view});
            try
            {
                var first=ReadDrawing();
                Assert.AreSame(first,ReadDrawing());
                provider.revision="2";
                var second=ReadDrawing();
                Assert.AreNotSame(first,second);
                view.Stamp=new EmberWorkspaceStamp {Binding=2,ConfirmedVersion=edit.Version};
                var rebound=ReadDrawing();
                Assert.AreNotSame(second,rebound);
                var scope=edit.CurrentScope;
                scope.zoom+=1;
                edit.SetScope(scope);
                var zoomed=ReadDrawing();
                Assert.AreNotSame(rebound,zoomed);
                scope.layers=new[]{edit.Snapshot().layers.First().id};
                edit.SetScope(scope);
                Assert.AreNotSame(zoomed,ReadDrawing());
                provider.revision=null;
                Assert.AreNotSame(ReadDrawing(),ReadDrawing());
            }
            finally { canvas.Close(); }
        }

        [Test]
        public void ExactComparisonCoversAllSerializedFields()
        {
            Fields<Document>("size core localToWorld localToGrid layers properties parts groups");
            Fields<Layer>("id role purpose readOnlyReason order");
            Fields<Field>("id value type");
            Fields<Group>("id pivot members");
            Fields<Part>("id layerId kind visualKey variant opaque libraryId blueprintId blueprintHash placementId version order blueprintRevision anchor visualOffset size path transform clip fields bindings cells");
            Fields<Binding>("id ownerId socket relation required follow transform");
            Fields<Cell>("id material rule manual resolved connections seed position transform clip");
            Fields<Shape>("ownerId id purpose condition referencePoint cellId normal marker visual inactive paths");
            Fields<Contour>("points hole open");
            var changed=initial.Copy();
            Assert.True(Codec.Equal(initial,changed));
            changed.Get("support").anchor.x+=.000001f;
            Assert.AreEqual(Codec.Json(initial)==Codec.Json(changed),Codec.Equal(initial,changed));
            changed=initial.Copy();
            changed.Get("body").cells[2].manual="different";
            Assert.False(Codec.Equal(initial,changed));
        }

        [Test]
        public void UnchangedProviderStillChecksEveryFileAndMeta()
        {
            var paths=Enumerable.Range(0,16).Select(i=>source+"."+i+".meta").ToArray();
            try
            {
                foreach (var path in paths) File.WriteAllText(path,"a");
                _fixed=Read(key);
                _fixed.files=_fixed.files.Concat(paths.Select(path=>new SourceFile
                    {path=path,rawHash=ApplyTransaction.Stamp(path),memoryHash="memory"})).ToArray();
                var stamp=session.MakingSource();
                EmberWorkspaceTiming.Start();
                EmberWorkspaceTiming.Sample[] samples;
                try { Assert.AreEqual(stamp,session.MakingSource()); }
                finally { samples=EmberWorkspaceTiming.Stop(); }
                Assert.AreEqual(18,samples.Count(s=>s.stage=="File.Stamp"));
                Assert.AreEqual(1,samples.Count(s=>s.stage=="Provider.Read"));
                Assert.False(samples.Any(s=>s.stage=="Source.Hash"));
                Assert.True(samples.All(s=>s.milliseconds>=s.selfMilliseconds && s.selfMilliseconds>=0));
                File.WriteAllText(paths[15],"b");
                Assert.Throws<IOException>(()=>session.MakingSource());
                File.WriteAllText(paths[15],"a");
                File.AppendAllText(source," ");
                Assert.Throws<IOException>(()=>session.MakingSource());
            }
            finally
            {
                _fixed=null;
                foreach (var path in paths) if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void DirtyChangedDraftAndLostPermissionAreRejected()
        {
            session.MakingSource();
            dirty=true;
            Assert.Throws<InvalidOperationException>(()=>session.MakingSource());
            dirty=false;
            enabled=false;
            Assert.Catch(()=>session.MakingSource());
            enabled=true;
            var plan=session.Preview(Move());
            var path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,"other");
            Assert.Throws<InvalidOperationException>(()=>session.MakingStamp());
            RejectUnchanged(session,()=>session.Commit(plan));
        }
        #endregion
    }
}
