using System;
using System.Collections.Generic;
using System.Reflection;
using Ember.Basic;
using UnityEditor;

namespace Ember.Core.Editor
{
    /// <summary>动态菜单适配器。保留登记路径，按正式身份计算安装路径。</summary>
    [InitializeOnLoad]
    public static partial class EmberConditionalMenu
    {
        #region 内部参数
        private sealed class Entry : IDisposable
        {
            public string Path, InstalledPath, Requested, InstalledFor;
            public Func<string> Destination;
            public Func<bool> Visible, Enabled;
            public Action Execute;
            public int Priority;
            public bool Migrate;

            public void Dispose()
            {
                if (Entries.Remove(this)) Uninstall();
            }

            private void Uninstall()
            {
                if (InstalledPath != null && Exists(InstalledPath)) Delete(InstalledPath);
                InstalledPath = null;
                InstalledFor = null;
            }

            private bool Validate(string path, string requested) =>
                InstalledPath == path && Destination() == requested && Visible() && (Enabled?.Invoke() ?? true);

            public void Prepare()
            {
                Requested = null;
                string destination = Destination();
                if (destination != null && Visible()) Requested = destination;
                if (Requested == null || (InstalledPath != null && !Exists(InstalledPath))) Uninstall();
                if (InstalledFor != Requested) Uninstall();
            }

            public void ReleaseReservedPath()
            {
                if (InstalledPath != null && InstalledPath != Path &&
                    Entries.Exists(e => e.Path == InstalledPath && e.Requested == e.Path)) Uninstall();
            }

            public void Sync()
            {
                string target = Requested;
                if (target == null)
                {
                    Uninstall();
                    if (Migrate && Exists(Path)) Delete(Path);
                    return;
                }
                if (target != Path && target != InstalledPath && Exists(target))
                {
                    Warn(target, "目标已存在，保留原有菜单");
                    if (Migrate && Exists(Path) && InstalledPath != Path) return;
                    target = Path;
                }
                if (InstalledPath != target)
                {
                    if (Exists(target))
                    {
                        Warn(target, "目标已存在，保留原有菜单");
                        return;
                    }
                    string requested = Requested;
                    Func<bool> validate = () => Validate(target, requested);
                    Action execute = () => { EmberExtensionProject.ValidateCurrent(); if (validate()) Execute(); };
                    Add.Invoke(null, new object[] { target, "", false, Priority, execute, validate });
                    if (!Exists(target))
                    {
                        Warn(target, "未能安装菜单");
                        return;
                    }
                    Uninstall();
                    InstalledPath = target;
                    InstalledFor = requested;
                }
                // 旧版注册器会在 projectChanged 后重新添加原入口。
                if (Migrate && target != Path && Exists(Path)) Delete(Path);
            }
        }

        private static readonly List<Entry> Entries = new();
        private static readonly HashSet<string> Warnings = new();
        private const BindingFlags FLAGS = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly Type Menu = typeof(EditorApplication).Assembly.GetType("UnityEditor.Menu");
        private static readonly MethodInfo Add = Menu?.GetMethod("AddMenuItem", FLAGS,
            null, new[] { typeof(string), typeof(string), typeof(bool), typeof(int), typeof(Action), typeof(Func<bool>) }, null);
        private static readonly MethodInfo Remove = Menu?.GetMethod("RemoveMenuItem", FLAGS, null, new[] { typeof(string) }, null);
        private static readonly MethodInfo Contains = Menu?.GetMethod("MenuItemExists", FLAGS, null, new[] { typeof(string) }, null);
        private static double _nextCheck;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static EmberConditionalMenu()
        {
            EditorApplication.update += Update;
            EditorApplication.projectChanged += Schedule;
            Schedule();
        }

        private static bool Exists(string path) => (bool)Contains.Invoke(null, new object[] { path });
        private static void Delete(string path) => Remove.Invoke(null, new object[] { path });

        private static void Warn(string path, string message)
        {
            if (Warnings.Add(path))
                EmberDebug.LogWarning(LogTags.CoreEditor, $"菜单同步异常 | Path={path} | {message}");
        }

        private static void Schedule()
        {
            EditorApplication.delayCall -= AfterRegistration;
            EditorApplication.delayCall += AfterRegistration;
        }

        private static void AfterRegistration()
        {
            EditorApplication.delayCall -= Reconcile;
            EditorApplication.delayCall += Reconcile;
        }

        private static void Update()
        {
            if (EditorApplication.timeSinceStartup < _nextCheck) return;
            _nextCheck = EditorApplication.timeSinceStartup + 1;
            Reconcile();
        }

        private static void Reconcile()
        {
            if (Add == null || Remove == null || Contains == null)
            {
                Warn("Ember", "当前 Unity 不支持动态菜单");
                return;
            }
            DiscoverLegacyMenus();
            Refresh();
        }

        internal static IDisposable Track(string path, Func<string> destination, Func<bool> visible,
            Action execute, Func<bool> enabled, int priority, bool migrate)
        {
            if (Entries.Exists(e => e.Path == path)) throw new InvalidOperationException("菜单已登记：" + path);
            var entry = new Entry { Path = path, Destination = destination, Migrate = migrate,
                Visible = visible ?? throw new ArgumentNullException(nameof(visible)),
                Execute = execute ?? throw new ArgumentNullException(nameof(execute)), Enabled = enabled, Priority = priority };
            Entries.Add(entry);
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
            return entry;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static IDisposable Register(string path, Func<bool> visible, Action execute, Func<bool> enabled = null, int priority = 100)
        {
            if (Add == null || Remove == null || Contains == null) throw new NotSupportedException("当前 Unity 不支持条件菜单适配。");
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("菜单路径不能为空。", nameof(path));
            var destination = Route(path, visible?.Method.DeclaringType, ref priority);
            return Track(path, destination, visible, execute, enabled, priority, false);
        }

        public static void Refresh()
        {
            using var batch = EmberExtensionProject.BeginCheckBatch();
            foreach (var entry in Entries)
            {
                try { entry.Prepare(); }
                catch (Exception ex) { Warn(entry.Path, ex.GetBaseException().Message); }
            }
            // 全部直接登记就位后，重定向项按真实占用决定是否回退。
            foreach (var entry in Entries) entry.ReleaseReservedPath();
            SyncEntries(true);
            SyncEntries(false);
        }

        private static void SyncEntries(bool direct)
        {
            foreach (var entry in Entries)
            {
                if ((entry.Path == entry.Requested) != direct) continue;
                try { entry.Sync(); }
                catch (Exception ex) { Warn(entry.Path, ex.GetBaseException().Message); }
            }
        }
        #endregion
    }
}
