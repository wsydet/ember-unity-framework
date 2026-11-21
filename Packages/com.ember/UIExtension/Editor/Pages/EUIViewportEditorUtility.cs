using System;
using Ember.UI;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Ember.UIExtension.Editor
{
    /// <summary>UI 中心的视口组件/槽位制作入口。只编辑传入的 Prefab Contents，不保存模板。</summary>
    public static class EUIViewportEditorUtility
    {
        [Serializable]
        public sealed class MigrationReceipt
        {
            public string Path, Guid, Kind, BindingBefore, BindingAfter;
            public bool Generated;
            public string Error;
        }

        /// <summary>先全部预检，再按显式 Assets 路径原位升级；不接触模板快照。</summary>
        public static List<MigrationReceipt> Migrate(string[] approvedPaths)
        {
            foreach (var path in approvedPaths)
            {
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".prefab", StringComparison.Ordinal))
                    throw new ArgumentException("Migration requires explicit Assets Prefab paths.");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) throw new ArgumentException("Missing Prefab: " + path);
                var binding = prefab.GetComponent<EUIBinding>();
                if (binding && EUIBindingEditorUtility.ValidateBinding(binding).HasError)
                    throw new InvalidOperationException("Binding preflight failed: " + path);
            }
            var receipts = new List<MigrationReceipt>();
            foreach (var path in approvedPaths)
            {
                var receipt = new MigrationReceipt { Path = path, Guid = AssetDatabase.AssetPathToGUID(path) };
                receipts.Add(receipt);
                GameObject root = null;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(path);
                    var binding = root.GetComponent<EUIBinding>();
                    receipt.Kind = binding ? binding.IsPage ? "Page contract" : "Item hosted" : "SafeArea structure";
                    receipt.BindingBefore = binding ? JsonUtility.ToJson(EUIBindingEditorUtility.GetBindingSnapshot(binding)) : "";
                    if (binding && !binding.IsPage) continue;
                    if (!binding)
                    {
                        var safe = root.GetComponent<EUISafeArea>(); if (safe) safe.ConfigureViewport(0); else continue;
                    }
                    else
                    {
                        var transforms = root.GetComponentsInChildren<RectTransform>(true);
                        var layout = new List<string>();
                        foreach (var rect in transforms) layout.Add(EditorJsonUtility.ToJson(rect));
                        var surface = root.GetComponent<EUIViewportSurface>();
                        var settings = surface ? surface.Settings : new EUIViewportSettings { Schema = 1 };
                        settings.Schema = 1;
                        Apply(root, settings, binding.ClassName != "EUISceneUIPage");
                        for (int i = 0; i < transforms.Length; i++) EditorJsonUtility.FromJsonOverwrite(layout[i], transforms[i]);
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                catch (Exception error) { receipt.Error = error.ToString(); throw; }
                finally { if (root) PrefabUtility.UnloadPrefabContents(root); }
                var saved = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>();
                if (saved)
                {
                    if (!saved.NoCodeGeneration)
                    {
                        if (!EUIBindingCodeGenUtility.TryRegenerateCode(saved, out var error)) throw new InvalidOperationException(path + ": " + error);
                        receipt.Generated = true;
                    }
                    receipt.BindingAfter = JsonUtility.ToJson(EUIBindingEditorUtility.GetBindingSnapshot(saved));
                }
            }
            return receipts;
        }

        public static EUIViewportSurface Apply(GameObject root, EUIViewportSettings settings, bool adaptSafeArea = true)
        {
            if (!root || !root.GetComponent<EUIBinding>() || !root.GetComponent<EUIBinding>().IsPage)
                throw new ArgumentException("Viewport requires an EUI Page root.");
            var surface = root.GetComponent<EUIViewportSurface>();
            if (!surface) surface = root.AddComponent<EUIViewportSurface>();
            var viewport = Child<RectTransform>(root.transform, "Viewport");
            viewport.SetAsFirstSibling();
            var opaque = Child<Image>(viewport, "OpaqueGuarantee");
            var full = Child<EUIViewportFillGraphic>(viewport, "FullscreenFill");
            var device = Child<EUIViewportFillGraphic>(viewport, "DeviceOutsideFill");
            var aspect = Child<EUIViewportFillGraphic>(viewport, "AspectOutsideFill");
            if (!adaptSafeArea) settings.PreserveContentGeometry = true;
            surface.Configure(settings, viewport, opaque, full, device, aspect);
            if (adaptSafeArea)
            {
                var safe = root.GetComponentInChildren<EUISafeArea>(true);
                if (safe) { safe.ConfigureViewport(settings.DesignAspect); PrefabUtility.RecordPrefabInstancePropertyModifications(safe); }
            }
            foreach (var graphic in viewport.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(surface);
            return surface;
        }

        private static T Child<T>(Transform parent, string name) where T : Component
        {
            var transform = parent.Find(name);
            if (!transform)
            {
                var child = new GameObject(name, typeof(RectTransform)); child.layer = parent.gameObject.layer;
                child.transform.SetParent(parent, false); transform = child.transform;
                var rect = (RectTransform)transform; rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            var component = transform.GetComponent<T>();
            return component ? component : transform.gameObject.AddComponent<T>();
        }
    }
}
