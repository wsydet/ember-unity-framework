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
    /// <summary>独立值夹具。正式来源为两个测试私有文件，回调不依赖项目资源。</summary>
    public abstract class EmberLevelEditSample : IEmberLevelEditProvider, IEmberLevelRecovery, IEditRule
    {
        private EmberExtensionTestScope _extensions;
        private readonly List<EmberLevelEditSession> _opened = new();
        private readonly HashSet<string> _slots = new();
        protected RoomKey key;
        protected RoomKey alternate;
        protected Document initial;
        protected string source, second;
        protected bool dirty, enabled;
        protected Protection protection;
        protected EmberLevelEditSession session;
        public string Id { get; private set; }
        public string UnavailableReason => enabled ? null : "disabled";
        public string TrialStatus => "";
        public bool TrialReady => false;
        public bool IsCleaning => false;
        public IEnumerable<EmberLevelDescriptor> Discover() => Array.Empty<EmberLevelDescriptor>();
        public IEnumerable<EmberLevelDiagnostic> Validate(EmberLevelDescriptor level, EmberLevelTrialRequest trial) => Array.Empty<EmberLevelDiagnostic>();
        public EmberLevelDescriptor Create(string folder,string name,EmberLevelDescriptor original) => throw new NotSupportedException();
        public void BeginTrial(EmberLevelTrialRequest frozen) => throw new NotSupportedException();
        public void StopTrial() { }

        protected static Part PartAt(string id, float x, float y) =>
            new() {id=id,layerId=id,kind="sample",anchor=new Vector2(x,y)};

        protected internal static Document Example()
        {
            var support = PartAt("support",10,4);
            support.size = new Vector2(5,1);
            var body = PartAt("body",10,4);
            body.cells = Enumerable.Range(10,5).Select(x => new Cell {id="c"+x,position=new Vector2Int(x,4),
                seed=17,manual=x==12 ? "manual-1" : ""}).ToArray();
            var grass = PartAt("grass",11.25f,5);
            grass.visualOffset = new Vector2(.125f,0);
            grass.bindings = Follow(body.id);
            var spring = PartAt("spring",13.5f,5);
            spring.fields = new[] {new Field {id="direction",value="up"}};
            spring.bindings = Follow(support.id);
            var parts = new[] {support,body,grass,spring,PartAt("tree",8,3)};
            string[] roles = {"collision","terrain","decoration","interaction","background"};
            return new Document {size=new Vector2(24,12),parts=parts,
                layers=parts.Select((p,i) => new Layer {id=p.id,role=roles[i],order=i}).ToArray(),
                groups=new[] {new Group {id="jump-1",pivot=new Vector2(15,5),members=parts.Take(4).Select(p => p.id).ToArray()}},
                localToWorld=Matrix4x4.Translate(new Vector3(100,-20,0))};
        }

        protected static Binding[] Follow(string owner) =>
            new[] {new Binding {id="bind",ownerId=owner,required=true,follow=true}};

        [SetUp]
        public void SetUp()
        {
            Id = "sample-" + Guid.NewGuid().ToString("N");
            key = new RoomKey {adapterId=Id,levelId="a",roomId="room-a",placementId="slot-1",
                graphGuid="graph",definitionGuid="definition",hostGuid="host",contentGuidOrPath="Assets/" + Id + "/A/Content.unity"};
            alternate = null;
            enabled = true;
            dirty = false;
            protection = new Protection();
            source = "UserSettings/" + Id + ".one";
            second = "UserSettings/" + Id + ".two";
            initial = Example();
            Resolve(initial);
            ResetSource(initial);
            _extensions = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            try
            {
                EmberLevelAdapters.Register(this,"",() => enabled);
                session = Open("original");
            }
            catch { TearDown(); throw; }
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                ApplyTransaction.AfterReplace = null;
                foreach (var s in _opened) s.Dispose();
                _opened.Clear();
                EmberLevelAdapters.Unregister(this);
                if (File.Exists(Codec.Root + "/pending.json")) return;
                foreach (var slot in _slots)
                {
                    string path = EmberLevelDraftStore.DraftPath(key,slot);
                    if (File.Exists(path)) File.Delete(path);
                    var dir = Path.GetDirectoryName(path);
                    if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
                }
                _slots.Clear();
                File.Delete(source);
                File.Delete(second);
            }
            finally { _extensions?.Dispose(); }
        }

        protected EmberLevelEditSession Open(string slot)
        {
            _slots.Add(slot);
            var result = EmberLevelEditSession.Open(key,slot);
            result.SetScope(new Scope {linked=true});
            _opened.Add(result);
            return result;
        }

        protected void ResetSource(Document document)
        {
            File.WriteAllText(source,JsonUtility.ToJson(document));
            File.WriteAllText(second,"7");
        }

        protected Command Move(string op="move-1", float delta=-1, string id="support") =>
            new(session) {ids=new[] {id},from=new Vector2(15,5),to=new Vector2(15+delta,5),operationId=op};

        protected Plan Replace(Action<Document> edit, bool visual=false)
        {
            var d = session.Snapshot();
            edit(d);
            return session.Preview(new Command(session) {kind="replace",operationId=Guid.NewGuid().ToString("N"),
                candidate=d,visualOnly=visual});
        }

        protected void Lock(int x,int y,string layer="body") =>
            protection.cells = new[] {new Address(layer,new Vector2Int(x,y))};

        protected static Receipt Confirm(EmberLevelEditSession s, Plan p) => s.Confirm(p,p.Digest);

        public SourceSnapshot Read(RoomKey room)
        {
            if (!Codec.Equal(room,key) && !Codec.Equal(room,alternate)) throw new InvalidDataException("未知房间");
            return new SourceSnapshot {key=room,revision=int.Parse(File.ReadAllText(second)),initialDraftVersion=3,
                fingerprint="example-a-" + File.ReadAllText(second).Trim(),dependencies="rules-1",geometryVersion="1",lineage="base",
                document=JsonUtility.FromJson<Document>(File.ReadAllText(source)),
                files=new[] {source,second}.Select(path => new SourceFile {path=path,
                    rawHash=ApplyTransaction.Stamp(path),memoryHash=ApplyTransaction.Stamp(path),dirty=dirty}).ToArray()};
        }

        public bool Owns(RoomKey room,string path) => Codec.Equal(room,key) && (path == source || path == second);

        protected void RejectUnchanged(EmberLevelEditSession target, TestDelegate action)
        {
            var path = EmberLevelDraftStore.DraftPath(target.Key,target.Slot);
            string State() => target.Version + "/" + target.Cursor + "/" + target.HistoryCount
                + Codec.Hash(target.Snapshot()) + Codec.Hash(target.AppliedSnapshot())
                + ApplyTransaction.Stamp(path) + ApplyTransaction.Stamp(source) + ApplyTransaction.Stamp(second);
            var before = State();
            Assert.Catch(action);
            Assert.AreEqual(before,State());
        }
        public void Reconcile(RoomKey room,bool committed) { Read(room); }
        public Protection GetProtection(RoomKey room) => protection;
        public IEditRule[] Rules(RoomKey room) => new IEditRule[] {this};
        public void Expand(Document before,Command command,Document candidate) { }
        public void Evaluate(Document before,Document after,Impact impact) { }
        public void Resolve(Document candidate)
        {
            foreach (var part in candidate.parts)
            foreach (var cell in part.cells)
            {
                bool Has(int x,int y) => part.cells.Any(c => c.position == cell.position + new Vector2Int(x,y));
                var bits = new List<string>();
                for (int y=-1;y<=1;y++)
                for (int x=-1;x<=1;x++)
                    if ((x!=0 || y!=0) && Has(x,y) && (x*y==0 || Has(x,0) && Has(0,y))) bits.Add(x+","+y);
                cell.connections = string.Join("/",bits);
                cell.resolved = string.IsNullOrEmpty(cell.manual) ? cell.connections : cell.manual;
            }
        }

        protected static Contour Box(Vector2 min,float width,float height,bool hole=false) =>
            new() {hole=hole,points=new[] {min,min+new Vector2(width,0),min+new Vector2(width,height),min+new Vector2(0,height)}};

        public Shape[] Shapes(Document document,ViewContext view)
        {
            var list = new List<Shape>();
            foreach (var p in document.parts)
            {
                if (p.id == "spring") list.Add(new Shape {id="hit-1",ownerId=p.id,
                    paths=new[] {Box(p.anchor-new Vector2(.5f,0),1,.5f)}});
                if (p.layerId == "grass") list.Add(new Shape {id="image",ownerId=p.id,visual=true,
                    paths=new[] {Box(p.anchor+p.visualOffset,1,1)}});
                if (p.id == "tree") list.Add(new Shape {id="paths",ownerId=p.id,
                    paths=new[] {Box(p.anchor,3,3),Box(p.anchor+Vector2.one,1,1,true),Box(p.anchor+Vector2.right*4,1,1)}});
            }
            return list.ToArray();
        }

        public IApplyBatch Prepare(SourceSnapshot live, Document candidate, Impact impact) =>
            new Batch {Targets=new[] {new ApplyTarget {key=key,after=candidate,paths=new[] {source,second}}},
                revision=live.revision+1};

        private sealed class Batch : IApplyBatch
        {
            public long revision;
            public ApplyTarget[] Targets { get; set; }
            public byte[] Stage(string path) => System.Text.Encoding.UTF8.GetBytes(
                path.EndsWith(".one") ? JsonUtility.ToJson(Targets[0].after) : revision.ToString());
            public void Verify() { }
            public void Restore() { }
        }
    }
}
