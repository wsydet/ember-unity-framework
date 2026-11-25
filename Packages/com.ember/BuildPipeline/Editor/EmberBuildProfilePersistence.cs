using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Ember.Basic.LitJson;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditorInternal;
using UnityEngine;

namespace Ember.BuildPipeline.Editor
{
    /// <summary>识别原值/应用值的合法组合；完整保护其他序列化数据，局部保存 Profile，不调用 SaveAssets。</summary>
    internal static class EmberBuildProfilePersistence
    {
        #region 内部参数
        private sealed class View
        {
            internal string invariant, rawInvariant;
            internal bool hasOverride, hasDefines, original = true;
            internal PlayerSettings player;
        }

        private static readonly Dictionary<string, string> PlatformFields = new()
        {
            { "development", "m_Development" }, { "debugging", "m_AllowDebugging" },
            { "profiler", "m_ConnectProfiler" }, { "deep", "m_BuildWithDeepProfilingSupport" },
            { "waitDebugger", "m_WaitForManagedDebugger" }
        };
        #endregion

        #region 内部方法
        private static JsonData Body(UnityEngine.Object value, string root)
        {
            var json = JsonMapper.ToObject(EditorJsonUtility.ToJson(value));
            if (json == null || !json.IsObject || !json.ContainsKey(root) || !json[root].IsObject)
                throw new NotSupportedException("Unity 序列化结构不支持安全 Profile 恢复：" + root);
            return json[root];
        }

        private static string Scalar(JsonData value)
        {
            if (value == null) return null;
            if (value.IsBoolean) return ((bool)value).ToString();
            if (value.IsInt) return ((int)value).ToString(CultureInfo.InvariantCulture);
            if (value.IsString) return (string)value;
            throw new NotSupportedException("临时字段序列化类型已变化。");
        }

        private static void Own(JsonData container, string key, EmberBuildField field, View view)
        {
            if (container == null || !container.IsObject || !container.ContainsKey(key))
                throw new NotSupportedException("Unity 临时字段映射缺失：" + key);
            string current = Scalar(container[key]);
            if (current != field.original && current != field.applied)
                throw new InvalidOperationException("Profile/磁盘第三值冲突，保留现场：" + field.name);
            view.original &= current == field.original;
            ((IDictionary)container).Remove(key);
        }

        private static void Canonical(JsonData data, StringBuilder text)
        {
            if (data == null) { text.Append("null"); return; }
            if (data.IsObject)
            {
                // EditorJsonUtility encodes references as instanceID; use persistent identities across Editor restarts.
                if (data.Count == 1 && data.ContainsKey("instanceID") && data["instanceID"].IsInt)
                {
                    int id = (int)data["instanceID"];
                    if (id == 0) { text.Append("null"); return; }
#pragma warning disable CS0618 // 6000.5 EditorJsonUtility still emits the legacy instanceID representation.
                    var reference = EditorUtility.EntityIdToObject(id);
#pragma warning restore CS0618
                    if (!reference || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(reference, out string guid, out long localId))
                        throw new NotSupportedException("Profile 含无法稳定标识的临时对象引用，拒绝自动持久恢复。");
                    text.Append(new JsonData(guid + ":" + localId).ToJson()); return;
                }
                text.Append('{');
                foreach (string key in data.Keys.OrderBy(k => k, StringComparer.Ordinal))
                { text.Append(new JsonData(key).ToJson()).Append(':'); Canonical(data[key], text); text.Append(','); }
                text.Append('}');
            }
            else if (data.IsArray)
            {
                text.Append('['); foreach (JsonData item in data) { Canonical(item, text); text.Append(','); } text.Append(']');
            }
            else text.Append(data.ToJson());
        }

        private static View Capture(BuildProfile profile, EmberBuildJournal journal)
        {
            var root = Body(profile, "MonoBehaviour");
            if (!root.ContainsKey("m_PlayerSettingsYaml") || !root["m_PlayerSettingsYaml"].IsObject ||
                !root["m_PlayerSettingsYaml"].ContainsKey("m_Settings") || !root["m_PlayerSettingsYaml"]["m_Settings"].IsArray ||
                !root.ContainsKey("m_PlatformBuildProfile")) throw new NotSupportedException("Profile 结构已变化，拒绝自动恢复。");
            var view = new View { hasOverride = root["m_PlayerSettingsYaml"]["m_Settings"].Count != 0 };
            if (!root.ContainsKey("m_ScriptingDefines") || !root["m_ScriptingDefines"].IsArray ||
                !root.ContainsKey("m_HasScriptingDefines") || !root["m_HasScriptingDefines"].IsBoolean)
                throw new NotSupportedException("Profile 宏结构已变化，拒绝自动恢复。");
            view.hasDefines = root["m_ScriptingDefines"].Count != 0;
            // Unity 6000.5 ValidateDataConsistency derives true on load for any nonempty array.
            // Keep the complete array and the empty-array flag protected; normalize only this proven cache case.
            if (view.hasDefines) root["m_HasScriptingDefines"] = true;
            var platform = root["m_PlatformBuildProfile"];
            if (platform.IsObject && platform.ContainsKey("rid"))
            {
                string rid = platform["rid"].ToJson();
                if (!root.ContainsKey("references") || !root["references"].ContainsKey("RefIds"))
                    throw new NotSupportedException("Profile managed-reference 表缺失。");
                platform = root["references"]["RefIds"].Cast<JsonData>().Single(entry => entry["rid"].ToJson() == rid)["data"];
            }
            JsonData player = null;
            if (view.hasOverride)
            {
                view.player = profile.GetComponent<PlayerSettings>();
                if (!view.player) throw new InvalidOperationException("Profile PlayerSettings 覆盖对象未加载。");
                player = Body(view.player, "PlayerSettings");
                // YAML is Unity's persistence cache. Its entire semantic payload is guarded via the real PlayerSettings object below.
                ((IDictionary)root).Remove("m_PlayerSettingsYaml");
            }
            foreach (var field in journal.fields)
            {
                if (PlatformFields.TryGetValue(field.name, out string key)) Own(platform, key, field, view);
                else if (field.name == "bundleVersion" && player != null) Own(player, "bundleVersion", field, view);
                else if (field.name == "androidCode" && player != null) Own(player, "AndroidBundleVersionCode", field, view);
                else if (field.name == "appBundle" && platform.ContainsKey("m_BuildAppBundle"))
                    Own(platform, "m_BuildAppBundle", field, view);
            }
            var canonical = new StringBuilder(); canonical.Append(view.hasOverride ? "override:" : "global:");
            Canonical(root, canonical); Canonical(player, canonical);
            view.invariant = EmberBuildStateStore.HashText(canonical.ToString());
            return view;
        }

        private static View Disk(EmberBuildJournal journal, out string fingerprint)
        {
            fingerprint = EmberBuildStateStore.Fingerprint(journal.profilePath);
            if (fingerprint == "missing") throw new IOException("Profile 文件已丢失：" + journal.profilePath);
            UnityEngine.Object[] objects = null;
            try
            {
                // Read a detached serialized copy. No import, active-profile change or overwrite of the live instance.
                objects = InternalEditorUtility.LoadSerializedFileAndForget(journal.profilePath);
                var profile = objects.OfType<BuildProfile>().Single();
                var view = Capture(profile, journal);
                // Decode strictly and retain the BOM marker: invalid bytes or an external encoding change must not be erased.
                string raw = new UTF8Encoding(false, true).GetString(File.ReadAllBytes(journal.profilePath));
                if (view.hasDefines)
                {
                    const string pattern = @"(?m)^([ \t]*m_HasScriptingDefines:[ \t]*)[01]([ \t]*\r?)$";
                    if (Regex.Matches(raw, pattern).Count != 1) throw new NotSupportedException("Profile 宏派生标记布局不支持。");
                    raw = Regex.Replace(raw, pattern, m => m.Groups[1].Value + "<derived>" + m.Groups[2].Value);
                }
                foreach (var field in journal.fields)
                {
                    if (PlatformFields.TryGetValue(field.name, out string property) || field.name == "appBundle")
                    {
                        property ??= "m_BuildAppBundle";
                        string pattern = @"(?m)^([ \t]*" + Regex.Escape(property) + @":[ \t]*)[01]([ \t]*\r?)$";
                        int count = Regex.Matches(raw, pattern).Count;
                        if (count != 1 && !(count == 0 && field.name == "appBundle")) throw new NotSupportedException("Profile YAML 临时字段布局不支持：" + property);
                        raw = Regex.Replace(raw, pattern, m => m.Groups[1].Value + "<owned>" + m.Groups[2].Value);
                    }
                    else if (view.hasOverride && (field.name == "bundleVersion" || field.name == "androidCode"))
                    {
                        string playerProperty = field.name == "bundleVersion" ? "bundleVersion" : "AndroidBundleVersionCode";
                        string pattern = @"(?m)^([ \t]*- line: '\|[ \t]+" + playerProperty + @":[ \t]*)[^\r\n]*('\r?)$";
                        if (Regex.Matches(raw, pattern).Count != 1) throw new NotSupportedException("PlayerSettings YAML 临时字段布局不支持：" + playerProperty);
                        raw = Regex.Replace(raw, pattern, m => m.Groups[1].Value + "<owned>" + m.Groups[2].Value);
                    }
                }
                view.rawInvariant = EmberBuildStateStore.HashText(raw);
                if (EmberBuildStateStore.Fingerprint(journal.profilePath) != fingerprint) throw new IOException("读取 Profile 时磁盘变化。");
                return view;
            }
            finally
            {
                if (objects != null) foreach (var value in objects)
                    if (value && !EditorUtility.IsPersistent(value)) UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static View Require(View view, EmberBuildJournal journal)
        {
            if (view.hasOverride != journal.profileHasPlayerOverride || view.invariant != journal.profileInvariantHash ||
                (view.rawInvariant != null && view.rawInvariant != journal.profileRawInvariantHash))
                throw new InvalidOperationException("Profile/PlayerSettings 含额外内容变化，保留内存和磁盘现场，不覆盖用户修改。");
            return view;
        }
        #endregion

        #region 外部方法
        internal static void Snapshot(BuildProfile profile, EmberBuildJournal journal)
        {
            var memory = Capture(profile, journal);
            var disk = Disk(journal, out string fingerprint);
            if (!memory.original || !disk.original || memory.hasOverride != disk.hasOverride || memory.invariant != disk.invariant)
                throw new InvalidOperationException("Profile 或其 PlayerSettings 有未保存内容；请先显式保存再构建。");
            journal.profilePersistenceVersion = 1; journal.profileInvariantHash = memory.invariant;
            journal.profileRawInvariantHash = disk.rawInvariant;
            journal.profileHasPlayerOverride = memory.hasOverride; journal.profileFileFingerprint = fingerprint;
            journal.profileWasDirty = EditorUtility.IsDirty(profile);
            journal.profilePlayerWasDirty = memory.player && EditorUtility.IsDirty(memory.player);
        }

        internal static void Validate(EmberBuildJournal journal)
        {
            if (string.IsNullOrEmpty(journal.profilePath)) return;
            if (journal.profilePersistenceVersion != 1 || string.IsNullOrEmpty(journal.profileInvariantHash))
                throw new NotSupportedException("旧 journal 缺少安全的 Profile 持久恢复基线，保留现场供人工复核。");
            Require(Capture(BuildProfile.GetActiveBuildProfile(), journal), journal);
            Require(Disk(journal, out _), journal);
        }

        internal static void Finish(EmberBuildJournal journal, Action persistJournal)
        {
            if (string.IsNullOrEmpty(journal.profilePath)) return;
            var profile = BuildProfile.GetActiveBuildProfile();
            var memory = Require(Capture(profile, journal), journal);
            var disk = Require(Disk(journal, out string expectedFile), journal);
            if (!memory.original) throw new InvalidOperationException("Profile 临时字段尚未完整恢复。");
            if (!disk.original)
            {
                journal.phase = "PersistRestoration"; persistJournal();
                // Durable invariant + per-field original/applied pairs also recognize an interrupted SaveAssetIfDirty.
                if (EmberBuildStateStore.Fingerprint(journal.profilePath) != expectedFile) throw new IOException("保存恢复值前 Profile 磁盘变化。");
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile); // includes this Profile's PlayerSettings YAML; never global SaveAssets
                disk = Require(Disk(journal, out _), journal);
                if (!disk.original) throw new IOException("Profile/PlayerSettings 原值未完整持久化。");
            }
            memory = Require(Capture(profile, journal), journal);
            if (!memory.original) throw new InvalidOperationException("保存期间 Profile 内存变化。");
            if (memory.player)
            {
                if (journal.profilePlayerWasDirty) EditorUtility.SetDirty(memory.player); else EditorUtility.ClearDirty(memory.player);
            }
            if (journal.profileWasDirty) EditorUtility.SetDirty(profile); else EditorUtility.ClearDirty(profile);
        }
        #endregion
    }
}
