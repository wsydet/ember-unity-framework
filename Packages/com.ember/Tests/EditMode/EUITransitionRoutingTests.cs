using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ember.UI.Tests
{
    public sealed class EUITransitionRoutingTests
    {
        #region 内部参数
        private enum First { Entry = 1 }
        private enum Second { Entry = 1 }
        private EUITransitionSettings _settings;
        private readonly TransitionEffectId _soft = TransitionEffectId.NewId();
        private readonly TransitionEffectId _fast = TransitionEffectId.NewId();
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        [SetUp]
        public void Setup()
        {
            _settings = ScriptableObject.CreateInstance<EUITransitionSettings>();
            _settings.Effects.Add(new EUITransitionDefinition { Id = _soft, Name = "Soft", Slot = "wipe", EnterDuration = .8f });
            _settings.Effects.Add(new EUITransitionDefinition { Id = _fast, Name = "Fast", Slot = "wipe", EnterDuration = .2f });
            foreach (var key in new[] { TransitionSituation.Default, TransitionSituation.GameExit, TransitionSituation.RoomChange })
                _settings.Mappings.Add(new EUITransitionMapping { Situation = key, EffectId = _soft });
        }

        [TearDown]
        public void Cleanup() => Object.DestroyImmediate(_settings);

        [Test]
        public void TypedExtensionsSurviveReorderRenameAndReload()
        {
            var arguments = typeof(EUIManager).GetMethods().Where(m => m.Name == "BeginCurtain")
                .Select(m => m.GetParameters()[0].ParameterType)
                .Concat(typeof(EUITransitionExtensions).GetMethods().Where(m => m.Name == "BeginCurtain")
                    .Select(m => m.GetParameters()[1].ParameterType)).ToArray();
            CollectionAssert.Contains(arguments, typeof(EUIPageDef));
            CollectionAssert.Contains(arguments, typeof(TransitionSituation));
            CollectionAssert.DoesNotContain(arguments, typeof(TransitionEffectId));
            foreach (var type in new[] { typeof(TransitionSituation), typeof(TransitionEffectId) })
                Assert.IsFalse(type.GetMethods().Any(m => m.Name == "op_Implicit"));

            // 枚举迁移显式保留类型身份，同值不同域分别分配稳定键。
            var keys = new Dictionary<Enum, TransitionSituation>
            {
                [First.Entry] = TransitionSituation.NewId(),
                [Second.Entry] = TransitionSituation.NewId()
            };
            foreach (var entry in keys)
            {
                _settings.Situations.Add(new EUITransitionSituation { Id = entry.Value, Name = entry.Key.GetType().Name });
                _settings.Mappings.Add(new EUITransitionMapping
                    { Situation = entry.Value, EffectId = entry.Key is First ? _soft : _fast });
            }
            _settings.Situations.Reverse();
            _settings.Effects.Reverse();
            _settings.Mappings.Reverse();
            _settings.Situations[0].Name = "Changed";
            _settings.Effects[0].Name = "Changed";
            var copy = ScriptableObject.CreateInstance<EUITransitionSettings>();
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(_settings), copy);
                copy.ValidateSettings();
                Assert.AreEqual(_soft, copy.Resolve(new TransitionSituation(keys[First.Entry].Value)).Id);
                Assert.AreEqual(_fast, copy.Resolve(keys[Second.Entry]).Id);
                Assert.AreEqual(_soft, copy.Resolve(TransitionSituation.Teleport).Id);
            }
            finally { Object.DestroyImmediate(copy); }
        }

        [Test]
        public void SingleRowAndSharedChangesAreIndependent()
        {
            var frozen = _settings.Resolve(TransitionSituation.RoomChange);
            _settings.Mappings[2].EffectId = _fast;
            Assert.AreEqual(_fast, _settings.Resolve(TransitionSituation.RoomChange).Id);
            Assert.AreEqual(_soft, _settings.Resolve(TransitionSituation.GameExit).Id);
            _settings.Effects[0].EnterDuration = 1f;
            Assert.AreEqual(1f, _settings.Resolve(TransitionSituation.GameExit).EnterDuration);
            Assert.AreEqual(1f, _settings.Resolve(TransitionSituation.Default).EnterDuration);
            Assert.AreEqual(.2f, _settings.Resolve(TransitionSituation.RoomChange).EnterDuration);
            Assert.AreEqual(.8f, frozen.EnterDuration);
        }

        [Test]
        public void InvalidDefaultsAndAmbiguousRowsAreRejected()
        {
            _settings.ValidateSettings();
            _settings.Mappings.Add(_settings.Mappings[0]);
            Assert.Throws<InvalidOperationException>(() => _settings.ValidateSettings());
            _settings.Mappings.RemoveAt(3);
            _settings.Effects.Add(_settings.Effects[0]);
            Assert.Throws<InvalidOperationException>(() => _settings.ValidateSettings());
            _settings.Effects.RemoveAt(2);
            _settings.Mappings[0].EffectId = TransitionEffectId.NewId();
            Assert.Throws<InvalidOperationException>(() => _settings.ValidateSettings());
            _settings.Mappings.RemoveAt(0);
            Assert.Throws<InvalidOperationException>(() => _settings.ValidateSettings());
        }
        #endregion
    }
}
