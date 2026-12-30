using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ember.Basic.Editor.Tests
{
    public sealed class EmberConfigCreationTests
    {
        [TestCase(true, true, false, true)]
        [TestCase(true, true, true, false)]
        [TestCase(false, true, false, false)]
        [TestCase(true, false, false, false)]
        [TestCase(false, false, false, false)]
        public void DefaultsFollowCurrentIdentity(bool embedded, bool source, bool editing, bool suppressed)
        {
            Assert.AreEqual(suppressed, EmberDebugConfigCreator.SuppressDefaults(embedded, source, editing));
        }
    }

    public sealed class EmberDebugTests : ILogHandler
    {
        private const string TAG = LogTags.CoreEventBus;
        private ILogHandler _previous;
        private EmberDebugConfigSO _original;
        private EmberDebugConfigSO _testConfig;
        private string _text;
        private LogType _type;
        private Object _context;
        private int _count;

        private static readonly FieldInfo Config = typeof(EmberDebug).GetField("_config",
            BindingFlags.Static | BindingFlags.NonPublic);

        [SetUp]
        public void SetUp()
        {
            EmberDebug.LoadConfig();
            _original = EmberDebug.ConfigSO;
            _testConfig = ScriptableObject.CreateInstance<EmberDebugConfigSO>();
            _testConfig.autoCollect = false;
            Config.SetValue(null, _testConfig);
            _previous = Debug.unityLogger.logHandler;
            Debug.unityLogger.logHandler = this;
            _count = 0;
        }

        [TearDown]
        public void TearDown()
        {
            Debug.unityLogger.logHandler = _previous;
            Config.SetValue(null, _original);
            Object.DestroyImmediate(_testConfig);
        }

        public void LogFormat(LogType type, Object context, string format, params object[] args)
        {
            _type = type;
            _context = context;
            _text = string.Format(format, args);
            _count++;
        }

        public void LogException(Exception exception, Object context) => Assert.Fail(exception.ToString());

        [Test]
        public void Categories_KeepTagCallerAndContext()
        {
            Assert.IsTrue(EmberDebug.ShowLogIcons);
            foreach (bool show in new[] { true, false })
            {
                _testConfig.showLogIcons = show;
                EmberDebug.Log(TAG, "text", _testConfig);
                Check("●", "DDDDDD");
                EmberDebug.LogInfo(TAG, "text", _testConfig);
                Check("●", "DDDDDD");
                EmberDebug.LogInit(TAG, "text", _testConfig);
                Check("▲", "A7F57A");
                EmberDebug.LogSuccess(TAG, "text", _testConfig);
                Check("✔", "50E3A4");
                EmberDebug.LogFlow(TAG, "text", _testConfig);
                Check("▶", "64B5FF");
                EmberDebug.LogState(TAG, "text", _testConfig);
                Check("⇄", "56DCE8");
                EmberDebug.LogEvent(TAG, "text", _testConfig);
                Check("⚡\uFE0E", "BE95FF");
                EmberDebug.LogData(TAG, "text", _testConfig);
                Check("◆", "E6B980");
                EmberDebug.LogResource(TAG, "text", _testConfig);
                Check("▣", "91BFFF");
                EmberDebug.LogCleanup(TAG, "text", _testConfig);
                Check("▽", "999999");
                EmberDebug.LogShutdown(TAG, "text", _testConfig);
                Check("■", "FC6BA7");
                EmberDebug.LogWarning(TAG, "text", _testConfig);
                Check("⚠\uFE0E", "FFD166", LogType.Warning);
                EmberDebug.LogError(TAG, "text", _testConfig);
                Check("✖", "FF6868", LogType.Error);
                EmberDebug.LogException(TAG, new Exception("text"), _testConfig);
                Check("‼", "FF4545", LogType.Error, "System.Exception: text");
            }
            Assert.AreEqual(28, _count);
        }

        private void Check(string icon, string color, LogType severity = LogType.Log, string body = "text",
            [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            Assert.AreSame(_testConfig, _context);
            Assert.AreEqual(severity, _type);
            string prefix = _testConfig.showLogIcons ? $"<color=#{color}>{icon}</color> " : "";
            string tagColor = ColorUtility.ToHtmlStringRGB(LogTagColors.Core);
            StringAssert.StartsWith($"{prefix}<color=#{tagColor}><b>[{TAG}]</b></color> <color=#{color}>{body}</color>\n<color=#888888><i>(at ", _text);
            StringAssert.EndsWith($"EmberDebugTests.cs:{line - 1})</i></color>", _text);
        }

        [Test]
        public void Filters_KeepErrorsAndOriginalException()
        {
            _testConfig.GetOrCreate(LogTags.EmberCore).enabled = false;
            EmberDebug.LogState(TAG, "parent");
            _testConfig.GetOrCreate(LogTags.EmberCore).enabled = true;
            _testConfig.GetOrCreate(TAG).enabled = false;
            EmberDebug.LogFlow(TAG, "child");
            _testConfig.GetOrCreate(TAG).enabled = true;
            _testConfig.globalOpen = false;
            EmberDebug.LogData(TAG, "global");
            EmberDebug.LogWarning(TAG, "warning");
            Assert.Zero(_count);
            EmberDebug.LogError(TAG, "error");
            try { throw new InvalidOperationException("outer", new Exception("inner")); }
            catch (Exception ex) { EmberDebug.LogException(TAG, ex); }
            Assert.AreEqual(2, _count);
            StringAssert.Contains("InvalidOperationException: outer", _text);
            StringAssert.Contains("inner", _text);
            StringAssert.Contains(nameof(Filters_KeepErrorsAndOriginalException), _text);
        }

        [Test]
        public void FileFormat_IsPlain()
        {
            var method = typeof(EmberDebug).GetMethod("FormatMsgPlain", BindingFlags.Static | BindingFlags.NonPublic);
            string text = (string)method.Invoke(null, new object[] { TAG, "body", "I", "file.cs", 42 });
            Assert.AreEqual($" [I] [{TAG}] body\n  (at file.cs:42)", text.Substring(12));
        }
    }
}
