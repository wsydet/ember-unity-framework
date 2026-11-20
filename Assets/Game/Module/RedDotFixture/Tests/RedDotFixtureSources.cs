using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core;
using Ember.RedDot;
using Ember.RedDot.Integration;
using UniRx;

namespace Game.RedDotFixture
{
    public sealed class InboxRead : IDisposable
    {
        private readonly Dictionary<string, EmberRedDotValue> _values = new(StringComparer.Ordinal);
        private readonly Subject<EmberRedDotChange> _changes = new();
        public bool Ready { get; private set; } = true;
        public int Reads { get; private set; }
        public int Subscriptions { get; private set; }
        public EmberRedDotSample Read(string key)
        { Reads++; return Ready ? EmberRedDotSample.Ready(_values.TryGetValue(key, out var value) ? value : EmberRedDotValue.Empty) : EmberRedDotSample.NotReady(); }
        public IObservable<EmberRedDotChange> Changes => Observable.Create<EmberRedDotChange>(observer =>
        { Subscriptions++; var lease = _changes.Subscribe(observer); return Disposable.Create(() => { Subscriptions--; lease.Dispose(); }); });
        public void Set(string key, EmberRedDotValue value)
        { if (_values.TryGetValue(key, out var old) && old.Equals(value)) return; _values[key] = value; _changes.OnNext(EmberRedDotChange.KeyChanged(key)); }
        public void SetReady(bool ready) { Ready = ready; _changes.OnNext(EmberRedDotChange.ReadinessChanged); }
        public void Dispose() { _changes.OnCompleted(); _changes.Dispose(); }
    }

    public interface IObjectiveRead { EmberRedDotSample Read(string key); }
    public sealed class ObjectiveRead : IObjectiveRead
    {
        public const int EVENT_KEY = 986201;
        private readonly Dictionary<string, EmberRedDotValue> _values = new(StringComparer.Ordinal);
        public int Reads { get; private set; }
        public bool Ready { get; private set; } = true;
        public EmberRedDotSample Read(string key)
        { Reads++; return Ready ? EmberRedDotSample.Ready(_values.TryGetValue(key, out var value) ? value : EmberRedDotValue.Empty) : EmberRedDotSample.NotReady(); }
        public void Set(string key, EmberRedDotValue value)
        { _values[key] = value; EmberEventBus.OnNext(EVENT_KEY, key); }
        public void SetReady(bool ready) { Ready = ready; EmberEventBus.OnNext<string>(EVENT_KEY, null); }
    }

    /// <summary>自定义领域来源：EventBus 只报变化；首值与恢复均读取领域只读接口。</summary>
    public sealed class ObjectiveRedDotSource : IEmberRedDotSource
    {
        private readonly IObjectiveRead _read;
        public string SourceId => "objectives";
        public bool IsStatic => false;
        public int Subscriptions { get; private set; }
        public IObservable<EmberRedDotChange> Changes => Observable.Create<EmberRedDotChange>(observer =>
        {
            Subscriptions++;
            var lease = EmberEventBus.Subscribe<string>(ObjectiveRead.EVENT_KEY, key => observer.OnNext(key == null ? EmberRedDotChange.ReadinessChanged : EmberRedDotChange.KeyChanged(key)));
            return Disposable.Create(() => { Subscriptions--; lease.Dispose(); });
        });
        public ObjectiveRedDotSource(IObjectiveRead read) { _read = read; }
        public EmberRedDotSample Read(string key) => _read.Read(key);
    }

    public sealed class MaxCountAggregationPolicy : IEmberRedDotAggregationPolicy
    {
        public EmberRedDotSignal Aggregate(EmberRedDotAggregationContext context) => new(context.Contributions.Count == 0 ? 0 : context.Contributions.Max(c => c.Value.Count));
    }

    /// <summary>测试专用 Phase，不进入生产 Global/Gameplay；不要求功能开放服务。</summary>
    [EmberModule(47208, Enabled = true)]
    public sealed class RedDotFixtureModule : EmberRedDotModuleBase<RedDotFixtureModule>
    {
        public InboxRead Inbox { get; set; }
        public ObjectiveRead Objectives { get; set; }
        public ObjectiveRedDotSource ObjectiveSource { get; private set; }
        public EmberRedDotHost Engine => Host;
        public int InitCount { get; private set; }
        public static EmberRedDotNodeId Root { get; } = new("summary");
        public static EmberRedDotNodeId InboxA { get; } = new("inbox/a");
        public static EmberRedDotNodeId InboxB { get; } = new("inbox/b");
        public static EmberRedDotNodeId Objective { get; } = new("objectives/reward");
        public static EmberRedDotNodeId Max { get; } = new("max");
        protected override EmberRedDotActivationResult ActivateRedDots(EmberRedDotHost host)
        {
            InitCount++; ObjectiveSource = new(Objectives);
            var nodes = new[] { new EmberRedDotNodeDefinition(Root), new(InboxA, Root), new(InboxB, Root), new(Objective, Root), new(Max, Root, new MaxCountAggregationPolicy()) };
            var contributions = new[]
            {
                new EmberRedDotContributionDefinition(new("inbox-a"), InboxA, "inbox", "a"), new(new("inbox-b"), InboxB, "inbox", "b"),
                new(new("reward"), Objective, "objectives", "reward"), new(new("max-a"), Max, "inbox", "max-a"), new(new("max-b"), Max, "inbox", "max-b")
            };
            return host.Activate(new(nodes, contributions), new IEmberRedDotSource[] { new EmberRedDotSource("inbox", Inbox.Read, Inbox.Changes), ObjectiveSource });
        }
    }
}
