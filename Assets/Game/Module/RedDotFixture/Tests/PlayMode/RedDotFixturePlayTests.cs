using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Ember.Core;
using Ember.Core.Fsm;
using Ember.FeatureGate;
using Ember.FeatureGate.UI;
using Ember.RedDot;
using Ember.RedDot.FeatureGate;
using Ember.RedDot.UI;
using Ember.UI;
using Ember.UIExtension;
using Game.UI;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Game.RedDotFixture.Tests
{
    public sealed class RedDotFixturePlayTests
    {
        private const string PREFAB = "Assets/GameResource/Resources/UI/Module/RedDotFixture/Prefabs/RedDotFixturePage.prefab";
        private static string EVIDENCE => Environment.GetEnvironmentVariable("EMBER_UI_VALIDATION_EVIDENCE") is string root && !string.IsNullOrEmpty(root)
            ? Path.Combine(root, "red-dot") : ".utmp/ember-workflow/20261120-ui-red-dot/evidence/implementation";
        private static readonly EUIPageDef Definition = new(PREFAB, UILayer.Normal, PageType.MainPage);
        private readonly List<GameObject> _owned = new();
        private readonly Dictionary<FieldInfo, object> _previous = new();
        private readonly List<string> _trace = new();
        private EUIViewEngine _engine;
        private EUIManager _manager;
        private RedDotFixtureModule _module;
        private InboxRead _inbox;
        private ObjectiveRead _objectives;
        private EUIPage _page;
        private RedDotFixturePage _logic;

        private sealed class Provider : IEUIResourceProvider
        {
            public void LoadPrefabAsync(string path, Action<GameObject> loaded)
            {
#if UNITY_EDITOR
                loaded(AssetDatabase.LoadAssetAtPath<GameObject>(path));
#else
                loaded(null);
#endif
            }
            public void Release(string path) { }
        }
        private GameObject Go(string name, params Type[] components) { var go = new GameObject(name, components); _owned.Add(go); return go; }
        private void Set(object instance, string field, object value) => instance.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
        private void Substitute<T>(T value) where T : class, new()
        {
            var field = typeof(EmberSingleton<T>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            _previous[field] = field.GetValue(null); field.SetValue(null, value);
        }
        private void Tick() { ((IEmberUpdate)_engine).Update(); ((IEmberUpdate)_manager).Update(); }
        private void Record(string label)
        {
            _trace.Add($"{label}: page={_page?.State}, slots={_logic?.SlotCount}, rowSlots={_logic?.RowLogic?.SlotCount}, inboxVisible={_logic?.InboxVisible}, inboxText={_logic?.InboxNumberText}, rowText={_logic?.RowLogic?.NumberText}, total={_module.Engine.Query(RedDotFixtureModule.Root).TotalCount}, observers={_module.Engine.ObserverCount}, inboxSubscriptions={_inbox.Subscriptions}, objectiveSubscriptions={_module.ObjectiveSource.Subscriptions}");
            Directory.CreateDirectory(EVIDENCE); File.WriteAllLines(EVIDENCE + "/play-trace.txt", _trace);
        }
        private IEnumerator Open(object args = null)
        {
            _page = null; _manager.ShowMainPage(Definition, args, page => _page = page);
            float deadline = Time.realtimeSinceStartup + 5;
            while (_page == null && Time.realtimeSinceStartup < deadline) { Tick(); yield return null; }
            Assert.NotNull(_page, "Real EUIManager must open center-generated Prefab.");
            _logic = _page.Logic as RedDotFixturePage; Assert.NotNull(_logic); Assert.NotNull(_logic.RowLogic);
        }
        [UnitySetUp] public IEnumerator SetUp()
        {
            yield return null;
            Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>()); Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
            _trace.Clear(); _inbox = new(); _objectives = new();
            _inbox.Set("a", new(160)); _inbox.Set("max-a", new(3)); _inbox.Set("max-b", new(5));
            _objectives.Set("reward", new(2, specialMarker: new("claim")));
            _module = new() { Inbox = _inbox, Objectives = _objectives }; ((IEmberModule)_module).OnInit();
            _engine = new EUIViewEngine(); Substitute(_engine);
            var root = Go("RedDotFixtureUIRoot", typeof(RectTransform));
            var camera = Go("RedDotFixtureCamera", typeof(Camera)).GetComponent<Camera>(); camera.transform.position = new(0, 0, -1000);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new(0.025f, 0.035f, 0.06f); camera.orthographic = true; camera.orthographicSize = 5; camera.farClipPlane = 3000;
            Set(_engine, "_uiRoot", root.transform); Set(_engine, "_uiCamera", camera); Set(_engine, "_pageContext", new EUIPageContext(_engine)); Set(_engine, "_initialized", true);
            _engine.AutoAdjustCanvasScaler = false; _engine.ResourceProvider = new Provider(); _engine.TransitionHandler = new DefaultUITransitionHandler();
            _manager = new EUIManager(); Substitute(_manager); Set(_manager, "_viewEngine", _engine); Set(_manager, "_initialized", true);
            EUIBindingBridge.Register(); Go("RedDotFixtureEventSystem", typeof(EventSystem));
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            if (_page != null && _page.GameObject) _page.Cleanup();
            if (_engine != null) ((IEmberManager)_engine).Destroy();
            if (_module != null) { ((IEmberModule)_module).OnDestroy(); _module.Engine.Dispose(); }
            _inbox?.Dispose(); foreach (var go in _owned) if (go) Object.Destroy(go);
            yield return null;
            foreach (var pair in _previous) pair.Key.SetValue(null, pair.Value); _previous.Clear(); _owned.Clear();
            Assert.AreEqual(0, _inbox?.Subscriptions ?? 0); Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>());
            Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
        }
        [UnityTest] public IEnumerator RealPageAndItemSharedStateLifecycleAndExtensions()
        {
            yield return Open(); Record("first-open-without-historical-events");
            Assert.AreEqual("99+", _logic.InboxNumberText); Assert.AreEqual("99+", _logic.RowLogic.NumberText);
            Assert.AreEqual("!", _logic.ObjectiveSpecialText); Assert.AreEqual("5", _logic.MaximumNumberText);
            Assert.AreEqual(8, _module.Engine.Query(RedDotFixtureModule.Max).TotalCount); Assert.AreEqual(170, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount);
            Assert.AreEqual(1, _inbox.Subscriptions); Assert.AreEqual(1, _module.ObjectiveSource.Subscriptions); Assert.AreEqual(5, _module.Engine.ObserverCount);
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(EVIDENCE + "/eui-initial-number-special-max.png"); yield return null;
            _inbox.Set("a", EmberRedDotValue.Empty); Assert.False(_logic.InboxVisible); Assert.False(_logic.RowLogic.BadgeVisible);
            _inbox.Set("a", new(4)); Assert.True(_logic.InboxVisible); Assert.True(_logic.RowLogic.BadgeVisible); Assert.AreEqual("4", _logic.InboxNumberText);
            var row = _logic.Row; var rowLogic = _logic.RowLogic;
            var oldLease = rowLogic.SetEntity(new(_module.RedDots, RedDotFixtureModule.InboxA));
            var currentLease = rowLogic.SetEntity(new(_module.RedDots, RedDotFixtureModule.InboxB)); oldLease.Dispose(); Assert.AreEqual(1, rowLogic.SlotCount); Assert.False(rowLogic.BadgeVisible);
            _inbox.Set("b", EmberRedDotValue.Text("fresh")); Assert.True(rowLogic.BadgeVisible); Assert.AreEqual("NEW", rowLogic.MarkerText);
            row.Hide(); _inbox.Set("b", new(7)); row.Show(); Assert.AreEqual("7", rowLogic.NumberText); Assert.AreEqual(1, rowLogic.InitCount);
            row.ResetForPool(); Assert.AreEqual(0, rowLogic.SlotCount); Assert.AreEqual(4, _module.Engine.ObserverCount);
            row.BeginUse(new RedDotFixtureRowData(_module.RedDots, RedDotFixtureModule.InboxA)); row.Show(); currentLease.Dispose();
            Assert.AreEqual("4", rowLogic.NumberText); Assert.AreEqual(1, rowLogic.InitCount); Assert.AreEqual(2, rowLogic.OpenCount);
            Record("item-rebind-hide-pool-reborrow");
            _manager.HidePageViewOnly(Definition); Tick(); Assert.AreEqual(0, _module.Engine.ObserverCount); Assert.AreEqual(1, _inbox.Subscriptions);
            _inbox.Set("a", new(6)); _manager.ShowPageViewOnly(Definition); Tick(); Assert.AreEqual("6", _logic.InboxNumberText); Assert.AreEqual("6", rowLogic.NumberText);
            _engine.PausePage(_page); Tick(); _inbox.Set("a", new(8)); _engine.ResumePage(_page); Tick(); Assert.AreEqual("8", _logic.InboxNumberText);
            var firstPage = _page; var firstLogic = _logic; yield return Open(RedDotFixtureModule.InboxB);
            Assert.AreSame(firstPage, _page); Assert.AreSame(firstLogic, _logic); Assert.AreEqual("7", _logic.InboxNumberText); Assert.AreEqual("7", _logic.RowLogic.NumberText);
            // Direct real IEUIView Closed -> Reopen exercises reuse before engine Cleanup.
            ((IEUIView)_page).PlayHide(); Assert.AreEqual(PageState.Closed, _page.State); _engine.ReopenPage(_page, RedDotFixtureModule.InboxA); Tick();
            Assert.AreSame(firstLogic, _page.Logic); Assert.AreEqual("8", _logic.InboxNumberText); Assert.AreEqual(5, _module.Engine.ObserverCount);
            ((IEmberModule)_module).ResetModuleData(); Assert.False(_logic.InboxVisible); Assert.AreEqual(0, _inbox.Subscriptions);
            ((IEmberModule)_module).OnInit(); Assert.True(_logic.InboxVisible); Assert.AreEqual(1, _inbox.Subscriptions); Record("module-reset-reactivate");
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(EVIDENCE + "/eui-restored.png"); yield return null;
            for (int i = 0; i < 2; ++i)
            {
                var previousPage = _page; var previousLogic = _logic; _manager.ClosePage(_page); Tick(); Tick(); yield return null;
                Assert.AreEqual(0, _module.Engine.ObserverCount); Assert.AreEqual(1, _inbox.Subscriptions);
                yield return Open(); Assert.AreSame(previousPage, _page, "Engine should reuse cached GameObject/page.");
                Assert.AreNotSame(previousLogic, _logic, "Cleanup disposes Logic even when GameObject is cached.");
                Assert.AreEqual(5, _module.Engine.ObserverCount); Assert.AreEqual("8", _logic.InboxNumberText);
            }
            _inbox.Set("a", EmberRedDotValue.Empty); Object.Destroy(_logic.InboxBadge); yield return null;
            Assert.AreEqual(3, _logic.SlotCount); Assert.AreEqual(4, _module.Engine.ObserverCount); Record("destroy-hidden-target-released-own-slot");
        }

        private sealed class FeatureModel : IDisposable
        {
            internal bool Open, Ready = true;
            internal readonly Subject<EmberConditionChange> Changes = new();
            internal readonly EmberConditionDependency Key = new("eligibility", "entry", "open");
            internal void Notify() => Changes.OnNext(new(Key));
            public void Dispose() => Changes.Dispose();
        }
        [UnityTest] public IEnumerator NeverActivatedBadgeDestructionReleasesOnlyItsSlot()
        {
            yield return Open();
            var never = new GameObject("NeverActivatedBadge", typeof(RectTransform)); never.transform.SetParent(_page.GameObject.transform, false); never.SetActive(false);
            using var scope = new EUIRedDotBindingScope(_module.RedDots, _page.GameObject);
            scope.Bind("never", RedDotFixtureModule.InboxB, new EUIRedDotTarget(never)); scope.Resume();
            Assert.False(never.activeInHierarchy); Assert.AreEqual(6, _module.Engine.ObserverCount);
            Object.Destroy(never);
            // Unity destruction and UniRx's never-Awake monitor both run at frame boundaries.
            // Allow the monitor's first scheduling yield, then require release within three frames.
            for (int frame = 0; frame < 3 && scope.BindingCount != 0; ++frame) yield return new WaitForEndOfFrame();
            yield return null;
            Assert.AreEqual(0, scope.BindingCount); Assert.AreEqual(5, _module.Engine.ObserverCount);
        }
        [UnityTest] public IEnumerator RealFeatureGateCompositionSuppressAndContainerOnlyHide()
        {
            yield return Open(); using var model = new FeatureModel(); using var gate = new EmberFeatureGate();
            var featureId = new EmberFeatureId("fixture-entry"); var registry = new EmberConditionSourceRegistry();
            registry.Register(new EmberConditionSource<FeatureModel>("eligibility", model, () => model.Ready, model.Changes));
            var condition = new EmberObservedConditionDefinition("eligible", "Eligible", Array.Empty<EmberConditionParameterSpec>(),
                _ => new EmberObservedLeafPlan(new[] { model.Key }, context =>
                {
                    if (!context.TryGet<FeatureModel>("eligibility", out var read, out var diagnostic)) return EmberConditionLeafState.FromDiagnostic(diagnostic);
                    return new(read.Open, "open");
                }));
            Assert.True(gate.Activate(new[] { new EmberFeatureDefinition(featureId, new("root", new EmberConditionNode("root", "eligible"))) }, new[] { condition }, registry).Succeeded);
            using var counts = new EmberRedDotManualSource("counts"); counts.Set("a", new(7)); counts.Set("healthy", new(4));
            var nodes = new[] { new EmberRedDotNodeDefinition(RedDotFixtureModule.Root), new(RedDotFixtureModule.InboxA, RedDotFixtureModule.Root), new(RedDotFixtureModule.Objective, RedDotFixtureModule.Root) };
            var contributions = new[] { new EmberRedDotContributionDefinition(new("a"), RedDotFixtureModule.InboxA, "counts", "a"), new(new("healthy"), RedDotFixtureModule.Objective, "counts", "healthy") };
            var definition = new EmberRedDotDefinition(nodes, contributions);
            var decorator = new EmberFeatureRedDotSource(counts, gate, new[] { new KeyValuePair<string, EmberFeatureId>("a", featureId) });
            Assert.True(_module.Engine.Activate(definition, new[] { decorator }).Succeeded);
            Assert.False(_logic.InboxVisible); Assert.AreEqual(4, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount);
            model.Open = true; model.Notify(); Assert.True(_logic.InboxVisible); Assert.AreEqual("7", _logic.InboxNumberText); Assert.AreEqual(11, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount);
            model.Ready = false; model.Notify(); Assert.False(_logic.InboxVisible); Assert.AreEqual(4, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount);
            model.Ready = true; model.Notify(); Assert.True(_logic.InboxVisible);
            model.Open = false; model.Notify(); Assert.False(_logic.InboxVisible); Assert.AreEqual(7, counts.Read("a").Value.Count);
            model.Open = true; model.Notify(); Assert.True(_logic.InboxVisible);
            // Explicit alternative: hide an outer entry container; raw red-dot parent still includes its contribution.
            Assert.True(_module.Engine.Activate(definition, new[] { counts }).Succeeded);
            using var features = new EUIFeatureBindingScope(gate, _page.GameObject);
            var rowContainer = _page.GameObject.transform.Find("m_RowHost").gameObject;
            features.Bind("row-entry", featureId, new EUIFeatureTarget(rowContainer), EUIFeaturePresentation.Hide); features.Resume();
            int observers = _module.Engine.ObserverCount; model.Open = false; model.Notify();
            Assert.False(rowContainer.activeSelf); Assert.True(_logic.RowLogic.BadgeVisible); Assert.AreEqual(observers, _module.Engine.ObserverCount);
            Assert.AreEqual(11, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount);
            counts.Set("a", new(9)); model.Open = true; model.Notify(); Assert.True(rowContainer.activeSelf); Assert.AreEqual("9", _logic.RowLogic.NumberText);
            Assert.AreEqual(13, _module.Engine.Query(RedDotFixtureModule.Root).TotalCount); Record("real-featuregate-both-explicit-policies");
            yield return null;
        }
    }
}
