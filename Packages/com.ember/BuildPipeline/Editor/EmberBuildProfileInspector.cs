using System;
using UnityEditor;
using UnityEditor.Build.Profile;

namespace Ember.BuildPipeline.Editor
{
    /// <summary>只读检查 Unity 6 Profile 拓扑。设置 mutation 仍全部使用公开 API。</summary>
    internal static class EmberBuildProfileInspector
    {
        internal static UnityEngine.Object PlatformObject(BuildProfile profile)
        {
            using var serialized = new SerializedObject(profile);
            var property = serialized.FindProperty("m_PlatformBuildProfile");
            // 6000.5 stores platform settings as a managed reference; its data is part of the root Profile hash.
            return property != null && property.propertyType == SerializedPropertyType.ObjectReference ? property.objectReferenceValue : null;
        }

        internal static void ValidateSingleTarget(BuildProfile profile, BuildTarget target)
        {
            if (!profile) return;
            // Unity 6000.5 exposes no public target/isMultiTarget getter. Fail closed if its serialized contract changes.
            using var serialized = new SerializedObject(profile);
            var primary = serialized.FindProperty("m_BuildTarget");
            var additional = serialized.FindProperty("m_AdditionalPlatformBuildSettings");
            var subtarget = serialized.FindProperty("m_Subtarget");
            if (primary == null || additional == null || !additional.isArray || subtarget == null)
                throw new NotSupportedException("此 Unity Profile 的只读拓扑无法确认，拒绝构建；请核对 Unity 版本适配。");
            if (primary.intValue != (int)target || additional.arraySize != 0 ||
                (target == BuildTarget.StandaloneWindows64 && subtarget.intValue != (int)StandaloneBuildSubtarget.Player))
                throw new NotSupportedException("首版只支持活动单目标 Player Profile，拒绝多目标/Server/目标不匹配。");
        }

        internal static void ValidateCompression(BuildProfile profile, EmberBuildType type)
        {
            if (!profile) return; // global BuildPlayerOptions do not merge profile compression
            using var serialized = new SerializedObject(profile);
            var platform = serialized.FindProperty("m_PlatformBuildProfile");
            if (platform == null) throw new NotSupportedException("Profile 平台设置缺失。");
            SerializedObject referencedSettings = null;
            var compression = platform.FindPropertyRelative("m_CompressionType");
            if (platform.propertyType == SerializedPropertyType.ObjectReference && platform.objectReferenceValue)
            { referencedSettings = new SerializedObject(platform.objectReferenceValue); compression = referencedSettings.FindProperty("m_CompressionType"); }
            int expected = type == EmberBuildType.Dev ? 2 : 3; // Unity Compression.Lz4 / Lz4HC (6000.5)
            // Compression has no public setter in 6000.5; do not mutate internal Profile data.
            try
            {
                if (compression == null || (compression.intValue != 0 && compression.intValue != expected))
                    throw new NotSupportedException("请先在 Unity Profile 将 Compression 对齐为 " + (expected == 2 ? "Lz4" : "Lz4HC") + "（或 None）。6000.5 的压缩 API 不公开，本工具不会改私有字段；最终 options 仍会复核。");
            }
            finally { referencedSettings?.Dispose(); }
        }
    }
}
