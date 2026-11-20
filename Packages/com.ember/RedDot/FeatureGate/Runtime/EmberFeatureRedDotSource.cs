using System;
using System.Collections.Generic;
using System.Linq;
using Ember.FeatureGate;
using UniRx;

namespace Ember.RedDot.FeatureGate
{
    /// <summary>聚合前抑制关闭功能的贡献；不写业务事实，不拥有底层 source/gate。</summary>
    public sealed class EmberFeatureRedDotSource : IEmberRedDotSource
    {
        #region 内部参数

        private sealed class Observation
        {
            internal readonly Subject<EmberRedDotChange> Changes = new();
            internal readonly CompositeDisposable Leases = new();
            internal readonly HashSet<EmberFeatureId> FailedFeatures = new();
            internal string SourceTerminal;
            internal int Consumers;
            internal bool Active = true;
        }
        private readonly IEmberRedDotSource _source;
        private readonly IEmberFeatureGate _gate;
        private readonly Dictionary<string, EmberFeatureId> _features;
        private Observation _observation;
        public string SourceId => _source.SourceId;
        public bool IsStatic => false;
        public IObservable<EmberRedDotChange> Changes { get; }

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private bool Current(Observation observation) => observation.Active && ReferenceEquals(_observation, observation);
        private void Notify(Observation observation, EmberRedDotChange change)
        { if (Current(observation)) observation.Changes.OnNext(change); }
        private void SourceEnded(Observation observation, string code)
        {
            if (!Current(observation)) return;
            observation.SourceTerminal = code;
            // Retain gate observation: closed mapped keys stay suppressed, open/unmapped keys
            // expose this source failure. Gate changes can never resurrect a terminated source.
            Notify(observation, EmberRedDotChange.SourceInvalidated);
        }
        private void GateEnded(Observation observation, EmberFeatureId feature, string[] keys)
        {
            if (!Current(observation)) return;
            observation.FailedFeatures.Add(feature);
            foreach (var key in keys) Notify(observation, EmberRedDotChange.KeyChanged(key));
        }
        private void Attach(Observation observation)
        {
            var sourceLease = new SingleAssignmentDisposable(); observation.Leases.Add(sourceLease);
            try
            {
                var changes = _source.Changes;
                if (changes != null) sourceLease.Disposable = changes.Subscribe(change => Notify(observation, change),
                    _ => SourceEnded(observation, "SourceFault"), () => { if (!_source.IsStatic) SourceEnded(observation, "SourceCompleted"); });
                else if (!_source.IsStatic) SourceEnded(observation, "SourceMissing");
            }
            catch { SourceEnded(observation, "SourceFault"); }
            if (_gate == null || !Current(observation)) return;
            foreach (var group in _features.GroupBy(p => p.Value))
            {
                if (!Current(observation)) break;
                var feature = group.Key; var keys = group.Select(p => p.Key).ToArray();
                var lease = new SingleAssignmentDisposable(); observation.Leases.Add(lease);
                try
                {
                    lease.Disposable = _gate.Observe(feature).Subscribe(_ =>
                    { foreach (var key in keys) Notify(observation, EmberRedDotChange.KeyChanged(key)); },
                        _ => GateEnded(observation, feature, keys), () => GateEnded(observation, feature, keys));
                }
                catch { GateEnded(observation, feature, keys); lease.Dispose(); }
            }
        }
        private IDisposable Subscribe(IObserver<EmberRedDotChange> observer)
        {
            // A source instance may feed several hosts. They share one current fault snapshot
            // and upstream session rather than resetting each other's terminal state.
            bool first = _observation == null;
            var observation = _observation ??= new();
            var listener = observation.Changes.Subscribe(observer); ++observation.Consumers;
            if (first) Attach(observation);
            return Disposable.Create(() =>
            {
                listener.Dispose();
                if (--observation.Consumers != 0) return;
                observation.Active = false;
                if (ReferenceEquals(_observation, observation)) _observation = null;
                // Detach before disposing arbitrary upstream leases, so a reentrant subscription
                // starts a new session and cannot be cleared by this old release.
                observation.Leases.Dispose(); observation.Changes.Dispose();
            });
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EmberFeatureRedDotSource(IEmberRedDotSource source, IEmberFeatureGate gate, IEnumerable<KeyValuePair<string, EmberFeatureId>> features)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source)); _gate = gate;
            _features = new(StringComparer.Ordinal);
            foreach (var pair in features ?? Array.Empty<KeyValuePair<string, EmberFeatureId>>())
            {
                if (pair.Key == null || !pair.Value.IsValid || _features.ContainsKey(pair.Key)) throw new ArgumentException("Each source key maps to exactly one valid feature.");
                _features.Add(pair.Key, pair.Value);
            }
            Changes = Observable.Create<EmberRedDotChange>(Subscribe);
        }
        /// <summary>查询关闭原因；gate观察故障/完成只抑制其映射key，不终止整个来源。</summary>
        public string GetSuppressionReason(string key)
        {
            if (!_features.TryGetValue(key, out var feature)) return null;
            if (_gate == null) return "FeatureGateMissing";
            if (_observation?.FailedFeatures.Contains(feature) == true) return "FeatureUnavailable";
            try { var state = _gate.Query(feature); return state != null && state.IsOpen ? null : "Feature" + (state?.Status ?? EmberFeatureStatus.Unavailable); }
            catch { return "FeatureUnavailable"; }
        }
        public EmberRedDotSample Read(string key)
        {
            if (GetSuppressionReason(key) != null) return EmberRedDotSample.Ready(EmberRedDotValue.Empty);
            var terminal = _observation?.SourceTerminal;
            return terminal == null ? _source.Read(key) : EmberRedDotSample.Unavailable(terminal, "Underlying source terminated while decorated.");
        }

        #endregion
    }
}
