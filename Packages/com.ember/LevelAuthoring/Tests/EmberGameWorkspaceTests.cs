using System;
using System.Linq;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberGameWorkspaceTests : EmberLevelEditSample
    {
        #region 外部方法
        [Test]
        public void NormalPlayRestoresOriginalViewWithoutOpeningFirstRoom()
        {
            var workspace=EmberWorkbenchSession.Shared;
            Assert.IsNull(workspace.Room);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>());
            using var sample=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(sample,"",()=>true);
            var entry=sample.Rooms[1];
            var panels=new EmberLevelWorkbench[3];
            try
            {
                panels[0]=ScriptableObject.CreateInstance<EmberLevelRoomWindow>();
                panels[1]=ScriptableObject.CreateInstance<EmberLevelWorldWindow>();
                panels[2]=ScriptableObject.CreateInstance<EmberLevelToolsWindow>();
                var ids=panels.Select(w=>w.GetEntityId()).ToArray();
                workspace.ShowRoom(entry.key,entry.slot,"catalog");
                var before=workspace.Room;
                before.SetWhite(true);
                before.StartPoint=new Vector2(3,2);
                before.HideGuides=true;
                var scope=before.Scope;
                scope.pan=new Vector2(7,8);
                scope.zoom=32;
                before.SetScope(scope);
                before.AutoFit=false;
                var stamp=before.Edit.MakingStamp();

                workspace.OnPlayChanged(PlayModeStateChange.ExitingEditMode);
                Assert.IsNull(workspace.Room);
                Assert.IsTrue(workspace.GameWhite);
                Assert.IsTrue(panels.All(panel=>panel.Current==null));
                workspace.BeforeReload();
                workspace.ReadReload();
                workspace.OnPlayChanged(PlayModeStateChange.EnteredEditMode);
                workspace.ResumeReload();

                var after=workspace.Room;
                Assert.IsNotNull(after);
                Assert.AreNotSame(before,after);
                Assert.IsTrue(panels.All(panel=>panel.Current==after));
                CollectionAssert.AreEqual(ids,panels.Select(panel=>panel.GetEntityId()).ToArray());
                Assert.IsTrue(Codec.Equal(entry.key,after.Key));
                Assert.AreEqual(stamp,after.Edit.MakingStamp());
                Assert.AreEqual("catalog",after.Page);
                Assert.IsTrue(after.White && after.HideGuides);
                Assert.AreEqual(new Vector2(3,2),after.StartPoint);
                after.SetViewport(new Rect(0,0,800,600));
                Assert.AreEqual(scope.pan,after.Scope.pan);
                Assert.AreEqual(scope.zoom,after.Scope.zoom);
            }
            finally
            {
                workspace.OnPlayChanged(PlayModeStateChange.EnteredEditMode);
                workspace.Close();
                foreach (var panel in panels) if (panel) UnityEngine.Object.DestroyImmediate(panel);
            }
        }
        #endregion
    }
}
