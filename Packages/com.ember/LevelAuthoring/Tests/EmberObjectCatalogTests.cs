using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberObjectCatalogTests
    {
        #region 内部参数
        internal sealed class Sample : EmberWorkbenchSample
        {
            internal Protection locks=new();
            internal string revision="1";
            internal bool duplicate,broken,unsafeArt,previewOnly;
            internal bool readOnly,missing,required,risky,seed;
            internal bool split,withoutReferenceLayer;
            internal Sample():base("-"+Guid.NewGuid().ToString("N")) { }
            public override SourceSnapshot Read(RoomKey key)
            {
                var source=base.Read(key);
                var d=source.document;
                if (withoutReferenceLayer)
                {
                    d.layers=d.layers.Where(l=>l.id!="参照").ToArray();
                    d.parts=d.parts.Where(p=>p.layerId!="参照").ToArray();
                }
                if (readOnly && key.roomId==Rooms[1].key.roomId)
                    d.layers.Single(l=>l.id=="区域").readOnlyReason="临时只读";
                if (seed) d.parts=d.parts.Append(Picture("seed","signal")).ToArray();
                source.fingerprint=source.files.Single().memoryHash=Codec.Hash(d);
                return source;
            }

            public override Protection GetProtection(RoomKey room) => locks;
            public override EmberObjectCatalog Objects(RoomKey room,string slot)
            {
                var catalog=base.Objects(room,slot);
                catalog.revision=revision;
                if (split)
                {
                    var type=catalog.types.First(t=>t.id=="paired");
                    type.validate=null;
                    type.shapes=(p,v)=>Segments(p,false);
                    type.observations=(p,v)=>new[]{"collision","trigger","animation","effect","path","direction"}
                        .Select(id=>new Shape {id=id,purpose=id,displayLayerId="参照",
                            paths=new[]{EmberAppearanceMap.Box(new Rect(p.anchor+Vector2.right*2,Vector2.one))}}).ToArray();
                }
                if (duplicate) catalog.types=catalog.types.Append(catalog.types.First()).ToArray();
                return catalog;
            }

            public override EmberAppearanceMap Appearance(string slot)
            {
                var map=base.Appearance(slot);
                if (split) map.regions=(p,item)=>p.kind=="paired"?Segments(p,true):null;
                var warm=map.items.Single(i=>i.key=="signal" && i.variant=="暖");
                if (missing) warm.image=null;
                warm.required=required;
                if (risky) warm.risks=new[]{"collider"};
                map.items.Single(i=>i.key=="signal" && i.variant=="冷").order=2;
                if (previewOnly) map.path=null;
                if (unsafeArt) map.items.Single(i=>i.key=="signal" && i.variant=="冷").risks=new[]{"nested / collider"};
                if (broken && map.history.revision>0) throw new IOException("readback");
                foreach (var item in map.items.Where(i=>i.key=="signal"))
                    item.size=new Vector2(item.variant=="暖"?1:1.5f,1);
                map.references=()=>new[]{new EmberAppearanceReference {room=Rooms.Last().key,revision="1",origin="fragment",
                    part=new Part {id="thumb",visualKey="signal"}}};
                return map;
            }

            private static Shape[] Segments(Part p,bool art) => new[]{0,1}.Select(i=>new Shape {
                ownerId=p.id,id=(art?"art-":"region-")+i,primary=!art,visual=art,purpose=art?"art":"damage",
                paths=new[]{EmberAppearanceMap.Box(new Rect(p.anchor+Vector2.right*(3*i)+(art?p.visualOffset:Vector2.zero),
                    new Vector2(1,.5f)))}}).ToArray();
        }

        private Sample _sample;
        private EmberExtensionTestScope _scope;
        private EmberLevelEditSession _edit;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static Part Picture(string id,string key,int order=0) => new() {id=id,kind="图形",layerId="图形",
            size=Vector2.one,anchor=new Vector2(9,9),visualKey=key,order=order};

        private string Stamp() => string.Join("|",_sample.Rooms.Select(r=>
            ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(r.key,"test"))+ApplyTransaction.Stamp(_sample.Read(r.key).files.Single().path)))+
            _sample.Appearance("test").rawHash+Codec.Hash(_edit.Snapshot())+":"+_edit.Cursor+":"+_edit.Version+":"+_edit.HistoryCount;

        private void Refused(TestDelegate action,string message=null)
        {
            string before=Stamp();
            var error=Assert.Catch(action);
            Assert.AreEqual(before,Stamp());
            if (message!=null) StringAssert.Contains(message,error.Message);
        }

        internal static Command Replace(EmberLevelEditSession edit,Action<Document> mutate)
        {
            var cmd=new Command(edit) {operationId=Guid.NewGuid().ToString("N"),kind="replace",candidate=edit.Snapshot()};
            mutate(cmd.candidate);
            return cmd;
        }

        private Part New(string kind="paired",string id="one",int x=13) =>
            _sample.Objects(_edit.Key,_edit.Slot).types.Single(t=>t.id==kind).Create(id,"区域",new Vector2(x,4));

        internal static void Add(EmberLevelEditSession edit,params Part[] parts)
        {
            var cmd=Replace(edit,d=>d.parts=d.parts.Concat(parts).ToArray());
            edit.Commit(edit.Preview(cmd));
        }

        private EmberAppearancePlan Review(string variant,string key=null,RoomKey room=null)
        {
            var selection=_sample.Appearance(_edit.Slot).history.Current;
            selection.Choose(variant,room,key);
            return EmberAppearance.Review(_edit,selection);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Begin()
        {
            _scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            try
            {
                _sample=new Sample();
                EmberLevelAdapters.Register(_sample,"",()=>true);
                _edit=EmberLevelEditSession.Open(_sample.Rooms[0].key,"test");
            }
            catch { _scope.Dispose(); throw; }
        }

        [TearDown]
        public void End()
        {
            try
            {
                _edit?.Dispose();
                if (File.Exists(Codec.Root+"/pending.json")) return;
                foreach (var r in _sample.Rooms)
                {
                    string file=EmberLevelDraftStore.DraftPath(r.key,"test");
                    if (File.Exists(file)) File.Delete(file);
                }
                var path=_sample.Appearance("test").path;
                if (File.Exists(path)) File.Delete(path);
            }
            finally { _sample?.Dispose(); _scope?.Dispose(); }
        }

        [Test]
        public void MissingDisplayLayerFallsBackToOwnerWithoutWriteAccess()
        {
            _edit.Dispose();
            _sample.withoutReferenceLayer=true;
            _edit=EmberLevelEditSession.Open(_sample.Rooms[0].key,"test");
            Add(_edit,New());
            var canvas=new EmberRoomCanvas(_edit,_sample,()=>true,()=>{},null);
            var area=new Rect(13.25f,4,0,0);
            Hit[] Inspect() => _edit.Query(area,new ViewContext {query=ShapeQuery.Inspect,purpose="路径"});
            var route=Inspect().Single();
            Assert.AreEqual("route",route.shape.id);
            Assert.IsFalse(route.Selectable);
            StringAssert.Contains("参照",route.displayWarning);
            StringAssert.Contains("区域",route.displayWarning);
            Assert.AreEqual("segment0",canvas.VisibleHits(area).Single(h=>h.shape.ownerId=="one").shape.id);
            canvas.SetScope(new Scope {layers=new[]{"区域"}});
            Assert.IsFalse(canvas.VisibleHits(area).Single(h=>h.shape.ownerId=="one").Selectable);
            canvas.SetScope(new Scope {hidden=new[]{"区域"}});
            Assert.IsEmpty(Inspect());
            Assert.IsFalse(canvas.VisibleHits(area).Any(h=>h.shape.ownerId=="one"));
        }

        [Test]
        public void DynamicScopeChecksVisiblePrimaryAndAllActiveLocks()
        {
            Add(_edit,New());
            var canvas=new EmberRoomCanvas(_edit,_sample,()=>true,()=>{},null);
            int reads=0;
            Shape Region(string id,float x,string layer) => new() {id=id,ownerId="one",displayLayerId=layer,
                primary=id=="left" || id=="right",visual=id=="art",observation=id=="observer",
                paths=new[]{EmberAppearanceMap.Box(new Rect(x,8,1,2))}};
            var left=Region("left",16,"参照");
            var right=Region("right",19,"参照");
            var art=Region("art",16,"区域");
            var observer=Region("observer",21,"区域");
            using var registration=canvas.Display.Register("one",()=>{
                reads++;
                return new[]{left,right,art,observer};
            },_=>new EmberCanvasStyle());
            var s=new Scope {selection=new[]{"one"}};
            canvas.SetScope(s);
            CollectionAssert.AreEqual(s.selection,canvas.Scope.selection);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(21,9))};
            canvas.SetScope(canvas.Scope);
            CollectionAssert.AreEqual(s.selection,canvas.Scope.selection);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(19,9))};
            canvas.SetScope(canvas.Scope);
            var locked=canvas.Scope.selection;
            _sample.locks=new Protection();
            s.hidden=new[]{"参照"};
            canvas.SetScope(s);
            var hidden=canvas.Scope.selection;
            TestContext.WriteLine($"locked={locked.Length} hidden={hidden.Length} reads={reads}");
            Assert.IsEmpty(locked);
            Assert.IsEmpty(hidden);
            Assert.AreEqual(4,reads);
            left.displayLayerId="区域";
            canvas.SetScope(s);
            CollectionAssert.AreEqual(s.selection,canvas.Scope.selection);
            s.cells=new[]{new Address("区域",new Vector2Int(19,9))};
            canvas.SetScope(s);
            Assert.IsEmpty(canvas.Scope.selection);
            Assert.AreEqual(1,_edit.Cursor);
        }

        [Test]
        public void DynamicPrimaryAndLocksSurviveLayerAndGuideFiltering()
        {
            Add(_edit,New());
            var canvas=new EmberRoomCanvas(_edit,_sample,()=>true,()=>{},null);
            int reads=0;
            Shape Region(string id,float x,float width,bool art=false) => new() {
                id=id,ownerId="one",primary=!art,visual=art,displayLayerId=art?"区域":"参照",
                paths=new[]{EmberAppearanceMap.Box(new Rect(x,8,width,art?1:2))}};
            using var registration=canvas.Display.Register("one",()=>{
                reads++;
                return new[]{Region("left",16,1),Region("right",19,1),Region("art",16,4,true)};
            },h=>new EmberCanvasStyle {role=h.visual?EmberCanvasRole.Decoration:EmberCanvasRole.Action});
            string Pick(float x)
            {
                int before=reads;
                var hit=canvas.VisibleHits(new Rect(x,8.5f,0,0)).SingleOrDefault(h=>h.shape.ownerId=="one");
                Assert.AreEqual(before+1,reads);
                return hit?.shape.id;
            }
            Assert.AreEqual("left",Pick(16.5f));
            Assert.IsNull(Pick(18));
            canvas.HideGuides=true;
            Assert.IsNull(Pick(16.5f));
            Assert.IsNull(Pick(18));
            canvas.HideGuides=false;
            canvas.SetScope(new Scope {hidden=new[]{"参照"}});
            Assert.IsNull(Pick(18));
            Assert.IsNull(Pick(19.5f));
            canvas.SelectTool(EmberCanvasMode.Visual);
            Assert.AreEqual("art",Pick(18));
            canvas.SelectTool(EmberCanvasMode.Move);
            Command Move() => new(_edit) {operationId="dynamic",ids=new[]{"one"},to=Vector2.right};
            canvas.Propose(Move());
            // 美术图框仅占第 8 行，第 9 行完全来自隐藏的动态主段。
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(19,9))};
            Refused(canvas.Confirm,"锁格");
            Refused(()=>canvas.Propose(Move()),"锁格");
            _sample.locks=new Protection();
            canvas.SetScope(new Scope());
            Assert.AreEqual("right",Pick(19.5f));
            canvas.Propose(Move());
            canvas.Confirm();
            Assert.AreEqual(14,_edit.Snapshot().Get("one").anchor.x);
        }

        [Test]
        public void PrimarySegmentsExcludeAtlasGapAndInactiveFallback()
        {
            Add(_edit,New());
            Hit[] At(float x,ShapeQuery query=ShapeQuery.Default) =>
                _edit.Query(new Rect(x,4.5f,0,0),new ViewContext {mode="art",query=query})
                    .Where(h=>h.shape.ownerId=="one").ToArray();
            Assert.AreEqual("segment0",At(13.5f).Single().shape.id);
            Assert.AreEqual("segment1",At(14.5f).Single().shape.id);
            Assert.IsEmpty(At(13.9f));
            Assert.AreEqual("appearance",At(13.9f,ShapeQuery.Visual).Single().shape.id);
            _edit.Commit(_edit.Preview(Replace(_edit,d=>d.Get("one").fields.First().value="false")));
            Assert.IsEmpty(At(13.5f));
            Assert.IsFalse(At(13.5f,ShapeQuery.Inspect).Single().Selectable);
        }

        [Test]
        public void SegmentedArtAndGameplayHaveSeparateFootprints()
        {
            _sample.split=true;
            var part=New();
            part.anchor=new Vector2(16,11.5f);
            part.size=new Vector2(4,1);
            Add(_edit,part);
            var canvas=new EmberRoomCanvas(_edit,_sample,()=>true,()=>{},null);
            Hit[] Pick(float x,float y=11.75f) => canvas.VisibleHits(new Rect(x,y,0,0)).Where(h=>h.shape.ownerId=="one").ToArray();
            foreach (bool white in new[]{true,false})
            {
                canvas.SetWhite(white);
                Assert.AreEqual("region-0",Pick(16.5f).Single().shape.id);
                Assert.IsEmpty(Pick(18));
                Assert.AreEqual("region-1",Pick(19.5f).Single().shape.id);
            }
            var cmd=Replace(_edit,d=>d.Get("one").visualOffset=new Vector2(.25f,.125f));
            cmd.visualOnly=true;
            var plan=_edit.Preview(cmd);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(20,12))};
            Refused(()=>_edit.Commit(plan),"锁格");
            _sample.locks=new Protection();
            _edit.Commit(_edit.Preview(cmd));
            Assert.IsEmpty(Pick(20,12.25f));
            Assert.IsEmpty(Pick(20.1f,12.1f));
            Assert.AreEqual("region-0",Pick(16.1f).Single().shape.id);
            canvas.SelectTool(EmberCanvasMode.Visual);
            Assert.IsEmpty(Pick(16.1f));
            Assert.IsEmpty(Pick(18));
            Assert.IsEmpty(Pick(20,12.25f));
            Assert.AreEqual("art-0",Pick(17.1f,12.1f).Single().shape.id);
            Assert.AreEqual("art-1",Pick(20.1f,12.1f).Single().shape.id);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(20,12))};
            Assert.IsFalse(Pick(19.5f).Single().Selectable);
            StringAssert.Contains("锁格",Review("冷","signal").Block);
            _sample.locks=new Protection();
            canvas.SelectTool(EmberCanvasMode.Gameplay);
            Assert.IsEmpty(Pick(20.1f,12.1f));
            Assert.AreEqual("region-1",Pick(19.5f).Single().shape.id);
            canvas.SetScope(new Scope {layers=new[]{"区域"}});
            Assert.IsFalse(Pick(16.5f).Single().Selectable);
            canvas.SetScope(new Scope {hidden=new[]{"区域"}});
            Assert.IsEmpty(Pick(16.5f));
        }

        [Test]
        public void ObservationLayerCannotGrantWriteOrOccupyCells()
        {
            _sample.split=true;
            var part=New();
            var plan=_edit.Preview(Replace(_edit,d=>d.parts=d.parts.Append(part).ToArray()));
            Assert.IsFalse(plan.Impact.newShapes.Any(h=>h.observation));
            _edit.Commit(plan);
            Hit[] Inspect(string purpose) => _edit.Query(new Rect(13,4,4,1),
                new ViewContext {query=ShapeQuery.Inspect,purpose=purpose}).Where(h=>h.shape.ownerId=="one").ToArray();
            foreach (var purpose in new[]{"collision","trigger","damage","art","animation","effect","path","direction"})
            {
                var hits=Inspect(purpose);
                Assert.IsNotEmpty(hits,purpose);
                Assert.IsTrue(hits.All(h=>!h.Selectable && h.shape.purpose==purpose));
            }
            _edit.SetScope(new Scope {solo="参照"});
            Assert.IsEmpty(Inspect("damage"));
            Assert.IsFalse(Inspect("path").Single().Selectable);
            Refused(()=>_edit.Preview(new Command(_edit) {operationId="blocked",ids=new[]{"one"},to=Vector2.up}));
            _edit.SetScope(new Scope {hidden=new[]{"参照"}});
            Assert.IsEmpty(Inspect("path"));
            Assert.AreEqual(2,Inspect("damage").Length);
        }

        [Test]
        public void LinkedOwnerMoveIsAtomicAcrossLayerLocksAndHistory()
        {
            var part=New();
            part.bindings=new[]{new Binding {id="base",ownerId="底座",relation="anchor",socket="top",follow=true}};
            _edit.Commit(_edit.Preview(Replace(_edit,d=>{
                d.parts=d.parts.Append(part).ToArray();
                d.groups[0].members=d.groups[0].members.Append(part.id).ToArray();
            })));
            Command Move() => new(_edit) {operationId="move",ids=new[]{"one"},to=Vector2.right};
            _edit.SetScope(new Scope {linked=true,mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Custom,
                selectedLayers=new[]{"区域","结构"}});
            Refused(()=>_edit.Preview(Move()));
            _edit.SetScope(new Scope {linked=true});
            var plan=_edit.Preview(Move());
            CollectionAssert.AreEquivalent(new[]{"one","底座","标牌"},plan.Impact.members);
            _sample.locks.layers=new[]{"图形"};
            Refused(()=>_edit.Commit(plan));
            _sample.locks=new Protection();
            var before=_edit.Snapshot();
            _edit.Commit(_edit.Preview(Move()));
            var after=_edit.Snapshot();
            foreach (var id in plan.Impact.members)
                Assert.AreEqual(before.Get(id).anchor+Vector2.right,after.Get(id).anchor);
            _edit.Undo(_edit.Version);
            Assert.IsTrue(Codec.Equal(before,_edit.Snapshot()));
            _edit.Redo(_edit.Version);
            Assert.IsTrue(Codec.Equal(after,_edit.Snapshot()));
        }

        [Test]
        public void ClosedRoomLivePermission()
        {
            var key=_sample.Rooms[1].key;
            using (var room=EmberLevelEditSession.Open(key,"test")) Add(room,New());
            var ticket=Review("冷","signal");
            Assert.IsTrue(string.IsNullOrEmpty(ticket.Block),ticket.Block);
            _sample.readOnly=true;
            Refused(()=>EmberAppearance.Confirm(ticket));
            var locked=Review("冷","signal");
            StringAssert.Contains("临时只读",locked.Block);
            Refused(()=>EmberAppearance.Confirm(locked));
            _sample.readOnly=false;
            EmberAppearance.Confirm(Review("冷","signal"));
            EmberAppearance.Confirm(Review("暖",room:key));
            Assert.AreEqual("暖",_sample.Appearance("test").ResolveBinding(key,"signal").variant);
            EmberAppearance.Confirm(Review("",room:key));
            Assert.AreEqual("冷",_sample.Appearance("test").ResolveBinding(key,"signal").variant);
        }

        [Test]
        public void BindingBothEnds()
        {
            Add(_edit,New());
            Command Bind(string owner) => Replace(_edit,d=>d.Get("one").bindings=owner==null?Array.Empty<Binding>():
                new[]{new Binding {id="base",ownerId=owner,relation="anchor",socket="top",follow=true}});
            var plan=_edit.Preview(Bind("底座"));
            _sample.locks.members=new[]{"底座"};
            Refused(()=>_edit.Commit(plan),"底座");
            _sample.locks=new Protection();
            _edit.Commit(_edit.Preview(Bind("底座")));
            _sample.locks.members=new[]{"底座"};
            Refused(()=>_edit.Preview(Bind(null)),"底座");
            Refused(()=>_edit.Preview(Bind("台面")),"底座");
            Refused(()=>_edit.Undo(_edit.Version),"底座");
            _sample.locks.members=new[]{"台面"};
            Refused(()=>_edit.Preview(Bind("台面")),"台面");
            _sample.locks=new Protection {layers=new[]{"结构"}};
            Refused(()=>_edit.Preview(Bind(null)),"锁层");
            _sample.locks=new Protection {cells=new[]{new Address("结构",new Vector2Int(4,3))}};
            Refused(()=>_edit.Preview(Bind(null)),"锁格");
            _sample.locks=new Protection();
            _edit.Commit(_edit.Preview(Bind("台面")));
            _edit.Commit(_edit.Preview(Bind(null)));
            Assert.IsEmpty(_edit.Snapshot().Get("one").bindings);
        }

        [Test]
        public void FinalProductAndPlaceholder()
        {
            _edit.Dispose();
            _sample.seed=true;
            _edit=EmberLevelEditSession.Open(_sample.Rooms[0].key,"test");
            _sample.required=_sample.missing=true;
            Add(_edit,New("fixed"));
            Assert.AreEqual(1,_edit.Cursor);
            Refused(()=>_edit.PreviewApply(),"seed / signal 缺图");
            Shape[] Shapes() => new EmberObjectContext(_sample,_edit.Key,"test").Shapes(_edit.Snapshot(),new ViewContext())
                .Where(h=>h.ownerId=="seed").ToArray();
            var marker=Shapes().Single();
            Assert.IsTrue(EmberObjectContext.IsPlaceholder(marker));
            Assert.IsEmpty(Ember.LevelAuthoring.Editor.Editing.Selection.Footprint(marker));
            Assert.IsFalse(_edit.Query(new Rect(9,9,.1f,.1f),new ViewContext()).Any(h=>h.shape.ownerId=="seed"));
            _sample.required=false;
            Assert.IsNotNull(_edit.PreviewApply());
            _sample.missing=false;
            _sample.risky=true;
            Refused(()=>_edit.PreviewApply(),"collider");
            _sample.risky=false;
            Assert.IsFalse(Shapes().Single().marker);
            Assert.IsNotNull(_edit.PreviewApply());
        }

        [Test]
        public void ValidationAndDynamicShapes()
        {
            var p=New("bare");
            var preview=_edit.Preview(Replace(_edit,d=>d.parts=d.parts.Append(p).ToArray()));
            StringAssert.Contains("缺图",string.Join(",",preview.Impact.warnings));
            Assert.AreEqual(2,preview.Impact.newShapes.Count(x=>x.ownerId=="one"));
            _sample.revision="2";
            Assert.Catch(()=>_edit.Commit(preview));
            _sample.duplicate=true;
            Assert.Catch(()=>Add(_edit,p));
            _sample.duplicate=false;
            void Refuse(Action<Part> edit)
            {
                var part=New();
                edit(part);
                Assert.Catch(()=>Add(_edit,part));
                Assert.Zero(_edit.Cursor);
            }
            Refuse(a=>a.kind="unknown");
            Refuse(a=>a.version=2);
            Refuse(a=>a.fields.Last().value="NaN");
            Refuse(a=>a.fields[1].value="bad");
            Refuse(a=>a.transform=Matrix4x4.Scale(new Vector3(-1,1,1)));
            Refuse(a=>a.bindings=new[]{new Binding {ownerId="向导",id="base",relation="anchor",socket="top",follow=true}});
            Add(_edit,p);
            var cmd=Replace(_edit,d=>d.Get("one").fields.First().value="false");
            var plan=_edit.Preview(cmd);
            Assert.IsTrue(plan.Impact.newShapes.Where(x=>x.ownerId=="one").All(x=>x.inactive));
            _edit.Commit(plan);
            Assert.IsFalse(_edit.Query(new Rect(13,4,.2f,.2f),new ViewContext()).Any(h=>h.shape.ownerId=="one"));
        }

        [Test]
        public void SharedReferencesAndRevert()
        {
            Add(_edit,new Part {id="one",layerId="区域",kind="图形",size=Vector2.one,anchor=new Vector2(13,4),
                visualKey="signal"},New("fixed","other",6));
            var key=_sample.Rooms[1].key;
            var pin=New("paired","pinned",9);
            pin.variant="暖";
            pin.visualOffset=Vector2.right*.125f;
            using (var room=EmberLevelEditSession.Open(key,"test")) Add(room,_edit.Snapshot().Get("one"),New("fixed","other",6),pin);
            var original=Codec.Hash(_edit.Snapshot());
            var plan=Review("冷","signal");
            Assert.IsTrue(string.IsNullOrEmpty(plan.Block),plan.Block);
            Assert.AreEqual(3,plan.Changes.Count(x=>x.changed));
            Assert.IsFalse(plan.Changes.Any(x=>x.changed && x.member is "other" or "pinned"));
            Assert.IsTrue(plan.Changes.Single(x=>x.member=="one" && x.room.roomId==key.roomId).footprint
                .Contains(new Address("区域",new Vector2Int(14,4))));
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(14,4))};
            Assert.Catch(()=>EmberAppearance.Confirm(plan));
            _sample.locks.cells=Array.Empty<Address>();
            _sample.broken=true;
            Assert.Catch(()=>EmberAppearance.Confirm(plan));
            _sample.broken=false;
            Assert.Zero(_sample.Appearance("test").history.cursor);
            string[] keys=null;
            void Refresh(string adapter,string slot,string[] changed) { if (adapter==_sample.Id && slot=="test") keys=changed; }
            EmberAppearance.Invalidated+=Refresh;
            try { EmberAppearance.Confirm(plan); }
            finally { EmberAppearance.Invalidated-=Refresh; }
            CollectionAssert.AreEqual(new[]{"signal"},keys);
            string Resolve(RoomKey room,string visual,string slot="test") => _sample.Appearance(slot).ResolveBinding(room,visual).variant;
            Assert.AreEqual("暖",Resolve(key,"indicator"));
            Assert.AreEqual("暖",Resolve(key,"signal","other"));
            Assert.AreEqual("冷",Resolve(key,"signal"));
            EmberAppearance.Confirm(Review("","signal"));
            EmberAppearance.Confirm(Review("冷"));
            Assert.AreEqual("冷",Resolve(key,"indicator"));
            EmberAppearance.Confirm(Review("暖",room:key));
            Assert.AreEqual("暖",Resolve(key,"signal"));
            Assert.AreEqual("冷",Resolve(_edit.Key,"signal"));
            EmberAppearance.Confirm(EmberAppearance.Review(_edit,null,-1));
            Assert.AreEqual("冷",Resolve(key,"signal"));
            Assert.AreEqual(original,Codec.Hash(_edit.Snapshot()));
            Assert.AreEqual(1,_edit.Cursor);
        }

        [Test]
        public void PreviewOnlyAndUnsafeAssets()
        {
            Add(_edit,New());
            _sample.previewOnly=true;
            var preview=Review("冷","signal");
            StringAssert.Contains("仅预览",preview.Block);
            Assert.Catch(()=>EmberAppearance.Confirm(preview));
            _sample.previewOnly=false;
            _sample.unsafeArt=true;
            var unsafePlan=Review("冷","signal");
            StringAssert.Contains("collider",unsafePlan.Block);
            Assert.Catch(()=>EmberAppearance.Confirm(unsafePlan));
            Assert.Catch(()=>_edit.Preview(Replace(_edit,d=>d.Get("one").variant="冷")));
            Assert.AreEqual(1,_edit.Cursor);
            _sample.unsafeArt=false;
            var stale=Review("冷","signal");
            EmberLevelAdapters.Unregister(_sample);
            Assert.Catch(()=>EmberAppearance.Confirm(stale));
            Assert.IsFalse(File.Exists(_sample.Appearance("test").path));
        }

        [Test]
        public void OffsetProtection()
        {
            Add(_edit,new Part {id="one",layerId="区域",kind="图形",size=Vector2.one,anchor=new Vector2(13,4),
                visualKey="signal"});
            Command Shift(float delta)
            {
                var cmd=Replace(_edit,d=>d.Get("one").visualOffset=Vector2.right*delta);
                cmd.visualOnly=true;
                return cmd;
            }
            _edit.Commit(_edit.Preview(Shift(.125f)));
            var plan=_edit.Preview(Shift(0));
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(14,4))};
            Assert.Catch(()=>_edit.Commit(plan));
            Assert.Catch(()=>_edit.Undo(_edit.Version));
            Assert.Catch(()=>_edit.SaveCopy("other"));
            Assert.AreEqual(2,_edit.Cursor);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(15,4))};
            _edit.Commit(_edit.Preview(Shift(0)));
            Assert.Zero(_edit.Snapshot().Get("one").visualOffset.x);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(14,4))};
            Assert.Catch(()=>_edit.Undo(_edit.Version));
            _sample.locks.cells=Array.Empty<Address>();
            _edit.Undo(_edit.Version);
            _sample.locks.cells=new[]{new Address("区域",new Vector2Int(14,4))};
            Assert.Catch(()=>_edit.Redo(_edit.Version));
        }

        [Test]
        public void NestedAudit()
        {
            var go=new GameObject("audit");
            var clip=new AnimationClip();
            try
            {
                var child=new GameObject("invisible");
                child.transform.SetParent(go.transform);
                child.SetActive(false);
                child.AddComponent<BoxCollider2D>();
                AnimationUtility.SetAnimationEvents(clip,new[]{new AnimationEvent {functionName="move"}});
                var result=EmberAppearanceAudit.Inspect(new UnityEngine.Object[]{go,clip,null},
                    item=>item==clip?new UnityEngine.Object[]{clip}:Array.Empty<UnityEngine.Object>());
                Assert.IsTrue(result.Any(x=>x.Contains("invisible") && x.Contains("物理")));
                Assert.IsTrue(result.Any(x=>x.Contains("move")));
                Assert.IsTrue(result.Any(x=>x.Contains("缺失")));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); UnityEngine.Object.DestroyImmediate(clip); }
        }
        #endregion
    }
}
