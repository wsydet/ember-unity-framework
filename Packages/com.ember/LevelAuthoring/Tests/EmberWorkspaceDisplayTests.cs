using System;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberWorkspaceDisplayTests
    {
        #region 内部方法
        private sealed class Lease : IDisposable
        {
            internal Action release;
            public void Dispose() => release();
        }

        private sealed class Probe : IEmberWorkspaceDisplay,IEmberWorkspaceShortcut
        {
            internal int active;
            internal Action<bool> apply;
            internal bool busy;
            public KeyCode WhiteKey { get; set; }=KeyCode.K;
            public bool Conflicts(KeyCode key) => busy;
            public IDisposable Apply(EmberWorkspaceContext view,bool white)
            {
                apply?.Invoke(white);
                active++;
                return new Lease {release=()=>active--};
            }
        }

        private static void WithRoom(Action<EmberWorkbenchSample,EmberLevelRoomWindow> test)
        {
            var workspace=EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            Assert.IsFalse(EmberLevelEditSession.Playing);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(source,"",()=>true);
            var panel=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
            try
            {
                panel.ShowRoom(source.Rooms.First().key,"original","");
                test(source,panel);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(panel);
                workspace.Close();
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void HeldKeysTextImeAndFocus()
        {
            int toggles=0;
            var keys=new EmberDisplayKey();
            bool Press(bool focused=true,bool text=false,bool ime=false,int hot=0,
                EventModifiers modifiers=0,EventType type=EventType.KeyDown,KeyCode binding=KeyCode.B) =>
                keys.Consume(KeyCode.B,type,modifiers,binding,focused,text,ime,hot,()=>toggles++);
            Assert.IsFalse(Press(text:true));
            Assert.IsFalse(Press(ime:true));
            Assert.IsFalse(Press(hot:5));
            Assert.IsFalse(Press(modifiers:EventModifiers.Command));
            Assert.IsFalse(Press(modifiers:EventModifiers.Shift));
            Assert.IsFalse(Press(binding:KeyCode.K));
            Assert.IsTrue(Press());
            Assert.IsTrue(Press());
            Assert.IsTrue(Press(type:EventType.KeyUp,binding:KeyCode.K));
            Assert.AreEqual(1,toggles);
            Assert.IsTrue(Press());
            Assert.IsFalse(Press(focused:false));
            Assert.IsTrue(Press());
            Assert.AreEqual(3,toggles);
        }

        [Test]
        public void RemapConflictsAndSwitchRoom() => WithRoom((source,panel)=>
        {
            var c=panel.Current;
            var probe=new Probe();
            Assert.AreEqual("美术 B",c.DisplayTitle);
            using var registration=EmberWorkspace.Register(source,"keys",probe);
            Assert.AreEqual("美术 K",c.DisplayTitle);
            probe.busy=true;
            Assert.AreEqual("美术",c.DisplayTitle);
            probe.busy=false;
            probe.WhiteKey=KeyCode.H;
            Assert.AreEqual("美术",c.DisplayTitle);
            probe.WhiteKey=KeyCode.K;
            EmberWorkbenchSession.Shared.SetWorkspaceWhite(c,true);
            Assert.AreEqual(1,probe.active);
            panel.ShowRoom(c.Key,"another","");
            Assert.AreEqual("白盒 K",panel.Current.DisplayTitle);
            Assert.AreEqual(1,probe.active);
            Assert.Catch(()=>c.SetWhite(false));
            EmberWorkbenchSession.Shared.Attach(panel);
            Assert.IsTrue(panel.Current.White);
            Assert.AreEqual(1,probe.active);
            registration.Dispose();
            Assert.Zero(probe.active);
            Assert.AreEqual("白盒 B",panel.Current.DisplayTitle);
            Assert.Zero(panel.Current.Edit.Cursor);
        });

        [Test]
        public void WorldFailureExtensionRollbackAndSelfRemoval() => WithRoom((source,panel)=>
        {
            var c=panel.Current;
            var first=new Probe();
            var second=new Probe();
            long version=c.Edit.Version;
            using var a=EmberWorkspace.Register(source,"a",first);
            using var b=EmberWorkspace.Register(source,"b",second);
            bool game=false;
            int hidden=0;
            using var actor=c.Display.Register("env",Array.Empty<Shape>,_=>new EmberCanvasStyle(),()=>
            {
                hidden++;
                return new Lease {release=()=>hidden--};
            });
            void Change(bool value) => c.ChangeTarget(value,false,1,1,v=>game=v,()=>true);
            Assert.Catch(()=>c.ChangeTarget(true,false,1,1,v=>
            {
                game=v;
                if (v) throw new Exception("game");
            },()=>true));
            Assert.IsFalse(c.White || game);
            Assert.Zero(hidden);
            second.apply=_=>throw new Exception("extension");
            Assert.Catch(()=>Change(true));
            Assert.IsFalse(c.White || game);
            Assert.Zero(hidden);
            Assert.Zero(first.active);
            second.apply=null;
            Change(true);
            second.apply=v=>{ if (!v) throw new Exception("art"); };
            Assert.Catch(()=>Change(false));
            Assert.IsTrue(c.White && game);
            Assert.AreEqual(1,first.active);
            Assert.AreEqual(1,hidden);
            second.apply=null;
            Change(false);
            second.apply=_=>b.Dispose();
            Assert.Catch(()=>Change(true));
            Assert.IsFalse(c.White || game);
            Assert.Zero(second.active);
            Assert.Zero(first.active);
            Assert.Zero(hidden);
            Assert.AreEqual(version,c.Edit.Version);
            Assert.Zero(c.Edit.HistoryCount);
        });

        [TestCase(false)]
        [TestCase(true)]
        public void MidApplyInvalidationReleasesLocalStateAndReplaysSameTarget(bool extension) => WithRoom((source,panel)=>
        {
            var c=panel.Current;
            long version=c.Edit.Version;
            int hidden=0,calls=0;
            bool game=false,current=true;
            using var environment=c.Display.Register("env",Array.Empty<Shape>,_=>new EmberCanvasStyle(),()=>
            {
                hidden++;
                return new Lease {release=()=>hidden--};
            });
            var probe=new Probe {apply=white=>{ if (white) current=false; }};
            using var entry=extension?EmberWorkspace.Register(source,"invalidate",probe):null;
            void Change(bool value) => c.ChangeTarget(value,false,1,1,white=>
            {
                calls++;
                game=white;
                if (white && !extension) current=false;
            },()=>current);
            Change(false);
            Assert.Throws<InvalidOperationException>(()=>Change(true));
            Assert.IsTrue(game);
            Assert.IsFalse(c.White);
            Assert.AreEqual(2,calls);
            Assert.Zero(hidden);
            Assert.Zero(probe.active);
            Assert.IsTrue(c.NeedsDisplay);
            current=true;
            Change(c.White);
            Assert.IsFalse(game);
            Assert.IsFalse(c.NeedsDisplay);
            Change(c.White);
            Assert.AreEqual(3,calls);
            Assert.Zero(hidden);
            Assert.AreEqual(version,c.Edit.Version);
            Assert.Zero(c.Edit.HistoryCount);
            Assert.Zero(c.Edit.Cursor);
        });

        [Test]
        public void GapRetryRebindStaleRequestAndExit() => WithRoom((source,panel)=>
        {
            var c=panel.Current;
            bool game=false;
            int calls=0;
            void Change(bool value,long target,long binding,bool retry=false,bool current=true) =>
                c.ChangeTarget(value,retry,target,binding,v=>{ calls++; game=v; },()=>current);
            Change(true,0,1);
            Change(false,0,1);
            Change(true,0,1);
            Assert.Zero(calls);
            Change(c.White,1,1);
            Change(c.White,1,1);
            Assert.AreEqual(1,calls);
            Assert.IsTrue(game);
            game=false;
            Change(c.White,1,1,true);
            Assert.IsTrue(game);
            Change(c.White,2,2);
            Assert.Catch(()=>Change(false,1,1,current:false));
            Assert.Catch(()=>Change(false,1,2));
            Assert.AreEqual(3,calls);
            Assert.IsTrue(game && c.White);
            c.EndDisplay(false);
            Assert.IsFalse(c.White);
            Assert.Zero(c.Edit.HistoryCount);
            Assert.Zero(c.Edit.Cursor);
        });
        #endregion
    }
}
