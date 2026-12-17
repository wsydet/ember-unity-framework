// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.IO;
using System.Collections.Generic;
using Ember.Core.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Ember.UI.Tests
{
    public sealed class EmberProjectCenterEditTests
    {
        #region 外部方法
        [Test]
        public void ConsumerKeepsValidationAndExtensions()
        {
            for (int tab = 0; tab <= 3; tab++)
            {
                Assert.AreEqual(tab, EmberProjectCommandPolicy.Route(tab, true));
                Assert.AreEqual(tab == 1 ? 0 : tab, EmberProjectCommandPolicy.Route(tab, false));
            }
            Assert.AreEqual(0, EmberProjectCommandPolicy.Route(99, false));
        }

        [Test]
        public void AllBusyReasonsBlock()
        {
            for (int i = 0; i < 32; i++)
                Assert.AreEqual(i == 0, EmberProjectCommandPolicy.Block((i & 1) != 0, (i & 2) != 0 ? "other" : "",
                    (i & 4) != 0, (i & 8) != 0, (i & 16) != 0) == null);
        }

        [Test]
        public void EmptyAndDuplicateRecordsAreNotFirstInstall()
        {
            var list = new List<DeployedTemplateRecord>();
            Assert.IsFalse(EmberProjectCenterReader.ValidRecords(list));
            list.Add(new DeployedTemplateRecord { templateId = "one", version = "1.0.0" });
            Assert.IsTrue(EmberProjectCenterReader.ValidRecords(list));
            list.Add(list[0]);
            Assert.IsFalse(EmberProjectCenterReader.ValidRecords(list));
        }

        [Test]
        public void ThumbnailRejectsDraftStaleEscapeAndCorruptionAndReleases()
        {
            string dir = Path.Combine(Application.temporaryCachePath, "ember-card-" + Guid.NewGuid().ToString("N"));
            var template = new TemplateInfo { id = "one", version = "1", frameworkVersion = "2", contentHash = "a", versionedContentHash = "a" };
            var texture = new Texture2D(4, 4);
            try
            {
                using (var missing = new EmberCardPreview(template, dir)) Assert.IsNull(missing.Image);
                Directory.CreateDirectory(dir);
                var bytes = texture.EncodeToPNG();
                File.WriteAllBytes(Path.Combine(dir, "one.png"), bytes);
                var record = new EmberTemplatePreviewRecord { templateId = "one", templateVersion = "1", frameworkVersion = "2",
                    contentHash = "a", imageFile = "one.png", imageHash = Ember.Basic.CryptographyUtils.GetMD5(bytes), draft = true };
                Texture2D Read(bool valid = false)
                {
                    File.WriteAllText(Path.Combine(dir, "one.json"), JsonUtility.ToJson(record));
                    using var preview = new EmberCardPreview(template, dir);
                    Assert.AreEqual(valid, preview.Image != null, preview.Status);
                    return preview.Image;
                }
                Read();
                record.draft = false;
                Assert.IsTrue(Read(true) == null);
                record.templateVersion = "0";
                Read();
                record.templateVersion = "1";
                record.imageFile = "../one.png";
                Read();
                record.imageFile = "one.png";
                record.imageHash = "bad";
                Read();
                bytes[16] = 1;
                Assert.IsFalse(EmberCardPreview.Fits(bytes));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
        #endregion
    }
    public sealed class EmberLegacyRecognitionTests
    {
        private string _root;
        private string _path;
        private string _catalog;
        private string _business;
        private DeployedTemplatesData _data;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Application.temporaryCachePath, "ember-legacy-" + Guid.NewGuid().ToString("N"));
            _path = Path.Combine(_root, EmberProjectSetup.DeployedRecordsPath);
            _catalog = Path.Combine(_root, "Catalog");
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            _business = Path.Combine(_root, "business.txt");
            File.WriteAllText(_business, "local");
            _data = new DeployedTemplatesData
            {
                records = new List<DeployedTemplateRecord>
                {
                    new() { templateId = "a", version = "1.0.0" },
                    new() { templateId = "b", version = "1.0.0", contentHash = "historical" }
                }
            };
            Write();
            Template("a");
            Template("b", "parent");
            Template("parent");
            EmberProjectSetup.LegacyFixtureRoot = _root;
        }

        [TearDown]
        public void TearDown()
        {
            EmberProjectSetup.LegacyFixtureRoot = null;
            if (_root != null && Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        private void Write()
        {
            string json = JsonUtility.ToJson(_data);
            if (string.IsNullOrEmpty(_data.activeTemplateId))
                json = json.Replace("\"activeTemplateId\":\"\",", "");
            File.WriteAllText(_path, json.Replace(",\"contentHash\":\"\"", ""));
        }

        private void Template(string id, string parent = null)
        {
            string dir = Path.Combine(_catalog, id);
            Directory.CreateDirectory(Path.Combine(dir, "Assets"));
            File.WriteAllText(Path.Combine(dir, "template.json"), JsonUtility.ToJson(new TemplateInfo
                { id = id, parentId = parent, version = "2.0.0", contentHash = "new" }));
        }

        private EmberProjectSetup.TemplateIdentity ReadIdentity()
        {
            var data = JsonUtility.FromJson<DeployedTemplatesData>(File.ReadAllText(_path));
            var templates = new List<TemplateInfo>();
            foreach (string dir in Directory.GetDirectories(_catalog))
                templates.Add(JsonUtility.FromJson<TemplateInfo>(File.ReadAllText(Path.Combine(dir, "template.json"))));
            return EmberProjectSetup.BuildIdentity(false, null, EmberProjectSetup.ResolveActiveDeployment(data), templates);
        }

        private static string Hash(byte[] bytes)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private void Reject(string label, TestDelegate action)
        {
            byte[] before = File.ReadAllBytes(_path);
            var error = Assert.Throws<InvalidOperationException>(action);
            byte[] after = File.ReadAllBytes(_path);
            CollectionAssert.AreEqual(before, after, label);
            Assert.AreEqual("local", File.ReadAllText(_business));
            Assert.IsEmpty(Directory.GetFiles(Path.GetDirectoryName(_path), "*.staging-*"));
            TestContext.Out.WriteLine($"{label} | {error.Message} | {Hash(before)} == {Hash(after)}");
        }

        [Test]
        public void MissingHashMustNotLockOutB()
        {
            var review = new EmberProjectSetup.LegacyReview();
            StringAssert.Contains("contentHash", review.Candidates[0].Reason);
            Assert.IsNull(review.Candidates[1].Reason);
            Reject("A GUI", () => review.Confirm("a"));
            Reject("A API", () => EmberProjectSetup.SetActiveDeployedTemplate("a"));
            string before = File.ReadAllText(_path);
            review.Confirm("b");
            string after = File.ReadAllText(_path);
            var result = JsonUtility.FromJson<DeployedTemplatesData>(after);
            Assert.AreEqual("b", result.activeTemplateId);
            Assert.AreEqual(JsonUtility.ToJson(_data.records[0]), JsonUtility.ToJson(result.records[0]));
            Assert.AreEqual(JsonUtility.ToJson(_data.records[1]), JsonUtility.ToJson(result.records[1]));
            Assert.AreEqual(2, result.records.Count);
            var identity = ReadIdentity();
            Assert.AreEqual("b", identity.Id);
            Assert.AreEqual("1.0.0", identity.Version);
            CollectionAssert.AreEquivalent(new[] { "b", "parent" }, identity.Ancestors);
            Assert.AreEqual("local", File.ReadAllText(_business));
            TestContext.Out.WriteLine($"before={before} after={after} formal={identity.Id}@{identity.Version} business=local");
            Reject("no switching", () => EmberProjectSetup.SetActiveDeployedTemplate("a"));
        }

        [Test]
        public void PublicEntryRecognizesBAndPreservesHistory()
        {
            // 另一种旧格式：活动字段存在但为空，历史项带未知字段。
            string json = File.ReadAllText(_path).Replace("{\"records\"", "{\"activeTemplateId\":\"\",\"records\"")
                .Replace("\"templateId\":\"b\"", "\"templateId\":\"b\",\"note\":\"legacy\"");
            File.WriteAllText(_path, json);
            EmberProjectSetup.SetActiveDeployedTemplate("b");
            string updated = File.ReadAllText(_path);
            StringAssert.Contains("\"note\":\"legacy\"", updated);
            Assert.AreEqual("b", ReadIdentity().Id);
            Assert.IsEmpty(Ember.UPMManager.Editor.EmberProjectOperationGate.Owner);
            Assert.AreEqual("local", File.ReadAllText(_business));
            TestContext.Out.WriteLine($"API before={json} after={updated} formal=b owner=empty");
        }

        [Test]
        public void NoEligibleCandidateStaysAmbiguous()
        {
            _data.records[1].contentHash = null;
            Write();
            var review = new EmberProjectSetup.LegacyReview();
            Assert.AreEqual(2, review.Candidates.Count);
            foreach (var candidate in review.Candidates)
            {
                Assert.IsNotEmpty(candidate.Reason);
                Reject(candidate.Id, () => EmberProjectSetup.SetActiveDeployedTemplate(candidate.Id));
            }
            var data = JsonUtility.FromJson<DeployedTemplatesData>(File.ReadAllText(_path));
            Assert.IsNull(EmberProjectSetup.ResolveActiveDeployment(data));
            Assert.IsNotNull(EmberProjectSetup.GetDeploymentBlockReason(data, "b"));
        }

        [Test]
        public void InvalidDirectoryAndParentAreLocalToOneCandidate()
        {
            _data.records[0].contentHash = "old";
            Write();
            Directory.Move(Path.Combine(_catalog, "a", "Assets"), Path.Combine(_root, "parked"));
            foreach (string kind in new[] { "directory", "missing parent", "cycle" })
            {
                if (kind == "missing parent") Template("a", "missing");
                if (kind == "cycle") Template("a", "a");
                var review = new EmberProjectSetup.LegacyReview();
                Assert.IsNotEmpty(review.Candidates[0].Reason);
                Assert.IsNull(review.Candidates[1].Reason);
                Reject(kind, () => EmberProjectSetup.SetActiveDeployedTemplate("a"));
            }
        }

        [Test]
        public void SingleHistoryIsInferredWithoutMigration()
        {
            _data.records.RemoveAt(0);
            Write();
            byte[] before = File.ReadAllBytes(_path);
            Assert.AreEqual("b", ReadIdentity().Id);
            Assert.AreEqual("1.0.0", ReadIdentity().Version);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(_path));
            Reject("single", () => EmberProjectSetup.SetActiveDeployedTemplate("b"));
        }

        [Test]
        public void CorruptAndDanglingRecordsAreProtected()
        {
            void Check(string name) => Reject(name, () => EmberProjectSetup.SetActiveDeployedTemplate("b"));
            _data.records[0].templateId = "b";
            Write();
            Check("duplicate");
            _data.records[0].templateId = "a";
            _data.activeTemplateId = "missing";
            Write();
            Check("dangling");
            File.WriteAllText(_path, "{\"activeTemplateId\":\"a\",\"activeTemplateId\":\"\",\"records\":[]}");
            Check("duplicate fields");
            File.WriteAllText(_path, "{broken");
            Check("bad JSON");
            File.WriteAllText(_path, "{}");
            Check("missing records");
        }

        [Test]
        public void ChangedInputsInvalidateReviewedId()
        {
            var review = new EmberProjectSetup.LegacyReview();
            void Check(string label) => Reject(label, () => review.Confirm("b"));
            _data.records[1].contentHash = "historicaL";
            Write();
            Check("same length replacement");
            _data.records[1].contentHash = "historical";
            _data.records.Reverse();
            Write();
            Check("index now points at A");
            _data.records.Reverse();
            _data.records.Add(new DeployedTemplateRecord { templateId = "c", version = "1" });
            Write();
            Check("candidate added");
            _data.records.RemoveAt(2);
            Write();
            Template("parent", "a");
            Check("different valid parent chain");
            Template("parent", "b");
            Check("parent cycle");
            Template("parent");
            Directory.Move(Path.Combine(_catalog, "b"), Path.Combine(_root, "removed"));
            Check("candidate gone");
        }

        [Test]
        public void OwnerAndOperationBlockConfirmation()
        {
            var review = new EmberProjectSetup.LegacyReview();
            const string owner = "ember-legacy-fixture";
            Assert.IsEmpty(Ember.UPMManager.Editor.EmberProjectOperationGate.Owner);
            Ember.UPMManager.Editor.EmberProjectOperationGate.Reserve(owner);
            try
            {
                Reject("occupied", () => review.Confirm("b"));
                Assert.AreEqual(owner, Ember.UPMManager.Editor.EmberProjectOperationGate.Owner);
            }
            finally { Ember.UPMManager.Editor.EmberProjectOperationGate.Release(owner); }

            Directory.CreateDirectory(Path.Combine(_root, ".agents"));
            File.WriteAllText(Path.Combine(_root, ".agents/ember-ai-skills.json"),
                @"{""schemaVersion"":2,""skills"":[{""id"":""sample"",""ownerKind"":""template"",""templateId"":""a"",
                    ""templateVersion"":""1.0.0"",""templateContentHash"":""old"",""templateMode"":""deployed"",""files"":[]}]}");
            StringAssert.Contains("Skill", new EmberProjectSetup.LegacyReview().Candidates[1].Reason);
            Reject("new owner", () => review.Confirm("b"));
            Reject("owner API", () => EmberProjectSetup.SetActiveDeployedTemplate("b"));
        }
    }
}
