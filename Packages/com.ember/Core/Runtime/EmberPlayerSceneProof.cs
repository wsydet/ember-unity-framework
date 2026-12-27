using System;
using System.Linq;
using UnityEngine;

namespace Ember.Core
{
    [Serializable]
    public sealed class EmberPlayerSceneProof : IEmberSceneProofSource
    {
        [Serializable] public struct Row { public string key, guid, path; }
        public Row[] rows;
        public string[] paths;
        public EmberLegacyGameplay[] legacyGameplay;
        public string project, guid, signature, build, legacyBusinessId;
        public EmberSceneMode mode;
        public EmberSettingsPresentation example, production;
        public GameLauncher launcher;
        public EmberSceneModeConfig config;
        [NonSerialized] bool consumed;

#if UNITY_EDITOR
        public static string Encode(GameLauncher target, EmberSceneProof proof, string[] paths)
        {
            return JsonUtility.ToJson(new EmberPlayerSceneProof
            {
                rows = proof.Entries.Select(e=>new Row { key=e.Key, guid=e.Guid, path=e.Path }).ToArray(),
                legacyGameplay = proof.LegacyGameplay,
                paths = paths, project = proof.ProjectId, legacyBusinessId = proof.LegacyBusinessId, guid = proof.ConfigGuid, signature = proof.Fingerprint,
                build = Guid.NewGuid().ToString("N"), mode = proof.Mode, example = proof.Example, production = proof.Production
            });
        }
#endif

        public EmberSceneProof Verify(GameLauncher target, EmberSceneModeConfig asset)
        {
            if (consumed || !target || target != launcher || asset != config || target.gameObject.scene.path != paths[0])
                throw new InvalidOperationException("构建证明重复或错绑");
            consumed = true;
            return new EmberSceneProof
            {
                Entries = rows.Select(e=>(e.key,e.guid,e.path)).ToArray(), BuildPaths = paths,
                LegacyGameplay = legacyGameplay,
                ProjectId = project, LegacyBusinessId = legacyBusinessId, ConfigGuid = guid, Schema = 1, Fingerprint = signature, Token = build,
                Mode = mode, Example = example, Production = production, Config = config, Launcher = launcher
            };
        }
    }
}
