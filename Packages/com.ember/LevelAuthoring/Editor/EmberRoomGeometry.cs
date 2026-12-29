using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    [Serializable]
    public sealed class EmberRoomModel
    {
        public string id, title, unavailable;
        public Vector2Int screens;
    }

    /// <summary>供制作宿主跨运行阶段保存的意图。没有写权限，回到编辑模式后须重新预检。</summary>
    [Serializable]
    public sealed class EmberResizeIntent
    {
        public RoomKey key;
        public string slot, model, geometryVersion;
        public Vector2Int screens;
        public long draftVersion;
    }

    public sealed class EmberRoomSizes
    {
        public string version, unavailable;
        public Vector2Int minimum, maximum;
        public EmberRoomModel current;
        public EmberRoomModel[] choices = {};
        public string customId;
    }

    public interface IEmberRoomGeometry
    {
        EmberRoomSizes Sizes(RoomKey key, string geometryVersion, Document document);
        // Resolve only dimensions. All geometry uses room units. Reject unsupported inputs.
        Rect Core(RoomKey key, string version, EmberRoomModel model, out Vector2 size);
        // Return additional absolute properties, e.g. remapped stable ports. Relative fields are unchanged.
        Field[] Remap(RoomKey key, Document before, EmberRoomModel model, Vector2 delta);
        bool AbsolutePath(RoomKey key, Part part);
        // Include all external constraints. Return diagnostics for recoverable errors, throw on unknown data.
        EmberCanvasIssue[] Inspect(RoomKey placement, Document candidate);
    }

    /// <summary>在提供者 Rules 中登记。所有写入路径都要复核候选和引用。</summary>
    public sealed class EmberRoomGeometry : IEditRule
    {
        #region 内部参数
        public const string MODEL = "ember.room.model";
        private readonly IEmberRoomGeometry _geometry;
        private readonly IEmberWorkbenchSource _source;
        private readonly RoomKey _key;
        #endregion
        // --------------------------------------------------------
        #region 内部方法
        internal static void Set(Document document, string id, string value)
        {
            var field = document.properties.SingleOrDefault(f => f.id == id);
            if (field == null)
            {
                field = new Field {id=id, type="string"};
                document.properties = document.properties.Append(field).ToArray();
            }
            field.value = value;
        }

        private static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException(reason);
        }

        private EmberRoomModel ResolveModel(EmberRoomSizes sizes, string id, Vector2Int count)
        {
            Require(!string.IsNullOrWhiteSpace(id), "缺少房型");
            Require(count.x > 0 && count.y > 0 && (long)count.x * count.y <= int.MaxValue &&
                count.x >= sizes.minimum.x && count.y >= sizes.minimum.y &&
                count.x <= sizes.maximum.x && count.y <= sizes.maximum.y, "屏数超出当前版本范围");
            if (id != sizes.customId)
            {
                var item = sizes.choices.Single(m => m.id == id);
                Require(string.IsNullOrEmpty(item.unavailable), item.unavailable);
                Require(count == item.screens, "型号与屏数不符");
            }
            return new EmberRoomModel {id=id, screens=count};
        }

        private Rect Bounds(string version, EmberRoomModel model, out Vector2 size)
        {
            var core = _geometry.Core(Codec.Copy(_key), version, Codec.Copy(model), out size);
            Require(size.x > 0 && size.x <= 1000000 && size.y > 0 && size.y <= 1000000 &&
                core.xMin >= 0 && core.yMin >= 0 && core.xMax <= size.x && core.yMax <= size.y &&
                core.width > 0 && core.height > 0, "无效外框或核心区");
            return core;
        }

        private static void Preserve(Vector3 before, Vector3 after)
        {
            Require((before-after).sqrMagnitude < .000001f, "房型变换超出世界坐标精度");
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        public EmberRoomGeometry(IEmberWorkbenchSource source, RoomKey key)
        {
            _source = source;
            _geometry = (IEmberRoomGeometry)source;
            _key = Codec.Copy(key);
        }

        public static EmberRoomModel Stored(Document doc)
        {
            var value = doc.properties.SingleOrDefault(f => f.id == MODEL)?.value;
            return value == null ? null : Codec.Parse<EmberRoomModel>(value);
        }

        public EmberRoomSizes Options(Document doc)
        {
            var version = _source.Read(Codec.Copy(_key)).geometryVersion;
            var options = _geometry.Sizes(Codec.Copy(_key), version, doc.Copy());
            Require(options.version == version && !string.IsNullOrWhiteSpace(version), "房型几何版本不匹配");
            return options;
        }

        public EmberResizeIntent Remember(EmberLevelEditSession edit,string id,Vector2Int count)
        {
            Require(Codec.Equal(_key,edit.Key) && ReferenceEquals(_source,EmberLevelAdapters.Get(_key.adapterId)),
                "尺寸候选不属于当前房间");
            var sizes=Options(edit.Snapshot());
            Require(string.IsNullOrEmpty(sizes.unavailable),sizes.unavailable);
            Bounds(sizes.version,ResolveModel(sizes,id,count),out _);
            return new EmberResizeIntent {key=edit.Key,slot=edit.Slot,model=id,screens=count,
                geometryVersion=sizes.version,draftVersion=edit.Version};
        }

        public Command Resize(EmberLevelEditSession edit,EmberResizeIntent intent)
        {
            Require(Codec.Equal(edit.Key,intent.key) && edit.Slot==intent.slot && edit.Version==intent.draftVersion &&
                _source.Read(edit.Key).geometryVersion==intent.geometryVersion,"尺寸候选来源、槽或版本已变化");
            return Resize(edit,intent.model,intent.screens);
        }

        public Command Resize(EmberLevelEditSession edit, string id, Vector2Int count)
        {
            var command = new Command(edit) {kind="replace", operationId=Guid.NewGuid().ToString("N")};
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "运行时只能记录候选尺寸");
            Require(Codec.Equal(edit.Key,_key) && ReferenceEquals(_source,EmberLevelAdapters.Get(_key.adapterId))
                && _source.Rules(edit.Key).OfType<EmberRoomGeometry>().Any(), "缺少当前房间几何校验");
            var doc = edit.Snapshot();
            var sizes = Options(doc);
            Require(string.IsNullOrEmpty(sizes.unavailable), sizes.unavailable);
            var model = ResolveModel(sizes,id,count);
            if (sizes.current.id == id && sizes.current.screens == count)
            {
                command.candidate=doc;
                return command;
            }
            var core = Bounds(sizes.version,model,out var size);
            var delta = Vector2.up * (size.y-doc.size.y);
            var old = doc.localToWorld;
            var next = old * Matrix4x4.Translate(-delta);
            var shift = (Vector2)doc.localToGrid.MultiplyVector(delta);
            var step = Vector2Int.RoundToInt(shift);
            if (doc.parts.Any(p => p.cells.Length > 0))
                Require(shift.Equals((Vector2)step), "房型变化不能拆分整格");
            var extras = _geometry.Remap(edit.Key, doc.Copy(), Codec.Copy(model), delta);
            foreach (var field in extras)
            {
                Require(field.id != MODEL && field.id != EmberEnvironment.CATEGORY, "不能替换房型或类别");
                var target = doc.properties.Single(p => p.id == field.id);
                target.value = field.value;
            }
            Set(doc, MODEL, Codec.Json(model));
            doc.core = core;
            doc.size = size;
            doc.localToWorld = next;
            foreach (var part in doc.parts)
            {
                if (part.path.Length > 0 && _geometry.AbsolutePath(edit.Key,Codec.Copy(part)))
                    for (int i=0; i<part.path.Length; i++) part.path[i] += delta;
                Preserve(old.MultiplyPoint3x4(part.anchor), next.MultiplyPoint3x4(part.anchor + delta));
                part.anchor += delta;
                foreach (var cell in part.cells)
                {
                    var point = old.MultiplyPoint3x4(doc.localToGrid.inverse.MultiplyPoint3x4((Vector2)cell.position));
                    cell.position = new Vector2Int(checked(cell.position.x+step.x),checked(cell.position.y+step.y));
                    Preserve(point,next.MultiplyPoint3x4(doc.localToGrid.inverse.MultiplyPoint3x4((Vector2)cell.position)));
                }
            }
            foreach (var group in doc.groups) group.pivot += delta;
            command.candidate = doc;
            return command;
        }

        public void Expand(Document before, Command command, Document candidate) { }
        public void Resolve(Document candidate) { }

        // 提交、历史、重放都经过此处。不能仅在创建 Resize 命令时判断。
        internal static void RequireSameGeometry(Document before, Document after)
        {
            Require(before.size.Equals(after.size) && before.core.Equals(after.core) &&
                before.localToWorld.Equals(after.localToWorld) && before.localToGrid.Equals(after.localToGrid) &&
                Codec.Equal(before.properties.SingleOrDefault(p=>p.id==MODEL),after.properties.SingleOrDefault(p=>p.id==MODEL)),
                "运行时只能记录候选尺寸，不能切换房型或修改房间坐标系");
        }

        public void Evaluate(Document before, Document after, Impact impact)
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                RequireSameGeometry(before,after);
            var sizes = Options(after);
            var model = Stored(after);
            if (model != null || before.size != after.size || before.core != after.core)
            {
                Require(string.IsNullOrEmpty(sizes.unavailable), sizes.unavailable);
                // 无型号的旧稿可能从未保存核心区，历史回退仍需保留其原始空值。
                bool implicitCore = model==null && after.core.Equals(default(Rect));
                model ??= sizes.current;
                var core = Bounds(sizes.version, ResolveModel(sizes,model.id,model.screens),out var size);
                Require((implicitCore || core.Equals(after.core)) && size.Equals(after.size), "房型和实际尺寸不匹配");
            }
            var live = _source.Read(Codec.Copy(_key));
            var errors = new List<string>(impact.applyBlocks);
            if (!string.IsNullOrEmpty(sizes.unavailable)) errors.Add(sizes.unavailable);
            foreach (var placement in live.references.Prepend(_key).GroupBy(k => Codec.Hash(k)).Select(g => g.First()))
            {
                var prefix = placement.graphGuid + "/" + placement.roomId + "/" + placement.placementId;
                var issues = _geometry.Inspect(Codec.Copy(placement), after.Copy());
                if (issues == null) errors.Add(prefix+" 缺少外部检查");
                else errors.AddRange(issues.Select(i => prefix+" "+i.member+" "+i.message));
            }
            impact.applyBlocks = errors.ToArray();
        }
        #endregion
    }
}
