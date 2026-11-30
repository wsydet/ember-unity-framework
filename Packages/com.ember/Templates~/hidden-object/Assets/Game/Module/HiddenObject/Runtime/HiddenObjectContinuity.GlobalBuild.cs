using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed partial class HiddenObjectContinuity
    {
        [Serializable] internal sealed class NativeCacheUse {public int item,polygons;public string resource;public long before,after,pixelQueries;}
        [Serializable] internal sealed class ProjectionBound {public int instance,proposal,polygons;public long cells,vertices,upper;}
        internal sealed class FullCostBound {internal long total,projection,windows;}
        internal readonly List<NativeCacheUse> NativeCacheUses=new();
        internal readonly List<ProjectionBound> ProjectionBounds=new();
        #region 内部方法
        private void NativeCost(long count,string phase)
        {if(_layoutLedger!=null)_layoutLedger.Visit(count,phase);}
        #endregion
        #region 外部方法
        internal IEnumerable<bool> PrepareFrozenNative(IEnumerable<int> itemIndices)
        {
            foreach(int index in itemIndices){long before=Work,pixels=_nativePixels;foreach(var step in BuildNative(index))yield return step;NativeCacheUses.Add(new NativeCacheUse{item=index,resource=_plan.Items[index].ResourceSignature,before=before,after=Work,pixelQueries=_nativePixels-pixels,polygons=_native[index].Count});}
            _nativeSealed=true;
        }
        internal IReadOnlyList<Vector2[]> FrozenNative(int index)=>_native[index];
        internal float NativeAreaProxy(int index)=>_nativeAreaProxy[index];
        internal int FineColumns=>_columns;
        internal int FineRows=>_rows;
        internal Vector2 FineCell=>new(_dx,_dy);
        internal IEnumerable<bool> CertifyFullMeasure(HiddenObjectSpawn[] frozen,HiddenObjectOrientationChoice[][] proposals,Action<FullCostBound> complete,bool captureBounds=true)
        {
            long projection=0,windows=0;int atoms=0;
            for(int id=0;id<frozen.Length;id++)
            {
                long maximum=0;
                for(int k=0;k<proposals[id].Length;k++)
                {
                    var choice=proposals[id][k];long sum=0,cellsSum=0,vertexSum=0;var matrix=HiddenObjectMotionEnvelope.Base(Vector2.zero,choice.Rotation,frozen[id].Scale);
                    var key=(frozen[id].ItemIndex,frozen[id].Scale,choice.Rotation,_dx,_dy);NativeCost(2,"certificate/cache-lookup");
                    if(_projectionCostCache.TryGetValue(key,out var known))
                    {NativeCost(8,"certificate/cache-record");if(captureBounds)ProjectionBounds.Add(new ProjectionBound{instance=id,proposal=k,polygons=known.polygons,cells=known.cells,vertices=known.vertices,upper=known.upper});maximum=Math.Max(maximum,known.upper);yield return false;continue;}
                    foreach(var polygon in _native[frozen[id].ItemIndex])
                    {
                        Vector2 min=new(float.MaxValue,float.MaxValue),max=new(float.MinValue,float.MinValue);
                        foreach(var point in polygon){var p=(Vector2)matrix.MultiplyPoint3x4(point);min=Vector2.Min(min,p);max=Vector2.Max(max,p);NativeCost(1,"certificate/run-vertex");}
                        long cells=(long)(Mathf.CeilToInt((max.x-min.x)/_dx)+2)*(Mathf.CeilToInt((max.y-min.y)/_dy)+2);
                        // One SAT cell processing, TrackChanged and occupancy write. Transform/run visits separate.
                        sum+=3*cells+polygon.Length+1;cellsSum+=cells;vertexSum+=polygon.Length;if((++atoms&63)==0)yield return false;
                    }
                    if(captureBounds)ProjectionBounds.Add(new ProjectionBound{instance=id,proposal=k,polygons=_native[frozen[id].ItemIndex].Count,cells=cellsSum,vertices=vertexSum,upper=sum});
                    NativeCost(8,"certificate/cache-store");_projectionCostCache.Add(key,new ProjectionBound{polygons=_native[frozen[id].ItemIndex].Count,cells=cellsSum,vertices=vertexSum,upper=sum});
                    maximum=Math.Max(maximum,sum);
                }
                projection+=maximum;
            }
            foreach(var view in WindowViews(_plan.ScrollFrame,_plan.LevelId))
            {
                int x0=Mathf.Clamp(Mathf.FloorToInt((view.xMin-_region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((view.xMax-_region.xMin)/_dx)-1,0,_columns-1);
                int y0=Mathf.Clamp(Mathf.FloorToInt((view.yMin-_region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((view.yMax-_region.yMin)/_dy)-1,0,_rows-1);
                long w=x1-x0+1,h=y1-y0+1;
                // Heights read/update + at most w pops + w+1 pushes on each row, full heights clear, summary.
                windows+=3*w*h+h+_columns+5;NativeCost(1,"certificate/window");
            }
            long cellsTotal=(long)_columns*_rows,prefix=(long)(_columns+1)*(_rows+1);
            // Measurement allocation: counts/stamps/prefix/instanceCells; prefix clear/build; histogram arrays.
            complete(new FullCostBound{total=2+projection+windows+3*cellsTotal+2*prefix+19L*frozen.Length+2L*_instanceCells.Length+2L*_columns+1,projection=projection,windows=windows});
        }
        #endregion
    }
}
