using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>每个素材主分类持有一个实例。通过具体键复用原拖放检查与构建。</summary>
    public sealed class EmberTonePalette
    {
        #region 内部参数
        private EmberToneCatalog _catalog;
        private EmberToneMaterial[] _items;
        private string[] _tabs;
        private int _tab;
        private string _category,_current,_query,_armed,_notice;
        private string _search="";
        private Vector2 _strip,_scroll;
        private long _binding;
        private long _version;
        public string Selected { get; private set; }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private void Refresh(EmberWorkspaceContext view,EmberToneCatalog catalog,string category,string current)
        {
            if (_catalog!=catalog || _binding!=view.Stamp.Binding || _category!=category || _current!=current)
            {
                _binding=view.Stamp.Binding;
                _catalog=catalog;
                _category=category;
                _current=current;
                _tab=0;
                _strip=Vector2.zero;
                _tabs=new[]{"当前基调"}.Concat(catalog.Tones.Select(t=>t.Label+(t.Missing?" !":""))).Append("全部").ToArray();
                _items=null;
                _armed=Selected=null;
                _notice=null;
            }
            if (_version!=view.Stamp.ConfirmedVersion) _armed=null;
            _version=view.Stamp.ConfirmedVersion;
        }

        private void Filter()
        {
            if (_items!=null && _query==_search) return;
            _query=_search;
            _scroll=Vector2.zero;
            _armed=null;
            string tone=_tab==0?_current:_tab==_tabs.Length-1?null:_catalog.Tones[_tab-1].Id;
            _items=_catalog.Query(_category,tone,_query);
            _notice=_items.Length==0?"无匹配素材，可切到全部或清空搜索":
                !string.IsNullOrEmpty(tone) && _items[0].Universal?"没有同基调素材，显示通用项，可切到全部":null;
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Clear() => _armed=Selected=null;

        public void Draw(Rect area,EmberWorkspaceContext view,EmberWorkspaceCommands commands,
            EmberToneCatalog catalog,string category,string current,Action<EmberToneMaterial> select=null)
        {
            Refresh(view,catalog,category,current);
            float w=Math.Max(1,area.width);
            Rect Row(float y,float h) => new(area.x,area.y+y,w,h);
            _strip=GUI.BeginScrollView(Row(0,40),_strip,new Rect(0,0,_tabs.Length*94,22));
            try
            {
                int tab=GUI.Toolbar(new Rect(0,0,_tabs.Length*94,21),_tab,_tabs);
                if (_tab!=tab) { _tab=tab; _items=null; }
            }
            finally { GUI.EndScrollView(); }
            _search=EditorGUI.TextField(Row(41,20),_search,EditorStyles.toolbarSearchField);
            Filter();
            GUI.Label(Row(62,21),_notice??("已选 "+(Selected??"—")),EditorStyles.miniLabel);
            var bounds=Row(84,Math.Max(1,area.height-84));
            float width=Math.Max(1,w-18);
            _scroll=GUI.BeginScrollView(bounds,_scroll,new Rect(0,0,width,32*_items.Length));
            try
            {
                var e=Event.current;
                if (e.rawType is EventType.MouseUp or EventType.Ignore ||
                    e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape) _armed=null;
                if (e.type==EventType.MouseDrag && e.button==0 && _armed!=null)
                {
                    var result=commands.Drag(_armed);
                    if (result.Accepted) Clear();
                    else { _notice=result.Reason; _armed=null; }
                }
                int start=Math.Max(0,(int)(_scroll.y/32));
                int end=Math.Min(_items.Length,start+2+Mathf.CeilToInt(bounds.height/32));
                for (int i=start;i<end;i++)
                {
                    var item=_items[i];
                    var rect=new Rect(0,i*32,width,30);
                    string label=(Selected==item.Key?"● ":"")+(item.Universal?"通用 · ":"")+item.Key+"  "+item.VariantId;
                    GUI.Box(rect,new GUIContent(label,item.FamilyId+" / "+item.VariantId));
                    if (!GUI.enabled || e.type!=EventType.MouseDown || e.button!=0 || !rect.Contains(e.mousePosition)) continue;
                    Selected=_armed=item.Key;
                    e.Use();
                    select?.Invoke(item);
                }
            }
            finally { GUI.EndScrollView(); }
        }
        #endregion
    }
}
