using System;
using System.Collections.Generic;
using Ember.Basic;
using UniRx;

namespace Ember.FeatureGate
{
    public readonly struct EmberConditionDependency : IEquatable<EmberConditionDependency>
    {
        public string SourceId { get; }
        public string EntityId { get; }
        public string Aspect { get; }
        public bool IsValid => !string.IsNullOrWhiteSpace(SourceId) && EntityId != null && Aspect != null;
        public EmberConditionDependency(string sourceId, string entityId, string aspect)
        { SourceId = sourceId; EntityId = entityId; Aspect = aspect; }
        public bool Equals(EmberConditionDependency other) => SourceId == other.SourceId && EntityId == other.EntityId && Aspect == other.Aspect;
        public override bool Equals(object obj) => obj is EmberConditionDependency other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(SourceId, EntityId, Aspect);
        public override string ToString() => $"{SourceId}/{EntityId}/{Aspect}";
    }

    public enum EmberConditionChangeKind { KeyChanged, SourceInvalidated, ReadinessChanged }

    public readonly struct EmberConditionChange
    {
        public EmberConditionChangeKind Kind { get; }
        public EmberConditionDependency Key { get; }
        public long? Revision { get; }
        public EmberConditionChange(EmberConditionDependency key, EmberConditionChangeKind kind = EmberConditionChangeKind.KeyChanged, long? revision = null)
        { Key = key; Kind = kind; Revision = revision; }
    }

    public interface IEmberConditionSource
    {
        string SourceId { get; }
        object ReadModel { get; }
        bool IsReady { get; }
        bool IsStatic { get; }
        IObservable<EmberConditionChange> Changes { get; }
    }

    /// <summary>调用方拥有数据和流；读取当前值与变化通知同时接入，工作线程应由装配方切回主线程。</summary>
    public sealed class EmberConditionSource<TRead> : IEmberConditionSource where TRead : class
    {
        private readonly Func<bool> _ready;
        public string SourceId { get; }
        public TRead Read { get; }
        public object ReadModel => Read;
        public bool IsReady => _ready();
        public bool IsStatic { get; }
        public IObservable<EmberConditionChange> Changes { get; }
        public EmberConditionSource(string sourceId, TRead read, Func<bool> ready, IObservable<EmberConditionChange> changes, bool isStatic = false)
        {
            if (string.IsNullOrWhiteSpace(sourceId)) throw new ArgumentException("SourceId is required.");
            SourceId = sourceId; Read = read ?? throw new ArgumentNullException(nameof(read));
            _ready = ready ?? throw new ArgumentNullException(nameof(ready));
            Changes = changes ?? throw new ArgumentNullException(nameof(changes)); IsStatic = isStatic;
        }
    }

    public sealed class EmberConditionSourceRegistry
    {
        private readonly Dictionary<string, IEmberConditionSource> _sources = new(StringComparer.Ordinal);
        public void Register(IEmberConditionSource source)
        {
            if (source == null || string.IsNullOrWhiteSpace(source.SourceId) || !_sources.TryAdd(source.SourceId, source))
                throw new ArgumentException("Source is missing or duplicated.");
        }
        internal Dictionary<string, IEmberConditionSource> Snapshot() => new(_sources, StringComparer.Ordinal);
    }

    public static class EmberConditionChangeAdapter
    {
        /// <summary>用项目自己的 EventBus 映射包裹旧事件；释放只注销本次订阅。</summary>
        [HasGC]
        public static IObservable<EmberConditionChange> FromRegistration(Func<Action<EmberConditionChange>, IDisposable> subscribe)
        {
            if (subscribe == null) throw new ArgumentNullException(nameof(subscribe));
            return Observable.Create<EmberConditionChange>(observer => subscribe(observer.OnNext));
        }
    }
}
