# 时间源：世界时间 / 逻辑时间 / 真实时间

> 权威规则表在[编码规范 · 时间源约定](../maintenance/coding-conventions.md#时间源约定)；本页是框架 Wiki 的入口说明。

Ember 里“按帧推进”的东西分三类时间，各自归属不同时钟。写新系统时先选一类，并在实现处注释所选时间源。

| 类型 | API | 谁管它 | 典型用途 |
| --- | --- | --- | --- |
| 世界时间 | `Time.deltaTime` | `Time.timeScale`：GM 慢放、顿帧、世界暂停 | 普通玩法、演出、剧情推进、粒子、动画、过场、UI 过渡 |
| 逻辑时间 | `EmberTimeManager.Instance.DeltaTime` | `EmberTimeManager.TimeScale` 与 `Pause()` | UI 计时、引导延时等需要单独暂停/慢放、且不受世界暂停与顿帧影响的逻辑 |
| 真实时间 | `Time.unscaledDeltaTime` / `EmberTimeManager.UnscaledDeltaTime` | 无人控制 | 超时、下载、进度、UI 动画兜底、需要真实秒数的等待 |

`EmberTimeManager.DeltaTime` = `unscaledDeltaTime × TimeScale`：它基于真实时间再叠自己的倍率，
**不受** `UnityEngine.Time.timeScale` 影响。因此 GM 同时设置两个 `TimeScale` 时（世界 0.2 / 逻辑 0.2），
两边都只缩放一次，不会出现平方；顿帧只压 `Time.timeScale`，逻辑时间照常走。

## 定时器回调顺序

`EmberTimerManager` 每次更新按添加顺序检查本轮开始时已有的计时器。回调可以
取消自己或其他计时器。已取消的计时器立即从 `ActiveCount` 中扣除，尚未执行的回调会跳过。

例如，A、B 同帧到期，A 在回调中调用 `ClearAll()`，再用 `Delay(callback, 0f)`
添加 C。此时只剩 C 活跃，B 不执行，C 最早在下一次更新执行。
先添加 C 再清空则 C 也会被取消。

## 常见坑

- **顿帧/打击停顿**：只临时压 `Time.timeScale`，恢复走统一的所有权 helper（参考平台模板的暂停提供者），
  不要各处自行记旧值互相覆盖。
- **暂停游戏逻辑但保留 UI 动画**：用 `EmberTimeManager.Pause()`，不要改 `Time.timeScale`——那会把 UI、
  粒子和引擎动画一起停掉。
- **会话/模态暂停**（设置、历史、存档弹窗等）：用业务暂停租约，不要用全局 `Time.timeScale` 代替。
- **音频**（BGM 分段、Voice）：默认走 `Time.unscaledDeltaTime`；慢放或顿帧不应改变音乐与语音的播放节奏。
- **自定义计时**：需要跟世界一起停就用 `Time.deltaTime`；需要不跟世界停、但跟随 GM 慢放就用
  `EmberTimeManager.DeltaTime`；两者都不是的“绝对真实秒数”才用 unscaled。

## 相关

- [编码规范 · 时间源约定](../maintenance/coding-conventions.md#时间源约定)
- [EmberTimeManager 源码](../../Core/Runtime/Time/EmberTimeManager.cs)
- [EmberTimerManager 源码](../../Core/Runtime/Time/EmberTimerManager.cs)（`useLogicTime` 决定走逻辑时间还是真实时间）
- [Core 子模块导航](README.md)
