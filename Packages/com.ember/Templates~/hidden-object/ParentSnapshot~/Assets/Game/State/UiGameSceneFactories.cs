using System;
using Ember.Core;
using Game.Module;
using Game.UiGame;
using UnityEngine;

namespace Game.State
{
    internal static class UiGameSceneFactories
    {
        private const string LEGACY_ID = "ui-game/0.3.12/c109f757c2bd564196907584205622ce";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            EmberSceneModeBootstrap.RegisterFactoriesWithLegacy("ui-game", 1, Create, LEGACY_ID, CreateLegacy);
        }

        private static EmberModeFactories Create(EmberSceneModeSnapshot snapshot)
        {
            if (snapshot.UsesLegacyBusiness)
                throw new InvalidOperationException("旧业务须通过专属工厂加载");
            if (snapshot.Mode == EmberSceneMode.Example)
                return UiGameFlow(EmberSceneMode.Example);
            if (snapshot.Mode != EmberSceneMode.Production)
                throw new InvalidOperationException("未知场景模式");

            return new EmberModeFactories
            {
                Mode = EmberSceneMode.Production,
                Modules = Array.Empty<Type>(),
                Init = () => new ProductionInitState(),
                Main = () => new ProductionMainState(),
                Gameplay = () => new ProductionGameplayState(),
                Settings = () => new ProductionSettingsState()
            };
        }

        private static EmberModeFactories CreateLegacy(EmberSceneModeSnapshot snapshot)
        {
            if (!snapshot.UsesLegacyBusiness || snapshot.LegacyBusinessId != LEGACY_ID ||
                snapshot.Mode != EmberSceneMode.Production || snapshot.Presentation != EmberSettingsPresentation.Popup)
                throw new InvalidOperationException("旧版 ui-game 身份或设置展示方式不匹配");
            return UiGameFlow(EmberSceneMode.Production);
        }

        // 旧业务与示例保留同一套三步流程。GameInitState 按快照选择各自的存储键。
        private static EmberModeFactories UiGameFlow(EmberSceneMode mode) => new EmberModeFactories
        {
            Mode = mode,
            Modules = new[] { typeof(PlayerPrefsModule), typeof(UiGameModule) },
            Init = () => new GameInitState(),
            Main = () => new GameMainState(),
            Gameplay = () => new GameGameplayState(),
            Settings = () => new GameSettingsState()
        };
    }
}
