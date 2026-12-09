// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Ember.Resource.Editor
{
    [Serializable]
    public sealed class EmberArtRulesMigrationPlan
    {
        public string legacyRoot;
        public string rootGuid;
        public string fingerprint;
        public bool noChange;
        public string error;
    }

    public static class EmberArtRulesMigration
    {
        #region 外部方法
        public static EmberArtRulesMigrationPlan Preview(string currentLegacyRoot)
        {
            var snapshot = EmberArtRules.ReadSnapshot(currentLegacyRoot);
            return new EmberArtRulesMigrationPlan { legacyRoot = snapshot.outputRoot, rootGuid = AssetDatabase.AssetPathToGUID(snapshot.outputRoot),
                fingerprint = snapshot.fingerprint, noChange = !snapshot.legacy,
                error = snapshot.IsComplete ? "" : string.Join("; ", snapshot.issues.ConvertAll(i => i.code + ":" + i.path)) };
        }

        public static string Apply(EmberArtRulesMigrationPlan plan)
        {
            if (plan == null || !string.IsNullOrEmpty(plan.error)) throw new InvalidOperationException("RULES_MIGRATION_BLOCKED");
            if (JsonUtility.ToJson(Preview(plan.legacyRoot)) != JsonUtility.ToJson(plan)) throw new InvalidOperationException("PLAN_STALE");
            if (plan.noChange) return "no_change";
            if (!AssetDatabase.IsValidFolder(Path.GetDirectoryName(EmberArtRules.CONFIG_PATH).Replace('\\', '/'))) throw new InvalidOperationException("CONFIG_PARENT_MISSING");
            var config = ScriptableObject.CreateInstance<EmberArtResourceRules>();
            config.outputRoot = new EmberArtFolder { path = plan.legacyRoot, guid = plan.rootGuid };
            config.scanRoots.Add(new EmberArtFolder { path = plan.legacyRoot, guid = plan.rootGuid });
            AssetDatabase.CreateAsset(config, EmberArtRules.CONFIG_PATH);
            return "created";
        }
        #endregion
    }
}
