using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.UI;
using Ember.UIExtension;
using Ember.UIExtension.Editor;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.HiddenObject.Editor
{
    /// <summary>正式中心创建、Prefab Contents布局和中心Binding再生成；无自动重放。</summary>
    public static partial class HiddenObjectUIBuilder
    {
        #region 内部参数
        private const string ROOT = "Assets/GameResource/Resources/UI/Module/HiddenObject/Prefabs/";
        private const string COMMON = "Assets/GameResource/Resources/UI/Common/Prefabs/";
        private static readonly Color INK = new(.055f,.085f,.14f), PANEL = new(.10f,.16f,.24f), CREAM = new(.94f,.92f,.85f), MINT = new(.45f,.84f,.68f);
        private static GameObject _root;
        private static List<EUIBindingEntrySnapshot> _entries;
        private static TMP_FontAsset _font;
        private static readonly Dictionary<Transform,Vector2> SIZES = new();
        private static readonly string[] PAGES = {"Home","Chapter","Play","Result","Resume","Tutorial"};
        private static readonly string[] ITEMS = {"Chapter","Level","Task","Prop"};
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static TMP_FontAsset ResolveChineseFont()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<EmberFontSkinCatalog>(
                "Assets/GameResource/Resources/Config/FontSkins/EmberFontSkins.asset");
            if (!catalog) throw new InvalidOperationException("缺少项目字体皮肤库，请先创建项目库。");
            EmberWritableFonts.EnsureProjectFonts(catalog);
            if (!catalog.TryGetFont(2, 1, out var font) || !font
                || !AssetDatabase.GetAssetPath(font).StartsWith("Assets/", StringComparison.Ordinal))
                throw new InvalidOperationException("项目字体库缺少钉钉皮肤的正文字体（皮肤 2 / 槽位 1）。");
            return font;
        }

        private static RectTransform Rect(string name,Transform parent,float x,float y,float w,float h)
        {
            var go=new GameObject(name,typeof(RectTransform));var rt=go.GetComponent<RectTransform>();rt.SetParent(parent,false);
            var size=SIZES[parent];rt.anchorMin=new Vector2(x/size.x,y/size.y);rt.anchorMax=new Vector2((x+w)/size.x,(y+h)/size.y);rt.pivot=new Vector2(.5f,.5f);rt.offsetMin=rt.offsetMax=Vector2.zero;SIZES[rt]=new Vector2(w,h);return rt;
        }
        private static void Fill(RectTransform rect)
        {rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.pivot=new Vector2(.5f,.5f);rect.offsetMin=rect.offsetMax=Vector2.zero;}
        private static Image Box(string name,Transform parent,float x,float y,float w,float h,Color color,bool raycast=false)
        {var image=Rect(name,parent,x,y,w,h).gameObject.AddComponent<Image>();image.color=color;image.raycastTarget=raycast;return image;}
        private static TMPEx Text(string name,Transform parent,string text,float x,float y,float w,float h,float size,Color color)
        {
            var label=Rect(name,parent,x,y,w,h).gameObject.AddComponent<TMPEx>();label.font=_font;label.SetFontSkin(-1,0);label.fontSize=size;
            label.color=color;label.raycastTarget=false;label.textWrappingMode=TextWrappingModes.Normal;label.SetSource(text);return label;
        }
        private static void Bind(string name,Component component)
        {
            _entries.RemoveAll(e=>e.Name==name && !e.IsFramework);
            _entries.Add(new EUIBindingEntrySnapshot{Name=name,GameObjectPath=AnimationUtility.CalculateTransformPath(component.transform,_root.transform),WidgetType=EUIBinding.WidgetTypes.Extension,ClassName=component.GetType().FullName,HasGameObject=true});
        }
        private static EUIButtonEx Button(string name,Transform parent,string title,float x,float y,float w=220,float h=58)
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(COMMON+"EUIActionButtonItem.prefab");
            var go=(GameObject)PrefabUtility.InstantiatePrefab(source);go.name=name;go.transform.SetParent(parent,false);
            var rt=(RectTransform)go.transform;var size=SIZES[parent];rt.anchorMin=new Vector2(x/size.x,y/size.y);rt.anchorMax=new Vector2((x+w)/size.x,(y+h)/size.y);rt.pivot=new Vector2(.5f,.5f);rt.offsetMin=rt.offsetMax=Vector2.zero;SIZES[rt]=new Vector2(w,h);
            var icon=go.transform.Find("Icon");if(icon!=null)icon.gameObject.SetActive(false);
            var label=go.transform.Find("Label").GetComponent<TMPEx>();label.font=_font;label.SetFontSkin(-1,0);label.fontSize=24;label.SetSource(title);
            go.GetComponent<Image>().color=MINT;label.color=INK;var button=go.GetComponent<EUIButtonEx>();Bind(name,button);return button;
        }
        private static RectTransform Content(bool item)
        {
            if(item)return (RectTransform)_root.transform;
            var content=(RectTransform)_root.transform.Find("Animator/EUISafeArea/Center/Content");Fill(content);
            var center=content.parent;foreach(string n in new[]{"Surface","Title","Close"}){var child=center.Find(n);if(child!=null)child.gameObject.SetActive(false);}
            return content;
        }
        private static void ItemSlot(string kind,string name,Transform parent,float x,float y,float w,float h)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ROOT+"EUIHiddenObject"+kind+"Item.prefab");
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);go.name=name;go.transform.SetParent(parent,false);var rt=(RectTransform)go.transform;
            var size=SIZES[parent];rt.anchorMin=new Vector2(x/size.x,y/size.y);rt.anchorMax=new Vector2((x+w)/size.x,(y+h)/size.y);rt.pivot=new Vector2(.5f,.5f);rt.offsetMin=rt.offsetMax=Vector2.zero;SIZES[rt]=new Vector2(w,h);Bind(name,rt);
        }
        private static void BasePage(RectTransform content,string eyebrow,string title)
        {
            Box("Backdrop",content,0,0,1280,720,INK,true);
            Text("Eyebrow",content,eyebrow,64,645,900,30,17,MINT);
            Bind("Title",Text("Title",content,title,64,557,1080,78,48,CREAM));
        }
        private static void Layout(string name,bool item)
        {
            string path=ROOT+name+".prefab";var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                _root=root;var binding=root.GetComponent<EUIBinding>();_entries=EUIBindingEditorUtility.GetBindingSnapshot(binding).Entries;
                SIZES.Clear();var content=Content(item);
                var design=item?(name.EndsWith("TaskItem")?new Vector2(332,110):name.EndsWith("PropItem")?new Vector2(150,102):name.EndsWith("ChapterItem")?new Vector2(1150,45):new Vector2(1150,130)):new Vector2(1280,720);
                if(item)content.sizeDelta=design;SIZES[content]=design;
                foreach(Transform child in content.Cast<Transform>().ToArray())UnityEngine.Object.DestroyImmediate(child.gameObject);
                if(!item){var scaler=root.GetComponent<CanvasScaler>();scaler.referenceResolution=new Vector2(1280,720);scaler.matchWidthOrHeight=1;}
                if(name.EndsWith("HomePage"))
                {
                    BasePage(content,"HIDDEN / OBJECTS","观察，\n然后发现。");var title=content.Find("Title").GetComponent<RectTransform>();title.anchorMin=new Vector2(70f/1280,355f/720);title.anchorMax=new Vector2(660f/1280,585f/720);title.offsetMin=title.offsetMax=Vector2.zero;title.GetComponent<TMPEx>().fontSize=70;
                    Text("Intro",content,"在色彩与形状之间，找到这一刻的目标。\n轻触收集，拖动探索。",74,260,550,85,25,new Color(.64f,.72f,.78f));
                    Button("Start",content,"开始寻找   →",74,150,280,68);Button("Settings",content,"设置",74,65,130,54);Button("Quit",content,"退出",226,65,130,54);
                    var gallery=Box("Gallery",content,720,120,485,485,PANEL);var catalog=AssetDatabase.LoadAssetAtPath<HiddenObjectCatalog>("Assets/GameResource/Resources/Config/HiddenObject/Catalog.asset");
                    for(int i=0;i<9;i++){var image=Box("Object"+i,gallery.transform,40+i%3*146,40+i/3*146,112,112,Color.white);image.sprite=catalog.Items[i].Sprite;image.preserveAspect=true;image.rectTransform.localRotation=Quaternion.Euler(0,0,(i%3-1)*9);}
                    Bind("Status",Text("Status",content,"正在读取进度…",720,55,485,48,20,MINT));
                }
                else if(name.EndsWith("ChapterPage"))
                {
                    BasePage(content,"CHAPTERS / 旅程","选择一场寻找");Button("Back",content,"返回首页",1040,632,174,50);
                    Bind("Status",Text("Status",content,"",65,515,1150,40,19,MINT));
                    var viewport=Rect("Levels",content,65,55,1150,450);var scroll=viewport.gameObject.AddComponent<ScrollRect>();viewport.gameObject.AddComponent<RectMask2D>();
                    var layout=Rect("Content",viewport,0,0,1150,450);layout.anchorMin=new Vector2(0,1);layout.anchorMax=Vector2.one;layout.pivot=new Vector2(.5f,1);layout.anchoredPosition=Vector2.zero;
                    var group=layout.gameObject.AddComponent<VerticalLayoutGroup>();group.childControlHeight=true;group.childControlWidth=true;group.childForceExpandHeight=false;group.spacing=14;group.padding=new RectOffset(0,0,0,14);
                    layout.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;scroll.content=layout;scroll.viewport=viewport;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;Bind("Levels",layout);
                    ItemSlot("Level","LevelTemplate",content,0,-300,1150,130);content.Find("LevelTemplate").gameObject.SetActive(false);
                    ItemSlot("Chapter","ChapterTemplate",content,0,-500,1150,45);content.Find("ChapterTemplate").gameObject.SetActive(false);
                }
                else if(name.EndsWith("PlayPage"))
                {
                    Box("LeftBorder",content,0,150,18,486,INK,true);
                    Box("RightPanel",content,1068,150,212,486,INK,true);
                    var surface=Box("WorldInput",content,18,156,1050,470,Color.clear,true);surface.gameObject.AddComponent<HiddenObjectInputSurface>();Bind("Input",surface.rectTransform);
                    Box("Top",content,0,636,1280,84,INK,true);Text("Mark",content,"FIND /",35,662,120,30,20,MINT);
                    Bind("Title",Text("Title",content,"",162,650,540,50,28,CREAM));Bind("Timer",Text("Timer",content,"90",780,648,170,55,40,MINT));
                    Button("Settings",content,"暂停 / 设置",1040,650,204,52);Button("Home",content,"选关",1090,564,150,52);Button("Tutorial",content,"查看教学",1090,490,150,52);
                    Box("Bottom",content,0,0,1280,150,INK,true);
                    for(int i=0;i<3;i++)ItemSlot("Task","Task"+i,content,24+i*348,22,332,110);
                    for(int i=0;i<3;i++)ItemSlot("Prop","Prop"+i,content,1090,340-i*120,150,102);
                    Bind("Feedback",Text("Feedback",content,"按住画面拖动，松手点选目标",24,150,1044,36,20,CREAM));
                }
                else if(name.EndsWith("ResultPage"))
                {
                    BasePage(content,"RESULT / 这一场寻找","寻找完成");Bind("Details",Text("Details",content,"",70,310,1120,200,30,CREAM));
                    Bind("Status",Text("Status",content,"",70,245,1120,55,24,MINT));Button("Replay",content,"再玩一次",70,120,260,65);Button("Chapters",content,"返回选关",355,120,260,65);Button("RetrySave",content,"重试保存",850,120,260,65);
                }
                else if(name.EndsWith("ResumePage"))
                {
                    Box("Dim",content,0,0,1280,720,new Color(0,0,0,.72f),true);Box("Card",content,300,205,680,310,PANEL,true);
                    Text("Title",content,"时间已暂停",355,404,570,65,42,CREAM);Text("Body",content,"回来后，按下继续再开始寻找。",355,328,570,55,25,CREAM);Button("Continue",content,"继续游戏",355,245,570,64);
                }
                else if(name.EndsWith("TutorialPage"))
                {
                    Box("Card",content,160,480,900,140,PANEL,true);Bind("Lesson",Text("Lesson",content,"",186,515,650,85,24,CREAM));Button("Continue",content,"开始",855,553,175,46);Button("Skip",content,"跳过教学",855,494,175,46);
                }
                else if(name.EndsWith("ChapterItem"))
                {Box("Surface",content,0,0,1150,45,INK);Bind("Title",Text("Title",content,"第一章",12,3,1100,39,23,MINT));var layout=content.gameObject.AddComponent<LayoutElement>();layout.preferredHeight=45;}
                else if(name.EndsWith("LevelItem"))
                {
                    Box("Surface",content,0,0,1150,130,PANEL);Bind("Title",Text("Title",content,"关卡",28,68,700,48,30,CREAM));Bind("Details",Text("Details",content,"",28,19,820,42,20,new Color(.65f,.72f,.8f)));
                    Button("Play",content,"进入",900,37,215,58);content.gameObject.AddComponent<LayoutElement>().preferredHeight=130;
                }
                else if(name.EndsWith("TaskItem"))
                {
                    LayoutPropertyTaskContent(content);
                }
                else if(name.EndsWith("PropItem"))
                {
                    Box("Surface",content,0,0,150,102,PANEL);Button("Use",content,"提示 2",0,38,150,62);Bind("Description",Text("Description",content,"定位目标",4,0,142,34,17,CREAM));
                }
                EUIBindingEditorUtility.SetBindings(binding,_entries);PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);_root=null;_entries=null;}
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>();if(!EUIBindingCodeGenUtility.TryRegenerateCode(saved,out var error))throw new InvalidOperationException(name+": "+error);
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static object CreateSkeletons()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("UI制作门禁未满足");
            var requests=new List<EUICreationRequest>();
            foreach(var item in ITEMS)requests.Add(new EUICreationRequest{PrefabName="EUIHiddenObject"+item+"Item",PageName="EUIHiddenObject"+item+"Item",ClassName="EUIHiddenObject"+item+"Item",ClassPath="Module/HiddenObject",Role=EUIBindingRole.Item,CodePathMode=EUIBinding.CodePathMode.Business,UseMask=false});
            foreach(var page in PAGES)
            {
                bool overlay=page is "Resume" or "Tutorial";
                requests.Add(new EUICreationRequest{PrefabName="EUIHiddenObject"+page+"Page",PageName="EUIHiddenObject"+page+"Page",ClassName="EUIHiddenObject"+page+"Page",ClassPath="Module/HiddenObject",Role=EUIBindingRole.Page,CodePathMode=EUIBinding.CodePathMode.Business,
                    SourceSkeleton=AssetDatabase.LoadAssetAtPath<GameObject>(COMMON+"EUIStandardPage.prefab"),ContentSlotPath="Animator/EUISafeArea/Center/Content",InheritBinding=false,UseSkeletonDecoration=false,
                    PageType=overlay?PageType.TopMost:PageType.MainPage,UseMask=false,ClickMaskToClose=false,UseUIUpdate=page is "Play" or "Tutorial",
                    Viewport=page is "Play" or "Tutorial" or "Resume"?EUIViewportSettings.Scene():EUIViewportSettings.Opaque(INK),ReferenceResolution=new Vector2(1280,720),MatchWidthOrHeight=1,FadeInTime=.12f,FadeOutTime=.1f});
            }
            foreach(var request in requests)if(!EUICreationService.TryBuildPlan(request,out _,out var result))throw new InvalidOperationException(request.PrefabName+": "+result.Error);
            var results=new List<object>();
            foreach(var request in requests){var result=EUICreationService.Create(request);results.Add(new{name=request.PrefabName,result.Success,result.Error,result.PrefabPath,result.CreatedAssetPaths});if(!result.Success)throw new InvalidOperationException(result.Error);}
            return results;
        }
        public static object LayoutAndBind()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("UI制作门禁未满足");
            _font=ResolveChineseFont();
            if(_font==null)throw new InvalidOperationException("缺少正式共享中文字体");
            foreach(var item in ITEMS)Layout("EUIHiddenObject"+item+"Item",true);
            foreach(var page in PAGES)Layout("EUIHiddenObject"+page+"Page",false);
            return ITEMS.Select(i=>"EUIHiddenObject"+i+"Item").Concat(PAGES.Select(p=>"EUIHiddenObject"+p+"Page")).Select(n=>EUIBindingEditorUtility.GetBindingSnapshot(AssetDatabase.LoadAssetAtPath<GameObject>(ROOT+n+".prefab").GetComponent<EUIBinding>())).ToArray();
        }
        public static void AdaptSettings()
        {
            if(!HiddenObjectAuthoringWindow.Allowed)throw new InvalidOperationException("设置制作门禁未满足");
            const string path=COMMON+"EUISettingPage.prefab";var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                _font=ResolveChineseFont();
                _root=root;var binding=root.GetComponent<EUIBinding>();_entries=EUIBindingEditorUtility.GetBindingSnapshot(binding).Entries;
                root.GetComponent<CanvasScaler>().referenceResolution=new Vector2(1280,720);root.GetComponent<CanvasScaler>().matchWidthOrHeight=1;
                var panel=root.transform.Find("Animator/EUISafeArea/Center/PanelBg");
                SIZES.Clear();SIZES[panel]=new Vector2(1080,620);
                var constraint=panel.GetComponent<EUIConstrainedPanel>();using(var so=new SerializedObject(constraint)){so.FindProperty("_maximumSize").vector2Value=new Vector2(1080,620);so.ApplyModifiedPropertiesWithoutUndo();}
                var frame=panel.Find("FrameRateSettings") as RectTransform;if(frame!=null){frame.anchorMin=frame.anchorMax=new Vector2(.5f,.5f);frame.pivot=new Vector2(.5f,.5f);frame.anchoredPosition=new Vector2(-180,-40);frame.sizeDelta=new Vector2(650,420);}
                if(panel.Find("HiddenObjectVolume")!=null)throw new InvalidOperationException("设置已经适配，拒绝重复新增");
                var volume=Rect("HiddenObjectVolume",panel,740,125,290,350);
                Text("AudioTitle",volume,"声音",0,292,290,50,30,CREAM);
                foreach(string kind in new[]{"Music","Sound"})
                {
                    int y=kind=="Music"?205:95;Text(kind+"Label",volume,kind=="Music"?"音乐":"音效",0,y+40,280,40,23,CREAM);
                    var back=Box(kind,volume,0,y,260,30,new Color(.1f,.2f,.3f),true);var slider=back.gameObject.AddComponent<Slider>();
                    var fill=Box("Fill",back.transform,0,0,260,30,MINT);var handle=Box("Handle",back.transform,0,-6,22,42,CREAM);
                    fill.rectTransform.sizeDelta=Vector2.zero;fill.rectTransform.anchoredPosition=Vector2.zero;
                    handle.rectTransform.pivot=new Vector2(.5f,.5f);handle.rectTransform.sizeDelta=new Vector2(22,12);handle.rectTransform.anchoredPosition=Vector2.zero;
                    slider.fillRect=fill.rectTransform;slider.handleRect=handle.rectTransform;slider.targetGraphic=handle;slider.minValue=0;slider.maxValue=1;Bind(kind,slider);
                }
                EUIBindingEditorUtility.SetBindings(binding,_entries);using(var so=new SerializedObject(binding)){so.FindProperty("clickMaskToClose").boolValue=false;so.ApplyModifiedPropertiesWithoutUndo();}
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);_root=null;_entries=null;}
            if(!EUIBindingCodeGenUtility.TryRegenerateCode(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<EUIBinding>(),out var error))throw new InvalidOperationException(error);
        }
        #endregion
    }
}
