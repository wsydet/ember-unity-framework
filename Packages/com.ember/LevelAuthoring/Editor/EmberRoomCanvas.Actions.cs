using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ember.Core.Editor;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public sealed partial class EmberRoomCanvas
    {
        #region 内部方法
        private static string Summary(Plan plan)
        {
            if (plan.LocalSyncOnly) return "仅同步本地基准";
            if (plan.NoChange) return "没有差异";
            var impact=plan.Impact;
            return $"{impact.members.Length} 项 · 写入 {impact.writes.Length} 格  " +
                string.Join("  ",impact.warnings.Concat(impact.applyBlocks));
        }

        internal EmberCanvasStyle Style(Part p,Shape shape) => Objects.Style(p,shape) ??
            new EmberCanvasStyle {role=shape.visual?EmberCanvasRole.Decoration:EmberCanvasRole.Solid};

        internal bool CanResize(Document doc,string id)
        {
            if (Mode!=EmberCanvasMode.Move || Source==null || Display.Entries.Any(x=>x.Key==id)) return false;
            var p=doc.Get(id);
            return p.cells.Length==0 && p.bindings.Length==0 && !doc.groups.Any(g=>g.members.Contains(id)) &&
                !doc.parts.Any(x=>x.bindings.Any(b=>b.ownerId==id)) &&
                Objects.Shapes(doc,View).Any(h=>h.ownerId==id && Style(p,h).resize);
        }

        private void Resize(Vector2 size)
        {
            if (!(size.x>0 && size.y>0) || !CanResize(_original,_command.ids.Single()))
                throw new InvalidOperationException("只支持声明可改尺寸的独立对象，宽高须为正数");
            _command.kind="replace";
            _command.candidate=_original.Copy();
            _command.candidate.Get(_command.ids[0]).size=size;
            Propose(_command);
        }

        private void Translate(Vector2 delta)
        {
            if (_original.localToGrid!=Matrix4x4.identity && (Snap>0 || _original.parts.Any(p=>p.cells.Length>0)))
                throw new InvalidOperationException("非标准网格请使用适配器工具");
            _command.from=_start;
            _command.to=_start+delta;
            _command.snap=Snap;
            if (Mode==EmberCanvasMode.Visual)
            {
                var shapes=Objects.Shapes(_original,View);
                if (_command.ids.Any(id=>!shapes.Any(h=>h.ownerId==id && h.visual)))
                    throw new InvalidOperationException("所选成员没有可独立调整的美术轮廓");
                _command.kind="replace";
                _command.visualOnly=true;
                _command.candidate=_original.Copy();
                foreach (var id in _command.ids) _command.candidate.Get(id).visualOffset+=Rounded(delta);
            }
            if (Mode==EmberCanvasMode.Gameplay)
            {
                _command.ids=Objects.Shapes(_original,View)
                    .Where(h=>Scope.selection.Contains(h.ownerId) && Style(_original.Get(h.ownerId),h).gameplay)
                    .Select(h=>h.ownerId).Distinct().ToArray();
                if (_command.ids.Length==0) throw new InvalidOperationException("请选中已声明的玩法成员");
                var candidate=_original.Copy();
                var s=Scope;
                s.linked=false;
                Selection.Move(candidate,_command,s);
                foreach (var id in _command.ids)
                {
                    var moved=candidate.Get(id);
                    if (Objects.Shapes(_original,new ViewContext()).Any(h=>h.visual && h.ownerId==id))
                        moved.visualOffset-=(moved.anchor-_original.Get(id).anchor);
                }
                _command.kind="replace";
                _command.candidate=candidate;
            }
            Propose(_command);
            if (Mode==EmberCanvasMode.Gameplay)
            {
                try { CheckVisuals(_original,Preview.After); }
                catch { ClearPreview(); throw; }
                _previewStatus+=" · 美术位置保留，注意偏差";
            }
        }

        private void CheckVisuals(Document before,Document after)
        {
            // 图必须有独立轮廓，且规则展开后所有原画区域与视觉轮廓仍不动。
            var view=new ViewContext {mode="art",phase=Phase};
            var old=Objects.Shapes(before,view);
            var next=Objects.Shapes(after,view);
            if (!Codec.Equal(old.Where(h=>h.visual).ToArray(),next.Where(h=>h.visual).ToArray()))
                throw new InvalidOperationException("无法保持美术轮廓，请使用适配器工具");
            foreach (var h in old)
            {
                var style=Style(before.Get(h.ownerId),h);
                if (!style.image) continue;
                var match=next.Single(x=>x.ownerId==h.ownerId && x.id==h.id);
                var updated=Style(after.Get(h.ownerId),match);
                if (style.bounds!=updated.bounds || style.image!=updated.image ||
                    !old.Any(x=>x.ownerId==h.ownerId && x.visual))
                    throw new InvalidOperationException("无法保持美术位置 "+h.ownerId);
            }
        }

        private void Relations(string[] affected,Action<Document> change)
        {
            if (Mode==EmberCanvasMode.Visual) throw new InvalidOperationException("仅美术模式不可更改组或关联");
            var cmd=Begin();
            var d=Edit.Snapshot();
            var protection=Objects.Protection();
            var live=_provider.Read(Key).document;
            foreach (var id in affected)
            {
                var p=d.Get(id);
                var s=Scope;
                var reason=Selection.Reason(d,p,s,protection) ?? Selection.Reason(live,p,s,protection);
                if (reason!=null) throw new InvalidOperationException(reason);
                var footprint=Objects.Shapes(d,new ViewContext()).Where(h=>h.ownerId==id)
                    .SelectMany(Selection.Footprint).Concat(p.cells.Select(c=>c.position)).Append(p.SelectionCell);
                foreach (var cell in footprint)
                    if (s.cells.Concat(protection.cells).Contains(new Address(p.layerId,cell)))
                        throw new InvalidOperationException("锁格 "+id+" "+cell);
            }
            change(d);
            cmd.kind="replace";
            cmd.candidate=d;
            Propose(cmd);
            Confirm();
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public void Group()
        {
            var ids=Scope.selection;
            if (ids.Length<2) throw new InvalidOperationException("至少选择两个对象");
            Relations(ids,d=>d.groups=d.groups.Append(new Group {id=Guid.NewGuid().ToString("N"),
                pivot=d.Get(ids[0]).anchor,members=ids}).ToArray());
        }

        public void Ungroup(string group)
        {
            var ids=Edit.Snapshot().groups.Single(g=>g.id==group).members;
            Relations(ids,d=>d.groups=d.groups.Where(g=>g.id!=group).ToArray());
            Status+=" · 原绑定保留";
        }

        public void Unbind(string member,string binding)
        {
            var b=Edit.Snapshot().Get(member).bindings.Single(x=>x.id==binding);
            Relations(new[]{member,b.ownerId},d=>{
                var p=d.Get(member);
                p.bindings=p.bindings.Where(x=>x.id!=binding).ToArray();
            });
        }

        public void BeginNumber(bool size)
        {
            Cancel();
            _command=StartCommand();
            _original=Edit.Snapshot();
            var p=_original.Get(_command.ids.Single());
            _start=p.anchor;
            FieldName=size?"尺寸":"位置";
            Value=size?p.size:Mode==EmberCanvasMode.Visual?p.visualOffset:p.anchor;
        }

        public void PreviewNumber(Vector2 value)
        {
            _edit.RequireHost();
            ClearPreview();
            Value=value;
            if (FieldName=="尺寸") Resize(value);
            else
            {
                var p=_original.Get(_command.ids.Single());
                var prior=Snap;
                try { Snap=0; Translate(value-(Mode==EmberCanvasMode.Visual?p.visualOffset:p.anchor)); }
                finally { Snap=prior; }
            }
        }

        public void History(bool redo)
        {
            Cancel();
            var s=Edit;
            if (redo) s.Redo(s.Version); else s.Undo(s.Version);
            if (_disposed) return;
            if (Making==null) Prune();
            Status=redo?"已重做":"已撤销";
        }

        public void Save()
        {
            var s=Edit;
            var bytes=Making==null?s.Export():s.CheckSaved();
            var disk=ApplyTransaction.Read(EmberLevelDraftStore.DraftPath(Key,s.Slot));
            if (disk!=null && !disk.SequenceEqual(bytes)) throw new IOException("本地槽内容变化，请重开");
            Status=disk==null?"尚无编辑，未创建文件":"当前草稿已自动保存 · "+s.Slot;
        }

        public void Export(bool history)
        {
            var bytes=Edit.Export(history);
            string path="UserSettings/Ember/LevelExports/"+Guid.NewGuid().ToString("N")+".json";
            ApplyTransaction.CheckPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write)) stream.Write(bytes,0,bytes.Length);
            Status=path;
            EditorGUIUtility.systemCopyBuffer=Path.GetFullPath(path);
        }

        public void ReviewApply() => ReviewPlan("应用至来源",Edit.PreviewApply(),_provider.Read(Key).document);
        public void ReviewDiscard() => ReviewPlan("丢弃草稿及历史",Edit.PreviewDiscard(),Edit.Snapshot());
        public void ReviewImport(byte[] bytes,ImportMode mode) =>
            ReviewPlan("导入 · "+mode,Edit.PreviewImport(bytes,mode),Edit.Snapshot());
        #endregion
    }
}
