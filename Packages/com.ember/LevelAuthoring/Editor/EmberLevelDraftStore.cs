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
    }

    [Serializable]
    internal sealed class Draft
    {
        public int schema = 1, cursor;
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

        internal void Record(string id, string digest, Document after, Impact impact)
        {
            var entry = new Step
            {
                id = id, digest = digest, before = Codec.Json(current), after = Codec.Json(after),
                version = checked(++version), cursor = ++cursor, impact = Codec.Json(impact)
            };
            history = history.Take(cursor - 1).Append(entry).ToArray();
            receipts = receipts.Append(new Step {id = id,digest = digest,version = version,cursor = cursor}).ToArray();
            current = after;
        }

        internal void Validate(RoomKey expected)
        {
            if (schema != 1 || version < 0 || cursor < 0 || cursor > history.Length || !Codec.Equal(key,expected)
                || string.IsNullOrWhiteSpace(slot) || string.IsNullOrWhiteSpace(lineage))
                throw new InvalidDataException("草稿版本、来源或游标错误");
            Changes.Validate(ancestor);
            Changes.Validate(applied);
            Changes.Validate(current);
            var ids = receipts.ToDictionary(r => r.id);
            if (receipts.Any(r => string.IsNullOrWhiteSpace(r.id) || string.IsNullOrWhiteSpace(r.digest)
                || r.cursor < 1 || r.version < 1)) throw new InvalidDataException("操作回执无效");
            string previous = null;
            var replayed = new HashSet<string>();
            for (int i = 0; i < history.Length; i++)
            {
                var step = history[i];
                if (!replayed.Add(step.id) || !ids.TryGetValue(step.id,out var receipt) || step.digest != receipt.digest ||
                    step.cursor != receipt.cursor || step.version != receipt.version ||
                    string.IsNullOrWhiteSpace(step.id) || step.cursor != i + 1 || previous != null && previous != step.before ||
                    cursor == i && step.before != Codec.Json(current) || cursor == i + 1 && step.after != Codec.Json(current))
                    throw new InvalidDataException("历史链不一致 " + step.id);
                var before = Codec.Parse<Document>(step.before);
                var after = Codec.Parse<Document>(step.after);
                if (step.before != Codec.Json(before) || step.after != Codec.Json(after))
                    throw new InvalidDataException("历史快照格式错误 " + step.id);
                Changes.Validate(before);
                Changes.Validate(after);
                previous = step.after;
            }
        }

        // 历史快照以接收端实值重放。cursor 与 applied 分离，应用不裁剪重做分支。
        internal void Rebase(Document common, Document live)
        {
            Document Map(Document doc) => Merge.Three(common,doc,live);
            var external = Merge.ExternalOnly(common,current,live);
            current = Map(current);
            foreach (var step in history)
            {
                step.before = Codec.Json(Merge.Three(common,Codec.Parse<Document>(step.before),external));
                step.after = Codec.Json(Merge.Three(common,Codec.Parse<Document>(step.after),external));
            }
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
        private const int LIMIT = 32 * 1024 * 1024;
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

        internal static byte[] Pack(object obj)
        {
            string body = Json(obj);
            var data = Utf8.GetBytes(JsonUtility.ToJson(new Envelope {format=1,sha256=Hash(body),body=body},true));
            if (data.Length > LIMIT) throw new InvalidDataException("超过交换大小上限");
            return data;
        }

        internal static T Unpack<T>(byte[] bytes)
        {
            if (bytes == null || bytes.Length > LIMIT) throw new InvalidDataException("无效交换大小");
            var text = Utf8.GetString(bytes).Replace("\r\n","\n");
            var envelope = Parse<Envelope>(text);
            if (envelope == null || envelope.format != 1 || envelope.sha256 != Hash(envelope.body)
                || text != JsonUtility.ToJson(envelope,true).Replace("\r\n","\n"))
                throw new InvalidDataException("格式或摘要不符，保留原件");
            var result = Parse<T>(envelope.body);
            if (Json(result) != envelope.body) throw new InvalidDataException("未知字段或格式不兼容");
            return result;
        }
        #endregion
    }
}
