using System;
using System.Linq;
using Ember.LevelAuthoring.Editor.Editing;

namespace Ember.LevelAuthoring.Editor
{
    internal sealed partial class EmberWorkbenchSession
    {
        internal static void ChangeLayer(EmberRoomCanvas c,EmberLayerAction action,string id,bool enabled,string[] custom)
        {
            var scope=c.Scope;
            var layers=c.Edit.Snapshot().layers;
            var protection=c.Objects.Protection();
            Layer Find(string key) => layers.SingleOrDefault(x=>x.id==key)
                ?? throw new InvalidOperationException("图层不存在 "+key);
            void Writable(string key)
            {
                var reason=EmberObjectPanels.LayerBlock(Find(key),scope,protection);
                if (reason!=null) throw new InvalidOperationException(reason);
            }
            string[] Set(string[] values,bool on) => on?values.Append(id).Distinct().ToArray():
                values.Where(x=>x!=id).ToArray();
            if (action is not (EmberLayerAction.All or EmberLayerAction.Custom or EmberLayerAction.Linked)) Find(id);
            switch (action)
            {
                case EmberLayerAction.Linked:
                    if (enabled && (scope.mode==SelectionMode.Single || c.Mode==EmberCanvasMode.Gameplay))
                        throw new InvalidOperationException("单层或仅玩法模式不能联动");
                    scope.linked=enabled;
                    break;
                case EmberLayerAction.Activate: Writable(id); scope.active=id; break;
                case EmberLayerAction.Visible: scope.hidden=Set(scope.hidden,!enabled); break;
                case EmberLayerAction.Dim: scope.dimmed=Set(scope.dimmed,enabled); break;
                case EmberLayerAction.Solo:
                    if (enabled) scope.solo=id;
                    else if (scope.solo==id) scope.solo="";
                    break;
                case EmberLayerAction.Lock:
                    if (!enabled && (protection.layers.Contains(id) || !string.IsNullOrEmpty(protection.reason) ||
                        !string.IsNullOrEmpty(scope.reason) || !string.IsNullOrEmpty(Find(id).readOnlyReason)))
                        throw new InvalidOperationException("不能解除来源保护");
                    scope.layers=Set(scope.layers,enabled);
                    break;
                case EmberLayerAction.All: scope.mode=SelectionMode.All; break;
                case EmberLayerAction.Single: Writable(id); scope.active=id; scope.mode=SelectionMode.Single; break;
                case EmberLayerAction.Custom:
                    if (custom==null || custom.Length==0) throw new InvalidOperationException("请选择编辑范围");
                    foreach (var key in custom) Writable(key);
                    scope.selectedLayers=custom.Distinct().ToArray();
                    scope.mode=SelectionMode.Custom;
                    if (!scope.selectedLayers.Contains(scope.active)) scope.active=custom[0];
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(action));
            }
            c.SetScope(scope);
        }
    }
}
