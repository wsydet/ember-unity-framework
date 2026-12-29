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

        internal void RecordCandidate(string id, string digest, Document after, Impact impact, Step preview)
        {
            // 仅复用同一票据的编码结果。提交时已重新执行规则，逐字比较规范化结果。
            string Block(string json, string encoded) =>
                encoded != null && EmberDraftBlock.Text(encoded) == json ? encoded : EmberDraftBlock.Encode(json);

            var entry = new Step
            {
                id = id, digest = digest, before = cursor==0 ? Block(Codec.Json(current),preview?.before) : "",
                after = Block(Codec.Json(after),preview?.after),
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
                if (sharedHistory && i!=cursor && i+1!=cursor) continue;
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

        internal static bool Equal(object a, object b)
        {
            if (ReferenceEquals(a,b)) return true;
            if (a == null || b == null || a.GetType() != b.GetType()) return false;
            if (a is Array array) return array.Length == ((Array)b).Length &&
                array.Cast<object>().Zip(((Array)b).Cast<object>(),Equal).All(same => same);
            if (a is string || a.GetType().IsValueType) return a.Equals(b);
            return Json(a) == Json(b);
        }

        internal static string Hash(object obj) => HashBytes(Utf8.GetBytes(obj is string str ? str : Json(obj)));
        internal static string HashBytes(byte[] bytes)
        {
            if (bytes == null) return "absent";
            using var h = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","");
        }

        internal static string LegacyBackup(string stamp) => Path.Combine(Root,"v1-"+stamp+".json");

        internal static byte[] ReadExchange(string path)
        {
            using var stream = File.OpenRead(path);
            long size = stream.Length;
            if (size>LIMIT) throw new InvalidDataException("超过 32 MiB 交换上限，保留原件");
            using var reader = new BinaryReader(stream);
            int length = (int)size;
            var bytes = reader.ReadBytes(length);
            if (length!=bytes.Length || stream.ReadByte()!=-1) throw new IOException("草稿读取期间已变化");
            return bytes;
        }

        internal static byte[] Pack(object obj) => PackBody(Json(obj));

        internal static byte[] PackDraft(Draft draft)
        {
            string body = Json(draft);
            var bytes = PackBody(body);
            ReadBody<Draft>(bytes,body);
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
