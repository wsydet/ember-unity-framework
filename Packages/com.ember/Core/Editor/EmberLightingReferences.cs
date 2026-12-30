// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Ember.Core.Editor
{
    /// <summary>仅识别 Unity 2019 小端、含类型树、无脚本与路径型外部引用的 v21 灯光数据。</summary>
    internal static class EmberLightingReferences
    {
        internal const string Falcon = "Assets/ThirdParty/Feel/FeelDemosHDRP/Falcon/FalconHDRP/FeelFalconLightingData.asset";
        internal const string Scene = "Assets/ThirdParty/Feel/FeelDemosHDRP/Falcon/FalconHDRP.unity";
        internal const string SceneGuid = "af46e8af2091e424fa0284d75d54e9c6";

        // 首次导入 45ec3a037 的对象区短一字节。仅证明引用表，不能据此加载或修复对象。
        internal static void CheckFalcon(byte[] bytes, bool retiringScene)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            if (bytes.Length != 62203 || BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "") !=
                "A0EFBDF75C7D344834F4E5A22F6C2A79D9AD269654972D7D8A0E3E117FBE063C")
                throw new InvalidDataException("Falcon 原件变化，不能沿用引用证明");
            var ids = ReadCore(bytes, true);
            if (ids.Length != 1 || ids[0] != SceneGuid || retiringScene)
                throw new InvalidDataException("Falcon 外部表变化或引用待失效场景");
        }

        internal static string[] Read(byte[] bytes) => ReadCore(bytes, false);

        private static string[] ReadCore(byte[] bytes, bool falcon)
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream);
            void Require(bool valid)
            {
                if (!valid) throw new InvalidDataException("不支持或损坏的灯光数据，偏移 " + stream.Position);
            }
            int Header() => reader.ReadByte() << 24 | reader.ReadByte() << 16 | reader.ReadByte() << 8 | reader.ReadByte();
            int end = checked(Header() + 20);
            int declared = Header();
            if (!falcon && declared != bytes.Length)
                throw new InvalidDataException($"原生文件长度不符，声明 {declared} 字节，实际 {bytes.Length} 字节");
            Require(Header() == 21);
            int data = Header();
            if (falcon) Require(end == 17663 && data == 17664 && declared == 62204);
            Require(end > 20 && end <= data && data < bytes.Length && (data & 15) == 0 && reader.ReadInt32() == 0);
            int count = 0;
            while (reader.ReadByte() != 0) Require(++count <= 32);
            Require(Regex.IsMatch(Encoding.ASCII.GetString(bytes, 20, count), @"\A2019\.[34]\.\d+f\d+\z"));
            Require(reader.ReadInt32() == -2 && reader.ReadByte() == 1);
            int types = reader.ReadInt32();
            Require(types >= 1 && types <= 3);
            var classes = new HashSet<int>();
            for (int i = 0; i < types; i++)
            {
                int type = reader.ReadInt32();
                Require((type == 1120 || type == 258 || type == 43) && classes.Add(type));
                Require(reader.ReadByte() == 0 && reader.ReadInt16() == -1);
                stream.Position += 16;
                int nodes = reader.ReadInt32(), strings = reader.ReadInt32();
                Require(nodes > 0 && strings > 0 && stream.Position + 32L * nodes + strings + 4 <= end);
                int table = checked((int)(stream.Position + 32L * nodes));
                int depth = -1;
                for (int node = 0; node < nodes; node++)
                {
                    reader.ReadUInt16();
                    int level = reader.ReadByte();
                    Require(node == 0 ? level == 0 : level > 0 && level <= depth + 1);
                    depth = level;
                    reader.ReadByte();
                    for (int field = 0; field < 2; field++)
                    {
                        uint address = reader.ReadUInt32();
                        if ((address & 0x80000000) != 0) continue;
                        Require(address < strings && Array.IndexOf(bytes, (byte)0, table + (int)address,
                            strings - (int)address) >= 0);
                    }
                    stream.Position += 20;
                }
                Require(stream.Position == table && bytes[table + strings - 1] == 0);
                stream.Position += strings;
                Require(reader.ReadInt32() == 0);
            }
            Require(classes.Contains(1120));
            int objects = reader.ReadInt32();
            if (falcon) Require(types == 2 && objects == 2);
            Require(objects > 0 && stream.Position + 20L * objects <= end);
            stream.Position = (stream.Position + 3) & ~3L;
            var ids = new HashSet<long>();
            var spans = new List<(long start, long end)>();
            for (int i = 0; i < objects; i++)
            {
                Require(ids.Add(reader.ReadInt64()));
                long offset = reader.ReadUInt32(), length = reader.ReadUInt32();
                int index = reader.ReadInt32();
                if (falcon) Require(index == i && (i == 0 ? offset == 0 && length == 44164
                    : offset == 44168 && length == 372 && data + offset + length == bytes.Length + 1));
                Require(length > 0 && data + offset + length <= declared && index >= 0 && index < types);
                spans.Add((offset, offset + length));
            }
            spans.Sort();
            for (int i = 1; i < spans.Count; i++) Require(spans[i - 1].end <= spans[i].start);
            Require(reader.ReadInt32() == 0);
            int external = reader.ReadInt32();
            Require(external > 0 && stream.Position + 22L * external + 5 == end);
            var result = new string[external];
            for (int i = 0; i < external; i++)
            {
                Require(reader.ReadByte() == 0);
                var guid = new StringBuilder(32);
                for (int j = 0; j < 16; j++)
                {
                    byte value = reader.ReadByte();
                    guid.Append((value & 15).ToString("x")).Append((value >> 4).ToString("x"));
                }
                result[i] = guid.ToString();
                Require(result[i] != new string('0', 32) && reader.ReadInt32() == 3 && reader.ReadByte() == 0);
            }
            Require(reader.ReadInt32() == 0 && reader.ReadByte() == 0 && stream.Position == end);
            return result;
        }
    }
}
