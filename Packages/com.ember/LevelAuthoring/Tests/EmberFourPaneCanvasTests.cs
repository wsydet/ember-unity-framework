using System;
using System.Collections.Generic;
using System.Linq;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberFourPaneCanvasTests : EmberLevelEditSample,IEmberWorkbenchSource
    {
        #region 内部参数
        private EmberCanvasBrush _brush;
        private bool _erase;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private EmberRoomCanvas Canvas()
        {
            _brush=new EmberCanvasBrush("paint","笔刷",_=>new EmberCanvasBrush.Settings("body",1,Paint));
            var canvas=new EmberRoomCanvas(session,this,()=>true,()=>{},null);
            canvas.SelectTool(EmberCanvasMode.Move,_brush.Tool.id);
            return canvas;
        }

        private void Paint(Document doc,Vector2Int[] cells,bool erase)
        {
            _erase=erase;
            var part=doc.Get("body");
            part.cells=erase?part.cells.Where(c=>!cells.Contains(c.position)).ToArray():
                part.cells.Concat(cells.Select(v=>new Cell {id="paint-"+v.x+"-"+v.y,position=v})).ToArray();
        }

        private sealed class Content : IEmberWorkspaceContent
        {
            internal string layer;
            public IEnumerable<EmberWorkspaceRow> Rows(EmberWorkspaceContext view,EmberWorkspaceContent kind,string target)
            {
                yield return new EmberWorkspaceRow(layer+"."+kind,new EmberWorkspaceItem(target),layer);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberRoomEntry[] Rooms=>new[]{new EmberRoomEntry {key=key}};
        public EmberCanvasFrame Frame(RoomKey room,Document doc)=>new();
        public EmberCanvasStyle Style(RoomKey room,Part part,Shape shape)=>new();
        public EmberWorkbenchExtension[] Extensions(RoomKey room)=>_brush==null?Array.Empty<EmberWorkbenchExtension>():new[]{_brush.Tool};

        [TestCase(1)]
        [TestCase(5)]
        public void ReleaseIncludesFinalCellAndCreatesOneHistoryEntry(int count)
        {
            var canvas=Canvas();
            var start=new Vector2(3.5f,8.25f);
            var end=start+Vector2.right*(count-1);
            canvas.Down(new Event {button=0},start);
            Assert.Zero(session.Cursor);
            canvas.Up(new Event {button=0},end);
            Assert.IsFalse(_erase);
            Assert.AreEqual(1,session.HistoryCount);
            int[] Painted()=>session.Snapshot().Get("body").cells.Where(c=>c.position.y==8).Select(c=>c.position.x).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(3,count),Painted());
            canvas.History(false);
            Assert.IsEmpty(Painted());
            canvas.History(true);
            CollectionAssert.AreEqual(Enumerable.Range(3,count),Painted());
            canvas.Down(new Event {button=1},end);
            canvas.Up(new Event {button=1},start);
            Assert.IsTrue(_erase);
            Assert.IsEmpty(Painted());
            Assert.AreEqual(2,session.HistoryCount);
        }

        [TestCase(1)]
        [TestCase(3)]
        public void CellDragUsesTransientPreview(int count)
        {
            var canvas=Canvas();
            EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Single,"body",true,null);
            var scope=canvas.Scope;
            scope.linked=false;
            scope.zoom=24;
            scope.selection=new[]{"body"};
            canvas.SetScope(scope);
            var start=new Vector2(10.5f,4.5f);
            // 样例来源没有为 body 声明拾取轮廓，由项目工具指定格子子集。
            _brush.Tool.pointer=(c,type,point)=>
            {
                if (type!=EventType.MouseDrag) return;
                var cmd=c.Gesture;
                cmd.ids=new[]{"body"};
                cmd.cellIds=Enumerable.Range(10,count).Select(x=>"c"+x).ToArray();
                cmd.from=start;
                cmd.to=point;
                c.Propose(cmd);
            };
            canvas.SelectTool(EmberCanvasMode.Move,_brush.Tool.id);
            canvas.Down(new Event(),start);
            Assert.True(canvas.DraggingCommand);
            for (int i=1;i<=2;i++)
            {
                canvas.Drag(new Event {type=EventType.MouseDrag},start+Vector2.up*i);
                Assert.NotNull(canvas.Preview);
                Assert.False(canvas.HasPendingTransaction);
                Assert.Zero(session.Cursor);
            }
            canvas.Up(new Event(),start+Vector2.up*2);
            int Moved()=>session.Snapshot().Get("body").cells.Count(c=>c.position.y==6);
            Assert.AreEqual(count,Moved());
            canvas.History(false);
            Assert.Zero(Moved());
            canvas.History(true);
            Assert.AreEqual(count,Moved());
        }

        [Test]
        public void OutsideReleaseDiscardsStroke()
        {
            var canvas=Canvas();
            canvas.SetViewport(new Rect(30,20,500,300));
            canvas.Down(new Event(),new Vector2(3,8));
            Assert.NotNull(canvas.Preview);
            Assert.IsTrue(canvas.CancelOutside(new Event {type=EventType.MouseUp,mousePosition=new Vector2(29,70)}));
            Assert.IsNull(canvas.Preview);
            Assert.IsFalse(canvas.IsInteracting);
            Assert.Zero(session.HistoryCount);
        }

        [Test]
        public void BlurAndLockedLayerCannotCommit()
        {
            var canvas=Canvas();
            var point=new Vector2(3,8);
            canvas.Down(new Event(),point);
            Assert.NotNull(canvas.Preview);
            canvas.Blur();
            Assert.IsNull(canvas.Preview);
            Assert.Zero(session.HistoryCount);
            EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Lock,"body",true,null);
            RejectUnchanged(session,()=>canvas.Down(new Event(),point));
            canvas.Cancel();
            EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Single,"tree",true,null);
            Assert.Throws<InvalidOperationException>(()=>
                EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Linked,null,true,null));
            EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.All,null,true,null);
            EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Linked,null,true,null);
            Assert.IsTrue(canvas.Scope.linked);
        }

        [Test]
        public void BoxAndProjectionShareLocalCoordinates()
        {
            var canvas=Canvas();
            canvas.SelectTool(EmberCanvasMode.Move);
            canvas.SetViewport(new Rect(31,24,511,343));
            var min=new Vector2(-1,1);
            var max=new Vector2(6,8);
            var projection=EmberRoomCanvas.Projection(canvas.Viewport,canvas.Scope);
            Assert.Less(Vector2.Distance(canvas.ToLocal(projection.MultiplyPoint3x4(min)),min),.0001f);
            canvas.Down(new Event(),max);
            canvas.Up(new Event(),min);
            Assert.AreEqual(new Rect(min,max-min),canvas.SelectionBox);
        }

        [Test]
        public void CatalogCombinesSourcesAndRejectsAmbiguousKeys()
        {
            var view=new EmberWorkspaceContext();
            var first=new Content {layer="body"};
            var second=new Content {layer="tree"};
            var rows=view.Collect(new[]{first,second},EmberWorkspaceContent.Property,"Color","tree","col");
            Assert.AreEqual("tree.Property",rows.Single().Key);
            Assert.Throws<InvalidOperationException>(()=>
                view.Collect(new[]{first,first},EmberWorkspaceContent.Material,"Tile"));
        }
        #endregion
    }
}
