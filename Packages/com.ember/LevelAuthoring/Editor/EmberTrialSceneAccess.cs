using System;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor
{
    /// <summary>可选接线。由项目已登记的适配器从源资产重建，禁止从请求、草稿或白盒显示推导授权。</summary>
    public interface IEmberTrialSceneSource
    {
        EmberTrialScenePlan ReadTrialScenes(EmberLevelDescriptor level);
    }

    [Serializable]
    public sealed class EmberTrialScenePlan
    {
        [Serializable]
        public struct Content
        {
            public string id, path, guid;
            public bool authoringOnly;
        }

        public string hostId, hostPath, sourceRevision;
        public Content[] contents;
    }

    /// <summary>由制作会话所有者在保存后、Play 消费前和重试前调用。旧适配器沿用完整重开。</summary>
    public static class EmberTrialSceneAccess
    {
        #region 外部方法
        /// <param name="authorize">由独立项目制作策略复核来源、成员、制作许可和本次隔离存储，未提供则拒绝。</param>
        /// <param name="graphRevision">从图启动时传本轮重新读取的图版本，其他入口传空字符串。</param>
        public static string Capture(EmberLevelTrialRequest request, string graphRevision,
            Func<EmberLevelTrialRequest, EmberTrialScenePlan, bool> authorize) => Capture(request,graphRevision,authorize,null);

        internal static string Capture(EmberLevelTrialRequest request, string graphRevision,
            Func<EmberLevelTrialRequest, EmberTrialScenePlan, bool> authorize, Editing.EmberMakingSession owner)
        {
            using var timing=Editing.EmberWorkspaceTiming.Measure("Scene.Capture",request?.requestId);
            EmberExtensionProject.Require(EmberExtensionProject.LevelTrial);
            if (string.IsNullOrWhiteSpace(request?.requestId) || string.IsNullOrWhiteSpace(request.levelId) ||
                string.IsNullOrWhiteSpace(request.configurationGuid) || string.IsNullOrWhiteSpace(request.sceneGuid) ||
                graphRevision == null || authorize == null ||
                (EditorSettings.enterPlayModeOptionsEnabled &&
                    (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) != 0 &&
                    owner?.Owns(request)!=true))
                throw new InvalidOperationException("制作请求、授权或域重载条件不完整。");
            if (EditorApplication.isPlaying && (!EmberLevelTrialSession.Active ||
                JsonUtility.ToJson(EmberLevelTrialSession.Request) != JsonUtility.ToJson(request)))
                throw new InvalidOperationException("当前 Play 不属于此制作请求。");
            var adapter = EmberLevelAdapters.Get(request.adapterId);
            if (adapter is not IEmberTrialSceneSource source)
                throw new InvalidOperationException("制作场景来源未接入或已关闭。");
            EmberLevelDescriptor level;
            using (Editing.EmberWorkspaceTiming.Measure("Scene.Discover"))
                level = adapter.Discover().Single(l => l.id == request.levelId && l.adapterId == request.adapterId);
            var path = AssetDatabase.GUIDToAssetPath(request.configurationGuid);
            if (!level.configuration || level.sceneGuid != request.sceneGuid || string.IsNullOrEmpty(path) ||
                AssetDatabase.GetAssetPath(level.configuration) != path ||
                AssetDatabase.GetAssetDependencyHash(path).ToString() != request.configurationHash)
                throw new InvalidOperationException("制作配置或宿主已换绑。");
            EmberTrialScenePlan plan;
            using (Editing.EmberWorkspaceTiming.Measure("Scene.Read")) plan = source.ReadTrialScenes(level);
            if (plan?.contents == null || string.IsNullOrWhiteSpace(plan.sourceRevision) ||
                plan.contents.Any(c => c.authoringOnly != string.IsNullOrEmpty(c.id)))
                throw new InvalidOperationException("制作清单缺失或内容用途不明确。");
            string frozen = JsonUtility.ToJson(plan);
            string input = JsonUtility.ToJson(request);
            using (Editing.EmberWorkspaceTiming.Measure("Scene.Authorize"))
            if (!authorize(JsonUtility.FromJson<EmberLevelTrialRequest>(input), JsonUtility.FromJson<EmberTrialScenePlan>(frozen)) ||
                !ReferenceEquals(adapter, EmberLevelAdapters.Get(request.adapterId)))
                throw new InvalidOperationException("制作许可失效。");
            var signature = EmberSceneModeService.TrialSceneSignature(plan.hostId, plan.hostPath, request.sceneGuid,
                plan.contents.Select(c => (c.authoringOnly ? null : c.id, c.path, c.guid)).ToArray());
            return Hash128.Compute(JsonUtility.ToJson(new Stamp
            {
                input = input, plan = frozen, graph = graphRevision, physical = signature,
                adapter = adapter.GetType().AssemblyQualifiedName, context = EmberSceneModeService.Context()
            })).ToString();
        }
        #endregion

        [Serializable]
        private sealed class Stamp
        {
            public string input, plan, graph, physical, adapter, context;
        }
    }
}
