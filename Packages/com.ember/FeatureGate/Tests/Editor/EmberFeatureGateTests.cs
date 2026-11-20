using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Fsm;
using Ember.FeatureGate.Table;
using Ember.FeatureGate.UI;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.FeatureGate.Tests
{
    public sealed class EmberFeatureGateTests
    {
        private sealed class Model
        {
            internal int Value, Reads, Subscriptions;
            internal bool Ready = true;
            internal readonly Subject<EmberConditionChange> Changes = new();
            internal EmberConditionSource<Model> Source(string id) => new(id, this, () => Ready,
                Observable.Create<EmberConditionChange>(o => { Subscriptions++; var d = Changes.Subscribe(o); return Disposable.Create(() => { d.Dispose(); Subscriptions--; }); }));
            internal void Notify(string source = "a", string entity = "x", string aspect = "value", long? revision = null) =>
                Changes.OnNext(new(new(source, entity, aspect), revision: revision));
        }
        private static readonly EmberFeatureId ID = new("sample");
        private static EmberConditionNode Leaf(string node, string source, float minimum = 3) => new(node, "minimum", new[] {
            new EmberConditionParameter("minimum", EmberConditionValueKind.Number, minimum),
            new EmberConditionParameter("source", EmberConditionValueKind.Text, text: source) });
        private static EmberObservedConditionDefinition Condition() => new("minimum", "Minimum", new[] {
            new EmberConditionParameterSpec("source", "Source", EmberConditionValueKind.Text),
            new EmberConditionParameterSpec("minimum", "Minimum", EmberConditionValueKind.Number) }, args => {
                string source = args[0].Text; float minimum = args[1].Number;
                if (string.IsNullOrWhiteSpace(source) || minimum < 0 || minimum != Math.Floor(minimum)) throw new ArgumentException("Nonnegative integer minimum required.");
                return new(new[] { new EmberConditionDependency(source, "x", "value") }, context => {
                    if (!context.TryGet<Model>(source, out var read, out var diagnostic)) return EmberConditionLeafState.FromDiagnostic(diagnostic);
                    read.Reads++; return new(read.Value >= minimum, "Minimum", read.Value.ToString(), read.Value, minimum);
                });
            });
        private static EmberConditionSourceRegistry Registry(Model a, Model b = null)
        { var registry = new EmberConditionSourceRegistry(); registry.Register(a.Source("a")); if (b != null) registry.Register(b.Source("b")); return registry; }
        private static EmberFeatureActivationResult Activate(EmberFeatureGate gate, Model a, Model b = null, string kind = "and") =>
            gate.Activate(new[] { new EmberFeatureDefinition(ID, b == null ? new("l", Leaf("l", "a")) :
                new("root", new EmberConditionNode("root", kind, null, "left", "right"), Leaf("left", "a"), Leaf("right", "b"))) }, new[] { Condition() }, Registry(a, b));

        [Test]
        public void QueryReadsCurrentWithoutEventsAndWithoutSubscriptions()
        {
            var a = new Model { Value = 3 }; using var gate = new EmberFeatureGate();
            Assert.True(Activate(gate, a).Succeeded); Assert.True(gate.Query(ID).IsOpen); Assert.AreEqual(0, a.Subscriptions);
            a.Value = 0; Assert.False(gate.Query(ID).IsOpen); Assert.AreEqual(2, a.Reads);
        }

        [TestCase("and", 0, 0)] [TestCase("or", 3, 0)]
        public void ShortCircuitStillSamplesAndObservesEveryLeaf(string kind, int first, int second)
        {
            var a = new Model { Value = first }; var b = new Model { Value = second }; using var gate = new EmberFeatureGate();
            Activate(gate, a, b, kind); var values = new List<EmberFeatureState>(); using var sub = gate.Observe(ID).Subscribe(values.Add);
            Assert.AreEqual(1, b.Reads); Assert.AreEqual(1, b.Subscriptions);
            b.Value = 1; b.Notify("b"); Assert.AreEqual(2, b.Reads); Assert.AreEqual(2, values.Count);
            Assert.AreEqual(2, values.Last().Leaves.Count); Assert.IsTrue(values[0].Trace.Any(t => t.Result == null));
        }

        [Test]
        public void SharedSourceAndFeatureDeduplicateAndIsolateUnrelatedKeys()
        {
            var a = new Model(); using var gate = new EmberFeatureGate(); Activate(gate, a);
            int c1 = 0, c2 = 0; var one = gate.Observe(ID).Subscribe(_ => c1++); var two = gate.Observe(ID).Subscribe(_ => c2++);
            Assert.AreEqual(1, a.Subscriptions); int reads = a.Reads;
            a.Notify(entity: "other"); a.Notify(aspect: "other"); Assert.AreEqual(reads, a.Reads);
            a.Notify(); Assert.AreEqual(reads + 1, a.Reads); Assert.AreEqual(1, c1); Assert.AreEqual(1, c2);
            a.Value = 1; a.Notify(); Assert.AreEqual(2, c1); Assert.AreEqual(2, c2);
            one.Dispose(); Assert.AreEqual(1, a.Subscriptions); two.Dispose(); Assert.AreEqual(0, a.Subscriptions); Assert.AreEqual(0, gate.ObservedFeatureCount);
        }

        [Test]
        public void SecondSubscriberGetsFreshValueAndProgressAndRelockArePublished()
        {
            var a = new Model(); using var gate = new EmberFeatureGate(); Activate(gate, a);
            var states = new List<EmberFeatureState>(); using var first = gate.Observe(ID).Subscribe(states.Add);
            a.Value = 2; EmberFeatureState second = null; using var next = gate.Observe(ID).Subscribe(s => second = s);
            Assert.AreEqual(2, states.Count); Assert.AreEqual(2, second.Leaves[0].State.Current);
            a.Value = 3; a.Notify(); a.Value = 0; a.Notify();
            CollectionAssert.AreEqual(new[] { false, false, true, false }, states.Select(s => s.IsOpen));
        }

        [TestCase("not")] [TestCase("or")]
        public void NotReadyAndMissingProviderNeverInvertIntoOpen(string kind)
        {
            var a = new Model { Ready = false }; using var gate = new EmberFeatureGate();
            var expression = kind == "not" ? new EmberConditionExpression("r", new EmberConditionNode("r", "not", null, "l"), Leaf("l", "a")) :
                new("r", new EmberConditionNode("r", "or", null, "t", "l"), new EmberConditionNode("t", "true"), Leaf("l", "a"));
            gate.Activate(new[] { new EmberFeatureDefinition(ID, expression) }, new[] { Condition() }, Registry(a));
            Assert.AreEqual(EmberFeatureStatus.NotReady, gate.Query(ID).Status);
            a.Ready = true; using var sub = gate.Observe(ID).Subscribe(_ => { }); a.Notify(); Assert.AreNotEqual(EmberFeatureStatus.NotReady, gate.Query(ID).Status);
            Assert.False(gate.Activate(new[] { new EmberFeatureDefinition(ID, expression) }, new[] { Condition() }, new()).Succeeded);
            Assert.AreEqual(EmberFeatureStatus.InvalidConfiguration, gate.Query(ID).Status);
        }

        [TestCase(false)] [TestCase(true)]
        public void TerminatedSourceFailsClosedUntilActivate(bool completed)
        {
            var a = new Model { Value = 3 }; using var gate = new EmberFeatureGate(); Activate(gate, a);
            EmberFeatureState current = null; using var sub = gate.Observe(ID).Subscribe(s => current = s);
            if (completed) a.Changes.OnCompleted(); else a.Changes.OnError(new Exception("Expected source error"));
            Assert.AreEqual(EmberFeatureStatus.Unavailable, current.Status); Assert.False(gate.Query(ID).IsOpen);
            var replacement = new Model { Value = 3 }; Activate(gate, replacement); Assert.True(current.IsOpen); Assert.AreEqual(0, a.Subscriptions);
        }

        [Test]
        public void DeactivateReactivateDisposeAndObserverIsolation()
        {
            var a = new Model { Value = 3 }; var gate = new EmberFeatureGate(); Activate(gate, a); int calls = 0, completed = 0;
            using var bad = gate.Observe(ID).Subscribe(_ => throw new Exception("Expected observer failure"));
            using var good = gate.Observe(ID).Subscribe(_ => calls++, () => completed++);
            gate.Deactivate(); Assert.AreEqual(0, a.Subscriptions); Assert.AreEqual(2, calls);
            Activate(gate, a); Assert.AreEqual(1, a.Subscriptions); Assert.AreEqual(3, calls);
            gate.Dispose(); Assert.AreEqual(4, calls); Assert.AreEqual(1, completed); Assert.AreEqual(0, a.Subscriptions);
            Assert.AreEqual("Disposed", gate.Query(ID).Diagnostics[0].Code);
        }

        [Test]
        public void SynchronousReplayProducesOneInitialValueAndNoRecursiveQueryPublish()
        {
            var a = new Model(); var registry = new EmberConditionSourceRegistry();
            registry.Register(new EmberConditionSource<Model>("a", a, () => true, Observable.Return(new EmberConditionChange(new("a", "x", "value"))).Concat(Observable.Never<EmberConditionChange>())));
            using var gate = new EmberFeatureGate(); gate.Activate(new[] { new EmberFeatureDefinition(ID, new("l", Leaf("l", "a"))) }, new[] { Condition() }, registry);
            int count = 0; using var sub = gate.Observe(ID).Subscribe(_ => { count++; gate.Query(ID); }); Assert.AreEqual(1, count);
        }

        [Test]
        public void CallbackQueryChangesQueueAndDisposeDeliversTerminalBeforeComplete()
        {
            var a = new Model(); var gate = new EmberFeatureGate(); Activate(gate, a);
            var states = new List<string>(); bool armed = false;
            using var sub = gate.Observe(ID).Subscribe(s => {
                states.Add(s.Diagnostics.FirstOrDefault()?.Code ?? s.Leaves[0].State.Current.ToString());
                if (armed && s.Leaves.Count > 0 && s.Leaves[0].State.Current == 1) { a.Value = 2; gate.Query(ID); }
                else if (armed && s.Leaves.Count > 0 && s.Leaves[0].State.Current == 2) gate.Dispose();
            }, () => states.Add("Complete"));
            armed = true; a.Value = 1; a.Notify();
            CollectionAssert.AreEqual(new[] { "0", "1", "2", "Disposed", "Complete" }, states);
            Assert.AreEqual(0, a.Subscriptions);
        }

        [TestCase(-1)] [TestCase(1.5f)] [TestCase(float.NaN)]
        public void InvalidParametersAndUnknownKindsFailActivation(float minimum)
        {
            using var gate = new EmberFeatureGate(); var a = new Model();
            Assert.False(gate.Activate(new[] { new EmberFeatureDefinition(ID, new("l", Leaf("l", "a", minimum))) }, new[] { Condition() }, Registry(a)).Succeeded);
            Assert.AreEqual(EmberFeatureStatus.InvalidConfiguration, gate.Query(ID).Status);
        }

        [Test]
        public void TableRejectsReferencesCyclesOrdersOrphansAndDuplicateIds()
        {
            var rows = new[] { new EmberFeatureRow("f", "r"), new EmberFeatureRow("f", "r") };
            var nodes = new[] { new EmberFeatureConditionNodeRow("r", "and"), new EmberFeatureConditionNodeRow("orphan", "true") };
            var edges = new[] { new EmberFeatureConditionEdgeRow("e1", "r", "r", 0), new EmberFeatureConditionEdgeRow("e2", "r", "missing", 0) };
            Assert.False(EmberFeatureTableAdapter.TryBuild(rows, nodes, edges, Array.Empty<EmberFeatureConditionParameterRow>(), new[] { Condition() }, out _, out var errors));
            foreach (string code in new[] { "NodeReferenceMissing", "DuplicateEdgeOrder", "DuplicateOrEmptyFeature", "OrphanNode", "InvalidFeatureExpression" }) Assert.True(errors.Any(d => d.Code == code), code);
        }

        [Test]
        public void ScopeSlotReplacementOldHandleAndOwnershipRestore()
        {
            var root = new GameObject("Feature owner"); var child = new GameObject("Feature target", typeof(RectTransform), typeof(Button), typeof(CanvasGroup)); child.transform.SetParent(root.transform);
            var a = new Model(); using var gate = new EmberFeatureGate(); Activate(gate, a);
            try
            {
                using var scope = new EUIFeatureBindingScope(gate, root);
                var old = scope.Bind("entry", ID, new EUIFeatureTarget(child), EUIFeaturePresentation.Hide); scope.Resume(); Assert.False(child.activeSelf); Assert.AreEqual(1, a.Subscriptions);
                scope.Bind("entry", ID, new EUIFeatureTarget(child), EUIFeaturePresentation.Hide); old.Dispose(); Assert.AreEqual(1, scope.BindingCount);
                using var other = new EUIFeatureBindingScope(gate, root);
                Assert.Throws<InvalidOperationException>(() => other.Bind("other", ID, new EUIFeatureTarget(child), EUIFeaturePresentation.Hide));
                scope.Suspend(); Assert.AreEqual(0, a.Subscriptions); a.Value = 3; scope.Resume(); Assert.True(child.activeSelf);
                scope.Unbind("entry"); Assert.True(child.activeSelf); Assert.AreEqual(0, a.Subscriptions);
                Assert.Throws<ArgumentException>(() => scope.Bind("root", ID, new EUIFeatureTarget(root), EUIFeaturePresentation.Hide));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void ObservedReadinessFallsBackAndRecoversWithCurrentData()
        {
            var a = new Model { Value = 3 }; using var gate = new EmberFeatureGate(); Activate(gate, a);
            var statuses = new List<EmberFeatureStatus>(); using var sub = gate.Observe(ID).Subscribe(s => statuses.Add(s.Status));
            a.Ready = false; a.Changes.OnNext(new(new("a", "", ""), EmberConditionChangeKind.ReadinessChanged));
            a.Value = 0; a.Ready = true; a.Changes.OnNext(new(new("a", "", ""), EmberConditionChangeKind.SourceInvalidated));
            CollectionAssert.AreEqual(new[] { EmberFeatureStatus.Open, EmberFeatureStatus.NotReady, EmberFeatureStatus.Locked }, statuses);
            Assert.AreEqual(1, a.Subscriptions);
        }

        [Test]
        public void RecycledTargetAndServiceReplacementRejectOldUpdates()
        {
            var root = new GameObject("Item owner"); var oldTarget = new GameObject("Old item target"); var newTarget = new GameObject("New item target");
            oldTarget.transform.SetParent(root.transform); newTarget.transform.SetParent(root.transform);
            var a = new Model(); var b = new Model { Value = 3 };
            using var oldService = new EmberFeatureGate(); using var newService = new EmberFeatureGate(); Activate(oldService, a); Activate(newService, b);
            try
            {
                using var scope = new EUIFeatureBindingScope(oldService, root);
                var oldHandle = scope.Bind("item", ID, new EUIFeatureTarget(oldTarget), EUIFeaturePresentation.Hide); scope.Resume(); Assert.False(oldTarget.activeSelf);
                scope.Bind("item", ID, new EUIFeatureTarget(newTarget), EUIFeaturePresentation.Hide); oldHandle.Dispose();
                Assert.True(oldTarget.activeSelf); Assert.False(newTarget.activeSelf); Assert.AreEqual(1, scope.BindingCount);
                scope.SetService(newService); Assert.True(newTarget.activeSelf); Assert.AreEqual(0, a.Subscriptions); Assert.AreEqual(1, b.Subscriptions);
                a.Value = 0; a.Notify(); Assert.True(newTarget.activeSelf);
                scope.SetService(null); Assert.False(newTarget.activeSelf); Assert.AreEqual(0, b.Subscriptions);
                scope.SetService(newService); Assert.True(newTarget.activeSelf); scope.Suspend(); Assert.AreEqual(0, b.Subscriptions);
                b.Value = 0; scope.Resume(); Assert.False(newTarget.activeSelf); Assert.AreEqual(1, b.Subscriptions);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
