using Ember.Table;

namespace Game.Table
{
    /// <summary>阅读页三个存档档位对应的实际播放倍率。</summary>
    [EmberTable("novel_reading")]
    public sealed class NovelReadingRow
    {
        [EmberTableKey, EmberTableColumn("id")]
        public string Id { get; }
        [EmberTableColumn("speed1")]
        public float Speed1 { get; }
        [EmberTableColumn("speed2")]
        public float Speed2 { get; }
        [EmberTableColumn("speed3")]
        public float Speed3 { get; }

        [EmberTableConstructor]
        public NovelReadingRow(string id, float speed1, float speed2, float speed3)
        {
            Id = id;
            Speed1 = speed1;
            Speed2 = speed2;
            Speed3 = speed3;
        }

        public float ResolveSpeed(int level)
        {
            float speed = level == 3 ? Speed3 : level == 2 ? Speed2 : Speed1;
            return speed > 0 && !float.IsInfinity(speed) ? speed : 1f;
        }
    }
}
