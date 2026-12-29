# 关卡工作区扩展 v1

适用本地含 `EmberWorkspace.VERSION == 1` 的 com.ember 源码。Editor 主线程调用，项目 Editor asmdef 引用 Ember.LevelAuthoring.Editor 和 Ember.LevelAuthoring.Runtime。需已有正式启用且通过所有者和模块检查的来源。独立制作另需关卡试玩能力、合法宿主、隔离存储及输入接管。扩展只消费既有窗口，不改变布局。

## 最小接入

```csharp
using Ember.LevelAuthoring.Editor.Editing;
using UnityEngine;

internal sealed class Badge : IEmberWorkspacePanel
{
    public EmberWorkspaceItem Describe(EmberWorkspaceContext c, EmberWorkspaceBlock b) =>
        c.Role == EmberWorkspaceRole.World && b == EmberWorkspaceBlock.Navigation
            ? new EmberWorkspaceItem("") : default;

    public bool Draw(EmberWorkspaceContext c, EmberWorkspaceBlock b, EmberWorkspaceCommands commands)
    {
        GUILayout.Label($"{c.Stamp.Room} / {c.Stamp.Placement} · {c.Stamp.Slot}");
        return true;
    }

    internal static IEmberWorkspaceRegistration Attach(IEmberWorkbenchSource source) =>
        EmberWorkspace.Register(source, "project.placement", new Badge(), version: 1, order: 10);
}
```

在项目完成 `EmberLevelAdapters.Register` 后持有 `var token = Badge.Attach(source);`。来源关闭前 `token.Dispose();`。重复释放安全。每次换来源实例或重载后重新登记，同一来源的 ID 唯一，按 order 然后 ID 序数排序。主机检查来源可用性并回收失效登记。查询 `token.Active`、`Supports<IEmberWorkspacePanel>()` 和 `LastFailure.Stage/Reason`。不得缓存命令、借用内部会话或从其他窗口转交候选。

[独立消费源码](../Editor/MotionExample/EmberMotionExample.cs) 和 [程序集](../Editor/MotionExample/Ember.LevelAuthoring.MotionExample.asmdef) 默认不自动注册。显式引用 Ember.LevelAuthoring.MotionExample 后可在来源启用时调用以下方法。

```csharp
// read 是 Func<EmberWorkspaceContext, EmberMotionExample.Motion?>。
// 使用 Ember.LevelAuthoring.MotionExample 命名空间。
var panels = EmberMotionExample.Install(source, read);
// 在世界 Acquire 内另行持有平台句柄。bounds 返回房内 Rect。
var platform = EmberMotionExample.Platform(display, ownerId, bounds, texture);
// 世界退出时
platform.Dispose();
// 扩展卸载时
panels.Dispose();
```

read 先核当前来源、请求、房间、放置、槽和实际世界。没有匹配目标返回 null。返回值 `new EmberMotionExample.Motion(feet, platformRect, generation)` 使用同一帧房内脚底和实际平台轮廓，传送、复生或重试必须递增 generation。按绑定保存最近三秒至多 256 个点，暂停冻结，缺目标清空，单步超过三格也断线。Tools 可切换轨迹显隐、白盒与美术、V 与 B。Room 的默认安全按钮仍在原位，白盒橙线标明移动台上缘。World 用当前放置条补充原目录，Tools 用确认稿替换属性正文。卸载面板恢复默认键和正文。平台是世界拥有的动态物，随世界注销后恢复对应静态 owner。示例不储存偏好。

## 回调与时序

以下缩写 C、B、A、S、R、E 分别表示 EmberWorkspaceContext、Block、Action、Stamp、Result、Event（均有 EmberWorkspace 前缀）。

| 接口及签名 | 约定 |
|---|---|
| EmberWorkspace.Register(IEmberWorkbenchSource source, string id, object extension, int version=1, int order=0) → IEmberWorkspaceRegistration | 任意组合以下能力。仅在实现了对应接口时派发。 |
| IEmberWorkspaceObserver.Changed(C context, E change, A? action, R result) → void | 按 Stamp.Binding 分配和清理。Bound/Rebound、Room、Started/Stopped、Phase、Selection、Version、Display、Command、Publishing/Confirmed/Failed、Revoked、Unbound/Destroyed。观察差异可合并，终止事件按窗口释放缓存。 |
| IEmberWorkspacePanel.Describe(C context, B block) → EmberWorkspaceItem 和 Draw(C context, B block, EmberWorkspaceCommands commands) → bool | Toolbar、Navigation、Layers、Properties、Tool、Pointer。描述含 label/group/tip/icon/visible/replace/disabledReason。按首次出现分组，正文首个 Replace 且 Draw 成功者替换。工具栏自己画按钮。Pointer 返回 true 或消费事件拦截默认手势。 |
| IEmberWorkspacePick.Include(C context, string member, string shape) → bool | 仅可过滤已获允许的拾取。 |
| IEmberWorkspaceFrames.Sample(C context, out object pose) → S 和 Draw(C context, B layer, object pose) → bool | Room Update 采样，首次可由 Repaint 引导。返回本帧 Stamp 与冻结值，不持场景对象，不驱动游戏。按 Background、Terrain、Dynamic、Foreground、Guides 绘制。同登记兼有 Panel 时必须显式声明各层 Visible，Replace=false 叠加，true 且成功才替换。仅 Frames 时 Draw 返回 true 即替换。 |
| IEmberWorkspaceShortcut.WhiteKey → KeyCode 和 Conflicts(KeyCode key) → bool | 默认 B。每源最多一个改键登记，支持无修饰 A–Z，H 保留。项目报告自有输入、模态和快捷键冲突。 |
| IEmberWorkspaceDisplay.Apply(C context, bool white) → IDisposable | 使用参数 white，context 是切换前的目标。成功返回独立幂等恢复句柄，异常前自行还原部分改动。逆序回收。仅美术起始状态可能不触发 Apply。 |
| IEmberMakingDisplayTarget.DisplayGeneration → long | 世界可选实现。同请求正代次递增，无目标时为零，保留 Current、相机和隔离资格。恢复后应用最后选择。 |
| EmberCanvasDisplay.Register(string owner, Func&lt;Shape[]&gt; read, Func&lt;Shape,EmberCanvasStyle&gt; style, Func&lt;IDisposable&gt; suppressEnvironment=null) → IDisposable | 同 owner 动态内容整体排除静态副本。玩家 Essential 指定固定纹理和 UV，按实际脚底算 bounds，水平翻转用负 UV 宽度。世界端保留原动画。 |

C 提供 Role、Visible、Focused、Area、Clip、PixelsPerPoint、Phase、Status、White、GameBound、Start、Key、Scope、Size、DraftVersion、Cursor、HistoryCount。Scope 是选区、层状态等副本。仅按确认版本变化请求 Snapshot()。S 的 SameTarget 比较 Binding、GameBinding、Source、Request、Room、Placement、Slot 和 ConfirmedVersion，Matches 还比较 Frame。不得用新 Stamp 包装旧姿态。世界到 GUI 用 LocalToScreen × LocalToWorld.inverse，网格同理换 LocalToGrid.inverse。按 GUI 点和 Clip 绘制。独立 Room 滚轮缩放、中键平移、双击中键复位。没有独立视差或 Game 后处理合成，项目在相应层提供材质、光效与视差。Game 只用原生输出和游戏输入。

IMGUI 保持 Layout 到 Repaint 的控件树稳定，成对结束布局。可选 Odin 由项目持有 PropertyTree，按 Binding 缓存，在 Unbound、Destroyed 释放，失败回退到原生正文。拒绝或异常前避免绘制半个替换面板。自定义按钮可参照示例在鼠标释放、Use 之前发命令。失焦取消手势。不要为了绘制可用状态把 Repaint 时 Query 的拒绝永久缓存。

## 权限与命令

`Query(A action)` 和 `Execute(A action, Document candidate=null, string[] selection=null, RoomKey target=null, string slotOrTool=null, bool white=false)` 同步返回 R。检查 Accepted、Stage 和 Reason。只在本次启用的 Draw 内调用，实际操作以派发时再次核权为准。

| 状态 | 允许 | 限制 |
|---|---|---|
| 可查看的绑定 | View、Repaint，滚动、只读选择、缩放 | 失源、过期命令和已注销登记无效 |
| 当前可见、有焦点的真实输入 | White 按目标 bool 切换 | 不取得编辑权，避开文本、IME、热控件和冲突 |
| 普通编辑 | Select、Tool、Preview、Cancel、Commit、Undo、Redo，唯一目录 Jump | 需要写权限，编辑限 Room、Tools 或兼容工作台；无正式应用命令 |
| Running | 满足制作条件时 Pause、Retry | 禁止切房、写属性、拖动对象、历史或提交 |
| 独占暂停 Editing | 获本窗写租约后可编辑，确认版一致可 Continue 或 Retry | 不开放 Jump。Unity 暂停、发布中、失去暂停或同步异常时禁止写入 |

预览直接修改当前窗口 `context.Snapshot()` 返回的对象并传给 Preview，另行复制会丢失签发身份。同一登记和绑定在鼠标释放时仅 Commit 一次，放弃用 Cancel。制作中同步接受后还要等待世界下一帧复核并收到 Confirmed，遇 Failed 保持原稿、检查原因。游戏按键由来源的 Run 处理，ClearInput 立即清空持续动作。

## 迁移

| 既有接线 | v1 接入 |
|---|---|
| Rooms、Frame、Style、Extensions 与旧 Canvas 回调 | 保留已有写入口。Running 改用只读上下文、Navigation 和 Properties，不把 Canvas 传入查看端。缺拓扑时保留目录、连接与缺失说明。 |
| 自行缓存 Workbench.Current | 从显式注册的 source 取得本次上下文和 Stamp，使用 Changed 管理窗口资源。 |
| 直接操作会话、重写草稿、借旧快照 | 走受控命令和版本复核。正式应用留在工作台。 |
| 自行监听全局按键或复制 Game | 通过 Shortcut 改键、Display 申请覆盖、世界 Display 控制背景与后处理、Frames 绘制房内内容。 |
| IEmberIndependentMakingSource、IEmberMakingWorld | 沿用原接口，按需添加 DisplayGeneration。按实际世界登记动态物，一次模拟。 |

完整入口见 [公开契约](../Editor/EmberWorkspaceContracts.cs)、[受控命令](../Editor/EmberWorkspaceCommands.cs)、[显示事务](../Editor/EmberWorkspaceDisplay.cs)。
