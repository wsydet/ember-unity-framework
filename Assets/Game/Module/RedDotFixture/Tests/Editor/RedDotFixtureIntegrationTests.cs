using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core;
using Ember.FeatureGate;
using Ember.RedDot;
using Ember.RedDot.FeatureGate;
using Game.Module;
using NUnit.Framework;
using UniRx;
using UnityEditor;
using UnityEngine;

namespace Game.RedDotFixture.Tests
{
    public sealed class RedDotFixtureIntegrationTests
    {
        [TestCase("Initialize", true)] [TestCase("Initialize", false)]
        [TestCase("Reset", true)] [TestCase("Reset", false)]
        [TestCase("Destroy", true)] [TestCase("Destroy", false)]
        public void RD_A03_LegacyFinalNotificationCannotOverwriteReentrantGeneration(string outer, bool initializeInside)
        {
            var config = Config(); var module = new RedDotModule(); Assert.True(module.TryInitialize(config));
            module.SetRedNode(RedDotType.Mail_Unread, 3);
            var oldRoot = module.GetNode(RedDotUIItemType.Main_Mail); var oldChild = module.GetNode(RedDotUIItemType.Mail_Tab);
            bool reentered = false; int finalNotifications = 0;
            oldRoot.NumChanged += _ =>
            {
                finalNotifications++; if (reentered) return; reentered = true;
                Assert.AreEqual(0, oldRoot.Num); Assert.AreEqual(0, oldChild.Num);
                if (initializeInside) Assert.True(module.TryInitialize(config)); else ((IEmberModule)module).ResetModuleData();
            };
            var host = (EmberRedDotHost)module.RedDots;
            try
            {
                if (outer == "Initialize") Assert.False(module.TryInitialize(config), "Outer request was superseded inside its final notification.");
                else if (outer == "Reset") ((IEmberModule)module).ResetModuleData(); else ((IEmberModule)module).OnDestroy();
                Assert.True(reentered); Assert.AreEqual(1, finalNotifications); Assert.AreEqual(initializeInside, host.IsActive);
                Assert.AreEqual(initializeInside ? 1 : 0, host.SourceSubscriptionCount); Assert.AreEqual(initializeInside ? 2 : 0, host.ObserverCount);
                oldRoot.SetNum(RedDotType.Task_Daily_Reward, 99); oldChild.SetNum(RedDotType.Mail_Unread, 99);
                if (initializeInside)
                {
                    var root = module.GetNode(RedDotUIItemType.Main_Mail); Assert.AreNotSame(oldRoot, root); Assert.AreEqual(0, root.State.TotalCount);
                    module.SetRedNode(RedDotType.Mail_Unread, 4); Assert.AreEqual(4, root.State.TotalCount); Assert.AreEqual(0, oldRoot.Num);
                    Assert.AreEqual(1, finalNotifications);
                }
                else Assert.IsNull(module.GetNode(RedDotUIItemType.Main_Mail));
            }
            finally { ((IEmberModule)module).OnDestroy(); host.Dispose(); UnityEngine.Object.DestroyImmediate(config); }
        }
        [Test] public void RD_A03_ServiceInvalidationCallbackCanRebuildBeforeOldFacadeNotifications()
        {
            var config = Config(); var module = new RedDotModule(); module.TryInitialize(config); var host = (EmberRedDotHost)module.RedDots;
            bool reentered = false; var id = new EmberRedDotNodeId("legacy/node/1");
            using var lease = host.Observe(id).Subscribe(state =>
            { if (!reentered && state.Status == EmberRedDotStatus.Unavailable) { reentered = true; Assert.True(module.TryInitialize(config)); } });
            try
            {
                Assert.False(module.TryInitialize(config)); Assert.True(reentered); Assert.True(host.IsActive);
                Assert.AreEqual(1, host.SourceSubscriptionCount); Assert.AreEqual(3, host.ObserverCount);
                module.SetRedNode(RedDotType.Mail_Unread, 6); Assert.AreEqual(6, module.GetNode(RedDotUIItemType.Main_Mail).State.TotalCount);
            }
            finally { lease.Dispose(); ((IEmberModule)module).OnDestroy(); host.Dispose(); UnityEngine.Object.DestroyImmediate(config); }
        }
        private sealed class TerminalGate : IEmberFeatureGate, IDisposable
        {
            private readonly Dictionary<EmberFeatureId, Subject<EmberFeatureState>> _streams = new();
            public int Subscriptions;
            public EmberFeatureState Query(EmberFeatureId id) => new(id, EmberFeatureStatus.Open);
            public IObservable<EmberFeatureState> Observe(EmberFeatureId id) => Observable.Create<EmberFeatureState>(observer =>
            {
                if (!_streams.TryGetValue(id, out var stream)) { stream = new(); _streams.Add(id, stream); }
                Subscriptions++; var lease = stream.Subscribe(observer); observer.OnNext(Query(id));
                return Disposable.Create(() => { Subscriptions--; lease.Dispose(); });
            });
            public void Complete(EmberFeatureId id) => _streams[id].OnCompleted();
            public void Fail(EmberFeatureId id) => _streams[id].OnError(new Exception("gate observation fault"));
            public void Dispose() { foreach (var stream in _streams.Values) stream.Dispose(); }
        }
        [TestCase(false)] [TestCase(true)]
        public void RD_A04_GateTerminationIsPerFeatureButUnderlyingTerminationStillFailsHealthyKeys(bool sourceError)
        {
            using var gate = new TerminalGate(); using var sourceChanges = new Subject<EmberRedDotChange>(); using var host = new EmberRedDotHost();
            var values = new Dictionary<string, long> { ["mapped-a"] = 7, ["mapped-b"] = 3, ["healthy"] = 4 }; int subscriptions = 0;
            var raw = new EmberRedDotSource("data", key => EmberRedDotSample.Ready(new(values[key])), Observable.Create<EmberRedDotChange>(observer =>
            { subscriptions++; var lease = sourceChanges.Subscribe(observer); return Disposable.Create(() => { subscriptions--; lease.Dispose(); }); }));
            var a = new EmberFeatureId("a"); var b = new EmberFeatureId("b"); var node = new EmberRedDotNodeId("entry");
            var decorator = new EmberFeatureRedDotSource(raw, gate, new[] { new KeyValuePair<string, EmberFeatureId>("mapped-a", a), new("mapped-b", b) });
            var definition = new EmberRedDotDefinition(new[] { new EmberRedDotNodeDefinition(node) }, values.Keys.Select(k => new EmberRedDotContributionDefinition(new(k), node, "data", k)));
            Assert.True(host.Activate(definition, new[] { decorator }).Succeeded); Assert.AreEqual(14, host.Query(node).TotalCount);
            gate.Complete(a); Assert.AreEqual(7, host.Query(node).TotalCount); Assert.AreEqual("FeatureUnavailable", decorator.GetSuppressionReason("mapped-a"));
            values["healthy"] = 6; sourceChanges.OnNext(EmberRedDotChange.KeyChanged("healthy")); Assert.AreEqual(9, host.Query(node).TotalCount);
            gate.Fail(b); Assert.AreEqual(6, host.Query(node).TotalCount); Assert.AreEqual(0, gate.Subscriptions); Assert.AreEqual(1, subscriptions);
            values["mapped-a"] = 99; sourceChanges.OnNext(EmberRedDotChange.KeyChanged("mapped-a")); Assert.AreEqual(6, host.Query(node).TotalCount);
            if (sourceError) sourceChanges.OnError(new Exception("business source fault")); else sourceChanges.OnCompleted();
            Assert.AreEqual(EmberRedDotStatus.Unavailable, host.Query(node).Status);
            Assert.AreEqual(sourceError ? "SourceFault" : "SourceCompleted", host.Query(node).Diagnostics.Single().Code);
            Assert.AreEqual(0, subscriptions); Assert.AreEqual(EmberRedDotStatus.Ready, decorator.Read("mapped-a").Status);
        }
        [Test] public void RD_A04_RealDisposedGateKeepsUnmappedContributionUpdating()
        {
            using var gate = new EmberFeatureGate(); using var source = new EmberRedDotManualSource("data"); using var host = new EmberRedDotHost();
            source.Set("mapped", new(7)); source.Set("healthy", new(4)); var node = new EmberRedDotNodeId("entry");
            var decorator = new EmberFeatureRedDotSource(source, gate, new[] { new KeyValuePair<string, EmberFeatureId>("mapped", new("optional")) });
            host.Activate(new(new[] { new EmberRedDotNodeDefinition(node) }, new[] { new EmberRedDotContributionDefinition(new("m"), node, "data", "mapped"), new(new("h"), node, "data", "healthy") }), new[] { decorator });
            Assert.AreEqual(4, host.Query(node).TotalCount); gate.Dispose(); Assert.AreEqual(4, host.Query(node).TotalCount);
            source.Set("healthy", new(9)); Assert.AreEqual(9, host.Query(node).TotalCount); Assert.AreEqual(EmberRedDotStatus.Ready, host.Query(node).Status);
        }
        [Test] public void RD_A04_MultipleHostsShareObservationWithoutResettingTerminalFacts()
        {
            using var gate = new TerminalGate(); using var source = new EmberRedDotManualSource("data"); using var first = new EmberRedDotHost(); using var second = new EmberRedDotHost();
            source.Set("mapped", new(7)); source.Set("healthy", new(4)); var feature = new EmberFeatureId("a"); var node = new EmberRedDotNodeId("entry");
            var decorator = new EmberFeatureRedDotSource(source, gate, new[] { new KeyValuePair<string, EmberFeatureId>("mapped", feature) });
            var definition = new EmberRedDotDefinition(new[] { new EmberRedDotNodeDefinition(node) }, new[] { new EmberRedDotContributionDefinition(new("m"), node, "data", "mapped"), new(new("h"), node, "data", "healthy") });
            first.Activate(definition, new[] { decorator }); gate.Complete(feature); Assert.AreEqual(4, first.Query(node).TotalCount);
            second.Activate(definition, new[] { decorator }); Assert.AreEqual(4, second.Query(node).TotalCount);
            first.Deactivate(); source.Set("healthy", new(8)); Assert.AreEqual(8, second.Query(node).TotalCount);
            second.Deactivate(); Assert.AreEqual(0, gate.Subscriptions);
        }
        [Test] public void IndependentInboxAndObjectiveHostsNeedNoGateOrGlobalService()
        {
            Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>()); Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
            using var inbox = new InboxRead(); var objectives = new ObjectiveRead(); inbox.Set("a", new(3)); objectives.Set("reward", new(5));
            var node = new EmberRedDotNodeId("entry"); using var inboxHost = new EmberRedDotHost(); using var objectiveHost = new EmberRedDotHost();
            var objectiveSource = new ObjectiveRedDotSource(objectives);
            Assert.True(inboxHost.Activate(new(new[] { new EmberRedDotNodeDefinition(node) }, new[] {
                new EmberRedDotContributionDefinition(new("inbox"), node, "inbox", "a") }), new[] { new EmberRedDotSource("inbox", inbox.Read, inbox.Changes) }).Succeeded);
            Assert.True(objectiveHost.Activate(new(new[] { new EmberRedDotNodeDefinition(node) }, new[] {
                new EmberRedDotContributionDefinition(new("objective"), node, "objectives", "reward") }), new[] { objectiveSource }).Succeeded);
            Assert.AreEqual(3, inboxHost.Query(node).TotalCount); Assert.AreEqual(5, objectiveHost.Query(node).TotalCount);
            objectives.Set("reward", new(9)); Assert.AreEqual(3, inboxHost.Query(node).TotalCount); Assert.AreEqual(9, objectiveHost.Query(node).TotalCount);
            inboxHost.Deactivate(); Assert.AreEqual(0, inbox.Subscriptions); Assert.AreEqual(1, objectiveSource.Subscriptions);
            Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>()); Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
        }
        [Test] public void TwoDomainsCurrentReadEventBusRoutingAndModuleReset()
        {
            Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>());
            Assert.False(EmberServiceLocator.IsRegistered<IEmberFeatureGate>());
            using var inbox = new InboxRead(); var objectives = new ObjectiveRead();
            inbox.Set("a", new(3)); objectives.Set("reward", new(5));
            var module = new RedDotFixtureModule { Inbox = inbox, Objectives = objectives }; var host = module.Engine;
            int independent = 0; using var unrelated = EmberEventBus.Subscribe<string>(ObjectiveRead.EVENT_KEY, _ => independent++);
            try
            {
                ((IEmberModule)module).OnInit(); ((IEmberModule)module).OnInit(); Assert.AreEqual(1, module.InitCount);
                Assert.AreEqual(8, host.Query(RedDotFixtureModule.Root).TotalCount); Assert.AreEqual(1, inbox.Subscriptions); Assert.AreEqual(1, module.ObjectiveSource.Subscriptions);
                int inboxReads = inbox.Reads, objectiveReads = objectives.Reads; objectives.Set("unrelated", new(99)); inbox.Set("unrelated", new(99));
                Assert.AreEqual(inboxReads, inbox.Reads); Assert.AreEqual(objectiveReads, objectives.Reads);
                objectives.SetReady(false); Assert.AreEqual(EmberRedDotStatus.NotReady, host.Query(RedDotFixtureModule.Root).Status);
                Assert.AreEqual(3, host.Query(RedDotFixtureModule.InboxA).TotalCount); objectives.SetReady(true); Assert.AreEqual(8, host.Query(RedDotFixtureModule.Root).TotalCount);
                ((IEmberModule)module).ResetModuleData(); Assert.AreEqual(0, inbox.Subscriptions); Assert.AreEqual(0, module.ObjectiveSource.Subscriptions);
                Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>()); objectives.Set("reward", new(6)); Assert.AreEqual(4, independent);
                ((IEmberModule)module).OnInit(); Assert.AreSame(host, module.RedDots); Assert.AreEqual(9, host.Query(RedDotFixtureModule.Root).TotalCount);
                Assert.AreEqual(1, inbox.Subscriptions); Assert.AreEqual(1, module.ObjectiveSource.Subscriptions);
            }
            finally { ((IEmberModule)module).OnDestroy(); host.Dispose(); }
            Assert.True(EmberEventBus.HasSubscribers(ObjectiveRead.EVENT_KEY));
        }
        [Test] public void ModuleDoesNotReplaceOrRemoveForeignOwnerAndLegacyRemainsDisabled()
        {
            Assert.False(EmberServiceLocator.IsRegistered<IEmberRedDotService>());
            using var original = new EmberRedDotHost(); var module = new RedDotFixtureModule();
            EmberServiceLocator.Register<IEmberRedDotService>(original);
            try
            {
                Assert.Throws<InvalidOperationException>(() => ((IEmberModule)module).OnInit());
                ((IEmberModule)module).OnDestroy(); Assert.AreSame(original, EmberServiceLocator.TryResolve<IEmberRedDotService>());
                Assert.False(new EmberModuleCollector().IsModuleEnabled<RedDotModule>());
                Assert.False(typeof(IEmberManager).IsAssignableFrom(typeof(RedDotFixtureModule)));
            }
            finally { EmberServiceLocator.Unregister<IEmberRedDotService>(); module.Engine.Dispose(); }
        }
        private RedDotConfig Config()
        {
            var config = ScriptableObject.CreateInstance<RedDotConfig>();
            config.items.Add(new() { itemType = RedDotUIItemType.Main_Mail, showAsNum = true, showAsSpec = true, showAsText = true });
            config.items.Add(new() { itemType = RedDotUIItemType.Mail_Tab, showAsText = true });
            config.datas.Add(new() { id = RedDotType.Mail_Unread, uis = new() { RedDotUIItemType.Main_Mail, RedDotUIItemType.Mail_Tab } });
            config.datas.Add(new() { id = RedDotType.Task_Daily_Reward, uis = new() { RedDotUIItemType.Main_Mail } });
            return config;
        }
        [Test] public void LegacySerializedConfigImportsWithOriginalGuidAndProjection()
        {
            const string path = "Assets/Game/Module/RedDotFixture/Tests/Fixtures/LegacyRedDotConfig.asset";
            var config = AssetDatabase.LoadAssetAtPath<RedDotConfig>(path);
            if (!config) { config = Config(); AssetDatabase.CreateAsset(config, path); AssetDatabase.SaveAssets(); }
            var module = new RedDotModule();
            try
            {
                config = AssetDatabase.LoadAssetAtPath<RedDotConfig>(path); Assert.NotNull(config); Assert.True(module.TryInitialize(config));
                var root = module.GetNode(RedDotUIItemType.Main_Mail); var child = module.GetNode(RedDotUIItemType.Mail_Tab); int events = 0; child.NumChanged += _ => events++;
                module.SetRedNode(RedDotType.Mail_Unread, 160); module.SetRedNode(RedDotType.Task_Daily_Reward, 40);
                Assert.AreEqual(RedDotNode.ShowNormal, child.Num); Assert.AreEqual(200, root.State.TotalCount); Assert.AreEqual(99, root.Num);
                module.SetRedNode(RedDotType.Mail_Unread, 161); Assert.AreEqual(1, events, "Legacy events dedupe on projected display.");
                module.SetRedNode(RedDotType.Mail_Unread, RedDotNode.ShowText); Assert.AreEqual(40, root.State.TotalCount);
                module.SetRedNode(RedDotType.Task_Daily_Reward, 0); Assert.AreEqual(RedDotNode.ShowNormal, root.Num);
                module.SetRedNode(RedDotType.Mail_Unread, RedDotNode.ShowSpecial); Assert.AreEqual(RedDotNode.ShowSpecial, root.Num);
                module.SetRedNode(RedDotType.Mail_Unread, -4); Assert.AreEqual(0, root.Num); Assert.AreEqual(EmberRedDotStatus.InvalidConfiguration, root.State.Status);
                module.SetRedNode(RedDotType.Mail_Unread, 3); Assert.AreEqual(3, root.State.TotalCount);
                root.Children.Clear(); Assert.AreSame(root, child.Parent); Assert.AreEqual(1, root.Children.Count);
                child.SetNum(RedDotType.Task_Daily_Reward, 99); Assert.AreEqual(0, module.QueryContribution(RedDotType.Task_Daily_Reward).Value.Count);
                int before = events; Assert.True(module.TryInitialize(config)); Assert.AreEqual(0, child.Num); Assert.AreEqual(before + 1, events);
                child.SetNum(RedDotType.Mail_Unread, 999); Assert.AreEqual(0, module.GetNode(RedDotUIItemType.Main_Mail).State.TotalCount);
                Assert.AreEqual("e33b98cba99ae274a976b7c2b6eec057", AssetDatabase.AssetPathToGUID("Assets/Game/Module/RedDot/RedDotConfig.cs"));
                Assert.AreEqual(2, (int)RedDotType.Task_Daily_Reward); Assert.AreEqual(2, (int)RedDotUIItemType.Mail_Tab);
            }
            finally { ((IEmberModule)module).OnDestroy(); ((EmberRedDotHost)module.RedDots).Dispose(); }
        }
        [TestCase("DuplicateNode")] [TestCase("DuplicateContribution")] [TestCase("ConflictingParent")] [TestCase("Cycle")] [TestCase("NodeMissing")] [TestCase("Null")]
        public void LegacyInvalidConfigClearsAllOldFacades(string error)
        {
            var config = Config(); var module = new RedDotModule(); Assert.True(module.TryInitialize(config));
            var old = module.GetNode(RedDotUIItemType.Main_Mail); module.SetRedNode(RedDotType.Mail_Unread, 3);
            switch (error)
            {
                case "DuplicateNode": config.items.Add(config.items[0]); break;
                case "DuplicateContribution": config.datas.Add(config.datas[0]); break;
                case "ConflictingParent": config.datas[1].uis = new() { RedDotUIItemType.Mail_Tab }; break;
                case "Cycle": config.datas[0].uis.Add(RedDotUIItemType.Main_Mail); break;
                case "NodeMissing": config.items.RemoveAt(1); break;
            }
            try
            {
                Assert.False(module.TryInitialize(error == "Null" ? null : config)); Assert.AreEqual(0, old.Num);
                Assert.IsNull(module.GetNode(RedDotUIItemType.Main_Mail));
                Assert.True(module.LastActivationResult.Diagnostics.Any(d => d.Code == error || error == "Null"));
            }
            finally { ((IEmberModule)module).OnDestroy(); ((EmberRedDotHost)module.RedDots).Dispose(); UnityEngine.Object.DestroyImmediate(config); }
        }
        private sealed class Gate : IEmberFeatureGate, IDisposable
        {
            private readonly Subject<EmberFeatureState> _changes = new();
            private EmberFeatureStatus _status = EmberFeatureStatus.Locked;
            public int Subscriptions;
            public EmberFeatureState Query(EmberFeatureId id) => new(id, _status);
            public IObservable<EmberFeatureState> Observe(EmberFeatureId id) => Observable.Create<EmberFeatureState>(observer =>
            { Subscriptions++; var lease = _changes.Subscribe(observer); observer.OnNext(Query(id)); return Disposable.Create(() => { Subscriptions--; lease.Dispose(); }); });
            public void Set(EmberFeatureStatus status) { _status = status; _changes.OnNext(new(new("entry"), status)); }
            public void Dispose() { _changes.Dispose(); }
        }
        [Test] public void FeatureDecoratorSuppressesBeforeAggregationAndSharesFeatureListener()
        {
            using var gate = new Gate(); using var source = new EmberRedDotManualSource("data"); using var host = new EmberRedDotHost();
            source.Set("a", new(3)); source.Set("b", new(5));
            var decorated = new EmberFeatureRedDotSource(source, gate, new[] { new KeyValuePair<string, EmberFeatureId>("a", new("entry")), new("b", new("entry")) });
            var root = new EmberRedDotNodeId("root"); var definition = new EmberRedDotDefinition(new[] { new EmberRedDotNodeDefinition(root) },
                new[] { new EmberRedDotContributionDefinition(new("a"), root, "data", "a"), new(new("b"), root, "data", "b") });
            Assert.True(host.Activate(definition, new[] { decorated }).Succeeded); Assert.AreEqual(1, gate.Subscriptions); Assert.AreEqual(0, host.Query(root).TotalCount);
            gate.Set(EmberFeatureStatus.Open); Assert.AreEqual(8, host.Query(root).TotalCount);
            gate.Set(EmberFeatureStatus.Locked); source.Set("a", new(7)); Assert.AreEqual(0, host.Query(root).TotalCount); Assert.AreEqual(7, source.Read("a").Value.Count);
            gate.Set(EmberFeatureStatus.NotReady); Assert.AreEqual(0, host.Query(root).TotalCount); Assert.AreEqual("FeatureNotReady", decorated.GetSuppressionReason("a"));
            gate.Set(EmberFeatureStatus.Open); Assert.AreEqual(12, host.Query(root).TotalCount);
            gate.Set(EmberFeatureStatus.Locked); source.Dispose(); Assert.AreEqual(0, host.Query(root).TotalCount);
            gate.Set(EmberFeatureStatus.Open); Assert.AreEqual(EmberRedDotStatus.Unavailable, host.Query(root).Status);
            host.Deactivate(); Assert.AreEqual(0, gate.Subscriptions);
            var missing = new EmberFeatureRedDotSource(new EmberRedDotSource("data", _ => EmberRedDotSample.Ready(new(9)), Observable.Never<EmberRedDotChange>()), null,
                new[] { new KeyValuePair<string, EmberFeatureId>("a", new("entry")) });
            Assert.True(host.Activate(definition, new[] { missing }).Succeeded); Assert.AreEqual(9, host.Query(root).TotalCount);
        }
    }
}
