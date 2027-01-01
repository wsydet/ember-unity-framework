using System;
using System.IO;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    [Serializable]
    internal sealed class EmberLayoutFiles
    {
        #region 内部参数
        [SerializeField] private string _development, _making;
        [SerializeField] private bool _inMaking, _useDefaults;
        [SerializeField] private string _pending, _digest, _version;
        [NonSerialized] private string _baseline;
        [NonSerialized] internal Action<string, string> Replace = (source, target) => File.Replace(source, target, null);
        internal string Development => _development ?? "";
        internal string Making => _making ?? "";
        internal bool Configured => Development.Length != 0 || Making.Length != 0;
        internal bool Pending => !string.IsNullOrEmpty(_pending);
        internal EmberWorkspaceLayout Current => Pending ? EmberWorkspaceLayout.Recovery :
            _inMaking ? EmberWorkspaceLayout.Making : EmberWorkspaceLayout.Development;
        internal string Next => Pending ? "恢复切换前备份" : _inMaking ? "开发" : "关卡制作";
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static bool HasMcpWindow()
        {
            string path = AssetDatabase.GUIDToAssetPath("9f0c6e1d3e4d5e6f7a8b9c0d1e2f3a4d");
            if (string.IsNullOrEmpty(path)) return false;
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
            return script != null && script.GetClass()?.FullName == "MCPForUnity.Editor.Windows.MCPForUnityEditorWindow";
        }

        private string Check()
        {
            var (development, making) = _useDefaults ? Defaults(HasMcpWindow()) : (Development, Making);
            foreach (var path in new[] { development, making })
            {
                if (!Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".wlt", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("请同时指定两份 .wlt 布局的完整路径。");
                if (!File.Exists(path)) throw new FileNotFoundException("找不到布局文件 " + path);
                EmberLevelWorkspace.Validate(path);
            }
            if (string.Equals(Path.GetFullPath(development), Path.GetFullPath(making), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("开发与制作不能使用同一文件。");
            return _inMaking ? development : making;
        }

        private static string ReadText(string path)
        {
            try { return File.ReadAllText(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static void RemoveTemporary(string path)
        {
            for (int i = 0; ; i++)
            {
                try { File.Delete(path); return; }
                catch (IOException) when (i < 4) { System.Threading.Thread.Sleep(10 << i); }
            }
        }

        private void Write(string folder)
        {
            Directory.CreateDirectory(folder);
            string path = Location(folder);
            string temp = path + "." + Guid.NewGuid().ToString("N");
            string next = JsonUtility.ToJson(this);
            bool owned = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    owned = true;
                    using var writer = new StreamWriter(stream);
                    writer.Write(next);
                }
                // Windows 短暂占用时只重试原子替换。每次先查证实际提交结果。
                for (int i = 0; ; i++)
                {
                    try
                    {
                        string current = ReadText(path);
                        if (i > 0 && current == next) break;
                        if (current != _baseline || ReadText(temp) != next)
                            throw new InvalidOperationException("布局配置已变化，请重新核对后操作。");
                        if (_baseline == null) File.Move(temp, path);
                        else Replace(temp, path);
                        if (ReadText(path) == next) break;
                        throw new InvalidOperationException("布局配置提交结果不明确，请核对备份。");
                    }
                    catch (IOException) when (i < 4) { System.Threading.Thread.Sleep(10 << i); }
                    catch (IOException)
                    {
                        if (ReadText(path) == next) break;
                        throw;
                    }
                }
                _baseline = next;
            }
            finally { if (owned) RemoveTemporary(temp); }
        }

        private void Recover(string folder, Func<string, bool> load)
        {
            if (!Guid.TryParseExact(_pending, "N", out _) || _version != Application.unityVersion)
                throw new InvalidDataException("备份记录或 Unity 版本变化，请手动恢复。");
            string path = Path.Combine(folder, _pending + ".wlt");
            EmberLevelWorkspace.Guard();
            if (EmberLevelWorkspace.Validate(path) != _digest || !load(path))
                throw new InvalidOperationException("未能恢复，请核对备份并手动恢复 " + path);
            _pending = "";
            Write(folder);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static string Location(string folder) => Path.Combine(folder, "layouts.json");

        // 包升级后物理目录可能变化，个人记录只保存默认模式与方向。
        internal static (string development, string making) Defaults(bool mcp)
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(EmberLayoutFiles).Assembly);
            if (string.IsNullOrEmpty(package?.resolvedPath)) throw new DirectoryNotFoundException("无法定位 Ember 包。");
            string folder = Path.Combine(package.resolvedPath, "LevelAuthoring", "Editor", "Layouts");
            string Layout(string name)
            {
                string optional = Path.Combine(folder, name + "Mcp.wlt");
                return mcp && File.Exists(optional) ? optional : Path.Combine(folder, name + ".wlt");
            }
            return (Layout("Development"), Layout("Making"));
        }

        internal static EmberLayoutFiles Read(string folder)
        {
            string path = Location(folder);
            string text = ReadText(path);
            if (text == null) return new EmberLayoutFiles { _useDefaults = true };
            var value = JsonUtility.FromJson<EmberLayoutFiles>(text);
            if (value == null || (value._useDefaults ? value.Configured :
                string.IsNullOrWhiteSpace(value.Development) || string.IsNullOrWhiteSpace(value.Making)))
                throw new InvalidDataException("布局设置损坏，请清空后重新指定。");
            value._baseline = text;
            return value;
        }

        internal static bool CanReturn(string folder)
        {
            try { var pair = Read(folder); return pair.Pending || pair._inMaking; }
            catch (Exception) { return false; }
        }

        internal static void Configure(string folder, string development, string making)
        {
            if (File.Exists(Path.Combine(folder, "active"))) throw new InvalidOperationException("请先返回个人布局。");
            var before = Read(folder);
            if (before.Pending)
                throw new InvalidOperationException("请先切换恢复备份，或手动恢复后清空设置。");
            var pair = new EmberLayoutFiles { _development = development.Trim(), _making = making.Trim() };
            pair._baseline = before._baseline;
            pair.Check();
            pair.Write(folder);
        }

        internal static void Clear(string folder)
        {
            string path = Location(folder);
            if (File.Exists(path)) File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".cleared");
        }

        internal static void SaveSnapshot(string path)
        {
            // 仅保存使用内部接口，指定文件及失败恢复均使用公开加载接口。
            var save = typeof(EditorWindow).Assembly.GetType("UnityEditor.WindowLayout")?
                .GetMethod("SaveWindowLayout", new[] { typeof(string), typeof(bool) });
            if (save?.ReturnType != typeof(void) || !save.IsStatic)
                throw new NotSupportedException("无法保存个人安全备份，已停止切换。");
            save.Invoke(null, new object[] { path, false });
        }

        internal void Switch(string folder, Action<string> save, Func<string, bool> load)
        {
            if (ReadText(Location(folder)) != _baseline)
                throw new InvalidOperationException("布局配置已变化，请重新核对后操作。");
            if (Pending) { Recover(folder, load); return; }
            if (!_inMaking) EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
            EmberLevelWorkspace.Guard();
            string target = Check();
            Directory.CreateDirectory(folder);
            string prefix = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            string temp = prefix + ".wlt", manual = prefix + "-manual.wlt";
            string digest, id;
            try
            {
                save(temp);
                digest = EmberLevelWorkspace.Validate(temp);
                id = digest.Substring(0, 32);
                string path = Path.Combine(folder, id + ".wlt");
                string copy = Path.Combine(folder, id + "-manual.wlt");
                // 只复用完整摘要一致的双份备份。已有文件不覆盖、不清理。
                if (!File.Exists(path) || !File.Exists(copy))
                {
                    save(manual);
                    if (EmberLevelWorkspace.Validate(manual) != digest)
                        throw new InvalidDataException("个人安全备份不一致，已停止切换。");
                    if (!File.Exists(path)) File.Move(temp, path);
                    if (!File.Exists(copy)) File.Move(manual, copy);
                }
                if (EmberLevelWorkspace.Validate(copy) != digest || EmberLevelWorkspace.Validate(path) != digest)
                    throw new InvalidDataException("个人安全备份不一致，已停止切换。");
            }
            finally
            {
                try { RemoveTemporary(temp); }
                finally { RemoveTemporary(manual); }
            }
            EmberLevelWorkspace.Guard();
            _pending = id;
            _digest = digest;
            _version = Application.unityVersion;
            try { Write(folder); }
            catch
            {
                _pending = "";
                throw;
            }
            bool previous = _inMaking;
            try
            {
                if (!load(target)) throw new InvalidOperationException("Unity 未能加载目标布局。");
            }
            catch (Exception error)
            {
                _inMaking = previous;
                _pending = id;
                Recover(folder, load);
                throw new InvalidOperationException("已恢复切换前备份，方向未改变。" + error.GetBaseException().Message);
            }
            _inMaking = !previous;
            _pending = "";
            try { Write(folder); }
            catch (Exception error)
            {
                _inMaking = previous;
                _pending = id;
                throw new InvalidOperationException("目标布局已加载，无法确认方向提交。请核对设置与备份，未重复加载。" + error.Message);
            }
        }
        #endregion
    }
}
