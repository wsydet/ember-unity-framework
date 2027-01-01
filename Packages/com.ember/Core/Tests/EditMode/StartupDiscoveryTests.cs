using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ember.Core.Fsm.Tests
{
    public sealed class StartupDiscoveryTests
    {
        private const BindingFlags PRIVATE = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly MethodInfo Configure = typeof(GameLauncher).GetMethod("ConfigureStateMachine", PRIVATE);

        [EmberModule(1, Enabled = false)]
        private sealed class Disabled : IEmberModule
        {
            internal static int Reads;
            public static Disabled Instance { get { Reads++; return new Disabled(); } }
            public void OnInit() { }
            public void OnDestroy() { }
            public void ResetModuleData() { }
        }

        [Test]
        public void PartialLoadKeepsAvailableTypes()
        {
            var failure = new ReflectionTypeLoadException(new[] { null, typeof(InitState), null }, new Exception[2]);
            CollectionAssert.AreEqual(new[] { typeof(InitState) }, EmberStartupDiscovery.Available(failure));
        }

        [Test]
        public void NestedScopesRestoreOwnerAndFreshBootRescans()
        {
            var first = new EmberStartupDiscovery();
            var second = new EmberStartupDiscovery();
            var assembly = typeof(GameLauncher).Assembly;
            using (first.Enter())
            {
                var original = EmberStartupDiscovery.Types(assembly);
                using (second.Enter())
                    Assert.AreNotSame(original, EmberStartupDiscovery.Types(assembly));
                Assert.AreSame(original, EmberStartupDiscovery.Types(assembly));
            }
            Assert.AreEqual(1, first.ScanCount);
            Assert.AreEqual(1, second.ScanCount);
        }

        [Test]
        public void ManagerPriorityUsesTypeForTiesAndHandlesExtremeValues()
        {
            var a = new EmberUpdateManager();
            var b = new EmberTimerManager();
            int expected = string.CompareOrdinal(a.GetType().AssemblyQualifiedName, b.GetType().AssemblyQualifiedName);
            Assert.AreEqual(Math.Sign(expected), Math.Sign(EmberManagerCollector.CompareManagers((a, 5), (b, 5))));
            Assert.Less(EmberManagerCollector.CompareManagers((a, int.MinValue), (b, int.MaxValue)), 0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StateAndModuleDiscoveryHonorsFactoriesAndDisabledModules(bool useFactories)
        {
            Disabled.Reads = 0;
            var host = new GameObject("StartupDiscoveryTests");
            host.SetActive(false);
            try
            {
                var launcher = host.AddComponent<GameLauncher>();
                int calls = 0;
                var modules = new EmberModuleCollector();
                if (useFactories)
                {
                    Bind(launcher, () => calls++);
                    modules.BindModules(new[] { typeof(Disabled) });
                }
                var discovery = new EmberStartupDiscovery();
                using (discovery.Enter())
                {
                    Configure.Invoke(launcher, new object[] { new EmberStateMachine() });
                    modules.DiscoverModules();
                }
                Assert.AreEqual(useFactories ? 4 : 0, calls);
                Assert.AreEqual(useFactories, discovery.ScanCount == 0);
                Assert.Zero(Disabled.Reads);
                Assert.IsFalse(modules.TryGetModule<Disabled>(out _));
            }
            finally { Object.DestroyImmediate(host); }
        }

        private static void Bind(GameLauncher launcher, Action onCreate)
        {
            typeof(GameLauncher).GetField("_session", PRIVATE).SetValue(launcher, new EmberModeSession(null, default));
            typeof(GameLauncher).GetField("_factories", PRIVATE).SetValue(launcher, new EmberModeFactories
            {
                Init = () => { onCreate(); return new InitState(); },
                Main = () => { onCreate(); return new MainState(); },
                Gameplay = () => { onCreate(); return new GameplayState(); },
                Settings = () => { onCreate(); return new SettingsState(); }
            });
        }
    }
}
