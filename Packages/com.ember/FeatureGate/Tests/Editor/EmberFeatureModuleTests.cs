using System;
using System.Collections;
using System.Reflection;
using Ember.Core;
using Ember.Core.Fsm;
using Ember.FeatureGate.Integration;
using NUnit.Framework;
using UniRx;

namespace Ember.FeatureGate.Tests
{
    [EmberModule(982072, Enabled = true)]
    public sealed class FeatureCounterModule : EmberFeatureGateModuleBase<FeatureCounterModule>
    {
        public int Activations;
        protected override EmberFeatureActivationResult ActivateFeatures(EmberFeatureGate host)
        { Activations++; return host.Activate(new[] { new EmberFeatureDefinition(new("explicit-true"), EmberConditionExpression.True()) }, Array.Empty<EmberObservedConditionDefinition>(), new()); }
    }
    [EmberModule(982073, Enabled = false)]
    public sealed class DisabledFeatureCounterModule : EmberFeatureGateModuleBase<DisabledFeatureCounterModule>
    {
        protected override EmberFeatureActivationResult ActivateFeatures(EmberFeatureGate host) => throw new InvalidOperationException("Disabled module must not activate.");
    }
    public sealed class EmberFeatureModuleTests
    {
        [Test]
        public void DisabledMetadataDoesNotConstructOrRegisterAndAbstractBaseIsNotAManager()
        {
            var collector = new EmberModuleCollector();
            Assert.False(DisabledFeatureCounterModule.IsValid);
            Assert.False(collector.IsModuleEnabled<DisabledFeatureCounterModule>());
            Assert.False(DisabledFeatureCounterModule.IsValid);
            Assert.False(typeof(IEmberManager).IsAssignableFrom(typeof(FeatureCounterModule)));
            Assert.True(typeof(EmberFeatureGateModuleBase<>).IsAbstract);
        }

        [Test]
        public void CollectorIsolatedPhaseInitDestroyAndRestartUseOneHost()
        {
            Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
            var module = new FeatureCounterModule(); var host = module.Features;
            var collector = new EmberModuleCollector();
            // Scope discovery to this one known test entry, without scanning/constructing product modules.
            var entryType = typeof(EmberModuleCollector).GetNestedType("ModuleEntry", BindingFlags.NonPublic);
            var entry = Activator.CreateInstance(entryType, module, 982072);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var list = (IList)typeof(EmberModuleCollector).GetField("_all", flags).GetValue(collector); list.Add(entry);
            var phaseList = (IList)Activator.CreateInstance(list.GetType()); phaseList.Add(entry);
            ((IDictionary)typeof(EmberModuleCollector).GetField("_phaseMap", flags).GetValue(collector)).Add(982072, phaseList);
            typeof(EmberModuleCollector).GetField("_scanned", flags).SetValue(collector, true);
            try
            {
                Assert.AreEqual(EmberFeatureStatus.NotReady, host.Query(new("explicit-true")).Status);
                collector.InitPhase(982071); Assert.False(module.IsReady);
                collector.InitPhase(982072); collector.InitPhase(982072); Assert.AreEqual(1, module.Activations);
                Assert.AreSame(host, EmberServiceLocator.TryResolve<IEmberFeatureGate>());
                collector.DestroyPhase(982072); Assert.False(module.IsReady); Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
                collector.InitPhase(982072); Assert.AreEqual(2, module.Activations); Assert.AreSame(host, module.Features);
            }
            finally { collector.DestroyPhase(982072); ((EmberFeatureGate)host).Dispose(); }
        }

        [Test]
        public void ConflictingServiceIsNeverOverwrittenOrRemovedByAnotherModule()
        {
            Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
            using var original = new EmberFeatureGate(); var module = new FeatureCounterModule();
            EmberServiceLocator.Register<IEmberFeatureGate>(original);
            try
            {
                Assert.Throws<InvalidOperationException>(() => ((IEmberModule)module).OnInit());
                ((IEmberModule)module).OnDestroy(); Assert.AreSame(original, EmberServiceLocator.TryResolve<IEmberFeatureGate>());
            }
            finally { EmberServiceLocator.Unregister<IEmberFeatureGate>(); ((EmberFeatureGate)module.Features).Dispose(); }
        }

        [Test]
        public void EventBusAdapterDisposesOnlyItsOwnRegistration()
        {
            const int key = 982074; int own = 0, other = 0;
            using var independent = EmberEventBus.Subscribe<int>(key, _ => other++);
            var changes = EmberConditionChangeAdapter.FromRegistration(callback => EmberEventBus.Subscribe<int>(key,
                id => callback(new(new("legacy", id.ToString(), "value")))));
            var observer = changes.Subscribe(_ => own++);
            EmberEventBus.OnNext(key, 1); observer.Dispose(); EmberEventBus.OnNext(key, 2);
            Assert.AreEqual(1, own); Assert.AreEqual(2, other);
        }
    }
}
