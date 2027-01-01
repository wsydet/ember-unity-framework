using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>按来源注册一次，默认 B。仅支持无修饰字母，保留 H。业务按键、弹窗或文本冲突时返回 true。</summary>
    public interface IEmberWorkspaceShortcut
    {
        KeyCode WhiteKey { get; }
        bool Conflicts(KeyCode key);
    }

    /// <summary>可选世界能力。同一制作请求内，显示目标缺席时返回零，换目标时递增。仍须保持 Current 和隔离有效。</summary>
    public interface IEmberMakingDisplayTarget
    {
        long DisplayGeneration { get; }
    }

    internal sealed class EmberDisplayKey
    {
        #region 内部参数
        private KeyCode _held;
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal void Reset() => _held=KeyCode.None;

        internal bool Consume(KeyCode key,EventType type,EventModifiers modifiers,KeyCode binding,
            bool focused,bool text,bool composing,int hot,Action toggle)
        {
            if (!focused) { Reset(); return false; }
            if (key==KeyCode.None) return false;
            if (_held==key)
            {
                if (type==EventType.KeyUp) Reset();
                return true;
            }
            if (type!=EventType.KeyDown || key!=binding || text || composing || hot!=0 ||
                (modifiers&(EventModifiers.Control|EventModifiers.Alt|EventModifiers.Command|EventModifiers.Shift))!=0)
                return false;
            _held=key;
            toggle();
            return true;
        }
        #endregion
    }

    public sealed partial class EmberMakingSession
    {
        internal bool DisplayCurrent => !_disposed && Canvas.Making==this && Owns(_request) && (Following ? Isolated && _game.RoomValid : Live());
        internal long DisplayTarget => _world.Busy || _pendingFrame ||
            Phase is EmberMakingPhase.Publishing or EmberMakingPhase.Retrying ? 0 :
            (_world as IEmberMakingDisplayTarget)?.DisplayGeneration??1;
        internal void DisplayWorld(bool white)
        {
            using var timing=EmberWorkspaceTiming.Measure("Game.Display",RequestId);
            _world.Display(Canvas.WorldScope(Independent,Phase),white);
        }
    }

    public sealed partial class EmberRoomCanvas
    {
        #region 内部参数
        private List<IDisposable> _displayLeases=new();
        private EmberWorkspace.Registration[] _displayEntries=Array.Empty<EmberWorkspace.Registration>();
        private long _displayGeneration,_displayGame,_displayBinding;
        private bool _displayBusy,_pendingDisplay;
        private bool _appliedWhite,_appliedPalette;
        internal bool HasPalette => EmberWorkspace.Active && EmberWorkspace.For(Source).Any(x=>!x.PaletteFailed && x.Supports<IEmberWorkspacePalette>());
        internal bool NeedsDisplay => _pendingDisplay || _displayGeneration==0 || _appliedPalette!=HasPalette;

        internal Scope WorldScope(bool independent,EmberMakingPhase phase) =>
            (independent?HasPalette:phase==EmberMakingPhase.Editing)?Scope:new Scope();
        internal string DisplayTitle
        {
            get
            {
                var key=Shortcut();
                return (White?"白盒":"美术")+(key==KeyCode.None?"":" "+key)+(_pendingDisplay?" …":"");
            }
        }
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private KeyCode Shortcut()
        {
            if (!EmberWorkspace.Active) return KeyCode.B;
            var entries=EmberWorkspace.For(Source).Where(x=>x.Supports<IEmberWorkspaceShortcut>()).ToArray();
            if (entries.Length==0) return KeyCode.B;
            KeyCode key=KeyCode.None;
            return entries.Length==1 && entries[0].Invoke<IEmberWorkspaceShortcut>("Shortcut",x=>
            {
                key=x.WhiteKey;
                return key is >=KeyCode.A and <=KeyCode.Z and not KeyCode.H && !x.Conflicts(key);
            })?key:KeyCode.None;
        }

        private void ReleaseDisplay()
        {
            _displayEntries=Array.Empty<EmberWorkspace.Registration>();
            var errors=new List<Exception>();
            while (_displayLeases.Count!=0)
            {
                int i=_displayLeases.Count-1;
                var lease=_displayLeases[i];
                _displayLeases.RemoveAt(i);
                try { lease.Dispose(); }
                catch (Exception e) { errors.Add(e); }
            }
            if (errors.Count!=0) throw new AggregateException(errors);
        }

        private void ChangeDisplay(bool value,bool force)
        {
            var making=Making;
            long generation=making?.DisplayTarget??1;
            long game=making?.GameBinding??0;
            if (!force && generation>0 && !_pendingDisplay && _displayGeneration==generation &&
                _displayGame==game && !EmberWorkspace.Active && !_appliedPalette && _displayEntries.Length==0 && value==_appliedWhite) return;
            ChangeTarget(value,force,generation,game,making==null?null:making.DisplayWorld,
                ()=>Making==making && (making==null || making.DisplayCurrent &&
                    making.GameBinding==game && making.DisplayTarget==generation));
        }

        internal void ChangeTarget(bool value,bool force,long generation,long game,Action<bool> world,Func<bool> current)
        {
            if (_displayBusy) throw new InvalidOperationException("显示切换正在执行");
            _displayBusy=true;
            try
            {
                var making=Making;
                Require();
                if (!current() || generation>0 && generation<_displayGeneration)
                    throw new InvalidOperationException("显示目标已过期");
                if (generation<=0)
                {
                    White=value;
                    _pendingDisplay=true;
                    return;
                }
                var entries=EmberWorkspace.Active?EmberWorkspace.For(Source)
                    .Where(x=>x.Supports<IEmberWorkspaceDisplay>()).ToArray():Array.Empty<EmberWorkspace.Registration>();
                var window=making?.View?.Bound==true?making.View.Window:Workbench;
                var context=entries.Length!=0 && window?Workspace?.Context(window):null;
                long binding=context?.Stamp.Binding??0;
                // 仅 Palette 的注册不在显示租约列表内，切换策略时也必须重放 World.Display。
                bool palette=HasPalette;
                bool changed=force || palette!=_appliedPalette || _pendingDisplay || _displayGeneration!=generation || _displayGame!=game ||
                    binding!=_displayBinding || !_displayEntries.SequenceEqual(entries);
                if (!changed && value==_appliedWhite) return;
                bool previous=!changed && _appliedWhite;
                bool valid=true,synchronized=false;
                void Check()
                {
                    // 失效后本次事务不得再次进入旧世界，即使检查回调随后又报告可用。
                    valid=false;
                    Require();
                    if (!current() ||
                        context!=null && Workspace.Context(window)?.Stamp.Binding!=binding)
                        throw new InvalidOperationException("显示目标已变化");
                    valid=true;
                }
                void Apply(bool white,bool extensions)
                {
                    ReleaseDisplay();
                    Check();
                    if (white && (_pendingDisplay || force || generation!=_displayGeneration))
                        Display.SetWhite(false);
                    Display.SetWhite(white);
                    Check();
                    world?.Invoke(white);
                    Check();
                    if (extensions && context!=null)
                        foreach (var entry in entries)
                        {
                            _displayLeases.Add(entry.Apply(context,white));
                            Check();
                            if (entries.Any(x=>!x.Active)) throw new InvalidOperationException("显示扩展已注销");
                        }
                    _appliedWhite=White=white;
                    _appliedPalette=palette;
                    _displayEntries=entries;
                    _displayGeneration=generation;
                    _displayGame=game;
                    _displayBinding=binding;
                    _pendingDisplay=false;
                    synchronized=true;
                }
                try
                {
                    if (value) ReleaseTemporary();
                    Apply(value,value || _appliedWhite);
                }
                catch (Exception failure) when (valid)
                {
                    try { Apply(previous,previous); }
                    catch (Exception recovery) when (valid)
                    {
                        try { Apply(false,false); }
                        catch (Exception final) { throw new AggregateException(failure,recovery,final); }
                        throw new AggregateException(failure,recovery);
                    }
                    throw;
                }
                finally
                {
                    if (!synchronized)
                    {
                        // 失效时只释放本地资源，下次有效 Tick 必须重放，即使代次没有改变。
                        _pendingDisplay=true;
                        try { ReleaseDisplay(); }
                        finally { Display.SetWhite(false); }
                    }
                }
            }
            finally { _displayBusy=false; }
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal bool DisplayInput(EmberDisplayKey keys,KeyCode code,EventType type,EventModifiers modifiers,
            bool focused,bool text=false)
        {
            if (type is not (EventType.KeyDown or EventType.KeyUp)) return false;
            return keys.Consume(code,type,modifiers,Shortcut(),focused && EditorApplication.isFocused,
                text || EditorGUIUtility.editingTextField || FieldName!=null,
                !string.IsNullOrEmpty(UnityEngine.Input.compositionString),GUIUtility.hotControl,ToggleDisplay);
        }

        internal void ToggleDisplay()
        {
            using var host=new EmberLevelEditSession.HostScope(Session);
            try { SetWhite(!White); }
            catch (Exception e) { Notice("切换显示失败 · "+e.Message,MessageType.Error); }
            _paint();
        }

        internal void RestoreDisplay(bool white)
        {
            White=white;
            RefreshDisplay(true);
        }

        internal void RefreshDisplay(bool force=false)
        {
            try { ChangeDisplay(White,force); }
            catch (Exception e) { Notice("同步显示失败 · "+e.Message,MessageType.Error); }
        }

        internal void EndDisplay(bool original)
        {
            try { ReleaseDisplay(); }
            finally
            {
                _pendingDisplay=false;
                _displayGeneration=0;
                _appliedWhite=_appliedPalette=false;
                White=original;
                Display.SetWhite(false);
            }
        }
        #endregion
    }
}
