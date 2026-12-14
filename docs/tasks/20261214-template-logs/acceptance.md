# 20261214-template-logs 独立验收 r1

2026-12-14，需求 r1、方案 r1、实施 r2，main b36f3fe8，Unity 6000.5.4f1，embedded com.ember 0.33.0。只读核查工作区和本轮 MCP 证据，未切换模板、重跑 Unity 或改产品。三项通过，未发现阻断交付的问题。

## AC1 通过

强制以文本检查 Templates~ 下 C# 的 git diff -aU0 和 --check（默认 Git 按二进制显示），复扫七个 Assets。没有直接 Debug.Log* 或普通 EmberDebug.Log 调用。base 的存储/引导/页面生命周期与开关改用数据、流程、清理和状态接口。lane-defense-2d、platformer-2d、topdown-2d 的回调或会话异常用原异常和稳定标签，保留 StopSession 先后关系。source3d-2p5d 输入启用与设置页分类正确。ui-game 区分取消、停止与失败，带 RequestId 等上下文。hidden-object 保留收集事件，区分流程、状态、存储和性能写入成功，动效释放前暂存原故障诊断，释放再失败时不会重复同一条原因。改用 LogException 的部分旧中文前缀由原异常堆栈定位，未逐条触发所有日志。

## AC2 通过

evidence/results.json 的 36 次操作及清理均完成。逐份对照 evidence/templates.json 与实际 template.json，七份实时与封存哈希一致。五个直接子模板父指针匹配 base 0.13.9，hidden-object 匹配 ui-game 0.3.11。逐文件核对各 ParentSnapshot~/Assets 内父级 C#，五组各 223 份及寻物 235 份均字节相同。VN 保持 0.23.11、原 hash 99b4a476510d6373417069ae1cdd11c1、父 base 0.13.8，未同步。

以本任务归档目录 index.json 对工作区逐路径、目录及 SHA-256 复核，未发现额外子项。原清单仅三项变化，日志配置与获准保存的 config-r2.asset 相同，编辑身份和技能记录分别剔除 loadedAt、installedAtUtc 后与 vn/ 原件一致。按 saves.json 独立复查本机存档 39 份，数量及哈希相符。vn-restored.json 确认唯一活动 FrameworkScene。未验证瞬时 Selection/Undo。

## AC3 通过，有测试环境限制

八份 *-load.json 均有 compile_requested，中心 load 为 completed_observed。七份 *-edit.json 与 vn-restored.json 均有成功请求、程序集 MVID 变化、非编译非更新状态及 Console 记录。恢复后零条，寻物编辑时既有 CS0219。base-input、platformer-fault、ui-game-navigation 分别通过 2、1、2 例。

hidden-object-fault.json 两例均在 OneTimeSetUp 因 path1 为空失败，对应 HiddenObjectEffectPlayerTests.cs 第 14 行，不能计入 NUnit 通过。逐行比对该类第 101–116、136–146 行与 hidden-probe.json。探针使用同一 Catalog、嵌套 recipe 及对应输入，Cancel、Resume、无效输出、Step 抛错四路均成功返回诊断，检查姿态复位及活动数。探针以全局 DisposedDrivers 增量和 using 退出复查代替直接观测 recipe.Driver.Disposals，HiddenObjectEffectPlayer.cs 第 68–69 行在计数后调用 Dispose，故支持本次变更的故障路径增量验证，不能视作全部原断言复跑。未单独注入释放同时抛错或断言 Console 文案。AC3 要求相关增量验证，已有证据满足。未全量测试、人工试玩或消费端验收。
