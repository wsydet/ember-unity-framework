using System;
using System.Collections.Generic;
using System.IO;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.RedDotFixture.Editor
{
    /// <summary>显式一次性制作入口，不注册常驻菜单/域重载自动执行器；通过正式 UI 中心 API。</summary>
    public static class RedDotFixtureAuthoring
    {
        public const string PAGE = "Assets/GameResource/Resources/UI/Module/RedDotFixture/Prefabs/RedDotFixturePage.prefab";
        public const string ITEM = "Assets/GameResource/Resources/UI/Module/RedDotFixture/Prefabs/RedDotFixtureRowItem.prefab";
        public const string EVIDENCE = ".utmp/ember-workflow/20261120-ui-red-dot/evidence/implementation";
        private const string PAGE_DEFS = "Assets/Game/UI/GamePages.User.cs";
        private static GameObject Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform; rect.anchoredPosition = position; rect.sizeDelta = size; return go;
        }
        private static TMP_Text Label(string name, string text, Transform parent, Vector2 position, Vector2 size, float fontSize = 30)
        {
            var go = Rect(name, parent, position, size); var label = go.AddComponent<TextMeshProUGUI>();
            label.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/GameResource/Resources/UI/Common/Fonts/DefaultLight/DefaultLightSans.asset");
            label.text = text; label.fontSize = fontSize; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false; return label;
        }
        private static void Bind(List<EUIBindingEntrySnapshot> entries, string name, string path, EUIBinding.WidgetTypes type, string extension = null)
        { entries.Add(new EUIBindingEntrySnapshot { Name = name, GameObjectPath = path, WidgetType = type, ClassName = extension }); }
        private static void Badge(string name, Transform parent, Vector2 position, List<EUIBindingEntrySnapshot> entries)
        {
            var root = Rect("m_" + name, parent, position, new(150, 70)); root.AddComponent<Image>().color = new(0.8f, 0.12f, 0.22f);
            var dot = Rect("Dot", root.transform, Vector2.zero, new(28, 28)); dot.AddComponent<Image>().color = Color.white;
            Label("Number", "", root.transform, Vector2.zero, new(140, 65), 34);
            Label("Text", "", root.transform, Vector2.zero, new(140, 65), 30);
            var special = Label("Special", "!", root.transform, Vector2.zero, new(140, 65), 40);
            special.color = Color.yellow;
            Bind(entries, name, "m_" + name, EUIBinding.WidgetTypes.Extension, "UnityEngine.RectTransform");
            Bind(entries, name + "Dot", "m_" + name + "/Dot", EUIBinding.WidgetTypes.Image);
            Bind(entries, name + "Number", "m_" + name + "/Number", EUIBinding.WidgetTypes.Text);
            Bind(entries, name + "Text", "m_" + name + "/Text", EUIBinding.WidgetTypes.Text);
            Bind(entries, name + "Special", "m_" + name + "/Special", EUIBinding.WidgetTypes.Text);
        }
        public static string Create()
        {
            if (File.Exists(PAGE) || File.Exists(ITEM)) throw new InvalidOperationException("Fixture already exists; inspect it instead of overwriting.");
            Directory.CreateDirectory(EVIDENCE);
            var registration = File.ReadAllBytes(PAGE_DEFS);
            File.WriteAllBytes(EVIDENCE + "/page-registration-before.cs", registration);
            var requests = new[]
            {
                new EUICreationRequest { ClassPath = "Module/RedDotFixture", ClassName = "RedDotFixturePage", PrefabName = "RedDotFixturePage", PageName = "RedDotFixturePage", IsPage = true, UseMask = false, FadeInTime = 0, FadeOutTime = 0 },
                new EUICreationRequest { ClassPath = "Module/RedDotFixture", ClassName = "RedDotFixtureRowItem", PrefabName = "RedDotFixtureRowItem", Role = EUIBindingRole.Item, CodePathMode = EUIBinding.CodePathMode.Business, GenerateCustomSettings = false }
            };
            foreach (var request in requests)
                if (!EUICreationService.TryBuildPlan(request, out _, out var preflight)) throw new InvalidOperationException(preflight.Error);
            try
            {
                for (int i = 0; i < requests.Length; ++i)
                {
                    var result = EUICreationService.Create(requests[i]); File.WriteAllText(EVIDENCE + "/center-create-" + i + ".json", JsonUtility.ToJson(result, true));
                    if (!result.Success) throw new InvalidOperationException(result.Error);
                    var path = i == 0 ? PAGE : ITEM; var root = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        var entries = new List<EUIBindingEntrySnapshot>();
                        if (i == 0)
                        {
                            var background = Rect("Background", root.transform, Vector2.zero, new(1600, 900)); background.AddComponent<Image>().color = new(0.035f, 0.06f, 0.11f);
                            Label("Title", "RED DOT / shared facts, independent views", background.transform, new(0, 345), new(1450, 90), 42);
                            string[] names = { "Summary", "Inbox", "Objective", "Maximum" };
                            for (int index = 0; index < names.Length; ++index)
                            { float y = 220 - index * 115; Label("Label" + index, names[index], root.transform, new(-350, y), new(500, 75)); Badge(names[index], root.transform, new(170, y), entries); }
                            var row = Rect("m_RowHost", root.transform, new(0, -300), new(1000, 100));
                            Bind(entries, "RowHost", "m_RowHost", EUIBinding.WidgetTypes.Extension, "UnityEngine.RectTransform");
                        }
                        else
                        {
                            ((RectTransform)root.transform).sizeDelta = new(1000, 100);
                            Label("Title", "Item / entity A or B", root.transform, new(-350, 0), new(500, 75)); Badge("Badge", root.transform, new(170, 0), entries);
                        }
                        EUIBindingEditorUtility.SetBindings(root.GetComponent<EUIBinding>(), entries); PrefabUtility.SaveAsPrefabAsset(root, path);
                    }
                    finally { PrefabUtility.UnloadPrefabContents(root); }
                    var binding = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>();
                    if (!EUIBindingCodeGenUtility.TryRegenerateCode(binding, out string error)) throw new InvalidOperationException(error);
                    File.WriteAllText(EVIDENCE + "/binding-snapshot-" + i + ".json", JsonUtility.ToJson(binding, true));
                }
                File.Copy(PAGE_DEFS, EVIDENCE + "/page-registration-center-generated.cs", true);
            }
            finally { File.WriteAllBytes(PAGE_DEFS, registration); }
            return "Page=" + AssetDatabase.AssetPathToGUID(PAGE) + "; Item=" + AssetDatabase.AssetPathToGUID(ITEM);
        }
    }
}
