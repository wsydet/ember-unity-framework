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
using Trial=Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>显式短测入口。实际 Play 切换由工作台拥有，不能在 TestRunner 的临时场景中启动。</summary>
    public sealed partial class EmberMakingGameTests
    {
        #region 内部参数
        private sealed class Values : EmberLevelEditSample { }
        private sealed partial class Replica : EmberSampleWorld
        {
            internal int stages;
            internal bool busy,fail,wrongRoom,wrongStore;
            public override bool Current(string id,RoomKey key) => !wrongRoom && base.Current(id,key);
            public override IEmberMakingStore Store => wrongStore?null:base.Store;
            public override bool Busy=>busy;
            public override bool Supports(Part p)=>base.Supports(p) || p.kind=="sample" && p.version==1;
            public override void Stage(Document after,Impact impact) { stages++; base.Stage(after,impact); }
            public override void Publish()
            {
                base.Publish();
                if (fail) throw new InvalidOperationException("injected");
            }
        }

        private class Source : EmberWorkbenchSample,IEmberWorkbenchSource,IEmberMakingLocalSlots
        {
            internal readonly Replica replica=new();
            internal Protection protection=new();
            internal bool changed;
            internal int reads;
            internal bool duplicate,revoked,allowLocal;
            EmberRoomEntry[] IEmberWorkbenchSource.Rooms => Rooms.SelectMany(r=>new[]{r,
                new EmberRoomEntry {key=r.key,slot=revoked?"revoked":"test"},
                new EmberRoomEntry {key=r.key,slot=duplicate?"test":revoked?"gone":"second"}}).ToArray();
            bool IEmberMakingLocalSlots.AllowsLocalSlot(RoomKey key,string slot)=>allowLocal && slot=="local";
            private readonly Values _values=new();
            private readonly Document _doc=EmberLevelEditSample.Example();
            internal Source():base("-"+Guid.NewGuid().ToString("N"))
            {
                _values.Resolve(_doc);
            }

            public override EmberObjectCatalog Objects(RoomKey room,string slot)
            {
                var catalog=base.Objects(room,slot);
                var legacy=catalog.legacy;
                catalog.legacy=p=>p.kind=="sample" || legacy(p);
                return catalog;
            }

            internal override EmberSampleWorld CreateWorld()=>replica;
            public override Protection GetProtection(RoomKey key)=>protection;
            public override SourceSnapshot Read(RoomKey key)
            {
                reads++;
                var snapshot=base.Read(key);
                if (key.roomId!="arc")
                {
                    if (changed) snapshot.fingerprint+="changed";
                    return snapshot;
                }
                snapshot.document=_doc.Copy();
                snapshot.initialDraftVersion=3;
                snapshot.revision=7;
                snapshot.fingerprint=Codec.Hash(_doc)+(changed?"changed":"");
                return snapshot;
            }

            public override EmberCanvasFrame Frame(RoomKey key,Document doc)=>key.roomId=="arc"?
                new EmberCanvasFrame {camera=new Rect(6,1,13,8),screens=new[]{new Rect(0,0,12,12),new Rect(12,0,12,12)},
                    protection=new[]{new Rect(0,0,1,12)},ports=new[]{new EmberCanvasPort {label="入口",start=new Vector2(0,4),
                        end=new Vector2(0,7),direction=Vector2.right}}}:base.Frame(key,doc);
            public override IEditRule[] Rules(RoomKey key)=>key.roomId=="arc"?new IEditRule[]{_values}:base.Rules(key);
            public override EmberCanvasStyle Style(RoomKey key,Part p,Shape h)=>key.roomId=="arc"?
                new EmberCanvasStyle {role=h.visual || p.id=="tree"?EmberCanvasRole.Decoration:
                    p.id=="spring"?EmberCanvasRole.Action:EmberCanvasRole.Solid,gameplay=p.id is "support" or "spring",label=p.id}
                :base.Style(key,p,h);
            public override Shape[] Shapes(Document doc,ViewContext view)
            {
                if (doc.parts.All(p=>p.kind!="sample")) return base.Shapes(doc,view);
                var list=_values.Shapes(doc,view).ToList();
                Contour Box(Vector2 a,float width) => new() {points=new[]{a,a+Vector2.right*width,a+new Vector2(width,1),a+Vector2.up}};
                foreach (var p in doc.parts)
                {
                    if (p.id=="support") list.Add(new Shape {id="top",ownerId=p.id,paths=new[]{Box(p.anchor,5)}});
                    foreach (var cell in p.cells)
                        list.Add(new Shape {id=cell.id,cellId=cell.id,ownerId=p.id,visual=true,paths=new[]{Box(cell.position,1)}});
                }
                return list.ToArray();
            }
        }

        private const BindingFlags FLAGS=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        private static EmberMakingGameTests _active;
        private EmberExtensionTestScope _scope;
        private EmberLevelWorkbench _window;
        private EmberRoomCanvas _canvas;
        private EmberLevelEditSession _edit;
        private Source _source;
        private string _dir,_id,_file,_error;
        private IEnumerator _steps;
        private bool _ending,_ordinary,_objectTest;
        private double _deadline;
        private EditorWindow _game;
        private Replica World=>_source.replica;
        private EmberMakingSession Making=>Trial.Making;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Log(string line) => File.AppendAllText(Path.Combine(_dir,"trace.txt"),
            $"frame {Time.frameCount} {Making?.Phase} {line}\n");
        private static object Parent(EditorWindow w)=>typeof(EditorWindow).GetField("m_Parent",FLAGS).GetValue(w);
        private static Type GUIView=>typeof(EditorWindow).Assembly.GetType("UnityEditor.GUIView");
        private static void Paint(EditorWindow w)=>GUIView.GetMethod("RepaintImmediately",FLAGS).Invoke(Parent(w),null);
        private void Capture(EditorWindow window,string name)
        {
            Paint(window);
            int w=(int)(window.position.width*EditorGUIUtility.pixelsPerPoint);
            int h=(int)(window.position.height*EditorGUIUtility.pixelsPerPoint);
            var rt=RenderTexture.GetTemporary(w,h,0);
            var prior=RenderTexture.active;
            var tex=new Texture2D(w,h,TextureFormat.RGB24,false);
            try
            {
                GUIView.GetMethod("GrabPixels",FLAGS).Invoke(Parent(window),new object[]{rt,new Rect(0,0,w,h)});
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
                File.WriteAllBytes(Path.Combine(_dir,name+".png"),tex.EncodeToPNG());
                Log(name+" "+_canvas.Viewport+" "+_canvas.Status);
            }
            finally { RenderTexture.active=prior; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex); }
        }

        private void Send(EventType type,float x,float y,int button=0)
        {
            var view=Parent(_game);
            var border=(RectOffset)view.GetType().GetProperty("borderSize",FLAGS).GetValue(view);
            var point=_canvas.ToScreen(new Vector2(x,y))+new Vector2(border.left,border.top);
            _game.SendEvent(new Event {type=type,mousePosition=point,button=button,delta=Vector2.down*2});
            Log($"{type} target {x} {y}, {point} local {_canvas.Pointer:F4} select {string.Join(",",_canvas.Scope.selection)} preview {_canvas.Preview!=null} cursor {_edit.Cursor} {_canvas.Status}");
        }

        private void Move(float x,float y,float tx,float ty)
        {
            Send(EventType.MouseDown,x,y);
            Send(EventType.MouseDrag,tx,ty);
            Send(EventType.MouseUp,tx,ty);
        }

        private void Hit(bool moved)
        {
            bool old=World.Hit(new Vector2(14.5f,4.5f)),fresh=World.Hit(new Vector2(9.5f,4.5f)),both=World.Hit(new Vector2(11,4.5f));
            Log($"old={old} new={fresh} overlap={both} draft={_edit.Version} cursor={_edit.Cursor} stages={World.stages}");
            Assert.AreEqual(!moved,old);
            Assert.AreEqual(moved,fresh);
            Assert.IsTrue(both);
        }

        private void Reject(TestDelegate action)
        {
            var before=ApplyTransaction.Stamp(_file);
            int cursor=_edit.Cursor;
            var e=Assert.Catch(action);
            Log("exception "+e.Message);
            Assert.AreEqual(before,ApplyTransaction.Stamp(_file));
            Assert.AreEqual(cursor,_edit.Cursor);
            Log("rejected "+e.Message+" cursor="+cursor+" stages="+World.stages);
        }

        private IEnumerator Steps(bool history,bool ordinary)
        {
            _scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.LevelTrial);
            _source=_terrainTest?new TerrainSource():new Source();
            _source.SelectHost(EmberWorkbenchSample.Hosts().First().id);
            EmberLevelAdapters.Register(_source,"",()=>true);
            var key=_source.Rooms[history?1:0].key;
            var first=history?"test":"second";
            var target=history?"second":"test";
            var original=Codec.Hash(_source.Read(key));
            _window=EmberLevelWorkbench.OpenRoom(key,first);
            var other=EmberLevelDraftStore.DraftPath(key,first);
            EmberMakingSession.ResolveSlot(_source,key,"second");
            Assert.Catch(()=>EmberMakingSession.ResolveSlot(_source,key,"local"));
            _source.allowLocal=true;
            EmberMakingSession.ResolveSlot(_source,key,"local");
            _source.duplicate=true;
            Assert.Catch(()=>EmberMakingSession.ResolveSlot(_source,key,"test"));
            _source.duplicate=false;
            _window.Current.Jump(key,target);
            Log("slot "+first+" -> "+target+", duplicate denied, local denied then granted");
            _window.position=new Rect(40,80,1027,560);
            _canvas=_window.Current;
            _edit=_canvas.Edit;
            _file=EmberLevelDraftStore.DraftPath(key,_edit.Slot);
            _canvas.Left=_canvas.Right=false;
            if (_fragmentTest) PrepareFragments();
            var rule=new EmberRoomGeometry(_source,key);
            Command old=null;
            if (history)
            {
                Command Resize(int x)=>rule.Resize(_edit,"custom",new Vector2Int(x,1));
                _edit.Commit(_edit.Preview(Resize(2)));
                _edit.Commit(_edit.Preview(Resize(3)));
                _edit.Undo(_edit.Version);
                old=Resize(4);
            }
            if (history) _canvas.SetWhite(true);
            Paint(_window);
            Capture(_window,"workbench");
            var feet=history?new Vector2(4,4):new Vector2(11,5);
            if (ordinary)
            {
                EditorApplication.isPlaying=true;
                while (!EditorApplication.isPlaying) yield return null;
                yield return null;
                int baseline=_source.reads;
                for (int frame=0;frame<3;frame++)
                {
                    yield return null;
                    Assert.IsNull(Making);
                    Assert.IsNull(Trial.Request);
                    Assert.IsNull(World.Camera);
                }
                OutsideHost(key);
                Assert.AreEqual(baseline,_source.reads);
                Log("ordinary 3 frames extra source reads=0 request=none world=none");
                Reject(()=>Trial.StartMaking(_canvas,feet));
                Reject(()=>_edit.Snapshot());
                Assert.IsFalse(File.Exists(_file));
                EditorApplication.isPlaying=false;
                while (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) yield return null;
                yield break;
            }
            Reject(()=>Trial.StartMaking(_canvas,Vector2.zero));
            Reject(()=>Trial.Start(_source.Discover().Single(),EmberLevelStartMode.Position,feet));
            Trial.StartMaking(_canvas,feet);
            _id=Trial.Request.requestId;
            Log("request="+_id+" slot="+_edit.Slot+" source="+Codec.Hash(_source.Read(key)));
            while (Trial.Active && Making?.Phase!=EmberMakingPhase.Running) yield return null;
            Assert.IsNotNull(Making,Trial.LastError);
            _game=Making.View.Window;
            _game.Focus();
            yield return null;
            Capture(_game,"running");
            var store=(EmberWorkbenchSample.MemoryStore)World.Store;
            Log("store "+store.Identity);
            var forged=Trial.Request;
            forged.requestId="other";
            Assert.IsFalse(Making.Owns(forged));
            Trial.Stop(forged.requestId);
            Trial.Retry(forged.requestId);
            Assert.AreEqual(_id,Trial.Request.requestId);
            Reject(()=>EmberTrialSceneAccess.Capture(Trial.Request,"",(_,_)=>true));
            World.wrongRoom=true;
            Reject(Making.Retry);
            World.wrongRoom=false;
            World.wrongStore=true;
            Reject(Making.Retry);
            World.wrongStore=false;
            _source.changed=true;
            Reject(Making.Retry);
            _source.changed=false;
            if (_fault!=null)
            {
                var steps=Interrupt(key,store);
                while (steps.MoveNext()) yield return null;
                yield break;
            }
            if (history)
            {
                Assert.IsTrue(World.white);
                Capture(_game,"white-enter");
                _game.Focus();
                Click(300,15);
                yield return null;
                Log("element="+_game.rootVisualElement.focusController.focusedElement);
                Log("focus="+Making.View.Focused+" editing="+EditorGUIUtility.editingTextField+" hot="+GUIUtility.hotControl);
                _game.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.RightArrow});
                _game.SendEvent(new Event {type=EventType.KeyUp,keyCode=KeyCode.RightArrow});
                Log("running keys="+World.keys);
                Assert.AreEqual(2,World.keys);
            }
            _source.revoked=true;
            Reject(Making.ToggleEdit);
            _source.revoked=false;
            Assert.IsFalse(File.Exists(other));
            Log(target+" revoked, other absent");
            World.busy=true;
            Reject(Making.ToggleEdit);
            World.busy=false;
            Making.ToggleEdit();
            yield return null;
            Paint(_game);
            yield return null;
            Capture(_game,"editing");
            Assert.IsTrue(Making.View.Focused);
            Assert.IsTrue(_game.rootVisualElement.childCount>0);
            OutsideHost(key);
            if (_fragmentTest)
            {
                var fragments=FragmentEdits();
                while (fragments.MoveNext()) yield return null;
            }
            else if (_terrainTest)
            {
                var terrain=TerrainEdits();
                while (terrain.MoveNext()) yield return null;
            }
            else if (_objectTest)
            {
                var objects=ObjectEdits();
                while (objects.MoveNext()) yield return null;
            }
            else if (history)
            {
                int keys=World.keys;
                _game.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.RightArrow});
                _game.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Space});
                _game.SendEvent(new Event {type=EventType.KeyUp,keyCode=KeyCode.Space});
                Assert.AreEqual(keys,World.keys);
                Log("editing input isolated keys="+World.keys);
                _canvas.SetWhite(false);
                Reject(()=>_edit.Undo(_edit.Version));
                Reject(()=>_edit.Redo(_edit.Version));
                Reject(()=>_edit.Preview(old));
                var replay=new Command(_edit){operationId="replay",kind="replace",candidate=old.candidate};
                Reject(()=>_edit.Preview(replay));
                _canvas.ResizeCandidate=rule.Remember(_edit,"custom",Vector2Int.one);
                Log("remember "+Codec.Json(_canvas.ResizeCandidate));
                Assert.Zero(World.stages);
                var env=new EmberEnvironment(_canvas);
                env.Preview("strength",.8f);
                Assert.IsTrue(_source.Previewing);
                yield return null;
                Capture(_game,"environment");
                _canvas.SetWhite(true);
                Assert.IsFalse(_source.Previewing);
                Assert.IsTrue(_canvas.Display.Entries.Any());
                var sprite=World.Actor.sprite;
                yield return null;
                Capture(_game,"white");
                Assert.AreSame(sprite,World.Actor.sprite);
                Assert.IsTrue(World.Actor.enabled);
                Making.ToggleEdit();
                yield return null;
                Capture(_game,"white-running");
                Assert.IsTrue(World.white);
                Making.Retry();
                yield return null;
                Capture(_game,"white-retry");
                Assert.IsTrue(World.white);
                Assert.AreSame(sprite,World.Actor.sprite);
                Making.ToggleEdit();
                _canvas.SetWhite(false);
                yield return null;
                Capture(_game,"restored");
                Move(11,8,17,12);
                CollectionAssert.Contains(_canvas.Scope.selection,"独立方块");
                Move(14,10,15,10);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Assert.AreEqual(14,_edit.Snapshot().Get("独立方块").anchor.x);
                Move(17,11,18,11);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Assert.AreEqual(4,_edit.Snapshot().Get("独立方块").size.x);
                _canvas.BeginNumber(false);
                _canvas.Right=true;
                _canvas.RightScroll=Vector2.zero;
                yield return null;
                Capture(_game,"number");
                var overlay=UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.IMGUIContainer>(_game.rootVisualElement,"EmberMaking");
                var draw=overlay.onGUIHandler;
                overlay.onGUIHandler=()=>{
                    var ev=Event.current;
                    if (ev.isMouse || ev.isKey) Log("before "+ev+" enabled "+GUI.enabled+" k="+GUIUtility.keyboardControl+" hot="+GUIUtility.hotControl);
                    bool input=ev.isMouse || ev.isKey;
                    draw();
                    if (input) Log("after "+ev+" k="+GUIUtility.keyboardControl+" text="+EditorGUIUtility.editingTextField+" hot="+GUIUtility.hotControl);
                };
                Click(850,178);
                yield return null;
                Log("overlay="+overlay.canGrabFocus+" focused="+_game.rootVisualElement.focusController.focusedElement+" text="+EditorGUIUtility.editingTextField);
                _game.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.A,control=true});
                foreach (char digit in "15")
                    _game.SendEvent(new Event {type=EventType.KeyDown,character=digit});
                Log("typed "+_canvas.Value+" keys="+World.keys+" status="+_canvas.Status);
                Capture(_game,"typed");
                overlay.onGUIHandler=draw;
                Assert.AreEqual(15,_canvas.Value.x);
                Assert.AreEqual(keys,World.keys);
                _canvas.Confirm();
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Assert.AreEqual(15,_edit.Snapshot().Get("独立方块").anchor.x);
                Log("size and number "+Codec.Json(_edit.Snapshot().Get("独立方块")));
                _canvas.History(false);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Making.Retry();
                Log("C1 retry "+store.resets);
            }
            else
            {
                Hit(false);
                var point=new Vector2(15,5);
                Assert.AreEqual(point,_canvas.FromWorld(_canvas.World(point)));
                Assert.Less(Vector2.Distance(point,_canvas.ToLocal(_canvas.ToScreen(point))),.001);
                Log("point "+point+" world "+_canvas.World(point)+" gui "+_canvas.ToScreen(point));
                var scale=_canvas.Scope.zoom;
                Send(EventType.ScrollWheel,15,5);
                Assert.Greater(_canvas.Scope.zoom,scale);
                _canvas.Fit(new Rect(Vector2.zero,_edit.Snapshot().size));
                Send(EventType.MouseDown,15,5);
                Send(EventType.MouseDrag,14,5);
                Assert.NotNull(_canvas.Preview,_canvas.Status);
                var impact=_canvas.Preview.Impact;
                Assert.AreEqual(4,impact.members.Length);
                Assert.IsTrue(impact.reads.Any(a=>a.cell==new Vector2Int(8,3)));
                Assert.IsTrue(impact.reads.Any(a=>a.cell==new Vector2Int(15,5)));
                Assert.IsFalse(File.Exists(_file));
                Assert.Zero(World.stages);
                Hit(false);
                Capture(_game,"preview");
                _game.SendEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Escape});
                Log("escape preview="+(_canvas.Preview!=null)+" focus="+Making.View.Focused);
                Assert.IsNull(_canvas.Preview);
                Send(EventType.MouseUp,14,5);
                Assert.AreEqual(3,_edit.Version);
                Move(15,5,14,5);
                Hit(true);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Hit(true);
                Assert.AreEqual(4,_edit.Version);
                Assert.AreEqual(1,_edit.Cursor);
                var d=_edit.Snapshot();
                Log(Codec.Json(d));
                var cells=d.Get("body").cells;
                Assert.AreEqual(9,d.Get("support").anchor.x);
                CollectionAssert.AreEqual(Enumerable.Range(9,5),cells.Select(c=>c.position.x));
                Assert.AreEqual(17,cells.Single(c=>c.position.x==11 && c.manual=="manual-1").seed);
                Assert.AreEqual(10.25f,d.Get("grass").anchor.x);
                Assert.AreEqual(.125f,d.Get("grass").visualOffset.x);
                Assert.AreEqual(12.5f,d.Get("spring").anchor.x);
                Assert.AreEqual(new Vector2(12,5),_source.Shapes(d,_canvas.View).Single(h=>h.ownerId=="spring").paths[0].points[0]);
                Assert.AreEqual(new Vector2(8,3),d.Get("tree").anchor);
                Capture(_game,"moved");
                _canvas.History(false);
                Hit(false);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Hit(false);
                _canvas.History(true);
                Hit(true);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Hit(true);
                var move=new Command(_edit) {operationId="again",ids=new[]{"support"},to=Vector2.left};
                _source.protection=new Protection {members=new[]{"grass"}};
                Reject(()=>_edit.Preview(move));
                _source.protection=new Protection {cells=new[]{new Address("body",new Vector2Int(8,4))}};
                Reject(()=>_edit.Preview(move));
                _source.protection=new Protection();
                var plan=_edit.Preview(move);
                _source.changed=true;
                Reject(()=>_edit.Commit(plan));
                _source.changed=false;
                var removed=d.Copy();
                removed.parts=removed.parts.Where(p=>p.id!="support").ToArray();
                Reject(()=>_edit.Preview(new Command(_edit){operationId="delete",kind="replace",candidate=removed}));
                Reject(()=>_edit.Commit(_edit.Preview(move)));
                move.to=Vector2.right;
                World.fail=true;
                int stages=World.stages;
                Reject(()=>_edit.Commit(_edit.Preview(move)));
                Assert.AreEqual(stages+1,World.stages);
                World.fail=false;
                Hit(true);
                Assert.NotNull(Making.FailedChange);
                for (int i=0;i<10;i++)
                {
                    int from=i%2==0?14:15;
                    int to=i%2==0?15:14;
                    int cursor=_edit.Cursor;
                    Move(from,5,to,5);
                    Assert.AreEqual(cursor+1,_edit.Cursor);
                    Hit(to==14);
                    yield return null;
                    while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                    Hit(to==14);
                    Trial.Retry(_id);
                    yield return null;
                    Assert.AreEqual(_id,Trial.Request.requestId);
                    Assert.AreEqual(EmberMakingPhase.Running,Making.Phase);
                    Hit(to==14);
                    Log("retry "+(i+1)+" request="+_id+" resets="+store.resets+" actor="+World.Actor.transform.position);
                    Making.ToggleEdit();
                    Reject(()=>_edit.Preview(move));
                }
                _canvas.Save();
                Log("ten committed retries v"+_edit.Version+" cursor="+_edit.Cursor);
                var s=_canvas.Scope;
                s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.Single;
                s.active="grass";
                _canvas.SetScope(s);
                _canvas.SelectTool(EmberCanvasMode.Visual);
                _canvas.Snap=.25f;
                var priorVersion=_edit.Version;
                Move(10.6f,5.6f,10.85f,5.6f);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Assert.AreEqual(priorVersion+1,_edit.Version);
                Assert.AreEqual(.375f,_edit.Snapshot().Get("grass").visualOffset.x);
                Hit(true);
                Log("visual only +.25");
                s=_canvas.Scope;
                s.mode=Ember.LevelAuthoring.Editor.Editing.SelectionMode.All;
                s.linked=true;
                _canvas.SelectTool(EmberCanvasMode.Move);
                _canvas.SetScope(s);
                Move(14,5,15,5);
                yield return null;
                while (Making?.Phase==EmberMakingPhase.Publishing) yield return null;
                Assert.AreEqual(10,_edit.Snapshot().Get("support").anchor.x);
                Assert.AreEqual(.375f,_edit.Snapshot().Get("grass").visualOffset.x);
                Hit(false);
                Capture(_game,"linked");
            }
            Trial.Stop(_id);
            while (Trial.Active) yield return null;
            Assert.IsFalse(store.IsIsolated);
            Assert.IsFalse(_canvas.Display.Entries.Any());
            Assert.IsFalse(EditorApplication.isPlaying);
            Assert.IsNull(Trial.Request);
            Assert.AreSame(_canvas,_window.Current);
            Log("returned "+_edit.MakingStamp()+" store="+store.IsIsolated+" hot="+GUIUtility.hotControl);
            Capture(_window,"returned");
            Assert.IsFalse(_canvas.Status.Contains("不可用"));
            var slot=_edit.Slot;
            long version=_edit.Version;
            _window.Close();
            _edit=EmberLevelEditSession.Open(key,slot);
            Assert.AreEqual(version,_edit.Version);
            Assert.IsFalse(File.Exists(other));
            Assert.AreEqual(original,Codec.Hash(_source.Read(key)));
            Log("reopen "+_edit.MakingStamp()+" other absent, source unchanged");
        }

        private void Tick()
        {
            try
            {
                if (!_ending)
                {
                    if (EditorApplication.timeSinceStartup>_deadline) throw new TimeoutException("Game test");
                    using var host=Making?.Host();
                    if (_steps.MoveNext()) return;
                    _ending=true;
                }
            }
            catch (Exception error)
            {
                _ending=true;
                _error=error+" / "+Trial.LastError;
                Log(_error);
                if (Trial.Making!=null) Trial.Stop(Trial.Making.RequestId);
                if (_ordinary && EditorApplication.isPlaying) EditorApplication.isPlaying=false;
            }
            if (!Trial.Active && !EditorApplication.isPlaying || EditorApplication.timeSinceStartup>_deadline+8) Close();
        }

        private void Close()
        {
            EditorApplication.update-=Tick;
            AssemblyReloadEvents.beforeAssemblyReload-=Close;
            try
            {
                if (_window) _window.Close();
                _edit?.Dispose();
                _source?.Dispose();
                if (_fragmentTest && _source!=null) EmberFragmentTests.Clean(_source.Id);
                if (_file!=null && File.Exists(_file) && !Trial.Active && !File.Exists(Codec.Root+"/pending.json"))
                    File.Delete(_file);
            }
            finally
            {
                _active=null;
                _scope?.Dispose();
                Log((_error==null?"PASS":"FAIL")+" active="+Trial.Active+" play="+EditorApplication.isPlaying+
                    " config="+File.Exists(EmberExtensionProject.ConfigurationPath)+" last="+Trial.LastError);
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void RunObjects(string output)
        {
            Begin(output,true,false);
            _active._objectTest=true;
        }
        public static void Run(string output,bool history) => Begin(output,history,false);
        internal static void Shot(string output,EditorWindow window,EmberRoomCanvas canvas,string name)
        {
            new EmberMakingGameTests {_dir=output,_canvas=canvas}.Capture(window,name);
        }
        public static void Ordinary(string output) => Begin(output,false,true);
        private static void Begin(string output,bool history,bool ordinary)
        {
            ApplyTransaction.CheckPath(output);
            if (_active!=null || Trial.Active || EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() ||
                UnityEngine.SceneManagement.SceneManager.sceneCount!=1 || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty ||
                !EditorSettings.enterPlayModeOptionsEnabled || (EditorSettings.enterPlayModeOptions&EnterPlayModeOptions.DisableDomainReload)==0 ||
                !Path.GetFullPath(output).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar) || Directory.Exists(output))
                throw new InvalidOperationException("请确认独占、干净、禁域和新的测试输出位置");
            Directory.CreateDirectory(output);
            _active=new EmberMakingGameTests {_ordinary=ordinary,_dir=output,_deadline=EditorApplication.timeSinceStartup+35};
            _active._steps=_active.Steps(history,ordinary);
            AssemblyReloadEvents.beforeAssemblyReload+=_active.Close;
            EditorApplication.update+=_active.Tick;
        }

        [Test]
        public void MemoryStoreCannotSurviveDisposal()
        {
            var a=new EmberWorkbenchSample.MemoryStore("a");
            using var b=new EmberWorkbenchSample.MemoryStore("b");
            Assert.AreNotEqual(a.Identity,b.Identity);
            a.resets=4;
            a.Dispose();
            Assert.Zero(a.resets);
            Assert.IsFalse(a.IsIsolated);
            Assert.IsTrue(b.IsIsolated);
        }
        #endregion
    }
}
