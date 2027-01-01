using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace Ember.Core.Fsm.Tests
{
    public sealed class StartupProbe
    {
        private const BindingFlags PRIVATE = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly MethodInfo Configure = typeof(GameLauncher).GetMethod("ConfigureStateMachine", PRIVATE);
        private static readonly MethodInfo Managers = typeof(EmberManagerCollector).GetMethod("ScanAndCollect", PRIVATE);
        private static readonly MethodInfo Updates = typeof(EmberUpdateManager).GetMethod("CollectAll", PRIVATE);

        [TestCase(false)]
        [TestCase(true)]
        public void Measure(bool useFactories)
        {
            Assert.IsFalse(EmberModuleCollector.IsValid, "Cannot sample over an active module collector");
            var host = new GameObject("StartupProbe");
            host.SetActive(false);
            var recorder = Recorder.Get("GC.Alloc");
            bool wasEnabled = recorder.enabled;
            try
            {
                var launcher = host.AddComponent<GameLauncher>();
                if (useFactories) Bind(launcher, () => { });
                recorder.enabled = false;
                recorder.FilterToCurrentThread();
                recorder.enabled = true;
                var positive = new byte[8192];
                recorder.enabled = false;
                int control = recorder.sampleBlockCount;
                GC.KeepAlive(positive);
                Assert.Positive(control);
                var timer = new Stopwatch();
                var scan = new EmberManagerCollector();
                var updates = new EmberUpdateManager();
                var modules = EmberModuleCollector.Instance;
                for (int round = 0; round < 4; round++)
                {
                    recorder.enabled = true;
                    timer.Restart();
                    var discovery = new EmberStartupDiscovery();
                    object candidates;
                    using (discovery.Enter())
                    {
                        Configure.Invoke(launcher, new object[] { new EmberStateMachine() });
                        if (useFactories) modules.BindModules(Type.EmptyTypes);
                        modules.DiscoverModules();
                        candidates = Managers.Invoke(scan, null);
                        Updates.Invoke(updates, null);
                    }
                    timer.Stop();
                    recorder.enabled = false;
                    int allocations = recorder.sampleBlockCount;
                    string order = string.Join(",", ((List<(IEmberManager instance, int order)>)candidates)
                        .ConvertAll(item => item.instance.GetType().Name + "@" + item.order));
                    System.IO.File.AppendAllText("Temp/EmberStartup.tsv",
                        FormattableString.Invariant($"DISCOVERY\t{typeof(GameLauncher).Module.ModuleVersionId}\t{useFactories}\t{round}\t{discovery.ScanCount}\t{timer.Elapsed.TotalMilliseconds:F4}\t{allocations}\t{control}\t{order}\n"));
                    modules.DestroyAll();
                }
            }
            finally
            {
                recorder.enabled = false;
                recorder.CollectFromAllThreads();
                recorder.enabled = wasEnabled;
                EmberModuleCollector.Destroy();
                Object.DestroyImmediate(host);
            }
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
