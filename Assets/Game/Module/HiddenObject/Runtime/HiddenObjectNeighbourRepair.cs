using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>有界矩形内到圆外的最近点；避免径向推出后被边界夹回原邻域。</summary>
    internal static class HiddenObjectNeighbourRepair
    {
        internal static bool TryExit(Rect domain,Vector2 center,float radius,Vector2 origin,out Vector2 result)
        {
            float best=float.PositiveInfinity,r2=radius*radius;Vector2 selected=default;
            void Consider(Vector2 point)
            {
                if(point.x<domain.xMin||point.x>domain.xMax||point.y<domain.yMin||point.y>domain.yMax||(point-center).sqrMagnitude<r2-1e-5f)return;
                float distance=(point-origin).sqrMagnitude;
                if(distance<best){best=distance;selected=point;}
            }
            var direction=origin-center;if(direction.sqrMagnitude<1e-12f)direction=Vector2.right;
            Consider(center+direction.normalized*radius);
            foreach(float x in new[]{domain.xMin,domain.xMax})
            {
                float remaining=r2-(x-center.x)*(x-center.x);
                if(remaining>=0){float y=Mathf.Sqrt(remaining);Consider(new Vector2(x,center.y-y));Consider(new Vector2(x,center.y+y));}
                Consider(new Vector2(x,domain.yMin));Consider(new Vector2(x,domain.yMax));
            }
            foreach(float y in new[]{domain.yMin,domain.yMax})
            {
                float remaining=r2-(y-center.y)*(y-center.y);
                if(remaining>=0){float x=Mathf.Sqrt(remaining);Consider(new Vector2(center.x-x,y));Consider(new Vector2(center.x+x,y));}
            }
            result=selected;return !float.IsPositiveInfinity(best);
        }
    }
}
