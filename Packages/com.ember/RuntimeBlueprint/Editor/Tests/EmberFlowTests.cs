using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Ember.Core;
using Ember.Scene;
using Ember.UI;
using NUnit.Framework;
using UnityEngine;

namespace Ember.RuntimeBlueprint.Tests
{
    public sealed class EmberFlowTests
    {
        #region 内部参数
        private const BindingFlags FLAGS = BindingFlags.Instance | BindingFlags.NonPublic;
        private EmberSources _source;
        private EmberCanvas _canvas;
        private EmberSession _session;
        private GameObject _root;
        private IList Flows => (IList)Get(_canvas,"_flows");
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private static FieldInfo Field(object o,string name) => o.GetType().GetField(name,FLAGS);
        private static object Get(object o,string name) => Field(o,name).GetValue(o);
        private static object Call(object o,string name,params object[] args) =>
            o.GetType().GetMethod(name,FLAGS).Invoke(o,args);

        private sealed class Home : EmberGameState
        {
            public override string ScenePath => "A";
            public override TransitionDescriptor[] GetEdges() => new TransitionDescriptor[]
                { new(typeof(Overlay)), new(typeof(Next)) };
        }
        private sealed class Overlay : EmberGameState { }
        private sealed class Next : EmberGameState { public override string ScenePath => "B"; }

        private void Read()
        {
            Field(_session,"_due").SetValue(_session,0d);
            _canvas.Read(_session);
        }

        private void Check(string kind, long from, long to)
        {
            Assert.AreEqual(1, Flows.Count,kind);
            var flow=Flows[0];
            Assert.True((bool)Get(flow,"Active"),kind);
            var f=(EmberFact)Get(flow,"Fact");
            var end=(EmberFact)Get(flow,"End");
            Assert.AreEqual(kind,f.Kind);
            Assert.AreEqual(from,f.From.Id);
            Assert.AreEqual(to,end.Kind==null ? f.To.Id : end.To.Id);
        }

        private EUIPage Make(bool open)
        {
            var go=new GameObject("Same",typeof(RectTransform));
            go.transform.SetParent(_root.transform,false);
            var page=new EUIPage(go);
            if (open)
            {
                Call(page.DataBinding,"Begin");
                ((IList)_source.Engine.ActivePages).Add(page);
                Field(page,"_state").SetValue(page,PageState.Opened);
                page.CanvasGroup.alpha=1;
            }
            return page;
        }

        private void Select(long id)
        {
            Call(_canvas,"FindNodes","#"+id);
            var item=((IList)Get(_canvas,"_matches"))[0];
            Call(_canvas,"SelectNode",Get(item,"Id"));
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Setup()
        {
            _source=new EmberSources { Life=new EmberLifetime(), Fsm=new EmberStateMachine(), Engine=new EUIViewEngine() };
            Call(_source.Life,"MarkReady");
            _root=new GameObject("Root",typeof(RectTransform));
            Field(_source.Engine,"_pageContext").SetValue(_source.Engine,new EUIPageContext(_source.Engine));
            Field(_source.Engine,"_uiRoot").SetValue(_source.Engine,_root.transform);
            _session=new EmberSession(()=>_source);
            _canvas=new EmberCanvas(()=>{});
        }

        [TearDown]
        public void Cleanup()
        {
            _session.Dispose();
            UnityEngine.Object.DestroyImmediate(_root);
        }

        [Test]
        public void OnlyCommittedStateEdgesExpire()
        {
            var fsm=_source.Fsm;
            fsm.Register(new Home());
            fsm.Register(new Overlay());
            fsm.Register(new Next());
            fsm.Start<Home>();
            Read();
            var home=_session.Capture().Current.Id;
            Assert.Zero(Flows.Count);
            fsm.RequestPush<Overlay>();
            Read();
            var overlay=_session.Capture().Current.Id;
            Check("Push",home,overlay);
            fsm.RequestPop();
            Read();
            Check("Pop",overlay,home);
            fsm.RequestTransitionTo<Next>(skipSceneLoad:true);
            Read();
            Check("TransitionTo",home,_session.Capture().Current.Id);
            Assert.True(_canvas.Animate(UnityEditor.EditorApplication.timeSinceStartup));
            Field(Flows[0],"Start").SetValue(Flows[0],-1d);
            Read();
            Assert.Zero(Flows.Count);
            Assert.False(_canvas.Animate(double.MaxValue));
        }

        [TestCase(false,false)]
        [TestCase(true,false)]
        [TestCase(true,true)]
        public void RouteRequiresBothEndpoints(bool popup,bool rebind)
        {
            var engine=_source.Engine;
            var context=engine.PageContext;
            var owner=Make(true);
            context.PushMainPage(owner);
            Read();
            long from=_session.Capture().Pages[0].Node.Id;
            var page=Make(false);
            if (popup) context.AddPopup(page);
            else context.PushMainPage(page);
            Read();
            Assert.Zero(Flows.Count);
            if (rebind) Call(owner.DataBinding,"Begin");
            engine.OpenPage(page,new EUIPageDef("test/route",0,popup ? PageType.Popup : PageType.MainPage),null);
            var queue=(Queue<Action>)Get(engine,"_pendingOperations");
            if (!popup) queue.Dequeue()(); // 暂停旧主页
            queue.Dequeue()();
            queue.Dequeue()();
            Read();
            if (rebind) { Assert.Zero(Flows.Count); return; }
            long to=_session.Capture().Pages[1].Node.Id;
            Check(popup ? "PushPopup" : "PushMain",from,to);
            Select(to);
            Assert.False(_session.Tracing);
            Call(_canvas,"ToggleTrace");
            Assert.True(_session.Tracing);
            Call(page,"SetModalInputBlocked",true);
            Read();
            Assert.AreEqual(1L,Get(_canvas,"_received"));
            if (popup) context.RemovePopup(page);
            else context.PopMainPage(page);
            Read();
            Assert.False(_session.Tracing);
            Assert.Null(Get(_canvas,"_history"));
            Check(popup ? "PopPopup" : "PopMain",to,from);
            Call(page.DataBinding,"Begin");
            Read();
            Assert.Zero(Flows.Count);
        }

        [Test]
        public void ExplicitPublisherTraceBoundedAndUnrelatedSilent()
        {
            var scene=_source.Scene=new EmberSceneManager();
            var managers=_source.Managers=new EmberManagerCollector();
            ((IList)Get(managers,"_managers")).Add(scene);
            Call(managers,"Report",scene,"Initialized");
            var page=Make(true);
            Read();
            Select(_session.Capture().ScenePublisher.Id);
            Assert.Null(Get(scene,"Publishing"));
            for (int i=0;i<10;i++)
            {
                Call(_canvas,"ToggleTrace");
                Assert.True(_session.Tracing);
                Call(_canvas,"ToggleTrace");
                Assert.Null(Get(scene,"Publishing"));
                Assert.Null(Get(_canvas,"_history"));
            }
            Call(_canvas,"ToggleTrace");
            for (int i=0;i<5000;i++) Call(page,"SetModalInputBlocked",i%2==0);
            Assert.Zero(_session.TracePending);
            var send=(Action<string,string,long>)Get(scene,"Publishing");
            for (int i=0;i<5000;i++) send("SceneLoaded","Attempt",i);
            Assert.AreEqual(904,_session.TraceLost);
            while (_session.TracePending>0) _canvas.Read(_session);
            Assert.AreEqual(4096L,Get(_canvas,"_received"));
            Assert.AreEqual(256,((Array)Get(_canvas,"_history")).Length);
            Assert.Zero(Flows.Count);
            Select(_session.Capture().Pages[0].Node.Id);
            send("SceneLoaded","Returned",1);
            Assert.Null(Get(_canvas,"_history"));
            Assert.False(_session.Tracing);
            Assert.Null(Get(scene,"Publishing"));
        }

        [Test]
        public void ChangeGapClearsPendingAndTrace()
        {
            var page=Make(true);
            Read();
            Select(_session.Capture().Pages[0].Node.Id);
            Call(_canvas,"ToggleTrace");
            Assert.True(_session.Tracing);
            _source.Engine.PageContext.PushMainPage(Make(false));
            Read();
            Assert.AreEqual(1,((IDictionary)Get(_canvas,"_pending")).Count);
            for (int i=0;i<70;i++) Call(_session,"Commit","PushMain",page,page,0L);
            Read();
            Assert.AreEqual(6,_session.ChangesLost);
            Assert.Zero(Flows.Count);
            Assert.Zero(((IDictionary)Get(_canvas,"_pending")).Count);
            Assert.Null(Get(_canvas,"_history"));
        }
        #endregion
    }
}
