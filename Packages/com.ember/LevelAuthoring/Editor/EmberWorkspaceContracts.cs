using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Ember.LevelAuthoring.Editor.Editing
{
    public enum EmberWorkspaceRole { Legacy, Room, World, Tools, Game }
    public enum EmberWorkspaceBlock
    {
        Toolbar, Navigation, Layers, Properties, Tool, Pointer,
        Background, Terrain, Dynamic, Foreground, Guides, ToolsBody
    }

    public enum EmberWorkspaceAction
    {
        View, Repaint, White, Pause, Continue, Retry, Select, Tool, Preview, Cancel, Commit, Undo, Redo, Jump, Layer, Drag
    }

    public enum EmberWorkspaceEvent
    {
        Bound, Rebound, Started, Stopped, Phase, Selection, Room, Version, Publishing, Confirmed,
        Failed, Revoked, Unbound, Destroyed, Command, Display
    }

    public readonly struct EmberWorkspaceResult
    {
        public readonly bool Accepted;
        public readonly string Stage, Reason;
        internal EmberWorkspaceResult(string stage,string reason=null)
        {
            Stage=stage;
            Reason=reason;
            Accepted=string.IsNullOrEmpty(reason);
        }
    }

    /// <summary>绑定、来源、房槽或请求变化时主机换代。Frame 为游戏帧，非 GUI 绘制序号。</summary>
    public sealed class EmberWorkspaceStamp
    {
        public long Binding { get; internal set; }
        public long GameBinding { get; internal set; }
        public string Source { get; internal set; }
        public string Request { get; internal set; }
        public string Room { get; internal set; }
        public string Placement { get; internal set; }
        public string Slot { get; internal set; }
        public long ConfirmedVersion { get; internal set; }
        public int Frame { get; internal set; }

        public bool SameTarget(EmberWorkspaceStamp other) => other!=null && Binding==other.Binding &&
            GameBinding==other.GameBinding && Source==other.Source && Request==other.Request &&
            Room==other.Room && Placement==other.Placement && Slot==other.Slot &&
            ConfirmedVersion==other.ConfirmedVersion;

        public bool Matches(EmberWorkspaceStamp other) => SameTarget(other) && Frame==other.Frame;
        internal EmberWorkspaceStamp() { }
    }

    /// <summary>每次调用只暴露值或私有副本。Snapshot 按需复制最后确认稿，预览和候选稿不会替换它。</summary>
    public sealed class EmberWorkspaceContext
    {
        // 仅借快照实例追溯签发身份。外部释放副本后不继续保留其内容或上下文。
        private static readonly ConditionalWeakTable<Document,EmberWorkspaceStamp> Origins=new();
        internal Document Document;
        internal Scope Selection;
        internal RoomKey Identity;
        internal EmberWorkspaceContext() { }
        public EmberWorkspaceStamp Stamp { get; internal set; }
        public EmberWorkspaceRole Role { get; internal set; }
        public Rect Area { get; internal set; }
        public Rect Clip { get; internal set; }
        public float PixelsPerPoint { get; internal set; }
        public bool Visible { get; internal set; }
        public bool Focused { get; internal set; }
        public bool White { get; internal set; }
        public bool GameBound { get; internal set; }
        public EmberMakingPhase? Phase { get; internal set; }
        public string Status { get; internal set; }
        public Vector2? Start { get; internal set; }
        public long DraftVersion { get; internal set; }
        public int Cursor { get; internal set; }
        public int HistoryCount { get; internal set; }
        public RoomKey Key => Codec.Copy(Identity);
        public Scope Scope => Codec.Copy(Selection);
        /// <summary>需要提交时请直接修改返回值。另行复制或反序列化的文档没有原始绑定。</summary>
        public Document Snapshot()
        {
            var copy=Document.CloneSnapshot();
            Origins.Add(copy,Stamp);
            return copy;
        }

        internal Document CandidateCopy(Document candidate)
        {
            if (candidate==null || !Origins.TryGetValue(candidate,out var origin) ||
                !Stamp.SameTarget(origin) || DraftVersion!=Stamp.ConfirmedVersion)
                throw new InvalidOperationException("候选稿来源、窗口、房槽或确认版本不匹配，请重新取得当前快照");
            return candidate.Copy();
        }
        public Matrix4x4 LocalToWorld => Document.localToWorld;
        public Matrix4x4 LocalToGrid => Document.localToGrid;
        public Matrix4x4 LocalToScreen { get; internal set; }
        public Vector2 Size => Document.size;
    }

    public interface IEmberWorkspaceObserver
    {
        void Changed(EmberWorkspaceContext context,EmberWorkspaceEvent change,
            EmberWorkspaceAction? action,EmberWorkspaceResult result);
    }

    /// <summary>不可变绘制描述。Replace 仅在 Draw 成功返回 true 时替代正文，安全工具栏总是保留。</summary>
    public readonly struct EmberWorkspaceItem
    {
        public readonly string Label, Group, Tip, DisabledReason;
        public readonly Texture Icon;
        public readonly bool Visible, Replace;
        public EmberWorkspaceItem(string label,string group="",string tip="",Texture icon=null,
            bool visible=true,bool replace=false,string disabledReason=null)
        {
            Label=label; Group=group; Tip=tip; Icon=icon;
            Visible=visible; Replace=replace; DisabledReason=disabledReason;
        }
    }

    public interface IEmberWorkspacePanel
    {
        EmberWorkspaceItem Describe(EmberWorkspaceContext context,EmberWorkspaceBlock block);
        bool Draw(EmberWorkspaceContext context,EmberWorkspaceBlock block,EmberWorkspaceCommands commands);
    }

    /// <summary>按来源接管 ToolsBody。使用固定矩形 GUI，自行管理滚动。返回 false 回退内置正文。</summary>
    public interface IEmberWorkspacePalette : IEmberWorkspacePanel
    {
        /// <summary>切回美术时重置显隐、独看与淡显，保留锁和编辑范围。</summary>
        bool ResetArtVisibility { get; }
    }

    public enum EmberLayerAction { Activate, Visible, Dim, Solo, Lock, All, Single, Custom }

    /// <summary>筛选已通过宿主校验的命中，只能排除。</summary>
    public interface IEmberWorkspacePick
    {
        bool Include(EmberWorkspaceContext context,string member,string shape);
    }

    /// <summary>载荷由项目按帧冻结，宿主只传递给同一注册的 Draw；不得借入活动场景对象。</summary>
    public interface IEmberWorkspaceFrames
    {
        EmberWorkspaceStamp Sample(EmberWorkspaceContext context,out object pose);
        bool Draw(EmberWorkspaceContext context,EmberWorkspaceBlock layer,object pose);
    }

    /// <summary>返回本次显示覆盖的独立恢复句柄。失败须自行撤销部分修改并抛错。</summary>
    public interface IEmberWorkspaceDisplay
    {
        IDisposable Apply(EmberWorkspaceContext context,bool white);
    }
}
