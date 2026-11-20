using System;
using Ember.Core;

namespace Ember.RedDot.Integration
{
    /// <summary>可选装配者；派生模块显式声明 Phase/Enabled，业务来源由装配者准备和释放。</summary>
    public abstract class EmberRedDotModuleBase<TModule> : EmberSingleton<TModule>, IEmberModule
        where TModule : EmberRedDotModuleBase<TModule>, new()
    {
        #region 内部参数

        protected EmberRedDotHost Host { get; } = new();
        public IEmberRedDotService RedDots => Host;
        public bool IsReady => Host.IsActive;
        public EmberRedDotActivationResult LastActivationResult { get; private set; }
        private bool _initialized;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        protected abstract EmberRedDotActivationResult ActivateRedDots(EmberRedDotHost host);
        protected virtual void ReleaseRedDotSources() { }
        private void Shutdown()
        {
            Host.Deactivate();
            if (ReferenceEquals(EmberServiceLocator.TryResolve<IEmberRedDotService>(), Host)) EmberServiceLocator.Unregister<IEmberRedDotService>();
            if (_initialized) { _initialized = false; ReleaseRedDotSources(); }
        }
        void IEmberModule.OnInit()
        {
            if (_initialized) return;
            if (EmberServiceLocator.IsRegistered<IEmberRedDotService>() && !ReferenceEquals(EmberServiceLocator.TryResolve<IEmberRedDotService>(), Host))
                throw new InvalidOperationException("A RedDot service owner is already registered.");
            _initialized = true;
            try
            {
                LastActivationResult = ActivateRedDots(Host);
                if (LastActivationResult == null || !LastActivationResult.Succeeded) throw new InvalidOperationException("RedDot activation failed. Inspect LastActivationResult.");
                if (!EmberServiceLocator.IsRegistered<IEmberRedDotService>()) EmberServiceLocator.Register<IEmberRedDotService>(Host);
            }
            catch { Shutdown(); throw; }
        }
        void IEmberModule.OnDestroy() => Shutdown();
        void IEmberModule.ResetModuleData() => Shutdown();
        protected override void OnDestroy() { Shutdown(); Host.Dispose(); base.OnDestroy(); }

        #endregion
    }
}
