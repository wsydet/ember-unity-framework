using System;
using System.Collections.Generic;
using Ember.Core;
using Ember.Scene;
using Ember.UI;
using UnityEditor;

namespace Ember.RuntimeBlueprint
{
    /// <summary>主线程按需读取。窗口隐藏或失权时 Dispose，重新显示时新建，不回放旧事实。</summary>
    public sealed partial class EmberSession : IDisposable
    {
        private static long _serial;
        private long _generation;
        private EmberLifetime _life;
        private EmberStateMachine _fsm;
        private EmberManagerCollector _managers;
        private EmberModuleCollector _modules;
        private EUIViewEngine _engine;
        private EUIPageContext _context;
        private EmberTraceStore _changes, _trace;
        private readonly List<(EUIPage.OpenAttempt Attempt, WeakReference<EUIPage> Page)> _opens = new();
        public int PendingOpens => _opens.Count;
        private Func<IEnumerable<EmberPauseReason>> _pause;
        private EmberSceneManager _scene;
        private EUIPage _page;
        private EmberNode _selected;
        private Action<string, string, long> _publication;
        private Action<string> _presentation;
        private bool _disposed;
        private double _due;
        private EmberSnapshot _last;
        private readonly List<(EmberNode Node, WeakReference<UnityEngine.GameObject> Object)> _retiring = new();
        public long UnconfirmedDestructions { get; private set; }
        private readonly int _thread = Environment.CurrentManagedThreadId;

        private Func<EmberSources> _source;
        public EmberSession() : this(EmberSources.Current) { }
        internal EmberSession(Func<EmberSources> source) => _source = source;

        public bool Online => _life != null && _life.IsReady && Matches(_source());
        private bool Matches(EmberSources s) => s.Life == _life && s.Fsm == _fsm && s.Managers == _managers &&
            s.Modules == _modules && s.Engine == _engine && s.Engine?.PageContext == _context;
        public bool Tracing => _trace != null;
        public long TraceLost => _trace?.Lost ?? 0;
        public long ChangesLost => _changes?.Lost ?? 0;
        public int TracePending => _trace?.Pending ?? 0;
        public bool Disposed => _disposed;
        public static int ConnectedCount { get; private set; }

        public EmberSnapshot Capture()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(EmberSession));
            Check();
            var now = EditorApplication.timeSinceStartup;
            if (_last != null && now < _due) return _last;
            var next = UnitySnapshot();
            var source = _source();
            if (source.Life?.IsReady != true || source.Fsm == null) return next;
            try
            {
                if (_life == null) Attach(source);
                Read(next, source);
                CheckRetired();
                if (!Online) { Detach(); return UnitySnapshot(); }
                _last = next;
                _due = now + 0.5;
                return next;
            }
            catch
            {
                Detach();
                throw;
            }
        }

        private void Attach(EmberSources source)
        {
            _life = source.Life;
            _fsm = source.Fsm;
            _generation = ++_serial;
            _ids = new();
            _changes = new EmberTraceStore(64);
            ConnectedCount++;
            _managers = source.Managers;
            _modules = source.Modules;
            _engine = source.Engine;
            _context = _engine?.PageContext;
            _life.ObservationStopping += Detach;
            _fsm.Committed += Transition;
            if (_context != null) _context.StackChanged += Stack;
            if (_engine != null) _engine.CacheChanged += Cache;
            if (_managers != null) _managers.Changed += Lifecycle;
            if (_modules != null) _modules.Changed += Lifecycle;
            EditorApplication.playModeStateChanged += Mode;
            EditorApplication.update += Check;
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
        }

        private void Check()
        {
            if (_life == null) return;
            if (!Online)
            {
                Detach();
                return;
            }
            if (_page != null && Find(_selected) == null || _scene != null &&
                _source().Scene != _scene) StopTrace();
            for (int i = _opens.Count - 1; i >= 0 && i < _opens.Count; i--)
            {
                var item = _opens[i];
                if (!item.Page.TryGetTarget(out var page) || !page.GameObject || page.IsDisposed ||
                    page.RouteAttempt != item.Attempt || page.CloseRequested)
                    EndOpen(page, item.Attempt);
            }
        }

        private void Mode(PlayModeStateChange change)
        {
            if (change is PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode) Detach();
        }

        public void SetPauseSource(Func<IEnumerable<EmberPauseReason>> read)
        {
            if (!Online) throw new InvalidOperationException();
            _pause = read;
            _due = 0;
        }

        private void Transition(string kind, object from, object to, long request) =>
            Commit(kind, from, to, request);
        private void Stack(string kind, EUIPage from, EUIPage to)
        {
            try
            {
                if (!Online) return;
                if (_page != null && Find(_selected) == null) StopTrace();
                var attempt = kind is "PushMain" or "PushPopup" ? to?.RouteAttempt : null;
                if (attempt == null) { Commit(kind, from, to, 0); return; }

                // 先发不可变逻辑事实，结果只通过原请求自身返回，禁止按对象回查最新请求补配。
                bool full = _opens.Count == 64;
                if (!full)
                {
                    _opens.Add((attempt, new WeakReference<EUIPage>(to)));
                    attempt.Finished += EndOpen;
                }
                Change(kind, full ? "Invalidated" : "Pending", Node(from), Node(to), attempt.Request);
            }
            catch { Detach(); }
        }

        private void EndOpen(EUIPage page, EUIPage.OpenAttempt attempt)
        {
            try
            {
                int index = _opens.FindIndex(item => item.Attempt == attempt);
                if (index < 0) return;
                var item = _opens[index];
                _opens.RemoveAt(index);
                attempt.Finished -= EndOpen;
                if (!Online) return;
                bool valid = page != null && item.Page.TryGetTarget(out var original) &&
                    ReferenceEquals(page, original) && page.RouteAttempt == attempt;
                string stage = valid ? attempt.Result ?? (page.CloseRequested ? "Cancelled" : "Invalidated") : "Invalidated";
                if (stage == "Opened" && (page.RouteRemoved || !page.GameObject || page.IsDisposed ||
                    page.CompletedPresentation != attempt.Presentation || page.Presentation != attempt.Presentation ||
                    page.DataBinding.CurrentVersion != attempt.Binding)) stage = "Invalidated";
                Change("RouteOpen", stage, default, stage == "Opened" ? Node(page) : default, attempt.Request);
            }
            catch { Detach(); }
        }

        private void ReleaseOpens()
        {
            foreach (var item in _opens) item.Attempt.Finished -= EndOpen;
            _opens.Clear();
        }

        private void Change(string kind, string stage, EmberNode from, EmberNode to, long request)
        {
            long lost = _changes.Lost;
            _changes.Write(_generation, kind, stage, from, to, request);
            if (lost != _changes.Lost)
            {
                ReleaseOpens();
                if (_page != null) StopTrace();
                _last = null;
            }
            _due = Math.Min(_due, EditorApplication.timeSinceStartup + 0.1);
        }
        private void Lifecycle(object instance, string kind) => Commit(kind, instance, null, 0);

        private void Cache(EUIPage page, string kind)
        {
            Commit(kind, page, null, 0);
            if (_life == null || kind is "ReuseTaken" or "Cached") return;
            try
            {
                if (_retiring.Count == 64) { UnconfirmedDestructions++; return; }
                _retiring.Add((Node(page), new WeakReference<UnityEngine.GameObject>(page.GameObject)));
            }
            catch { Detach(); }
        }

        private void CheckRetired()
        {
            for (int i = _retiring.Count - 1; i >= 0; i--)
            {
                var item = _retiring[i];
                if (!item.Object.TryGetTarget(out var target)) UnconfirmedDestructions++;
                else if (target) continue;
                else Change("Destroyed", "Confirmed", item.Node, default, 0);
                _retiring.RemoveAt(i);
            }
        }

        private void Commit(string kind, object from, object to, long request)
        {
            if (_thread != Environment.CurrentManagedThreadId) return;
            try
            {
                if (!Online) return;
                Change(kind, "Commit", Node(from), Node(to), request);
            }
            catch { Detach(); }
        }

        public bool StartTrace(EmberNode node)
        {
            StopTrace();
            Check();
            if (!Online || node.Generation != _generation || node.Id == 0) return false;
            var token = new EmberTraceStore(4096);
            if (_last != null && node.Id == _last.ScenePublisher.Id &&
                _source().Scene is EmberSceneManager scene && Node(scene).Id == node.Id)
            {
                _scene = scene;
                _publication = (name, stage, id) => Record(token, name, stage, id);
                scene.Publishing += _publication;
            }
            else
            {
                var page = Find(node);
                if (page == null || page.IsClosing) return false;
                _page = page;
                _presentation = stage => Record(token, "Presentation", stage, node.Presentation);
                page.Observed += _presentation;
            }
            _selected = node;
            _trace = token;
            return true;
        }

        private void Record(EmberTraceStore token, string name, string stage, long request)
        {
            if (_thread != Environment.CurrentManagedThreadId || token != _trace) return;
            try
            {
                Check();
                if (_trace == token) token.Write(_generation, name, stage, _selected, default, request);
            }
            catch { StopTrace(); }
        }

        public IReadOnlyList<EmberFact> DrainChanges() => Online ? _changes.Drain() : Array.Empty<EmberFact>();
        public IReadOnlyList<EmberFact> DrainTrace() => Online && Tracing ? _trace.Drain() : Array.Empty<EmberFact>();

        public void StopTrace()
        {
            _trace = null;
            if (_scene != null) _scene.Publishing -= _publication;
            if (_page != null) _page.Observed -= _presentation;
            _scene = null;
            _page = null;
            _selected = default;
            _publication = null;
            _presentation = null;
        }

        private void Detach()
        {
            if (_life == null) return;
            StopTrace();
            _life.ObservationStopping -= Detach;
            _fsm.Committed -= Transition;
            if (_context != null) _context.StackChanged -= Stack;
            if (_engine != null) _engine.CacheChanged -= Cache;
            _retiring.Clear();
            ReleaseOpens();
            UnconfirmedDestructions = 0;
            if (_managers != null) _managers.Changed -= Lifecycle;
            if (_modules != null) _modules.Changed -= Lifecycle;
            EditorApplication.playModeStateChanged -= Mode;
            EditorApplication.update -= Check;
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            _life = null;
            _fsm = null;
            _context = null;
            _engine = null;
            _managers = null;
            _modules = null;
            _pause = null;
            _last = null;
            _ids = null;
            _changes = null;
            _generation = 0;
            ConnectedCount--;
        }

        public void Dispose()
        {
            _disposed = true;
            Detach();
            _source = null;
        }
    }
}
