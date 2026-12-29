using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Edge = Ember.LevelAuthoring.Editor.EmberRoomGraphConnection;
using Service = Ember.LevelAuthoring.Editor.EmberRoomGraphService;
using Asset = Ember.LevelAuthoring.Tests.EmberRoomGraphTestAsset;

namespace Ember.LevelAuthoring.Tests
{
    public sealed class EmberRoomPanelTests
    {
        #region 内部参数
        private sealed class Sample : EmberWorkbenchSample, IEmberEnvironmentSource
        {
            internal EmberGraphPanel panel;
            internal bool allowPreset=true;
            internal string externalRevision;
            internal int presetWrites;
            bool IEmberEnvironmentSource.CanEditPreset(string id) => allowPreset && CanEditPreset(id);
            EmberEnvironmentPreset IEmberEnvironmentSource.ReadPreset(string id)
            {
                var value=ReadPreset(id);
                if (value!=null && externalRevision!=null) value.revision=externalRevision;
                return value;
            }
            void IEmberEnvironmentSource.ReplacePreset(EmberEnvironmentPreset expected,EmberEnvironmentParameter[] values)
            {
                presetWrites++;
                ReplacePreset(expected,values);
            }
            internal Sample(string suffix):base(suffix) { }
            public override EmberWorkbenchExtension[] Extensions(RoomKey key) => panel==null?base.Extensions(key)
                :base.Extensions(key).Append(panel.Extension).ToArray();
        }

        private sealed class Adapter : IEmberGraphCandidates
        {
            internal Asset graph,left,right;
            internal Sample sample;
            internal int writes;
            internal string fault="";
            internal string revision="r1";
            public string Id=>sample.Id;
            public bool CanRead(Object target) => target==graph;
            public IEnumerable<Object> Targets(Object target) => new Object[]{graph,left,right};
            public EmberRoomEntry Room(Object target,string id) => sample.Rooms.Single(r=>r.key.roomId==id);

            private static Edge Link(string from,string to) => new(from,"out",to,"in");
            private static Asset.Link Data(string from,string to) => new() {from=from,to=to};
            public EmberRoomGraphSnapshot Read(Object target) =>
                new(graph.rooms.Select(r=>new EmberRoomGraphNode(r.id,Room(graph,r.id).label,r.graphPosition,new Vector2(146,90),
                    new[]{new EmberRoomGraphPort("in",new Vector2(0,.5f),Vector2.left),
                        new EmberRoomGraphPort("out",new Vector2(1,.5f),Vector2.right)})),
                    graph.links.Select(e=>Link(e.from,e.to)),true);

            public EmberGraphCandidate[] Candidates(Object target,Edge edge,RoomKey key,string slot,Document doc)
            {
                if (graph.links.Length!=1) return Array.Empty<EmberGraphCandidate>();
                return new[]{new EmberGraphCandidate {id="gallery",summary="回廊 → 展厅 → 露台",
                    leftError=fault=="left"?"入口已占用":"",rightError=fault=="right"?"出口已占用":"",
                    externalRevision=revision,expectedBusiness="arc/gallery gallery/deck",
                    after=new EmberRoomGraphSnapshot(Read(target).Nodes,new[]{Link("arc","gallery"),Link("gallery","deck")},true)}};
            }

            public string ReadBusiness(Object target,string id) =>
                string.Join(" ",left.links.Concat(right.links).Select(l=>l.from+"/"+l.to));
            public void WriteCandidate(Object target,string op,Edge edge,EmberGraphCandidate candidate)
            {
                writes++;
                graph.links=new[]{Data("arc","gallery"),Data("gallery","deck")};
                left.links=new[]{graph.links[0]};
                if (fault=="throw") throw new IOException("第二端失败");
                if (fault!="omit") right.links=new[]{graph.links[1]};
            }

            public IEnumerable<EmberLevelDiagnostic> Validate(Object target)
            {
                if (fault=="post") yield return new EmberLevelDiagnostic("pair","后验失败",EmberLevelSeverity.Error);
            }
            public void AddConnection(Object target,Edge edge) => throw new NotSupportedException();
            public void RemoveConnection(Object target,Edge edge) => graph.links=Array.Empty<Asset.Link>();
            public void WriteLayout(Object target,IReadOnlyDictionary<string,Vector2> layout) => throw new NotSupportedException();
        }

        private const BindingFlags FLAGS=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        private EmberLevelWorkbench _window;
        private EmberRoomCanvas Canvas=>_window.Current;
        private EmberExtensionTestScope _extensions;
        private Sample _sample;
        private Adapter _adapter;
        private string _folder;
        private bool _enabled;
        private IDisposable _registration;
        #endregion
        // --------------------------------------------------------
        #region 内部方法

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
                string dir=Path.Combine(Application.temporaryCachePath,"EmberRoomPanelTests");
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


        private void Open(string page="")
        {
            _window=EmberLevelWorkbench.OpenRoom(_sample.Rooms[0].key,"main",page);
            _window.position=new Rect(40,80,1180,760);
            _window.Focus();
            Paint();
            Assert.Greater(Canvas.Viewport.width,100,Canvas.Status);
        }

        private void Bind()
        {
            _registration?.Dispose();
            _registration=Service.Register(_adapter,"",()=>_enabled);
        }

        private void CreateGraph()
        {
            _folder="Assets/__EmberPair"+Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets",Path.GetFileName(_folder));
            Asset Create(string id)
            {
                var asset=ScriptableObject.CreateInstance<Asset>();
                asset.rooms=_sample.Rooms.Select((r,i)=>new Asset.Room {id=r.key.roomId,
                    graphPosition=new Vector2(35+235*i,100+(i==1?170:0)),authoredWorldOrigin=new Vector2(i*10,7)}).ToArray();
                if (id=="graph") asset.links=new[]{new Asset.Link {from="arc",to="deck"}};
                AssetDatabase.CreateAsset(asset,_folder+"/"+id+".asset");
                return asset;
            }
            _enabled=true;
            _adapter=new Adapter {sample=_sample,graph=Create("graph"),left=Create("left"),right=Create("right")};
            Bind();
            _sample.panel=new EmberGraphPanel(_adapter.Id,_adapter.graph);

        }

        private string State()
        {
            var a=_adapter;
            var text=string.Join("\n",a.Targets(a.graph).Select(t=>EditorJsonUtility.ToJson(t)+" "+
                EditorUtility.IsDirty(t)+" "+ApplyTransaction.Stamp(AssetDatabase.GetAssetPath(t))));
            TestContext.WriteLine(a.fault+" writes="+a.writes+" "+text);
            return text;
        }

        private EmberGraphTicket Preview() => Service.PreviewInsertion(_adapter.Id,_adapter.graph,Canvas,
            _adapter.Read(_adapter.graph).Connections.Single(),"gallery");

        private void Resize(int x,int y)
        {
            var c=Canvas;
            var cmd=new EmberRoomGeometry(_sample,c.Key).Resize(c.Edit,"custom",new Vector2Int(x,y));
            c.Propose(cmd);
            c.Confirm();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Begin()
        {
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            _extensions=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.RoomGraph);
            try
            {
                _sample=new Sample("-"+Guid.NewGuid().ToString("N"));
                EmberLevelAdapters.Register(_sample,"",()=>true);
            }
            catch { _extensions.Dispose(); throw; }
        }

        [TearDown]
        public void End()
        {
            try
            {
                // 关闭窗口会保留会话，只释放本用例创建的样例。
                if (_sample!=null && ReferenceEquals(EmberWorkbenchSession.Shared.Room?.Source,_sample))
                    EmberWorkbenchSession.Shared.Close();
                if (_window) _window.Close();
                _registration?.Dispose();
                if (!string.IsNullOrEmpty(_folder) && AssetDatabase.IsValidFolder(_folder)) AssetDatabase.DeleteAsset(_folder);
                _folder=null;
                if (_sample==null) return;
                _sample.Dispose();
                if (File.Exists(Codec.Root+"/pending.json")) return;
                foreach (var e in _sample.Rooms)
                {
                    foreach (string slot in new[]{"main","second"})
                    {
                        var path=EmberLevelDraftStore.DraftPath(e.key,slot);
                        if (File.Exists(path)) File.Delete(path);
                    }
                    string file=_sample.Read(e.key).files.Single().path;
                    if (File.Exists(file)) File.Delete(file);
                    var folder=Path.GetDirectoryName(file);
                    string preset=Path.Combine(folder,"cool.settings");
                    if (File.Exists(preset)) File.Delete(preset);
                    if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
                }
            }
            finally { _extensions?.Dispose(); }
        }

        [Test]
        public void GraphFailureUndoAndReload()
        {
            CreateGraph();
            Open();
            var a=_adapter;
            var before=State();
            Undo.IncrementCurrentGroup();
            var edge=a.Read(a.graph).Connections.Single();
            Service.Disconnect(a.Id,a.graph,edge,Service.Revision(a.Id,a.graph));
            Assert.IsEmpty(a.graph.links);
            Undo.PerformUndo();
            Assert.AreEqual("deck",a.graph.links.Single().to);
            before=State();
            foreach (string error in new[]{"left","right"})
            {
                a.fault=error;
                Assert.Catch(()=>Preview());
                Assert.AreEqual(before,State());
            }
            a.fault="";
            var ticket=Preview();
            Bind();
            Assert.Catch(()=>Service.ConfirmInsertion(ticket));
            ticket=Preview();
            a.revision="r2";
            Assert.Catch(()=>Service.ConfirmInsertion(ticket));
            ticket=Preview();
            _enabled=false;
            Assert.Catch(()=>Service.ConfirmInsertion(ticket));
            _enabled=true;
            ticket=Preview();
            Canvas.Jump(Canvas.Key,"second");
            Assert.Catch(()=>Service.ConfirmInsertion(ticket));
            Assert.AreEqual(0,a.writes);
            Assert.AreEqual(before,State());
            foreach (string error in new[]{"throw","omit","post"})
            {
                a.fault=error;
                ticket=Preview();
                Assert.Catch(()=>Service.ConfirmInsertion(ticket));
                Assert.AreEqual(before,State());
            }
            a.fault="";
            Assert.AreEqual(3,a.writes);
            Service.ConfirmInsertion(Preview());
            State();
            Assert.AreEqual("arc/gallery gallery/deck",a.ReadBusiness(a.graph,"gallery"));
            Assert.AreEqual(2,a.graph.links.Length);
            Undo.PerformUndo();
            Assert.IsEmpty(a.left.links);
            Assert.IsEmpty(a.right.links);
            Assert.AreEqual("deck",a.graph.links.Single().to);
            State();
            Service.ConfirmInsertion(Preview());
            Assert.AreEqual(0,Canvas.Edit.Cursor);
            Asset Reload(Asset asset)
            {
                string path=AssetDatabase.GetAssetPath(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
                Resources.UnloadAsset(asset);
                return AssetDatabase.LoadAssetAtPath<Asset>(path);
            }
            a.graph=Reload(a.graph);
            a.left=Reload(a.left);
            a.right=Reload(a.right);
            State();
            Assert.AreEqual(2,a.graph.links.Length);
            Assert.AreEqual("arc/gallery gallery/deck",a.ReadBusiness(a.graph,"gallery"));
            Assert.IsEmpty(Service.Validate(a.Id,a.graph));
            Assert.AreEqual(new Vector2(20,7),a.graph.rooms.Last().authoredWorldOrigin);
        }

        [Test]
        public void NarrowGraphInspectorTracksRoomWithoutDrawingGraph()
        {
            Assert.IsNull(EmberWorkbenchSession.Shared.Room);
            CreateGraph();
            var room=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Room);
            try
            {
                room.ShowRoom(_sample.Rooms[0].key,"main","");
                room.position=new Rect(40,80,1180,620);
                _window=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.World);
                _window.position=new Rect(60,100,350,480);
                _window.Focus();
                Paint();
                Click(180,14);
                Capture("narrow-arc");
                Assert.AreEqual("arc",_sample.panel.Selected);
                var world=_window;
                _window=room;
                try
                {
                    room.Focus();
                    Paint();
                    Click(459,14);
                    Assert.AreEqual("gallery",Canvas.Key.roomId);
                }
                finally { _window=world; }
                world.Focus();
                Capture("narrow-gallery");
                Assert.AreEqual("gallery",_sample.panel.Selected);
                Click(180,14);
                var point=Host(new Vector2(90,168));
                world.SendEvent(new Event {type=EventType.MouseDown,mousePosition=point,button=0,clickCount=2});
                Capture("narrow-rebound");
                Assert.AreEqual("arc",room.Current.Key.roomId);
                Assert.AreEqual("arc",_sample.panel.Selected);
                Assert.NotNull(Canvas.TrialGraph);
                Assert.Zero(_adapter.writes);
            }
            finally { room.Close(); }
        }

        [Test]
        public void NarrowLibraryFiltersReadOnlyAndProviderLocks()
        {
            Assert.IsNull(EmberWorkbenchSession.Shared.Room);
            using var sample=new EmberObjectCatalogTests.Sample {readOnly=true};
            EmberLevelAdapters.Register(sample,"",()=>true);
            try
            {
                _window=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Tools);
                _window.position=new Rect(60,100,350,480);
                _window.ShowRoom(sample.Rooms[1].key,"test","");
                _window.Focus();
                Paint();
                Click(82,40);
                Click(205,65);
                Assert.AreEqual("对象",Canvas.Library);
                Click(12,157);
                Capture("narrow-filtered");
                Canvas.Status="仅可用";
                Click(24,185);
                Assert.AreEqual("仅可用",Canvas.Status);
                Click(12,157);
                Click(24,185);
                Capture("narrow-readonly");
                Assert.AreEqual("临时只读",Canvas.Status);
                Assert.AreEqual(MessageType.Warning,Canvas.StatusType);
                Assert.IsTrue(string.IsNullOrEmpty(Canvas.Scope.tool));
                sample.locks.layers=new[]{"区域"};
                _window.ShowRoom(sample.Rooms[0].key,"test","");
                Canvas.Library="对象";
                Paint();
                Click(24,185);
                Capture("narrow-provider");
                StringAssert.Contains("已锁定",Canvas.Status);
                Assert.IsTrue(string.IsNullOrEmpty(Canvas.Scope.tool));
                sample.locks.layers=Array.Empty<string>();
                sample.locks.reason="来源只读";
                Click(24,185);
                Assert.AreEqual("来源只读",Canvas.Status);
                sample.locks.reason=null;
                Click(24,185);
                Capture("narrow-unlocked");
                Assert.AreEqual("ember.object.place",Canvas.Scope.tool);
                Assert.AreEqual(MessageType.None,Canvas.StatusType);
                StringAssert.Contains("已选择",Canvas.Status);
                Assert.Zero(Canvas.Edit.Version);
            }
            finally
            {
                if (ReferenceEquals(EmberWorkbenchSession.Shared.Room?.Source,sample))
                    EmberWorkbenchSession.Shared.Close();
            }
        }

        [Test]
        public void LegacyGraphEntryRoutesToWorldAndDoubleClickRebinds()
        {
            Assert.IsNull(EmberWorkbenchSession.Shared.Room);
            EmberLevelWorkbench legacy=null,room=null,world=null,tools=null;
            int Forwarders(EmberLevelEditSession edit)
            {
                var changed=(Delegate)typeof(EmberLevelEditSession).GetField("Changed",FLAGS).GetValue(edit);
                return changed?.GetInvocationList().Count(d=>d.Target is EmberRoomCanvas or EmberWorkbenchSession)??0;
            }
            try
            {
                CreateGraph();
                var page=_sample.panel.Extension.id;
                Open(page);
                legacy=_window;
                Assert.AreEqual(EmberLevelPanelRole.Legacy,legacy.Role);
                Assert.AreEqual("arc",_sample.panel.Selected);
                Assert.AreEqual(page,Canvas.Page);
                Assert.AreEqual(1,Forwarders(Canvas.Edit));
                room=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Room);
                tools=EmberLevelWorkbench.OpenPanel(EmberLevelPanelRole.Tools);
                Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorldWindow>());
                Assert.AreSame(legacy,EmberLevelWorkbench.OpenRoom(_sample.Rooms[0].key,"main",page));
                world=Resources.FindObjectsOfTypeAll<EmberLevelWorldWindow>().Single();
                Paint();
                _window=room;
                Paint();
                Assert.AreEqual("",Canvas.Page);
                var original=Canvas.Edit;
                void EnterGallery()
                {
                    _window=world;
                    world.position=new Rect(60,100,930,540);
                    world.Focus();
                    Paint();
                    var point=Host(new Vector2(320,328));
                    world.SendEvent(new Event {type=EventType.MouseDown,mousePosition=point,button=0,clickCount=2});
                    Paint();
                    Assert.AreEqual("gallery",_sample.panel.Selected,Canvas.Status);
                    Assert.AreEqual("gallery",room.Current.Key.roomId);
                    Assert.AreSame(Canvas,tools.Current);
                    Assert.AreSame(Canvas,legacy.Current);
                    Assert.NotNull(Canvas.TrialGraph);
                    Assert.AreEqual(1,Forwarders(Canvas.Edit));
                }
                EnterGallery();
                var firstGallery=Canvas.Edit;
                world.Close();
                Assert.Zero(Forwarders(original));
                Assert.Zero(Forwarders(firstGallery));
                Assert.AreEqual(1,Forwarders(room.Current.Edit));
                Assert.AreSame(legacy,EmberLevelWorkbench.OpenRoom(_sample.Rooms[0].key,"main",page));
                world=Resources.FindObjectsOfTypeAll<EmberLevelWorldWindow>().Single();
                Assert.AreEqual(1,Forwarders(room.Current.Edit));
                EnterGallery();
                Assert.Zero(_adapter.writes);
            }
            finally
            {
                _window=null;
                EmberWorkbenchSession.Shared.Close();
                foreach (var window in new[]{legacy,room,world,tools}) if (window) window.Close();
            }
        }

        [Test]
        public void WindowGraphAndRoom()
        {
            CreateGraph();
            var page=_sample.panel.Extension.id;
            Open(page);
            var c=Canvas;
            var view=c.Viewport;
            Capture("graph");
            Click(view.x+343,view.y+145);
            Capture("edge");
            Click(1040,152);
            Capture("candidate");
            Assert.IsTrue(_sample.panel.Previewing,c.Status);
            var point=Host(view.position+new Vector2(320,300));
            _window.SendEvent(new Event {type=EventType.MouseDown,mousePosition=point,button=0,clickCount=2});
            Paint();
            Assert.AreEqual("gallery",Canvas.Key.roomId,c.Status);
            Assert.IsFalse(_sample.panel.Previewing);
            var other=Canvas;
            other.Locate(new Vector2(5,4),"底座");
            other.SelectTool(EmberCanvasMode.Move,"block");
            var scope=other.Scope;
            scope.active="结构";
            other.SetScope(scope);
            other.Jump(other.Key,"main",EmberRoomPanels.PAGE);
            Capture("room");
            Click(1102,137);
            Capture("resize");
            Assert.NotNull(other.Preview,other.Status);
            Assert.AreEqual(0,other.Edit.Cursor);
            other.HideGuides=true;
            Capture("hidden");
            other.HideGuides=false;
            other.Confirm();
            other.Jump(c.Key,"main");
            Assert.AreSame(c,Canvas);
            c.Jump(other.Key,"second");
            Assert.AreEqual(0,Canvas.Edit.Cursor);
            Canvas.Jump(other.Key,"main",page);
            Capture("return");
            Assert.AreSame(other,Canvas);
            Assert.IsTrue(Codec.Equal(scope,Canvas.Scope));
            Assert.AreEqual(1,Canvas.Edit.Cursor);
            Assert.AreEqual("gallery",_sample.panel.Selected);
            var path=EmberLevelDraftStore.DraftPath(other.Key,other.Edit.Slot);
            var stamp=ApplyTransaction.Stamp(path);
            Click(1040,152);
            Assert.IsTrue(_sample.panel.Previewing,Canvas.Status);
            Click(1040,220);
            Assert.AreEqual(2,_adapter.graph.links.Length,Canvas.Status);
            Assert.AreEqual(1,_adapter.writes);
            Capture("committedGraph");
            Click(710,14);
            Click(758,14);
            Assert.AreEqual(1,other.Edit.Cursor);
            Assert.AreEqual(stamp,ApplyTransaction.Stamp(path));
            Assert.AreEqual(2,_adapter.graph.links.Length);
            TestContext.WriteLine("former history buttons: room cursor "+other.Edit.Cursor+" draft "+stamp);
            _enabled=false;
            Paint();
            Assert.AreEqual("",Canvas.Page);
            Assert.AreEqual(1,Canvas.Edit.Cursor);
            TestContext.WriteLine(Codec.Json(scope)+" "+Codec.Json(Canvas.Edit.Snapshot()));
        }

        [Test]
        public void ShrinkSaveUndo()
        {
            Open(EmberRoomPanels.PAGE);
            var c=Canvas;
            var start=c.Edit.Snapshot();
            var neighbour=Codec.Hash(_sample.Read(_sample.Rooms[2].key));
            Resize(2,1);
            Assert.AreEqual(64,c.Edit.Snapshot().size.x);
            Assert.IsTrue(Codec.Equal(start.parts,c.Edit.Snapshot().parts));
            Assert.Catch(()=>c.Edit.PreviewApply());
            Assert.AreEqual("露台",c.Frame(c.Edit.Snapshot()).ports.Single().target);
            c.History(false);
            Resize(1,2);
            var tall=c.Edit.Snapshot();
            Assert.AreEqual(28,tall.size.y);
            Assert.AreEqual(start.Get("标牌").anchor.y+14,tall.Get("标牌").anchor.y);
            Assert.AreEqual(new Vector2(32,18),c.Frame(tall).ports.Single().start);
            var move=new Command(c.Edit) {operationId="place",ids=new[]{"独立方块"},to=new Vector2(0,-18)};
            c.Edit.Commit(c.Edit.Preview(move));
            var before=c.Edit.Snapshot();
            Resize(1,1);
            var small=c.Edit.Snapshot();
            var issue=c.Frame(small).issues.Single();
            Assert.AreEqual("独立方块",issue.member);
            c.Locate(issue.point,issue.member);
            c.Save();
            TestContext.WriteLine("before "+Codec.Json(before)+" after "+Codec.Json(small)+" "+issue.message);
            Assert.Catch(()=>c.Edit.PreviewApply());
            _window.Close();
            Open(EmberRoomPanels.PAGE);
            Assert.IsTrue(Codec.Equal(small,Canvas.Edit.Snapshot()));
            Assert.Catch(()=>Canvas.Edit.PreviewApply());
            Canvas.History(false);
            Assert.IsTrue(Codec.Equal(before,Canvas.Edit.Snapshot()));
            Assert.AreEqual(neighbour,Codec.Hash(_sample.Read(_sample.Rooms[2].key)));
        }

        [Test]
        public void PublicEnvironmentLosesAccess()
        {
            Open();
            var c=Canvas;
            Assert.IsNull(c.PanelState.environment);
            using var env=new EmberEnvironment(c);
            var before=Codec.Hash(_sample.ReadPreset("cool"));
            var update=typeof(EmberLevelWorkbench).GetMethod("Update",FLAGS);
            foreach (var reason in new[]{"permission","revision"})
            {
                env.Preview("strength",.8f);
                Assert.IsTrue(_sample.Previewing);
                Capture(reason+"Active");
                if (reason=="permission") _sample.allowPreset=false;
                else _sample.externalRevision="changed";
                update.Invoke(_window,null);
                Assert.AreSame(c,Canvas);
                Assert.IsFalse(env.Active);
                Assert.IsFalse(_sample.Previewing);
                Assert.Catch(env.Confirm);
                Assert.AreEqual(0,_sample.presetWrites);
                Assert.AreEqual(before,Codec.Hash(_sample.ReadPreset("cool")));
                Assert.AreEqual(0,c.Edit.Cursor);
                Capture(reason+"Released");
                TestContext.WriteLine(reason+" active="+env.Active+" writes="+_sample.presetWrites+" "+before);
                _sample.allowPreset=true;
                _sample.externalRevision=null;
            }
        }

        [Test]
        public void SharedEnvironment()
        {
            Open(EmberRoomPanels.PAGE);
            var c=Canvas;
            var env=c.PanelState.environment;
            var rooms=_sample.Rooms;
            EmberEnvironmentView Resolve(int index)
            {
                var key=rooms[index].key;
                var result=EmberEnvironment.Resolve(_sample,key,_sample.Read(key).document);
                TestContext.WriteLine(key.roomId+" "+Codec.Json(result));
                return result;
            }
            var original=Resolve(0);
            Assert.AreEqual(2,original.preset.references.Length);
            Assert.AreEqual("jade",Resolve(1).selected);
            var warm=Resolve(2);
            Assert.AreEqual("amber",warm.effective);
            var missing=c.Edit.Snapshot();
            EmberRoomGeometry.Set(missing,EmberEnvironment.CATEGORY,"missing");
            var fallback=EmberEnvironment.Resolve(_sample,c.Key,missing);
            Assert.IsNotEmpty(fallback.warning);
            Assert.AreEqual("jade",fallback.effective);
            Capture("normal");
            Click(1042,350);
            Assert.IsTrue(env.Active,c.Status);
            Capture("preview");
            Assert.IsTrue(_sample.Previewing);
            Click(1042,392);
            Capture("restored");
            Assert.IsFalse(_sample.Previewing);
            env.Preview("strength",.8f);
            c.Blur();
            Assert.IsFalse(_sample.Previewing);
            env.Preview("strength",.8f);
            c.SetWhite(true);
            Assert.IsFalse(_sample.Previewing);
            c.SetWhite(false);
            env.Preview("strength",.8f);
            Assert.Catch(()=>env.Preview("strength",float.NaN));
            Assert.IsFalse(_sample.Previewing);
            env.Preview("strength",.8f);
            c.Jump(rooms[2].key,"main",EmberRoomPanels.PAGE);
            Assert.IsFalse(_sample.Previewing);
            Capture("alternate");
            Canvas.Jump(c.Key,"main",EmberRoomPanels.PAGE);
            Assert.AreEqual("cool",env.PausedPreset);
            env.Resume();
            Assert.IsTrue(_sample.Previewing);
            Assert.AreEqual(.8f,env.Temporary.parameters.Single().value);
            Capture("resumed");
            env.Select("jade");
            env.Preview("strength",.8f);
            c.Save();
            c.ReviewApply();
            c.Confirm();
            Assert.IsTrue(Codec.Equal(original.preset,Resolve(0).preset));
            env.Preview("strength",.8f);
            env.Confirm();
            Assert.AreEqual(.8f,Resolve(0).preset.parameters[0].value);
            Assert.AreEqual(.8f,Resolve(1).preset.parameters[0].value);
            Assert.IsTrue(Codec.Equal(warm,Resolve(2)));
            env.Restore();
            Assert.AreEqual(.15f,Resolve(0).preset.parameters[0].value);
            env.Preview("strength",.8f);
            var other=rooms[1].key;
            using (var edit=EmberLevelEditSession.Open(other,"main"))
            {
                var doc=edit.Snapshot();
                EmberRoomGeometry.Set(doc,EmberEnvironment.CATEGORY,"amber");
                edit.Commit(edit.Preview(new Command(edit) {operationId="change",kind="replace",candidate=doc}));
                var apply=edit.PreviewApply();
                edit.Confirm(apply,apply.Digest);
            }
            Assert.Catch(env.Confirm);
            Assert.IsFalse(_sample.Previewing);
            Assert.AreEqual(1,Resolve(0).preset.references.Length);
            Assert.AreEqual("amber",Resolve(1).effective);
            c.Jump(other,"main",EmberRoomPanels.PAGE);
            Capture("changed");
            Assert.AreEqual("amber",EmberEnvironment.Resolve(_sample,other,Canvas.Edit.Snapshot()).selected);
        }
        #endregion
    }
}
