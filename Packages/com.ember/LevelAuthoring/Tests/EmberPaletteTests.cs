using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using Ember.LevelAuthoring.PaletteExample;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberPaletteTests
    {
        private EmberExtensionTestScope _scope;
        private EmberWorkbenchSample _source;
        private EmberLevelRoomWindow _room;
        private EmberLevelToolsWindow _tools;
        private EmberPaletteExample _example;
        private string _path;
        private readonly Rect _area=new(30,40,600,420);
        private EmberWorkbenchSession Host => EmberWorkbenchSession.Shared;
        private EmberRoomCanvas Canvas => Host.Room;
        private EmberWorkspaceContext View => Host.Context(_room,_area,_area,EmberRoomCanvas.Projection(_area,Canvas.Scope),true);

        [SetUp]
        public void Open()
        {
            Assert.IsNull(Host.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.IsFalse(EmberLevelEditSession.Playing);
            _scope=EmberExtensionTestScope.LevelSample();
            _source=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(_source,"",()=>true);
            _room=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            _tools=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
            _room.ShowRoom(_source.Rooms.First().key,"palette","");
            _example=new EmberPaletteExample(_source);
            var path=EmberLevelDraftStore.DraftPath(Canvas.Key,"palette");
            Assert.False(File.Exists(path));
            _path=path;
            var scope=Canvas.Scope;
            scope.pan=new Vector2(14,6);
            scope.zoom=24;
            Canvas.SetScope(scope);
            EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Single,"结构",true,null);
        }

        [TearDown]
        public void Close()
        {
            if (_scope==null) return;
            _example?.Dispose();
            if (_tools) UnityEngine.Object.DestroyImmediate(_tools);
            if (_room) UnityEngine.Object.DestroyImmediate(_room);
            Host.Close();
            _source?.Dispose();
            _scope.Dispose();
            _scope=null;
            if (_path!=null && !File.Exists(Codec.Root+"/pending.json") && File.Exists(_path)) File.Delete(_path);
            _path=null;
        }

        [Test]
        public void FourPaneEntryReusesCurrentRoomAndNeverCreatesLegacy()
        {
            var games=EmberMakingView.Games();
            var current=Canvas;
            try
            {
                Assert.AreSame(_room,EmberLevelWorkbench.OpenFourPane());
                Assert.AreSame(_room,EmberLevelWorkbench.OpenFourPane());
                Assert.AreSame(current,_room.Current);
                Assert.AreSame(current,_tools.Current);
                Assert.AreEqual(3,EmberLevelWorkbench.ExistingPanels().Length);
                Assert.AreEqual(3,Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Length);
                Assert.IsNotEmpty(EmberMakingView.Games());
            }
            finally
            {
                foreach (var world in Resources.FindObjectsOfTypeAll<EmberLevelWorldWindow>()) world.Close();
                if (games.Length==0)
                    foreach (var game in EmberMakingView.Games()) game.Close();
            }
        }

        private EmberWorkbenchSession.Transfer Issue(string key="block") =>
            EmberWorkbenchSession.Issue(Canvas,_tools,Host.Context(_tools),View,EmberWorkspace.For(_source).Single(),key);

        [TestCase("block","结构")]
        [TestCase("switch","区域")]
        public void HoverDropHistory(string key,string layer)
        {
            EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Single,layer,true,null);
            var d=Issue(key);
            var mouse=_area.center+new Vector2(54,-78);
            var before=Canvas.Edit.Snapshot();
            var stale=Issue(key);
            Assert.IsNull(Host.Place(d,View,mouse,false));
            Assert.Less(Vector2.Distance(new Vector2(16.25f,9.25f),d.Point.Local),.00001f);
            Assert.AreEqual(new Vector2(16,9),d.Point.Snapped);
            Assert.IsFalse(File.Exists(_path));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.IsNull(Canvas.Preview);
            Assert.IsNull(Host.Place(d,View,mouse,true));
            Assert.IsNotNull(Host.Place(d,View,mouse,true));
            Assert.IsNotNull(Host.Place(stale,View,mouse,true));
            Assert.AreEqual(1,Canvas.Edit.HistoryCount);
            Assert.AreEqual(1,Canvas.Edit.Cursor);
            var placed=Canvas.Edit.Snapshot();
            Assert.AreEqual(before.parts.Length+1,placed.parts.Length);
            Assert.AreEqual(d.Point.Snapped,placed.parts.Single(p=>p.id.StartsWith(key)).anchor);
            Canvas.History(false);
            Assert.True(Codec.Equal(before,Canvas.Edit.Snapshot()));
            Canvas.History(true);
            Assert.True(Codec.Equal(placed,Canvas.Edit.Snapshot()));
        }

        [TestCase(EventType.DragExited)]
        [TestCase(EventType.KeyDown)]
        [TestCase(EventType.MouseUp)]
        public void CancelBeforeDrop(EventType type)
        {
            var d=Issue();
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            Host.Track(d);
            Host.DragLifecycle(_room,new Event {type=type,keyCode=KeyCode.Escape});
            Assert.True(d.Consumed);
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.Null(Canvas.Preview);
            Assert.False(File.Exists(_path));
        }

        [TestCase("room")]
        [TestCase("slot")]
        [TestCase("material")]
        [TestCase("lock")]
        [TestCase("rebind")]
        [TestCase("unregister")]
        [TestCase("outside")]
        [TestCase("placement")]
        [TestCase("request")]
        [TestCase("game")]
        [TestCase("visibility")]
        [TestCase("phase")]
        [TestCase("focus")]
        public void RejectStale(string reason)
        {
            var d=Issue();
            var mouse=_area.center;
            Assert.IsNull(Host.Place(d,View,mouse,false));
            switch (reason)
            {
                case "room": _room.ShowRoom(_source.Rooms.Last().key,"palette",""); break;
                case "slot": _room.ShowRoom(Canvas.Key,"other",""); break;
                case "material": _example.Available=false; break;
                case "lock": EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Lock,"结构",true,null); break;
                case "rebind": Host.Attach(_tools); break;
                case "unregister": _example.Dispose(); break;
                case "outside": mouse=Vector2.zero; break;
                case "placement": Host.Context(_tools); d.Origin.Stamp.Placement="other";
                    break;
                case "request": d.Origin.Stamp.Request="stale"; break;
                case "game": d.Origin.Stamp.GameBinding++; break;
                case "visibility": EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Visible,"结构",false,null); break;
                case "phase": d.Origin.Phase=EmberMakingPhase.Running; break;
                case "focus": d.Live=()=>false; break;
            }
            Assert.NotNull(Host.Place(d,View,mouse,true));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.Null(Canvas.Preview);
            Assert.False(File.Exists(_path));
        }

        private sealed class PaletteProbe : IEmberWorkspacePalette,IEmberWorkspaceDrop
        {
            internal int pointers,cancels,paints;
            internal bool enabled,bound;
            internal bool fail,partialOnly,decline;
            public bool ResetArtVisibility => false;
            public EmberWorkspaceItem Describe(EmberWorkspaceContext context,EmberWorkspaceBlock block) =>
                new("",visible:block is EmberWorkspaceBlock.Pointer or EmberWorkspaceBlock.ToolsBody,replace:!partialOnly);

            public bool Draw(EmberWorkspaceContext context,EmberWorkspaceBlock block,EmberWorkspaceCommands commands)
            {
                if (block==EmberWorkspaceBlock.ToolsBody && fail) throw new InvalidOperationException("draw");
                if (block==EmberWorkspaceBlock.ToolsBody && decline) return false;
                if (block==EmberWorkspaceBlock.ToolsBody && Event.current?.type==EventType.Repaint)
                {
                    paints++;
                    enabled=GUI.enabled;
                    bound=commands.dispatch!=null;
                }
                if (block==EmberWorkspaceBlock.Pointer)
                {
                    pointers++;
                    var doc=context.Snapshot();
                    doc.Get("独立方块").anchor+=Vector2.left;
                    if (commands.Execute(EmberWorkspaceAction.Preview,doc).Accepted)
                        commands.Execute(EmberWorkspaceAction.Commit);
                }
                return true;
            }

            public string Check(EmberWorkspaceContext view,EmberDropPoint point) => null;
            public Document Build(EmberWorkspaceContext view,EmberDropPoint point) => view.Snapshot();
            public void Update(EmberWorkspaceContext view,EmberDropPoint point,EmberDropPhase phase)
            {
                if (phase==EmberDropPhase.Cancel) cancels++;
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator DragKeepsPaletteUntilReleaseOrEscape()
        {
            _example.Dispose();
            var probe=new PaletteProbe();
            using var token=EmberWorkspace.Register(_source,"drag",probe);
            _tools.position=new Rect(100,100,640,480);
            _tools.ShowUtility();
            System.Collections.IEnumerator Paint(bool enabled)
            {
                int before=probe.paints;
                _tools.Repaint();
                for (int i=0;i<20 && before==probe.paints;i++) yield return null;
                Assert.Greater(probe.paints,before);
                Assert.AreEqual(enabled,probe.enabled);
                Assert.AreEqual(enabled,probe.bound);
            }
            yield return Paint(true);
            Canvas.SelectTool(EmberCanvasMode.Move);
            Canvas.SetViewport(_area);
            foreach (var mode in new[]{"single","multiple","resize","escape"})
            {
                var scope=Canvas.Scope;
                scope.selection=mode=="multiple"?new[]{"独立方块","台面"}:new[]{"独立方块"};
                Canvas.SetScope(scope);
                var doc=Canvas.Edit.Snapshot();
                var part=doc.Get("独立方块");
                var start=part.anchor+(mode=="resize"?part.size:Vector2.one);
                Canvas.Down(new Event {mousePosition=Canvas.ToScreen(start)},start);
                Assert.True(Canvas.DraggingCommand,mode);
                yield return Paint(false);
                for (int i=1;i<=2;i++)
                {
                    Canvas.Drag(new Event {type=EventType.MouseDrag},start+Vector2.right*i);
                    Assert.NotNull(Canvas.Preview,mode);
                    Assert.False(Canvas.HasPendingTransaction);
                    Assert.Zero(Canvas.Edit.Cursor);
                    yield return Paint(false);
                }
                if (mode=="escape")
                    Assert.True(Canvas.KeyEvent(new Event {type=EventType.KeyDown,keyCode=KeyCode.Escape}));
                else Canvas.Up(new Event(),start+Vector2.right*2);
                Assert.Null(Canvas.Preview);
                Assert.False(Canvas.IsInteracting);
                yield return Paint(true);
                Assert.AreEqual(mode=="escape"?0:1,Canvas.Edit.Cursor);
                if (mode!="escape")
                {
                    var after=Canvas.Edit.Snapshot();
                    foreach (var id in scope.selection)
                        Assert.AreEqual(Vector2.right*2,mode=="resize"?after.Get(id).size-doc.Get(id).size:
                            after.Get(id).anchor-doc.Get(id).anchor,mode);
                    Canvas.History(false);
                    Assert.AreEqual(part.anchor,Canvas.Edit.Snapshot().Get(part.id).anchor);
                    Canvas.History(true);
                    Assert.AreEqual(after.Get(part.id).size,Canvas.Edit.Snapshot().Get(part.id).size);
                    Canvas.History(false);
                }
            }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator StandalonePreviewAndFieldKeepConfirmation()
        {
            _example.Dispose();
            var probe=new PaletteProbe();
            using var token=EmberWorkspace.Register(_source,"transaction",probe);
            _tools.position=new Rect(100,100,640,480);
            _tools.ShowUtility();
            System.Collections.IEnumerator Check()
            {
                int before=probe.paints;
                _tools.Repaint();
                for (int i=0;i<20 && probe.paints==before;i++) yield return null;
                Assert.Greater(probe.paints,before);
                Assert.True(Canvas.HasPendingTransaction);
                Assert.False(probe.enabled);
                Assert.False(probe.bound);
            }
            yield return null;
            var cmd=Canvas.Begin();
            cmd.kind="replace";
            cmd.candidate=Canvas.Edit.Snapshot();
            cmd.candidate.Get("独立方块").anchor+=Vector2.left;
            Canvas.Propose(cmd);
            yield return Check();
            Canvas.Cancel();
            Canvas.ReviewPlan("审查",Canvas.Edit.Preview(cmd),Canvas.Edit.Snapshot());
            yield return Check();
            Canvas.Cancel();
            var scope=Canvas.Scope;
            scope.selection=new[]{"独立方块"};
            Canvas.SetScope(scope);
            Canvas.BeginNumber(false);
            yield return Check();
            Canvas.Cancel();
            Assert.Zero(Canvas.Edit.Cursor);
        }

        [Test]
        public void SourceExitKeepsLiveTransferAndCancelsLostPayloadOnce()
        {
            _example.Dispose();
            var probe=new PaletteProbe();
            using var token=EmberWorkspace.Register(_source,"transfer",probe);
            var d=Issue();
            bool live=true;
            d.Live=()=>live;
            Host.Track(d);
            Host.DragLifecycle(_tools,new Event {type=EventType.DragExited});
            Host.ObserveDrag(true,_tools);
            Assert.False(d.Consumed);
            Host.ObserveDrag(true,_room);
            Assert.IsNull(Host.Place(d,View,_area.center,false));
            Assert.Zero(probe.cancels);
            live=false;
            Host.ObserveDrag(true,_tools);
            Host.ObserveDrag(true,_tools);
            Assert.True(d.Consumed);
            Assert.AreEqual(1,probe.cancels);
            Assert.NotNull(Host.Place(d,View,_area.center,true));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.Null(Canvas.Preview);
            Assert.False(File.Exists(_path));
        }

        [Test]
        public void PaletteDrawFailureDisablesPointerUntilNewRegistration()
        {
            _example.Dispose();
            var probe=new PaletteProbe();
            using var token=EmberWorkspace.Register(_source,"palette",probe);
            var entry=EmberWorkspace.For(_source).Single();
            bool Pointer() => Host.DrawExtension(_room,View,entry,EmberWorkspaceBlock.Pointer,true);
            Assert.True(Pointer());
            Assert.AreEqual(1,probe.pointers);
            probe.fail=true;
            Assert.False(Host.DrawExtension(_tools,Host.Context(_tools),entry,EmberWorkspaceBlock.ToolsBody,true));
            Assert.AreEqual("Draw.ToolsBody",token.LastFailure.Stage);
            Assert.False(token.Supports<IEmberWorkspacePanel>());
            Assert.False(token.Supports<IEmberWorkspaceDrop>());
            Assert.False(entry.Invoke<IEmberWorkspacePanel>("Describe.Pointer",
                x=>x.Describe(View,EmberWorkspaceBlock.Pointer).Visible));
            Assert.False(Pointer());
            Assert.AreEqual(1,probe.pointers);
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.Null(Canvas.Preview);
            Assert.False(File.Exists(_path));
            token.Dispose();
            probe.fail=false;
            using var replacement=EmberWorkspace.Register(_source,"palette",probe);
            entry=EmberWorkspace.For(_source).Single();
            Assert.True(Pointer());
            Assert.AreEqual(2,probe.pointers);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PaletteOnlyReplaysDisplayAcrossRegistrationTransitions(bool fail)
        {
            _example.Dispose();
            var scope=Canvas.Scope;
            scope.hidden=new[]{"结构"};
            Canvas.SetScope(scope);
            int calls=0;
            Scope game=null;
            void Tick() => Canvas.ChangeTarget(false,false,1,42,_=>
            {
                calls++;
                game=Canvas.WorldScope(true,EmberMakingPhase.Editing);
            },()=>true);
            Tick();
            Assert.True(game.Visible("结构"));
            var probe=new PaletteProbe {fail=fail};
            using var token=EmberWorkspace.Register(_source,"palette",probe);
            Tick();
            Tick();
            Assert.AreEqual(2,calls);
            Assert.False(game.Visible("结构"));
            if (fail)
                Host.DrawExtension(_tools,Host.Context(_tools),EmberWorkspace.For(_source).Single(),EmberWorkspaceBlock.ToolsBody,true);
            else token.Dispose();
            Assert.True(Canvas.NeedsDisplay);
            Tick();
            Tick();
            Assert.True(game.Visible("结构"));
            Assert.AreEqual(3,calls);
            Assert.False(Canvas.Scope.Visible("结构"));
            token.Dispose();
            using var replacement=EmberWorkspace.Register(_source,"palette",new PaletteProbe());
            Tick();
            Assert.False(game.Visible("结构"));
            Assert.AreEqual(4,calls);
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.False(File.Exists(_path));
        }

        [Test]
        public void LegacySoloOverridesHiddenOnlyWhileSoloAndKeepsLocks()
        {
            _example.Dispose();
            var scope=Canvas.Scope;
            scope.hidden=scope.dimmed=scope.layers=new[]{"结构"};
            scope.solo="结构";
            Canvas.SetScope(scope);
            Assert.True(Canvas.Scope.Includes("结构"));
            Assert.True(Canvas.Scope.Visible("结构"));
            Assert.False(Canvas.Scope.Dimmed("结构"));
            Assert.NotNull(EmberObjectPanels.LayerBlock(Canvas.Edit.Snapshot().layers.Single(x=>x.id=="结构"),
                Canvas.Scope,new Protection()));
            scope.solo="";
            Canvas.SetScope(scope);
            Assert.False(Canvas.Scope.Visible("结构"));
            Assert.False(Canvas.Scope.Includes("结构"));
            Assert.True(Canvas.Scope.Dimmed("结构"));
            Assert.False(_tools.Palette(Canvas,_area));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.False(File.Exists(_path));
        }

        [Test]
        public void PartialPanelDoesNotClaimToolsBody()
        {
            _example.Dispose();
            using var token=EmberWorkspace.Register(_source,"partial",new PaletteProbe {partialOnly=true});
            Assert.False(_tools.Palette(Canvas,_area));
            Assert.False(_tools.UsesProjectTools(Canvas));
        }

        private sealed class FailingPalette : IEmberWorkspacePalette
        {
            public bool ResetArtVisibility => false;
            public EmberWorkspaceItem Describe(EmberWorkspaceContext context,EmberWorkspaceBlock block) =>
                throw new InvalidOperationException("palette description failed");
            public bool Draw(EmberWorkspaceContext context,EmberWorkspaceBlock block,EmberWorkspaceCommands commands) =>
                throw new InvalidOperationException("unreachable");
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator FailedAndUnregisteredPaletteKeepProjectRoute()
        {
            _example.Dispose();
            Assert.False(_tools.UsesProjectTools(Canvas));
            using var registration=EmberWorkspace.Register(_source,"broken",new FailingPalette());
            _tools.ShowUtility();
            for (int i=0;i<20 && registration.LastFailure.Stage==null;i++) yield return null;
            Assert.AreEqual("Describe.ToolsBody",registration.LastFailure.Stage);
            Assert.True(_tools.UsesProjectTools(Canvas));
            registration.Dispose();
            Assert.True(_tools.UsesProjectTools(Canvas));
            var probe=new PaletteProbe();
            using var replacement=EmberWorkspace.Register(_source,"broken",probe);
            _tools.Repaint();
            for (int i=0;i<20 && probe.paints==0;i++) yield return null;
            Assert.Positive(probe.paints);
            probe.decline=true;
            _tools.Repaint();
            yield return null;
            Assert.True(_tools.UsesProjectTools(Canvas));
            Assert.Zero(Canvas.Edit.Cursor);
        }

        [Test]
        public void CustomScopeAndDisplayCannotOverrideProtection()
        {
            var scope=Canvas.Scope;
            scope.reason="protected";
            scope.layers=new[]{"结构"};
            Canvas.SetScope(scope);
            Assert.Throws<InvalidOperationException>(()=>
                EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Lock,"结构",false,null));
            scope.reason="";
            Canvas.SetScope(scope);
            var ids=new[]{"区域","图形"};
            EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.Custom,null,true,ids);
            ids[0]="结构";
            Assert.True(Canvas.Scope.Includes("区域"));
            Assert.False(Canvas.Scope.Includes("结构"));
            Assert.AreEqual("区域",Canvas.Scope.active);
            EmberWorkbenchSession.ChangeLayer(Canvas,EmberLayerAction.All,null,true,null);
            Assert.Contains("结构",Canvas.Scope.layers);
            Assert.False(File.Exists(_path));
        }

        [Test]
        public void LayerVisibilityAndArtPreserveLocks()
        {
            void Set(EmberLayerAction action,bool value) =>
                EmberWorkbenchSession.ChangeLayer(Canvas,action,"结构",value,null);
            Set(EmberLayerAction.Visible,false);
            Set(EmberLayerAction.Dim,true);
            Assert.False(Canvas.Scope.Visible("结构"));
            Set(EmberLayerAction.Solo,true);
            Assert.True(Canvas.Scope.Visible("结构"));
            Assert.True(Canvas.Scope.Includes("结构"));
            Assert.False(Canvas.Scope.Dimmed("结构"));
            Set(EmberLayerAction.Lock,true);
            Canvas.SetWhite(true);
            Canvas.SetWhite(false);
            Assert.IsEmpty(Canvas.Scope.hidden);
            Assert.IsEmpty(Canvas.Scope.dimmed);
            Assert.IsTrue(string.IsNullOrEmpty(Canvas.Scope.solo));
            Assert.Contains("结构",Canvas.Scope.layers);
            Assert.Throws<InvalidOperationException>(()=>Set(EmberLayerAction.Activate,true));
            Assert.Zero(Canvas.Edit.Cursor);
            Assert.False(File.Exists(_path));
        }
    }
}
