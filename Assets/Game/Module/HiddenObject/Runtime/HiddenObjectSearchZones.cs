using System;
using UnityEngine;

namespace Game.HiddenObject
{
    /// <summary>搜索分散的统计域，不是物品格位。非首屏锚点只约束中心，允许轮廓跨内部边。</summary>
    public sealed class HiddenObjectSearchZones
    {
        public HiddenObjectScrollFrame Frame {get;}
        public int Columns {get;}
        public int Rows {get;}
        public int Count=>Columns*Rows;
        public Rect FirstView=>Frame.View(Frame.InitialCenter);
        public HiddenObjectSearchZones(HiddenObjectScrollFrame frame)
        {
            Frame=frame;int columns=1,rows=1;
            if(frame.Mode==HiddenObjectScrollMode.Horizontal)columns=Math.Max(1,Mathf.FloorToInt(frame.Region.width/frame.VisibleWorldSize.x));
            else if(frame.Mode==HiddenObjectScrollMode.Vertical)rows=Math.Max(1,Mathf.FloorToInt(frame.Region.height/frame.VisibleWorldSize.y));
            else
            {
                columns=Mathf.Clamp(Mathf.CeilToInt(frame.Region.width/frame.VisibleWorldSize.x),1,24);rows=Mathf.Clamp(Mathf.CeilToInt(frame.Region.height/frame.VisibleWorldSize.y),1,24);
                int minColumns=frame.Region.width>frame.VisibleWorldSize.x?2:1,minRows=frame.Region.height>frame.VisibleWorldSize.y?2:1;
                while(columns*rows>24){if(columns>=rows&&columns>minColumns||rows<=minRows)columns--;else rows--;}
            }
            Columns=columns;Rows=rows;
        }
        public Rect this[int index]
        {
            get
            {
                if(index<0||index>=Count)throw new ArgumentOutOfRangeException(nameof(index));
                float width=Frame.Region.width/Columns,height=Frame.Region.height/Rows;int x=index%Columns,y=index/Columns;
                return new Rect(Frame.Region.xMin+x*width,Frame.Region.yMax-(y+1)*height,width,height);
            }
        }
        public int Index(Vector2 world)=>Mathf.Clamp(Mathf.FloorToInt((Frame.Region.yMax-world.y)/Frame.Region.height*Rows),0,Rows-1)*Columns+Mathf.Clamp(Mathf.FloorToInt((world.x-Frame.Region.xMin)/Frame.Region.width*Columns),0,Columns-1);
        public Rect LegalCenters(int zone,Rect local,float padding)
        {
            var map=Frame.Region;var legal=Rect.MinMaxRect(map.xMin+padding-local.xMin,map.yMin+padding-local.yMin,map.xMax-padding-local.xMax,map.yMax-padding-local.yMax);
            if(zone<0)return legal;
            var r=this[zone];
            if(Frame.Mode!=HiddenObjectScrollMode.Both||zone==0)
            {
                if(zone==0){var first=FirstView;r=Rect.MinMaxRect(Mathf.Max(r.xMin,first.xMin),Mathf.Max(r.yMin,first.yMin),Mathf.Min(r.xMax,first.xMax),Mathf.Min(r.yMax,first.yMax));}
                r=Rect.MinMaxRect(r.xMin+padding-local.xMin,r.yMin+padding-local.yMin,r.xMax-padding-local.xMax,r.yMax-padding-local.yMax);
            }
            return Rect.MinMaxRect(Mathf.Max(legal.xMin,r.xMin),Mathf.Max(legal.yMin,r.yMin),Mathf.Min(legal.xMax,r.xMax),Mathf.Min(legal.yMax,r.yMax));
        }
    }
}
