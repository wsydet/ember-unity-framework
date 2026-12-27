using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

using System.Reflection;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberWorkbenchTests : EmberLevelEditSample,IEmberWorkbenchSource
    {
        #region 内部参数
        private EmberLevelWorkbench _window;
        private string _failure;
        private int _roomCount;
        public EmberRoomEntry[] Rooms => _failure=="rooms"?throw new IOException("目录异常"):
            Enumerable.Range(1,_roomCount).Select(i=>new EmberRoomEntry {key=key,label=i==1 || i==60?"同名房":"可选房 "+i,slot=i==60?"original":"slot-"+i}).ToArray();
        public EmberCanvasFrame Frame(RoomKey room,Document doc) =>
            _failure=="frame"?throw new IOException("参考框异常"):new EmberCanvasFrame();
        public EmberCanvasStyle Style(RoomKey room,Part part,Shape h) =>
            new() {role=h.visual?EmberCanvasRole.Decoration:EmberCanvasRole.Solid};
        public EmberWorkbenchExtension[] Extensions(RoomKey room) =>
            _failure=="extensions"?throw new IOException("扩展异常"):Array.Empty<EmberWorkbenchExtension>();
        private EmberRoomCanvas Canvas => _window.Current;
        private const BindingFlags FLAGS=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        // 夹具原本只向查询暴露装饰、树和区域。这里给真实画布补足支撑面和格片。
        Shape[] IEmberLevelEditProvider.Shapes(Document doc,ViewContext view)
        {
            var list=Shapes(doc,view).ToList();
            foreach (var p in doc.parts)
            {
                if (p.id=="support" || p.id=="landing")
                    list.Add(new Shape {id="top",ownerId=p.id,paths=new[]{Box(p.anchor,p.size.x,p.size.y)}});
                foreach (var cell in p.cells)
                    list.Add(new Shape {id=cell.id,cellId=cell.id,ownerId=p.id,visual=true,paths=new[]{Box(cell.position,1,1)}});
            }
            return list.ToArray();
        }

        private void OpenWindow(bool sample=false)
        {
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            EmberLevelWorkbench.Open();
            _window=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Single();
            _window.position=new Rect(40,80,1120,644);
            if (sample) _window.OpenExample();
            else Assert.AreSame(_window,EmberLevelWorkbench.OpenRoom(key,"original"));
            _window.Focus();
            Paint();
            Assert.Greater(Canvas.Viewport.width,100,Canvas.Status);
        }

        private object Paint()
        {
            var view=typeof(EditorWindow).GetField("m_Parent",FLAGS).GetValue(_window);
            typeof(EditorWindow).Assembly.GetType("UnityEditor.GUIView").GetMethod("RepaintImmediately",FLAGS).Invoke(view,null);
            return view;
        }

        private void Capture(string name)
        {
            var view=Paint();
            int w=(int)(_window.position.width*EditorGUIUtility.pixelsPerPoint);
            int h=(int)(_window.position.height*EditorGUIUtility.pixelsPerPoint);
            var rt=RenderTexture.GetTemporary(w,h,0);
            var prior=RenderTexture.active;
            var tex=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                typeof(EditorWindow).Assembly.GetType("UnityEditor.GUIView").GetMethod("GrabPixels",FLAGS)
                    .Invoke(view,new object[]{rt,new Rect(0,0,w,h)});
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,w,h),0,0);
                if (SystemInfo.graphicsUVStartsAtTop)
                {
                    var pixels=tex.GetPixels32();
                    Array.Reverse(pixels);
                    for (int y=0;y<h;y++) Array.Reverse(pixels,y*w,w);
                    tex.SetPixels32(pixels);
                }
                tex.Apply();
                string dir=Path.Combine(Application.temporaryCachePath,"EmberWorkbenchTests");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir,name+".png"),tex.EncodeToPNG());
                TestContext.WriteLine(name+" "+dir+" "+Canvas?.Viewport+" "+Canvas?.Status);
            }
            finally { RenderTexture.active=prior; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex); }
        }

        private Vector2 Host(Vector2 client)
        {
            var view=typeof(EditorWindow).GetField("m_Parent",FLAGS).GetValue(_window);
            var border=(RectOffset)view.GetType().GetProperty("borderSize",FLAGS).GetValue(view);
            return client+new Vector2(border.left,border.top);
        }

        private void Click(float x,float y)
        {
            var position=Host(new Vector2(x,y));
            _window.SendEvent(new Event {type=EventType.MouseDown,mousePosition=position,button=0});
            _window.SendEvent(new Event {type=EventType.MouseUp,mousePosition=position,button=0});
            Paint();
        }

        private void Send(EventType type,float x,float y,int button=0)
        {
            var point=Host(Canvas.ToScreen(new Vector2(x,y)));
            _window.SendEvent(new Event {type=type,mousePosition=point,button=button,delta=type==EventType.ScrollWheel?Vector2.down*2:Vector2.zero});
            TestContext.WriteLine($"{type} target {x} {y}, {point} local {Canvas.Pointer:F4} select {string.Join(",",Canvas.Scope.selection)} preview {Canvas.Preview!=null} cursor {Canvas.Edit.Cursor} {Canvas.Status}");
        }

        private void Key(KeyCode code,bool ctrl=false,EventType type=EventType.KeyDown) =>
            _window.SendEvent(new Event {type=type,keyCode=code,control=ctrl});

        private void MovePoint(float x,float y,float toX,float toY)
        {
            Send(EventType.MouseDown,x,y);
            Send(EventType.MouseDrag,toX,toY);
            Send(EventType.MouseUp,toX,toY);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [TearDown]
        public void CloseWindow()
        {
            if (_window) _window.Close();
        }

        [Test]
        public void PointerPreviewHistoryAndProtection()
        {
            OpenWindow();
            Assert.AreSame(session,Canvas.Edit);
            Send(EventType.MouseDown,15,5);
            Send(EventType.MouseDrag,14,5);
            Assert.NotNull(Canvas.Preview,Canvas.Status);
            var impact=Canvas.Preview.Impact;
            Assert.AreEqual(4,impact.members.Length);
            Assert.AreEqual(3,session.Version);
            Assert.AreEqual(0,session.Cursor);
            Assert.IsTrue(impact.reads.Any(a=>a.cell==new Vector2Int(8,3)));
            Assert.IsTrue(impact.reads.Any(a=>a.cell==new Vector2Int(15,5)));
            Capture("drag");
            Key(KeyCode.Escape);
            Assert.IsNull(Canvas.Preview);
            Send(EventType.MouseUp,14,5);
            Assert.AreEqual(3,session.Version);
            MovePoint(15,5,14,5);
            Assert.AreEqual(4,session.Version,Canvas.Status);
            Assert.AreEqual(1,session.Cursor);
            var d=session.Snapshot();
            var cells=d.Get("body").cells;
            Assert.AreEqual(9,d.Get("support").anchor.x);
            CollectionAssert.AreEqual(Enumerable.Range(9,5),cells.Select(c=>c.position.x));
            Assert.AreEqual(17,cells.Single(c=>c.position.x==11 && c.manual=="manual-1").seed);
            Assert.AreEqual(10.25f,d.Get("grass").anchor.x);
            Assert.AreEqual(.125f,d.Get("grass").visualOffset.x);
            Assert.AreEqual(12.5f,d.Get("spring").anchor.x);
            Assert.AreEqual(new Vector2(12,5),Shapes(d,Canvas.View).Single(h=>h.ownerId=="spring").paths[0].points[0]);
            Assert.AreEqual(initial.Get("tree").anchor,d.Get("tree").anchor);
            TestContext.WriteLine(Codec.Json(d));
            Key(KeyCode.Z,true);
            Assert.AreEqual(0,session.Cursor);
            Key(KeyCode.Y,true);
            Assert.AreEqual(1,session.Cursor);
            Lock(8,4);
            MovePoint(14,5,13,5);
            Assert.AreEqual(1,session.Cursor);
            protection=new Protection {members=new[]{"grass"}};
            MovePoint(14,5,13,5);
            Assert.AreEqual(1,session.Cursor);
            protection=new Protection();
            Send(EventType.MouseDown,14,5);
            Send(EventType.MouseDrag,13,5);
            session.Undo(session.Version);
            Send(EventType.MouseUp,13,5);
            Assert.AreEqual(0,session.Cursor);
            Send(EventType.MouseDown,15,5);
            Send(EventType.MouseDrag,14,5);
            _window.SendEvent(new Event {type=EventType.MouseUp,mousePosition=Vector2.zero});
            Assert.IsNull(Canvas.Preview);
            Assert.AreEqual(0,session.Cursor);
            enabled=false;
            Assert.IsNull(_window.Current);
        }

        [Test]
        public void MeasureZoomAndLayers()
        {
            var d=initial.Copy();
            var p=PartAt("landing",17,6);
            p.layerId="support"; p.size=new Vector2(2,1);
            d.parts=d.parts.Append(p).ToArray();
            session.Dispose();
            ResetSource(d);
            session=Open("original");
            OpenWindow();
            MovePoint(15,5,14,5);
            Canvas.SelectTool(EmberCanvasMode.Measure);
            MovePoint(14,5,14,5);
            MovePoint(17,7,17,7);
            Capture("measure");
            StringAssert.Contains("净距 3",Canvas.Measurement);
            StringAssert.Contains("+2",Canvas.Measurement);
            var local=new Vector2(14,5);
            var screen=Canvas.ToScreen(local);
            Send(EventType.ScrollWheel,14,5);
            Assert.Less(Vector2.Distance(local,Canvas.ToLocal(screen)),.001f);
            Assert.AreEqual(new Vector3(114,-15,0),Canvas.World(local));
            Assert.AreEqual(local,Canvas.FromWorld(Canvas.World(local)));
            var before=Canvas.Scope.pan;
            MovePoint(14,5,15,6);
            Send(EventType.MouseDown,14,5,2);
            Send(EventType.MouseDrag,15,6,2);
            Send(EventType.MouseUp,15,6,2);
            Assert.AreNotEqual(before,Canvas.Scope.pan);
            var s=Canvas.Scope;
            s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single;
            s.active="grass"; s.hidden=new[]{"tree"}; s.dimmed=new[]{"support"};
            Canvas.SetScope(s);
            Canvas.SelectTool(EmberCanvasMode.Move);
            MovePoint(10.6f,5.5f,11.6f,5.5f);
            Assert.AreEqual(11.25f,session.Snapshot().Get("grass").anchor.x,Canvas.Status);
            Canvas.SelectTool(EmberCanvasMode.Visual);
            MovePoint(11.6f,5.5f,12.6f,5.5f);
            Assert.AreEqual(1.125f,session.Snapshot().Get("grass").visualOffset.x,Canvas.Status);
            s=Canvas.Scope;
            s.solo="grass"; Canvas.SetScope(s);
            s.solo=""; s.linked=true; s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.All;
            Canvas.SetScope(s);
            CollectionAssert.Contains(Canvas.Scope.hidden,"tree");
            CollectionAssert.Contains(Canvas.Scope.dimmed,"support");
            Canvas.SelectTool(EmberCanvasMode.Move);
            MovePoint(14,5,13,5);
            Assert.AreEqual(10.25f,session.Snapshot().Get("grass").anchor.x);
            Canvas.Ungroup("jump-1");
            Canvas.Unbind("grass","bind");
            Assert.IsEmpty(session.Snapshot().Get("grass").bindings);
            var scope=Canvas.Scope;
            scope.selection=new[]{"grass","body"};
            Canvas.SetScope(scope);
            Canvas.Group();
            Assert.AreEqual(1,session.Snapshot().groups.Length);
        }

        [Test]
        public void ExampleWindowRoundTrip()
        {
            using var sample=new EmberWorkbenchSample();
            var room=sample.Rooms.First();
            string path=EmberLevelDraftStore.DraftPath(room.key,room.slot);
            string copy=EmberLevelDraftStore.DraftPath(room.key,"copy");
            var target=sample.Read(room.key).files.Single().path;
            Assert.IsFalse(File.Exists(path) || File.Exists(target) || File.Exists(copy),"保留已有示例");
            try
            {
                OpenWindow(true);
                var a=Canvas;
                MovePoint(22,10,22,10);
                Capture("art");
                Key(KeyCode.B);
                Assert.IsTrue(a.White);
                Capture("white");
                Key(KeyCode.H);
                Capture("overlay");
                Key(KeyCode.H,false,EventType.KeyUp);
                Key(KeyCode.B);
                Capture("restored");
                Assert.AreEqual(0,a.Edit.Cursor);
                Click(951,207);
                Assert.AreEqual("冷色",a.Edit.Snapshot().Get("独立方块").variant,a.Status);
                a.History(false);
                Paint();
                MovePoint(24,11,25,12);
                Assert.AreEqual(new Vector2(4,3),a.Edit.Snapshot().Get("独立方块").size,a.Status);
                Paint();
                Click(956,182);
                Assert.AreEqual("尺寸",a.FieldName);
                a.PreviewNumber(new Vector2(4,2));
                Capture("number");
                Click(956,180);
                Assert.NotNull(a.Preview);
                Key(KeyCode.B);
                Assert.IsFalse(a.White);
                Key(KeyCode.Escape);
                Assert.IsNull(a.Preview);
                Assert.AreEqual(1,a.Edit.Cursor);
                a.BeginNumber(true);
                a.PreviewNumber(new Vector2(4,2));
                Paint();
                Click(956,204);
                Assert.AreEqual(2,a.Edit.Cursor,a.Status);
                MovePoint(18,8,27,13);
                CollectionAssert.Contains(a.Scope.selection,"独立方块");
                a.SelectTool(EmberCanvasMode.Move,"block");
                MovePoint(27,6,27,6);
                Assert.AreEqual(8,a.Edit.Snapshot().parts.Length,a.Status);
                var old=a.Scope;
                a.Jump(room.key,room.slot,"catalog");
                Paint();
                var b=sample.Rooms.Last();
                a.Jump(b.key,b.slot);
                Paint();
                Assert.AreNotSame(a,Canvas);
                Canvas.Jump(room.key,room.slot);
                Assert.AreSame(a,Canvas);
                Assert.IsTrue(Codec.Equal(old,a.Scope));
                a.Save();
                a.Edit.SaveCopy("copy");
                Assert.IsTrue(File.Exists(copy));
                Assert.Greater(a.Edit.Export().Length,a.Edit.Export(false).Length);
                a.ReviewApply();
                Capture("apply");
                a.Cancel();
                Assert.IsFalse(File.Exists(target));
                a.ReviewApply();
                a.Confirm();
                Assert.IsTrue(File.Exists(target));
                TestContext.WriteLine("applied "+ApplyTransaction.Stamp(target)+" draft "+ApplyTransaction.Stamp(path)+" copy "+ApplyTransaction.Stamp(copy));
                a.ReviewApply();
                Assert.IsTrue(a.Preview.NoChange || a.Preview.LocalSyncOnly);
                a.Cancel();
                a.Fit(a.Frame(a.Edit.Snapshot()).camera);
                Capture("camera");
                a.HideGuides=true;
                Capture("hidden");
                a.HideGuides=false;
                Capture("guides");
                _window.position=new Rect(40,80,680,510);
                Capture("narrow");
                _window.Close();
                OpenWindow(true);
                Assert.AreEqual(8,Canvas.Edit.Snapshot().parts.Length);
            }
            finally
            {
                CloseWindow();
                if (!File.Exists(Codec.Root+"/pending.json"))
                {
                    if (File.Exists(path)) File.Delete(path);
                    if (File.Exists(copy)) File.Delete(copy);
                    if (File.Exists(target)) File.Delete(target);
                }
            }
        }

        [Test]
        public void DriftFocusAndLegacy()
        {
            OpenWindow();
            var initialStamp=ApplyTransaction.Stamp(source);
            var slot=EmberLevelDraftStore.DraftPath(key,session.Slot);
            Send(EventType.MouseDown,15,5);
            Send(EventType.MouseDrag,14,5);
            Assert.NotNull(Canvas.Preview);
            typeof(EmberLevelWorkbench).GetMethod("OnLostFocus",FLAGS).Invoke(_window,null);
            Assert.IsNull(Canvas.Preview);
            Send(EventType.MouseUp,14,5);
            Assert.AreEqual(0,session.Cursor);
            foreach (bool delete in new[]{false,true})
            {
                Send(EventType.MouseDown,15,5);
                Send(EventType.MouseDrag,14,5);
                var external=initial.Copy();
                if (delete)
                {
                    external.parts=external.parts.Where(p=>p.id!="support" && p.id!="spring").ToArray();
                    external.groups=Array.Empty<Group>();
                }
                else external.Get("support").anchor+=Vector2.right;
                ResetSource(external);
                var stamp=ApplyTransaction.Stamp(source);
                Send(EventType.MouseUp,14,5);
                Assert.AreEqual(stamp,ApplyTransaction.Stamp(source));
                Assert.IsFalse(File.Exists(slot));
                Assert.AreEqual(3,session.Version);
                ResetSource(initial);
                Assert.AreEqual(initialStamp,ApplyTransaction.Stamp(source));
            }
            Click(26,16);
            Assert.IsNull(_window.Current);
            EmberLevelWorkbench.Open();
            Assert.AreSame(_window,Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Single());
        }

        [Test]
        public void LiveShapesAndSharedReferences()
        {
            OpenWindow();
            var c=Canvas;
            var d=session.Snapshot();
            var h=Shapes(d,c.View).Single(x=>x.ownerId=="spring");
            int reads=0;
            var stamp=ApplyTransaction.Stamp(source);
            c.SetWhite(true);
            using (c.Display.Register("spring",()=>{reads++;return new[]{h,h};},
                x=>new EmberCanvasStyle {role=EmberCanvasRole.Action,label="动态"}))
            {
                Capture("dynamic");
                h.inactive=true;
                h.condition="暂停";
                Capture("inactive");
                Assert.GreaterOrEqual(reads,2);
            }
            int count=reads;
            Paint();
            Assert.AreEqual(count,reads);
            Assert.AreEqual(stamp,ApplyTransaction.Stamp(source));
            Assert.AreEqual(0,session.Cursor);
            Assert.IsTrue(Codec.Equal(d,session.Snapshot()));
        }

        [Test]
        public void VisibilityAndGameplay()
        {
            using var sample=new EmberWorkbenchSample();
            var entry=sample.Rooms.First();
            string path=EmberLevelDraftStore.DraftPath(entry.key,entry.slot);
            Assert.IsFalse(File.Exists(path) || File.Exists(sample.Read(entry.key).files.Single().path));
            try
            {
                OpenWindow(true);
                Assert.IsTrue(Canvas.Scope.linked);
                Canvas.SetWhite(true);
                MovePoint(6.5f,4.5f,7.5f,4.5f);
                MovePoint(5.75f,5.3f,7.25f,4.2f);
                Assert.IsEmpty(Canvas.Scope.selection);
                Assert.AreEqual(0,Canvas.Edit.Cursor);
                Canvas.SetWhite(false);
                MovePoint(6.5f,4.5f,6.5f,4.5f);
                CollectionAssert.Contains(Canvas.Scope.selection,"标牌");
                Canvas.HideGuides=true;
                MovePoint(9,5,10,5);
                Assert.IsEmpty(Canvas.Scope.selection);
                Assert.AreEqual(0,Canvas.Edit.Cursor);
                Canvas.HideGuides=false;
                MovePoint(9,5,9,5);
                CollectionAssert.Contains(Canvas.Scope.selection,"提示");
                Canvas.SelectTool(EmberCanvasMode.Gameplay);
                MovePoint(22,10,23,10);
                void AssertOffset(int x)
                {
                    var p=Canvas.Edit.Snapshot().Get("独立方块");
                    TestContext.WriteLine($"玩法 {p.anchor}  图 {p.anchor+p.visualOffset}");
                    Assert.AreEqual(x,p.anchor.x,Canvas.Status);
                    Assert.AreEqual(21,(p.anchor+p.visualOffset).x);
                }
                AssertOffset(22);
                Canvas.Overlay=true;
                Capture("gameplay");
                Canvas.BeginNumber(false);
                Canvas.PreviewNumber(new Vector2(23,9));
                Canvas.Confirm();
                AssertOffset(23);
                Canvas.History(false);
                AssertOffset(22);
                CloseWindow();
                OpenWindow(true);
                AssertOffset(22);
            }
            finally
            {
                CloseWindow();
                if (!File.Exists(Codec.Root+"/pending.json") && File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void DynamicHitsAndFallback()
        {
            OpenWindow();
            var c=Canvas;
            var h=new Shape {ownerId="spring",id="moved",paths=new[]{Box(new Vector2(18,7),1,1)}};
            bool fail=false;
            int masks=0;
            IDisposable Hide() { masks++;return new Lease {release=()=>masks--}; }
            Shape[] ReadNow()
            {
                if (!fail) return new[]{h};
                fail=false;
                throw new IOException("一次绘制异常");
            }
            using (c.Display.Register("spring",ReadNow,_=>new EmberCanvasStyle(),Hide))
            {
                MovePoint(13.5f,5.3f,13.5f,5.3f);
                Assert.IsEmpty(c.Scope.selection);
                MovePoint(18.5f,7.5f,18.5f,7.5f);
                CollectionAssert.Contains(c.Scope.selection,"spring");
                h.inactive=true;
                MovePoint(17,9,20,6);
                Assert.IsEmpty(c.Scope.selection);
                h.inactive=false;
                Lock(18,7,"spring");
                MovePoint(18.5f,7.5f,19.5f,7.5f);
                Assert.IsEmpty(c.Scope.selection);
                Assert.AreEqual(0,session.Cursor);
                protection=new Protection();
                Send(EventType.MouseDown,18.5f,7.5f);
                Send(EventType.MouseDrag,19.5f,7.5f);
                Lock(18,7,"spring");
                Send(EventType.MouseUp,19.5f,7.5f);
                Assert.AreEqual(0,session.Cursor);
                protection=new Protection();
                c.SetWhite(true);
                Assert.AreEqual(1,masks);
                fail=true;
                Paint();
                Assert.IsFalse(c.White);
                Assert.AreEqual(0,masks);
                Capture("fallback");
                using (c.Display.Register("other",Array.Empty<Shape>,_=>new EmberCanvasStyle(),Hide))
                {
                    Assert.AreEqual(0,masks);
                    c.SetWhite(true);
                    Assert.AreEqual(2,masks);
                    Paint();
                    Assert.IsTrue(c.White);
                    c.SetWhite(false);
                    Assert.AreEqual(0,masks);
                }
            }
            MovePoint(13.5f,5.3f,13.5f,5.3f);
            CollectionAssert.Contains(c.Scope.selection,"spring");
        }

        private sealed class Legacy : IEmberLevelAdapter
        {
            public string Id { get; }="legacy-"+Guid.NewGuid().ToString("N");
            public string UnavailableReason=>null;
            public string TrialStatus=>"";
            public bool TrialReady=>false;
            public bool IsCleaning=>false;
            public int discovery;
            public IEnumerable<EmberLevelDescriptor> Discover() { discovery++; return Array.Empty<EmberLevelDescriptor>(); }
            public IEnumerable<EmberLevelDiagnostic> Validate(EmberLevelDescriptor level,EmberLevelTrialRequest trial) =>
                Array.Empty<EmberLevelDiagnostic>();
            public EmberLevelDescriptor Create(string folder,string name,EmberLevelDescriptor original) => throw new NotSupportedException();
            public void BeginTrial(EmberLevelTrialRequest frozen) => throw new NotSupportedException();
            public void StopTrial() { }
        }

        [Test]
        public void RoomSlotPickerRoundTrip()
        {
            _roomCount=60;
            try
            {
                OpenWindow();
                var original=Canvas;
                MovePoint(15,5,14,5);
                Capture("lastSlot");
                // 末项的下一项为首槽。两个选项房间身份和显示名一样。
                Click(308,15);
                Assert.AreEqual("slot-1",Canvas.Edit.Slot);
                Assert.AreEqual(0,Canvas.Edit.Cursor);
                Capture("firstSlot");
                Click(281,15);
                Assert.AreSame(original,Canvas);
                Assert.AreEqual(1,Canvas.Edit.Cursor);
                _roomCount=1;
                session.SaveCopy("unlisted");
                Open("unlisted");
                Canvas.Jump(key,"unlisted");
                Capture("unlisted");
                Assert.AreEqual("unlisted",Canvas.Edit.Slot);
                Click(308,15);
                Assert.AreEqual("slot-1",Canvas.Edit.Slot);
                Assert.AreEqual(0,Canvas.Edit.Cursor);
                Capture("listed");
            }
            finally { _roomCount=0; }
        }

        [Test]
        public void BoundedCatalogAndFaultExit()
        {
            var old=new Legacy();
            EmberLevelAdapters.Register(old,"",()=>true);
            try
            {
                _roomCount=60;
                OpenWindow();
                MovePoint(15,5,14,5);
                Assert.AreEqual(1,session.Cursor);
                _window.position=new Rect(40,80,680,510);
                Paint();
                Click(26,15);
                Assert.IsNull(Canvas);
                Assert.AreSame(old,EmberLevelAdapters.Get(old.Id));
                Assert.Greater(old.discovery,0);
                typeof(EmberLevelWorkbench).GetField("_entryIndex",FLAGS).SetValue(_window,59);
                Capture("catalog");
                Click(640,30);
                Assert.NotNull(Canvas);
                Assert.AreEqual(1,Canvas.Edit.Cursor);
                foreach (string issue in new[]{"frame","extensions"})
                {
                    _failure=issue;
                    Paint();
                    Capture(issue);
                    var field=typeof(EmberLevelWorkbench).GetField("_blocked",FLAGS);
                    StringAssert.Contains("异常",(string)field.GetValue(_window));
                    _failure=null;
                    Click(330,63);
                    Assert.IsNull(Canvas);
                    EmberLevelWorkbench.OpenRoom(key,"original");
                    Paint();
                    Assert.AreEqual(1,Canvas.Edit.Cursor);
                }
                Click(26,15);
                _failure="rooms";
                Capture("catalogError");
                StringAssert.Contains("目录异常",(string)typeof(EmberLevelWorkbench).GetField("_entryError",FLAGS).GetValue(_window));
                Assert.IsNull(Canvas);
            }
            finally { _roomCount=0; _failure=null; EmberLevelAdapters.Unregister(old); }
        }

        [Test]
        public void CustomScopeFromWindow()
        {
            OpenWindow();
            Click(248,40);
            Assert.AreEqual(Ember.LevelAuthoring.Editor.Editing.SelectionMode.Custom,Canvas.Scope.mode);
            Click(80,142);
            Click(80,191);
            Capture("custom");
            Assert.AreEqual(2,Canvas.Scope.selectedLayers.Length);
            MovePoint(15,5,14,5);
            Assert.AreEqual(0,session.Cursor);
            MovePoint(7,7,16,2);
            CollectionAssert.AreEquivalent(new[]{"tree","spring"},Canvas.Scope.selection);
            Click(301,40);
            Assert.IsFalse(Canvas.Scope.linked);
            MovePoint(13.5f,5.3f,14.5f,5.3f);
            Assert.AreEqual(1,session.Cursor,Canvas.Status);
            Assert.AreEqual(10,session.Snapshot().Get("support").anchor.x);
        }

        private sealed class Lease : IDisposable
        {
            internal Action release;
            public void Dispose() => release();
        }

        [Test]
        public void ReplacedAndExceptionalDisplayLeases()
        {
            using var d=new EmberCanvasDisplay();
            int masks=0;
            IDisposable Hide() { masks++; return new Lease {release=()=>masks--}; }
            IDisposable Add(string id) => d.Register(id,Array.Empty<Shape>,h=>new EmberCanvasStyle(),Hide);
            var old=Add("a");
            d.SetWhite(true);
            using var active=Add("a");
            old.Dispose();
            Assert.AreEqual(1,masks);
            using (Add("b")) Assert.AreEqual(2,masks);
            d.SetWhite(false);
            Assert.AreEqual(0,masks);
            d.Register("bad",Array.Empty<Shape>,h=>new EmberCanvasStyle(),()=>throw new IOException());
            Assert.Throws<IOException>(()=>d.SetWhite(true));
            Assert.AreEqual(0,masks);
        }
        #endregion
    }
}
