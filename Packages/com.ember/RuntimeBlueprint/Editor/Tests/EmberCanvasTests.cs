using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Ember.Core;
using Ember.UI;
using NUnit.Framework;
using UnityEngine;

namespace Ember.RuntimeBlueprint.Tests
{
    public sealed class EmberCanvasTests
    {
        #region 内部参数
        private const BindingFlags FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
        private EmberCanvasFixture _host;
        private EmberCanvas _canvas;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private static FieldInfo Field(object obj, string name) => obj.GetType().GetField(name, FLAGS);
        private static T Get<T>(object obj, string name) => (T)Field(obj, name).GetValue(obj);
        private static object Call(object obj, string name, params object[] args) =>
            obj.GetType().GetMethod(name, FLAGS).Invoke(obj, args);
        private object Group(string name) => Get<object>(_canvas, name);
        private IList Matches => Get<IList>(_canvas, "_matches");

        private void Layout(int width)
        {
            Field(_canvas, "_view").SetValue(_canvas, new Rect(0, 88, width, width == 700 ? 382 : 602));
            Call(_canvas, "LayoutBoard");
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Setup()
        {
            _host = ScriptableObject.CreateInstance<EmberCanvasFixture>();
            _host.Load(32, 64, 15, 1);
            _canvas = _host.Canvas;
        }

        [TearDown]
        public void Cleanup() => UnityEngine.Object.DestroyImmediate(_host);

        [Test]
        public void RenderGroupsAndDynamicOrderKeepIdentity()
        {
            _host.Load(1,1,5,1);
            Layout(700);
            var list = Get<IList>(Group("_pages"), "Items");
            Assert.AreEqual("UI   显示 5   /   3 层   ·   未知 1", Get<string>(_canvas, "_layerSummary"));
            Assert.AreEqual(201, Get<EmberNode>(list[0], "Node").Id);
            Assert.AreEqual(203, Get<EmberNode>(list[1], "Node").Id);
            Assert.True(Get<bool>(list[3], "Top"));
            var first = list[0];
            var data = Get<EmberSnapshot>(_canvas, "_data");
            var pages = (EmberPageSnapshot[])data.Pages;
            object changed = pages[0];
            typeof(EmberPageSnapshot).GetField("Order").SetValue(changed, -10);
            pages[0] = (EmberPageSnapshot)changed;
            Call(_canvas, "Populate", data);
            Layout(700);
            Assert.AreSame(first, list[2]);
            typeof(EmberPageSnapshot).GetField("Cached").SetValue(changed, true);
            pages[0] = (EmberPageSnapshot)changed;
            Call(_canvas, "Populate", data);
            Assert.AreEqual("UI   显示 4   /   2 层   ·   未知 1", Get<string>(_canvas, "_layerSummary"));
        }

        [Test]
        public void NestedCanvasUsesNearestOverride()
        {
            var root = new GameObject("Root", typeof(Canvas));
            try
            {
                root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var middle = new GameObject("Group", typeof(Canvas));
                middle.transform.SetParent(root.transform, false);
                var parent = middle.GetComponent<Canvas>();
                parent.overrideSorting = true;
                parent.sortingOrder = 87;
                var go = new GameObject("Leaf", typeof(RectTransform));
                go.transform.SetParent(middle.transform, false);
                var page = new EUIPage(go);
                page.Canvas.overrideSorting = false;
                EmberPageSnapshot Read() => new(default, page, "Free", 0, default, false);
                Assert.AreEqual(87, Read().Order);
                Assert.True(Read().Overlay);
                page.Canvas.overrideSorting = true;
                page.Canvas.sortingOrder = 123;
                Assert.AreEqual(123, Read().Order);
                root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                Assert.Null(Read().Context);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [TestCase(11, 2, 1110)]
        [TestCase(12, 12, 1110)]
        [TestCase(13, 13, 1110)]
        [TestCase(4, 90, 700)]
        [TestCase(32, 64, 700)]
        public void Density(int managers, int modules, int width)
        {
            _host.Load(managers, modules, 15, 1);
            Layout(width);
            foreach (string key in new[] { "_managers", "_modules", "_pages" })
            {
                var g = Group(key);
                var rows = Get<IList>(g, "Visible");
                var area = Get<Rect>(g, "Area");
                foreach (object row in rows)
                {
                    var r = Get<Rect>(row, "Bounds");
                    Assert.True(area.Contains(r.center), key);
                    Assert.AreEqual(Get<int>(row,"Id"), Call(_canvas, "Hit", r.center));
                }
                int cols = Get<int>(g, "Columns");
                if (key=="_managers" && managers<=12) Assert.AreEqual(4,cols);
                if (key!="_pages" && rows.Count>cols)
                    Assert.AreEqual(Get<Vector2>(g, "Pitch").x*.5f,
                        Get<Vector2>(rows[cols], "Center").x-Get<Vector2>(rows[0], "Center").x,.01);
            }
        }

        [Test]
        public void QueryRetainsIdentityAcrossReflowButNotReuse()
        {
            Layout(700);
            Call(_canvas,"FindNodes","uNiT62");
            Assert.AreEqual(1, Matches.Count);
            var old = Matches[0];
            _host.Load(12,65,15,1);
            Call(_canvas,"FindNodes","Fixture.Unit62Module");
            Assert.AreSame(old,Matches[0]);
            Call(_canvas,"FindNodes","#201");
            Assert.AreEqual(1,Matches.Count);
            old=Matches[0];
            _host.Load(12,65,15,2);
            Assert.False(Get<IDictionary>(_canvas,"_items").Contains(Get<int>(old,"Id")));
            Call(_canvas,"FindNodes","详情");
            Assert.AreEqual(15,Matches.Count);
            Assert.AreEqual(0,Get<int>(_canvas,"_selected"));
        }

        [Test]
        public void CancelledEntryRechecksScopeWithoutRebindingDuringTransition()
        {
            var window = ScriptableObject.CreateInstance<EmberBlueprintWindow>();
            try
            {
                Call(window, "OnBecameVisible");
                Call(window, "Refresh");
                bool authorized = Get<EmberSession>(window, "_session") != null;
                Call(window, "Boundary", UnityEditor.PlayModeStateChange.ExitingEditMode);
                Call(window, "RecoverCancelledEntry", true);
                Assert.IsTrue(Get<bool>(window, "_switching"));
                Assert.IsNull(Get<EmberSession>(window, "_session"));
                Call(window, "Update");
                Assert.IsFalse(Get<bool>(window, "_switching"));
                Assert.AreEqual(authorized, Get<EmberSession>(window, "_session") != null);

                Call(window, "Boundary", UnityEditor.PlayModeStateChange.ExitingEditMode);
                Call(window, "RecoverCancelledEntry", false);
                Call(window, "ApplyScope", new object[] { null });
                Assert.IsNull(Get<EmberSession>(window, "_session"));
                Assert.IsNull(Get<object>(window, "_canvas"));

                Call(window, "Boundary", UnityEditor.PlayModeStateChange.ExitingPlayMode);
                Call(window, "Update");
                Assert.IsTrue(Get<bool>(window, "_switching"));
                Assert.IsNull(Get<EmberSession>(window, "_session"));
                Call(window, "Boundary", UnityEditor.PlayModeStateChange.EnteredEditMode);
                Assert.IsFalse(Get<bool>(window, "_switching"));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void LostScopeAndHiddenWindowDisposeAndReacquire()
        {
            var window=ScriptableObject.CreateInstance<EmberBlueprintWindow>();
            try
            {
                Call(window,"OnBecameVisible");
                Call(window,"Refresh");
                var session=Get<EmberSession>(window,"_session");
                if (session==null) Assert.Ignore("当前模板未授权通用运行蓝图");
                Call(window,"ApplyScope",new object[]{null});
                Assert.True(session.Disposed);
                Assert.Null(Get<object>(window,"_canvas"));
                Call(window,"Refresh");
                var next=Get<EmberSession>(window,"_session");
                Assert.AreNotSame(session,next);
                Call(window,"OnBecameInvisible");
                Assert.True(next.Disposed);
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void DuplicateNamesAndCacheCannotRedirect()
        {
            var life=new EmberLifetime();
            Call(life,"MarkReady");
            var engine=new EUIViewEngine();
            var source=new EmberSources { Life=life,Fsm=new EmberStateMachine(),Engine=engine };
            using var session=new EmberSession(()=>source);
            var root=new GameObject("Root",typeof(RectTransform));
            try
            {
                var canvas=new EmberCanvas(()=>{});
                for(int i=0;i<2;i++)
                {
                    var go=new GameObject("Duplicate",typeof(RectTransform));
                    go.transform.SetParent(root.transform,false);
                    var page=new EUIPage(go);
                    Call(page.DataBinding,"Begin");
                    ((IList)engine.ActivePages).Add(page);
                    Field(page,"_state").SetValue(page,PageState.Opened);
                    page.CanvasGroup.alpha=1;
                }
                canvas.Read(session);
                Call(canvas,"FindNodes","duplicate");
                var matches=Get<IList>(canvas,"_matches");
                Assert.AreEqual(2,matches.Count);
                for(int i=0;i<2;i++)
                {
                    var row=Get<EmberPageSnapshot>(matches[i],"Row");
                    Assert.True(session.TryLocate(row,out var target));
                    Assert.AreSame(root.transform.GetChild(i).gameObject,target);
                }
                var old=Get<EmberPageSnapshot>(matches[0],"Row");
                var first=engine.ActivePages[0];
                ((IList)engine.ActivePages).Remove(first);
                Call(first,"EnterClosingState");
                Get<IDictionary>(engine,"_closingPages").Add("duplicate",first);
                Field(session,"_due").SetValue(session,0d);
                canvas.Read(session);
                Assert.False(session.TryLocate(old,out _));
                Assert.AreEqual(1,Get<IList>(Get<object>(canvas,"_cache"),"Items").Count);
                Assert.AreSame(first,Call(engine,"FindReusablePage","duplicate"));
                Call(first.DataBinding,"Begin");
                ((IList)engine.ActivePages).Add(first);
                Assert.False(session.TryLocate(old,out _));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void PendingWaitsForFreshSnapshotAndDisconnectClears()
        {
            var life = new EmberLifetime();
            Call(life,"MarkReady");
            var engine = new EUIViewEngine();
            var context = new EUIPageContext(engine);
            Field(engine,"_pageContext").SetValue(engine,context);
            var root = new GameObject("Root",typeof(RectTransform));
            try
            {
                Field(engine,"_uiRoot").SetValue(engine,root.transform);
                var source = new EmberSources { Life=life, Fsm=new EmberStateMachine(), Engine=engine };
                using var session = new EmberSession(()=>source);
                var canvas = new EmberCanvas(()=>{});
                canvas.Read(session);
                var go = new GameObject("Target",typeof(RectTransform));
                go.transform.SetParent(root.transform,false);
                var page = new EUIPage(go);
                context.PushMainPage(page);
                Field(session,"_due").SetValue(session,0d);
                canvas.Read(session);
                Assert.AreEqual(1,Get<IDictionary>(canvas,"_pending").Count);
                Assert.AreEqual(-1,session.Capture().Pages[0].Node.Presentation);
                engine.OpenPage(page,new EUIPageDef("test/route",0,PageType.MainPage),null);
                var queue=Get<Queue<Action>>(engine,"_pendingOperations");
                queue.Dequeue()();
                queue.Dequeue()();
                Field(session,"_due").SetValue(session,double.MaxValue);
                canvas.Read(session);
                Assert.AreEqual(1,Get<IDictionary>(canvas,"_pending").Count);
                Field(session,"_due").SetValue(session,0d);
                canvas.Read(session);
                Assert.Zero(Get<IDictionary>(canvas,"_pending").Count);
                Assert.True(Get<bool>(canvas,"_lit"));
                Assert.False(session.Tracing);
                Call(life,"BeginStop",EmberStopReason.Quit);
                canvas.Read(session);
                Assert.False(canvas.Online);
                Assert.Zero(Get<IDictionary>(canvas,"_items").Count);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        #endregion
    }
}
