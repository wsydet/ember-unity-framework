using System.IO;
using System.Linq;
using Ember.LevelAuthoring.PaletteExample;
using System;
using System.Reflection;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEngine;
using Op=Ember.LevelAuthoring.Editor.Editing.EmberWorkspaceAction;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberFourPaneScopeTests
    {
        [Test]
        public void UnassignedSampleDoesNotGrantProjectAccess()
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || !string.IsNullOrEmpty(EmberFsmBlueprintAccess.CurrentTemplateId))
                Assert.Ignore("仅适用于无活动模板的框架维护仓");
            var path=EmberExtensionProject.ConfigurationPath;
            byte[] Read() => System.IO.File.Exists(path)?System.IO.File.ReadAllBytes(path):null;
            var before=Read();
            Assert.IsFalse(EmberLevelAccess.Available);
            using (EmberExtensionTestScope.LevelSample())
            {
                Assert.IsTrue(EmberLevelAccess.Available);
                Assert.IsFalse(EmberExtensionProject.IsEnabled(EmberExtensionProject.LevelTrial));
                Assert.IsFalse(EmberExtensionProject.ResolveConfiguration(
                    EmberExtensionProject.CreateConfiguration(new[]{EmberExtensionProject.LevelAuthoring}),
                    null,null).IsEnabled(EmberExtensionProject.LevelAuthoring));
                using (new EmberExtensionTestScope()) Assert.IsFalse(EmberLevelAccess.Available);
                Assert.IsTrue(EmberLevelAccess.Available);
                Assert.AreEqual(before,Read());
            }
            Assert.IsFalse(EmberLevelAccess.Available);
            Assert.AreEqual(before,Read());
        }
    }

    internal sealed class EmberFourPaneBindingTests : EmberLevelEditSample
    {
        #region 外部方法
        [Test]
        public void ThreeStalePanelsRebindInPlaceWithoutWorkspaceExtensions()
        {
            var workspace=EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            using var sample=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(sample,"",()=>true);
            Assert.IsEmpty(EmberWorkspace.For(sample));
            var panels=new EmberLevelWorkbench[3];
            try
            {
                panels[0]=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
                panels[1]=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
                panels[2]=ScriptableObject.CreateInstance<EmberLevelWorldWindow>();
                var signed=EmberExtensionProject.CaptureScope(EmberExtensionProject.LevelAuthoring);
                var field=typeof(EmberLevelWorkbench).GetField("_extensionScope",BindingFlags.NonPublic|BindingFlags.Instance);
                var old=panels.Select(w=>w.Binding).ToArray();
                var ids=panels.Select(w=>w.GetEntityId()).ToArray();
                var bounds=panels.Select(w=>w.position).ToArray();
                foreach (var panel in panels)
                {
                    field.SetValue(panel,signed+"-old");
                    Assert.IsFalse(panel.VerifyAccess());
                }
                var owner=typeof(EmberLevelWorkbench).GetField("_templateScope",BindingFlags.NonPublic|BindingFlags.Instance);
                var original=owner.GetValue(panels[2]);
                owner.SetValue(panels[2],"other-template");
                Assert.IsFalse(EmberLevelWorkbench.TryRebindWorkspace(out string reason));
                StringAssert.Contains("模板",reason);
                Assert.IsTrue(panels.All(w=>!workspace.Attached(w) && (string)field.GetValue(w)==signed+"-old"));
                owner.SetValue(panels[2],original);
                Assert.IsTrue(EmberLevelWorkbench.TryRebindWorkspace(out reason),reason);
                foreach (var retired in old)
                {
                    Assert.IsFalse(retired.Active);
                    retired.Dispose();
                }
                Assert.IsTrue(panels.All(w=>workspace.Attached(w) && w.Current==null && (string)field.GetValue(w)==signed));
                panels[0].ShowRoom(sample.Rooms[0].key,"original","");
                var previous=panels[0].Current;
                var scope=previous.Scope;
                scope.selection=new[]{"独立方块"};
                previous.SetScope(scope);
                // 模拟同一实例的生命周期回调，真实域重载由 Unity 验证批次核实。
                foreach (var method in new[]{"OnDisable","OnEnable"})
                    foreach (var panel in panels)
                        typeof(EmberLevelWorkbench).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);
                Assert.IsFalse(previous.Alive);
                CollectionAssert.AreEqual(ids,panels.Select(w=>w.GetEntityId()).ToArray());
                CollectionAssert.AreEqual(bounds,panels.Select(w=>w.position).ToArray());
                foreach (var panel in panels)
                {
                    Assert.AreSame(workspace.Room,panel.Current);
                    Assert.AreEqual("original",panel.Current.Edit.Slot);
                    CollectionAssert.AreEqual(scope.selection,panel.Current.Scope.selection);
                }
            }
            finally
            {
                foreach (var panel in panels) if (panel) UnityEngine.Object.DestroyImmediate(panel);
                workspace.Close();
            }
        }

        [Test]
        public void SignedRebindChecksRoomSlotAndHistoryAndRestoresPaletteDrop()
        {
            var workspace=EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            using var sample=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(sample,"",()=>true);
            var entry=sample.Rooms[0];
            string path=EmberLevelDraftStore.DraftPath(entry.key,entry.slot);
            Assert.IsFalse(File.Exists(path));
            var panels=new EmberLevelWorkbench[3];
            try
            {
                var room=panels[0]=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
                var tools=panels[1]=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
                panels[2]=ScriptableObject.CreateInstance<EmberLevelWorldWindow>();
                var field=typeof(EmberLevelWorkbench).GetField("_extensionScope",BindingFlags.NonPublic|BindingFlags.Instance);
                void Revoke()
                {
                    foreach (var panel in panels)
                    {
                        field.SetValue(panel,"stale");
                        Assert.IsFalse(panel.VerifyAccess());
                    }
                }
                Revoke();
                Assert.IsTrue(EmberLevelWorkbench.TryRebindWorkspace(out string reason),reason);
                room.ShowRoom(entry.key,entry.slot,"");
                using var palette=new EmberPaletteExample(sample);
                var canvas=room.Current;
                var scope=canvas.Scope;
                scope.pan=new Vector2(14,6);
                scope.zoom=24;
                canvas.SetScope(scope);
                EmberWorkbenchSession.ChangeLayer(canvas,EmberLayerAction.Single,"结构",true,null);
                var area=new Rect(30,40,600,420);
                var view=workspace.Context(room,area,area,EmberRoomCanvas.Projection(area,canvas.Scope),true);
                var drag=EmberWorkbenchSession.Issue(canvas,tools,workspace.Context(tools),view,EmberWorkspace.For(sample).Single(),"block");
                var before=canvas.Edit.Snapshot();
                Assert.IsNull(workspace.Place(drag,view,area.center+new Vector2(54,-78),true));
                tools.Current.Save();
                var after=canvas.Edit.Snapshot();
                var version=canvas.Edit.Version;
                Assert.AreEqual(before.parts.Length+1,after.parts.Length);
                var bytes=File.ReadAllBytes(path);
                Revoke();
                Assert.IsFalse(EmberLevelWorkbench.TryRebindWorkspace(out reason));
                Assert.IsFalse(EmberLevelWorkbench.TryRebindWorkspace(out reason,entry.key,"other",version));
                Assert.IsFalse(EmberLevelWorkbench.TryRebindWorkspace(out reason,sample.Rooms[1].key,entry.slot,version));
                Assert.IsFalse(EmberLevelWorkbench.TryRebindWorkspace(out reason,entry.key,entry.slot,version-1));
                Assert.IsTrue(panels.All(w=>!workspace.Attached(w)));
                Assert.IsTrue(EmberLevelWorkbench.TryRebindWorkspace(out reason,entry.key,entry.slot,version),reason);
                CollectionAssert.AreEqual(bytes,File.ReadAllBytes(path));
                Assert.IsTrue(panels.All(w=>w.Current==workspace.Room));
                Assert.AreEqual(1,room.Current.Edit.Cursor);
                tools.Current.History(false);
                Assert.IsTrue(Codec.Equal(before,room.Current.Edit.Snapshot()));
                room.Current.History(true);
                Assert.IsTrue(Codec.Equal(after,tools.Current.Edit.Snapshot()));
            }
            finally
            {
                foreach (var panel in panels) if (panel) UnityEngine.Object.DestroyImmediate(panel);
                workspace.Close();
                if (!File.Exists(Codec.Root+"/pending.json") && File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void UndoRequiresConfirmedPauseAndRestoresSupport()
        {
            var before=session.Snapshot().Get("support").anchor;
            session.Commit(session.Preview(Move()));
            long version=session.Version;
            string Denied(EmberMakingPhase phase,bool lease,long confirmed) =>
                EmberMakingSession.Denied(Op.Undo,phase,true,version,confirmed,lease,true);
            Assert.NotNull(Denied(EmberMakingPhase.Running,true,version));
            Assert.NotNull(Denied(EmberMakingPhase.Publishing,true,version));
            Assert.NotNull(Denied(EmberMakingPhase.Editing,false,version));
            Assert.NotNull(Denied(EmberMakingPhase.Editing,true,version-1));
            Assert.IsNull(Denied(EmberMakingPhase.Editing,true,version));
            Assert.AreNotEqual(before,session.Snapshot().Get("support").anchor);
            session.Undo(version);
            Assert.AreEqual(before,session.Snapshot().Get("support").anchor);
            Assert.Catch(()=>session.Undo(version));
        }

        [Test]
        public void RoomSwitchRequiresSameSourceLevelAndSlot()
        {
            var target=Codec.Copy(key);
            Assert.IsFalse(EmberMakingSession.SameHost(key,"a",target,"a"));
            target.roomId="next";
            Assert.IsTrue(EmberMakingSession.SameHost(key,"a",target,"a"));
            Assert.IsFalse(EmberMakingSession.SameHost(key,"a",target,"b"));
            target.levelId="other";
            Assert.IsFalse(EmberMakingSession.SameHost(key,"a",target,"a"));
            target.levelId=key.levelId;
            target.adapterId="other";
            Assert.IsFalse(EmberMakingSession.SameHost(key,"a",target,"a"));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RoomSwitchRestoresWorldBeforeCheckingOriginalRoom(bool fail)
        {
            string room="departure";
            bool restored=false;
            void Switch() => EmberMakingSession.VerifyRoomSwitch(
                ()=> { room="echo"; return ()=>room="departure"; },
                ()=> { if (fail) throw new InvalidOperationException("verify"); },
                ()=> { Assert.AreEqual("departure",room); restored=true; });
            if (fail) Assert.Throws<InvalidOperationException>(Switch);
            else Switch();
            Assert.AreEqual(fail,restored);
            Assert.AreEqual(fail?"departure":"echo",room);
        }
        #endregion
    }
}
