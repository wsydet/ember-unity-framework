using System;
using System.Linq;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HiddenObject.Editor
{
    public static partial class HiddenObjectUIBuilder
    {
        #region 内部方法
        private static RectTransform PropertyRect(string name,Transform parent,float x,float y,float width,float height)
        {
            var rect=parent.Find(name) as RectTransform;if(rect==null)return Rect(name,parent,x,y,width,height);
            var size=SIZES[parent];rect.anchorMin=new Vector2(x/size.x,y/size.y);rect.anchorMax=new Vector2((x+width)/size.x,(y+height)/size.y);rect.offsetMin=rect.offsetMax=Vector2.zero;SIZES[rect]=new Vector2(width,height);return rect;
        }
        private static TMPEx PropertyText(string name,Transform parent,float x,float y,float width,float height,float size)
        {
            var rect=PropertyRect(name,parent,x,y,width,height);var text=rect.GetComponent<TMPEx>()??rect.gameObject.AddComponent<TMPEx>();
            // AddComponent already assigns TMP's default font. These two owned new
            // controls inherit the original Task title font even when it is non-null.
            if(text.font==null||name=="m_Txt_Rule"||name=="m_Txt_Details")
            {text.font=_font;text.fontSharedMaterial=_font.material;text.SetFontSkin(-1,0);}
            text.fontSize=size;text.color=CREAM;text.richText=false;text.raycastTarget=false;text.textWrappingMode=TextWrappingModes.Normal;text.overflowMode=TextOverflowModes.Overflow;text.SetSource("");return text;
        }
        private static void LayoutPropertyTaskContent(RectTransform content)
        {
            var surface=PropertyRect("Surface",content,0,0,332,110);var surfaceImage=surface.GetComponent<Image>()??surface.gameObject.AddComponent<Image>();surfaceImage.color=PANEL;surfaceImage.raycastTarget=false;Bind("Surface",surfaceImage);
            var icon=PropertyRect("Icon",content,290,80,28,28);var image=icon.GetComponent<Image>()??icon.gameObject.AddComponent<Image>();image.preserveAspect=true;image.raycastTarget=false;Bind("Icon",image);
            Bind("Title",PropertyText("Title",content,12,82,270,22,17));Bind("Count",PropertyText("Count",content,12,2,115,25,21));content.Find("Count").GetComponent<TMPEx>().color=MINT;
            var viewport=PropertyRect("m_Scr_Rule",content,12,30,308,48);var capture=viewport.GetComponent<Image>()??viewport.gameObject.AddComponent<Image>();capture.color=Color.clear;capture.raycastTarget=true;
            if(viewport.GetComponent<RectMask2D>()==null)viewport.gameObject.AddComponent<RectMask2D>();var scroll=viewport.GetComponent<ScrollRect>()??viewport.gameObject.AddComponent<ScrollRect>();
            var label=PropertyText("m_Txt_Rule",viewport,0,0,308,48,18);label.alignment=TextAlignmentOptions.TopLeft;
            var textRect=label.rectTransform;textRect.anchorMin=new Vector2(0,1);textRect.anchorMax=Vector2.one;textRect.pivot=new Vector2(.5f,1);textRect.anchoredPosition=Vector2.zero;textRect.sizeDelta=Vector2.zero;
            var fitter=label.GetComponent<ContentSizeFitter>()??label.gameObject.AddComponent<ContentSizeFitter>();fitter.horizontalFit=ContentSizeFitter.FitMode.Unconstrained;fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport=viewport;scroll.content=textRect;scroll.horizontal=false;scroll.vertical=true;scroll.inertia=false;scroll.movementType=ScrollRect.MovementType.Clamped;Bind("RuleScroll",scroll);Bind("Rule",label);
            var buttonRect=PropertyRect("m_Btn_Details",content,164,1,156,26);var background=buttonRect.GetComponent<Image>()??buttonRect.gameObject.AddComponent<Image>();background.color=new Color(.14f,.23f,.31f);background.raycastTarget=true;
            var button=buttonRect.GetComponent<Button>()??buttonRect.gameObject.AddComponent<Button>();button.targetGraphic=background;var navigation=button.navigation;navigation.mode=Navigation.Mode.None;button.navigation=navigation;Bind("Details",button);
            var caption=PropertyText("m_Txt_Details",buttonRect,0,0,156,26,14);caption.alignment=TextAlignmentOptions.Center;caption.color=MINT;Bind("DetailsLabel",caption);
        }
        #endregion
        #region 外部方法
        /// <summary>仅更新原TaskItem；保留四个既有控件的对象身份，再走中心Binding生成。</summary>
        public static object UpdatePropertyTaskPresentation()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("hidden-object编辑身份无效");
            const string path=ROOT+"EUIHiddenObjectTaskItem.prefab";var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(source==null)throw new InvalidOperationException("正式TaskItem缺失；不创建替代同名资源");
            var snapshot=EUIBindingEditorUtility.GetBindingSnapshot(source.GetComponent<EUIBinding>());
            if(snapshot.CodePathMode!=EUIBinding.CodePathMode.Business||snapshot.Entries.Any(e=>e.IsFramework))throw new InvalidOperationException("TaskItem绑定所有权与预期不同，未修改");
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                _root=root;_entries=EUIBindingEditorUtility.GetBindingSnapshot(root.GetComponent<EUIBinding>()).Entries;_font=root.transform.Find("Title").GetComponent<TMPEx>().font;
                if(_font==null)throw new InvalidOperationException("原TaskItem字体引用缺失，拒绝替换字体");SIZES.Clear();SIZES[root.transform]=new Vector2(332,110);
                LayoutPropertyTaskContent((RectTransform)root.transform);EUIBindingEditorUtility.SetBindings(root.GetComponent<EUIBinding>(),_entries);PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);_root=null;_entries=null;}
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>();
            if(!EUIBindingCodeGenUtility.TryRegenerateCode(saved,out string error))throw new InvalidOperationException(error);
            return EUIBindingEditorUtility.GetBindingSnapshot(saved);
        }
        #endregion
    }
}
