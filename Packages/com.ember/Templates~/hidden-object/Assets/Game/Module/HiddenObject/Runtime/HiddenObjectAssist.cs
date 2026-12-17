using System;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEngine;

namespace Game.HiddenObject
{
    public enum HiddenObjectHitKind { None, Assist, Visible }

    [Serializable]
    public struct HiddenObjectCapsule
    {
        public Vector2 start, end;
        public float radius;
    }

    /// <summary>原生像素，左下格中心为 (0.5,0.5)。全空恢复原始点击。</summary>
    [Serializable]
    public struct HiddenObjectAssistSettings
    {
        public Vector2Int[] fill, protect;
        public float angle, width;
        public HiddenObjectCapsule[] capsules;

        public bool Empty => (fill?.Length??0)+(protect?.Length??0)+(capsules?.Length??0)==0 && angle==0 && width==0;
        internal bool Bounded => (fill?.Length??0)<=32 && (protect?.Length??0)<=32 && (capsules?.Length??0)<=32;
        internal long Bytes => 128L+8L*((fill?.Length??0)+(protect?.Length??0))+20L*(capsules?.Length??0);

        internal HiddenObjectAssistSettings Copy()
        {
            if(!Bounded)throw new ArgumentException("每类辅助最多32项");
            Vector2Int[] Seeds(Vector2Int[] a)=>a?.OrderBy(v=>v.y).ThenBy(v=>v.x).ToArray();
            var copy=this;
            copy.fill=Seeds(fill);
            copy.protect=Seeds(protect);
            copy.capsules=capsules?.Select(c=>
            {
                if(c.start.x>c.end.x||c.start.x==c.end.x&&c.start.y>c.end.y)(c.start,c.end)=(c.end,c.start);
                return c;
            }).Distinct().OrderBy(c=>c.start.x).ThenBy(c=>c.start.y).ThenBy(c=>c.end.x).ThenBy(c=>c.end.y).ThenBy(c=>c.radius).ToArray();
            return copy;
        }

        internal void Append(StringBuilder b)
        {
            HiddenObjectGeometry.Append(b,angle);
            HiddenObjectGeometry.Append(b,width);
            foreach(var p in fill??Array.Empty<Vector2Int>())b.Append('|').Append(p.x).Append(',').Append(p.y);
            b.Append("/protect");
            foreach(var p in protect??Array.Empty<Vector2Int>())b.Append('|').Append(p.x).Append(',').Append(p.y);
            b.Append("/capsules");
            foreach(var c in capsules??Array.Empty<HiddenObjectCapsule>())
            {
                HiddenObjectGeometry.Append(b,c.start);
                HiddenObjectGeometry.Append(b,c.end);
                HiddenObjectGeometry.Append(b,c.radius);
            }
        }
    }

    [Serializable]
    internal struct HiddenObjectAssist
    {
        internal const int VERSION=1;
        public int version,x,y,w,h,clipped;
        public byte[] bits;
        public Vector2 center;
        public float side;
        public string seal;
        public Sprite sprite;
        internal int Stride=>(w+7)/8;
        internal long Bytes=>256L+(bits?.Length??0);
        internal bool Empty=>version==0&&x==0&&y==0&&w==0&&h==0&&clipped==0&&
            (bits?.Length??0)==0&&center.Equals(Vector2.zero)&&side==0&&string.IsNullOrEmpty(seal)&&sprite==null;
        internal HiddenObjectAssist Copy()
        {
            var value=this;
            value.bits=(byte[])bits?.Clone();
            return value;
        }
        internal bool Contains(int u,int v)
        {
            u-=x;v-=y;
            return (uint)u<w&&(uint)v<h&&(bits[v*Stride+(u>>3)]&(1<<(u&7)))!=0;
        }
    }

    public sealed partial class HiddenObjectItem
    {
        [SerializeField,HideInInspector] private HiddenObjectAssistSettings _assistSettings;
        [SerializeField,HideInInspector] private HiddenObjectAssist _assist;
        public HiddenObjectAssistSettings AssistSettings=>_assistSettings.Copy();
        public bool HasAssist=>_assist.version==HiddenObjectAssist.VERSION;
        public string AssistSeal=>_assist.seal??string.Empty;
        public int AssistClipped=>_assist.clipped;
        public long AssistBytes=>_assistSettings.Empty&&_assist.Empty?0:_assist.Bytes+_assistSettings.Bytes;
        public float EffectiveCoreSide=>HasAssist?Mathf.Max(_assist.side,_hitShape.CoreSide):_hitShape.CoreSide;
        public Vector2 EffectiveCore=>HasAssist&&_assist.side>_hitShape.CoreSide?_assist.center:_hitShape.Core;
        public Rect AssistBounds=>HasAssist?new Rect(_hitShape.Origin+Vector2.Scale(_hitShape.Step,new Vector2(_assist.x,_assist.y)),
            Vector2.Scale(_hitShape.Step,new Vector2(_assist.w,_assist.h))):default;
        internal HiddenObjectAssist AssistData=>_assist;
        internal string GeometryToken=>_geometrySeal;

        public HiddenObjectHitKind ClassifyLocal(Vector2 point)
        {
            if(_hitShape.Contains(point))return HiddenObjectHitKind.Visible;
            if(!HasAssist||!float.IsFinite(point.x)||!float.IsFinite(point.y))return HiddenObjectHitKind.None;
            var p=point-_hitShape.Origin;
            return _assist.Contains(Mathf.FloorToInt(p.x/_hitShape.Step.x),Mathf.FloorToInt(p.y/_hitShape.Step.y))
                ?HiddenObjectHitKind.Assist:HiddenObjectHitKind.None;
        }

        internal void SetAssist(HiddenObjectAssistSettings settings,HiddenObjectAssist data)
        {
            if(_frozen)throw new InvalidOperationException("冻结Plan物品不可修改");
            _assistSettings=settings.Copy();
            _assist=data;
            if(!settings.Empty)_assist.seal=ComputeAssistSeal();
        }

        private string ComputeAssistSeal()
        {
            var a=_assist;
            var b=new StringBuilder("assist/").Append(a.version).Append('|').Append(_resourceSignature).Append('|').Append(_geometrySeal);
            HiddenObjectGeometry.Append(b,_size);
            HiddenObjectGeometry.Append(b,ScaleRange.y);
            _assistSettings.Append(b);
            b.Append('|').Append(a.x).Append(',').Append(a.y).Append(',').Append(a.w).Append(',').Append(a.h).Append(',').Append(a.clipped).Append('|');
            HiddenObjectGeometry.Append(b,a.center);
            HiddenObjectGeometry.Append(b,a.side);
            b.Append(Convert.ToBase64String(a.bits));
            return CryptographyUtils.GetMD5(b.ToString());
        }

        internal bool VerifyAssist()
        {
            var a=_assist;
            if(_assistSettings.Empty)return a.Empty;
            return _assistSettings.Bounded&&HasAssist&&a.sprite!=null&&a.sprite==_sprite&&_hitShape!=null&&
                a.x>=-64&&a.y>=-64&&a.w>0&&a.h>0&&(long)a.x+a.w<=_hitShape.Width+64&&(long)a.y+a.h<=_hitShape.Height+64&&
                a.bits?.Length==(long)a.Stride*a.h&&a.clipped>=0&&float.IsFinite(a.side)&&a.side>=0&&
                float.IsFinite(a.center.x)&&float.IsFinite(a.center.y)&&a.seal==ComputeAssistSeal();
        }
    }
}
