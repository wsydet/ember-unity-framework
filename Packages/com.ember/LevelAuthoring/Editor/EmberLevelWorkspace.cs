using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.LevelAuthoring.Editor
{
    internal static class EmberLevelWorkspace
    {
        #region 内部参数
        private const string MENU = "Ember/场景工具/关卡制作/";
        private static bool _busy;
        private static EmberWorkspaceLayout? _layout;
        internal static EmberWorkspaceLayout CurrentLayout => _layout ??= ReadLayout();
        internal static void InvalidateLayout() => _layout = null;

        private static EmberWorkspaceLayout ReadLayout()
        {
            try
            {
                return File.Exists(Marker) ? EmberWorkspaceLayout.Automatic : EmberLayoutFiles.Read(DirectoryPath).Current;
            }
            catch (Exception) { return EmberWorkspaceLayout.Unknown; }
        }
        internal static string DirectoryPath => Path.GetFullPath("Library/EmberLevelLayouts/" +
            Digest(Encoding.UTF8.GetBytes(Environment.UserDomainName + "\\" + Environment.UserName)));
        private static string Marker => Path.Combine(DirectoryPath, "active");
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static string Digest(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        private static void Toggle(bool automatic)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                if (automatic && !File.Exists(Marker))
                {
                    if (EmberLayoutFiles.Read(DirectoryPath).Pending)
                        throw new InvalidOperationException("请先恢复切换前备份。");
                    Switch(DirectoryPath, new EmberNativeLevelLayout());
                }
                else SwitchCurrent(DirectoryPath);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("关卡工作区", e.GetBaseException().Message +
                    "\n可用自动四区回退或手动停靠面板。若恢复失败，请保留备份，核对后用 Unity 的 Load Layout from File 加载副本。\n" +
                    DirectoryPath, "知道了");
            }
            finally
            {
                _busy = false;
                InvalidateLayout();
                EmberLayoutSettings.RefreshOpen();
                EmberConditionalMenu.Refresh();
            }
        }

        internal static void Guard()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlaying != EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请等待 Unity 完成当前切换。");
            foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window.hasUnsavedChanges) throw new InvalidOperationException("请先保存 " + window.titleContent.text);
                if (window.maximized) throw new InvalidOperationException("请先还原最大化的标签页。");
            }
            if (!EditorApplication.isPlaying)
                for (int i = 0; i < SceneManager.sceneCount; i++)
                    if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("请先保存场景。");
        }

        // Unity 6000.5 的文本布局没有文档结束标记。逐个核对对象正文，再按引用核对角色。
        private static Dictionary<string, string> Documents(string yaml)
        {
            var result = new Dictionary<string, string>();
            foreach (var body in Regex.Split(yaml, @"(?m)^--- ").Skip(1))
            {
                var header = Regex.Match(body, @"^!u!114 &([1-9]\d*)\r?\nMonoBehaviour:\r?\n");
                if (!header.Success || !body.EndsWith("\n", StringComparison.Ordinal) ||
                    !Regex.IsMatch(body, @"(?m)^  m_Script: \{fileID: -?[1-9]\d*, guid: [a-fA-F0-9]{32}, type: \d+\}\r?$") ||
                    !body.Contains("\n  m_EditorClassIdentifier:") ||
                    !body.Contains("\n  m_MinSize:") || !body.Contains("\n  m_MaxSize:") ||
                    !result.TryAdd(header.Groups[1].Value, body))
                    throw new InvalidDataException("布局对象正文不完整或编号重复。");
            }
            return result;
        }

        private static void CheckReference(Dictionary<string, string> documents, string id, bool window)
        {
            if (!documents.TryGetValue(id, out string body)) throw new InvalidDataException("布局节点缺失。");
            if (window)
            {
                if (!body.Contains("\n  m_TitleContent:") || !body.Contains("\n  m_Pos:") ||
                    !body.Contains("\n  m_ViewDataDictionary:") || !body.Contains("\n  m_OverlayCanvas:") ||
                    !Regex.IsMatch(body, @"(?m)^    m_DynamicPanelBehaviorModified: [01]\r?$"))
                    throw new InvalidDataException("布局中的窗口正文不完整。");
            }
            else if (!body.Contains("\n  m_Children:") || !body.Contains("\n  m_Position:"))
                throw new InvalidDataException("布局中的视图正文不完整。");
        }

        // 每个容器独占一个视图树。迭代遍历，避免畸形文件耗尽调用栈。
        private static void CheckTrees(Dictionary<string, string> documents)
        {
            var roots = new Stack<string>();
            var seen = new HashSet<string>();
            int views = 0;
            foreach (var body in documents.Values)
            {
                if (body.Contains("\n  m_Children:")) views++;
                if (!body.Contains("\n  m_RootView:")) continue;
                var root = Regex.Match(body, @"(?m)^  m_RootView: \{fileID: ([1-9]\d*)\}\r?$");
                if (!root.Success) throw new InvalidDataException("布局根视图无效。");
                roots.Push(root.Groups[1].Value);
            }
            while (roots.Count > 0)
            {
                var id = roots.Pop();
                if (!seen.Add(id)) throw new InvalidDataException("布局视图循环引用或被重复挂载。");
                CheckReference(documents, id, false);
                var lines = documents[id].Split('\n');
                int index = Array.FindIndex(lines, line => line.StartsWith("  m_Children:", StringComparison.Ordinal));
                string list = lines[index].TrimEnd();
                if (list == "  m_Children: []") continue;
                if (list != "  m_Children:" || index + 1 >= lines.Length || !lines[index + 1].StartsWith("  -", StringComparison.Ordinal))
                    throw new InvalidDataException("布局子视图列表无效。");
                while (++index < lines.Length && lines[index].StartsWith("  -", StringComparison.Ordinal))
                {
                    var child = Regex.Match(lines[index], @"^  - \{fileID: ([1-9]\d*)\}\r?$");
                    if (!child.Success) throw new InvalidDataException("布局子视图引用无效。");
                    roots.Push(child.Groups[1].Value);
                }
            }
            if (seen.Count != views) throw new InvalidDataException("布局包含未连接到窗口的视图。");
        }

        internal static string Validate(string path, int expectedPanes = -1)
        {
            var bytes = File.ReadAllBytes(path);
            var yaml = new UTF8Encoding(false, true).GetString(bytes);
            if (!yaml.TrimStart('\uFEFF').StartsWith("%YAML 1.1", StringComparison.Ordinal) ||
                Regex.Matches(yaml, @"(?m)^  m_ShowMode: 4\r?$").Count != 1 ||
                !yaml.Contains("  m_Panes:") || !yaml.Contains("  m_Children:"))
                throw new InvalidDataException("无法确认 Unity 布局结构，已停止切换。");
            var documents = Documents(yaml);
            CheckTrees(documents);
            int panes = 0;
            foreach (Match list in Regex.Matches(yaml, @"(?m)^  m_(Panes|Children):\r?\n((?:  - \{fileID: \d+\}\r?\n)+)"))
            {
                foreach (Match item in Regex.Matches(list.Groups[2].Value, @"fileID: (\d+)"))
                {
                    bool window = list.Groups[1].Value == "Panes";
                    CheckReference(documents, item.Groups[1].Value, window);
                    if (window) panes++;
                }
            }
            if (panes == 0 || expectedPanes >= 0 && panes != expectedPanes)
                throw new InvalidDataException("备份与当前停靠标签数不符。");
            foreach (Match reference in Regex.Matches(yaml, @"(?m)^  m_(RootView|ActualView): \{fileID: (\d+)\}\r?$"))
                CheckReference(documents, reference.Groups[2].Value, reference.Groups[1].Value == "ActualView");
            if (!Regex.IsMatch(yaml, @"(?m)^  m_RootView: \{fileID: [1-9]\d*\}\r?$"))
                throw new InvalidDataException("备份没有窗口根节点。");
            return Digest(bytes);
        }

        private static void Restore(string folder, string marker, IEmberLevelLayout layout)
        {
            var values = File.ReadAllLines(marker);
            if (values.Length != 4 || !Guid.TryParseExact(values[0], "N", out _) || values[1] != Application.unityVersion)
                throw new InvalidDataException("工作区记录或 Unity 版本已变化，请人工核对备份。");
            string path = Path.Combine(folder, values[0] + ".wlt");
            if (Validate(path) != values[2]) throw new InvalidDataException("备份内容已变化，拒绝自动加载。");
            Guard();
            if (!layout.Load(path) || layout.Signature() != values[3])
                throw new InvalidOperationException("无法确认个人布局已恢复，请检查窗口和备份。\n" + path);
            File.Move(marker, path + ".restored");
        }

        private static void ConfirmManualRestore()
        {
            if (_busy || !EditorUtility.DisplayDialog("确认已手动恢复布局",
                "仅在已核对个人布局后确认。将保留所有备份并结束本次切换记录，下次切换将备份当前布局。",
                "确认已恢复", "取消")) return;
            try { File.Move(Marker, Marker + "." + Guid.NewGuid().ToString("N") + ".manual"); }
            catch (Exception e) { EditorUtility.DisplayDialog("未能结束切换记录", e.Message, "知道了"); }
            InvalidateLayout();
            EmberConditionalMenu.Refresh();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static void SwitchCurrent(string folder)
        {
            // 自动工作区已有待还原快照时优先结束该轮，避免将制作窗口作为新的个人备份。
            if (!File.Exists(Path.Combine(folder, "active")))
            {
                EmberLayoutFiles.Read(folder).Switch(folder, EmberLayoutFiles.SaveSnapshot, path => EditorUtility.LoadWindowLayout(path));
                return;
            }
            Switch(folder, new EmberNativeLevelLayout());
        }

        internal static void Register()
        {
            bool Visible() => EmberLevelAccess.Available || File.Exists(Marker) || EmberLayoutFiles.CanReturn(DirectoryPath);
            EmberConditionalMenu.Register(MENU + "切换关卡工作区", Visible, () => Toggle(false), priority: 61);
            EmberConditionalMenu.Register(MENU + "自动四区回退或返回", () => EmberLevelAccess.Available || File.Exists(Marker),
                () => Toggle(true), priority: 62);
            EmberConditionalMenu.Register(MENU + "工作区布局设置", () => Visible() || File.Exists(EmberLayoutFiles.Location(DirectoryPath)),
                EmberLayoutSettings.Open, priority: 65);
            EmberConditionalMenu.Register(MENU + "定位个人布局备份", () => Directory.Exists(DirectoryPath),
                () => EditorUtility.RevealInFinder(DirectoryPath), priority: 80);
            EmberConditionalMenu.Register(MENU + "确认已手动恢复布局", () => File.Exists(Marker),
                ConfirmManualRestore, priority: 81);
        }

        internal static void Switch(string folder, IEmberLevelLayout layout)
        {
            string marker = Path.Combine(folder, "active");
            Guard();
            if (File.Exists(marker))
            {
                Restore(folder, marker, layout);
                return;
            }
            EmberExtensionProject.Require(EmberExtensionProject.LevelAuthoring);
            layout.Prepare();
            string signature = layout.Signature();
            Directory.CreateDirectory(folder);
            string id = Guid.NewGuid().ToString("N");
            string path = Path.Combine(folder, id + ".wlt");
            layout.Save(path);
            string digest = Validate(path, layout.PaneCount);
            string copy = Path.Combine(folder, id + "-manual.wlt");
            // 完整行边界上的截断可能仍满足通用窗口结构。独立保存并核对摘要，禁止复制残片。
            layout.Save(copy);
            if (Validate(copy, layout.PaneCount) != digest || Validate(path) != digest || signature != layout.Signature())
                throw new InvalidDataException("布局已变化或副本校验失败。");
            Guard();
            File.WriteAllLines(path + ".pending", new[] { id, Application.unityVersion, digest, signature });
            File.Move(path + ".pending", marker);
            try { layout.Arrange(); }
            catch (Exception error)
            {
                // 只回退一次。无法确认加载结果时保留记录，禁止自动循环加载。
                Restore(folder, marker, layout);
                throw new InvalidOperationException("未能停靠四区，已恢复个人布局。" + error.GetBaseException().Message);
            }
        }
        #endregion
    }

    internal interface IEmberLevelLayout
    {
        int PaneCount { get; }
        void Prepare();
        string Signature();
        void Save(string path);
        void Arrange();
        bool Load(string path);
    }
}
