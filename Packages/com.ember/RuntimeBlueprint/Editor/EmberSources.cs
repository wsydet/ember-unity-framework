using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Ember.Core;
using Ember.Scene;
using Ember.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.RuntimeBlueprint
{
    internal struct EmberSources
    {
        internal EmberLifetime Life;
        internal EmberStateMachine Fsm;
        internal EmberManagerCollector Managers;
        internal EmberModuleCollector Modules;
        internal EmberSceneManager Scene;
        internal EUIViewEngine Engine;
        internal EmberTimeManager Clock;
        internal string Framework;

        internal static string Handle(UnityEngine.SceneManagement.Scene scene)
        {
#if UNITY_6000_5_OR_NEWER
            return scene.handle.GetRawData().ToString(System.Globalization.CultureInfo.InvariantCulture);
#else
            return scene.handle.ToString(System.Globalization.CultureInfo.InvariantCulture);
#endif
        }

        internal static EmberSources Current()
        {
            var launcher = GameLauncher.Active;
            if (!EditorApplication.isPlaying || !launcher || !launcher.IsInitialized) return default;
            var value = new EmberSources { Life = launcher.Lifetime, Fsm = launcher.Fsm, Framework = Handle(launcher.gameObject.scene) };
            EmberManagerCollector.TryGetInstance(out value.Managers);
            EmberModuleCollector.TryGetInstance(out value.Modules);
            EmberSceneManager.TryGetInstance(out value.Scene);
            EmberTimeManager.TryGetInstance(out value.Clock);
            EUIViewEngine.TryGetInstance(out value.Engine);
            return value;
        }
    }

    public sealed partial class EmberSession
    {
        private sealed class PauseSnapshot
        {
            internal long Generation;
            internal IReadOnlyList<EmberPauseReason> Rows;
        }
        private static readonly ConditionalWeakTable<EmberLifetime, PauseSnapshot> Published = new();

        /// <summary>业务 Editor 适配器在暂停原因变化时发布完整值快照。空数组表示无暂停，null 表示未知。</summary>
        public static void PublishPauseReasons(EmberLifetime life, params EmberPauseReason[] reasons)
        {
            if (life == null) throw new ArgumentNullException(nameof(life));
            Published.Remove(life);
            if (reasons == null || life.State is not (EmberLifetimeState.Ready or EmberLifetimeState.Starting)) return;
            Published.Add(life, new PauseSnapshot
            {
                Generation = EmberDiagnostics.Generation,
                Rows = Array.AsReadOnly((EmberPauseReason[])reasons.Clone())
            });
        }

        private sealed class Identity { internal long Number; }
        private ConditionalWeakTable<object, Identity> _ids;
        private long _next;
        private Identity Allocate(object _) => new() { Number = ++_next };

        private EmberNode Node(object value)
        {
            if (value == null) return default;
            var page = value as EUIPage;
            var attempt = page?.RouteAttempt;
            bool unresolved = attempt != null && (attempt.Result != "Opened" || attempt.Presentation != page.Presentation);
            return new EmberNode(_generation, _ids.GetValue(value, Allocate).Number,
                page?.Logic?.GetType() ?? value.GetType(), unresolved ? -1 : page?.Presentation ?? 0,
                attempt?.Request ?? 0, unresolved ? null : page?.DataBinding.CurrentVersion, ChangesLost);
        }

        internal static EmberSnapshot UnitySnapshot()
        {
            var scenes = new List<(string, string, string, bool)>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                scenes.Add((EmberSources.Handle(scene), scene.name, scene.path, scene.isLoaded));
            }
            return new EmberSnapshot
            {
                Scenes = scenes.AsReadOnly(), ActiveScene = EmberSources.Handle(SceneManager.GetActiveScene()),
                UnityScale = Time.timeScale, EditorPaused = EditorApplication.isPaused
            };
        }

        private void Read(EmberSnapshot snapshot, EmberSources source)
        {
            snapshot.Generation = _generation;
            snapshot.FrameworkScene = source.Framework;
            snapshot.BackingScene = _fsm.CurrentScenePath;
            snapshot.Previous = Node(_fsm.Previous);
            snapshot.Current = Node(_fsm.Current);
            snapshot.ActiveRequest = _fsm.ActiveRequest;
            snapshot.LastResult = _fsm.LastResult;
            var overlays = new List<(EmberNode, string)>();
            var paths = _fsm.BackingSnapshot();
            var states = _fsm.OverlaySnapshot();
            for (int i = 0; i < states.Length; i++)
                overlays.Add((Node(states[i]), i < paths.Length ? paths[i] : null));
            snapshot.Overlays = overlays.AsReadOnly();
            if (source.Clock is EmberTimeManager clock)
            {
                snapshot.ClockPaused = clock.IsPaused;
                snapshot.ClockScale = clock.TimeScale;
            }
            if (_pause != null)
            {
                var reasons = _pause();
                if (reasons != null) snapshot.Reasons = new List<EmberPauseReason>(reasons).AsReadOnly();
            }
            else if (Published.TryGetValue(_life, out var paused) && paused.Generation == EmberDiagnostics.Generation)
                snapshot.Reasons = paused.Rows;
            if (_managers != null)
            {
                snapshot.BatchInitialized = _managers.BatchInitialized;
                var managers = new List<(EmberNode, string)>();
                foreach (var manager in _managers.ObservedManagers)
                {
                    managers.Add((Node(manager), _managers.Outcome(manager)));
                    if (manager is EmberSceneManager scene && _managers.Outcome(manager) == "Initialized" &&
                        ReferenceEquals(scene, source.Scene))
                    {
                        snapshot.ScenePublisher = Node(scene);
                        snapshot.BusinessScene = scene.CurrentScene;
                    }
                }
                snapshot.Managers = managers.AsReadOnly();
            }
            if (_modules != null)
            {
                snapshot.Discovered = _modules.IsDiscovered;
                var rows = new List<(EmberNode, int, bool, bool, bool, string, string, bool)>();
                var found = new HashSet<Type>();
                foreach (var item in _modules.DiscoveredModules)
                {
                    var node = Node(item.Module);
                    found.Add(item.Module.GetType());
                    rows.Add((node, item.Phase, true, item.EverInitialized, item.IsActive, item.Result,
                        item.ResetResult, IsTest(node.Assembly)));
                }
                foreach (var item in _modules.Declarations)
                {
                    if (found.Contains(item.Type)) continue;
                    var node = new EmberNode(_generation, 0, item.Type);
                    rows.Add((node, item.Phase, item.Enabled, false, false,
                        item.Enabled ? "NotDiscovered" : "Disabled", null, IsTest(node.Assembly)));
                }
                snapshot.Modules = rows.AsReadOnly();
            }
            if (_engine != null) snapshot.Pages = ReadPages();
        }

        private static bool IsTest(string assembly) =>
            Array.Exists(assembly.Split('.'), part => part is "Tests" or "Test" or "EditMode" or "PlayMode");

        private IReadOnlyList<EmberPageSnapshot> ReadPages()
        {
            var rows = new List<EmberPageSnapshot>();
            var seen = new HashSet<EUIPage>();
            var cache = new HashSet<EUIPage>(_engine.WaitingPages);
            void Add(EUIPage page, string group, int index, EUIPage owner)
            {
                if (page == null || !seen.Add(page)) return;
                bool waiting = cache.Contains(page);
                rows.Add(new EmberPageSnapshot(Node(page), page, waiting ? "Cache" : group,
                    waiting || page.State == PageState.Closed ? -1 : index, Node(owner), waiting));
            }
            if (_context != null)
                foreach (var route in _context.Routes()) Add(route.Page, route.Group, route.Index, route.Owner);
            foreach (var p in _engine.ActivePages) Add(p, "Unrouted", -1, null);
            foreach (var p in cache) Add(p, "Cache", -1, null);
            return rows.AsReadOnly();
        }

        private EUIPage Find(EmberNode node)
        {
            if (node.Generation != _generation || _engine == null || node.Presentation < 0 ||
                node.Gap != ChangesLost || !node.Binding.HasValue) return null;
            foreach (var page in _engine.ActivePages)
                if (page != null && _ids.TryGetValue(page, out var id) && id.Number == node.Id &&
                    page.Presentation == node.Presentation && page.CompletedPresentation == node.Presentation &&
                    page.DataBinding.CurrentVersion == node.Binding && !page.RouteRemoved &&
                    (page.RouteAttempt?.Request ?? 0) == node.OpenRequest &&
                    (page.RouteAttempt == null || page.RouteAttempt.Result == "Opened" &&
                        page.RouteAttempt.Presentation == node.Presentation) &&
                    !page.IsDisposed && page.GameObject) return page;
            return null;
        }

        /// <summary>只确认本次入栈与仍有效的显示目标。来源端点及其存活由调用方另核。</summary>
        public bool MatchesOpen(EmberFact push, EmberFact result, EmberPageSnapshot row)
        {
            var node = row.Node;
            return Online && push.Kind is "PushMain" or "PushPopup" && push.Stage == "Pending" &&
                result.Kind == "RouteOpen" && result.Stage == "Opened" && push.Sequence < result.Sequence &&
                push.Generation == _generation && result.Generation == _generation && node.Generation == _generation &&
                push.Request != 0 && push.Request == result.Request && result.Request == node.OpenRequest &&
                push.To.Id == node.Id && result.To.Id == node.Id && push.To.Presentation == -1 &&
                result.To.Presentation == node.Presentation && node.Presentation == row.CompletedPresentation &&
                result.To.Binding == row.Binding && push.To.Gap == ChangesLost && result.To.Gap == ChangesLost &&
                row.Index >= 0 && !row.Closing && !row.Cached && Find(node) is { CloseRequested: false, IsClosing: false };
        }

        public bool TryLocate(EmberPageSnapshot row, out GameObject target)
        {
            target = null;
            if (!Online || row.Visible != true) return false;
            var page = Find(row.Node);
            if (page == null || page.CloseRequested || page.IsClosing || !row.Binding.HasValue ||
                row.Binding != page.DataBinding.CurrentVersion || page.CompletedPresentation != row.CompletedPresentation)
                return false;
            var now = new EmberPageSnapshot(row.Node, page, null, -1, default, false);
            if (now.Visible != true || now.ObjectId != row.ObjectId || now.SceneHandle != row.SceneHandle ||
                !page.GameObject.scene.isLoaded) return false;
            target = page.GameObject;
            return true;
        }
    }
}
