using System;
using System.Collections.Generic;
using Ember.Basic;
using Ember.Core.Fsm;
using UnityEngine;

namespace Game.HiddenObject
{
    public sealed class HiddenObjectChapters : EmberBaseSO
    {
        #region 编辑器面板参数
        [SerializeField] private HiddenObjectChapter[] _chapters = Array.Empty<HiddenObjectChapter>();
        #endregion
        #region 内部参数
        public IReadOnlyList<HiddenObjectChapter> Chapters => _chapters;
        #endregion
        #region 外部方法
        public void Configure(params HiddenObjectChapter[] chapters) => _chapters = chapters;
        public HiddenObjectLevel Find(string id)
        { foreach (var c in _chapters) foreach (var l in c.Levels) if (l != null && l.Id == id) return l; return null; }
        public void Validate()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal); var chapterIds = new HashSet<string>(StringComparer.Ordinal);
            if (_chapters.Length == 0) throw new ArgumentException("ChaptersEmpty: chapters / 请添加章节");
            foreach (var c in _chapters)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.Id) || !chapterIds.Add(c.Id) || c.Levels.Count == 0)
                    throw new ArgumentException("ChapterInvalid: chapters / 章节ID重复或没有关卡");
                foreach (var l in c.Levels)
                    if (l == null || string.IsNullOrWhiteSpace(l.Id) || !ids.Add(l.Id)) throw new ArgumentException("LevelIdDuplicate: " + c.Id + " / 修正关卡引用或ID");
            }
        }
        #endregion
    }
}
