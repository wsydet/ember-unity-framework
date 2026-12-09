// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Ember.Core.Editor;
using Microsoft.Win32.SafeHandles;
using NUnit.Framework;
using UnityEngine;
using F = Ember.UPMManager.Editor.EmberTemplateFileSystem.File;
using D = Ember.UPMManager.Editor.EmberTemplateFileSystem.Directory;

namespace Ember.UI.Tests
{
    public sealed class EmberTemplateDirectoryCommitEditTests
    {
        #region 内部参数
        private string _root, _stage, _assets, _snapshot, _metadata, _editing;
        private TemplateTransactionTarget[] _targets;
        private EmberTemplateCommitOptions _options;
        private EmberTemplateRawTree[] _before;
        private string[] _identities;

        [StructLayout(LayoutKind.Sequential)] private struct FileInformation
        {
            public uint attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME creation, access, write;
            public uint volume, sizeHigh, sizeLow, links, indexHigh, indexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)] private static extern bool CreateSymbolicLinkW(string link, string target, uint flags);
        #endregion

        #region 内部方法
        private static void Put(string path, string value)
        { D.CreateDirectory(Path.GetDirectoryName(path)); F.WriteAllText(path, value); }
        private string InAssets(string relative) => Path.Combine(_assets, relative);
        private string InStage(string relative) => Path.Combine(_targets[0].StagedPath, relative);
        private static string Native(string path) => @"\\?\" + Path.GetFullPath(path);
        private static void WindowsOnly() { if (Application.platform != RuntimePlatform.WindowsEditor) Assert.Ignore("Windows sharing/identity case."); }
        private static SafeFileHandle Open(string path, uint share = 3)
        {
            var handle = CreateFileW(Native(path), 0x80000000, share, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (handle.IsInvalid) { int error = Marshal.GetLastWin32Error(); handle.Dispose(); throw new Win32Exception(error, path); }
            return handle;
        }
        private static string Identity(string path)
        {
            using var handle = Open(path, 7);
            if (!GetFileInformationByHandle(handle, out var data)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return data.volume + ":" + data.indexHigh + ":" + data.indexLow;
        }
        private void Freeze()
        {
            _before = _targets.Select(t => EmberTemplateRawTree.Capture(t.DestinationPath)).ToArray();
            if (Application.platform == RuntimePlatform.WindowsEditor)
                _identities = new[] { _assets, InAssets("Module"), InAssets("Module/same.txt"), InAssets("Module/change.txt") }.Select(Identity).ToArray();
        }
        private void AssertRestored()
        {
            for (int i = 0; i < _targets.Length; i++) _before[i].Verify(_targets[i].DestinationPath);
            if (_identities != null)
                CollectionAssert.AreEqual(_identities, new[] { _assets, InAssets("Module"), InAssets("Module/same.txt"), InAssets("Module/change.txt") }.Select(Identity).ToArray());
        }
        private void Commit(Action<int> callback = null) => EmberTemplateTransaction.CommitPreparedTargets(_targets, callback, _options);
        private void ExpectFailure()
        { Assert.Catch<Exception>(() => Commit()); AssertRestored(); }
        private void AssertRetained(Exception failure, bool needsBackup = true)
        {
            Assert.IsTrue(_options.RetainStage);
            Assert.IsTrue(D.Exists(Path.Combine(_stage, "Recovery~")));
            Assert.IsNotNull(failure.Data["EmberRecoveryReceipt"]);
            Assert.IsTrue(F.Exists((string)failure.Data["EmberRecoveryReceipt"]));
            if (!needsBackup) { AssertRestored(); return; }
            StringAssert.Contains("old", string.Join("\n", D.GetFiles(Path.Combine(_stage, "Recovery~"), "*", SearchOption.AllDirectories)
                .Where(p => !p.EndsWith(".ember-owner", StringComparison.Ordinal)).Select(F.ReadAllText)));
        }
        private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";
        private static void PowerShell(string script)
        {
            string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes("$ErrorActionPreference='Stop';" + script));
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + encoded)
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true });
            Assert.IsTrue(process.WaitForExit(10000));
            Assert.AreEqual(0, process.ExitCode, process.StandardError.ReadToEnd());
        }
        private void CreateSet(string root)
        {
            _root = root; _stage = Path.Combine(root, "stage");
            _assets = Path.Combine(root, "live", "Assets"); _snapshot = Path.Combine(root, "live", "Snapshot");
            _metadata = Path.Combine(root, "live", "template.json"); _editing = Path.Combine(root, "live", "editing.json");
            Put(InAssets("Module/change.txt"), "old-change"); Put(InAssets("Module/same.txt"), "same");
            Put(InAssets("Module/change.txt.meta"), "guid: old-guid\n");
            Put(Path.Combine(_snapshot, "value.txt"), "old-snapshot");
            Put(_metadata, "old-metadata"); Put(_editing, "old-editing");
            EmberTemplateTransaction.CopyDirectory(_assets, Path.Combine(_stage, "Assets"));
            EmberTemplateTransaction.CopyDirectory(_snapshot, Path.Combine(_stage, "Snapshot"));
            _targets = new[]
            {
                new TemplateTransactionTarget(Path.Combine(_stage, "Assets"), _assets),
                new TemplateTransactionTarget(Path.Combine(_stage, "Snapshot"), _snapshot),
                new TemplateTransactionTarget(Path.Combine(_stage, "template.json"), _metadata),
                new TemplateTransactionTarget(Path.Combine(_stage, "editing.json"), _editing)
            };
            Put(InStage("Module/change.txt"), "new-change");
            Put(_targets[1].StagedPath + "/value.txt", "new-snapshot");
            Put(_targets[2].StagedPath, "new-metadata"); Put(_targets[3].StagedPath, "new-editing");
            _options = new EmberTemplateCommitOptions(_stage, 2);
            Freeze();
        }
        #endregion

        #region 外部方法
        [SetUp] public void SetUp()
        { CreateSet(Path.Combine(Path.GetFullPath("Library"), "EmberDirectoryCommitTests-" + Guid.NewGuid().ToString("N"))); }
        [TearDown] public void TearDown()
        {
            // Only this exact GUID-owned fixture; the tests assert recovery before disposing their fixture.
            if (!Path.GetFileName(_root).StartsWith("EmberDirectoryCommitTests-", StringComparison.Ordinal)) throw new IOException("Fixture boundary");
            EmberTemplateTransaction.ValidateDirectorySafety(_root);
            if (_options.RetainStage || TestContext.CurrentContext.Test.MethodName == nameof(PreparationFailure_ReportsActualBoundary)
                || TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
            {
                // The recovery contract retains this exact tree; moving it would introduce another avoidable directory lock.
                TestContext.Out.WriteLine("Retained fixture evidence: " + _root);
                return;
            }
            if (D.Exists(_root)) D.Delete(_root, true);
        }

        [TestCase(5)][TestCase(32)][TestCase(33)]
        public void RollbackDirectoryTransientDenial_RestoresVerifiedTreeAndIdentity(int code)
        {
            WindowsOnly();
            string source = Path.Combine(_root, "owned-backup"), destination = Path.Combine(_root, "restored");
            Put(Path.Combine(source, "catalog.json"), "original");
            string identity = Identity(source); var expected = EmberTemplateRawTree.Capture(source);
            int calls = 0; var delays = new List<int>();
            EmberTemplateTransaction.RestoreBackup(source, destination, (s, d) =>
            {
                if (++calls < 3) throw new IOException("transient", unchecked((int)0x80070000) | code);
                D.Move(s, d);
            }, delays.Add);
            Assert.AreEqual(3, calls); CollectionAssert.AreEqual(new[] { 25, 75 }, delays);
            expected.Verify(destination); Assert.AreEqual(identity, Identity(destination)); Assert.IsFalse(D.Exists(source));
        }

        [TestCase("changed")][TestCase("occupied")][TestCase("permanent")][TestCase("other-error")]
        public void RollbackDirectoryDenial_StopsWithoutOverwritingUnknownContent(string change)
        {
            WindowsOnly();
            string source = Path.Combine(_root, "owned-backup"), destination = Path.Combine(_root, "restored");
            Put(Path.Combine(source, "catalog.json"), "original");
            int calls = 0;
            Assert.Throws<IOException>(() => EmberTemplateTransaction.RestoreBackup(source, destination, (s, d) =>
            {
                calls++;
                throw new IOException("denied", unchecked((int)0x80070000) | (change == "other-error" ? 112 : 5));
            }, delay =>
            {
                if (change == "changed") Put(Path.Combine(source, "catalog.json"), "external");
                if (change == "occupied") Put(Path.Combine(destination, "user.txt"), "user");
            }));
            Assert.AreEqual(change == "permanent" ? 3 : 1, calls);
            Assert.AreEqual(change == "changed" ? "external" : "original", F.ReadAllText(Path.Combine(source, "catalog.json")));
            if (change == "occupied") Assert.AreEqual("user", F.ReadAllText(Path.Combine(destination, "user.txt")));
            else Assert.IsFalse(D.Exists(destination));
        }

        [Test] public void CommonDirectory_NoDeleteShare_OldSwapFails_NewCommitSucceeds()
        {
            WindowsOnly();
            using var held = Open(InAssets("Module"));
            var denied = Assert.Catch<Exception>(() => D.Move(_assets, _assets + ".negative"));
            Assert.That(denied.HResult, Is.EqualTo(unchecked((int)0x80070005)).Or.EqualTo(unchecked((int)0x80070020)));
            AssertRestored(); Assert.IsFalse(D.Exists(_assets + ".negative"));
            Commit();
            Assert.AreEqual("new-change", F.ReadAllText(InAssets("Module/change.txt")));
            CollectionAssert.AreEqual(_identities.Take(3), new[] { _assets, InAssets("Module"), InAssets("Module/same.txt") }.Select(Identity));
            Assert.IsFalse(held.IsClosed); Assert.IsTrue(GetFileInformationByHandle(held, out _));
            Assert.IsFalse(D.Exists(Path.Combine(_stage, "Recovery~")));
        }

        [Test] public void ChangedFile_NoDeleteShare_RestoresAllTargets()
        {
            WindowsOnly();
            // Sort an earlier changed file before the held file, proving a partial backup is restored.
            Put(InAssets("Module/aaa.txt"), "old-earlier"); Put(InStage("Module/aaa.txt"), "new-earlier"); Freeze();
            using var held = Open(InAssets("Module/change.txt"), 1);
            ExpectFailure(); Assert.IsFalse(_options.RetainStage); Assert.IsFalse(held.IsClosed);
        }

        [Test] public void RemovedDirectory_NoDeleteShare_FailsAndRestores()
        {
            WindowsOnly();
            Put(InAssets("zz-removed/child.txt"), "old-removed"); Freeze();
            using var held = Open(InAssets("zz-removed"));
            ExpectFailure(); Assert.IsFalse(_options.RetainStage); Assert.IsFalse(held.IsClosed);
        }

        [Test] public void RawEquality_SkipsOnlyExactBytes()
        {
            Put(InAssets("line.txt"), "one\r\ntwo\r\n"); Put(InStage("line.txt"), "one\ntwo\n");
            Assert.AreEqual(EmberTemplateInheritanceEngine.ComputeTemplateFileContentHash(InAssets("line.txt")),
                EmberTemplateInheritanceEngine.ComputeTemplateFileContentHash(InStage("line.txt")));
            F.WriteAllBytes(InAssets("binary.bytes"), new byte[] { 0, 13, 10 });
            F.WriteAllBytes(InStage("binary.bytes"), new byte[] { 0, 10 });
            F.WriteAllBytes(InAssets("bom.txt"), new byte[] { 239, 187, 191, 65 });
            F.WriteAllBytes(InStage("bom.txt"), new byte[] { 65 });
            Put(InStage("Module/change.txt.meta"), "guid: new-guid\n");
            string stageIdentity = Application.platform == RuntimePlatform.WindowsEditor ? Identity(InStage("line.txt")) : null;
            var expected = EmberTemplateRawTree.Capture(_targets[0].StagedPath);
            Commit(); expected.Verify(_assets);
            Assert.AreEqual("same", F.ReadAllText(InAssets("Module/same.txt")));
            if (stageIdentity != null)
            {
                Assert.AreEqual(stageIdentity, Identity(InAssets("line.txt")));
                Assert.AreEqual(_identities[2], Identity(InAssets("Module/same.txt")));
            }
        }

        [TestCase(false)] [TestCase(true)] public void Topology_AddDeleteEmptyVirtualAndTypeChanges(bool fail)
        {
            Put(InAssets("fileToDir"), "old-file"); D.CreateDirectory(InStage("fileToDir/empty"));
            Put(InAssets("dirToFile/child"), "old-child"); Put(InStage("dirToFile"), "new-file");
            D.CreateDirectory(InAssets("removed/empty")); D.CreateDirectory(InStage("added/empty"));
            Put(InAssets("virtual.meta"), "guid: virtual\nfolderAsset: yes\n");
            Put(InStage("virtual.meta"), F.ReadAllText(InAssets("virtual.meta"))); D.CreateDirectory(InStage("virtual"));
            Put(InAssets("fileToDir.meta"), "guid: same-topology\n"); Put(InStage("fileToDir.meta"), "guid: same-topology\n");
            // Auxiliary metadata parent is absent before the transaction; rollback must remove its new chain.
            _targets[3] = new TemplateTransactionTarget(_targets[3].StagedPath, Path.Combine(_root, "new-parents", "nested", "editing.json"));
            Freeze(); var expected = EmberTemplateRawTree.Capture(_targets[0].StagedPath);
            if (fail)
            {
                _options.Hook = (p, l, n, path) => { if (p == TemplateCommitPhase.Validate && l == 1) throw new IOException("topology fault"); };
                ExpectFailure(); Assert.IsFalse(D.Exists(Path.Combine(_root, "new-parents")));
            }
            else { Commit(); expected.Verify(_assets); Assert.IsTrue(D.Exists(InAssets("virtual"))); }
        }

        [TestCase(false)] [TestCase(true)] public void CaseOnly_PreselectsLegacyRootWithoutSilentSkip(bool fail)
        {
            WindowsOnly();
            string caseStage = Path.Combine(_stage, "CaseAssets");
            EmberTemplateTransaction.CopyDirectory(InStage("Module"), Path.Combine(caseStage, "module"));
            _targets[0] = new TemplateTransactionTarget(caseStage, _assets);
            if (fail) _options.Hook = (p, l, n, path) => { if (p == TemplateCommitPhase.Validate && l == 0) throw new IOException("case fault"); };
            if (fail) ExpectFailure(); else
            {
                Commit(); CollectionAssert.Contains(D.GetDirectories(_assets).Select(Path.GetFileName).ToArray(), "module");
                CollectionAssert.DoesNotContain(D.GetDirectories(_assets).Select(Path.GetFileName).ToArray(), "Module");
            }
            StringAssert.Contains("CaseOnlyRequiresLegacyRootSwap", _options.Summary);
        }

        [TestCase("Plan", -1)] [TestCase("CreateParent", -1)]
        [TestCase("BeforeBackup", 0)] [TestCase("AfterBackup", 0)]
        [TestCase("BeforeBackup", 1)] [TestCase("AfterBackup", 1)]
        [TestCase("BeforePlace", 0)] [TestCase("AfterPlace", 0)]
        [TestCase("BeforePlace", 1)] [TestCase("AfterPlace", 1)]
        [TestCase("Validate", 0)] [TestCase("Validate", 1)]
        [TestCase("BeforePlace", 2)] [TestCase("AfterPlace", 2)]
        public void FaultPhases_KeepRawTreesAndIdentity(string phase, int group)
        {
            var expected = (TemplateCommitPhase)Enum.Parse(typeof(TemplateCommitPhase), phase);
            if (phase == "CreateParent")
            {
                _targets[3] = new TemplateTransactionTarget(_targets[3].StagedPath, Path.Combine(_root, "new-parents", "nested", "edit"));
                Freeze();
            }
            bool reached = false;
            _options.Hook = (p, l, n, path) =>
            {
                if (p != expected || (group != -1 && l != group)) return;
                if (p == TemplateCommitPhase.CreateParent && path.StartsWith(_stage, StringComparison.OrdinalIgnoreCase)) return;
                reached = true; throw new IOException("representative " + phase);
            };
            ExpectFailure(); Assert.IsTrue(reached); Assert.IsFalse(_options.RetainStage);
            Assert.IsFalse(D.Exists(Path.Combine(_root, "new-parents")));
        }

        [TestCase("restore")] [TestCase("foreignPlaced")] [TestCase("foreignParent")]
        public void RecoveryFailureAndForeignContent_PreserveBackups(string kind)
        {
            if (kind == "foreignParent")
            {
                _targets[3] = new TemplateTransactionTarget(_targets[3].StagedPath, Path.Combine(_root, "new-parents", "nested", "edit")); Freeze();
            }
            bool failed = false;
            _options.Hook = (p, l, n, path) =>
            {
                if (p == TemplateCommitPhase.AfterPlace && l == 0 && !failed)
                {
                    failed = true;
                    if (kind == "foreignPlaced") Put(path, "foreign-do-not-delete");
                    if (kind == "foreignParent") Put(Path.Combine(_root, "new-parents", "nested", "foreign.txt"), "foreign-do-not-delete");
                    throw new IOException("original commit fault");
                }
                if (p == TemplateCommitPhase.Rollback && l == 0 && kind == "restore") throw new IOException("restore fault");
            };
            var error = Assert.Throws<IOException>(() => Commit());
            Assert.IsInstanceOf<AggregateException>(error.InnerException);
            StringAssert.Contains("original commit fault", error.ToString()); AssertRetained(error, kind != "foreignParent");
            if (kind == "foreignPlaced") Assert.AreEqual("foreign-do-not-delete", F.ReadAllText(InAssets("Module/change.txt")));
            if (kind == "foreignParent") Assert.AreEqual("foreign-do-not-delete", F.ReadAllText(Path.Combine(_root, "new-parents", "nested", "foreign.txt")));
        }

        [Test] public void CleanupFailure_CommitsWithoutHashPollution()
        {
            var expected = EmberTemplateRawTree.Capture(_targets[0].StagedPath);
            string hash = EmberProjectSetup.ComputeTemplateContentHash(_targets[0].StagedPath);
            _options.Hook = (p, l, n, path) => { if (p == TemplateCommitPhase.Cleanup) throw new IOException("cleanup fault"); };
            Commit(); expected.Verify(_assets);
            Assert.AreEqual(hash, EmberProjectSetup.ComputeTemplateContentHash(_assets));
            Assert.IsTrue(_options.RetainStage); Assert.IsTrue(D.Exists(Path.Combine(_stage, "Recovery~")));
            Assert.IsFalse(D.GetFiles(_assets, "*", SearchOption.AllDirectories).Any(p => p.Contains("ember-backup")));
            Assert.AreEqual("new-metadata", F.ReadAllText(_metadata));
        }

        [TestCase("legacyBackup")] [TestCase("recoveryOccupied")] [TestCase("destinationOverlap")]
        [TestCase("stageOverlap")] [TestCase("stale")] [TestCase("nested")] [TestCase("reparse")]
        public void UnknownBackupOverlapStaleAndNested_AreRejected(string kind)
        {
            string link = null;
            try
            {
                switch (kind)
                {
                    case "legacyBackup": Put(_assets + ".ember-backup~/foreign", "unknown"); break;
                    case "recoveryOccupied": Put(Path.Combine(_stage, "Recovery~", "foreign"), "unknown"); break;
                    case "destinationOverlap": _targets[1] = new TemplateTransactionTarget(_targets[1].StagedPath, InAssets("Module")); break;
                    case "stageOverlap": _targets[1] = new TemplateTransactionTarget(_targets[0].StagedPath, _snapshot); break;
                    case "stale": _options.Hook = (p, l, n, path) => { if (p == TemplateCommitPhase.Plan) Put(InStage("Module/change.txt"), "stale-stage"); }; break;
                    case "nested":
                        _options.Hook = (p, l, n, path) =>
                        {
                            if (p != TemplateCommitPhase.Plan) return;
                            Assert.Throws<InvalidOperationException>(() => EmberTemplateTransaction.CommitPreparedTargets(_targets));
                            Exception concurrent = null;
                            var worker = new System.Threading.Thread(() =>
                            {
                                try { EmberTemplateTransaction.CommitPreparedTargets(_targets); }
                                catch (Exception error) { concurrent = error; }
                            }) { IsBackground = true };
                            worker.Start(); Assert.IsTrue(worker.Join(5000));
                            Assert.IsInstanceOf<InvalidOperationException>(concurrent);
                        };
                        Commit(); Assert.AreEqual("new-change", F.ReadAllText(InAssets("Module/change.txt"))); return;
                    case "reparse":
                        WindowsOnly(); link = InStage("link");
                        if (!CreateSymbolicLinkW(Native(link), Native(_snapshot), 3))
                        {
                            // Junction creation needs no symbolic-link privilege on this owned NTFS fixture.
                            PowerShell("New-Item -ItemType Junction -Path " + Quote(link) + " -Target " + Quote(_snapshot) + " | Out-Null");
                        }
                        break;
                }
                Assert.Catch<Exception>(() => Commit());
                // In the destinationOverlap case the original snapshot root is still checked separately.
                _before[0].Verify(_assets); _before[1].Verify(_snapshot);
                Assert.AreEqual("old-metadata", F.ReadAllText(_metadata));
                if (kind == "recoveryOccupied") Assert.IsTrue(_options.RetainStage);
            }
            finally { if (link != null) D.Delete(link); }
        }

        [TestCase(false)] [TestCase(true)] public void LongPathsAndPermissionFailure(bool fail)
        {
            string parent = _root;
            while (parent.Length < 280) parent = Path.Combine(parent, "中文-long-segment");
            string previous = _root; D.Delete(previous, true);
            // The exact owned GUID root remains the cleanup boundary for this deep fixture.
            CreateSet(parent); _root = previous;
            var expected = EmberTemplateRawTree.Capture(_assets);
            if (fail) _options.Hook = (p, l, n, path) => { if (p == TemplateCommitPhase.AfterPlace && l == 1) throw new IOException("long path fault"); };
            if (fail) { ExpectFailure(); expected.Verify(_assets); } else { Commit(); Assert.AreEqual("new-change", F.ReadAllText(InAssets("Module/change.txt"))); }
            Assert.Greater(Path.Combine(_stage, "Recovery~", "0", "0").Length, 260);
        }

        [Test] public void PermissionDenied_OwnedAclRestored()
        {
            WindowsOnly();
            string file = InAssets("Module/change.txt"), parent = InAssets("Module");
            string fileSddl = Path.Combine(_root, "file-acl.txt"), parentSddl = Path.Combine(_root, "parent-acl.txt");
            // Reuse the existing filesystem tests' PowerShell ACL recipe: Mono WindowsIdentity.User is not implemented.
            try
            {
                PowerShell("$p=" + Quote(parent) + ";$f=" + Quote(file) + ";"
                    + "$pa=Get-Acl -LiteralPath $p;$fa=Get-Acl -LiteralPath $f;"
                    + "$pa.Sddl | Set-Content -LiteralPath " + Quote(parentSddl) + ";$fa.Sddl | Set-Content -LiteralPath " + Quote(fileSddl) + ";"
                    + "$id=[System.Security.Principal.WindowsIdentity]::GetCurrent().User;"
                    + "$pr=New-Object System.Security.AccessControl.FileSystemAccessRule($id,'DeleteSubdirectoriesAndFiles','Deny');"
                    + "$fr=New-Object System.Security.AccessControl.FileSystemAccessRule($id,'Delete','Deny');"
                    + "$pa.AddAccessRule($pr);$fa.AddAccessRule($fr);Set-Acl -LiteralPath $p -AclObject $pa;Set-Acl -LiteralPath $f -AclObject $fa");
                ExpectFailure(); Assert.IsFalse(_options.RetainStage);
            }
            finally
            {
                // Restore both precise owned ACLs even if injection or any assertion failed.
                foreach (var item in new[] { Tuple.Create(parent, parentSddl), Tuple.Create(file, fileSddl) })
                    if (F.Exists(item.Item2)) PowerShell("$p=" + Quote(item.Item1) + ";$a=Get-Acl -LiteralPath $p;"
                        + "$a.SetSecurityDescriptorSddlForm((Get-Content -Raw -LiteralPath " + Quote(item.Item2) + ").Trim());Set-Acl -LiteralPath $p -AclObject $a");
            }
        }

        [TestCase("recoveryCreate")] [TestCase("recoveryLease")] [TestCase("parentCreate")]
        public void PreparationFailure_ReportsActualBoundary(string kind)
        {
            string blocked = kind == "recoveryCreate" ? Path.Combine(_stage, "Recovery~")
                : kind == "recoveryLease" ? Path.Combine(_stage, "Recovery~/.ember-owner") : Path.Combine(_root, "blocked-parent");
            if (kind == "parentCreate")
            {
                _targets[3] = new TemplateTransactionTarget(_targets[3].StagedPath, Path.Combine(blocked, "editing.json"));
                Freeze();
            }
            int hits = 0, moves = 0, logicalIndex = -1, physicalIndex = -1;
            _options.Hook = (phase, logical, physical, path) =>
            {
                if (phase == TemplateCommitPhase.BeforeBackup) moves++;
                if ((kind == "parentCreate" ? phase == TemplateCommitPhase.BeforeCreateParent : phase == TemplateCommitPhase.PrepareRecovery)
                    && Path.GetFullPath(path) == Path.GetFullPath(blocked))
                {
                    hits++; logicalIndex = logical; physicalIndex = physical;
                    // Return normally: the actual next CreateDirectory/CreateNewLease call must fail at the OS boundary.
                    Put(blocked, "foreign-blocker-do-not-remove");
                }
            };
            var error = Assert.Catch<Exception>(() => Commit());
            Assert.AreEqual(1, hits); Assert.AreEqual(false, error.Data["EmberFilesCommitted"]);
            Assert.AreEqual(true, error.Data["EmberRollbackCompleted"]);
            Assert.AreEqual(kind == "parentCreate" ? "CreateParent" : "PrepareRecovery", error.Data["EmberCommitPhase"]);
            Assert.AreEqual(Path.GetFullPath(blocked), Path.GetFullPath((string)error.Data["EmberCommitPath"]));
            Assert.AreEqual(logicalIndex, error.Data["EmberLogicalIndex"]); Assert.AreEqual(physicalIndex, error.Data["EmberPhysicalIndex"]);
            AssertRestored(); Assert.AreEqual("foreign-blocker-do-not-remove", F.ReadAllText(blocked));
            if (kind == "parentCreate") { Assert.AreEqual(3, logicalIndex); Assert.GreaterOrEqual(physicalIndex, 0); }
            else { Assert.AreEqual(0, moves); Assert.AreEqual(-1, logicalIndex); Assert.IsTrue(_options.RetainStage); }
            if (Application.platform == RuntimePlatform.WindowsEditor) Assert.AreEqual(0x80070000u, (uint)error.HResult & 0xffff0000u, "Original system HRESULT retained");
            var data = new Dictionary<string, object>(); foreach (object key in error.Data.Keys) data[key.ToString()] = error.Data[key]?.ToString();
            string evidence = Newtonsoft.Json.JsonConvert.SerializeObject(new { kind, blocked, hits, moves, logicalIndex, physicalIndex,
                type = error.GetType().FullName, error.Message, error.HResult, data, error = error.ToString(),
                receipt = _options.RecoveryReceiptPath }, Newtonsoft.Json.Formatting.Indented);
            Put(Path.Combine(_root, "evidence/preparation-failure.json"), evidence); TestContext.Out.WriteLine(evidence);
        }

        [Test] public void GroupedTargets_ValidateAndCallbackAsOneCommit()
        {
            // Group 1 is deliberately no-op. Its validation and logical callback must still happen.
            Put(_targets[1].StagedPath + "/value.txt", "old-snapshot");
            var callbacks = new List<int>(); var validations = new List<int>();
            _options.ValidateData = (i, path) =>
            {
                validations.Add(i);
                Assert.IsFalse(F.Exists(_metadata)); Assert.IsFalse(F.Exists(_editing));
                Assert.IsTrue(D.Exists(Path.Combine(_stage, "Recovery~")));
            };
            var error = Assert.Throws<IOException>(() => Commit(i => { callbacks.Add(i); if (i == 2) throw new IOException("late logical fault"); }));
            StringAssert.Contains("late logical fault", error.Message);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, callbacks); CollectionAssert.AreEqual(new[] { 0, 1 }, validations);
            AssertRestored(); Assert.IsFalse(_options.RetainStage);
        }
        #endregion
    }
}
