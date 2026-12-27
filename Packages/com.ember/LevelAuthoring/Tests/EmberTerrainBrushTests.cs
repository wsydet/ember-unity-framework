using System;
using System.IO;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberTerrainFixturePolicy : EmberTerrainPolicy
    {
        internal bool allow=true;
        public override bool Making=>allow;
        public override string Revision=>"1";
        public override bool Owns(Part p)=>p.id is "body" or "neighbor";
        public override int Mask(Document d,Part p,Cell c,int neighbors)=>neighbors&15;
        public override Cell MapManual(Cell source,Part target,Vector2Int position,bool mirrored)=>
            !mirrored && source.manual=="manual-1"?source:null;
        public override EmberTerrainImage Resolve(EmberObjectContext context,Part p,Cell c,int mask,string signature)
        {
            bool manual=!string.IsNullOrEmpty(c.manual);
            if (!manual && c.rule=="missing") return null;
            var binding=manual || string.IsNullOrEmpty(p.visualKey)?null:context.Map.Resolve(context.Room,p).item;
            return new EmberTerrainImage {key=manual?c.manual:mask+"/"+c.rule+"/"+c.seed,image=binding?.image??Texture2D.whiteTexture,
                tint=manual?new Color(1,.6f,.17f):new Color(.1f,.52f+.025f*mask,.8f),offset=binding?.offset??Vector2.zero};
        }
    }

    public sealed class EmberTerrainBrushTests : EmberLevelEditSample,IEmberTerrainSource
    {
        private readonly EmberTerrainFixturePolicy _policy=new();
        public EmberRoomEntry[] Rooms=>new[]{new EmberRoomEntry {key=key}};
        public EmberCanvasFrame Frame(RoomKey room,Document d)=>new();
        public EmberCanvasStyle Style(RoomKey room,Part p,Shape shape)=>new();
        public EmberWorkbenchExtension[] Extensions(RoomKey room)=>Array.Empty<EmberWorkbenchExtension>();
        public EmberTerrainPolicy Terrain(EmberObjectContext context)=>_policy;
        public Protection Protection(EmberObjectContext context)=>protection;
        public EmberCanvasStyle Style(EmberObjectContext context,Part p,Shape h)=>new();
        public Shape[] Shapes(EmberObjectContext context,Document d,ViewContext view)=>Shapes(d,view);
        public IEditRule[] Rules(EmberObjectContext context)=>Array.Empty<IEditRule>();

        private EmberTerrainProjection Projection=>new EmberObjectContext(this,key,session.Slot).Terrain;

        private void StartGrid(bool nine)
        {
            var d=Example();
            if (nine) d.Get("body").cells=(from x in Enumerable.Range(4,3) from y in Enumerable.Range(4,3)
                select new Cell {id=x+"-"+y,position=new Vector2Int(x,y),material="A"}).ToArray();
            ResetSource(d);
            session=Open("grid");
        }

        private Command Stroke(EmberTerrainAction action,string id,int dx=0,string rule="")=>
            new EmberTerrainStroke {owner="body",selected=new[]{id},action=action,delta=new Vector2Int(dx,0),
                manual="manual-1",seed=17,rule=rule}.Set(new Command(session){operationId=Guid.NewGuid().ToString("N")});

        private void Commit(Command c)=>session.Commit(session.Preview(c));

        [Test]
        public void CenterProtectionAndMerge()
        {
            StartGrid(true);
            var projection=Projection;
            var original=projection.Project(session.Snapshot());
            projection.Project(session.Snapshot());
            Assert.AreEqual(0,projection.LastEvaluations);
            Assert.AreEqual(0,projection.LastMasks);
            var changed=session.Snapshot();
            changed.Get("body").cells=changed.Get("body").cells.Where(c=>c.id!="5-5").ToArray();
            projection.Project(changed);
            Assert.AreEqual(8,projection.LastMasks);
            Assert.AreEqual(4,projection.LastEvaluations);
            TestContext.WriteLine($"masks {projection.LastMasks} images {projection.LastEvaluations}");
            Command Clear()=>Stroke(EmberTerrainAction.Erase,"5-5");
            var plan=session.Preview(Clear());
            var rows=projection.Project(plan.After);
            Assert.AreNotEqual(original["4-5"].mask,rows["4-5"].mask);
            Assert.IsTrue(Codec.Equal(original["4-5"].shape.paths,rows["4-5"].shape.paths));
            Assert.AreEqual(5,plan.Impact.writes.Length);
            Assert.AreEqual(9,plan.Impact.reads.Length);
            TestContext.WriteLine(Codec.Json(plan.Impact));
            protection.members=new[]{"body"};
            RejectUnchanged(session,()=>session.Preview(Clear()));
            protection=new Protection();
            Lock(4,5);
            RejectUnchanged(session,()=>session.Commit(plan));
            Lock(4,4);
            Commit(Clear());
            var incoming=session.Export();
            Lock(4,5);
            RejectUnchanged(session,()=>session.Undo(session.Version));
            RejectUnchanged(session,()=>session.PreviewApply());
            protection=new Protection();
            session.Undo(session.Version);
            Lock(4,5);
            RejectUnchanged(session,()=>session.Redo(session.Version));
            RejectUnchanged(session,()=>session.Preview(Clear()));
            RejectUnchanged(session,()=>session.PreviewImport(incoming,ImportMode.Merge));
            protection=new Protection();
            session.Redo(session.Version);
            Assert.AreEqual(8,session.Snapshot().Get("body").cells.Length);
        }

        [Test]
        public void PaintAndErase()
        {
            StartGrid(false);
            var stroke=new EmberTerrainStroke {action=EmberTerrainAction.Paint,owner="body",material="A",seed=7,
                rule="tall",points=new[]{new Vector2Int(12,4)}};
            Command Paint()=>stroke.Set(new Command(session){operationId=Guid.NewGuid().ToString("N")});
            RejectUnchanged(session,()=>session.Preview(Paint()));
            stroke.points=new[]{new Vector2Int(16,4),new Vector2Int(17,4)};
            var plan=session.Preview(Paint());
            Assert.AreEqual(2,plan.Impact.added.Length);
            Assert.AreEqual(2,plan.Impact.writes.Length);
            session.Commit(plan);
            var a=session.Snapshot().Get("body").cells.Last();
            Assert.AreEqual(7,a.seed);
            Assert.AreEqual("tall",a.rule);
            stroke.action=EmberTerrainAction.Material;
            stroke.selected=new[]{a.id};
            stroke.material="B";
            var material=session.Preview(Paint());
            Assert.AreEqual(2,material.Impact.writes.Length);
            session.Commit(material);
            Commit(Stroke(EmberTerrainAction.Erase,a.id));
            session.Undo(session.Version);
            Assert.AreEqual("B",session.Snapshot().Get("body").cells.Last().material);
            var illegal=Stroke(EmberTerrainAction.Unlock,"c12");
            illegal.visualOnly=true;
            RejectUnchanged(session,()=>session.Preview(illegal));
        }

        [Test]
        public void ManualAndPlacement()
        {
            StartGrid(true);
            var missing=session.Preview(Stroke(EmberTerrainAction.Variant,"5-5",rule:"missing"));
            Assert.IsTrue(missing.Impact.applyBlocks.Single().Contains("缺形"));
            session.Commit(missing);
            RejectUnchanged(session,()=>session.PreviewApply());
            Commit(Stroke(EmberTerrainAction.Lock,"5-5"));
            RejectUnchanged(session,()=>session.Preview(Stroke(EmberTerrainAction.Move,"5-5",1)));
            var plan=session.Preview(Stroke(EmberTerrainAction.Move,"5-5",5));
            StringAssert.Contains("15 → 0",plan.Impact.warnings.Single());
            Assert.IsFalse(plan.Impact.reads.Any(a=>a.cell.x==8));
            Assert.AreEqual("manual-1",Projection.Project(plan.After)["5-5"].style.label);
            session.Cancel(plan);
            var all=session.Preview(Move());
            Assert.IsEmpty(all.Impact.warnings);
            session.Cancel(all);
            var before=session.Snapshot();
            var after=before.Copy();
            var target=after.Get("body");
            var center=target.cells.Single(c=>c.id=="5-5");
            var mapped=Projection.Manual(center,target,new Vector2Int(14,6),"new",false);
            Assert.AreEqual(17,mapped.seed);
            Assert.Catch(()=>Projection.Manual(center,target,mapped.position,"other",true));
            target.cells=target.cells.Append(mapped).ToArray();
            var hash=Codec.Hash(after);
            Assert.AreEqual(1,Projection.Preflight(before,after).writes.Length);
            Assert.AreEqual(hash,Codec.Hash(after));
            mapped.position=center.position;
            Assert.Catch(()=>Projection.Preflight(before,after));
            Commit(Stroke(EmberTerrainAction.Unlock,"5-5"));
            Assert.IsNotEmpty(session.Preview(Stroke(EmberTerrainAction.Move,"5-5",5)).Impact.applyBlocks);
        }

        [Test]
        public void FiveCellsAndRestoredBase()
        {
            var sourceDoc=Example();
            sourceDoc.parts=sourceDoc.parts.Append(new Part {id="neighbor",layerId="body",kind="sample",
                anchor=new Vector2(15,4),cells=new[]{new Cell {id="fixed",position=new Vector2Int(15,4),material="B"}}}).ToArray();
            ResetSource(sourceDoc);
            session=Open("grid");
            var original=Projection.Project(session.Snapshot());
            var command=Move();
            var plan=session.Preview(command);
            Assert.AreEqual(new Vector2Int(9,4),plan.Impact.added.Single().cell);
            Assert.AreEqual(new Vector2Int(14,4),plan.Impact.removed.Single().cell);
            TestContext.WriteLine(Codec.Json(plan.Impact));
            Assert.AreEqual(10.25f,plan.After.Get("grass").anchor.x);
            Assert.AreEqual(.125f,plan.After.Get("grass").visualOffset.x);
            Assert.AreEqual(12.5f,plan.After.Get("spring").anchor.x);
            Assert.AreEqual(11,plan.After.Get("body").cells.Single(c=>c.manual=="manual-1").position.x);
            session.Commit(plan);
            Commit(command);
            Assert.AreEqual(4,session.Version);
            Confirm(session,session.PreviewApply());
            Commit(Move("again"));
            session.Undo(session.Version);
            var data=session.Export();
            var expected=Projection.Project(session.Snapshot());
            Assert.IsTrue(Codec.Equal(original["fixed"].shape,expected["fixed"].shape));
            Assert.False(plan.Impact.writes.Contains(new Address("body",new Vector2Int(15,4))));
            ResetSource(sourceDoc);
            var restored=Open("restored");
            Confirm(restored,restored.PreviewImport(data,ImportMode.NewSlot));
            Assert.AreEqual(10,restored.AppliedSnapshot().Get("support").anchor.x);
            var apply=restored.PreviewApply();
            Assert.AreEqual(4,apply.Impact.members.Length);
            Confirm(restored,apply);
            restored.Dispose();
            restored=Open("restored");
            Assert.AreEqual(9,restored.Snapshot().Get("support").anchor.x);
            var reopened=new EmberObjectContext(this,key,restored.Slot).Terrain.Project(restored.Snapshot());
            CollectionAssert.AreEquivalent(expected.Keys,reopened.Keys);
            foreach (var id in expected.Keys)
            {
                Assert.AreEqual(expected[id].mask,reopened[id].mask,id);
                Assert.AreEqual(expected[id].style.label,reopened[id].style.label,id);
                Assert.IsTrue(Codec.Equal(expected[id].shape,reopened[id].shape),id);
                TestContext.WriteLine($"reopen {id} mask={reopened[id].mask} key={reopened[id].style.label}");
            }
            Assert.AreEqual("manual-1",reopened["c12"].style.label);
            Assert.AreEqual(17,restored.Snapshot().Get("body").cells.Single(c=>c.id=="c12").seed);
            Assert.True(restored.PreviewApply().NoChange);
            restored.Redo(restored.Version);
            Assert.AreEqual(8,restored.Snapshot().Get("support").anchor.x);
            Assert.AreEqual("manual-1",Projection.Project(restored.Snapshot())["c12"].style.label);
        }

        [Test]
        public void FractionAndProjection()
        {
            StartGrid(false);
            var s=session.CurrentScope;
            s.linked=false;
            session.SetScope(s);
            Commit(Move("start",-4,"support"));
            Commit(Move("a",.75f,"support"));
            Assert.AreEqual(6.75f,session.Snapshot().Get("support").anchor.x);
            Assert.AreEqual(6,session.Snapshot().Get("support").SelectionCell.x);
            Commit(Move("b",.25f,"support"));
            Assert.AreEqual(7,session.Snapshot().Get("support").SelectionCell.x);
            Commit(Move("c",.25f,"support"));
            Assert.AreEqual(7.25f,session.Snapshot().Get("support").anchor.x);
            Assert.AreEqual(7,session.Snapshot().Get("support").SelectionCell.x);
            Commit(Move("back",-.75f,"support"));
            Assert.AreEqual(6,session.Snapshot().Get("support").SelectionCell.x);
            session.Undo(session.Version);
            Assert.AreEqual(7.25f,session.Snapshot().Get("support").anchor.x);
            var p=session.Snapshot().Get("body");
            p.cells=p.cells.Where(c=>c.id=="c13").ToArray();
            session.Commit(Replace(d=>d.Get("body").cells=p.cells));
            Plan Offset(float x)=>Replace(d=>d.Get("body").visualOffset=Vector2.right*x,true);
            session.Commit(Offset(.125f));
            var plan=Offset(0);
            Lock(14,4);
            RejectUnchanged(session,()=>session.Commit(plan));
            RejectUnchanged(session,()=>session.Undo(session.Version));
            RejectUnchanged(session,()=>session.SaveCopy("locked"));
            Lock(15,4);
            session.Commit(Offset(0));
            var image=new EmberAppearanceItem {image=Texture2D.whiteTexture,key="art"};
            Assert.AreEqual(1,Selection.Footprint(EmberTerrainProjection.Footprints(p,image).Single()).Count());
            p.cells[0].clip=new Rect(0,0,.5f,1);
            p.cells[0].transform=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(0,0,90),new Vector3(-1,1,1));
            var shape=EmberTerrainProjection.Footprints(p,image).Single();
            Assert.AreEqual(4.5f,shape.paths[0].points.Min(v=>v.y),.001f);
        }
    }
}
