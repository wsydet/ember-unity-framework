// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Ember.Resource.Editor
{
    public enum EmberArtCategory { Atlas, StaticTexture, DynamicTexture }

    [Serializable]
    public sealed class EmberArtFolder
    {
        public string path;
        public string guid;
        public string Resolve() => string.IsNullOrEmpty(guid) ? path : AssetDatabase.GUIDToAssetPath(guid);
    }

    [Serializable]
    public sealed class EmberAtlasGroup
    {
        public string owner;
        public string group;
        public string lifetime;
        public EmberArtFolder folder = new EmberArtFolder();
        public string atlasPath;
        public int sourceSizeWarning = 512;
        public bool allowOversize;
        public EmberArtDelivery delivery;
    }

    /// <summary>显式创建的项目规则；读取、预览和导入回调不会创建配置。</summary>
    public sealed class EmberArtResourceRules : ScriptableObject
    {
        #region 编辑器面板参数
        public int schemaVersion = 1;
        public EmberArtFolder outputRoot = new EmberArtFolder { path = EmberArtRules.DEFAULT_UI_ROOT };
        public EmberArtFolder sampleRoot = new EmberArtFolder { path = "Assets/GameResource/Samples" };
        public List<EmberArtFolder> scanRoots = new List<EmberArtFolder>();
        public List<EmberAtlasGroup> atlasGroups = new List<EmberAtlasGroup>();
        public int newAtlasMaxSize = 2048;
        public int newTextureMaxSize = 2048;
        #endregion
    }

    [Serializable]
    public sealed class EmberArtIssue
    {
        public string code;
        public string path;
        public string message;
        public bool blocking;
        public EmberArtIssue(string code, string path, string message, bool blocking = true)
        { this.code = code; this.path = path; this.message = message; this.blocking = blocking; }
    }

    [Serializable]
    public sealed class EmberArtSnapshot
    {
        public string outputRoot;
        public string[] scanRoots;
        public string fingerprint;
        public bool legacy;
        public List<EmberArtIssue> issues = new List<EmberArtIssue>();
        public bool IsComplete => !issues.Any(i => i.blocking);
    }

    /// <summary>UI 制作、表图片和图集共用的目录与 Resources 地址规则。</summary>
    public static class EmberArtRules
    {
        #region 内部参数
        public const string DEFAULT_UI_ROOT = "Assets/GameResource/Resources/UI";
        public const string CONFIG_PATH = "Assets/Ember/Editor/SOs/EmberArtResourceRules.asset";
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static EmberArtSnapshot ReadSnapshot(string legacyRoot = null)
        {
            var config = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(CONFIG_PATH);
            var result = new EmberArtSnapshot { legacy = !config };
            string oldRoot = string.IsNullOrWhiteSpace(legacyRoot) ? DEFAULT_UI_ROOT : Normalize(legacyRoot);
            result.outputRoot = config ? Normalize(config.outputRoot?.Resolve()) : oldRoot;
            result.scanRoots = config ? (config.scanRoots ?? new List<EmberArtFolder>()).Select(r => Normalize(r?.Resolve())).ToArray() : new[] { oldRoot };
            if (config && config.schemaVersion != 1) result.issues.Add(new EmberArtIssue("SCHEMA_UNSUPPORTED", CONFIG_PATH, "Expected schema 1."));
            if (config && legacyRoot != null && oldRoot != result.outputRoot)
                result.issues.Add(new EmberArtIssue("LEGACY_ROOT_CONFLICT", CONFIG_PATH, oldRoot + " != " + result.outputRoot));
            foreach (string path in result.scanRoots.Append(result.outputRoot).Distinct())
                if (!IsAssetsPath(path) || !AssetDatabase.IsValidFolder(path))
                    result.issues.Add(new EmberArtIssue("ROOT_INVALID", path, "Missing folder or unresolved GUID."));
            if (result.scanRoots.Length == 0 || !result.scanRoots.Contains(result.outputRoot))
                result.issues.Add(new EmberArtIssue("SCAN_INCOMPLETE", CONFIG_PATH, "Output root must be an explicit scan root."));
            for (int i = 0; i < result.scanRoots.Length; ++i)
                for (int j = i + 1; j < result.scanRoots.Length; ++j)
                    if (Contains(result.scanRoots[i], result.scanRoots[j]) || Contains(result.scanRoots[j], result.scanRoots[i]))
                        result.issues.Add(new EmberArtIssue("OWNER_CONFLICT", result.scanRoots[i], "Scan roots overlap."));
            result.fingerprint = HashText(JsonUtility.ToJson(result) + FileHash(CONFIG_PATH) + FileHash(CONFIG_PATH + ".meta") +
                FileHash("Assets/Editor/EmberEditingTemplate.json") + FileHash("Assets/Editor/EmberDeployedTemplates.json"));
            return result;
        }

        public static string ResolveUIRoot(string legacyRoot = null)
        {
            var snapshot = ReadSnapshot(legacyRoot);
            if (!snapshot.IsComplete) throw new InvalidOperationException(string.Join("; ", snapshot.issues.Select(i => i.code + ": " + i.path)));
            return snapshot.outputRoot;
        }

        public static string ResolveOutput(string module, EmberArtCategory category, string group, string fileName, string legacyRoot = null)
        {
            foreach (string segment in new[] { module, group, fileName }.Where(s => !string.IsNullOrEmpty(s))) ValidateSegment(segment);
            return ResolveUIRoot(legacyRoot) + (string.IsNullOrEmpty(module) ? "/Common/" : "/Module/" + module + "/") + category +
                (string.IsNullOrEmpty(group) ? "" : "/" + group) + "/" + fileName;
        }

        public static string ResolvePrefabOutput(EmberArtDelivery delivery, string owner, string module, string group, string name, string runtimeCategory, string legacyRoot = null)
        {
            ValidateSegment(name);
            if (delivery == EmberArtDelivery.Runtime || delivery == EmberArtDelivery.Library)
                return ResolveUIRoot(legacyRoot) + "/" + runtimeCategory + "/Prefabs/" + name + ".prefab";
            if (delivery != EmberArtDelivery.Sample) throw new InvalidOperationException("UI_DELIVERY_UNSUPPORTED");
            ValidateSegment(owner); ValidateSegment(module); ValidateSegment(group);
            string root = ResolveSampleRoot();
            // Resolve the legacy root too, so a Sample operation cannot conceal a conflicting active rules source.
            ResolveUIRoot(legacyRoot);
            return root + "/" + module + "/" + group + "/Prefabs/" + name + ".prefab";
        }

        public static string ResolveSampleRoot()
        {
            var config = AssetDatabase.LoadAssetAtPath<EmberArtResourceRules>(CONFIG_PATH);
            string root = config ? Normalize(config.sampleRoot?.Resolve()) : "Assets/GameResource/Samples";
            if (!IsAssetsPath(root) || root.Split('/').Any(s => string.Equals(s, "Resources", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Editor", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("SAMPLE_ROOT_INVALID");
            return root;
        }

        public static bool IsUIPath(string path, string extension = null)
        {
            var snapshot = ReadSnapshot();
            return snapshot.IsComplete && snapshot.scanRoots.Any(r => Contains(r, path)) &&
                (extension == null || path.EndsWith(extension, StringComparison.Ordinal));
        }

        public static EmberArtCategory Category(string path)
        {
            foreach (EmberArtCategory category in Enum.GetValues(typeof(EmberArtCategory)))
                if (Normalize(path).Contains("/" + category + "/")) return category;
            throw new InvalidOperationException("CATEGORY_MISMATCH: " + path);
        }

        public static string ResourcesAddress(string path)
        {
            path = Normalize(path);
            int index = path.LastIndexOf("/Resources/", StringComparison.Ordinal);
            if (index < 0) return null;
            path = path.Substring(index + 11);
            return Path.ChangeExtension(path, null).Replace('\\', '/');
        }

        public static bool IsAssetsPath(string path) => !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
            !path.Split('/').Any(s => s == ".." || s == "." || s.Length == 0) && !path.Contains('\\') && !path.Contains(':');
        public static bool Contains(string folder, string path) => !string.IsNullOrEmpty(folder) &&
            (path == folder || (path ?? "").StartsWith(folder.TrimEnd('/') + "/", StringComparison.Ordinal));
        public static string Normalize(string path) => (path ?? "").Trim().Replace('\\', '/').TrimEnd('/');
        public static void ValidateSegment(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value == "." || value == ".." || value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || value.Contains('/') || value.Contains('\\'))
                throw new ArgumentException("Invalid path segment: " + value);
        }
        public static string FileHash(string path) => File.Exists(path) ? HashBytes(File.ReadAllBytes(path)) : "missing";
        public static string HashText(string text) => HashBytes(Encoding.UTF8.GetBytes(text));
        public static string HashBytes(byte[] bytes)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        #endregion
    }
}
