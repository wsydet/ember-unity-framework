using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>Editor 主线程。注册归具体来源实例所有，同名来源重建须重新注册。</summary>
    public interface IEmberWorkspaceRegistration : IDisposable
    {
        bool Active { get; }
        EmberWorkspaceResult LastFailure { get; }
        bool Supports<T>() where T:class;
    }

    public static class EmberWorkspace
    {
        #region 内部参数
        public const int VERSION=1;
        private static readonly List<Registration> Entries=new();
        private static long _serial;
        private static bool _shuttingDown;
        internal static long NextBinding() => ++_serial;
        internal static bool Active => Entries.Count!=0;
        internal static Registration[] For(IEmberWorkbenchSource source) =>
            Entries.Where(x=>ReferenceEquals(x.Source,source)).ToArray();
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        static EmberWorkspace()
        {
            AssemblyReloadEvents.beforeAssemblyReload+=Shutdown;
            EditorApplication.quitting+=Shutdown;
        }

        private static void Shutdown()
        {
            _shuttingDown=true;
            foreach (var entry in Entries.ToArray()) entry.Dispose();
        }

        internal static void CheckSources()
        {
            using var batch=Core.Editor.EmberExtensionProject.BeginCheckBatch();
            foreach (var entry in Entries.ToArray())
                if (!entry.Active) entry.Dispose();
        }

        private sealed class Release : IDisposable
        {
            internal Action action;
            public void Dispose()
            {
                var release=action;
                action=null;
                release?.Invoke();
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public static IEmberWorkspaceRegistration Register(IEmberWorkbenchSource source,string id,object extension,
            int version=VERSION,int order=0)
        {
            if (_shuttingDown || version!=VERSION || string.IsNullOrWhiteSpace(id) ||
                source==null || !ReferenceEquals(EmberLevelAdapters.Get(source.Id),source) ||
                extension is not (IEmberWorkspaceObserver or IEmberWorkspacePanel or IEmberWorkspaceFrames
                    or IEmberWorkspaceShortcut or IEmberWorkspaceDisplay or IEmberWorkspacePick) || For(source).Any(x=>x.Id==id))
                throw new InvalidOperationException("工作区扩展身份、能力、版本无效或 ID 重复");
            var entry=new Registration(source,id,extension,order);
            if (!Active) EditorApplication.update+=CheckSources;
            Entries.Add(entry);
            Entries.Sort((a,b)=>a.Order==b.Order?string.CompareOrdinal(a.Id,b.Id):a.Order.CompareTo(b.Order));
            EmberWorkbenchSession.Shared.RefreshPanels();
            return entry;
        }

        internal sealed class Registration : IEmberWorkspaceRegistration
        {
            internal readonly string Id;
            internal readonly int Order;
            internal IEmberWorkbenchSource Source { get; private set; }
            internal object Extension { get; private set; }
            public EmberWorkspaceResult LastFailure { get; private set; }
            internal int InvocationFailures { get; private set; }
            internal bool PaletteFailed;
            public bool Active => Source!=null && ReferenceEquals(EmberLevelAdapters.Get(_adapter),Source);
            public bool Supports<T>() where T:class => Active && Extension is T &&
                !(PaletteFailed && (typeof(T)==typeof(IEmberWorkspacePanel) ||
                    typeof(T)==typeof(IEmberWorkspacePalette) || typeof(T)==typeof(IEmberWorkspaceDrop)));
            private readonly string _adapter;
            private readonly Dictionary<long,EmberWorkspaceContext> _bound=new();
            private readonly Dictionary<IDisposable,long> _displays=new();
            private bool _notifying;
            private Action _afterNotify;

            internal Registration(IEmberWorkbenchSource source,string id,object extension,int order)
            {
                Source=source; _adapter=source.Id; Id=id; Extension=extension; Order=order;
            }

            internal bool Invoke<T>(string stage,Func<T,bool> work) where T:class
            {
                if (!Supports<T>() || Extension is not T target) return false;
                using var isolated=new EmberLevelEditSession.HostScope(null);
                try { return work(target) && Active; }
                catch (ExitGUIException) { throw; }
                catch (Exception e)
                {
                    InvocationFailures++;
                    LastFailure=new EmberWorkspaceResult(stage,Id+" · "+e.Message);
                    return false;
                }
            }

            internal IDisposable Apply(EmberWorkspaceContext context,bool white)
            {
                IDisposable lease=null;
                if (!Invoke<IEmberWorkspaceDisplay>("Display",x=>(lease=x.Apply(context,white))!=null))
                {
                    lease?.Dispose();
                    throw new InvalidOperationException(LastFailure.Reason??"显示扩展已失效或没有返回恢复句柄");
                }
                var handle=new Release();
                handle.action=()=>
                {
                    _displays.Remove(handle);
                    using var isolated=new EmberLevelEditSession.HostScope(null);
                    lease.Dispose();
                };
                _displays.Add(handle,context.Stamp.Binding);
                return handle;
            }

            private void Restore(long? binding=null)
            {
                foreach (var pair in _displays.ToArray())
                {
                    if (binding.HasValue && pair.Value!=binding.Value) continue;
                    try { pair.Key.Dispose(); }
                    catch (Exception e) { LastFailure=new EmberWorkspaceResult("Release",Id+" · "+e.Message); }
                }
            }

            internal void Notify(EmberWorkspaceContext context,EmberWorkspaceEvent change,
                EmberWorkspaceAction? action=null,EmberWorkspaceResult result=default,bool revoked=false)
            {
                bool releasing=change is EmberWorkspaceEvent.Destroyed or EmberWorkspaceEvent.Unbound;
                long binding=context.Stamp.Binding;
                if (releasing) Restore(binding);
                if (Extension is not IEmberWorkspaceObserver observer) return;
                if (releasing)
                {
                    // Tick、关窗和来源检查都可能先到。先认领终止通知，避免回调中重复注销。
                    if (!_bound.Remove(binding)) return;
                    revoked|=Source!=null && !Active;
                    if (_notifying)
                    {
                        _afterNotify+=()=>Deliver(observer,context,change,action,result,revoked);
                        return;
                    }
                }
                else
                {
                    if (_notifying || !Active) return;
                    if (!_bound.ContainsKey(binding) && change is not (EmberWorkspaceEvent.Bound or EmberWorkspaceEvent.Rebound))
                        return;
                    _bound[binding]=context;
                }
                Deliver(observer,context,change,action,result,revoked);
            }

            private void Deliver(IEmberWorkspaceObserver observer,EmberWorkspaceContext context,
                EmberWorkspaceEvent change,EmberWorkspaceAction? action,EmberWorkspaceResult result,bool revoked)
            {
                using var isolated=new EmberLevelEditSession.HostScope(null);
                _notifying=true;
                try
                {
                    if (revoked) Report(EmberWorkspaceEvent.Revoked,new EmberWorkspaceResult("Revoked","工作区授权已失效"));
                    Report(change,result.Stage==null?new EmberWorkspaceResult(change.ToString()):result);
                }
                finally
                {
                    _notifying=false;
                    var pending=_afterNotify;
                    _afterNotify=null;
                    pending?.Invoke();
                }

                void Report(EmberWorkspaceEvent kind,EmberWorkspaceResult info)
                {
                    try { observer.Changed(context,kind,action,info); }
                    catch (Exception e) { LastFailure=new EmberWorkspaceResult("Observer",Id+" · "+e.Message); }
                }
            }

            internal bool Bound(long binding) => _bound.ContainsKey(binding);

            public void Dispose()
            {
                if (!Entries.Remove(this)) return;
                if (!EmberWorkspace.Active) EditorApplication.update-=CheckSources;
                bool revoked=!Active;
                Source=null;
                foreach (var context in _bound.Values.ToArray())
                    Notify(context,EmberWorkspaceEvent.Destroyed,revoked:revoked);
                _bound.Clear();
                Restore();
                Extension=null;
                EmberWorkbenchSession.Shared.ReleaseCommands(this);
                EmberWorkbenchSession.Shared.RefreshPanels();
            }
        }
        #endregion
    }
}
