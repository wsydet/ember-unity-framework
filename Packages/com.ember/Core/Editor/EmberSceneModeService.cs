using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.Core.Editor
{
    public enum SceneModeState { LegacyDefault, LegacyExplicit, Pending, Ready, Conflict }

    [InitializeOnLoad]
    public static class EmberSceneModeService
    {
        public sealed class Result
        {
            public SceneModeState State;
            public string Signature, Diagnostic;
            public EmberSceneProof Proof;
            public string[] Required;
            public bool Preview;
            internal EmberSceneModeSnapshot Snapshot;
            internal readonly Dictionary<string, Action<EmberSceneField>> Bind = new();
            public void Check()
            {
                if (State == SceneModeState.Conflict || Preview)
                    throw new InvalidOperationException(Diagnostic ?? "临时预览不能执行");
            }
        }

        public static event Action Changed;
        static bool writing;
        static EmberBuildSceneDeclarations Store => EmberBuildSceneDeclarations.instance;
        static EmberSceneModeService()
        {
            EditorApplication.projectChanged += Notify;
            EditorApplication.delayCall += Notify;
            Undo.undoRedoEvent += OnUndo;
        }

        const string UNDO_NAME = "场景模式";
        internal static string UndoWarning { get; private set; }

        // 仅存本次编辑器会话的组、资产与两端状态摘要，域重载后仍可校验。
        static string UndoKey(int group, string guid, bool redo) => $"Ember.SceneMode.{group}.{guid}.{redo}";

        static void OnUndo(in UndoRedoInfo undo)
        {
            try
            {
                if (undo.undoName != UNDO_NAME || string.IsNullOrEmpty(Store.modeConfig)) return;
                var config = AssetDatabase.LoadAssetAtPath<EmberSceneModeConfig>(AssetDatabase.GUIDToAssetPath(Store.modeConfig));
                if (!config) return;
                var key = UndoKey(undo.undoGroup, Store.modeConfig, undo.isRedo);
                var expected = SessionState.GetString(key, "");
                if (expected.Length == 0) return;
                bool busy = writing || EmberSceneModeControls.Busy;
                if (!busy && Resolve().Proof?.Config != config) busy = true;
                UndoWarning = SaveUndoTarget(config, expected, busy) ? null :
                    "场景模式撤销后未自动保存，请核对项目状态与配置草稿。";
            }
            finally { Notify(); }
        }

        static bool SaveUndoTarget(UnityEngine.Object config, string expected, bool busy)
        {
            if (busy || !config || string.IsNullOrEmpty(expected) ||
                Hash128.Compute(EditorJsonUtility.ToJson(config)).ToString() != expected) return false;
            AssetDatabase.SaveAssetIfDirty(config);
            return !EditorUtility.IsDirty(config);
        }

        static void Notify() => Changed?.Invoke();

        internal static string Pack(params string[] values) =>
            string.Concat(values.Select(v => v == null ? "-1:" : v.Length + ":" + v));

        public static string Context()
        {
            var profile = BuildProfile.GetActiveBuildProfile();
            var path = profile ? AssetDatabase.GetAssetPath(profile) : "";
            return Pack(path, profile ? AssetDatabase.AssetPathToGUID(path) : "",
                profile ? AssetDatabase.GetAssetDependencyHash(path).ToString() : "",
                profile ? profile.overrideGlobalScenes.ToString() : "",
                Rows(EmberBuildSceneRegistry.GetEffectiveScenes()), Rows(EditorBuildSettings.globalScenes));
        }

        internal static string Summary(EditorBuildSettingsScene[] rows) =>
            string.Join("\n",rows.Select(s=>(s.enabled ? "+ " : "- ")+s.path));

        internal static void CheckActivation(EditorBuildSettingsScene[] original,EditorBuildSettingsScene[] projected,bool confirmed,
            IEnumerable<EmberBuildSceneDeclarations.Origin> origins = null)
        {
            if (confirmed) return;
            var disabled = new HashSet<string>(original.Where(s=>!s.enabled).Select(s=>s.guid.ToString()));
            if (origins != null)
                foreach (var origin in origins)
                    if (!origin.enabled && !original.Any(s=>s.guid.ToString()==origin.guid)) disabled.Add(origin.guid);
            if (projected.Any(p=>p.enabled && disabled.Contains(p.guid.ToString())))
                throw new InvalidOperationException("需要启用原禁用场景，请先在项目中心预览并确认同步");
        }

        internal static List<EmberBuildSceneDeclarations.Origin> CaptureOrigins(EditorBuildSettingsScene[] rows) =>
            rows.Select((row,i)=>new EmberBuildSceneDeclarations.Origin { guid=row.guid.ToString(), index=i, enabled=row.enabled }).ToList();

        internal static EditorBuildSettingsScene ResolveOrigin(string guid,bool enabled)
        {
            var path=AssetDatabase.GUIDToAssetPath(guid);
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path) || AssetDatabase.AssetPathToGUID(path)!=guid)
                throw new InvalidOperationException("原场景缺失："+guid);
            return new EditorBuildSettingsScene(path,enabled);
        }

        internal static EditorBuildSettingsScene[] RestoreOrigins(IEnumerable<EmberBuildSceneDeclarations.Origin> origins)
            => RestoreOrigins(origins,ResolveOrigin);

        internal static EditorBuildSettingsScene[] RestoreOrigins(IEnumerable<EmberBuildSceneDeclarations.Origin> origins,
            Func<string,bool,EditorBuildSettingsScene> resolve)
        {
            return origins.OrderBy(o=>o.index).Select((o,i)=>
            {
                var row=resolve(o.guid,o.enabled);
                if (i!=o.index || row==null || row.guid.ToString()!=o.guid || row.enabled!=o.enabled)
                    throw new InvalidOperationException("原场景缺失或顺序不可信："+o.guid);
                return row;
            }).ToArray();
        }

        internal static string Rows(EditorBuildSettingsScene[] rows) =>
            Pack(rows.Select(s => Pack(s.path, s.guid.ToString(), s.enabled.ToString())).ToArray());

        // 编辑接入长期按有序 GUID 和开关核对。短期预览及构建仍用含路径的 Rows。
        internal static string Enrollment(EditorBuildSettingsScene[] rows) =>
            Enrollment(rows.Select(s=>(s.guid.ToString(),s.enabled)));

        internal static string Enrollment(IEnumerable<(string Guid,bool Enabled)> rows) =>
            "v2|" + Pack(rows.Select(s=>Pack(s.Guid,s.Enabled.ToString())).ToArray());

        internal static bool MatchesEnrollment(string saved,EditorBuildSettingsScene[] current) =>
            MatchesEnrollment(saved,current.Select(s=>(s.path,s.guid.ToString(),s.enabled)),(path,id)=>
                AssetDatabase.GUIDToAssetPath(id) == path && AssetDatabase.AssetPathToGUID(path) == id &&
                AssetDatabase.LoadAssetAtPath<SceneAsset>(path));

        internal static bool MatchesEnrollment(string saved,IEnumerable<(string Path,string Guid,bool Enabled)> rows,
            Func<string,string,bool> validAsset)
        {
            if (saved == null) return false;
            var current = rows.ToArray();
            var seen = new HashSet<string>();
            if (current.Any(s=>string.IsNullOrEmpty(s.Path) || !seen.Add(s.Guid) || !validAsset(s.Path,s.Guid))) return false;
            if (saved.StartsWith("v2|",StringComparison.Ordinal))
                return saved == Enrollment(current.Select(s=>(s.Guid,s.Enabled)));

            // 兼容 I2 的 Pack(Pack(path,guid,enabled),...)；只忽略旧路径，严格验证嵌套长度和剩余字段。
            int cursor = 0;
            foreach (var row in current)
            {
                if (!ReadPart(saved,ref cursor,out var entry)) return false;
                int field = 0;
                if (!ReadPart(entry,ref field,out var path) || string.IsNullOrEmpty(path) ||
                    entry.Substring(field) != Pack(row.Guid,row.Enabled.ToString())) return false;
            }
            return cursor == saved.Length;
        }

        static bool ReadPart(string data,ref int cursor,out string part)
        {
            part = null;
            int colon = data.IndexOf(':',cursor);
            if (colon <= cursor || !int.TryParse(data.Substring(cursor,colon-cursor),
                System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int length)
                || length > data.Length-colon-1) return false;
            part = data.Substring(colon+1,length);
            cursor = colon+1+length;
            return true;
        }

        public static bool Declared => !string.IsNullOrEmpty(Store.modeProject + Store.modeStartup + Store.modeConfig)
            || AssetDatabase.FindAssets("t:EmberSceneModeConfig", new[] { "Assets" }).Length > 0
            || (!EmberProjectSetup.IsEmbeddedPackage() && EmberProjectSetup.GetActiveDeployedTemplate()?.sceneSchema is > 0);

        public static Result Resolve(EmberSceneMode? previewMode = null) => Read(previewMode, null, false);

        /// <summary>只读复核当前模式、有效清单和精确物理身份。空内容 ID 仅检查未登记，不授予制作权限。</summary>
        public static string TrialSceneSignature(string hostId, string hostPath, string hostGuid,
            (string Id, string Path, string Guid)[] contents)
        {
            var result = EditorApplication.isPlaying ? Read(null, null, true) : Resolve();
            var session = EmberSceneModeBootstrap.Current;
            if (result.State != SceneModeState.Ready || result.Preview ||
                (EditorApplication.isPlaying && (session == null || !session.IsCurrent ||
                    session.Snapshot.Fingerprint != result.Signature)))
                throw new InvalidOperationException(result.Diagnostic ?? "场景模式未就绪或会话已过期。");
            Validate(result, EmberBuildSceneRegistry.GetEffectiveScenes().Where(s => s.enabled).Select(s => s.path).ToArray());
            return CheckTrialScenes(result, hostId, hostPath, hostGuid, contents);
        }

        internal static string CheckTrialScenes(Result result, string hostId, string hostPath, string hostGuid,
            (string Id, string Path, string Guid)[] contents)
        {
            var snapshot = result.Snapshot;
            if (!snapshot.TryResolveExtraIdentity(hostId, EmberExtraUsage.Gameplay, out var host) ||
                host.Path != hostPath || host.Guid != hostGuid ||
                (host.Scope != EmberSceneScope.Shared && host.Scope != (EmberSceneScope)snapshot.Mode))
                throw new InvalidOperationException("制作宿主未登记到当前组或身份已变化：" + hostPath);
            var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stamp = new List<string> { result.Signature, snapshot.Mode.ToString(), hostId, hostPath, hostGuid };
            foreach (var item in contents)
            {
                if (string.IsNullOrEmpty(item.Guid) || !guids.Add(item.Guid) ||
                    AssetDatabase.GUIDToAssetPath(item.Guid) != item.Path || AssetDatabase.AssetPathToGUID(item.Path) != item.Guid ||
                    !AssetDatabase.LoadAssetAtPath<SceneAsset>(item.Path))
                    throw new InvalidOperationException("制作内容重复或失效：" + item.Path);
                if (item.Id == null)
                {
                    if (!item.Path.StartsWith("Assets/", StringComparison.Ordinal) ||
                        result.Proof.Entries.Any(e => e.Guid == item.Guid || e.Path == item.Path) ||
                        Store.entries.Any(e => e.guid == item.Guid) || Store.retired.Contains(item.Guid))
                        throw new InvalidOperationException("制作专属场景与已有登记冲突：" + item.Path);
                }
                else if (!snapshot.TryResolveExtraIdentity(item.Id, EmberExtraUsage.Auxiliary, out var scene) ||
                    !scene.Matches(item.Path, item.Guid))
                    throw new InvalidOperationException("附加内容未授权或错绑：" + item.Id);
                stamp.Add(Pack(item.Id ?? "", item.Path, item.Guid, AssetDatabase.GetAssetDependencyHash(item.Path).ToString()));
            }
            return Hash128.Compute(Pack(stamp.ToArray())).ToString();
        }

        public static string BuildSignature => Read(null,null,true).Signature;
        public static void ValidateRequest(string[] scenes,bool development) => Validate(Resolve(),scenes,development);

        internal static Result Read(EmberSceneMode? preview, GameLauncher actual, bool building,
            EmberSceneMigration.StartupImports imports = null)
        {
            var r = new Result { State = SceneModeState.Conflict, Preview = preview.HasValue };
            try
            {
                var path = EmberBuildSceneRegistry.ResolveBootstrap();
                var deployment = EmberProjectSetup.IsEmbeddedPackage() ? null : EmberProjectSetup.GetActiveDeployedTemplate();
                if (!Declared)
                {
                    r.State = deployment != null ? SceneModeState.Pending : EmberBuildSceneRegistry.RequiresBootstrap
                        ? SceneModeState.LegacyExplicit : SceneModeState.LegacyDefault;
                    return r;
                }
                var ids = AssetDatabase.FindAssets("t:EmberSceneModeConfig", new[] { "Assets" });
                if (EmberProjectSetup.IsEmbeddedPackage())
                {
                    var editing = EmberProjectSetup.GetEditingTemplate();
                    if (editing == null || editing.templateId != Store.modeTemplate)
                        throw new InvalidOperationException("请在项目中心核对当前模板并确认场景配置");
                    deployment = new DeployedTemplateRecord
                    {
                        templateId = editing.templateId, contentHash = editing.contentHash, version = editing.templateVersion,
                        sceneSchema = 1, sceneProject = Store.modeProject
                    };
                }
                if (deployment == null || deployment.templateId != Store.modeTemplate || deployment.sceneSchema != 1 || deployment.sceneProject != Store.modeProject ||
                    string.IsNullOrEmpty(Store.modeProject) || ids.Length != 1 || ids[0] != Store.modeConfig ||
                    AssetDatabase.AssetPathToGUID(path) != Store.modeStartup)
                    throw new InvalidOperationException("项目中心核对部署记录、启动 GUID 和唯一场景 SO：" + path);
                var asset = AssetDatabase.GUIDToAssetPath(ids[0]);
                var c = AssetDatabase.LoadAssetAtPath<EmberSceneModeConfig>(asset);
                if (!c || c.ProjectId != Store.modeProject || c.Schema != 1)
                    throw new InvalidOperationException("场景配置项目或版本冲突：" + asset);
                EmberSceneMigration.CheckIdentity(deployment,c);
                if (!building || actual)
                    EmberBuildSceneRegistry.InspectScene(path, actual, launcher =>
                    {
                        CheckLauncher(launcher, c);
                        if (actual && launcher != actual) throw new InvalidOperationException("启动对象不一致");
                    }, building || actual || preview.HasValue ? null : imports);

                var proof = r.Proof = new EmberSceneProof
                {
                    ProjectId = c.ProjectId, Schema = c.Schema, Mode = preview ?? c.Mode,
                    Config = c, ConfigGuid = ids[0], Launcher = actual, LegacyBusinessId = deployment.sceneLegacyId,
                    LegacyGameplay = deployment.sceneLegacyGameplay?.ToArray(),
                    Example = c.Example.Presentation, Production = c.Production.Presentation, Token = "preview"
                };
                var rows = new List<(string Key,string Guid,string Path)> { ("Startup",Store.modeStartup,path) };
                var required = new List<string> { path };
                var errors = new List<string>();
                var fields = new List<string> { JsonUtility.ToJson(deployment), EmberBuildSceneRegistry.Fingerprint(path),
                    AssetDatabase.GetAssetDependencyHash(asset).ToString(), c.ProjectId, c.Mode.ToString(),
                    proof.Example.ToString(), proof.Production.ToString() };
                void Add(string key, EmberSceneField field, bool include, Action<EmberSceneField> set)
                {
                    r.Bind.Add(key, set);
                    var p = field.EditorScenePath;
                    var id = AssetDatabase.AssetPathToGUID(p);
                    rows.Add((key,id,p));
                    fields.Add(Pack(key,id,p,field.SceneName,string.IsNullOrEmpty(p) ? "" : AssetDatabase.GetAssetDependencyHash(p).ToString()));
                    if (include || proof.IncludesLegacy(proof.Mode,key,id)) required.Add(p);
                    if (string.IsNullOrEmpty(id) || !AssetDatabase.LoadAssetAtPath<SceneAsset>(p)
                        || AssetDatabase.GUIDToAssetPath(id) != p || field.SceneName != Path.GetFileNameWithoutExtension(p))
                        errors.Add($"请重绑或刷新 {key}：{field.SceneName} → {p}");
                }
                void Group(EmberSceneMode mode, EmberSceneGroup g)
                {
                    bool on = proof.Mode == mode;
                    Add(mode + ".Main",g.Main,on,v => g.Main = v);
                    Add(mode + ".Gameplay",g.Gameplay,on,v => g.Gameplay = v);
                    Add(mode + ".Settings",g.Settings,on && g.Presentation == EmberSettingsPresentation.Additive,v => g.Settings = v);
                }
                Group(EmberSceneMode.Example,c.Example);
                Group(EmberSceneMode.Production,c.Production);
                foreach (var e in c.Extras)
                    Add($"{e.Scope}.{e.Usage}.{e.Id}",e.Scene,e.Scope == EmberSceneScope.Shared ||
                        e.Scope == (EmberSceneScope)proof.Mode,v => e.Scene = v);
                proof.Entries = rows.ToArray();
                r.Required = required.ToArray();
                r.Signature = proof.Fingerprint = Hash128.Compute(Pack(fields.ToArray())).ToString();
                if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n",errors));
                try
                {
                    if (preview.HasValue)
                    {
                        proof.Config = UnityEngine.Object.Instantiate(c);
                        proof.Config.Mode = preview.Value;
                    }
                    if (!EmberSceneModeSnapshot.TryFreeze(proof.Config,proof,path,null,out r.Snapshot,out var error))
                        throw new InvalidOperationException(error);
                }
                finally
                {
                    if (preview.HasValue && proof.Config != c) UnityEngine.Object.DestroyImmediate(proof.Config);
                }
                r.State = SceneModeState.Ready;
            }
            catch (Exception ex) { r.Diagnostic = ex.Message; }
            return r;
        }

        internal static void EnrollEditing()
        {
            if (!EmberProjectSetup.IsEmbeddedPackage() || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || UnityEditor.BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("仅限框架仓库编辑态");
            var editing = EmberProjectSetup.GetEditingTemplate();
            var ids = AssetDatabase.FindAssets("t:EmberSceneModeConfig",new[]{"Assets"});
            if (editing == null || ids.Length != 1) throw new InvalidOperationException("请先核对当前模板及唯一配置");
            var path = AssetDatabase.GUIDToAssetPath(ids[0]);
            var startup = EmberBuildSceneRegistry.ResolveBootstrap();
            var config = AssetDatabase.LoadAssetAtPath<EmberSceneModeConfig>(path);
            var before = JsonUtility.ToJson(Store);
            if (!string.IsNullOrEmpty(Store.enrollmentBefore)) throw new InvalidOperationException("请先撤回旧接入");
            var original = EditorBuildSettings.globalScenes;
            void CheckOriginal()
            {
                if (!MatchesEnrollment(Enrollment(original),EditorBuildSettings.globalScenes))
                    throw new InvalidOperationException("清单场景引用失效或 GUID 已变化，请先核对原始清单再接入。");
            }
            CheckOriginal();
            var context = Context();
            var version = EmberBuildSceneRegistry.Fingerprint(startup);
            if (!EditorUtility.DisplayDialog("确认当前编辑模板接入",editing.templateId+" / "+config.ProjectId+"\n"+startup+"\n"+path+"\n保留以下原始顺序和开关，另行预览同步：\n"+Summary(original),"接入","取消")) return;
            CheckOriginal();
            if (context != Context() || version != EmberBuildSceneRegistry.Fingerprint(startup) || before != JsonUtility.ToJson(Store))
                throw new InvalidOperationException("场景配置已变化");
            try
            {
                Store.enrollmentBefore = before;
                Store.enrollmentRows = Enrollment(original);
                Store.origins = CaptureOrigins(original);
                Store.modeTemplate = editing.templateId;
                Store.modeProject = config.ProjectId;
                Store.modeConfig = ids[0];
                Store.modeStartup = AssetDatabase.AssetPathToGUID(startup);
                Resolve().Check();
                Store.Persist();
            }
            catch { JsonUtility.FromJsonOverwrite(before,Store); throw; }
            Notify();
        }

        public static void CheckLauncher(GameLauncher launcher, EmberSceneModeConfig config)
        {
            var so = new SerializedObject(launcher);
            if (launcher.GetType() != typeof(GameLauncher) || !so.FindProperty("_modeRequired").boolValue ||
                so.FindProperty("_modeSchema").intValue != 1 || so.FindProperty("_modeProject").stringValue != config.ProjectId ||
                so.FindProperty("_modeConfig").objectReferenceValue != config)
                throw new InvalidOperationException("启动器错绑，请核对 " + launcher.gameObject.scene.path);
        }

        public static EditorBuildSettingsScene[] PreviewPlan(EmberSceneMode? preview = null)
        {
            var r = Resolve(preview);
            if (r.State != SceneModeState.Ready) throw new InvalidOperationException(r.Diagnostic ?? "未接入");
            return Plan(r,EditorBuildSettings.globalScenes);
        }

        internal sealed class DeploymentScenePlan
        {
            internal readonly List<string> Problems = new();
            internal readonly List<string> DecisionPaths = new();
            internal readonly List<(string Path, string Guid)> External = new();
            internal string Message => External.Count == 0 ? "" :
                "\n受管目录外的场景保留文件和清单顺序，已禁用项保持禁用。" +
                (DecisionPaths.Count == 0 ? "" : "\n确认全量部署将禁用以下未归类项。要保留启用状态，请取消并先完成场景归类。\n" +
                    string.Join("\n", DecisionPaths));

            internal DeploymentScenePlan RequireValid()
            {
                if (Problems.Count > 0) throw new InvalidOperationException(string.Join("\n", Problems));
                return this;
            }

            internal EditorBuildSettingsScene[] Retained => RequireValid().External
                .Select(row => new EditorBuildSettingsScene(new GUID(row.Guid), false)).ToArray();
        }

        // 全量替换以目标模板重建受管场景。只投影外部清单行，不提前写 globalScenes 或修改原行。
        internal static DeploymentScenePlan PreviewDeployment(EditorBuildSettingsScene[] rows)
        {
            var plan = ReviewDeploymentRows(rows.Select(row => (row.path, row.guid.ToString(), row.enabled)),
                Store.entries, AssetDatabase.GUIDToAssetPath,
                path => AssetDatabase.LoadAssetAtPath<SceneAsset>(path) ? AssetDatabase.AssetPathToGUID(path) : "");
            if (Store.mode == 1 && !EmberSceneMigration.ManagedScene(Store.lastPath))
                plan.Problems.Add("请先核对受管目录外的启动声明：" + Store.lastPath);
            return plan;
        }

        internal static DeploymentScenePlan ReviewDeploymentRows(
            IEnumerable<(string Path, string Guid, bool Enabled)> rows,
            IEnumerable<EmberBuildSceneDeclarations.Entry> entries, Func<string,string> pathFor, Func<string,string> guidFor)
        {
            var plan = new DeploymentScenePlan();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                // RegisterTarget 只移除原受管登记。外部登记或迁出目录的所有者必须先协调，不能当作普通清单行禁用。
                var live = string.IsNullOrEmpty(entry?.guid) ? "" : pathFor(entry.guid);
                if (EmberSceneMigration.ManagedScene(entry?.lastPath) &&
                    (string.IsNullOrEmpty(live) || EmberSceneMigration.ManagedScene(live))) continue;
                plan.Problems.Add($"请先核对额外场景登记：{entry?.owner} / {entry?.lastPath} → {live}");
            }
            foreach (var row in rows)
            {
                if (EmberSceneMigration.ManagedScene(row.Path)) continue;
                if (string.IsNullOrEmpty(row.Path) || string.IsNullOrEmpty(row.Guid) ||
                    !paths.Add(row.Path) || !guids.Add(row.Guid) ||
                    pathFor(row.Guid) != row.Path || guidFor(row.Path) != row.Guid)
                {
                    plan.Problems.Add($"重复、失效或错绑的额外场景：{row.Path} / {row.Guid}");
                    continue;
                }
                plan.External.Add((row.Path, row.Guid));
                if (row.Enabled) plan.DecisionPaths.Add(row.Path);
            }
            return plan;
        }

        internal static EditorBuildSettingsScene[] Plan(Result r, EditorBuildSettingsScene[] rows) =>
            Plan(r, rows, Store.entries);

        internal static EditorBuildSettingsScene[] Plan(Result r, EditorBuildSettingsScene[] rows,
            IEnumerable<EmberBuildSceneDeclarations.Entry> entries)
        {
            var known = r.Proof.Entries.ToDictionary(e => e.Path,e => e.Guid);
            var needed = new HashSet<string>(r.Required);
            var result = new List<EditorBuildSettingsScene>();
            var seen = new HashSet<string>();
            var registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.owner) || !registered.Add(entry.guid))
                    throw new InvalidOperationException("场景登记缺少所有者或重复：" + entry?.lastPath);
                var path = AssetDatabase.GUIDToAssetPath(entry.guid);
                if (!known.TryGetValue(path,out var id) || id != entry.guid || entry.enabled != needed.Contains(path)
                    || path != entry.lastPath && AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.lastPath))
                    throw new InvalidOperationException("声明冲突：" + entry.owner + " / " + entry.lastPath);
            }
            foreach (var row in rows)
            {
                if (!seen.Add(row.path) || !AssetDatabase.LoadAssetAtPath<SceneAsset>(row.path)
                    || AssetDatabase.AssetPathToGUID(row.path) != row.guid.ToString())
                    throw new InvalidOperationException("重复或失效场景：" + row.path);
                if (!known.ContainsKey(row.path))
                {
                    if (row.enabled) throw new InvalidOperationException("请先归类额外项：" + row.path);
                    result.Add(row);
                }
                else if (needed.Remove(row.path)) result.Add(new EditorBuildSettingsScene(row.guid,true));
            }
            foreach (var origin in Store.origins.OrderBy(o=>o.index))
            {
                var path = AssetDatabase.GUIDToAssetPath(origin.guid);
                if (needed.Remove(path)) result.Insert(Math.Min(result.Count,origin.index),new EditorBuildSettingsScene(path,true));
            }
            result.AddRange(r.Required.Where(needed.Contains).Select(p => new EditorBuildSettingsScene(p,true)));
            var first = result.Single(s => s.path == r.Required[0]);
            result.Remove(first);
            result.Insert(0,first);
            return result.ToArray();
        }

        public static void Validate(Result r, string[] paths, bool? development = null)
        {
            r.Check();
            if (r.State != SceneModeState.Ready) return;
            CheckRelease(r.Proof.Mode,development);
            ValidateRows(r,EmberBuildSceneRegistry.GetEffectiveScenes(),paths);
        }

        internal static void ValidateRows(Result r,EditorBuildSettingsScene[] actual,string[] paths)
        {
            if (Rows(Plan(r,actual)) != Rows(actual) || !actual.Where(x=>x.enabled).Select(x=>x.path).SequenceEqual(paths))
                throw new InvalidOperationException("请同步有效清单，独立 Profile 请手动修复：" + string.Join(", ",r.Required));
        }

        public static Action<Scene> BuildInjector(string[] scenes)
        {
            if (!Declared) return null;
            var frozen = Read(null,null,true);
            frozen.Check();
            var paths = scenes.ToArray();
            var context = Context();
            return scene =>
            {
                var target = scene.GetRootGameObjects().SelectMany(x=>x.GetComponentsInChildren<GameLauncher>(true)).Single();
                var live = Read(null,target,true);
                Validate(live,paths);
                if (live.Signature != frozen.Signature || context != Context() || scene.path != paths[0])
                    throw new InvalidOperationException("构建期间场景或配置变化");
                var so = new SerializedObject(target);
                so.FindProperty("_buildProof").stringValue = EmberPlayerSceneProof.Encode(target,live.Proof,paths);
                so.FindProperty("_buildLauncher").objectReferenceValue = target;
                so.FindProperty("_buildConfig").objectReferenceValue = live.Proof.Config;
                so.ApplyModifiedPropertiesWithoutUndo();
            };
        }

        public static string[] Dependencies(EmberSceneMode mode)
        {
            var result = Resolve(mode);
            if (result.State != SceneModeState.Ready) throw new InvalidOperationException(result.Diagnostic);
            return result.Proof.Entries.Where(e=>e.Key.StartsWith(mode + ".",StringComparison.Ordinal) ||
                result.Proof.IncludesLegacy(mode,e.Key,e.Guid))
                .SelectMany(e=>AssetDatabase.GetDependencies(e.Path,true)
                    .Select(p=>Pack(e.Key,e.Guid,e.Path,AssetDatabase.AssetPathToGUID(p),p))).ToArray();
        }

        public static void CheckRelease(EmberSceneMode mode, bool? development)
        {
            if (development == false && mode != EmberSceneMode.Production)
                throw new InvalidOperationException("正式发行请在项目中心切换到正式组并同步清单。");
        }

        public static bool TrySetMode(string signature, EmberSceneMode mode, out string error) =>
            Edit(signature,r => { r.Check(); r.Proof.Config.Mode = mode; },out error);

        internal static bool TrySwitchAndSync(string signature, EmberSceneMode mode, out string error) =>
            Edit(signature, r => { r.Check(); r.Proof.Config.Mode = mode; }, out error, sync: true);

        public static bool TryRebind(string signature,string key,SceneAsset scene,out string error) =>
            Edit(signature,r => r.Bind[key](EmberSceneField.FromAssetPath(AssetDatabase.GetAssetPath(scene))),out error);

        public static bool RefreshCache(string signature,string key,out string error) =>
            Edit(signature,r => r.Bind[key](EmberSceneField.FromAssetPath(r.Proof.Entries.Single(e=>e.Key==key).Path)),out error);

        static bool Edit(string signature,Action<Result> change,out string error, bool sync = false)
        {
            error = null;
            if (writing || EditorApplication.isUpdating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode ||
                UnityEditor.BuildPipeline.isBuildingPlayer) { error = "编辑器忙"; return false; }
            writing = true;
            try
            {
                var r = Resolve();
                if (signature == null || r.Signature != signature) throw new InvalidOperationException("预览已变化，请刷新");
                var config = r.Proof.Config;
                if (EditorUtility.IsDirty(config)) throw new InvalidOperationException("请先处理场景配置未保存的修改");
                // 全局清单没有对应的 Unity Undo，快捷切换不能留下只撤销 SO 的记录。
                int group = 0;
                if (!sync)
                {
                    Undo.IncrementCurrentGroup();
                    group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName(UNDO_NAME);
                    Undo.RecordObject(config, UNDO_NAME);
                }
                void Save()
                {
                    EditorUtility.SetDirty(config);
                    AssetDatabase.SaveAssetIfDirty(config);
                    if (sync && EditorUtility.IsDirty(config)) throw new InvalidOperationException("场景模式保存失败");
                }
                CommitConfig(config, () =>
                {
                    change(r);
                    Resolve().Check();
                    // RecordObject 延迟到帧末结算，若晚于保存会再次把配置标脏。
                    if (!sync) Undo.FlushUndoRecordObjects();
                }, Save, before =>
                {
                    if (sync)
                    {
                        EmberBuildSceneRegistry.Synchronize(false, null, quick: true);
                    }
                    else
                    {
                        SessionState.SetString(UndoKey(group, r.Proof.ConfigGuid, false), Hash128.Compute(before).ToString());
                        SessionState.SetString(UndoKey(group, r.Proof.ConfigGuid, true),
                            Hash128.Compute(EditorJsonUtility.ToJson(config)).ToString());
                    }
                });
                UndoWarning = null;
            }
            catch (Exception ex) { error = ex.Message; return false; }
            finally { writing = false; }
            Notify();
            return true;
        }

        internal static void CommitConfig(EmberSceneModeConfig config, Action change, Action save, Action<string> afterSave)
        {
            var before = EditorJsonUtility.ToJson(config);
            try
            {
                change();
                save();
                afterSave(before);
            }
            catch (Exception failure)
            {
                EditorJsonUtility.FromJsonOverwrite(before, config);
                try { save(); }
                catch (Exception rollback)
                {
                    throw new AggregateException("场景配置回退未能保存，请核对配置与全局清单", failure, rollback);
                }
                throw;
            }
        }
    }
}
