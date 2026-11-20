using System;
using System.Collections.Generic;
using UniRx;

namespace Game.FeatureGateSkillFixture
{
    // 原始输入：仅有领域只读模型和数据通知，尚无功能规则/模块/FeatureGate 适配。
    public interface IFixtureBuildingRead { bool TryGetLevel(string id, out int level); }
    public interface IFixtureQuestRead { bool IsCompleted(string id); }
    public sealed class FixtureBuildingData : IFixtureBuildingRead
    {
        private readonly Dictionary<string, int> _levels = new();
        private readonly Subject<string> _changed = new();
        public bool Ready = true;
        public int Subscriptions { get; private set; }
        public int Reads { get; private set; }
        public IObservable<string> Changed => Observable.Create<string>(o => { Subscriptions++; var d = _changed.Subscribe(o); return Disposable.Create(() => { d.Dispose(); Subscriptions--; }); });
        public bool TryGetLevel(string id, out int level) { Reads++; return _levels.TryGetValue(id, out level); }
        public void Set(string id, int level) { _levels[id] = level; _changed.OnNext(id); }
        public void Invalidate() => _changed.OnNext("");
    }
    public sealed class FixtureQuestData : IFixtureQuestRead
    {
        private readonly HashSet<string> _completed = new(StringComparer.Ordinal);
        private readonly Subject<string> _changed = new();
        public bool Ready = true;
        public int Subscriptions { get; private set; }
        public int Reads { get; private set; }
        public IObservable<string> Changed => Observable.Create<string>(o => { Subscriptions++; var d = _changed.Subscribe(o); return Disposable.Create(() => { d.Dispose(); Subscriptions--; }); });
        public bool IsCompleted(string id) { Reads++; return _completed.Contains(id); }
        public void Set(string id, bool completed) { if (completed) _completed.Add(id); else _completed.Remove(id); _changed.OnNext(id); }
        public void Invalidate() => _changed.OnNext("");
    }
}
