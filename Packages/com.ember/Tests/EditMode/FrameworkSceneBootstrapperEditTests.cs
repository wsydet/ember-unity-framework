using System.Reflection;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Ember.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using Ember.Core.Editor;
using NUnit.Framework;
using GuidTicket = Ember.Core.Editor.EmberBuildSceneRegistry.GuidTicket;
using Plans = Ember.Core.Editor.EmberProjectSetup.ConsumerPlanService;

namespace Ember.UI.Tests
{
    public sealed class EmberFirstDeploymentTests
    {
        [TestCase("base")]
        [TestCase("topdown-2d")]
        [TestCase("platformer-2d")]
        public void FreshManifestImportsAllReferencedScenesBeforeConfiguration(string template)
        {
            string root = "Packages/com.ember/Templates~/" + template + "/Assets";
            var plan = JsonUtility.FromJson<EmberSceneMigration>(
                File.ReadAllText(Path.Combine(root, EmberSceneMigration.Manifest)));
            var paths = plan.InstallAssetPaths(root, false);
            Assert.AreEqual("Assets/" + plan.config, paths[^2]);
            Assert.AreEqual("Assets/" + plan.startup, paths[^1]);
            var scenes = paths.Take(paths.Length - 2).ToArray();
            var references = File.ReadLines(Path.Combine(root, plan.config))
                .Where(line => line.TrimStart().StartsWith("_sceneAsset:", System.StringComparison.Ordinal))
                .Select(line => line.Substring(line.IndexOf("guid: ", System.StringComparison.Ordinal) + 6, 32)).ToArray();
            CollectionAssert.AreEqual(references, scenes.Select(path =>
                EmberProjectSetup.ReadAssetGuid(Path.Combine(root, path[7..]) + ".meta")).ToArray());
            Assert.AreEqual(scenes.Length, scenes.Distinct().Count());
            if (template != "topdown-2d") return;
            const string arena = "Game/Scenes/TopdownArena.unity";
            CollectionAssert.Contains(scenes, "Assets/" + arena);
            var missing = Assert.Throws<InvalidDataException>(() => plan.ValidateSceneText(
                File.ReadAllText(Path.Combine(root, plan.config)), File.ReadLines(Path.Combine(root, plan.startup)),
                path => EmberProjectSetup.ReadAssetGuid(Path.Combine(root, path) + ".meta"),
                scenes.Select(path => path[7..]).Where(path => path != arena)));
            StringAssert.Contains("额外场景不在候选目录", missing.Message);
        }

        [TestCase("topdown-2d")]
        [TestCase("hidden-object")]
        public void StartupGraphChecksDependencyOrderAndExactSlots(string template)
        {
            string root = "Packages/com.ember/Templates~/" + template + "/Assets";
            string startup = JsonUtility.FromJson<EmberSceneMigration>(
                File.ReadAllText(Path.Combine(root, EmberSceneMigration.Manifest))).startup;
            var loaded = new HashSet<string>();
            void CheckChildren(string relative)
            {
                foreach (var line in File.ReadLines(Path.Combine(root, relative)).Where(l => l.StartsWith("  m_SourcePrefab:")))
                    Assert.IsTrue(loaded.Contains(line.Substring(line.IndexOf("guid: ", System.StringComparison.Ordinal) + 6, 32)), line);
            }
            var imports = EmberSceneMigration.StartupImports.Prepare(root, root, startup, (path, guid) =>
            {
                CheckChildren(path[7..]);
                Assert.IsTrue(loaded.Add(guid), path);
            }, _ => false);
            CheckChildren(startup);
            Assert.IsNotEmpty(loaded);
            void CheckSlot(string relative, string script)
            {
                var lines = File.ReadAllLines(Path.Combine(root, relative));
                int at = System.Array.FindIndex(lines, l => l.EndsWith("." + script, System.StringComparison.Ordinal));
                Assert.Greater(at, 0);
                string component = lines.Take(at).Last(l => l.StartsWith("--- ")).Split('&')[1];
                string owner = lines.Take(at).Last(l => l.StartsWith("  m_GameObject:")).Split(' ')[^1].TrimEnd('}');
                var ids = lines.SkipWhile(l => l != "--- !u!1 &" + owner).Skip(1).TakeWhile(l => !l.StartsWith("--- "))
                    .Where(l => l.StartsWith("  - component:")).ToArray();
                int slot = System.Array.IndexOf(ids, "  - component: {fileID: " + component + "}");
                Assert.Greater(slot, 0);
                ulong id = ulong.Parse(owner);
                Assert.IsTrue(imports.Contains("Assets/" + relative, id, slot));
                Assert.IsFalse(imports.Contains("Assets/" + relative, id, slot - 1));
                Assert.IsFalse(imports.Contains("Assets/" + relative, id + 1, slot));
                Assert.IsFalse(imports.Contains("Assets/Other.unity", id, slot));
            }
            CheckSlot(startup, "CustomBootSplash");
            if (template == "hidden-object")
                CheckSlot("GameResource/Resources/UI/Common/Prefabs/EUISettingPage.prefab", "UIFrameRateControls");
        }

        [Test]
        public void FailedCompilationOrOldDomainBlocksResume()
        {
            Assert.Throws<System.InvalidOperationException>(() => Plans.CheckCompilation(true, false));
            Assert.Throws<System.InvalidOperationException>(() => Plans.CheckCompilation(false, true));
            Plans.CheckCompilation(false, false);
        }

        [TestCase(2)]
        [TestCase(3)]
        public void ResumeKeepsOldOrderAndWaitsBeforeStrictValidation(int schema)
        {
            const string empty = "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855";
            string root = Path.GetFullPath("Library/EmberReceipt-" + System.Guid.NewGuid().ToString("N"));
            var plan = new Plans.Plan { Root = root };
            string[] steps = schema == 3 ? new[] { "Refresh", "Build Settings", "场景映射", "场景处理" }
                : new[] { "Build Settings", "场景映射", "Refresh", "场景处理" };
            var receipt = new Plans.Receipt { schema = schema, id = plan.Id, input = empty, expected = empty,
                baseline = empty, identity = empty, title = "首次部署", templateId = "fixture", committed = true,
                simulated = true, steps = steps, open = true, state = "文件已提交，后处理待办" };
            var save = typeof(Plans).GetMethod("Save", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                save.Invoke(null, new object[] { root, receipt, null });
                var calls = new List<string>();
                var result = Plans.ResumeFixture(plan, calls.Add);
                if (schema == 3)
                {
                    CollectionAssert.AreEqual(new[] { "Refresh" }, calls);
                    Assert.IsTrue(Plans.Latest(root).WaitingForCompilation);
                    result = Plans.ResumeFixture(plan, calls.Add, checkpoint =>
                    {
                        if (checkpoint == "before:Build Settings") throw new System.InvalidOperationException("尚未编译");
                    });
                    Assert.IsTrue(result.WaitingForCompilation);
                    Assert.IsFalse(result.running);
                    StringAssert.Contains("尚未编译", result.error);
                    result = Plans.ResumeFixture(plan, calls.Add);
                }
                Assert.IsTrue(result.Complete, result.error);
                CollectionAssert.AreEqual(steps, calls);
                receipt.schema = schema == 2 ? 3 : 2;
                Assert.IsInstanceOf<IOException>(Assert.Throws<TargetInvocationException>(() =>
                    save.Invoke(null, new object[] { root, receipt, null })).InnerException);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }

    /// <summary>
    /// 进入 Play Mode 前的场景保存确认由 Test Runner 触发时必须被识别，
    /// 否则无人值守运行会停在原生“保存场景”弹窗上。
    /// </summary>
    public sealed class FrameworkSceneBootstrapperEditTests
    {
        [Test]
        public void SceneDeclarationsHaveResolvableMonoScript()
        {
            var store = EmberBuildSceneDeclarations.instance;
            var script = MonoScript.FromScriptableObject(store);
            Assert.IsTrue(script, "场景登记必须有独立同名脚本，才能在重新打开项目时恢复。");
            Assert.AreEqual(typeof(EmberBuildSceneDeclarations), script.GetClass());
        }

        [Test]
        public void LegacySceneRegistrationUsesCurrentScriptAndPreservesAllFields()
        {
            var script = MonoScript.FromScriptableObject(EmberBuildSceneDeclarations.instance);
            var guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(script));
            foreach (var eol in new[] { "\n", "\r\n" })
            {
                var fields = "  modeTemplate: sample" + eol + "  enrollmentBefore: '{}'" + eol;
                var old = "%YAML 1.1" + eol + "  m_Script: {fileID: 0}" + eol + "  m_Name: " + eol +
                    "  m_EditorClassIdentifier: Ember.Core.Editor:Ember.Core.Editor:EmberBuildSceneDeclarations" + eol + fields;
                var upgraded = EmberBuildSceneDeclarations.UpgradeLegacyHeader(old);
                StringAssert.Contains("guid: " + guid + ", type: 3", upgraded);
                StringAssert.Contains(eol + "  m_Name: " + eol, upgraded);
                StringAssert.EndsWith(fields, upgraded);
                Assert.IsNull(EmberBuildSceneDeclarations.UpgradeLegacyHeader(upgraded));
                Assert.IsNull(EmberBuildSceneDeclarations.UpgradeLegacyHeader(old.Replace("fileID: 0", "fileID: 1")));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void QuickModeSwitchKeepsSavedModeConsistentWithSceneList(bool reject)
        {
            var config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                var saved = config.Mode = EmberSceneMode.Example;
                var listMode = saved;
                void Switch() => EmberSceneModeService.CommitConfig(config,
                    () => config.Mode = EmberSceneMode.Production, () => saved = config.Mode, _ =>
                    {
                        Assert.AreEqual(EmberSceneMode.Production, saved);
                        if (reject) throw new System.InvalidOperationException("清单冲突");
                        listMode = saved;
                    });
                if (reject) Assert.Throws<System.InvalidOperationException>(Switch);
                else Switch();
                Assert.AreEqual(reject ? EmberSceneMode.Example : EmberSceneMode.Production, listMode);
                Assert.AreEqual(listMode, config.Mode);
                Assert.AreEqual(listMode, saved);
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void ActiveGuidTicketBlocksSynchronization()
        {
            string active=null;
            bool Check(bool confirmed=false,bool journal=false)=>
                EmberBuildSceneRegistry.MaySynchronize(()=>active,confirmed,journal);
            Assert.IsTrue(Check());
            Assert.IsTrue(Check(true,true));
            foreach (var key in new[]{"","damaged","active","pending-release"})
            {
                active=key;
                Assert.IsFalse(Check());
                Assert.Catch(()=>Check(true));
                Assert.Catch(()=>Check(false,true));
            }
            active=null;
            int writes=0;
            if (Check())
            {
                active="arrived-before-commit";
                Assert.Catch(()=>{ if (Check(true)) writes++; });
            }
            Assert.Zero(writes);
            Assert.Catch(()=>EmberBuildSceneRegistry.MaySynchronize(()=>throw new System.IO.IOException(),false,false));
        }

        [Test]
        public void GuidRecoveryProjectsModeFingerprint()
        {
            string Digest(params string[] input)=>Hash128.Compute(EmberSceneModeService.Pack(input)).ToString();
            var fields=new[]{"deployment","bootstrap|three","dependencies","other|three"};
            var original=Digest(fields);
            Assert.AreEqual(Digest("deployment","bootstrap|seven","dependencies","other|three"),
                GuidTicket.ProjectSignature(original,fields,"three","seven"));
            Assert.AreEqual(original,Digest(fields));
            Assert.Catch(()=>GuidTicket.ProjectSignature(original,fields,"wrong","seven"));
            fields[2]="changed";
            Assert.Catch(()=>GuidTicket.ProjectSignature(original,fields,"three","seven"));
        }

        [Test]
        public void GuidRecoveryProjectionAndMirror()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new GuidTicket(root,token);
                var all=ticket.After.scenes;
                var three=new[]{all[0],all[4],all[5]};
                string Encode(string text)=>System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));
                string Yaml(EditorBuildSettingsScene[] rows)=>
                    "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n"+
                    "  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes:\n"+
                    string.Concat(rows.Select(r=>$"  - enabled: {(r.enabled?1:0)}\n    path: {r.path}\n    guid: {r.guid}\n"))+
                    "  m_configObjects:\n    test.missing: {fileID: -944628639613478452, guid: abcdeffedcba12345678901234567890, type: 3}\n";
                EmberBuildSceneRegistry.RepairState Image(EditorBuildSettingsScene[] rows)
                {
                    var enrollment=EmberSceneModeService.Enrollment(rows);
                    return new EmberBuildSceneRegistry.RepairState {scenes=rows,globalBytes=Encode(Yaml(rows)),
                        registry="{\"enrollmentRows\":\""+enrollment+"\"}",
                        registryBytes=Encode("store:\n  enrollmentRows: "+enrollment+"\n  origins: unchanged\n")};
                }
                var full=Image(all);
                var projected=Image(three);
                GuidTicket.CheckSubset(full,projected,three);
                foreach (var invalid in new[]{all,three.Take(2).ToArray(),three.Append(all[6]).ToArray(),
                    three.Reverse().ToArray(),new[]{all[0],all[4],all[6]}})
                    Assert.Catch(()=>GuidTicket.CheckSubset(full,Image(invalid),invalid));
                var bad=JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(projected));
                bad.scenes[1].enabled=!bad.scenes[1].enabled;
                Assert.Catch(()=>GuidTicket.CheckSubset(full,bad,three));
                foreach (var fault in new[]{"hidden","reference","store","disk"})
                {
                    bad=Image(three);
                    if (fault=="store") bad.registry+=" ";
                    if (fault=="disk") bad.registryBytes=Encode("changed");
                    if (fault=="hidden") bad.globalBytes=Encode(Yaml(three).Replace("Flags: 0","Flags: 1"));
                    if (fault=="reference") bad.globalBytes=Encode(Yaml(three).Replace("478452","478453"));
                    Assert.Catch(()=>GuidTicket.CheckSubset(full,bad,three));
                }
                var path=System.IO.Path.Combine(root,"three.asset");
                System.IO.File.WriteAllText(path,Yaml(three));
                var copy=(EditorBuildSettings)UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path).Single();
                Assert.IsFalse(EditorUtility.IsPersistent(copy));
                try
                {
                    var prior=GuidTicket.Trial(copy,projected,full,out var target);
                    Assert.Greater(target.properties,prior.properties);
                    Assert.AreNotEqual(prior.stamp,target.stamp);
                    StringAssert.Contains("-944628639613478452",target.warning);
                    copy.hideFlags=HideFlags.HideInHierarchy;
                    Assert.Catch(()=>GuidTicket.Trial(copy,projected,full,out _));
                }
                finally { Object.DestroyImmediate(copy); }
            });
        }

        [Test]
        public void GuidRecoveryConfirmationAndEvidence()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new GuidTicket(root,token);
                var backup=System.IO.Path.Combine(ticket.Folder,"before.json");
                var original=System.IO.File.ReadAllText(backup);
                foreach (var kind in new[]{"cancel","ticket","decision","backup","identity","profile","old","count","save","ok"})
                {
                    string active=token,identity="identity",environment="profile";
                    int count=0,backups=0,writes=0;
                    GuidTicket.Recovery Inspect()
                    {
                        string stamp=ticket.Check("project",()=>active,()=>
                        {
                            ticket.CheckEvidence(ticket.After,identity,environment,
                                ticket.Changes.Select(c=>(c.path,c.oldId,c.newId)).ToArray(),(p,id)=>true,id=>false);
                            return GuidTicket.Epoch(false,0,false,count,"same");
                        },null);
                        return new GuidTicket.Recovery {stamp=stamp,summary="3 to 7"};
                    }
                    bool Confirm()=>GuidTicket.ConfirmRecovery(Inspect,msg=>
                    {
                        if (kind=="ticket") active="other";
                        if (kind=="decision") ticket.Publish(ticket.Decision("project","child","older"));
                        if (kind=="backup") System.IO.File.AppendAllText(backup,"!");
                        if (kind=="identity") identity="other";
                        if (kind=="old" || kind=="profile") environment="different-"+kind;
                        if (kind=="count") count++;
                        return kind!="cancel";
                    },text=>{ backups++; if (kind=="save") count++; },(plan,text)=>writes++);
                    if (kind=="ok") Assert.IsTrue(Confirm());
                    else if (kind=="cancel") Assert.IsFalse(Confirm());
                    else Assert.Catch(()=>Confirm(),kind);
                    Assert.AreEqual(kind=="ok"?1:0,writes,kind);
                    Assert.AreEqual(kind=="ok" || kind=="save"?1:0,backups,kind);
                    Assert.AreEqual(kind=="ticket"?"other":token,active);
                    if (kind=="decision") System.IO.File.Delete(ticket.DecisionPath);
                    if (kind=="backup") System.IO.File.WriteAllText(backup,original);
                }
            });
        }

        [Test]
        public void GuidRecoveryFourStepsAndRollback()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new GuidTicket(root,token);
                foreach (string fault in new[]{"before","after","third","verify","none"})
                for (int fail=0;fail<4;fail++)
                {
                    string active=token;
                    var actual=new[]{"three","three","three","three"};
                    var steps=Enumerable.Range(0,4).Select(i=>new EmberBuildSceneRegistry.GuidWrite {
                        Name="stage"+i,Before="three",After="seven",Read=()=>actual[i],
                        Write=()=>
                        {
                            if (i==fail && fault=="before") throw new System.IO.IOException();
                            actual[i]="seven";
                            if (i==fail && fault=="after") throw new System.IO.IOException();
                            if (i==fail && fault=="third") actual[i]="external";
                        },Restore=()=>actual[i]="three"
                    }).ToArray();
                    void Run()=>GuidTicket.RunRecovery(steps,()=>ticket.Check("project",()=>active,()=>"context",null),
                        ()=>
                        {
                            if (fault=="verify") throw new System.IO.IOException();
                            Assert.IsTrue(actual.All(s=>s=="seven"));
                            Assert.IsFalse(EmberBuildSceneRegistry.MaySynchronize(()=>active,false,false));
                        },root);
                    if (fault=="none")
                    {
                        Run();
                        Assert.Catch(()=>Run());
                    }
                    else Assert.Catch(()=>Run());
                    Assert.AreEqual(token,active);
                    Assert.IsNull(ticket.ReadDecision("project"));
                    for (int i=0;i<4;i++) Assert.AreEqual(fault=="none"?"seven":
                        fault=="third" && i==fail?"external":"three",actual[i],fault+" "+i);
                }
            });
        }

        [Test]
        public void GuidKeepDirectoryDiagnostics()
        {
            foreach (bool marked in new[]{false,true})
            WithGuidTicket((root,token)=>
            {
                string active=token;
                int count=1;
                var ticket=new GuidTicket(root,token);
                GuidTicket.KeepReview Live()=>new GuidTicket.KeepReview {marked=marked,warning="marked",
                    stamp=GuidTicket.Epoch(false,0,marked,count,"content")};
                string Read(string known=null)=>GuidTicket.DiagnoseFolder(root,ticket.Folder,"project","child","old",
                    ()=>active,t=>Live(),known);
                StringAssert.Contains("尚未发布",Read());
                Assert.Catch(()=>ticket.KeepReviewed("project","child","old",()=>active,Live,msg=>true,ticket.Publish,
                    ()=>throw new System.IO.IOException("release")));
                var raw=System.IO.File.ReadAllText(ticket.DecisionPath);
                StringAssert.Contains("待重新确认收尾，当前仍匹配后像",Read());
                Assert.AreEqual(Read(),Read(token));
                Assert.Catch(()=>Read("other"));
                active=null;
                StringAssert.Contains("已保留修复并结束，当前仍匹配后像",Read());
                Assert.AreEqual(Read(),Read(token));
                count++;
                StringAssert.Contains(marked?"已变化":"当前仍匹配",Read());
                count--;
                active="other";
                StringAssert.Contains("其他票据",Read());
                active=null;
                var other=GuidTicket.DirectoryFor(root,System.Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(other);
                System.IO.File.WriteAllText(System.IO.Path.Combine(other,"keep.json"),raw);
                Assert.Catch(()=>GuidTicket.DiagnoseFolder(root,other,"project","child","old",()=>active,t=>Live()));
                Assert.AreEqual(raw,System.IO.File.ReadAllText(ticket.DecisionPath));
                void Reject(string bad)
                {
                    System.IO.File.WriteAllText(ticket.DecisionPath,bad);
                    Assert.Catch(()=>Read());
                    Assert.Catch(()=>Read(token));
                    Assert.AreEqual(bad,System.IO.File.ReadAllText(ticket.DecisionPath));
                    Assert.IsNull(active);
                }
                Reject(raw.Replace("child","wrong"));
                if (marked)
                {
                    var type=typeof(GuidTicket).GetNestedType("MarkedDecision",BindingFlags.NonPublic);
                    var wrapper=JsonUtility.FromJson(raw.Replace("child","wrong"),type);
                    var seal=typeof(GuidTicket).GetMethod("SealMarked",BindingFlags.NonPublic|BindingFlags.Static);
                    Reject((string)seal.Invoke(null,new[]{wrapper}));
                }
                System.IO.File.WriteAllText(ticket.DecisionPath,raw);
                System.IO.File.AppendAllText(System.IO.Path.Combine(ticket.Folder,"before.json"),"!");
                Assert.Catch(()=>Read());
                Assert.AreEqual(raw,System.IO.File.ReadAllText(ticket.DecisionPath));
            });
        }

        [Test]
        public void GuidMarkedKeepProjection()
        {
            WithGuidTicket((root,token)=>
            {
                var file=System.IO.Path.Combine(root,"mirror.asset");
                const string id="-944628639613478452";
                const string yaml="%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n"+
                    "  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes:\n  - enabled: 1\n"+
                    "    path: Assets/FakeScene.unity\n    guid: 12345678901234567890123456789012\n"+
                    "  m_configObjects:\n    test.unresolved: {fileID: "+id+", guid: abcdeffedcba12345678901234567890, type: 3}\n";
                EditorBuildSettings Read(string data)
                {
                    System.IO.File.WriteAllText(file,data);
                    var obj=UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(file).Single() as EditorBuildSettings;
                    Assert.IsTrue(obj && !EditorUtility.IsPersistent(obj));
                    return obj;
                }
                var first=Read(yaml);
                try
                {
                    var second=Read(yaml);
                    try
                    {
                        var review=GuidTicket.CompareGlobal(first,second,yaml);
                        StringAssert.Contains(id,review.warning);
                        StringAssert.Contains("未解析",review.warning);
                        Assert.IsTrue(review.marked && review.properties>0);
                        Assert.Catch(()=>GuidTicket.CompareGlobal(first,first,yaml));
                        foreach (var bad in new[]{"0","-944628639613478451","-99999999999999999999",""})
                            Assert.Catch(()=>GuidTicket.CompareGlobal(first,second,yaml.Replace(id,bad)));
                        Assert.Catch(()=>GuidTicket.CompareGlobal(first,second,yaml.Replace("type: 3","type: 1")));
                        second.hideFlags=HideFlags.HideInHierarchy;
                        Assert.Catch(()=>GuidTicket.CompareGlobal(first,second,yaml));
                    }
                    finally { Object.DestroyImmediate(second); }
                    foreach (var data in new[]{yaml.Replace(id,"-944628639613478451"),yaml.Replace("FakeScene","OtherScene"),
                        yaml.Replace("enabled: 1","enabled: 0"),yaml.Replace("abcdef","aaaaaa")})
                    {
                        var changed=Read(data);
                        try { Assert.Catch(()=>GuidTicket.CompareGlobal(first,changed,yaml)); }
                        finally { Object.DestroyImmediate(changed); }
                    }
                }
                finally { Object.DestroyImmediate(first); }
            });
        }

        [Test]
        public void GuidMarkedKeepCompetition()
        {
            foreach (var fault in new[]{"cancel","registry","confirm","move","publish","after","ticket","backup"})
                WithGuidTicket((root,token)=>
                {
                    var ticket=new GuidTicket(root,token);
                    int count=1;
                    string active=token;
                    bool released=false;
                    GuidTicket.KeepReview Sample()=>new GuidTicket.KeepReview { marked=true,warning="warning",
                        stamp=GuidTicket.Epoch(fault=="registry",0,true,count,"same content") };
                    bool Run()=>ticket.KeepReviewed("project","template","older",()=>active,Sample,msg=>
                    {
                        StringAssert.Contains("warning",msg);
                        if (fault=="confirm") count++;
                        if (fault=="ticket") active="other";
                        if (fault=="backup") System.IO.File.AppendAllText(System.IO.Path.Combine(ticket.Folder,"after.json"),"!");
                        return fault!="cancel";
                    },(text,check)=>
                    {
                        if (fault=="publish") throw new System.IO.IOException();
                        ticket.Publish(text,()=>{ if (fault=="move") count++; check(); });
                        if (fault=="after") count++;
                    },()=>released=true);
                    if (fault=="cancel") Assert.IsFalse(Run());
                    else Assert.Catch(()=>Run(),fault);
                    Assert.IsFalse(released,fault);
                    Assert.AreEqual(fault=="after",System.IO.File.Exists(ticket.DecisionPath),fault);
                    Assert.AreEqual(fault=="ticket"?"other":token,active);
                });
        }

        [Test]
        public void GuidMarkedKeepResume()
        {
            WithGuidTicket((root,token)=>
            {
                string active=token;
                int count=1;
                bool marked=true,release=false;
                bool Run(string older="older")
                {
                    var ticket=new GuidTicket(root,token);
                    return ticket.KeepReviewed("project","template",older,()=>active,
                        ()=>new GuidTicket.KeepReview {marked=marked,stamp=GuidTicket.Epoch(false,0,marked,count,"content")},
                        msg=>true,ticket.Publish,()=>{ if (!release) throw new System.IO.IOException(); active=null; });
                }
                var original=new GuidTicket(root,token);
                System.IO.File.WriteAllText(original.DecisionPath,original.Decision("project","template","older"));
                Assert.Catch(()=>Run());
                System.IO.File.Delete(original.DecisionPath);
                Assert.Catch(()=>Run());
                var decision=original.ReadDecision("project");
                StringAssert.Contains("keep-guid-repair-v2",decision);
                Assert.Catch(()=>original.Check("project",()=>active,()=>"undo",null));
                release=true;
                count++;
                Assert.Catch(()=>Run());
                count--;
                Assert.Catch(()=>Run("changed"));
                marked=false;
                Assert.Catch(()=>Run());
                marked=true;
                Assert.AreEqual(token,active);
                Assert.AreEqual(decision,original.ReadDecision("project"));
                System.IO.File.WriteAllText(original.DecisionPath,decision.Replace("keep-guid-repair-v2","keep-guid-repair-v3"));
                Assert.Catch(()=>Run());
                System.IO.File.WriteAllText(original.DecisionPath,decision.Replace("stamp","tampered"));
                Assert.Catch(()=>Run());
                System.IO.File.WriteAllText(original.DecisionPath,decision);
                Assert.IsTrue(Run());
                Assert.IsNull(active);
                Assert.AreEqual(decision,original.ReadDecision("project"));
            });
        }

        [Test]
        public void GuidSerializedProjectionAndUndoOnlyChangeThreeIds()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                var prior=ticket.Before.scenes;
                var next=ticket.After.scenes;
                var asset=System.IO.Path.Combine(root,"projection.asset");
                var yaml="%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1045 &1\nEditorBuildSettings:\n"+
                    "  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_Scenes:\n"+
                    string.Concat(prior.Select(s=>$"  - enabled: {(s.enabled?1:0)}\n    path: {s.path}\n    guid: {s.guid}\n"))+
                    "  m_configObjects: {}\n";
                System.IO.File.WriteAllText(asset,yaml);
                var copy=UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(asset).Single() as EditorBuildSettings;
                Assert.IsNotNull(copy);
                Assert.IsFalse(EditorUtility.IsPersistent(copy));
                Assert.IsEmpty(AssetDatabase.GetAssetPath(copy));
                try
                {
                    EditorBuildSettingsScene[] Read()
                    {
                        using var so=new SerializedObject(copy);
                        var list=so.FindProperty("m_Scenes");
                        return Enumerable.Range(0,list.arraySize).Select(i=>
                        {
                            var item=list.GetArrayElementAtIndex(i);
                            var path=item.FindPropertyRelative("path").stringValue;
                            bool on=item.FindPropertyRelative("enabled").boolValue;
                            var guid=item.FindPropertyRelative("guid").guidValue;
                            return JsonUtility.FromJson<EditorBuildSettingsScene>(
                                $"{{\"m_enabled\":{(on?"true":"false")},\"m_path\":\"{path}\",\"m_guid\":\"{guid}\"}}");
                        }).ToArray();
                    }
                    EmberBuildSceneRegistry.GuidWrite Step(bool undo)=>EmberBuildSceneRegistry.FixtureGuidRows(
                        copy,undo?next:prior,undo?prior:next,ticket.Changes,undo,Read);
                    string before=EditorJsonUtility.ToJson(copy);
                    string expected=before;
                    foreach(var c in ticket.Changes) expected=expected.Replace(c.oldId,c.newId);
                    Assert.AreNotEqual(before,expected);
                    var forward=Step(false);
                    Assert.Throws<System.IO.IOException>(()=>EmberBuildSceneRegistry.RunGuidWrites(
                        new[]{forward},()=>throw new System.IO.IOException("verify fault"),()=>Assert.Fail(),root));
                    Assert.AreEqual(before,EditorJsonUtility.ToJson(copy));
                    Assert.Catch(()=>EmberBuildSceneRegistry.FixtureGuidRows(copy,prior,next,ticket.Changes.Take(2).ToArray(),false,Read));
                    var extra=JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(ticket.After));
                    extra.scenes[1].enabled=true;
                    Assert.Catch(()=>EmberBuildSceneRegistry.FixtureGuidRows(copy,prior,extra.scenes,ticket.Changes,false,Read));
                    Assert.AreEqual(before,EditorJsonUtility.ToJson(copy));
                    EmberBuildSceneRegistry.RunGuidWrites(new[]{forward},()=>{},()=>{},root);
                    Assert.AreEqual(expected,EditorJsonUtility.ToJson(copy));
                    Assert.AreEqual(EmberSceneModeService.Rows(next),EmberSceneModeService.Rows(Read()));
                    var reverse=Step(true);
                    Assert.Throws<System.IO.IOException>(()=>EmberBuildSceneRegistry.RunGuidWrites(
                        new[]{reverse},()=>{},()=>throw new System.IO.IOException("ticket fault"),root,true));
                    Assert.AreEqual(expected,EditorJsonUtility.ToJson(copy));
                    EmberBuildSceneRegistry.RunGuidWrites(new[]{reverse},()=>{},()=>{},root,true);
                    Assert.AreEqual(before,EditorJsonUtility.ToJson(copy));
                    Assert.AreEqual(EmberSceneModeService.Rows(prior),EmberSceneModeService.Rows(Read()));
                    Assert.AreEqual(yaml,System.IO.File.ReadAllText(asset));
                }
                finally { Object.DestroyImmediate(copy); }
            });
        }

        [Test]
        public void GuidDiagnosticReproducesSkippedAssignment()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                var prior=ticket.Before.scenes;
                var next=ticket.After.scenes;
                foreach (var fault in new[]{"skip","callback","path","count","enabled","read","restore"})
                {
                    var rows=prior;
                    int reads=0,persisted=0;
                    string registry="before-sensitive";
                    var global=new EmberBuildSceneRegistry.GuidWrite {
                        Name="全局清单内存",Before=EmberSceneModeService.Rows(prior),After=EmberSceneModeService.Rows(next),
                        Prior=prior,Next=next,ReadRows=()=>
                        {
                            reads++;
                            if (fault=="read" && reads==4) throw new System.IO.IOException("read fault");
                            return rows;
                        },
                        Write=()=>
                        {
                            // 已核本机 setter 的相等比较仅对照数量、开关与路径。
                            if (fault=="skip" && prior.Select(s=>(s.path,s.enabled)).SequenceEqual(next.Select(s=>(s.path,s.enabled)))) return;
                            rows=next;
                            if (fault=="callback" || fault=="restore") rows=prior;
                            if (fault=="count") rows=next.Take(6).ToArray();
                            if (fault=="path" || fault=="enabled")
                            {
                                rows=JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(ticket.After)
                                    .Replace("Test4.unity",fault=="path"?"Moved.unity":"Test4.unity")).scenes;
                                if (fault=="enabled") rows[4].enabled=false;
                            }
                        },
                        Restore=()=>rows=prior
                    };
                    var steps=new[] {
                        new EmberBuildSceneRegistry.GuidWrite {
                            Name="登记",Before=registry,After="after-sensitive",Read=()=>registry,Write=()=>registry="after-sensitive",
                            Restore=()=>{if(fault=="restore")throw new System.IO.IOException("restore fault");registry="before-sensitive";}
                        },
                        global,
                        new EmberBuildSceneRegistry.GuidWrite {
                            Name="磁盘",Before="disk",After="after",Read=()=>"disk",Write=()=>persisted++
                        }
                    };
                    var error=Assert.Catch(()=>EmberBuildSceneRegistry.RunGuidWrites(steps,()=>Assert.Fail(),()=>Assert.Fail(),"fixture"));
                    StringAssert.Contains("Check(2)",error.Message);
                    StringAssert.Contains("attempted=2",error.Message);
                    StringAssert.DoesNotContain("sensitive",error.Message);
                    Assert.Zero(persisted);
                    if (fault=="skip" || fault=="callback")
                    {
                        StringAssert.Contains("行数=7/7 首差=4",error.Message);
                        StringAssert.Contains("仍为前像",error.Message);
                        StringAssert.Contains("回滚终验通过",error.Message);
                        Assert.AreEqual("before-sensitive",registry);
                        Assert.AreSame(prior,rows);
                        Assert.AreEqual(6,reads);
                        if (fault=="skip") TestContext.WriteLine(error.Message);
                    }
                    else if (fault=="restore") StringAssert.Contains("回滚终验失败",error.Message);
                    else if (fault=="read") StringAssert.Contains("读取失败",error.Message);
                    else
                    {
                        StringAssert.Contains("未知第三态",error.Message);
                        StringAssert.Contains(fault=="count"?"行数=7/6 首差=6":"首差=4",error.Message);
                        Assert.AreNotSame(prior,rows);
                    }
                }
            });
        }

        [Test]
        public void ExampleGuidTicketUndoRestoresPriorRows()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                string active=token;
                var state=ticket.After;
                string Check()=>ticket.Check("project",()=>active,()=>state.signature,null);
                Assert.IsTrue(EmberBuildSceneRegistry.ConfirmGuidPlan(Check(),()=>true,Check));
                EmberBuildSceneRegistry.RunGuidWrites(new[]{new EmberBuildSceneRegistry.GuidWrite {
                    Name="rows",Before=EmberSceneModeService.Rows(ticket.After.scenes),
                    After=EmberSceneModeService.Rows(ticket.Before.scenes),Read=()=>EmberSceneModeService.Rows(state.scenes),
                    Write=()=>state=ticket.Before,Restore=()=>state=ticket.After
                }},()=>ticket.Before.VerifyReceipt(state),()=>active=null,ticket.Folder);
                foreach(var c in ticket.Changes) Assert.AreEqual(c.oldId,state.scenes[c.index].guid.ToString());
                StringAssert.Contains("不能证明保留",GuidTicket.DiagnoseFolder(root,ticket.Folder,"project","child","old",()=>active,
                    t=>new GuidTicket.KeepReview {stamp=state.signature},token));
                Assert.IsNull(ticket.ReadDecision("project"));
            });
        }

        [Test]
        public void ExampleGuidTicketLifecycle()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                var rows=ticket.After.scenes;
                var before=ticket.Before.scenes;
                var origins=EmberSceneModeService.CaptureOrigins(rows);
                var saved=EmberSceneModeService.Enrollment(rows);
                var old=ticket.Before.registry;
                var active=token;
                bool Valid(string path,string id)=>rows.Any(s=>s.path==path && s.guid.ToString()==id);
                EditorBuildSettingsScene Resolve(string id,bool on)=>rows.Single(r=>r.guid.ToString()==id && r.enabled==on);
                EditorBuildSettingsScene[] Withdraw()=>EmberBuildSceneRegistry.CheckWithdrawal(active!=null,old,saved,rows,origins,Valid,Resolve);
                string Live()
                {
                    ticket.After.VerifyReceipt(JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(ticket.After)));
                    EmberBuildSceneRegistry.CheckUndoMappings(ticket.Parts[4],"identity","profile",
                        before.Select(r=>(r.path,r.guid.ToString(),r.enabled)).ToArray(),
                        rows.Select(r=>(r.path,r.guid.ToString(),r.enabled)).ToArray(),
                        ticket.Changes.Select(c=>(c.path,c.oldId,c.newId)).ToArray(),Valid,id=>false);
                    return "live";
                }
                Assert.Throws<System.InvalidOperationException>(()=>Withdraw());
                Assert.Throws<System.InvalidOperationException>(()=>EmberBuildSceneRegistry.RequireOlderUndo(active!=null,"old","old"));
                int releases=0;
                bool Finish(bool confirm)=>ticket.Keep("project","child","old",()=>active,Live,msg=>
                {
                    StringAssert.Contains("不能再撤销",msg);
                    foreach(var c in ticket.Changes) StringAssert.Contains(c.ToString(),msg);
                    return confirm;
                },json=>ticket.Publish(json),()=>{releases++;active=null;});
                Assert.IsFalse(Finish(false));
                Assert.IsFalse(System.IO.File.Exists(ticket.DecisionPath));
                Assert.AreEqual(token,active);
                Assert.IsTrue(Finish(true));
                Assert.IsNull(active);
                Assert.AreEqual(1,releases);
                Assert.Catch(()=>Finish(true));
                Assert.AreEqual(1,releases);
                var again=new EmberBuildSceneRegistry.GuidTicket(root,token);
                string ReadHistory(System.Func<string> get)=>GuidTicket.DiagnoseFolder(root,again.Folder,"project",
                    "child","old",()=>active,t=>new GuidTicket.KeepReview { stamp=get() });
                StringAssert.Contains("已保留",ReadHistory(Live));
                StringAssert.Contains("已变化",ReadHistory(()=>throw new System.Exception("mode")));
                Assert.Catch(()=>again.ReadDecision("other"));
                Assert.Catch(()=>again.Publish("duplicate"));
                again.CheckBackups();
                Assert.AreEqual(EmberSceneModeService.Rows(rows),EmberSceneModeService.Rows(Withdraw()));
                Assert.IsFalse(Withdraw()[1].enabled);
                Assert.Throws<System.InvalidOperationException>(()=>EmberBuildSceneRegistry.RequireOlderUndo(false,"old","other"));
                EmberBuildSceneRegistry.RequireOlderUndo(false,"old","old");
                active="new";
                Assert.Throws<System.InvalidOperationException>(()=>Withdraw());
                StringAssert.Contains("其他票据",ReadHistory(Live));
                active=null;
                origins[0].guid="lost";
                Assert.Catch(()=>Withdraw());
                System.IO.File.AppendAllText(ticket.DecisionPath,"bad");
                Assert.Catch(()=>again.ReadDecision("project"));
            });
        }

        [Test]
        public void ExampleGuidTicketRejectsDriftAndMissingEvidence()
        {
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                Assert.Catch(()=>new EmberBuildSceneRegistry.GuidTicket(root,null));
                Assert.Catch(()=>new EmberBuildSceneRegistry.GuidTicket(root,""));
                Assert.Catch(()=>EmberBuildSceneRegistry.GuidTicket.DirectoryFor(root,"../abc"));
                int writes=0;
                foreach(var kind in new[]{"ticket","older","rows","registry","origins","mapping","profile","mode","config"})
                {
                    string env="profile",active=token;
                    var live=JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(ticket.After));
                    bool mapping=true;
                    string Check()
                    {
                        ticket.CheckEvidence(live,"identity",env,ticket.Changes.Select(c=>(c.path,c.oldId,c.newId)).ToArray(),
                            (p,guid)=>mapping,id=>false);
                        return live.signature;
                    }
                    bool prompted=false;
                    Assert.Catch(()=>ticket.Keep("project","child","old",()=>active,Check,msg=>
                    {
                        prompted=true;
                        switch (kind)
                        {
                            case "ticket": active="third"; break;
                            case "rows": live.scenes[1].enabled=true; break;
                            case "registry": live.registryBytes="changed"; break;
                            case "origins": live.registry="changed"; break;
                            case "mapping": mapping=false; break;
                            case "config": case "mode": live.signature=kind; break;
                            default: env="changed-"+kind; break;
                        }
                        return true;
                    },json=>writes++,()=>writes++));
                    Assert.IsTrue(prompted,kind);
                    Assert.AreEqual(0,writes,kind);
                    Assert.AreEqual(kind=="ticket"?"third":token,active);
                }
                var backup=System.IO.Path.Combine(ticket.Folder,"before.json");
                var text=System.IO.File.ReadAllText(backup);
                Assert.Catch(()=>ticket.Keep("project","child","old",()=>token,()=>"live",
                    msg=>{System.IO.File.AppendAllText(backup,"changed");return true;},json=>writes++,()=>writes++));
                Assert.Zero(writes);
                System.IO.File.WriteAllText(backup,text);
                ticket.CheckBackups();
                System.IO.File.Delete(backup);
                Assert.Catch(()=>ticket.CheckBackups());
            });
        }

        [Test]
        public void ExampleGuidTicketFaultsAndRecovery()
        {
            foreach (var fault in new[]{"before","move","published","read","during","released","readback","other"})
            WithGuidTicket((root,token)=>
            {
                var ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                string active=token;
                int releases=0;
                bool readback=false;
                string Read()=>readback?throw new System.IO.IOException("readback"):active;
                bool fail=true;
                void Hit(string where)
                {
                    if (fail && fault==where) throw new System.IO.IOException(fault);
                }
                void Publish(string json)
                {
                    Hit("before");
                    ticket.Publish(json,()=>Hit("move"));
                    Hit("published");
                    if (fault=="other") active="new";
                    if (fault=="read") System.IO.File.AppendAllText(ticket.DecisionPath,"?");
                }
                void Release()
                {
                    Hit("during");
                    releases++;
                    active=null;
                    Hit("released");
                    if (fault=="readback") readback=true;
                }
                bool Run(bool accept)=>ticket.Keep("project","child","old",Read,()=>"live",msg=>accept,Publish,Release);
                Assert.Catch(()=>Run(true),fault);
                ticket=new EmberBuildSceneRegistry.GuidTicket(root,token);
                fail=readback=false;
                string Diagnose()=>GuidTicket.DiagnoseFolder(root,ticket.Folder,"project","child","old",
                    Read,t=>new GuidTicket.KeepReview { stamp="live" });
                if (fault=="read") {Assert.Catch(()=>Diagnose());Assert.AreEqual(token,active);return;}
                if (fault=="other") {StringAssert.Contains("其他票据",Diagnose());Assert.AreEqual("new",active);return;}
                if (active!=null)
                {
                    bool pending=fault=="published" || fault=="during";
                    StringAssert.Contains(pending?"待重新确认":"尚未发布",Diagnose());
                    if (pending) Assert.Catch(()=>ticket.Check("project",Read,()=>"live",null));
                    Assert.IsFalse(Run(false));
                    Assert.AreEqual(token,active);
                    Assert.IsTrue(Run(true));
                }
                StringAssert.Contains("已保留",Diagnose());
                Assert.Catch(()=>Run(true));
                Assert.AreEqual(1,releases);
                ticket.CheckBackups();
            });
        }

        static void WithGuidTicket(System.Action<string,string> run)
        {
            var id=System.Guid.NewGuid().ToString("N");
            var root=System.IO.Path.GetFullPath("Library/EmberTicketFixture-"+id);
            var folder=EmberBuildSceneRegistry.GuidTicket.DirectoryFor(root,id);
            System.IO.Directory.CreateDirectory(folder);
            try
            {
                EditorBuildSettingsScene Row(int i,bool after)
                {
                    var guid=(i+1+(after && i>=4?10:0)).ToString("x32");
                    var json="{\"m_enabled\":"+(i==1?"false":"true")+",\"m_path\":\"Assets/Test"+i+".unity\",\"m_guid\":\""+guid+"\"}";
                    return JsonUtility.FromJson<EditorBuildSettingsScene>(json);
                }
                string Save(string name,bool after)
                {
                    var value=new EmberBuildSceneRegistry.RepairState {
                        registry=name,signature=Hash128.Compute(name).ToString(),registryBytes=name,globalBytes=name,
                        scenes=Enumerable.Range(0,7).Select(i=>Row(i,after)).ToArray()
                    };
                    var json=JsonUtility.ToJson(value);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(folder,name+".json"),json);
                    return Hash128.Compute(json).ToString();
                }
                run(root,string.Join(":",id,Save("before",false),Save("after",true),Hash128.Compute("after").ToString(),
                    EmberBuildSceneRegistry.GuidContextDigest("identity","profile")));
            }
            finally { System.IO.Directory.Delete(root,true); }
        }

        [Test]
        public void ExampleGuidRepairPreservesOrderAndRejectsDrift()
        {
            var rows = new[] { ("Custom","manual",false), ("Play","oldP",false), ("Settings","oldS",true), ("Main","oldM",true) };
            var roles = new[] { ("Main","oldM","newM"), ("Play","oldP","newP"), ("Settings","oldS","newS") };
            var origins = rows.Select((r,i)=>new EmberBuildSceneDeclarations.Origin
                { index=i,guid=r.Item2,enabled=r.Item3 }).ToArray();
            var saved = EmberSceneModeService.Enrollment(rows.Select(r=>(r.Item2,r.Item3)));
            bool Valid(string path,string id) => (path,id) == ("Custom","manual") ||
                new[] { ("Main","newM"), ("Play","newP"), ("Settings","newS") }.Contains((path,id));
            var taken = "";
            EmberBuildSceneRegistry.GuidChange[] Plan() =>
                EmberBuildSceneRegistry.PlanGuidRepair(rows,roles,saved,origins,Valid,id=>id==taken);
            var result = Plan();
            CollectionAssert.AreEqual(new[]{1,2,3},result.Select(r=>r.index));
            CollectionAssert.AreEqual(new[]{"newP","newS","newM"},result.Select(r=>r.newId));
            CollectionAssert.AreEqual(new[]{false,true,true},result.Select(r=>r.enabled));
            Assert.AreEqual("oldP",rows[1].Item2);
            Assert.AreEqual("oldP",origins[1].guid);
            var original = roles;
            roles=original.Take(2).ToArray();
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
            roles=original.Append(("Extra","other","unused")).ToArray();
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
            roles=original.ToArray();
            roles[0]=("Main","oldM","otherGroup");
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
            roles=original;
            taken="oldS";
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
            taken="";
            origins[1].enabled=true;
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
            origins[1].enabled=false;
            rows[1]=("Play","newP",false);
            origins[1].guid="newP";
            saved=EmberSceneModeService.Enrollment(rows.Select(r=>(r.Item2,r.Item3)));
            Assert.Throws<System.InvalidOperationException>(()=>Plan());
        }

        [Test]
        public void ExampleGuidRepairRequiresEditingSealAndNoImplicitRebind()
        {
            var c = new TemplateInfo { id="child",parentId="parent",version="1.0.0",contentHash="a",versionedContentHash="a" };
            EmberProjectSetup.RequireEditingSeal(c,"1.0.0","a");
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberProjectSetup.RequireEditingSeal(c,"1.0.1","a"));
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberProjectSetup.RequireEditingSeal(c,"1.0.0","b"));
            c.parentId="";
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberProjectSetup.RequireEditingSeal(c,"1.0.0","a"));
            var stale=new EditorBuildSettingsScene("Assets/Example.unity",false);
            var merged=EmberBuildSceneRegistry.Merge(new[]{stale},new[]{stale.path},"");
            Assert.AreSame(stale,merged.Single());
            Assert.IsFalse(merged.Single().enabled);
        }

        [Test]
        public void ExampleGuidRepairCancellationAndReceiptTampering()
        {
            int captures=0;
            Assert.IsFalse(EmberBuildSceneRegistry.ConfirmGuidPlan("before",()=>false,()=>{ captures++; return "before"; }));
            Assert.Zero(captures);
            Assert.Throws<System.InvalidOperationException>(()=>
                EmberBuildSceneRegistry.ConfirmGuidPlan("before",()=>true,()=>"changed"));
            var state=new EmberBuildSceneRegistry.RepairState
            {
                registry="original",signature="valid",registryBytes="registry",globalBytes="global",
                scenes=new[]{new EditorBuildSettingsScene("Assets/Example.unity",false)}
            };
            var copy=JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(JsonUtility.ToJson(state));
            state.VerifyReceipt(copy);
            copy.scenes[0].enabled=true;
            Assert.Throws<System.IO.IOException>(()=>state.VerifyReceipt(copy));
            copy.scenes[0].enabled=false;
            copy.registryBytes="edited";
            Assert.Throws<System.IO.IOException>(()=>state.VerifyReceipt(copy));
        }

        [Test]
        public void ExampleGuidRepairRollbackAndIndependentReceipts()
        {
            // 旧票的后像即使偶然相同，新票仍有优先权。
            Assert.Throws<System.InvalidOperationException>(()=>
                EmberBuildSceneRegistry.RequireOlderUndo(true,"same","same"));
            var prior=new[]{("A","oldA",true),("B","oldB",false),("manual","extra",true),("C","oldC",true)};
            var current=new[]{("A","newA",true),("B","newB",false),("manual","extra",true),("C","newC",true)};
            var roles=new[]{("A","oldA","newA"),("B","oldB","newB"),("C","oldC","newC")};
            string digest=EmberBuildSceneRegistry.GuidContextDigest("seal","profile");
            void Check(string seal,string profile,string invalid="",bool occupied=false) =>
                EmberBuildSceneRegistry.CheckUndoMappings(digest,seal,profile,prior,current,roles,
                    (path,id)=>path!=invalid,id=>occupied);
            Assert.Throws<System.InvalidOperationException>(()=>Check("other","profile"));
            Assert.Throws<System.InvalidOperationException>(()=>Check("seal","different"));
            Assert.Throws<System.IO.IOException>(()=>Check("seal","profile","manual"));
            Assert.Throws<System.IO.IOException>(()=>Check("seal","profile","",true));
            Check("seal","profile");
            EmberBuildSceneRegistry.RequireOlderUndo(false,"same","same");
            Assert.Throws<System.InvalidOperationException>(()=>
                EmberBuildSceneRegistry.RequireOlderUndo(false,"same","edited"));
        }

        [Test]
        public void ExampleGuidRepairParentBindingRejectsForgedChain()
        {
            var child=new TemplateInfo { parentId="P",parentVersion="1",parentContentHash="old" };
            var parent=new TemplateInfo { id="P",version="2",contentHash="new",versionedContentHash="new" };
            var snapshot=new EmberTemplateBaselineManifest { templateId="P",templateVersion="1",treeHash="old" };
            var incoming=new EmberTemplateBaselineManifest { templateId="P",templateVersion="2",treeHash="new" };
            void Check()=>EmberProjectSetup.RequireGuidRepairParent(child,parent,snapshot,incoming);
            Check();
            child.parentId="other";
            Assert.Throws<System.IO.InvalidDataException>(()=>Check());
            child.parentId="P";
            snapshot.treeHash="wrong";
            Assert.Throws<System.IO.InvalidDataException>(()=>Check());
            snapshot.treeHash="old";
            parent.versionedContentHash="other";
            Assert.Throws<System.IO.InvalidDataException>(()=>Check());
        }

        [Test]
        public void ExampleGuidRepairPreservesExternalChangesAtEveryStage()
        {
            foreach(bool undo in new[]{false,true})
            {
                string start=undo?"new":"old", end=undo?"old":"new";
                // 四项与生产顺序一致：登记内存、清单内存、登记盘、清单盘。
                for(int failure=0;failure<6;failure++)
                for(int edited=-1;edited<4;edited++)
                {
                    var live=Enumerable.Repeat(start,4).ToArray();
                    var ticket=undo?"receipt":"";
                    void Inject(int phase)
                    {
                        if (phase!=failure) return;
                        if (edited>=0) live[edited]="external";
                        if (edited<0 || phase==5) throw new System.IO.IOException();
                    }
                    var steps=Enumerable.Range(0,4).Select(i=>new EmberBuildSceneRegistry.GuidWrite
                    {
                        Name=i.ToString(), Before=start, After=end, Read=()=>live[i],
                        Write=()=>{live[i]=end; Inject(i);},
                        Restore=()=>live[i]=start
                    }).ToArray();
                    void Run()=>EmberBuildSceneRegistry.RunGuidWrites(steps,()=>Inject(4),
                        ()=>{Inject(5);ticket=undo?"":"receipt";},"fixture");
                    if (edited<0) Assert.Throws<System.IO.IOException>(()=>Run());
                    else Assert.Throws<System.AggregateException>(()=>Run());
                    for(int i=0;i<live.Length;i++) Assert.AreEqual(i==edited?"external":start,live[i]);
                    Assert.AreEqual(undo?"receipt":"",ticket);
                }
            }
        }

        [Test]
        public void LegacyDerivedStructureAllowsMinorAndMajorOnly()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberLegacyStructure-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            var assets = root + "/Assets";
            try
            {
                System.IO.Directory.CreateDirectory(assets);
                var child = new TemplateInfo { schemaVersion = 2,id = "fixture",parentId = "legacy",version = "1.2.3" };
                System.IO.File.WriteAllText(assets + "/text.txt","original");
                var baseline = EmberTemplateBaseline.Capture(assets,child);
                child.versionedContentHash = baseline.treeHash;
                EmberTemplateBaseline.WriteSeal(root,baseline);
                System.IO.File.WriteAllText(assets + "/new.txt","new");
                child.contentHash = EmberProjectSetup.ComputeTemplateContentHash(assets);
                TemplateSealCheck Check(int field) => EmberTemplateInheritanceEngine.ValidateSealStructureChange(child,
                    EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,field),root,assets);
                var patch = Check(2);
                Assert.IsTrue(patch.Blocked);
                Assert.IsFalse(Check(1).Blocked);
                Assert.IsFalse(Check(0).Blocked);
                Assert.IsTrue(EmberTemplateDevelopmentPanel.CanSealBeyondPatch(child,patch));
                Assert.IsFalse(EmberTemplateDevelopmentPanel.CanSealBeyondPatch(child,null));
                System.IO.Directory.CreateDirectory(assets + "/Game/Config");
                System.IO.File.WriteAllText(assets + "/" + EmberSceneMigration.Manifest,"{}");
                child.contentHash = EmberProjectSetup.ComputeTemplateContentHash(assets);
                var guarded = Check(2);
                Assert.IsTrue(guarded.Blocked);
                Assert.IsFalse(EmberTemplateDevelopmentPanel.CanSealBeyondPatch(child,guarded));
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true); }
        }

        [Test]
        public void MaintenanceDraftLifecycleAndAncestorBoundaries()
        {
            foreach (string id in new[]{"ui-game","hidden-object","visual-novel"})
            {
                var ancestor = new TemplateInfo { id = "base", version = "1.0.1", contentHash = "a", versionedContentHash = "a" };
                var parent = id != "hidden-object" ? ancestor : new TemplateInfo { id = "ui-game", version = "1.0.1",
                    contentHash = "p", versionedContentHash = "p", parentId = "base", parentVersion = ancestor.version,
                    parentContentHash = ancestor.contentHash };
                var old = new EmberTemplateBaselineManifest { templateId = parent.id, treeHash = parent.contentHash };
                var state = new EmberSceneMigration { project = id, template = id, factory = "Game/f.cs",
                    example = new[]{"demo"}, production = new[]{"main"}, states = new[]{"state"} };
                var seal = new EmberTemplateBaselineManifest { templateId = id,templateVersion = "1.0.1",hashVersion = 1 };
                seal.directories.Add("Game");
                foreach (var path in new[]{"Game/UI.cs","Game/config.json","Game/text.txt","Game/f.cs","Game/text.txt.meta","main","state"})
                    seal.files.Add(new EmberTemplateBaselineFile { path = path,hash = "original",guid = "stable" });
                seal.treeHash = EmberTemplateBaseline.ComputeManifestTree(seal,1);
                var child = new TemplateInfo { schemaVersion = 2,id = id,version = seal.templateVersion,
                    contentHash = seal.treeHash,versionedContentHash = seal.treeHash,parentId = parent.id,parentVersion = parent.version,
                    parentContentHash = parent.contentHash };
                var declaration = new TemplateMigrationDeclaration { id = typeof(EmberSceneMigration).FullName,version = 1,
                    templateId = id,introducedIn = child.version,targetContentHash = seal.treeHash,
                    fromVersion = "1.0.0", fromSealHash = new string('a',32),manifestSha256 = new string('B',64),
                    factorySha256 = new string('C',64),structureSha256 = new string('D',64) };
                child.migrations.Add(declaration);
                EmberProjectSetup.VerifyMaintenanceDeclaration(child);
                declaration.structureSha256 = null;
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceDeclaration(child));
                declaration.structureSha256 = new string('D',64);
                declaration.targetContentHash = new string('b',32);
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceDeclaration(child));
                declaration.targetContentHash = seal.treeHash;
                string originalParent = JsonUtility.ToJson(parent);
                string originalDeclaration = JsonUtility.ToJson(declaration);
                EmberProjectSetup.VerifyMaintenanceEdge(child,parent,old);
                if (id == "hidden-object")
                {
                    var upstream = new EmberTemplateBaselineManifest { templateId = "base",treeHash = "a" };
                    EmberProjectSetup.VerifyMaintenanceEdge(parent,ancestor,upstream);
                    ancestor.contentHash = "changed";
                    Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceEdge(parent,ancestor,upstream));
                    ancestor.contentHash = "a";
                }
                var current = JsonUtility.FromJson<EmberTemplateBaselineManifest>(JsonUtility.ToJson(seal));
                void Verify() => EmberProjectSetup.VerifyMaintenanceContent(child,seal,current,state);
                Verify();
                foreach (string text in new[]{"revision-1","revision-2","revision-2"})
                {
                    current.files[id == "visual-novel" ? 2 : id == "ui-game" ? 0 : 1].hash = text;
                    current.treeHash = EmberTemplateBaseline.ComputeManifestTree(current,1);
                    Verify();
                    var saved = EmberTemplateInheritanceEngine.BuildSavedMetadata(child,id,"",current.treeHash);
                    Assert.AreEqual(child.version,saved.version);
                    Assert.AreEqual(seal.treeHash,saved.versionedContentHash);
                    Assert.AreEqual(old.treeHash,saved.parentContentHash);
                    Assert.AreEqual(originalDeclaration,JsonUtility.ToJson(saved.migrations.Single()));

                    child = saved;
                }
                Assert.AreEqual(originalParent,JsonUtility.ToJson(parent));
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceContent(child,null,current,state));
                foreach (var file in current.files.Skip(3))
                {
                    file.hash = "changed";
                    Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                    file.hash = "original";
                }
                current.files[0].guid = "foreign";
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                current.files[0].guid = "stable";
                current.files.Add(new EmberTemplateBaselineFile { path = "Game/new.png" });
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                current.files.RemoveAt(current.files.Count-1);
                var added = new EmberTemplateBaselineFile { path = "Game/reading.csv", guid = new string('a',32) };
                var meta = new EmberTemplateBaselineFile { path = added.path + ".meta", guid = added.guid };
                current.files.Add(added);
                current.files.Add(meta);
                Verify();
                meta.guid = new string('b',32);
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                meta.guid = added.guid;
                current.directories.Add("Game/New");
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                current.directories.Remove("Game/New");
                current.files.Add(new EmberTemplateBaselineFile { path = "Game/same.cs", guid = added.guid });
                current.files.Add(new EmberTemplateBaselineFile { path = "Game/same.cs.meta", guid = added.guid });
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                current.files.RemoveRange(current.files.Count - 4, 4);
                state.project = "other";
                Assert.Throws<System.IO.InvalidDataException>(() => Verify());
                state.project = id;
                var bumped = EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,2);
                EmberProjectSetup.VerifyMaintenanceVersion(child,bumped);
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceVersion(child,
                    EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,1)));
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceVersion(bumped,
                    EmberTemplateInheritanceEngine.BuildBumpedMetadata(bumped,2)));

                current.templateVersion = bumped.version;
                EmberProjectSetup.VerifyMaintenanceContent(bumped,current,current,state);
                EmberProjectSetup.VerifyMaintenanceEdge(bumped,parent,old);
                parent.version = "1.0.2";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceEdge(bumped,parent,old));
                EmberProjectSetup.VerifyMaintenanceEdge(bumped,parent,old,true);
                parent.versionedContentHash = parent.contentHash = "new";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.VerifyMaintenanceEdge(bumped,parent,old,true));
            }
        }

        [Test]
        public void DerivedReviewRequiresExactCandidateAndNoStaleChoices()
        {
            EmberTemplateBaselineManifest Tree(string hash) => new EmberTemplateBaselineManifest
            { files = { new EmberTemplateBaselineFile { path = "Game/state.cs", hash = hash } } };
            foreach (var choice in new[] { "parent", "keep", "manual" })
            {
                var rows = new System.Collections.Generic.List<EmberOperationDifference>();
                var blockers = new System.Collections.Generic.List<string>();
                EmberProjectSetup.DerivedChoices(Tree("old"), Tree("incoming"), Tree("child"), Tree("custom"),
                    new[] { new EmberOperationChoice { path = "Game/state.cs", choice = choice } }, rows, blockers);
                Assert.IsTrue(rows.Single().conflict);
                Assert.AreEqual("custom",rows.Single().candidateHash);
                Assert.AreEqual(choice == "manual",blockers.Count == 0);
            }
        }

        [Test]
        public void DerivedFactoryRejectsParentAndDuplicates()
        {
            var plan = new EmberSceneMigration { template = "child", factory = "Game/f.cs", legacyVersion = "1.0.0", legacyContentHash = "h" };
            var script = new System.Collections.Generic.KeyValuePair<string,string>(plan.factory,
                "[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] private static void Register() { EmberSceneModeBootstrap.RegisterFactoriesWithLegacy(\"child\",1,Create,\"child/1.0.0/h\",CreateLegacy); }");
            EmberProjectSetup.RequireDerivedFactory(plan,new[] { script });
            Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedFactory(plan,new[] { script,script }));
            foreach (var bad in new[] { "//" + script.Value, script.Value.Replace("child/1.0.0/h","parent/1.0.0/h") + " const string LEGACY_ID = \"child/1.0.0/h\";" })
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedFactory(plan,
                    new[] { new System.Collections.Generic.KeyValuePair<string,string>(plan.factory,bad) }));
            plan.template = "parent";
            Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedFactory(plan,new[] { script }));
        }

        [Test]
        public void MigrationSettingsRejectUnknownWritesAndChangedBackups()
        {
            var root=System.IO.Path.GetFullPath("Library/EmberJournalFixture-"+System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            System.IO.Directory.CreateDirectory(root);
            try
            {
                string file=root+"/settings",backup=root+"/backup";
                System.IO.File.WriteAllText(backup,"before");
                var item=new EmberSceneMigrationJournal.Item { path=file,before=EmberSceneMigrationJournal.Digest(backup) };
                void Restore(string known)=>EmberSceneMigrationJournal.RestoreFile(item,backup,known);
                System.IO.File.WriteAllText(file,"external-before");
                Assert.Throws<System.IO.IOException>(()=>Restore(null));
                Assert.AreEqual("external-before",System.IO.File.ReadAllText(file));
                System.IO.File.WriteAllText(file,"written");
                string written=EmberSceneMigrationJournal.Digest(file);
                System.IO.File.WriteAllText(file,"external-during");
                Assert.Throws<System.IO.IOException>(()=>Restore(written));
                Assert.AreEqual("external-during",System.IO.File.ReadAllText(file));
                System.IO.File.WriteAllText(file,"written");
                System.IO.File.WriteAllText(backup,"changed");
                Assert.Throws<System.IO.IOException>(()=>Restore(written));
                Assert.AreEqual("written",System.IO.File.ReadAllText(file));
                System.IO.File.WriteAllText(backup,"before");
                string ticket="external";
                Assert.Throws<System.IO.IOException>(()=>EmberProjectSetup.FinishSceneInstall(
                    ()=>{},()=>{},()=>EmberSceneMigrationJournal.PublishTicket("prior","new",()=>ticket,x=>ticket=x),
                    ()=>Restore(written)));
                Assert.AreEqual("external",ticket);
                Assert.AreEqual("before",System.IO.File.ReadAllText(file));
                Assert.Throws<System.IO.IOException>(()=>EmberSceneMigrationJournal.PublishTicket(
                    "external","new",()=>ticket,x=>ticket="third"));
                Assert.AreEqual("third",ticket);
                EmberSceneMigrationJournal.PublishTicket("third","new",()=>ticket,x=>ticket=x);
                Assert.AreEqual("new",ticket);
                string memory="post";
                EmberSceneMigrationJournal.RestoreKnown("registry","pre","post",()=>memory,()=>memory="pre");
                Assert.AreEqual("pre",memory);
                EmberSceneMigrationJournal.RestoreKnown("registry","post","pre",()=>memory,()=>memory="post");
                Assert.AreEqual("post",memory);
                memory="external";
                Assert.Throws<System.IO.IOException>(()=>EmberSceneMigrationJournal.RestoreKnown(
                    "registry","pre","post",()=>memory,()=>memory="pre"));
                Assert.AreEqual("external",memory);
            }
            finally { System.IO.Directory.Delete(root,true); }
        }

        [Test]
        public void SceneInstallFaultsRestoreFullTransaction()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberInstallFixture-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            Assert.IsEmpty(Ember.UPMManager.Editor.EmberProjectOperationGate.Owner);
            Assert.IsNull(EmberProjectOperationService.TestRoot);
            EmberProjectOperationService.TestRoot = root + "/gate";
            try
            {
                string live = root + "/live";
                System.IO.Directory.CreateDirectory(live);
                var names = new[] { "business", "baseline", "record", "manifest" };
                foreach (string name in names.Concat(new[]{"profile","local","settings","ticket"}))
                    System.IO.File.WriteAllText(live + "/" + name,"old");
                var old = EmberTemplateRawTree.Capture(live);
                for (int fault = -1; fault <= 6; fault++)
                {
                    string stage = root + "/stage" + fault;
                    System.IO.Directory.CreateDirectory(stage);
                    var targets = names.Select(name =>
                    {
                        System.IO.File.WriteAllText(stage + "/" + name,"new");
                        return new TemplateTransactionTarget(stage + "/" + name,live + "/" + name);
                    }).ToArray();
                    bool hit = false;
                    void Inject(int index)
                    {
                        if (fault != index) return;
                        hit = true;
                        throw new System.IO.IOException("fault " + index);
                    }
                    var options = EmberTemplateCommitOptions.ForConsumerReplacement(stage,2);
                    options.FinalValidation = () => EmberProjectSetup.FinishSceneInstall(
                        () => { System.IO.File.WriteAllText(live + "/settings","new"); Inject(4); },
                        () => Inject(5), () => Inject(6),
                        () => System.IO.File.WriteAllText(live + "/settings","old"));
                    Assert.Catch(() => EmberTemplateTransaction.CommitPreparedTargets(targets,Inject,options,() => Inject(-1)));
                    Assert.IsTrue(hit,"fault " + fault);
                    old.Verify(live);
                }
            }
            finally
            {
                EmberProjectOperationService.TestRoot = null;
                if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true);
            }
        }

        [Test]
        public void DerivedFiveTargetsRejectDriftRollbackThenRestore()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberDerivedFixture-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            void Write(string path,int i,string content)
            {
                if (i < 2) { System.IO.Directory.CreateDirectory(path); path += "/item"; }
                System.IO.File.WriteAllText(path,content);
            }
            string live = root + "/live", stage = root + "/stage";
            try
            {
                System.IO.Directory.CreateDirectory(live);
                System.IO.Directory.CreateDirectory(stage);
                var targets = Enumerable.Range(0,5).Select(i =>
                {
                    Write(live + "/" + i,i,"old");
                    Write(stage + "/" + i,i,"candidate");
                    return new TemplateTransactionTarget(stage + "/" + i,live + "/" + i);
                }).ToArray();
                var old = EmberTemplateRawTree.Capture(live);
                void Commit(System.Action<int> fault = null,System.Action check = null) =>
                    EmberTemplateTransaction.CommitPreparedTargets(targets,fault,
                        EmberTemplateCommitOptions.ForConsumerReplacement(stage,2),check);
                Assert.Throws<System.IO.IOException>(() => Commit(null,() => throw new System.IO.IOException("stale")));
                old.Verify(live);
                bool injected = false;
                Assert.Catch(() => Commit(i => { if (i == 3) { injected = true; throw new System.IO.IOException("fault"); } }));
                Assert.IsTrue(injected);
                old.Verify(live);
                for (int i = 0; i < 5; i++) Write(stage + "/" + i,i,"candidate");
                var after = EmberTemplateRawTree.Capture(stage);
                Commit();
                after.Verify(live);
                Assert.Catch(() => Commit());
                after.Verify(live);
                for (int i = 0; i < 5; i++) Write(stage + "/" + i,i,"old");
                Write(live + "/3",3,"external");
                Assert.Catch(() => Commit(null,() => after.Verify(live)));
                Assert.AreEqual("external",System.IO.File.ReadAllText(live + "/3"));
                Write(live + "/3",3,"candidate");
                Commit(null,() => after.Verify(live));
                old.Verify(live);
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true); }
        }

        [Test]
        public void LegacyPopupRequiresUnconditionalShowAndPairedPauseRelease()
        {
            const string popup = "EUIManager.Instance.ShowPopup(GamePages.EUISettingPage, args);";
            const string paused = @"class GameSettingsState : SettingsState {
                private PlayerPauseRequest _worldPause;
                protected override void OnSettingsEnter(object args) {
                    if (EmberModuleCollector.Instance.TryGetModule<PlayerModule>(out var player) && player.HasSession)
                        _worldPause = player.Pause();
                    " + popup + @"
                }
                protected override void OnSettingsExit() {
                    _worldPause?.Dispose(); _worldPause = null;
                    EUIManager.Instance.CloseAllPopups();
                }
            }";
            Assert.IsTrue(EmberProjectSetup.IsLegacySettingsPopup("void OnSettingsEnter(object args){" + popup + "}"));
            Assert.IsTrue(EmberProjectSetup.IsLegacySettingsPopup(paused));
            Assert.IsFalse(EmberProjectSetup.IsLegacySettingsPopup(paused.Replace(popup, "if (player.HasSession) " + popup)));
            Assert.IsFalse(EmberProjectSetup.IsLegacySettingsPopup(paused.Replace("_worldPause?.Dispose();", "")));
            Assert.IsFalse(EmberProjectSetup.IsLegacySettingsPopup(paused.Replace(" && player.HasSession", "")));
        }

        [Test]
        public void DerivedAuthenticatedCandidateAndLegacyProof() => CheckCandidate(false);

        [Test]
        public void MaintenanceThreeTargetSaveAndRetainedSeal()
        {
            Assert.IsEmpty(Ember.UPMManager.Editor.EmberProjectOperationGate.Owner);
            Assert.IsNull(EmberProjectOperationService.TestRoot);
            // 仅合成数据，无真实操作日志。每次事务都走正式门禁，但不扫描主仓的历史操作。
            EmberProjectOperationService.TestRoot = System.IO.Path.GetFullPath("Library/EmberFixtureJournal-" + System.Guid.NewGuid().ToString("N"));
            try { CheckCandidate(true); }
            finally { EmberProjectOperationService.TestRoot = null; }
        }

        [Test]
        public void FirstDerivedRelocationRequiresExactRawProof() => CheckCandidate(false,true);

        void CheckCandidate(bool maintenance,bool relocate=false)
        {
            string root = System.IO.Path.GetFullPath("Library/EmberDerivedProof-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            var plan = new EmberSceneMigration { template = "child", project = "child", legacyVersion = "1.0.0",
                oldSettings = EmberSettingsPresentation.Popup, startup = "Game/Scenes/FrameworkScene.unity",
                config = "Game/Config/EmberSceneModeConfig.asset", factory = "Game/State/Factory.cs",
                states = new[]{"Init","Main","Gameplay","Settings"}.Select(x => "Game/State/Game" + x + "State.cs").ToArray(),
                production = new[]{"Main","Gameplay","Settings"}.Select(x => "Game/Scenes/" + x + "Scene.unity").ToArray(),
                example = new[]{"Main","Gameplay","Settings"}.Select(x => "Game/Scenes/Example" + x + "Scene.unity").ToArray() };
            string Add(string p,string text)
            {
                var guid = System.Guid.NewGuid().ToString("N");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(root + "/" + p));
                System.IO.File.WriteAllText(root + "/" + p,text);
                System.IO.File.WriteAllText(root + "/" + p + ".meta","guid: " + guid + "\n");
                return guid;
            }
            try
            {
                string launcher = "--- !u!114 &1\n  m_Enabled: 1\n  m_Script: {fileID: 11500000, guid: d022a8ad038e1dd4393ca7c34fa37933, type: 3}\n";
                Add(plan.startup,launcher);
                Add("Game/Story.txt","chapter 1");
                foreach (var role in plan.production) Add(role,"original");
                foreach (var state in plan.states)
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(state);
                    Add(state,"class " + name + ":" + name.Substring(4) + " {" + (name == "GameSettingsState"
                        ? "void OnSettingsEnter(object args){ EUIManager.Instance.ShowPopup(GamePages.EUISettingPage, args); }" : "") + "}");
                }
                EmberProjectSetup.RequireDerivedLegacy(root,plan);
                plan.oldSettings = EmberSettingsPresentation.Additive;
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedLegacy(root,plan));
                plan.oldSettings = EmberSettingsPresentation.Popup;
                System.Array.Reverse(plan.states);
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedLegacy(root,plan));
                System.Array.Reverse(plan.states);
                var child = new TemplateInfo { schemaVersion = 2, id = "child", version = "1.0.0", parentId = "parent" };
                var prior = EmberTemplateBaseline.Capture(root,child);
                if (relocate) EmberTemplateTransaction.CopyDirectory(root,root+"-prior");
                child.contentHash = child.versionedContentHash = plan.legacyContentHash = prior.treeHash;
                foreach (var role in plan.example) Add(role,"example");
                string factory = "[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] private static void Register() { EmberSceneModeBootstrap.RegisterFactoriesWithLegacy(\"child\",1,Create,\"" + plan.LegacyId + "\",CreateLegacy); }";
                Add(plan.factory,factory);
                EmberProjectSetup.RequireDerivedFactory(plan,new[] { new System.Collections.Generic.KeyValuePair<string,string>(plan.factory,factory) });
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    plan.legacyFactorySha256 = System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(factory))).Replace("-","");
                string Group(string label,string[] paths) => "  " + label + ":\n" + string.Concat(paths.Select((p,i) =>
                    "    " + new[]{"Main","Gameplay","Settings"}[i] + ":\n      _sceneAsset: {fileID: 102900000, guid: " +
                    EmberProjectSetup.ReadAssetGuid(root + "/" + p + ".meta") + ", type: 3}\n      _sceneName: " +
                    System.IO.Path.GetFileNameWithoutExtension(p) + "\n")) + "    Presentation: 1\n";
                string config = Add(plan.config,"  Schema: 1\n  ProjectId: child\n  Mode: 0\n" + Group("Example",plan.example) + Group("Production",plan.production));
                launcher += "  _modeRequired: 1\n  _modeSchema: 1\n  _modeProject: child\n  _modeConfig: {fileID: 11400000, guid: " + config + ", type: 2}\n";
                EmberProjectSetup.RequireDerivedLauncher(launcher,"child",config);
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedLauncher(launcher.Replace("m_Enabled: 1","m_Enabled: 0"),"child",config));
                System.IO.File.WriteAllText(root + "/" + plan.startup,launcher);
                Add(EmberSceneMigration.Manifest,JsonUtility.ToJson(plan));
                var parent = new TemplateInfo { id = "parent",version = "1.1.0",contentHash = "p",versionedContentHash = "p" };
                if (relocate)
                {
                    CheckRelocation(root,plan,parent,child,prior);
                    return;
                }
                var next = EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,2);
                next.parentVersion = parent.version;
                next.parentContentHash = parent.contentHash;
                next.contentHash = null;
                var candidate = EmberTemplateBaseline.Capture(root,next);
                next.contentHash = next.versionedContentHash = candidate.treeHash;
                var decl = EmberSceneMigration.Bind(root,prior,candidate,new System.Collections.Generic.List<string>());
                next.migrations.Add(decl);
                EmberSceneMigration.GuardParent(parent,child,next,prior,candidate,root);
                EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root);
                if (maintenance) { CheckSavedDraft(root,next,plan); return; }
                prior.templateVersion = "0.9.9";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root));
                prior.templateVersion = child.version;
                string oldHash = prior.treeHash;
                prior.treeHash = "mismatch";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root));
                prior.treeHash = oldHash;
                next.version = candidate.templateVersion = "1.0.2";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root));
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root,root));
                next.version = candidate.templateVersion = "1.0.1";
                decl.structureSha256 = new string('A',64);
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.CheckDerivedDeclaration(next,prior,candidate,root));
                parent.id = "drift";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberSceneMigration.GuardParent(parent,child,next,prior,candidate,root));
            }
            finally
            {
                if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true);
                if (relocate)
                    foreach (string suffix in new[]{"-prior","-parent","-local","-stage"})
                        if (System.IO.Directory.Exists(root+suffix)) System.IO.Directory.Delete(root+suffix,true);
            }
        }

        static void CheckRelocation(string source,EmberSceneMigration plan,TemplateInfo parent,
            TemplateInfo child,EmberTemplateBaselineManifest prior)
        {
            var old=source+"-prior";
            var skeleton=source+"-parent";
            var local=source+"-local";
            var stage=source+"-stage";
            string game=plan.production[1],example=plan.example[1];
            void Write(string dir,string path,string text)=>System.IO.File.WriteAllText(dir+"/"+path,text);
            string Read(string dir,string path)=>System.IO.File.ReadAllText(dir+"/"+path);
            Write(source,game,"clean\n");
            Write(source,example,Read(old,game));
            EmberTemplateTransaction.CopyDirectory(source,skeleton);
            var mapping=JsonUtility.FromJson<EmberSceneMigration>(JsonUtility.ToJson(plan));
            mapping.template=mapping.project=parent.id;
            Write(skeleton,EmberSceneMigration.Manifest,JsonUtility.ToJson(mapping));
            Write(skeleton,mapping.config,Read(source,mapping.config).Replace("ProjectId: child","ProjectId: parent"));
            foreach (var role in mapping.example)
            {
                var guid=EmberProjectSetup.ReadAssetGuid(skeleton+"/"+role+".meta");
                var fresh=System.Guid.NewGuid().ToString("N");
                Write(skeleton,role+".meta",Read(skeleton,role+".meta").Replace(guid,fresh));
                Write(skeleton,mapping.config,Read(skeleton,mapping.config).Replace(guid,fresh));
            }
            parent.contentHash=null;
            parent.contentHash=parent.versionedContentHash=EmberTemplateBaseline.Capture(skeleton,parent).treeHash;
            var target=EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,2);
            target.parentVersion=parent.version;
            target.parentContentHash=parent.contentHash;
            target.contentHash=null;
            var current=EmberTemplateBaseline.Capture(source,target);
            target.contentHash=target.versionedContentHash=current.treeHash;
            var expected=EmberSceneMigration.BindDerived(source,old,skeleton,target,prior,current,out var moved,out var evidence);
            Assert.AreEqual(game,moved);
            StringAssert.Contains("scene-relocation-v1",evidence);
            target.migrations.Add(expected);
            void Guard()=>EmberSceneMigration.GuardFirstDerived(parent,child,target,prior,current,source,old,skeleton);
            Guard();
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberSceneMigration.GuardParent(parent,child,target,prior,current,source));
            var normal=EmberSceneMigration.Bind(source,prior,current,new System.Collections.Generic.List<string>());
            Assert.AreNotEqual(normal.structureSha256,expected.structureSha256);
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberSceneMigration.RequireDeclaration(normal,JsonUtility.ToJson(expected)));
            void Reject(string path,string text)
            {
                var before=Read(source,path);
                Write(source,path,text);
                Assert.Catch(()=>Guard());
                Write(source,path,before);
            }
            var mapped=Read(source,EmberSceneMigration.Manifest);
            var so=Read(source,plan.config);
            var childGuid=EmberProjectSetup.ReadAssetGuid(source+"/"+example+".meta");
            var parentGuid=EmberProjectSetup.ReadAssetGuid(skeleton+"/"+example+".meta");
            var meta=Read(source,example+".meta");
            void RejectMapping()
            {
                var changed=JsonUtility.FromJson<TemplateInfo>(JsonUtility.ToJson(target));
                changed.contentHash=null;
                var snapshot=EmberTemplateBaseline.Capture(source,changed);
                changed.contentHash=snapshot.treeHash;
                Assert.Throws<System.IO.InvalidDataException>(()=>EmberSceneMigration.BindDerived(
                    source,old,skeleton,changed,prior,snapshot,out _,out _));
            }
            Write(source,example+".meta",meta.Replace(childGuid,parentGuid));
            Write(source,plan.config,so.Replace(childGuid,parentGuid));
            RejectMapping();
            Write(source,example+".meta",meta);
            var movedPath=example.Replace("ExampleGameplayScene","ExampleAlternateScene");
            void Rename(string from,string to)
            {
                foreach(var suffix in new[]{"",".meta"})
                    System.IO.File.Move(source+"/"+from+suffix,source+"/"+to+suffix);
            }
            Rename(example,movedPath);
            Write(source,plan.config,so.Replace("ExampleGameplayScene","ExampleAlternateScene"));
            Write(source,EmberSceneMigration.Manifest,mapped.Replace(example,movedPath));
            RejectMapping();
            Rename(movedPath,example);
            Write(source,plan.config,so);
            Write(source,EmberSceneMigration.Manifest,mapped);
            Guard();
            Reject(example,"origina");
            Reject(game,"clean\r\n");
            Reject(game+".meta",Read(source,game+".meta")+"# drift");
            Reject(plan.production[0],"second");
            Reject(example+".meta","guid: "+System.Guid.NewGuid().ToString("N"));
            target.version=current.templateVersion="1.0.2";
            Assert.Catch(()=>Guard());
            target.version=current.templateVersion="1.0.1";
            target.parentContentHash="fake";
            Assert.Catch(()=>Guard());
            target.parentContentHash=parent.contentHash;
            Guard();

            EmberTemplateTransaction.CopyDirectory(old,local);
            plan.CheckLocal(source,old,local);
            Write(local,game,"custom world");
            Write(local,game+".meta",Read(old,game+".meta")+"# local\n");
            plan.CheckLocal(source,old,local);
            foreach(var p in plan.states.Append(plan.startup))
            {
                Write(local,p,"custom");
                Assert.Throws<System.InvalidOperationException>(()=>plan.CheckLocal(source,old,local));
                Write(local,p,Read(old,p));
            }
            Write(local,example,"occupied");
            Assert.Throws<System.InvalidOperationException>(()=>plan.CheckLocal(source,old,local));
            System.IO.File.Delete(local+"/"+example);
            var protection=LegacySceneProtection.Capture(plan,local);
            var changes=new System.Collections.Generic.List<TemplateChange>();
            protection.Lock(changes,old,source,local);
            Assert.AreEqual(3,changes.Count);
            Assert.IsTrue(changes.All(c=>c.RecommendedChoice==TemplateConflictChoice.KeepChild && !c.IsConflict &&
                c.Kind==TemplateChangeKind.KeepLegacyScene && c.Files.Count==2));
            foreach(var path in protection.paths)
            {
                var choices=new System.Collections.Generic.Dictionary<string,TemplateConflictChoice>
                    { [path]=TemplateConflictChoice.AcceptParent };
                Assert.Throws<System.InvalidOperationException>(()=>protection.RequireChoices(choices));
                Assert.Throws<System.IO.IOException>(()=>protection.GuardTargets(local,new[]{local+"/"+path}));
            }
            Assert.Throws<System.IO.IOException>(()=>protection.GuardTargets(local,new[]{local+"/Game/Scenes"}));
            EmberTemplateTransaction.CopyDirectory(source,stage);
            const string header="// Generated by Ember Setup v0.3.0 (framework v0.9.0) — 游戏层状态\n";
            plan.priorDeployment=new DeployedTemplateRecord { version="0.4.0",frameworkVersion="0.35.0" };
            plan.nextDeployment=new TemplateInfo { version="0.4.1",frameworkVersion="0.35.0" };
            plan.priorAssets=old;
            var deployed=new TemplateInfo { version=plan.priorDeployment.version,frameworkVersion=plan.priorDeployment.frameworkVersion };
            foreach(var state in plan.states)
            {
                Write(old,state,header+Read(old,state));
                Write(source,state,header+Read(source,state)+"// next");
                EmberProjectSetup.CopyPatchFile(old,local+"/"+state,state,deployed);
                EmberProjectSetup.CopyPatchFile(source,stage+"/"+state,state,plan.nextDeployment);
                StringAssert.Contains("v0.4.0 (framework v0.35.0)",Read(local,state));
                StringAssert.Contains("v0.4.1 (framework v0.35.0)",Read(stage,state));
            }
            plan.CheckLocal(source,old,local);
            foreach(var state in plan.states)
            {
                var original=Read(local,state);
                foreach(var wrong in new[]{original.Replace("0.4.0","0.4.8"),original+"//custom",Read(old,state)})
                {
                    Write(local,state,wrong);
                    Assert.Throws<System.InvalidOperationException>(()=>plan.CheckLocal(source,old,local));
                }
                Write(local,state,original);
                var adopted=Read(stage,state);
                Write(stage,state,adopted.Replace("0.4.1","0.4.8"));
                Assert.IsFalse(plan.MatchesStaged(state,"",source,stage));
                Write(stage,state,original);
                Assert.IsFalse(plan.MatchesStaged(state,"",source,stage));
                var incoming=Read(source,state);
                Write(source,state,Read(old,state));
                Assert.IsTrue(plan.MatchesStaged(state,"",source,stage));
                Write(source,state,incoming);
                Write(stage,state,adopted);
            }
            plan.Project(stage,source,local);
            protection.Verify(stage);
            StringAssert.Contains("  Mode: 1",Read(stage,plan.config));
            Write(stage,game,"wrong");
            Assert.Throws<System.IO.IOException>(()=>protection.Verify(stage));
            protection.Verify(local);
            Write(local,game,"external");
            Assert.Throws<System.IO.IOException>(()=>protection.Verify(local));
        }

        void CheckSavedDraft(string generated,TemplateInfo child,EmberSceneMigration plan)
        {
            var root = generated + "-trees";
            EmberTemplateTransaction.ValidatePathLinks(root);
            string tpl = root + "/child", assets = tpl + "/Assets", parentRoot = root + "/parent",
                parentAssets = parentRoot + "/Assets", editing = root + "/editing.json", live = root + "/author";
            try
            {
                EmberTemplateTransaction.CopyDirectory(generated,assets);
                EmberTemplateTransaction.CopyDirectory(generated,parentAssets);
                child.frameworkVersion = "0.35.2";
                var parent = EmberTemplateInheritanceEngine.Clone(child);
                parent.id = "parent";
                parent.parentId = parent.parentVersion = parent.parentContentHash = "";
                var declaration = parent.migrations.Single();
                declaration.templateId = parent.id;
                foreach (var p in new[]{plan.startup,plan.config,plan.factory,EmberSceneMigration.Manifest})
                {
                    string file = parentAssets + "/" + p;
                    System.IO.File.WriteAllText(file,System.IO.File.ReadAllText(file).Replace("child","parent"));
                }
                string Sha(string p)
                {
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    return System.BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes(parentAssets + "/" + p))).Replace("-","");
                }
                var mapping = JsonUtility.FromJson<EmberSceneMigration>(System.IO.File.ReadAllText(parentAssets + "/" + EmberSceneMigration.Manifest));
                mapping.legacyFactorySha256 = declaration.factorySha256 = Sha(plan.factory);
                System.IO.File.WriteAllText(parentAssets + "/" + EmberSceneMigration.Manifest,JsonUtility.ToJson(mapping));
                declaration.manifestSha256 = Sha(EmberSceneMigration.Manifest);
                parent.contentHash = parent.versionedContentHash = declaration.targetContentHash =
                    EmberProjectSetup.ComputeTemplateContentHash(parentAssets);
                child.parentVersion = parent.version;
                child.parentContentHash = parent.contentHash;
                EmberTemplateTransaction.CopyDirectory(parentAssets,tpl + "/ParentSnapshot~/Assets");
                EmberTemplateTransaction.CopyDirectory(assets,live);
                EmberTemplateTransaction.WriteTemplateJson(parentRoot + "/template.json",parent);
                EmberTemplateTransaction.WriteTemplateJson(tpl + "/template.json",child);
                EmberTemplateBaseline.WriteSeal(parentRoot,EmberTemplateBaseline.Capture(parentAssets,parent));
                EmberTemplateBaseline.WriteSeal(tpl,EmberTemplateBaseline.Capture(assets,child));
                EditingTemplateRecord Record(TemplateInfo t) => new EditingTemplateRecord
                { templateId = t.id,templateVersion = t.version,contentHash = t.contentHash };
                EmberTemplateTransaction.WriteJson(editing,Record(child));
                var frozenParent = EmberTemplateRawTree.Capture(parentRoot);
                var frozenSnapshot = EmberTemplateRawTree.Capture(tpl + "/ParentSnapshot~");
                var frozenSeal = EmberTemplateRawTree.Capture(EmberTemplateBaseline.SealManifestPath(tpl));
                var pseudo = EmberTemplateInheritanceEngine.Clone(child);
                pseudo.parentId = pseudo.parentContentHash = pseudo.parentVersion = "";
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.GuardDerivedConsumption(pseudo,assets));
                Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.GuardDerivedStored(new[]{pseudo},assets));
                Assert.IsTrue(EmberTemplateInheritanceEngine.ValidateSealStructureChange(pseudo,
                    EmberTemplateInheritanceEngine.BuildBumpedMetadata(pseudo,2),tpl,assets).Blocked);
                string Preview()
                {
                    var seal = EmberProjectSetup.GuardDerivedStored(new[]{child,parent},assets,live);
                    var projection = EmberTemplateInheritanceEngine.Clone(child);
                    projection.contentHash = null;
                    return EmberProjectSetup.GuardDerivedSave(child,seal,EmberTemplateBaseline.Capture(live,projection),live,editing);
                }
                Assert.AreEqual(child.contentHash,Preview());
                var oldVersion = parent.version;
                parent.version = "1.0.2";
                Assert.Throws<System.IO.InvalidDataException>(() => Preview());
                parent.version = oldVersion;
                string stage = root + "/stage";
                void Save(bool drift,bool fault)
                {
                    var hash = Preview();
                    var next = EmberTemplateInheritanceEngine.BuildSavedMetadata(child,"Child","",hash);
                    EmberTemplateTransaction.CopyDirectory(live,stage + "/Assets");
                    EmberTemplateTransaction.WriteTemplateJson(stage + "/meta",next);
                    EmberTemplateTransaction.WriteJson(stage + "/editing",Record(next));
                    if (drift) System.IO.File.WriteAllText(live + "/Game/Story.txt","external");
                    EmberProjectSetup.CommitAuthorSave(stage + "/Assets",stage + "/meta",stage + "/editing",
                        tpl,editing,EmberTemplateCommitOptions.ForConsumerReplacement(stage,1),
                        () => { if (Preview() != hash) throw new System.IO.IOException("stale"); },
                        i => { if (fault && i == 1) throw new System.IO.IOException("rollback"); });
                    child = JsonUtility.FromJson<TemplateInfo>(System.IO.File.ReadAllText(tpl + "/template.json"));
                }
                var original = EmberTemplateRawTree.Capture(tpl);
                var oldEditing = EmberTemplateRawTree.Capture(editing);
                System.IO.File.WriteAllText(live + "/Game/Story.txt","revision");
                Assert.Throws<System.IO.IOException>(() => Save(true,false));
                original.Verify(tpl); oldEditing.Verify(editing);
                Assert.Throws<System.IO.IOException>(() => Save(false,true));
                original.Verify(tpl); oldEditing.Verify(editing);
                foreach (var chapter in new[]{"chapter 2","chapter 3"})
                {
                    System.IO.File.WriteAllText(live + "/Game/Story.txt",chapter);
                    Save(false,false);
                    Assert.AreNotEqual(child.versionedContentHash,child.contentHash);
                    Assert.AreEqual(child.contentHash,Preview());
                    Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.GuardDerivedConsumption(child,assets));
                    frozenParent.Verify(parentRoot); frozenSnapshot.Verify(tpl + "/ParentSnapshot~");
                    frozenSeal.Verify(EmberTemplateBaseline.SealManifestPath(tpl));
                }
                var version = EmberTemplateInheritanceEngine.BuildBumpedMetadata(child,2);
                var check = EmberTemplateInheritanceEngine.ValidateSealStructureChange(child,version,tpl,assets);
                Assert.IsFalse(check.Blocked,check.Message);
                EmberProjectSetup.GuardDerivedConsumption(version,assets);
                var oldChild = new TemplateInfo { id = "old",parentId = "old-parent",parentVersion = "1.0.0",parentContentHash = "h" };
                System.IO.Directory.CreateDirectory(root + "/old/ParentSnapshot~/Assets");
                Assert.IsNull(EmberProjectSetup.GuardDerivedStored(new[]{oldChild,new TemplateInfo {id="old-parent"}},root + "/old/Assets"));
            }
            finally { if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true); }
        }

        [Test]
        public void DerivedSealRejectsIdentityAndTreeDrift()
        {
            var child = new TemplateInfo { id = "child", version = "1.0.0", contentHash = "h", versionedContentHash = "h" };
            var seal = new EmberTemplateBaselineManifest { templateId = child.id, templateVersion = child.version, treeHash = "h" };
            var actual = new EmberTemplateBaselineManifest { treeHash = "h" };
            EmberProjectSetup.RequireDerivedSeal(child,seal,actual,null);
            actual.treeHash = "drift";
            Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedSeal(child,seal,actual,null));
            actual.treeHash = "h";
            seal.templateId = "parent";
            Assert.Throws<System.IO.InvalidDataException>(() => EmberProjectSetup.RequireDerivedSeal(child,seal,actual,null));
        }

        [Test]
        public void SceneModeReleaseGate()
        {
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.CheckRelease(EmberSceneMode.Example,false));
            EmberSceneModeService.CheckRelease(EmberSceneMode.Example,true);
            EmberSceneModeService.CheckRelease(EmberSceneMode.Production,false);
        }

        [Test]
        public void SceneModePreviewCannotExecute()
        {
            var r = new EmberSceneModeService.Result { State = SceneModeState.Ready, Preview = true };
            Assert.Throws<System.InvalidOperationException>(r.Check);
            r.Preview = false;
            r.State = SceneModeState.Conflict;
            Assert.Throws<System.InvalidOperationException>(r.Check);
        }

        // 仅构造内存中的 Unity 文本与候选路径表；不创建资产、切换模板或修改设置。
        sealed class MigrationText
        {
            readonly EmberSceneMigration plan = new()
            {
                project = "fixture", config = "Game/Config.asset", startup = "Game/Boot.unity",
                example = new[] { "Game/One.unity", "Game/Two.unity", "Game/Three.unity" },
                production = new[] { "Game/Four.unity", "Game/Five.unity", "Game/Six.unity" },
                oldSettings = EmberSettingsPresentation.Popup
            };
            readonly System.Collections.Generic.Dictionary<string,string> ids = new();
            internal readonly string Header, Example, Production, Launcher;
            internal string Body => Header + Example + Production;

            internal MigrationText()
            {
                foreach (string path in plan.example.Concat(plan.production).Append(plan.startup).Append(plan.config))
                    Add(path);
                Launcher = "  _modeConfig: {fileID: 11400000, guid: " + ids[plan.config] + ", type: 2}";
                Header = "  Schema: 1\n  ProjectId: fixture\n  Mode: 0\n";
                Example = Group("Example", plan.example, 1);
                Production = Group("Production", plan.production, 2);
            }

            string Add(string path)
            {
                if (!ids.ContainsKey(path)) ids.Add(path, System.Guid.NewGuid().ToString("N"));
                return ids[path];
            }
            string Group(string label, string[] paths, int presentation) =>
                "  " + label + ":\n" + string.Concat(paths.Select((p,i) =>
                    "    " + new[] { "Main", "Gameplay", "Settings" }[i] + ":\n" + Field(p))) +
                "    Presentation: " + presentation + "\n";
            internal string Field(string path) =>
                "      _sceneAsset: {fileID: 102900000, guid: " + Add(path) + ", type: 3}\n" +
                "      _sceneName: " + System.IO.Path.GetFileNameWithoutExtension(path) + "\n";
            internal string Extra(string key, string path, int scope = 0, int usage = 1) =>
                $"  - Id: {key}\n    Scope: {scope}\n    Usage: {usage}\n    Scene:\n" + Field(path);
            internal void Check(string yaml, params string[] launcher) =>
                plan.ValidateSceneText(yaml, launcher.Length == 0 ? new[] { Launcher } : launcher,
                    path => ids[path], ids.Keys.Where(path => path.EndsWith(".unity")));
            internal void Reject(string yaml, params string[] launcher) =>
                Assert.Throws<System.IO.InvalidDataException>(() => Check(yaml, launcher), yaml);
        }

        [Test]
        public void MigrationGroupsAreOrderedAndOwnTheirReferences()
        {
            var f = new MigrationText();
            f.Check(f.Body);
            f.Check(f.Body + "  Extras: []\n");
            f.Reject(f.Header + f.Production + f.Example);
            f.Reject(f.Body.Replace("    Main:\n", ""));
            f.Reject(f.Body.Replace("    Gameplay:", "    Main:"));
            f.Reject(f.Body.Replace("    Main:", "    Temp:").Replace("    Gameplay:", "    Main:").Replace("    Temp:", "    Gameplay:"));
            var one = f.Field("Game/One.unity");
            var two = f.Field("Game/Two.unity");
            f.Reject(f.Body.Replace(one, "").Replace(two, one + two));
            f.Reject(f.Body.Replace(one, two));
            f.Reject(f.Body.Replace(one, two.Replace("Name: Two", "Name: One")));
            f.Reject(f.Body.Replace("Name: One", "Name: Two"));
            f.Reject(f.Body.Replace("102900000", "11400000"));
            f.Reject(f.Body.Replace("Presentation: 1", "Presentation: 9"));
            f.Reject(f.Body, f.Launcher, f.Launcher);
            f.Reject(f.Body, f.Launcher.Replace("type: 2", "type: 3"));
            f.Reject(f.Body.Replace(f.Field("Game/Six.unity"), "") + "  Extras:\n" + f.Extra("x", "Game/Six.unity"));
        }

        [Test]
        public void MigrationExtrasValidateIdentityAndSource()
        {
            var f = new MigrationText();
            string head = f.Body + "  Extras:\n";
            string a = f.Extra("room", "Game/Room.unity");
            f.Reject(head);
            f.Reject(head + a + f.Extra("ROOM", "Game/Other.unity"));
            f.Reject(head + a + f.Extra("second", "Game/Room.unity"));
            f.Reject(head + f.Extra("duplicate", "Game/One.unity"));
            f.Reject(head + f.Extra("collision", "Game/Other/One.unity"));
            f.Reject(head + f.Extra("startup", "Game/Boot.unity"));
            f.Reject(head + a.Replace("Id: room", "Id: "));
            f.Reject(head + a.Replace("Scope: 0", "Scope: 3"));
            f.Reject(head + a.Replace("Scope: 0", "Scope: 4294967296"));
            f.Reject(head + a.Replace("Usage: 1", "Usage: 0"));
            f.Reject(head + a.Replace("Usage: 1", "Usage: 3"));
            f.Reject(head + a.Replace("    Usage: 1\n", ""));
            f.Reject(head + a.Replace("    Scene:", "    Other:"));
            f.Reject(head + a.Replace("Name: Room", "Name: Other"));
            f.Reject(head + System.Text.RegularExpressions.Regex.Replace(a, "guid: [0-9a-f]{32}",
                "guid: " + System.Guid.NewGuid().ToString("N")));
            f.Reject(head + a + "  Extras: []\n");
        }

        [Test]
        public void MigrationProjectionPreservesAllExtras()
        {
            var f = new MigrationText();
            string extras = "  Extras:\n";
            for (int i = 0; i < 5; i++)
            {
                extras += f.Extra("room." + i, $"Game/Room{i}.unity", i % 3, 1 + i % 2);
                foreach (string newline in new[] { "\n", "\r\n" })
                {
                    string yaml = (f.Body + extras).Replace("\n", newline);
                    f.Check(yaml);
                    foreach (var presentation in new[] { EmberSettingsPresentation.Popup, EmberSettingsPresentation.Additive })
                    {
                        string projected = EmberSceneMigration.ProductionYaml(yaml, presentation);
                        Assert.AreEqual(yaml.Replace("Mode: 0", "Mode: 1")
                            .Replace("Presentation: 2", "Presentation: " + (int)presentation), projected);
                        Assert.Throws<System.IO.InvalidDataException>(() => EmberSceneMigration.ProductionYaml(projected, presentation));
                    }
                }
            }
        }

        [Test]
        public void SceneMigrationPreservesYamlAndRejectsDuplicateOrUnknownSources()
        {
            const string yaml = "  ProjectId: demo\r\n  Mode: 0\r\n  Production:\r\n    Presentation: 1\r\n";
            var changed = EmberSceneMigration.ProductionYaml(yaml,EmberSettingsPresentation.Popup);
            Assert.AreEqual(yaml.Replace("Mode: 0","Mode: 1"),changed);
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberSceneMigration.ProductionYaml(changed,EmberSettingsPresentation.Popup));
            Assert.Throws<System.IO.InvalidDataException>(()=>EmberSceneMigration.ProductionYaml(yaml+yaml,EmberSettingsPresentation.Popup));
        }

        [Test]
        public void SceneMigrationRollbackRestoresFileAndAbsence()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberSceneFixture-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            System.IO.Directory.CreateDirectory(root);
            var old = root + "/old.txt";
            var add = root + "/add.txt";
            var first = root + "/first.txt";
            var second = root + "/second.txt";
            try
            {
                System.IO.File.WriteAllText(old,"original");
                System.IO.File.WriteAllText(first,"incoming");
                System.IO.File.WriteAllText(second,"new");
                var targets = new[]{new TemplateTransactionTarget(first,old),new TemplateTransactionTarget(second,add)};
                bool injected = false;
                Assert.Catch(()=>EmberTemplateTransaction.CommitPreparedTargets(targets,i=>
                {
                    if (i != 1) return;
                    injected = true;
                    throw new System.IO.IOException("fixture");
                }));
                Assert.IsTrue(injected);
                Assert.AreEqual("original",System.IO.File.ReadAllText(old));
                Assert.IsFalse(System.IO.File.Exists(add));
            }
            finally
            {
                foreach (var p in new[]{old,add,first,second}) if (System.IO.File.Exists(p)) System.IO.File.Delete(p);
                System.IO.Directory.Delete(root);
            }
        }

        [Test]
        public void SceneBuildWrongContextBurnsTicket()
        {
            var ticket = new EmberBuildSceneRegistry.BuildProof("profile-A");
            Assert.Throws<System.InvalidOperationException>(()=>ticket.Consume(()=>"profile-B"));
            Assert.Throws<System.InvalidOperationException>(()=>ticket.Consume(()=>"profile-A"));
            var rejected = new EmberBuildSceneRegistry.BuildProof("A");
            Assert.Throws<System.IO.IOException>(()=>rejected.Consume(()=>throw new System.IO.IOException()));
            Assert.Throws<System.InvalidOperationException>(()=>rejected.Consume(()=>"A"));
        }

        [Test]
        public void ScenePlayRejectsOldGenerationAndWrongOwner()
        {
            var ticket = new EmberScenePlayProof { generation = -1 };
            Assert.Throws<System.InvalidOperationException>(()=>ticket.Verify(null,null));
        }

        [Test]
        public void SceneModeSignatureKeepsFieldBoundaries()
        {
            Assert.AreNotEqual(EmberSceneModeService.Pack("a","b:c"),EmberSceneModeService.Pack("a:b","c"));
            Assert.AreNotEqual(EmberSceneModeService.Pack(null,""),EmberSceneModeService.Pack("",null));
        }

        [Test]
        public void SceneMigrationClassifiesFreshPendingConflictAndRetainWithoutWrites()
        {
            var target = new TemplateInfo { id="fixture", version="1.0.1" };
            var prior = new DeployedTemplateRecord { templateId="fixture", version="1.0.0" };
            Assert.AreEqual(EmberSceneMigration.ActionKind.Install, EmberSceneMigration.Classify(null,target,false,true));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneMigration.Classify(prior,target,true,false));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneMigration.Classify(prior,target,false,true));
            Assert.AreEqual(EmberSceneMigration.ActionKind.Upgrade, EmberSceneMigration.Classify(prior,target,true,true));
            Assert.AreEqual(0,prior.sceneSchema);
            prior.sceneSchema = 1;
            Assert.AreEqual(EmberSceneMigration.ActionKind.Retain, EmberSceneMigration.Classify(prior,target,true,true));
            Assert.AreEqual(EmberSceneMigration.ActionKind.Retain, EmberSceneMigration.Classify(prior,target,true,true));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExplicitFullInstallUsesTargetAndDropsLegacyPermission(bool enrolled)
        {
            var target = new TemplateInfo { id="fixture",version="1.0.2",contentHash="next",versionedContentHash="next" };
            var old = new DeployedTemplateRecord { templateId=target.id,version="1.0.0",contentHash="old",
                sceneSchema=enrolled ? 1 : 0, sceneUpgrade=enrolled,sceneProject="previous",
                sceneLegacyId=enrolled ? "fixture/old" : "",sceneLegacySettings=EmberSettingsPresentation.Popup,
                sceneLegacyGameplay=enrolled ? new[]{new EmberLegacyGameplay { id="arena" }} : null };
            Assert.AreEqual(Plans.Mode.Replace,Plans.Classify(old,target,true));
            Assert.AreEqual(Plans.Mode.Patch,Plans.Classify(old,target,false));
            Assert.AreEqual(EmberSceneMigration.ActionKind.Install,EmberSceneMigration.Classify(old,target,false,true,true));
            Assert.AreEqual(enrolled ? EmberSceneMigration.ActionKind.Retain : EmberSceneMigration.ActionKind.Upgrade,
                EmberSceneMigration.Classify(old,target,true,true));
            string before=JsonUtility.ToJson(old);
            int dialogs=0;
            bool Choose(bool accept) => Plans.ConfirmReplacement("fixture","",(title,message,yes,no)=>
            {
                dialogs++;
                StringAssert.Contains("请自行备份",message);
                Assert.AreEqual("确认全量部署",yes);
                Assert.AreEqual("取消",no);
                return accept;
            });
            Assert.IsFalse(Choose(false));
            Assert.AreEqual(1,dialogs);
            Assert.AreEqual(before,JsonUtility.ToJson(old));
            Assert.IsTrue(Choose(true));
            Assert.AreEqual(2,dialogs);
            var install = new EmberSceneMigration { template=target.id,project="target" };
            EmberProjectSetup.SetSceneDeployment(old,install,false,null);
            Assert.AreEqual(1,old.sceneSchema);
            Assert.AreEqual("target",old.sceneProject);
            Assert.IsFalse(old.sceneUpgrade);
            Assert.IsEmpty(old.sceneLegacyId);
            Assert.IsNull(old.sceneLegacyGameplay);
            Assert.AreEqual(EmberSettingsPresentation.Unspecified,old.sceneLegacySettings);
            var config=ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                config.ProjectId=install.project;
                config.Production.Presentation=EmberSettingsPresentation.Additive;
                install.ValidateInstall(config,old.sceneUpgrade);
                EmberSceneMigration.CheckIdentity(old,config);
                config.Mode=EmberSceneMode.Production;
                Assert.Throws<System.InvalidOperationException>(()=>install.ValidateInstall(config,old.sceneUpgrade));
            }
            finally { Object.DestroyImmediate(config); }
            old.version=target.version;
            old.contentHash=target.contentHash;
            Assert.AreEqual(Plans.Mode.Repair,Plans.Classify(old,target,false));
            Assert.AreEqual(Plans.Mode.Reinstall,Plans.Classify(old,target,true));
            target.version="2.0.0";
            Assert.Throws<System.InvalidOperationException>(()=>Plans.Classify(old,target,false));
            Assert.AreEqual(Plans.Mode.Replace,Plans.Classify(old,target,true));
            target.versionedContentHash="other";
            Assert.Throws<System.InvalidOperationException>(()=>Plans.Classify(old,target,true));
            Assert.IsTrue(EmberSceneMigration.ManagedScene("Assets/Game/Scenes/Old.unity"));
            Assert.IsFalse(EmberSceneMigration.ManagedScene("Assets/GameOther/Old.unity"));
        }

        [Test]
        public void MigrationGlobalPlanIgnoresIndependentProfileAndRestoresDisabledRows()
        {
            var paths = new[] { EmberBuildSceneRegistry.DefaultPath, "Assets/Game/Scenes/MainScene.unity",
                "Assets/Game/Scenes/GameplayScene.unity","Assets/Game/Scenes/SettingsScene.unity" };
            if (paths.Any(p=>!AssetDatabase.LoadAssetAtPath<SceneAsset>(p))) Assert.Ignore("需要原工程的四个场景");
            EditorBuildSettingsScene Row(int i,bool on) => new EditorBuildSettingsScene(paths[i],on);
            var global = new[] { Row(3,false),Row(1,false),Row(0,true),Row(2,true) };
            var profile = new[] { Row(0,true),Row(1,true) };
            var frozen = EmberSceneModeService.Rows(profile);
            var original = EmberSceneModeService.CaptureOrigins(global);
            var r = new EmberSceneModeService.Result
            {
                State = SceneModeState.Ready, Required = paths.Take(3).ToArray(),
                Proof = new EmberSceneProof { Entries=paths.Select(p=>(p,AssetDatabase.AssetPathToGUID(p),p)).ToArray() }
            };
            var planned = EmberSceneModeService.Plan(r,global);
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.CheckActivation(global,planned,false));
            EmberSceneModeService.CheckActivation(global,planned,true);
            CollectionAssert.AreEqual(paths.Take(3),planned.Select(s=>s.path));
            Assert.IsTrue(planned.All(s=>s.enabled));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.ValidateRows(r,profile,paths.Take(2).ToArray()));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.ValidateRows(r,planned,paths.Reverse().ToArray()));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.Plan(r,global.Append(global[0]).ToArray()));
            Assert.AreEqual(frozen,EmberSceneModeService.Rows(profile));
            r.Required = new[]{paths[0],paths[3]};
            var switched = EmberSceneModeService.Plan(r,planned);
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.CheckActivation(planned,switched,false,original));
            CollectionAssert.AreEqual(r.Required,switched.Select(s=>s.path));
            Assert.AreEqual(EmberSceneModeService.Rows(global),EmberSceneModeService.Rows(EmberSceneModeService.RestoreOrigins(original)));
            original[1].index = 0;
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.RestoreOrigins(original));
        }

        [Test]
        public void MigrationPreviewCancelAndProfileDriftAreZeroWrite()
        {
            var plan = new EmberSceneMigration { Message="保留正式组",Signature="old" };
            bool prompted = false;
            Assert.Throws<System.OperationCanceledException>(()=>plan.Confirm(message=> { prompted = message==plan.Message; return false; }));
            Assert.IsTrue(prompted);
            var first = EmberSceneModeService.Pack("profile A","a+b");
            EmberSceneMigration.Guard(first,first);
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneMigration.Guard(first,EmberSceneModeService.Pack("profile B","a+b")));
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneMigration.Guard(first,EmberSceneModeService.Pack("profile A","b+a")));
        }

        [Test]
        public void SceneSealRequiresExactDeclarationAndStablePreview()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberSceneSeal-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            string assets = root + "/Assets";
            string Add(string path, string body)
            {
                string guid = System.Guid.NewGuid().ToString("N");
                System.IO.File.WriteAllText(assets + "/" + path, body);
                System.IO.File.WriteAllText(assets + "/" + path + ".meta", "fileFormatVersion: 2\nguid: " + guid + "\n");
                return guid;
            }
            try
            {
                System.IO.Directory.CreateDirectory(assets + "/Game/Config");
                foreach (var dir in new[]{"Game", "Game/Config"})
                    System.IO.File.WriteAllText(assets + "/" + dir + ".meta",
                        "fileFormatVersion: 2\nguid: " + System.Guid.NewGuid().ToString("N") + "\nfolderAsset: yes\n");
                var plan = new EmberSceneMigration
                {
                    template = "fixture", project = "fixture", legacyVersion = "1.2.0",
                    startup = "Game/start.unity", config = "Game/config.asset", factory = "Game/factory.cs",
                    production = new[]{"Game/main.unity","Game/play.unity","Game/settings.unity"},
                    example = new[]{"Game/demo.unity","Game/go.unity","Game/options.unity"},
                    states = new[]{"Game/a.cs","Game/b.cs","Game/c.cs","Game/d.cs"},
                    oldSettings = EmberSettingsPresentation.Additive
                };
                foreach (var path in plan.production.Concat(plan.states).Append(plan.startup)) Add(path,"old");
                var old = new TemplateInfo { schemaVersion = 2, id = plan.template, version = plan.legacyVersion };
                old.versionedContentHash = old.contentHash = plan.legacyContentHash = EmberProjectSetup.ComputeTemplateContentHash(assets);
                EmberTemplateBaseline.WriteSeal(root, EmberTemplateBaseline.Capture(assets,old));
                foreach (var path in plan.example) Add(path,"example");
                Add(plan.factory,"factory");
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    plan.legacyFactorySha256 = System.BitConverter.ToString(sha.ComputeHash(
                        System.IO.File.ReadAllBytes(assets + "/" + plan.factory))).Replace("-","");
                string Group(string label, string[] roles) => "  " + label + ":\n" + string.Concat(roles.Select((p,i) =>
                    "    " + new[]{"Main","Gameplay","Settings"}[i] + ":\n      _sceneAsset: {fileID: 102900000, guid: " +
                    EmberProjectSetup.ReadAssetGuid(assets + "/" + p + ".meta") + ", type: 3}\n      _sceneName: " +
                    System.IO.Path.GetFileNameWithoutExtension(p) + "\n")) + "    Presentation: 1\n";
                var config = Add(plan.config,"  Schema: 1\n  ProjectId: fixture\n  Mode: 0\n" +
                    Group("Example",plan.example) + Group("Production",plan.production));
                System.IO.File.WriteAllText(assets + "/" + plan.startup,"  _modeConfig: {fileID: 11400000, guid: " + config + ", type: 2}");
                Add(EmberSceneMigration.Manifest,JsonUtility.ToJson(plan));
                old.contentHash = EmberProjectSetup.ComputeTemplateContentHash(assets);
                var next = EmberTemplateInheritanceEngine.BuildBumpedMetadata(old,2);
                TemplateSealCheck Check(string json) => EmberTemplateInheritanceEngine.ValidateSealStructureChange(old,next,root,assets,json);
                var blocked = Check(null);
                Assert.IsTrue(blocked.Blocked);
                Assert.NotNull(blocked.Candidate, blocked.Message);
                var approval = JsonUtility.ToJson(blocked.Candidate);
                Assert.IsFalse(Check(approval).Blocked, Check(approval).Message);
                Assert.IsTrue(Check(approval.Replace("1.2.0","1.1.0")).Blocked);
                Assert.IsTrue(Check(approval.Replace("EmberSceneMigration","unknown")).Blocked);
                Assert.IsTrue(Check("{}").Blocked);
                void Unchanged(System.Action action)
                {
                    var before = EmberTemplateRawTree.Capture(root);
                    action();
                    CollectionAssert.AreEqual(before.Nodes, EmberTemplateRawTree.Capture(root).Nodes);
                }
                Unchanged(() =>
                {
                    EmberSceneMigration.GuardParent(false,false,assets);
                    EmberSceneMigration.GuardParent(true,true,root);
                    Assert.Throws<System.InvalidOperationException>(() => EmberSceneMigration.GuardParent(true,false,assets));
                    Assert.Throws<System.InvalidOperationException>(() => EmberSceneMigration.GuardParent(false,true,assets));
                    Assert.Throws<System.InvalidOperationException>(() => EmberSceneMigration.GuardParent(true,true,root,root,assets));
                    var active = new DeployedTemplateRecord { templateId = old.id, version = old.version };
                    Assert.AreEqual(EmberSceneMigration.ActionKind.Legacy,EmberSceneMigration.ClassifySource(root,active,next,true));
                    Assert.AreEqual(EmberSceneMigration.ActionKind.Install,EmberSceneMigration.ClassifySource(assets,null,next,false));
                    Assert.AreEqual(EmberSceneMigration.ActionKind.Upgrade,EmberSceneMigration.ClassifySource(assets,active,next,true));
                });
                string sealPath = EmberTemplateBaseline.SealManifestPath(root);
                var sealBytes = System.IO.File.ReadAllBytes(sealPath);
                System.IO.File.Delete(sealPath);
                Unchanged(() => Assert.IsTrue(Check(approval).Blocked));
                System.IO.File.WriteAllBytes(sealPath,sealBytes);
                var foreign = EmberTemplateBaseline.ReadSeal(root,out _);
                foreign.templateId = "foreign";
                EmberTemplateBaseline.WriteSeal(root,foreign);
                Unchanged(() => Assert.IsTrue(Check(approval).Blocked));
                System.IO.File.WriteAllBytes(sealPath,sealBytes);
                Assert.AreEqual(old.contentHash,EmberProjectSetup.ComputeTemplateContentHash(assets));
                Assert.AreEqual(old.version,EmberTemplateBaseline.ReadSeal(root,out _).templateVersion);
                Assert.AreEqual(blocked.AddedPaths, blocked.MigrationPaths.Distinct().Count());
                Assert.IsFalse(EmberSceneMigration.Involved(root,null));
                Assert.IsTrue(EmberSceneMigration.Involved(assets,next));
                string local = root + "/local", baseline = root + "/prior", stage = root + "/stage";
                foreach (var dir in new[]{local,baseline,stage})
                {
                    System.IO.Directory.CreateDirectory(dir + "/Game/Config");
                    foreach (var p in plan.production.Concat(plan.states).Append(plan.startup))
                    {
                        System.IO.File.WriteAllText(dir + "/" + p,"old");
                        System.IO.File.Copy(assets + "/" + p + ".meta",dir + "/" + p + ".meta");
                    }
                }
                foreach (var p in plan.example.Concat(plan.states).Append(plan.startup).Append(plan.config).Append(plan.factory))
                    foreach (var suffix in new[]{"",".meta"})
                        System.IO.File.Copy(assets + "/" + p + suffix,stage + "/" + p + suffix,true);
                var business = "/" + plan.production[0];
                System.IO.File.AppendAllText(local + business,"custom");
                System.IO.File.AppendAllText(local + business + ".meta","userData: custom\n");
                plan.CheckLocal(assets,baseline,local);
                plan.Project(stage,assets,local);
                foreach (var suffix in new[]{"",".meta"})
                    CollectionAssert.AreEqual(System.IO.File.ReadAllBytes(local + business + suffix),
                        System.IO.File.ReadAllBytes(stage + business + suffix));
                StringAssert.Contains("  Mode: 1",System.IO.File.ReadAllText(stage + "/" + plan.config));
                StringAssert.Contains("    Presentation: 2",System.IO.File.ReadAllText(stage + "/" + plan.config));
                StringAssert.Contains("  Mode: 0",System.IO.File.ReadAllText(assets + "/" + plan.config));
                foreach (var p in new[]{plan.startup,plan.states[0] + ".meta",plan.factory,EmberSceneMigration.Manifest})
                {
                    string path = local + "/" + p;
                    var before = System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null;
                    System.IO.File.AppendAllText(path,"custom");
                    Assert.Throws<System.InvalidOperationException>(() => plan.CheckLocal(assets,baseline,local));
                    StringAssert.EndsWith("custom",System.IO.File.ReadAllText(path));
                    if (before != null) System.IO.File.WriteAllBytes(path,before);
                    else System.IO.File.Delete(path);
                }
                plan.CaptureSignature();
                plan.Message = "review";
                plan.Verify();
                plan.Verify();
                plan.Upgrade = true;
                Assert.Throws<System.InvalidOperationException>(() => plan.Verify());
                old.versionedContentHash = "stale";
                Unchanged(() => Assert.IsTrue(Check(approval).Blocked));

                // 只使用数据目录模拟已封存的声明，绝不调用真实模板版本操作。
                next.migrations.Add(blocked.Candidate);
                EmberTemplateBaseline.WriteSeal(root,EmberTemplateBaseline.Capture(assets,next));
                string metadata = root + "/template.json";
                System.IO.File.WriteAllText(metadata,JsonUtility.ToJson(next));
                var patch = new TemplatePatchPlan { SourceAssets = assets, TemplateJson = JsonUtility.ToJson(next) };
                EmberProjectSetup.BindPatchSourceMetadata(patch);
                EmberProjectSetup.VerifyPatchSourceMetadata(patch);
                string staged = root + "/incoming", destination = root + "/destination";
                System.IO.File.WriteAllText(staged,"new");
                System.IO.File.WriteAllText(destination,"original");
                var revoked = EmberTemplateInheritanceEngine.Clone(next);
                revoked.migrations.Clear();
                foreach (var raw in new[]{JsonUtility.ToJson(revoked), patch.TemplateJson + " ", null})
                {
                    if (raw == null) System.IO.File.Delete(metadata);
                    else System.IO.File.WriteAllText(metadata,raw);
                    Unchanged(() =>
                    {
                        var error = Assert.Throws<System.IO.IOException>(() => EmberProjectSetup.VerifyPatchSourceMetadata(patch));
                        StringAssert.Contains("EMB-2107",error.Message);
                        var targets = new[]{new TemplateTransactionTarget(staged,destination)};
                        error = Assert.Throws<System.IO.IOException>(() => EmberTemplateTransaction.CommitPreparedTargets(
                            targets,beforeWrite: () => EmberProjectSetup.VerifyPatchSourceMetadata(patch)));
                        StringAssert.Contains("EMB-2107", error.Message);
                    });
                }
                System.IO.File.WriteAllText(metadata,patch.TemplateJson);
                EmberProjectSetup.VerifyPatchSourceMetadata(patch);
                void CheckLater(bool allowed)
                {
                    var current = EmberTemplateInheritanceEngine.Clone(next);
                    current.contentHash = EmberProjectSetup.ComputeTemplateContentHash(assets);
                    var updated = EmberTemplateInheritanceEngine.BuildBumpedMetadata(current,2);
                    Unchanged(() =>
                    {
                        var check = EmberTemplateInheritanceEngine.ValidateSealStructureChange(current,updated,root,assets);
                        Assert.AreEqual(!allowed,check.Blocked,check.Message);
                        if (!allowed) StringAssert.Contains("EMB-2113",check.Message);
                    });
                }
                System.IO.File.AppendAllText(assets + "/" + plan.states[0],"compatible");
                CheckLater(true);
                foreach (var p in new[]{plan.factory,plan.config,EmberSceneMigration.Manifest})
                {
                    string path = assets + "/" + p;
                    string content = System.IO.File.ReadAllText(path);
                    System.IO.File.WriteAllText(path,p == plan.config ? content.Replace("Mode: 0","Mode: 1") : content + " ");
                    CheckLater(false);
                    System.IO.File.WriteAllText(path,content);
                }
                CheckLater(true);
            }
            finally
            {
                if (System.IO.Directory.Exists(root)) System.IO.Directory.Delete(root,true);
            }
        }

        [Test]
        public void MigrationProjectionKeepsBusinessAndStopsSourceConflict()
        {
            var folder = System.IO.Path.GetFullPath("Library/EmberSceneProjection-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(folder);
            var migration = new EmberSceneMigration { oldSettings=EmberSettingsPresentation.Popup, production = new[]{"main","game","settings"},example = new[]{"demo1","demo2","demo3"},
                states = new[]{"init","menu","play","prefs"},config="config",startup="start",factory="provider" };
            var keys = migration.production.Concat(migration.example).Concat(migration.states).Concat(new[]{"config","start","provider"}).ToArray();
            var dirs = new[]{folder+"/original",folder+"/source",folder+"/projection"};
            var files = keys.SelectMany(k=>new[]{k,k+".meta"}).ToArray();
            try
            {
                foreach (var dir in dirs)
                {
                    System.IO.Directory.CreateDirectory(dir);
                    foreach (var key in files)
                        System.IO.File.WriteAllText(dir+"/"+key,key=="config" ? "  Mode: 0\n  Production:\n    Presentation: 2\n" : (dir==dirs[0]?"user":"incoming")+key);
                }
                migration.Project(dirs[2],dirs[1],dirs[0]);
                foreach (var key in migration.production)
                {
                    Assert.AreEqual("user"+key,System.IO.File.ReadAllText(dirs[2]+"/"+key));
                    Assert.AreEqual("user"+key+".meta",System.IO.File.ReadAllText(dirs[2]+"/"+key+".meta"));
                }
                Assert.AreEqual("  Mode: 1\n  Production:\n    Presentation: 1\n",System.IO.File.ReadAllText(dirs[2]+"/config"));
                System.IO.File.WriteAllText(dirs[2]+"/provider","unapproved");
                Assert.Throws<System.InvalidOperationException>(()=>migration.Project(dirs[2],dirs[1],dirs[0]));
                Assert.AreEqual("usermain",System.IO.File.ReadAllText(dirs[0]+"/main"));
            }
            finally
            {
                foreach (var dir in dirs)
                {
                    if (!System.IO.Directory.Exists(dir)) continue;
                    foreach (var key in files) System.IO.File.Delete(dir+"/"+key);
                    System.IO.Directory.Delete(dir);
                }
                if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder);
            }
        }

        [Test]
        public void MigrationRevertSettingsFailureRestoresAfterAndCanRetry()
        {
            var root = System.IO.Path.GetFullPath("Library/EmberSceneRetry-" + System.Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(root);
            System.IO.Directory.CreateDirectory(root);
            var files = new[]{"asset","settings","store"};
            var targets = files.Select(f=>new TemplateTransactionTarget(root+"/"+f+".staged",root+"/"+f)).ToArray();
            string memory = "after";
            void Verify(string expected)
            {
                Assert.AreEqual(expected,memory);
                foreach (var t in targets) Assert.AreEqual(expected,System.IO.File.ReadAllText(t.DestinationPath));
            }
            void Stage()
            {
                foreach (var t in targets) System.IO.File.WriteAllText(t.StagedPath,"before");
            }
            try
            {
                foreach (var t in targets) System.IO.File.WriteAllText(t.DestinationPath,"after");
                Stage();
                Assert.Throws<System.InvalidOperationException>(()=>EmberTemplateTransaction.CommitPreparedTargets(targets,
                    beforeWrite:()=>EmberSceneMigration.Guard("Profile-A","Profile-B")));
                Verify("after");
                bool injected = false;
                Assert.Catch(()=>EmberSceneMigrationJournal.CommitRevert(targets,()=>Verify("after"),
                    ()=>{ memory="before"; injected=true; throw new System.IO.IOException("fixture"); },
                    ()=>Verify("before"),()=>memory="after"));
                Assert.IsTrue(injected);
                Verify("after");
                Stage();
                EmberSceneMigrationJournal.CommitRevert(targets,()=>Verify("after"),()=>memory="before",()=>Verify("before"),()=>memory="after");
                Verify("before");
            }
            finally
            {
                foreach (var t in targets)
                {
                    System.IO.File.Delete(t.StagedPath);
                    System.IO.File.Delete(t.DestinationPath);
                }
                System.IO.Directory.Delete(root);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EditingEnrollmentFollowsMovedGuidButNotArrayDrift(bool legacy)
        {
            const string first = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            const string second = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
            const string other = "cccccccccccccccccccccccccccccccc";
            var old = new[] { (Path:"Assets/原址/Menu.unity",Guid:first,Enabled:true),
                (Path:"Assets/Settings.unity",Guid:second,Enabled:false) };
            string Strict((string Path,string Guid,bool Enabled)[] rows) =>
                EmberSceneModeService.Pack(rows.Select(s=>EmberSceneModeService.Pack(s.Path,s.Guid,s.Enabled.ToString())).ToArray());
            var receipt = legacy ? Strict(old) : EmberSceneModeService.Enrollment(old.Select(r=>(r.Guid,r.Enabled)));
            var moved = old.ToArray();
            moved[0].Path = "Assets/Elsewhere/Menu.unity";
            bool Live(string path,string id) => moved.Any(s=>s.Path == path && s.Guid == id);
            Assert.IsTrue(EmberSceneModeService.MatchesEnrollment(receipt,moved,Live));
            Assert.AreNotEqual(Strict(old),Strict(moved));
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt,old,Live));
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt,moved.Reverse(),Live));
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt,moved.Take(1),Live));
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt+"x",moved,Live));
            var changed = moved.ToArray();
            changed[1].Enabled = true;
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt,changed,Live));
            changed = moved.ToArray();
            changed[0].Guid = other;
            Assert.IsFalse(EmberSceneModeService.MatchesEnrollment(receipt,changed,(_,__)=>true));
        }

        [Test]
        public void MissingSceneRepairPreservesOtherOrigins()
        {
            var rows = new[]{("Assets/Boot.unity",new string('a',32),true),
                ("Assets/Gone.unity",new string('b',32),true),("Assets/Keep.unity",new string('c',32),false)};
            var origins = rows.Select((s,i)=>new EmberBuildSceneDeclarations.Origin { index=i,guid=s.Item2,enabled=s.Item3 }).ToArray();
            var saved = EmberSceneModeService.Enrollment(rows.Select(s=>(s.Item2,s.Item3)));
            var repaired = EmberBuildSceneRegistry.RepairOrigins(saved,rows,origins,rows[1].Item2,(_,id)=>id!=rows[1].Item2);
            Assert.AreEqual(2,repaired.Length);
            Assert.AreEqual(rows[2].Item2,repaired[1].guid);
            Assert.IsFalse(repaired[1].enabled);
            Assert.AreEqual(1,repaired[1].index);
        }

        [Test]
        public void NewInstallAllowsIndependentProductionSettings()
        {
            var c = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                c.ProjectId = "fixture";
                c.Example.Presentation = EmberSettingsPresentation.Popup;
                c.Production.Presentation = EmberSettingsPresentation.Additive;
                new EmberSceneMigration { project=c.ProjectId,oldSettings=EmberSettingsPresentation.Popup }.ValidateInstall(c,false);
            }
            finally { Object.DestroyImmediate(c); }
        }

        [Test]
        public void OldPopupDoesNotInheritNewProductionSettings()
        {
            const string yaml = "  Mode: 0\n  Example:\n    Presentation: 1\n  Production:\n    Presentation: 2\n  Extras: []\n";
            StringAssert.Contains("  Production:\n    Presentation: 1",EmberSceneMigration.ProductionYaml(yaml,EmberSettingsPresentation.Popup));
        }

        [Test]
        public void RepairRejectsDriftAndRollsBackBeforeRetry()
        {
            var rows = new[]{("Assets/A.unity",new string('a',32),true),("Assets/B.unity",new string('b',32),false)};
            var origins = rows.Select((s,i)=>new EmberBuildSceneDeclarations.Origin { index=i,guid=s.Item2,enabled=s.Item3 }).ToArray();
            var saved = EmberSceneModeService.Enrollment(rows.Select(s=>(s.Item2,s.Item3)));
            void Repair((string,string,bool)[] input,System.Func<string,string,bool> valid) =>
                EmberBuildSceneRegistry.RepairOrigins(saved,input,origins,rows[1].Item2,valid);
            bool Valid(string p,string id)=>id==rows[0].Item2;
            Assert.Throws<System.InvalidOperationException>(()=>Repair(rows,(_,__)=>false));
            Assert.Throws<System.InvalidOperationException>(()=>Repair(rows,(_,__)=>true));
            Assert.Throws<System.InvalidOperationException>(()=>Repair(rows.Reverse().ToArray(),Valid));
            var changed = rows.ToArray();
            changed[1].Item3 = true;
            Assert.Throws<System.InvalidOperationException>(()=>Repair(changed,Valid));
            changed = rows.ToArray();
            changed[1].Item2 = new string('d',32);
            Assert.Throws<System.InvalidOperationException>(()=>Repair(changed,Valid));
            origins[0].enabled = false;
            Assert.Throws<System.InvalidOperationException>(()=>Repair(rows,Valid));
            int writes = 0;
            Assert.Throws<System.InvalidOperationException>(()=>EmberBuildSceneRegistry.ApplyRepair("before",()=>"after",()=>writes++,()=>writes++));
            Assert.AreEqual(0,writes);
            Assert.Throws<System.IO.IOException>(()=>EmberBuildSceneRegistry.ApplyRepair("before",()=>"before",
                ()=>{ writes++; throw new System.IO.IOException(); },()=>writes--));
            Assert.AreEqual(0,writes);
            EmberBuildSceneRegistry.ApplyRepair("before",()=>"before",()=>writes++,()=>writes--);
            Assert.AreEqual(1,writes);
        }

        [Test]
        public void LegacyUpgradeBindsFactoryAndOldIdentity()
        {
            var c = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                var plan = new EmberSceneMigration { template="fixture",project="fixture",legacyVersion="1.0.0",
                    legacyContentHash="prior",legacyFactorySha256=new string('A',64),oldSettings=EmberSettingsPresentation.Popup };
                Assert.Throws<System.InvalidOperationException>(()=>plan.RequireLegacy("1.0.0","custom",plan.legacyFactorySha256));
                Assert.Throws<System.InvalidOperationException>(()=>plan.RequireLegacy("1.0.0","prior","unmapped"));
                plan.RequireLegacy("1.0.0","prior",plan.legacyFactorySha256);
                var proof = Proof(c,"Lobby");
                proof.Mode = c.Mode = EmberSceneMode.Production;
                Assert.Throws<System.InvalidOperationException>(()=>plan.ValidateInstall(c,true));
                proof.Production = c.Production.Presentation = EmberSettingsPresentation.Popup;
                proof.LegacyBusinessId = plan.LegacyId;
                plan.ValidateInstall(c,true);
                var record = new DeployedTemplateRecord { templateId="fixture",sceneSchema=1,sceneUpgrade=true,sceneLegacyId=plan.LegacyId,
                    sceneLegacySettings=plan.oldSettings };
                EmberSceneMigration.CheckIdentity(record,c);
                Assert.AreEqual(EmberSceneMigration.ActionKind.Retain,
                    EmberSceneMigration.Classify(record,new TemplateInfo { id="fixture",version="1.0.1" },true,true));
                Assert.IsTrue(EmberSceneModeSnapshot.TryFreeze(c,proof,"Assets/Boot.unity",null,out var snapshot,out var error),error);
                var legacy = new EmberModeFactories();
                EmberModeFactories Normal(EmberSceneModeSnapshot _) => throw new System.InvalidOperationException("不得选择空骨架");
                Assert.IsTrue(snapshot.UsesLegacyBusiness);
                Assert.AreEqual(EmberSettingsPresentation.Popup,snapshot.Presentation);
                Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeBootstrap.CreateFactories(snapshot,Normal,"other",_=>legacy));
                Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeBootstrap.CreateFactories(snapshot,Normal,plan.LegacyId,null));
                Assert.AreSame(legacy,EmberSceneModeBootstrap.CreateFactories(snapshot,Normal,plan.LegacyId,_=>legacy));
                record.sceneLegacyId = "";
                Assert.Throws<System.InvalidOperationException>(()=>EmberSceneMigration.CheckIdentity(record,c));
            }
            finally { Object.DestroyImmediate(c); }
        }

        [TestCase("same")]
        [TestCase("missing")]
        [TestCase("swap")]
        [TestCase("reverse")]
        public void LegacyPatchChecksOrderedBaselineRoles(string change)
        {
            var prior = new EmberSceneMigration
            {
                template="fixture",project="fixture",legacyVersion="1.0.0",legacyContentHash="old",
                oldSettings=EmberSettingsPresentation.Popup,
                production=new[]{"Game/Main.unity","Game/World.unity","Game/Prefs.unity"},
                example=new[]{"Game/SampleMain.unity","Game/SampleWorld.unity","Game/SamplePrefs.unity"}
            };
            var record = new DeployedTemplateRecord
            {
                templateId=prior.template,sceneProject=prior.project,sceneLegacyId=prior.LegacyId,
                sceneLegacySettings=prior.oldSettings,sceneUpgrade=true,sceneSchema=1
            };
            var next = JsonUtility.FromJson<EmberSceneMigration>(JsonUtility.ToJson(prior));
            if (change=="same") { next.CheckContinuity(record,prior); return; }
            if (change=="missing") prior=null;
            if (change=="swap") (next.example,next.production)=(next.production,next.example);
            if (change=="reverse") System.Array.Reverse(next.production);
            Assert.Throws<System.InvalidOperationException>(()=>next.CheckContinuity(record,prior));
        }

        [Test]
        public void RepairReceiptRoundTripThenSyncAndRestoreOrigins()
        {
            var paths = new[] { EmberBuildSceneRegistry.DefaultPath,"Assets/Game/Scenes/MainScene.unity",
                "Assets/Game/Scenes/GameplayScene.unity","Assets/Game/Scenes/SettingsScene.unity" };
            if (paths.Any(p=>!AssetDatabase.LoadAssetAtPath<SceneAsset>(p))) Assert.Ignore("需要四个原工程资产");
            var absent = System.Guid.NewGuid().ToString("N");
            var phantom = JsonUtility.FromJson<EditorBuildSettingsScene>(
                "{\"m_enabled\":true,\"m_path\":\"Assets/FixtureAbsent.unity\",\"m_guid\":\"" + absent + "\"}");
            Assert.AreEqual(absent,phantom.guid.ToString());
            Assert.AreEqual("Assets/FixtureAbsent.unity",phantom.path);
            Assert.IsTrue(phantom.enabled);
            var rows = new[] { new EditorBuildSettingsScene(paths[0],true),phantom,
                new EditorBuildSettingsScene(paths[2],false),new EditorBuildSettingsScene(paths[1],true),
                new EditorBuildSettingsScene(paths[3],true) };
            var before = new EmberBuildSceneRegistry.RepairState
            {
                scenes=rows,registry="source",registryBytes="YQ==",globalBytes="Yg==",signature="before"
            };
            var json = JsonUtility.ToJson(before);
            EmberBuildSceneRegistry.RepairState Read() => JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(json);
            var disk = Read();
            before.VerifyReceipt(disk);
            Assert.Throws<System.IO.IOException>(()=>before.VerifyReceipt(
                JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(json.Replace(absent,System.Guid.NewGuid().ToString("N")))));
            Assert.Throws<System.IO.IOException>(()=>before.VerifyReceipt(
                JsonUtility.FromJson<EmberBuildSceneRegistry.RepairState>(json.Replace("FixtureAbsent","Other"))));
            var changed = Read();
            changed.scenes[1].enabled = false;
            Assert.Throws<System.IO.IOException>(()=>before.VerifyReceipt(changed));
            var origins = EmberBuildSceneRegistry.RepairOrigins(EmberSceneModeService.Enrollment(rows),
                disk.scenes.Select(s=>(s.path,s.guid.ToString(),s.enabled)).ToArray(),
                EmberSceneModeService.CaptureOrigins(rows).ToArray(),absent,
                (p,id)=>AssetDatabase.GUIDToAssetPath(id)==p && AssetDatabase.LoadAssetAtPath<SceneAsset>(p));
            var remaining = rows.Where(s=>s.guid.ToString()!=absent).ToArray();
            var restored = EmberSceneModeService.RestoreOrigins(origins);
            Assert.AreEqual(EmberSceneModeService.Rows(remaining),EmberSceneModeService.Rows(restored));
            Assert.IsTrue(EmberSceneModeService.MatchesEnrollment(EmberSceneModeService.Enrollment(remaining),restored));
            var r = new EmberSceneModeService.Result { Required=paths.Take(3).ToArray(),
                Proof=new EmberSceneProof { Entries=paths.Select(p=>(p,AssetDatabase.AssetPathToGUID(p),p)).ToArray() } };
            var projected = EmberSceneModeService.Plan(r,remaining);
            Assert.Throws<System.InvalidOperationException>(()=>EmberSceneModeService.CheckActivation(remaining,projected,false,origins));
            EmberSceneModeService.CheckActivation(remaining,projected,true,origins);
            Assert.IsTrue(EmberSceneModeService.MatchesEnrollment(EmberSceneModeService.Enrollment(projected),projected));
            Assert.IsFalse(EmberSceneModeService.RestoreOrigins(origins)[1].enabled);
        }

        internal static EmberSceneProof Proof(EmberSceneModeConfig config, string lobby)
        {
            string Id() => System.Guid.NewGuid().ToString("N");
            config.ProjectId = "fixture";
            config.Example = new EmberSceneGroup { Main = lobby, Gameplay = "Game", Settings = "Popup",
                Presentation = EmberSettingsPresentation.Popup };
            config.Production = new EmberSceneGroup { Main = "Prod", Gameplay = "World", Settings = "Overlay",
                Presentation = EmberSettingsPresentation.Additive };
            config.Extras = new[]
            {
                new EmberSceneExtra { Id = "both", Usage = EmberExtraUsage.Gameplay, Scope = EmberSceneScope.Shared, Scene = "Both" },
                new EmberSceneExtra { Id = "demo", Usage = EmberExtraUsage.Gameplay, Scene = "Demo" },
                new EmberSceneExtra { Id = "aux", Usage = EmberExtraUsage.Auxiliary, Scene = "Aux" }
            };
            return new EmberSceneProof
            {
                Schema = 1, Config = config, ConfigGuid = Id(), Token = Id(), ProjectId = config.ProjectId,
                Fingerprint = "fixture", Mode = config.Mode, Example = config.Example.Presentation,
                Production = config.Production.Presentation,
                Entries = new[]
                {
                    ("Startup", Id(), "Assets/Boot.unity"),
                    ("Example.Main", Id(), "Assets/" + lobby + ".unity"),
                    ("Example.Gameplay", Id(), "Assets/Game.unity"),
                    ("Example.Settings", Id(), "Assets/Popup.unity"),
                    ("Production.Main", Id(), "Assets/Prod.unity"),
                    ("Production.Gameplay", Id(), "Assets/World.unity"),
                    ("Production.Settings", Id(), "Assets/Overlay.unity"),
                    ("Shared.Gameplay.both", Id(), "Assets/Both.unity"),
                    ("Example.Gameplay.demo", Id(), "Assets/Demo.unity"),
                    ("Example.Auxiliary.aux", Id(), "Assets/Aux.unity")
                }
            };
        }

        [Test]
        public void LegacyGameplayUsesOneVerifiedIdWithoutSharingNewInstalls()
        {
            var config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                var proof = Proof(config,"Lobby");
                bool Freeze(out EmberSceneModeSnapshot result) =>
                    EmberSceneModeSnapshot.TryFreeze(config,proof,"Assets/Boot.unity",null,out result,out _);
                config.Mode = proof.Mode = EmberSceneMode.Production;
                Assert.IsTrue(Freeze(out var fresh));
                Assert.IsFalse(fresh.TryGetExtra("demo",EmberExtraUsage.Gameplay,out _));
                var permit = new EmberLegacyGameplay { id="demo", guid=proof.Entries[8].Guid,
                    definitionGuid=System.Guid.NewGuid().ToString("N"),referenceGuid=System.Guid.NewGuid().ToString("N") };
                proof.LegacyGameplay = new[] { permit };
                Assert.IsFalse(Freeze(out _));
                proof.LegacyBusinessId = "fixture/1.0.0/source";
                Assert.IsTrue(Freeze(out var old));
                Assert.IsTrue(old.TryGetExtra("demo",EmberExtraUsage.Gameplay,out string name));
                Assert.AreEqual("Demo",name);
                string encoded = EmberPlayerSceneProof.Encode(null,proof,new[]{"Assets/Boot.unity"});
                Assert.AreEqual(permit,JsonUtility.FromJson<EmberPlayerSceneProof>(encoded).legacyGameplay.Single());
                proof.LegacyGameplay[0].guid = proof.Entries[9].Guid;
                Assert.IsFalse(Freeze(out _));
                Assert.IsTrue(old.TryGetExtra("demo",EmberExtraUsage.Gameplay,out _));
                proof.LegacyGameplay = new[] { permit,permit };
                Assert.IsFalse(Freeze(out _));
                proof.LegacyGameplay = new[] { permit };
                config.Mode = proof.Mode = EmberSceneMode.Example;
                Assert.IsTrue(Freeze(out var example));
                Assert.IsTrue(example.TryGetExtra("demo",EmberExtraUsage.Gameplay,out _));
                proof.LegacyGameplay[0].id = "other";
                Assert.IsFalse(Freeze(out _));
            }
            finally { Object.DestroyImmediate(config); }
        }

        [Test]
        public void ModeSnapshotFreezesValuesAndChecksIndependentManifest()
        {
            var config = ScriptableObject.CreateInstance<EmberSceneModeConfig>();
            try
            {
                var proof = Proof(config, "Lobby");
                Assert.AreEqual(EmberSceneMode.Example, config.Mode);
                var serialized = JsonUtility.ToJson(config);
                config.Example.Main = "Changed";
                JsonUtility.FromJsonOverwrite(serialized, config);
                Assert.AreEqual("Lobby", config.Example.Main.SceneName);
                var paths = new[] { 0, 1, 2, 7, 8, 9 }.Select(i => proof.Entries[i].Path).ToArray();
                proof.BuildPaths = paths.ToArray();
                bool Valid() => EmberSceneModeSnapshot.TryFreeze(config, proof, paths[0], paths, out _, out _);
                Assert.IsTrue(EmberSceneModeSnapshot.TryFreeze(config, proof, paths[0], paths, out var first, out var reason), reason);
                config.Mode = EmberSceneMode.Production;
                Assert.IsFalse(Valid());
                config.Mode = EmberSceneMode.Example;
                config.Extras[0].Id = "demo";
                Assert.IsFalse(Valid());
                Assert.IsTrue(first.TryGetExtra("both", EmberExtraUsage.Gameplay, out _));
                config.Extras[0].Id = "both";
                config.Example.Main = "Replacement";
                Assert.IsFalse(Valid());
                proof.Entries[1] = ("Example.Main", System.Guid.NewGuid().ToString("N"), "Assets/Replacement.unity");
                proof.BuildPaths[1] = paths[1] = proof.Entries[1].Path;
                Assert.IsTrue(Valid());
                Assert.AreEqual("Lobby", first.Main);
                (paths[1], paths[2]) = (paths[2], paths[1]);
                Assert.IsFalse(Valid());
                paths = proof.BuildPaths.ToArray();
                proof.Schema++;
                Assert.IsFalse(Valid());
                proof.Schema--;
                proof.Entries[5].Guid = proof.Entries[3].Guid;
                Assert.IsFalse(Valid());
            }
            finally { Object.DestroyImmediate(config); }
        }

        private sealed class OtherLauncher : GameLauncher { }

        [TestCase(false)]
        [TestCase(true)]
        public void DisabledSelectionsRestoreOnSwitchClearAndRescan(bool reverse)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            var registry = typeof(EmberBuildSceneRegistry);
            var store = registry.GetProperty("Store", flags).GetValue(null);
            var original = JsonUtility.ToJson(store);
            var plan = registry.GetMethod("Plan", flags);
            var signature = registry.GetMethod("Signature", flags);
            var root = EmberBuildSceneRegistry.DefaultPath;
            const string a = "Assets/Game/Scenes/MainScene.unity";
            const string b = "Assets/Game/Scenes/GameplayScene.unity";
            if (EmberBuildSceneRegistry.RequiresBootstrap || new[] { root, a, b }.Any(p => !AssetDatabase.LoadAssetAtPath<SceneAsset>(p)))
                Assert.Ignore("需要默认启动和两个业务场景");
            Assert.AreEqual(root, EmberBuildSceneRegistry.ResolveBootstrap());
            string Key(EditorBuildSettingsScene[] scenes) => (string)signature.Invoke(null, new object[] { scenes });
            void Set(string name, object value) => store.GetType().GetField(name).SetValue(store, value);
            var list = new[] { new EditorBuildSettingsScene(root, true), new EditorBuildSettingsScene(reverse ? b : a, false),
                new EditorBuildSettingsScene(reverse ? a : b, false) };
            EditorBuildSettingsScene[] Preview(string path, bool selecting) =>
                (EditorBuildSettingsScene[])plan.Invoke(null, new object[] { list, path, path != root, selecting });
            try
            {
                list = Preview(root, false);
                var baseline = Key(list);
                var origin = registry.GetMethod("PlanWithOrigin", flags);
                foreach (var path in new[] { a, b, root })
                {
                    var before = Key(list);
                    var args = new object[] { list, path, path != root, true, null, null };
                    var next = (EditorBuildSettingsScene[])origin.Invoke(null, args);
                    Assert.AreEqual(Key(next), Key(Preview(path, true)));
                    Assert.AreEqual(before, Key(list));
                    Assert.AreEqual(path, next[0].path);
                    Assert.IsTrue(next.Single(item => item.path == path).enabled);
                    if (path != root)
                    {
                        Assert.AreEqual((path == a) == reverse ? 2 : 1, args[4]);
                        Assert.IsFalse((bool)args[5]);
                    }
                    Set("oldIndex", args[4]);
                    Set("oldEnabled", args[5]);
                    Set("mode", path == root ? 0 : 1);
                    Set("overrideGuid", path == root ? "" : AssetDatabase.AssetPathToGUID(path));
                    Set("lastPath", path == root ? "" : path);
                    Set("managed", path == root ? "" : Key(next));
                    list = next;
                    Assert.AreEqual(path, EmberBuildSceneRegistry.ResolveBootstrap());
                    var snapshot = JsonUtility.ToJson(store);
                    JsonUtility.FromJsonOverwrite(original, store);
                    JsonUtility.FromJsonOverwrite(snapshot, store);
                    Assert.AreEqual(snapshot, JsonUtility.ToJson(store));
                    Assert.AreEqual(Key(list), Key(Preview(path, false)));
                    Assert.AreEqual(Key(list), Key(Preview(path, false)));
                    Assert.AreEqual(snapshot, JsonUtility.ToJson(store));
                    if (path == b) Assert.IsFalse(list.Single(item => item.path == a).enabled);
                }
                Assert.AreEqual(baseline, Key(list));
                list = list.Concat(new[] { list[1] }).ToArray();
                Assert.Throws<TargetInvocationException>(() => Preview(a, true));
            }
            finally { JsonUtility.FromJsonOverwrite(original, store); }
        }

        [Test]
        public void PreviewRequiresOneActiveEnabledLauncher()
        {
            var path = EmberBuildSceneRegistry.DefaultPath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) Assert.Ignore("需要默认场景");
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var check = typeof(EmberBuildSceneRegistry).GetMethod("ValidateLauncher", BindingFlags.NonPublic | BindingFlags.Static);
                var launcher = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameLauncher>(true)).Single();
                var args = new object[] { scene, launcher.GetType(), path };
                void Reject() => Assert.That(Assert.Throws<TargetInvocationException>(() => check.Invoke(null, args)).InnerException,
                    Is.TypeOf<System.InvalidOperationException>());
                check.Invoke(null, args);
                // 同一路径的预览对象不能代替 Awake 实例。
                var inspect = typeof(EmberBuildSceneRegistry).GetMethod("Inspect", BindingFlags.NonPublic | BindingFlags.Static);
                var rejected = Assert.Throws<TargetInvocationException>(() =>
                    inspect.Invoke(null, new object[] { path, launcher, null }));
                StringAssert.Contains("启动对象不属于实际启动场景", rejected.InnerException.Message);
                launcher.enabled = false;
                Reject();
                launcher.enabled = true;
                launcher.gameObject.SetActive(false);
                Reject();
                launcher.gameObject.SetActive(true);
                var duplicate = Object.Instantiate(launcher.gameObject, launcher.transform, false);
                try
                {
                    duplicate.SetActive(false);
                    Reject();
                }
                finally { Object.DestroyImmediate(duplicate); }
                Object.DestroyImmediate(launcher);
                Reject();
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void ValidSceneIdentityDoesNotProveLauncherType()
        {
            var path = EmberBuildSceneRegistry.DefaultPath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) Assert.Ignore("未部署默认场景");
            var scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var check = typeof(EmberBuildSceneRegistry).GetMethod("ValidateLauncher", BindingFlags.Static | BindingFlags.NonPublic);
                var error = Assert.Throws<TargetInvocationException>(() =>
                    check.Invoke(null, new object[] { scene, typeof(OtherLauncher), path }));
                Assert.That(error.InnerException, Is.TypeOf<System.InvalidOperationException>());
                StringAssert.Contains(nameof(OtherLauncher), error.InnerException.Message);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void ExplicitGuidFollowsIdentityAndRejectsLostOrReusedPath()
        {
            var registry = typeof(EmberBuildSceneRegistry);
            var store = registry.GetProperty("Store", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            var type = store.GetType();
            var mode = type.GetField("mode");
            var guid = type.GetField("overrideGuid");
            var path = type.GetField("lastPath");
            var oldMode = mode.GetValue(store);
            var oldGuid = guid.GetValue(store);
            var oldPath = path.GetValue(store);
            var target = EmberBuildSceneRegistry.DefaultPath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(target)) Assert.Ignore("未部署默认场景");
            try
            {
                mode.SetValue(store, 1);
                path.SetValue(store, "Assets/AbsentBootstrapFixture.unity");
                guid.SetValue(store, "");
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ResolveBootstrap());
                guid.SetValue(store, AssetDatabase.AssetPathToGUID(target));
                Assert.That(EmberBuildSceneRegistry.ResolveBootstrap(), Is.EqualTo(target));
                const string reused = "Assets/Game/Scenes/MainScene.unity";
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(reused))
                {
                    path.SetValue(store, reused);
                    Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ResolveBootstrap());
                }
            }
            finally
            {
                mode.SetValue(store, oldMode);
                guid.SetValue(store, oldGuid);
                path.SetValue(store, oldPath);
            }
        }

        [Test]
        public void RestoringDisabledBootstrapLeavesBothPreviewsAndCurrentStable()
        {
            var registry = typeof(EmberBuildSceneRegistry);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var store = registry.GetProperty("Store", flags).GetValue(null);
            var type = store.GetType();
            var original = JsonUtility.ToJson(store);
            var plan = registry.GetMethod("Plan", flags);
            var signature = registry.GetMethod("Signature", flags);
            var target = EmberBuildSceneRegistry.DefaultPath;
            const string prior = "Assets/Game/Scenes/MainScene.unity";
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(prior)) Assert.Ignore("需要主场景");
            var current = new[] { new EditorBuildSettingsScene(prior, true), new EditorBuildSettingsScene(target, false) };
            var before = signature.Invoke(null, new object[] { current });
            try
            {
                type.GetField("mode").SetValue(store, 1);
                type.GetField("overrideGuid").SetValue(store, AssetDatabase.AssetPathToGUID(prior));
                type.GetField("oldIndex").SetValue(store, 1);
                type.GetField("oldEnabled").SetValue(store, false);
                type.GetField("managed").SetValue(store, before);
                var args = new object[] { current, target, false, true };
                var preview = (EditorBuildSettingsScene[])plan.Invoke(null, args);
                var confirm = (EditorBuildSettingsScene[])plan.Invoke(null, args);
                Assert.That(current[0].enabled, Is.True);
                Assert.That(preview.Single(s => s.path == prior).enabled, Is.False);
                Assert.That(signature.Invoke(null, new object[] { current }), Is.EqualTo(before));
                Assert.That(signature.Invoke(null, new object[] { confirm }),
                    Is.EqualTo(signature.Invoke(null, new object[] { preview })));
            }
            finally { JsonUtility.FromJsonOverwrite(original, store); }
        }

        [Test]
        public void NativeProofIsSingleUseAndIndependentOfRequestChecks()
        {
            var registry = typeof(EmberBuildSceneRegistry);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var store = registry.GetProperty("Store", flags).GetValue(null);
            var native = registry.GetField("_nativeProof", flags);
            var saved = native.GetValue(null);
            var original = JsonUtility.ToJson(store);
            var path = EmberBuildSceneRegistry.DefaultPath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) Assert.Ignore("需要默认场景");
            var scenes = new[] { path };
            var target = EditorUserBuildSettings.activeBuildTarget;
            try
            {
                native.SetValue(null, null);
                store.GetType().GetField("mode").SetValue(store, 1);
                store.GetType().GetField("overrideGuid").SetValue(store, AssetDatabase.AssetPathToGUID(path));
                store.GetType().GetField("lastPath").SetValue(store, path);
                EmberBuildSceneRegistry.CheckContent(path);
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ValidateBuild(scenes, target, true, null));
                var expired = EmberBuildSceneRegistry.PrepareBuild(scenes);
                expired.GetType().GetField("_issuedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(expired, EditorApplication.timeSinceStartup - 301);
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ValidateBuild(scenes, target, false, expired));
                native.SetValue(null, EmberBuildSceneRegistry.PrepareBuild(scenes));
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ValidateBuild(new string[0], target, true, null));
                Assert.IsNull(native.GetValue(null));
                native.SetValue(null, EmberBuildSceneRegistry.PrepareBuild(scenes));
                var proof = EmberBuildSceneRegistry.PrepareBuild(scenes);
                EmberBuildSceneRegistry.ValidateActualScenes(scenes);
                EmberBuildSceneRegistry.ValidateActualScenes(scenes);
                EmberBuildSceneRegistry.ValidateBuild(scenes, target, false, proof);
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ValidateBuild(scenes, target, false, proof));
                EmberBuildSceneRegistry.ValidateBuild(scenes, target, true, null);
                Assert.Throws<System.InvalidOperationException>(() => EmberBuildSceneRegistry.ValidateBuild(scenes, target, true, null));
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(original, store);
                native.SetValue(null, saved);
            }
        }

        [TestCase("Assets/Other.unity")]
        [TestCase(null)]
        public void ActualListRejectsWrongFirstScene(string path)
        {
            Assert.Throws<System.InvalidOperationException>(() =>
                EmberBuildSceneRegistry.ValidateActualScenes(path == null ? null : new[] { path }));
        }

        [Test]
        public void AutomatedTestRunIsRecognizedWithoutSceneSavePrompt()
        {
            var method = typeof(FrameworkSceneBootstrapper).GetMethod(
                "IsTestRunActive", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "测试运行检测入口缺失，Play Mode 入口可能重新弹出保存场景确认。");
            Assert.That((bool)method.Invoke(null, null), Is.True,
                "当前处于 Test Runner 运行中，必须识别为自动化测试以避免保存场景弹窗。");
        }
    }
}
