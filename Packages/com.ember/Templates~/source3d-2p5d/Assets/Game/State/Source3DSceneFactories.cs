using System;
using Ember.Core;
using Game.Module;
using UnityEngine;

namespace Game.State
{
    internal static class Source3DSceneFactories
    {
        private const string LEGACY_ID = "source3d-2p5d/0.7.12/b01046c57bd875f2b427285b2cf68e02";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            EmberSceneModeBootstrap.RegisterFactoriesWithLegacy("source3d-2p5d", 1, Create, LEGACY_ID, CreateLegacy);
        }

        private static EmberModeFactories Create(EmberSceneModeSnapshot snapshot)
        {
            if (snapshot.UsesLegacyBusiness)
                throw new InvalidOperationException("旧业务必须使用已核验的适配工厂");

            if (snapshot.Mode == EmberSceneMode.Example)
                return new EmberModeFactories
                {
                    Mode = EmberSceneMode.Example,
                    Modules = new[] { typeof(PlayerPrefsModule), typeof(PlayerControlModule), typeof(SceneUIModule) },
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
                throw new InvalidOperationException("旧版 2.5D 业务身份或设置展示方式不匹配");

            return new EmberModeFactories
            {
                Mode = EmberSceneMode.Production,
                Modules = new[] { typeof(PlayerPrefsModule), typeof(PlayerControlModule), typeof(SceneUIModule) },
                Init = () => new GameInitState(),
                Main = () => new GameMainState(),
                Gameplay = () => new GameGameplayState(),
                Settings = () => new GameSettingsState()
            };
        }
    }
}
