using System;
using System.Collections;
using System.IO;
using System.Linq;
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
        #region 内部参数
        private bool _fragmentTest;
        private EmberFragment _unsupported;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void PrepareFragments()
        {
            var d=_edit.Snapshot();
            EmberFragmentLibrary.Save(_edit,new[]{"独立方块"},d.Get("独立方块").anchor,"Block");
            var type=_canvas.Objects.Types.Single(t=>t.id=="fixed");
            EmberObjectCatalogTests.Add(_edit,type.Create("fixed","区域",new Vector2(14,11)));
            _unsupported=EmberFragmentLibrary.Save(_edit,new[]{"fixed"},new Vector2(14,11),"Static");
            _edit.Undo(_edit.Version);
        }

        private IEnumerator FragmentEdits()
        {
            Reject(()=>EmberFragmentLibrary.Save(_edit,new[]{"底座"},Vector2.zero,"denied"));
            Reject(()=>
            {
                var command=_canvas.Begin();
                EmberFragmentPlacement.Begin(command,_unsupported);
                command.to=new Vector2(8,9);
                _canvas.Propose(command);
            });
            Assert.Zero(World.stages);
            _canvas.Library="片段";
            _canvas.Left=true;
            Paint(_game);
            yield return null;
            Capture(_game,"library");
            Click(76,_canvas.Viewport.y+88);
            Assert.AreEqual("ember.fragment",_canvas.Scope.tool,_canvas.Status);
            _canvas.Left=false;
            Paint(_game);
            yield return null;
            var point=new Vector2(8.5f,9.5f);
            Assert.IsFalse(World.Hit(point));
            Send(EventType.MouseDown,8,9);
            Assert.IsNotNull(_canvas.Preview,_canvas.Status);
            Capture(_game,"ghost");
            _canvas.Cancel();
            Assert.Zero(World.stages);
            Send(EventType.MouseDown,8,9);
            Send(EventType.MouseUp,8,9);
            if (Making.Phase==EmberMakingPhase.Publishing) StringAssert.Contains("复核",_canvas.Status);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsTrue(World.Hit(point),_canvas.Status);
            var member=_edit.Snapshot().parts.Last();
            Assert.AreEqual(_source.Id,member.libraryId);
            Capture(_game,"placed");
            _canvas.History(false);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsFalse(World.Hit(point));
            _canvas.History(true);
            yield return null;
            while (Making.Phase==EmberMakingPhase.Publishing) yield return null;
            Assert.IsTrue(World.Hit(point));
            Assert.AreEqual(member.id,_edit.Snapshot().parts.Last().id);
            Making.Retry();
            yield return null;
            Assert.IsTrue(World.Hit(point));
            Log("fragment cancel, placement, undo, redo, retry physics verified "+Codec.Json(member)+" stages="+World.stages);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static void RunFragments(string output)
        {
            Begin(output,true,false);
            _active._fragmentTest=true;
        }

        private static void CheckSummary(string output)
        {
            var part=new Part {id="A",kind="示例",layerId="层",
                cells=Enumerable.Range(1,3).Select(i=>new Cell {id="cell"+i,position=new Vector2Int(i,1),material="石"}).ToArray(),
                bindings=new[]{new Binding {id="pin",ownerId="B",socket="上",follow=true},new Binding {id="pin2",ownerId="C"}},
                fields=new[]{new Field {id="ref",value="abcdef-11111-zzzzz",type="引用"},new Field {id="type",value="A",type="文本"}}};
            var before=new Document {parts=new[]{part},groups=new[]{new Group {id="g",members=new[]{"A","B"}}}};
            var after=before.Copy();
            var impact=new Impact {members=new[]{"A"}};
            string Summary() => string.Join(" | ",EmberLevelWorkbench.Differences(before,after,impact));
            var p=after.Get("A");
            p.anchor=Vector2.one;
            var same=Summary();
            foreach (var word in new[]{"cell","绑定","参数","移入","移出"}) StringAssert.DoesNotContain(word,same);
            p.cells[2].material="木";
            p.cells[2].manual="片";
            p.cells[2].seed=17;
            p.bindings[0].follow=false;
            p.bindings[0].socket="下";
            p.fields[0].value="abcdef-22222-zzzzz";
            p.fields[1].type="目标";
            after.groups[0].members[1]="C";
            var changed=Summary();
            foreach (var word in new[]{"cell3","石 → 木","手工","种子 0 → 17","移出 B","移入 C","跟随 → 固定",
                "上 → 下","11111","22222","文本 → 目标"}) StringAssert.Contains(word,changed);
            StringAssert.DoesNotContain("cell1",changed);
            p.cells[2]=new Cell {id="replacement"};
            p.bindings[0].ownerId="C";
            p.bindings[1].ownerId="B";
            var swapped=Summary();
            foreach (var word in new[]{"删除格 cell3","新增格 replacement","pin · 端点 B → C","pin2 · 端点 C → B"})
                StringAssert.Contains(word,swapped);
            File.WriteAllText(Path.Combine(output,"summary.txt"),same+"\n"+changed+"\n"+swapped);
        }

        private sealed class ReviewSample : EmberWorkbenchSample,IEditRule
        {
            internal ReviewSample() : base("-"+Guid.NewGuid().ToString("N")) { }
            public override IEditRule[] Rules(RoomKey key) => base.Rules(key).Append(this).ToArray();
            public void Expand(Document before,Command command,Document candidate) { }
            public void Resolve(Document candidate) { }
            public void Evaluate(Document before,Document after,Impact impact)
            {
                if (!after.parts.Any(p=>!string.IsNullOrEmpty(p.blueprintId))) return;
                impact.warnings=impact.warnings.Append("请核对片段绑定").ToArray();
                if (after.parts.Any(p=>!string.IsNullOrEmpty(p.blueprintId) && p.anchor.x==6))
                    impact.applyBlocks=impact.applyBlocks.Append("目标区域禁止应用").ToArray();
            }
        }

        public static void FragmentGroupWindow(string output,int groupY=206,int modeY=227,int layerY=288,
            int saveY=328,int updateY=352)
        {
            ApplyTransaction.CheckPath(output);
            if (_active!=null || EditorApplication.isPlayingOrWillChangePlaymode || Directory.Exists(output) ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() ||
                !Path.GetFullPath(output).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar))
                throw new InvalidOperationException("请关闭工作台并指定新目录");
            Directory.CreateDirectory(output);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new ReviewSample();
            EmberLevelAdapters.Register(source,"",()=>true);
            var window=EmberLevelWorkbench.OpenRoom(source.Rooms[0].key,"test");
            var canvas=window.Current;
            var probe=new EmberMakingGameTests {_dir=output,_canvas=canvas};
            try
            {
                window.position=new Rect(40,80,1250,830);
                window.Focus();
                Paint(window);
                var border=(RectOffset)Parent(window).GetType().GetProperty("borderSize",FLAGS).GetValue(Parent(window));
                void ClickAt(Vector2 point)
                {
                    foreach (var type in new[]{EventType.MouseDown,EventType.MouseUp})
                        window.SendEvent(new Event {type=type,button=0,clickCount=1,
                            mousePosition=point+new Vector2(border.left,border.top)});
                    Paint(window);
                    Paint(window);
                    probe.Log("click "+point+" "+string.Join(",",canvas.Scope.selection)+" "+canvas.Status);
                }
                ClickAt(canvas.ToScreen(new Vector2(5,3)));
                Assert.AreEqual("底座",canvas.Scope.selection.Single());
                ClickAt(new Vector2(177,67));
                Assert.AreEqual("片段",canvas.Library);
                ClickAt(new Vector2(38,88));
                probe.Capture(window,"single");
                ClickAt(new Vector2(80,groupY));
                probe.Capture(window,"group");
                CollectionAssert.AreEquivalent(new[]{"底座","标牌"},canvas.Scope.selection);
                ClickAt(new Vector2(152,modeY));
                probe.Capture(window,"art");
                ClickAt(new Vector2(11,layerY));
                probe.Capture(window,"omit");
                ClickAt(new Vector2(85,saveY));
                var first=EmberFragmentLibrary.Read(source.Id).Single();
                Assert.AreEqual(1,first.parts.Length);
                Assert.AreEqual("结构",first.parts.Single().kind);
                Assert.AreEqual(new Vector2(5,4),first.reference);
                ClickAt(new Vector2(38,88));
                ClickAt(new Vector2(11,layerY));
                probe.Capture(window,"update");
                ClickAt(new Vector2(85,updateY));
                var revisions=EmberFragmentLibrary.Read(source.Id);
                Assert.AreEqual(2,revisions.Length);
                Assert.AreEqual(first.id,revisions[0].id);
                Assert.AreEqual(first.title,revisions[0].title);
                Assert.AreEqual(2,revisions[0].revision);
                Assert.AreEqual(2,revisions[0].parts.Length);
                probe.Capture(window,"versions");
                canvas.Jump(source.Rooms[1].key,"test");
                canvas=window.Current;
                probe._canvas=canvas;
                Paint(window);
                ClickAt(new Vector2(177,67));
                ClickAt(new Vector2(85,164));
                var at=canvas.ToScreen(new Vector2(11,13))+new Vector2(border.left,border.top);
                window.SendEvent(new Event {type=EventType.MouseDown,button=0,mousePosition=at});
                window.SendEvent(new Event {type=EventType.MouseDrag,button=0,mousePosition=at});
                Paint(window);
                Assert.NotNull(canvas.Preview,canvas.Status);
                probe.Capture(window,"multi");
                window.SendEvent(new Event {type=EventType.MouseUp,button=0,mousePosition=at});
                Paint(window);
                probe.Capture(window,"placed");
                Assert.AreEqual(1,canvas.Edit.Cursor,canvas.Status);
                var d=canvas.Edit.Snapshot();
                var placed=d.groups.Last().members.Select(d.Get).ToArray();
                Assert.AreEqual(2,placed.Length);
                Assert.IsTrue(placed.All(p=>p.blueprintRevision==2 && p.blueprintId==first.id));
                Assert.AreEqual(placed[0].id,placed[1].bindings.Single().ownerId);
                var edit=canvas.Edit;
                var path=source.Read(canvas.Key).files.Single().path;
                Assert.IsFalse(File.Exists(path));
                var move=canvas.Begin();
                move.ids=placed.Select(p=>p.id).ToArray();
                move.to=Vector2.left;
                canvas.Propose(move);
                probe.Capture(window,"move");
                canvas.Cancel();
                move=canvas.Begin();
                move.ids=placed.Select(p=>p.id).ToArray();
                move.to=Vector2.left*2;
                canvas.Propose(move);
                Assert.IsNotEmpty(canvas.Preview.Impact.applyBlocks);
                probe.Capture(window,"blocked");
                canvas.Cancel();
                canvas.ReviewApply();
                var ticket=canvas.Preview;
                var digest=ticket.Digest;
                Paint(window);
                probe.Capture(window,"apply");
                var summary=(string[])typeof(EmberLevelWorkbench).GetField("_summary",FLAGS).GetValue(window);
                probe.Log(string.Join(" | ",summary));
                Assert.IsTrue(summary.Any(x=>x.Contains("新增 2")));
                Assert.IsTrue(summary.Any(x=>x.Contains("绑定")));
                Assert.IsFalse(summary.Any(x=>x.Contains("{")));
                var details=typeof(EmberLevelWorkbench).GetField("_details",FLAGS);
                Assert.IsNull(details.GetValue(window));
                ClickAt(new Vector2(1010,262));
                probe.Capture(window,"expanded");
                StringAssert.Contains(digest,(string)details.GetValue(window));
                foreach (var part in placed) StringAssert.Contains(part.id,(string)details.GetValue(window));
                var page=typeof(EmberLevelWorkbench).GetField("_detailPage",FLAGS);
                ClickAt(new Vector2(1195,283));
                Assert.AreEqual(1,page.GetValue(window));
                probe.Capture(window,"next");
                ClickAt(new Vector2(1030,283));
                Assert.AreEqual(0,page.GetValue(window));
                ClickAt(new Vector2(1195,283));
                Assert.AreEqual(1,page.GetValue(window));
                ClickAt(new Vector2(1010,262));
                Assert.AreEqual(false,typeof(EmberLevelWorkbench).GetField("_expanded",FLAGS).GetValue(window));
                probe.Capture(window,"collapsed");
                Assert.AreSame(ticket,canvas.Preview);
                Assert.AreEqual(digest,ticket.Digest);
                ClickAt(new Vector2(1200,88));
                Assert.IsNull(canvas.Preview);
                Assert.IsFalse(File.Exists(path));
                Assert.Catch(()=>edit.Confirm(ticket,digest));
                canvas.ReviewApply();
                window.position=new Rect(40,80,500,580);
                Paint(window);
                probe.Capture(window,"narrow");
                Assert.IsNull(details.GetValue(window));
                Assert.AreEqual(0,page.GetValue(window));
                ClickAt(new Vector2(330,138));
                Assert.IsNull(canvas.Preview);
                CheckSummary(output);
                Assert.AreEqual(2,source.Read(canvas.Key).document.groups.Last().members.Length);
                probe.Log("PASS single -> group -> omit -> save -> include -> update v2 -> cross-room "+Codec.Json(d.groups.Last()));
            }
            finally
            {
                if (window) window.Close();
                if (!File.Exists(Codec.Root+"/pending.json"))
                {
                    foreach (var room in source.Rooms)
                    {
                        var privatePath=source.Read(room.key).files.Single().path;
                        if (File.Exists(privatePath)) File.Delete(privatePath);
                        var file=EmberLevelDraftStore.DraftPath(room.key,"test");
                        if (File.Exists(file)) File.Delete(file);
                    }
                    EmberFragmentTests.Clean(source.Id);
                }
            }
        }

        public static void FragmentWindow(string output)
        {
            ApplyTransaction.CheckPath(output);
            if (_active!=null || EditorApplication.isPlayingOrWillChangePlaymode || Directory.Exists(output) ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() ||
                !Path.GetFullPath(output).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar))
                throw new InvalidOperationException("请关闭工作台并指定新目录");
            Directory.CreateDirectory(output);
            using var scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source=new EmberWorkbenchSample("-"+Guid.NewGuid().ToString("N"));
            EmberLevelAdapters.Register(source,"",()=>true);
            var key=source.Rooms[0].key;
            var window=EmberLevelWorkbench.OpenRoom(key,"test");
            var canvas=window.Current;
            var probe=new EmberMakingGameTests {_dir=output,_canvas=canvas};
            try
            {
                window.position=new Rect(40,80,1250,830);
                window.Focus();
                var type=canvas.Objects.Types.Single(t=>t.id=="paired");
                var edit=canvas.Edit;
                EmberObjectCatalogTests.Add(edit,type.Create("pair","区域",new Vector2(3,5)));
                var f=EmberFragmentLibrary.Save(edit,new[]{"pair"},new Vector2(3,5),"双段感应","标记");
                var target=source.Rooms[1].key;
                canvas.Jump(target,"test");
                canvas=window.Current;
                probe._canvas=canvas;
                edit=canvas.Edit;
                canvas.Library="片段";
                Paint(window);
                probe.Capture(window,"library");
                var border=(RectOffset)Parent(window).GetType().GetProperty("borderSize",FLAGS).GetValue(Parent(window));
                void EventAt(EventType eventType,Vector2 position)
                {
                    window.SendEvent(new Event {type=eventType,button=0,mousePosition=position+new Vector2(border.left,border.top)});
                    Paint(window);
                    probe.Log(eventType+" "+position+" "+canvas.Scope.tool+" "+canvas.Status);
                }
                EventAt(EventType.MouseDown,new Vector2(78,canvas.Viewport.y+110));
                var at=canvas.ToScreen(new Vector2(10,9));
                EventAt(EventType.MouseDrag,at);
                Assert.IsNotNull(canvas.Preview,canvas.Status);
                probe.Capture(window,"preview");
                EventAt(EventType.MouseUp,at);
                Assert.AreEqual(1,edit.Cursor,canvas.Status);
                at=canvas.ToScreen(new Vector2(17,9));
                EventAt(EventType.MouseDown,at);
                EventAt(EventType.MouseUp,at);
                Assert.AreEqual(2,edit.Cursor,canvas.Status);
                var d=edit.Snapshot();
                var pin=d.parts.Last().id;
                var cmd=EmberObjectCatalogTests.Replace(edit,doc=>
                {
                    doc.Get(pin).variant="暖";
                    doc.Get(pin).visualOffset=Vector2.right*.125f;
                });
                cmd.visualOnly=true;
                edit.Commit(edit.Preview(cmd));
                probe.Capture(window,"placed");
                var selection=source.Appearance("test").history.Current;
                selection.Choose("冷",null,"signal");
                var review=EmberAppearance.Review(edit,selection);
                Assert.IsTrue(review.Changes.Any(row=>row.origin.Contains(f.id) && row.changed));
                Assert.IsTrue(review.Changes.Any(row=>row.member==pin && !row.changed));
                Assert.IsTrue(string.IsNullOrEmpty(review.Block),review.Block);
                EmberAppearance.Confirm(review);
                Assert.AreEqual("冷",canvas.Objects.Map.Resolve(target,f.parts[0]).variant);
                Assert.AreEqual("冷",canvas.Objects.Map.Resolve(target,d.parts[^2]).variant);
                Assert.AreEqual("暖",canvas.Objects.Map.Resolve(target,edit.Snapshot().Get(pin)).variant);
                Assert.AreEqual(.125f,edit.Snapshot().Get(pin).visualOffset.x);
                Paint(window);
                probe.Capture(window,"shared");
                canvas.SelectTool(EmberCanvasMode.Move);
                canvas.Locate(new Vector2(17,9),pin);
                Paint(window);
                probe.Capture(window,"origin");
                probe.Log("PASS cursor="+edit.Cursor+" actual library changed, pinned unchanged "+Codec.Json(edit.Snapshot().Get(pin)));
            }
            finally
            {
                if (window) window.Close();
                if (!File.Exists(Codec.Root+"/pending.json"))
                {
                    foreach (var room in source.Rooms)
                    {
                        var file=EmberLevelDraftStore.DraftPath(room.key,"test");
                        if (File.Exists(file)) File.Delete(file);
                    }
                    var art=source.Appearance("test").path;
                    if (File.Exists(art)) File.Delete(art);
                    EmberFragmentTests.Clean(source.Id);
                }
            }
        }
        #endregion
    }
}
