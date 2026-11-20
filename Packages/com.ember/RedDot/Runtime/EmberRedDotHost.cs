using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UniRx;

namespace Ember.RedDot
{
    /// <summary>实例化红点森林。当前事实先原子提交，再通知；所有访问在创建时的主线程进行。</summary>
    public sealed class EmberRedDotHost : IEmberRedDotService, IDisposable
    {
        #region 内部参数

        private const int MAX_DRAIN_ROUNDS = 64;
        private sealed class SourceState
        {
            internal IEmberRedDotSource Source;
            internal readonly Dictionary<string, EmberRedDotSample> Samples = new(StringComparer.Ordinal);
            internal readonly Dictionary<string, List<Node>> Dependents = new(StringComparer.Ordinal);
            internal SingleAssignmentDisposable Lease;
            internal string Fault;
        }
        private sealed class Node
        {
            internal EmberRedDotNodeDefinition Definition;
            internal readonly List<EmberRedDotContributionDefinition> Contributions = new();
            internal EmberRedDotState State;
        }
        private sealed class Listener
        {
            internal EmberRedDotNodeId Id;
            internal IObserver<EmberRedDotState> Observer;
            internal EmberRedDotState Last;
            internal bool Active = true;
        }
        private readonly int _thread = Thread.CurrentThread.ManagedThreadId;
        private Dictionary<EmberRedDotNodeId, Node> _nodes = new();
        private Dictionary<string, SourceState> _sources = new(StringComparer.Ordinal);
        private readonly List<Listener> _listeners = new();
        private readonly HashSet<(SourceState source, string key)> _pending = new();
        private readonly List<EmberRedDotDiagnostic> _diagnostics = new();
        private readonly HashSet<EmberRedDotDiagnostic> _diagnosticSet = new();
        private int _generation, _revision, _mutation;
        private bool _draining, _notify, _disposed, _completing;
        private EmberRedDotStatus _closedStatus = EmberRedDotStatus.NotReady;
        private string _closedCode = "Inactive";
        public bool IsActive { get; private set; }
        public int SourceSubscriptionCount => _sources.Values.Count(s => s.Lease != null && !s.Lease.IsDisposed);
        public int ObserverCount => _listeners.Count;
        public EmberRedDotActivationResult LastActivationResult { get; private set; }
        public IReadOnlyList<EmberRedDotDiagnostic> Diagnostics => _diagnostics.AsReadOnly();

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        private void CheckThread()
        { if (Thread.CurrentThread.ManagedThreadId != _thread) throw new InvalidOperationException("RedDot requires the creating Unity main thread. Marshal external streams before adapting them."); }
        private void Record(EmberRedDotDiagnostic diagnostic)
        { if (_diagnosticSet.Add(diagnostic)) _diagnostics.Add(diagnostic); }
        private void SafeNext(Listener listener, EmberRedDotState state)
        {
            if (!listener.Active || state.Equals(listener.Last)) return;
            listener.Last = state;
            try { listener.Observer.OnNext(state); }
            catch (Exception ex) { Record(new("ObserverFault", ex.Message, nodeId: listener.Id.Value)); }
        }
        private int Close(EmberRedDotStatus status, string code)
        {
            int generation = ++_generation;
            var old = _sources.Values.ToArray(); _sources = new(StringComparer.Ordinal); _pending.Clear();
            // Detach and commit BEFORE invoking arbitrary source release code. A newer lifecycle
            // request made by that code owns the new generation; this close must never overwrite it.
            IsActive = false; _nodes = new(); _closedStatus = status; _closedCode = code;
            ++_revision; _notify = true;
            foreach (var source in old)
            {
                try { source.Lease?.Dispose(); }
                catch (Exception ex) { Record(new("SourceDisposeFault", ex.Message, sourceId: source.Source.SourceId)); }
            }
            return generation;
        }
        private bool Current(int generation) => !_disposed && generation == _generation;
        private EmberRedDotActivationResult Superseded()
        {
            var result = new EmberRedDotActivationResult(new[] { new EmberRedDotDiagnostic(_disposed ? "Disposed" : "ActivationSuperseded",
                "Activation was superseded by a reentrant lifecycle request.") });
            if (_disposed) LastActivationResult = result;
            return result;
        }
        private Dictionary<EmberRedDotNodeId, Node> BuildPlan(EmberRedDotDefinition definition, IEnumerable<IEmberRedDotSource> sources,
            List<EmberRedDotDiagnostic> errors, out Dictionary<string, SourceState> sourceMap)
        {
            var nodes = new Dictionary<EmberRedDotNodeId, Node>(); sourceMap = new(StringComparer.Ordinal);
            if (definition == null) { errors.Add(new("InvalidConfiguration", "Definition is missing.")); return nodes; }
            foreach (var source in sources ?? Array.Empty<IEmberRedDotSource>())
            {
                if (source == null || string.IsNullOrWhiteSpace(source.SourceId)) { errors.Add(new("SourceMissing", "Source ID is missing.")); continue; }
                if (sourceMap.ContainsKey(source.SourceId)) { errors.Add(new("DuplicateSource", "Source IDs must be unique.", sourceId: source.SourceId)); continue; }
                if (!source.IsStatic && source.Changes == null) errors.Add(new("SourceMissing", "Dynamic source requires Changes.", sourceId: source.SourceId));
                sourceMap.Add(source.SourceId, new SourceState { Source = source });
            }
            foreach (var item in definition.Nodes)
            {
                if (item == null || !item.Id.IsValid) { errors.Add(new("NodeMissing", "Node ID is missing.")); continue; }
                if (nodes.ContainsKey(item.Id)) { errors.Add(new("DuplicateNode", "Node IDs must be unique.", nodeId: item.Id.Value)); continue; }
                nodes.Add(item.Id, new Node { Definition = item });
            }
            foreach (var node in nodes.Values)
            {
                var path = new HashSet<EmberRedDotNodeId> { node.Definition.Id }; var current = node;
                while (current.Definition.ParentId.HasValue)
                {
                    var parent = current.Definition.ParentId.Value;
                    if (!nodes.TryGetValue(parent, out current)) { errors.Add(new("ParentMissing", "Parent is not defined.", nodeId: node.Definition.Id.Value)); break; }
                    if (!path.Add(parent)) { errors.Add(new("Cycle", "A node cannot be its own ancestor.", nodeId: node.Definition.Id.Value)); break; }
                }
            }
            var ids = new HashSet<EmberRedDotContributionId>();
            foreach (var contribution in definition.Contributions)
            {
                if (contribution == null || !contribution.Id.IsValid) { errors.Add(new("UnknownContribution", "Contribution ID is missing.")); continue; }
                if (!ids.Add(contribution.Id)) { errors.Add(new("DuplicateContribution", "Contribution IDs must be unique.", contributionId: contribution.Id.Value)); continue; }
                if (!nodes.ContainsKey(contribution.NodeId)) errors.Add(new("NodeMissing", "Contribution node is not defined.", contributionId: contribution.Id.Value));
                if (contribution.SourceId == null || !sourceMap.ContainsKey(contribution.SourceId)) errors.Add(new("SourceMissing", "Contribution source is not defined.", contributionId: contribution.Id.Value));
                if (contribution.SourceKey == null) errors.Add(new("InvalidValue", "Source key cannot be null; empty string is a valid key.", contributionId: contribution.Id.Value));
            }
            if (errors.Count != 0) return nodes;
            // Freeze raw subtree contributions once. Ancestors never consume a child's presentation or strategy signal.
            foreach (var contribution in definition.Contributions.OrderBy(c => c.Id.Value, StringComparer.Ordinal))
            {
                var source = sourceMap[contribution.SourceId];
                if (!source.Dependents.TryGetValue(contribution.SourceKey, out var dependents))
                { dependents = new(); source.Dependents.Add(contribution.SourceKey, dependents); source.Samples.Add(contribution.SourceKey, null); }
                var current = nodes[contribution.NodeId];
                while (true)
                {
                    current.Contributions.Add(contribution); if (!dependents.Contains(current)) dependents.Add(current);
                    if (!current.Definition.ParentId.HasValue) break; current = nodes[current.Definition.ParentId.Value];
                }
            }
            return nodes;
        }
        private EmberRedDotSample Read(SourceState source, string key)
        {
            if (source.Fault != null) return EmberRedDotSample.Unavailable(source.Fault, "Source stream terminated; activate again to recover.");
            try
            {
                var sample = source.Source.Read(key);
                if (sample == null || !Enum.IsDefined(typeof(EmberRedDotStatus), sample.Status) || (sample.Status == EmberRedDotStatus.Ready && sample.Value == null))
                    return EmberRedDotSample.InvalidConfiguration("Source returned a null or invalid sample.");
                return sample;
            }
            catch (Exception ex) { return EmberRedDotSample.Unavailable("ReadFault", ex.Message); }
        }
        private EmberRedDotState Compute(Node node, Dictionary<string, SourceState> sources)
        {
            var diagnostics = new List<EmberRedDotDiagnostic>(); var raw = new List<EmberRedDotContribution>();
            var status = EmberRedDotStatus.Ready; long total = 0; bool overflow = false;
            foreach (var contribution in node.Contributions)
            {
                var sample = sources[contribution.SourceId].Samples[contribution.SourceKey];
                if ((int)sample.Status > (int)status) status = sample.Status;
                foreach (var d in sample.Diagnostics) diagnostics.Add(new(d.Code, d.Message, node.Definition.Id.Value,
                    contribution.Id.Value, contribution.SourceId, contribution.SourceKey, d.Stage));
                if (sample.Status != EmberRedDotStatus.Ready) continue;
                raw.Add(new(contribution, sample.Value));
                try { total = checked(total + sample.Value.Count); } catch (OverflowException) { overflow = true; }
            }
            if (overflow)
            {
                if ((int)status < (int)EmberRedDotStatus.Unavailable) status = EmberRedDotStatus.Unavailable;
                diagnostics.Add(new("CountOverflow", "Subtree count exceeds Int64.MaxValue.", nodeId: node.Definition.Id.Value));
            }
            EmberRedDotSignal signal = null;
            if (status == EmberRedDotStatus.Ready)
            {
                try { signal = node.Definition.AggregationPolicy.Aggregate(new(total, raw)); if (signal == null || signal.Count < 0) throw new InvalidOperationException("Invalid strategy result."); }
                catch (Exception ex) { status = EmberRedDotStatus.Unavailable; diagnostics.Add(new("StrategyFault", ex.Message, nodeId: node.Definition.Id.Value)); }
            }
            foreach (var d in diagnostics) Record(d);
            // A strategy fault affects this signal, but the exact healthy raw total remains queryable and available to ancestors.
            bool rawReady = !overflow && node.Contributions.All(c => sources[c.SourceId].Samples[c.SourceKey].Status == EmberRedDotStatus.Ready);
            return new(node.Definition.Id, status, rawReady ? total : null, signal, raw, diagnostics);
        }
        private void Changed(SourceState source, int generation, EmberRedDotChange change)
        {
            CheckThread(); if (_disposed || generation != _generation || !IsActive || source.Fault != null) return;
            if (change.Kind == EmberRedDotChangeKind.KeyChanged)
            { if (change.Key != null && source.Dependents.ContainsKey(change.Key)) _pending.Add((source, change.Key)); }
            else foreach (var key in source.Samples.Keys) _pending.Add((source, key));
            Drain();
        }
        private void Terminated(SourceState source, int generation, string code)
        {
            CheckThread(); if (_disposed || generation != _generation || !IsActive || source.Fault != null) return;
            source.Fault = code;
            foreach (var key in source.Samples.Keys) _pending.Add((source, key));
            source.Lease?.Dispose(); Drain();
        }
        private void Drain()
        {
            if (_mutation != 0 || _draining) return;
            _draining = true;
            try
            {
                int rounds = 0;
                while (_notify || _pending.Count != 0)
                {
                    if (++rounds > MAX_DRAIN_ROUNDS)
                    {
                        Record(new("ReentrantLoop", "RedDot exceeded the synchronous transaction limit; activate explicitly to recover."));
                        Close(EmberRedDotStatus.Unavailable, "ReentrantLoop"); rounds = 0;
                    }
                    if (_notify)
                    {
                        _notify = false; int revision = _revision;
                        foreach (var listener in _listeners.ToArray())
                        {
                            if (revision != _revision) break;
                            if (listener.Active) SafeNext(listener, Query(listener.Id));
                        }
                    }
                    if (_pending.Count == 0) continue;
                    var changes = _pending.ToArray(); _pending.Clear(); var affected = new HashSet<Node>();
                    int generation = _generation; var sources = _sources;
                    foreach (var change in changes)
                    {
                        var sample = Read(change.source, change.key);
                        if (!Current(generation)) break;
                        change.source.Samples[change.key] = sample;
                        foreach (var node in change.source.Dependents[change.key]) affected.Add(node);
                    }
                    // Compute every changed state before exposing the first notification.
                    var states = new Dictionary<Node, EmberRedDotState>();
                    foreach (var node in affected)
                    {
                        if (!Current(generation)) break;
                        states.Add(node, Compute(node, sources));
                    }
                    if (!Current(generation)) continue;
                    foreach (var pair in states) pair.Key.State = pair.Value;
                    ++_revision; _notify = true;
                }
                if (_completing)
                {
                    _completing = false;
                    var listeners = _listeners.ToArray(); _listeners.Clear();
                    foreach (var listener in listeners)
                    { listener.Active = false; try { listener.Observer.OnCompleted(); } catch (Exception ex) { Record(new("ObserverFault", ex.Message)); } }
                }
            }
            finally { _draining = false; }
        }

        #endregion

        // --------------------------------------------------------

        #region 外部方法

        public EmberRedDotActivationResult Activate(EmberRedDotDefinition definition, IEnumerable<IEmberRedDotSource> sources)
        {
            CheckThread(); if (_disposed) throw new ObjectDisposedException(nameof(EmberRedDotHost));
            int entryGeneration = _generation;
            var errors = new List<EmberRedDotDiagnostic>(); Dictionary<string, SourceState> sourceMap;
            Dictionary<EmberRedDotNodeId, Node> plan;
            try { plan = BuildPlan(definition, sources?.ToArray(), errors, out sourceMap); }
            catch (Exception ex) { errors.Add(new("InvalidConfiguration", ex.Message)); plan = new(); sourceMap = new(StringComparer.Ordinal); }
            if (!Current(entryGeneration)) return Superseded();
            ++_mutation;
            try
            {
                _diagnostics.Clear(); _diagnosticSet.Clear(); var result = new EmberRedDotActivationResult(errors); LastActivationResult = result;
                int generation = Close(EmberRedDotStatus.InvalidConfiguration, "InvalidConfiguration");
                if (!Current(generation)) return Superseded();
                if (errors.Count != 0) { foreach (var error in errors) Record(error); return LastActivationResult; }
                foreach (var node in plan.Values) node.State = EmberRedDotState.Closed(node.Definition.Id, EmberRedDotStatus.NotReady, "Activating", "Activation is preparing its initial snapshot.");
                _nodes = plan; _sources = sourceMap; IsActive = true;
                foreach (var source in sourceMap.Values)
                {
                    source.Lease = new SingleAssignmentDisposable();
                    try
                    {
                        var changes = source.Source.Changes;
                        if (!Current(generation)) return Superseded();
                        if (changes == null) { source.Lease.Dispose(); continue; }
                        source.Lease.Disposable = changes.Subscribe(change => Changed(source, generation, change),
                            _ => Terminated(source, generation, "SourceFault"), () => { if (!source.Source.IsStatic) Terminated(source, generation, "SourceCompleted"); });
                    }
                    catch (Exception ex)
                    {
                        if (!Current(generation)) return Superseded();
                        source.Fault = "SourceFault"; Record(new("SourceFault", ex.Message, sourceId: source.Source.SourceId)); source.Lease.Dispose();
                    }
                    if (!Current(generation)) return Superseded();
                }
                foreach (var source in sourceMap.Values) foreach (var key in source.Samples.Keys.ToArray())
                {
                    var sample = Read(source, key); if (!Current(generation)) return Superseded(); source.Samples[key] = sample;
                }
                var states = new Dictionary<Node, EmberRedDotState>();
                foreach (var node in plan.Values)
                {
                    var state = Compute(node, sourceMap); if (!Current(generation)) return Superseded(); states.Add(node, state);
                }
                foreach (var pair in states) pair.Key.State = pair.Value;
                ++_revision; _notify = true;
                return result;
            }
            finally { --_mutation; Drain(); }
        }
        public EmberRedDotState Query(EmberRedDotNodeId node)
        {
            CheckThread();
            if (!IsActive) return new(node, _closedStatus, diagnostics: _closedCode == "InvalidConfiguration" && LastActivationResult != null
                ? LastActivationResult.Diagnostics : new[] { new EmberRedDotDiagnostic(_closedCode, "RedDot host is not active.", nodeId: node.Value) });
            return _nodes.TryGetValue(node, out var current) ? current.State :
                EmberRedDotState.Closed(node, EmberRedDotStatus.InvalidConfiguration, "UnknownNode", "Node is not in the active definition.");
        }
        public IObservable<EmberRedDotState> Observe(EmberRedDotNodeId node)
        {
            CheckThread();
            return Observable.Create<EmberRedDotState>(observer =>
            {
                CheckThread();
                if (_disposed) { observer.OnNext(Query(node)); observer.OnCompleted(); return Disposable.Empty; }
                var listener = new Listener { Id = node, Observer = observer }; _listeners.Add(listener);
                ++_mutation;
                try { SafeNext(listener, Query(node)); }
                finally { --_mutation; Drain(); }
                return Disposable.Create(() => { CheckThread(); listener.Active = false; _listeners.Remove(listener); });
            });
        }
        public void Deactivate()
        {
            CheckThread(); if (_disposed) return; ++_mutation;
            try { Close(EmberRedDotStatus.Unavailable, "Inactive"); }
            finally { --_mutation; Drain(); }
        }
        /// <summary>配置导入失败时原子清除旧代，并保留有定位的结构化诊断。</summary>
        public EmberRedDotActivationResult InvalidateConfiguration(IEnumerable<EmberRedDotDiagnostic> diagnostics)
        {
            CheckThread(); if (_disposed) throw new ObjectDisposedException(nameof(EmberRedDotHost));
            var errors = diagnostics?.ToArray() ?? Array.Empty<EmberRedDotDiagnostic>();
            if (errors.Length == 0) errors = new[] { new EmberRedDotDiagnostic("InvalidConfiguration", "Configuration import failed.") };
            ++_mutation;
            try
            {
                var result = new EmberRedDotActivationResult(errors); LastActivationResult = result; _diagnostics.Clear(); _diagnosticSet.Clear();
                int generation = Close(EmberRedDotStatus.InvalidConfiguration, "InvalidConfiguration");
                if (!Current(generation)) return Superseded();
                foreach (var error in errors) Record(error); return result;
            }
            finally { --_mutation; Drain(); }
        }
        public void Dispose()
        {
            CheckThread(); if (_disposed) return; _disposed = true;
            ++_mutation;
            try { _completing = true; Close(EmberRedDotStatus.Unavailable, "Disposed"); }
            finally { --_mutation; Drain(); }
        }

        #endregion
    }
}
