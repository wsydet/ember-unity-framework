using System.Reflection;
using Ember.Core.Editor;
using NUnit.Framework;

namespace Ember.UI.Tests
{
    /// <summary>
    /// 进入 Play Mode 前的场景保存确认由 Test Runner 触发时必须被识别，
    /// 否则无人值守运行会停在原生“保存场景”弹窗上。
    /// </summary>
    public sealed class FrameworkSceneBootstrapperEditTests
    {
        [Test]
        public void AutomatedTestRunIsRecognizedWithoutSceneSavePrompt()
        {
            var method = typeof(FrameworkSceneBootstrapper).GetMethod(
                "IsTestRunActive", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "测试运行检测入口缺失，Play Mode 入口可能重新弹出保存场景确认。");
            Assert.That((bool)method.Invoke(null, null), Is.True,
                "当前处于 Test Runner 运行中，必须识别为自动化测试以避免保存场景弹窗。");
        }
    }
}
