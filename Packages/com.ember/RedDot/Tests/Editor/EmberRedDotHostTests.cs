using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ember.RedDot;
using NUnit.Framework;
using UniRx;

namespace Ember.RedDot.Tests
{
    public sealed class EmberRedDotHostTests
    {
        private readonly EmberRedDotNodeId _root = new("root"), _left = new("left"), _right = new("right");
        private EmberRedDotHost _host;
        private EmberRedDotManualSource _source;
        private EmberRedDotDefinition _definition;
        private EmberRedDotContributionDefinition Contribution(string id, EmberRedDotNodeId node, string key) => new(new(id), node, "source", key);
        [SetUp] public void SetUp()
        {
            _host = new(); _source = new("source");
            _definition = new(new[] { new EmberRedDotNodeDefinition(_root), new(_left, _root), new(_right, _root) },
                new[] { Contribution("a", _left, "a"), Contribution("b", _left, "b"), Contribution("c", _right, "c") });
            Assert.True(_host.Activate(_definition, new[] { _source }).Succeeded);
        }
        [TearDown] public void TearDown() { _host.Dispose(); _source.Dispose(); }

        [Test] public void RawCountsAtomicQueriesAndUnrelatedChanges()
        {
            var seen = new List<long?>(); int left = 0, right = 0;
            using var a = _host.Observe(_root).Subscribe(s => { seen.Add(s.TotalCount); Assert.AreEqual(s.TotalCount, _host.Query(_left).TotalCount + _host.Query(_right).TotalCount); });
            using var b = _host.Observe(_left).Subscribe(_ => left++); using var c = _host.Observe(_right).Subscribe(_ => right++);
            _source.Set("a", new(160)); _source.Set("b", new(40)); _source.Set("a", new(160)); _source.Set("unmapped", new(100));
            Assert.AreEqual(200, _host.Query(_root).TotalCount); Assert.AreEqual(3, left); Assert.AreEqual(1, right);
            CollectionAssert.AreEqual(new long?[] { 0, 160, 200 }, seen);
            var ui = EmberRedDotDefaultPresentationPolicy.Instance.Present(_host.Query(_left), null);
            Assert.AreEqual(99, ui.Number); Assert.True(ui.OverLimit);
            _source.Clear("a"); Assert.AreEqual(40, _host.Query(_root).TotalCount);
        }
        [Test] public void OverflowFailsOnlyAncestorsAndRecovers()
        {
            _source.Set("a", new(long.MaxValue)); _source.Set("c", new(1));
            Assert.AreEqual(long.MaxValue, _host.Query(_left).TotalCount);
            Assert.IsNull(_host.Query(_root).TotalCount); Assert.AreEqual("CountOverflow", _host.Query(_root).Diagnostics[0].Code);
            _source.Clear("c"); Assert.AreEqual(long.MaxValue, _host.Query(_root).TotalCount);
            Assert.Throws<ArgumentOutOfRangeException>(() => new EmberRedDotValue(-1));
        }
        [Test] public void MixedMarkersDeterministicAndDisplayOptionsDoNotChangeCounts()
        {
            _source.Set("b", new(3, true, new("New"), new("b", 1)));
            _source.Set("a", new(2, false, new("First"), new("a", 1)));
            var state = _host.Query(_root); Assert.AreEqual("a", state.Signal.SpecialMarker.Token); Assert.AreEqual(5, state.TotalCount);
            var policy = EmberRedDotDefaultPresentationPolicy.Instance;
            Assert.AreEqual(EmberRedDotPresentationKind.Special, policy.Present(state, null).Kind);
            Assert.AreEqual(5, policy.Present(state, new(special: false)).Number);
            Assert.AreEqual(EmberRedDotPresentationKind.Dot, policy.Present(state, new(number: false, special: false)).Kind);
            Assert.AreEqual(EmberRedDotPresentationKind.Text, policy.Present(state, new(dot: false, number: false, special: false)).Kind);
            Assert.AreEqual(EmberRedDotPresentationKind.None, policy.Present(state, new(false, false, false, false)).Kind);
            _source.Clear("a"); _source.Set("b", EmberRedDotValue.Text("New"));
            Assert.AreEqual(EmberRedDotPresentationKind.Text, policy.Present(_host.Query(_root), null).Kind);
            _source.Set("b", EmberRedDotValue.Special("warning"));
            Assert.AreEqual(EmberRedDotPresentationKind.Dot, policy.Present(_host.Query(_root), new(special: false)).Kind);
            Assert.Throws<ArgumentOutOfRangeException>(() => new EmberRedDotDisplayOptions(numberLimit: 0));
        }
        private sealed class MaxPolicy : IEmberRedDotAggregationPolicy
        { public EmberRedDotSignal Aggregate(EmberRedDotAggregationContext context) => new(context.Contributions.Max(c => c.Value.Count)); }
        private sealed class FaultPolicy : IEmberRedDotAggregationPolicy
        { public EmberRedDotSignal Aggregate(EmberRedDotAggregationContext context) => throw new Exception("strategy"); }
        [Test] public void CustomPolicySignalNeverFeedsParentAndFaultStaysLocal()
        {
            _source.Set("a", new(3)); _source.Set("b", new(5));
            var defs = new[] { new EmberRedDotNodeDefinition(_root), new(_left, _root, new MaxPolicy()) };
            var contributions = _definition.Contributions.Take(2);
            Assert.True(_host.Activate(new(defs, contributions), new[] { _source }).Succeeded);
            Assert.AreEqual(8, _host.Query(_left).TotalCount); Assert.AreEqual(5, _host.Query(_left).Signal.Count); Assert.AreEqual(8, _host.Query(_root).Signal.Count);
            Assert.True(_host.Activate(new(new[] { defs[0], new(_left, _root, new FaultPolicy()) }, contributions), new[] { _source }).Succeeded);
            Assert.AreEqual(EmberRedDotStatus.Unavailable, _host.Query(_left).Status); Assert.AreEqual(8, _host.Query(_root).TotalCount);
            Assert.AreEqual("StrategyFault", _host.Query(_left).Diagnostics.Single().Code);
        }
        [TestCase("DuplicateNode")]
        [TestCase("ParentMissing")]
        [TestCase("Cycle")]
        [TestCase("DuplicateContribution")]
        [TestCase("NodeMissing")]
        [TestCase("SourceMissing")]
        [TestCase("DuplicateSource")]
        public void InvalidActivationClearsOldTreeWithoutSubscriptions(string code)
        {
            _source.Set("a", new(7)); var states = new List<EmberRedDotState>(); using var lease = _host.Observe(_left).Subscribe(states.Add);
            var nodes = _definition.Nodes.ToList(); var contributions = _definition.Contributions.ToList(); var sources = new List<IEmberRedDotSource> { _source };
            switch (code)
            {
                case "DuplicateNode": nodes.Add(nodes[0]); break;
                case "ParentMissing": nodes[0] = new(_root, new EmberRedDotNodeId("missing")); break;
                case "Cycle": nodes[0] = new(_root, _left); break;
                case "DuplicateContribution": contributions.Add(contributions[0]); break;
                case "NodeMissing": contributions.Add(Contribution("missing", new("unknown"), "a")); break;
                case "SourceMissing": sources.Clear(); break;
                case "DuplicateSource": sources.Add(_source); break;
            }
            var result = _host.Activate(new(nodes, contributions), sources);
            Assert.False(result.Succeeded); Assert.True(result.Diagnostics.Any(d => d.Code == code));
            Assert.False(_host.IsActive); Assert.AreEqual(0, _host.SourceSubscriptionCount);
            Assert.AreEqual(EmberRedDotStatus.InvalidConfiguration, states.Last().Status); Assert.IsNull(states.Last().TotalCount);
        }
        [Test] public void DefinitionFreezesListsAndRejectsBlankIdsAndUnknownNodes()
        {
            var nodes = _definition.Nodes.ToList(); var contributions = _definition.Contributions.ToList(); var frozen = new EmberRedDotDefinition(nodes, contributions);
            nodes.Clear(); contributions.Clear(); Assert.True(_host.Activate(frozen, new[] { _source }).Succeeded);
            Assert.AreEqual(0, _host.Query(_root).TotalCount);
            Assert.AreEqual("UnknownNode", _host.Query(new("missing")).Diagnostics.Single().Code);
            Assert.Throws<ArgumentException>(() => new EmberRedDotNodeId(" "));
            Assert.Throws<ArgumentException>(() => new EmberRedDotContributionId(""));
        }
        [Test] public void SourceKeySharedReadSingleSubscriptionAndReadFaultRecovery()
        {
            int reads = 0, subscriptions = 0; bool fault = false; var changes = new Subject<EmberRedDotChange>();
            var source = new EmberRedDotSource("source", _ => { reads++; if (fault) throw new Exception("read"); return EmberRedDotSample.Ready(new(3)); },
                Observable.Create<EmberRedDotChange>(observer => { subscriptions++; var lease = changes.Subscribe(observer); return Disposable.Create(() => { subscriptions--; lease.Dispose(); }); }));
            var def = new EmberRedDotDefinition(_definition.Nodes, new[] { Contribution("a", _left, "a"), Contribution("b", _right, "a") });
            Assert.True(_host.Activate(def, new[] { source }).Succeeded); Assert.AreEqual(1, reads); Assert.AreEqual(6, _host.Query(_root).TotalCount);
            using var a = _host.Observe(_left).Subscribe(_ => { }); using var b = _host.Observe(_left).Subscribe(_ => { });
            Assert.AreEqual(1, subscriptions); changes.OnNext(EmberRedDotChange.KeyChanged("unrelated")); Assert.AreEqual(1, reads);
            fault = true; changes.OnNext(EmberRedDotChange.KeyChanged("a")); Assert.AreEqual("ReadFault", _host.Query(_left).Diagnostics[0].Code);
            fault = false; changes.OnNext(EmberRedDotChange.SourceInvalidated); Assert.AreEqual(6, _host.Query(_root).TotalCount);
            changes.OnCompleted(); Assert.AreEqual(EmberRedDotStatus.Unavailable, _host.Query(_root).Status); Assert.AreEqual(0, subscriptions);
            _host.Deactivate(); Assert.AreEqual(0, subscriptions); changes.Dispose();
        }
        [Test] public void ReadinessStrictFailuresAndStaticCompletedSource()
        {
            _source.SetReadiness(EmberRedDotStatus.NotReady); Assert.AreEqual(EmberRedDotStatus.NotReady, _host.Query(_root).Status);
            _source.SetReadiness(EmberRedDotStatus.Ready); Assert.AreEqual(0, _host.Query(_root).TotalCount);
            var source = new EmberRedDotSource("source", _ => EmberRedDotSample.Ready(new(2)), Observable.Empty<EmberRedDotChange>(), true);
            Assert.True(_host.Activate(_definition, new[] { source }).Succeeded); Assert.AreEqual(6, _host.Query(_root).TotalCount);
        }
        [Test] public void IndependentConsumersFirstCallbackRebindAndOldRelease()
        {
            _source.Set("a", new(1)); var first = new SingleAssignmentDisposable(); IDisposable second = null; int a = 0, b = 0;
            first.Disposable = _host.Observe(_left).Subscribe(_ => { a++; first.Dispose(); second = _host.Observe(_left).Subscribe(__ => b++); });
            Assert.AreEqual(1, _host.ObserverCount); _source.Set("a", new(2)); Assert.AreEqual(1, a); Assert.AreEqual(2, b);
            first.Dispose(); _source.Set("a", new(3)); Assert.AreEqual(3, b); second.Dispose(); Assert.AreEqual(0, _host.ObserverCount);
        }
        [Test] public void ReentrantSourceWriteIsDrainedAfterAtomicCommit()
        {
            var seen = new List<long?>();
            using var lease = _host.Observe(_left).Subscribe(s => { seen.Add(s.TotalCount); if (s.TotalCount == 1) _source.Set("a", new(2)); });
            _source.Set("a", new(1)); CollectionAssert.AreEqual(new long?[] { 0, 1, 2 }, seen); Assert.AreEqual(2, _host.Query(_root).TotalCount);
        }
        [Test] public void ReentrantActivateStopsOldRevisionAndDisposeCompletes()
        {
            bool replaced = false; var seen = new List<long?>();
            using var first = _host.Observe(_left).Subscribe(s => { if (s.TotalCount == 1 && !replaced) { replaced = true; _source.Clear("a"); _host.Activate(_definition, new[] { _source }); } });
            using var second = _host.Observe(_left).Subscribe(s => seen.Add(s.TotalCount));
            _source.Set("a", new(1)); CollectionAssert.AreEqual(new long?[] { 0 }, seen);
            bool completed = false; using var third = _host.Observe(_root).Subscribe(_ => { }, () => completed = true);
            _host.Dispose(); Assert.True(completed); Assert.AreEqual(0, _host.ObserverCount); Assert.AreEqual(0, _host.SourceSubscriptionCount);
        }
        [Test] public void DeactivateReactivatePreservesObserversAndIgnoresLateOldSource()
        {
            IObserver<EmberRedDotChange> old = null; int reads = 0;
            var source = new EmberRedDotSource("source", _ => { reads++; return EmberRedDotSample.Ready(new(3)); }, Observable.Create<EmberRedDotChange>(o => { old = o; return Disposable.Empty; }));
            Assert.True(_host.Activate(_definition, new[] { source }).Succeeded); var states = new List<EmberRedDotState>(); using var lease = _host.Observe(_left).Subscribe(states.Add);
            _host.Deactivate(); Assert.AreEqual(EmberRedDotStatus.Unavailable, states.Last().Status);
            Assert.True(_host.Activate(_definition, new[] { _source }).Succeeded); int previous = reads; old.OnNext(EmberRedDotChange.SourceInvalidated);
            Assert.AreEqual(previous, reads); _source.Set("a", new(4)); Assert.AreEqual(4, states.Last().TotalCount);
        }
        [Test] public void ObserverFaultIsolatedAndReentrantLoopBounded()
        {
            using var bad = _host.Observe(_left).Subscribe(_ => throw new Exception("observer")); int good = 0;
            using var goodLease = _host.Observe(_left).Subscribe(_ => good++);
            _source.Set("a", new(1)); Assert.AreEqual(2, good); Assert.True(_host.Diagnostics.Any(d => d.Code == "ObserverFault"));
            using var loop = _host.Observe(_left).Subscribe(s => { if (s.Status == EmberRedDotStatus.Ready) _source.Set("a", new(s.TotalCount == 1 ? 2 : 1)); });
            Assert.False(_host.IsActive); Assert.AreEqual("ReentrantLoop", _host.Query(_left).Diagnostics.Single().Code);
        }
        [Test] public void ForeignThreadRejected()
        {
            Exception error = null; var thread = new Thread(() => { try { _host.Query(_root); } catch (Exception ex) { error = ex; } });
            thread.Start(); thread.Join(); Assert.IsInstanceOf<InvalidOperationException>(error);
        }
        [Test] public void SynchronousSourceErrorAndFirstValueDisposalReleaseAllLeases()
        {
            int leases = 0;
            var source = new EmberRedDotSource("source", _ => EmberRedDotSample.Ready(new(9)), Observable.Create<EmberRedDotChange>(observer =>
            {
                leases++; observer.OnNext(EmberRedDotChange.SourceInvalidated); observer.OnError(new Exception("terminal"));
                return Disposable.Create(() => leases--);
            }));
            Assert.True(_host.Activate(_definition, new[] { source }).Succeeded); Assert.AreEqual(0, leases);
            Assert.AreEqual(EmberRedDotStatus.Unavailable, _host.Query(_left).Status); Assert.AreEqual("SourceFault", _host.Query(_left).Diagnostics[0].Code);
            Assert.True(_host.Activate(_definition, new[] { _source }).Succeeded);
            int firstValues = 0, completions = 0;
            using var first = _host.Observe(_left).Subscribe(_ => { firstValues++; if (firstValues == 1) _host.Dispose(); }, () => completions++);
            Assert.AreEqual(2, firstValues); Assert.AreEqual(1, completions); Assert.AreEqual(0, _host.ObserverCount); Assert.AreEqual(0, _host.SourceSubscriptionCount);
        }
    }
}
