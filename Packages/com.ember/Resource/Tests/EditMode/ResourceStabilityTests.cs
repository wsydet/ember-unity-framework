using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Ember.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Ember.Resource.Tests
{
    public sealed class ResourceStabilityTests
    {
        private sealed class Probe : ResourcesProvider, IResourceProvider
        {
            internal Action<bool> Finish;
            internal int Starts;
            internal bool Throw;
            internal int Unloads;
            internal int Loads;
            byte[] IResourceProvider.LoadFileSync(string path) { Loads++; return Array.Empty<byte>(); }
            EmberFileHandle IResourceProvider.LoadFileAsync(string path) { Loads++; return null; }
            EmberAssetHandle<T> IResourceProvider.LoadAssetHandle<T>(string path) { Loads++; return null; }
            void IResourceProvider.LoadAssetAsync<T>(string path, Action<T> complete) { Loads++; complete(null); }
            AsyncOperation IResourceProvider.LoadSceneAsync(string path, UnityEngine.SceneManagement.LoadSceneMode mode)
            {
                Loads++;
                return null;
            }
            void IResourceProvider.UnloadAsset(string path) => Unloads++;
            void IResourceProvider.Initialize(Action<bool> complete)
            {
                Starts++;
                Finish = complete;
                if (Throw) throw new Exception("backend probe");
            }
            void IResourceProvider.UnloadUnusedAssets() => Unloads++;
        }

        private EmberResourceManager _manager;

        [SetUp]
        public void SetUp()
        {
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
            _manager = new EmberResourceManager();
        }

        [TearDown]
        public void TearDown()
        {
            if (_manager == null) return;
            ((IEmberManager)_manager).Destroy();
            EmberServiceLocator.Unregister<IResourceProvider>();
            _manager = null;
        }

        [Test]
        public void PendingRejectsDuplicatesAndPublishesOnce()
        {
            var probe = new Probe();
            var results = new List<bool>();
            var ready = new List<IResourceProvider>();
            using var token = EmberEventBus.Subscribe(EmberBroadcastEvent.ResourceReady,
                () => ready.Add(_manager.IsInitialized ? EmberServiceLocator.TryResolve<IResourceProvider>() : null));
            _manager.Initialize(probe, results.Add);
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
            _manager.Initialize(probe, results.Add);
            Assert.AreEqual(1, probe.Starts);
            probe.Finish(true);
            probe.Finish(false);
            probe.Finish(true);
            var another = new Probe();
            _manager.Initialize(another, results.Add);
            Assert.AreEqual(0, another.Starts);
            CollectionAssert.AreEqual(new[] { false, true, true }, results);
            CollectionAssert.AreEqual(new[] { probe }, ready);
        }

        [Test]
        public void FailureThenRetryIgnoresOldCallback()
        {
            var first = new Probe();
            var second = new Probe();
            var results = new List<bool>();
            _manager.Initialize(first, results.Add);
            LogAssert.Expect(LogType.Error, new Regex("Resource system initialization failed"));
            first.Finish(false);
            _manager.Initialize(second, results.Add);
            first.Finish(true);
            Assert.IsFalse(_manager.IsInitialized);
            second.Finish(true);
            Assert.AreSame(second, EmberServiceLocator.Resolve<IResourceProvider>());
            CollectionAssert.AreEqual(new[] { false, true }, results);
        }

        [Test]
        public void DestroyCancelsPending()
        {
            var probe = new Probe();
            var results = new List<bool>();
            _manager.Initialize(probe, results.Add);
            ((IEmberManager)_manager).Destroy();
            probe.Finish(true);
            Assert.IsFalse(_manager.IsInitialized);
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
            CollectionAssert.AreEqual(new[] { false }, results);
        }

        [Test]
        public void SynchronousThrowAllowsRetryAndLateConflict()
        {
            var probe = new Probe { Throw = true };
            var external = new Probe();
            var results = new List<bool>();
            LogAssert.Expect(LogType.Error, new Regex("threw during initialization"));
            _manager.Initialize(probe, results.Add);
            var late = probe.Finish;
            probe.Throw = false;
            _manager.Initialize(probe, results.Add);
            late(true);
            EmberServiceLocator.Register<IResourceProvider>(external);
            probe.Finish(true);
            Assert.IsFalse(_manager.IsInitialized);
            Assert.AreSame(external, EmberServiceLocator.Resolve<IResourceProvider>());
            CollectionAssert.AreEqual(new[] { false, false }, results);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExistingRegistrationWins(bool lazy)
        {
            int calls = 0;
            var external = new Probe();
            if (lazy) EmberServiceLocator.RegisterLazy<IResourceProvider>(() => { calls++; return external; });
            else EmberServiceLocator.Register<IResourceProvider>(external);
            var probe = new Probe();
            var results = new List<bool>();
            _manager.Initialize(probe, results.Add);
            ((IEmberManager)_manager).Destroy();
            Assert.AreEqual(0, calls);
            Assert.AreSame(external, EmberServiceLocator.Resolve<IResourceProvider>());
            Assert.AreEqual(0, probe.Starts);
            CollectionAssert.AreEqual(new[] { false }, results);
        }

        [Test]
        public void ReRegisteredInstanceBelongsToNewOwner()
        {
            var probe = new Probe();
            _manager.Initialize(probe);
            probe.Finish(true);
            EmberServiceLocator.Unregister<IResourceProvider>();
            EmberServiceLocator.Register<IResourceProvider>(probe);
            ((IEmberManager)_manager).Destroy();
            Assert.AreSame(probe, EmberServiceLocator.Resolve<IResourceProvider>());
            Assert.AreEqual(0, probe.Unloads);
        }

        [TestCase("missing")]
        [TestCase("same")]
        [TestCase("different")]
        [TestCase("lazy")]
        public void LostOwnershipBlocksUseUntilShutdown(string replacement)
        {
            var previous = new Probe();
            var external = replacement == "same" ? previous : new Probe();
            _manager.Initialize(previous);
            previous.Finish(true);
            Assert.IsTrue(EmberServiceLocator.Unregister<IResourceProvider>());
            int factories = 0;
            if (replacement == "lazy")
                EmberServiceLocator.RegisterLazy<IResourceProvider>(() => { factories++; return external; });
            else if (replacement != "missing")
                EmberServiceLocator.Register<IResourceProvider>(external);

            Assert.IsFalse(_manager.IsInitialized);
            Assert.AreEqual(0f, _manager.Progress);
            var results = new List<bool>();
            _manager.Initialize(external, results.Add);
            CollectionAssert.AreEqual(new[] { false }, results);
            var manager = (IEmberManager)_manager;
            Assert.Throws<InvalidOperationException>(manager.Init);
            Assert.IsNull(_manager.LoadFileSync("probe"));
            using var file = _manager.LoadFileAsync("probe");
            Assert.IsFalse(file.Succeeded);
            using var handle = _manager.LoadAssetHandle<Texture>("probe");
            Assert.IsFalse(handle.Succeeded);
            int callbacks = 0;
            _manager.LoadAssetAsync<Texture>("probe", asset => { Assert.IsNull(asset); callbacks++; });
            Assert.AreEqual(1, callbacks);
            Assert.IsNull(_manager.LoadSceneAsync("probe"));
            _manager.UnloadAsset("probe");
            _manager.UnloadUnusedAssets();
            manager.Destroy();
            Assert.AreEqual(0, previous.Loads + external.Loads);
            Assert.AreEqual(0, previous.Unloads + external.Unloads);
            Assert.AreEqual(0, factories);
            if (replacement != "missing")
            {
                Assert.AreSame(external, EmberServiceLocator.Resolve<IResourceProvider>());
                EmberServiceLocator.Unregister<IResourceProvider>();
            }
            var next = new Probe();
            _manager.Initialize(next, results.Add);
            next.Finish(true);
            CollectionAssert.AreEqual(new[] { false, true }, results);
            Assert.AreSame(next, EmberServiceLocator.Resolve<IResourceProvider>());
            Assert.IsTrue(_manager.IsInitialized);
        }

        [Test]
        public void RevokedDuringReadyDoesNotReportSuccess()
        {
            using var token = EmberEventBus.Subscribe(EmberBroadcastEvent.ResourceReady,
                () => EmberServiceLocator.Unregister<IResourceProvider>());
            var results = new List<bool>();
            var probe = new Probe();
            _manager.Initialize(probe, results.Add);
            probe.Finish(true);
            CollectionAssert.AreEqual(new[] { false }, results);
            Assert.IsFalse(_manager.IsInitialized);
        }

        [Test]
        public void StartupRejectsPendingOrConflictingProvider()
        {
            var manager = (IEmberManager)_manager;
            var probe = new Probe();
            _manager.Initialize(probe);
            Assert.Throws<InvalidOperationException>(manager.Init);
            manager.Destroy();
            EmberServiceLocator.Register<IResourceProvider>(probe);
            Assert.Throws<InvalidOperationException>(manager.Init);
            manager.Destroy();
            Assert.AreSame(probe, EmberServiceLocator.Resolve<IResourceProvider>());
        }

        [Test]
        public void ReadyProviderSurvivesStartupAndShutdownIsReentrant()
        {
            var manager = (IEmberManager)_manager;
            var probe = new Probe();
            int shutdowns = 0;
            using var token = EmberEventBus.Subscribe(EmberBroadcastEvent.ResourceShutdown, () =>
            {
                shutdowns++;
                if (shutdowns == 1) manager.Destroy();
            });
            _manager.Initialize(probe);
            probe.Finish(true);
            manager.Init();
            Assert.AreSame(probe, EmberServiceLocator.Resolve<IResourceProvider>());
            manager.Destroy();
            manager.Destroy();
            Assert.AreEqual(1, shutdowns);
            Assert.AreEqual(1, probe.Unloads);
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
        }

        [Test]
        public void DefaultInitIsSynchronousAndIdempotent()
        {
            int ready = 0;
            using var token = EmberEventBus.Subscribe(EmberBroadcastEvent.ResourceReady, () => ready++);
            var manager = (IEmberManager)_manager;
            manager.Init();
            manager.Init();
            Assert.IsTrue(_manager.IsInitialized);
            Assert.IsInstanceOf<ResourcesProvider>(EmberServiceLocator.Resolve<IResourceProvider>());
            Assert.AreEqual(1, ready);
            manager.Destroy();
            Assert.IsFalse(EmberServiceLocator.IsRegistered<IResourceProvider>());
        }
    }
}
