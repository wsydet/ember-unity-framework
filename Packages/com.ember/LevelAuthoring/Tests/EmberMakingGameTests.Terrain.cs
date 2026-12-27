using System;
using System.Collections;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed partial class EmberMakingGameTests
    {
        private bool _terrainTest;

        private sealed class TerrainSource : Source,IEmberTerrainSource
        {
            internal readonly EmberTerrainFixturePolicy policy=new();
            internal bool sameSize;
            public EmberTerrainPolicy Terrain(EmberObjectContext context)=>context.Room.roomId=="gallery"?policy:null;
            public IEditRule[] Rules(EmberObjectContext context)=>Rules(context.Room);
            public Protection Protection(EmberObjectContext context)=>protection;
            public EmberCanvasStyle Style(EmberObjectContext context,Part part,Shape shape)=>Style(context.Room,part,shape);
            public Shape[] Shapes(EmberObjectContext context,Document d,ViewContext view)=>Shapes(d,view);
            public override EmberAppearanceMap Appearance(string slot)
            {
                var map=base.Appearance(slot);
                map.cells=EmberTerrainProjection.Footprints;
                foreach (var item in map.items.Where(i=>i.key=="signal" && i.variant=="冷"))
                {
                    if (sameSize) { item.image=Texture2D.whiteTexture; item.revision="2"; }
                    else item.offset=Vector2.right*.125f;
                }
                return map;
            }

            public override SourceSnapshot Read(RoomKey key)
            {
                var source=base.Read(key);
                if (key.roomId!="gallery") return source;
                var d=source.document;
                d.parts=d.parts.Append(new Part {id="body",layerId="图形",kind="图形",visualKey="signal",anchor=new Vector2(3,6),
                    cells=Enumerable.Range(3,5).Select(i=>new Cell {id="dot"+i,position=new Vector2Int(i,6),
                        material="ink",manual=i==5?"manual-1":"",seed=17}).ToArray()}).ToArray();
                source.fingerprint+=Codec.Hash(d);
                return source;
            }
        }

        [Test]
        public void SharedTerrainCells()
        {
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new TerrainSource {sameSize=true};
            EmberLevelAdapters.Register(source,"",()=>true);
            var key=source.Rooms[1].key;
            using var edit=EmberLevelEditSession.Open(key,"test");
            var selection=new EmberAppearanceSelection {pack="冷"};
            var path=source.Appearance(edit.Slot).path;
            var initial=ApplyTransaction.Stamp(path);
            void Lock(int x)=>source.protection.cells=new[]{new Address("图形",new Vector2Int(x,6))};
            Lock(5);
            var ticket=EmberAppearance.Review(edit,selection);
            Assert.IsTrue(string.IsNullOrEmpty(ticket.Block),ticket.Block);
            var cells=ticket.Changes.Where(r=>r.member=="body").SelectMany(r=>r.footprint).Select(a=>a.cell.x).Distinct().ToArray();
            CollectionAssert.AreEquivalent(new[]{3,4,6,7},cells);
            Lock(3);
            StringAssert.Contains("锁格",EmberAppearance.Review(edit,selection).Block);
            StringAssert.Contains("锁格",Assert.Catch(()=>EmberAppearance.Confirm(ticket)).Message);
            Assert.AreEqual(initial,ApplyTransaction.Stamp(path));
            source.sameSize=false;
            Lock(8);
            StringAssert.Contains("锁格",EmberAppearance.Review(edit,selection).Block);
            Assert.AreEqual(initial,ApplyTransaction.Stamp(path));
            TestContext.WriteLine("fixed 5 excluded, same bounds texture 3 protected, projected 8 protected, source unchanged");
        }

        public static void TerrainWindow(string output)
        {
            ApplyTransaction.CheckPath(output);
            if (_active!=null || EditorApplication.isPlayingOrWillChangePlaymode || Directory.Exists(output) ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() ||
                !Path.GetFullPath(output).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar))
                throw new InvalidOperationException("请关闭工作台并指定新目录");
            Directory.CreateDirectory(output);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new TerrainSource();
            EmberLevelAdapters.Register(source,"",()=>true);
            var key=source.Rooms[1].key;
            var window=EmberLevelWorkbench.OpenRoom(key,"test");
            var canvas=window.Current;
            var probe=new EmberMakingGameTests {_dir=output,_canvas=canvas};
            var path=EmberLevelDraftStore.DraftPath(key,"test");
            try
            {
                window.position=new Rect(40,80,1250,830);
                window.Focus();
                canvas.Library="画笔";
                canvas.SelectTool(EmberCanvasMode.Move,"ember.terrain");
                Paint(window);
                var border=(RectOffset)Parent(window).GetType().GetProperty("borderSize",FLAGS).GetValue(Parent(window));
                void Send(EventType type,float x,float y)
                {
                    var pos=canvas.ToScreen(new Vector2(x,y));
                    window.SendEvent(new Event {type=type,button=0,mousePosition=pos+new Vector2(border.left,border.top)});
                    Paint(window);
                    probe.Log(type+" "+pos+" "+canvas.Status);
                }
                void Mode(int x,int y)
                {
                    var button=new Vector2(x+border.left,y+border.top);
                    foreach (var type in new[]{EventType.MouseDown,EventType.MouseUp})
                        window.SendEvent(new Event {type=type,button=0,mousePosition=button});
                    Paint(window);
                }
                void Pick(float x,float y,int count)
                {
                    Send(EventType.MouseDown,x,y);
                    Send(EventType.MouseUp,x,y);
                    StringAssert.Contains(count+" 格",canvas.Status);
                }
                Send(EventType.MouseDown,3.5f,6.5f);
                Send(EventType.MouseDrag,7.5f,6.5f);
                Send(EventType.MouseUp,7.5f,6.5f);
                StringAssert.Contains("5 格",canvas.Status);
                probe.Capture(window,"selected");
                Mode(150,132);
                Pick(5.5f,6.5f,5);
                probe.Capture(window,"connected");
                Mode(49,132);
                var selection=new EmberAppearanceSelection {pack="冷"};
                source.protection.cells=new[]{new Address("图形",new Vector2Int(8,6))};
                var review=EmberAppearance.Review(canvas.Edit,selection);
                StringAssert.Contains("锁格",review.Block);
                probe.Log(review.Block);
                source.protection=new Protection();
                var command=new EmberTerrainStroke {owner="body",action=EmberTerrainAction.Move,
                    selected=new[]{"dot5"},delta=Vector2Int.up}.Set(canvas.Begin());
                canvas.Propose(command);
                probe.Capture(window,"preview");
                canvas.Cancel();
                Send(EventType.MouseDown,5.5f,6.5f);
                Send(EventType.MouseUp,5.5f,6.5f);
                Mode(49,197);
                Send(EventType.MouseDown,5.5f,6.5f);
                Send(EventType.MouseDrag,5.5f,7.5f);
                Assert.IsNotNull(canvas.Preview,canvas.Status);
                probe.Capture(window,"pointer");
                Send(EventType.MouseUp,5.5f,7.5f);
                Assert.AreEqual(7,canvas.Edit.Snapshot().Get("body").cells.Single(c=>c.id=="dot5").position.y);
                StringAssert.Contains("已完成",canvas.Status);
                probe.Capture(window,"after");
                Mode(150,132);
                Pick(5.5f,7.5f,1);
                probe.Capture(window,"isolated");
                Mode(49,154);
                Pick(4.5f,6.5f,2);
                Mode(150,154);
                Pick(4.5f,6.5f,1);
                Mode(49,197);
                var before=canvas.Edit.Snapshot();
                var stamp=ApplyTransaction.Stamp(path);
                Send(EventType.MouseDown,5.5f,7.5f);
                Send(EventType.MouseDrag,5.5f,8.5f);
                var candidate=canvas.Preview.After.Get("body");
                foreach (var cell in before.Get("body").cells)
                {
                    var target=candidate.cells.Single(c=>c.id==cell.id);
                    if (cell.id=="dot5") Assert.AreEqual(cell.position+Vector2Int.up,target.position);
                    else Assert.IsTrue(Codec.Equal(cell,target));
                }
                StringAssert.Contains("写入 2 格",canvas.Status);
                probe.Capture(window,"single");
                window.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Escape});
                Paint(window);
                Assert.IsNull(canvas.Preview);
                Assert.AreEqual("已取消地形预览",canvas.Status);
                Assert.AreEqual(stamp,ApplyTransaction.Stamp(path));
                Assert.IsTrue(Codec.Equal(before,canvas.Edit.Snapshot()));
                probe.Log("Esc restored, cursor="+canvas.Edit.Cursor+" disk unchanged");
                probe.Capture(window,"cancel");
                Send(EventType.MouseDown,5.5f,7.5f);
                Send(EventType.MouseDrag,5.5f,8.5f);
                Assert.IsNotNull(canvas.Preview);
                canvas.Status="测试错误提示";
                canvas.Cancel();
                Assert.AreEqual("测试错误提示",canvas.Status);
                probe.Log("cancel preserves error status");
                canvas.History(false);
                canvas.History(true);
                Assert.AreEqual(1,canvas.Edit.Cursor);
                probe.Log("PASS "+Codec.Json(canvas.Edit.Snapshot().Get("body")));
            }
            finally
            {
                if (window) window.Close();
                if (File.Exists(path) && !File.Exists(Codec.Root+"/pending.json")) File.Delete(path);
            }
        }

        public static void RunTerrain(string output)
        {
            Begin(output,true,false);
            _active._terrainTest=true;
        }

        private IEnumerator TerrainEdits()
        {
            var policy=((TerrainSource)_source).policy;
            _canvas.SetWhite(false);
            var command=new EmberTerrainStroke {owner="body",action=EmberTerrainAction.Move,
                selected=new[]{"dot5"},delta=Vector2Int.up}.Set(_canvas.Begin());
            policy.allow=false;
            Assert.IsFalse(_canvas.Extensions.Any(x=>x.id=="ember.terrain"));
            Reject(()=>_canvas.Propose(command));
            Assert.AreEqual(0,World.stages);
            policy.allow=true;
            _canvas.Propose(command);
            _canvas.Cancel();
            Assert.AreEqual(0,World.stages);
            _canvas.Propose(command);
            _canvas.Confirm();
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            int Y()=>_edit.Snapshot().Get("body").cells.Single(c=>c.id=="dot5").position.y;
            Assert.AreEqual(7,Y());
            Capture(_game,"terrain");
            _canvas.History(false);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.AreEqual(6,Y());
            _canvas.History(true);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.AreEqual(7,Y());
            EmberLevelTrialSession.Retry(_id);
            yield return null;
            Assert.AreEqual(EmberMakingPhase.Running,Making.Phase);
            Capture(_game,"retry");
            Making.ToggleEdit();
            Assert.AreEqual(7,Y());
            Log("terrain stages="+World.stages+" y="+Y()+" cursor="+_edit.Cursor);
        }
    }
}
