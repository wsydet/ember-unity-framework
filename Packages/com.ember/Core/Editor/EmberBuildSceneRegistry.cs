using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>显式发行场景登记。草稿只登记在关卡目录，不调用本服务。</summary>
    public static class EmberBuildSceneRegistry
    {
        #region 外部方法
        /// <summary>保留未知条目、顺序及启用状态；仅引导场景强制启用并置首。</summary>
        public static EditorBuildSettingsScene[] Merge(IEnumerable<EditorBuildSettingsScene> current,
            IEnumerable<string> declared, string bootstrap)
        {
            var result = new List<EditorBuildSettingsScene>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (!string.IsNullOrEmpty(bootstrap))
            { result.Add(new EditorBuildSettingsScene(bootstrap, true)); seen.Add(bootstrap); }
            foreach (var scene in current)
                if (seen.Add(scene.path)) result.Add(scene);
            foreach (var path in declared.OrderBy(p => p, StringComparer.Ordinal))
                if (seen.Add(path)) result.Add(new EditorBuildSettingsScene(path, true));
            return result.ToArray();
        }

        /// <summary>明确将场景加入全局发行集合；独立 BuildProfile 不会被此调用改写。</summary>
        public static void Register(string owner, SceneAsset scene, bool enabled = true)
        {
            if (string.IsNullOrWhiteSpace(owner) || scene == null) throw new ArgumentException("需要登记所有者与有效场景。");
            string path = AssetDatabase.GetAssetPath(scene);
            string guid = AssetDatabase.AssetPathToGUID(path);
            var store = EmberBuildSceneDeclarations.instance;
            if (store.entries.Any(e => e.guid == guid && e.owner != owner && e.enabled != enabled))
                throw new InvalidOperationException("其他所有者已登记不同启用状态；请先协调场景发行资格。");
            var bootstrap = ResolveBootstrap();
            CheckContent(bootstrap);
            if (!enabled && path == bootstrap) throw new InvalidOperationException("不能禁用启动场景。");
            var current = EditorBuildSettings.globalScenes;
            var entries = current.Select(s => new EditorBuildSettingsScene(s.guid, s.enabled)).ToList();
            var existing = entries.Find(s => s.path == path);
            if (existing != null) existing.enabled = enabled;
            else entries.Add(new EditorBuildSettingsScene(path, enabled));
            EditorBuildSettingsScene[] plan;
            if (EmberSceneModeService.Declared)
            {
                var r = EmberSceneModeService.Resolve();
                r.Check();
                if (!r.Proof.Entries.Any(e=>e.Guid == guid) || enabled != r.Required.Contains(path))
                    throw new InvalidOperationException("请先在项目场景配置中核对归属和发行模式：" + path);
                plan = EmberSceneModeService.Plan(r,current);
                EmberSceneModeService.CheckActivation(current,plan,false,Store.origins);
            }
            else plan = Plan(entries.ToArray(), bootstrap, RequiresBootstrap, false);
            Commit(current, plan, () =>
            {
                store.entries.RemoveAll(e => e.guid == guid && e.owner == owner);
                store.entries.Add(new EmberBuildSceneDeclarations.Entry { owner = owner, guid = guid, lastPath = path, enabled = enabled });
            });
        }

        /// <summary>退出所有权登记但保留用户列表；删除发行条目必须由作者显式编辑构建集合。</summary>
        public static void Unregister(string owner, string sceneGuid)
        { var store = EmberBuildSceneDeclarations.instance; store.entries.RemoveAll(e => e.owner == owner && e.guid == sceneGuid); store.Persist(); }

        public const string DefaultPath = "Assets/Game/Scenes/FrameworkScene.unity";
        private static EmberBuildSceneDeclarations Store => EmberBuildSceneDeclarations.instance;
        private static Type[] Markers => TypeCache.GetTypesWithAttribute<ExplicitBootstrapAttribute>()
            .Where(t => typeof(GameLauncher).IsAssignableFrom(t)).ToArray();
        public static bool RequiresBootstrap => Store.mode != 0 || !string.IsNullOrEmpty(Store.overrideGuid) ||
            !string.IsNullOrEmpty(Store.lastPath) || Markers.Length != 0;

        private static string Resolve(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal) || !path.EndsWith(".unity", StringComparison.Ordinal)
                || !AssetDatabase.LoadAssetAtPath<SceneAsset>(path))
                throw new InvalidOperationException("启动场景 GUID 无效：" + guid);
            return path;
        }

        public static string ResolveBootstrap()
        {
            if (EmberTemplateUnload.EmptySource) throw new InvalidOperationException("请先在项目中心加载模板。");
            if (!RequiresBootstrap) return DefaultPath;
            if (Store.mode != 1 || string.IsNullOrEmpty(Store.overrideGuid) || string.IsNullOrEmpty(Store.lastPath))
                throw new InvalidOperationException("缺失或损坏的启动声明，请在项目中心重新选择。");
            Expected();
            var path = Resolve(Store.overrideGuid);
            if (path != Store.lastPath && AssetDatabase.LoadAssetAtPath<SceneAsset>(Store.lastPath))
                throw new InvalidOperationException("原启动路径已被占用：" + Store.lastPath);
            return path;
        }

        private static Type Expected()
        {
            var types = Markers;
            if (types.Length == 0) return null;
            if (types.Length != 1 || types[0].IsAbstract || types[0].ContainsGenericParameters ||
                !UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Player)
                    .Any(a => a.name == types[0].Assembly.GetName().Name))
                throw new InvalidOperationException("需要唯一可编入 Player 的项目启动器。");
            return types[0];
        }

        public static string Fingerprint(string path) => string.Join("|", path, AssetDatabase.AssetPathToGUID(path),
            AssetDatabase.GetAssetDependencyHash(path), Expected()?.AssemblyQualifiedName, EditorUserBuildSettings.activeBuildTarget,
            JsonUtility.ToJson(Store));

        public static string Describe()
        {
            if (EmberTemplateUnload.EmptySource) return "未加载模板";
            try { return (RequiresBootstrap ? "项目 GUID · " : "默认 · ") + ResolveBootstrap(); }
            catch (InvalidOperationException error) { return error.Message; }
        }

        // Only project validation can arm a native build. Ember requests own their ticket.
        private static BuildProof _nativeProof;

        public sealed class BuildProof
        {
            private readonly string _key;
            private readonly double _issuedAt;
            private bool _used;

            internal BuildProof(string key)
            {
                _key = key;
                _issuedAt = EditorApplication.timeSinceStartup;
            }

            internal void Consume(Func<string> key)
            {
                if (_used) throw new InvalidOperationException("启动证明已使用，请重新执行项目校验。");
                _used = true;
                if (_key != key() || EditorApplication.timeSinceStartup - _issuedAt > 300)
                    throw new InvalidOperationException("启动证明已失效，请重新执行项目校验。");
            }
        }

        public static BuildProof PrepareBuild(string[] scenes)
        {
            ValidateActualScenes(scenes);
            return Guarded ? new BuildProof(Key(scenes,false)) : null;
        }

        public static bool Guarded => RequiresBootstrap || EmberSceneModeService.Declared;

        static string Key(string[] scenes,bool native) => EmberSceneModeService.Pack(Fingerprint(ResolveBootstrap()),
            EmberSceneModeService.Context(), EmberSceneModeService.Read(null,null,true).Signature,
            EmberSceneModeService.Pack(scenes), native && EmberSceneModeService.Declared ? EditorUserBuildSettings.development.ToString() : "");

        public static void ValidateBuild(string[] scenes, BuildTarget target, bool native, BuildProof proof, bool? development = null)
        {
            if (native)
            {
                proof = _nativeProof;
                _nativeProof = null;
            }
            EmberSceneModeService.Result mode = null;
            if (Guarded)
            {
                if (proof == null) throw new InvalidOperationException("请先从项目校验取得一次性启动证明。");
                proof.Consume(()=>Key(scenes,native));
                if (native && development.HasValue && development.Value != EditorUserBuildSettings.development)
                    throw new InvalidOperationException("开发选项已变化");
                mode = EmberSceneModeService.Read(null,null,true);
                EmberSceneModeService.Validate(mode, scenes,development);
            }
            var path = ResolveBootstrap();
            CheckList(path, scenes, Guarded, mode);
            if (!Guarded) return;
            if (target != EditorUserBuildSettings.activeBuildTarget || (SceneManager.GetSceneByPath(path).isLoaded && SceneManager.GetSceneByPath(path).isDirty))
                throw new InvalidOperationException("构建平台不符或启动场景尚未保存，请重新校验。");
        }

        internal static void Disarm() => _nativeProof = null;

        internal static string[] ValidateProjectScenes()
        {
            _nativeProof = null;
            var errors = ValidateEffectiveScenes(null);
            if (errors.Length == 0 && Guarded)
                _nativeProof = new BuildProof(Key(GetEffectiveScenes().Where(s=>s.enabled).Select(s=>s.path).ToArray(),true));
            return errors;
        }

        public static void CheckContent(string path)
        {
            Inspect(path,null,null);
        }

        internal static void Inspect(string path,GameLauncher actual,Action<GameLauncher> inspect)
            => InspectScene(path, actual, inspect, null);

        internal static void InspectScene(string path, GameLauncher actual, Action<GameLauncher> inspect,
            EmberSceneMigration.StartupImports imports)
        {
            var type = Expected();
            if (ReferenceEquals(actual, null) && type == null && path == DefaultPath && !RequiresBootstrap && inspect == null) return;
            if (!ReferenceEquals(actual, null) && !actual) throw new InvalidOperationException("启动对象已失效：" + path);
            var scene = actual ? actual.gameObject.scene : SceneManager.GetSceneByPath(path);
            // Awake 发生在 isLoaded 置位前，此时只能检查实际启动对象所属场景。
            if (actual && (!scene.IsValid() || scene.path != path || EditorSceneManager.IsPreviewScene(scene)))
                throw new InvalidOperationException("启动对象不属于实际启动场景：" + path);
            bool preview = !actual && !scene.isLoaded;
            var originalScene = scene;
            if (!actual && !preview && scene.isDirty) throw new InvalidOperationException("请先保存 " + path);
            if (!actual && UnityEditor.BuildPipeline.isBuildingPlayer)
                throw new InvalidOperationException("构建期间不能执行启动预检：" + path);
            if (preview) scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var candidate = imports != null && preview
                    ? ValidateSceneLauncher(scene, type, path, imports)
                    : ValidateLauncher(scene, type, path);
                if (inspect != null)
                {
                    if (actual && SessionState.GetBool("Ember.SceneMode.Trace",false))
                        SessionState.SetString("Ember.SceneMode.Trace.Inspect",
                            $"actualScene={originalScene.handle} loaded={originalScene.isLoaded} preview={preview} " +
                            $"inspectedScene={scene.handle} actual={actual.GetEntityId()} candidate={candidate.GetEntityId()} same={actual==candidate}");
                    inspect(candidate);
                }
            }
            finally { if (preview) EditorSceneManager.ClosePreviewScene(scene); }
        }

        private static GameLauncher ValidateLauncher(UnityEngine.SceneManagement.Scene scene, Type type, string path)
            => ValidateSceneLauncher(scene, type, path, null);

        private static GameLauncher ValidateSceneLauncher(UnityEngine.SceneManagement.Scene scene, Type type, string path,
            EmberSceneMigration.StartupImports imports)
        {
                var scripts = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
                var launchers = scripts.OfType<GameLauncher>().ToArray();
                var launcher = launchers.FirstOrDefault();
                int missing = scripts.Count(s => !s);
                if (missing > 0)
                {
                    if (imports == null) throw new InvalidOperationException($"启动场景 {path} 有 {missing} 个脚本缺失或未编译。");
                    imports.CheckMissing(scene, path, missing);
                }
                if (launchers.Length != 1 || (type != null && launcher.GetType() != type)
                    || !launcher.enabled || !launcher.UICamera || !launcher.MainCamera)
                    throw new InvalidOperationException($"启动场景 {path} 需要唯一有效的 {type ?? typeof(GameLauncher)} 和相机，实际 {launcher?.GetType()} × {launchers.Length}");
                for (var node = launcher.transform; node; node = node.parent)
                    if (!node.gameObject.activeSelf || node.CompareTag("EditorOnly"))
                        throw new InvalidOperationException("启动器不可用：" + path);
                return launcher;
        }

        internal static void CheckList(string path, string[] paths, bool strict, EmberSceneModeService.Result mode = null)
        {
            if (paths == null || paths.Length == 0 || paths[0] != path)
                throw new InvalidOperationException("首个启用场景必须为 " + path);
            bool ProvenAuxiliary(string scene)
            {
                if (mode?.State != SceneModeState.Ready || mode.Preview || mode.Snapshot == null) return false;
                return mode.Proof.Config.Extras.Any(extra =>
                    mode.Snapshot.TryResolveExtraIdentity(extra.Id, EmberExtraUsage.Auxiliary, out var identity) &&
                    identity.Matches(scene, AssetDatabase.AssetPathToGUID(scene)));
            }
            if (strict && (paths.Any(p => string.IsNullOrEmpty(p) || !AssetDatabase.LoadAssetAtPath<SceneAsset>(p)) ||
                paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length ||
                paths.GroupBy(p => Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase)
                    .Any(g => g.Count() > 1 && !g.All(ProvenAuxiliary))
                || (path != DefaultPath && paths.Contains(DefaultPath)) ||
                paths.Skip(1).Any(p => Store.retired.Contains(AssetDatabase.AssetPathToGUID(p)))))
                throw new InvalidOperationException("存在失效、同名或多个启用的启动场景。");
        }

        public static void ValidateActualScenes(string[] paths)
        {
            var path = ResolveBootstrap();
            var mode = EmberSceneModeService.Resolve();
            EmberSceneModeService.Validate(mode, paths);
            CheckList(path, paths, RequiresBootstrap || mode.State == SceneModeState.Ready, mode);
            CheckContent(path);
        }

        public static void SelectBootstrap(SceneAsset asset)
        {
            if (EmberSceneModeService.Declared || (Store.mode == 1 && Store.managed != Signature(EditorBuildSettings.globalScenes)))
                throw new InvalidOperationException("已接入双模式或历史顺序变化，请先核对声明。");
            string guid = asset ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)) : "";
            if (!asset && Markers.Length > 0) throw new InvalidOperationException("请先移除显式启动器标记。");
            var path = asset ? Resolve(guid) : DefaultPath;
            if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(path)) throw new InvalidOperationException("目标缺失：" + path);
            if (asset) CheckContent(path);
            var current = EditorBuildSettings.globalScenes;
            var version = Fingerprint(path);
            var plan = PlanWithOrigin(current, path, asset, true, out var index, out var enabled);
            string Summary(EditorBuildSettingsScene[] list) => string.Join("\n", list.Select(s => (s.enabled ? "+ " : "- ") + s.path));
            if (!EditorUtility.DisplayDialog("确认启动场景与全局列表", Summary(current) + "\n→\n" + Summary(plan), "应用", "取消")) return;
            if (version != Fingerprint(path) || Signature(EditorBuildSettings.globalScenes) != Signature(current) ||
                Signature(Plan(current, path, asset, true)) != Signature(plan)) throw new InvalidOperationException("场景列表已变化。");
            if (asset) CheckContent(Resolve(guid));
            Commit(current, plan, () =>
            {
                if (Store.overrideGuid != guid)
                {
                    if (!asset) Store.retired.Clear();
                    else
                    {
                        if (Retire(current)) Store.retired.Add(Store.overrideGuid);
                        Store.retired.Remove(guid);
                    }
                    Store.oldIndex = index;
                    Store.oldEnabled = enabled;
                }
                Store.mode = asset ? 1 : 0;
                Store.overrideGuid = guid;
                Store.lastPath = asset ? path : "";
                Store.managed = asset ? Signature(plan) : "";
            });
        }

        private static string Signature(EditorBuildSettingsScene[] list) =>
            string.Join("|", list.Select(s => s.guid.ToString() + s.enabled));

        private static bool Retire(EditorBuildSettingsScene[] list) =>
            Store.mode == 1 && Store.oldIndex < 0 && Store.managed == Signature(list);

        private static EditorBuildSettingsScene[] Plan(EditorBuildSettingsScene[] current, string path, bool strict, bool selecting)
            => PlanWithOrigin(current, path, strict, selecting, out _, out _);

        private static EditorBuildSettingsScene[] PlanWithOrigin(EditorBuildSettingsScene[] current, string path,
            bool strict, bool selecting, out int index, out bool enabled)
        {
            var list = current.ToList();
            if (current.Any(s => !string.IsNullOrEmpty(s.path) && AssetDatabase.LoadAssetAtPath<SceneAsset>(s.path)
                && s.guid.ToString() != AssetDatabase.AssetPathToGUID(s.path)))
                throw new InvalidOperationException("已有场景路径的 GUID 不符，请先核对构建列表。");
            if (selecting && Store.mode == 1 && Store.overrideGuid != AssetDatabase.AssetPathToGUID(path) &&
                Store.managed == Signature(current))
            {
                var old = list.Find(s => s.guid.ToString() == Store.overrideGuid);
                if (old != null)
                {
                    list.Remove(old);
                    if (Store.oldIndex >= 0)
                        list.Insert(Math.Min(Store.oldIndex, list.Count), new EditorBuildSettingsScene(old.guid, Store.oldEnabled));
                }
            }
            // 切换时先归还旧启动项，再记录新目标在原始顺序中的位置和开关。
            index = list.FindIndex(s => s.path == path);
            enabled = index >= 0 && list[index].enabled;
            if (selecting && strict && path != DefaultPath)
                for (int i = 0; i < list.Count; i++)
                    if (list[i].path == DefaultPath) list[i] = new EditorBuildSettingsScene(DefaultPath, false);
            foreach (var entry in Store.entries)
            {
                var target = Resolve(entry.guid);
                if (target == path && !entry.enabled || target != entry.lastPath && AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.lastPath))
                    throw new InvalidOperationException("场景声明冲突：" + entry.lastPath);
                if (!list.Any(s => s.guid.ToString() == entry.guid)) list.Add(new EditorBuildSettingsScene(target, entry.enabled));
            }
            const string folder = "Assets/Game/Scenes";
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.unity", SearchOption.AllDirectories)
                .Select(p => p.Replace('\\', '/')).Where(p => !strict || (p != DefaultPath &&
                    !Store.retired.Contains(AssetDatabase.AssetPathToGUID(p)) &&
                    !(selecting && Retire(current) && AssetDatabase.AssetPathToGUID(p) == Store.overrideGuid))) : Enumerable.Empty<string>();
            if (strict && list.GroupBy(s => s.path).Any(g => g.Count() > 1)) throw new InvalidOperationException("重复场景引用");
            var result = Merge(list, files, path);
            CheckList(path, result.Where(s => s.enabled).Select(s => s.path).ToArray(), strict);
            return result;
        }

        internal static void Synchronize(bool confirmed = false) => Synchronize(confirmed,null);

        internal static bool MaySynchronize(Func<string> read,bool confirmed,bool journal)
        {
            if (read()==null) return true;
            if (confirmed || journal) throw new IOException("有同址修复票据，禁止同步场景清单");
            return false;
        }

        static void CheckSyncTicket() => MaySynchronize(ActiveGuidTicket,true,false);

        internal static void Synchronize(bool confirmed, EmberSceneMigrationJournal journal,bool replace=false, bool quick=false,
            EmberSceneMigration.StartupImports imports = null)
        {
            if (!MaySynchronize(ActiveGuidTicket,confirmed || quick,journal!=null)) return;
            if (quick && !EmberSceneModeService.Declared) throw new InvalidOperationException("场景配置已变化");
            EmberSceneModeService.Result ReadMode() => EmberSceneModeService.Read(null, null, false, journal == null ? null : imports);
            var path = ResolveBootstrap();
            if (EmberSceneModeService.Declared)
            {
                var r = ReadMode();
                r.Check();
                // 全局提交与独立 Profile 的执行校验分离。
                var original = EditorBuildSettings.globalScenes;
                var context = EmberSceneModeService.Context();
                // 已确认的全量替换沿用预览投影，原列表仍用于并发检查和撤回。
                var retained = replace ? EmberSceneModeService.PreviewDeployment(original).Retained : original;
                var projected = EmberSceneModeService.Plan(r, retained);
                EmberSceneModeService.CheckActivation(original,projected,confirmed,Store.origins);
                if (!string.IsNullOrEmpty(Store.enrollmentBefore) && !EmberSceneModeService.MatchesEnrollment(Store.enrollmentRows,original))
                    throw new InvalidOperationException("接入后清单被外部修改，请先核对原件与当前清单");
                if (context != EmberSceneModeService.Context() || r.Signature != ReadMode().Signature)
                    throw new InvalidOperationException("清单预览已变化");
                CheckSyncTicket();
                Commit(original,projected,()=>
                {
                    if (!string.IsNullOrEmpty(Store.enrollmentBefore))
                    {
                        Store.enrollmentRows = EmberSceneModeService.Enrollment(projected);
                        return;
                    }
                    var known = r.Proof.Entries.Select(x=>x.Guid).ToHashSet();
                    for (int i=0;i<retained.Length;i++)
                    {
                        var row = retained[i];
                        var id = row.guid.ToString();
                        if (known.Contains(id) && Store.origins.All(o=>o.guid != id))
                            Store.origins.Add(new EmberBuildSceneDeclarations.Origin { guid=id, index=i, enabled=row.enabled });
                    }
                }, persistGlobal:true,journal:journal,beforeChange:CheckSyncTicket);
                return;
            }
            if (!RequiresBootstrap && !File.Exists(path)) return;
            if (RequiresBootstrap) CheckContent(path);
            var current = EditorBuildSettings.globalScenes;
            var plan=Plan(current,path,RequiresBootstrap,false);
            CheckSyncTicket();
            Commit(current,plan, () =>
            {
                if (Store.mode == 1) Store.lastPath = path;
                foreach (var entry in Store.entries) entry.lastPath = Resolve(entry.guid);
            },beforeChange:CheckSyncTicket);
        }

        internal static EmberBuildSceneDeclarations.Origin[] RepairOrigins(
            string saved,(string Path,string Guid,bool Enabled)[] rows,EmberBuildSceneDeclarations.Origin[] origins,
            string missing,Func<string,string,bool> valid)
        {
            var invalid = rows.Where(s=>!valid(s.Path,s.Guid)).ToArray();
            if (invalid.Length != 1 || invalid[0].Guid != missing ||
                !Guid.TryParseExact(missing,"N",out var guid) || guid == Guid.Empty ||
                rows.Select(r=>r.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length ||
                !EmberSceneModeService.MatchesEnrollment(saved,rows,(p,id)=>id==missing || valid(p,id)) ||
                origins.Length != rows.Length || origins.Where((o,i)=>o==null || o.index != i ||
                    o.guid != rows[i].Guid || o.enabled != rows[i].Enabled).Any())
                throw new InvalidOperationException("必须只有一项失效，且全局清单与两份接入记录逐行一致。");
            return origins.Where(o=>o.guid != missing).Select((o,i)=>new EmberBuildSceneDeclarations.Origin
                { index=i, guid=o.guid, enabled=o.enabled }).ToArray();
        }

        const string RepairRoot = "Library/EmberSceneRepairs";
        const string GlobalFile = "ProjectSettings/EditorBuildSettings.asset";
        const string RegistryFile = "ProjectSettings/EmberBuildScenes.asset";
        static string RepairKey => "Ember.SceneRepair." + Hash128.Compute(Application.dataPath);

        [Serializable]
        internal sealed class RepairState
        {
            public string registry, registryBytes, globalBytes, signature;
            public EditorBuildSettingsScene[] scenes;

            internal static RepairState Capture()
            {
                EmberTemplateTransaction.ValidatePathLinks(GlobalFile);
                EmberTemplateTransaction.ValidatePathLinks(RegistryFile);
                var r = EmberSceneModeService.Resolve();
                if (!EmberProjectSetup.IsEmbeddedPackage() || r.State != SceneModeState.Ready ||
                    string.IsNullOrEmpty(Store.enrollmentBefore) || EditorUtility.IsDirty(r.Proof.Config) ||
                    EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                    EditorApplication.isUpdating || UnityEditor.BuildPipeline.isBuildingPlayer)
                    throw new InvalidOperationException("须在已接入且已保存的编辑模板中预览。");
                var data = new RepairState
                {
                    scenes = EditorBuildSettings.globalScenes, registry = JsonUtility.ToJson(Store),
                    registryBytes = Convert.ToBase64String(File.ReadAllBytes(RegistryFile)),
                    globalBytes = Convert.ToBase64String(File.ReadAllBytes(GlobalFile))
                };
                data.signature = Hash128.Compute(EmberSceneModeService.Pack(Application.dataPath,
                    r.Signature,EmberSceneModeService.Context(),data.registry,data.registryBytes,data.globalBytes)).ToString();
                return data;
            }

            internal void VerifyReceipt(RepairState copy)
            {
                if (copy == null || copy.signature != signature || copy.registry != registry ||
                    copy.globalBytes != globalBytes || copy.registryBytes != registryBytes ||
                    copy.scenes == null || copy.scenes.Any(s=>s==null) ||
                    EmberSceneModeService.Rows(scenes) != EmberSceneModeService.Rows(copy.scenes))
                    throw new IOException("修复前像回读后路径、GUID、开关或原件不一致");
            }

            internal void Restore()
            {
                JsonUtility.FromJsonOverwrite(registry,Store);
                EditorBuildSettings.globalScenes = scenes;
                File.WriteAllBytes(GlobalFile,Convert.FromBase64String(globalBytes));
                File.WriteAllBytes(RegistryFile,Convert.FromBase64String(registryBytes));
                if (Capture().signature != signature) throw new IOException("原始设置恢复校验失败，请保留恢复目录。");
            }
        }

        [Serializable]
        internal sealed class GuidChange
        {
            public int index;
            public string path, oldId, newId;
            public bool enabled;
            public override string ToString() => $"[{index}] {(enabled ? "+" : "-")} {path}\n{oldId} → {newId}";
        }

        internal static GuidChange[] PlanGuidRepair((string path,string id,bool enabled)[] rows,
            (string path,string oldId,string newId)[] roles,string enrollment,
            EmberBuildSceneDeclarations.Origin[] origins,Func<string,string,bool> valid,Func<string,bool> occupied)
        {
            if (roles.Length != 3 || roles.Select(r=>r.path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=3 ||
                roles.SelectMany(r=>new[]{r.oldId,r.newId}).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=6 ||
                rows.Select(r=>r.path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=rows.Length ||
                rows.Select(r=>r.id).Distinct().Count()!=rows.Length || origins.Length!=rows.Length ||
                enrollment!=EmberSceneModeService.Enrollment(rows.Select(r=>(r.id,r.enabled))))
                throw new InvalidOperationException("示例角色、原始登记或行数不符");
            var targets = roles.ToDictionary(r=>r.path,StringComparer.Ordinal);
            var changes = new List<GuidChange>();
            for (int i=0;i<rows.Length;i++)
            {
                var (path,id,enabled) = rows[i];
                var origin = origins[i];
                if (origin==null || origin.index!=i || origin.guid!=id || origin.enabled!=enabled)
                    throw new InvalidOperationException("原始来源漂移：" + path);
                if (!targets.TryGetValue(path,out var role))
                {
                    if (!valid(path,id) || roles.Any(r=>r.newId==id))
                        throw new InvalidOperationException("存在其他失效行：" + path);
                    continue;
                }
                if (id!=role.oldId || occupied(id) || !valid(path,role.newId))
                    throw new InvalidOperationException("无法证明同址替换：" + path);
                changes.Add(new GuidChange { index=i,path=path,oldId=id,newId=role.newId,enabled=enabled });
            }
            if (changes.Count!=3) throw new InvalidOperationException("须恰有三项同址父级引用");
            return changes.ToArray();
        }

        const string GuidRepairRoot = "Library/EmberSceneGuidRepairs";
        static string GuidRepairKey => "Ember.SceneGuidRepair." + Hash128.Compute(Application.dataPath);

        [Serializable]
        internal sealed class GuidRepairPlan
        {
            public string signature, beforeEnrollment, afterEnrollment, environment;
            [NonSerialized] internal string identity;
            public GuidChange[] changes;
            [NonSerialized] internal RepairState before;
            [NonSerialized] internal EditorBuildSettingsScene[] projected;
        }

        static string GuidEnvironment()
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            string path = profile ? AssetDatabase.GetAssetPath(profile) : "";
            if (profile && (string.IsNullOrEmpty(path) || EditorUtility.IsDirty(profile)))
                throw new InvalidOperationException("独立 Profile 未持久化");
            var key = Hash128.Compute(Application.dataPath);
            return EmberSceneModeService.Pack(path,profile ? AssetDatabase.AssetPathToGUID(path) : "",
                profile ? AssetDatabase.GetAssetDependencyHash(path).ToString() : "",
                profile ? profile.overrideGlobalScenes.ToString() : "",
                profile && profile.overrideGlobalScenes ? EmberSceneModeService.Rows(profile.scenes) : "",
                EditorPrefs.GetString(RepairKey,""), EditorPrefs.GetString("Ember.Migration."+key,""),
                SessionState.GetString("Ember.SceneMode.Play",""),
                SessionState.GetString("Ember.FrameworkBootstrapper.SavedScenes.v2",""));
        }

        // 只读取已保存的文本设置。遇到无法证明的格式不尝试转换或写回。
        static void CheckGuidDisk(RepairState state,bool writing=false)
        {
            var live = Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                .Single(b=>EditorUtility.IsPersistent(b) && AssetDatabase.GetAssetPath(b)==GlobalFile);
            if (!writing && EditorUtility.IsDirty(Store)) throw new IOException("场景登记仍脏");
            if (!writing && EditorUtility.IsDirty(live)) throw new IOException("全局构建设置仍脏");
            CheckGuidFormat(state);
        }

        static void CheckGuidFormat(RepairState state)
        {
            string Text(string data) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data)).Replace("\r\n","\n");
            var global = Text(state.globalBytes);
            var registry = Text(state.registryBytes);
            string Flag(bool value) => value ? "1" : "0";
            var sceneRows = string.Concat(state.scenes.Select(s=>$"  - enabled: {Flag(s.enabled)}\n    path: {s.path}\n    guid: {s.guid}\n"));
            var origins = string.Concat(Store.origins.Select(o=>$"  - guid: {o.guid}\n    enabled: {Flag(o.enabled)}\n    index: {o.index}\n"));
            if (!global.Contains("\n  m_Scenes:\n"+sceneRows+"  m_configObjects:") ||
                !registry.Contains("\n  enrollmentRows: "+Store.enrollmentRows+"\n  origins:\n"+origins+"  overrideGuid:") ||
                !registry.Contains("\n  modeProject: "+Store.modeProject+"\n  modeStartup: "+Store.modeStartup+
                    "\n  modeConfig: "+Store.modeConfig+"\n  modeTemplate: "+Store.modeTemplate+"\n") ||
                !registry.Contains("\n  enrollmentBefore: '"+Store.enrollmentBefore.Replace("'","''")+"'\n"))
                throw new IOException("设置未保存、原始行不一致或无法核对磁盘格式");
        }

        internal static GuidRepairPlan PreviewGuidRepair()
        {
            if (EditorPrefs.HasKey(GuidRepairKey)) throw new InvalidOperationException("已有同址修复票据，请先核对");
            var before = RepairState.Capture();
            CheckGuidDisk(before);
            before.VerifyReceipt(JsonUtility.FromJson<RepairState>(JsonUtility.ToJson(before)));
            var roles = EmberProjectSetup.VerifiedExampleBindings(out var identity);
            bool Valid(string path,string id) => AssetDatabase.AssetPathToGUID(path)==id &&
                AssetDatabase.GUIDToAssetPath(id)==path && AssetDatabase.LoadAssetAtPath<SceneAsset>(path) &&
                EmberProjectSetup.ReadAssetGuid(path+".meta")==id;
            var changes = PlanGuidRepair(before.scenes.Select(s=>(s.path,s.guid.ToString(),s.enabled)).ToArray(),
                roles, Store.enrollmentRows,Store.origins.ToArray(),Valid,id=>!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(id)));
            var projected = before.scenes.ToArray();
            foreach (var c in changes)
            {
                if (Store.entries.Any(e=>e.guid==c.oldId || e.lastPath==c.path) || Store.retired.Contains(c.oldId) ||
                    Store.enrollmentBefore.Contains(c.oldId) || Store.overrideGuid==c.oldId || Store.lastPath==c.path ||
                    Store.modeStartup==c.oldId || Store.managed?.Contains(c.oldId)==true)
                    throw new InvalidOperationException("原引用还有其他登记：" + c.path);
                projected[c.index] = new EditorBuildSettingsScene(c.path,c.enabled);
            }
            var afterEnrollment = EmberSceneModeService.Enrollment(projected);
            if (!EmberSceneModeService.MatchesEnrollment(afterEnrollment,projected))
                throw new InvalidOperationException("投影清单无效");
            ValidateRepair(projected,EmberSceneModeService.CaptureOrigins(projected).ToArray());
            var environment = GuidEnvironment();
            var signature = Hash128.Compute(EmberSceneModeService.Pack(identity,before.signature,environment,
                EmberSceneModeService.Rows(before.scenes),EmberSceneModeService.Rows(projected),
                EditorUtility.GetDirtyCount(Store).ToString(),
                EditorUtility.GetDirtyCount(Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                    .Single(b=>EditorUtility.IsPersistent(b) && AssetDatabase.GetAssetPath(b)==GlobalFile)).ToString())).ToString();
            return new GuidRepairPlan { before=before, projected=projected, signature=signature, environment=environment, identity=identity,
                beforeEnrollment=Store.enrollmentRows, afterEnrollment=afterEnrollment, changes=changes };
        }

        static string Receipt(string folder,string name,RepairState value)
        {
            var path = Path.Combine(folder,name+".json");
            EmberTemplateTransaction.ValidatePathLinks(path);
            File.WriteAllText(path,JsonUtility.ToJson(value));
            return ReceiptDigest(folder,name,value);
        }

        static void VerifyProjection(GuidRepairPlan plan,RepairState after)
        {
            CheckGuidDisk(after,true);
            EmberSceneMigration.Guard(plan.environment,GuidEnvironment());
            if (EmberSceneModeService.Rows(after.scenes)!=EmberSceneModeService.Rows(plan.projected) ||
                Store.enrollmentRows!=plan.afterEnrollment || !EmberSceneModeService.MatchesEnrollment(Store.enrollmentRows,after.scenes))
                throw new IOException("修复后登记或清单不符");
            ValidateRepair(after.scenes,Store.origins.ToArray());
            // 反向比较持久化结果，禁止附带写入任何其他设置。
            string Normalize(string data) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(data)).Replace("\r\n","\n");
            string Expected(string text)
            {
                foreach (var c in plan.changes) text=text.Replace(c.oldId,c.newId);
                return text;
            }
            if (Expected(plan.before.registry)!=after.registry ||
                Expected(Normalize(plan.before.globalBytes))!=Normalize(after.globalBytes) ||
                Expected(Normalize(plan.before.registryBytes))!=Normalize(after.registryBytes))
                throw new IOException("三项映射之外的设置发生变化");
        }

        // 每一项独立绑定前后像。回滚仅认领本轮已尝试且仍严格等于预期后像的项。
        internal sealed class GuidWrite
        {
            internal string Name, Before, After;
            internal Func<string> Read;
            internal Action Write, Restore;
            internal EditorBuildSettingsScene[] Prior, Next;
            internal Func<EditorBuildSettingsScene[]> ReadRows;
            internal Action<bool> CheckRows;

            static string Fingerprint(string value) => value==null ? "null" : value.Length+"/"+Hash128.Compute(value);
            static string Row(EditorBuildSettingsScene[] rows,int index)
            {
                if (index>=rows.Length || rows[index]==null) return "缺行";
                var row=rows[index];
                return $"{row.path}|{row.guid}|{row.enabled}";
            }

            internal string Sample(bool expectAfter,out string detail)
            {
                // 一次采样同时用于比较与定位，不从 Pack 文本拆字段或再次查询实际清单。
                var rows=ReadRows?.Invoke();
                string actual=ReadRows==null ? Read() : EmberSceneModeService.Rows(rows);
                string expected=expectAfter ? After : Before;
                detail="";
                if (actual==expected)
                {
                    CheckRows?.Invoke(expectAfter);
                    return actual;
                }
                string state=actual==Before ? "仍为前像" : actual==After ? "已为后像" : "未知第三态";
                detail=$"{Name} 期望{(expectAfter?"后像":"前像")} 实测{state}";
                if (rows==null)
                    detail+=$" 前={Fingerprint(Before)} 后={Fingerprint(After)} 实={Fingerprint(actual)}";
                else
                {
                    var wanted=expectAfter ? Next : Prior;
                    int i=0;
                    while (i<Math.Min(wanted.Length,rows.Length) && wanted[i].path==rows[i].path &&
                        wanted[i].guid==rows[i].guid && wanted[i].enabled==rows[i].enabled) i++;
                    detail+=$" 行数={wanted.Length}/{rows.Length} 首差={i} 前={Row(Prior,i)} 后={Row(Next,i)} 实={Row(rows,i)}";
                }
                return actual;
            }
        }

        internal static void RunGuidWrites(GuidWrite[] steps,Action verify,Action publish,string recovery,bool undo=false)
        {
            int attempted=0;
            string phase="初始";
            string Context()=>$"同址 GUID {(undo?"撤销":"修复")} {phase} attempted={attempted} 目录={recovery}";
            void Check(int count)
            {
                for(int i=0;i<steps.Length;i++)
                {
                    var step=steps[i];
                    string detail;
                    try { step.Sample(i<count,out detail); }
                    catch(Exception read)
                    {
                        throw new IOException($"{step.Name} 期望{(i<count?"后像":"前像")} 读取失败",read);
                    }
                    if (detail.Length!=0) throw new IOException(detail);
                }
            }
            try
            {
                Check(0);
                for(int i=0;i<steps.Length;i++)
                {
                    phase=$"Check({i}) 写前 {steps[i].Name}";
                    Check(i);
                    attempted=i+1;
                    phase="写入 "+steps[i].Name;
                    steps[i].Write();
                }
                phase="全部写完";
                Check(steps.Length);
                phase="后验";
                verify();
                phase="后验完成";
                Check(steps.Length);
                phase="发布票据";
                publish();
            }
            catch(Exception error)
            {
                var failure=Context();
                var problems=new List<Exception>();
                var trace=new List<string>();
                for(int i=attempted-1;i>=0;i--)
                {
                    var step=steps[i];
                    try
                    {
                        var current=step.Sample(false,out var difference);
                        if (current==step.Before) { trace.Add(step.Name+" 已在前像，跳过"); continue; }
                        if (current!=step.After) throw new IOException("保留 "+difference);
                        step.Restore();
                        trace.Add(step.Name+" 已尝试恢复");
                    }
                    catch(Exception rollback)
                    {
                        trace.Add(step.Name+" 回滚失败 "+rollback.Message);
                        problems.Add(rollback);
                    }
                }
                try { Check(0); trace.Add("回滚终验通过"); }
                catch(Exception drift) { trace.Add("回滚终验失败 "+drift.Message); problems.Add(drift); }
                string summary=failure+" "+error.Message+"。逆序回滚："+string.Join("，",trace);
                if (problems.Count!=0)
                    throw new AggregateException(summary,new[] { error }.Concat(problems));
                throw new IOException(summary,error);
            }
        }

        // 原件回写时在同一独占写句柄中检查当前内容，禁止按路径盲写。
        static void RestoreGuidFile(string path,string expected,string original)
        {
            EmberTemplateTransaction.ValidatePathLinks(path);
            using var file=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.Read);
            using var current=new MemoryStream();
            file.CopyTo(current);
            if (Convert.ToBase64String(current.ToArray())!=expected)
                throw new IOException("保留已变化的设置：" + path);
            var bytes=Convert.FromBase64String(original);
            file.Position=0;
            file.Write(bytes,0,bytes.Length);
            file.SetLength(bytes.Length);
            file.Flush(true);
        }

        // 6000.5.4f1 的全局列表 setter 判等时忽略 GUID。同址修复只能修改原数组的 GUID 字段。
        static GuidWrite GuidRowWrite(EditorBuildSettings settings,EditorBuildSettingsScene[] prior,
            EditorBuildSettingsScene[] next,GuidChange[] changes,bool undo,Func<EditorBuildSettingsScene[]> read)
        {
            if (prior.Length!=next.Length || changes.Length!=3 || changes.Select(c=>c.index).Distinct().Count()!=3)
                throw new InvalidDataException("同址修复必须精确对应三行");
            var byIndex=changes.ToDictionary(c=>c.index);
            string Snapshot()=>((int)settings.hideFlags).ToString()+"/"+EditorJsonUtility.ToJson(settings);
            var original=Snapshot();
            var projected=original;
            var ids=new HashSet<GUID>();
            int count=0;
            for(int i=0;i<prior.Length;i++)
            {
                var from=prior[i];
                var to=next[i];
                if (from.path!=to.path || from.enabled!=to.enabled || !ids.Add(to.guid))
                    throw new InvalidDataException("同址清单路径、顺序、开关变化或 GUID 重复："+i);
                if (!byIndex.TryGetValue(i,out var proof))
                {
                    if (from.guid!=to.guid) throw new InvalidDataException("非目标 GUID 变化："+i);
                    continue;
                }
                if (proof.path!=from.path || proof.enabled!=from.enabled || from.guid==to.guid ||
                    from.guid.ToString()!=(undo?proof.newId:proof.oldId) || to.guid.ToString()!=(undo?proof.oldId:proof.newId))
                    throw new InvalidDataException("同址清单与核准行不一致："+i);
                count++;
                // 只用于比对完整内存投影，禁止按文本回写设置。无法唯一定位则拒绝。
                string token="\"guid\":\""+from.guid+"\"";
                int index=projected.IndexOf(token,StringComparison.Ordinal);
                if (index<0 || index!=projected.LastIndexOf(token,StringComparison.Ordinal))
                    throw new InvalidDataException("全局设置 GUID 序列化不唯一："+i);
                projected=projected.Remove(index,token.Length).Insert(index,"\"guid\":\""+to.guid+"\"");
            }
            if (count!=3) throw new InvalidDataException("同址修复索引越界");

            void VerifyRaw(SerializedObject so,EditorBuildSettingsScene[] expected)
            {
                var list=so.FindProperty("m_Scenes");
                if (list==null || !list.isArray || list.arraySize!=expected.Length)
                    throw new IOException("全局设置场景数组缺失或长度不符");
                for(int i=0;i<expected.Length;i++)
                {
                    var item=list.GetArrayElementAtIndex(i);
                    var row=expected[i];
                    if (item.FindPropertyRelative("path").stringValue!=row.path ||
                        item.FindPropertyRelative("enabled").boolValue!=row.enabled ||
                        item.FindPropertyRelative("guid").guidValue!=row.guid)
                        throw new IOException("全局设置序列化场景与核准内容不符："+i);
                }
            }
            void VerifySnapshot(EditorBuildSettingsScene[] expected,string json)
            {
                using var probe=new SerializedObject(settings);
                VerifyRaw(probe,expected);
                if (Snapshot()!=json) throw new IOException("全局设置完整投影不符，保留原件");
            }
            void Apply(EditorBuildSettingsScene[] from,EditorBuildSettingsScene[] to,string before)
            {
                using var pending=new SerializedObject(settings);
                VerifyRaw(pending,from);
                var list=pending.FindProperty("m_Scenes");
                foreach (var c in changes)
                    list.GetArrayElementAtIndex(c.index).FindPropertyRelative("guid").guidValue=to[c.index].guid;
                VerifyRaw(pending,to);
                if (EmberSceneModeService.Rows(read())!=EmberSceneModeService.Rows(from))
                    throw new IOException("提交前全局清单已变化");
                VerifySnapshot(from,before);
                pending.ApplyModifiedPropertiesWithoutUndo();
                // 下一步开始前由事务统一采样 globalScenes，再比对序列化数组及其他设置。
            }
            return new GuidWrite
            {
                Name="全局清单内存",Before=EmberSceneModeService.Rows(prior),After=EmberSceneModeService.Rows(next),
                Prior=prior,Next=next,ReadRows=read,
                CheckRows=after=>VerifySnapshot(after?next:prior,after?projected:original),
                Write=()=>Apply(prior,next,original),Restore=()=>Apply(next,prior,projected)
            };
        }

        internal static GuidWrite FixtureGuidRows(EditorBuildSettings copy,EditorBuildSettingsScene[] prior,
            EditorBuildSettingsScene[] next,GuidChange[] changes,bool undo,Func<EditorBuildSettingsScene[]> read)
        {
            if (!copy || EditorUtility.IsPersistent(copy) || !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(copy)))
                throw new InvalidOperationException("夹具只能使用非持久副本");
            return GuidRowWrite(copy,prior,next,changes,undo,read);
        }

        static GuidWrite[] GuidWrites(RepairState from,RepairState to,GuidChange[] changes,GuidRepairPlan plan=null)
        {
            bool undo=plan==null;
            GuidWrite Disk(string path,string before,string after,Action persist) => new GuidWrite
            {
                Name=path, Before=before, After=after,
                Read=()=>
                {
                    EmberTemplateTransaction.ValidatePathLinks(path);
                    return Convert.ToBase64String(File.ReadAllBytes(path));
                },
                Write=()=> { if (undo) RestoreGuidFile(path,before,after); else persist(); },
                Restore=()=>RestoreGuidFile(path,after,before)
            };
            return new[]
            {
                new GuidWrite
                {
                    Name="登记内存",Before=from.registry,After=to.registry,Read=()=>JsonUtility.ToJson(Store),
                    Write=()=>
                    {
                        if (undo) JsonUtility.FromJsonOverwrite(to.registry,Store);
                        else
                        {
                            foreach (var c in plan.changes) Store.origins[c.index].guid=c.newId;
                            Store.enrollmentRows=plan.afterEnrollment;
                        }
                    },
                    Restore=()=>JsonUtility.FromJsonOverwrite(from.registry,Store)
                },
                GuidRowWrite(Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                    .Single(b=>EditorUtility.IsPersistent(b) && AssetDatabase.GetAssetPath(b)==GlobalFile),
                    from.scenes,to.scenes,changes,undo,()=>EditorBuildSettings.globalScenes),
                Disk(RegistryFile,from.registryBytes,to.registryBytes,Store.Persist),
                Disk(GlobalFile,from.globalBytes,to.globalBytes,()=>
                    PersistGlobal(from.scenes,to.scenes,Convert.FromBase64String(from.globalBytes)))
            };
        }

        // 仅用于比较预期结果。磁盘正向写入仍由 Store 和 PersistGlobal 的 Unity 序列化执行。
        static RepairState ExpectedGuidState(GuidRepairPlan plan)
        {
            string ReplaceIds(string value)
            {
                foreach (var c in plan.changes) value=value.Replace(c.oldId,c.newId);
                return value;
            }
            string Project(string bytes) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                ReplaceIds(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(bytes)))));
            return new RepairState
            {
                registry=ReplaceIds(plan.before.registry),scenes=plan.projected,
                globalBytes=Project(plan.before.globalBytes),registryBytes=Project(plan.before.registryBytes)
            };
        }

        internal static void RequireOlderUndo(bool newerTicket,string expected,string current)
        {
            if (newerTicket) throw new InvalidOperationException("请先核对较新的同址修复，选择保留并结束或撤销");
            EmberSceneMigration.Guard(expected,current);
        }

        internal static string GuidContextDigest(string identity,string environment) =>
            Hash128.Compute(EmberSceneModeService.Pack(identity,environment)).ToString();

        internal static void CheckUndoMappings(string digest,string identity,string environment,
            (string path,string id,bool enabled)[] before,(string path,string id,bool enabled)[] current,
            (string path,string oldId,string newId)[] roles,Func<string,string,bool> valid,Func<string,bool> occupied)
        {
            EmberSceneMigration.Guard(digest,GuidContextDigest(identity,environment));
            if (current.Length!=before.Length || roles.Length!=3) throw new IOException("撤回清单或角色数量变化");
            var targets=roles.ToDictionary(r=>r.path,StringComparer.Ordinal);
            for(int i=0;i<current.Length;i++)
            {
                var row=current[i];
                var prior=before[i];
                if (prior.path!=row.path || prior.enabled!=row.enabled || !valid(row.path,row.id))
                    throw new IOException("撤回时存在失效或变化的清单项：" + row.path);
                if (targets.TryGetValue(row.path,out var role))
                {
                    if (prior.id!=role.oldId || row.id!=role.newId || occupied(role.oldId))
                        throw new IOException("原父级引用已变化：" + row.path);
                    targets.Remove(row.path);
                }
                else if (prior.id!=row.id) throw new IOException("非目标 GUID 变化：" + row.path);
            }
            if (targets.Count!=0) throw new IOException("撤回角色缺失");
        }

        internal static bool ConfirmGuidPlan(string expected,Func<bool> confirm,Func<string> capture)
        {
            if (!confirm()) return false;
            EmberSceneMigration.Guard(expected,capture());
            return true;
        }

        static string ReceiptDigest(string folder,string name,RepairState value)
        {
            var path = Path.Combine(folder,name+".json");
            EmberTemplateTransaction.ValidatePathLinks(path);
            var json = File.ReadAllText(path);
            value.VerifyReceipt(JsonUtility.FromJson<RepairState>(json));
            return Hash128.Compute(json).ToString();
        }

        [MenuItem("Ember/场景清单/预览修复示例场景同址 GUID")]
        static void ConfirmGuidRepair()
        {
            var p = PreviewGuidRepair();
            if (!ConfirmGuidPlan(p.signature,()=>EditorUtility.DisplayDialog("核对直接父级与子级示例场景",
                string.Join("\n",p.changes.Select(c=>c.ToString()))+"\n仅替换以上引用和对应来源，独立 Profile 不变。\n请在切换模式前选择保留修复并结束票据，或撤销修复恢复失效行。",
                "确认替换","取消"),()=>PreviewGuidRepair().signature)) return;
            var folder = Path.Combine(GuidRepairRoot,Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(folder);
            Directory.CreateDirectory(folder);
            var digest = Receipt(folder,"before",p.before);
            string token = null;
            EmberSceneMigration.Guard(p.signature,PreviewGuidRepair().signature);
            EmberSceneMigration.Guard(digest,ReceiptDigest(folder,"before",p.before));
            p.before.VerifyReceipt(RepairState.Capture());
            RunGuidWrites(GuidWrites(p.before,ExpectedGuidState(p),p.changes,p),()=>
            {
                var after = RepairState.Capture();
                VerifyProjection(p,after);
                EmberSceneMigration.Guard(digest,ReceiptDigest(folder,"before",p.before));
                token = string.Join(":",Path.GetFileName(folder),digest,Receipt(folder,"after",after),
                    after.signature,GuidContextDigest(p.identity,p.environment));
            },()=>
            {
                if (EditorPrefs.HasKey(GuidRepairKey)) throw new IOException("同址修复票据已变化");
                try
                {
                    EditorPrefs.SetString(GuidRepairKey,token);
                    EmberSceneMigration.Guard(token,EditorPrefs.GetString(GuidRepairKey,""));
                }
                catch
                {
                    if (EditorPrefs.GetString(GuidRepairKey,"")==token) EditorPrefs.DeleteKey(GuidRepairKey);
                    throw;
                }
            },folder);
        }

        // null 仅表示键不存在。空值、其他票或无法读取的记录都不能当作已结束。
        static string ActiveGuidTicket() => EditorPrefs.HasKey(GuidRepairKey) ? EditorPrefs.GetString(GuidRepairKey,"") : null;

        [Serializable]
        internal sealed class KeepDecision
        {
            public string action, project, template, receipt, context, older, before, after, utc, digest;
            public GuidChange[] changes;
        }

        internal sealed class GuidTicket
        {
            internal readonly string Receipt, Folder;
            internal readonly RepairState Before, After;
            internal readonly GuidChange[] Changes;
            internal readonly string[] Parts;
            internal string DecisionPath => Path.Combine(Folder,"keep.json");

            internal static string DirectoryFor(string root,string id)
            {
                if (!Guid.TryParseExact(id,"N",out var parsed) || parsed.ToString("N")!=id)
                    throw new IOException("无效同址修复目录 ID");
                var path=Path.GetFullPath(Path.Combine(root,id));
                EmberTemplateTransaction.ValidatePathLinks(path);
                return path;
            }

            internal GuidTicket(string root,string receipt)
            {
                Receipt=receipt ?? throw new InvalidOperationException("无活动同址修复票据");
                Parts=receipt.Split(':');
                if (Parts.Length!=5 || Parts.Skip(1).Any(v=>v.Length!=32 || !Guid.TryParseExact(v,"N",out _)))
                    throw new InvalidDataException("同址修复票据损坏，保留原件");
                Folder=DirectoryFor(root,Parts[0]);
                Before=Read("before",1);
                After=Read("after",2);
                EmberSceneMigration.Guard(Parts[3],After.signature);
                if (Before.scenes.Length!=After.scenes.Length) throw new IOException("清单行数变化");
                Changes=Before.scenes.Select((row,i)=>new GuidChange {
                    index=i,path=row.path,oldId=row.guid.ToString(),newId=After.scenes[i].guid.ToString(),enabled=row.enabled
                }).Where(c=>c.oldId!=c.newId).ToArray();
                if (Changes.Length!=3 || Before.scenes.Where((row,i)=>row.enabled!=After.scenes[i].enabled ||
                    row.path!=After.scenes[i].path).Any()) throw new IOException("同址修复前后像不符");
            }

            static string ExactText(string file)
            {
                var bytes=File.ReadAllBytes(file);
                var text=new System.Text.UTF8Encoding(false,true).GetString(bytes);
                if (text.StartsWith("\uFEFF",StringComparison.Ordinal)) throw new IOException("凭据编码已改变："+file);
                return text;
            }

            RepairState Read(string name,int index)
            {
                var file=Path.Combine(Folder,name+".json");
                EmberTemplateTransaction.ValidatePathLinks(file);
                var json=ExactText(file);
                EmberSceneMigration.Guard(Parts[index],Hash128.Compute(json).ToString());
                var value=JsonUtility.FromJson<RepairState>(json);
                if (value?.scenes==null || value.scenes.Any(s=>s==null) || string.IsNullOrEmpty(value.signature))
                    throw new IOException("同址修复凭据不完整："+file);
                return value;
            }

            internal void CheckBackups()
            {
                Before.VerifyReceipt(Read("before",1));
                After.VerifyReceipt(Read("after",2));
            }

            internal void CheckEvidence(RepairState current,string identity,string environment,
                (string path,string oldId,string newId)[] roles,Func<string,string,bool> valid,Func<string,bool> occupied)
            {
                After.VerifyReceipt(current);
                CheckUndoMappings(Parts[4],identity,environment,
                    Before.scenes.Select(s=>(s.path,s.guid.ToString(),s.enabled)).ToArray(),
                    current.scenes.Select(s=>(s.path,s.guid.ToString(),s.enabled)).ToArray(),roles,valid,occupied);
            }

            [Serializable]
            internal sealed class KeepReview
            {
                public string stamp, warning;
                public int properties;
                public bool marked;
            }

            static string Digest(string text)
            {
                using var sha=System.Security.Cryptography.SHA256.Create();
                return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text)));
            }

            // 只接受能从三个独立文本中无损读取的引用。不能把两个空指针当成相同的引用。
            static (string key,string id,string guid,string type)[] References(string text,bool yaml)
            {
                var marker=yaml ? "\n  m_configObjects:" : ",\"m_configObjects\":{";
                var parts=text.Replace("\r\n","\n").Split(new[]{marker},StringSplitOptions.None);
                if (parts.Length!=2) throw new IOException("无法证明配置引用段唯一");
                var body=parts[1];
                if (yaml && body==" {}\n") return Array.Empty<(string,string,string,string)>();
                if (!yaml)
                {
                    if (!body.EndsWith("}}}",StringComparison.Ordinal)) throw new IOException("配置引用文本不完整");
                    body=body.Substring(0,body.Length-3);
                    if (body.Length==0) return Array.Empty<(string,string,string,string)>();
                }
                var rows=yaml ? body.Split('\n') : body.Replace("},\"","}\n\"").Split('\n');
                if (yaml)
                {
                    if (rows.Length<3 || rows.First()!="" || rows.Last()!="") throw new IOException("配置引用行不完整");
                    rows=rows.Skip(1).Take(rows.Length-2).ToArray();
                }
                var pattern=yaml
                    ? @"\A    ([a-zA-Z0-9_.-]+): \{fileID: (-?[1-9][0-9]*), guid: ([0-9a-f]{32}), type: (3)\}\z"
                    : @"\A""([a-zA-Z0-9_.-]+)"":\{""fileID"":(-?[1-9][0-9]*),""guid"":""([0-9a-f]{32})"",""type"":(3)\}\z";
                var keys=new HashSet<string>();
                return rows.Select(line=>
                {
                    var match=System.Text.RegularExpressions.Regex.Match(line,pattern);
                    var g=match.Groups;
                    if (!match.Success || !keys.Add(g[1].Value) || g[3].Value==new string('0',32) ||
                        !long.TryParse(g[2].Value,System.Globalization.NumberStyles.AllowLeadingSign,
                            System.Globalization.CultureInfo.InvariantCulture,out _))
                        throw new IOException("无法证明配置引用键或 GUID/fileID/type");
                    return (g[1].Value,g[2].Value,g[3].Value,g[4].Value);
                }).ToArray();
            }

            internal static KeepReview CompareGlobal(EditorBuildSettings live,EditorBuildSettings copy,string yaml)
            {
                if (!live || !copy || copy==live || EditorUtility.IsPersistent(copy) || live.hideFlags!=copy.hideFlags)
                    throw new IOException("全局设置镜像别名、持久性或隐藏字段异常");
                var json=EditorJsonUtility.ToJson(live);
                var mirror=EditorJsonUtility.ToJson(copy);
                var refs=References(yaml,true);
                if (!refs.SequenceEqual(References(json,false)) || !refs.SequenceEqual(References(mirror,false)))
                    throw new IOException("全局设置原始配置引用不一致");
                if (json!=mirror) throw new IOException("全局设置序列化内容不一致");
                using var a=new SerializedObject(live);
                using var b=new SerializedObject(copy);
                var p=a.GetIterator();
                var q=b.GetIterator();
                var evidence=new System.Text.StringBuilder();
                var warnings=new List<string>();
                int count=0,index=0;
                while (p.Next(true))
                {
                    if (!q.Next(true) || p.propertyPath!=q.propertyPath || p.propertyType!=q.propertyType ||
                        p.type!=q.type || p.isArray!=q.isArray || (p.isArray && p.arraySize!=q.arraySize) ||
                        !SerializedProperty.DataEquals(p,q)) throw new IOException("全局属性不一致："+p.propertyPath);
                    count++;
                    evidence.Append(EmberSceneModeService.Pack(p.propertyPath,p.propertyType.ToString(),p.type));
                    if (p.propertyType!=SerializedPropertyType.ObjectReference) continue;
                    string prefix=$"m_configObjects.Array.data[{index}].";
                    if (index>=refs.Length || p.propertyPath!=prefix+"second" ||
                        a.FindProperty(prefix+"first")?.stringValue!=refs[index].key ||
                        b.FindProperty(prefix+"first")?.stringValue!=refs[index].key)
                        throw new IOException("无法证明引用位置："+p.propertyPath);
                    var entry=refs[index++];
                    string Resolve(SerializedProperty prop)
                    {
                        var obj=prop.objectReferenceValue;
                        var path=AssetDatabase.GUIDToAssetPath(entry.guid);
                        if (!obj && string.IsNullOrEmpty(path)) return "未解析";
                        if (!obj || !EditorUtility.IsPersistent(obj) || string.IsNullOrEmpty(path) ||
                            AssetDatabase.GetAssetPath(obj)!=path || AssetDatabase.AssetPathToGUID(path)!=entry.guid ||
                            !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(obj,out string guid,out long id) ||
                            guid!=entry.guid || id.ToString(System.Globalization.CultureInfo.InvariantCulture)!=entry.id)
                            throw new IOException("无法证明配置引用身份："+entry.key);
                        return path;
                    }
                    var resolved=Resolve(p);
                    if (resolved!=Resolve(q)) throw new IOException("引用解析状态已变化："+entry.key);
                    evidence.Append(EmberSceneModeService.Pack(entry.key,resolved));
                    if (resolved=="未解析") warnings.Add($"{entry.key} 未解析，原值 {entry.guid} / {entry.id} / {entry.type}");
                }
                if (q.Next(true) || count==0 || index!=refs.Length) throw new IOException("全局属性或引用数量不一致");
                return new KeepReview { marked=true, properties=count,
                    stamp=Digest(EmberSceneModeService.Pack(json,yaml,live.hideFlags.ToString(),evidence.ToString())),
                    warning="全局构建设置的脏标记仍在，仅核实内容一致，不清除标记。Play 仍需另验。\n"+
                        string.Join("\n",warnings) };
            }

            KeepReview Mirror(EditorBuildSettings live) => WithMirror(live,After.globalBytes,
                (copy,yaml)=>CompareGlobal(live,copy,yaml));

            static T WithMirror<T>(EditorBuildSettings live,string data,Func<EditorBuildSettings,string,T> inspect)
            {
                var bytes=Convert.FromBase64String(data);
                return WithGlobalMirror(live,bytes,copy=>inspect(copy,new System.Text.UTF8Encoding(false,true).GetString(bytes)));
            }

            internal static T WithGlobalMirror<T>(EditorBuildSettings live,byte[] bytes,Func<EditorBuildSettings,T> inspect)
            {
                var path=Path.Combine("Temp","EmberKeep-"+Guid.NewGuid().ToString("N")+".asset");
                EmberTemplateTransaction.ValidatePathLinks(path);
                using (var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    file.Write(bytes,0,bytes.Length);
                EditorBuildSettings owned=null;
                try
                {
                    var objects=UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(path);
                    if (objects.Length!=1 || !(objects[0] is EditorBuildSettings copy) || copy==live ||
                        EditorUtility.IsPersistent(copy) || !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(copy)))
                        throw new IOException("无法确认独立全局镜像");
                    owned=copy;
                    return inspect(copy);
                }
                finally
                {
                    if (owned) UnityEngine.Object.DestroyImmediate(owned);
                    EmberTemplateTransaction.ValidatePathLinks(path);
                    if (!File.ReadAllBytes(path).SequenceEqual(bytes)) throw new IOException("镜像文件已变化，保留现场："+path);
                    File.Delete(path);
                }
            }

            internal static string Epoch(bool storeDirty,int storeCount,bool marked,int globalCount,string content)
            {
                if (storeDirty) throw new IOException("场景登记仍脏，不能结束票据");
                return Digest(EmberSceneModeService.Pack(storeCount.ToString(),marked.ToString(),globalCount.ToString(),content));
            }

            [Serializable]
            internal sealed class Recovery
            {
                public string receipt, project, stamp, summary, environment, target, priorProof, targetProof, epoch;
                public int priorProperties, targetProperties;
                public RepairState prior;
            }

            // 只认原票七行的严格生产子序列，不按名称猜测或合并其他编辑。
            internal static void CheckSubset(RepairState full,RepairState actual,EditorBuildSettingsScene[] plan)
            {
                string Rows(EditorBuildSettingsScene[] rows)=>EmberSceneModeService.Rows(rows);
                var all=full.scenes;
                if (all.Length!=7 || plan.Length!=3 || all.Select(x=>x.guid).Distinct().Count()!=7 ||
                    all.Select(x=>x.path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=7 ||
                    Rows(plan)!=Rows(new[]{all[0],all[4],all[5]}) || Rows(actual.scenes)!=Rows(plan))
                    throw new IOException("仅支持原票七行精确投影至第 0、4、5 行");
                string ReplaceOne(string text,string token,string value)
                {
                    int i=text.IndexOf(token,StringComparison.Ordinal);
                    if (i<0 || i!=text.LastIndexOf(token,StringComparison.Ordinal))
                        throw new IOException("无法唯一确认原票字段");
                    return text.Remove(i,token.Length).Insert(i,value);
                }
                void CheckBytes(string prior,string current,Func<string,string,string> change)
                {
                    var utf=new System.Text.UTF8Encoding(false,true);
                    var text=utf.GetString(Convert.FromBase64String(prior));
                    var next=change(text,text.Contains("\r\n") ? "\r\n" : "\n");
                    if (Convert.ToBase64String(utf.GetBytes(next))!=current)
                        throw new IOException("三行盘件与原票投影有其他差异");
                }
                CheckBytes(full.globalBytes,actual.globalBytes,(text,nl)=>
                {
                    string Block(EditorBuildSettingsScene[] list)=>nl+"  m_Scenes:"+nl+
                        string.Concat(list.Select(row=>$"  - enabled: {(row.enabled?1:0)}{nl}    path: {row.path}{nl}    guid: {row.guid}{nl}"))+
                        "  m_configObjects:";
                    return ReplaceOne(text,Block(all),Block(plan));
                });
                string seven=EmberSceneModeService.Enrollment(all),three=EmberSceneModeService.Enrollment(plan);
                CheckBytes(full.registryBytes,actual.registryBytes,(text,nl)=>
                    ReplaceOne(text,nl+"  enrollmentRows: "+seven+nl,nl+"  enrollmentRows: "+three+nl));
                if (ReplaceOne(full.registry,"\"enrollmentRows\":\""+seven+"\"","\"enrollmentRows\":\""+three+"\"")!=actual.registry)
                    throw new IOException("登记内存存在清单以外差异");
            }

            static EditorBuildSettings GlobalObject()
            {
                var live=Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                    .Single(o=>EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o)==GlobalFile);
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(live,out string guid,out long id) ||
                    guid!="0000000000000000b000000000000000" || id!=1 || AssetDatabase.GUIDToAssetPath(guid)!=GlobalFile)
                    throw new IOException("无法确认持久全局设置");
                return live;
            }

            static string Generation(EditorBuildSettings live)
            {
                if (live!=GlobalObject()) throw new IOException("全局设置已替换");
                return Epoch(EditorUtility.IsDirty(Store),EditorUtility.GetDirtyCount(Store),EditorUtility.IsDirty(live),
                    EditorUtility.GetDirtyCount(live),EmberSceneModeService.Pack(Store.GetEntityId().ToString(),
                        live.GetEntityId().ToString(),AssetDatabase.GetAssetPath(Store),Store.hideFlags.ToString()));
            }

            static void CopyScenes(EditorBuildSettings source,EditorBuildSettings destination)
            {
                using var from=new SerializedObject(source);
                using var to=new SerializedObject(destination);
                to.CopyFromSerializedProperty(from.FindProperty("m_Scenes"));
                to.ApplyModifiedPropertiesWithoutUndo();
            }

            internal static KeepReview Trial(EditorBuildSettings live,RepairState prior,RepairState full,out KeepReview target)
            {
                KeepReview projected=null;
                var start=WithMirror(live,prior.globalBytes,(copy,yaml)=>
                {
                    var review=CompareGlobal(live,copy,yaml);
                    projected=WithMirror(live,full.globalBytes,(seven,text)=>
                    {
                        if (copy==seven) throw new IOException("投影镜像重合");
                        CopyScenes(seven,copy);
                        return CompareGlobal(copy,seven,text);
                    });
                    return review;
                });
                target=projected;
                return start;
            }

            static void EnvironmentReady()
            {
                var key=Hash128.Compute(Application.dataPath);
                if (UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile() ||
                    !string.IsNullOrEmpty(EditorPrefs.GetString("Ember.Migration."+key,"")) ||
                    !string.IsNullOrEmpty(SessionState.GetString("Ember.SceneMode.Play","")) ||
                    !string.IsNullOrEmpty(SessionState.GetString("Ember.FrameworkBootstrapper.SavedScenes.v2","")) ||
                    EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                    EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer)
                    throw new IOException("恢复要求编辑器空闲、无独立 Profile、迁移、Play 或布局票据");
            }

            // Read 的签名也包含登记 JSON。只在现有签名可以逐字段重算时才允许替换登记字段。
            internal static string ProjectSignature(string expected,string[] fields,string prior,string next)
            {
                string Compute()=>Hash128.Compute(EmberSceneModeService.Pack(fields)).ToString();
                EmberSceneMigration.Guard(expected,Compute());
                if (!fields[1].EndsWith("|"+prior,StringComparison.Ordinal)) throw new IOException("登记指纹不匹配");
                fields=(string[])fields.Clone();
                fields[1]=fields[1].Substring(0,fields[1].Length-prior.Length)+next;
                return Compute();
            }

            static string ProjectMode(EmberSceneModeService.Result r,string prior,string next)
            {
                var proof=r.Proof;
                var editing=EmberProjectSetup.GetEditingTemplate();
                var record=new DeployedTemplateRecord {
                    templateId=editing.templateId,contentHash=editing.contentHash,version=editing.templateVersion,
                    sceneSchema=1,sceneProject=Store.modeProject
                };
                var fields=new List<string> {
                    JsonUtility.ToJson(record),Fingerprint(ResolveBootstrap()),
                    AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(proof.Config)).ToString(),
                    proof.ProjectId,proof.Mode.ToString(),proof.Example.ToString(),proof.Production.ToString()
                };
                foreach (var entry in proof.Entries.Skip(1))
                    fields.Add(EmberSceneModeService.Pack(entry.Key,entry.Guid,entry.Path,
                        Path.GetFileNameWithoutExtension(entry.Path),AssetDatabase.GetAssetDependencyHash(entry.Path).ToString()));
                return ProjectSignature(r.Signature,fields.ToArray(),prior,next);
            }

            Recovery InspectRecovery()
            {
                EnvironmentReady();
                var live=GlobalObject();
                string generation=Generation(live);
                var current=RepairState.Capture();
                var environment=GuidEnvironment();
                var roles=EmberProjectSetup.VerifiedExampleBindings(out var identity);
                var r=EmberSceneModeService.Resolve();
                if (r.State!=SceneModeState.Ready || r.Proof.Mode!=EmberSceneMode.Example)
                    throw new IOException("仅允许已接入的示例模式");
                CheckGuidFormat(current);
                var clone=JsonUtility.FromJson<RepairState>(JsonUtility.ToJson(After));
                CheckSubset(After,current,EmberSceneModeService.Plan(r,clone.scenes));
                var origins=Store.origins.ToArray();
                if (origins.Length!=After.scenes.Length || origins.Where((o,i)=>o==null || o.index!=i ||
                    o.guid!=After.scenes[i].guid.ToString() || o.enabled!=After.scenes[i].enabled).Any())
                    throw new IOException("来源与七行后像不一致");
                ValidateRepair(After.scenes,origins);
                var rows=EmberSceneModeService.Rows(After.scenes);
                var context=EmberSceneModeService.Pack("","","","",rows,rows);
                var mode=ProjectMode(r,current.registry,clone.registry);
                clone.signature=Hash128.Compute(EmberSceneModeService.Pack(Application.dataPath,mode,
                    context,clone.registry,clone.registryBytes,clone.globalBytes)).ToString();
                CheckEvidence(clone,identity,environment,roles,
                    (path,id)=>AssetDatabase.GUIDToAssetPath(id)==path && AssetDatabase.AssetPathToGUID(path)==id &&
                        AssetDatabase.LoadAssetAtPath<SceneAsset>(path) && EmberProjectSetup.ReadAssetGuid(path+".meta")==id,
                    id=>!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(id)));
                var prior=Trial(live,current,After,out var target);
                current.VerifyReceipt(RepairState.Capture());
                EmberSceneMigration.Guard(environment,GuidEnvironment());
                EmberSceneMigration.Guard(generation,Generation(live));
                EnvironmentReady();
                var result=new Recovery {
                    receipt=Receipt,project=Application.dataPath,prior=current,environment=environment,
                    epoch=generation,priorProof=prior.stamp,targetProof=target.stamp,target=Digest(JsonUtility.ToJson(After)),
                    priorProperties=prior.properties,targetProperties=target.properties,
                    summary=Application.dataPath+"\n原票 "+Receipt+"\n当前三行\n"+EmberSceneModeService.Summary(current.scenes)+
                        "\n恢复原票七行\n"+EmberSceneModeService.Summary(After.scenes)+
                        "\n全局脏标记 "+EditorUtility.IsDirty(live)+"，计数 "+EditorUtility.GetDirtyCount(live)+
                        "\n"+string.Join("\n",prior.warning.Split('\n').Skip(1))+
                        "\n仅写场景登记和全局构建设置，不结束原票、不切换模式、不清脏。"
                };
                result.stamp=Digest(JsonUtility.ToJson(result));
                return result;
            }

            internal Recovery PreviewRecovery()
            {
                Recovery plan=null;
                Check(Application.dataPath,ActiveGuidTicket,()=>(plan=InspectRecovery()).stamp,null);
                return plan;
            }

            internal static void RunRecovery(GuidWrite[] steps,Action boundary,Action verify,string path)
            {
                if (steps.Length!=4) throw new IOException("恢复必须逐项核对双内存和双盘件");
                void Check(int count)
                {
                    boundary();
                    for (int i=0;i<steps.Length;i++)
                    {
                        steps[i].Sample(i<count,out var detail);
                        if (detail.Length!=0) throw new IOException(detail);
                    }
                    boundary();
                }
                var guarded=steps.Select((step,index)=>new GuidWrite {
                    Name="原票七行恢复 "+step.Name,Before=step.Before,After=step.After,Read=step.Read,
                    Write=()=>{ Check(index); step.Write(); Check(index+1); },
                    Restore=()=>
                    {
                        boundary();
                        if (step.Read()!=step.After) throw new IOException("禁止回退已漂移的 "+step.Name);
                        step.Restore();
                        if (step.Read()!=step.Before) throw new IOException("回退未命中前像 "+step.Name);
                    }
                }).ToArray();
                RunGuidWrites(guarded,()=>{ Check(4); verify(); Check(4); },boundary,path);
            }

            static void Backup(string folder,string body)
            {
                EmberTemplateTransaction.ValidatePathLinks(folder);
                if (Directory.Exists(folder)) throw new IOException("恢复目录已存在："+folder);
                Directory.CreateDirectory(folder);
                var file=Path.Combine(folder,"recovery.json");
                EmberTemplateTransaction.ValidatePathLinks(file);
                using (var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var bytes=System.Text.Encoding.UTF8.GetBytes(body);
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                if (ExactText(file)!=body) throw new IOException("三行原件回读不符："+folder);
            }

            internal static bool ConfirmRecovery(Func<Recovery> preview,Func<string,bool> confirm,
                Action<string> backup,Action<Recovery,string> execute)
            {
                var plan=preview();
                if (!confirm(plan.summary)) return false;
                EmberSceneMigration.Guard(plan.stamp,preview().stamp);
                var body=JsonUtility.ToJson(plan);
                backup(body);
                EmberSceneMigration.Guard(plan.stamp,preview().stamp);
                execute(plan,body);
                return true;
            }

            string VerifyRecovered(Recovery plan)
            {
                EnvironmentReady();
                EmberSceneMigration.Guard(plan.environment,GuidEnvironment());
                After.VerifyReceipt(RepairState.Capture());
                EmberSceneMigration.Guard(plan.targetProof,Mirror(GlobalObject()).stamp);
                return PreviewKeep().stamp;
            }

            void ExecuteRecovery(Recovery plan,string folder,string backup)
            {
                var live=GlobalObject();
                var store=Store;
                var prior=plan.prior;
                var generation=plan.epoch;
                string ReadFile(string path)
                {
                    EmberTemplateTransaction.ValidatePathLinks(path);
                    return Convert.ToBase64String(File.ReadAllBytes(path));
                }
                void Boundary()
                {
                    EnvironmentReady();
                    EmberSceneMigration.Guard(plan.environment,GuidEnvironment());
                    EmberSceneMigration.Guard(generation,Generation(live));
                    var file=Path.Combine(folder,"recovery.json");
                    EmberTemplateTransaction.ValidatePathLinks(file);
                    if (Store!=store || ExactText(file)!=backup) throw new IOException("恢复前像或登记对象变化");
                    Check(plan.project,ActiveGuidTicket,()=>plan.stamp,null);
                }
                string Memory()
                {
                    var rows=EmberSceneModeService.Rows(EditorBuildSettings.globalScenes);
                    var state=rows==EmberSceneModeService.Rows(prior.scenes) ? prior :
                        rows==EmberSceneModeService.Rows(After.scenes) ? After : null;
                    if (state==null) throw new IOException("全局清单已出现第三态");
                    return WithMirror(live,state.globalBytes,(copy,yaml)=>CompareGlobal(live,copy,yaml).stamp);
                }
                void RequirePrefix(int completed)
                {
                    Boundary();
                    if (JsonUtility.ToJson(store)!=(completed>=1?After:prior).registry ||
                        Memory()!=(completed>=2?plan.targetProof:plan.priorProof) ||
                        ReadFile(RegistryFile)!=(completed>=3?After:prior).registryBytes ||
                        ReadFile(GlobalFile)!=prior.globalBytes) throw new IOException("恢复落笔前内容已变化");
                    Boundary();
                }
                void Apply(bool forward)
                {
                    var state=forward ? After : prior;
                    WithMirror(live,state.globalBytes,(copy,yaml)=>
                    {
                        if (forward) RequirePrefix(1);
                        else
                        {
                            Boundary();
                            if (Memory()!=plan.targetProof) throw new IOException("保留全局内存第三态");
                        }
                        var storeCount=EditorUtility.GetDirtyCount(store);
                        CopyScenes(copy,live);
                        if (Store!=store || EditorUtility.GetDirtyCount(store)!=storeCount)
                            throw new IOException("全局内存写入期间登记发生变化");
                        // 仅全局内存写入可改变此对象代次。确认完整后像后才接受新的代次。
                        string next=Generation(live);
                        EmberSceneMigration.Guard(forward?plan.targetProof:plan.priorProof,Memory());
                        EmberSceneMigration.Guard(next,Generation(live));
                        generation=next;
                        return true;
                    });
                }
                string three=EmberSceneModeService.Enrollment(prior.scenes);
                string seven=EmberSceneModeService.Enrollment(After.scenes);
                var steps=new[] {
                    new GuidWrite {Name="登记内存",Before=prior.registry,After=After.registry,
                        Read=()=>JsonUtility.ToJson(store),Write=()=>store.enrollmentRows=seven,
                        Restore=()=>store.enrollmentRows=three},
                    new GuidWrite {Name="全局内存",Before=plan.priorProof,After=plan.targetProof,
                        Read=Memory,Write=()=>Apply(true),Restore=()=>Apply(false)},
                    new GuidWrite {Name=RegistryFile,Before=prior.registryBytes,After=After.registryBytes,
                        Read=()=>ReadFile(RegistryFile),Write=store.Persist,
                        Restore=()=>RestoreGuidFile(RegistryFile,After.registryBytes,prior.registryBytes)},
                    new GuidWrite {Name=GlobalFile,Before=prior.globalBytes,After=After.globalBytes,
                        Read=()=>ReadFile(GlobalFile),Write=()=>PersistGlobal(prior.scenes,After.scenes,
                            Convert.FromBase64String(prior.globalBytes),required:Convert.FromBase64String(After.globalBytes),
                            beforeReplace:()=>RequirePrefix(3)),
                        Restore=()=>RestoreGuidFile(GlobalFile,After.globalBytes,prior.globalBytes)}
                };
                string proof=null;
                RunRecovery(steps,Boundary,()=>
                {
                    proof=VerifyRecovered(plan);
                    EmberSceneMigration.Guard(proof,VerifyRecovered(plan));
                },folder);
                EditorApplication.delayCall+=()=>
                {
                    try
                    {
                        Boundary();
                        EmberSceneMigration.Guard(proof,VerifyRecovered(plan));
                        Boundary();
                        EditorUtility.DisplayDialog("原票七行恢复复验通过","原票仍活动，请另行核对保留决定。\n"+folder,"确定");
                    }
                    catch(Exception error)
                    {
                        EditorUtility.DisplayDialog("恢复后延迟复验异常，停止操作",error.Message+"\n"+folder,"确定");
                    }
                };
            }

            internal void Recover(string folder,Func<string,bool> confirm) =>
                ConfirmRecovery(PreviewRecovery,confirm,text=>Backup(folder,text),
                    (plan,body)=>ExecuteRecovery(plan,folder,body));

            internal KeepReview CheckKeepLive()
            {
                var store=Store;
                var live=Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                    .Single(o=>EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o)==GlobalFile);
                string Sample()
                {
                    if (!live || Store!=store || Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                            .Single(o=>EditorUtility.IsPersistent(o) && AssetDatabase.GetAssetPath(o)==GlobalFile)!=live ||
                        !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(live,out string guid,out long id) ||
                        guid!="0000000000000000b000000000000000" || id!=1 || AssetDatabase.GUIDToAssetPath(guid)!=GlobalFile)
                        throw new IOException("无法证明唯一持久全局设置身份");
                    var current=RepairState.Capture();
                    After.VerifyReceipt(current);
                    return Epoch(EditorUtility.IsDirty(store),EditorUtility.GetDirtyCount(store),EditorUtility.IsDirty(live),
                        EditorUtility.GetDirtyCount(live),EmberSceneModeService.Pack(guid,JsonUtility.ToJson(current),
                            EditorJsonUtility.ToJson(live),live.hideFlags.ToString()));
                }
                string start=Sample();
                bool marked=EditorUtility.IsDirty(live);
                string context=marked ? CheckContext(true) : CheckLive();
                var result=marked ? Mirror(live) : new KeepReview();
                EmberSceneMigration.Guard(start,Sample());
                result.stamp=Digest(EmberSceneModeService.Pack(Receipt,context,start,result.stamp??""));
                return result;
            }

            internal string CheckLive() => CheckContext(false);

            string CheckContext(bool keepMarked)
            {
                var roles=EmberProjectSetup.VerifiedExampleBindings(out var identity);
                var current=RepairState.Capture();
                if (keepMarked) CheckGuidFormat(current);
                else CheckGuidDisk(current);
                var environment=GuidEnvironment();
                CheckEvidence(current,identity,environment,roles,
                    (path,id)=>AssetDatabase.GUIDToAssetPath(id)==path && AssetDatabase.AssetPathToGUID(path)==id &&
                        AssetDatabase.LoadAssetAtPath<SceneAsset>(path) && EmberProjectSetup.ReadAssetGuid(path+".meta")==id,
                    id=>!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(id)));
                VerifyProjection(new GuidRepairPlan { before=Before, projected=After.scenes, changes=Changes,
                    environment=environment, afterEnrollment=EmberSceneModeService.Enrollment(After.scenes) },current);
                return EmberSceneModeService.Pack(current.signature,identity,environment,
                    EditorUtility.GetDirtyCount(Store).ToString(),
                    EditorUtility.GetDirtyCount(Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
                        .Single(b=>EditorUtility.IsPersistent(b) && AssetDatabase.GetAssetPath(b)==GlobalFile)).ToString());
            }

            static string Seal(KeepDecision d)
            {
                d.digest=null;
                using var sha=System.Security.Cryptography.SHA256.Create();
                d.digest=Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(d))));
                return JsonUtility.ToJson(d);
            }

            internal string Decision(string project,string template,string older) => Seal(new KeepDecision {
                action="keep-guid-repair-v1",project=project,template=template,receipt=Receipt,older=older,
                context=Parts[4],before=Before.signature,after=After.signature,changes=Changes,
                utc=DateTime.UtcNow.ToString("O",System.Globalization.CultureInfo.InvariantCulture)
            });

            [Serializable]
            sealed class MarkedDecision
            {
                public string action, body, stamp, digest;
            }

            const string MarkedAction="keep-guid-repair-v2";

            static string SealMarked(MarkedDecision d)
            {
                d.digest=null;
                d.digest=Digest(JsonUtility.ToJson(d));
                return JsonUtility.ToJson(d);
            }

            static string Unwrap(string json,out string stamp)
            {
                stamp=null;
                var envelope=JsonUtility.FromJson<MarkedDecision>(json);
                if (envelope?.action!=MarkedAction) return json;
                if (string.IsNullOrEmpty(envelope.body) || string.IsNullOrEmpty(envelope.stamp) ||
                    Convert.FromBase64String(envelope.stamp).Length!=32 || SealMarked(envelope)!=json)
                    throw new IOException("带标记的保留决定损坏");
                stamp=envelope.stamp;
                return envelope.body;
            }

            internal string ReadDecision(string project)
            {
                EmberTemplateTransaction.ValidatePathLinks(DecisionPath);
                string json;
                try { json=ExactText(DecisionPath); }
                catch(FileNotFoundException) { return null; }
                var body=Unwrap(json,out _);
                var d=JsonUtility.FromJson<KeepDecision>(body);
                if (d==null || d.project!=project || d.receipt!=Receipt || d.action!="keep-guid-repair-v1" ||
                    d.before!=Before.signature || d.after!=After.signature || d.context!=Parts[4] ||
                    string.IsNullOrEmpty(d.template) || string.IsNullOrEmpty(d.utc) ||
                    d.changes==null || !d.changes.Select(c=>JsonUtility.ToJson(c)).SequenceEqual(Changes.Select(c=>JsonUtility.ToJson(c))) ||
                    body!=Seal(d)) throw new IOException("保留决定与工程、原票或原件不一致："+DecisionPath);
                return json;
            }

            internal void Publish(string json,Action beforeMove=null)
            {
                var temp=DecisionPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                EmberTemplateTransaction.ValidatePathLinks(temp);
                using (var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    var bytes=System.Text.Encoding.UTF8.GetBytes(json);
                    stream.Write(bytes,0,bytes.Length);
                    stream.Flush(true);
                }
                beforeMove?.Invoke();
                EmberTemplateTransaction.ValidatePathLinks(temp);
                if (ExactText(temp)!=json) throw new IOException("待发布决定已变化："+temp);
                EmberTemplateTransaction.ValidatePathLinks(DecisionPath);
                File.Move(temp,DecisionPath);
            }

            internal string Check(string project,Func<string> active,Func<string> live,string decision)
            {
                EmberSceneMigration.Guard(Receipt,active());
                CheckBackups();
                var stamp=live();
                CheckBackups();
                if (ReadDecision(project)!=decision) throw new IOException("保留决定已变化，禁止撤销或覆盖");
                EmberSceneMigration.Guard(Receipt,active());
                return stamp;
            }

            internal bool Keep(string project,string template,string older,Func<string> active,Func<string> live,
                Func<string,bool> confirm,Action<string> publish,Action release) =>
                KeepReviewed(project,template,older,active,()=>new KeepReview {stamp=live()},confirm,
                    (text,check)=>{ check(); publish(text); },release);

            KeepReview Review(string project,string template,string older,Func<string> active,Func<KeepReview> live,string decision)
            {
                KeepReview review=null;
                Check(project,active,()=>(review=live()).stamp,decision);
                return MatchReview(review,template,older,decision);
            }

            static KeepReview MatchReview(KeepReview review,string template,string older,string decision)
            {
                if (string.IsNullOrEmpty(review.stamp)) throw new IOException("无法证明保留现场");
                if (decision!=null)
                {
                    var saved=JsonUtility.FromJson<KeepDecision>(Unwrap(decision,out var stamp));
                    if (saved.template!=template || saved.older!=older || (review.marked ? review.stamp : null)!=stamp)
                        throw new IOException("待收尾工程、旧票或标记证据已变化");
                }
                return review;
            }

            internal KeepReview PreviewKeep() => Review(Application.dataPath,Store.modeTemplate,
                EditorPrefs.GetString(RepairKey,""),ActiveGuidTicket,CheckKeepLive,ReadDecision(Application.dataPath));

            internal bool KeepReviewed(string project,string template,string older,Func<string> active,Func<KeepReview> live,
                Func<string,bool> confirm,Action<string,Action> publish,Action release)
            {
                var decision=ReadDecision(project);
                var initial=Review(project,template,older,active,live,decision);
                void Repeat()
                {
                    var next=Review(project,template,older,active,live,decision);
                    if (next.marked!=initial.marked) throw new IOException("脏标记已变化");
                    EmberSceneMigration.Guard(initial.stamp,next.stamp);
                }
                if (!confirm((decision==null?"保留修复":"继续完成已确认的保留决定")+"\n"+project+" · "+template+"\n"+
                    Folder+"\n"+string.Join("\n",Changes.Select(c=>c.ToString()))+
                    (initial.marked ? "\n"+initial.warning : "")+
                    "\n保留以上子级 GUID、开关、对应登记和来源。不写两份设置与独立 Profile，旧单项票据独立核验。"+
                    "\n结束后不能再撤销本次同址修复。原件与保留决定留在上述目录。")) return false;
                Repeat();
                if (decision==null)
                {
                    var text=Decision(project,template,older);
                    if (initial.marked) text=SealMarked(new MarkedDecision { action=MarkedAction,body=text,stamp=initial.stamp });
                    publish(text,Repeat);
                    decision=text;
                }
                Repeat();
                EmberSceneMigration.Guard(Receipt,active());
                release();
                if (active()!=null) throw new IOException("票据释放回读异常，请诊断原目录");
                return true;
            }

            internal static string DiagnoseFolder(string root,string folder,string project,string template,string older,
                Func<string> active,Func<GuidTicket,KeepReview> live,string knownReceipt=null)
            {
                var id=Path.GetFileName(folder);
                var expected=DirectoryFor(root,id);
                if (Path.GetFullPath(folder)!=expected) throw new IOException("仅可选择本工程原 ID 目录");
                var file=Path.Combine(expected,"keep.json");
                EmberTemplateTransaction.ValidatePathLinks(file);
                string raw;
                try { raw=ExactText(file); }
                catch (FileNotFoundException) { raw=null; }
                var current=active();
                var receipt=raw==null ? knownReceipt??current :
                    JsonUtility.FromJson<KeepDecision>(Unwrap(raw,out _))?.receipt;
                if (receipt==null || receipt.Split(':')[0]!=id || (knownReceipt!=null && knownReceipt!=receipt))
                    throw new IOException("无法以原 ID 验证匹配的决定或活动票");
                var ticket=new GuidTicket(root,receipt);
                void CheckHistory()
                {
                    ticket.CheckBackups();
                    if (ticket.ReadDecision(project)!=raw || current!=active())
                        throw new IOException("诊断中决定或活动票已变化，保留现场");
                }
                CheckHistory();
                if (current!=null && current!=receipt) return "其他票据或未知状态，保留现场";
                var status=raw==null ? (current==receipt?"尚未发布保留决定":"无决定且原票不在，不能证明保留")
                    : current==receipt?"已确认保留，待重新确认收尾":"已保留修复并结束";
                string evidence;
                try
                {
                    var review=MatchReview(live(ticket),template,older,raw);
                    evidence="当前仍匹配后像"+(review.marked ? "\n"+review.warning : "");
                }
                catch(Exception error) { evidence="当前后像已变化或无法核验："+error.Message; }
                CheckHistory();
                return status+"，"+evidence;
            }
        }

        [MenuItem("Ember/场景清单/恢复同址修复原票七行清单")]
        static void RecoverGuidRows()
        {
            var folder=Path.GetFullPath(Path.Combine("Library/EmberSceneRowRecoveries",Guid.NewGuid().ToString("N")));
            try
            {
                var ticket=new GuidTicket(GuidRepairRoot,ActiveGuidTicket());
                ticket.Recover(folder,summary=>EditorUtility.DisplayDialog("核对原票三行至七行恢复",
                    summary+"\n独立备份 "+folder,"恢复七行并保留票据","取消"));
            }
            catch(Exception error)
            {
                EditorUtility.DisplayDialog("原票恢复停止",error.GetBaseException().Message+"\n"+error.Message+"\n"+folder,"确定");
            }
        }

        static string DiagnoseKeepFolder(string folder,string knownReceipt=null) =>
            GuidTicket.DiagnoseFolder(GuidRepairRoot,folder,Application.dataPath,Store.modeTemplate,
                EditorPrefs.GetString(RepairKey,""),ActiveGuidTicket,t=>t.CheckKeepLive(),knownReceipt);

        [MenuItem("Ember/场景清单/保留示例场景同址 GUID 修复并结束票据")]
        static void KeepGuidRepair()
        {
            GuidTicket ticket=null;
            try
            {
                ticket=new GuidTicket(GuidRepairRoot,ActiveGuidTicket());
                if (ticket.KeepReviewed(Application.dataPath,Store.modeTemplate,EditorPrefs.GetString(RepairKey,""),
                    ActiveGuidTicket,ticket.CheckKeepLive,
                    summary=>EditorUtility.DisplayDialog("核对同址修复结束决定",summary,"保留修复并结束","取消"),
                    ticket.Publish,()=>EditorPrefs.DeleteKey(GuidRepairKey)))
                    EditorUtility.DisplayDialog("已保留修复并结束","原件和决定："+ticket.Folder,"确定");
            }
            catch(Exception error)
            {
                string state;
                try { state=ticket==null ? "未能构造原票" : DiagnoseKeepFolder(ticket.Folder,ticket.Receipt); }
                catch(Exception issue) { state="无法诊断，保留现场："+issue.Message; }
                EditorUtility.DisplayDialog("同址修复结束检查",error.Message+"\n"+state+"\n"+(ticket?.Folder??GuidRepairRoot),"确定");
            }
        }

        [MenuItem("Ember/场景清单/按原目录诊断同址修复票据")]
        static void DiagnoseGuidRepair()
        {
            var folder=EditorUtility.OpenFolderPanel("选择原 ID 目录",Path.GetFullPath(GuidRepairRoot),"");
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                EditorUtility.DisplayDialog("同址修复诊断",DiagnoseKeepFolder(folder)+"\n"+folder,"确定");
            }
            catch(Exception error) { EditorUtility.DisplayDialog("诊断失败，保留现场",error.Message+"\n"+folder,"确定"); }
        }

        [MenuItem("Ember/场景清单/撤销示例场景同址 GUID 修复")]
        static void UndoGuidRepair()
        {
            var ticket=new GuidTicket(GuidRepairRoot,ActiveGuidTicket());
            string Check()=>ticket.Check(Application.dataPath,ActiveGuidTicket,ticket.CheckLive,null);
            if (!ConfirmGuidPlan(Check(),()=>EditorUtility.DisplayDialog("撤销后恢复原父级失效引用及原始登记",
                EmberSceneModeService.Summary(ticket.Before.scenes),"恢复原件","取消"),Check)) return;
            RunGuidWrites(GuidWrites(ticket.After,ticket.Before,ticket.Changes),()=>
            {
                ticket.Before.VerifyReceipt(RepairState.Capture());
                ticket.CheckBackups();
                if (ticket.ReadDecision(Application.dataPath)!=null) throw new IOException("保留决定已发布");
                EmberSceneMigration.Guard(ticket.Receipt,ActiveGuidTicket());
            },()=>EditorPrefs.DeleteKey(GuidRepairKey),ticket.Folder,undo:true);
        }

        sealed class SceneRepair
        {
            internal RepairState before;
            internal EditorBuildSettingsScene[] remaining;
            internal EmberBuildSceneDeclarations.Origin[] origins;
            internal string path, guid;
        }

        static SceneRepair PreviewRepair()
        {
            if (EditorPrefs.HasKey(GuidRepairKey)) throw new InvalidOperationException("请先核对已有同址修复及回退凭据");
            var before = RepairState.Capture();
            bool Valid(string path,string id) => AssetDatabase.GUIDToAssetPath(id) == path &&
                AssetDatabase.AssetPathToGUID(path) == id && AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            var missing = before.scenes.Where(s=>!Valid(s.path,s.guid.ToString())).ToArray();
            if (missing.Length != 1) throw new InvalidOperationException("只可定向处置唯一的失效场景。");
            var row = missing[0];
            var id = row.guid.ToString();
            if (!string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(id)) ||
                !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(row.path)) ||
                !row.path.StartsWith("Assets/",StringComparison.Ordinal) || !row.path.EndsWith(".unity",StringComparison.Ordinal) ||
                File.Exists(row.path) || File.Exists(row.path+".meta") || Store.entries.Any(e=>e.guid==id || e.lastPath==row.path) ||
                Store.enrollmentBefore.Contains(id) || Store.retired.Contains(id) || Store.overrideGuid==id ||
                Store.lastPath==row.path || Store.modeStartup==id)
                throw new InvalidOperationException("目标仍有引用、已移动或原址被占用，保留现场：" + row.path);
            var origins = RepairOrigins(Store.enrollmentRows,before.scenes.Select(s=>(s.path,s.guid.ToString(),s.enabled)).ToArray(),
                Store.origins.ToArray(),id,Valid);
            var remaining = before.scenes.Where(s=>s.guid.ToString()!=id).ToArray();
            ValidateRepair(remaining,origins);
            return new SceneRepair { before=before, remaining=remaining, origins=origins, guid=id, path=row.path };
        }

        static void ValidateRepair(EditorBuildSettingsScene[] rows,EmberBuildSceneDeclarations.Origin[] origins)
        {
            var prior = EmberSceneModeService.RestoreOrigins(origins);
            if (EmberSceneModeService.Rows(rows) != EmberSceneModeService.Rows(prior))
                throw new InvalidOperationException("原清单与修复投影不符");
            foreach (EmberSceneMode mode in Enum.GetValues(typeof(EmberSceneMode)))
            {
                var r = EmberSceneModeService.Resolve(mode);
                if (r.State != SceneModeState.Ready) throw new InvalidOperationException(r.Diagnostic);
                EmberSceneModeService.Plan(r,rows);
            }
        }

        internal static void ApplyRepair(string expected,Func<string> recheck,Action apply,Action restore)
        {
            EmberSceneMigration.Guard(expected,recheck());
            try { apply(); }
            catch { restore(); throw; }
        }

        [MenuItem("Ember/场景清单/预览修复唯一失效项")]
        static void RepairMissingScene()
        {
            var p = PreviewRepair();
            if (!EditorUtility.DisplayDialog("核对失效项及修复后全局清单",
                p.path+"\n"+p.guid+"\n仅移除此行并同步接入记录与原始顺序。独立 Profile 保持不变。\n"+
                EmberSceneModeService.Summary(p.remaining),"确认修复","取消")) return;
            var folder = Path.Combine(RepairRoot,Guid.NewGuid().ToString("N"));
            EmberTemplateTransaction.ValidatePathLinks(folder);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder,"before.json");
            File.WriteAllText(file,JsonUtility.ToJson(p.before));
            var json = File.ReadAllText(file);
            var disk = JsonUtility.FromJson<RepairState>(json);
            p.before.VerifyReceipt(disk);
            ApplyRepair(p.before.signature,()=>PreviewRepair().before.signature,()=>
            {
                Commit(p.before.scenes,p.remaining,()=>
                {
                    Store.enrollmentRows = EmberSceneModeService.Enrollment(p.remaining);
                    Store.origins = p.origins.ToList();
                });
                var after = RepairState.Capture();
                if (EmberSceneModeService.Rows(after.scenes) != EmberSceneModeService.Rows(p.remaining) ||
                    !EmberSceneModeService.MatchesEnrollment(Store.enrollmentRows,after.scenes))
                    throw new IOException("修复后清单不匹配");
                ValidateRepair(after.scenes,Store.origins.ToArray());
                File.WriteAllText(Path.Combine(folder,"after.json"),JsonUtility.ToJson(after));
                EditorPrefs.SetString(RepairKey,Path.GetFileName(folder)+":"+Hash128.Compute(json)+":"+after.signature);
            },p.before.Restore);
        }

        [MenuItem("Ember/场景清单/撤销最近一次失效项修复")]
        static void UndoRepair()
        {
            var token = EditorPrefs.GetString(RepairKey,"").Split(':');
            if (token.Length != 3 || !Guid.TryParseExact(token[0],"N",out _))
                throw new InvalidOperationException("未找到修复凭据");
            var file = Path.Combine(RepairRoot,token[0],"before.json");
            EmberTemplateTransaction.ValidatePathLinks(file);
            var json = File.ReadAllText(file);
            if (Hash128.Compute(json).ToString()!=token[1]) throw new IOException("修复前像已变化");
            var before = JsonUtility.FromJson<RepairState>(json);
            var after = RepairState.Capture();
            RequireOlderUndo(EditorPrefs.HasKey(GuidRepairKey),token[2],after.signature);
            if (!EditorUtility.DisplayDialog("撤销后将恢复原失效项和原始登记",
                EmberSceneModeService.Summary(before.scenes),"恢复原件","取消")) return;
            RequireOlderUndo(EditorPrefs.HasKey(GuidRepairKey),token[2],RepairState.Capture().signature);
            ApplyRepair(token[2],()=>RepairState.Capture().signature,before.Restore,after.Restore);
            EditorPrefs.DeleteKey(RepairKey);
        }

        internal static EditorBuildSettingsScene[] CheckWithdrawal(bool ticket,string before,string saved,
            EditorBuildSettingsScene[] rows,IEnumerable<EmberBuildSceneDeclarations.Origin> origins,
            Func<string,string,bool> valid,Func<string,bool,EditorBuildSettingsScene> resolve)
        {
            if (ticket) throw new InvalidOperationException("请先核对同址修复，选择保留并结束或撤销");
            if (string.IsNullOrEmpty(before) || !EmberSceneModeService.MatchesEnrollment(saved,
                rows.Select(s=>(s.path,s.guid.ToString(),s.enabled)),valid))
                throw new InvalidOperationException("无原件或清单已变化，保留现场");
            return EmberSceneModeService.RestoreOrigins(origins,resolve);
        }

        internal static void WithdrawEditing()
        {
            EditorBuildSettingsScene[] Check(EditorBuildSettingsScene[] rows)=>CheckWithdrawal(
                EditorPrefs.HasKey(GuidRepairKey),Store.enrollmentBefore,Store.enrollmentRows,rows,Store.origins,
                (path,id)=>AssetDatabase.GUIDToAssetPath(id)==path && AssetDatabase.AssetPathToGUID(path)==id &&
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(path),EmberSceneModeService.ResolveOrigin);
            var current = EditorBuildSettings.globalScenes;
            var prior = Check(current);
            var context = EmberSceneModeService.Context();
            var priorRows = EmberSceneModeService.Rows(prior);
            var before = Store.enrollmentBefore;
            var snapshot = JsonUtility.ToJson(Store);
            if (!EditorUtility.DisplayDialog("撤回编辑接入及清单",EmberSceneModeService.Summary(prior),"撤回","取消")) return;
            if (snapshot != JsonUtility.ToJson(Store) || context != EmberSceneModeService.Context()
                || priorRows != EmberSceneModeService.Rows(Check(EditorBuildSettings.globalScenes))
                || EditorPrefs.HasKey(GuidRepairKey))
                throw new InvalidOperationException("撤回预览失效");
            Commit(current,prior,()=>JsonUtility.FromJsonOverwrite(before,Store),persistGlobal:true);
        }

        static EditorBuildSettings LiveGlobalSettings() => Resources.FindObjectsOfTypeAll<EditorBuildSettings>()
            .Single(b=>EditorUtility.IsPersistent(b) && AssetDatabase.GetAssetPath(b)==GlobalFile);

        // 场景开关可能尚未由 Unity 落盘。预览同时冻结原始文件和内存，不在预览阶段保存用户的任何设置。
        internal static string GlobalSceneFingerprint()
        {
            EmberTemplateTransaction.ValidatePathLinks(GlobalFile);
            var rows=EditorBuildSettings.globalScenes;
            return Hash128.Compute(EmberSceneModeService.Pack(EmberSceneModeService.Rows(rows),
                EditorJsonUtility.ToJson(LiveGlobalSettings()),EmberSceneMigrationJournal.Digest(GlobalFile))).ToString();
        }

        internal static bool MatchesGlobalSource(SerializedProperty list,EditorBuildSettingsScene[] rows,bool allowSwitches)
        {
            if (list==null || !list.isArray || list.arraySize!=rows.Length) return false;
            for (int i=0;i<rows.Length;i++)
            {
                var item=list.GetArrayElementAtIndex(i);
                if (rows[i]==null || item.FindPropertyRelative("path").stringValue!=rows[i].path ||
                    item.FindPropertyRelative("guid").guidValue!=rows[i].guid ||
                    (!allowSwitches && item.FindPropertyRelative("enabled").boolValue!=rows[i].enabled)) return false;
            }
            return true;
        }

        internal static string PreviewGlobalScenes() => PreviewGlobalScenes(out _);

        internal static bool ReviewGlobalMirror(EditorBuildSettings live,EditorBuildSettings disk,EditorBuildSettingsScene[] rows)
        {
            if (disk==live || EditorUtility.IsPersistent(disk))
                throw new IOException("需要全局场景设置的独立镜像。");
            using var from=new SerializedObject(live);
            using var to=new SerializedObject(disk);
            var source=from.FindProperty("m_Scenes");
            var stored=to.FindProperty("m_Scenes");
            if (!MatchesGlobalSource(source,rows,false))
                throw new IOException("Unity 全局场景与序列化内存不一致，请核对 Build Settings 后重新预览。");
            bool pending=!MatchesGlobalSource(stored,rows,false);
            if (pending && !MatchesGlobalSource(stored,rows,true))
                throw new IOException("Build Settings 磁盘与内存的场景路径、顺序或 GUID 不一致，请核对后重新预览。");
            if (pending)
            {
                to.CopyFromSerializedProperty(source);
                to.ApplyModifiedPropertiesWithoutUndo();
            }
            if (EditorJsonUtility.ToJson(disk)!=EditorJsonUtility.ToJson(live))
                throw new IOException("Build Settings 存在场景清单之外未保存的设置，请先核对并保存。");
            return pending;
        }

        internal static string PreviewGlobalScenes(out string message)
        {
            var signature=GlobalSceneFingerprint();
            var rows=EditorBuildSettings.globalScenes;
            var live=LiveGlobalSettings();
            bool pending=GuidTicket.WithGlobalMirror(live,File.ReadAllBytes(GlobalFile),disk=>ReviewGlobalMirror(live,disk,rows));
            message=pending ? "全局场景启用状态尚未落盘，部署将按预览中的内存列表投影并同步到磁盘。" : "";
            EmberSceneMigrationJournal.RequireKnown(GlobalFile,signature,GlobalSceneFingerprint());
            return signature;
        }

        // ProjectSettings 使用内置 GUID，SaveAssetIfDirty 并不保证把该对象写入磁盘。
        // 只将 m_Scenes 复制到旧文件的非持久副本，禁止连同其他设置的脏稿一起保存。
        static void PersistGlobal(EditorBuildSettingsScene[] current,EditorBuildSettingsScene[] plan,byte[] before,EmberSceneMigrationJournal journal=null,byte[] required=null,Action beforeReplace=null)
        {
            EmberTemplateTransaction.ValidatePathLinks(GlobalFile);
            var live = LiveGlobalSettings();
            var expected = EditorJsonUtility.ToJson(live);
            var rows = EmberSceneModeService.Rows(plan);
            void CheckLive()
            {
                if (EditorJsonUtility.ToJson(live) != expected || EmberSceneModeService.Rows(EditorBuildSettings.globalScenes) != rows)
                    throw new IOException("同步期间全局场景或其他设置发生变化");
            }
            CheckLive();
            string temp = Path.Combine("Temp","EmberGlobalScenes-"+Guid.NewGuid().ToString("N")+".asset");
            EmberTemplateTransaction.ValidatePathLinks(temp);
            EditorBuildSettings Read(byte[] bytes)
            {
                File.WriteAllBytes(temp,bytes);
                var objects = UnityEditorInternal.InternalEditorUtility.LoadSerializedFileAndForget(temp);
                if (objects.Length != 1 || !(objects[0] is EditorBuildSettings copy) || EditorUtility.IsPersistent(copy) || copy==live)
                    throw new IOException("无法验证全局场景设置原件");
                return copy;
            }
            EditorBuildSettings disk = null;
            bool handedOff = false;
            void Cleanup()
            {
                try { if (disk) UnityEngine.Object.DestroyImmediate(disk); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            try
            {
                disk = Read(before);
                if (!File.ReadAllBytes(GlobalFile).SequenceEqual(before)) throw new IOException("全局设置磁盘原件已变化");
                if (EditorJsonUtility.ToJson(disk)==expected) return;
                using (var from = new SerializedObject(live))
                using (var to = new SerializedObject(disk))
                {
                    var sceneList = to.FindProperty("m_Scenes");
                    bool Same(EditorBuildSettingsScene[] list) => MatchesGlobalSource(sceneList,list,false);
                    // 只接受已核对过的全量部署原件。事务仍逐字节保护磁盘，且校验内存投影。
                    if (!MatchesGlobalSource(sceneList,current,journal?.ReviewedGlobal==true) && !Same(plan) && (string.IsNullOrEmpty(Store.enrollmentBefore) ||
                        !Same(EmberSceneModeService.RestoreOrigins(Store.origins))))
                        throw new IOException("磁盘场景列表与已核对的来源不符");
                    to.CopyFromSerializedProperty(from.FindProperty("m_Scenes"));
                    to.ApplyModifiedPropertiesWithoutUndo();
                }
                if (EditorJsonUtility.ToJson(disk)!=expected) throw new IOException("存在清单之外未保存的设置，保留原件");
                File.Delete(temp);
                UnityEditorInternal.InternalEditorUtility.SaveToSerializedFileAndForget(new UnityEngine.Object[]{disk},temp,true);
                var projected = File.ReadAllBytes(temp);
                void Verify(byte[] bytes)
                {
                    var read = Read(bytes);
                    try
                    {
                        if (EditorJsonUtility.ToJson(read)!=expected) throw new IOException("全局场景持久化回读不一致");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(read); }
                }
                Verify(projected);
                CheckLive();
                if (required!=null && !projected.SequenceEqual(required)) throw new IOException("全局序列化结果不等于原票后像");
                beforeReplace?.Invoke();
                journal?.PrepareGlobal(temp);
                handedOff = true;
                ReplaceGlobal(GlobalFile,temp,before,projected,bytes => { Verify(bytes); CheckLive(); },Cleanup);
            }
            finally { if (!handedOff) Cleanup(); }
        }

        // 回读会重建临时文件。清理也在回滚边界内，避免外层只回退登记与内存。
        static void ReplaceGlobal(string path,string temp,byte[] before,byte[] projected,Action<byte[]> verify,Action cleanup)
        {
            bool replaced = false;
            try
            {
                try
                {
                    if (!File.ReadAllBytes(path).SequenceEqual(before)) throw new IOException("全局设置预览已失效");
                    File.Replace(temp,path,null);
                    replaced = true;
                    verify(File.ReadAllBytes(path));
                }
                finally { cleanup(); }
            }
            catch
            {
                if (replaced && File.ReadAllBytes(path).SequenceEqual(projected))
                    RestoreGuidFile(path,Convert.ToBase64String(projected),Convert.ToBase64String(before));
                throw;
            }
        }

        internal static EditorBuildSettingsScene[] UnloadRows(EditorBuildSettingsScene[] rows,
            IReadOnlyList<EmberBuildSceneDeclarations.Origin> origins, string enrollmentBefore, string current)
        {
            var retained = rows.Where(s => !EmberSceneMigration.ManagedScene(s.path)).ToList();
            if (string.IsNullOrEmpty(enrollmentBefore))
            {
                if (origins.Count != 0) throw new IOException("缺少原始登记，保留 " + RegistryFile);
                return retained.ToArray();
            }
            var prior = Ember.Basic.LitJson.JsonMapper.ToObject(enrollmentBefore);
            var now = Ember.Basic.LitJson.JsonMapper.ToObject(current);
            foreach (var field in new[] { "modeProject", "modeStartup", "modeConfig", "modeTemplate",
                "enrollmentBefore", "enrollmentRows", "origins" })
            {
                if (!prior.ContainsKey(field) || !now.ContainsKey(field) ||
                    (field == "origins" ? !prior[field].IsArray || prior[field].Count != 0 :
                        !prior[field].IsString || prior[field].ToString() != ""))
                    throw new IOException("原始登记仍含受管状态，保留 " + RegistryFile + " / " + field);
                now[field] = prior[field];
            }
            if (now.ToJson() != prior.ToJson())
                throw new IOException("接入后自定义登记已变化，请核对 " + RegistryFile);
            var historical = EmberSceneModeService.RestoreOrigins(origins);
            if (historical.Select(s => s.guid).Distinct().Count() != historical.Length)
                throw new IOException("原场景 GUID 重复，保留 " + RegistryFile);
            var shared = historical.Where(s => !EmberSceneMigration.ManagedScene(s.path)).ToArray();
            var originalIds = shared.Select(s => s.guid).ToHashSet();
            if (retained.Any(s => !originalIds.Contains(s.guid)))
                throw new IOException("当前构建清单有新增公共场景，需确认位置 " + GlobalFile);
            return shared;
        }

        internal static string EditingLoadFingerprint() => EmberSceneModeService.Pack(
            GlobalSceneFingerprint(), EmberSceneMigrationJournal.Digest(RegistryFile),
            JsonUtility.ToJson(Store), EmberSceneModeService.Context(), EmberSceneMigrationJournal.Ticket,
            EditorPrefs.GetString(GuidRepairKey, ""));

        internal static Action PlanEditingLoad(string source, TemplateInfo target,
            List<EmberOperationDifference> changes = null)
        {
            var previous = EmberProjectSetup.GetEditingTemplate()?.templateId;
            if (previous == target.id) return null;
            if (string.IsNullOrEmpty(Store.modeTemplate))
            {
                if (!string.IsNullOrEmpty(Store.modeProject + Store.modeStartup + Store.modeConfig + Store.enrollmentBefore) ||
                    EditorBuildSettings.globalScenes.Any(row => EmberSceneMigration.ManagedScene(row.path)))
                    throw new IOException("无法确认旧模板场景归属，请先核对场景登记及构建清单。");
                return null;
            }
            if (string.IsNullOrEmpty(previous) || string.IsNullOrEmpty(Store.enrollmentBefore) ||
                !string.IsNullOrEmpty(EmberSceneMigrationJournal.Ticket) || Store.entries.Count != 0 ||
                RequiresBootstrap)
                throw new IOException("请先核对旧模板的编辑接入、自定义场景和迁移票据。");

            var fingerprint = EditingLoadFingerprint();
            var shared = CheckUnload(previous);
            PreviewGlobalScenes(out _);
            var migration = EmberSceneMigration.Involved(source, target)
                ? EmberSceneMigration.EditingTarget(source, target.id) : null;
            var rows = migration?.EditingRows(shared) ?? shared;
            var config = migration == null ? null : EmberProjectSetup.ReadAssetGuid(Path.Combine(source, migration.config) + ".meta");
            changes?.Add(new EmberOperationDifference { path = RegistryFile, kind = "load_scene_registration" });
            changes?.Add(new EmberOperationDifference { path = GlobalFile, kind = "load_build_scenes" });

            // 文件事务最终校验阶段仍未刷新 AssetDatabase。使用预览时冻结的目标 GUID。
            return () =>
            {
                if (fingerprint != EditingLoadFingerprint()) throw new IOException("场景登记或清单在加载期间变化。");
                var journal = EmberSceneMigrationJournal.Capture(Array.Empty<TemplateTransactionTarget>(), fullDeployment: true);
                journal.VerifyBefore();
                try
                {
                    Commit(EditorBuildSettings.globalScenes, rows, () =>
                    {
                        if (migration == null)
                        {
                            ClearEnrollment();
                            return;
                        }
                        migration.RegisterTarget(Store, config, rows[0].guid.ToString(), false);
                        Store.origins = EmberSceneModeService.CaptureOrigins(shared);
                        Store.enrollmentRows = EmberSceneModeService.Enrollment(rows);
                    }, true, journal);
                }
                catch
                {
                    journal.RestoreSettings();
                    throw;
                }
            };
        }

        internal static EditorBuildSettingsScene[] CheckUnload(string id)
        {
            var rows = EditorBuildSettings.globalScenes;
            var mode = EmberSceneModeService.Resolve();
            mode.Check();
            if (mode.State != SceneModeState.Ready || Store.modeTemplate != id ||
                EditorUtility.IsDirty(mode.Proof.Config) || EditorUtility.IsDirty(Store) ||
                Store.entries.Any(e => EmberSceneMigration.ManagedScene(e.lastPath)) ||
                EmberSceneMigration.ManagedScene(Store.lastPath) || ActiveGuidTicket() != null ||
                !string.IsNullOrEmpty(Store.enrollmentBefore) && !EmberSceneModeService.MatchesEnrollment(Store.enrollmentRows, rows))
                throw new IOException("场景登记与模板不一致或有自定义登记，请核对 " + RegistryFile);
            var known = mode.Proof.Entries.Select(e => e.Guid).ToHashSet();
            foreach (var row in rows)
            {
                string guid = row.guid.ToString();
                if (EmberSceneMigration.ManagedScene(row.path) != known.Contains(guid) ||
                    AssetDatabase.GUIDToAssetPath(guid) != row.path)
                    throw new IOException("无法确认场景归属 " + row.path);
            }
            return UnloadRows(rows, Store.origins, Store.enrollmentBefore, JsonUtility.ToJson(Store));
        }

        internal static void Unload(string id, EmberSceneMigrationJournal journal)
        {
            var retained = CheckUnload(id);
            var rows = EditorBuildSettings.globalScenes;
            Commit(rows, retained, ClearEnrollment, true, journal);
        }

        private static void ClearEnrollment()
        {
            Store.modeProject = Store.modeStartup = Store.modeConfig = Store.modeTemplate = "";
            Store.enrollmentBefore = Store.enrollmentRows = "";
            Store.origins.Clear();
        }

        private static void Commit(EditorBuildSettingsScene[] current, EditorBuildSettingsScene[] plan, Action change,bool persistGlobal=false,EmberSceneMigrationJournal journal=null,Action beforeChange=null)
        {
            var original = JsonUtility.ToJson(Store);
            var diskBefore = persistGlobal ? File.ReadAllBytes(GlobalFile) : null;
            if (journal!=null)
            {
                journal.VerifyProgress();
                beforeChange?.Invoke();
                change();
                journal.RegistryChanged();
                journal.PersistRegistry();
                journal.SetRows(plan);
                PersistGlobal(current,plan,diskBefore,journal);
                journal.VerifyProgress();
                return;
            }
            bool changed = !current.Select(s => (s.guid, s.enabled)).SequenceEqual(plan.Select(s => (s.guid, s.enabled)));
            beforeChange?.Invoke();
            try
            {
                change();
                if (changed) EditorBuildSettings.globalScenes = plan;
                if (original != JsonUtility.ToJson(Store)) Store.Persist();
                if (persistGlobal) PersistGlobal(current,plan,diskBefore);
            }
            catch
            {
                JsonUtility.FromJsonOverwrite(original, Store);
                if (changed) EditorBuildSettings.globalScenes = current;
                Store.Persist();
                throw;
            }
        }

        /// <summary>当前构建配置的实际场景来源；独立配置优先于全局列表。</summary>
        public static EditorBuildSettingsScene[] GetEffectiveScenes()
        {
            var profile = UnityEditor.Build.Profile.BuildProfile.GetActiveBuildProfile();
            return profile != null && profile.overrideGlobalScenes ? profile.scenes : EditorBuildSettings.globalScenes;
        }

        public static string[] ValidateEffectiveScenes(string bootstrap)
        {
            var errors = new List<string>();
            var scenes = GetEffectiveScenes();
            var enabled = scenes.Where(s => s.enabled).ToArray();
            try { ValidateActualScenes(enabled.Select(s => s.path).ToArray()); }
            catch (Exception error) { errors.Add(error.Message); }
            foreach (var scene in scenes)
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path) == null) errors.Add("场景引用已失效（保留供修复）：" + scene.path);
            foreach (var entry in EmberBuildSceneDeclarations.instance.entries)
                if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(entry.guid))) errors.Add("登记场景失效：" + entry.owner + " / " + entry.lastPath);
            return errors.ToArray();
        }
        #endregion
    }
}
