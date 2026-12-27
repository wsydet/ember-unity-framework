using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ember.Core.Editor
{
    [Serializable]
    internal sealed class EmberScenePlayProof : IEmberSceneProofSource
    {
        const string Key = "Ember.SceneMode.Play", Generation = Key + ".Generation";
        static EmberScenePlayProof owner;
        public string signature, token, context;
        public int generation;

        internal static void Cancel()
        {
            SessionState.EraseString(Key);
            if (owner != null) EmberSceneModeBootstrap.Revoke(owner);
            owner = null;
        }

        internal static void Arm(string expected)
        {
            var r = EmberSceneModeService.Resolve();
            r.Check();
            if (expected != r.Signature) throw new InvalidOperationException("启动场景变化");
            if (r.State != SceneModeState.Ready) return;
            EmberSceneModeService.Validate(r,EmberBuildSceneRegistry.GetEffectiveScenes().Where(x=>x.enabled).Select(x=>x.path).ToArray());
            var ticket = new EmberScenePlayProof
            {
                generation = SessionState.GetInt(Generation,0) + 1,
                token = Guid.NewGuid().ToString("N"), signature = expected, context = EmberSceneModeService.Context()
            };
            SessionState.SetInt(Generation,ticket.generation);
            SessionState.SetString(Key,JsonUtility.ToJson(ticket));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            var json = SessionState.GetString(Key,"");
            Cancel();
            if (json == "") return;
            owner = JsonUtility.FromJson<EmberScenePlayProof>(json);
            EmberSceneModeBootstrap.RegisterProof(owner);
        }

        public EmberSceneProof Verify(GameLauncher launcher, EmberSceneModeConfig config)
        {
            if (owner != this || generation != SessionState.GetInt(Generation,0) || !launcher ||
                launcher.gameObject.scene != SceneManager.GetSceneAt(0) || context != EmberSceneModeService.Context())
                throw new InvalidOperationException("Play 代次或清单失效");
            owner = null;
            var r = EmberSceneModeService.Read(null,launcher,false);
            r.Check();
            if (r.Signature != signature || config != r.Proof.Config || launcher.gameObject.scene.path != r.Required[0])
                throw new InvalidOperationException("Play 证明错绑");
            r.Proof.Token = token;
            return r.Proof;
        }
    }
}
