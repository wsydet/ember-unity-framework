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

IMGUI 保持 Layout 到 Repaint 的控件树稳定，成对结束布局。可选 Odin 由项目持有 PropertyTree，按 Binding 缓存，在 Unbound、Destroyed 释放。ToolsBody 失败时保留项目面板位置并显示提示。拒绝或异常前避免绘制半个替换面板。自定义按钮可参照示例在鼠标释放、Use 之前发命令。失焦取消手势。不要为了绘制可用状态把 Repaint 时 Query 的拒绝永久缓存。

## 权限与命令

`Query(A action)` 和 `Execute(A action, Document candidate=null, string[] selection=null, RoomKey target=null, string slotOrTool=null, bool white=false)` 同步返回 R。检查 Accepted、Stage 和 Reason。只在本次启用的 Draw 内调用，实际操作以派发时再次核权为准。

| 状态 | 允许 | 限制 |
|---|---|---|
| 可查看的绑定 | View、Repaint，滚动、只读选择、缩放 | 失源、过期命令和已注销登记无效 |
| 当前可见、有焦点的真实输入 | White 按目标 bool 切换 | 不取得编辑权，避开文本、IME、热控件和冲突 |
| 普通编辑 | Select、Tool、Preview、Cancel、Commit、Undo、Redo，唯一目录 Jump | 需要写权限，编辑限 Room、Tools 或兼容工作台；无正式应用命令 |
| Running | 满足制作条件时 Pause、Retry | 禁止切房、写属性、拖动对象、历史或提交 |
| 独占暂停 Editing | 获本窗写租约后可编辑，确认版一致可 Continue 或 Retry。可选切房见下文 | Unity 暂停、发布中、失去暂停或同步异常时禁止写入 |

预览直接修改当前窗口 `context.Snapshot()` 返回的对象并传给 Preview，另行复制会丢失签发身份。同一登记和绑定在鼠标释放时仅 Commit 一次，放弃用 Cancel。制作中同步接受后还要等待世界下一帧复核并收到 Confirmed，遇 Failed 保持原稿、检查原因。游戏按键由来源的 Run 处理，ClearInput 立即清空持续动作。

## 四窗可选能力

以下接口按实际源码检查，旧包也可能声明 VERSION=1。收到撤权或解绑通知时丢弃面板缓存、拖动与预览，重新读取当前上下文。

### 编译与普通 Play 返回

同一次 Unity 编辑器会话内，工作台自动恢复当前房间和槽位。原三窗继续使用已有停靠位置，Game 窗口由 Unity 管理。正在编译或导入时暂停恢复，空闲后最多等原三窗绑定和适配器登记 30 秒。等待中再次编译会保留原快照。

- 工作台核对原窗口、重绑标记、模板和扩展签收、提供者类型、唯一房间及槽位、来源版本与依赖、磁盘内容、历史游标和页面。无稿时也须保持无稿，恢复不会创建草稿。
- 通过后继续使用原页面、白盒模式、工具、缩放与观察位置、参考线和试玩起点。撤销和重做沿用原稿历史。重载前已经打开的当前稿无需重复确认，包括曾经重绑的窗口。拖拽、预览和制作试玩中的临时操作不属于普通恢复。
- 草稿丢失、变化、被占用或身份无法验证时，优先在房间画布查看原因。保留磁盘原件，排除问题后重新核对，或取消恢复并手动选房。重试仍执行全部校验。取消、主动选房或完成重绑后，旧请求不再接管房间。

### 原位恢复三窗

先结束试玩，在项目中心确认当前模板已签收关卡制作扩展。保留原有世界地图、房间画布、制作工具各一个。在任一失效窗点击“重新绑定”，一次恢复三窗。界面若显示已有房间，先核对来源、房间、槽和版本。此操作不创建、关闭、重排窗口，也不切换 Game。

项目 Editor 可调用 [EmberLevelWorkbench.TryRebindWorkspace](../Editor/EmberLevelWorkbench.Rebind.cs)。无活动房间时使用 `Ember.LevelAuthoring.Editor.EmberLevelWorkbench.TryRebindWorkspace(out var reason)`，成功后打开明确的房间和槽。已有活动房间时仅在用户确认后传入 `TryRebindWorkspace(out var reason, roomKey, slot, version)`。返回 false 时显示 reason，核对窗口数量、签收状态和稿件，不要用自动重试或新建窗口处理。重绑只接受当前有效签收，不能指定任意扩展摘要。重绑标记和签收身份随窗口序列化，域重载时重新核权。若模板或签收再次变化则重新确认。

重绑后首次打开未载入的既有磁盘稿时需要确认，取消保留原件。项目适配器须在来源谱系和依赖中体现不兼容变化。旧稿格式未记录永久的扩展身份，全部重绑窗口关闭后新窗口沿用常规兼容检查。

### 工具窗与画布

默认制作布局左右平分。左上为世界地图，左下为 Game，右上为房间画布，右下为制作工具与属性。Console 与制作工具共用右下停靠区。检测到 MCP for Unity 时使用 `MakingMcp.wlt`，按制作工具、Console、MCP 的顺序停靠，默认选中制作工具。未检测到插件时使用 `Making.wlt`。左下与右上按 16∶9 显示区域预留空间，实际可见尺寸受分辨率和工具栏换行影响。用户指定的布局文件仍按个人配置加载。

四窗工具页由来源决定。项目在 ToolsBody 声明 Visible 和 Replace 后，同一窗口对该来源保持整窗接管。面板暂时隐藏、禁用、返回 false、报错或注销时，宿主尝试下一项目面板，均不可用则在原区域提示。失败的扩展需重新注册。仅替换 Layers 或 Properties 的来源仍使用默认布局。切换来源或域重载后重新判定接管状态。

四窗入口统一调用 `EmberLevelWorkbench.OpenFourPane()`，返回房间画布窗口。该方法复用已有的世界、房间、工具面板及 Game，只补齐缺失的窗口，保留个人布局和当前草稿。遇到重复或失效面板、未结束的手势或预览时先处理原窗口。需要切换停靠布局时使用工作区菜单。新入口不要调用 `EmberLevelWorkbench.Open()` 或 `OpenRoom()`，这两个兼容 API 会显式打开旧版单窗。

源码工程切换模板后，已启用关卡制作的目标可以复用空闲面板。存在活动房间、待恢复记录或未完成事务时保留原绑定。同模板扩展版本变化仍需核对并重新绑定。全部可用适配器都实现 `IEmberSceneLevelAdapter` 时，世界窗口负责选关与创建，房间窗口负责试玩与诊断，工具窗口负责素材与属性，放置仍在 Unity Scene 视图完成。

实现 IEmberWorkspacePalette，在 ToolsBody 中按固定区域组织面板。把多个 IEmberWorkspaceContent 交给 `context.Collect(sources, EmberWorkspaceContent.Material, layer: layerId, search: text)`。Layer、Material、Object、Fragment、Property 分别提供图层、素材、对象、片段、属性行。属性用 target 指定目标。每类可见行的 Key 须唯一，空 Layer 跨层显示，调用方处理 Item.DisabledReason。行描述只供显示，修改仍走命令。

画布移动、缩放对象或使用拖动工具时，宿主继续绘制接管的 ToolsBody，按已提交草稿只读显示，暂停派发面板命令。扩展应保持 Describe 的接管声明和 Draw 的返回值稳定，在 `GUI.enabled` 为 false 时跳过自定义输入处理，保留页签、滚动和素材选择。松手后读取提交结果，Esc 取消预览。宿主持有的独立预览、字段编辑和风险审查在同窗上方显示确认区，下方继续只读绘制项目面板。扩展签发的预览仍由原扩展在原窗口确认或取消。

在来源中持有稳定的 [EmberCanvasBrush](../Editor/EmberRoomCanvas.Brush.cs)，从 Extensions 返回其 Tool。举例用 `new EmberCanvasBrush("tiles", "地块", key => new EmberCanvasBrush.Settings(layerId, 1, Paint), allowInMaking: true)`。Paint 接收 Document 副本、本笔全部去重格和右键擦除标志。每次都从起笔稿重算，回调不可改外部状态。宽度 1–256，单段跨度最多 4096 格，跨度乘宽度及总格数各不超过 65536。房内框选范围见 SelectionBox，实际命中看 Scope.selection。选择、笔刷、拖放和叠加都使用房内坐标，同一视口下用 LocalToScreen 和 LocalToGrid 换算。

### 拖放与蓝图

面板同时实现 [IEmberWorkspaceDrop](../Editor/EmberWorkspaceDrop.cs)。在 Tools 左键 MouseDrag 且未捕获热控件时调用 `commands.Drag(key)`。Check 返回拒绝原因或空，Update 在 Hover/ Paint 中读取 Local、Cell、Snapped、Reason，在 Exit 清预览，在 Cancel、Rejected、Accepted 清拖动状态。普通素材在 Build 中修改并返回该次 view.Snapshot()，限当前可写层。点选放置仍可通过 Pointer 或来源工具实现。

项目来源实现 IEmberFragmentSource，提供用途、类型、引用和冲突策略。编辑态从已确认选区中取成员，调用 `commands.SaveFragment(ids, anchor, title, out var saved)`，成功后保留返回的库版本或由 EmberFragmentLibrary.Read 重新读取。只收录完整成员，裁切须由项目在数据建模时处理。多层放置先用 All 或 Custom 设定范围，再调用 `commands.Layer(EmberLayerAction.Linked, enabled: true)`。单层和仅玩法模式拒绝联动。

拖放扩展实现 IEmberWorkspaceFragmentDrop。ResolveFragment 对蓝图返回 `new EmberFragmentDrop(saved, mirror: false, layers: map, bindings: refs)`，对普通素材返回 null。字典从片段层、外部引用槽分别映射到目标层、目标成员。宿主冻结选择，按目标吸附点和相对锚点预览及复核，通过专用片段命令整组提交，跳过普通 Build。保持 Check 无副作用，项目据冲突原因绘制提示。拖动时禁止切换目标房槽。

### 暂停切房

制作世界可实现 [IEmberMakingRoomSwitch](../Editor/EmberMakingRoomSwitch.cs)。在编辑时先打开所需房间，使用同一来源、levelId 与槽。独立制作获独占暂停后，在有写租约的 Room 或 Tools 中执行 `commands.Execute(EmberWorkspaceAction.Jump, target: key, slotOrTool: slot)`。目标须唯一登记。世界的 Entry 返回目标房内落点，EnterRoom 同步切换并返回复核失败时恢复原房的动作，若自身抛错须先自行恢复。保持原请求、隔离存储与暂停租约，切房时清输入和轨迹，按新 GameBinding 重采样。未接入者继续拒绝制作中切房。跨关卡或跨槽另启请求。

## 迁移

| 既有接线 | v1 接入 |
|---|---|
| Rooms、Frame、Style、Extensions 与旧 Canvas 回调 | 保留已有写入口。Running 改用只读上下文、Navigation 和 Properties，不把 Canvas 传入查看端。缺拓扑时保留目录、连接与缺失说明。 |
| 自行缓存 Workbench.Current | 从显式注册的 source 取得本次上下文和 Stamp，使用 Changed 管理窗口资源。 |
| 直接操作会话、重写草稿、借旧快照 | 走受控命令和版本复核。正式应用留在工作台。 |
| 自行监听全局按键或复制 Game | 通过 Shortcut 改键、Display 申请覆盖、世界 Display 控制背景与后处理、Frames 绘制房内内容。 |
| IEmberIndependentMakingSource、IEmberMakingWorld | 沿用原接口，按需添加 DisplayGeneration。按实际世界登记动态物，一次模拟。 |

完整入口见 [公开契约](../Editor/EmberWorkspaceContracts.cs)、[受控命令](../Editor/EmberWorkspaceCommands.cs)、[显示事务](../Editor/EmberWorkspaceDisplay.cs)。
