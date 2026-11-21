using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Ember.Core;
using Ember.FeatureGate;
using Ember.FeatureGate.UI;
using Ember.UI;
using Ember.UIExtension;
using Game.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UniRx;
#if UNITY_EDITOR
using UnityEditor;
#endif
using Object = UnityEngine.Object;

namespace Game.FeatureGateSkillFixture.Tests
{
    public sealed class FeatureFixturePlayTests
    {
        private const string PREFAB = "Assets/GameResource/Resources/UI/Module/FeatureGateSkillFixture/Prefabs/FeatureGateFixturePage.prefab";
        private static string EVIDENCE => Environment.GetEnvironmentVariable("EMBER_UI_VALIDATION_EVIDENCE") is string root && !string.IsNullOrEmpty(root)
            ? Path.Combine(root, "feature-gate") : ".utmp/ember-workflow/20261120-ui-feature-gate/evidence";
        private static readonly EUIPageDef Definition = new(PREFAB, UILayer.Normal, PageType.MainPage);
        private readonly List<GameObject> _owned = new();
        private readonly Dictionary<FieldInfo, object> _previous = new();
        private EUIViewEngine _engine;
        private EUIManager _manager;
        private FeatureFixtureGateModule _module;
        private FixtureBuildingData _buildings;
        private FixtureQuestData _quests;
        private EUIPage _page;
        private FeatureGateFixturePage _logic;
        private string _stage;
        private readonly List<string> _trace = new();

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
        private static void Set(object instance, string field, object value) => instance.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
        private void Substitute<T>(T value) where T : class, new()
        {
            var field = typeof(EmberSingleton<T>).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            _previous[field] = field.GetValue(null); field.SetValue(null, value);
        }
        private void Tick() { ((IEmberUpdate)_engine).Update(); ((IEmberUpdate)_manager).Update(); }
        private void Record(string label)
        {
            _trace.Add($"{label}: visible={_logic?.PlayerVisible}, grey={_logic?.GreyEnabled}, bindings={_logic?.SlotCount}, upstream={_module.Gate.UpstreamSubscriptionCount}, buildingSubscriptions={_buildings.Subscriptions}, questSubscriptions={_quests.Subscriptions}, reads={_buildings.Reads}/{_quests.Reads}, callbacks={_logic?.PresentationUpdates}");
            Directory.CreateDirectory(EVIDENCE); File.WriteAllLines(EVIDENCE + "/play-stage-" + _stage + ".txt", _trace);
        }
        private IEnumerator Open()
        {
            _page = null; _manager.ShowMainPage(Definition, onComplete: page => _page = page);
            float deadline = Time.realtimeSinceStartup + 5;
            while (_page == null && Time.realtimeSinceStartup < deadline) { Tick(); yield return null; }
            Assert.NotNull(_page, "EUIManager failed to open the real center-generated Prefab.");
            _logic = _page.Logic as FeatureGateFixturePage; Assert.NotNull(_logic);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            yield return null;
            Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>(), "Fixture will not overwrite another FeatureGate owner.");
            _stage = File.ReadAllText(FeatureFixtureGateModule.FIXTURES + "/stage.txt").Trim();
            _buildings = new FixtureBuildingData(); _quests = new FixtureQuestData(); _buildings.Set("town-hall", 2);
            _module = new FeatureFixtureGateModule { Buildings = _buildings, Quests = _quests };
            ((IEmberModule)_module).OnInit(); ((IEmberModule)_module).OnInit(); Assert.AreEqual(1, _module.InitCount);
            _engine = new EUIViewEngine(); Substitute(_engine);
            var root = Go("FeatureFixtureUIRoot", typeof(RectTransform));
            var camera = Go("FeatureFixtureCamera", typeof(Camera)).GetComponent<Camera>(); camera.transform.position = new Vector3(0, 0, -1000);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(0.025f, 0.035f, 0.06f); camera.orthographic = true; camera.orthographicSize = 5; camera.farClipPlane = 3000;
            Set(_engine, "_uiRoot", root.transform); Set(_engine, "_uiCamera", camera); Set(_engine, "_pageContext", new EUIPageContext(_engine));
            Set(_engine, "_initialized", true); _engine.AutoAdjustCanvasScaler = false; _engine.ResourceProvider = new Provider(); _engine.TransitionHandler = new DefaultUITransitionHandler();
            _manager = new EUIManager(); Substitute(_manager);
            // Test host supplies only the UI engine dependency; real manager routing and page lifecycle remain unchanged.
            Set(_manager, "_viewEngine", _engine); Set(_manager, "_initialized", true);
            EUIBindingBridge.Register(); Go("FeatureFixtureEventSystem", typeof(EventSystem));
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_page != null && _page.GameObject) _page.Cleanup();
            if (_engine != null) ((IEmberManager)_engine).Destroy();
            if (_module != null) { ((IEmberModule)_module).OnDestroy(); _module.Gate.Dispose(); }
            foreach (var go in _owned) if (go) Object.Destroy(go);
            yield return null;
            foreach (var pair in _previous) pair.Key.SetValue(null, pair.Value);
            _previous.Clear(); _owned.Clear();
            Assert.AreEqual(0, _buildings?.Subscriptions ?? 0); Assert.AreEqual(0, _quests?.Subscriptions ?? 0);
        }

        [UnityTest]
        public IEnumerator RealEuiUnlockRelockAndRepeatLifecycle()
        {
            Assert.False(_module.Features.Query(FixtureFeatures.PLAYER_INFO).IsOpen); Assert.AreEqual(0, _buildings.Subscriptions);
            yield return Open(); Record("first-open");
            Assert.False(_logic.PlayerVisible); Assert.False(_logic.GreyEnabled); Assert.AreEqual(3, _logic.SlotCount);
            Assert.AreEqual(1, _module.FeatureCount); Assert.AreEqual(1, _buildings.Subscriptions); Assert.AreEqual(1, _quests.Subscriptions);
            var grey = _page.GameObject.transform.Find("m_LockedInfo").GetComponent<EUIButtonEx>();
            var plain = _page.GameObject.transform.Find("m_Plain").GetComponent<Button>();
            Assert.True(grey.interactable); Assert.False(plain.interactable);
            grey.onClick.Invoke(); Assert.AreEqual(1, _logic.LockedHints); Assert.AreEqual(0, _logic.BusinessOperations);
            int callbacks = _logic.PresentationUpdates, buildingReads = _buildings.Reads, questReads = _quests.Reads;
            _quests.Set("unrelated", true); _buildings.Set("unrelated", 99);
            Assert.AreEqual(callbacks, _logic.PresentationUpdates); Assert.AreEqual(buildingReads, _buildings.Reads); Assert.AreEqual(questReads, _quests.Reads);
            _quests.Set("q_intro", true); Assert.False(_logic.PlayerVisible); Assert.Greater(_logic.PresentationUpdates, callbacks);
            int threshold = _stage == "A" ? 3 : 5;
            _buildings.Set("town-hall", 3);
            if (_stage == "B")
            {
                Assert.False(_logic.PlayerVisible, "Changed table minimum must override original UI behavior.");
                _buildings.Set("town-hall", 5); Assert.False(_logic.PlayerVisible, "Additional table quest still required.");
                _quests.Set("q_extra", true);
            }
            Assert.True(_logic.PlayerVisible); Assert.True(_logic.GreyEnabled); Assert.True(plain.interactable);
            grey.onClick.Invoke(); Assert.AreEqual(1, _logic.BusinessOperations); Record("unlocked");
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(EVIDENCE + "/stage-" + _stage + "-open.png"); yield return null;
            _buildings.Set("town-hall", 1); Assert.False(_logic.PlayerVisible); Assert.False(_logic.TryBusinessEntry()); Assert.AreEqual(1, _logic.BusinessOperations); Record("relocked");
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(EVIDENCE + "/stage-" + _stage + "-locked.png"); yield return null;
            _manager.HidePageViewOnly(Definition); Tick(); yield return null; Assert.AreEqual(0, _buildings.Subscriptions);
            _buildings.Set("town-hall", threshold); _manager.ShowPageViewOnly(Definition); Tick(); yield return null; Assert.True(_logic.PlayerVisible); Assert.AreEqual(1, _buildings.Subscriptions);
            _engine.PausePage(_page); Tick(); _engine.ResumePage(_page); Tick(); Assert.AreEqual(1, _buildings.Subscriptions);
            var same = _page; yield return Open(); Assert.AreSame(same, _page); Assert.AreEqual(1, _buildings.Subscriptions);
            _logic.BindFeatureSlots(); _logic.BindFeatureSlots(); Assert.AreEqual(3, _logic.SlotCount); Assert.AreEqual(1, _buildings.Subscriptions);
            for (int i = 0; i < 3; i++)
            {
                var oldLogic = _logic; _manager.ClosePage(_page); Tick(); Tick(); yield return null;
                Assert.AreEqual(0, _buildings.Subscriptions); int oldCallbacks = oldLogic.PresentationUpdates;
                yield return Open(); Assert.AreEqual(1, _buildings.Subscriptions); Assert.AreEqual(3, _logic.SlotCount);
                _buildings.Set("town-hall", threshold + i + 1); Assert.AreEqual(oldCallbacks, oldLogic.PresentationUpdates);
            }
            Record("three-close-reopens");
            ((IEmberModule)_module).OnDestroy(); Assert.False(_logic.PlayerVisible); Assert.AreEqual(0, _buildings.Subscriptions);
            ((IEmberModule)_module).ResetModuleData(); ((IEmberModule)_module).OnInit(); Assert.True(_logic.PlayerVisible); Assert.AreEqual(1, _buildings.Subscriptions);
            Object.Destroy(_page.GameObject.transform.Find("m_PlayerInfo").gameObject); yield return null; Assert.AreEqual(2, _logic.SlotCount);
            _manager.ClosePage(_page); Tick(); Tick(); yield return null; Assert.AreEqual(0, _buildings.Subscriptions); Record("released");
        }
    }
}
