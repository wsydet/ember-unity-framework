using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    [Serializable]
    internal sealed class Step
    {
        public string id, digest, before, after, impact;
        public long version;
        public int cursor;

        internal Step Clone() => (Step)MemberwiseClone();
    }

    [Serializable]
    internal sealed class Draft
    {
        public int schema = 2, cursor;
        public long version;
        public string slot, lineage, dependencies, geometryVersion, sourceStamp;
        public RoomKey key;
        public Document ancestor, applied, current;
        public Step[] history = {}, receipts = {};
        public string[] imports = {};

        internal static Draft Start(SourceSnapshot source, string slot) => new()
        {
            version = source.initialDraftVersion, key = source.key, slot = slot, lineage = source.lineage,
            dependencies = source.dependencies, geometryVersion = source.geometryVersion, sourceStamp = Codec.Hash(source),
            ancestor = source.document, applied = source.document, current = source.document
        };

        // schema 2 仅首步保存前像，后续前像就是上一步后像。所有已发布的步骤只读。
        internal string SnapshotAt(int position) => EmberDraftBlock.Text(
            position == 0 ? history[0].before : history[position-1].after);

        internal Draft Fork()
        {
            var next = (Draft)MemberwiseClone();
            if (schema == 2) return next;
            // 原件通过完整 v1 校验才允许进入此处。迁移只在候选上执行。
            next.schema = 2;
            next.history = history.Select((old,i) =>
            {
                var step = old.Clone();
                step.before = i == 0 ? EmberDraftBlock.Encode(old.before) : "";
                step.after = EmberDraftBlock.Encode(old.after);
                step.impact = EmberDraftBlock.Encode(old.impact);
                return step;
            }).ToArray();
            next.imports = imports.Select(x=>EmberDraftBlock.Encode(Convert.FromBase64String(x))).ToArray();
            next.Validate(key);
            return next;
        }

        internal long ExpandedBytes => schema == 1 ? 0 :
            imports.Sum(x=>(long)EmberDraftBlock.Length(x)) +
            history.Sum(s=>(long)EmberDraftBlock.Length(s.after) + EmberDraftBlock.Length(s.impact)) +
            (history.Length==0 ? 0 : EmberDraftBlock.Length(history[0].before));

        internal void Record(string id, string digest, Document after, Impact impact)
            => RecordCandidate(id,digest,after,impact,null);

        internal void RecordCandidate(string id, string digest, Document after, Impact impact, Step preview,
            string candidateJson=null,string beforeJson=null)
        {
            // 仅复用同一票据的编码结果。提交时已重新执行规则，逐字比较规范化结果。
            string Block(string json, string encoded) =>
                encoded != null && EmberDraftBlock.Text(encoded) == json ? encoded : EmberDraftBlock.Encode(json);

            var entry = new Step
            {
                id = id, digest = digest, before = cursor==0 ? Block(beforeJson??Codec.Json(current),preview?.before) : "",
                after = Block(candidateJson??Codec.Json(after),preview?.after),
                version = checked(++version), cursor = ++cursor, impact = Block(Codec.Json(impact),preview?.impact)
            };
            history = history.Take(cursor - 1).Append(entry).ToArray();
            receipts = receipts.Append(new Step {id = id,digest = digest,version = version,cursor = cursor}).ToArray();
            current = after;
        }

        internal void Validate(RoomKey expected, bool sharedHistory = false)
        {
            if ((schema != 1 && schema != 2) || version < 0 || cursor < 0 || cursor > history.Length || !Codec.Equal(key,expected)
                || string.IsNullOrWhiteSpace(slot) || string.IsNullOrWhiteSpace(lineage))
                throw new InvalidDataException("草稿版本、来源或游标错误");
            Changes.Validate(ancestor);
            Changes.Validate(applied);
            Changes.Validate(current);
            var ids = receipts.ToDictionary(r => r.id);
            if (receipts.Any(r => string.IsNullOrWhiteSpace(r.id) || string.IsNullOrWhiteSpace(r.digest)
                || r.cursor < 1 || r.version < 1)) throw new InvalidDataException("操作回执无效");
            if (ExpandedBytes > EmberDraftBlock.EXPANDED_LIMIT) throw new InvalidDataException(Codec.CAPACITY_ERROR);
            if (schema == 2 && !sharedHistory)
                foreach (var block in imports) EmberDraftBlock.Decode(block);
            string previous = null;
            string active = Codec.Json(current);
            void ValidateSnapshot(string json)
            {
                var doc = Codec.Parse<Document>(json);
                if (json != Codec.Json(doc)) throw new InvalidDataException("历史快照格式错误");
                Changes.Validate(doc);
            }
            var replayed = new HashSet<string>();
            for (int i = 0; i < history.Length; i++)
            {
                var step = history[i];
                if (!replayed.Add(step.id) || !ids.TryGetValue(step.id,out var receipt) || step.digest != receipt.digest ||
                    step.cursor != receipt.cursor || step.version != receipt.version ||
                    string.IsNullOrWhiteSpace(step.id) || step.cursor != i + 1)
                    throw new InvalidDataException("历史链不一致 " + step.id);
                if (schema == 2 && i != 0 && step.before != "")
                    throw new InvalidDataException("重复的前像 " + step.id);
                // 只有从已通过完整校验的会话共享的不可变前缀可跳过重复解码。
                // 新步骤的落位由 Inspect 校验，编码时反读，仍需核对游标和回执。
                if (sharedHistory && schema==2)
                {
                    // 相邻两步共享游标快照。新块已在 Encode 中反读，旧块来自已校验的私有稿。
                    if (i==(cursor==0?0:cursor-1) && SnapshotAt(cursor)!=active)
                        throw new InvalidDataException("历史游标不一致 " + step.id);
                    continue;
                }
                string before = schema==1 ? step.before : previous ?? SnapshotAt(i);
                string after = schema==1 ? step.after : SnapshotAt(i+1);
                if (previous!=null && previous!=before || cursor==i && before!=active || cursor==i+1 && after!=active)
                    throw new InvalidDataException("历史游标不一致 " + step.id);
                if (!sharedHistory)
                {
                    if (i==0) ValidateSnapshot(before);
                    ValidateSnapshot(after);
                    if (schema==2) EmberDraftBlock.Text(step.impact);
                }
                previous = after;
            }
        }

        // 历史快照以接收端实值重放。cursor 与 applied 分离，应用不裁剪重做分支。
        internal void Rebase(Document common, Document live)
        {
            Document Map(Document doc) => Merge.Three(common,doc,live);
            var external = Merge.ExternalOnly(common,current,live);
            current = Map(current);
            if (Codec.Equal(common,external)) return;
            string Rewrite(string block) => EmberDraftBlock.Encode(Codec.Json(
                Merge.Three(common,Codec.Parse<Document>(EmberDraftBlock.Text(block)),external)));
            history = history.Select((old,i) =>
            {
                var step = old.Clone();
                if (i==0) step.before = Rewrite(old.before);
                step.after = Rewrite(old.after);
                return step;
            }).ToArray();
        }
    }

    public static class EmberLevelDraftStore
    {
        public static string Digest(byte[] bytes) => Codec.HashBytes(bytes);
        public static string DraftPath(RoomKey key, string slot) =>
            Path.Combine(Codec.Root, Codec.Hash(key), Codec.Hash(slot), "draft.json");
    }

    internal static class Codec
    {
        #region 内部参数
        internal const string Root = "UserSettings/Ember/LevelAuthoring/v1";
        internal const string CAPACITY_ERROR = "草稿或事务超出容量（交换 32 MiB、历史展开 128 MiB），本次未写入。请导出含历史副本或重开上次保存稿。";
        internal const int LIMIT = 32 * 1024 * 1024;
        private static readonly System.Text.UTF8Encoding Utf8 = new(false,true);
#if UNITY_EDITOR_WIN
        // Windows 10 起 bcrypt.h 提供 SHA-256 伪句柄，无需创建或释放提供程序。
        private static readonly IntPtr SHA256_HANDLE=new(0x41);
        private static volatile bool _noCng;

        [System.Runtime.InteropServices.DllImport("bcrypt.dll",ExactSpelling=true)]
        private static extern int BCryptHash(IntPtr algorithm,IntPtr secret,uint secretLength,
            byte[] input,uint length,[System.Runtime.InteropServices.Out] byte[] output,uint outputLength);
#endif
        [Serializable] private sealed class Envelope { public int format; public string sha256, body; }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static string Json(object value) => JsonUtility.ToJson(value);
        internal static T Parse<T>(string json) => JsonUtility.FromJson<T>(json);
        internal static T Copy<T>(T value) => Parse<T>(Json(value));

        internal static string Value(object value)
        {
            if (value == null) return "<deleted>";
            if (value is Array a) return "[" + string.Join(",", a.Cast<object>().Select(Value)) + "]";
            if (value is string s) return s.Length + ":" + s;
            return value.GetType().IsPrimitive ? Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture) : Json(value);
        }

        // 仅作相等的充分条件。不同值（含空串归一化）继续交给原 JSON 语义。
        private static bool Same<T>(T[] a,T[] b,Func<T,T,bool> same) where T:class
        {
            if (ReferenceEquals(a,b)) return true;
            if (a==null || b==null || a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++)
                if (!ReferenceEquals(a[i],b[i]) && (a[i]==null || b[i]==null || !same(a[i],b[i]))) return false;
            return true;
        }

        private static bool Exact(float a,float b) => BitConverter.SingleToInt32Bits(a)==BitConverter.SingleToInt32Bits(b);
        private static bool Exact(Vector2 a,Vector2 b) => Exact(a.x,b.x) && Exact(a.y,b.y);
        private static bool Exact(Rect a,Rect b) => Exact(a.position,b.position) && Exact(a.size,b.size);
        private static bool Exact(Matrix4x4 a,Matrix4x4 b)
        {
            for (int i=0;i<16;i++) if (!Exact(a[i],b[i])) return false;
            return true;
        }

        private static bool Exact(Vector2[] a,Vector2[] b)
        {
            if (a==null || b==null || a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++) if (!Exact(a[i],b[i])) return false;
            return true;
        }

        private static bool Exact(Field a,Field b) => a.id==b.id && a.value==b.value && a.type==b.type;

        private static bool Exact(RoomKey a,RoomKey b) =>
            a.adapterId==b.adapterId && a.levelId==b.levelId && a.graphGuid==b.graphGuid &&
            a.definitionGuid==b.definitionGuid && a.roomId==b.roomId && a.placementId==b.placementId &&
            a.hostGuid==b.hostGuid && a.contentGuidOrPath==b.contentGuidOrPath;

        internal static bool ExactSource(SourceSnapshot a,SourceSnapshot b) =>
            a?.key!=null && b?.key!=null && Exact(a.key,b.key) &&
            a.lineage==b.lineage && a.fingerprint==b.fingerprint && a.geometryVersion==b.geometryVersion &&
            a.dependencies==b.dependencies && a.revision==b.revision && a.initialDraftVersion==b.initialDraftVersion &&
            Same(a.files,b.files,(x,y)=>x.path==y.path && x.rawHash==y.rawHash &&
                x.memoryHash==y.memoryHash && x.dirty==y.dirty) && Same(a.references,b.references,Exact) &&
            a.document!=null && b.document!=null && Exact(a.document,b.document);

        private static bool Exact(Part a,Part b) =>
            a.id==b.id && a.layerId==b.layerId && a.kind==b.kind && a.visualKey==b.visualKey &&
            a.variant==b.variant && a.opaque==b.opaque && a.libraryId==b.libraryId && a.blueprintId==b.blueprintId &&
            a.blueprintHash==b.blueprintHash && a.placementId==b.placementId && a.version==b.version &&
            a.order==b.order && a.blueprintRevision==b.blueprintRevision && Exact(a.anchor,b.anchor) &&
            Exact(a.visualOffset,b.visualOffset) && Exact(a.size,b.size) && Exact(a.path,b.path) &&
            Exact(a.transform,b.transform) && Exact(a.clip,b.clip) && Same(a.fields,b.fields,Exact) &&
            Same(a.bindings,b.bindings,(x,y)=>x.id==y.id && x.ownerId==y.ownerId && x.socket==y.socket &&
                x.relation==y.relation && x.required==y.required && x.follow==y.follow && Exact(x.transform,y.transform)) &&
            Same(a.cells,b.cells,(x,y)=>x.id==y.id && x.material==y.material && x.rule==y.rule &&
                x.manual==y.manual && x.resolved==y.resolved && x.connections==y.connections &&
                x.seed==y.seed && x.position==y.position && Exact(x.transform,y.transform) && Exact(x.clip,y.clip));

        private static bool Exact(Document a,Document b) =>
            Exact(a.size,b.size) && Exact(a.core,b.core) && Exact(a.localToWorld,b.localToWorld) &&
            Exact(a.localToGrid,b.localToGrid) && Same(a.layers,b.layers,(x,y)=>x.id==y.id && x.role==y.role &&
                x.purpose==y.purpose && x.readOnlyReason==y.readOnlyReason && x.order==y.order) &&
            Same(a.properties,b.properties,Exact) && Same(a.parts,b.parts,Exact) &&
            Same(a.groups,b.groups,(x,y)=>x.id==y.id && Exact(x.pivot,y.pivot) &&
                x.members!=null && y.members!=null && x.members.SequenceEqual(y.members));

        private static bool Exact(Shape a,Shape b) =>
            a.ownerId==b.ownerId && a.id==b.id && a.purpose==b.purpose && a.condition==b.condition &&
            a.referencePoint==b.referencePoint && a.cellId==b.cellId && Exact(a.normal,b.normal) &&
            a.marker==b.marker && a.visual==b.visual && a.inactive==b.inactive &&
            Same(a.paths,b.paths,(x,y)=>x.hole==y.hole && x.open==y.open && Exact(x.points,y.points));

        internal static bool Equal(object a, object b)
        {
            if (ReferenceEquals(a,b)) return true;
            if (a == null || b == null || a.GetType() != b.GetType()) return false;
            if (a is Document doc && Exact(doc,(Document)b) ||
                a is Part part && Exact(part,(Part)b) || a is Shape shape && Exact(shape,(Shape)b) ||
                a is Shape[] shapes && Same(shapes,(Shape[])b,Exact)) return true;
            if (a is Array array) return array.Length == ((Array)b).Length &&
                array.Cast<object>().Zip(((Array)b).Cast<object>(),Equal).All(same => same);
            if (a is string || a.GetType().IsValueType) return a.Equals(b);
            return Json(a) == Json(b);
        }

        internal static string Hash(object obj) => HashBytes(Utf8.GetBytes(obj is string str ? str : Json(obj)));
        internal static string HashBytes(byte[] bytes)
        {
            if (bytes == null) return "absent";
            return BitConverter.ToString(Digest(bytes)).Replace("-","");
        }

        private static byte[] Digest(byte[] bytes)
        {
#if UNITY_EDITOR_WIN
            if (!_noCng)
            {
                try
                {
                    var output=new byte[32];
                    if (BCryptHash(SHA256_HANDLE,IntPtr.Zero,0,bytes,(uint)bytes.Length,output,(uint)output.Length)==0)
                        return output;
                }
                catch (DllNotFoundException) { _noCng=true; }
                catch (EntryPointNotFoundException) { _noCng=true; }
                catch (BadImageFormatException) { _noCng=true; }
            }
#endif
            using var hash=System.Security.Cryptography.SHA256.Create();
            return hash.ComputeHash(bytes);
        }

        internal static string LegacyBackup(string stamp) => Path.Combine(Root,"v1-"+stamp+".json");

        internal static byte[] ReadExchange(string path)
        {
            using var stream = File.OpenRead(path);
            return ReadExchange(stream);
        }

        internal static byte[] ReadExchange(FileStream stream)
        {
            long size = stream.Length;
            if (size>LIMIT) throw new InvalidDataException("超过 32 MiB 交换上限，保留原件");
            using var reader = new BinaryReader(stream,Utf8,true);
            int length = (int)size;
            var bytes = reader.ReadBytes(length);
            if (length!=bytes.Length || stream.ReadByte()!=-1) throw new IOException("草稿读取期间已变化");
            return bytes;
        }

        internal static byte[] Pack(object obj) => PackBody(Json(obj));

        internal static byte[] PackDraft(Draft draft) => PackDraftBody(Json(draft));

        internal static byte[] PackDraftBody(string body) => PackDraftBody(body,out _);

        internal static byte[] PackDraftBody(string body,out Draft verified)
        {
            using var timing=EmberWorkspaceTiming.Measure("PackDraft");
            var bytes = PackBody(body);
            using var reading=EmberWorkspaceTiming.Measure("Draft.ReadBody");
            verified=ReadBody<Draft>(bytes,body);
            return bytes;
        }

        private static byte[] PackBody(string body)
        {
            var data = Utf8.GetBytes(JsonUtility.ToJson(new Envelope {format=1,sha256=Hash(body),body=body},true));
            if (data.Length > LIMIT) throw new InvalidDataException(CAPACITY_ERROR);
            return data;
        }

        internal static T Unpack<T>(byte[] bytes) => ReadBody<T>(bytes,null);

        private static T ReadBody<T>(byte[] bytes, string expected)
        {
            if (bytes == null || bytes.Length > LIMIT) throw new InvalidDataException("无效交换大小");
            var text = Utf8.GetString(bytes).Replace("\r\n","\n");
            var envelope = Parse<Envelope>(text);
            if (envelope == null || envelope.format != 1 || envelope.sha256 != Hash(envelope.body)
                || text != JsonUtility.ToJson(envelope,true).Replace("\r\n","\n"))
                throw new InvalidDataException("格式或摘要不符，保留原件");
            if (expected != null && envelope.body != expected) throw new InvalidDataException("候选稿回读失败");
            var result = Parse<T>(envelope.body);
            if (Json(result) != envelope.body) throw new InvalidDataException("未知字段或格式不兼容");
            return result;
        }
        #endregion
    }
}
