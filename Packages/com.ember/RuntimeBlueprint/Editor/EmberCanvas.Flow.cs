using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ember.RuntimeBlueprint
{
    public sealed partial class EmberSession
    {
        // 只读复核缓存快照与当前源之间的短暂空档。退场页不能用来定位、追踪或证明恢复。
        internal bool LiveState(EmberFact f) => Online && Node(_fsm.Current).Equals(f.To) &&
            Node(_fsm.Previous).Equals(f.From);

        internal bool LivePage(EmberPageSnapshot row, bool leaving)
        {
            if (!Online || row.Node.Gap != ChangesLost || row.Node.Presentation < 0 ||
                row.Node.Presentation != row.CompletedPresentation || !row.Node.Binding.HasValue) return false;
            if (!leaving) return Find(row.Node) is { CloseRequested: false, IsClosing: false } live &&
                live.State != Ember.UI.PageState.Closed && live.GameObject.scene.isLoaded;
            if (_context == null) return false;
            foreach (var route in _context.Routes())
            {
                var page = route.Page;
                if (route.Group == row.Group && page != null && page.RouteRemoved && !page.IsDisposed &&
                    page.GameObject && page.CompletedPresentation == row.CompletedPresentation &&
                    Node(page).Equals(row.Node) && page.State != Ember.UI.PageState.Closed) return true;
            }
            return false;
        }
    }

    internal sealed partial class EmberCanvas
    {
        #region 内部参数
        private sealed class Flow
        {
            internal EmberFact Fact, End;
            internal EmberNode Destination => End.Kind == null ? Fact.To : End.To;
            internal double Start;
            internal bool State, Leaving, Active;
            internal Item Source, Target;
            internal string Label;
        }
        private readonly List<Flow> _flows = new(8);
        private double _nextPaint;
        private bool _motion = true;
        private const double DURATION = .85;
        private Vector2 CurrentPoint => new(133, _board.y / 2 - 93);
        private Vector2 PreviousPoint => new(105, _board.y / 2 + 114);
        private Vector2 OverlayPoint => new(244, _board.y / 2 + 55);
        #endregion

        // --------------------------------------------------------
        #region 内部方法
        private void QueueFlow(EmberFact f)
        {
            bool state = f.Kind is "TransitionTo" or "Push" or "Pop";
            bool leaving = f.Kind is "PopMain" or "PopPopup";
            if (state) _flows.RemoveAll(x => x.State);
            if (leaving) _flows.RemoveAll(x => !x.State && x.Destination.Id == f.From.Id);
            if (f.Stage != "Commit" || state && f.Request == 0 ||
                !state && !leaving && f.Kind is not ("PushMain" or "PushPopup")) return;
            if (_flows.Count == 8) _flows.RemoveAt(0);
            _flows.Add(new Flow { Fact = f, State = state, Leaving = leaving, Start = Now });
        }

        private Item Endpoint(EmberNode node, string group = null)
        {
            if (node.Id == 0 || node.Presentation < 0 || node.Gap != _gap) return null;
            foreach (var item in _pages.Items)
            {
                var row = item.Row;
                if (item.Node.Id != node.Id || !item.Node.Equals(node) || row.Cached || row.Disposed ||
                    (group == null ? row.Index < 0 || row.Closing : row.Group != group)) continue;
                if (_session.LivePage(row, group != null)) return item;
            }
            return null;
        }

        private bool Valid(Flow flow)
        {
            var f = flow.Fact;
            if (flow.State)
                return _session.LiveState(f) && _data.Current.Equals(f.To) && _data.Previous.Equals(f.From) &&
                    (f.Kind != "Push" || _data.Overlays.Count > 0 && _data.Overlays[0].Node.Equals(f.From));
            return flow.Source != null && flow.Target != null &&
                Endpoint(f.From, flow.Leaving ? (f.Kind == "PopMain" ? "LeavingMain" : "LeavingPopup") : null) == flow.Source &&
                Endpoint(flow.Destination) == flow.Target;
        }

        private bool ResolveFlows()
        {
            bool changed = false;
            for (int i = _flows.Count - 1; i >= 0; i--)
            {
                var flow = _flows[i];
                var f = flow.Fact;
                if (Now - flow.Start >= DURATION || flow.Active && !Valid(flow))
                {
                    _flows.RemoveAt(i);
                    changed = true;
                    continue;
                }
                if (flow.Active) continue;
                if (flow.State)
                {
                    if (!Valid(flow)) continue;
                    _lit = true;
                    _stateUntil = _until = Now + DURATION;
                }
                else
                {
                    flow.Source = Endpoint(f.From, flow.Leaving ?
                        (f.Kind == "PopMain" ? "LeavingMain" : "LeavingPopup") : null);
                    flow.Target = Endpoint(flow.Destination);
                    // Pop 可能早于快照。只有离栈事实仍有同代退场卡时才允许画返回曲线。
                    if (flow.Leaving && flow.Source == null && EndpointInStack(f.From)) continue;
                    if (flow.Target == null && !flow.Leaving) continue;
                    if (flow.Source != null) Glow(flow.Source);
                    if (flow.Target != null) Glow(flow.Target);
                }
                changed = true;
                if (f.From.Id == 0 || flow.Destination.Id == 0 || f.From.Id == flow.Destination.Id ||
                    !flow.State && (flow.Source == null || flow.Target == null))
                {
                    _flows.RemoveAt(i);
                    continue;
                }
                flow.Start = Now;
                flow.Active = true;
                flow.Label = f.Kind switch
                {
                    "Push" => "状态覆盖", "Pop" => "状态返回", "TransitionTo" => "状态切换",
                    "PopMain" => "主页出栈", "PopPopup" => "弹窗出栈",
                    "PushMain" => "主页入栈", _ => "弹窗入栈"
                };
            }
            return changed;
        }

        private bool EndpointInStack(EmberNode node)
        {
            foreach (var n in _pages.Items)
                if (n.Row.Index >= 0 && n.Node.Equals(node)) return true;
            return false;
        }

        private bool InView(Vector2 point) => new Rect(Vector2.zero, _view.size).Contains(At(point));

        private void PaintFlows()
        {
            bool labeled = false;
            for (int i = _flows.Count - 1; i >= 0; i--)
            {
                var flow = _flows[i];
                if (!flow.Active || !Valid(flow)) continue;
                float age = (float)(Now - flow.Start);
                if (age >= DURATION) continue;
                Vector2 a, b, control;
                var ink = flow.State ? AMBER : VIOLET;
                if (flow.State)
                {
                    bool push = flow.Fact.Kind == "Push";
                    var p = push ? OverlayPoint : PreviousPoint;
                    if (!InView(p) || !InView(CurrentPoint)) continue;
                    var dir = (CurrentPoint - p).normalized;
                    a = p + dir * (push ? 62 : 66);
                    b = CurrentPoint - dir * 90;
                    control = (a + b) * .5f + new Vector2(-dir.y, dir.x) * (push ? 42 : -46);
                    Orbit(p, push ? 63 : 67, 48, Color.clear, ink, 2);
                    GridText(new Vector2(261, _board.y / 2 - 32), 106, flow.Label, ink, 12, true);
                }
                else
                {
                    if (!_pages.Visible.Contains(flow.Source) || !_pages.Visible.Contains(flow.Target) ||
                        !InView(flow.Source.Center) || !InView(flow.Target.Center)) continue;
                    a = flow.Source.Center + Vector2.left * 130;
                    b = flow.Target.Center + Vector2.left * 130;
                    control = (a + b) * .5f + Vector2.left * 55;
                    if (!labeled && _pages.Hidden == 0) GridText(new Vector2(_pages.Area.center.x, 40), 272,
                        $"{flow.Label}   #{flow.Fact.From.Id} → #{flow.Destination.Id}", ink, 12, true);
                    labeled = true;
                }
                if (!InView(a) || !InView(b)) continue;
                PaintPath(a, control, b, ink, age);
            }
        }

        private void PaintPath(Vector2 a, Vector2 c, Vector2 b, Color ink, float age)
        {
            Vector2 Point(float t) => (1-t)*(1-t)*a + 2*(1-t)*t*c + t*t*b;
            float phase = _motion ? Mathf.Clamp01(age / .68f) : 1;
            ink.a = _motion ? Mathf.Clamp01((.85f-age)/.2f) : 1;
            var path = new Vector2[25];
            for (int i=0; i<path.Length; i++) path[i] = Point(i/24f);
            Stroke(ink, 3, path);
            var d = (b-c).normalized;
            var wing = new Vector2(-d.y,d.x)*5;
            Shape(ink, ink, 1, b, b-d*11+wing, b-d*11-wing);
            if (phase >= 1) return;
            var head = Point(.86f*phase);
            Stroke(WHITE, 3, Point(Mathf.Max(0,.86f*phase-.14f)), head);
            Orbit(head, 5, 12, WHITE, ink, 2);
        }
        #endregion

        // --------------------------------------------------------
        #region 外部方法
        internal bool Animate(double now)
        {
            if (!_motion || _flows.Count == 0 || now < _nextPaint) return false;
            foreach (var flow in _flows)
                if (flow.Active && now - flow.Start < DURATION)
                {
                    _nextPaint = now + 1d / 30;
                    return true;
                }
            return false;
        }
        #endregion
    }
}
