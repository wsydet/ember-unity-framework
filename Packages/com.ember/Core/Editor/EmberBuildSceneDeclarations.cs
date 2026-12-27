using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    [FilePath("ProjectSettings/EmberBuildScenes.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class EmberBuildSceneDeclarations : ScriptableSingleton<EmberBuildSceneDeclarations>
    {
        // 旧版与 Registry 共用脚本，Unity 保存了无脚本引用的旧类型名。
        // 在基类创建空单例前读取旧文件。已加载的登记（含未保存修改）始终优先。
        private static EmberBuildSceneDeclarations current;
        public new static EmberBuildSceneDeclarations instance
        {
            get
            {
                if (current) return current;
                if (Resources.FindObjectsOfTypeAll<EmberBuildSceneDeclarations>().Length == 0)
                    LoadLegacyRegistration();
                return current = ScriptableSingleton<EmberBuildSceneDeclarations>.instance;
            }
        }

        internal static string UpgradeLegacyHeader(string yaml)
        {
            const string oldType = "  m_EditorClassIdentifier: Ember.Core.Editor:Ember.Core.Editor:EmberBuildSceneDeclarations";
            const string oldScript = "  m_Script: {fileID: 0}";
            const string script = "  m_Script: {fileID: 11500000, guid: bdd84f3144bd423d8d49828bf17f399e, type: 3}";
            const string type = "  m_EditorClassIdentifier: Ember.Core.Editor::Ember.Core.Editor.EmberBuildSceneDeclarations";
            var eol = yaml.Contains("\r\n") ? "\r\n" : "\n";
            if (!yaml.StartsWith("%YAML", StringComparison.Ordinal) ||
                !yaml.Contains(eol + oldScript + eol) || !yaml.Contains(eol + oldType + eol)) return null;
            return yaml.Replace(eol + oldScript + eol, eol + script + eol)
                .Replace(eol + oldType + eol, eol + type + eol);
        }

        private static void LoadLegacyRegistration()
        {
            var path = GetFilePath();
            if (!File.Exists(path)) return;
            var yaml = UpgradeLegacyHeader(File.ReadAllText(path));
            if (yaml == null) return;
            // 只在临时文件中补脚本引用，字段仍交给 Unity 反序列化。原件留到正常保存时更新。
            var temp = Path.Combine("Temp", "EmberSceneRegistration-" + Guid.NewGuid().ToString("N") + ".asset");
            try
            {
                File.WriteAllText(temp, yaml);
                var loaded = UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(temp);
                if (loaded.Length != 1 || !(loaded[0] is EmberBuildSceneDeclarations))
                    throw new InvalidDataException("旧场景登记无法恢复，请检查 " + path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        [Serializable] internal sealed class Entry { public string owner, guid, lastPath; public bool enabled; }
        [SerializeField] internal List<Entry> entries = new();
        public string modeProject, modeStartup, modeConfig, modeTemplate;
        public string enrollmentBefore, enrollmentRows;
        [Serializable] internal sealed class Origin { public string guid; public bool enabled; public int index; }
        [SerializeField] internal List<Origin> origins = new();
        public string overrideGuid, lastPath, managed;
        public int mode, oldIndex;
        public bool oldEnabled;
        public List<string> retired = new();
        internal void Persist() => Save(true);
    }
}
