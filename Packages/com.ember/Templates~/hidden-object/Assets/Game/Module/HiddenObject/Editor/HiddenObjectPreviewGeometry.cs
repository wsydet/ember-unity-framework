using System.Collections.Generic;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    /// <summary>Sprite和点击多边形共用实例的原点、缩放和旋转；GUI的Y轴向下。</summary>
    internal static class HiddenObjectPreviewGeometry
    {
        #region 内部参数
        private const float EDGE_EPSILON = .000001f;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        [NoGC]
        internal static Vector2 ToWorld(Vector2 local, Vector2 position, float rotation, float size)
            => position + (Vector2)(Quaternion.Euler(0, 0, rotation) * (Vector3)(local * size));

        [NoGC]
        internal static Vector2 ToCanvas(Vector2 world, Vector2 regionCenter, Vector2 offset, float scale)
            => offset + new Vector2(world.x - regionCenter.x, regionCenter.y - world.y) * scale;

        [NoGC]
        internal static Vector2 FromCanvas(Vector2 point, Vector2 regionCenter, Vector2 offset, float scale)
            => regionCenter + new Vector2(point.x - offset.x, offset.y - point.y) / scale;

        [NoGC]
        internal static Rect SpriteRect(Sprite sprite, Vector2 canvasPivot, float size, float scale)
        {
            var bounds = sprite.bounds; float factor = size * scale;
            return new Rect(canvasPivot.x + bounds.min.x * factor, canvasPivot.y - bounds.max.y * factor,
                bounds.size.x * factor, bounds.size.y * factor);
        }

        [NoGC]
        internal static bool Contains(IReadOnlyList<Vector2> outline, Vector2 world, Vector2 position, float rotation, float size)
        {
            if (outline == null || outline.Count < 3 || size <= 0 || !float.IsFinite(world.x) || !float.IsFinite(world.y)) return false;
            var local = (Vector2)(Quaternion.Euler(0, 0, -rotation) * (Vector3)(world - position)) / size;
            bool inside = false;
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                var a = outline[j]; var b = outline[i]; var edge = b - a; var delta = local - a;
                float cross = edge.x * delta.y - edge.y * delta.x;
                float dot = Vector2.Dot(delta, edge);
                if (Mathf.Abs(cross) <= EDGE_EPSILON * edge.magnitude && dot >= -EDGE_EPSILON && dot <= edge.sqrMagnitude + EDGE_EPSILON) return true;
                if ((a.y > local.y) != (b.y > local.y) && local.x < (b.x - a.x) * (local.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        [NoGC]
        internal static int Hit(HiddenObjectPlan plan, HiddenObjectSession session, Vector2 world,bool assist=false)
        {
            int selected = -1, extra=-1;
            for (int i = 0; i < plan.Spawns.Count; i++)
            {
                var spawn = plan.Spawns[i]; if (!session.IsAlive(spawn.InstanceId)) continue;
                var item = plan.Items[spawn.ItemIndex];
                if (spawn.InstanceId > selected && HiddenObjectGeometry.ContainsVisible(item, world, spawn.Position, spawn.Rotation, spawn.Scale)) selected = spawn.InstanceId;
                else if(assist&&selected<0&&item.HasAssist&&spawn.Scale>0&&
                    item.ClassifyLocal(HiddenObjectGeometry.Transform(world-spawn.Position,Vector2.zero,-spawn.Rotation,1/spawn.Scale))==HiddenObjectHitKind.Assist)
                    extra=Mathf.Max(extra,spawn.InstanceId);
            }
            return selected>=0?selected:extra;
        }
        #endregion
    }
}
