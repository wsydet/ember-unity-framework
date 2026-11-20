using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core;
using Ember.FeatureGate.Integration;
using Ember.FeatureGate.Table;
using Ember.Table.Editor;
using UnityEditor;

namespace Ember.FeatureGate.Editor
{
    public sealed class EmberFeatureGateIntegrationInfo
    {
        public Type Type { get; }
        public bool Enabled { get; }
        public int Phase { get; }
        internal EmberFeatureGateIntegrationInfo(Type type, EmberModuleAttribute module)
        { Type = type; Enabled = module != null && module.Enabled; Phase = module?.Phase ?? -1; }
    }
    public sealed class EmberFeatureGateProjectReport
    {
        public string Capability => "ui-feature-bind-v1";
        public IReadOnlyList<EmberFeatureGateIntegrationInfo> Integrations { get; }
        public IReadOnlyList<string> PresentTables { get; }
        public IReadOnlyList<string> MissingTables { get; }
        internal EmberFeatureGateProjectReport(EmberFeatureGateIntegrationInfo[] integrations, string[] tables)
        {
            Integrations = Array.AsReadOnly(integrations); PresentTables = Array.AsReadOnly(tables);
            MissingTables = Array.AsReadOnly(new[] { EmberFeatureTableAdapter.FEATURES, EmberFeatureTableAdapter.NODES,
                EmberFeatureTableAdapter.EDGES, EmberFeatureTableAdapter.PARAMETERS }.Except(tables).ToArray());
        }
    }
    public static class EmberFeatureGateSetup
    {
        /// <summary>只读检查，不访问 Instance、不注册服务，也不修改 Module 启用状态。</summary>
        public static EmberFeatureGateProjectReport InspectProject()
        {
            var integrations = TypeCache.GetTypesWithAttribute<EmberFeatureGateIntegrationAttribute>()
                .Where(t => !t.IsAbstract).Select(t => new EmberFeatureGateIntegrationInfo(t,
                    (EmberModuleAttribute)Attribute.GetCustomAttribute(t, typeof(EmberModuleAttribute), false))).ToArray();
            var tables = EmberTablePipeline.FindAllDefinitions().Select(d => d.TableId).Where(id =>
                id == EmberFeatureTableAdapter.FEATURES || id == EmberFeatureTableAdapter.NODES || id == EmberFeatureTableAdapter.EDGES || id == EmberFeatureTableAdapter.PARAMETERS).ToArray();
            return new(integrations, tables);
        }
    }
}
