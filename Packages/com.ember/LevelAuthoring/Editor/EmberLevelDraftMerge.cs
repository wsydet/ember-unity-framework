using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    /// <summary>按稳定身份合并数组，顺序由显式 order 字段表达。删除冲突保留双方原值。</summary>
    internal static class Merge
    {
        #region 内部方法
        private static object Combine(Type type, object ancestor, object draft, object live, string path, bool externalOnly)
        {
            if (Codec.Equal(draft, ancestor)) return live;
            if (Codec.Equal(live, ancestor) || Codec.Equal(live, draft)) return externalOnly ? ancestor : draft;
            if (ancestor != null && draft != null && live != null)
            {
                var element = type.GetElementType();
                var id = element?.GetField("id");
                if (id != null)
                {
                    Dictionary<string,object> Map(object a) =>
                        ((Array)a).Cast<object>().ToDictionary(x => (string)id.GetValue(x));
                    var b = Map(ancestor);
                    var d = Map(draft);
                    var l = Map(live);
                    var list = new List<object>();
                    foreach (var key in b.Keys.Union(d.Keys).Union(l.Keys))
                    {
                        b.TryGetValue(key, out var old);
                        d.TryGetValue(key, out var next);
                        l.TryGetValue(key, out var current);
                        var item = Combine(element, old, next, current, path + "/" + key, externalOnly);
                        if (item != null) list.Add(item);
                    }
                    Array array = Array.CreateInstance(element, list.Count);
                    for (int i = 0; i < list.Count; i++) array.SetValue(list[i], i);
                    return array;
                }
                if (type.IsClass && !type.IsArray && type != typeof(string))
                {
                    object result = Activator.CreateInstance(type);
                    foreach (var field in type.GetFields())
                        field.SetValue(result, Combine(field.FieldType, field.GetValue(ancestor), field.GetValue(draft),
                            field.GetValue(live), path + "/" + field.Name, externalOnly));
                    return result;
                }
            }
            throw new InvalidDataException($"冲突 {path} B={Codec.Value(ancestor)} D={Codec.Value(draft)} L={Codec.Value(live)}");
        }
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static Document Three(Document ancestor, Document draft, Document live)
        {
            var result = ((Document)Combine(typeof(Document), ancestor, draft, live, "room", false)).Copy();
            Changes.Validate(result);
            return result;
        }

        // 外部与草稿恰好改成相同值时，保留本地旧值用于撤销，只向历史传播独立外改。
        internal static Document ExternalOnly(Document ancestor, Document draft, Document live) =>
            (Document)Combine(typeof(Document), ancestor, draft, live, "room", true);
        #endregion
    }
}
