using System;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Trial=Ember.LevelAuthoring.Editor.EmberLevelTrialSession;

namespace Ember.LevelAuthoring.Tests
{
    /// <summary>显式调用，临时原生对象持有跨域测试监护，仅接管初始配置缺失的干净编辑现场。</summary>

    internal sealed class EmberMakingReloadTests : ScriptableObject
    {
        private static readonly string Domain=Guid.NewGuid().ToString("N");
        private static EmberExtensionTestScope _scope;
        [SerializeField] private string output,config,expected,stage,slot,path,id,domain,mode,failure,other,source;
        [SerializeField] private double deadline;
        [SerializeField] private EmberLevelWorkbench window;
        [SerializeField] private bool changed;
        [SerializeField] private int frames;

        private void OnEnable()
        {
            OnDisable();
            EditorApplication.playModeStateChanged+=Record;
            EditorApplication.update+=Watch;
        }

        private void OnDisable()
        {
            EditorApplication.update-=Watch;
            EditorApplication.playModeStateChanged-=Record;
        }

        private void Record(PlayModeStateChange state)
        {
            if (!string.IsNullOrEmpty(output)) Log(state+" option="+EditorSettings.enterPlayModeOptions);
        }
        private void Log(string text)=>File.AppendAllText(Path.Combine(output,"trace.txt"),Domain+" "+stage+" "+text+"\n");

        public static void Begin(string folder,string scenario)
        {
            ApplyTransaction.CheckPath(folder);
            if (!Path.GetFullPath(folder).StartsWith(Path.GetFullPath(".utmp")+Path.DirectorySeparatorChar) ||
                Directory.Exists(folder) || Trial.Active || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || !EditorSettings.enterPlayModeOptionsEnabled ||
                (int)EditorSettings.enterPlayModeOptions!=1 || File.Exists(EmberExtensionProject.ConfigurationPath) ||
                UnityEngine.SceneManagement.SceneManager.sceneCount!=1 || UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty ||
                Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Any() ||
                Resources.FindObjectsOfTypeAll<EmberMakingReloadTests>().Any() ||
                Resources.FindObjectsOfTypeAll<EmberMakingTransfer>().Any()) throw new InvalidOperationException("测试现场不可用");
            ApplyTransaction.Ready();
            Directory.CreateDirectory(folder);
            var t=CreateInstance<EmberMakingReloadTests>();
            t.hideFlags=HideFlags.HideAndDontSave;
            t.output=folder;
            t.mode=scenario;
            t.stage="armed";
            t.domain=Domain;
            t.config=EmberExtensionProject.ConfigurationPath;
            t.deadline=EditorApplication.timeSinceStartup+65;
            t.Log("original 1 config absent");
        }

        private void Watch()
        {
            if (!this || string.IsNullOrEmpty(output)) { OnDisable(); return; }
            try { Step(); }
            catch (Exception ex)
            {
                if (!this) return;
                if (stage=="abort") { OnDisable(); throw; }
                failure=ex+" "+Trial.LastError;
                stage="abort";
                try { Log(failure); }
                finally
                {
                    if (Trial.Active && !string.IsNullOrEmpty(id) && Trial.Request?.requestId==id) Trial.Stop(id);
                    else if (mode=="ordinary" && !Trial.Active && EditorApplication.isPlaying)
                        EditorApplication.isPlaying=false;
                }
            }
        }
        private void Step()
        {
            if (stage=="abort")
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode && !Trial.Active) Finish();
                return;
            }
            if (EditorApplication.timeSinceStartup>deadline) throw new TimeoutException(Trial.LastError);
            if (EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            var making=Trial.Making;
            using var host=making?.Host();
            switch (stage)
            {
                case "armed":
                    Assert.IsFalse(File.Exists(config));
                    _scope=new EmberExtensionTestScope(EmberExtensionProject.LevelAuthoring,EmberExtensionProject.LevelTrial);
                    expected=ApplyTransaction.Stamp(config);
                    Log("guard installed "+expected);
                    changed=true;
                    EditorSettings.enterPlayModeOptions=0;
                    Log("live enabled="+EditorSettings.enterPlayModeOptionsEnabled+" option="+(int)EditorSettings.enterPlayModeOptions);
                    if (mode=="dry") { Finish(); return; }
                    stage="start";
                    break;
                case "start":
                    Assert.Zero((int)EditorSettings.enterPlayModeOptions);
                    if (mode=="ordinary")
                    {
                        Assert.IsEmpty(SessionState.GetString("Ember.LevelAuthoring.Trial",""));
                        SessionState.SetString("Ember.LevelAuthoring.Trial","{\"making\":true,\"request\":{\"requestId\":\"forged\"}}");
                        stage="play";
                        EditorApplication.isPlaying=true;
                        return;
                    }
                    EmberLevelWorkbench.Open();
                    window=Resources.FindObjectsOfTypeAll<EmberLevelWorkbench>().Single();
                    window.OpenExample();
                    var sample=(EmberWorkbenchSample)window.Current.Source;
                    sample.SelectHost(EmberWorkbenchSample.Hosts().First().id);
                    var key=sample.Rooms[1].key;
                    slot="probe-"+Guid.NewGuid().ToString("N");
                    window.Current.Jump(key,slot);
                    path=EmberLevelDraftStore.DraftPath(key,slot);
                    other=ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(key,"main"));
                    source=window.Current.Edit.MakingSource();
                    Assert.IsFalse(File.Exists(path));
                    Trial.StartMaking(window.Current,new Vector2(4,4));
                    id=Trial.Request.requestId;
                    Log(id+" "+slot+" source="+source+" other="+other);
                    if (mode=="fault") window.Transfer.signature="mismatch";
                    if (mode=="swap") window.Transfer.adapter="mismatch";
                    stage="play";
                    break;
                case "play":
                    if (!EditorApplication.isPlaying) break;
                    Assert.AreNotEqual(domain,Domain);
                    if (mode=="ordinary")
                    {
                        Assert.IsFalse(Trial.Active);
                        Assert.IsNull(making);
                        Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberMakingTransfer>());
                        if (++frames<5) return;
                        Assert.IsEmpty(SessionState.GetString("Ember.LevelAuthoring.Trial",""));
                        Log("ordinary no making, forged request ignored");
                        stage="return";
                        EditorApplication.isPlaying=false;
                        return;
                    }
                    if (mode is "fault" or "swap")
                    {
                        Assert.IsFalse(making?.Phase==EmberMakingPhase.Running);
                        return;
                    }
                    if (making?.Phase!=EmberMakingPhase.Running) return;
                    Assert.AreEqual(id,making.RequestId);
                    Assert.IsTrue(window.Transfer.claimed);
                    Assert.Catch(()=>new EmberMakingSession(window.Transfer));
                    Log("replay denied isolation="+making.World.Store.Identity);
                    stage="running";
                    break;
                case "running":
                    Shot("running");
                    making.ToggleEdit();
                    stage="edit";
                    break;
                case "edit":
                    Shot("paused");
                    var edit=making.Canvas.Edit;
                    Assert.AreEqual(slot,edit.Slot);
                    edit.Commit(edit.Preview(new Command(edit){operationId="step",ids=new[]{"独立方块"},to=Vector2.right}));
                    stage="publish";
                    break;
                case "publish":
                    if (making.Phase==EmberMakingPhase.Publishing) return;
                    Assert.AreEqual(14,making.Canvas.Edit.Snapshot().Get("独立方块").anchor.x);
                    Log("cursor "+making.Canvas.Edit.MakingStamp());
                    Shot("moved");
                    making.Retry();
                    stage="retry";
                    break;
                case "retry":
                    Assert.AreEqual(id,making.RequestId);
                    Shot("retry");
                    var store=making.World.Store;
                    var view=making.View.Window;
                    stage="return";
                    Trial.Stop(id);
                    Assert.IsFalse(store.IsIsolated);
                    Assert.IsNull(Trial.Making);
                    Assert.IsNull(UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.IMGUIContainer>(view.rootVisualElement,"EmberMaking"));
                    Log("released store view owner hot="+GUIUtility.hotControl);
                    break;
            }
            if (stage=="play" && mode!="ordinary" && !EditorApplication.isPlayingOrWillChangePlaymode && !Trial.Active)
            {
                if (mode is not ("fault" or "swap")) throw new InvalidOperationException("unexpected exit "+Trial.LastError);
                Assert.IsFalse(File.Exists(path));
                StringAssert.Contains(mode=="fault"?"制作凭据复核失败":"移交来源或授权变更",Trial.LastError);
                Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberMakingTransfer>());
                Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberSampleIsolation>());
                Log("refused "+Trial.LastError);
                Finish();
                return;
            }
            if (stage!="return" || Trial.Active || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberMakingTransfer>());
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<EmberSampleIsolation>());
            if (mode!="ordinary")
            {
                var c=window.Current;
                Assert.AreEqual(slot,c.Edit.Slot);
                Assert.AreEqual(1,c.Edit.Cursor);
                Assert.AreEqual(source,c.Edit.MakingSource());
                Assert.AreEqual(other,ApplyTransaction.Stamp(EmberLevelDraftStore.DraftPath(c.Key,"main")));
                Log("reopen "+c.Edit.MakingStamp()+" other and source unchanged");
                EmberMakingGameTests.Shot(output,window,c,"returned");
            }
            Finish();
        }

        private void Shot(string name)
        {
            var m=Trial.Making;
            EmberMakingGameTests.Shot(output,m.View.Window,m.Canvas,name);
            Log(m.Title);
        }

        private void Finish()
        {
            try
            {
                if (window) window.Close();
                if (string.IsNullOrEmpty(failure) && path!=null && File.Exists(path) && !File.Exists(Codec.Root+"/pending.json"))
                    File.Delete(path);
            }
            finally
            {
                try
                {
                    if (changed && (int)EditorSettings.enterPlayModeOptions==0)
                        EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
                    if (expected!=null && ApplyTransaction.Stamp(config)==expected)
                    {
                        if (_scope!=null) _scope.Dispose();
                        else { File.Delete(config); EmberExtensionTestScope.Refresh(); }
                    }
                    if (File.Exists(config) || !EditorSettings.enterPlayModeOptionsEnabled || (int)EditorSettings.enterPlayModeOptions!=1) failure="config conflict";
                    Log((string.IsNullOrEmpty(failure)?"PASS":"FAIL")+" active="+Trial.Active+" play="+EditorApplication.isPlaying+" config="+
                        File.Exists(config)+" option="+(int)EditorSettings.enterPlayModeOptions+" last="+Trial.LastError);
                }
                finally { _scope=null; DestroyImmediate(this); }
            }
        }
    }
}
