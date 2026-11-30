using Ember.Core;

namespace Game.HiddenObject
{
    [EmberModule(ModulePhase.Gameplay, Enabled = true)]
    public sealed class HiddenObjectModule : EmberSingleton<HiddenObjectModule>, IEmberModule
    {
        #region 内部参数
        private bool _active;
        private long _generation;
        public HiddenObjectSession Session { get; private set; }
        public int Created { get; private set; }
        public int Released { get; private set; }
        #endregion
        #region 生命周期
        protected override void OnDestroy() { _active = false; Session = null; base.OnDestroy(); }
        #endregion
        #region 外部方法
        public void OnInit() { _active = true; Session = null; }
        void IEmberModule.OnDestroy() => OnDestroy();
        public void ResetModuleData() { _active = false; Session = null; }
        public HiddenObjectSession PrepareSession(HiddenObjectPlan plan) => new(plan, ++_generation, prepared: true);
        public void Attach(HiddenObjectSession session)
        {
            if (!_active || Session != null || session.Outcome == HiddenObjectOutcome.Disposed) throw new System.InvalidOperationException("Gameplay 模块未激活或已有会话");
            Session = session; Created++;
        }
        public void Detach(HiddenObjectSession session) { if (ReferenceEquals(Session, session)) { Session = null; Released++; } }
        public bool IsCurrent(HiddenObjectSession session) => _active && session != null && ReferenceEquals(Session, session) && session.Outcome != HiddenObjectOutcome.Disposed;
        #endregion
    }
}
