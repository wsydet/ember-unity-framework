# 正常 Play 中接入关卡制作工作区

在项目的 Editor 程序集中调用 [AttachGame](../../LevelAuthoring/Editor/EmberMakingAttachment.cs)。游戏照常初始化、选关和读档。等房间、玩家和启用的相机均已就绪，在编辑器主线程挂接一次。非关卡页面保持未绑定。原独立单房入口继续走 StartMaking 和试跳点。

## 调用示例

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

## 绑定与隔离

- 启用关卡制作与试玩扩展，注册实现 IEmberIndependentMakingSource 的适配器。Rooms 必须包含该键。示例使用新的非空 N 格式 GUID，实际槽为 `live-` 加该 GUID。通过 IEmberMakingLocalSlots.AllowsLocalSlot 授权对应房间的隔离槽。不要绑定个人存档或原编辑槽。若实际世界保留了旧编辑结果，只在确认文档仍一致时复用对应槽。
- 每次传新的 IEmberAttachedGameWorld 和 IEmberMakingStore。Store 具有唯一 RequestId、稳定非空 Identity 和有效 IsIsolated。RoomInstance 和 Player 返回稳定对象引用，PlayerFeet 实时读取同一坐标系的脚底位置。Current 同时核对请求、房间键、实际实例及游戏代次。Verify 必须核对实际成员和碰撞，初次验证发现不一致时拒绝挂接。
- 跨房、跨章、重生、重新读档时，游戏自行完成切换。切换前可调用 Leave，下一次就绪时调用 RoomReady，也可直接带新世界再次挂接。业务层先过滤过期的就绪事件。返回菜单时调用 Leave，释放编辑覆盖并隐藏三窗内容。Play 退出时框架清退会话并尝试恢复原编辑现场。脚本重载后重新确认业务状态。
- 附着期间 Active 为真，Making.IsAttached 为真，Trial 的 Request 为空。通过 Making.RequestId 与 EmberWorkspaceContext.Stamp.Request 配对。不得据此走独立启动、重生或过门入口。

## 暂停、编辑和显示

调用时交出全新的编辑适配器和隔离存储，框架在拒绝、失败或解绑时释放。两者各自负责自己的资源，释放操作应可重复执行。禁止复用当前对象。AttachGame 失败会抛出异常，项目应在编辑器接线边界处理，保持正常游戏运行。换绑中旧会话可能已解绑，检查当前 Making，不要假定失败会恢复旧房间。等待有效的就绪事件再以新请求重试。

游戏持有正常输入。Pause 返回本次编辑独占的暂停句柄，覆盖玩家输入、模拟、计时和跟随。OwnsPause 只认可有效句柄。ClearInput 仅清理适配器的暂存输入。保留游戏原先持有的暂停原因。结束交互并等待世界空闲后使用原三窗暂停或调用示例中的 SetEditing。不要用 Unity 顶栏暂停代替。

编辑和撤销均通过原工具执行。沿用单房制作限制，仅允许当前房间已支持的对象变更，禁止修改房间几何边界、连接、图层定义及跨房内容。Supports 和 Validate 检查变更及实际玩家安全。附着时传给 Validate 的 EmberMakingStart 只提供当前 feet，不能用它作试跳或复活参数。Stage 准备候选，Publish 只更新运行时覆盖，Rollback 还原。等待下一帧 Verify 成功并回到 Editing 再继续。继续时释放编辑暂停，保留真实玩家和位置。游戏保存始终从自身的正常数据读取。

地图使用当前键定位，画布根据 GameBound、PlayerFeet 和项目实时采样绘制。Display 同步 Game 的白盒状态，项目画布同步筛选图层，仅显示玩家和填充碰撞。Dispose 撤销本次临时覆盖、事件订阅和显示修改，不能销毁实际玩家、卸载游戏房间、触发门或停止 Play。
