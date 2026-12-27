using System;
using Ember.Core;
using Game.Module;
using Game.Narrative;
using Game.NovelSave;
using UnityEngine;

namespace Game.State
{
    internal static class NovelSceneFactories
    {
        private const string LEGACY_ID = "visual-novel/0.23.13/645b1708df4f102b6b4b38ed7cc70f23";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            EmberSceneModeBootstrap.RegisterFactoriesWithLegacy("visual-novel", 1, Create, LEGACY_ID, CreateLegacy);
        }

        private static Type[] NovelModules() => new[]
        {
            typeof(PlayerPrefsModule), typeof(GameTableModule), typeof(NovelSaveModule),
            typeof(NovelBgmModule), typeof(NarrativeModule)
        };

        private static EmberModeFactories Create(EmberSceneModeSnapshot snapshot)
        {
            if (snapshot.UsesLegacyBusiness)
                throw new InvalidOperationException("旧业务必须使用已核验的适配工厂");

            if (snapshot.Mode == EmberSceneMode.Example)
                return new EmberModeFactories
                {
                    Mode = EmberSceneMode.Example,
                    Modules = NovelModules(),
                    Init = () => new GameInitState(),
                    Main = () => new GameMainState(),
                    Gameplay = () => new GameGameplayState(),
                    Settings = () => new GameSettingsState()
                };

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

        // 已迁移项目保留原始业务场景、设置弹窗和数据键。
        private static EmberModeFactories CreateLegacy(EmberSceneModeSnapshot snapshot)
        {
            if (!snapshot.UsesLegacyBusiness || snapshot.LegacyBusinessId != LEGACY_ID ||
                snapshot.Presentation != EmberSettingsPresentation.Popup)
                throw new InvalidOperationException("旧版视觉小说 业务身份或设置展示方式不匹配");

            return new EmberModeFactories
            {
                Mode = EmberSceneMode.Production,
                Modules = NovelModules(),
                Init = () => new GameInitState(),
                Main = () => new GameMainState(),
                Gameplay = () => new GameGameplayState(),
                Settings = () => new GameSettingsState()
            };
        }
    }
}
