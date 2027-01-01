using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.Basic;

namespace Ember.UI
{
    /// <summary>按情况调用。使用扩展方法使既有 default 字面量优先匹配原页面实例方法。</summary>
    public static class EUITransitionExtensions
    {
        #region 外部方法
        /// <summary>立即独占会话并固定效果。调用方等待 Covered 后再执行需要遮挡的工作。</summary>
        [HasGC]
        public static EUICurtainSession BeginCurtain(this EUIManager manager, TransitionSituation situation,
            object args = null, EUICurtainOptions options = null, CancellationToken cancellationToken = default)
            => manager.BeginMappedCurtain(situation, args, options, cancellationToken);

        /// <summary>按情况等待真实覆盖。成功后由调用者揭开并释放。</summary>
        [HasGC]
        public static async UniTask<EUICurtainSession> CoverAsync(this EUIManager manager,
            TransitionSituation situation, object args = null, EUICurtainOptions options = null,
            CancellationToken cancellationToken = default)
        {
            var session = manager.BeginMappedCurtain(situation, args, options, cancellationToken);
            await session.Covered;
            return session;
        }

        /// <summary>采用默认情况等待覆盖。</summary>
        [HasGC]
        public static UniTask<EUICurtainSession> CoverAsync(this EUIManager manager,
            CancellationToken cancellationToken = default)
            => manager.CoverAsync(TransitionSituation.Default, cancellationToken: cancellationToken);

        /// <summary>主视觉完成遮入后运行工作，等页面就绪再揭开。</summary>
        [HasGC]
        public static UniTask RunWithLoadingAsync(this EUIManager manager, TransitionSituation situation, object args,
            Func<UniTask> operation, CancellationToken cancellationToken = default, EUICurtainOptions options = null)
            => manager.RunWithLoadingCoreAsync(EUIManager.DefaultLoadingPageDef, args, operation,
                cancellationToken, null, options, situation);

        /// <summary>使用默认情况运行独立 Loading 工作。</summary>
        [HasGC]
        public static UniTask RunWithLoadingAsync(this EUIManager manager, Func<UniTask> operation,
            CancellationToken cancellationToken = default)
            => manager.RunWithLoadingAsync(TransitionSituation.Default, null, operation, cancellationToken);
        #endregion
    }
}
