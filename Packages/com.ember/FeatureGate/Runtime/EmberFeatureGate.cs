using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ember.Basic;
using UniRx;

namespace Ember.FeatureGate
{
    public interface IEmberFeatureGate
    {
        EmberFeatureState Query(EmberFeatureId featureId);
        IObservable<EmberFeatureState> Observe(EmberFeatureId featureId);
    }

    /// <summary>主线程实例服务；按功能共享计算、按源共享订阅；不依赖业务单例。</summary>
    public sealed class EmberFeatureGate : IEmberFeatureGate, IDisposable
    {
        #region 内部参数

        private sealed class Listener
        {
            internal IObserver<EmberFeatureState> Observer;
            internal bool Active = true;
            internal EmberFeatureState Last;
        }
        private sealed class Channel
        {
            internal EmberFeatureId Id;
            internal EmberFeatureState Current;
            internal readonly List<Listener> Listeners = new();
            internal string[] Sources = Array.Empty<string>();
            internal EmberConditionDependency[] Dependencies = Array.Empty<EmberConditionDependency>();
        }
        private sealed class SourceLease
        {
            internal int Count;
            internal readonly SingleAssignmentDisposable Subscription = new();
            internal long? Revision;
        }
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private readonly Dictionary<EmberFeatureId, Channel> _channels = new();
        private readonly Dictionary<string, SourceLease> _leases = new(StringComparer.Ordinal);
        private readonly HashSet<EmberFeatureId> _dirty = new();
        private readonly Dictionary<EmberConditionDependency, HashSet<EmberFeatureId>> _byKey = new();
        private readonly Dictionary<string, HashSet<EmberFeatureId>> _bySource = new(StringComparer.Ordinal);
        private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
        private Dictionary<EmberFeatureId, EmberObservedConditionPlan> _plans = new();
        private Dictionary<string, IEmberConditionSource> _sources = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _faults = new(StringComparer.Ordinal);
        private IReadOnlyList<EmberFeatureDiagnostic> _configurationErrors = Array.Empty<EmberFeatureDiagnostic>();
        private string _inactive = "NotActivated";
        private bool _active, _disposed, _draining, _mutating, _publishing, _disposePending;
        private int _generation;
        public bool IsActive => _active;
        public int ObservedFeatureCount => _channels.Count;
        public int UpstreamSubscriptionCount => _leases.Count;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void CheckThread()
        {
            if (_thread != Thread.CurrentThread.ManagedThreadId)
                throw new InvalidOperationException("FeatureGate must be used on its owner (Unity main) thread. Adapt worker streams explicitly.");
        }

        private void Report(EmberFeatureDiagnostic diagnostic)
        {
            if (_reported.Add(diagnostic.ToString())) EmberDebug.LogWarning("FeatureGate", diagnostic.ToString());
        }

        private EmberFeatureState Evaluate(EmberFeatureId id)
        {
            EmberFeatureState state;
            if (_disposed) state = EmberFeatureState.Closed(id, EmberFeatureStatus.Unavailable, "Disposed", "Service was disposed.");
            else if (_configurationErrors.Count > 0) state = new(id, EmberFeatureStatus.InvalidConfiguration, diagnostics: _configurationErrors);
            else if (!_active) state = EmberFeatureState.Closed(id,
                _inactive == "NotActivated" ? EmberFeatureStatus.NotReady : EmberFeatureStatus.Unavailable, _inactive, "Service is inactive.");
            else if (!id.IsValid || !_plans.TryGetValue(id, out var plan))
                state = EmberFeatureState.Closed(id, EmberFeatureStatus.InvalidConfiguration, "FeatureMissing", "Feature ID is empty or not configured.");
            else state = plan.Evaluate(id, _sources, _faults);
            foreach (var diagnostic in state.Diagnostics) Report(diagnostic);
            return state;
        }

        private void Send(Listener listener, EmberFeatureState state)
        {
            if (!listener.Active) return;
            if (state.Equals(listener.Last)) return;
            if (_disposed && state.Diagnostics.All(d => d.Code != "Disposed")) return;
            listener.Last = state;
            try { listener.Observer.OnNext(state); }
            catch (Exception ex) { Report(new("ObserverFault", ex.ToString(), featureId: state.FeatureId.Value)); }
        }

        private void Publish(Channel channel, EmberFeatureState state)
        {
            if (state.Equals(channel.Current)) return;
            if (_publishing) { if (_channels.ContainsKey(channel.Id)) _dirty.Add(channel.Id); return; }
            channel.Current = state;
            _publishing = true;
            try { foreach (var listener in channel.Listeners.ToArray()) Send(listener, state); }
            finally { _publishing = false; }
            if (_disposePending) { _disposePending = false; CompleteChannels(); }
            Drain();
        }

        private void Drain()
        {
            if (_draining || _mutating || _publishing) return;
            _draining = true;
            try
            {
                int passes = 0;
                while (_dirty.Count > 0)
                {
                    if (++passes > 64)
                    {
                        _dirty.Clear();
                        foreach (var channel in _channels.Values.ToArray())
                            Publish(channel, EmberFeatureState.Closed(channel.Id, EmberFeatureStatus.Unavailable, "ReentrantLoop", "Data callbacks did not settle within 64 passes."));
                        _dirty.Clear(); break;
                    }
                    var ids = _dirty.ToArray(); _dirty.Clear();
                    foreach (var id in ids)
                        if (_channels.TryGetValue(id, out var channel)) Publish(channel, Evaluate(id));
                }
            }
            finally { _draining = false; }
        }

        private void Changed(string sourceId, int generation, SourceLease lease, EmberConditionChange change, string fault = null)
        {
            CheckThread();
            if (generation != _generation || !_active || !_leases.TryGetValue(sourceId, out var current) || !ReferenceEquals(lease, current)) return;
            if (fault != null) _faults[sourceId] = fault;
            else
            {
                if (change.Key.SourceId != sourceId) { Report(new("SourceKeyMismatch", "Change key does not belong to source: " + sourceId)); return; }
                if (change.Revision.HasValue)
                {
                    if (lease.Revision.HasValue && change.Revision.Value <= lease.Revision.Value) return;
                    lease.Revision = change.Revision;
                }
            }
            if (fault != null || change.Kind != EmberConditionChangeKind.KeyChanged)
            { if (_bySource.TryGetValue(sourceId, out var affected)) _dirty.UnionWith(affected); }
            else if (_byKey.TryGetValue(change.Key, out var affected)) _dirty.UnionWith(affected);
            Drain();
        }

        private void Attach(Channel channel)
        {
            if (!_active || !_plans.TryGetValue(channel.Id, out var plan)) return;
            channel.Dependencies = plan.Dependencies.ToArray();
            foreach (var dependency in channel.Dependencies)
            {
                if (!_byKey.TryGetValue(dependency, out var affected)) _byKey.Add(dependency, affected = new());
                affected.Add(channel.Id);
            }
            channel.Sources = plan.Dependencies.Select(d => d.SourceId).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string id in channel.Sources)
            {
                if (!_bySource.TryGetValue(id, out var affected)) _bySource.Add(id, affected = new());
                affected.Add(channel.Id);
                if (_leases.TryGetValue(id, out var existing)) { existing.Count++; continue; }
                if (!_sources.TryGetValue(id, out var source)) continue;
                var lease = new SourceLease { Count = 1 }; _leases.Add(id, lease);
                int generation = _generation;
                try
                {
                    lease.Subscription.Disposable = source.Changes.Subscribe(c => Changed(id, generation, lease, c),
                        ex => Changed(id, generation, lease, default, "ProviderFault"),
                        () => { if (!source.IsStatic) Changed(id, generation, lease, default, "SourceCompleted"); });
                }
                catch (Exception ex) { _faults[id] = "ProviderFault"; Report(new("ProviderFault", ex.ToString())); }
            }
        }

        private void Detach(Channel channel)
        {
            foreach (var key in channel.Dependencies)
                if (_byKey.TryGetValue(key, out var affected)) { affected.Remove(channel.Id); if (affected.Count == 0) _byKey.Remove(key); }
            foreach (string id in channel.Sources)
            {
                if (_bySource.TryGetValue(id, out var affected)) { affected.Remove(channel.Id); if (affected.Count == 0) _bySource.Remove(id); }
                if (_leases.TryGetValue(id, out var lease) && --lease.Count == 0)
                { _leases.Remove(id); lease.Subscription.Dispose(); }
            }
            channel.Sources = Array.Empty<string>();
            channel.Dependencies = Array.Empty<EmberConditionDependency>();
        }

        private void ClearUpstream()
        {
            ++_generation;
            var leases = _leases.Values.ToArray(); _leases.Clear();
            _byKey.Clear(); _bySource.Clear();
            foreach (var lease in leases) lease.Subscription.Dispose();
            foreach (var channel in _channels.Values) { channel.Sources = Array.Empty<string>(); channel.Dependencies = Array.Empty<EmberConditionDependency>(); }
            _dirty.Clear(); _faults.Clear();
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EmberFeatureActivationResult Activate(IEnumerable<EmberFeatureDefinition> features,
            IEnumerable<EmberObservedConditionDefinition> conditions, EmberConditionSourceRegistry sources)
        {
            CheckThread(); if (_disposed) throw new ObjectDisposedException(nameof(EmberFeatureGate));
            if (_mutating || _draining) throw new InvalidOperationException("Activate cannot run from a state callback; defer it until the callback returns.");
            _mutating = true;
            var errors = new List<EmberFeatureDiagnostic>(); var plans = new Dictionary<EmberFeatureId, EmberObservedConditionPlan>();
            ClearUpstream(); _reported.Clear();
            try
            {
                _sources = sources?.Snapshot() ?? throw new ArgumentException("Source registry missing.");
                var leaves = conditions?.ToArray() ?? throw new ArgumentException("Conditions missing.");
                foreach (var feature in features ?? throw new ArgumentException("Features missing."))
                {
                    try
                    {
                        if (feature == null || !feature.Id.IsValid || plans.ContainsKey(feature.Id)) throw new ArgumentException("Feature ID is empty or duplicated.");
                        plans.Add(feature.Id, EmberObservedConditionPlan.Compile(feature.Expression, leaves));
                    }
                    catch (Exception ex) { errors.Add(new("InvalidFeature", ex.Message, "Activation", feature?.Id.Value)); }
                }
                foreach (var pair in plans)
                    foreach (var dependency in pair.Value.Dependencies)
                        if (!_sources.ContainsKey(dependency.SourceId)) errors.Add(new("ProviderMissing", "Source is not registered.", "Activation", pair.Key.Value, dependency: dependency));
            }
            catch (Exception ex) { errors.Add(new("InvalidConfiguration", ex.Message, "Activation")); }
            finally
            {
                _plans = plans; _configurationErrors = errors.AsReadOnly(); _active = errors.Count == 0;
                if (_active) foreach (var channel in _channels.Values.ToArray()) Attach(channel);
                foreach (var id in _channels.Keys) _dirty.Add(id);
                _mutating = false; Drain();
            }
            foreach (var error in errors) Report(error);
            return new(errors);
        }

        public EmberFeatureState Query(EmberFeatureId featureId)
        {
            CheckThread();
            var state = Evaluate(featureId);
            if (_channels.TryGetValue(featureId, out var channel)) Publish(channel, state);
            return state;
        }

        public IObservable<EmberFeatureState> Observe(EmberFeatureId featureId) => Observable.Create<EmberFeatureState>(observer =>
        {
            CheckThread();
            if (_disposed) { observer.OnNext(Evaluate(featureId)); observer.OnCompleted(); return Disposable.Empty; }
            bool created = !_channels.TryGetValue(featureId, out var channel);
            if (created) { channel = new Channel { Id = featureId }; _channels.Add(featureId, channel); }
            var listener = new Listener { Observer = observer };
            bool wasMutating = _mutating;
            _mutating = true;
            // Reserve this consumer's ownership before attaching/replaying sources or refreshing old consumers.
            // A last old consumer may dispose itself synchronously, but must not remove this live channel.
            channel.Listeners.Add(listener);
            try
            {
                if (created) Attach(channel);
                // Publish may already deliver the new consumer's first value; Send deduplicates the explicit delivery below.
                var state = Evaluate(featureId); Publish(channel, state);
                // Dispose during Publish has already delivered the terminal state and completion to this listener too.
                if (_disposed) return Disposable.Empty;
                bool wasPublishing = _publishing; _publishing = true;
                try { Send(listener, state); }
                finally { _publishing = wasPublishing; }
                if (!wasPublishing && _disposePending) { _disposePending = false; CompleteChannels(); }
            }
            finally { _mutating = wasMutating; Drain(); }
            return Disposable.Create(() =>
            {
                CheckThread(); listener.Active = false; channel.Listeners.Remove(listener);
                if (channel.Listeners.Count == 0 && _channels.TryGetValue(featureId, out var current) && ReferenceEquals(current, channel))
                { _channels.Remove(featureId); Detach(channel); _dirty.Remove(featureId); }
            });
        });

        public void Deactivate()
        {
            CheckThread(); if (_disposed) return;
            _active = false; _inactive = "ModuleInactive"; _configurationErrors = Array.Empty<EmberFeatureDiagnostic>();
            ClearUpstream();
            foreach (var id in _channels.Keys) _dirty.Add(id);
            Drain();
        }

        public void Dispose()
        {
            CheckThread(); if (_disposed) return;
            _disposed = true; _active = false; ClearUpstream();
            if (_publishing) { _disposePending = true; return; }
            CompleteChannels();
        }

        private void CompleteChannels()
        {
            var channels = _channels.Values.ToArray();
            foreach (var channel in channels)
            {
                Publish(channel, Evaluate(channel.Id));
                foreach (var listener in channel.Listeners.ToArray())
                {
                    if (!listener.Active) continue;
                    listener.Active = false;
                    try { listener.Observer.OnCompleted(); }
                    catch (Exception ex) { Report(new("ObserverFault", ex.ToString())); }
                }
                channel.Listeners.Clear();
            }
            _channels.Clear(); _plans.Clear(); _sources.Clear();
        }

        #endregion
    }
}
