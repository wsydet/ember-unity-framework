// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using System.Linq;
using Ember.UPMManager.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Gate = Ember.UPMManager.Editor.EmberProjectOperationGate;

namespace Ember.Core.Editor
{
    public static partial class EmberProjectSetup
    {
        internal static partial class ConsumerPlanService
        {
            // 仅当前域可见。新程序集加载后自动清空，旧回执的序列化与摘要保持不变。
            private static string _awaitingReload;

            internal static void CheckCompilation(bool failed, bool awaitingReload)
            {
                if (failed) throw new InvalidOperationException("脚本编译失败，请先核对 Console 并修复编译错误。");
                if (awaitingReload) throw new InvalidOperationException("请等待脚本编译及域重载完成后续办。");
            }

            [Serializable]
            internal sealed class Receipt
            {
                public string id, title, input, expected, identity, baseline, cleanup, error, templateId;
                public string state = "提交状态未知";
                public bool committed, patch, prune, open;
                public int step;
                public string[] steps;
                public int schema;
                public bool running, simulated;
                public string seal, skill;
                [NonSerialized] internal string Path;
                internal bool Legacy => schema == 0;
                internal bool Complete => committed && !running && step == steps.Length;
                internal bool Pending => !string.IsNullOrWhiteSpace(cleanup) ||
                    (committed ? !Complete : state != "未提交" && state != "已回滚");
                internal bool CanResume => committed && !Legacy && !running && !Complete && string.IsNullOrEmpty(cleanup);
                internal bool WaitingForCompilation => schema == 3 && CanResume && step == 1;
                internal string Progress => running ? "执行结果未知，禁止重试" :
                    !string.IsNullOrWhiteSpace(cleanup) ? "清理待核" : Complete ? "同步步骤完成" : Legacy && committed ? "旧回执进度不明，禁止重试" : state;

                private string Status(string name)
                {
                    int index = Array.IndexOf(steps, name);
                    if (index < 0 || name == "场景处理" && !open) return "不适用";
                    if (index < step) return simulated ? "模拟完成" : "同步返回";
                    if (index == step && (running || Legacy && committed)) return "结果未知";
                    return "未执行";
                }

                private string SkillStatus => committed && !string.IsNullOrWhiteSpace(skill) ? skill : "待核";
                internal string Summary =>
                    $"{title}  ·  {id}  ·  {Progress}\n" +
                    $"文件：{(committed ? "已提交" : state)}    清理：{(!string.IsNullOrEmpty(cleanup) ? cleanup : committed ? "未报告残留" : "待核")}    Skill：{SkillStatus}\n" +
                    $"Build Settings：{Status("Build Settings")}    场景映射：{Status("场景映射")}    Refresh：{Status("Refresh")}    场景：{Status("场景处理")}\n" +
                    "资源导入：待核    编译：待核。请按操作 ID 和变更时间核对 Unity 导入记录、域重载及 Console。\n" +
                    $"回执：{Path}\n" + (Pending && !CanResume ? "保留回执及恢复目录，核对部署记录、原稿和相关步骤的实际结果，禁止重新部署。\n" : "") + error;
            }

            private static string[] Steps(bool patch, int schema) => schema == 3
                ? new[] { "Refresh", "Build Settings", "场景映射", "场景处理" }
                : patch
                ? new[] { "Refresh", "Build Settings", "场景映射" }
                : new[] { "Build Settings", "场景映射", "Refresh", "场景处理" };

            private static string Seal(Receipt r)
            {
                string previous = r.seal;
                r.seal = "";
                try { return Hash(new[] { new System.Collections.Generic.KeyValuePair<string, string>("receipt", JsonUtility.ToJson(r)) }); }
                finally { r.seal = previous; }
            }

            private static void Validate(Receipt r, string path)
            {
                bool Digest(string text) => text?.Length == 64 && text.All(Uri.IsHexDigit);
                if (r == null || !Guid.TryParseExact(r.id, "N", out _) || r.steps == null ||
                    !Steps(r.patch, r.schema).SequenceEqual(r.steps) || r.step < 0 || r.step > r.steps.Length ||
                    r.schema == 3 && (r.patch || r.prune) ||
                    !Digest(r.expected) || !Digest(r.input) || string.IsNullOrWhiteSpace(r.templateId) ||
                    r.patch && (!r.prune || r.open) || r.running && (!r.committed || r.step == r.steps.Length) ||
                    !r.committed && r.step != 0 || r.committed && (!Digest(r.identity) || !Digest(r.baseline)) ||
                    (!r.Legacy && (r.schema is not (2 or 3) || r.seal != Seal(r))) || r.Legacy && !string.IsNullOrEmpty(r.seal))
                    throw new IOException("回执格式、步骤或摘要不可信，保留现场并人工核对，禁止重放：" + path);
                r.Path = path;
            }

            // 同一 ID 递归进入也必须拒绝，不能释放外层操作的 owner。
            private sealed class Operation : IDisposable
            {
                private readonly string _id;
                internal Operation(string id, bool live)
                {
                    if (live) Gate.EnsureAvailable();
                    if (!string.IsNullOrEmpty(Gate.Owner)) throw new InvalidOperationException("项目中心操作占用：" + Gate.Owner);
                    _id = id;
                    Gate.Reserve(id);
                    try { Gate.Enter(id); }
                    catch { Gate.Release(id); throw; }
                }
                public void Dispose()
                {
                    Gate.Exit();
                    Gate.Release(_id);
                }
            }

            private static string Journal(string root) => Path.Combine(root, "Library/EmberConsumerOperation.json");

            internal static Receipt Latest(string root)
            {
                string path = Journal(root);
                EmberTemplateTransaction.ValidatePathLinks(path);
                if (!File.Exists(path)) return null;
                // 读取已打开版本，允许事务在 Windows 上原子替换目录项。
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using var reader = new StreamReader(stream);
                Receipt result;
                try { result = JsonUtility.FromJson<Receipt>(reader.ReadToEnd()); }
                catch (Exception ex) { throw new IOException("消费操作回执损坏，请保留现场：" + path + "\n" + ex.Message, ex); }
                Validate(result, path);
                return result;
            }

            private static void Save(string root, Receipt receipt, Action<string> checkpoint = null)
            {
                string path = Journal(root);
                EmberTemplateTransaction.ValidatePathLinks(path);
                receipt.seal = Seal(receipt);
                Validate(receipt, path);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N");
                File.WriteAllText(temp, JsonUtility.ToJson(receipt, true));
                checkpoint?.Invoke("progress:" + receipt.step);
                if (!File.Exists(path))
                {
                    File.Move(temp, path);
                    return;
                }

                // 外部读取者短时占用时仅重试同一份已写好的回执。绝不重跑提交或后处理。
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        File.Replace(temp, path, null);
                        return;
                    }
                    catch (IOException error) when (attempt < 4 && File.Exists(temp) && File.Exists(path)
                        && (error.HResult & 0xffff) is 32 or 33 or 1175)
                    {
                        System.Threading.Thread.Sleep(10 << attempt);
                    }
                }
            }

            internal static Receipt Apply(Plan p, Action<int> fault = null, Action<string> fixtureStep = null, Action<string> fixtureCheckpoint = null)
            {
                if (p.Live && (fault != null || fixtureStep != null || fixtureCheckpoint != null))
                    throw new InvalidOperationException("正式操作不允许夹具回调。");
                using var operation = new Operation(p.Id, p.Live);
                var last = Latest(p.Root);
                if (last?.Pending == true || last?.id != p.Token || last?.id == p.Id)
                    throw new InvalidOperationException("请核对原操作回执与现场，禁止重放。");
                var projection = p.Final();
                bool patch = p.Patch != null;
                int schema = p.Live && p.Action == Mode.First &&
                    EmberSceneMigration.ClassifySource(p.Source, null, p.Target, false) == EmberSceneMigration.ActionKind.Install ? 3 : 2;
                bool changesScripts = schema == 3 && projection.Paths.Any(path =>
                {
                    if (!path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                        !path.EndsWith(".asmdef", StringComparison.OrdinalIgnoreCase) &&
                        !path.EndsWith(".asmref", StringComparison.OrdinalIgnoreCase)) return false;
                    string old = Path.Combine(p.Root, "Assets", path);
                    return !File.Exists(old) || !File.ReadAllBytes(old).SequenceEqual(projection.Read(path));
                });
                var receipt = new Receipt { id = p.Id, title = p.Title, expected = projection.Digest,
                    input = p.Input, templateId = p.Target.id, patch = patch, prune = patch || p.Replace,
                    schema = schema, simulated = !p.Live, skill = string.IsNullOrEmpty(p.Skills) ? "无差异" : "随文件事务提交",
                    steps = Steps(patch, schema) };
                // 全量部署已在最终确认框中列出并确认 Skill 影响。
                var skills = patch ? null : p.Live && !p.Replace ? ConfirmLifecycleSkills(p.Root, p.Source, p.Target, false) : SkillsFor(p, p.Source);
                Verify(p, AssetPhase.Write);
                EmberTemplateCommitOptions options = null;
                bool started = false;
                try
                {
                    string staged = null;
                    VerifyStaging = path => staged = path;
                    Gate.ConfigureWriteGuard(() =>
                    {
                        Verify(p, AssetPhase.Write);
                        if (Gate.Owner != p.Id || Latest(p.Root)?.id != p.Token) throw new IOException("操作占用或回执变化。");
                        if (staged == null || Hash(Managed(staged)) != projection.Digest)
                            throw new IOException("暂存文件与已审阅候选不符，请重新预览。");
                        EnsureNoTemplateGuidCollisions(p.Root, staged, true);
                        Save(p.Root, receipt);
                        started = true;
                    });
                    int count;
                    if (patch)
                        count = CommitTemplatePatch(p.Patch, p.Target, p.Choices, p.Live, fault,
                            configureCommitForTest: value => options = value);
                    else if (p.Replace)
                        count = CommitConsumerTemplateReplacement(p.Root, p.Source, p.Target, skills, fault,
                            value => options = value, p.ReplacementScenes);
                    else count = CommitTemplateDeployment(p.Root, p.Source, p.Target, false, skills, fault, firstReceipt: receipt);
                    receipt.committed = true;
                    if (changesScripts) _awaitingReload = receipt.id;
                    // 全量部署已按原场景上下文恢复，不能用 Single 模式再关闭用户的其他场景。
                    receipt.open = !patch && !p.Replace && count > 0;
                    receipt.state = "文件已提交，后处理待办";
                    if (options?.RetainStage == true)
                        receipt.cleanup = "清理待办：" + options.StageRoot + " " + options.RecoveryReceiptPath + "\n";
                    receipt.identity = Hash(EmberTemplateRawTree.Capture(Path.Combine(p.Root, DeployedRecordsPath)).Nodes);
                    receipt.baseline = Hash(EmberTemplateRawTree.Capture(Path.Combine(p.Root, DeploymentBaselinePath)).Nodes);
                    Save(p.Root, receipt);
                }
                catch (Exception ex)
                {
                    if (!started) throw;
                    receipt.error = ex.ToString();
                    if (!receipt.committed && ex.Data["EmberFilesCommitted"] is true)
                    {
                        receipt.committed = true;
                        receipt.state = "文件已提交，场景恢复待核对";
                        receipt.identity = Hash(EmberTemplateRawTree.Capture(Path.Combine(p.Root, DeployedRecordsPath)).Nodes);
                        receipt.baseline = Hash(EmberTemplateRawTree.Capture(Path.Combine(p.Root, DeploymentBaselinePath)).Nodes);
                        Save(p.Root, receipt);
                        return receipt;
                    }
                    if (receipt.committed)
                        throw new IOException("文件已提交，回执未确认，禁止重试：" + Journal(p.Root) + "\n" + ex, ex);
                    else if (ex.Data["EmberRollbackCompleted"] is bool rolled)
                        receipt.state = rolled ? "已回滚" : "需要人工恢复";
                    else if (ex.Data["EmberFilesCommitted"] is false) receipt.state = "未提交";
                    receipt.cleanup = $"{ex.Data["EmberRetainStage"]} {ex.Data["EmberRecoveryReceipt"]}".Trim();
                    Save(p.Root, receipt);
                    return receipt;
                }
                finally
                {
                    VerifyStaging = null;
                    if (Gate.Owner == p.Id) Gate.ConfigureWriteGuard(null);
                    p.Cancel();
                }
                if (!receipt.CanResume) return receipt;
                return Continue(p.Root, receipt.id, p.Live, fixtureStep, fixtureCheckpoint);
            }

            internal static Receipt ResumeFixture(Plan p, Action<string> step, Action<string> checkpoint = null)
            {
                if (p.Live) throw new InvalidOperationException();
                using var operation = new Operation(p.Id, false);
                return Continue(p.Root, p.Id, false, step, checkpoint);
            }

            internal static bool AfterRefresh(Receipt r) => r.committed && r.schema == 3 && r.step > 0
                && r.steps != null && r.step < r.steps.Length && r.steps[0] == "Refresh";

            internal static Receipt Resume(string id)
            {
                using var operation = new Operation(id, true);
                return Continue(Directory.GetParent(Application.dataPath).FullName, id, true, null, null);
            }

            internal static void VerifySite(string root, Receipt r)
            {
                foreach (var item in new[] { (DeployedRecordsPath, r.identity), (DeploymentBaselinePath, r.baseline) })
                    if (Hash(EmberTemplateRawTree.Capture(Path.Combine(root, item.Item1)).Nodes) != item.Item2)
                        throw new IOException("文件已提交，现场变化：" + item.Item1 + "。请人工核对 " + r.Path);
                if (Hash(Managed(Path.Combine(root, "Assets"))) != r.expected)
                    throw new IOException("文件已提交，Assets 受管目录与候选不符，请人工核对 " + r.Path);
            }

            private static void RequireCurrent(string root, Receipt r)
            {
                var current = Latest(root);
                if (Gate.Owner != r.id || current?.id != r.id || current.seal != r.seal)
                    throw new IOException("操作占用或回执已变化，禁止继续：" + r.Path);
            }

            private static Receipt Continue(string root, string id, bool live, Action<string> fixtureStep, Action<string> checkpoint)
            {
                var r = Latest(root);
                if (r == null || r.id != id || !r.CanResume || r.simulated == live || Gate.Owner != id)
                    throw new InvalidOperationException("回执不允许续办。请核对 " + Journal(root) + "\n" + r?.Summary);
                if (live) CheckEditor(AfterRefresh(r) ? AssetPhase.AfterRefresh : AssetPhase.Resume);
                VerifySite(root, r);
                while (r.step < r.steps.Length)
                {
                    string name = r.steps[r.step];
                    RequireCurrent(root, r);
                    try
                    {
                        checkpoint?.Invoke("before:" + name);
                        // 先严格复验，再进入不可重放的 running 状态。脚本尚未加载或校验失败均保留续办权。
                        if (live && r.schema == 3 && r.step > 0)
                        {
                            CheckEditor(AfterRefresh(r) ? AssetPhase.AfterRefresh : AssetPhase.Resume);
                            CheckCompilation(EditorUtility.scriptCompilationFailed, _awaitingReload == r.id);
                            var mode = EmberSceneModeService.Resolve();
                            mode.Check();
                            if (mode.State != SceneModeState.Ready) throw new InvalidOperationException("首次部署的场景接入尚未就绪。");
                        }
                        if (live && name == "场景处理" && r.open)
                            CheckEditor(AfterRefresh(r) ? AssetPhase.AfterRefresh : AssetPhase.Resume);
                    }
                    catch (Exception ex)
                    {
                        r.error = name + " 尚未执行：" + ex;
                        Save(root, r);
                        return r;
                    }

                    // 写入成功后才允许副作用。没有完成证明时，重载或续办都不得再次调用。
                    r.running = true;
                    if (r.schema == 3) r.state = "文件已提交，后处理待办";
                    r.error = "";
                    Save(root, r);
                    string runningSeal = r.seal;
                    int index = r.step;
                    try
                    {
                        RequireCurrent(root, r);
                        if (!live) fixtureStep?.Invoke(name);
                        else RunStep(r, name);
                        checkpoint?.Invoke("after:" + name);
                        RequireCurrent(root, r);
                        r.step++;
                        r.running = false;
                        if (r.WaitingForCompilation) r.state = "文件已提交，等待编译后续办";
                        if (r.Complete) r.state = string.IsNullOrEmpty(r.cleanup) ? "同步步骤完成" : "文件已提交，清理待办";
                        Save(root, r, checkpoint);
                        if (r.WaitingForCompilation) return r;
                    }
                    catch (Exception ex)
                    {
                        var durable = Latest(root);
                        if (durable?.id != id || !durable.running || durable.step != index || durable.seal != runningSeal)
                            throw new IOException("后处理结果请人工核对，禁止重试：" + r.Path + "\n" + ex, ex);
                        durable.error = name + " 结果未知：" + ex;
                        try { Save(root, durable); }
                        catch (Exception writeError)
                        {
                            throw new IOException("无法记录异常，禁止重试：" + r.Path + "\n" + ex + "\n" + writeError, ex);
                        }
                        return durable;
                    }
                }
                return r;
            }

            private static void RunStep(Receipt r, string name)
            {
                switch (name)
                {
                    case "Refresh": AssetDatabase.Refresh(); break;
                    case "Build Settings": RegisterBuildSettings(r.prune); break;
                    case "场景映射": EmberSceneMappingCreator.EnsureAndRescan(); break;
                    case "场景处理":
                        string scene = EmberBuildSceneRegistry.ResolveBootstrap();
                        if (r.open && File.Exists(scene)) EditorSceneManager.OpenScene(scene);
                        break;
                    default: throw new InvalidDataException(name);
                }
            }
        }
    }
}
