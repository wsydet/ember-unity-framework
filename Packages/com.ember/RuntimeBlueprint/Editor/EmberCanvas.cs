using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    internal sealed partial class EmberCanvas
    {
        #region 内部参数
        private sealed class Item
        {
            internal int Id, Order, Phase;
            internal Kind Type;
            internal string Title, Info, Status, Role;
            internal bool Ready, Top;
            internal string Level;
            internal EmberNode Node;
            internal EmberPageSnapshot Row;
            internal Vector2 Center;
            internal Rect Bounds;
            internal double Glow;
        }

        private readonly Action _repaint;
        private readonly Dictionary<int, Item> _items = new();
        // 未构造的声明没有实例号，必须保留程序集和完整类型。逐字段比较避免值类型反射哈希。
        private static (Kind, long, long, string, string, long, long, long?, long) Key(Kind kind, EmberNode n)
            => (kind, n.Generation, n.Id, n.Assembly, n.Type, n.Presentation, n.OpenRequest, n.Binding, n.Gap);
        private readonly Dictionary<(Kind, long, long, string, string, long, long, long?, long), Item> _previous = new();
        private readonly Section _managers = new(Kind.Manager), _modules = new(Kind.Module),
            _pages = new(Kind.Page), _cache = new(Kind.Page);
        private readonly List<Item> _draw = new();
        private readonly Dictionary<long, (EmberFact Push, EmberFact End, double Deadline)> _pending = new();
        private readonly List<long> _remove = new();
        private EmberSession _session;
        private EmberSnapshot _data;
        private long _gap;
        private string _layerSummary;
        private int _serial, _selected, _hover;
        private string _last = "";
        private double _until;
        private bool _lit;
        private static double Now => EditorApplication.timeSinceStartup;
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private void Reset()
        {
            Stop();
            _flows.Clear();
            _items.Clear();
            _previous.Clear();
            _draw.Clear();
            _pending.Clear();
            _remove.Clear();
            _matches.Clear();
            _previousClick = null;
            _selected = _hover = _flashId = _cursor = _serial = 0;
            _query = _last = "";
            _results = _drag = _lit = false;
            _flashEnd = _stateUntil = _until = 0;
            foreach (var group in new[] { _managers, _modules, _pages, _cache })
            {
                group.Items.Clear();
                group.Sorted.Clear();
                group.Visible.Clear();
                group.Page = 0;
                group.Dirty = true;
            }
        }

        private static string Flag(bool? b) => b == true ? "是" : b == false ? "否" : "未知";
        private static string ShortName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未知";
            var s = name.Substring(Math.Max(name.LastIndexOf('.'), name.LastIndexOf('+')) + 1);
            foreach (var suffix in new[] { "Manager", "Module", "Page", "State" })
                if (s.Length > suffix.Length && s.EndsWith(suffix, StringComparison.Ordinal)) s = s[..^suffix.Length];
            if (s.StartsWith("Ember", StringComparison.Ordinal) && s.Length > 5) s = s[5..];
            if (s.StartsWith("EUI", StringComparison.Ordinal) && s.Length > 3) s = s[3..];
            return s;
        }

        private static string Role(EmberPageSnapshot row) => row.Group switch
        {
            "Main" => "主栈", "Overlay" => "覆盖", "TopMost" => "顶层", "Free" => "独立",
            "Background" => "背景", "Popup" => "弹窗", "Cache" => "缓存",
            "LeavingMain" => "主页退场", "LeavingPopup" => "弹窗退场", _ => "未路由"
        };

        private static string PageStatus(EmberPageSnapshot p)
        {
            if (p.Disposed) return "已销毁";
            if (p.Cached) return p.Expired ? "已到期" : p.Remaining?.ToString("0.0秒") ?? "等待";
            if (p.State == Ember.UI.PageState.Showing && !p.Closing) return "显现中";
            if (p.Closing) return "退场";
            if (p.Node.Presentation < 0) return p.OpenStage == "Pending" ? "待显示" : "未确认";
            if (p.Covered || p.ViewportCover || p.PopupCover) return "遮挡";
            if (p.Visible != true) return p.Visible == null ? "未知" : p.State == Ember.UI.PageState.Closed ? "关闭" : "隐藏";
            if (p.Blocked || p.Interactable == false || p.Raycasts == false) return "限输入";
            if (p.State == Ember.UI.PageState.Paused) return "显示·停";
            return p.Takeover == true ? "接管" : "显示";
        }

        private Item Add(Section group, EmberNode node, string title, string status, bool ready, string info)
        {
            var key = Key(group.Type, node);
            bool exists = _previous.TryGetValue(key, out var item);
            if (!exists) item = new Item { Id = ++_serial, Node = node, Type = group.Type };
            if (Online && group.Type != Kind.Page && (!exists || item.Info != info)) Glow(item);
            item.Title = string.IsNullOrEmpty(title) ? node.Type : title;
            item.Status = status;
            item.Info = info;
            item.Order = group.Items.Count + 1;
            item.Ready = ready;
            group.Items.Add(item);
            _items.Add(item.Id, item);
            return item;
        }

        private void Glow(Item item)
        {
            item.Glow = _until = Now + .85;
            _lit = true;
        }

        private void Populate(EmberSnapshot data)
        {
            foreach (var n in _items.Values) _previous.Add(Key(n.Type, n.Node), n);
            _items.Clear();
            foreach (var group in new[] { _managers, _modules, _pages, _cache })
            {
                group.Items.Clear();
                group.Dirty = true;
            }
            foreach (var m in data.Managers)
                Add(_managers, m.Node, m.Node.Type, m.Result, m.Result == "Initialized", m.Result ?? "未知");
            foreach (var m in data.Modules)
            {
                string state = !m.Enabled ? "禁用" : m.Node.Id == 0 ? "声明" : m.Active ? "激活" :
                    m.Result?.Contains("Fail") == true ? "失败" : m.EverInitialized ? "已停" : "未激活";
                Add(_modules, m.Node, m.Node.Type, state, m.Active,
                    $"P{m.Phase} · {state}  启用 {Flag(m.Enabled)}  曾初始化 {Flag(m.EverInitialized)}  {m.Result}  {m.Reset}" +
                    (m.TestAssembly ? " · 测试程序集" : "")).Phase = m.Phase;
            }
            long main = data.Pages.Where(p => p.Group == "Main" && p.Index >= 0).OrderBy(p => p.Index).LastOrDefault().Node.Id;
            int Rank(EmberPageSnapshot p) => p.Index < 0 || main == 0 ? 0 :
                p.Group == "Popup" && p.Owner.Id == main ? 2 : p.Node.Id == main ? 1 : 0;
            var top = data.Pages.Where(p => Rank(p) > 0).OrderBy(Rank).ThenBy(p => p.Index).LastOrDefault().Node;
            bool Known(EmberPageSnapshot p) => p.Context != null && p.LayerValue.HasValue && p.Order.HasValue;
            var visible = data.Pages.Where(p => !p.Cached && !p.Disposed && p.Visible == true).ToArray();
            var levels = visible.Where(Known).Select(p => (p.Context, p.LayerValue, p.Order)).Distinct().Count();
            _layerSummary = $"UI   显示 {visible.Length}   /   {levels} 层   ·   未知 {visible.Count(p => !Known(p))}";
            var groups = data.Pages.Where(Known).Select(p => p.Context).Distinct().OrderBy(x => x, StringComparer.Ordinal)
                .Select((key, i) => (key, i)).ToDictionary(x => x.key, x => x.i + 1);
            // 列表从前到后。组号只标识上下文，相机同层没有可靠的逐页渲染先后。
            foreach (var p in data.Pages.OrderByDescending(p => p.Visible == true)
                         .ThenBy(p => Known(p) ? groups[p.Context] : int.MaxValue)
                         .ThenByDescending(p => Known(p) ? p.LayerValue : null)
                         .ThenByDescending(p => Known(p) ? p.Order : null)
                         .ThenByDescending(p => Known(p) && p.Overlay ? p.RenderOrder : null)
                         .ThenBy(p => p.Node.Id))
            {
                var node = p.Node;
                string role = Role(p) + (p.Index < 0 ? "" : $" {p.Index + 1}");
                var n = Add(p.Cached ? _cache : _pages, node, p.Name, PageStatus(p), p.Visible == true,
                    $"{role}  #{node.Id} / 显示代次 {Presentation(node)}  {p.State}  显示 {Flag(p.Visible)}  输入 {Flag(p.Interactable)}  模态锁 {Flag(p.Blocked)}  遮挡 {Flag(p.Covered)}  接管 {Flag(p.Takeover)}");
                n.Row = p;
                n.Top = top.Id != 0 && node.Equals(top);
                n.Role = role;
                n.Level = Known(p) ? $"组{groups[p.Context]}   层 {p.LayerValue}   Order {p.Order}" : "层级未知";
                n.Info = n.Level + "    " + n.Info;
            }
            _previous.Clear();
            if (_selected != 0 && !_items.ContainsKey(_selected))
            {
                Stop();
                _selected = 0;
                _last = "选择已失效 · 请重新搜索";
            }
            if (Online && (_data.Current.Id != data.Current.Id || _data.ClockPaused != data.ClockPaused ||
                _data.EditorPaused != data.EditorPaused || _data.Overlays.Count != data.Overlays.Count))
            {
                _stateUntil = _until = Now + .85;
                _lit = true;
            }
            _data = data;
        }

        private static string Presentation(EmberNode node) => node.Presentation < 0 ? "未决" : node.Presentation.ToString();

        private void Consume(EmberFact f)
        {
            if (f.Generation != _data.Generation) return;
            if (f.Kind is "PopMain" or "PopPopup" or "Cached" or "ReuseTaken" or "Destroyed")
            {
                _remove.Clear();
                foreach (var pair in _pending)
                    if (pair.Value.Push.To.Id == f.From.Id) _remove.Add(pair.Key);
                foreach (long request in _remove) _pending.Remove(request);
            }
            if (f.Stage == "Commit") QueueFlow(f);
            if (f.Kind is "PushMain" or "PushPopup" or "PopMain" or "PopPopup")
            {
                string op = f.Kind switch { "PushMain" => "主页入栈", "PushPopup" => "弹窗入栈",
                    "PopMain" => "主页退栈", _ => "弹窗退栈" };
                _last = $"{op} #{(f.Kind.StartsWith("Push") ? f.To.Id : f.From.Id)} · 逻辑";
                if (f.Stage == "Pending" && Endpoint(f.From) is Item origin) Glow(origin);
            }
            if (f.Kind is "Cached" or "ReuseTaken" or "Destroyed")
            {
                string action = f.Kind == "Cached" ? "进入缓存" : f.Kind == "ReuseTaken" ? "取回复用" : "已销毁";
                _last = $"#{f.From.Id} · {action}";
            }
            if (f.Request == 0) return;
            if (f.Kind is "PushMain" or "PushPopup")
            {
                if (f.Stage == "Pending" && f.To.Presentation == -1 && f.To.Gap == _gap && _pending.Count < 64)
                    _pending[f.Request] = (f, default, Now + 30);
                return;
            }
            if (f.Kind != "RouteOpen" || !_pending.Remove(f.Request, out var pending)) return;
            if (f.Stage != "Opened") _last = $"显示请求 {f.Request} · {f.Stage}";
            if (f.Stage == "Opened" && f.To.Gap == _gap && f.Sequence > pending.Push.Sequence &&
                f.To.Id == pending.Push.To.Id && f.To.Presentation >= 0 && pending.Deadline >= Now)
                _pending[f.Request] = (pending.Push, f, Now + 1);
        }

        private bool Confirm()
        {
            _remove.Clear();
            bool changed = false;
            foreach (var pair in _pending)
            {
                var (push, end, deadline) = pair.Value;
                if (Now >= deadline) { _remove.Add(pair.Key); continue; }
                if (end.Kind == null) continue;
                foreach (var item in _pages.Items)
                {
                    if (!item.Node.Equals(end.To)) continue;
                    if (_session.MatchesOpen(push, end, item.Row))
                    {
                        Glow(item);
                        _last = $"#{item.Node.Id} · 已显示";
                        // 仅在 MatchesOpen 后采用真实结果节点，原始 Pending 保持不可变。
                        if (Endpoint(push.From) is Item source && source != item &&
                            (push.Kind == "PushMain" ? item.Row.Group == "Main" && source.Row.Group == "Main" :
                                item.Row.Group == "Popup" && item.Row.Owner.Equals(push.From)))
                        {
                            if (_flows.Count == 8) _flows.RemoveAt(0);
                            _flows.Add(new Flow { Fact = push, End = end, Start = Now });
                        }
                        changed = true;
                    }
                    _remove.Add(pair.Key);
                    break;
                }
            }
            foreach (long request in _remove) _pending.Remove(request);
            return changed;
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal EmberCanvas(Action repaint) => _repaint = repaint;
        internal bool Online => _data?.Online == true;
        internal bool Invalid => Online && (!_session.Online || _gap != _session.ChangesLost);

        internal bool Read(EmberSession session)
        {
            var data = session.Capture();
            long gap = session.ChangesLost;
            bool reset = _session != session || _data?.Generation != data.Generation || gap != _gap;
            if (reset)
            {
                Reset();
                _session = session;
                _gap = gap;
                _data = null;
            }
            bool fresh = data != _data;
            if (fresh) Populate(data);
            if (session.Online)
            {
                var batch = session.DrainChanges();
                if (!reset && batch.Count != 0)
                {
                    foreach (var f in batch) Consume(f);
                    fresh = true;
                }
            }
            bool glow = Confirm() | ResolveFlows() | ReadTrace();
            bool expired = _lit && Now >= Math.Max(_until, _flashEnd);
            if (expired) _lit = false;
            return fresh || glow || expired;
        }
        #endregion
    }
}
