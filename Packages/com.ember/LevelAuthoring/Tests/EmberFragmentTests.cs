using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberFragmentTests : EmberLevelEditSample,IEmberFragmentSource,IEmberTerrainSource
    {
        #region 内部参数
        private sealed class Tiles : EmberTerrainPolicy
        {
            public override string Revision=>"1";
            public override bool Owns(Part p)=>p.kind=="tiles";
            public override Cell MapManual(Cell source,Part target,Vector2Int position,bool mirrored)=>
                source.manual=="manual-1" && !mirrored?source:null;
            public override EmberTerrainImage Resolve(EmberObjectContext context,Part p,Cell c,int mask,string signature)=>
                new() {key=string.IsNullOrEmpty(c.manual)?mask.ToString():c.manual,image=Texture2D.whiteTexture};
        }
        private bool _allowed=true;
        private string _conditions="1";
        private Vector2? _obstacle;
        private static readonly Vector2 Anchor=new(14,5);
        public EmberRoomEntry[] Rooms=>new[]{new EmberRoomEntry {key=key}};
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberFragment Capture(bool extended=false,bool art=false)
        {
            var d=Example();
            d.parts=d.parts.Take(4).ToArray();
            d.Get("body").kind="tiles";
            d.Get("grass").kind="trim";
            d.Get("spring").kind="sensor";
            d.Get("spring").visualKey="signal";
            d.Get("support").kind="block";
            foreach (var c in d.Get("body").cells) { c.material="base"; c.rule="edges"; }
            ResetSource(d);
            session=Open("capture"+Guid.NewGuid().ToString("N"));
            var plan=session.Preview(Move());
            session.Commit(plan);
            Assert.AreEqual(4,session.Version);
            var ids=new List<string>{"support","spring"};
            if (extended)
            {
                session.Commit(Replace(doc=>doc.parts=doc.parts.Concat(new[]{
                    new Part {id="end",layerId="support",kind="block",anchor=new Vector2(17,6),size=new Vector2(2,1)},
                    new Part {id="field",layerId="spring",kind="zone",anchor=Anchor,size=new Vector2(3,3),
                        fields=new[]{new Field {id="link",value="end"},new Field {id="direction",value="left"}}}
                }).ToArray()));
                ids.AddRange(new[]{"end","field"});
            }
            if (art) ids.AddRange(new[]{"body","grass"});
            var f=EmberFragmentLibrary.Save(session,ids.ToArray(),Anchor,"fixture");
            Assert.AreEqual(new Vector2(-5,-1),f.parts[0].anchor);
            Assert.AreEqual(new Vector2(-1.5f,0),f.parts[1].anchor);
            return f;
        }

        private void Target(bool empty)
        {
            var d=Example();
            d.parts=empty?Array.Empty<Part>():d.parts.Where(p=>p.id is "tree" or "body" or "grass").ToArray();
            d.groups=Array.Empty<Group>();
            d.layers=d.layers.Reverse().ToArray();
            foreach (var l in d.layers)
            {
                foreach (var p in d.parts.Where(p=>p.layerId==l.id)) p.layerId="target-"+l.role;
                l.id="target-"+l.role;
            }
            ResetSource(d);
            session=Open("target"+Guid.NewGuid().ToString("N"));
        }

        private Command Place(EmberFragment f,int x,int y,bool mirror=false,Dictionary<string,string> bindings=null)
        {
            var cmd=new Command(session) {operationId=Guid.NewGuid().ToString("N"),to=new Vector2(x,y)};
            EmberFragmentPlacement.Begin(cmd,f,mirror,bindings:bindings);
            return cmd;
        }

        private void Put(EmberFragment f,int x,int y)
        {
            var command=Place(f,x,y);
            int cursor=session.Cursor;
            var plan=session.Preview(command);
            Assert.AreEqual(cursor,session.Cursor);
            session.Commit(plan);
            Assert.AreEqual(cursor+1,session.Cursor);
            Assert.IsTrue(session.Commit(session.Preview(command)).Duplicate);
            var d=session.Snapshot();
            var g=d.groups.Last();
            var parts=g.members.Select(d.Get).ToArray();
            Assert.AreEqual(f.parts.Length,parts.Length);
            Assert.IsTrue(parts.All(p=>p.libraryId==Id && p.blueprintId==f.id && p.blueprintRevision==f.revision &&
                p.blueprintHash==f.Hash && p.placementId==parts[0].placementId));
            Assert.AreEqual(new Vector2(x,y),g.pivot);
            Assert.AreEqual(new Vector2(x-5,y-1),parts[0].anchor);
            Assert.AreEqual(new Vector2(x-1.5f,y),parts[1].anchor);
            Assert.AreEqual("signal",parts[1].visualKey);
            Assert.AreEqual("up",parts[1].fields.Single().value);
            Assert.AreEqual(parts[0].id,parts[1].bindings.Single().ownerId);
            Assert.AreEqual(new Vector2(x-2,y),Shapes(null,d,new ViewContext()).Single(s=>s.ownerId==parts[1].id).paths.Single().points[0]);
            if (parts.Length>=4)
            {
                Assert.AreEqual(new Vector2(x+3,y+1),parts[2].anchor);
                Assert.AreEqual(g.pivot,parts[3].anchor);
                Assert.AreEqual(parts[2].id,parts[3].fields.Single(v=>v.id=="link").value);
                Assert.AreEqual("left",parts[3].fields.Single(v=>v.id=="direction").value);
                var shape=Shapes(null,d,new ViewContext()).Single(s=>s.ownerId==parts[3].id);
                Assert.AreEqual(Vector2.left,shape.normal);
                Assert.AreEqual(g.pivot,shape.paths.Single().points[0]);
                Assert.AreEqual(g.pivot+new Vector2(3,3),shape.paths.Single().points[2]);
            }
            if (parts.Length==6)
            {
                Assert.AreEqual(5,parts[4].cells.Length);
                var cell=parts[4].cells.Single(c=>!string.IsNullOrEmpty(c.manual));
                Assert.AreEqual(17,cell.seed);
                Assert.AreEqual(new Vector2Int(x-3,y-1),cell.position);
                Assert.AreEqual(new Vector2(x-3.75f,y),parts[5].anchor);
                Assert.AreEqual(.125f,parts[5].visualOffset.x);
                Assert.AreEqual(parts[4].id,parts[5].bindings.Single().ownerId);
            }
            TestContext.WriteLine($"cursor {cursor}->{session.Cursor} group {Codec.Json(g)} "+
                string.Join(" ",parts.Select(p=>p.kind+p.anchor.ToString("F2")+" "+p.placementId)));
        }
        private void CheckArea(Rect area)
        {
            if (!_allowed) throw new InvalidDataException("能力不足");
            if (_obstacle.HasValue && area.Contains(_obstacle.Value))
                throw new InvalidDataException("净空 "+_obstacle);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberCanvasFrame Frame(RoomKey room,Document d)=>new();
        public EmberCanvasStyle Style(RoomKey room,Part p,Shape shape)=>new();
        public EmberWorkbenchExtension[] Extensions(RoomKey room)=>Array.Empty<EmberWorkbenchExtension>();
        public EmberTerrainPolicy Terrain(EmberObjectContext context)=>new Tiles();
        public Protection Protection(EmberObjectContext context)=>protection;
        public EmberCanvasStyle Style(EmberObjectContext context,Part p,Shape h)=>new();
        public Shape[] Shapes(EmberObjectContext context,Document d,ViewContext view)=>
            d.parts.Where(p=>p.kind is "sensor" or "zone").Select(p=>p.kind=="zone"?
                new Shape {id="area",ownerId=p.id,normal=p.fields.Single(x=>x.id=="direction").value=="left"?
                    Vector2.left:Vector2.right,paths=new[]{Box(p.anchor,p.size.x,p.size.y)}}:
                new Shape {id="action",ownerId=p.id,paths=new[]{Box(p.anchor-new Vector2(.5f,0),1,.5f)}}).ToArray();
        public IEditRule[] Rules(EmberObjectContext context)=>Array.Empty<IEditRule>();
        public EmberFragmentPolicy Fragments(EmberObjectContext context)=>new()
        {
            libraryId=Id,revision=_conditions,
            describe=p=>p.kind switch
            {
                "block"=>new EmberFragmentType {mirror=_=>{}},
                "tiles" or "trim"=>new EmberFragmentType {art=true},
                "zone"=>new EmberFragmentType {references=new[]{"link"},values=new[]{"direction"},
                    accepts=(field,target)=>field=="link" && target.kind=="block" && target.version==1},
                "sensor"=>new EmberFragmentType {values=new[]{"direction"}},
                _=>null
            },
            constraints=(d,ids,a)=>ids.Contains("field")?new[]{new Field {id="clear",value="1"}}:Array.Empty<Field>(),
            validate=(d,g,fields)=>
            {
                if (fields.Length!=0) CheckArea(new Rect(g.pivot,new Vector2(3,3)));
            },
            inspect=(before,after,impact)=>
            {
                foreach (var area in after.parts.Where(p=>p.kind=="zone"))
                    CheckArea(new Rect(area.anchor,area.size));
            }
        };

        [TearDown] public void CleanLibrary() => Clean(Id);
        internal static void Clean(string id)
        {
            var root=EmberFragmentLibrary.Root(id);
            ApplyTransaction.CheckPath(root);
            if (!Directory.Exists(root)) return;
            foreach (var file in Directory.EnumerateFiles(root,"*.json")) File.Delete(file);
            Directory.Delete(root);
        }

        [Test] public void PairAndExternal()
        {
            var simple=Capture();
            var external=EmberFragmentLibrary.Save(session,new[]{"spring"},Anchor,"external");
            var block=EmberFragmentLibrary.Save(session,new[]{"support"},Anchor,"mirror");
            Target(false);
            var original=session.Snapshot();
            Put(simple,6,2);
            Put(simple,17,2);
            var d=session.Snapshot();
            Assert.AreEqual(2,d.groups.Length);
            Assert.IsTrue(Codec.Equal(original.parts,d.parts.Take(3).ToArray()));
            RejectUnchanged(session,()=>session.Preview(Place(simple,6,2)));
            RejectUnchanged(session,()=>session.Preview(Place(simple,6,8,true)));
            RejectUnchanged(session,()=>Place(external,6,8));
            var binding=new Dictionary<string,string> {["s0"]=d.groups[0].members[0]};
            var ticket=session.Preview(Place(external,6,8,bindings:binding));
            Assert.AreEqual(binding["s0"],ticket.After.parts.Last().bindings.Single().ownerId);
            session.Cancel(ticket);
            ticket=session.Preview(Place(block,6,8,true));
            Assert.AreEqual(new Vector2(6,7),ticket.After.parts.Last().anchor);
            session.Cancel(ticket);
            session.Commit(session.Preview(Move("first",1,d.groups[0].members[0])));
            foreach (var member in d.groups[1].members) Assert.IsTrue(Codec.Equal(d.Get(member),session.Snapshot().Get(member)));
        }

        [Test] public void OriginAndRegroup()
        {
            var simple=Capture();
            Target(true);
            Put(simple,6,2);
            Put(simple,17,2);
            var d=session.Snapshot();
            var first=d.groups[0].members[0];
            var second=d.groups[1].members[0];
            RejectUnchanged(session,()=>Replace(x=>{
                x.Get(second).placementId=x.Get(first).placementId;
                x.Get(second).anchor=x.Get(first).anchor;
            }));
            RejectUnchanged(session,()=>Replace(x=>x.Get(second).placementId=""));
            RejectUnchanged(session,()=>Replace(x=>x.Get(second).blueprintRevision++));
            RejectUnchanged(session,()=>Replace(x=>x.Get(second).anchor=x.Get(first).anchor));
            RejectUnchanged(session,()=>Replace(x=>{
                var clone=Codec.Copy(x.Get(second));
                clone.id="copy";
                clone.anchor+=Vector2.up*3;
                x.parts=x.parts.Append(clone).ToArray();
            }));
            session.Commit(Replace(x=>x.groups=Array.Empty<Group>()));
            session.Commit(session.Preview(Move("shift",1,first)));
            session.Commit(Replace(x=>x.groups=new[]{new Group {id="mix",pivot=Vector2.one,members=new[]{first,second}}}));
            var changed=session.Snapshot();
            Assert.AreEqual(d.Get(first).placementId,changed.Get(first).placementId);
            Assert.AreEqual(d.Get(second).placementId,changed.Get(second).placementId);
            session.Undo(session.Version);
            session.Redo(session.Version);
            Assert.IsTrue(Codec.Equal(changed,session.Snapshot()));
            var receiver=Open("bad-origin");
            var draft=Codec.Unpack<Draft>(session.Export(false));
            changed.Get(first).blueprintRevision++;
            draft.current=draft.applied=changed;
            RejectUnchanged(receiver,()=>receiver.PreviewImport(Codec.Pack(draft),ImportMode.Merge));
            TestContext.WriteLine("origin tamper, duplicate placement, overlap and bad import refused; regroup + history stable");
        }

        [Test] public void FieldEndpoints()
        {
            var plain=Capture(true);
            var field=EmberFragmentLibrary.Save(session,new[]{"field"},Anchor,"field");
            Target(true);
            Put(plain,6,2);
            var d=session.Snapshot();
            string owner=d.groups[0].members[2],other=d.groups[0].members[0],wrong=d.groups[0].members[1];
            var bindings=new Dictionary<string,string> {["s0"]=owner};
            var cmd=Place(field,17,7,bindings:bindings);
            var ticket=session.Preview(cmd);
            CollectionAssert.DoesNotContain(ticket.Impact.members,owner);
            Assert.IsFalse(ticket.Impact.writes.Any(w=>w.layer==d.Get(owner).layerId));
            protection.members=new[]{owner};
            RejectUnchanged(session,()=>session.Commit(ticket));
            protection=new Protection {layers=new[]{d.Get(owner).layerId}};
            RejectUnchanged(session,()=>session.Preview(cmd));
            protection=new Protection();
            session.SetScope(new Scope {hidden=new[]{d.Get(owner).layerId}});
            RejectUnchanged(session,()=>session.Preview(cmd));
            session.SetScope(new Scope {mode=SelectionMode.Single,active="target-interaction"});
            RejectUnchanged(session,()=>session.Preview(cmd));
            session.SetScope(new Scope {linked=true});
            session.Commit(session.Preview(cmd));
            string id=session.Snapshot().parts.Last().id;
            Plan Rebind(string target)=>Replace(x=>x.Get(id).fields.Single(f=>f.id=="link").value=target);
            RejectUnchanged(session,()=>Rebind(wrong));
            RejectUnchanged(session,()=>Rebind("missing"));
            protection.members=new[]{owner};
            RejectUnchanged(session,()=>Rebind(other));
            protection.members=new[]{other};
            RejectUnchanged(session,()=>Rebind(other));
            protection=new Protection();
            var exchange=session.Export();
            session.Undo(session.Version);
            Lock(9,3,"target-collision");
            RejectUnchanged(session,()=>session.Redo(session.Version));
            RejectUnchanged(session,()=>session.PreviewImport(exchange,ImportMode.Merge));
            protection=new Protection();
            session.Redo(session.Version);
            session.Commit(Rebind(other));
            TestContext.WriteLine("old/new endpoints, hidden, layer, scope, post-preview, redo, merge and wrong type verified");
        }

        [Test] public void OffsetAndNeighbors()
        {
            var sourceGrid=Matrix4x4.Translate(new Vector3(2,1,0));
            var targetGrid=Matrix4x4.Translate(new Vector3(4,-2,0));
            var unit=Matrix4x4.identity;
            Assert.AreEqual(new Vector2Int(11,4),EmberFragmentLibrary.ConvertCell(new Vector2Int(13,5),sourceGrid,unit));
            Assert.Catch(()=>EmberFragmentLibrary.ConvertCell(Vector2Int.one,Matrix4x4.Scale(new Vector3(2,1,1)),unit));
            Assert.Catch(()=>EmberFragmentLibrary.ConvertCell(Vector2Int.one,unit,Matrix4x4.zero));
            var art=Capture(true,true);
            Target(true);
            var d=session.Snapshot();
            d.parts=new[]{new Part {id="neighbor",layerId="target-terrain",kind="tiles",anchor=new Vector2(6,6),
                cells=new[]{new Cell {id="next",material="base",position=new Vector2Int(6,6)}}}};
            ResetSource(d);
            session=Open("neighbor");
            var command=Place(art,6,7);
            var plan=session.Preview(command);
            Assert.Contains("neighbor",plan.Impact.members);
            var manual=plan.After.parts.SelectMany(p=>p.cells).Single(c=>c.manual=="manual-1");
            var target=EmberFragmentLibrary.ConvertCell(manual.position,unit,targetGrid);
            Assert.AreEqual(new Vector2Int(7,4),target);
            Assert.AreEqual(manual.position,EmberFragmentLibrary.ConvertCell(target,targetGrid,unit));
            Lock(6,6,"target-terrain");
            RejectUnchanged(session,()=>session.Commit(plan));
            protection=new Protection();
            plan=session.Preview(command);
            var path=Directory.GetFiles(EmberFragmentLibrary.Root(Id),"*.json").Single();
            var bytes=File.ReadAllBytes(path);
            try
            {
                File.WriteAllText(path,"{}");
                RejectUnchanged(session,()=>session.Commit(plan));
                Assert.AreEqual("{}",File.ReadAllText(path));
            }
            finally { File.WriteAllBytes(path,bytes); }
            session.Commit(session.Preview(command));
            Lock(6,6,"target-terrain");
            RejectUnchanged(session,()=>session.Undo(session.Version));
            protection=new Protection();
            session.Undo(session.Version);
            Assert.IsTrue(Codec.Equal(d,session.Snapshot()));
            TestContext.WriteLine("grid (13,5) -> (11,4) -> (3,6) -> (7,4); protected neighbor (6,6) blocks commit and undo");
        }

        [Test] public void FourPlacements()
        {
            var plain=Capture(true);
            var art=Capture(true,true);
            Target(true);
            session.SetScope(new Scope());
            RejectUnchanged(session,()=>session.Preview(Place(plain,6,2)));
            session.SetScope(new Scope {linked=true});
            Put(plain,6,2);
            var d=session.Snapshot();
            Assert.AreEqual(new Vector3(106,-18,0),d.localToWorld.MultiplyPoint3x4(d.groups[0].pivot));
            Put(plain,17,2);
            Put(art,6,7);
            var prior=session.Snapshot();
            var ticket=session.Preview(Place(art,17,7));
            Lock(14,6,"target-terrain");
            RejectUnchanged(session,()=>session.Commit(ticket));
            protection=new Protection();
            _obstacle=new Vector2(18,8);
            RejectUnchanged(session,()=>session.Preview(Place(art,17,7)));
            _obstacle=null;
            _allowed=false;
            RejectUnchanged(session,()=>session.Preview(Place(art,17,7)));
            _allowed=true;
            ticket=session.Preview(Place(art,17,7));
            _conditions="2";
            RejectUnchanged(session,()=>session.Commit(ticket));
            Put(art,17,7);
            d=session.Snapshot();
            Assert.AreEqual(4,d.parts.Select(p=>p.placementId).Distinct().Count());
            Assert.AreEqual(20,d.parts.Length);
            var shapes=Shapes(null,d,new ViewContext());
            Assert.AreEqual(4,shapes.Count(s=>s.id=="area"));
            Assert.AreEqual(4,shapes.Count(s=>s.id=="action"));
            Assert.AreEqual(8,shapes.Select(s=>s.ownerId).Distinct().Count());
            Assert.AreEqual(8,d.parts.Count(p=>p.kind=="block"));
            Assert.AreEqual(10,d.parts.Sum(p=>p.cells.Length));
            session.Undo(session.Version);
            Assert.IsTrue(Codec.Equal(prior,session.Snapshot()));
            _allowed=false;
            RejectUnchanged(session,()=>session.Redo(session.Version));
            _allowed=true;
            _obstacle=new Vector2(18,8);
            RejectUnchanged(session,()=>session.Redo(session.Version));
            _obstacle=null;
            session.Redo(session.Version);
            Assert.IsTrue(Codec.Equal(d,session.Snapshot()));
            var next=EmberFragmentLibrary.Save(session,d.groups.Last().members,Vector2.zero,"updated",previous:art);
            Assert.AreNotEqual(art.parts[0].anchor,next.parts[0].anchor);
            Assert.AreEqual(2,next.revision);
            RejectUnchanged(session,()=>EmberFragmentLibrary.Save(session,d.groups.Last().members,d.groups.Last().pivot,"stale",previous:art));
            Assert.AreEqual(3,EmberFragmentLibrary.Read(Id).Length);
            var receiver=Open("merge");
            var exchange=session.Export();
            var apply=session.PreviewApply();
            _obstacle=new Vector2(18,8);
            RejectUnchanged(session,()=>Confirm(session,apply));
            RejectUnchanged(session,()=>session.SaveCopy("blocked"));
            Assert.IsFalse(File.Exists(EmberLevelDraftStore.DraftPath(key,"blocked")));
            RejectUnchanged(receiver,()=>receiver.PreviewImport(exchange,ImportMode.Merge));
            _obstacle=null;
            Confirm(receiver,receiver.PreviewImport(exchange,ImportMode.Merge));
            Assert.IsTrue(Codec.Equal(d,receiver.Snapshot()));
            Clean(Id);
            TestContext.WriteLine("verified 4 area + 4 action owners, keys, direction, redo/apply/copy/merge blocked, then offline");
            Assert.IsTrue(Codec.Equal(d,session.Snapshot()));
            Confirm(session,session.PreviewApply());
            var snapshot=Codec.Unpack<Draft>(session.Export(false));
            Assert.AreEqual(0,snapshot.history.Length);
            var imported=Open("history-free");
            Confirm(imported,imported.PreviewImport(session.Export(false),ImportMode.NewSlot));
            Assert.Zero(imported.HistoryCount);
            Assert.IsTrue(Codec.Equal(d,imported.Snapshot()));
            Assert.IsTrue(Codec.Equal(d,snapshot.current));
            var reopened=Open("reopen");
            Assert.AreEqual(0,reopened.HistoryCount);
            Assert.IsTrue(Codec.Equal(d,reopened.Snapshot()));
            var copy=EmberFragmentLibrary.Save(reopened,d.groups[0].members,d.groups[0].pivot,"copy");
            Assert.AreNotEqual(plain.id,copy.id);
            Assert.IsTrue(copy.parts.All(p=>string.IsNullOrEmpty(p.placementId) && string.IsNullOrEmpty(p.blueprintId)));
            TestContext.WriteLine("applied "+Codec.Hash(d)+" reopen "+Codec.Hash(reopened.Snapshot())+" history=0");
        }
        #endregion
    }
}
