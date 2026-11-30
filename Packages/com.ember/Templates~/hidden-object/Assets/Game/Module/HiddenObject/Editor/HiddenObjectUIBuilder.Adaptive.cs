using System;
using Ember.UI;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    public static partial class HiddenObjectUIBuilder
    {
        #region 外部方法
        /// <summary>仅调整既有节点，保留全部真实Binding与用户美术引用。</summary>
        public static string LayoutAdaptivePlay()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("UI制作门禁未满足");
            string path=ROOT+"EUIHiddenObjectPlayPage.prefab";var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var content=root.transform.Find("Animator/EUISafeArea/Center/Content");
                void Position(string name,float x,float y,float w,float h)
                {
                    var rect=(RectTransform)content.Find(name);if(rect==null)throw new InvalidOperationException("既有节点缺失: "+name);
                    rect.anchorMin=new Vector2(x/1280,y/720);rect.anchorMax=new Vector2((x+w)/1280,(y+h)/720);rect.offsetMin=rect.offsetMax=Vector2.zero;rect.pivot=new Vector2(.5f,.5f);
                }
                Position("WorldInput",0,108,1280,504);Position("Top",0,612,1280,108);Position("Bottom",0,0,1280,108);
                content.Find("LeftBorder").gameObject.SetActive(false);content.Find("RightPanel").gameObject.SetActive(false);
                Position("Mark",20,661,110,30);Position("Title",138,648,430,50);Position("Timer",585,641,130,55);
                Position("Home",750,650,115,50);Position("Settings",880,650,190,50);Position("Tutorial",1085,650,175,50);
                Position("Feedback",22,615,1220,28);
                for(int i=0;i<3;i++){Position("Task"+i,14+i*277,9,265,90);Position("Prop"+i,855+i*140,9,130,90);}
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            var binding=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>();
            if(!EUIBindingCodeGenUtility.TryRegenerateCode(binding,out var error))throw new InvalidOperationException(error);
            return path;
        }
        #endregion
    }
}
