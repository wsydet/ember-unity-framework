using System;
using UnityEngine;

namespace Game.HiddenObject
{
    [Flags]
    public enum HiddenObjectPause { None = 0, Settings = 1, Focus = 2, ResumeConfirmation = 4, Tutorial = 8, Navigation = 16, Viewport = 32 }
    public enum HiddenObjectOutcome { Running, Won, Lost, Disposed }
    public readonly struct HiddenObjectCollection
    {
        public bool Accepted { get; }
        public bool Misclick { get; }
        public int InstanceId { get; }
        public uint AdvancedTasks { get; }
        public uint CompletedTasks { get; }
        public float Reward { get; }
        internal HiddenObjectCollection(bool accepted, bool misclick, int id, uint advanced, uint completed, float reward)
        { Accepted = accepted; Misclick = misclick; InstanceId = id; AdvancedTasks = advanced; CompletedTasks = completed; Reward = reward; }
    }

    /// <summary>纯会话事务：先冻结当前开放集，后补位。世界与UI只消费结果，不重复推进规则。</summary>
    public sealed class HiddenObjectSession : IDisposable
    {
        #region 内部参数
        private readonly bool[] _alive;
        private readonly int[] _counts;
        private readonly bool[] _active;
        private readonly bool[] _needed;
        private int _next;
        private int _group;
        private bool _publishing;
        public HiddenObjectPlan Plan { get; }
        public long Generation { get; }
        public string CompletionId { get; } = Guid.NewGuid().ToString("N");
        public HiddenObjectOutcome Outcome { get; private set; }
        public HiddenObjectPause PauseReasons { get; private set; }
        public double RemainingSeconds { get; private set; }
        public double ActiveElapsedSeconds { get; private set; }
        public int Misclicks { get; private set; }
        public int Hints { get; private set; }
        public int TimeProps { get; private set; }
        public int Clears { get; private set; }
        public int CompletedTasks { get; private set; }
        public bool HasStarted { get; private set; }
        public bool IsInputAllowed => HasStarted && Outcome == HiddenObjectOutcome.Running && PauseReasons == HiddenObjectPause.None;
        public bool CanInteract => IsInputAllowed && !_publishing;
        public event Action Changed;
        public event Action<HiddenObjectCollection> Collected;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Publish()
        { _publishing = true; try { Changed?.Invoke(); } finally { _publishing = false; } }
        private void Activate()
        {
            if (Plan.Mode == HiddenObjectQueueMode.Refill)
            {
                int open = 0; for (int i = 0; i < _active.Length; i++) if (_active[i]) open++;
                while (_next < _active.Length && open < Plan.Slots) { _active[_next++] = true; open++; }
            }
            else
            {
                for (int i = 0; i < _active.Length; i++) if (_active[i]) return;
                if (_next >= _active.Length) return;
                _group = Plan.Tasks[_next].Group;
                while (_next < _active.Length && Plan.Tasks[_next].Group == _group) _active[_next++] = true;
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectSession(HiddenObjectPlan plan, long generation, bool prepared = false)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan)); Generation = generation;
            _alive = new bool[plan.Spawns.Count]; Array.Fill(_alive, true);
            _counts = new int[plan.Tasks.Count]; _active = new bool[plan.Tasks.Count]; _needed = new bool[plan.Items.Count];
            foreach (var task in plan.Tasks) for (int i = 0; i < _needed.Length; i++) _needed[i] |= task.MatchesItem(i);
            RemainingSeconds = plan.InitialSeconds; Hints = plan.Hints; TimeProps = plan.TimeProps; Clears = plan.Clears;
            HasStarted = !prepared;
            Activate();
        }
        /// <summary>准备完成后的单次起点；不清任何暂停理由，也不回填或重置时间。</summary>
        public bool BeginPlay()
        {
            if (HasStarted || Outcome != HiddenObjectOutcome.Running) return false;
            HasStarted = true; Publish(); return true;
        }
        public bool IsAlive(int id) => id >= 0 && id < _alive.Length && _alive[id];
        public bool IsActive(int task) => task >= 0 && task < _active.Length && _active[task];
        public int Count(int task) => _counts[task];
        public bool IsNeeded(int item) => _needed[item];
        public bool MatchesCurrent(int instance)
        {
            if (!IsAlive(instance)) return false;
            int item = Plan.Spawns[instance].ItemIndex;
            for (int i = 0; i < _active.Length; i++) if (_active[i] && Plan.Tasks[i].MatchesItem(item)) return true;
            return false;
        }
        public void Tick(double delta)
        {
            if (!CanInteract || !double.IsFinite(delta) || delta <= 0) return;
            double spent = Math.Min(delta, RemainingSeconds);
            ActiveElapsedSeconds += spent; RemainingSeconds -= spent;
            if (RemainingSeconds <= 0) { RemainingSeconds = 0; Outcome = HiddenObjectOutcome.Lost; Publish(); }
        }
        public void SetPause(HiddenObjectPause reason, bool paused)
        {
            if (Outcome == HiddenObjectOutcome.Disposed) return;
            var next = paused ? PauseReasons | reason : PauseReasons & ~reason;
            if (next == PauseReasons) return;
            PauseReasons = next; Publish();
        }
        public HiddenObjectCollection TryCollect(long generation, int instance)
        {
            if (generation != Generation || !CanInteract || !IsAlive(instance)) return default;
            int item = Plan.Spawns[instance].ItemIndex; uint advanced = 0, completed = 0; float reward = 0;
            for (int i = 0; i < _active.Length; i++)
            {
                if (!_active[i] || !Plan.Tasks[i].MatchesItem(item)) continue;
                advanced |= 1u << i; _counts[i]++;
                if (_counts[i] == Plan.Tasks[i].Required) { completed |= 1u << i; reward += Plan.Tasks[i].Reward; }
            }
            HiddenObjectCollection result;
            if (advanced == 0)
            {
                Misclicks++; RemainingSeconds = Math.Max(0, RemainingSeconds - Plan.MisclickPenalty);
                if (RemainingSeconds == 0) Outcome = HiddenObjectOutcome.Lost;
                result = new HiddenObjectCollection(true, true, instance, 0, 0, 0);
            }
            else
            {
                _alive[instance] = false;
                for (int i = 0; i < _active.Length; i++) if ((completed & (1u << i)) != 0) { _active[i] = false; CompletedTasks++; }
                RemainingSeconds = Math.Min(86400, RemainingSeconds + reward);
                Activate();
                if (CompletedTasks == Plan.Tasks.Count) Outcome = HiddenObjectOutcome.Won;
                result = new HiddenObjectCollection(true, false, instance, advanced, completed, reward);
            }
            _publishing = true;
            try { Collected?.Invoke(result); Changed?.Invoke(); } finally { _publishing = false; }
            return result;
        }
        public bool TryHint(long generation, float center, float visibleHalfWidth, out int instance)
        {
            instance = -1;
            if (generation != Generation || !CanInteract || Hints == 0) return false;
            float best = float.MaxValue;
            for (int i = 0; i < _alive.Length; i++)
            {
                if (!MatchesCurrent(i)) continue;
                float distance = Mathf.Abs(Plan.Spawns[i].Position.x - center);
                float score = distance <= visibleHalfWidth ? distance : distance + 10000;
                if (score < best) { best = score; instance = i; }
            }
            if (instance < 0) return false;
            Hints--; Publish(); return true;
        }
        public bool TryHint(long generation,HiddenObjectScrollFrame frame,Vector2 current,out int instance,out Vector2 targetCenter)
        {
            instance=-1;targetCenter=current;
            if(generation!=Generation||!CanInteract||Hints==0||Plan.SafetyBounds==null)return false;
            float best=float.MaxValue;bool bestVisible=false;var view=frame.View(current);
            for(int i=0;i<_alive.Length;i++)
            {
                if(!MatchesCurrent(i))continue;var footprint=Plan.SafetyBounds[i];
                if(!frame.TryNearestCenter(footprint,current,out var center))continue;
                bool visible=footprint.xMin>=view.xMin&&footprint.yMin>=view.yMin&&footprint.xMax<=view.xMax&&footprint.yMax<=view.yMax;
                var delta=center-current;delta=new Vector2(delta.x/frame.VisibleWorldSize.x,delta.y/frame.VisibleWorldSize.y);float score=delta.sqrMagnitude;
                if(instance<0||visible&&!bestVisible||visible==bestVisible&&(score<best||score==best&&i<instance))
                {instance=i;targetCenter=center;best=score;bestVisible=visible;}
            }
            if(instance<0)return false;Hints--;Publish();return true;
        }
        public bool TryAddTime(long generation)
        {
            if (generation != Generation || !CanInteract || TimeProps == 0) return false;
            RemainingSeconds = Math.Min(86400, RemainingSeconds + Plan.ExtraSeconds); TimeProps--; Publish(); return true;
        }
        public int TryClear(long generation)
        {
            if (generation != Generation || !CanInteract || Clears == 0) return 0;
            int removed = 0;
            for (int i = 0; i < _alive.Length && removed < Plan.ClearCount; i++)
                if (_alive[i] && !_needed[Plan.Spawns[i].ItemIndex]) { _alive[i] = false; removed++; }
            if (removed == 0) return 0;
            Clears--; Publish(); return removed;
        }
        public bool BeginNavigation()
        {
            if (Outcome == HiddenObjectOutcome.Disposed || (PauseReasons & HiddenObjectPause.Navigation) != 0) return false;
            SetPause(HiddenObjectPause.Navigation, true); return true;
        }
        public void Dispose()
        { if (Outcome == HiddenObjectOutcome.Disposed) return; Outcome = HiddenObjectOutcome.Disposed; Changed = null; Collected = null; }
        #endregion
    }
}
