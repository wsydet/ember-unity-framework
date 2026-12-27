using Ember.Core;
using Ember.UI;
using Game.UI;

namespace Game.State
{
    [ExplicitBootstrap]
    internal sealed class ProductionInitState : InitState
    {
        public override void OnEnter(object args)
        {
            base.OnEnter(args);
            EUIManager.DefaultLoadingPageDef = GamePages.EUILoadingPage;
        }
    }

    [ExplicitBootstrap]
    internal sealed class ProductionMainState : MainState
    {
        private int _generation;

        protected override void OnMainEnter(object args)
        {
            var session = GameLauncher.Instance.Fsm.ModeSession;
            int generation = ++_generation;
            EUIManager.Instance.ShowMainPage(GamePages.EUIProductionMainPage,
                isCurrent: () => generation == _generation && session.IsCurrent);
        }

        protected override void OnMainExit()
        {
            ++_generation;
            EUIManager.Instance.ClosePageByDef(GamePages.EUIProductionMainPage);
        }
    }

    [ExplicitBootstrap]
    internal sealed class ProductionGameplayState : GameplayState
    {
        private int _generation;

        protected override void OnGameplayEnter(object args)
        {
            var session = GameLauncher.Instance.Fsm.ModeSession;
            int generation = ++_generation;
            EUIManager.Instance.ShowMainPage(GamePages.EUIProductionGameplayPage,
                isCurrent: () => generation == _generation && session.IsCurrent);
        }

        protected override void OnGameplayExit()
        {
            ++_generation;
            EUIManager.Instance.ClosePageByDef(GamePages.EUIProductionGameplayPage);
        }
    }

    [ExplicitBootstrap]
    internal sealed class ProductionSettingsState : SettingsState
    {
        private int _generation;
        private EUIPage _page;

        protected override void OnSettingsEnter(object args)
        {
            var session = GameLauncher.Instance.Fsm.ModeSession;
            int generation = ++_generation;
            var ui = EUIManager.Instance;
            ui.ShowPopup(GamePages.EUIProductionSettingsPage, args, page =>
            {
                if (!session.IsCurrent || generation != _generation)
                {
                    if (page != null && session.IsCurrent) ui.ClosePage(page);
                    return;
                }
                _page = page;
            });
        }

        protected override void OnSettingsExit()
        {
            ++_generation;
            if (_page != null) EUIManager.Instance.ClosePage(_page);
            _page = null;
        }
    }
}
