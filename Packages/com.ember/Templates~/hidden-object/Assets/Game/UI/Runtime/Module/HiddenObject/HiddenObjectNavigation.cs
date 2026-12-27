using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Ember.Audio;
using Ember.Basic;
using Ember.Core;
using Ember.UI;
using Ember.UIExtension;
using Game.HiddenObject;
using Game.Input;
using Game.Module.Guide;
using UnityEngine;

namespace Game.UI
{
    internal sealed class HiddenObjectMainRequest { }
    internal static class HiddenObjectNavigation
    {
        private static bool _navigating;
        private static int _epoch;
        private static HiddenObjectStartRequest _briefing;
        private static CancellationTokenSource _preparation;
        private static object _preparationOwner;
        internal static string LastError = "";
        internal static bool Navigating => _navigating;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginRun()
        { _epoch++; _preparation?.Cancel();_preparation=null;_preparationOwner=null;_briefing?.Cancel(); _briefing=null; _navigating=false; LastError=""; }
        internal static void Initialize()
        {
            HiddenObjectPlan.ResourcesChanged-=ResourcesChanged;HiddenObjectPlan.ResourcesChanged+=ResourcesChanged;
            // GameInitState owns the input service's single transition binding.
            EmberAudioManager.Instance.SetBGMVolume(PlayerPrefs.GetFloat(Game.HiddenObject.HiddenObjectProfile.SettingsKey("Music"),.8f));
            EmberAudioManager.Instance.SetSFXVolume(PlayerPrefs.GetFloat(Game.HiddenObject.HiddenObjectProfile.SettingsKey("Sound"),1f));
        }
        internal static async UniTask StartAsync(string levelId,int? seed=null,object owner=null,Func<bool> isCurrent=null,HiddenObjectEntryOptions options=null)
        {
            if(_navigating||_briefing!=null||!GameLauncher.Instance.Fsm.Is<MainState>()||GameLauncher.Instance.Fsm.IsTransitioning)return;
            var progress=HiddenObjectProgressModule.Instance;
            if(!progress.CanEnter(levelId,out string reason)){LastError=reason;return;}
            LastError="";_navigating=true;int epoch=_epoch;
            var preparation=new CancellationTokenSource();_preparation=preparation;_preparationOwner=owner;
            try
            {
                var level=progress.Chapters.Find(levelId);
                var presentation=new HiddenObjectEntryPresentation(options?.WindowSettings??level.PlayableWindow,options?.WindowFactory);
                HiddenObjectWindowSnapshot window=null;
                if(level.LayoutMode==HiddenObjectLayoutMode.AdaptiveLegacy)
                {
                    window=HiddenObjectWindowSnapshot.Resolve(level,options,new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,0));
                    options=new HiddenObjectEntryOptions(options?.ScrollMode,null,options?.Region,options?.WindowSettings,options?.WindowFactory,options?.WindowPreflight,window);
                }
                int actualSeed=seed??HiddenObjectSeedSource.Next();
                var plan=await HiddenObjectPlan.GenerateAsync(level,actualSeed,options,preparation.Token);
                if(window!=null)
                {
                    var currentContext=new HiddenObjectWindowContext(new Vector2(Screen.width,Screen.height),Screen.safeArea,0,0);
                    var currentWindow=HiddenObjectWindowSnapshot.Resolve(level,options,currentContext);
                    if(!window.Matches(currentContext,currentWindow.Window))throw new HiddenObjectDiagnostic("ViewportPreflightStale",level.Id,"window/preflight","生成期间Display/SafeArea或来源版本已变化，请明确重新开始");
                }
                if(epoch!=_epoch||preparation.IsCancellationRequested||!ReferenceEquals(_preparation,preparation)||isCurrent!=null&&!isCurrent()||!GameLauncher.Instance.Fsm.Is<MainState>()||!progress.CanEnter(levelId,out _))return;
                _preparation=null;_preparationOwner=null;_navigating=false;
                PrepareBriefing(plan,presentation);
            }
            catch(OperationCanceledException){if(epoch==_epoch)LastError="关卡准备已取消。";}
            catch(Exception error){if(epoch==_epoch)LastError="无法准备关卡："+error.Message;}
            finally{if(epoch==_epoch&&ReferenceEquals(_preparation,preparation)){_preparation=null;_preparationOwner=null;_navigating=false;}preparation.Dispose();}
        }
        internal static void CancelPreparation(object owner)
        {
            if(_preparation==null||!ReferenceEquals(owner,_preparationOwner))return;
            _preparation.Cancel();_preparation=null;_preparationOwner=null;_navigating=false;
        }
        private static void ResourcesChanged()
        {
            if(!Application.isPlaying)return;
            try{_briefing?.Plan.ValidateResources();HiddenObjectWorld.Current?.Session.Plan.ValidateResources();}
            catch(Exception error){LastError=error.Message;var session=HiddenObjectWorld.Current?.Session;if(session!=null)ReturnAsync(session,false).Forget();else if(_briefing!=null&&!_briefing.IsConfirmed)CancelBriefing(_briefing,true);}
        }
        private static void PrepareBriefing(HiddenObjectPlan plan,HiddenObjectEntryPresentation presentation=null)
        {
            plan.ValidateResources();
            if(!HiddenObjectProgressModule.Instance.CanEnter(plan.LevelId,out string reason)){LastError=reason;return;}
            var request=new HiddenObjectStartRequest(plan,presentation);_briefing=request;
            EmberDebug.LogFlow("Game.HiddenObject","briefing prepared request="+request.Id+" level="+plan.LevelId+" seed="+plan.Seed+" plan="+plan.PlanHash);
            EUIManager.Instance.ShowMainPage(GamePages.EUIHiddenObjectBriefingPage,request,isCurrent:()=>IsBriefingCurrent(request)&&GameLauncher.Instance.Fsm.Is<MainState>());
        }
        internal static bool IsBriefingCurrent(HiddenObjectStartRequest request)
            => request!=null&&ReferenceEquals(_briefing,request)&&!request.IsCancelled;
        internal static void CancelBriefing(HiddenObjectStartRequest request,bool returnToChapters)
        {
            if(!IsBriefingCurrent(request)||request.IsConfirmed)return;
            request.Cancel();_briefing=null;
            EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectBriefingPage);
            if(returnToChapters&&GameLauncher.Instance.Fsm.Is<MainState>())Chapters();
        }
        private static bool ConfirmCurrent(HiddenObjectStartRequest request,Action<HiddenObjectStartRequest,bool> cancel)
        {
            try{return request.TryConfirm();}
            catch(HiddenObjectDiagnostic error)
            {
                LastError="关卡配置已变化，请重新选择关卡。"+error.Message;
                cancel(request,true);
                return false;
            }
        }
        internal static async UniTask ConfirmAsync(HiddenObjectStartRequest request)
        {
            if(_navigating||!IsBriefingCurrent(request)||!GameLauncher.Instance.Fsm.Is<MainState>()||GameLauncher.Instance.Fsm.IsTransitioning)return;
            if(!ConfirmCurrent(request,CancelBriefing))return;
            _navigating=true;int epoch=_epoch;
            EmberDebug.LogFlow("Game.HiddenObject","briefing confirmed request="+request.Id+" frame="+Time.frameCount);
            try
            {
                var result=await GameLauncher.Instance.Fsm.RequestTransitionTo<GameplayState>(request).Completion;await UniTask.SwitchToMainThread();
                if(epoch!=_epoch)return;
                if(result.Status!=EmberTransitionStatus.Completed)
                {
                    LastError=result.Status==EmberTransitionStatus.Cancelled?"入场已取消，请重新选择关卡。":"关卡暂时无法进入，请重试。";
                    if(GameLauncher.Instance.Fsm.Is<MainState>())
                    {
                        EUIManager.Instance.ClosePageByDef(GamePages.EUIHiddenObjectBriefingPage);
                        Chapters();
                    }
                }
            }
            finally{if(epoch==_epoch){if(ReferenceEquals(_briefing,request))_briefing=null;_navigating=false;}}
        }
        internal static async UniTask ReturnAsync(HiddenObjectSession session,bool restart)
        {
            if(_navigating||!HiddenObjectModule.Instance.IsCurrent(session)||!session.BeginNavigation())return;
            _navigating=true;int epoch=_epoch;var plan=session.Plan;var presentation=HiddenObjectWorld.Current?.EntryPresentation;
            try
            {
                var result=await GameLauncher.Instance.Fsm.RequestTransitionTo<MainState>(new HiddenObjectMainRequest()).Completion;await UniTask.SwitchToMainThread();
                if(epoch!=_epoch)return;
                if(result.Status!=EmberTransitionStatus.Completed)
                {if(HiddenObjectModule.Instance.IsCurrent(session))session.SetPause(HiddenObjectPause.Navigation,false);LastError="返回失败："+result.Status+" "+result.Error;return;}
            }
            finally{if(epoch==_epoch)_navigating=false;}
            if(restart&&epoch==_epoch)PrepareBriefing(plan,presentation);
        }
        internal static void Settings()
        {
            var world=HiddenObjectWorld.Current;world?.SampleClock();
            if(GameLauncher.Instance.Fsm.IsTransitioning)return;
            bool gameplay=GameLauncher.Instance.Fsm.Is<GameplayState>();
            if(gameplay||GameLauncher.Instance.Fsm.Is<MainState>())GameLauncher.Instance.Fsm.RequestPush<SettingsState>(gameplay?SettingsContext.Gameplay:SettingsContext.Main);
        }
        internal static void Tutorial(bool replay=false)
        {
            if(HiddenObjectWorld.Current==null||HiddenObjectWorld.Current.Session.Outcome!=HiddenObjectOutcome.Running)return;
            var guide=GuideModule.Instance;if(guide.IsGuiding)return;
            var config=Resources.Load<GuideConfig>("Config/HiddenObject/Tutorial");if(config==null)return;
            guide.Initialize(config);if(!replay&&guide.IsGuideFinished(77001))return;if(replay)guide.TestGuideId=77001;guide.Start();
        }
        internal static void Chapters() => EUIManager.Instance.ShowMainPage(GamePages.EUIHiddenObjectChapterPage,isCurrent:()=>GameLauncher.Instance.Fsm.Is<MainState>());
    }

    /// <summary>每个实例一个正式EUIItem owner；无池借用/异步图片，关闭后完整释放。</summary>
    internal sealed class HiddenObjectItemOwner : IDisposable
    {
        private readonly List<EUIItem> _items=new();
        private readonly List<GameObject> _instances=new();
        internal T Add<T>(RectTransform root,bool instantiate=false,Transform parent=null) where T:EUILogic
        {
            var go=instantiate?UnityEngine.Object.Instantiate(root.gameObject,parent,false):root.gameObject;
            if(instantiate)_instances.Add(go);
            if(!EUIItemFactory.TryCreate(go,out var item,out var error))throw new InvalidOperationException(error);
            _items.Add(item);item.Show();return (T)item.Logic;
        }
        public void Dispose()
        {foreach(var item in _items)item.Dispose();_items.Clear();foreach(var instance in _instances)if(instance!=null)UnityEngine.Object.Destroy(instance);_instances.Clear();}
    }
}
