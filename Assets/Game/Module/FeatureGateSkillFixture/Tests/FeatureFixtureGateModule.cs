using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core;
using Ember.Core.Fsm;
using Ember.FeatureGate;
using Ember.FeatureGate.Integration;
using Ember.FeatureGate.Table;
using Ember.Table;
using UniRx;
using UnityEngine;

namespace Game.FeatureGateSkillFixture
{
    public static class FixtureFeatures
    {
        public static readonly EmberFeatureId PLAYER_INFO = new("UI_PLAYER_INFO");
    }

    /// <summary>技能接入生成的项目条件工厂；只依赖项目只读接口，无运行期单例读取。</summary>
    public static class FixtureFeatureConditions
    {
        public static EmberObservedConditionDefinition[] Create() => new[]
        {
            new EmberObservedConditionDefinition("building.level-at-least", "Building level", new[] {
                new EmberConditionParameterSpec("buildingId", "Building", EmberConditionValueKind.Text),
                new EmberConditionParameterSpec("minimum", "Minimum", EmberConditionValueKind.Number) }, args => {
                    string id = args[0].Text; float minimum = args[1].Number;
                    if (string.IsNullOrWhiteSpace(id) || minimum < 0 || minimum != Math.Floor(minimum)) throw new ArgumentException("Building ID and nonnegative integer minimum required.");
                    return new EmberObservedLeafPlan(new[] { new EmberConditionDependency("buildings", id, "level") }, context => {
                        if (!context.TryGet<IFixtureBuildingRead>("buildings", out var read, out var diagnostic)) return EmberConditionLeafState.FromDiagnostic(diagnostic);
                        if (!read.TryGetLevel(id, out int level)) return new(false, "EntityMissing", id);
                        return new(level >= minimum, "BuildingLevel", id + ": " + level + "/" + minimum, level, minimum);
                    });
                }),
            new EmberObservedConditionDefinition("quest.completed", "Quest completed", new[] {
                new EmberConditionParameterSpec("questId", "Quest", EmberConditionValueKind.Text) }, args => {
                    string id = args[0].Text; if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Quest ID required.");
                    return new EmberObservedLeafPlan(new[] { new EmberConditionDependency("quests", id, "completed") }, context => {
                        if (!context.TryGet<IFixtureQuestRead>("quests", out var read, out var diagnostic)) return EmberConditionLeafState.FromDiagnostic(diagnostic);
                        bool completed = read.IsCompleted(id); return new(completed, "QuestCompleted", id + ": " + completed, completed ? 1 : 0, 1);
                    });
                })
        };
    }

    [EmberFeatureGateIntegration]
    [EmberModule(PHASE, Enabled = true)]
    public sealed class FeatureFixtureGateModule : EmberFeatureGateModuleBase<FeatureFixtureGateModule>
    {
        public const int PHASE = 982071;
        public const string FIXTURES = "Assets/Game/Module/FeatureGateSkillFixture/Tests/Fixtures";
        public FixtureBuildingData Buildings { get; set; }
        public FixtureQuestData Quests { get; set; }
        private EmberTableEngine _tables;
        public int InitCount { get; private set; }
        public int FeatureCount { get; private set; }
        public EmberFeatureGate Gate => Host;
        public EmberTableDatabase Database => _tables?.Database;

        protected override EmberFeatureActivationResult ActivateFeatures(EmberFeatureGate host)
        {
            if (Buildings == null || Quests == null) throw new InvalidOperationException("Raw business read models must be supplied explicitly.");
            var catalogType = GetType().Assembly.GetType("Game.Table.Generated.GameTables", true);
            var catalog = (IEmberTableCatalog)catalogType.GetMethod("CreateCatalog").Invoke(null, null);
            var bytes = catalog.Entries.ToDictionary(e => e.TableId, e => File.ReadAllBytes(FIXTURES + "/Tables/" + e.TableId + ".bytes"), StringComparer.Ordinal);
            _tables = new EmberTableEngine(); var loaded = _tables.Load(catalog, bytes);
            if (!loaded.Succeeded) throw new InvalidOperationException(string.Join("\n", loaded.Diagnostics));
            var conditions = FixtureFeatureConditions.Create();
            if (!EmberFeatureTableAdapter.TryBuild(_tables.Database, conditions, out var features, out var diagnostics)) return new(diagnostics);
            FeatureCount = features.Count;
            var sources = new EmberConditionSourceRegistry();
            sources.Register(new EmberConditionSource<IFixtureBuildingRead>("buildings", Buildings, () => Buildings.Ready,
                Buildings.Changed.Select(id => new EmberConditionChange(new("buildings", id, "level"), string.IsNullOrEmpty(id) ? EmberConditionChangeKind.SourceInvalidated : EmberConditionChangeKind.KeyChanged))));
            sources.Register(new EmberConditionSource<IFixtureQuestRead>("quests", Quests, () => Quests.Ready,
                Quests.Changed.Select(id => new EmberConditionChange(new("quests", id, "completed"), string.IsNullOrEmpty(id) ? EmberConditionChangeKind.SourceInvalidated : EmberConditionChangeKind.KeyChanged))));
            InitCount++; return host.Activate(features, conditions, sources);
        }
        protected override void ReleaseFeatureSources() { _tables?.Dispose(); _tables = null; }
    }
}
