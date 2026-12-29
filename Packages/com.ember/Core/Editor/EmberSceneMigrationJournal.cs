using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    // 在原事务的最终校验内封存后像。撤回只接受本机本项目的原件和完整匹配的后像。
    [Serializable]
    internal sealed class EmberSceneMigrationJournal
    {
        [Serializable] internal sealed class Item { public string path, before, after; }
        const string Folder = "Library/EmberSceneMigration";
        const string Registry = "ProjectSettings/EmberBuildScenes.asset";
        const string Settings = "ProjectSettings/EditorBuildSettings.asset";
        static string Key => "Ember.Migration." + Hash128.Compute(Application.dataPath);
        public string id, registry, afterRegistry, afterRows;
        public string[] scenes;
        public bool[] enabled;
        public Item[] items;
        public string profile;
        internal static string Ticket => EditorPrefs.GetString(Key,"");
        [NonSerialized] string ticket, beforeRows, expectedRegistry, expectedRows;
        [NonSerialized] string pendingRegistry, pendingGlobal;
        [NonSerialized] string reviewedGlobal;
        internal bool ReviewedGlobal => reviewedGlobal!=null;
        [NonSerialized] EditorBuildSettingsScene[] originalRows;
        public LegacySceneProtection protectedScenes;
        public bool upgrade;

        internal void VerifyProtected()
        {
            if (string.IsNullOrEmpty(profile) || profile!=LegacySceneProtection.Profile() ||
                upgrade!=(protectedScenes!=null))
                throw new IOException("缺少迁移保护凭据或独立 Profile 已变化，请保留原件");
            protectedScenes?.Verify(Application.dataPath);
            protectedScenes?.GuardTargets(Application.dataPath,items.Select(i=>i.path));
        }

        internal static string Digest(string file) => Hash128.Compute(EmberSceneModeService.Pack(
            EmberTemplateRawTree.Capture(file).Nodes.Select(x=>EmberSceneModeService.Pack(x.Key,x.Value)).ToArray())).ToString();

        string Backup(int i) => Path.Combine(Folder,id,i.ToString());
        static void Copy(string from,string to)
        {
            EmberTemplateTransaction.ValidatePathLinks(from);
            EmberTemplateTransaction.ValidatePathLinks(to);
            if (Directory.Exists(from)) EmberTemplateTransaction.CopyDirectory(from,to);
            else if (File.Exists(from)) File.Copy(from,to);
        }

        internal static EmberSceneMigrationJournal Capture(IReadOnlyList<TemplateTransactionTarget> targets,
            LegacySceneProtection protection=null,bool fullDeployment=false)
        {
            var reviewed=fullDeployment ? EmberBuildSceneRegistry.PreviewGlobalScenes() : null;
            var rows = EditorBuildSettings.globalScenes;
            var j = new EmberSceneMigrationJournal
            {
                reviewedGlobal=reviewed,
                id = Guid.NewGuid().ToString("N"),
                ticket=Ticket,originalRows=rows,beforeRows=EmberSceneModeService.Rows(rows),
                profile=LegacySceneProtection.Profile(),protectedScenes=protection,upgrade=protection!=null,
                registry = JsonUtility.ToJson(EmberBuildSceneDeclarations.instance),
                scenes = rows.Select(s=>s.guid.ToString()).ToArray(), enabled = rows.Select(s=>s.enabled).ToArray(),
                items = targets.Select(t=>t.DestinationPath).Append(Settings).Append(Registry)
                    .Select(p=>new Item { path = Path.GetFullPath(p), before = Digest(p) }).ToArray()
            };
            j.expectedRegistry=j.registry;
            j.expectedRows=j.beforeRows;
            j.VerifyProtected();
            var directory = Path.Combine(Folder,j.id);
            EmberTemplateTransaction.ValidatePathLinks(directory);
            Directory.CreateDirectory(directory);
            for (int i=0;i<j.items.Length;i++)
            {
                var item = j.items[i];
                Copy(item.path,j.Backup(i));
                if (Digest(j.Backup(i)) != item.before) throw new IOException("前像变化：" + item.path);
            }
            if (j.ReviewedGlobal) j.VerifyBefore();
            File.WriteAllText(Path.Combine(directory,"before.json"),JsonUtility.ToJson(j,true));
            return j;
        }

        internal static void RequireKnown(string path,string expected,string actual)
        {
            if (actual!=expected) throw new IOException("迁移期间发生外部变化，保留现场："+path);
        }

        int GlobalIndex => items.Length-2;
        int RegistryIndex => items.Length-1;
        string Pending(int index) => index==GlobalIndex ? pendingGlobal : pendingRegistry;

        internal void VerifyProgress()
        {
            VerifyProtected();
            RequireKnown(Key,ticket,Ticket);
            RequireKnown(Registry,expectedRegistry,JsonUtility.ToJson(EmberBuildSceneDeclarations.instance));
            RequireKnown(Settings,expectedRows,EmberSceneModeService.Rows(EditorBuildSettings.globalScenes));
            for (int i=GlobalIndex;i<items.Length;i++)
            {
                RequireKnown(Backup(i),items[i].before,Digest(Backup(i)));
                RequireKnown(items[i].path,Pending(i)??items[i].before,Digest(items[i].path));
            }
        }

        internal void VerifyBefore()
        {
            RequireKnown(Registry,registry,expectedRegistry);
            RequireKnown(Settings,beforeRows,expectedRows);
            if (ReviewedGlobal) RequireKnown(Settings,reviewedGlobal,EmberBuildSceneRegistry.GlobalSceneFingerprint());
            VerifyProgress();
        }

        internal void RegistryChanged()
        {
            expectedRegistry=JsonUtility.ToJson(EmberBuildSceneDeclarations.instance);
            VerifyProgress();
        }

        internal void PersistRegistry()
        {
            string projection=Path.Combine(Folder,id,"registry.projected");
            EmberTemplateTransaction.ValidatePathLinks(projection);
            if (File.Exists(projection)) throw new IOException("登记投影路径占用："+projection);
            UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(
                new UnityEngine.Object[]{EmberBuildSceneDeclarations.instance},projection,true);
            VerifyProgress();
            pendingRegistry=Digest(projection);
            File.Copy(projection,items[RegistryIndex].path,true);
            VerifyProgress();
        }

        internal void SetRows(EditorBuildSettingsScene[] projected)
        {
            VerifyProgress();
            expectedRows=EmberSceneModeService.Rows(projected);
            if (expectedRows!=beforeRows) EditorBuildSettings.globalScenes=projected;
            VerifyProgress();
        }

        internal void PrepareGlobal(string projected)
        {
            VerifyProgress();
            pendingGlobal=Digest(projected);
        }

        internal static void PublishTicket(string original,string next,Func<string> read,Action<string> write)
        {
            RequireKnown("迁移票据",original,read());
            write(next);
            RequireKnown("迁移票据回读",next,read());
        }

        internal void Seal()
        {
            VerifyProgress();
            afterRegistry=expectedRegistry;
            afterRows=expectedRows;
            foreach (var item in items) item.after = Digest(item.path);
            var file = Path.Combine(Folder,id,"after.json");
            File.WriteAllText(file,JsonUtility.ToJson(this,true));
            var next=id + ":" + Digest(file);
            VerifyProgress();
            PublishTicket(ticket,next,()=>Ticket,value=>EditorPrefs.SetString(Key,value));
        }

        internal static void RestoreKnown(string path,string before,string written,Func<string> read,Action restore)
        {
            var current=read();
            if (current==before) return;
            if (written==null) throw new IOException("迁移尚未写入，保留外部变化："+path);
            RequireKnown(path,written,current);
            restore();
            RequireKnown(path,before,read());
        }

        internal static void RestoreFile(Item item,string backup,string written)
        {
            RequireKnown(backup,item.before,Digest(backup));
            RestoreKnown(item.path,item.before,written,()=>Digest(item.path),()=>
            {
                RequireKnown(backup,item.before,Digest(backup));
                RequireKnown(item.path,written,Digest(item.path));
                if (File.Exists(backup)) File.Copy(backup,item.path,true);
                else if (File.Exists(item.path)) File.Delete(item.path);
            });
        }

        internal void RestoreSettings()
        {
            // 独立回退已知本轮写入，不以一个未知项阻止其他可证明的回退。
            var failures=new List<Exception>();
            void Attempt(Action rollback)
            {
                try { rollback(); }
                catch(Exception error) { failures.Add(error); }
            }
            Attempt(()=>RestoreKnown(Registry,registry,expectedRegistry,
                ()=>JsonUtility.ToJson(EmberBuildSceneDeclarations.instance),
                ()=>JsonUtility.FromJsonOverwrite(registry,EmberBuildSceneDeclarations.instance)));
            Attempt(()=>RestoreKnown(Settings,beforeRows,expectedRows,
                ()=>EmberSceneModeService.Rows(EditorBuildSettings.globalScenes),
                ()=>EditorBuildSettings.globalScenes=originalRows));
            for (int i=GlobalIndex;i<items.Length;i++)
                Attempt(()=>RestoreFile(items[i],Backup(i),Pending(i)));
            if (failures.Count!=0) throw new AggregateException("迁移设置未完整回退，保留原件："+id,failures);
        }

        internal static void CommitRevert(IReadOnlyList<TemplateTransactionTarget> targets,
            Action verifyAfter,Action restoreBefore,Action verifyBefore,Action recoverMemory)
        {
            bool touched = false;
            try
            {
                EmberTemplateTransaction.CommitPreparedTargets(targets,i=>
                {
                    if (i != targets.Count-1) return;
                    touched = true;
                    // 旧文件仍在原事务的备份中。设置处理或校验失败时先复原内存，再让原事务恢复精确字节。
                    try { restoreBefore(); verifyBefore(); }
                    catch { recoverMemory(); throw; }
                },beforeWrite:verifyAfter);
            }
            catch
            {
                if (touched) verifyAfter();
                throw;
            }
        }

        [MenuItem("Ember/撤回最近一次场景迁移")]
        static void Revert()
        {
            EmberProjectSetup.ConsumerPlanService.CheckEditor();
            var token = EditorPrefs.GetString(Key,"").Split(':');
            if (token.Length != 2 || !Guid.TryParseExact(token[0],"N",out _))
                throw new InvalidOperationException("没有可撤回的迁移");
            var file = Path.Combine(Folder,token[0],"after.json");
            if (Digest(file) != token[1]) throw new IOException("撤回凭据已变化");
            var j = JsonUtility.FromJson<EmberSceneMigrationJournal>(File.ReadAllText(file));
            j.VerifyProtected();
            if (!EditorUtility.DisplayDialog("撤回迁移及对应补丁",string.Join("\n",j.items.Select(i=>i.path)),"撤回","取消")) return;
            EmberProjectSetup.ConsumerPlanService.CheckEditor();
            var stage = Path.Combine(Folder,Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(stage);
            Directory.CreateDirectory(stage);
            var targets = new List<TemplateTransactionTarget>();
            for (int i=0;i<j.items.Length;i++)
            {
                var item = j.items[i];
                var copy = Path.Combine(stage,i.ToString());
                Copy(j.Backup(i),copy);
                if (Digest(copy) != item.before) throw new IOException("原件变化：" + item.path);
                targets.Add(new TemplateTransactionTarget(copy,item.path,true));
            }
            if (j.items.Any(item=>Digest(item.path) != item.after)) throw new IOException("目标已更改，保留现场");
            AssetDatabase.DisallowAutoRefresh();
            try
            {
                var store = EmberBuildSceneDeclarations.instance;
                var current = EditorBuildSettings.globalScenes;
                void CheckAfter()
                {
                    j.VerifyProtected();
                    if (EditorPrefs.GetString(Key,"")!=string.Join(":",token))
                        throw new IOException("撤回票据已变化");
                    if (Digest(file) != token[1] || j.items.Any(item=>Digest(item.path) != item.after)
                        || JsonUtility.ToJson(store) != j.afterRegistry || EmberSceneModeService.Rows(EditorBuildSettings.globalScenes) != j.afterRows)
                        throw new IOException("后像不符，保留撤回凭据并停止");
                }
                void CheckBefore()
                {
                    j.VerifyProtected();
                    RequireKnown(Key,string.Join(":",token),Ticket);
                    var rows = EditorBuildSettings.globalScenes;
                    if (j.items.Any(item=>Digest(item.path) != item.before) || JsonUtility.ToJson(store) != j.registry
                        || !rows.Select(r=>r.guid.ToString()).SequenceEqual(j.scenes) || !rows.Select(r=>r.enabled).SequenceEqual(j.enabled))
                        throw new IOException("恢复后原件校验失败");
                }
                // 撤回由文件事务恢复磁盘。此处只在匹配的前后像之间切换内存，不能复用安装中的写入进度。
                var previous=j.scenes.Select((s,i)=>new EditorBuildSettingsScene(new GUID(s),j.enabled[i])).ToArray();
                string previousRows=EmberSceneModeService.Rows(previous);
                void RestoreMemory(string target,string from,EditorBuildSettingsScene[] rows,string fromRows)
                {
                    RestoreKnown(Registry,target,from,()=>JsonUtility.ToJson(store),
                        ()=>JsonUtility.FromJsonOverwrite(target,store));
                    RestoreKnown(Settings,EmberSceneModeService.Rows(rows),fromRows,
                        ()=>EmberSceneModeService.Rows(EditorBuildSettings.globalScenes),
                        ()=>EditorBuildSettings.globalScenes=rows);
                }
                CommitRevert(targets,CheckAfter,()=>RestoreMemory(j.registry,j.afterRegistry,previous,j.afterRows),
                    CheckBefore,()=>RestoreMemory(j.afterRegistry,j.registry,current,previousRows));
                EditorPrefs.DeleteKey(Key);
            }
            finally { AssetDatabase.AllowAutoRefresh(); }
            AssetDatabase.Refresh();
        }
    }
}
