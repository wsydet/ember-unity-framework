# 20261229-ho-subassets 独立验收 r1

独验角色 /root/accept。仅静审实际源码和原始证据，Unity 与 Player 操作由主对话和探针实施者完成。AC1–4 通过。清理后编译和版本维护由主对话继续核验。

- AC1 确认模板构建扫描缺陷。0.4.2 的 HiddenObjectPropertyResourceGuard.cs:46 先按路径单取关卡，再条件选择目录。HiddenObjectPlan.cs:308、617–618 使用对象关联。制作中心 Persistence.cs:179、193–194 的三份文档保存限制并未形成运行时每文件一关的约束。消费端 P7-BUILD/evidence-r2/run.log:1145 为 normal B 1237175009 的 LH_000069_Base 缺失，register.json 包含该图标及另五项，旧单取仅 Level-A。
- AC2 核对当前 Assets 与 0.4.2 的模块文本，排除换行差异为三个 Editor 文件、两个测试文件及新增测试 meta。构建逻辑在场景与 Resources 依赖范围按路径枚举、按 Catalog 对象归组，支持无关卡目录和跨关图标去重。点击校验延续原全 Assets 关卡池校验范围。运行时代码未改。删除保护在源路径多目录时保守阻止，不保证制作中心可编辑同一文件的多个目录。建议明确限制。
- AC3 request1.json 至 loaded1r.json 的 Editor 程序集 MVID 从 9d532235 变为 997ae59a，Tests 从 46c47355 变为 d9111ff9。console1r.json 只有 MCP WebSocket 警告。
- AC4 re-run.log:1541 仅能定位超时。消费端 LootPageRoute.cs:43–47 和 LootRoundHud.cs:162–163 的条件涉及 Gameplay、两套裁剪投影、通道、渲染帧和状态转换，不能判定模板缺陷。需同种子前台与隐窗对照和各条件快照。探针覆盖 Plan 与 Session，不覆盖消费端 UI。
- AC3 定向复验通过。首轮 test1.json 初始化超时，r1.xml 同轮 9/9。补测后 loaded2r.json 中 Editor MVID bc98f429，Tests b7943ff6，console2r.json 0 条。test2.json 10/10，跳过 0，耗时 19.67 秒。三项构建扫描覆盖异型主资产、共享和独立目录、同名物品在不同库、重复与回退图标、示例、Editor、无关关卡、点击子关卡校验。四项引用保护含同文件单库磁盘及多库拒删，三项签名覆盖旧库、损坏索引、交换引用和像素变化。

## 实际构建与运行复验

基线 player/882e4be519024fdf8b196fea83941dd3。首轮 player/a129e571fd964d729cfee72522115caa/check.txt 发现模板场景身份及四项残留平台场景，共 5 错，未构建。核查 queue-882*.json 对应的操作，按当前模板注册目标并验证三场景后，check.txt 0 错 0 警。mode-before.json 与 mode-after.json 相同，两个 ProjectSettings 文件也已按 initial.csv 对照磁盘恢复。

- summary.txt 显示 Windows64 Development 成功，0 错 0 警，66 秒，247470703 B。枚举格式化结果含 Il2CPP 字样，实际后端由 Editor 探针强校验 Mono2x，config.txt、run.log:1–2 的 Mono path、Win/MonoBleedingEdge 和 Managed 程序集交叉确认 Mono。
- player/fixture.txt 为单一 Chapters 主资产、三关两库，旧单取只见 ProbeLevel0。packed.txt 含 SubassetJourney.asset、ProbeIcon0–7，无 Excluded.asset 或 ProbeIcon8。看过探针的 Create、Build 及 Runtime 源码，测试未自行烘焙登记图标。独立公司产品名，launch.txt 与 Win/sessions.txt 身份一致，进程 115836 退出 0。
- seed 1101 的 probe-0 → 1 → 2 → 0 依次使用目录 0、1、0、0。每局 120 实例、5 次收集、结果 Won。任务表现图标逐项对照，纹理均不可读，关 0、2 复用 ProbeIcon2。返回首关的 PlanHash 与首局一致。Editor 预生成哈希与 Player 不同，无跨环境一致性结论。改名后 ValidateResources 命中预期 PropertyResourceChanged，PASS。像素变化由定向测试单独覆盖。
- run.log:27 的 D3D12 info queue 查询失败后已初始化显卡。:207 的 Curl 42 在退出清理阶段。未出现未烘焙报错或未处理异常，不能将运行日志描述为零警告。此次验证玩家程序中的实际关卡生成、会话切换与通关，不含消费端 UI、正常前台窗口的视口恢复或消费端原种子。
- AC1–4 无待返工项。AC5 和探针移除后编译由主对话核对后交付，不将消费端升级或正式发布计入本次通过。

## R5 复核

独验 /root/accept 在版本维护后另行只读核对。hidden-object 0.4.3 正式封存，1649 项一致，263 项按 LF 规范化。父模板已同步。消费端 0.4.2 由项目中心判为 Patch。框架 0.37.3 已准备、未发布。探针程序集已卸载，正式程序集 MVID 与验收基线一致。恢复后的 Console 有 6 条 MCP 连接失败和空程序集警告，未发现编译错误。最终活动模板恢复另见主记录。
