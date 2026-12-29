using System;
using System.IO;
using System.IO.Compression;

namespace Ember.LevelAuthoring.Editor.Editing
{
    // 每块独立解码。先检查声明及累计大小，再分配，最后验证实际长度和原文摘要。
    internal static class EmberDraftBlock
    {
        #region 内部参数
        internal const int EXPANDED_LIMIT = 128 * 1024 * 1024;
        private static readonly System.Text.UTF8Encoding Utf8 = new(false,true);
        #endregion
        // --------------------------------------------------------
        #region 外部方法
        internal static string Encode(string text) => Encode(Utf8.GetBytes(text));

        internal static string Encode(byte[] bytes)
        {
            if (bytes.Length > Codec.LIMIT) throw new InvalidDataException(Codec.CAPACITY_ERROR);
            using var output = new MemoryStream();
            using (var zip = new DeflateStream(output,CompressionLevel.Fastest,true))
                zip.Write(bytes,0,bytes.Length);
            string block = bytes.Length.ToString("X8") + Codec.HashBytes(bytes) + Convert.ToBase64String(output.ToArray());
            Decode(block);
            return block;
        }

        internal static int Length(string block)
        {
            if (block == null || block.Length < 72 ||
                !int.TryParse(block.Substring(0,8),System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture,out int n) || n < 0 || n > Codec.LIMIT)
                throw new InvalidDataException("无效草稿块长度");
            return n;
        }

        internal static byte[] Decode(string block)
        {
            int n = Length(block);
            using var input = new MemoryStream(Convert.FromBase64String(block.Substring(72)));
            using var zip = new DeflateStream(input,CompressionMode.Decompress);
            var bytes = new byte[n];
            int read;
            for (int offset=0; offset<n; offset+=read)
            {
                read = zip.Read(bytes,offset,n-offset);
                if (read == 0) throw new InvalidDataException("草稿块不完整");
            }
            if (zip.ReadByte()!=-1 || Codec.HashBytes(bytes)!=block.Substring(8,64))
                throw new InvalidDataException("草稿块长度或摘要不符");
            return bytes;
        }

        internal static string Text(string block) => Utf8.GetString(Decode(block));
        #endregion
    }
}