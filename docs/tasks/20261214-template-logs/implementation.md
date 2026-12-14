## r2 实施与验证，2026-12-14

用户已具名授权保存日志配置，r1 阻断解除。保存前重新比对备份 15676 项，差异 0。仅调用 AssetDatabase.SaveAssetIfDirty 持久化 Assets/Resources/EmberDebugConfig.asset，原件保留，新配置 config-r2.asset 单独校验并纳入恢复清单。

七模板均在正式加载后的 Assets 修改。36 次具名事务全 completed，8 次 load、8 次 scene_restore、7 次 save、7 次 bump、6 次 parent_sync。8 次 Load 都有 idle_observed / completed_observed 和场景 completed，36 次 cleanup completed。MCP 长调用超时以原 ID 查询、原 journal 核对，未重放。首个 base Load 在切换中无法取旧 MVID，新域、编译事件及加载后 MVID 已核。hidden-object 场景恢复时断连第 2 次重连成功，VN 最终加载首个脚本请求未送达，第 1 次重连后已成功请求并验证。未修改框架、未 Save/Bump/同步 VN、未提交发布。

| 模板 | 初始 → 父同步 → 最终 | 自有保存路径数与内容 |
|---|---|---|
| base | 0.13.8 → 0.13.9 | 12，存档、引导、页面、开关、输入与场景异常、资源提供器错误 |
| lane-defense-2d | 0.2.7 → 0.2.8 → 0.2.9 | 2，监听器和会话异常 |
| platformer-2d | 0.14.7 → 0.14.8 → 0.14.9 | 10，实体与玩家异常、两页覆盖 |
| topdown-2d | 0.2.7 → 0.2.8 → 0.2.9 | 6，实体与玩家异常、两页覆盖 |
| source3d-2p5d | 0.7.9 → 0.7.10 → 0.7.11 | 2，输入启用和设置页 |
| ui-game | 0.3.9 → 0.3.10 → 0.3.11 | 1，取消或停止记流程、其余非完成记错误，保留导航取消顺序 |
| hidden-object | 0.1.6 → 0.1.7 → 0.1.8 | 7，进度、性能、导航、流程状态、动效降级与引导、设置覆盖。保留收集事件，动效失败后释放若再次失败，两条不同原因均可见 |

子模板父同步自动 patch，后续自身源码变更又各封存一次。冲突仅对上述覆盖逐项 KeepChild，目录 GUID 漂移按中心保留本地。新版本 contentHash 等于 versionedContentHash，父版本与哈希相符。VN 保留 base 0.13.8。Git 新增未跟踪的六份派生 seal-manifest.json 是项目中心正式产物。原有加载页 Prefab 和 VN 变更保留。模板 C# git diff --check 无输出，未发现直接 Debug.Log 或普通 Log，唯一剩余 LogEvent 为 Collected 事件。

### 验证范围

每次 Load 主动请求 scripts 编译，源码批次及恢复用普通 Refresh + RequestScriptCompilation，检查 idle、MVID 和 Console。没有显式字体重导入，引擎导入次数未知。hidden-object 编译有既有 HiddenObjectPlan.cs:169 CS0219 canonicalOrdinal（该文件 SHA-256 与原件一致），最终 VN Console 错误及警告 0。输入通知 EditMode 2/2、平台进程故障 PlayMode 1/1、UI 导航 EditMode 2/2 通过。寻物 EditMode 两例在测试类初始化失败，HiddenObjectEffectPlayerTests.cs:14 的 TestContext.CurrentContext.WorkDirectory 作为 Path.Combine 参数 path1 为空，测试正文未执行。未扩大范围修改测试框架。MCP 直接调用相同测试 recipe，分别覆盖 cancel、resume、无效输出、Step 抛错四条路径，诊断、姿态复位、活动数和全局释放计数的检查均通过。不能将直接探针算作 NUnit 通过。未全量回归、未人工试玩。

### VN 恢复

正式 Load visual-novel 0.23.11，原场景独立恢复，逐路径确认待覆盖文件仍匹配正式投影，恢复 21 个 C#、10 个 Markdown、8 个字体及 config-r2.asset。五根、meta、Editor、.agents、EditorBuildSettings 共 15676 项校验差异 0，仅对中心管理的 loadedAt 及 installedAtUtc 忽略时间值，未回写这两类时间戳。发现技能内容、所有权和版本均一致。39 份存档按路径及 SHA-256 与初始相同。正式编辑身份与原 hash 相同，唯一 FrameworkScene 已加载且活动，场景及日志配置均 clean，内存配置与保存前 JSON 相同。未恢复 Unity 瞬时 Selection/Undo。

### 索引

- progress.md 操作顺序及版本，evidence/results.json 事务事件与 ID，evidence/templates.json 全版本与哈希。各 ID.json 对应请求路径。
- evidence/*-load.json、*-edit.json、vn-restored.json 编译证据。base-input、platformer-fault、ui-game-navigation、hidden-object-fault 和 hidden-probe JSON 记录测试和探针。
- .utmp/ember-task-archives/20261214-template-logs/ 下 index.json、vn/、config-r2.asset、restored.json、saves.json、VisualNovelSaves/、setup.json、status-r2.txt。保留原件。独立验收结论见 acceptance.md。
