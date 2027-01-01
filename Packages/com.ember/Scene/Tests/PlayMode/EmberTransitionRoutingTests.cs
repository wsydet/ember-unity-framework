using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.Core;
using Ember.UI;
using Ember.UIExtension;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Ember.Scene.Tests
{
    /// <summary>真实页面、相机和加载包装器。仅资源来源与场景端口由内存夹具提供。</summary>
    public sealed class EmberTransitionRoutingTests : IEUIResourceProvider
    {
        #region 内部参数
        private const BindingFlags PRIVATE = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string PAGE = "test/route-page";
        private const string WIPE = "test/wipe";
        private readonly Dictionary<string, GameObject> _assets = new();
        private EUITransitionSettings _settings;
        private EUIManager _ui, _oldUI;
        private EUIViewEngine _engine, _oldEngine;
        private Func<SceneTransitionContext, Func<UniTask>, UniTask> _oldWrapper;
        private EUIPageDef _oldDefault;
        private bool _oldQuick;
        private GameObject _root;
        private UnityEngine.Camera _camera;
        private RenderTexture _target;
        private Texture2D _pixels;
        private Image _left, _right;
        private EUIPage _page;
        private Logic _logic;
        private bool _delay;
        private Action<GameObject> _pending;
        private int _loads, _releases;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private sealed class Host : MonoBehaviour, IEUITransitionHost
        {
            public RectTransform TransitionRoot => (RectTransform)transform;
            public GameObject TransitionBackground => transform.Find("White").gameObject;
            public EUITransitionSlot[] TransitionSlots => new[]
            {
                new EUITransitionSlot { Id = "custom", Effect = transform.Find("Selected").GetComponent<Visual>() }
            };
        }

        private sealed class Visual : MonoBehaviour, IEUIControlledTransitionEffect, IEUITransitionLifecycle
        {
            private Image Surface => GetComponent<Image>();
            public bool IsCovered => Surface.color == Color.green && isActiveAndEnabled;
            public bool HasActiveBlocks => Surface.color.a > 0f;
            internal int Ticks;
            internal float Enter, Exit;
            public void PrepareTransition(EUITransitionPlayback playback) => HideAllImmediate();
            public void HideAllImmediate() => Surface.color = Color.clear;
            public void ResetTransition() => HideAllImmediate();
            public void TickCovered(EUITransitionPlayback playback) { if (playback.DeltaTime > 0f) Ticks++; }
            public UniTask PlayEnterAsync(float duration = -1f) => throw new NotSupportedException();
            public UniTask PlayExitAsync(float duration = -1f) => throw new NotSupportedException();
            public async UniTask PlayEnterAsync(EUITransitionPlayback playback, float duration = -1f)
            {
                Enter = duration;
                await Step(playback);
                Surface.color = Color.green;
            }
            public async UniTask PlayExitAsync(EUITransitionPlayback playback, float duration = -1f)
            {
                Exit = duration;
                await Step(playback);
                HideAllImmediate();
            }

            private async UniTask Step(EUITransitionPlayback playback)
            {
                await UniTask.NextFrame(cancellationToken: playback.Cancellation);
                while (playback.IsPaused) await UniTask.NextFrame(cancellationToken: playback.Cancellation);
                Surface.color = new Color(0f, 1f, 0f, .5f);
                await UniTask.NextFrame(cancellationToken: playback.Cancellation);
            }
        }

        private sealed class Logic : EUILogic
        {
            internal int Custom, Init, Open, Show, Close;
            internal bool Quick;
            public override void OnInit() { Init = Time.frameCount; Quick = SkipFakeProgress; }
            public override void OnOpen(object args) => Open = Time.frameCount;
            public override void OnShow() => Show = Time.frameCount;
            public override void OnClose() => Close = Time.frameCount;
            public override UniTask OnCustomEnter() { Custom++; return UniTask.CompletedTask; }
            public override UniTask OnCustomExit() { Custom++; return UniTask.CompletedTask; }
        }

        private static T Swap<T>(T next) where T : class, new()
        {
            var field = typeof(EmberSingleton<T>).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
            var old = (T)field.GetValue(null);
            field.SetValue(null, next);
            return old;
        }

        private static Image Fill(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private void Block(string path, EUIBlockPreset preset)
        {
            var go = new GameObject(path, typeof(RectTransform));
            go.SetActive(false);
            _assets.Add(path, go);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            var block = go.AddComponent<EUITransitionBlock>();
            var type = block.GetType();
            type.GetField("_preset", PRIVATE).SetValue(block, preset);
#if UNITY_EDITOR
            type.GetMethod("ApplyPreset", PRIVATE).Invoke(block, null);
            type.GetMethod("ApplyCurvePreset", PRIVATE).Invoke(block, null);
#endif
            type.GetField("_blockColor", PRIVATE).SetValue(block, Color.green);
            type.GetField("_autoGridSize", PRIVATE).SetValue(block, false);
            type.GetField("_fixedColumns", PRIVATE).SetValue(block, preset == EUIBlockPreset.Custom ? 5 : 3);
        }

        private void Created(EUIPage page)
        {
            if (page.GameObject.GetComponent<Host>() == null) return;
            _page = page;
            _logic = new Logic();
            typeof(EUIPage).GetField("_logic", PRIVATE).SetValue(page, _logic);
            page.SetTransition(false, false, false, true, 0f, 0f);
        }

        private void Add(string name, string path, float duration)
        {
            _settings.Effects.Add(new EUITransitionDefinition
            {
                Name = name, Id = TransitionEffectId.NewId(), PrefabPath = path,
                Slot = path == null ? "custom" : null, EnterDuration = duration, ExitDuration = duration
            });
        }

        private void Select(int index)
        {
            _settings.Mappings[1].EffectId = _settings.Effects[index].Id;
            _ui.ApplyTransitionSettings(_settings);
        }

        private void Pump()
        {
            ((IEmberUpdate)_ui).Update();
            ((IEmberUpdate)_engine).Update();
        }

        private IEnumerator Until(Func<bool> done)
        {
            // 超时使用真实时间，不改变播放时钟。
            var deadline = Time.realtimeSinceStartup + 4f;
            while (!done() && Time.realtimeSinceStartup < deadline) { Pump(); yield return null; }
            Assert.IsTrue(done(), "转场未在 4 秒内完成");
        }

        private void Resize(int width, int height)
        {
            _camera.targetTexture = null;
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_pixels);
            _target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            _camera.targetTexture = _target;
            _pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        }

        private void SwapWorld(bool swapped)
        {
            _left.color = swapped ? Color.blue : Color.red;
            _right.color = swapped ? Color.red : Color.blue;
        }

        private int Capture(string directory, string phase, bool swapped, bool requireWorld, bool requireCover)
        {
            var previous = RenderTexture.active;
            int width = _target.width, height = _target.height;
            try
            {
                RenderTexture.active = _target;
                _pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                _pixels.Apply();
            }
            finally { RenderTexture.active = previous; }

            var pixels = _pixels.GetPixels32();
            int world = 0, cover = 0, bad = 0, edgeLeaks = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                int x = i % width, y = i / width;
                bool red = (x < width / 2) != swapped;
                int basis = red ? p.r : p.b;
                int unexpected = red ? p.b : p.r;
                // 允许线性或 gamma 空间的绿色混合，但禁止第三通道和暗帧。
                if (phase == "legacy-white")
                {
                    if (p.r < 247 || p.g < 247 || p.b < 247) bad++;
                }
                else if (unexpected > 8 || basis + p.g < 240) bad++;
                if (basis >= 247 && p.g <= 8) world++;
                if (basis <= 8 && p.g >= 247) cover++;
                else if (x == 0 || y == 0 || x == width - 1 || y == height - 1) edgeLeaks++;
            }

            var frame = Time.frameCount;
            File.WriteAllBytes(Path.Combine(directory, $"{frame:D6}.png"), _pixels.EncodeToPNG());
            var center = pixels[height / 2 * width + width / 2];
            var host = _page?.GameObject;
            var alpha = host ? Mathf.RoundToInt(_page.CanvasGroup.alpha * 255f) : -1;
            var background = host && host.GetComponent<Host>().TransitionBackground.activeInHierarchy;
            if (!File.Exists(Path.Combine(directory, "frames.csv")))
                File.WriteAllText(Path.Combine(directory, "frames.csv"),
                    "frame,phase,swapped,world,cover,bad,edgeLeaks,centerR,centerG,centerB,alpha,background,init,open,show,close\n");
            File.AppendAllText(Path.Combine(directory, "frames.csv"),
                $"{frame},{phase},{swapped},{world},{cover},{bad},{edgeLeaks},{center.r},{center.g},{center.b}," +
                $"{alpha},{background},{_logic?.Init},{_logic?.Open},{_logic?.Show},{_logic?.Close}\n");
            string where = $"{directory} frame={frame} phase={phase}";
            Assert.Zero(bad, where);
            if (requireWorld) Assert.AreEqual(pixels.Length, world, where);
            if (requireCover) Assert.AreEqual(pixels.Length, cover, where);
            return cover;
        }

        private sealed class Origin : EmberGameState
        {
            public override string ScenePath => "old";
            public override TransitionDescriptor[] GetEdges() =>
                new[] { new TransitionDescriptor(typeof(Destination), "next") { QuickSceneLoad = true } };
        }

        private sealed class Destination : EmberGameState
        {
            public override string ScenePath => "next";
        }

        private sealed class Scenes : IEmberTransitionScenes
        {
            public Action Loading;
            public bool Old = true, New;
            public bool IsSceneLoaded(string scene) => scene == "old" ? Old : New;
            public UniTask<EmberTransitionSceneLoad> LoadForTransitionAsync(string scene, CancellationToken cancellation)
            {
                Loading();
                New = true;
                return UniTask.FromResult(new EmberTransitionSceneLoad(true));
            }
            public UniTask UnloadForTransitionAsync(string scene)
            {
                if (scene == "old") Old = false;
                else New = false;
                return UniTask.CompletedTask;
            }
            public void SetCurrentScene(string scene) { }
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        public void LoadPrefabAsync(string path, Action<GameObject> callback)
        {
            _assets.TryGetValue(path, out var prefab);
            if (path != PAGE && prefab) _loads++;
            if (_delay && path == WIPE) _pending = callback;
            else callback(prefab);
        }

        public void Release(string path) { if (path != PAGE) _releases++; }

        [SetUp]
        public void Setup()
        {
            _oldWrapper = SceneCoordinator.WrapTransitionAsync;
            _oldDefault = EUIManager.DefaultLoadingPageDef;
            _oldQuick = EmberStateMachine.QuickSceneLoad;
            _root = new GameObject("Transition fixture", typeof(RectTransform));
            _camera = _root.AddComponent<UnityEngine.Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Color.black;
            _camera.allowHDR = _camera.allowMSAA = false;
            Resize(320, 180);
            var world = new GameObject("World", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
            world.transform.SetParent(_root.transform, false);
            world.renderMode = RenderMode.ScreenSpaceCamera;
            world.worldCamera = _camera;
            world.sortingOrder = -100;
            _left = Fill(world.transform, "Left", Color.red);
            _right = Fill(world.transform, "Right", Color.blue);
            _left.rectTransform.anchorMax = new Vector2(.5f, 1f);
            _right.rectTransform.anchorMin = new Vector2(.5f, 0f);

            _engine = new EUIViewEngine { ResourceProvider = this, AutoAdjustCanvasScaler = false };
            typeof(EUIViewEngine).GetField("_uiRoot", PRIVATE).SetValue(_engine, _root.transform);
            typeof(EUIViewEngine).GetField("_uiCamera", PRIVATE).SetValue(_engine, _camera);
            typeof(EUIViewEngine).GetField("_pageContext", PRIVATE).SetValue(_engine, new EUIPageContext(_engine));
            typeof(EUIViewEngine).GetField("_initialized", PRIVATE).SetValue(_engine, true);
            _ui = new EUIManager();
            _oldEngine = Swap(_engine);
            _oldUI = Swap(_ui);
            ((IEmberManager)_ui).Init();
            EUIManager.DefaultLoadingPageDef = new EUIPageDef(PAGE, UILayer.TopMost, PageType.TopMost);
            EUIManager.OnPageCreated += Created;
            var page = new GameObject("Curtain", typeof(RectTransform), typeof(CanvasGroup), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(Host));
            page.SetActive(false);
            _assets.Add(PAGE, page);
            Fill(page.transform, "White", Color.white);
            Fill(page.transform, "Decoy", Color.magenta).gameObject.AddComponent<Visual>();
            Fill(page.transform, "Selected", Color.yellow).gameObject.AddComponent<Visual>();
            Block(WIPE, EUIBlockPreset.SideWipe);
            Block("test/diamond", EUIBlockPreset.Diamond);
            Block("test/grid", EUIBlockPreset.Custom);
            _settings = ScriptableObject.CreateInstance<EUITransitionSettings>();
            Add("Soft", WIPE, .16f);
            Add("Fast", WIPE, .08f);
            Add("Diamond", "test/diamond", .12f);
            Add("CustomGrid", "test/grid", .12f);
            _settings.Effects[3].ShowBackground = true;
            Add("Slot", null, .25f);
            _settings.Mappings.Add(new EUITransitionMapping { Situation = TransitionSituation.Default, EffectId = _settings.Effects[0].Id });
            _settings.Mappings.Add(new EUITransitionMapping { Situation = TransitionSituation.Respawn });
            Select(0);
        }

        [TearDown]
        public void Cleanup()
        {
            EUIManager.OnPageCreated -= Created;
            ((IEmberManager)_ui).Destroy();
            ((IEmberManager)_engine).Destroy();
            SceneCoordinator.WrapTransitionAsync = _oldWrapper;
            EUIManager.DefaultLoadingPageDef = _oldDefault;
            EmberStateMachine.QuickSceneLoad = _oldQuick;
            Swap(_oldUI);
            Swap(_oldEngine);
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_pixels);
            Object.DestroyImmediate(_target);
            Object.DestroyImmediate(_settings);
            foreach (var asset in _assets.Values) Object.DestroyImmediate(asset);
            _assets.Clear();
            _loads = _releases = 0;
            _page = null;
            _logic = null;
            _pending = null;
            _delay = false;
        }

        [UnityTest]
        public IEnumerator RenderedFramesAcrossDelayedLoadReuseAndWorldSwap()
        {
            string run = Path.Combine(".utmp/ember-test-evidence/transition-routing", Guid.NewGuid().ToString("N"));
            var eof = new WaitForEndOfFrame();
            EUIPage first = null;
            bool swapped = false;
            for (int index = 0; index < _settings.Effects.Count; index++)
            {
                if (index == 2) Resize(180, 240);
                var definition = _settings.Effects[index];
                string folder = Path.Combine(run, definition.Name);
                Directory.CreateDirectory(folder);
                yield return eof;
                Capture(folder, "before", swapped, true, false);
                int frame = Time.frameCount;
                yield return null;
                _delay = index == 0;
                bool skip = index % 2 == 0;
                using var session = _ui.BeginCurtain(TransitionSituation.Respawn,
                    options: new EUICurtainOptions { SkipFakeProgress = skip, SkipCustomTransition = skip });
                Assert.AreEqual(definition.Id, session.EffectId);
                int held = 0, tail = 0;
                bool started = false, mixed = false;
                int full = _target.width * _target.height;
                int last = 0;
                var deadline = Time.realtimeSinceStartup + 5f;
                while (tail < 2)
                {
                    Pump();
                    yield return eof;
                    Assert.AreEqual(++frame, Time.frameCount, "逐帧凭证不能跳帧");
                    Assert.Less(Time.realtimeSinceStartup, deadline, folder);
                    var state = session.State;
                    bool covered = state == EUICurtainState.Covered;
                    bool revealed = state == EUICurtainState.Revealed;
                    int count = Capture(folder, state.ToString(), swapped,
                        !started || revealed || _delay, covered);
                    mixed |= count > 0 && count < full;
                    started = true;
                    if (state == EUICurtainState.Released)
                    {
                        session.RevealFinished.GetAwaiter().GetResult();
                        Assert.Fail("意外释放 " + folder);
                    }
                    if (covered)
                    {
                        Assert.AreEqual(full, last, "Covered 前一帧须已完全覆盖");
                        Assert.IsTrue(_page.CanvasGroup.blocksRaycasts);
                        Assert.AreEqual(definition.ShowBackground,
                            _page.GameObject.GetComponent<Host>().TransitionBackground.activeInHierarchy);
                        Assert.IsFalse(_page.GameObject.transform.Find("Decoy").gameObject.activeInHierarchy);
                        Assert.AreEqual(definition.Id, session.EffectId);
                        if (first == null) first = _page;
                        Assert.AreSame(first, _page, "相同宿主页应复用");
                        if (held == 0)
                        {
                            Select((index + 1) % _settings.Effects.Count);
                            swapped = !swapped;
                            SwapWorld(swapped);
                        }
                        held++;
                    }
                    if (revealed) tail++;
                    last = count;
                    yield return null;
                    if (_delay && _pending != null)
                    {
                        Select(2);
                        _delay = false;
                        _pending(_assets[WIPE]);
                        _pending = null;
                    }
                    else if (index == 0 && state == EUICurtainState.Covering && !_delay) Select(3);
                    if (held == 4 && covered) session.RevealAsync().Forget();
                }
                session.RevealFinished.GetAwaiter().GetResult();
                Assert.AreEqual(4, held);
                Assert.AreEqual(skip, _logic.Quick);
                Assert.AreEqual(skip ? 0 : 2, _logic.Custom);
                Assert.IsFalse(_page.GameObject.activeInHierarchy);
                Assert.IsNull(_page.GameObject.transform.Find("Curtain Input"));
                Assert.Zero(_engine.ActivePages.Count);
                Assert.AreEqual(_loads, _releases);
                if (index == 0) Assert.IsTrue(mixed, "侧扫必须包含部分覆盖帧");
            }

            // 对照组使用同一个缓存页面，禁用测试用干扰图层，只保留声明的白底。
            foreach (var effect in first.GameObject.GetComponentsInChildren<Visual>(true))
                effect.gameObject.SetActive(false);
            using var legacy = _ui.BeginCurtain(EUIManager.DefaultLoadingPageDef);
            yield return Until(() => legacy.Covered.Status != UniTaskStatus.Pending);
            legacy.Covered.GetAwaiter().GetResult();
            Assert.AreSame(first, _page);
            yield return eof;
            Capture(run, "legacy-white", swapped, false, false);
            yield return null;
            var close = legacy.RevealAsync();
            yield return Until(() => close.Status != UniTaskStatus.Pending);
            close.GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator PausedSlotUsesOriginalInstanceAndOverrideUntilRelease()
        {
            Select(4);
            using var session = _ui.BeginCurtain(TransitionSituation.Respawn,
                options: new EUICurtainOptions { InitiallyPaused = true, EnterDuration = .4f });
            Assert.Throws<InvalidOperationException>(() => _ui.BeginCurtain(TransitionSituation.Default));
            yield return Until(() => _logic?.Show > 0);
            yield return null;
            Assert.AreEqual(UniTaskStatus.Pending, session.Covered.Status);
            var visual = _page.GameObject.transform.Find("Selected").GetComponent<Visual>();
            Assert.AreEqual(.4f, visual.Enter);
            Select(1);
            session.SetPaused(false);
            yield return Until(() => session.Covered.Status != UniTaskStatus.Pending);
            session.Covered.GetAwaiter().GetResult();
            Assert.IsTrue(visual.IsCovered);
            session.SetPaused(true);
            int ticks = visual.Ticks;
            yield return null;
            yield return null;
            Assert.AreEqual(ticks, visual.Ticks);
            session.SetPaused(false);
            yield return Until(() => visual.Ticks > ticks);
            var reveal = session.RevealAsync();
            yield return Until(() => reveal.Status != UniTaskStatus.Pending);
            reveal.GetAwaiter().GetResult();
            Assert.AreEqual(.25f, visual.Exit);
            Assert.IsFalse(visual.HasActiveBlocks);
            Assert.Zero(_loads);
        }

        [UnityTest]
        public IEnumerator BackgroundAboveSlotFailsBeforeCoveredAndCorrectedOrderCanReopen()
        {
            _settings.Effects[4].ShowBackground = true;
            Select(4);
            var host = _assets[PAGE].transform;
            var background = host.Find("White");
            var selected = host.Find("Selected");
            Assert.Less(background.GetSiblingIndex(), selected.GetSiblingIndex(), "合法背景须先绘制");
            background.SetAsLastSibling();
            using var failed = _ui.BeginCurtain(TransitionSituation.Respawn);
            yield return Until(() => failed.Covered.Status != UniTaskStatus.Pending);
            Assert.AreEqual(UniTaskStatus.Faulted, failed.Covered.Status);
            Assert.Throws<InvalidOperationException>(() => failed.Covered.GetAwaiter().GetResult());
            Assert.Zero(_engine.ActivePages.Count);

            background.SetAsFirstSibling();
            if (_page?.GameObject) _page.GameObject.transform.Find("White").SetAsFirstSibling();
            using var corrected = _ui.BeginCurtain(TransitionSituation.Respawn);
            yield return Until(() => corrected.Covered.Status != UniTaskStatus.Pending);
            corrected.Covered.GetAwaiter().GetResult();
            var instance = _page.GameObject.transform;
            Assert.Less(instance.Find("White").GetSiblingIndex(), instance.Find("Selected").GetSiblingIndex());
            Assert.IsTrue(instance.Find("White").gameObject.activeInHierarchy);
            Assert.IsTrue(instance.Find("Selected").GetComponent<Visual>().IsCovered);
            var reveal = corrected.RevealAsync();
            yield return Until(() => reveal.Status != UniTaskStatus.Pending);
            reveal.GetAwaiter().GetResult();
            Assert.Zero(_engine.ActivePages.Count);
        }

        [UnityTest]
        public IEnumerator LateAssetAfterCancelAndMissingAssetCannotCoverOrLockNextOwner()
        {
            _delay = true;
            using var old = _ui.BeginCurtain(TransitionSituation.Respawn);
            yield return Until(() => _pending != null);
            old.Cancel();
            Assert.AreEqual(UniTaskStatus.Canceled, old.Covered.Status);
            _settings.Effects[0].PrefabPath = "test/missing";
            Select(0);
            using var failed = _ui.BeginCurtain(TransitionSituation.Respawn);
            yield return Until(() => failed.Covered.Status != UniTaskStatus.Pending);
            Assert.AreEqual(UniTaskStatus.Faulted, failed.Covered.Status);
            Assert.Zero(_engine.ActivePages.Count);
            Select(4);
            using var next = _ui.BeginCurtain(TransitionSituation.Respawn);
            _pending(_assets[WIPE]);
            yield return Until(() => next.Covered.Status != UniTaskStatus.Pending);
            next.Covered.GetAwaiter().GetResult();
            Assert.AreEqual(1, _releases);
            next.Cancel();
            yield return null;
            Assert.Zero(_engine.ActivePages.Count);
            Assert.IsFalse(_page.GameObject && _page.GameObject.activeInHierarchy);
        }

        [UnityTest]
        public IEnumerator FailedRevisionRetainsPublishedRouteAndLegacyLoadingSurvivesWorkFailure()
        {
            Select(4);
            _settings.Mappings.RemoveAt(0);
            Assert.Throws<InvalidOperationException>(() => _ui.ApplyTransitionSettings(_settings));
            bool ranCovered = false;
            var work = _ui.RunWithLoadingAsync(TransitionSituation.Respawn, null, () =>
            {
                ranCovered = _page.GameObject.transform.Find("Selected").GetComponent<Visual>().IsCovered;
                throw new InvalidOperationException("work");
            });
            yield return Until(() => work.Status != UniTaskStatus.Pending);
            Assert.AreEqual("work", Assert.Throws<InvalidOperationException>(() => work.GetAwaiter().GetResult()).Message);
            Assert.IsTrue(ranCovered);
            Assert.Zero(_engine.ActivePages.Count);
            _ui.ClearTransitionSettings();
            Assert.Throws<InvalidOperationException>(() => _ui.BeginCurtain(TransitionSituation.Default));
            var legacy = _ui.RunLoadingPage(EUIManager.DefaultLoadingPageDef);
            yield return Until(() => legacy.Status != UniTaskStatus.Pending);
            legacy.GetAwaiter().GetResult();
            Assert.AreEqual(2, _logic.Custom);
            Assert.Zero(_loads);
            Assert.Zero(_engine.ActivePages.Count);
        }

        [UnityTest]
        public IEnumerator QuickSceneUsesSelectedVisualBeforeCommit()
        {
            Select(4);
            _ui.SceneSituationSelector = request => TransitionSituation.Respawn;
            bool opened = false, quick = false, covered = false;
            var scenes = new Scenes { Loading = () =>
            {
                opened = _page.IsOpened;
                quick = _logic.Quick;
                covered = _page.GameObject.transform.Find("Selected").GetComponent<Visual>().IsCovered;
            }};
            var runner = new EmberSceneTransitionRunner(scenes);
            var fsm = new EmberStateMachine();
            fsm.Register(new Origin());
            fsm.Register(new Destination());
            fsm.Start<Origin>();
            fsm.OnSceneTransitionAsync = request =>
                SceneCoordinator.WrapTransitionAsync(request, () => runner.RunAsync(request));
            var operation = fsm.RequestTransitionTo<Destination>();
            yield return Until(() => operation.Completion.IsCompleted);
            Assert.AreEqual(EmberTransitionStatus.Completed, operation.Completion.Result.Status);
            Assert.IsTrue(opened, "加载前宿主页需要已打开");
            Assert.IsTrue(quick, "快速边应在页面初始化前跳过模拟进度");
            Assert.IsTrue(covered, "加载前须由指定槽完成遮挡");
            Assert.IsTrue(operation.CanInteract);
            Assert.IsTrue(scenes.New);
            Assert.IsFalse(scenes.Old);
            Assert.IsFalse(EmberStateMachine.QuickSceneLoad);
            Assert.Zero(_engine.ActivePages.Count);
        }
        #endregion
    }
}
