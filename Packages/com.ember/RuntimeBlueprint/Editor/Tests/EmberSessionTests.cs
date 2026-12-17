using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Ember.Core;
using Ember.Scene;
using Ember.UI;
using NUnit.Framework;
using UnityEngine;

namespace Ember.RuntimeBlueprint.Tests
{
    public sealed class EmberSessionTests
    {
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private EmberSources _source;
        private EmberSession _session;
        private int _baseline;

        private static FieldInfo Field(object value, string name) => value.GetType().GetField(name, PRIVATE);
        private static object Call(object value, string name, params object[] args) =>
            value.GetType().GetMethod(name, PRIVATE).Invoke(value, args);

        [SetUp]
        public void Setup()
        {
            _baseline = EmberSession.ConnectedCount;
            _source = new EmberSources { Life = new EmberLifetime(), Fsm = new EmberStateMachine() };
            Call(_source.Life, "MarkReady");
            _session = new EmberSession(() => _source);
        }

        [TearDown]
        public void TearDown()
        {
            _session.Dispose();
            _session.Dispose();
            Assert.AreEqual(_baseline, EmberSession.ConnectedCount);
        }

        private EmberSnapshot Sample()
        {
            Field(_session, "_due").SetValue(_session, 0d);
            return _session.Capture();
        }

        [Test]
        public void MidRunAndStop()
        {
            var ready = _source.Life;
            _source.Life = new EmberLifetime();
            Assert.IsFalse(Sample().Online);
            _source.Life = ready;
            var first = Sample();
            Assert.IsTrue(first.Online);
            Assert.IsNull(first.Reasons);
            _session.SetPauseSource(() => new[]
            {
                new EmberPauseReason(EmberPauseSource.User, "Owner", "Manual"),
                new EmberPauseReason(EmberPauseSource.Internal, "Owner", "Wait")
            });
            Assert.AreEqual(2, Sample().Reasons.Count);
            Call(ready, "BeginStop", EmberStopReason.Quit);
            Assert.IsFalse(_session.Online);
            Assert.AreEqual(_baseline, EmberSession.ConnectedCount);
            Assert.IsNull(Sample().BusinessScene);
        }

        [Test]
        public void SourceFailureReleases()
        {
            var first = Sample();
            _session.SetPauseSource(() => throw new InvalidOperationException());
            Assert.Throws<InvalidOperationException>(() => Sample());
            Assert.IsFalse(_session.Online);
            Assert.AreNotEqual(first.Generation, Sample().Generation);
        }

        private sealed class Home : EmberGameState
        {
            public override string ScenePath => "A";
            public override TransitionDescriptor[] GetEdges() => new TransitionDescriptor[]
                { new(typeof(Overlay)), new(typeof(Next)), new(typeof(Broken)) };
        }
        private sealed class Overlay : EmberGameState { }
        private sealed class Next : EmberGameState { public override string ScenePath => "B"; }
        private sealed class Broken : EmberGameState
        {
            public override string ScenePath => "C";
            public override void OnEnter(object args) => throw new InvalidOperationException();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CommitAndRestore(bool fail)
        {
            var fsm = _source.Fsm;
            fsm.Register(new Home());
            fsm.Register(new Overlay());
            fsm.Register(new Next());
            fsm.Register(new Broken());
            fsm.Start<Home>();
            var home = Sample().Current;
            Assert.IsEmpty(_session.DrainChanges());
            fsm.RequestPush<Overlay>();
            Assert.AreEqual(home.Id, Sample().Overlays.Single().Node.Id);
            var push = _session.DrainChanges().Single();
            Assert.AreEqual(home.Id, push.From.Id);
            fsm.RequestPop();
            Assert.AreEqual(home.Id, Sample().Current.Id);
            Assert.AreEqual(push.To.Id, _session.DrainChanges().Single().From.Id);
            if (fail) fsm.RequestTransitionTo<Broken>(skipSceneLoad: true);
            else fsm.RequestTransitionTo<Next>(skipSceneLoad: true);
            var result = Sample();
            Assert.AreEqual(fail ? EmberTransitionStatus.CommitFailed : EmberTransitionStatus.Completed, result.LastResult.Value.Status);
            Assert.AreEqual(fail ? 0 : 1, _session.DrainChanges().Count);
            Assert.AreEqual(fail ? "C" : "B", result.BackingScene);
        }

        [Test]
        public void ModuleFlagsAreIndependent()
        {
            var collector = _source.Modules = new EmberModuleCollector();
            var type = Type.GetType("Ember.FeatureGate.Tests.DisabledFeatureCounterModule, Ember.FeatureGate.Tests", true);
            var entryType = typeof(EmberModuleCollector).GetNestedType("ModuleEntry", BindingFlags.NonPublic);
            var entry = Activator.CreateInstance(entryType, Activator.CreateInstance(type), 42);
            ((IList)Field(collector, "_all").GetValue(collector)).Add(entry);
            Assert.False(Sample().Modules.Single().EverInitialized);
            entryType.GetField("EverInitialized").SetValue(entry, true);
            entryType.GetField("IsActive").SetValue(entry, true);
            var active = Sample().Modules.Single();
            Assert.True(active.Active && active.TestAssembly);
            entryType.GetField("IsActive").SetValue(entry, false);
            var exited = Sample().Modules.Single();
            Assert.True(exited.EverInitialized && !exited.Active);
            Assert.AreEqual(42, exited.Phase);
        }

        [Test]
        public void PublisherIsLocalAndLateCallbackCannotWrite()
        {
            var scene = _source.Scene = new EmberSceneManager();
            var managers = _source.Managers = new EmberManagerCollector();
            ((IList)Field(managers, "_managers").GetValue(managers)).Add(scene);
            Call(managers, "Report", scene, "Initialized");
            var node = Sample().ScenePublisher;
            var field = Field(scene, "Publishing");
            Assert.Null(field.GetValue(scene));
            Assert.True(_session.StartTrace(node));
            Assert.Null(field.GetValue(new EmberSceneManager()));
            var callback = (Action<string, string, long>)field.GetValue(scene);
            callback("SceneLoaded", "Attempt", 8);
            callback("SceneLoaded", "Returned", 8);
            Assert.AreEqual(2, _session.TracePending);
            Assert.IsEmpty(_session.DrainChanges());
            _session.StopTrace();
            Assert.Null(field.GetValue(scene));
            Assert.True(_session.StartTrace(node));
            callback("SceneLoaded", "Returned", 8);
            Assert.Zero(_session.TracePending);
            _source.Fsm = new EmberStateMachine();
            Assert.False(_session.StartTrace(node));
            Assert.Null(field.GetValue(scene));
        }

        [Test]
        public void PageIdentityAndInput()
        {
            var engine = _source.Engine = new EUIViewEngine();
            var context = new EUIPageContext(engine);
            Field(engine, "_pageContext").SetValue(engine, context);
            var go = new GameObject("Page", typeof(RectTransform));
            try
            {
                var page = new EUIPage(go);
                Call(page.DataBinding, "Begin");
                ((IList)engine.ActivePages).Add(page);
                Field(page, "_state").SetValue(page, PageState.Opened);
                page.CanvasGroup.alpha = 1;
                Sample();
                context.PushMainPage(page);
                Assert.AreEqual("PushMain", _session.DrainChanges().Single().Kind);
                var row = Sample().Pages.Single();
                Assert.True(_session.TryLocate(row, out _));
                Call(page.DataBinding, "Begin");
                Assert.False(_session.TryLocate(row, out _));
                row = Sample().Pages.Single();
                Assert.True(_session.StartTrace(row.Node));
                Call(page, "SetModalInputBlocked", true);
                Assert.True(Sample().Pages.Single().Blocked);
                Assert.AreEqual("Blocked", _session.DrainTrace().Single().Stage);
                context.PopMainPage(page);
                Assert.AreEqual("PopMain", _session.DrainChanges().Single().Kind);
                Field(page, "<Presentation>k__BackingField").SetValue(page, 2L);
                Assert.False(_session.TryLocate(row, out _));
                Assert.False(_session.StartTrace(row.Node));
                ((IList)engine.ActivePages).Clear();
                Call(page, "EnterClosingState");
                ((IDictionary)Field(engine, "_closingPages").GetValue(engine)).Add("key", page);
                var waiting = Sample().Pages.Single();
                Assert.True(waiting.Cached && waiting.Visible == false && waiting.Remaining <= waiting.Delay);
                Assert.AreSame(page, Call(engine, "FindReusablePage", "key"));
                Assert.AreEqual("ReuseTaken", _session.DrainChanges().Single().Kind);
                Assert.False(go == null);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void RepeatedCloseRemovesPublishersAndDoesNotDuplicate()
        {
            var scene = _source.Scene = new EmberSceneManager();
            var managers = _source.Managers = new EmberManagerCollector();
            ((IList)Field(managers, "_managers").GetValue(managers)).Add(scene);
            Assert.AreEqual("Pending", Sample().Managers.Single().Result);
            Call(managers, "Report", scene, "InitFailed");
            Assert.AreEqual("InitFailed", Sample().Managers.Single().Result);
            Assert.Zero(Sample().ScenePublisher.Id);
            _session.Dispose();
            Call(managers, "Report", scene, "Initialized");
            for (int i = 0; i < 20; i++)
            {
                using (var session = new EmberSession(() => _source))
                {
                    var node = session.Capture().ScenePublisher;
                    Assert.False(session.Tracing);
                    Assert.True(session.StartTrace(node));
                    Assert.AreEqual(1, ((Delegate)Field(scene, "Publishing").GetValue(scene)).GetInvocationList().Length);
                }
                Assert.Null(Field(scene, "Publishing").GetValue(scene));
                Assert.Null(Field(managers, "Changed").GetValue(managers));
                Assert.Null(Field(_source.Fsm, "Committed").GetValue(_source.Fsm));
                Assert.Null(Field(_source.Life, "ObservationStopping").GetValue(_source.Life));
                Assert.AreEqual(_baseline, EmberSession.ConnectedCount);
            }
        }

        [Test]
        public void DestructionNeedsConfirmation()
        {
            var engine = _source.Engine = new EUIViewEngine();
            var go = new GameObject("Retiring", typeof(RectTransform));
            try
            {
                var page = new EUIPage(go);
                Sample();
                var notify = (Action<EUIPage, string>)Field(engine, "CacheChanged").GetValue(engine);
                notify(page, "Expired");
                var requested = _session.DrainChanges().Single();
                Sample();
                Assert.IsEmpty(_session.DrainChanges());
                UnityEngine.Object.DestroyImmediate(go);
                Sample();
                var confirmed = _session.DrainChanges().Single();
                Assert.AreEqual("Destroyed", confirmed.Kind);
                Assert.AreEqual(requested.From.Id, confirmed.From.Id);
            }
            finally { if (go) UnityEngine.Object.DestroyImmediate(go); }
        }

        private sealed class RouteFixture : IDisposable
        {
            internal readonly EUIViewEngine Engine = new();
            internal readonly EUIPageContext Context;
            internal readonly EUIPage Page;
            private readonly GameObject _root = new("RouteFixture", typeof(RectTransform));
            private readonly EUIPageDef _definition;
            private readonly bool _popup;

            internal RouteFixture(bool popup)
            {
                _popup = popup;
                Context = new EUIPageContext(Engine);
                Field(Engine, "_pageContext").SetValue(Engine, Context);
                Field(Engine, "_uiRoot").SetValue(Engine, _root.transform);
                _definition = new EUIPageDef("test/route", 0, popup ? PageType.Popup : PageType.MainPage);
                Page = MakePage("Target");
                if (popup) Context.PushMainPage(MakePage("Owner"));
            }

            private EUIPage MakePage(string name)
            {
                var go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(_root.transform, false);
                return new EUIPage(go);
            }

            internal void Push()
            {
                if (_popup) Context.AddPopup(Page);
                else Context.PushMainPage(Page);
            }

            internal void Pop()
            {
                if (_popup) Context.RemovePopup(Page);
                else Context.PopMainPage(Page);
            }

            internal void Enqueue() => Engine.OpenPage(Page, _definition, null);
            internal Action Delay()
            {
                // 复用 UI 测试的可控过渡，不新增程序集引用或驱动帧循环。
                var type = Type.GetType("Ember.UI.Tests.GatedPageTransition, Ember.UI.Tests", true);
                var component = Page.GameObject.AddComponent(type);
                var gate = type.GetField("ShowGate").GetValue(component);
                Page.SetTransition(false, true, false, false, 0, 0);
                return () => gate.GetType().GetMethod("TrySetResult", Type.EmptyTypes).Invoke(gate, null);
            }
            internal void Step() => ((System.Collections.Generic.Queue<Action>)
                Field(Engine, "_pendingOperations").GetValue(Engine)).Dequeue()();
            internal void Recycle()
            {
                Pop();
                Page.PlayHide();
                Page.Cleanup();
                ((IList)Engine.ActivePages).Remove(Page);
                Call(Page, "EnterClosingState");
                ((IDictionary)Field(Engine, "_closingPages").GetValue(Engine)).Add("test/route", Page);
                Assert.AreSame(Page, Call(Engine, "FindReusablePage", "test/route"));
            }

            public void Dispose() => UnityEngine.Object.DestroyImmediate(_root);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void RouteBeforePresentation(bool popup, bool reuse)
        {
            using var route = new RouteFixture(popup);
            _source.Engine = route.Engine;
            Sample();
            EmberPageSnapshot old = default;
            if (reuse)
            {
                route.Push();
                route.Enqueue();
                route.Step();
                route.Step();
                old = Sample().Pages.Single(p => p.Name == "Target");
                Assert.True(_session.StartTrace(old.Node));
                route.Recycle();
                Assert.False(_session.Tracing);
                while (_session.DrainChanges().Count != 0) { }
            }
            route.Push();
            var push = _session.DrainChanges().Single();
            Assert.AreEqual(popup ? "PushPopup" : "PushMain", push.Kind);
            Assert.AreEqual("Pending", push.Stage);
            Assert.Positive(push.Request);
            Assert.AreEqual(-1, push.To.Presentation);
            Assert.False(_session.StartTrace(push.To));
            route.Enqueue();
            route.Step();
            Assert.IsEmpty(_session.DrainChanges());
            if (reuse)
            {
                Assert.False(_session.TryLocate(old, out _));
                Assert.False(_session.StartTrace(old.Node));
            }
            route.Step();
            var row = Sample().Pages.Single(p => p.Name == "Target");
            Assert.AreEqual(PageState.Opened, row.State);
            TestContext.WriteLine($"push={push.Kind} run={push.Generation} request={push.Request} target={push.To.Id}/{push.To.Presentation} opened={row.Node.Id}/{row.Node.Presentation}");
            Assert.AreEqual(row.Node.Id, push.To.Id);
            var end = _session.DrainChanges().Single();
            Assert.AreEqual("RouteOpen", end.Kind);
            Assert.True(_session.MatchesOpen(push, end, row));
            TestContext.WriteLine($"terminal={end.Stage} request={end.Request} to={end.To.Id}/{end.To.Presentation} binding={end.To.Binding} sequence={push.Sequence}->{end.Sequence}");
            Assert.AreEqual("Opened", end.Stage);
            Assert.AreEqual(push.Request, end.Request);
            Assert.AreEqual(push.Request, row.Node.OpenRequest);
            Assert.AreEqual(push.Generation, end.Generation);
            Assert.Greater(end.Sequence, push.Sequence);
            Assert.AreEqual(row.Node.Id, end.To.Id);
            Assert.AreEqual(row.Node.Presentation, end.To.Presentation);
            Assert.AreEqual(row.Binding, end.To.Binding);
            Assert.AreEqual(-1, push.To.Presentation);
            Assert.Zero(_session.PendingOpens);
            Assert.True(_session.TryLocate(row, out _));
            if (reuse)
            {
                Assert.AreEqual(old.Node.Id, row.Node.Id);
                Assert.AreNotEqual(old.Node.OpenRequest, push.Request);
                Assert.AreNotEqual(old.Node.Presentation, row.Node.Presentation);
                Assert.False(_session.TryLocate(old, out _));
                Assert.False(_session.StartTrace(old.Node));
            }
            Assert.True(_session.StartTrace(end.To));
            Call(route.Page.DataBinding, "Begin");
            var refreshed = Sample().Pages.Single(p => p.Name == "Target");
            Assert.False(_session.MatchesOpen(push, end, refreshed));
            Assert.False(_session.Tracing);
            Assert.False(_session.StartTrace(end.To));
            Assert.False(_session.TryLocate(row, out _));
            Assert.True(_session.StartTrace(refreshed.Node));
            Assert.True(_session.TryLocate(refreshed, out _));
        }

        [Test]
        public void LateAnimationCannotCompleteReusedPage()
        {
            using var route = new RouteFixture(false);
            _source.Engine = route.Engine;
            Sample();
            var first = route.Delay();
            route.Push();
            var old = _session.DrainChanges().Single();
            route.Enqueue();
            route.Step();
            route.Step();
            Assert.AreEqual(PageState.Showing, route.Page.State);
            route.Recycle();
            var cancelled = _session.DrainChanges().First();
            Assert.AreEqual(old.Request, cancelled.Request);
            Assert.AreEqual("Cancelled", cancelled.Stage);
            while (_session.DrainChanges().Count != 0) { }
            UnityEngine.Object.DestroyImmediate(route.Page.GameObject.GetComponent(
                Type.GetType("Ember.UI.Tests.GatedPageTransition, Ember.UI.Tests", true)));
            var second = route.Delay();
            route.Push();
            var current = _session.DrainChanges().Single();
            route.Enqueue();
            route.Step();
            route.Step();
            first();
            Assert.IsEmpty(_session.DrainChanges());
            Assert.AreEqual(1, _session.PendingOpens);
            Assert.False(_session.TryLocate(Sample().Pages.Single(), out _));
            second();
            var end = _session.DrainChanges().Single();
            var row = Sample().Pages.Single();
            Assert.False(_session.MatchesOpen(old, end, row));
            Assert.True(_session.MatchesOpen(current, end, row));
            Assert.Zero(_session.PendingOpens);
        }

        [Test]
        public void GapRequiresNewBaseline()
        {
            using var route = new RouteFixture(false);
            _source.Engine = route.Engine;
            Sample();
            route.Push();
            var push = _session.DrainChanges().Single();
            route.Enqueue();
            route.Step();
            route.Step();
            var end = _session.DrainChanges().Single();
            var old = Sample().Pages.Single();
            Assert.True(_session.StartTrace(old.Node));
            for (int i = 0; i < 65; i++) Call(_session, "Lifecycle", route.Page, "Test");
            Assert.False(_session.Tracing);
            Assert.False(_session.StartTrace(old.Node));
            Assert.False(_session.TryLocate(old, out _));
            var current = _session.Capture().Pages.Single();
            Assert.False(_session.MatchesOpen(push, end, current));
            Assert.True(_session.TryLocate(current, out _));
            Assert.True(_session.StartTrace(current.Node));
        }

        [TestCase("complete")]
        [TestCase("pop")]
        [TestCase("binding")]
        [TestCase("generation")]
        [TestCase("dispose")]
        [TestCase("gap")]
        public void DelayedCallback(string mode)
        {
            using var route = new RouteFixture(true);
            _source.Engine = route.Engine;
            Sample();
            var complete = route.Delay();
            route.Push();
            var push = _session.DrainChanges().Single();
            route.Enqueue();
            route.Step();
            route.Step();
            var pending = Sample().Pages.Single(p => p.Name == "Target");
            Assert.AreEqual(PageState.Showing, pending.State);
            Assert.AreEqual("Pending", pending.OpenStage);
            Assert.False(_session.TryLocate(pending, out _));
            Assert.False(_session.StartTrace(pending.Node));
            Assert.AreEqual(1, _session.PendingOpens);
            Assert.IsEmpty(_session.DrainChanges());
            var attempt = typeof(EUIPage).GetProperty("RouteAttempt", PRIVATE).GetValue(route.Page);
            switch (mode)
            {
                case "pop":
                    route.Pop();
                    Assert.AreEqual("Cancelled", _session.DrainChanges().First().Stage);
                    while (_session.DrainChanges().Count != 0) { }
                    break;
                case "binding":
                    Call(route.Page.DataBinding, "Begin");
                    break;
                case "generation":
                    _source.Fsm = new EmberStateMachine();
                    Assert.AreNotEqual(push.Generation, Sample().Generation);
                    break;
                case "dispose":
                    _session.Dispose();
                    break;
                case "gap":
                    for (int i = 0; i < 65; i++) Call(_session, "Lifecycle", route.Page, "Test");
                    Assert.AreEqual(1, _session.ChangesLost);
                    while (_session.DrainChanges().Count != 0) { }
                    break;
            }
            if (mode is "dispose" or "generation" or "pop" or "gap")
                Assert.IsNull(Field(attempt, "Finished").GetValue(attempt));
            complete();
            Assert.Zero(_session.PendingOpens);
            var facts = _session.DrainChanges();
            if (mode == "complete" || mode == "binding")
            {
                var end = facts.Single();
                Assert.AreEqual(push.Request, end.Request);
                Assert.AreEqual(mode == "complete" ? "Opened" : "Invalidated", end.Stage);
                Assert.AreEqual(mode == "complete" ? push.To.Id : 0, end.To.Id);
                Assert.AreEqual(mode == "complete", _session.StartTrace(end.To));
                Assert.AreEqual(mode == "complete", _session.MatchesOpen(push, end,
                    Sample().Pages.Single(p => p.Name == "Target")));
            }
            else Assert.IsEmpty(facts);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RejectedBeforeShowing(bool cancel)
        {
            using var route = new RouteFixture(false);
            _source.Engine = route.Engine;
            Sample();
            route.Push();
            var push = _session.DrainChanges().Single();
            route.Enqueue();
            if (cancel) typeof(EUIPage).GetProperty("CloseRequested", PRIVATE).SetValue(route.Page, true);
            else
            {
                // 受控准备器同步返回 false，真实引擎走准备拒绝路径。
                var field = Field(route.Engine, "PreparePagePresentation");
                var body = System.Linq.Expressions.Expression.Default(field.FieldType.GetGenericArguments()[1]);
                var parameter = System.Linq.Expressions.Expression.Parameter(typeof(EUIPage));
                field.SetValue(route.Engine, System.Linq.Expressions.Expression.Lambda(field.FieldType, body, parameter).Compile());
                route.Step();
            }
            route.Step();
            var end = _session.DrainChanges().Single();
            Assert.AreEqual(push.Request, end.Request);
            Assert.AreEqual(cancel ? "Cancelled" : "Failed", end.Stage);
            Assert.Zero(end.To.Id);
            Assert.Zero(_session.PendingOpens);
            var row = Sample().Pages.Single();
            Assert.False(_session.TryLocate(row, out _));
            Assert.False(_session.StartTrace(row.Node));
        }

        [Test]
        public void OverflowAccountsForUnreadOnly()
        {
            var ring = new EmberTraceStore(2);
            for (int i = 0; i < 5; i++) ring.Write(1, "Load", "Attempt", default, default, i);
            Assert.AreEqual(3, ring.Lost);
            Assert.AreEqual(4, ring.Drain().First().Sequence);
            while (ring.Pending > 0) ring.Drain();
            Assert.IsEmpty(ring.Drain());
        }
    }
}
