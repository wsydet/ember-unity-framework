using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    [Serializable]
    public sealed class RoomKey
    {
        public string adapterId, levelId, graphGuid, definitionGuid, roomId, placementId, hostGuid, contentGuidOrPath;
        internal RoomKey Clone() => (RoomKey)MemberwiseClone();
    }

    [Serializable]
    public sealed class SourceFile
    {
        public string path, rawHash, memoryHash;
        public bool dirty;
        internal SourceFile Clone() => (SourceFile)MemberwiseClone();
    }

    /// <summary>提供者须按完整身份唯一反查。lineage 是可信祖先标识，不随普通编辑而变。</summary>
    [Serializable]
    public sealed class SourceSnapshot
    {
        public RoomKey key;
        public string lineage, fingerprint, geometryVersion, dependencies;
        public long revision, initialDraftVersion;
        public SourceFile[] files = {};
        public RoomKey[] references = {};
        public Document document;

        // 比较用的原始值必须保留 null 字符串。非规范结构只走原 JSON 路径。
        internal SourceSnapshot ComparisonCopy()
        {
            if (key==null || files==null || references==null || document?.layers==null ||
                document.properties==null || document.parts==null || document.groups==null ||
                document.layers.Any(x=>x==null) || document.properties.Any(x=>x==null) ||
                document.groups.Any(x=>x?.members==null) ||
                document.parts.Any(p=>p?.path==null || p.fields==null || p.bindings==null || p.cells==null ||
                    p.fields.Any(x=>x==null) || p.bindings.Any(x=>x==null) || p.cells.Any(x=>x==null)))
                return null;
            var copy=(SourceSnapshot)MemberwiseClone();
            copy.key=key.Clone();
            copy.files=Array.ConvertAll(files,x=>x?.Clone());
            copy.references=Array.ConvertAll(references,x=>x?.Clone());
            copy.document=document.CloneSnapshot();
            return copy;
        }
    }

    [Serializable]
    public sealed class Layer
    {
        internal Layer Clone() => (Layer)MemberwiseClone();

        public string id, role, purpose, readOnlyReason;
        public int order;
    }

    [Serializable]
    public sealed class Field
    {
        internal Field Clone() => (Field)MemberwiseClone();

        public string id, value, type;
    }

    [Serializable]
    public sealed class Cell
    {
        internal Cell Clone() => (Cell)MemberwiseClone();

        public string id, material, rule, manual, resolved, connections;
        public int seed;
        public Vector2Int position;
        public Matrix4x4 transform = Matrix4x4.identity;
        public Rect clip = new(0, 0, 1, 1);
    }

    [Serializable]
    public sealed class Binding
    {
        internal Binding Clone() => (Binding)MemberwiseClone();

        public string id, ownerId, socket, relation;
        public bool required, follow;
        public Matrix4x4 transform = Matrix4x4.identity;
    }

    [Serializable]
    public sealed class Part
    {
        public string id, layerId, kind, visualKey, variant, opaque;
        public string libraryId, blueprintId, blueprintHash, placementId;
        public int version = 1, order, blueprintRevision;
        public Vector2 anchor, visualOffset, size;
        public Vector2[] path = {};
        public Matrix4x4 transform = Matrix4x4.identity;
        public Rect clip = new(0, 0, 1, 1);
        public Field[] fields = {};
        public Binding[] bindings = {};
        public Cell[] cells = {};
        internal Part Clone()
        {
            var copy = (Part)MemberwiseClone();
            copy.path = (Vector2[])path.Clone();
            copy.fields = Array.ConvertAll(fields, field => field.Clone());
            copy.bindings = Array.ConvertAll(bindings, binding => binding.Clone());
            copy.cells = Array.ConvertAll(cells, cell => cell.Clone());
            return copy;
        }

        public Vector2Int SelectionCell => Vector2Int.FloorToInt(anchor);
    }

    [Serializable]
    public sealed class Group
    {
        public string id;
        public Vector2 pivot;
        public string[] members = {};

        internal Group Clone()
        {
            var copy = (Group)MemberwiseClone();
            copy.members = (string[])members.Clone();
            return copy;
        }
    }

    [Serializable]
    public sealed class Document
    {
        public Vector2 size;
        public Rect core;
        public Matrix4x4 localToWorld = Matrix4x4.identity, localToGrid = Matrix4x4.identity;
        public Layer[] layers = {};
        public Field[] properties = {};
        public Part[] parts = {};
        public Group[] groups = {};

        public Part Get(string id) => parts.Single(p => p.id == id);
        public Vector2 Offset(string id, string relativeTo) => Get(id).anchor - Get(relativeTo).anchor;
        public Document Copy() => Codec.Copy(this);

        // 仅供会话已规范化的快照和结构已检查的私有比较副本。外来数据和规则输出仍走 JSON 往返。
        internal Document CloneSnapshot()
        {
            var copy = (Document)MemberwiseClone();
            copy.layers = Array.ConvertAll(layers, layer => layer.Clone());
            copy.properties = Array.ConvertAll(properties, field => field.Clone());
            copy.parts = Array.ConvertAll(parts, part => part.Clone());
            copy.groups = Array.ConvertAll(groups, group => group.Clone());
            return copy;
        }
    }

    [Serializable]
    public struct Address
    {
        public string layer;
        public Vector2Int cell;
        public Address(string layer, Vector2Int cell) { this.layer = layer; this.cell = cell; }
        public override string ToString() => layer + " " + cell;
    }

    [Serializable]
    public class Protection
    {
        public string revision, reason;
        public string[] layers = {}, members = {};
        public Address[] cells = {};
    }

    public enum SelectionMode { All, Single, Custom }

    [Serializable]
    public sealed class Scope : Protection
    {
        public SelectionMode mode;
        public string active, solo, tool;
        public bool linked;
        public string[] selectedLayers = {}, hidden = {}, dimmed = {}, selection = {};
        public Vector2 pan;
        public float zoom = 1;

        // 独看是覆盖层，清空 solo 即恢复之前的显隐与淡显。
        public bool Visible(string id) => string.IsNullOrEmpty(solo) ? !hidden.Contains(id) : solo==id;
        public bool Dimmed(string id) => string.IsNullOrEmpty(solo) && dimmed.Contains(id);
        public bool Includes(string id) => Visible(id)
            && (mode == SelectionMode.All || (mode == SelectionMode.Single ? active == id : selectedLayers.Contains(id)));
    }

    [Serializable]
    public sealed class Contour
    {
        public Vector2[] points = {};
        public bool hole, open;
    }

    /// <summary>房内实际轮廓。分离岛及洞用奇偶填充。视觉轮廓应已包含最终裁切与变换。</summary>
    [Serializable]
    public sealed class Shape
    {
        public string ownerId, id, purpose, condition, referencePoint, cellId;
        public Vector2 normal;
        public bool marker, visual, inactive;
        public Contour[] paths = {};

        // 视图投影，不参与草稿、事务摘要或运行时判定。显示层只负责显隐和排序。
        [NonSerialized] public string displayLayerId;
        /// <summary>主判定按 owner 独占普通和玩法拾取。每段均须声明，失活也须返回。</summary>
        [NonSerialized] public bool primary;
        /// <summary>仅用于观察。登记对象请通过 observations 返回，避免进入实际占格。</summary>
        [NonSerialized] public bool observation;

        /// <summary>跨房复用时显示层可能缺失，统一回退到数据层，不转移写权限。</summary>
        public string DisplayLayer(Part owner, Document document)
        {
            if (!string.IsNullOrEmpty(displayLayerId))
                foreach (var layer in document.layers)
                    if (layer.id==displayLayerId) return displayLayerId;
            return owner.layerId;
        }

        public string DisplayWarning(Part owner, Document document) =>
            !string.IsNullOrEmpty(displayLayerId) && DisplayLayer(owner,document)!=displayLayerId
                ? $"缺少显示层 {displayLayerId}，使用数据层 {owner.layerId}" : null;
    }

    public enum ShapeQuery { Default, Gameplay, Visual, Inspect }

    public sealed class ViewContext
    {
        public string mode, phase;
        public float tolerance;
        public ShapeQuery query;
        public string purpose;
    }

    public sealed class Hit
    {
        public Shape shape;
        public string reason;
        public string displayWarning;
        public bool Selectable => shape is { observation:false } && string.IsNullOrEmpty(reason);
    }

    [Serializable]
    public sealed class Impact
    {
        /// <summary>只在规则 Evaluate 期间有效。允许原样保留越界并标记禁止应用，仍须检查占格和权限。</summary>
        public bool RestoresDraftPart(string memberId) => RestoredParts?.Contains(memberId) == true;
        [NonSerialized] internal System.Collections.Generic.HashSet<string> RestoredParts;

        public string[] members = {};
        public Address[] reads = {}, writes = {}, added = {}, removed = {};
        public string[] warnings = {}, applyBlocks = {};
        public Shape[] oldShapes = {}, newShapes = {};
        public RoomKey[] affectedRooms = {};
        public string[] files = {};
    }

    /// <summary>move 为通用平移，replace 提交批量值副本。扩展命令由当前提供者的规则解释。</summary>
    [Serializable]
    public sealed class Command
    {
        // 会话本身同时绑定房间、槽和打开代次。禁止反序列化意图自行获得编辑权。
        [NonSerialized] internal readonly EmberLevelEditSession Origin;
        [NonSerialized] internal readonly object Generation;
        public Command(EmberLevelEditSession session)
        {
            session?.RequireHost();
            Origin = session ?? throw new ArgumentNullException(nameof(session));
            Generation = session.Generation;
            expectedVersion = session.Version;
        }

        public string operationId, kind = "move", payload;
        public long expectedVersion;
        public string[] ids = {}, cellIds = {};
        public Vector2 from, to, pivot;
        public float snap;
        public bool visualOnly;
        public Document candidate;

        // 只用于已经经过 JSON 往返、与外部命令隔离的私有副本。
        internal Command CloneFrozen()
        {
            var copy=(Command)MemberwiseClone();
            copy.ids=(string[])ids.Clone();
            copy.cellIds=(string[])cellIds.Clone();
            copy.candidate=candidate?.CloneSnapshot();
            return copy;
        }
    }

    public interface IEditRule
    {
        // 按登记顺序在候选副本上展开命令，再按最终态派生邻格。Resolve 必须幂等。
        void Expand(Document before, Command command, Document candidate);
        void Resolve(Document candidate);
        void Evaluate(Document before, Document after, Impact impact);
    }

    public interface IEmberLevelEditProvider : IEmberLevelAdapter
    {
        SourceSnapshot Read(RoomKey key);
        Protection GetProtection(RoomKey key);
        Shape[] Shapes(Document document, ViewContext view);
        IEditRule[] Rules(RoomKey key);
        IApplyBatch Prepare(SourceSnapshot live, Document candidate, Impact impact);
    }

    public sealed class ApplyTarget
    {
        public RoomKey key;
        public Document after;
        public string[] paths;
    }

    public interface IApplyBatch
    {
        ApplyTarget[] Targets { get; }
        // 只提供序列化结果，不能写现场。Verify 负责同步内存并复核，Restore 按前像恢复内存。
        byte[] Stage(string path);
        void Verify();
        void Restore();
    }

    public interface ITrialReplica
    {
        void Stage(Document after, Impact impact);
        void Publish();
        void Rollback();
    }

    public enum ImportMode { NewSlot, Merge }

    /// <summary>展示值都是副本，确认只接受当前会话签发的原票据和对应摘要。</summary>
    public sealed class Plan
    {
        internal bool EditTicket { get; set; }
        internal Receipt Completed { get; set; }
        internal object Owner { get; set; }
        public string Digest { get; internal set; }
        public Document After { get; internal set; }
        public Impact Impact { get; internal set; }
        public long Version { get; internal set; }
        public bool NoChange { get; internal set; }
        public bool LocalSyncOnly { get; internal set; }
    }

    public sealed class Receipt
    {
        public long Version { get; internal set; }
        public int Cursor { get; internal set; }
        public bool Duplicate { get; internal set; }
        public bool RefreshPending { get; internal set; }
    }
}
