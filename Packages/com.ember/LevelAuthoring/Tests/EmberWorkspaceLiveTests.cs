using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Block=Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceBlock;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberLiveBorderTests
    {
        private static List<Rect> Geometry(Rect box,Rect clip,float dpi,bool dotted)
        {
            var result=new List<Rect>();
            EmberRoomCanvas.LiveBorder(box,clip,dpi,dotted,Color.white,(rect,_)=>result.Add(rect));
            return result;
        }

        [TestCase(1f)]
        [TestCase(1.25f)]
        [TestCase(1.5f)]
        [TestCase(2f)]
        public void ProjectedEdgesRepeatAtPixelBoundaries(float dpi)
        {
            var clip=new Rect(0,56,643,379);
            var matrix=EmberRoomCanvas.Projection(clip,new Scope {pan=new Vector2(16,7),zoom=17.43f});
            Vector2 a=matrix.MultiplyPoint3x4(new Vector3(0,14,0));
            Vector2 b=matrix.MultiplyPoint3x4(new Vector3(32,0,0));
            var box=new Rect(a,b-a);
            foreach (bool dotted in new[]{false,true})
            {
                var edges=Geometry(box,clip,dpi,dotted);
                if (dotted) Assert.Greater(edges.Count,4);
                else Assert.AreEqual(4,edges.Count);
                foreach (var r in edges)
                {
                    Assert.AreEqual(1,Mathf.Min(r.width,r.height)*dpi,.001f);
                    foreach (float point in new[]{r.xMin,r.yMin,r.xMax,r.yMax})
                        Assert.AreEqual(Mathf.Round(point*dpi),point*dpi,.001f);
                }
                for (int frame=0;frame<12;frame++)
                    CollectionAssert.AreEqual(edges,Geometry(box,clip,dpi,dotted));
            }
        }

        [Test]
        public void ClippingPreservesOriginalDashPhaseAndDoesNotInventEdges()
        {
            var box=new Rect(2,60,200,100);
            var clip=new Rect(12,56,19,12);
            CollectionAssert.AreEqual(new[]{new Rect(12,60,2,1),new Rect(18,60,4,1),new Rect(26,60,4,1)},
                Geometry(box,clip,1,true));
            CollectionAssert.AreEqual(new[]{new Rect(12,60,19,1)},Geometry(box,clip,1,false));
            Assert.IsEmpty(Geometry(box,new Rect(20,70,50,50),1,true));
        }

        [Test]
        public void OffscreenWorkIsBoundedByViewport()
        {
            var clip=new Rect(0,56,320,200);
            var edges=Geometry(new Rect(-100000000,80,200000000,120),clip,2,true);
            Assert.AreEqual(80,edges.Count);
            Assert.IsTrue(edges.All(r=>r.xMin>=clip.xMin && r.xMax<=clip.xMax));
            Assert.IsEmpty(Geometry(new Rect(500,500,30,30),clip,2,true));
        }
    }

    internal sealed class EmberWorkspaceLiveTests
    {
        #region 内部参数
        private EmberExtensionTestScope _scope;
        private Source _source;
        private EmberLevelRoomWindow _room;
        private EmberRoomCanvas Canvas => _room.Current;
        private EmberRoomCanvas.LiveView View => _room.Live;
        private readonly Rect _area=new(0,56,640,384);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private sealed class Source : EmberWorkbenchSample
        {
            internal bool frameFailure;
            internal int frames;
            internal Source(string suffix):base(suffix) { }
            public override EmberCanvasFrame Frame(RoomKey room,Document document)
            {
                frames++;
                if (frameFailure) throw new InvalidOperationException("frame unavailable");
                return base.Frame(room,document);
            }
        }

        private sealed class Navigation : IEmberWorkspacePanel
        {
            internal bool replace,success,fail;
            internal Rect area;
            public EmberWorkspaceItem Describe(EmberWorkspaceContext context,Block block) =>
                block==Block.Navigation?new EmberWorkspaceItem("",replace:replace):default;
            public bool Draw(EmberWorkspaceContext context,Block block,EmberWorkspaceCommands commands)
            {
                area=context.Area;
                GUILayout.Button(replace?"取代":"追加");
                if (fail) throw new InvalidOperationException("navigation unavailable");
                return success;
            }
        }

        private sealed class FrameOnly : IEmberWorkspaceFrames
        {
            internal int draws;
            public EmberWorkspaceStamp Sample(EmberWorkspaceContext context,out object pose)
            {
                pose=null;
                return context.Stamp;
            }
            public bool Draw(EmberWorkspaceContext context,Block block,object pose)
            {
                draws++;
                return true;
            }
        }

        private sealed class Viewer : EmberLevelWorkbench
        {
            internal Action<Viewer> render;
            internal override EmberLevelPanelRole Role => EmberLevelPanelRole.Tools;
            private void OnGUI()
            {
                if (render!=null) render(this);
                else if (Current!=null) ViewPanel(Current);
            }
        }

        private sealed class Probe : IEmberWorkspaceFrames,IEmberWorkspacePanel,IEmberWorkspacePick
        {
            internal EmberWorkspaceStamp wrong;
            internal int reads;
            internal readonly List<Block> draws=new();
            internal bool fail,hidden,broken,overlay,disabled;
            public EmberWorkspaceStamp Sample(EmberWorkspaceContext context,out object pose)
            {
                pose=++reads;
                return wrong??context.Stamp;
            }
            public bool Draw(EmberWorkspaceContext context,Block block,object pose)
            {
                draws.Add(block);
                return block==Block.Dynamic;
            }
            public EmberWorkspaceItem Describe(EmberWorkspaceContext context,Block block)
            {
                if ((int)block<(int)Block.Background)
                    return block==Block.Properties?new EmberWorkspaceItem("属性",replace:true):default;
                if (broken) throw new InvalidOperationException("description unavailable");
                return new EmberWorkspaceItem("",visible:!hidden,replace:!overlay,disabledReason:disabled?"disabled":null);
            }
            public bool Draw(EmberWorkspaceContext context,Block block,EmberWorkspaceCommands commands)
            {
                if (fail) throw new InvalidOperationException("fallback");
                for (int i=0;i<40;i++) GUILayout.Label("属性 "+i);
                return true;
            }
            public bool Include(EmberWorkspaceContext context,string member,string shape) => false;
        }

        private EmberWorkspaceContext Context(int frame)
        {
            var context=EmberWorkbenchSession.Shared.Context(_room,_area,_area,visible:true);
            context.Stamp.Frame=frame;
            return context;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Open()
        {
            Assert.IsNull(EmberWorkbenchSession.Shared.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            // 无模板维护仓的内存授权仅在同一编辑器更新内有效，跨帧用例仍需实际模板。
            _scope=TestContext.CurrentContext.Test.MethodName is nameof(SamplesMonotonicFramesAndRejectsEveryForeignIdentity)
                or nameof(DynamicOwnerReplacesOldInksAndReleasesOnRemoval)
                or nameof(FailedFrameAndDynamicReadClearPoseAndRetryOnlyNextFrame)
                or nameof(CameraZoomPanAndPickingLeaveHistoryUntouched)
                ? EmberExtensionTestScope.LevelSample() : new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            _source=new Source("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(_source,"",()=>true);
            _room=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            _room.ShowRoom(_source.Rooms.First().key,"live","");
        }

        [TearDown]
        public void Close()
        {
            if (_room) UnityEngine.Object.DestroyImmediate(_room);
            if (_source!=null) EmberWorkbenchSession.Shared.Close();
            _source?.Dispose();
            _scope?.Dispose();
        }

        [Test]
        public void SamplesMonotonicFramesAndRejectsEveryForeignIdentity()
        {
            var probe=new Probe();
            using var token=EmberWorkspace.Register(_source,"pose",probe);
            var start=Context(40);
            Assert.IsTrue(View.Sample(Canvas,start,false));
            Assert.IsFalse(View.Sample(Canvas,Context(39),false));
            Assert.IsFalse(View.Sample(Canvas,Context(40),false));
            Assert.AreEqual(1,probe.reads);
            int frame=41;
            foreach (Action<EmberWorkspaceStamp> mutate in new Action<EmberWorkspaceStamp>[] {
                s=>s.Binding++,s=>s.GameBinding++,s=>s.Source="bad",s=>s.Request="bad",s=>s.Room="bad",
                s=>s.Placement="bad",s=>s.Slot="bad",s=>s.ConfirmedVersion++,s=>s.Frame-- })
            {
                probe.wrong=Context(frame).Stamp;
                var expected=Context(frame++);
                mutate(probe.wrong);
                Assert.IsFalse(expected.Stamp.Matches(probe.wrong));
                View.Sample(Canvas,expected,false);
                Assert.Zero(View.Count,"Frame "+expected.Stamp.Frame);
            }
            probe.wrong=null;
            Assert.IsTrue(View.Sample(Canvas,Context(frame),false));
            Assert.AreEqual(1,View.Count);
            token.Dispose();
            View.Sample(Canvas,Context(frame),false);
            Assert.Zero(View.Count);
        }

        [Test]
        public void DynamicOwnerReplacesOldInksAndReleasesOnRemoval()
        {
            var context=Context(1);
            View.SetArea(Canvas,_area,context.Document);
            Assert.IsTrue(View.Sample(Canvas,context,true));
            const string id="底座";
            Assert.Positive(View.Shapes(id,false));
            int reads=0;
            using var token=Canvas.Display.Register(id,()=>
            {
                reads++;
                return new[]{new Shape {id="new",ownerId=id}};
            },_=>new EmberCanvasStyle());
            Assert.IsTrue(View.Sample(Canvas,Context(2),true));
            Assert.IsFalse(View.Sample(Canvas,Context(2),true));
            Assert.AreEqual(1,reads);
            Assert.Zero(View.Shapes(id,false));
            Assert.AreEqual(1,View.Shapes(id,true));
            token.Dispose();
            View.Sample(Canvas,Context(3),true);
            Assert.Zero(View.Shapes(id,true));
            Assert.Positive(View.Shapes(id,false));
        }

        [Test]
        public void FailedFrameAndDynamicReadClearPoseAndRetryOnlyNextFrame()
        {
            var probe=new Probe();
            using var token=EmberWorkspace.Register(_source,"sample",probe);
            var view=Context(1);
            View.SetArea(Canvas,_area,view.Document);
            _source.frameFailure=true;
            int frames=_source.frames;
            Assert.IsTrue(View.Sample(Canvas,view,true));
            Assert.IsFalse(View.Ready(view));
            StringAssert.Contains("frame unavailable",View.SampleError);
            Assert.IsFalse(View.Sample(Canvas,Context(1),true));
            Assert.AreEqual(frames+1,_source.frames);
            _source.frameFailure=false;
            bool fail=false;
            int reads=0;
            using var owner=Canvas.Display.Register("底座",()=>
            {
                reads++;
                if (fail) throw new InvalidOperationException("dynamic unavailable");
                return new[]{new Shape {id="moving",ownerId="底座"}};
            },_=>new EmberCanvasStyle());
            View.Sample(Canvas,Context(2),true);
            Assert.IsTrue(View.Ready(Context(2)));
            Assert.IsNull(View.SampleError);
            Assert.AreEqual(1,View.Count);
            Assert.AreEqual(1,View.Shapes("底座",true));
            fail=true;
            Assert.IsTrue(View.Sample(Canvas,Context(3),true));
            Assert.IsFalse(View.Ready(Context(3)));
            Assert.Zero(View.Count);
            Assert.Zero(View.Shapes("底座",true));
            StringAssert.Contains("dynamic unavailable",View.SampleError);
            Assert.IsFalse(View.Sample(Canvas,Context(3),true));
            Assert.AreEqual(2,reads);
            fail=false;
            Assert.IsTrue(View.Sample(Canvas,Context(4),true));
            Assert.IsTrue(View.Ready(Context(4)));
            Assert.IsNull(View.SampleError);
            Assert.AreEqual(1,View.Count);
            Assert.AreEqual(1,View.Shapes("底座",true));
            Assert.Zero(Canvas.Edit.Cursor);
        }

        [UnityTest]
        public IEnumerator FailedNavigationKeepsAppendAndNativeAreasDisjoint()
        {
            var append=new Navigation();
            var replace=new Navigation {replace=true};
            using var first=EmberWorkspace.Register(_source,"append",append);
            using var second=EmberWorkspace.Register(_source,"replace",replace);
            var window=ScriptableObject.CreateInstance<Viewer>();
            float? nativeTop=null;
            int painted=0;
            window.render=panel=>
            {
                float y=2;
                bool replaced=panel.DrawNavigation(Canvas,ref y);
                if (!replaced) GUI.Button(new Rect(0,y,120,22),"原生目录");
                if (Event.current.type!=EventType.Repaint) return;
                nativeTop=replaced?null:y;
                painted++;
            };
            try
            {
                window.position=new Rect(100,100,360,350);
                window.ShowUtility();
                foreach (int phase in new[]{0,1,2})
                {
                    replace.success=phase==1;
                    replace.fail=phase==2;
                    painted=0;
                    for (int i=0;i<25 && painted<2;i++)
                    {
                        window.Repaint();
                        yield return null;
                    }
                    Assert.Positive(painted);
                    Assert.AreEqual(append.area,replace.area);
                    Assert.Positive(append.area.height);
                    if (replace.success)
                    {
                        Assert.IsNull(nativeTop);
                        Assert.Greater(append.area.height,120);
                    }
                    else
                    {
                        Assert.IsTrue(nativeTop.HasValue);
                        Assert.GreaterOrEqual(nativeTop.Value,append.area.yMax);
                        Assert.Less(nativeTop.Value,window.position.height-30);
                    }
                }
                Assert.AreEqual("Draw.Navigation",second.LastFailure.Stage);
            }
            finally { if (window) window.Close(); }
        }

        [UnityTest]
        public IEnumerator CombinedLayersRequireVisibleDescriptionAndFrameOnlyStillReplaces()
        {
            var probe=new Probe();
            var only=new FrameOnly();
            using var token=EmberWorkspace.Register(_source,"combo",probe);
            var view=Context(7);
            View.Sample(Canvas,view,false);
            var window=ScriptableObject.CreateInstance<Viewer>();
            var counts=new List<(int fallback,int draw)>();
            window.render=_=>
            {
                if (Event.current.type!=EventType.Repaint || counts.Count!=0) return;
                void Check()
                {
                    int fallback=0,prior=probe.draws.Count+only.draws;
                    View.Layer(Canvas,view,Block.Dynamic,()=>fallback++);
                    counts.Add((fallback,probe.draws.Count+only.draws-prior));
                }
                Check();
                probe.hidden=true;
                Check();
                probe.hidden=false;
                probe.broken=true;
                Check();
                probe.broken=false;
                probe.disabled=true;
                Check();
                probe.disabled=false;
                probe.overlay=true;
                Check();
                token.Dispose();
                using var frames=EmberWorkspace.Register(_source,"only",only);
                view=Context(8);
                View.Sample(Canvas,view,false);
                Check();
            };
            try
            {
                window.position=new Rect(100,100,280,140);
                window.ShowUtility();
                for (int i=0;i<25 && counts.Count==0;i++) yield return null;
                CollectionAssert.AreEqual(new[]{(0,1),(1,0),(1,0),(1,0),(1,1),(0,1)},counts);
                Assert.AreEqual("Describe.Dynamic",token.LastFailure.Stage);
                Assert.AreEqual(1,only.draws);
            }
            finally { if (window) window.Close(); }
        }

        [Test]
        public void CameraZoomPanAndPickingLeaveHistoryUntouched()
        {
            var context=Context(1);
            View.SetArea(Canvas,_area,context.Document);
            var point=_area.center+new Vector2(55,30);
            Vector2 Local() => EmberRoomCanvas.Projection(_area,View.Camera).inverse.MultiplyPoint3x4(point);
            Vector2 anchor=Local();
            View.Zoom(point,3);
            Assert.Less(Vector2.Distance(anchor,Local()),.001f);
            View.Pan(Vector2.one*5);
            Assert.AreNotEqual(anchor,Local());
            Assert.AreEqual(context.Scope.pan,Canvas.Scope.pan);
            var bounds=new Rect(0,0,32,14);
            Assert.IsTrue(Canvas.VisibleHits(bounds).Any(h=>h.Selectable));
            using var token=EmberWorkspace.Register(_source,"exclude",new Probe());
            Assert.IsFalse(Canvas.VisibleHits(bounds).Any(h=>h.Selectable));
            Assert.Zero(Canvas.Edit.Cursor);
        }

        [UnityTest]
        public IEnumerator ReadOnlyBodyScrollsAndRoomDrawsFiveLayers()
        {
            var probe=new Probe();
            using var token=EmberWorkspace.Register(_source,"controls",probe);
            var tools=ScriptableObject.CreateInstance<Viewer>();
            try
            {
                tools.position=new Rect(100,100,340,240);
                tools.ShowUtility();
                _room.position=new Rect(470,100,640,480);
                _room.ShowUtility();
                for (int i=0;i<20 && probe.draws.Count==0;i++) yield return null;
                CollectionAssert.AreEqual(new[]{Block.Background,Block.Terrain,Block.Dynamic,Block.Foreground,Block.Guides},
                    probe.draws.Take(5));
                tools.Focus();
                yield return null;
                tools.SendEvent(new Event {type=EventType.ScrollWheel,mousePosition=new Vector2(80,145),delta=Vector2.up*4});
                tools.Repaint();
                for (int i=0;i<15 && tools.ViewScroll.y<=0;i++) yield return null;
                Assert.Positive(tools.ViewScroll.y);
                Assert.Zero(Canvas.Edit.Cursor);
                Assert.IsEmpty(Canvas.Scope.selection);
                probe.fail=true;
                tools.Repaint();
                for (int i=0;i<15 && token.LastFailure.Stage==null;i++) yield return null;
                Assert.AreEqual("Draw.Properties",token.LastFailure.Stage);
            }
            finally { if (tools) tools.Close(); }
        }
        #endregion
    }
}
