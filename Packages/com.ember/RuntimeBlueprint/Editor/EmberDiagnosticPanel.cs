using System;
using System.Collections.Generic;
using System.Linq;
using Ember.Core;
using Ember.UI;
using UnityEditor;
using UnityEngine;
using D = Ember.Core.EmberDiagnostics;

namespace Ember.RuntimeBlueprint
{
    internal sealed class EmberDiagnosticPanel : IDisposable
    {
        #region 内部参数
        private static readonly string[] Tabs = { "启动与退出", "生命周期", "事件", "资源", "页面与遮幕", "性能", "转场" };
        private readonly List<string> _rows = new();
        private Vector2 _scroll;
        private bool _dirty;
        private float _width;
        private readonly List<string> _matches = new();
        private readonly GUIContent _measure = new();
        internal int Tab { get; set; }
        private string _filter = "";
        private string _range;
        private bool _collecting;
        internal IReadOnlyList<string> Rows => _rows;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private void History(D.History history)
        {
            _rows.Add($"最近 {history.Rows.Count}/256 条 · 覆盖 {history.Lost} 条 · 新 → 旧");
            _rows.AddRange(history.Rows.Reverse());
        }

        private void Events()
        {
            _rows.Add("按键合并所有签名 · 派发计匹配的调用 · 出队含无订阅及抛错 · 常驻不等同泄漏");
            var live = EmberEventBus.Observe();
            var keys = live.Keys.Union(D.Events.Keys).OrderBy(key => key);
            foreach (int key in keys)
            {
                live.TryGetValue(key, out var counts);
                D.Events.TryGetValue(key, out var recent);
                string activity = !D.Enabled ? "未采集" : recent == null && D.Missed > 0 ? "记录不完整" :
                    $"派发 {recent?.Sent ?? 0} · 异常 {recent?.Failed ?? 0} · 延迟入队 {recent?.Posted ?? 0} · 出队 {recent?.Consumed ?? 0}";
                _rows.Add($"键 {key}    订阅 {counts.Subscribers} · 待消费 {counts.Pending}   {activity}");
            }
            if (D.Enabled)
            {
                _rows.Add($"同批异常后丢弃 {D.Dropped} 条");
                History(D.Errors);
            }
        }

        private void Performance()
        {
            _rows.Add("GameLauncher.Update 主线程分段（含嵌套调用） · 不代表全帧 · 编辑器开销会影响结果");
            if (D.Samples.Count == 0) _rows.Add("未取得 Update 样本");
            foreach (var pair in D.Samples)
            {
                var s = pair.Value;
                string blocks = D.AllocationAvailable ? $"GC.Alloc 均值 {s.Allocations / (double)s.Count:F2} 次 · 峰值 {s.MaxAllocations} 次" : "分配计数器不可用或单次达到 4096 次上限";
                _rows.Add($"{pair.Key}  ×{s.Count}    均值 {s.Total / s.Count:F4} ms · 峰值 {s.Peak:F4} ms    {blocks}");
            }
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal static IEnumerable<string> Requests(EUIManager ui) => ui.ObserveRequests();

        internal void Read(EmberSnapshot data)
        {
            _rows.Clear();
            _dirty = true;
            _range = $"快照 {(data.Online ? "#" + data.Generation : "离线")} · 启动代 {D.Generation} · " +
                (D.Enabled ? $"明细自 +{D.Since:F0} ms · 缺口 {D.Missed}（键上限 256 或跨区间）" : "明细关闭 · 启动历史独立");
            if (!D.Available) _rows.Add("未观察到本轮启动，或身份 / 域已变更。重新启动后采集。");
            if (Tab == 0)
            {
                if (D.Available) History(D.Startup);
                return;
            }
            if (!data.Online) _rows.Add("当前未就绪，无法读取活动对象");
            if (Tab is 3 or 5 or 6 && !D.Enabled)
            {
                _rows.Add("请开启明细后复现。不会补录此前请求。");
                return;
            }
            switch (Tab)
            {
                case 1:
                    var life = GameLauncher.CurrentLifetime;
                    _rows.Add($"框架 {life?.State.ToString() ?? "未知"} · 退出原因 {life?.StopReason?.ToString() ?? "—"} · 所有者 {life?.OwnerStatus ?? "未知"}");
                    _rows.Add($"编辑器暂停 {data.EditorPaused} · 世界倍率 {data.UnityScale} · 逻辑暂停 {data.ClockPaused?.ToString() ?? "未知"} · 逻辑倍率 {data.ClockScale}");
                    if (data.Reasons?.Count == 0) _rows.Add("业务暂停来源 · 无");
                    if (data.Reasons == null) _rows.Add("业务暂停来源未知 · 未接入来源，不能按倍率推断");
                    else foreach (var reason in data.Reasons) _rows.Add($"{reason.Source} · {reason.Owner} · {reason.Code}");
                    if (!data.Online) break;
                    _rows.Add("当前状态  " + (data.Current.Type ?? "未知"));
                    foreach (var module in data.Modules.Where(m => m.Active)) _rows.Add($"活动 · 阶段 {module.Phase}   {module.Node.Type}");
                    break;
                case 2:
                    if (data.Online) Events();
                    break;
                case 3:
                    _rows.Add("凭证释放不代表资源卸载 · 自定义后端与裸同步回调的内部操作未知");
                    History(D.Resources);
                    break;
                case 4:
                    if (!data.Online) break;
                    foreach (var page in data.Pages)
                        _rows.Add($"{page.Group} [{page.Index}]  {page.Name} · {page.State} · 关闭中 {page.Closing}");
                    if (EUIManager.TryGetInstance(out var ui)) _rows.AddRange(Requests(ui));
                    else _rows.Add("EUI 管理器未创建");
                    break;
                case 5: Performance(); break;
                case 6:
                    _rows.Add($"活动请求 {data.ActiveRequest?.ToString() ?? "无现场"} · Completion 与可交互分别记录");
                    History(D.Scenes);
                    break;
            }
        }

        internal bool Draw(Vector2 size)
        {
            if (GUI.Button(new Rect(12, 10, 96, 26), "‹ 运行蓝图")) return true;
            GUI.Label(new Rect(122, 13, size.x - 285, 22), _range ?? "读取现场…", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!D.Available))
                if (GUI.Button(new Rect(size.x - 150, 10, 138, 26), _collecting ? "停止并清除明细" : "开启明细采集"))
                {
                    _collecting = !_collecting;
                    D.Collect(_collecting);
                    _rows.Clear();
                }
            int tab = GUI.Toolbar(new Rect(12, 48, size.x - 24, 26), Tab, Tabs);
            if (Tab != tab) { Tab = tab; _scroll = default; _filter = ""; _rows.Clear(); }
            GUI.Label(new Rect(14, 87, 150, 20), "筛选对象、键或请求号");
            string filter = EditorGUI.TextField(new Rect(168, 87, size.x - 180, 20), _filter, EditorStyles.toolbarSearchField);
            if (_dirty || filter != _filter || _rows.Count == 0)
            {
                if (filter != _filter) _scroll = default;
                _filter = filter;
                _dirty = false;
                _matches.Clear();
                _width = 0;
                foreach (string line in _rows)
                {
                    if (line.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _matches.Add(line);
                    _measure.text = line;
                    _width = Mathf.Max(_width, EditorStyles.label.CalcSize(_measure).x + 20);
                }
            }
            var area = new Rect(12, 119, size.x - 24, size.y - 131);
            var content = new Rect(0, 0, Mathf.Max(area.width - 18, _width), _matches.Count * 25);
            _scroll = GUI.BeginScrollView(area, _scroll, content);
            int first = Mathf.Max(0, (int)(_scroll.y / 25));
            for (int i = first; i < _matches.Count && i * 25 <= _scroll.y + area.height; i++)
                GUI.Label(new Rect(8, i * 25, content.width, 23), _matches[i], EditorStyles.label);
            GUI.EndScrollView();
            return false;
        }

        public void Dispose()
        {
            if (_collecting) D.Collect(false);
            _collecting = false;
            _rows.Clear();
        }
        #endregion
    }
}
