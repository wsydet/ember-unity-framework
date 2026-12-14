// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Basic.Editor
{
    /// <summary>
    /// 纹理批量设置工具 —— 创建多个配置单元，每个指定一个文件夹 + 一组导入参数，一键应用到文件夹内所有纹理。
    /// 数据类 <see cref="ImageSettingData"/> / <see cref="ImageSettingUnit"/> 位于 ImageSettingData.cs（Unity 要求与类同名文件）。
    /// </summary>
    public class ImageBatchSettingsEditor : EmberEditorWindow
    {
        private const string TAG = LogTags.EmberBasic + "." + nameof(ImageBatchSettingsEditor);

        protected override string MenuPath => "Ember/资源工具/批量修改图片设置";
        protected override string WindowTitle => "批量修改图片设置";
        protected override string WindowTitleEN => "Image Batch Settings";
        protected override Vector2 WindowSize => new(1000, 800);

        private static readonly int[] DesktopSizes = { 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192 };
        private static readonly int[] MobileSizes = { 32, 64, 128, 256, 512, 1024, 2048, 4096 };
        private static readonly string[] DesktopNames = Array.ConvertAll(DesktopSizes, value => value.ToString());
        private static readonly string[] MobileNames = Array.ConvertAll(MobileSizes, value => value.ToString());

        private ImageSettingData _data;
        private Vector2 _scrollPos;
        private const string DataPath = "Assets/Ember/Editor/SOs/EmberImageBatchSettings.asset";

        // ======== 菜单 ========

        [MenuItem("Ember/资源工具/批量修改图片设置", false, 62)]
        public static void ShowWindow()
        {
            var win = GetWindow<ImageBatchSettingsEditor>();
            win.minSize = win.WindowSize;
            win.Show();
        }

        [MenuItem("Assets/Ember/添加到图片批量设置", false, 2400)]
        public static void QuickAddFolder()
        {
            var path = AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!AssetDatabase.IsValidFolder(path)) return;

            var data = LoadOrCreateData();
            Undo.RecordObject(data, "Add Image Settings");
            data.units.Add(new ImageSettingUnit { unitName = Path.GetFileName(path), folderPath = path });
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var win = GetWindow<ImageBatchSettingsEditor>();
            win._data = data;
            win.Show();
        }

        [MenuItem("Assets/Ember/添加到图片批量设置", true)]
        public static bool QuickAddValidate() => Selection.activeObject && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(Selection.activeObject));

        // ======== Lifecycle ========

        protected override void OnEnable() { base.OnEnable(); _data = LoadOrCreateData(); }

        // ======== UI ========

        protected override void DrawContent()
        {
            if (!_data)
            {
                EmberOdinToolGUI.Message(L10n("Failed to load config.", "无法加载配置。"), MessageType.Error);
                return;
            }

            Action pending = null;
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;
                if (_data.units.Count == 0)
                    EmberOdinToolGUI.Message(L10n("Add a unit or import JSON to configure a folder.",
                        "添加单元或导入 JSON，为文件夹设置纹理导入参数。"));

                if (Event.current.type != EventType.Layout && Event.current.type != EventType.Repaint)
                    Undo.RecordObject(_data, "Edit Image Settings");
                EditorGUI.BeginChangeCheck();
                for (int i = 0; i < _data.units.Count; i++)
                    DrawUnit(_data.units[i], i, ref pending);
                if (EditorGUI.EndChangeCheck()) EditorUtility.SetDirty(_data);
            }

            // 完成列表绘制后再增删、移动或替换数据。
            pending?.Invoke();
            DrawBottomBar();
        }

        private void DrawUnit(ImageSettingUnit unit, int index, ref Action pending)
        {
            using var section = new EmberOdinToolGUI.Section(null, 90);
            bool narrow = position.width < 650;
            using (new EditorGUILayout.HorizontalScope())
            {
                var title = new GUIContent($"{index + 1}. {Truncate(unit.unitName, narrow ? 20 : 32)}", unit.unitName);
                unit.isEnabled = EditorGUILayout.Foldout(unit.isEnabled, title, true);
                if (!narrow) DrawFolderLink(unit);
                using (new EditorGUI.DisabledScope(index == 0))
                    if (GUILayout.Button(new GUIContent("▲", L10n("Move up", "上移")), GUILayout.Width(26)))
                        pending = () => MoveUnit(index, -1);
                using (new EditorGUI.DisabledScope(index == _data.units.Count - 1))
                    if (GUILayout.Button(new GUIContent("▼", L10n("Move down", "下移")), GUILayout.Width(26)))
                        pending = () => MoveUnit(index, 1);
                if (GUILayout.Button(L10n("Delete", "删除"), GUILayout.Width(58)) &&
                    EditorUtility.DisplayDialog(L10n("Confirm", "确认"), L10n($"Delete {unit.unitName}?", $"删除 {unit.unitName}？"),
                        L10n("Delete", "删除"), L10n("Cancel", "取消")))
                    pending = () =>
                    {
                        Undo.RecordObject(_data, "Delete Image Settings");
                        _data.units.RemoveAt(index);
                        EditorUtility.SetDirty(_data);
                    };
            }
            if (narrow) DrawFolderLink(unit);
            if (unit.isEnabled) DrawSettings(unit);
            GUILayout.Space(5);
            if (EmberOdinToolGUI.PrimaryButton(L10n("Apply to Folder", "应用到文件夹")))
                Apply(unit);
        }

        private void DrawFolderLink(ImageSettingUnit unit)
        {
            bool hasPath = !string.IsNullOrEmpty(unit.folderPath);
            using var disabled = new EditorGUI.DisabledScope(!hasPath);
            string caption = hasPath ? Truncate(unit.folderPath, 42) : L10n("No folder", "未选择文件夹");
            if (GUILayout.Button(new GUIContent(caption, unit.folderPath), EditorStyles.linkLabel,
                    GUILayout.MinWidth(0), GUILayout.ExpandWidth(true)))
                LocateFolder(unit.folderPath);
        }

        private void DrawSettings(ImageSettingUnit unit)
        {
            unit.unitName = EditorGUILayout.TextField(L10n("Name", "名称"), unit.unitName);

            EditorGUILayout.BeginHorizontal();
            unit.folderPath = EditorGUILayout.TextField(L10n("Path", "路径"), unit.folderPath);
            if (GUILayout.Button(L10n("Select", "选择"), GUILayout.Width(60)))
            {
                string p = EditorUtility.OpenFolderPanel(L10n("Select Folder", "选择文件夹"), "Assets", "");
                if (!string.IsNullOrEmpty(p)) unit.folderPath = SpriteImportUtility.ToAssetPath(p);
            }
            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(unit.folderPath) && !unit.folderPath.StartsWith("Assets"))
                EmberOdinToolGUI.Message(L10n("Path must be inside Assets.", "路径必须在 Assets 内。"), MessageType.Error);

            EmberOdinToolGUI.Title(L10n("Import Settings", "导入设置"));

            ToggleProp(L10n("Texture Type", "纹理类型"), ref unit.enableTextureType, () => unit.textureType = (TextureImporterType)EditorGUILayout.EnumPopup(unit.textureType));
            ToggleProp(L10n("Texture Shape", "纹理形状"), ref unit.enableTextureShape, () => unit.textureShape = DrawEnum(unit.textureShape));

            if (unit.textureType == TextureImporterType.Sprite)
            {
                ToggleProp(L10n("Sprite Mode", "精灵模式"), ref unit.enableSpriteImportMode, () => unit.spriteImportMode = (SpriteImportMode)EditorGUILayout.EnumPopup(unit.spriteImportMode));
                ToggleProp(L10n("Pixels Per Unit", "每单位像素数"), ref unit.enableSpritePixelsPerUnit, () => unit.spritePixelsPerUnit = EditorGUILayout.FloatField(unit.spritePixelsPerUnit));
                ToggleProp(L10n("Generate Physics Shape", "生成物理形状"), ref unit.enableGeneratePhysicsShape, () => unit.generatePhysicsShape = EditorGUILayout.Toggle(unit.generatePhysicsShape));
            }

            ToggleProp(L10n("Read/Write", "读写"), ref unit.enableIsReadable, () => unit.isReadable = EditorGUILayout.Toggle(unit.isReadable));
            ToggleProp(L10n("Alpha Source", "透明通道来源"), ref unit.enableAlphaSource, () => unit.alphaSource = (TextureImporterAlphaSource)EditorGUILayout.EnumPopup(unit.alphaSource));
            ToggleProp(L10n("Alpha Is Transparency", "透明通道表示透明度"), ref unit.enableAlphaIsTransparency, () => unit.alphaIsTransparency = EditorGUILayout.Toggle(unit.alphaIsTransparency));
            ToggleProp(L10n("Mip Maps", "多级渐远纹理"), ref unit.enableMipmapEnabled, () => unit.mipmapEnabled = EditorGUILayout.Toggle(unit.mipmapEnabled));
            ToggleProp(L10n("Wrap Mode", "环绕模式"), ref unit.enableWrapMode, () => unit.wrapMode = (TextureWrapMode)EditorGUILayout.EnumPopup(unit.wrapMode));
            ToggleProp(L10n("Filter Mode", "过滤模式"), ref unit.enableFilterMode, () => unit.filterMode = (FilterMode)EditorGUILayout.EnumPopup(unit.filterMode));
            ToggleProp(L10n("Aniso Level", "各向异性等级"), ref unit.enableAnisoLevel, () => unit.anisoLevel = EditorGUILayout.IntSlider(unit.anisoLevel, 0, 16));

            ToggleProp(L10n("Max Size", "最大尺寸"), ref unit.enableMaxTextureSize, () =>
            {
                unit.maxTextureSize = EditorGUILayout.IntPopup(unit.maxTextureSize, DesktopNames, DesktopSizes);
            });

            ToggleProp(L10n("Compression", "压缩"), ref unit.enableCompression, () => unit.textureCompression = (TextureImporterCompression)EditorGUILayout.EnumPopup(unit.textureCompression));

            EmberOdinToolGUI.Title(L10n("Platform Overrides", "平台覆写"));
            DrawPlatform("PC/Mac", ref unit.enableStandaloneSettings, ref unit.standaloneMaxSize,
                ref unit.standaloneFormat, ref unit.standaloneCompressionQuality, true);
            DrawPlatform("Android", ref unit.enableAndroidSettings, ref unit.androidMaxSize,
                ref unit.androidFormat, ref unit.androidCompressionQuality);
            DrawPlatform("iOS", ref unit.enableiOSSettings, ref unit.iOsMaxSize,
                ref unit.iOsFormat, ref unit.iOsCompressionQuality);
        }

        private void DrawPlatform(string platform, ref bool enabled, ref int size, ref TextureImporterFormat format,
            ref int quality, bool desktop = false)
        {
            using var section = new EmberOdinToolGUI.Section(null, 78);
            enabled = EditorGUILayout.ToggleLeft(platform, enabled, EditorStyles.boldLabel);
            using var disabled = new EditorGUI.DisabledScope(!enabled);
            bool wide = position.width >= 810;
            if (wide) EditorGUILayout.BeginHorizontal();
            size = EditorGUILayout.IntPopup(L10n("Max Size", "最大尺寸"), size,
                desktop ? DesktopNames : MobileNames, desktop ? DesktopSizes : MobileSizes);
            format = DrawEnum(format, L10n("Format", "格式"));
            quality = EditorGUILayout.IntSlider(L10n("Quality", "质量"), quality, 0, 100);
            if (wide) EditorGUILayout.EndHorizontal();
        }

        private T DrawEnum<T>(T value, string label = null) where T : struct, Enum
        {
            var rect = EditorGUILayout.GetControlRect(label != null);
            if (label != null) rect = EditorGUI.PrefixLabel(rect, new GUIContent(label));
            EditorGUI.BeginChangeCheck();
            var selected = EditorGUI.EnumPopup(rect, value);
            if (EditorGUI.EndChangeCheck()) return (T)selected;

            // 旧配置中的 0 可能不是枚举成员，仅在空白框上绘制提示，保留原始值和原生下拉菜单。
            if (Event.current.type == EventType.Repaint && !Enum.IsDefined(typeof(T), value))
            {
                rect.xMin += 3;
                rect.xMax -= 18;
                GUI.Label(rect, new GUIContent(L10n("Not set", "未指定"), value.ToString()), EditorStyles.miniLabel);
            }
            return value;
        }

        private void DrawBottomBar()
        {
            DrawSeparatorLine();

            using var row = new EditorGUILayout.HorizontalScope();
            if (EmberOdinToolGUI.PrimaryButton(L10n("+ Add Unit", "+ 添加单元")))
            {
                Undo.RecordObject(_data, "Add");
                _data.units.Add(new ImageSettingUnit());
                EditorUtility.SetDirty(_data);
            }

            if (GUILayout.Button(L10n("Export JSON", "导出 JSON"), GUILayout.Height(30)))
            {
                string p = EditorUtility.SaveFilePanel(L10n("Export", "导出"), "", "ImageSettings.json", "json");
                if (!string.IsNullOrEmpty(p)) File.WriteAllText(p, _data.ToJson());
            }
            if (GUILayout.Button(L10n("Import JSON", "导入 JSON"), GUILayout.Height(30)))
            {
                string p = EditorUtility.OpenFilePanel(L10n("Import", "导入"), "", "json");
                if (string.IsNullOrEmpty(p)) return;
                Undo.RecordObject(_data, "Import");
                _data.FromJson(File.ReadAllText(p));
                EditorUtility.SetDirty(_data);
            }
        }

        // ======== 核心逻辑 ========

        private static void ToggleProp(string label, ref bool toggle, Action draw)
        {
            EditorGUILayout.BeginHorizontal();
            toggle = EditorGUILayout.ToggleLeft(label, toggle, GUILayout.Width(180));
            EditorGUI.BeginDisabledGroup(!toggle);
            draw?.Invoke();
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
        }

        private static void Apply(ImageSettingUnit unit)
        {
            unit.folderPath = SpriteImportUtility.ToAssetPath(unit.folderPath);
            if (!unit.folderPath.StartsWith("Assets")) { EditorUtility.DisplayDialog("Error", "Path must be inside Assets.", "OK"); return; }

            var guids = AssetDatabase.FindAssets("t:Texture", new[] { unit.folderPath });
            if (guids.Length == 0) { EditorUtility.DisplayDialog("提示", "文件夹中无纹理。", "OK"); return; }

            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guids[i])) as TextureImporter;
                    if (!importer) continue;

                    if (unit.enableTextureType) importer.textureType = unit.textureType;
                    if (unit.enableTextureShape) importer.textureShape = unit.textureShape;
                    if (unit.enableSpriteImportMode) importer.spriteImportMode = unit.spriteImportMode;
                    if (unit.enableSpritePixelsPerUnit) importer.spritePixelsPerUnit = unit.spritePixelsPerUnit;
                    if (unit.enableIsReadable) importer.isReadable = unit.isReadable;
                    if (unit.enableAlphaSource) importer.alphaSource = unit.alphaSource;
                    if (unit.enableAlphaIsTransparency) importer.alphaIsTransparency = unit.alphaIsTransparency;
                    if (unit.enableMipmapEnabled) importer.mipmapEnabled = unit.mipmapEnabled;
                    if (unit.enableWrapMode) importer.wrapMode = unit.wrapMode;
                    if (unit.enableFilterMode) importer.filterMode = unit.filterMode;
                    if (unit.enableAnisoLevel) importer.anisoLevel = unit.anisoLevel;
                    if (unit.enableMaxTextureSize) importer.maxTextureSize = unit.maxTextureSize;
                    if (unit.enableCompression) importer.textureCompression = unit.textureCompression;

                    if (unit.enableGeneratePhysicsShape && unit.textureType == TextureImporterType.Sprite)
                    {
                        var s = new TextureImporterSettings(); importer.ReadTextureSettings(s);
                        s.spriteGenerateFallbackPhysicsShape = unit.generatePhysicsShape;
                        importer.SetTextureSettings(s);
                    }

                    void ApplyPlatform(string platform, bool enabled, int maxSize, TextureImporterFormat fmt, int quality)
                    {
                        if (!enabled) return;
                        var ps = importer.GetPlatformTextureSettings(platform);
                        ps.overridden = true; ps.maxTextureSize = maxSize; ps.format = fmt; ps.compressionQuality = quality;
                        importer.SetPlatformTextureSettings(ps);
                    }

                    ApplyPlatform("Standalone", unit.enableStandaloneSettings, unit.standaloneMaxSize, unit.standaloneFormat, unit.standaloneCompressionQuality);
                    ApplyPlatform("Android", unit.enableAndroidSettings, unit.androidMaxSize, unit.androidFormat, unit.androidCompressionQuality);
                    ApplyPlatform("iPhone", unit.enableiOSSettings, unit.iOsMaxSize, unit.iOsFormat, unit.iOsCompressionQuality);

                    EditorUtility.SetDirty(importer);
                }
            }
            finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(); }
            EditorUtility.DisplayDialog("完成", "处理完成。", "OK");
        }

        private void MoveUnit(int index, int dir)
        {
            Undo.RecordObject(_data, "Move");
            var unit = _data.units[index];
            _data.units.RemoveAt(index);
            _data.units.Insert(index + dir, unit);
            EditorUtility.SetDirty(_data);
        }

        private static void LocateFolder(string path) { var o = AssetDatabase.LoadAssetAtPath<DefaultAsset>(path); if (o) { Selection.activeObject = o; EditorGUIUtility.PingObject(o); } }
        private static string Truncate(string s, int max) => string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max / 2 - 2) + "..." + s.Substring(s.Length - max / 2 + 2);

        private static ImageSettingData LoadOrCreateData()
        {
            var data = AssetDatabase.LoadAssetAtPath<ImageSettingData>(DataPath);
            if (data) return data;

            // 历史遗留：asset 存在但脚本引用丢失（m_Script: fileID 0）时 LoadAssetAtPath 返回 null，
            // 直接 CreateAsset 会因路径已存在而报错——先删除坏资产再重建
            if (File.Exists(DataPath))
            {
                EmberDebug.LogWarning(TAG,
                    $"EmberImageBatchSettings.asset 脚本引用丢失，删除并重建: {DataPath}");
                AssetDatabase.DeleteAsset(DataPath);
            }

            data = CreateInstance<ImageSettingData>();
            var dir = Path.GetDirectoryName(DataPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            AssetDatabase.CreateAsset(data, DataPath);
            AssetDatabase.SaveAssets();
            return data;
        }
    }
}
#endif
