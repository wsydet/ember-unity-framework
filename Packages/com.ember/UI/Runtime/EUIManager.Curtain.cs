using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.Basic;
using Ember.Core;
using UnityEngine;

namespace Ember.UI
{
    public partial class EUIManager
    {
        #region 内部参数
        private EUICurtainSession _curtainSession;
        private EUIPage _curtainPage;
        private string _curtainPrefabPath;
        private EUITransitionTable _transitions;
        private bool _routingEnabled;

        /// <summary>仅在已登记转场表且场景需要内置遮幕时查询。缺省使用 SceneChange。</summary>
        public Func<SceneTransitionContext, TransitionSituation> SceneSituationSelector { get; set; }
        #endregion

        #region 内部方法
        private async UniTask OpenCurtainAsync(EUICurtainSession session, EUIPageDef definition, object args,
            CancellationToken cancellation)
        {
            bool opened = false;
            try
            {
                EnqueueShow(definition, new EUICurtainOpenArgs { Session = session, Args = args }, page =>
                {
                    if (_curtainSession != session || session.IsReleased)
                    {
                        // An expired load must never close a page subsequently owned by another session.
                        if (page != null && page != _curtainPage) ClosePage(page);
                        return;
                    }
                    _curtainPage = page;
                    opened = true;
                }, isCurrent: () => _curtainSession == session && !session.IsReleased);
                await UniTask.WaitUntil(() => opened || session.IsReleased || (_curtainPage != null && _curtainPage.GameObject == null), cancellationToken: cancellation);
                if (session.IsReleased) return;
                var page = _curtainPage;
                if (page == null) throw new InvalidOperationException("Curtain page could not be opened.");
                if (page.GameObject == null) throw new OperationCanceledException("Curtain view was destroyed while opening.");
                if (session.AnimationError != null) throw session.AnimationError;
                // Unity 6 EndOfFrame runs after cameras/UI have rendered; NextFrame alone is not this barrier.
                await UniTask.WaitForEndOfFrame(cancellation);
                await UniTask.NextFrame(cancellationToken: cancellation);
                cancellation.ThrowIfCancellationRequested();
                if (_curtainSession != session || page.GameObject == null || !page.IsOpened)
                    throw new OperationCanceledException("Curtain owner expired.");
                session.Visual?.RequireCovered();
                session.MarkCovered();
                if (session.Visual == null) MonitorCurtainAsync(session, page).Forget();
            }
            catch (Exception error) { session.Fail(error); }
        }

        private async UniTask MonitorCurtainAsync(EUICurtainSession session, EUIPage page)
        {
            while (!session.IsReleased)
            {
                if (!_initialized || page.GameObject == null ||
                    (session.State == EUICurtainState.Covered && !page.IsOpened))
                {
                    session.Fail(new OperationCanceledException("Curtain view was destroyed or externally closed."));
                    return;
                }
                try { session.Visual?.Monitor(session.Playback); }
                catch (Exception error) { session.Fail(error); return; }
                await UniTask.Yield();
            }
        }

        private async UniTask RevealCurtainAsync(EUICurtainSession session)
        {
            if (_curtainSession != session) throw new OperationCanceledException("Curtain owner expired.");
            bool closed = false;
            var page = _curtainPage;
            if (page?.GameObject == null) throw new OperationCanceledException("Curtain view was destroyed.");
            session.Visual?.RequireCovered();
            ClosePageCore(page, null, true, onPageClosed: () => closed = true);
            await UniTask.WaitUntil(() => closed || session.IsReleased || page.GameObject == null);
            if (!closed) throw new OperationCanceledException("Curtain reveal did not finish.");
            if (session.Visual != null && session.AnimationError != null) throw session.AnimationError;
            EmberEventBus.OnNext(EUIEvents.LoadingFadeOutComplete);
        }

        private void ReleaseCurtain(EUICurtainSession session, bool success)
        {
            if (_curtainSession != session) return;
            var page = _curtainPage;
            try
            {
                Exception cleanupError = null;
                try { session.Visual?.Release(success); }
                catch (Exception error) { cleanupError = error; }
                if (!success && page != null)
                {
                    _context.RemoveTopMost(page);
                    if (page.GameObject == null)
                    {
                        _viewEngine.AbortCurtainPage(page);
                        _closeRequestedPages.Remove(page);
                        return;
                    }
                    if (session.Visual == null)
                    {
                        foreach (var effect in page.GameObject.GetComponentsInChildren<IEUITransitionEffect>(true))
                        {
                            try { effect.HideAllImmediate(); }
                            catch (Exception error) { cleanupError ??= error; }
                        }
                    }
                    page.GameObject.SetActive(false);
                    _context.RemoveTopMost(page);
                    try { _viewEngine.AbortCurtainPage(page); }
                    finally { _closeRequestedPages.Remove(page); }
                }
                if (cleanupError != null) throw cleanupError;
            }
            finally
            {
                _curtainSession = null;
                _curtainPage = null;
                _curtainPrefabPath = null;
                foreach (var presentation in _presentations.FindAll(p =>
                    (p.Requests[0].Args as EUICurtainOpenArgs)?.Session == session))
                    CompletePresentation(presentation, null);
            }
        }
        #endregion

        #region 外部方法
        /// <summary>校验并一次性发布。首次失败阻止映射请求，后续失败保留上一有效版本。</summary>
        [HasGC]
        public void ApplyTransitionSettings(EUITransitionSettings settings)
        {
            _routingEnabled = true;
            _transitions = new EUITransitionTable(settings);
        }

        /// <summary>后续内置场景转场恢复旧页面策略，已开始的会话继续持有原效果。</summary>
        public void ClearTransitionSettings()
        {
            _routingEnabled = false;
            _transitions = null;
        }

        /// <summary>根据情况选择主效果，使用 DefaultLoadingPageDef 作为宿主。</summary>
        internal EUICurtainSession BeginMappedCurtain(TransitionSituation situation, object args,
            EUICurtainOptions options, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_transitions == null) throw new InvalidOperationException("尚未应用有效的转场设置。");
            var definition = _transitions.Resolve(situation);
            return BeginCurtainCore(DefaultLoadingPageDef, args, options, cancellationToken, situation, definition);
        }

        /// <summary>取得唯一会话。可立即 SetPaused；等待 Covered 后才执行遮挡下业务。并发拒绝，不排队或抢占。</summary>
        [HasGC]
        public EUICurtainSession BeginCurtain(EUIPageDef pageDef, object args = null,
            EUICurtainOptions options = null, CancellationToken cancellationToken = default)
            => BeginCurtainCore(pageDef, args, options, cancellationToken, default, null);

        private EUICurtainSession BeginCurtainCore(EUIPageDef pageDef, object args, EUICurtainOptions options,
            CancellationToken cancellationToken, TransitionSituation situation, EUITransitionDefinition definition)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_initialized || _sessionStopped || pageDef == null) throw new InvalidOperationException("Curtain is unavailable.");
            if (pageDef.PageType != PageType.TopMost) throw new ArgumentException("Curtains require a TopMost page.", nameof(pageDef));
            if (_curtainSession != null || _context.FindOpenedPage(pageDef) != null ||
                _presentations.Exists(p => p.Requests[0].EUIPageDef.PrefabPath == pageDef.PrefabPath))
                throw new InvalidOperationException("A curtain is already active.");
            var visual = definition == null ? null : new EUITransitionLease(definition, _viewEngine.ResourceProvider);
            var session = new EUICurtainSession(options, RevealCurtainAsync, ReleaseCurtain, situation, visual);
            session.PageAttached = page =>
            {
                if (_curtainSession != session || session.IsReleased || _curtainPage == page) return;
                _curtainPage = page;
                if (visual != null) MonitorCurtainAsync(session, page).Forget();
            };
            _curtainSession = session;
            _curtainPrefabPath = pageDef.PrefabPath;
            OpenCurtainAsync(session, pageDef, args, cancellationToken).Forget();
            return session;
        }

        /// <summary>闭幕并跨过实际渲染屏障。令牌仅用于取得覆盖；返回后必须显式揭幕或释放。</summary>
        [HasGC]
        public async UniTask<EUICurtainSession> CoverAsync(EUIPageDef pageDef, object args = null,
            EUICurtainOptions options = null, CancellationToken cancellationToken = default)
        {
            var session = BeginCurtain(pageDef, args, options, cancellationToken);
            await session.Covered;
            return session;
        }
        #endregion
    }
}
