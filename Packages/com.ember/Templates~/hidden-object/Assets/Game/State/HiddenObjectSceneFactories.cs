using System;
using Ember.Core;
using Game.Module;
using Game.HiddenObject;
using Game.Input;
using Game.Module.Guide;
using UnityEngine;

namespace Game.State
{
    internal static class HiddenObjectSceneFactories
    {
        private const string LEGACY_ID = "hidden-object/0.4.0/1a90e60e74ffb0920a6215f5ccad675b";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            EmberSceneModeBootstrap.RegisterFactoriesWithLegacy("hidden-object", 1, Create, LEGACY_ID, CreateLegacy);
        }

        private static EmberModeFactories Create(EmberSceneModeSnapshot snapshot)
        {
            if (snapshot.UsesLegacyBusiness)
                throw new InvalidOperationException("旧业务须通过专属工厂加载");
            if (snapshot.Mode == EmberSceneMode.Example)
                return HiddenObjectFlow(EmberSceneMode.Example);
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
                throw new InvalidOperationException("旧版 hidden-object 身份或设置展示方式不匹配");
            return HiddenObjectFlow(EmberSceneMode.Production);
        }

        // 旧业务与示例保留同一套寻物流程。GameInitState 按快照选择各自的存储键。
        private static EmberModeFactories HiddenObjectFlow(EmberSceneMode mode) => new EmberModeFactories
        {
            Mode = mode,
            Modules = new[] {
                typeof(PlayerPrefsModule), typeof(PlayerDataModule), typeof(GameInputModule),
                typeof(GuideModule), typeof(HiddenObjectProgressModule), typeof(HiddenObjectModule)
            },
            Init = () => new GameInitState(),
            Main = () => new GameMainState(),
            Gameplay = () => new GameGameplayState(),
            Settings = () => new GameSettingsState()
        };
    }
}
