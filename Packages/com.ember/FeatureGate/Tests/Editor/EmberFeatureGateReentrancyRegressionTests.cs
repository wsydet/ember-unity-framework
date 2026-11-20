using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core.Fsm;
using Ember.FeatureGate.UI;
using Ember.UIExtension;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.FeatureGate.Tests
{
    /// <summary>A1 独立验收问题的契约回归，不依赖产品全流程或技能重新接入。</summary>
    public sealed class EmberFeatureGateReentrancyRegressionTests
    {
        private sealed class SourceModel : IDisposable
        {
            internal int Value, ActiveSubscriptions, TotalSubscriptions;
            private readonly Subject<EmberConditionChange> _changes = new();
            internal readonly EmberConditionDependency Key = new("source", "x", "value");

            internal EmberConditionSourceRegistry Registry(bool replay)
            {
                var registry = new EmberConditionSourceRegistry();
                registry.Register(new EmberConditionSource<SourceModel>("source", this, () => true,
                    Observable.Create<EmberConditionChange>(observer =>
                    {
                        ActiveSubscriptions++; TotalSubscriptions++;
                        var subscription = _changes.Subscribe(observer);
                        if (replay) observer.OnNext(new(Key));
                        return Disposable.Create(() => { subscription.Dispose(); ActiveSubscriptions--; });
                    })));
                return registry;
            }
            internal void Notify() => _changes.OnNext(new(Key));
            public void Dispose() => _changes.Dispose();
        }

        private static readonly EmberFeatureId ID = new("a1-reentrant-feature");

        private static EmberFeatureGate CreateGate(SourceModel model, bool replay)
        {
            var condition = new EmberObservedConditionDefinition("sample", "Sample", Array.Empty<EmberConditionParameterSpec>(),
                args => new EmberObservedLeafPlan(new[] { model.Key }, context =>
                {
                    if (!context.TryGet<SourceModel>("source", out var read, out var diagnostic)) return EmberConditionLeafState.FromDiagnostic(diagnostic);
                    return new(read.Value > 0, "value", read.Value.ToString(), read.Value, 1);
                }));
            var gate = new EmberFeatureGate();
            Assert.True(gate.Activate(new[] { new EmberFeatureDefinition(ID, new("root", new EmberConditionNode("root", "sample"))) },
                new[] { condition }, model.Registry(replay)).Succeeded);
            return gate;
        }

        [TestCase(true, false)] [TestCase(true, true)]
        [TestCase(false, false)] [TestCase(false, true)]
        public void PlainButtonReleasePreservesUpdatedBusinessBaseline(bool initial, bool disposeScope)
        {
            var root = new GameObject("A1 plain owner");
            var target = new GameObject("A1 plain target", typeof(RectTransform), typeof(Button)); target.transform.SetParent(root.transform);
            var button = target.GetComponent<Button>(); button.interactable = initial;
            var scope = new EUIFeatureBindingScope(null, root);
            try
            {
                scope.Bind("entry", ID, new EUIFeatureTarget(target, button), EUIFeaturePresentation.Disable); scope.Resume();
                scope.SetBaseInteractable("entry", !initial);
                Assert.False(button.interactable, "A closed gate must still block input regardless of the business baseline.");
                if (disposeScope) scope.Dispose(); else scope.Unbind("entry");
                Assert.AreEqual(!initial, button.interactable, "Release must use the most recently supplied business baseline.");
                Assert.AreEqual(0, scope.BindingCount);
            }
            finally { scope.Dispose(); UnityEngine.Object.DestroyImmediate(root); }
        }

        [TestCase(true, true, true, true)] [TestCase(true, true, true, false)]
        [TestCase(true, false, true, true)] [TestCase(true, false, true, false)]
        [TestCase(false, true, true, true)] [TestCase(false, true, true, false)]
        [TestCase(false, false, true, true)] [TestCase(false, false, true, false)]
        [TestCase(true, true, false, true)] [TestCase(true, true, false, false)]
        [TestCase(true, false, false, true)] [TestCase(true, false, false, false)]
        [TestCase(false, true, false, true)] [TestCase(false, true, false, false)]
        [TestCase(false, false, false, true)] [TestCase(false, false, false, false)]
        public void EnhancedButtonRestoresBusinessBaselineAndIndependentInput(bool initialBusiness, bool initialInput, bool lockedClicks, bool disposeScope)
        {
            var root = new GameObject("A1 enhanced owner");
            var target = new GameObject("A1 enhanced target", typeof(RectTransform), typeof(EUIButtonEx)); target.transform.SetParent(root.transform);
            var button = target.GetComponent<EUIButtonEx>(); button.SetEnabled(initialBusiness); button.interactable = initialInput;
            var scope = new EUIFeatureBindingScope(null, root);
            try
            {
                scope.Bind("entry", ID, new EUIFeatureTarget(target, button, canClickWhenLocked: lockedClicks), EUIFeaturePresentation.Disable);
                scope.Resume(); scope.SetBaseInteractable("entry", !initialBusiness);
                Assert.False(button.EnableState);
                Assert.AreEqual(lockedClicks, button.interactable, "Locked hint hits are independent of business EnableState.");
                if (disposeScope) scope.Dispose(); else scope.Unbind("entry");
                Assert.AreEqual(!initialBusiness, button.EnableState, "Release must preserve the updated business baseline.");
                Assert.AreEqual(initialInput, button.interactable, "Release must restore the independent pre-binding native input setting.");
            }
            finally { scope.Dispose(); UnityEngine.Object.DestroyImmediate(root); }
        }

        [TestCase(false, false)] [TestCase(false, true)] [TestCase(true, false)] [TestCase(true, true)]
        public void FreshConsumerKeepsSourceWhenLastOldConsumerDisposes(bool replay, bool queryFromOld)
        {
            using var model = new SourceModel(); using var gate = CreateGate(model, replay);
            bool armed = false; IDisposable first = null;
            first = gate.Observe(ID).Subscribe(state =>
            {
                if (!armed) return;
                if (queryFromOld) gate.Query(ID);
                first.Dispose();
            });
            try
            {
                model.Value = 1; armed = true;
                var values = new List<double?>();
                var second = gate.Observe(ID).Subscribe(state => { values.Add(state.Leaves[0].State.Current); gate.Query(ID); });
                try
                {
                    CollectionAssert.AreEqual(new double?[] { 1 }, values, "A fresh subscription receives exactly one current value, including synchronous replay.");
                    Assert.AreEqual(1, gate.ObservedFeatureCount); Assert.AreEqual(1, gate.UpstreamSubscriptionCount);
                    Assert.AreEqual(1, model.ActiveSubscriptions); Assert.AreEqual(1, model.TotalSubscriptions, "Handover must not detach and resubscribe the source.");
                    model.Value = 0; model.Notify(); gate.Query(ID);
                    model.Value = 2; model.Notify();
                    CollectionAssert.AreEqual(new double?[] { 1, 0, 2 }, values, "The live new consumer must keep receiving subsequent changes after callback disposal/query.");
                }
                finally { second.Dispose(); }
                Assert.AreEqual(0, gate.ObservedFeatureCount); Assert.AreEqual(0, model.ActiveSubscriptions);
            }
            finally { first.Dispose(); }
        }

        [TestCase(false)] [TestCase(true)]
        public void HostDisposalDuringFreshHandoverCompletesNewConsumerOnce(bool replay)
        {
            using var model = new SourceModel(); using var gate = CreateGate(model, replay);
            bool armed = false; IDisposable first = null;
            first = gate.Observe(ID).Subscribe(state => { if (armed) { first.Dispose(); gate.Dispose(); } });
            try
            {
                model.Value = 1; armed = true;
                var terminalCodes = new List<string>(); int completed = 0;
                using var second = gate.Observe(ID).Subscribe(state => terminalCodes.Add(state.Diagnostics.Single().Code), () => completed++);
                CollectionAssert.AreEqual(new[] { "Disposed" }, terminalCodes);
                Assert.AreEqual(1, completed); Assert.AreEqual(0, model.ActiveSubscriptions); Assert.AreEqual(0, gate.ObservedFeatureCount);
                model.Value = 0; model.Notify(); Assert.AreEqual(1, terminalCodes.Count);
            }
            finally { first.Dispose(); }
        }

        [TestCase(false)] [TestCase(true)]
        public void TakeOneCallbackQueryDisposesLeaseAndNextConsumerStillObserves(bool replay)
        {
            using var model = new SourceModel(); using var gate = CreateGate(model, replay);
            bool armed = false; IDisposable first = null;
            first = gate.Observe(ID).Subscribe(state => { if (armed) first.Dispose(); });
            try
            {
                model.Value = 1; armed = true; int transient = 0;
                using var once = gate.Observe(ID).Take(1).Subscribe(state => { transient++; gate.Query(ID); });
                Assert.AreEqual(1, transient); Assert.AreEqual(0, model.ActiveSubscriptions); Assert.AreEqual(0, gate.ObservedFeatureCount);
                var values = new List<double?>(); using var third = gate.Observe(ID).Subscribe(state => values.Add(state.Leaves[0].State.Current));
                Assert.AreEqual(1, model.ActiveSubscriptions);
                model.Value = 0; model.Notify();
                CollectionAssert.AreEqual(new double?[] { 1, 0 }, values);
            }
            finally { first.Dispose(); }
        }
    }
}
