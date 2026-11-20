using System;
using Ember.Core;

namespace Ember.FeatureGate.Integration
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class EmberFeatureGateIntegrationAttribute : Attribute { }

    /// <summary>可选项目接线。构造不加载资源或订阅数据；派生类必须声明显式 Module 开关及阶段。</summary>
    public abstract class EmberFeatureGateModuleBase<TModule> : EmberSingleton<TModule>, IEmberModule
        where TModule : EmberFeatureGateModuleBase<TModule>, new()
    {
        #region 内部参数

        protected EmberFeatureGate Host { get; } = new();
        public IEmberFeatureGate Features => Host;
        public bool IsReady => Host.IsActive;
        public EmberFeatureActivationResult LastActivationResult { get; private set; }
        private bool _initialized;

        #endregion

        // --------------------------------------------------------

        #region 内部方法

        /// <summary>按项目当前表快照、只读接口和变化流激活 Host；源适配租约由派生类释放。</summary>
        protected abstract EmberFeatureActivationResult ActivateFeatures(EmberFeatureGate host);
        protected virtual void ReleaseFeatureSources() { }

        private void Shutdown()
        {
            Host.Deactivate();
            if (EmberServiceLocator.IsRegistered<IEmberFeatureGate>() && ReferenceEquals(EmberServiceLocator.TryResolve<IEmberFeatureGate>(), Host))
                EmberServiceLocator.Unregister<IEmberFeatureGate>();
            if (_initialized) { _initialized = false; ReleaseFeatureSources(); }
        }

        void IEmberModule.OnInit()
        {
            if (_initialized) return;
            if (EmberServiceLocator.IsRegistered<IEmberFeatureGate>() && !ReferenceEquals(EmberServiceLocator.TryResolve<IEmberFeatureGate>(), Host))
                throw new InvalidOperationException("A FeatureGate owner is already registered. Reuse it instead of replacing it.");
            _initialized = true;
            try
            {
                LastActivationResult = ActivateFeatures(Host);
                if (LastActivationResult == null || !LastActivationResult.Succeeded)
                    throw new InvalidOperationException("FeatureGate activation failed. Inspect LastActivationResult.");
                if (!EmberServiceLocator.IsRegistered<IEmberFeatureGate>()) EmberServiceLocator.Register<IEmberFeatureGate>(Host);
            }
            catch { Shutdown(); throw; }
        }
        void IEmberModule.OnDestroy() => Shutdown();
        void IEmberModule.ResetModuleData() => Shutdown();
        protected override void OnDestroy() { Shutdown(); Host.Dispose(); base.OnDestroy(); }

        #endregion
    }
}
