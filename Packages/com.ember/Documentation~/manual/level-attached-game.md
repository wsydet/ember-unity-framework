# 正常 Play 中接入关卡制作工作区

## 跟随同一游戏会话的多个房间

单关试玩和正式 Play 可以把起点、初始能力、存档及草稿覆盖作为入口参数，交由同一个游戏运行时启动。在项目 Editor 程序集中接入下列路径。已有单房挂接方式见下节。两种路径互斥。

~~~csharp
using System;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;

static class ChapterExample
{
    // 示意事件顺序，实际在各自的游戏回调中执行。
    public static void Follow(RoomKey a, RoomKey b, object instanceA, object instanceB,
        Func<string> revisionA, Func<string> revisionB,
        Func<EmberPreparedRoom, IEmberAttachedGameWorld> open)
    {
        using var game = EmberLevelTrialSession.BeginGame(Guid.NewGuid().ToString("N"));
        var first = game.Prepare(a, Guid.NewGuid().ToString("N"), instanceA, 1, revisionA);
        var owner = game.Activate(first, open(first));
        var next = game.Prepare(b, Guid.NewGuid().ToString("N"), instanceB, 1, revisionB);

        game.Suspend(owner); // 玩家失效
        // 同房复活后，适配器已能返回新玩家及实时脚底位置。
        if (!game.Resume(owner)) return;
        // 游戏已确认 B 为当前房间。
        owner = game.Activate(next, open(next));
        // A 仍驻留且版本未变，游戏已经返回 A。
        owner = game.Activate(first, open(first));
        game.Release(next); // B 卸载
    } // 游戏会话结束，撤销编辑接线
}
~~~

- 保存每个房间的完整键、实例、代次和独立槽。示例用新 GUID 展示空槽，实际需先按项目隔离策略登记槽及需要的覆盖。传入 N 格式 GUID，存储使用带 `live-` 前缀的槽名。预载授权只供读取制作数据，项目的写入与实时白盒读取仍须核对当前实例。
- `revisionA`、`revisionB` 是主线程同步读取的非空版本。来源、依赖、目录、未保存的内存内容或项目覆盖变化时更新版本。避免在回调里重扫全房。异步事件携带原会话、实例和代次，在投递前检查游戏当前事实。对同一绑定内的玩家事件另核对玩家代次。
- 每次激活提供新的世界接线、独立存储和请求 ID。世界只借用游戏对象。死亡时撤销编辑权限，保留会话显示选择。跨房复活等实际目标和玩家就绪后激活目标。显示资源按实例归属，解绑时只撤销该实例的编辑覆盖。
- 用 `EmberCanvasRole.Hazard` 和 `EmberCanvasStyle.tint` 传递危险区语义与颜色。游戏画面由项目的 Display 实现绘制，画布和游戏使用同一份真实范围。框架不推断伤害值或危险位置。
- 短测前调用 `EmberWorkspaceTiming.Start()`，操作结束后在 finally 中调用 `Stop()` 取样。按 request、frame、depth 对照项目回调与框架调用。milliseconds 包含子调用，selfMilliseconds 仅扣除已插桩子调用。bytes 为 -1 表示无法取得分配计数。同步重绘请求耗时不含后续绘制帧。

### 玩家挂起时跟随展示房

游戏世界可能先切换，玩家稍后才可用。此时在 Editor 主线程使用 [EmberAttachedSession](../../LevelAuthoring/Editor/EmberAttachedSession.cs) 的 `PresentSuspended`。已有接入如果只等玩家就绪再 Activate，可以继续沿用原流程。

以下片段接续上例，在已预备 next 后替换同房复活步骤。先由游戏确定实际展示实例，预载完成本身不触发切换。

~~~csharp
if (!game.Suspend(owner, owner.PlayerGeneration)) return;
long generation = owner.PlayerGeneration;
// 此处游戏已确认 next.RoomInstance 正在展示。异步通知应使用登记时的凭证。
if (!game.PresentSuspended(owner, generation, next)) return;
// 只读回调通过 context.Key、context.Stamp、context.Snapshot() 取得目标。
// 收到另一条有效的玩家就绪事件后，再核对房间、玩家并创建新接线。
owner = game.Activate(next, open(next));
~~~

- `Current` 标识原游戏接线对应的预备房，`Presented` 标识正在展示的房间。两者在正常附着时一致。预备凭证记录预备时的版本，编辑后的实时版本以当前上下文为准。
- `PresentSuspended(EmberMakingSession owner, long generation, EmberPreparedRoom target)` 只接受本会话已挂起的 owner、它的玩家代次和最新登记的目标凭证。成功切换时旧采样和命令失效。三窗共享新 GameBinding，各窗有自己的 Binding。原 Request 只标识接线，不能单独用来选房或判定可写。
- 保存原会话、owner、挂起后的 PlayerGeneration、目标实例及房间代次。每次展示改变后为后续事件重新捕获玩家代次。重复提交同一有效目标不会重新绑定。若多条事件可能乱序，还需在项目侧比较当前展示实例与事件序号，丢弃已被新意图取代的事件。不要给迟到事件补发当前凭证。
- 只读时上下文的 PlayerFeet 为空。读取 owner.PlayerFeet 或依赖它的 owner.Start 前先确认 PlayerAvailable，挂起时直接读取会抛出 InvalidOperationException。禁止暂停编辑、提交或借用旧房命令。白盒和美术沿用会话选择，恢复后才可切换。实际场景的显示、碰撞采样和渲染资源仍由项目按真实实例管理。仅在展示或数据发生变化时调用，避免每帧校验草稿。
- 过期通知或不满足挂起条件时返回 false。来源、依赖或草稿校验失败可抛出异常。在项目事件边界处理失败，停止使用不匹配的采样，核对 Making、Current、Presented 后等待新的有效事件。必要时重新 Prepare。不要为了纠正展示提前 Activate。
- 同房恢复沿用 Resume。展示已切到其他房时，玩家就绪后用全新的世界、隔离存储和请求 ID 调用 Activate。若展示先回到原房，可在挂起期间传回仍有效的原凭证，再按原接线的实际有效性恢复。卸载要 Release 对应凭证，整局退出才 Dispose。
- Release 展示目标时，原房仍有效则返回原挂起画布，不恢复写权。无法安全返回时解除接线，校验异常会继续上抛。释放原接线房会同时清空展示。两种情况都可在同一游戏会话中等待下次有效 Activate。
- 同一实例同代次重新 Prepare 后，卸载须传最新登记凭证，旧凭证的 Release 返回 false。Current 仍可指向较早的原接线凭证。释放其他展示房并回到原画布时，框架按原接线的实际确认稿与来源核验。若已把重备后的新凭证作为单独展示目标，使用 Activate 接管它。

### 失效、恢复与释放

同一会话内按 roomId 记录正整数代次。同代次只允许同一实例、完整键与槽重新 Prepare。新凭证替代预备记录，不会抢占画布。卸载后重新加载要增加代次。项目应在卸载时移除自己的凭证引用。草稿提交或来源改变后重新预备，不能沿用首次快照。版本回调必须覆盖目录授权变化。激活时核对原文摘要和版本，编辑、恢复和定期检查仍会复核完整来源。

异步通知在注册时捕获 owner 和 owner.PlayerGeneration，使用 Suspend(owner, generation) 或 Resume(owner, generation)。每次成功挂起或恢复后重新取代次。迟到事件返回 false 时不要对当前新绑定重试旧操作。自动撤权后也需要项目显式恢复。工作台上下文的 PlayerFeet 在失去玩家时为空，实时绘制回调仍需允许读取有效房间。暂停编辑前确认 PlayerAvailable。只有游戏持有玩家生命周期。

激活前置核验失败时释放新接线，保留原画布。旧画布释放后的接管失败会撤销目标，保持会话等待有效事件。禁止用旧画布写入新世界。事务期间避免重入，异常时检查 Current 和实际游戏状态再恢复。退出时释放会话对象；Stop(当前请求 ID) 也会结束该编辑会话。延迟回调不要调用无参 Stop。退出 Play、域重载和授权失效会清退会话。

## 单次绑定的兼容入口

在项目的 Editor 程序集中调用 [AttachGame](../../LevelAuthoring/Editor/EmberMakingAttachment.cs)。游戏照常初始化、选关和读档。等房间、玩家和启用的相机均已就绪，在编辑器主线程挂接一次。非关卡页面保持未绑定。原独立单房入口继续走 StartMaking 和试跳点。

### 调用示例

由项目把当前章节和实际房间映射到已登记的完整 RoomKey，传入只借用当前场景对象的编辑适配器。每次房间就绪产生一个新绑定，保存该次返回值，让离场回调携带它。

```csharp
using System;
using Ember.LevelAuthoring.Editor;
using Ember.LevelAuthoring.Editor.Editing;

static class GameWorkspace
{
    public static EmberMakingSession RoomReady(RoomKey key, IEmberAttachedGameWorld world)
    {
        string slot = Guid.NewGuid().ToString("N");
        return EmberLevelTrialSession.AttachGame(key, slot, world);
    }

    public static void SetEditing(EmberMakingSession session, bool editing)
    {
        if (session == null || session != EmberLevelTrialSession.Making || !session.IsAttached)
            return;
        var from = editing ? EmberMakingPhase.Running : EmberMakingPhase.Editing;
        if (session.Phase == from) session.ToggleEdit();
    }

    public static void Leave(EmberMakingSession session)
    {
        if (session?.IsAttached == true)
            EmberLevelTrialSession.Stop(session.RequestId);
    }
}
```

### 绑定与隔离

- 启用关卡制作与试玩扩展，注册实现 IEmberIndependentMakingSource 的适配器。Rooms 必须包含该键。示例使用新的非空 N 格式 GUID，实际槽为 `live-` 加该 GUID。通过 IEmberMakingLocalSlots.AllowsLocalSlot 授权对应房间的隔离槽。不要绑定个人存档或原编辑槽。若实际世界保留了旧编辑结果，只在确认文档仍一致时复用对应槽。
- 每次传新的 IEmberAttachedGameWorld 和 IEmberMakingStore。Store 具有唯一 RequestId、稳定非空 Identity 和有效 IsIsolated。RoomInstance 和 Player 返回稳定对象引用，PlayerFeet 实时读取同一坐标系的脚底位置。Current 同时核对请求、房间键、实际实例及游戏代次。Verify 必须核对实际成员和碰撞，初次验证发现不一致时拒绝挂接。
- 跨房、跨章、重生、重新读档时，游戏自行完成切换。切换前可调用 Leave，下一次就绪时调用 RoomReady，也可直接带新世界再次挂接。业务层先过滤过期的就绪事件。返回菜单时调用 Leave，释放编辑覆盖并隐藏三窗内容。Play 退出时框架清退会话并尝试恢复原编辑现场。脚本重载后重新确认业务状态。
- 附着期间 Active 为真，Making.IsAttached 为真，Trial 的 Request 为空。通过 Making.RequestId 与 EmberWorkspaceContext.Stamp.Request 配对。不得据此走独立启动、重生或过门入口。

### 暂停、编辑和显示

调用时交出全新的编辑适配器和隔离存储，框架在拒绝、失败或解绑时释放。两者各自负责自己的资源，释放操作应可重复执行。禁止复用当前对象。AttachGame 失败会抛出异常，项目应在编辑器接线边界处理，保持正常游戏运行。换绑中旧会话可能已解绑，检查当前 Making，不要假定失败会恢复旧房间。等待有效的就绪事件再以新请求重试。

游戏持有正常输入。Pause 返回本次编辑独占的暂停句柄，覆盖玩家输入、模拟、计时和跟随。OwnsPause 只认可有效句柄。ClearInput 仅清理适配器的暂存输入。保留游戏原先持有的暂停原因。结束交互并等待世界空闲后使用原三窗暂停或调用示例中的 SetEditing。不要用 Unity 顶栏暂停代替。

编辑和撤销均通过原工具执行。沿用单房制作限制，仅允许当前房间已支持的对象变更，禁止修改房间几何边界、连接、图层定义及跨房内容。Supports 和 Validate 检查变更及实际玩家安全。附着时传给 Validate 的 EmberMakingStart 只提供当前 feet，不能用它作试跳或复活参数。Stage 准备候选，Publish 只更新运行时覆盖，Rollback 还原。等待下一帧 Verify 成功并回到 Editing 再继续。继续时释放编辑暂停，保留真实玩家和位置。游戏保存始终从自身的正常数据读取。

地图使用当前键定位，画布根据 GameBound、PlayerFeet 和项目实时采样绘制。Display 同步 Game 的白盒状态，项目画布同步筛选图层，仅显示玩家和填充碰撞。Dispose 撤销本次临时覆盖、事件订阅和显示修改，不能销毁实际玩家、卸载游戏房间、触发门或停止 Play。
