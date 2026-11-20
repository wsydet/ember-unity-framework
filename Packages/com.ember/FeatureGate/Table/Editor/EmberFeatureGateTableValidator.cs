using System.Collections.Generic;
using Ember.Table;

namespace Ember.FeatureGate.Table.Editor
{
    /// <summary>项目 Editor 使用无运行数据的条件工厂校验功能表；不创建 Module 或业务源。</summary>
    public static class EmberFeatureGateTableValidator
    {
        public static bool Validate(EmberTableDatabase database, IEnumerable<EmberObservedConditionDefinition> conditions,
            out IReadOnlyList<EmberFeatureDiagnostic> diagnostics) => EmberFeatureTableAdapter.TryBuild(database, conditions, out _, out diagnostics);
    }
}
