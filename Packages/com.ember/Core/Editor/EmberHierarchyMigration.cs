using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Ember.Core.Editor
{
    internal static class EmberHierarchyMigration
    {
        private const string RootEntry = "  - {fileID: 810201020000000002}";
        private const string Marker = "--- !u!1 &810201020000000001";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex Header = new Regex(@"(?m)^--- !u!([0-9]+) &(-?[0-9]+)( stripped)?\r?$");

        // Rebuild the entire permitted insertion. The caller authenticates the remaining bytes.
        internal static byte[] Original(byte[] scene)
        {
            Require(scene != null);
            string data;
            try { data = Utf8.GetString(scene); }
            catch (DecoderFallbackException ex) { throw new InvalidDataException("Invalid scene UTF-8", ex); }

            int start = data.IndexOf("\n" + Marker, StringComparison.Ordinal) + 1;
            var docs = Header.Matches(data);
            Require(start > 0 && docs.Count >= 5);
            var root = docs[docs.Count - 1];
            Require(root.Groups[1].Value == "1660057539" && docs[docs.Count - 4].Index == start);

            string roots = data.Substring(root.Index);
            bool terminated = roots.EndsWith("\n", StringComparison.Ordinal);
            string nl = roots.Contains("\r\n") ? "\r\n" : "\n";
            string tail = terminated ? RootEntry + nl : nl + RootEntry;
            Require(roots.EndsWith(tail, StringComparison.Ordinal));
            roots = roots.Substring(0, roots.Length - tail.Length);
            Require(roots.Contains("\r\n") == (nl == "\r\n") &&
                    roots.EndsWith("\n", StringComparison.Ordinal) == terminated &&
                    Regex.IsMatch(roots, @"\nSceneRoots:\r?\n") &&
                    Regex.IsMatch(roots, @"\n  m_Roots:(?:\r?\n  - \{fileID: -?[0-9]+\})+(?:\r?\n)*\z"));

            string original = data.Substring(0, start) + roots;
            Require(!original.Contains("RainbowHierarchyRuleset") &&
                    !original.Contains("848a85510b808ee4994e553f35ca73bd") &&
                    !Regex.IsMatch(original, @"fileID:\s*\+?0*81020102000000000[123]\b"));
            var expected = new StringBuilder(Prefix);
            int ordinal = 0;
            foreach (var target in Targets(original))
            {
                bool named = target.Key < 0;
                var (icon, background) = Color(target.Value);
                expected.AppendFormat(CultureInfo.InvariantCulture,
                    "  - Type: {0}\n    Name: {1}\n    GameObject: {{fileID: {2}}}\n" +
                    "    Ordinal: {3}\n    Priority: 0\n    IconType: {4}\n" +
                    "    IconTexture: {{fileID: 0}}\n    IsIconRecursive: 0\n" +
                    "    BackgroundType: {5}\n    BackgroundTexture: {{fileID: 0}}\n" +
                    "    IsBackgroundRecursive: 0\n    IsHidden: 0\n",
                    named ? 1 : 0, named ? target.Value : "''", named ? 0 : target.Key,
                    ordinal++, icon, background);
            }
            Require(data.Substring(start, root.Index - start) == expected.ToString().Replace("\n", nl));
            return Utf8.GetBytes(original);
        }

        private static SortedDictionary<long, string> Targets(string original)
        {
            var docs = Header.Matches(original);
            var ids = new HashSet<long>();
            var targets = new SortedDictionary<long, string>();
            bool prefab = false, light = false;
            for (int i = 0; i < docs.Count; i++)
            {
                var doc = docs[i];
                Require(long.TryParse(doc.Groups[2].Value, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out long id) && ids.Add(id));
                Require(id < 810201020000000001L || id > 810201020000000003L);
                if (i == docs.Count - 1) break;
                string type = doc.Groups[1].Value;
                Require(type != "1660057539");
                if (type == "108") light = true;
                if (type != "1001" && (type != "1" || doc.Groups[3].Success)) continue;
                string body = original.Substring(doc.Index, docs[i + 1].Index - doc.Index);
                if (type == "1001")
                {
                    prefab = true;
                    var name = Regex.Match(body, @"propertyPath: m_Name\r?\n      value: ([a-zA-Z0-9 _-]+)\r?\n");
                    if (name.Success && Matches(name.Groups[1].Value, "player|target|chaser|trap|dummy|checkpoint|^EUI|GMPanel"))
                    {
                        Require(id > 0);
                        targets[-id] = name.Groups[1].Value;
                    }
                }
                else
                {
                    var name = Regex.Match(body, @"(?m)^  m_Name:([^\r\n]*)");
                    Require(name.Success && id > 0);
                    targets[id] = name.Groups[1].Value.Trim(' ', '\t', '\v', '\f');
                }
            }
            Require(targets.Count > 0 && (prefab || !light || targets.Count > 1));
            return targets;
        }

        private static bool Matches(string name, string pattern) =>
            Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static (int, int) Color(string name)
        {
            // Python matches byte strings, so only ASCII letters participate in case folding.
            name = Regex.Replace(name, @"[^\x00-\x7F]", " ");
            foreach (var rule in Colors)
                if (Matches(name, rule.pattern)) return (rule.icon, rule.background);
            return (10000, 0);
        }

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Unexpected RainbowHierarchy scene migration.");
        }

        private static readonly (string pattern, int icon, int background)[] Colors =
        {
            ("GameBoot|SceneScope", 104500, 3000),
            ("camera|cinemachine", 290000, 15000),
            ("audio", 138000, 9000),
            ("input", 155000, 13000),
            ("debug", 103000, 5000),
            ("EventSystem", 150000, 0),
            ("UI Root", 161000, 20000),
            ("combatexample|foundation", 109000, 10000),
            ("light", 169520, 0),
            ("ui|canvas|splash|menu|panel", 20000, 0),
            ("trap|enemy|chaser|dummy|target", 1000, 0),
            ("player", 15000, 0),
            ("floor|wall|ground|terrain", 193000, 0),
            ("checkpoint", 104500, 9000),
        };

        private static readonly string Prefix = string.Join("\n", new[]
        {
            "--- !u!1 &810201020000000001",
            "GameObject:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  serializedVersion: 6",
            "  m_Component:",
            "  - component: {fileID: 810201020000000002}",
            "  - component: {fileID: 810201020000000003}",
            "  m_Layer: 0",
            "  m_Name: RainbowHierarchyRuleset",
            "  m_TagString: EditorOnly",
            "  m_Icon: {fileID: 0}",
            "  m_NavMeshLayer: 0",
            "  m_StaticEditorFlags: 0",
            "  m_IsActive: 1",
            "--- !u!4 &810201020000000002",
            "Transform:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: 810201020000000001}",
            "  serializedVersion: 2",
            "  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}",
            "  m_LocalPosition: {x: 0, y: 0, z: 0}",
            "  m_LocalScale: {x: 1, y: 1, z: 1}",
            "  m_ConstrainProportionsScale: 0",
            "  m_Children: []",
            "  m_Father: {fileID: 0}",
            "  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}",
            "--- !u!114 &810201020000000003",
            "MonoBehaviour:",
            "  m_ObjectHideFlags: 0",
            "  m_CorrespondingSourceObject: {fileID: 0}",
            "  m_PrefabInstance: {fileID: 0}",
            "  m_PrefabAsset: {fileID: 0}",
            "  m_GameObject: {fileID: 810201020000000001}",
            "  m_Enabled: 1",
            "  m_EditorHideFlags: 0",
            "  m_Script: {fileID: 11500000, guid: 848a85510b808ee4994e553f35ca73bd, type: 3}",
            "  m_Name:",
            "  m_EditorClassIdentifier:",
            "  Rules:",
            ""
        });
    }
}
