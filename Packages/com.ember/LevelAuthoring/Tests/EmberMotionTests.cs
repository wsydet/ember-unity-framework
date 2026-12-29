using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using Ember.LevelAuthoring.MotionExample;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Trial = Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>只在无配置、无活动工作台的维护仓显式启动。沿用示例的输入、存储、物理及提交。</summary>
    public sealed class EmberMotionTests
    {
        #region 内部参数
        private static EmberExtensionTestScope _scope;
        private static Source _source;
        private static IEmberWorkspaceRegistration _token;
        private static IEmberWorkspaceRegistration _first, _last;
        private static readonly System.Text.StringBuilder Frames = new();
        private static EmberLevelWorkbench _room, _world, _tools;
        private static World Replica => _source?.world;
        private static readonly Vector2 Start = new(4, 4);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        // 两个登记夹住示例的采样与 Guides 叠加，计时包括宿主跨登记派发。
        private sealed class Timing : IEmberWorkspaceFrames, IEmberWorkspacePanel
        {
            private static long _sampleStart, _drawStart;
            private static int _sampleFrame;
            private static double _sampleCost;
            private static Vector2 _feet, _platform;
            private readonly bool _before;
            private static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
            private static double Micros(long t) => (Now - t) * 1e6 / System.Diagnostics.Stopwatch.Frequency;
            internal Timing(bool before) => _before = before;

            public EmberWorkspaceStamp Sample(EmberWorkspaceContext context, out object pose)
            {
                pose = null;
                if (_before) _sampleStart = Now;
                else if (context.Phase == EmberMakingPhase.Running && Replica?.Camera)
                {
                    _sampleCost = Micros(_sampleStart);
                    _sampleFrame = context.Stamp.Frame;
                    _feet = Replica.Feet;
                    _platform = Replica.Platform.center;
                }
                return context.Stamp;
            }

            public EmberWorkspaceItem Describe(EmberWorkspaceContext context, EmberWorkspaceBlock block) =>
                block == EmberWorkspaceBlock.Guides ? new EmberWorkspaceItem("") : default;

            public bool Draw(EmberWorkspaceContext context, EmberWorkspaceBlock block, EmberWorkspaceCommands commands) => false;

            public bool Draw(EmberWorkspaceContext context, EmberWorkspaceBlock block, object pose)
            {
                if (_before) _drawStart = Now;
                else if (context.Phase == EmberMakingPhase.Running && Frames.Length < 65536)
                {
                    var cost = Micros(_drawStart);
                    Frames.AppendLine(FormattableString.Invariant(
                        $"{_sampleFrame},{context.Stamp.Frame},{_sampleCost:F1},{cost:F1},{_feet.x:F3},{_feet.y:F3},{_platform.x:F3},{_platform.y:F3},{context.White}"));
                }
                return false;
            }
        }

        private sealed class Source : EmberWorkbenchSample, IEmberIndependentMakingSource
        {
            internal World world;
            internal Source() : base("-motion-" + Guid.NewGuid().ToString("N")) { }
            internal override EmberSampleWorld CreateWorld() => world = new World();

            public override Shape[] Shapes(Document doc, ViewContext view)
            {
                var shapes = base.Shapes(doc, view);
                foreach (var shape in shapes.Where(s => s.ownerId == "提示" && !s.visual))
                {
                    var r = Bounds(shape.paths.Single());
                    Contour Strip(float x) => new() { points = new[] { new Vector2(x, r.y),
                        new Vector2(x + r.width / 3, r.y), new Vector2(x + r.width / 3, r.yMax), new Vector2(x, r.yMax) } };
                    shape.paths = new[] { Strip(r.x), Strip(r.xMax - r.width / 3) };
                }
                return shapes;
            }

            IEmberMakingWorld IEmberMakingSource.Acquire(EmberLevelTrialRequest request, RoomKey key,
                Document doc, EmberMakingStart start, EmberCanvasDisplay display)
            {
                var result = Acquire(request, key, doc, start, display);
                try { world.Install(display, doc); return result; }
                catch { result.Dispose(); throw; }
            }

            internal EmberMotionExample.Motion? ReadMotion(EmberWorkspaceContext context)
            {
                if (world == null || context.Stamp.Source != Id || !Ready(context.Stamp.Request) ||
                    context.Stamp.Slot != ActiveSlot || !world.Current(context.Stamp.Request, context.Key)) return null;
                return new EmberMotionExample.Motion(world.Feet, world.Platform, world.Generation);
            }
        }

        private sealed class World : EmberSampleWorld, IEmberMakingWorld, IEmberMakingDisplayTarget
        {
            private IDisposable _platform, _pause;
            private Vector2 _origin;
            private Sprite _idle, _stride;
            private float _elapsed;
            private int _frame;
            private bool _white;
            internal bool rejectPause, rejectPublish;
            internal int Generation { get; private set; }
            public long DisplayGeneration { get; set; } = 1;
            internal Vector2 Feet => (Vector2)Actor.transform.position - _origin - Vector2.up * .75f;
            private BoxCollider2D _collider;
            internal Rect Platform => new((Vector2)_collider.bounds.min - _origin, _collider.bounds.size);

            internal void Install(EmberCanvasDisplay display, Document doc)
            {
                _origin = doc.localToWorld.MultiplyPoint3x4(Vector3.zero);
                _idle = Actor.sprite;
                var texture = EmberWorkbenchSample.Texture(true);
                for (int y = 0; y < 3; y++)
                for (int x = 2; x <= 13; x++)
                    texture.SetPixel(x, y, x == 3 || x == 12 ? Color.white : Color.clear);
                texture.Apply();
                _stride = Sprite.Create(texture, new Rect(0, 0, 16, 16), Vector2.one * .5f, 16);
                _collider = Camera.gameObject.scene.GetRootGameObjects().Single(x => x.name == "台面").GetComponent<BoxCollider2D>();
                _platform = EmberMotionExample.Platform(display, "台面", () => Platform,
                    _collider.GetComponentInChildren<SpriteRenderer>().sprite.texture);
                EditorApplication.update += Animate;
            }

            private void Animate()
            {
                if (!Actor || !_collider || !EditorApplication.isPlaying || _frame == Time.frameCount || OwnsPause(_pause)) return;
                _frame = Time.frameCount;
                // 与示例唯一的 Step 共用游戏时间，暂停时平台和动画都冻结。
                _elapsed += Mathf.Min(Time.deltaTime, .033f);
                Actor.sprite = (int)(_elapsed * 8) % 2 == 0 ? _idle : _stride;
                _collider.transform.position = _origin + new Vector2(5 + Mathf.Sin(_elapsed * 2), 8.95f);
                Physics2D.SyncTransforms();
            }

            public override bool Supports(Part p) => p.id != "台面" && base.Supports(p);

            public override void Reset(Document current, EmberMakingStart start)
            {
                base.Reset(current, start);
                Generation++;
                _elapsed = 0;
                if (_idle) Actor.sprite = _idle;
                if (_collider) _collider.transform.position = _origin + new Vector2(5, 8.95f);
            }

            public override void Display(Scope scope, bool white)
            {
                base.Display(scope, white);
                _white = white;
            }

            IDisposable IEmberMakingWorld.Pause()
            {
                if (rejectPause) throw new InvalidOperationException("fixture pause denied");
                return _pause = Pause();
            }

            public override void Publish()
            {
                base.Publish();
                if (rejectPublish) throw new InvalidOperationException("fixture publish denied");
            }

            internal string State()
            {
                var physics = Camera.gameObject.scene.GetPhysicsScene2D();
                bool Trigger(float x) => physics.OverlapPoint(_origin + new Vector2(x, 5))?.isTrigger == true;
                bool Block(float x,float y) => physics.OverlapPoint(_origin + new Vector2(x,y))?.isTrigger == false;
                return $"feet={Feet:F3} left={Actor.flipX} stride={Actor.sprite == _stride} platform={Platform.center:F3} " +
                    $"white={_white} support={Hit(Platform.center)} trigger={Trigger(8.5f)}/{Trigger(9.5f)}/{Trigger(10.5f)} " +
                    $"arch={Block(11.5f,4)}/{Block(14,4)}/{Block(17.25f,2.5f)}/{Block(18,2.5f)} " +
                    $"old/new={Hit(new Vector2(22, 10))}/{Hit(new Vector2(18, 10))} reset={Generation}";
            }

            void IDisposable.Dispose()
            {
                EditorApplication.update -= Animate;
                _platform?.Dispose();
                if (_stride)
                {
                    UnityEngine.Object.DestroyImmediate(_stride.texture);
                    UnityEngine.Object.DestroyImmediate(_stride);
                }
                Dispose();
            }
        }

        private static T Show<T>(Rect rect) where T : EmberLevelWorkbench
        {
            var window = ScriptableObject.CreateInstance<T>();
            window.ShowUtility();
            window.position = rect;
            return window;
        }

        private static void Release()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Release;
            EditorApplication.quitting -= Release;
            Remove();
            _source?.Dispose();
            _source = null;
            _scope?.Dispose();
            _scope = null;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [Test]
        public void StripImagesPreserveBrickTopsHolesAndTriggerGaps()
        {
            using var source = new Source();
            var key = source.Rooms.First().key;
            var doc = source.Read(key).document;
            EmberCanvasStyle Style(string id) => source.Style(key, doc.Get(id),
                source.Shapes(doc, new ViewContext()).Single(s => s.ownerId == id));
            Color Pixel(EmberCanvasStyle style, float x, float y)
            {
                Assert.IsTrue(style.bounds.Contains(new Vector2(x, y)));
                var point = Rect.PointToNormalized(style.bounds, new Vector2(x, y));
                var image = (Texture2D)style.image;
                return image.GetPixel((int)(point.x * image.width), (int)(point.y * image.height));
            }
            var arch = Style("拱门");
            Assert.AreEqual(1, Pixel(arch, 11.5f, 4).a);
            Assert.AreEqual(0, Pixel(arch, 14, 4).a);
            Assert.AreEqual(0, Pixel(arch, 17.25f, 2.5f).a);
            Assert.AreEqual(1, Pixel(arch, 18, 2.5f).a);
            Assert.Greater(Pixel(arch, 18, 2.95f).g, Pixel(arch, 18, 2.5f).g);
            var trigger = Style("提示");
            Assert.AreEqual(.52f, Pixel(trigger, 8.5f, 5).a, .005f);
            Assert.AreEqual(0, Pixel(trigger, 9.5f, 5).a);
            Assert.AreEqual(.52f, Pixel(trigger, 10.5f, 5).a, .005f);
            doc.Get("拱门").anchor += Vector2.right;
            Assert.AreSame(arch.image, Style("拱门").image);
        }

        [Test]
        public void ExternalAssemblyRegistersAndRestoresDefaults()
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            using var source = new Source();
            EmberLevelAdapters.Register(source, "", () => true);
            Assert.AreNotEqual(typeof(EmberWorkspace).Assembly, typeof(EmberMotionExample).Assembly);
            using var handle = EmberMotionExample.Install(source, source.ReadMotion);
            Assert.IsTrue(handle.Supports<IEmberWorkspaceFrames>());
            Assert.IsTrue(handle.Supports<IEmberWorkspaceDisplay>());
            Assert.IsTrue(handle.Supports<IEmberWorkspaceShortcut>());
            Assert.IsTrue(handle.Supports<IEmberWorkspacePanel>());
            Assert.Throws<InvalidOperationException>(() => EmberMotionExample.Install(source, source.ReadMotion));
            handle.Dispose();
            Assert.IsFalse(handle.Active);
            using var next = EmberMotionExample.Install(source, source.ReadMotion);
            EmberLevelAdapters.Unregister(source);
            Assert.IsFalse(next.Active);
        }

        public static string Begin()
        {
            if (_scope != null || File.Exists(EmberExtensionProject.ConfigurationPath) || Trial.Active ||
                EditorApplication.isPlayingOrWillChangePlaymode || EmberWorkbenchSession.Shared.Room != null ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Length != 0 ||
                !EditorSettings.enterPlayModeOptionsEnabled ||
                EditorSettings.enterPlayModeOptions != EnterPlayModeOptions.DisableDomainReload)
                throw new InvalidOperationException("请检查正式配置、工作台和播放状态");
            _scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring, EmberExtensionProject.LevelTrial);
            AssemblyReloadEvents.beforeAssemblyReload += Release;
            EditorApplication.quitting += Release;
            try
            {
                _source = new Source();
                _source.SelectHost(EmberWorkbenchSample.Hosts().First().id);
                EmberLevelAdapters.Register(_source, "", () => true);
                _room = Show<EmberLevelRoomWindow>(new Rect(52, 115, 1080, 601));
                _world = Show<EmberLevelWorldWindow>(new Rect(1160, 115, 520, 601));
                _tools = Show<EmberLevelToolsWindow>(new Rect(1710, 115, 560, 601));
                _room.ShowRoom(_source.Rooms.First().key, "trial-" + Guid.NewGuid().ToString("N"), "");
                _room.Current.StartPoint = Start;
                _token = EmberMotionExample.Install(_source, _source.ReadMotion);
                _room.Focus();
                return _source.Id + " " + _source.HostId + " " + _room.Current.Edit.Slot;
            }
            catch { End(); throw; }
        }

        public static void Play()
        {
            if (_scope == null || !_token.Active || _room.Current?.Source != _source) throw new InvalidOperationException();
            Trial.StartMaking(_room.Current, Start, true);
        }

        public static string State()
        {
            var c = EmberWorkbenchSession.Shared.Room;
            var m = Trial.Making;
            return $"frame={Time.frameCount} focus={EditorApplication.isFocused}/{EditorWindow.focusedWindow?.titleContent.text} " +
                $"phase={m?.Phase} confirmed={m?.ConfirmedVersion} v={c?.Session.Version} history={c?.Session.HistoryCount} " +
                $"preview={c?.Preview != null} mode={c?.DisplayTitle} active={_token?.Active} error={_token?.LastFailure.Reason} " +
                $"status={c?.Status} {Trial.LastError} " + (Replica?.Camera ? Replica.State() : "");
        }

        public static void Flags(bool rejectPause, bool rejectPublish, long generation)
        {
            Replica.rejectPause = rejectPause;
            Replica.rejectPublish = rejectPublish;
            Replica.DisplayGeneration = generation;
        }

        public static void ReopenTools()
        {
            if (!_tools || _scope == null) throw new InvalidOperationException();
            _tools.Close();
            _tools = Show<EmberLevelToolsWindow>(new Rect(1710, 115, 560, 601));
        }

        public static void Measure()
        {
            if (_scope == null || _first?.Active == true || !_token.Active) throw new InvalidOperationException();
            Frames.Clear();
            Frames.AppendLine("sample,draw,sample_us,overlay_us,feet_x,feet_y,platform_x,platform_y,white");
            _first = EmberWorkspace.Register(_source, "probe.first", new Timing(true), order: -1);
            _last = EmberWorkspace.Register(_source, "probe.last", new Timing(false), order: 1);
        }

        public static string FinishMeasurement()
        {
            _first?.Dispose();
            _last?.Dispose();
            return Frames.ToString();
        }

        public static void Remove()
        {
            FinishMeasurement();
            _token?.Dispose();
        }

        public static void End()
        {
            if (_scope == null || EditorApplication.isPlayingOrWillChangePlaymode || Trial.Active ||
                EmberWorkbenchSession.Shared.Room is { } room && room.Source != _source)
                throw new InvalidOperationException("请先结束本次试玩");
            try
            {
                if (_tools) _tools.Close();
                if (_world) _world.Close();
                if (_room) _room.Close();
                EmberWorkbenchSession.Shared.Close();
            }
            finally { Release(); }
        }
        #endregion
    }
}
