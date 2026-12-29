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
        private EmberWorkbenchExtension[] _extensions=Array.Empty<EmberWorkbenchExtension>();
        public EmberRoomEntry[] Rooms => _failure=="rooms"?throw new IOException("目录异常"):
            Enumerable.Range(1,_roomCount).Select(i=>new EmberRoomEntry {key=key,label=i==1 || i==60?"同名房":"可选房 "+i,slot=i==60?"original":"slot-"+i}).ToArray();
        private EmberCanvasFrame _frame;
        public EmberCanvasFrame Frame(RoomKey room,Document doc) =>
            _failure=="frame"?throw new IOException("参考框异常"):_frame??new EmberCanvasFrame();
        public EmberCanvasStyle Style(RoomKey room,Part part,Shape h) =>
            new() {role=h.visual?EmberCanvasRole.Decoration:EmberCanvasRole.Solid};
        public EmberWorkbenchExtension[] Extensions(RoomKey room) =>
            _failure=="extensions"?throw new IOException("扩展异常"):_extensions;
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

        private void Capture(string name,Action<Texture2D> inspect=null)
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
                if (inspect!=null) { inspect(tex); return; }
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
            if (_window) { _window.Leave(); _window.Close(); }
        }

        private void WithRoom(Action<EmberLevelWorkbench> test)
        {
            var owner=EmberWorkbenchSession.Shared;
            Assert.IsNull(owner.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.IsFalse(EmberLevelEditSession.Playing);
            var window=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
            try
            {
                window.ShowRoom(key,"original","");
                test(window);
            }
            finally
            {
                if (window) UnityEngine.Object.DestroyImmediate(window);
                owner.Close();
            }
        }

        [Test]
        public void DetachDuringChangedKeepsCommittedHistory() => WithRoom(window=>
        {
            var old=window.Binding;
            bool detached=false;
            session.Changed+=_=>
            {
                old.Dispose();
                EmberWorkbenchSession.Shared.Attach(window);
                detached=!old.Active && window.Current==null;
            };
            var result=session.Commit(session.Preview(Move()));
            Assert.IsTrue(detached);
            Assert.IsFalse(result.RefreshPending);
            Assert.Catch(()=>session.SetScope(new Scope()));
            Assert.Catch(()=>session.Undo(result.Version));
            var edit=window.Current.Edit;
            Assert.AreNotSame(session,edit);
            Assert.AreSame(edit,EmberLevelEditSession.Open(key,"original"));
            Assert.AreEqual(result.Version,edit.Version);
            Assert.AreEqual(1,edit.Cursor);
            edit.Undo(result.Version);
            Assert.Zero(edit.Cursor);
        });

        [Test]
        public void RepeatAttachRevokesPreviousEdit() => WithRoom(window=>
        {
            var old=window.Binding;
            var plan=session.Preview(Move());
            EmberWorkbenchSession.Shared.Attach(window);
            old.Dispose();
            Assert.IsFalse(old.Active);
            Assert.IsTrue(window.Binding.Active);
            Assert.Catch(()=>session.Commit(plan));
            Assert.AreNotSame(session,window.Current.Edit);
            Assert.Zero(window.Current.Edit.Cursor);
        });

        [Test]
        public void StaleDisplayCannotDisposeReplacement() => WithRoom(window=>
        {
            var prior=window.Current.Display;
            var lease=prior.Register("support",Array.Empty<Shape>,_=>new EmberCanvasStyle());
            window.Binding.Dispose();
            EmberWorkbenchSession.Shared.Attach(window);
            var live=window.Current.Display;
            var count=0;
            IDisposable Hide()
            {
                count++;
                return new OnRelease(()=>count--);
            }
            using var replacement=live.Register("support",Array.Empty<Shape>,_=>new EmberCanvasStyle(),Hide);
            live.SetWhite(true);
            lease.Dispose();
            prior.SetWhite(false);
            prior.Dispose();
            Assert.AreEqual(1,count);
            Assert.AreEqual(1,live.Entries.Count());
            Assert.Catch(()=>prior.Register("old",Array.Empty<Shape>,_=>new EmberCanvasStyle()));
            live.SetWhite(false);
            Assert.Zero(count);
        });

        private sealed class OnRelease : IDisposable
        {
            private readonly Action _release;
            internal OnRelease(Action release) => _release=release;
            public void Dispose() => _release();
        }

        [Test]
        public void RevokedWorkbenchRequiresExplicitReentry() => WithRoom(window=>
        {
            var old=window.Binding;
            var plan=session.Preview(Move());
            using (new EmberExtensionTestScope())
            {
                Assert.IsFalse(window.VerifyAccess());
                Assert.IsFalse(old.Active);
                Assert.Catch(window.Reenter);
            }
            Assert.IsTrue(window.VerifyAccess());
            Assert.IsFalse(EmberWorkbenchSession.Shared.Attached(window));
            Assert.IsFalse(old.Active);
            Assert.IsNull(window.Current);
            Assert.Catch(()=>session.Commit(plan));
            window.Reenter();
            Assert.IsTrue(window.Binding.Active);
            Assert.IsNull(window.Current);
            window.ShowRoom(key,"original","");
            Assert.AreNotSame(session,window.Current.Edit);
            Assert.Zero(window.Current.Edit.Cursor);
        });

        [Test]
        public void GameInputRejectsEditorContext()
        {
            bool Allowed(bool focus=true,bool text=false,bool ime=false,int hot=0,EventModifiers modifiers=0,
                EmberMakingPhase phase=EmberMakingPhase.Running) =>
                EmberMakingView.AcceptsPlayer(focus,phase,text,ime,hot,modifiers);
            Assert.IsTrue(Allowed());
            Assert.IsFalse(Allowed(focus:false));
            Assert.IsFalse(Allowed(text:true));
            Assert.IsFalse(Allowed(ime:true));
            Assert.IsFalse(Allowed(hot:42));
            foreach (var key in new[]{EventModifiers.Control,EventModifiers.Command,EventModifiers.Alt})
                Assert.IsFalse(Allowed(modifiers:key));
            foreach (EmberMakingPhase phase in Enum.GetValues(typeof(EmberMakingPhase)))
                if (phase!=EmberMakingPhase.Running) Assert.IsFalse(Allowed(phase:phase));
        }

        [Test]
        public void CanvasRejectsForeignMouseUpAndModifiedShortcuts()
        {
            OpenWindow();
            Send(EventType.MouseDown,15,5);
            Send(EventType.MouseDrag,14,5);
            Assert.NotNull(Canvas.Preview);
            Send(EventType.MouseUp,14,5,1);
            Send(EventType.MouseUp,14,5);
            Assert.IsNull(Canvas.Preview);
            Assert.Zero(session.Cursor);
            Assert.IsFalse(File.Exists(EmberLevelDraftStore.DraftPath(key,session.Slot)));
            bool white=Canvas.White;
            var handle=typeof(EmberRoomCanvas).GetMethod("KeyEvent",FLAGS);
            foreach (var code in new[]{KeyCode.B,KeyCode.H,KeyCode.Space})
                Assert.IsFalse((bool)handle.Invoke(Canvas,new object[]{new Event {type=EventType.KeyDown,keyCode=code,control=true}}));
            Assert.AreEqual(white,Canvas.White);
            MovePoint(15,5,14,5);
            Assert.AreEqual(1,session.Cursor,Canvas.Status);
            Key(KeyCode.Z,true);
            Assert.Zero(session.Cursor);
        }

        private sealed class PauseProbe : EmberSampleWorld
        {
            internal bool busy;
            internal int resets,stages;
            internal Action reset;
            public override bool Busy => busy;
            public override void Stage(Document after,Impact impact) => stages++;
            public override void Reset(Document current,EmberMakingStart start) { resets++; reset?.Invoke(); }
        }

        [Test]
        public void RejectedOrRevokedPauseCannotCommitOrRetry() => WithRoom(window=>
        {
            var field=typeof(EmberLevelTrialSession).GetField("_state",BindingFlags.Static|BindingFlags.NonPublic);
            var world=new PauseProbe();
            var canvas=window.Current;
            IDisposable pause=null;
            bool Valid() => EmberMakingSession.HoldsPause(world,pause);
            void Retry() => EmberMakingSession.ResetPaused(world,pause,initial,new EmberMakingStart());
            using var host=new EmberLevelEditSession.HostScope(session);
            var path=EmberLevelDraftStore.DraftPath(key,session.Slot);
            try
            {
                field.SetValue(null,Activator.CreateInstance(field.FieldType,true));
                session.AttachTrial(Valid,world);
                using (canvas.Display.Register("support",()=>throw new InvalidOperationException("无暂停租约时不得读取动态轮廓"),
                    _=>new EmberCanvasStyle()))
                {
                    canvas.SetScope(new Scope {selection=new[]{"support"},linked=true});
                }
                Assert.Catch(()=>session.Preview(Move()));
                Assert.Catch(Retry);
                pause=world.Pause();
                var plan=session.Preview(Move());
                world.busy=true;
                Assert.Catch(Retry);
                Assert.Catch(()=>session.Commit(plan));
                world.busy=false;
                plan=session.Preview(Move());
                pause.Dispose();
                Assert.Catch(()=>session.Commit(plan));
                Assert.Catch(Retry);
                Assert.Zero(session.Cursor);
                Assert.AreEqual(3,session.Version);
                Assert.IsFalse(File.Exists(path));
                Assert.Zero(world.stages);
                Assert.Zero(world.resets);
                pause=world.Pause();
                Retry();
                Assert.AreEqual(1,world.resets);
                world.reset=pause.Dispose;
                Assert.Catch(Retry);
                Assert.IsFalse(Valid());
            }
            finally
            {
                field.SetValue(null,null);
                session.AttachTrial(null,null);
                pause?.Dispose();
            }
        });

        [Test]
        public void RestoreOnlyBoundFocusAndPreserveMouse()
        {
            OpenWindow();
            var other=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Tools);
            var keys=new UnityEngine.UIElements.VisualElement {focusable=true};
            try
            {
                _window.rootVisualElement.Add(keys);
                other.Focus();
                EmberMakingView.FocusPlayer(_window,keys);
                Assert.AreSame(_window,EditorWindow.focusedWindow);
                keys.RemoveFromHierarchy();
                other.Focus();
                EmberMakingView.FocusPlayer(_window,keys);
                Assert.AreSame(other,EditorWindow.focusedWindow);
                var original=new Event {type=EventType.MouseDown,button=1,mousePosition=new Vector2(21,45),shift=true};
                using var mouse=UnityEngine.UIElements.MouseDownEvent.GetPooled(original);
                var result=EmberMakingView.PlayerMouse(mouse);
                Assert.AreEqual(original.mousePosition,result.mousePosition);
                Assert.AreEqual(EventType.MouseDown,result.type);
                Assert.AreEqual(1,result.button);
                Assert.IsTrue(result.shift);
            }
            finally
            {
                if (keys.parent!=null) keys.RemoveFromHierarchy();
                other.Close();
            }
        }

        [Test]
        public void LibraryCaptureOnlyTransfersOnOriginalLeftButton()
        {
            int starts=0;
            _extensions=new[]{new EmberWorkbenchExtension
            {
                id="test.library",title="库拖放",panel=EmberPanel.Objects,
                layout=c=>
                {
                    var item=EditorGUILayout.GetControlRect(false,120);
                    if (Event.current.type==EventType.MouseDown && item.Contains(Event.current.mousePosition))
                        c.ArmLibraryTool("test.library");
                },
                pointer=(c,type,p)=>
                {
                    if (type!=EventType.MouseDown) return;
                    starts++;
                    c.Propose(Move());
                }
            }};
            try
            {
                OpenWindow();
                Canvas.Library="对象";
                Paint();
                void Arm()
                {
                    _window.SendEvent(new Event {type=EventType.MouseDown,button=0,
                        mousePosition=Host(new Vector2(60,Canvas.Viewport.y+58))});
                    Assert.IsTrue(Canvas.IsInteracting,Canvas.Status);
                }
                Arm();
                Send(EventType.MouseDrag,14,5,1);
                Send(EventType.MouseUp,14,5,1);
                Send(EventType.MouseUp,14,5);
                Assert.Zero(starts);
                Assert.IsFalse(Canvas.IsInteracting);
                Assert.IsNull(Canvas.Preview);
                Assert.Zero(session.Cursor);
                Assert.AreEqual(3,session.Version);
                Assert.IsFalse(File.Exists(EmberLevelDraftStore.DraftPath(key,session.Slot)));
                Arm();
                Send(EventType.MouseDrag,14,5);
                Assert.NotNull(Canvas.Preview,Canvas.Status);
                Assert.AreEqual(1,starts);
                Send(EventType.MouseUp,14,5);
                Assert.AreEqual(1,session.Cursor,Canvas.Status);
                Assert.AreEqual(4,session.Version);
            }
            finally { _extensions=Array.Empty<EmberWorkbenchExtension>(); }
        }

        private sealed class PointerWorld : EmberSampleWorld
        {
            internal readonly List<EventType> events=new();
            internal int clears;
            internal bool down;
            public override void Run(Event e)
            {
                events.Add(e.type);
                if (e.type==EventType.MouseDown) down=true;
                if (e.type==EventType.MouseUp) down=false;
                e.Use();
            }
            public override void ClearInput() { down=false; clears++; }
        }

        [Test]
        public void GamePointerCancelsLostReleaseAndRejectsForeignDrag()
        {
            var pointer=new EmberMakingView.PlayerPointer();
            var world=new PointerWorld();
            bool SendMouse(EventType type,int pressed,int button=0) =>
                pointer.Dispatch(world,new Event {type=type,button=button},pressed);
            Assert.IsFalse(SendMouse(EventType.MouseDrag,1));
            Assert.IsFalse(SendMouse(EventType.MouseUp,0));
            Assert.IsEmpty(world.events);

            Assert.IsTrue(SendMouse(EventType.MouseDown,1));
            Assert.IsTrue(world.down);
            pointer.Cancel(world);
            pointer.Cancel(world);
            Assert.IsFalse(world.down);
            Assert.AreEqual(1,world.clears);
            Assert.IsFalse(SendMouse(EventType.MouseUp,0));

            Assert.IsTrue(SendMouse(EventType.MouseDown,1));
            Assert.IsTrue(SendMouse(EventType.MouseDrag,1));
            Assert.IsFalse(SendMouse(EventType.MouseMove,0));
            Assert.IsFalse(world.down);
            Assert.AreEqual(2,world.clears);
            Assert.IsFalse(pointer.Held);
            Assert.IsTrue(SendMouse(EventType.MouseDown,1));
            Assert.IsFalse(SendMouse(EventType.MouseUp,1,1));
            Assert.AreEqual(3,world.clears);
            Assert.IsFalse(world.down);
            Assert.IsFalse(world.events.Contains(EventType.MouseUp));

            world.events.Clear();
            Assert.IsTrue(SendMouse(EventType.MouseDown,1));
            Assert.IsTrue(SendMouse(EventType.MouseUp,0));
            pointer.Cancel(world);
            Assert.AreEqual(3,world.clears);
            Assert.IsFalse(world.down);
            CollectionAssert.AreEqual(new[]{EventType.MouseDown,EventType.MouseUp},world.events);
        }

        [Test]
        public void LostGameWaitsForTargetAndReleasesHeldKeys() => WithRoom(a=>
        {
            // 仅以两个未展示窗口代表实例身份，不操作用户 Game 或个人布局。
            var b=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
            try
            {
                var both=new EditorWindow[]{a,b};
                var onlyB=new EditorWindow[]{b};
                Assert.AreSame(a,EmberMakingView.ResolveGame(both,null,a));
                Assert.IsNull(EmberMakingView.ResolveGame(onlyB,a,b));
                Assert.AreSame(a,EmberMakingView.ResolveGame(both,a,b));
                Assert.AreSame(b,EmberMakingView.ResolveGame(onlyB,b,b));
                var c=a.Current;
                var keyEvent=typeof(EmberRoomCanvas).GetMethod("KeyEvent",FLAGS);
                foreach (var code in new[]{KeyCode.Space,KeyCode.H})
                    keyEvent.Invoke(c,new object[]{new Event { type=EventType.KeyDown,keyCode=code }});
                bool Held(string field) => (bool)typeof(EmberRoomCanvas).GetField(field,FLAGS).GetValue(c);
                Assert.IsTrue(Held("_space") && Held("_hold"));
                var plan=c.Edit.Preview(Move());
                c.DetachInput();
                Assert.IsFalse(Held("_space") || Held("_hold"));
                Assert.Catch(()=>c.Edit.Commit(plan));
                UnityEngine.Object.DestroyImmediate(a);
                Assert.IsNull(EmberMakingView.ResolveGame(onlyB,a,b));
            }
            finally { UnityEngine.Object.DestroyImmediate(b); }
        });

        [Test]
        public void CanvasCommitSurvivesImmediateReattach() => WithRoom(window=>
        {
            var c=window.Current;
            c.Propose(Move());
            session.Changed+=_=>EmberWorkbenchSession.Shared.Attach(window);
            c.Confirm();
            Assert.AreNotSame(c,window.Current);
            Assert.AreEqual(1,window.Current.Edit.Cursor);
            Assert.IsNull(window.Current.Preview);
            Assert.Catch(()=>c.Edit.Undo(session.Version));
        });

        [Test]
        public void DisplayRegistrationCanUnregisterAfterRebuild() => WithRoom(window=>
        {
            var prior=window.Current.Display;
            int calls=0,active=0;
            IDisposable Hide()
            {
                calls++;
                active++;
                return new OnRelease(()=>active--);
            }
            var handle=prior.Register("support",Array.Empty<Shape>,_=>new EmberCanvasStyle(),Hide);
            window.Binding.Dispose();
            EmberWorkbenchSession.Shared.Attach(window);
            var live=window.Current.Display;
            Assert.AreEqual(1,live.Entries.Count());
            handle.Dispose();
            handle.Dispose();
            live.SetWhite(true);
            Assert.Zero(calls);
            Assert.IsEmpty(live.Entries);

            var second=live.Register("support",Array.Empty<Shape>,_=>new EmberCanvasStyle(),Hide);
            Assert.AreEqual(1,active);
            window.Binding.Dispose();
            Assert.Zero(active);
            EmberWorkbenchSession.Shared.Attach(window);
            var current=window.Current.Display;
            current.SetWhite(true);
            Assert.AreEqual(1,active);
            second.Dispose();
            Assert.Zero(active);
            Assert.IsEmpty(current.Entries);
            current.SetWhite(false);
            current.SetWhite(true);
            Assert.AreEqual(2,calls);
        });

        [Test]
        public void WindowRebuildKeepsRoomAndRejectsOldWrites()
        {
            var owner=EmberWorkbenchSession.Shared;
            Assert.IsNull(owner.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            var first=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
            EmberLevelWorkbench second=null;
            try
            {
                first.ShowRoom(key,"original","");
                var old=first.Current;
                session.Commit(session.Preview(Move()));
                var scope=old.Scope;
                scope.selection=new[]{"support"};
                scope.dimmed=new[]{"support"};
                old.SetScope(scope);
                old.StartPoint=new Vector2(11,7);
                old.Snap=.25f;
                old.SelectTool(EmberCanvasMode.Measure);
                var expected=old.Scope;
                var command=Move("late");
                var draft=session.MakingStamp();
                var plan=session.PreviewDiscard();
                UnityEngine.Object.DestroyImmediate(first);
                Assert.IsNull(first.Current);
                Assert.Catch(()=>session.Confirm(plan,plan.Digest));
                second=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
                var current=second.Current;
                Assert.NotNull(current);
                Assert.AreEqual(draft,current.Edit.MakingStamp());
                Assert.IsTrue(Codec.Equal(key,current.Key));
                Assert.IsTrue(Codec.Equal(expected,current.Scope));
                Assert.AreEqual(EmberCanvasMode.Measure,current.Mode);
                Assert.AreEqual(.25f,current.Snap);
                Assert.AreEqual(new Vector2(11,7),current.StartPoint);
                Assert.AreEqual(1,current.Edit.HistoryCount);
                Assert.Catch(()=>old.Jump(key,"original"));
                Assert.Catch(()=>current.Edit.Preview(command));
                Assert.Catch(()=>current.Edit.Confirm(plan,plan.Digest));
                current.Edit.Undo(current.Edit.Version);
                Assert.Zero(current.Edit.Cursor);
                current.Edit.Redo(current.Edit.Version);
                Assert.AreEqual(1,current.Edit.Cursor);
                second.Leave();
                Assert.IsNull(owner.Room);
                Assert.Catch(()=>current.Edit.Snapshot());
            }
            finally
            {
                if (first) UnityEngine.Object.DestroyImmediate(first);
                if (second) UnityEngine.Object.DestroyImmediate(second);
                owner.Close();
            }
        }

        [Test]
        public void TrialHostSurvivesDetachedWorkbenchWithoutGivingWindowWriteAccess()
        {
            var owner=EmberWorkbenchSession.Shared;
            Assert.IsNull(owner.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.IsFalse(EmberLevelEditSession.Playing);
            var field=typeof(EmberLevelTrialSession).GetField("_state",BindingFlags.Static|BindingFlags.NonPublic);
            var window=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
            try
            {
                window.ShowRoom(key,"original","");
                var canvas=window.Current;
                var previous=window.Binding;
                var generation=session.Generation;
                // 只模拟 Trial.Active 的同步主机边界，不加载场景、不签发实际制作写租约。
                var state=Activator.CreateInstance(field.FieldType,true);
                field.SetValue(null,state);
                owner.Detach(window);
                Assert.IsNull(window.Current);
                Assert.Catch(()=>canvas.Edit.Snapshot());
                using (new EmberLevelEditSession.HostScope(session))
                {
                    Assert.AreSame(session,canvas.Edit);
                    Assert.Catch(()=>canvas.Edit.Preview(Move()));
                }
                owner.Attach(window);
                previous.Dispose();
                Assert.IsFalse(previous.Active);
                Assert.IsTrue(window.Binding.Active);
                Assert.IsNull(window.Current);
                Assert.AreSame(canvas,owner.Room);
                Assert.AreSame(state,field.GetValue(null));
                Assert.AreSame(generation,session.Generation);
                Assert.Zero(session.Cursor);
                field.SetValue(null,null);
                owner.Tick();
                Assert.NotNull(window.Current);
                Assert.Catch(()=>session.Preview(Move()));
            }
            finally
            {
                field.SetValue(null,null);
                UnityEngine.Object.DestroyImmediate(window);
                owner.Close();
            }
        }

        [Test]
        public void ReattachDoesNotRenewRevokedProvider()
        {
            var owner=EmberWorkbenchSession.Shared;
            Assert.IsNull(owner.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            var window=ScriptableObject.CreateInstance<EmberLevelWorkbench>();
            try
            {
                window.ShowRoom(key,"original","");
                var command=Move();
                var plan=session.Preview(command);
                owner.Detach(window);
                enabled=false;
                owner.Attach(window);
                Assert.IsNull(window.Current);
                enabled=true;
                Assert.IsNull(window.Current);
                Assert.Catch(()=>session.Commit(plan));
                Assert.Zero(session.Cursor);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(window);
                owner.Close();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SceneStrokeRejectsNavigationAndSubmitsOnce(bool rectangle) => WithRoom(window=>
        {
            var field=typeof(EmberLevelWorkbench).GetField("_stroke",FLAGS);
            int submits=0;
            var end=new Vector3Int(5,3,0);
            List<Vector3Int> Begin()
            {
                var preview=Activator.CreateInstance(field.FieldType,true);
                field.FieldType.GetField("rectangle",FLAGS).SetValue(preview,rectangle);
                var cells=(List<Vector3Int>)field.FieldType.GetField("cells",FLAGS).GetValue(preview);
                cells.Add(Vector3Int.zero);
                field.SetValue(window,preview);
                return cells;
            }
            bool Step(EventType type,bool alt=false,int capture=0,int button=0) =>
                window.ContinueStroke(null,type,alt,button,capture,end,p=>
                {
                    Assert.AreEqual(end,p);
                    submits++;
                });

            var abandoned=Begin();
            Assert.IsFalse(Step(EventType.MouseLeaveWindow));
            Assert.IsNull(field.GetValue(window));
            Assert.IsFalse(Step(EventType.MouseDown,true));
            Assert.IsFalse(Step(EventType.MouseDrag,true));
            Assert.IsFalse(Step(EventType.MouseUp));
            Assert.AreEqual(1,abandoned.Count);

            Begin();
            Assert.IsFalse(Step(EventType.MouseDown,true));
            Assert.IsFalse(Step(EventType.MouseUp));
            Begin();
            Assert.IsFalse(Step(EventType.MouseDrag,true));
            Assert.IsFalse(Step(EventType.MouseUp));
            Begin();
            Assert.IsFalse(Step(EventType.MouseDown,button:1));
            Assert.IsFalse(Step(EventType.MouseUp));
            Begin();
            Assert.IsFalse(Step(EventType.MouseDrag,capture:77));
            Assert.IsFalse(Step(EventType.MouseUp));
            Begin();
            Assert.IsFalse(Step(EventType.Ignore));
            Assert.IsFalse(Step(EventType.MouseUp));
            Assert.Zero(submits);

            var normal=Begin();
            Assert.IsTrue(Step(EventType.MouseDrag));
            Assert.AreEqual(rectangle?1:2,normal.Count);
            Assert.IsTrue(Step(EventType.MouseUp));
            Assert.IsFalse(Step(EventType.MouseUp));
            Assert.IsNull(field.GetValue(window));
            Assert.AreEqual(1,submits);
        });

        [Test]
        public void RoomSwitchDropsScenePreviewWithoutTouchingUndo() => WithRoom(window=>
        {
            // 不创建真实全局撤销记录。模拟漏收 MouseUp 后切房，再让迟到的提交抵达。
            var type=typeof(EmberLevelWorkbench);
            var field=type.GetField("_stroke",FLAGS);
            var preview=Activator.CreateInstance(field.FieldType,true);
            ((List<Vector3Int>)field.FieldType.GetField("cells",FLAGS).GetValue(preview)).Add(Vector3Int.one);
            field.SetValue(window,preview);
            int before=Undo.GetCurrentGroup();
            window.ShowRoom(key,"slot-1","");
            Assert.IsNull(field.GetValue(window));
            type.GetMethod("CommitStroke",FLAGS).Invoke(window,new object[]{Vector3Int.one});
            Assert.AreEqual(before,Undo.GetCurrentGroup());
            Assert.AreEqual("slot-1",window.Current.Edit.Slot);
            Assert.Zero(window.Current.Edit.Cursor);
        });

        [Test]
        public void ThreeNativePanelsShareGraphSelectionPropertiesAndHistory()
        {
            Assert.IsNull(EmberWorkbenchSession.Shared.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            using var graphScope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.RoomGraph);
            Assert.IsTrue(EmberRoomGraphService.Available);
            alternate=session.Key;
            alternate.roomId="room-b";
            alternate.placementId="slot-2";
            alternate.definitionGuid="second";
            alternate.contentGuidOrPath="Assets/"+Id+"/B/Content.unity";
            var graphDrawn=false;
            var inspected=false;
            _extensions=new[]{new EmberWorkbenchExtension
            {
                id="test.graph",title="试验图",panel=EmberPanel.Graph,
                draw=(c,r)=>
                {
                    graphDrawn=true;
                    if (GUI.Button(new Rect(r.x+5,r.y+45,120,30),"切换房间"))
                    {
                        c.Jump(Codec.Equal(c.Key,key)?alternate:key,"original");
                        GUIUtility.ExitGUI();
                    }
                    if (GUI.Button(new Rect(r.x+5,r.y+5,120,30),"切换槽"))
                    {
                        c.Jump(key,c.Edit.Slot=="original"?"slot-1":"original");
                        GUIUtility.ExitGUI();
                    }
                },
                inspector=c=>{ inspected=true; GUILayout.Label(c.Edit.Slot); }
            }};
            EmberLevelWorkbench room=null,world=null,tools=null;
            try
            {
                _window=room=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Room);
                _window.position=new Rect(20,80,720,520);
                _window.ShowRoom(key,"original","");
                world=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.World);
                world.position=new Rect(750,80,500,300);
                tools=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Tools);
                tools.position=new Rect(750,390,500,320);
                Assert.AreSame(tools,EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Tools));
                Paint();
                var viewport=Canvas.Viewport;
                Assert.Greater(viewport.width,500);
                _window=world;
                world.Focus();
                Paint();
                Assert.IsTrue(graphDrawn && inspected);
                Click(40,45);
                Assert.AreEqual("slot-1",tools.Current.Edit.Slot);
                Click(40,45);
                Assert.AreSame(session,room.Current.Edit);
                _window=room;
                room.Focus();
                Paint();
                MovePoint(14.5f,4.5f,14.5f,4.5f);
                CollectionAssert.Contains(tools.Current.Scope.selection,"body",Canvas.Status);
                tools.Focus();
                _window=tools;
                Paint();
                Assert.AreEqual(viewport,Canvas.Viewport);
                Canvas.BeginNumber(false);
                Canvas.PreviewNumber(new Vector2(9,4));
                Assert.NotNull(room.Current.Preview);
                Canvas.Confirm();
                Assert.AreEqual(9,world.Current.Edit.Snapshot().Get("support").anchor.x);
                Paint();
                Click(25,12);
                Assert.Zero(room.Current.Edit.Cursor);
                var old=world.Binding;
                world.Close();
                Assert.IsNull(old.Current);
                world=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.World);
                Assert.AreSame(room.Current,world.Current);
                tools.Focus();
                Paint();
                Click(82,12);
                Assert.AreEqual(1,world.Current.Edit.Cursor);
                Assert.AreEqual(9,room.Current.Edit.Snapshot().Get("support").anchor.x);

                var a=room.Current;
                var editA=a.Edit;
                var stamp=editA.MakingStamp();
                var pending=editA.PreviewDiscard();
                _window=world;
                world.Focus();
                Paint();
                Click(40,85);
                var b=tools.Current;
                Assert.AreSame(b,room.Current);
                Assert.AreSame(b,world.Current);
                Assert.IsTrue(Codec.Equal(alternate,b.Key));
                Assert.AreEqual(editA.Slot,b.Edit.Slot);
                Assert.Zero(b.Edit.HistoryCount);
                Assert.IsEmpty(b.Scope.selection);
                Assert.AreEqual(10,b.Edit.Snapshot().Get("support").anchor.x);
                Assert.Catch(()=>a.Jump(key,"original"));
                Assert.Catch(()=>editA.Confirm(pending,pending.Digest));
                b.SelectTool(EmberCanvasMode.Measure);
                Assert.AreEqual(EmberCanvasMode.Measure,room.Current.Mode);
                Click(40,85);
                Assert.IsTrue(Codec.Equal(key,tools.Current.Key));
                Assert.AreEqual(EmberCanvasMode.Move,tools.Current.Mode);
                Assert.AreEqual(stamp,room.Current.Edit.MakingStamp());
                Assert.Catch(()=>editA.Confirm(pending,pending.Digest));
                Assert.Catch(()=>b.Jump(alternate,"original"));
                tools.Current.History(false);
                Assert.Zero(room.Current.Edit.Cursor);
                Click(40,85);
                Assert.IsTrue(Codec.Equal(alternate,room.Current.Key));
                Assert.AreEqual(EmberCanvasMode.Measure,tools.Current.Mode);
                Assert.Zero(world.Current.Edit.HistoryCount);
                Click(40,85);
                tools.Current.History(true);
                Assert.AreEqual(1,room.Current.Edit.Cursor);
                Assert.AreEqual(9,world.Current.Edit.Snapshot().Get("support").anchor.x);
                enabled=false;
                Assert.IsNull(room.Current);
                Assert.IsNull(world.Current);
                Assert.IsNull(tools.Current);
                EmberWorkbenchSession.Shared.Tick();
                enabled=true;
                Assert.IsNull(tools.Current);
            }
            finally
            {
                _extensions=Array.Empty<EmberWorkbenchExtension>();
                enabled=true;
                _window=null;
                EmberWorkbenchSession.Shared.Close();
                foreach (var panel in new[]{room,world,tools}) if (panel) panel.Close();
            }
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
        public void PortVisibleOverSolidWall()
        {
            var wall=new Shape {id="wall",ownerId="support",paths=new[]{Box(Vector2.zero,2,12)}};
            var port=new EmberCanvasPort {id="left",label="Left/2",start=new Vector2(1,7),end=new Vector2(1,3),direction=Vector2.left};
            _frame=new EmberCanvasFrame {ports=new[]{port}};
            try
            {
                OpenWindow();
                using var lease=Canvas.Display.Register("support",()=>new[]{wall},_=>new EmberCanvasStyle {role=EmberCanvasRole.Solid});
                Canvas.Guides=EmberGuides.Ports;
                float Green()
                {
                    float peak=0;
                    Capture("port",texture=>
                    {
                        // GrabPixels 从客户区起算，只有 SendEvent 需要补宿主标题栏高度。
                        var point=Canvas.ToScreen(new Vector2(1,4))*EditorGUIUtility.pixelsPerPoint;
                        for (int dx=-2;dx<=2;dx++)
                            peak=Mathf.Max(peak,texture.GetPixel((int)point.x+dx,texture.height-1-(int)point.y).g);
                    });
                    return peak;
                }
                var visible=Green();
                Canvas.HideGuides=true;
                var hidden=Green();
                TestContext.WriteLine($"port green {visible} hidden {hidden}");
                Assert.Greater(visible,hidden+.2f);
            }
            finally { _frame=null; }
        }

        [Test]
        public void MeasureNearHorizontalOnly()
        {
            OpenWindow();
            var path=Box(new Vector2(16,8),4,1);
            path.points[3].y=8.99997f;
            var h=new Shape {id="landing",ownerId="spring",paths=new[]{path}};
            using var lease=Canvas.Display.Register("spring",()=>new[]{h},_=>new EmberCanvasStyle {role=EmberCanvasRole.Solid});
            Canvas.SelectTool(EmberCanvasMode.Measure);
            void Measure()
            {
                MovePoint(15,5,15,5);
                MovePoint(16,9,16,9);
                Paint();
                TestContext.WriteLine(Canvas.Measurement);
            }
            Measure();
            StringAssert.Contains("净距 1 ",Canvas.Measurement);
            StringAssert.Contains("+4",Canvas.Measurement);
            Assert.AreEqual(8.99997f,path.points[3].y);
            path.points[3].y=8.75f;
            Measure();
            StringAssert.DoesNotContain("净距 1 ",Canvas.Measurement);
        }

        [Test]
        public void ScopeImmediatelyRemovesIneligibleSelection() => WithRoom(window=>
        {
            var canvas=window.Current;
            var s=canvas.Scope;
            s.selection=new[]{"body","grass"};
            canvas.SetScope(s);
            CollectionAssert.AreEqual(s.selection,canvas.Scope.selection);
            s.solo="grass";
            canvas.SetScope(s);
            CollectionAssert.AreEqual(new[]{"grass"},canvas.Scope.selection);
            s=canvas.Scope;
            s.solo="";
            s.dimmed=new[]{"grass"};
            canvas.SetScope(s);
            CollectionAssert.AreEqual(new[]{"grass"},canvas.Scope.selection);
            Lock(12,5,"grass");
            canvas.SetScope(s);
            Assert.IsEmpty(canvas.Scope.selection);
            protection=new Protection {members=new[]{"body"}};
            s.selection=new[]{"body","grass"};
            s.layers=new[]{"grass"};
            session.SetScope(s);
            Assert.IsEmpty(session.CurrentScope.selection);
            protection=new Protection();
            s.layers=Array.Empty<string>();
            s.hidden=new[]{"body"};
            canvas.SetScope(s);
            CollectionAssert.AreEqual(new[]{"grass"},canvas.Scope.selection);
            s.hidden=Array.Empty<string>();
            s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Custom;
            s.selectedLayers=new[]{"body"};
            canvas.SetScope(s);
            CollectionAssert.AreEqual(new[]{"body"},canvas.Scope.selection);
            protection.reason="只读";
            canvas.SetScope(s);
            Assert.IsEmpty(canvas.Scope.selection);
            Assert.Zero(session.Cursor);
        });

        [Test]
        public void CancelOnlyRemovesPreviewSummary()
        {
            session.Dispose();
            initial.Get("support").size=new Vector2(7,1);
            ResetSource(initial);
            session=Open("original");
            WithRoom(window=>
            {
                var canvas=window.Current;
                canvas.Propose(Move());
                StringAssert.Contains("4 项 · 写入 19 格",canvas.Status);
                canvas.Cancel();
                Assert.IsNull(canvas.Preview);
                StringAssert.DoesNotContain("写入",canvas.Status);
                canvas.Propose(Move());
                var s=canvas.Scope;
                s.linked=false;
                canvas.SetScope(s);
                StringAssert.DoesNotContain("写入",canvas.Status);
                Assert.Catch(canvas.Confirm);
                Assert.AreEqual(3,session.Version);
                Assert.Zero(session.Cursor);
                Assert.Zero(session.HistoryCount);
                s.linked=true;
                canvas.SetScope(s);
                canvas.Propose(Move());
                canvas.Status="新错误";
                canvas.Cancel();
                Assert.AreEqual("新错误",canvas.Status);
                canvas.Propose(Move());
                canvas.Confirm();
                canvas.Cancel();
                StringAssert.Contains("已完成",canvas.Status);
            });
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
                Key(KeyCode.B,false,EventType.KeyUp);
                Assert.IsTrue(a.White);
                Capture("white");
                Key(KeyCode.H);
                Capture("overlay");
                Key(KeyCode.H,false,EventType.KeyUp);
                Key(KeyCode.B);
                Key(KeyCode.B,false,EventType.KeyUp);
                Assert.IsFalse(a.White);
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
