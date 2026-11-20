using System;
using System.Collections.Generic;
using System.IO;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.FeatureGateSkillFixture.Editor
{
    /// <summary>任务隔离原始页面制作入口；只创建 UI 中心页面及原始控件，不做功能接入。</summary>
    public static class FeatureFixtureAuthoring
    {
        public const string PREFAB = "Assets/GameResource/Resources/UI/Module/FeatureGateSkillFixture/Prefabs/FeatureGateFixturePage.prefab";
        public const string EVIDENCE = ".utmp/ember-workflow/20261120-ui-feature-gate/evidence";
        private const string PAGE_DEFS = "Assets/Game/UI/GamePages.User.cs";

        private static void BackupRegistration()
        {
            Directory.CreateDirectory(EVIDENCE + "/fixture-baseline");
            foreach (string path in new[] { PAGE_DEFS, PAGE_DEFS + ".meta" })
                if (File.Exists(path) && !File.Exists(EVIDENCE + "/fixture-baseline/" + Path.GetFileName(path)))
                    File.Copy(path, EVIDENCE + "/fixture-baseline/" + Path.GetFileName(path));
        }
        private static void RestoreRegistration()
        {
            foreach (string path in new[] { PAGE_DEFS, PAGE_DEFS + ".meta" })
            {
                string backup = EVIDENCE + "/fixture-baseline/" + Path.GetFileName(path);
                if (File.Exists(backup)) File.Copy(backup, path, true);
            }
        }
        private static GameObject Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.anchoredPosition = position; rect.sizeDelta = size; return go;
        }
        private static void Label(string text, Transform parent, Vector2 position, Vector2 size)
        {
            var go = Rect("Label", parent, position, size); var label = go.AddComponent<TextMeshProUGUI>();
            label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/DefaultLightSans.asset");
            label.text = text; label.fontSize = 36; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
        }
        public static string PrepareRaw()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB)) throw new InvalidOperationException("Raw fixture already exists; do not overwrite a connected UI.");
            BackupRegistration();
            var result = EUICreationService.Create(new EUICreationRequest { ClassPath = "Module/FeatureGateSkillFixture", ClassName = "FeatureGateFixturePage",
                PrefabName = "FeatureGateFixturePage", PageName = "FeatureGateFixturePage", IsPage = true, UseMask = false, FadeInTime = 0, FadeOutTime = 0 });
            File.WriteAllText(EVIDENCE + "/raw-ui-create.json", JsonUtility.ToJson(result, true));
            if (!result.Success) throw new InvalidOperationException(result.Error);
            var root = PrefabUtility.LoadPrefabContents(PREFAB);
            try
            {
                var background = Rect("Background", root.transform, Vector2.zero, new Vector2(1600, 900)); background.AddComponent<Image>().color = new Color(0.05f, 0.08f, 0.13f);
                Label("Feature gate fixture", background.transform, new Vector2(0, 320), new Vector2(1000, 100));
                var entries = new List<EUIBindingEntrySnapshot>();
                foreach (string name in new[] { "PlayerInfo", "LockedInfo", "Plain" })
                {
                    float y = name == "PlayerInfo" ? 160 : name == "LockedInfo" ? 0 : -160;
                    var go = Rect("m_" + name, root.transform, new Vector2(0, y), new Vector2(900, 110));
                    go.AddComponent<Image>().color = name == "PlayerInfo" ? new Color(0.1f, 0.6f, 0.45f) : new Color(0.15f, 0.3f, 0.55f);
                    if (name == "LockedInfo") go.AddComponent<EUIButtonEx>(); else go.AddComponent<Button>();
                    go.AddComponent<CanvasGroup>(); Label(name, go.transform, Vector2.zero, new Vector2(850, 95));
                    entries.Add(new EUIBindingEntrySnapshot { Name = name, GameObjectPath = "m_" + name, WidgetType = EUIBinding.WidgetTypes.Button });
                }
                var reason = Rect("m_Reason", root.transform, new Vector2(0, -300), new Vector2(1400, 100));
                var text = reason.AddComponent<TextMeshProUGUI>(); text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/DefaultLightSans.asset");
                text.text = "Raw UI: no feature binding"; text.fontSize = 32; text.alignment = TextAlignmentOptions.Center;
                entries.Add(new EUIBindingEntrySnapshot { Name = "Reason", GameObjectPath = "m_Reason", WidgetType = EUIBinding.WidgetTypes.Text });
                var icon = Rect("m_Lock", root.transform, new Vector2(550, 0), new Vector2(64, 64)); icon.AddComponent<Image>().color = Color.yellow;
                entries.Add(new EUIBindingEntrySnapshot { Name = "Lock", GameObjectPath = "m_Lock", WidgetType = EUIBinding.WidgetTypes.Image });
                EUIBindingEditorUtility.SetBindings(root.GetComponent<EUIBinding>(), entries);
                PrefabUtility.SaveAsPrefabAsset(root, PREFAB);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            var binding = AssetDatabase.LoadAssetAtPath<GameObject>(PREFAB).GetComponent<EUIBinding>();
            if (!EUIBindingCodeGenUtility.TryRegenerateCode(binding, out string error)) throw new InvalidOperationException(error);
            File.Copy(PAGE_DEFS, EVIDENCE + "/raw-generated-page-registration.cs", true);
            RestoreRegistration();
            return AssetDatabase.AssetPathToGUID(PREFAB);
        }
    }
}
