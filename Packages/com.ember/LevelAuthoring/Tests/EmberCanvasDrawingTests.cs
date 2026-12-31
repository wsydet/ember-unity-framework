using System;
using System.Linq;
using System.Reflection;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberCanvasDrawingTests : EmberLevelEditSample,IEmberFragmentSource,IEmberCanvasRevision
    {
        #region 内部参数
        private const BindingFlags PRIVATE=BindingFlags.NonPublic|BindingFlags.Instance;
        private string _revision;
        private int _components,_styles,_reads,_external,_dynamicStyles,_step;
        private Texture _image;
        private EmberRoomCanvas _canvas;
        private EmberWorkspaceContext _view;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Configure(EmberRoomCanvas canvas)
        {
            _canvas=canvas;
            canvas.SetViewport(new Rect(0,0,800,480));
            var scope=canvas.Scope;
            scope.active="support";
            scope.pan=new Vector2(16,14);
            scope.zoom=16;
            canvas.SetScope(scope);
            canvas.SetWhite(true);
            _view=new EmberWorkspaceContext {Visible=true,DraftVersion=canvas.Edit.Version,
                Stamp=new EmberWorkspaceStamp {Binding=1,ConfirmedVersion=canvas.Edit.Version}};
        }

        private static Shape Moving(string owner,int x,string id="moving") =>
            new() {ownerId=owner,id=id,paths=new[]{Box(new Vector2(x,14),1,1)}};

        private IDisposable Register() => _canvas.Display.Register("spring",()=>
        {
            _reads++;
            return new[]{Moving("spring",16+_step),Moving("spring",4),Moving("tree",4)};
        },s=>
        {
            _dynamicStyles++;
            return new EmberCanvasStyle {label="step"+_step,orderOffset=-_step};
        });

        private IDisposable External() => _canvas.Display.Register("sky",()=>
        {
            _external++;
            return new[]{Moving("sky",2)};
        },s=>new EmberCanvasStyle {role=EmberCanvasRole.Essential});

        private Array Draw(Document d) => (Array)typeof(EmberRoomCanvas).GetMethod("Drawing",PRIVATE)
            .Invoke(_canvas,new object[]{d,_view});

        private string[] Complete(Document d) => Describe((Array)typeof(EmberRoomCanvas)
            .GetMethod("Inks",PRIVATE).Invoke(_canvas,new object[]{d,null}));

        private static string[] Describe(Array inks) => inks.Cast<object>().Select(ink=>
        {
            object Field(string name) => ink.GetType().GetField(name,PRIVATE).GetValue(ink);
            var h=(Shape)Field("shape");
            var style=(EmberCanvasStyle)Field("style");
            return $"{Field("dynamic")}/{Field("dim")}/{h.displayLayerId}/{h.primary}/{h.observation}/"+
                JsonUtility.ToJson(h)+"/"+string.Join("/",typeof(EmberCanvasStyle)
                    .GetFields(PRIVATE|BindingFlags.Public).Select(f=>f.Name+"="+
                    (f.GetValue(style) is Vector2[] quad?string.Join(",",quad.Select(v=>v.ToString("R"))):
                        f.GetValue(style) is Color color?color.ToString("R"):
                        f.GetValue(style) is Rect rect?rect.ToString("R"):
                        f.GetValue(style) is Texture texture?texture.GetEntityId().ToString():f.GetValue(style))));
        }).ToArray();
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberRoomEntry[] Rooms => new[]{new EmberRoomEntry {key=key,label="sample",slot="drawing"}};
        public EmberCanvasFrame Frame(RoomKey room,Document document) => new();
        public EmberWorkbenchExtension[] Extensions(RoomKey room) => Array.Empty<EmberWorkbenchExtension>();
        public string CanvasRevision(RoomKey room,string slot) => _revision;
        Shape[] IEmberLevelEditProvider.Shapes(Document d,ViewContext view)
        {
            _components++;
            var shapes=Shapes(d,view);
            if (_revision=="missing")
            {
                var h=shapes.First(x=>x.ownerId=="grass");
                h.marker=true;
                h.id="missing-art";
                h.condition="unavailable";
            }
            return shapes;
        }
        public EmberCanvasStyle Style(RoomKey room,Part p,Shape shape)
        {
            _styles++;
            return new EmberCanvasStyle {role=shape.visual?EmberCanvasRole.Essential:EmberCanvasRole.Solid,
                image=_image,bounds=new Rect(p.anchor,Vector2.one)};
        }

        [SetUp]
        public void StartCanvas()
        {
            _revision="1";
            _step=0;
            _image=null;
            Configure(new EmberRoomCanvas(session,this,()=>true,()=>{},null));
        }

        [TearDown]
        public void CloseCanvas() => _canvas?.Close();

        [Test]
        public void OwnersReplaceEntireGroupsAndRefreshWithoutStaleCallbacks()
        {
            using var old=Register();
            using var sky=External();
            var doc=session.Snapshot();
            var start=_components;
            _reads=_external=_dynamicStyles=_styles=0;
            var first=Describe(Draw(doc));
            _step++;
            var next=Describe(Draw(doc));
            Assert.AreEqual(start+1,_components);
            Assert.AreEqual(2,_reads);
            Assert.AreEqual(2,_external);
            Assert.AreEqual(4,_dynamicStyles);
            Assert.AreEqual(2,_styles);
            Assert.AreNotEqual(first[0],next[0]);
            Assert.False(next.Any(x=>x.Contains("hit-1")));
            Assert.AreEqual(1,next.Count(x=>x.Contains("moving") && x.Contains("spring")));
            Assert.True(_canvas.VisibleHits(new Rect(17.4f,14.4f,.1f,.1f)).Any(x=>x.shape.id=="moving"));
            Assert.AreEqual(3,_reads);
            var count=_components;
            using var replacement=_canvas.Display.Register("spring",()=>Array.Empty<Shape>(),_=>new());
            old.Dispose();
            Assert.False(Describe(Draw(doc)).Any(x=>x.Contains("spring")));
            Assert.AreEqual(count,_components);
            replacement.Dispose();
            Assert.True(Describe(Draw(doc)).Any(x=>x.Contains("hit-1")));
            Assert.AreEqual(count+1,_components);
        }

        [Test]
        public void OverlapPicksFirstSelectableInReverseDrawingOrder()
        {
            var doc=session.Snapshot();
            var area=new Rect(8.4f,3.4f,.1f,.1f);
            var offset=0;
            using var owner=_canvas.Display.Register("spring",()=>new[]
            {
                new Shape {ownerId="spring",id="moving",displayLayerId="tree",
                    paths=new[]{Box(new Vector2(8,3),1,1)}}
            },s=>new EmberCanvasStyle {orderOffset=offset});
            void Check(string first,string second,string selected)
            {
                Draw(doc);
                var actual=Describe(Draw(doc));
                CollectionAssert.AreEqual(Complete(doc),actual);
                var hits=_canvas.VisibleHits(area);
                CollectionAssert.AreEqual(new[]{first,second},hits.Select(x=>x.shape.ownerId+"/"+x.shape.id));
                Assert.AreEqual(selected,hits.First(x=>x.Selectable).shape.ownerId);
                typeof(EmberRoomCanvas).GetMethod("UpdateSelection",PRIVATE)
                    .Invoke(_canvas,new object[]{area,true,false,false});
                CollectionAssert.AreEqual(new[]{selected},_canvas.Scope.selection);
            }
            Check("spring/moving","tree/paths","spring");
            offset=-1;
            Check("tree/paths","spring/moving","tree");
            offset=1;
            var scope=_canvas.Scope;
            scope.layers=new[]{"spring"};
            _canvas.SetScope(scope);
            Check("spring/moving","tree/paths","tree");
        }

        [Test]
        public void DynamicOrderMatchesCompleteReadAcrossLayerVisibilityAndWhiteMode()
        {
            var doc=session.Snapshot();
            doc.Get("spring").order=int.MaxValue;
            using var sky=External();
            using var item=_canvas.Display.Register("spring",()=>
            {
                var early=Moving("spring",5,"early");
                early.displayLayerId="support";
                var hidden=Moving("spring",6,"duplicate");
                hidden.displayLayerId="body";
                var marker=Moving("spring",7,"missing-art");
                marker.marker=marker.visual=true;
                var ignored=Moving("spring",8,"marker");
                ignored.marker=true;
                return new[]{early,hidden,Moving("spring",7,"duplicate"),marker,ignored,
                    Moving("spring",8,"equal"),Moving("spring",9,"last")};
            },s=>new EmberCanvasStyle {orderOffset=s.id=="early"?int.MinValue:1,
                role=s.id=="last"?EmberCanvasRole.Essential:EmberCanvasRole.Solid});
            var scope=_canvas.Scope;
            scope.hidden=new[]{"body"};
            scope.dimmed=new[]{"support"};
            _canvas.SetScope(scope);
            foreach(var white in new[]{true,false})
            {
                _canvas.SetWhite(white);
                Draw(doc);
                var actual=Describe(Draw(doc));
                CollectionAssert.AreEqual(Complete(doc),actual);
                Assert.True(actual[0].StartsWith("True/True/support"));
                Assert.False(actual.Any(x=>x.Contains("duplicate") || x.Contains("\"id\":\"marker\"")));
                Assert.True(actual.Any(x=>x.Contains("missing-art")));
            }
        }

        [Test]
        public void RebuildsOnlyOnTargetProjectionOrOwnerChanges()
        {
            var doc=session.Snapshot();
            void Check(Action change,int builds=1)
            {
                change();
                var count=_components;
                var first=Describe(Draw(doc));
                var second=Describe(Draw(doc));
                Assert.AreEqual(count+builds,_components);
                var full=Complete(doc);
                CollectionAssert.AreEqual(full,first);
                CollectionAssert.AreEqual(full,second);
            }
            using var owner=Register();
            Check(()=>{});
            Check(()=>_view.Stamp=new EmberWorkspaceStamp {Binding=1,Frame=7,ConfirmedVersion=session.Version},0);
            foreach(var property in typeof(EmberWorkspaceStamp).GetProperties().Where(x=>x.Name!="Frame"))
            {
                var stamp=new EmberWorkspaceStamp();
                foreach(var p in typeof(EmberWorkspaceStamp).GetProperties()) p.SetValue(stamp,p.GetValue(_view.Stamp));
                property.SetValue(stamp,property.PropertyType==typeof(string)?(object)"new":(long)property.GetValue(stamp)+1);
                Check(()=>{ _view.Stamp=stamp; _view.DraftVersion=stamp.ConfirmedVersion; });
            }
            Check(()=>_canvas.Phase="changed");
            Check(()=>_canvas.SetViewport(new Rect(1,2,600,480)));
            Check(()=>_canvas.SetWhite(false));
            Check(()=>_canvas.Overlay=true);
            Check(()=>_canvas.HideGuides=true);
            Check(()=>_canvas.Guides=EmberGuides.Actions);
            Check(()=>_canvas.RestoreTool(EmberCanvasMode.Visual));
            Check(()=>typeof(EmberRoomCanvas).GetField("_hold",PRIVATE).SetValue(_canvas,true));
            Check(()=>{ var s=_canvas.Scope; s.pan.x++; session.SetScope(s); });
            Check(()=>{ var s=_canvas.Scope; s.zoom++; session.SetScope(s); });
            Check(()=>{ var s=_canvas.Scope; s.hidden=new[]{"tree"}; session.SetScope(s); });
            Check(()=>_revision="missing");
            Assert.True(Describe(Draw(doc)).Any(x=>x.Contains("missing-art") && x.Contains("unavailable")));
            Check(()=>{ _revision="2"; _image=Texture2D.whiteTexture; });
            Assert.True(Describe(Draw(doc)).Any(x=>x.Contains("image="+_image.GetEntityId())));
            Check(()=>_canvas.HiddenComponents.Add(("spring","moving")),2);
            Assert.True(Describe(Draw(doc)).Any(x=>x.Contains("moving")));
            Check(()=>_canvas.HiddenComponents.Clear());
            Check(()=>_canvas.AppearancePreview=new EmberAppearancePlan(),2);
            Check(()=>_canvas.AppearancePreview=null);
            Check(()=>_view.Visible=false,2);
            Check(()=>_view.Visible=true);
            Check(()=>_view.DraftVersion++,2);
            Check(()=>_view.DraftVersion--);
            Check(()=>_revision=" ",2);
            Check(()=>_revision="2");
            // 仅测试制作会话存在时的缓存门禁，禁止启动试玩或访问宿主状态。
            try
            {
                Check(()=>_canvas.Making=(EmberMakingSession)System.Runtime.Serialization.FormatterServices
                    .GetUninitializedObject(typeof(EmberMakingSession)),2);
            }
            finally { _canvas.Making=null; }
            Check(()=>_view=null,2);
        }

        [Test]
        public void PreviewAndHistoryUseTheCurrentDocument()
        {
            using var owner=Register();
            string[] Read()
            {
                _view.DraftVersion=session.Version;
                _view.Stamp=new EmberWorkspaceStamp {ConfirmedVersion=session.Version};
                var doc=_canvas.Preview?.After??session.Snapshot();
                var result=Describe(Draw(doc));
                CollectionAssert.AreEqual(Complete(doc),result);
                return result;
            }
            var before=Read();
            _canvas.Propose(Move(id:"tree"));
            var preview=Read();
            CollectionAssert.AreNotEqual(before,preview);
            Read();
            _canvas.Confirm();
            CollectionAssert.AreEqual(preview,Read());
            session.Undo(session.Version);
            CollectionAssert.AreEqual(before,Read());
            session.Redo(session.Version);
            CollectionAssert.AreEqual(preview,Read());
        }

        [Test]
        public void FailingOwnerClearsCacheAndRestoresArt()
        {
            using var registration=Register();
            var doc=session.Snapshot();
            Draw(doc);
            using var failed=_canvas.Display.Register("spring",()=>throw new InvalidOperationException(),s=>new());
            Assert.Throws<TargetInvocationException>(()=>Draw(doc));
            Assert.False(_canvas.White);
            _canvas.SetWhite(true);
            using var restored=Register();
            var count=_components;
            Draw(doc);
            Assert.AreEqual(count+1,_components);
        }

        private sealed class Palette : IEmberWorkspacePalette,IEmberWorkspaceFragmentDrop
        {
            internal EmberFragment fragment;
            public bool ResetArtVisibility => false;
            public EmberWorkspaceItem Describe(EmberWorkspaceContext v,EmberWorkspaceBlock b) => new("sample");
            public bool Draw(EmberWorkspaceContext v,EmberWorkspaceBlock b,EmberWorkspaceCommands c) => false;
            public EmberFragmentDrop ResolveFragment(string id) => fragment==null?null:new(fragment);
            public string Check(EmberWorkspaceContext v,EmberDropPoint p) => null;
            public void Update(EmberWorkspaceContext v,EmberDropPoint p,EmberDropPhase phase) { }
            public Document Build(EmberWorkspaceContext v,EmberDropPoint p)
            {
                var d=v.Snapshot();
                d.parts=d.parts.Append(new Part {id="new",kind="sample",layerId=p.Layer,
                    anchor=p.Snapped,size=Vector2.one}).ToArray();
                return d;
            }
        }

        public EmberFragmentPolicy Fragments(EmberObjectContext context) => new()
        {
            libraryId=Id,revision="1",describe=p=>new EmberFragmentType()
        };

        [TestCase(false)]
        [TestCase(true)]
        public void DropWithOwner(bool fragment)
        {
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            var host=EmberWorkbenchSession.Shared;
            Assert.Null(host.Room);
            _canvas.Close();
            initial.size=new Vector2(42,24);
            initial.parts=initial.parts.Concat(Enumerable.Range(0,260).Select(i=>new Part {id="p"+i,
                kind="sample",layerId=i<6?"support":"grass",size=Vector2.one,anchor=new Vector2(i%40,i/40+8)})).ToArray();
            ResetSource(initial);
            Open("drawing").Dispose();
            var panel=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            var tools=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
            var palette=new Palette();
            try
            {
                panel.ShowRoom(key,"drawing","");
                Configure(panel.Current);
                if(fragment) palette.fragment=EmberFragmentLibrary.Save(_canvas.Edit,
                    Enumerable.Range(0,6).Select(i=>"p"+i).ToArray(),new Vector2(0,8),"six");
                using var registration=EmberWorkspace.Register(this,"drawing",palette);
                using var owner=Register();
                var area=_canvas.Viewport;
                EmberWorkspaceContext View() => host.Context(panel,area,area,EmberRoomCanvas.Projection(area,_canvas.Scope),true);
                EmberWorkbenchSession.Transfer Issue() => EmberWorkbenchSession.Issue(_canvas,tools,host.Context(tools),
                    View(),EmberWorkspace.For(this).Single(),palette.fragment?.id??"support");
                void Paint()
                {
                    Assert.Null(_canvas.Preview);
                    _view=View();
                    var d=_canvas.Edit.Snapshot();
                    var actual=Describe(Draw(d));
                    var count=_components;
                    CollectionAssert.AreEqual(actual,Describe(Draw(d)));
                    Assert.AreEqual(count,_components);
                    CollectionAssert.AreEqual(Complete(d),actual);
                    Assert.True(_canvas.VisibleHits(new Rect(16.4f,14.4f,.1f,.1f)).Any(h=>h.shape.id=="moving"));
                }
                var before=_canvas.Edit.Snapshot();
                var mouse=area.center+new Vector2(4,-4);
                var drag=Issue();
                foreach(var point in new[]{mouse,mouse,mouse+Vector2.right*16})
                {
                    Assert.Null(host.Place(drag,View(),point,false));
                    Paint();
                }
                host.Track(drag);
                host.DragLifecycle(tools,new Event {type=EventType.KeyDown,keyCode=KeyCode.Escape});
                Assert.NotNull(host.Place(drag,View(),mouse,true));
                Assert.Zero(_canvas.Edit.Cursor);
                drag=Issue();
                EmberWorkbenchSession.ChangeLayer(_canvas,EmberLayerAction.Lock,"support",true,null);
                Assert.NotNull(host.Place(drag,View(),mouse,true));
                EmberWorkbenchSession.ChangeLayer(_canvas,EmberLayerAction.Lock,"support",false,null);
                var stale=Issue();
                drag=Issue();
                Assert.Null(host.Place(drag,View(),mouse,true));
                Assert.AreEqual(new Vector2(16,14),drag.Point.Snapped);
                Assert.AreEqual(fragment?271:266,_canvas.Edit.Snapshot().parts.Length);
                Assert.NotNull(host.Place(stale,View(),mouse,true));
                Paint();
                _canvas.Edit.Undo(_canvas.Edit.Version);
                Assert.True(Codec.Equal(before,_canvas.Edit.Snapshot()));
                Paint();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tools);
                UnityEngine.Object.DestroyImmediate(panel);
                host.Close();
                EmberFragmentTests.Clean(Id);
            }
        }
        #endregion
    }
}
