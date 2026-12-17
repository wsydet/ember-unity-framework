using System;
using System.Collections.Generic;

namespace Game.HiddenObject
{
    /// <summary>一次关前确认拥有的一份冻结计划；场景仅能领取已确认请求一次。</summary>
    public sealed class HiddenObjectStartRequest
    {
        #region 内部参数
        private enum EntryState { Prepared, Confirmed, Claimed, Cancelled }
        private EntryState _state;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public HiddenObjectPlan Plan { get; }
        public HiddenObjectEntryPresentation Presentation {get;}
        public string LevelId => Plan.LevelId;
        public int Seed => Plan.Seed;
        public IReadOnlyList<int> FirstTasks { get; }
        public bool IsConfirmed => _state is EntryState.Confirmed or EntryState.Claimed;
        public bool IsCancelled => _state == EntryState.Cancelled;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public HiddenObjectStartRequest(HiddenObjectPlan plan,HiddenObjectEntryPresentation presentation=null)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Presentation=presentation??new HiddenObjectEntryPresentation();
            var first = new List<int>(3);
            using (var preview = new HiddenObjectSession(plan, 0, prepared: true))
                for (int i = 0; i < plan.Tasks.Count; i++) if (preview.IsActive(i)) first.Add(i);
            FirstTasks = first.AsReadOnly();
        }
        public bool TryConfirm()
        {
            if (_state != EntryState.Prepared) return false;
            Plan.CheckPendingClickSource();
            _state = EntryState.Confirmed; return true;
        }
        public bool TryClaim()
        {
            if (_state != EntryState.Confirmed) return false;
            Plan.CheckPendingClickSource(true);
            _state = EntryState.Claimed; return true;
        }
        public bool Cancel()
        {
            if (_state != EntryState.Prepared) return false;
            _state = EntryState.Cancelled; return true;
        }
        #endregion
    }
}
