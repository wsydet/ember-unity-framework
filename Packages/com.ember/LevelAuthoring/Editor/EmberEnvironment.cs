using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    [Serializable]
    public sealed class EmberEnvironmentKind
    {
        public string id, label, preset;
    }

    [Serializable]
    public sealed class EmberEnvironmentParameter
    {
        public string id, label;
        public float minimum, maximum, value;
    }

    [Serializable]
    public sealed class EmberEnvironmentPreset
    {
        public string id, revision;
        public EmberEnvironmentParameter[] parameters = {};
        public RoomKey[] references = {};
    }

    [Serializable]
    public sealed class EmberEnvironmentView
    {
        public string selected, effective, source, warning;
        public EmberEnvironmentPreset preset;
    }

    public interface IEmberCanvasWash
    {
        Color Wash(RoomKey key, Document document);
    }

    public interface IEmberEnvironmentSource
    {
        EmberEnvironmentKind[] Categories(RoomKey key);
        string Inherit(RoomKey key, out string source);
        // Include unopened rooms and aliases. Return null if missing.
        EmberEnvironmentPreset ReadPreset(string id);
        // Only one active temporary effect. Acquisition failure must leave the prior host intact.
        IDisposable PreviewEnvironment(RoomKey key, EmberEnvironmentPreset temporary);
        // Compare and exchange atomically with read-back, or restore and throw. Only write this preset.
        void ReplacePreset(EmberEnvironmentPreset expected, EmberEnvironmentParameter[] parameters);
        bool CanEditPreset(string id);
    }

    /// <summary>临时参数只保存在面板会话内。确认和恢复都是独立的预设事务。</summary>
    public sealed class EmberEnvironment : IDisposable
    {
        #region 内部参数
        public const string CATEGORY = "ember.room.category";
        private readonly EmberRoomCanvas _canvas;
        private readonly IEmberEnvironmentSource _source;
        private EmberEnvironmentView _original;
        private string _stamp;
        private long _version;
        private IDisposable _lease;
        private EmberEnvironmentPreset _restore, _written;
        private EmberEnvironmentPreset _paused;
        private EmberEnvironmentView _pauseOrigin;
        private long _pauseVersion;
        private string _pauseStamp;
        public string PausedPreset => _paused?.id;
        public bool Active => _lease != null;
        public bool CanRestore => _written != null;
        private EmberEnvironmentPreset _temporary;
        public EmberEnvironmentPreset Temporary => _temporary==null?null:Codec.Copy(_temporary);
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        private static bool Valid(EmberEnvironmentPreset preset, string id)
        {
            return !string.IsNullOrWhiteSpace(id) && preset != null && preset.id == id &&
                !string.IsNullOrWhiteSpace(preset.revision) && preset.references != null &&
                preset.references.All(k=>k!=null && !string.IsNullOrWhiteSpace(k.roomId)) &&
                preset.parameters != null && preset.parameters.All(p=>p!=null && !string.IsNullOrWhiteSpace(p.id) &&
                    float.IsFinite(p.maximum) && float.IsFinite(p.minimum) && p.value >= p.minimum && p.value <= p.maximum) &&
                preset.parameters.Select(p=>p.id).Distinct().Count()==preset.parameters.Length;
        }

        private void Check()
        {
            var edit = _canvas.Edit;
            var current = Resolve(_source,edit.Key,edit.Snapshot());
            if (EditorApplication.isPlayingOrWillChangePlaymode && _canvas.Making==null || _canvas.White || _version != edit.Version ||
                !ReferenceEquals(_source,_canvas.Source) || !Codec.Equal(_original,current) ||
                _stamp != Codec.Hash(_canvas.Source.Read(edit.Key)) || !_source.CanEditPreset(current.preset.id))
                throw new InvalidOperationException("房间、权限、预设或引用变化，请重新预览");
            if (_canvas.Making==null) EmberLevelAccess.RequireWrite();
        }

        private void Write(EmberEnvironmentPreset expected, EmberEnvironmentParameter[] parameters)
        {
            EmberLevelAccess.RequireWrite();
            if (EditorApplication.isPlayingOrWillChangePlaymode || !_source.CanEditPreset(expected.id) ||
                !Codec.Equal(expected,_source.ReadPreset(expected.id)))
                throw new InvalidOperationException("预设已变化或不可写");
            _source.ReplacePreset(Codec.Copy(expected),parameters.Select(p=>Codec.Copy(p)).ToArray());
            _canvas.Repaint();
        }

        private void Release()
        {
            var old = _lease;
            _lease = null;
            old?.Dispose();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberEnvironment(EmberRoomCanvas canvas)
        {
            _canvas = canvas;
            _source = (IEmberEnvironmentSource)canvas.Source;
        }

        public static EmberEnvironmentView Resolve(IEmberEnvironmentSource source, RoomKey key, Document document)
        {
            var selected = document.properties.SingleOrDefault(f=>f.id==CATEGORY)?.value ?? "";
            var result = new EmberEnvironmentView {selected=selected};
            var options = source.Categories(key);
            bool Try(string id, string origin)
            {
                var kind = options.SingleOrDefault(k=>k.id==id);
                if (kind==null || string.IsNullOrWhiteSpace(kind.preset)) return false;
                var preset = source.ReadPreset(kind.preset);
                if (!Valid(preset,kind.preset)) return false;
                result.effective = kind.id;
                result.source = origin;
                result.preset = Codec.Copy(preset);
                return true;
            }
            if (selected.Length>0)
            {
                if (Try(selected,"房间指定")) return result;
                result.warning = key.roomId+" 缺失类别或预设 "+selected+"，尝试继承。";
            }
            var inherited = source.Inherit(key,out var reason);
            if (!Try(inherited,reason)) result.warning += key.roomId+" 无有效继承预设，停用效果。";
            return result;
        }

        public void Select(string id)
        {
            _canvas.Cancel();
            var cmd = new Command(_canvas.Edit) {kind="replace",operationId=Guid.NewGuid().ToString("N")};
            if (EditorApplication.isPlayingOrWillChangePlaymode || id==null ||
                id.Length>0 && _source.Categories(_canvas.Key).Count(k=>k.id==id)!=1)
                throw new InvalidOperationException("类别暂不可选");
            cmd.candidate = _canvas.Edit.Snapshot();
            if (Resolve(_source,_canvas.Key,cmd.candidate).selected!=id)
                EmberRoomGeometry.Set(cmd.candidate,CATEGORY,id);
            _canvas.Propose(cmd);
            _canvas.Confirm();
        }

        public void Preview(string parameter, float value)
        {
            try
            {
                if (!Active)
                {
                    _canvas.Cancel();
                    Forget();
                    var edit = _canvas.Edit;
                    _original = Resolve(_source,edit.Key,edit.Snapshot());
                    if (_original.preset==null) throw new InvalidOperationException(_original.warning);
                    _stamp = Codec.Hash(_canvas.Source.Read(edit.Key));
                    _version = edit.Version;
                    _temporary = Codec.Copy(_original.preset);
                    _canvas.OwnPreview(this);
                }
                Check();
                var temp = Codec.Copy(Temporary);
                temp.parameters.Single(p=>p.id==parameter).value=value;
                if (!Valid(temp,_original.preset.id)) throw new InvalidOperationException("参数越界");
                Release();
                _lease = _source.PreviewEnvironment(_canvas.Key, Codec.Copy(temp)) ??
                    throw new InvalidOperationException("预览未取得临时效果");
                _temporary = temp;
                _canvas.Repaint();
            }
            catch { Dispose(); throw; }
        }

        internal void Pause()
        {
            if (!Active) return;
            _paused=Temporary;
            _pauseOrigin=_original;
            _pauseVersion=_version;
            _pauseStamp=_stamp;
            Dispose();
        }

        public void Forget()
        {
            _paused=null;
            _pauseOrigin=null;
            _pauseStamp=null;
        }

        public void Resume()
        {
            if (_paused==null || Active) throw new InvalidOperationException("没有暂停的预览");
            _canvas.Cancel();
            _temporary=_paused;
            _original=_pauseOrigin;
            _version=_pauseVersion;
            _stamp=_pauseStamp;
            Forget();
            try
            {
                Check();
                _canvas.OwnPreview(this);
                _lease=_source.PreviewEnvironment(_canvas.Key,Temporary) ??
                    throw new InvalidOperationException("预览未取得临时效果");
                _canvas.Repaint();
            }
            catch { Dispose(); throw; }
        }

        internal void Validate()
        {
            if (!Active) return;
            try { Check(); }
            catch { Dispose(); throw; }
        }

        public void Confirm()
        {
            if (!Active) throw new InvalidOperationException("请先预览");
            try
            {
                Check();
                var parameters = Temporary.parameters;
                var expected = Codec.Copy(_original.preset);
                foreach (var p in parameters) expected.parameters.Single(x=>x.id==p.id).value=p.value;
                if (!Codec.Equal(expected,Temporary) || !Valid(expected,_original.preset.id))
                    throw new InvalidOperationException("预览参数已变化");
                Release();
                Check();
                Write(_original.preset,parameters);
                _restore = _original.preset;
                _written = Codec.Copy(_source.ReadPreset(_restore.id));
            }
            finally { Dispose(); }
        }

        public void Restore()
        {
            _canvas.Cancel();
            var edit = _canvas.Edit;
            if (!CanRestore || _written.id!=Resolve(_source,edit.Key,edit.Snapshot()).preset?.id)
                throw new InvalidOperationException("当前预设无可恢复版本");
            Write(_written,_restore.parameters);
            _written = _restore = null;
        }

        public void Dispose()
        {
            _temporary = null;
            _original = null;
            Release();
        }
        #endregion
    }
}
