// Copyright (c) 2026 Ember Unity Framework. All rights reserved.
// Package: com.ember

using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Ember.Core.Editor
{
    /// <summary>每代目录只解码可见卡片，失败缓存随焦点、目录或手动刷新释放。</summary>
    internal sealed class EmberCardPreview : IDisposable
    {
        #region 内部参数
        internal Texture2D Image { get; private set; }
        internal string Status { get; private set; } = "示意";
        #endregion

        #region 外部方法
        internal EmberCardPreview(TemplateInfo template, string folder)
        {
            try
            {
                EmberTemplateTransaction.ValidatePathLinks(folder);
                EmberEditorMetadataCache.Track(folder, true);
                if (!Directory.Exists(folder)) return;
                foreach (string path in Directory.EnumerateFiles(folder, "*.json").OrderByDescending(p => p, StringComparer.Ordinal))
                {
                    try
                    {
                        EmberTemplateTransaction.ValidatePathLinks(path);
                        EmberEditorMetadataCache.Track(path);
                        if (new FileInfo(path).Length > 65536) throw new InvalidDataException();
                        var record = JsonUtility.FromJson<EmberTemplatePreviewRecord>(File.ReadAllText(path));
                        if (record == null || !EmberTemplatePreviewPanel.SafeImageName(record.imageFile))
                            throw new InvalidDataException();
                        if (record.draft || !EmberTemplatePreviewPanel.IsCurrent(record, template)
                            || string.IsNullOrEmpty(template.contentHash) || template.contentHash != template.versionedContentHash)
                        {
                            Status = record.draft ? "草稿 · 示意" : "过期 · 示意";
                            continue;
                        }
                        string file = Path.Combine(folder, record.imageFile);
                        EmberTemplateTransaction.ValidatePathLinks(file);
                        EmberEditorMetadataCache.Track(file);
                        var bytes = EmberTemplatePreviewPanel.ReadImageBytes(file);
                        if (Ember.Basic.CryptographyUtils.GetMD5(bytes) != record.imageHash || !Fits(bytes))
                            throw new InvalidDataException();
                        Image = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                        if (!Image.LoadImage(bytes, true)) throw new InvalidDataException();
                        Status = "版本截图";
                        return;
                    }
                    catch (Exception) { Dispose(); Status = "异常 · 示意"; }
                }
            }
            catch (Exception) { Status = "不可读 · 示意"; }
        }

        public void Dispose()
        {
            if (Image != null) UnityEngine.Object.DestroyImmediate(Image);
            Image = null;
        }

        // 在原生解码前限制 PNG IHDR、JPEG SOF 的长边与总像素。
        internal static bool Fits(byte[] bytes)
        {
            int Word(int i) => bytes[i] * 256 + bytes[i + 1];
            bool Safe(int w, int h) => w > 0 && h > 0 && w <= 8192 && h <= 8192 && (long)w * h <= 16777216;
            if (bytes.Length < 24) return false;
            if (Word(0) == 0x8950 && Word(2) == 0x4e47 && Word(4) == 0x0d0a && Word(6) == 0x1a0a)
                return Word(12) == 0x4948 && Word(14) == 0x4452 && Word(16) == 0 && Word(20) == 0
                    && Safe(Word(18), Word(22));
            if (Word(0) != 0xffd8) return false;
            for (int i = 2; i + 9 < bytes.Length && bytes[i] == 255;)
            {
                int marker = bytes[i + 1];
                int size = Word(i + 2);
                if (size < 2 || size > bytes.Length - i - 2 || marker == 0xda) return false;
                if (marker >= 0xc0 && marker <= 0xc3) return size >= 8 && Safe(Word(i + 7), Word(i + 5));
                i += 2 + size;
            }
            return false;
        }
        #endregion
    }
}
