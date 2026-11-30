using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HiddenObject.Samples
{
    /// <summary>方窗示例自己的页面排版lease；不修改Prefab或公共EUI布局。</summary>
    internal sealed class HiddenObjectSquareWindowLayout:IDisposable
    {
        private static readonly Dictionary<RectTransform,HiddenObjectSquareWindowLayout> OWNERS=new();
        private readonly HiddenObjectWorld _world;
        private readonly RectTransform _content;
        private readonly Canvas _canvas;
        private readonly List<State> _states=new();
        private Rect _lastWindow,_lastContent;
        private bool _disposed;
        private sealed class State
        {
            internal RectTransform rect;internal Vector2 min,max,pivot,position,size;internal bool active;
            internal State(RectTransform target){rect=target;min=target.anchorMin;max=target.anchorMax;pivot=target.pivot;position=target.anchoredPosition;size=target.sizeDelta;active=target.gameObject.activeSelf;}
            internal void Restore(){if(rect==null)return;rect.anchorMin=min;rect.anchorMax=max;rect.pivot=pivot;rect.anchoredPosition=position;rect.sizeDelta=size;rect.gameObject.SetActive(active);}
        }
        internal HiddenObjectSquareWindowLayout(HiddenObjectWorld world,HiddenObjectInputSurface input)
        {
            _world=world;_content=input.transform.parent as RectTransform;_canvas=input.GetComponentInParent<Canvas>();
            if(_content==null||_canvas==null)throw new InvalidOperationException("消费方窗示例需要正式Play页面Content");
            if(OWNERS.ContainsKey(_content))throw new InvalidOperationException("ViewportWindowOwnerConflict: 同一Play页面已被方窗排版占有；先释放原lease");
            foreach(string name in new[]{"Top","Bottom","LeftBorder","RightPanel","Mark","Title","Timer","Settings","Home","Tutorial","Feedback","Task0","Task1","Task2","Prop0","Prop1","Prop2"})
            {var target=_content.Find(name) as RectTransform;if(target==null)throw new InvalidOperationException("消费方窗示例页面缺少 "+name);_states.Add(new State(target));}
            OWNERS.Add(_content,this);Canvas.willRenderCanvases+=Refresh;
        }
        private void Place(string name,float x,float y,float width,float height)
        {
            var rect=(RectTransform)_content.Find(name);rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=Vector2.zero;
            rect.anchoredPosition=new Vector2(x-_content.rect.xMin,y-_content.rect.yMin);rect.sizeDelta=new Vector2(width,height);
        }
        private void Refresh()
        {
            if(_disposed||_world==null||_world.IsReleased||_content==null)return;
            var window=_world.PlayableScreenRect;if(window.width<=0||window.height<=0)return;
            if(window==_lastWindow&&_content.rect==_lastContent)return;
            var camera=_canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:_canvas.worldCamera;
            if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content,window.max,camera,out var maximum))return;
            _lastWindow=window;_lastContent=_content.rect;
            float unit=_content.rect.height/720,left=maximum.x+16*unit,bottom=_content.rect.yMin,width=_content.rect.xMax-left-16*unit;
            foreach(string name in new[]{"Top","Bottom","LeftBorder"})_content.Find(name).gameObject.SetActive(false);
            Place("RightPanel",left-8*unit,bottom,width+24*unit,_content.rect.height);
            void Box(string name,float x,float y,float w,float h)=>Place(name,left+x*unit,bottom+y*unit,w*unit,h*unit);
            float columns=width/unit,taskWidth=Mathf.Min(332,columns-180);
            Box("Mark",0,688,120,28);Box("Title",0,638,columns-180,50);Box("Timer",columns-170,638,170,55);
            Box("Settings",0,576,204,52);Box("Home",230,576,150,52);Box("Tutorial",400,576,150,52);
            for(int i=0;i<3;i++){Box("Task"+i,0,424-i*120,taskWidth,110);Box("Prop"+i,taskWidth+22,424-i*120,150,102);}
            Box("Feedback",0,76,columns,70);
        }
        public void Dispose()
        {
            if(_disposed)return;_disposed=true;Canvas.willRenderCanvases-=Refresh;
            if(!ReferenceEquals(_content,null)&&OWNERS.TryGetValue(_content,out var owner)&&ReferenceEquals(owner,this))OWNERS.Remove(_content);
            foreach(var state in _states)state.Restore();_states.Clear();
        }
    }
}
