using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject
{
    internal sealed class HiddenObjectGuideRefinement
    {
        internal int epoch,columns,rows;internal Rect roi;
        internal float[] gains;internal int[] alphaHits;internal long visits,upperBound;
    }
    internal sealed partial class HiddenObjectPlacementGuide
    {
        private const long REFINEMENT_CAP=2600000,POST_GUIDE_RESERVE=20000000;
        private int _epoch;private bool _valid,_refining;
        internal Rect ThickRect {get;private set;}
        internal long RefinementWork {get;private set;}
        internal int RefinementAttempts {get;private set;}
        internal int RefinementCompleted {get;private set;}
        internal int RefinementBudgetSkips {get;private set;}
        internal int PartialScores {get;private set;}
        internal string RefinementReason {get;private set;}
        internal int Epoch=>_epoch;
        internal bool RefinementRunning=>_refining;
        private float MinimumThickSide
        {
            get
            {
                float width=Mathf.Min(_plan.Region.width,_plan.Viewport.VisibleWorldWidth),height=Mathf.Min(_plan.Region.height,_plan.Viewport.VisibleWorldHeight);
                float cross=_plan.ScrollMode==HiddenObjectScrollMode.Horizontal?height:_plan.ScrollMode==HiddenObjectScrollMode.Vertical?width:Mathf.Min(width,height);
                return _plan.Settings[HiddenObjectSetting.ThickEmptyMinSide]*cross;
            }
        }
        internal void Invalidate(){_valid=false;_epoch++;}
        private bool RefinementVisit(int epoch)
        {
            if(!_valid||epoch!=_epoch){RefinementReason="EpochChanged";return false;}
            if(RefinementWork>=REFINEMENT_CAP){RefinementReason="RefinementCap";return false;}
            Visit();RefinementWork++;return true;
        }
        internal IEnumerable<bool> RefinePair(HiddenObjectSpawn first,Rect firstBounds,HiddenObjectSpawn second,Rect secondBounds,long ledgerBefore,Action<HiddenObjectGuideRefinement> complete)
        {
            complete(null);PartialScores=0;RefinementAttempts++;RefinementReason="Unavailable";
            if(!_valid||_refining||ThickRect.width<=0||ThickRect.height<=0)yield break;
            int epoch=_epoch;var r=ThickRect;
            int x0=Mathf.Clamp(Mathf.FloorToInt((r.xMin-_plan.Region.xMin)/_dx),0,_columns-1),x1=Mathf.Clamp(Mathf.CeilToInt((r.xMax-_plan.Region.xMin)/_dx)-1,0,_columns-1);
            int y0=Mathf.Clamp(Mathf.FloorToInt((r.yMin-_plan.Region.yMin)/_dy),0,_rows-1),y1=Mathf.Clamp(Mathf.CeilToInt((r.yMax-_plan.Region.yMin)/_dy)-1,0,_rows-1);
            int width=x1-x0+1,height=y1-y0+1;long perCandidate=6L*width*height+2L*(width+height+1),upper=perCandidate*2;
            if(upper>REFINEMENT_CAP-RefinementWork||ledgerBefore<0||ledgerBefore+upper>_budget-POST_GUIDE_RESERVE)
            {RefinementBudgetSkips++;RefinementReason="BudgetReserve";yield break;}
            var gains=new float[2];var hits=new int[2];long start=Work;_refining=true;
            try
            {
                for(int candidate=0;candidate<2;candidate++)
                {
                    bool completed=false;float gain=0;int alphaHits=0;
                    foreach(var step in RefineCandidate(candidate==0?first:second,candidate==0?firstBounds:secondBounds,r,x0,y0,width,height,epoch,(g,h)=>{gain=g;alphaHits=h;completed=true;}))yield return step;
                    if(!completed||!_valid||_epoch!=epoch){if(RefinementReason=="Unavailable")RefinementReason="IncompletePair";yield break;}
                    gains[candidate]=gain;hits[candidate]=alphaHits;PartialScores++;yield return false;
                }
                if(!_valid||_epoch!=epoch){RefinementReason="EpochChanged";yield break;}
                RefinementCompleted++;RefinementReason="Complete";
                complete(new HiddenObjectGuideRefinement{epoch=epoch,columns=width,rows=height,roi=r,gains=gains,alphaHits=hits,visits=Work-start,upperBound=upper});
            }
            finally{_refining=false;}
        }
        private IEnumerable<bool> RefineCandidate(HiddenObjectSpawn spawn,Rect bounds,Rect roi,int x0,int y0,int width,int height,int epoch,Action<float,int> complete)
        {
            var scratch=new bool[width*height];var heights=new int[width];var stack=new int[width+1];int work=0,hits=0;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                if(!RefinementVisit(epoch))yield break;scratch[y*width+x]=false;if((++work&63)==0)yield return false;
                if(!RefinementVisit(epoch))yield break;scratch[y*width+x]=_occupied[(y0+y)*_columns+x0+x];if((++work&63)==0)yield return false;
                var point=_plan.Region.min+new Vector2((x0+x+.5f)*_dx,(y0+y+.5f)*_dy);
                if(!scratch[y*width+x]&&bounds.Contains(point))
                {
                    if(!RefinementVisit(epoch))yield break;
                    if(HiddenObjectGeometry.ContainsVisible(_plan.Items[spawn.ItemIndex],point,spawn.Position,spawn.Rotation,spawn.Scale)){scratch[y*width+x]=true;hits++;}
                    if((++work&63)==0)yield return false;
                }
            }
            for(int x=0;x<width;x++){if(!RefinementVisit(epoch))yield break;heights[x]=0;if((++work&63)==0)yield return false;}
            float largest=0,q=MinimumThickSide;
            for(int y=0;y<height;y++)
            {
                int top=0;
                for(int x=0;x<=width;x++)
                {
                    if(!RefinementVisit(epoch))yield break;
                    int h=x==width?0:(scratch[y*width+x]?0:Mathf.Min(_capY,heights[x]+1));if(x<width)heights[x]=h;
                    if((++work&63)==0)yield return false;
                    while(top>0&&heights[stack[top-1]]>h)
                    {
                        if(!RefinementVisit(epoch))yield break;
                        int at=stack[--top],bar=heights[at],left=top==0?0:stack[top-1]+1,w=Mathf.Min(_capX,x-left);
                        float minX=Mathf.Max(roi.xMin,_plan.Region.xMin+(x0+left)*_dx),maxX=Mathf.Min(roi.xMax,_plan.Region.xMin+(x0+left+w)*_dx);
                        float minY=Mathf.Max(roi.yMin,_plan.Region.yMin+(y0+y+1-bar)*_dy),maxY=Mathf.Min(roi.yMax,_plan.Region.yMin+(y0+y+1)*_dy);
                        if(maxX-minX+1e-5f>=q&&maxY-minY+1e-5f>=q)largest=Mathf.Max(largest,(maxX-minX)*(maxY-minY));
                        if((++work&63)==0)yield return false;
                    }
                    if(!RefinementVisit(epoch))yield break;stack[top++]=x;if((++work&63)==0)yield return false;
                }
            }
            if(_valid&&epoch==_epoch)complete(Mathf.Clamp01((roi.width*roi.height-largest)/Mathf.Max(1e-6f,roi.width*roi.height)),hits);
        }
    }
}
