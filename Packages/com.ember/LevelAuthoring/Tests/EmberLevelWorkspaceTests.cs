using System;
using System.IO;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using NUnit.Framework;

namespace Ember.LevelAuthoring.Tests
{
    internal sealed class EmberLevelWorkspaceTests
    {
        #region 内部方法
        private sealed class Layout : IEmberLevelLayout
        {
            internal string Failure;
            internal int Loads, Arrangements;
            public void Prepare()
            {
                if (Failure == "API") throw new MissingMethodException();
            }
            public int PaneCount => Failure == "Incomplete" ? 2 : 1;
            public string Signature() => Arrangements > 0 && Loads == 0 ? "workspace" : "personal";
            public void Save(string path)
            {
                if (Failure == "IO") throw new IOException();
                const string BODY = "MonoBehaviour:\n" +
                    "  m_Script: {fileID: 12019, guid: 0000000000000000e000000000000000, type: 0}\n" +
                    "  m_EditorClassIdentifier: \n  m_MinSize: {x: 275, y: 50}\n  m_MaxSize: {x: 4000, y: 4000}\n";
                string prefix = "%YAML 1.1\n--- !u!114 &1\n" + BODY + "  m_ShowMode: 4\n  m_RootView: {fileID: 2}\n" +
                    "--- !u!114 &2\n" + BODY + "  m_Children: []\n  m_Position: {}\n  m_ActualView: {fileID: 3}\n" +
                    "  m_Panes:\n  - {fileID: 3}\n--- !u!114 &3\n";
                string pane = BODY + "  m_TitleContent: {}\n  m_Pos: {}\n  m_ViewDataDictionary: {fileID: 0}\n" +
                    "  m_OverlayCanvas:\n    m_DynamicPanelBehaviorModified: 0\n";
                File.WriteAllText(path, Failure switch
                {
                    "Empty" => "",
                    "Header" => prefix,
                    "Partial" => prefix + BODY + "  m_TitleContent: {}\n",
                    "MissingScript" => prefix + pane.Replace("m_Script:", "m_Unknown:"),
                    "WrongReference" => prefix.Replace("m_ActualView: {fileID: 3}", "m_ActualView: {fileID: 2}") + pane,
                    "Duplicate" => prefix + pane + "--- !u!114 &3\n" + pane,
                    "TruncatedTail" => prefix + pane.TrimEnd('\n'),
                    "Unstable" when path.EndsWith("-manual.wlt", StringComparison.Ordinal) => prefix + pane,
                    _ => prefix + pane + "  m_PreviewWindow: {fileID: 0}\n"
                });
            }
            public void Arrange()
            {
                Arrangements++;
                if (Failure == "Dock" || Failure == "Load") throw new InvalidOperationException();
            }
            public bool Load(string path)
            {
                Loads++;
                if (Failure == "Load") throw new IOException();
                return Failure != "False";
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [TestCase(false)]
        [TestCase(true)]
        public void PortableLayouts(bool mcp)
        {
            var (development, making) = EmberLayoutFiles.Defaults(mcp);
            EmberLevelWorkspace.Validate(development, 12);
            EmberLevelWorkspace.Validate(making, mcp ? 6 : 5);
            var layout = File.ReadAllText(making);
            Assert.AreEqual(mcp, layout.Contains("MCPForUnityEditorWindow"));
            StringAssert.Contains("m_SelectedSizes: 01000000", layout);
            foreach (var pane in new[] { "EmberLevelWorldWindow", "GameView", "EmberLevelRoomWindow", "EmberLevelToolsWindow" })
                StringAssert.Contains("m_Name: " + pane, layout);
            StringAssert.DoesNotContain("::Ember.LevelAuthoring.Editor.EmberLevelWorkbench", layout);
            Assert.AreEqual(mcp, File.ReadAllText(development).Contains("MCPForUnityEditorWindow"));
            foreach (string path in new[] { development, making })
            {
                string text = File.ReadAllText(path);
                foreach (string key in new[] { "Assets/", ":/", "_templateScope", "_extensionScope", "_levelIndex", "m_SelectedIDs" })
                    StringAssert.DoesNotContain(key, text);
            }
        }

        [Test]
        public void ClearRestartsPackagePairWithoutPersistingPackagePaths()
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.GetFullPath("Library/EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            var layout = new Layout();
            string target = null;
            void Next() => EmberLayoutFiles.Read(folder).Switch(folder, layout.Save, path => { target = path; return true; });
            try
            {
                Next();
                var defaults = new[] { EmberLayoutFiles.Defaults(true).making, EmberLayoutFiles.Defaults(false).making };
                CollectionAssert.Contains(defaults, target);
                string first = target;
                StringAssert.DoesNotContain(".wlt", File.ReadAllText(EmberLayoutFiles.Location(folder)));
                Next();
                CollectionAssert.Contains(new[] { EmberLayoutFiles.Defaults(true).development,
                    EmberLayoutFiles.Defaults(false).development }, target);
                string dev = Path.Combine(folder, "dev.wlt"), make = Path.Combine(folder, "make.wlt");
                layout.Save(dev);
                layout.Save(make);
                EmberLayoutFiles.Configure(folder, dev, make);
                Next();
                Assert.AreEqual(make, target);
                EmberLayoutFiles.Clear(folder);
                Next();
                Assert.AreEqual(first, target);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }

        [TestCase("pending")]
        [TestCase("commit")]
        [TestCase("unknown")]
        [TestCase("locked")]
        [TestCase("conflict")]
        [TestCase("commitLocked")]
        public void AtomicFileSwitch(string fault)
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.GetFullPath("Library/EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var layout = new Layout();
            string dev = Path.Combine(folder, "dev.wlt"), make = Path.Combine(folder, "make.wlt");
            string config = EmberLayoutFiles.Location(folder);
            try
            {
                layout.Save(dev);
                layout.Save(make);
                EmberLayoutFiles.Configure(folder, dev, make);
                File.WriteAllText(config + ".history", "preserve");
                var pair = EmberLayoutFiles.Read(folder);
                int attempts = 0;
                pair.Replace = (temp, path) =>
                {
                    attempts++;
                    if (fault == "conflict") File.WriteAllText(path, "external");
                    if (fault is "locked" or "conflict" || fault == "commitLocked" && layout.Loads == 1 ||
                        fault == "pending" && attempts == 1 || fault == "commit" && attempts == 2)
                        throw new IOException("busy");
                    File.Replace(temp, path, null);
                    if (fault == "unknown") throw new IOException("response lost");
                };
                void Switch() => pair.Switch(folder, layout.Save, layout.Load);
                if (fault is "locked" or "commitLocked" or "conflict") Assert.Catch(Switch);
                else Switch();
                Assert.AreEqual(fault is "locked" or "conflict" ? 0 : 1, layout.Loads);
                Assert.AreEqual("preserve", File.ReadAllText(config + ".history"));
                CollectionAssert.AreEquivalent(new[] { "layouts.json", "layouts.json.history" },
                    Array.ConvertAll(Directory.GetFiles(folder, "layouts*"), Path.GetFileName));
                if (fault == "conflict")
                {
                    Assert.AreEqual("external", File.ReadAllText(config));
                    return;
                }
                var saved = EmberLayoutFiles.Read(folder);
                Assert.AreEqual(fault == "commitLocked", saved.Pending);
                if (fault == "locked") Assert.AreEqual("关卡制作", saved.Next);
                else if (!saved.Pending) Assert.AreEqual("开发", saved.Next);
                saved.Switch(folder, layout.Save, layout.Load);
                Assert.AreEqual(4, Directory.GetFiles(folder, "*.wlt").Length);
                Assert.False(EmberLayoutFiles.Read(folder).Pending);
            }
            finally { Directory.Delete(folder, true); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CyclicLayoutNeverReachesLoader(bool indirect)
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.GetFullPath("Library/EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var layout = new Layout();
            string dev = Path.Combine(folder, "dev.wlt"), make = Path.Combine(folder, "make.wlt");
            try
            {
                layout.Save(dev);
                layout.Save(make);
                EmberLayoutFiles.Configure(folder, dev, make);
                string yaml = File.ReadAllText(make);
                const string edge = "m_Children:\n  - {fileID: ";
                string cycle = yaml.Replace("m_Children: []", edge + (indirect ? "4}" : "2}"));
                if (indirect)
                {
                    int start = yaml.IndexOf("--- !u!114 &2", StringComparison.Ordinal);
                    int end = yaml.IndexOf("  m_ActualView:", StringComparison.Ordinal);
                    cycle += yaml.Substring(start, end - start).Replace("&2", "&4").Replace("m_Children: []", edge + "2}");
                }
                File.WriteAllText(make, cycle);
                Assert.Throws<InvalidDataException>(() => EmberLayoutFiles.Read(folder).Switch(folder, layout.Save, layout.Load));
                Assert.Zero(layout.Loads);
                Assert.False(EmberLayoutFiles.Read(folder).Pending);
                Assert.AreEqual("关卡制作", EmberLayoutFiles.Read(folder).Next);
                Assert.AreEqual(2, Directory.GetFiles(folder, "*.wlt").Length);
            }
            finally { Directory.Delete(folder, true); }
        }

        [Test]
        public void ReturnFailureKeepsDevelopmentAsNextTarget()
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.GetFullPath("Library/EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var layout = new Layout();
            string dev = Path.Combine(folder, "dev.wlt"), make = Path.Combine(folder, "make.wlt");
            try
            {
                layout.Save(dev);
                layout.Save(make);
                EmberLayoutFiles.Configure(folder, dev, make);
                EmberLayoutFiles Read() => EmberLayoutFiles.Read(folder);
                Read().Switch(folder, layout.Save, layout.Load);
                Assert.Catch(() => Read().Switch(folder, layout.Save, path => false));
                Assert.True(Read().Pending);
                Assert.Catch(() => EmberLayoutFiles.Configure(folder, dev, make));
                Read().Switch(folder, layout.Save, layout.Load);
                Assert.AreEqual("开发", Read().Next);
                string target = null;
                Read().Switch(folder, layout.Save, path => { target = path; return true; });
                Assert.AreEqual(dev, target);
            }
            finally { Directory.Delete(folder, true); }
        }

        [TestCase("RoundTrip")]
        [TestCase("False")]
        [TestCase("Exception")]
        [TestCase("Recovery")]
        public void FileSwitch(string mode)
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.GetFullPath("Library/EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var layout = new Layout();
            string dev = Path.Combine(folder, "dev.wlt"), make = Path.Combine(folder, "make.wlt");
            try
            {
                layout.Save(dev);
                layout.Save(make);
                EmberLayoutFiles.Configure(folder, dev, make);
                Assert.Catch(() => EmberLayoutFiles.Configure(folder, dev, ""));
                Assert.Catch(() => EmberLayoutFiles.Configure(folder, dev, dev));
                Assert.Catch(() => EmberLayoutFiles.Configure(folder, dev, dev + ".bad"));
                EmberLayoutFiles Read() => EmberLayoutFiles.Read(folder);
                Assert.AreEqual(make, Read().Making);
                File.Move(make, make + ".away");
                Assert.Catch(() => Read().Switch(folder, layout.Save, layout.Load));
                File.WriteAllText(make, "broken");
                Assert.Catch(() => Read().Switch(folder, layout.Save, layout.Load));
                Assert.Zero(layout.Loads);
                layout.Save(make);
                int calls = 0;
                bool Load(string path)
                {
                    calls++;
                    if (mode == "Exception" && calls == 1) throw new IOException();
                    if (calls == 1) Assert.AreEqual(make, path);
                    if (calls == 2 && mode == "RoundTrip") Assert.AreEqual(dev, path);
                    return mode == "RoundTrip" || calls > 1 && mode != "Recovery";
                }
                if (mode == "RoundTrip")
                {
                    Read().Switch(folder, layout.Save, Load);
                    Assert.AreEqual("开发", Read().Next);
                    Read().Switch(folder, layout.Save, Load);
                }
                else
                {
                    Assert.Catch(() => Read().Switch(folder, layout.Save, Load));
                    Assert.AreEqual(mode == "Recovery", Read().Pending);
                    if (Read().Pending) Read().Switch(folder, layout.Save, layout.Load);
                }
                Assert.AreEqual(2, calls);
                Assert.AreEqual("关卡制作", Read().Next);
                EmberLayoutFiles.Clear(folder);
                Assert.False(Read().Configured);
            }
            finally { Directory.Delete(folder, true); }
        }

        [TestCase("API")]
        [TestCase("IO")]
        [TestCase("Empty")]
        [TestCase("Incomplete")]
        [TestCase("Header")]
        [TestCase("Partial")]
        [TestCase("MissingScript")]
        [TestCase("WrongReference")]
        [TestCase("Duplicate")]
        [TestCase("TruncatedTail")]
        [TestCase("Unstable")]
        [TestCase("Dock")]
        [TestCase("Load")]
        [TestCase("False")]
        [TestCase("Changed")]
        [TestCase("Return")]
        public void SwitchProtectsOriginal(string failure)
        {
            using var scope = new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring);
            string folder = Path.Combine("Library", "EmberLayoutTest-" + Guid.NewGuid().ToString("N"));
            string marker = Path.Combine(folder, "active");
            var layout = new Layout { Failure = failure };
            void Switch() => EmberLevelWorkspace.Switch(folder, layout);
            try
            {
                if (failure is "API" or "IO" or "Empty" or "Incomplete" or "Header" or "Partial" or
                    "MissingScript" or "WrongReference" or "Duplicate" or "TruncatedTail" or "Unstable")
                {
                    var error = Assert.Catch(Switch);
                    Assert.AreEqual(failure == "API" ? typeof(MissingMethodException) :
                        failure == "IO" ? typeof(IOException) : typeof(InvalidDataException), error.GetType());
                    Assert.AreEqual(0, layout.Arrangements);
                    Assert.AreEqual(0, layout.Loads);
                    Assert.False(File.Exists(marker));
                    return;
                }

                if (failure is "Dock" or "Load") Assert.Catch(Switch);
                else
                {
                    Switch();
                    if (failure == "Changed")
                        File.AppendAllText(Path.Combine(folder, File.ReadAllLines(marker)[0] + ".wlt"), "changed");
                    if (failure == "Return") Switch();
                    else Assert.Catch(Switch);
                }
                Assert.AreEqual(1, layout.Arrangements);
                Assert.AreEqual(failure == "Changed" ? 0 : 1, layout.Loads);
                Assert.AreEqual(failure is "Changed" or "False" or "Load", File.Exists(marker));
                Assert.AreEqual(2, Directory.GetFiles(folder, "*.wlt").Length);
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
        #endregion
    }
}
