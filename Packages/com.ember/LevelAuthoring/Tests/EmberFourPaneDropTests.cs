using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberFourPaneDropTests
    {
        #region 内部参数
        private EmberExtensionTestScope _scope;
        private Source _source;
        private EmberLevelRoomWindow _room;
        private EmberLevelToolsWindow _tools;
        private EmberLevelWorldWindow _world;
        private IEmberWorkspaceRegistration _registration;
        private Palette _palette;
        private string _draft,_file;
        private readonly Rect _area=new(30,40,600,420);
        private EmberWorkbenchSession Host => EmberWorkbenchSession.Shared;
        private EmberRoomCanvas Canvas => Host.Room;
        private EmberWorkspaceContext View => Host.Context(_room,_area,_area,EmberRoomCanvas.Projection(_area,Canvas.Scope),true);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private sealed class Source : EmberWorkbenchSample
        {
            internal bool fail;
            internal Source():base("-"+Guid.NewGuid().ToString("N")) { }
            public override Protection GetProtection(RoomKey key) =>
                fail?throw new InvalidDataException("松手时保护来源故障"):base.GetProtection(key);
        }

        private sealed class Palette : IEmberWorkspacePalette,IEmberWorkspaceFragmentDrop
        {
            internal EmberFragment fragment;
            internal int cancellations,builds,rejections,accepted;
            internal string reason;
            internal bool material;
            public bool ResetArtVisibility => false;
            public EmberWorkspaceItem Describe(EmberWorkspaceContext view,EmberWorkspaceBlock block) => new("片段");
            public bool Draw(EmberWorkspaceContext view,EmberWorkspaceBlock block,EmberWorkspaceCommands commands) => false;
            public EmberFragmentDrop ResolveFragment(string key) => material?null:new(fragment);
            public string Check(EmberWorkspaceContext view,EmberDropPoint point) => point.Key==fragment.id?null:"过期";
            public Document Build(EmberWorkspaceContext view,EmberDropPoint point)
            {
                if (!material) throw new InvalidOperationException();
                builds++;
                var doc=view.Snapshot();
                doc.parts=doc.parts.Append(new Part {id="新增支撑",kind="结构",layerId=point.Layer,
                    size=Vector2.one,anchor=point.Snapped,variant="常态"}).ToArray();
                return doc;
            }
            public void Update(EmberWorkspaceContext view,EmberDropPoint point,EmberDropPhase phase)
            {
                if (phase==EmberDropPhase.Cancel) cancellations++;
                if (phase==EmberDropPhase.Accepted) accepted++;
                if (phase==EmberDropPhase.Rejected) { rejections++; reason=point.Reason; }
            }
        }

        private EmberWorkbenchSession.Transfer Issue() =>
            EmberWorkbenchSession.Issue(Canvas,_tools,Host.Context(_tools),View,EmberWorkspace.For(_source).Single(),_palette.fragment.id);

        private void RebindHiddenPanels()
        {
            var panels=new EmberLevelWorkbench[]{_room,_tools,_world};
            var ids=panels.Select(x=>x.GetEntityId()).ToArray();
            var bounds=panels.Select(x=>x.position).ToArray();
            var old=panels.Select(x=>x.Binding).ToArray();
            var field=typeof(EmberLevelWorkbench).GetField("_extensionScope",BindingFlags.NonPublic|BindingFlags.Instance);
            Assert.NotNull(field);
            var stale=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring)+"-old";
            foreach (var panel in panels) field.SetValue(panel,stale);
            foreach (var panel in panels)
            {
                Assert.False(panel.VerifyAccess());
                Assert.False(Host.Attached(panel));
            }
            Assert.True(EmberLevelWorkbench.TryRebindWorkspace(out var reason),reason);
            var restored=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>();
            Assert.AreEqual(panels.Length,restored.Length);
            for (int i=0;i<panels.Length;i++)
            {
                Assert.False(old[i].Active);
                Assert.AreSame(panels[i],restored.Single(x=>x.GetEntityId()==ids[i]));
                Assert.AreEqual(bounds[i],panels[i].position);
                Assert.True(Host.Attached(panels[i]));
                Assert.True(panels[i].VerifyAccess());
            }
        }

        private static void RemoveFixtureFile(string path)
        {
            if (path==null) return;
            if (File.Exists(path)) File.Delete(path);
            var directory=Path.GetDirectoryName(path);
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Open()
        {
            Assert.IsNull(Host.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.False(EmberLevelEditSession.Playing);
            _scope=EmberExtensionTestScope.LevelSample();
            _source=new Source();
            EmberLevelAdapters.Register(_source,"",()=>true);
            _room=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            _tools=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
            _world=ScriptableObject.CreateInstance<EmberLevelWorldWindow>();
            RebindHiddenPanels();
            var origin=_source.Rooms.First();
            _room.ShowRoom(origin.key,origin.slot,"");
            var members=new[]{"底座","标牌"};
            var scope=Canvas.Scope;
            scope.mode=SelectionMode.All;
            scope.linked=true;
            scope.selection=members;
            Canvas.SetScope(scope);
            var f=EmberFragmentLibrary.Save(Canvas.Edit,members,new Vector2(2,2),"两层");
            _file=EmberFragmentLibrary.Root(f.libraryId)+"/"+Codec.Hash(f.id)+"-"+f.revision+".json";
            Assert.Zero(Canvas.Edit.Cursor);
            var target=_source.Rooms.Last();
            _room.ShowRoom(target.key,target.slot,"");
            Assert.AreSame(Canvas,_room.Current);
            Assert.AreSame(Canvas,_tools.Current);
            Assert.AreSame(Canvas,_world.Current);
            _palette=new Palette {fragment=f};
            _registration=EmberWorkspace.Register(_source,"fragments",_palette);
            var draft=EmberLevelDraftStore.DraftPath(Canvas.Key,target.slot);
            Assert.False(File.Exists(draft));
            _draft=draft;
            scope=Canvas.Scope;
            scope.active="结构";
            scope.mode=SelectionMode.All;
            scope.linked=true;
            scope.pan=new Vector2(7.25f,10.25f);
            scope.zoom=16;
            Canvas.SetScope(scope);
        }

        [TearDown]
        public void Close()
        {
            if (_scope==null) return;
            try
            {
                _registration?.Dispose();
                if (_world) UnityEngine.Object.DestroyImmediate(_world);
                if (_tools) UnityEngine.Object.DestroyImmediate(_tools);
                if (_room) UnityEngine.Object.DestroyImmediate(_room);
                Host.Close();
                _source?.Dispose();
            }
            finally
            {
                _scope.Dispose();
                _scope=null;
                if (!File.Exists(Codec.Root+"/pending.json")) RemoveFixtureFile(_draft);
                RemoveFixtureFile(_file);
                _draft=_file=null;
            }
            Assert.IsNull(Host.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
        }

        [Test]
        public void GapKeepsIdentityUntilFocusLoss()
        {
            var d=Issue();
            d.Live=()=>true;
            Host.Track(d);
            Host.DragLifecycle(_tools,new Event {type=EventType.DragExited});
            for (int i=0;i<12;i++) Host.ObserveDrag(true,null);
            Assert.False(d.Consumed);
            Host.ObserveDrag(true,_room);
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            Host.ObserveDrag(false,null);
            Host.ObserveDrag(false,null);
            Assert.AreEqual(1,_palette.cancellations);
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.False(File.Exists(_draft));
        }

        [TestCase("lock")]
        [TestCase("overlap")]
        [TestCase("cancel")]
        [TestCase("unlinked")]
        public void RejectedGroupLeavesNoPartialDraft(string reason)
        {
            if (reason=="lock") EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Lock,"图形",true,null);
            if (reason=="unlinked")
            {
                var scope=Canvas.Scope;
                scope.linked=false;
                Canvas.SetScope(scope);
            }
            var before=Canvas.Edit.Snapshot();
            var d=Issue();
            var mouse=reason=="overlap"?_area.center+new Vector2(-80,128):_area.center;
            if (reason=="cancel")
            {
                Assert.IsNull(Host.Place(d,View,mouse,false));
                Host.Track(d);
                Host.DragLifecycle(_tools,new Event {type=EventType.KeyDown,keyCode=KeyCode.Escape});
                Assert.AreEqual(1,_palette.cancellations);
            }
            else
            {
                Assert.NotNull(Host.Place(d,View,mouse,false));
                Assert.False(d.Point.Allowed);
            }
            Assert.NotNull(Host.Place(d,View,mouse,true));
            Assert.True(Codec.Equal(before,Canvas.Edit.Snapshot()));
            Assert.Null(Canvas.Preview);
            Assert.Zero(Canvas.Edit.HistoryCount);
            Assert.False(File.Exists(_draft));
        }

        [Test]
        public void SameAndMovedHoverRecheckWithoutDraftOrTicket()
        {
            var d=Issue();
            EmberWorkspaceTiming.Sample[] samples;
            EmberWorkspaceTiming.Start();
            try
            {
                Assert.IsNull(Host.Place(d,View,_area.center,false));
                var command=d.Placement;
                Assert.IsNull(Host.Place(d,View,_area.center,false));
                Assert.IsNull(Host.Place(d,View,_area.center+Vector2.left*16,false));
                Assert.AreSame(command,d.Placement);
                Assert.Null(Canvas.Preview);
                Assert.False(File.Exists(_draft));
                EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Lock,"图形",true,null);
                Assert.NotNull(Host.Place(d,View,_area.center+Vector2.left*16,false));
            }
            finally { samples=EmberWorkspaceTiming.Stop(); }
            foreach (var sample in samples.Where(x=>x.stage.StartsWith("Fragment.")))
                TestContext.WriteLine(JsonUtility.ToJson(sample));
            Assert.IsTrue(samples.Any(x=>x.stage=="Fragment.Same"));
            Assert.IsTrue(samples.Count(x=>x.stage=="Fragment.Moved")>=2);
            Assert.IsTrue(samples.Count(x=>x.stage=="Session.CheckPlacement")>=3);
            Assert.IsFalse(samples.Any(x=>x.stage is "History.Record" or "Session.Issue" or "PackDraft"));
            Assert.Zero(Canvas.Edit.HistoryCount);
        }

        [Test]
        public void MaterialChecksWithoutBuildUntilPerform()
        {
            _palette.material=true;
            var d=Issue();
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            Assert.IsNull(Host.Place(d,View,_area.center+Vector2.left*16,false));
            Assert.Zero(_palette.builds);
            Assert.IsNull(Host.Place(d,View,_area.center,true));
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.AreEqual(1,_palette.builds);
            Assert.AreEqual(1,Canvas.Edit.HistoryCount);
            Assert.AreEqual(new Vector2(7,10),Canvas.Edit.Snapshot().Get("新增支撑").anchor);
        }

        [Test]
        public void ThrowingReleaseRejectsOnceAndNextCommandCommits()
        {
            _palette.material=true;
            var d=Issue();
            Host.Track(d);
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            var input=new Event {type=EventType.DragPerform,mousePosition=_area.center};
            _source.fail=true;
            try { Assert.False(Host.TryRelease(d,View,input)); }
            finally { _source.fail=false; }
            Assert.AreEqual(EventType.Used,input.type);
            Assert.True(d.Consumed);
            Host.ObserveDrag(false,null);
            Assert.AreEqual(1,_palette.rejections);
            Assert.AreEqual("松手时保护来源故障",_palette.reason);
            Assert.Zero(_palette.cancellations);
            Assert.Zero(_palette.builds);
            Assert.Zero(Canvas.Edit.HistoryCount);
            Assert.False(File.Exists(_draft));

            // 模拟面板收到延后命令，不借用系统鼠标或要求窗口置前。
            var next=Issue();
            Host.Track(next);
            Assert.IsTrue(Host.TryRelease(next,View,new Event {type=EventType.DragPerform,mousePosition=_area.center}));
            Assert.Zero(_palette.builds);
            var command=new Event {type=EventType.ExecuteCommand,commandName=next.Release};
            Assert.False(Host.DragInput(_room,_area,command));
            next.Dispatching=true;
            Assert.True(Host.DragInput(_room,_area,command));
            Assert.IsTrue(next.Consumed);
            Assert.AreEqual(1,_palette.accepted);
            Assert.AreEqual(1,_palette.builds);
            Assert.AreEqual(1,Canvas.Edit.HistoryCount);
            Assert.AreEqual(1,_palette.rejections);
        }

        [Test]
        public void ReleasedDragLosesFocusBeforeDispatch()
        {
            var d=Issue();
            Host.Track(d);
            d.Release="test";
            d.Live=()=>true;
            Host.ObserveDrag(true,_tools);
            Assert.True(d.Consumed);
            Assert.AreEqual(1,_palette.cancellations);
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.False(File.Exists(_draft));
        }

        [Test]
        public void CrossRoomGroupCommitsOnceAndReplaysWithRemappedReference()
        {
            var before=Canvas.Edit.Snapshot();
            var d=Issue();
            var bytes=File.ReadAllBytes(_file);
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            Assert.Null(Canvas.Preview);
            Assert.False(File.Exists(_draft));
            Assert.IsNull(Host.Place(d,View,_area.center,true));
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.AreEqual(1,Canvas.Edit.HistoryCount);
            var after=Canvas.Edit.Snapshot();
            var group=after.groups.Last();
            Assert.AreEqual(new Vector2(7,10),group.pivot);
            var block=after.Get(group.members[0]);
            var sign=after.Get(group.members[1]);
            Assert.AreEqual(group.pivot,block.anchor);
            Assert.AreEqual(new Vector2(11,12),sign.anchor);
            Assert.AreEqual(block.id,sign.bindings.Single().ownerId);
            Assert.AreNotEqual(block.layerId,sign.layerId);
            Assert.AreEqual(_palette.fragment.id,block.blueprintId);
            Canvas.History(false);
            Assert.True(Codec.Equal(before,Canvas.Edit.Snapshot()));
            Canvas.History(true);
            Assert.True(Codec.Equal(after,Canvas.Edit.Snapshot()));
            CollectionAssert.AreEqual(bytes,File.ReadAllBytes(_file));
        }
        #endregion
    }
}
