using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Basic;

namespace Game.HiddenObject
{
    public sealed partial class HiddenObjectCatalog
    {
        #region 外部方法
        /// <summary>作者选择器与玩家规则共用。重名先显示组；组也重名时显示稳定排序序号，不要求读内部ID。</summary>
        [HasGC] public IReadOnlyDictionary<string,string> GetPropertyLabels()
        {
            var definitions=ResolvePropertyDefinitions();var groups=GetPropertyGroupLabels();
            var repeated=definitions.GroupBy(p=>p.DisplayName,StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.Ordinal);
            return Disambiguate(definitions.Select(p=>(p.Id,label:repeated.Contains(p.DisplayName)?p.DisplayName+" · "+(groups.TryGetValue(p.GroupId,out var group)?group:"未分组"):p.DisplayName)),"属性");
        }
        [HasGC] public IReadOnlyDictionary<string,string> GetPropertyGroupLabels()
            =>Disambiguate(ResolvePropertyGroups().Select(g=>(g.Id,label:g.DisplayName)),"分组");
        #endregion
        #region 内部方法
        private static IReadOnlyDictionary<string,string> Disambiguate(IEnumerable<(string Id,string label)> source,string noun)
        {
            var rows=source.OrderBy(v=>v.Id,StringComparer.Ordinal).ToArray();bool repeated=rows.Select(v=>v.label).Distinct(StringComparer.Ordinal).Count()!=rows.Length;
            // Prefix every row if a collision remains. Unique numeric prefixes cannot be
            // forged by arbitrary names/IDs, and are frozen with the complete catalog.
            return new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(rows.Select((v,i)=>(v.Id,label:repeated?noun+" "+(i+1)+"："+v.label:v.label)).ToDictionary(v=>v.Id,v=>v.label,StringComparer.Ordinal));
        }
        #endregion
    }
}
