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

namespace Ember.LevelAuthoring.Tests
{
    public sealed partial class EmberMakingGameTests
    {
        public static void ObjectWindow(string output)
        {
            ApplyTransaction.CheckPath(output);
            if (_active!=null || EditorApplication.isPlayingOrWillChangePlaymode ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() || Directory.Exists(output) ||
                !Path.GetFullPath(output).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar))
                throw new InvalidOperationException("请先关闭工作台并指定新目录");
            Directory.CreateDirectory(output);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new EmberObjectCatalogTests.Sample();
            EmberLevelAdapters.Register(source,"",()=>true);
            var key=source.Rooms.First().key;
            var window=EmberLevelWorkbench.OpenRoom(key,"test");
            var canvas=window.Current;
            var edit=canvas.Edit;
            var probe=new EmberMakingGameTests {_dir=output,_canvas=canvas};
            try
            {
                window.position=new Rect(40,80,1210,810);
                window.Focus();
                canvas.Library="对象";
                Paint(window);
                probe.Capture(window,"library");
                var parent=Parent(window);
                var border=(RectOffset)parent.GetType().GetProperty("borderSize",FLAGS).GetValue(parent);
                void Send(EventType type,Vector2 client)
                {
                    window.SendEvent(new Event {type=type,button=0,mousePosition=client+new Vector2(border.left,border.top)});
                    Paint(window);
                    probe.Log(type+" "+client+" "+canvas.Scope.tool+" "+canvas.Status);
                }
                Send(EventType.MouseDown,new Vector2(80,canvas.Viewport.y+114));
                var target=canvas.ToScreen(new Vector2(9,9));
                Send(EventType.MouseDrag,target);
                Assert.IsNotNull(canvas.Preview,canvas.Status);
                probe.Capture(window,"drag");
                Send(EventType.MouseUp,target);
                Assert.AreEqual(1,edit.Cursor,canvas.Status);
                canvas.SelectTool(EmberCanvasMode.Move);
                Send(EventType.MouseDown,canvas.ToScreen(new Vector2(9.35f,9.45f)));
                Send(EventType.MouseUp,canvas.ToScreen(new Vector2(9.35f,9.45f)));
                var id=canvas.Scope.selection.Single();
                Assert.AreEqual("paired",edit.Snapshot().Get(id).kind);
                canvas.SetWhite(true);
                probe.Capture(window,"white");
                canvas.SetWhite(false);
                var cmd=canvas.Begin();
                cmd.kind="replace";
                cmd.candidate=edit.Snapshot();
                var p=cmd.candidate.Get(id);
                p.fields[1].value="right";
                p.path[1]=Vector2.right;
                p.variant="冷";
                p.bindings=new[]{new Binding {id="base",ownerId="底座",relation="anchor",socket="top",follow=true}};
                canvas.Propose(cmd);
                canvas.Confirm();
                probe.Capture(window,"fields");
                canvas.History(false);
                canvas.History(true);
                Assert.AreEqual("right",edit.Snapshot().Get(id).fields[1].value);
                var selection=new EmberAppearanceSelection {pack="冷"};
                canvas.AppearancePreview=EmberAppearance.Review(edit,selection);
                probe.Capture(window,"review");
                canvas.Cancel();
                var clear=EmberObjectCatalogTests.Replace(edit,d=>d.Get(id).bindings=Array.Empty<Binding>());
                string stamp=ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(key,"test"));
                source.locks.members=new[]{"底座"};
                StringAssert.Contains("底座",Assert.Catch(()=>canvas.Propose(clear)).Message);
                source.locks=new Protection();
                canvas.SelectTool(EmberCanvasMode.Visual);
                StringAssert.Contains("仅美术",Assert.Catch(()=>canvas.Unbind(id,"base")).Message);
                StringAssert.Contains("仅美术",Assert.Catch(()=>canvas.Propose(clear)).Message);
                Assert.AreEqual(stamp,ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(key,"test")));
                Assert.AreEqual(2,edit.Cursor);
                probe.Log("locked form, visual unbind and direct replace refused, draft unchanged");
                var other=source.Rooms[1].key;
                var missing=EmberObjectCatalogTests.Picture("缺图项","signal");
                using (var room=EmberLevelEditSession.Open(other,"test")) EmberObjectCatalogTests.Add(room,missing);
                source.missing=true;
                canvas.JumpTo(other,"test",missing.id,missing.anchor);
                canvas=probe._canvas=window.Current;
                Assert.AreEqual(missing.id,canvas.Scope.selection.Single());
                Assert.AreEqual(other.roomId,canvas.Key.roomId);
                probe.Capture(window,"placeholder");
                source.missing=false;
                probe.Capture(window,"restored");
                var roomEdit=canvas.Edit;
                EmberObjectCatalogTests.Add(roomEdit,EmberObjectCatalogTests.Picture("上图","indicator",1));
                canvas.SelectTool(EmberCanvasMode.Visual);
                void Pick(string expected,string shot)
                {
                    Paint(window);
                    var cursor=canvas.ToScreen(new Vector2(9.4f,9.4f));
                    Send(EventType.MouseDown,cursor);
                    Send(EventType.MouseUp,cursor);
                    probe.Log("picked "+string.Join(",",canvas.Scope.selection));
                    Assert.AreEqual(expected,canvas.Scope.selection.Single());
                    probe.Capture(window,shot);
                }
                Pick("上图","before");
                var pin=EmberObjectCatalogTests.Replace(roomEdit,d=>{
                    d.Get(missing.id).variant="冷";
                    d.Get(missing.id).visualOffset=Vector2.right*.125f;
                });
                pin.visualOnly=true;
                canvas.Propose(pin);
                canvas.Confirm();
                Pick(missing.id,"after");
                canvas.History(false);
                Pick("上图","undo");
                window.Close();
                using var reopen=EmberLevelEditSession.Open(key,"test");
                Assert.AreEqual(2,reopen.Cursor);
                Assert.AreEqual("底座",reopen.Snapshot().Get(id).bindings.Single().ownerId);
                probe.Log("PASS cursor=2 "+Codec.Json(reopen.Snapshot().Get(id)));
            }
            finally
            {
                if (window) window.Close();
                foreach (var entry in source.Rooms)
                {
                    string file=EmberLevelDraftStore.DraftPath(entry.key,"test");
                    if (File.Exists(file) && !File.Exists(Codec.Root+"/pending.json")) File.Delete(file);
                }
            }
        }

        #region 内部方法
        private IEnumerator ObjectEdits()
        {
            Command Change(Action<Document> update)
            {
                var cmd=_canvas.Begin();
                cmd.kind="replace";
                cmd.candidate=_edit.Snapshot();
                update(cmd.candidate);
                return cmd;
            }

            Command Place(string kind) => Change(d=>d.parts=d.parts.Append(_canvas.Objects.Types.Single(t=>t.id==kind)
                .Create("probe","区域",new Vector2(9,9))).ToArray());
            Assert.IsFalse(World.Hit(new Vector2(9.25f,9.5f)));
            Reject(()=>_edit.Commit(_edit.Preview(Place("fixed"))));
            Assert.Zero(World.stages);
            _edit.Commit(_edit.Preview(Place("paired")));
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsTrue(World.Hit(new Vector2(9.25f,9.5f)));
            Assert.IsTrue(World.Hit(new Vector2(10.5f,9.5f)));
            Assert.IsFalse(World.Hit(new Vector2(10,9.5f)));
            Capture(_game,"segments");
            _edit.Commit(_edit.Preview(Change(d=>d.Get("probe").fields.First().value="false")));
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsFalse(World.Hit(new Vector2(9.25f,9.5f)));
            Capture(_game,"inactive");
            _edit.Undo(_edit.Version);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsTrue(World.Hit(new Vector2(9.25f,9.5f)));
            Making.Retry();
            yield return null;
            Assert.AreEqual(EmberMakingPhase.Running,Making.Phase);
            Assert.IsTrue(World.Hit(new Vector2(9.25f,9.5f)));
            Capture(_game,"retry");
            Making.ToggleEdit();
            _edit.Commit(_edit.Preview(Change(d=>d.parts=d.parts.Where(p=>p.id!="probe").ToArray())));
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsFalse(World.Hit(new Vector2(9.25f,9.5f)));
            Log("paired gap, disable, undo, retry, remove verified stages="+World.stages);
        }
        #endregion
    }
}
