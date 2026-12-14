# SoftGlass GM 控制中心视觉精修

20261214-gm-softglass-polish · r4 · 2026-12-14 上海时间 · 用户选择简化模式并授权自行推进。当前对话完成定向自检，无独立验收或人工签收。

## 基线和交付

main b36f3fe8e，Unity 6000.5.4f1，内嵌 com.ember 0.33.0，正式编辑 visual-novel 0.23.11。用户希望缩小悬浮入口及面板按钮，参考手机控制中心，保留现有功能。只改 Assets 的共用 UI 维护源，未改 Legacy，未新增搜索、分类、业务操作，未保存或发布模板。已有改动另存状态清单，未覆盖。

- Assets/Game/UI/Editor/UIFoundation/GMControlCenterAuthoring.cs 和 Assets/GameResource/Resources/UI/Module/UIFoundation/Prefabs/ 下 EUISoftGlassGM 的 EntryItem、CenterItem、StateItem、TimeItem、ActionItem、Page 六个预制体同步。入口原 76×0.5，现透明 48 命中框内放 34 圆面。保留实时 FPS。缩小标题、卡片、时间控制与图标线宽。24 个绑定条目经生成器核对，生成文件仅头部差异，保留原件。
- Assets/Game/UI/Runtime/Module/UIFoundation/ 下 GMControlLayout.cs 按宽度与操作数量排版，GMPanelDragHandle.cs 按缩放后边界约束，EUISoftGlassGMActionItem.cs 按面板底色调整标题和禁用色。按钮使用 120ms 颜色反馈。宽屏上限 380，极短屏优先容纳固定控件和一行操作。

## 定向自检与复现

Unity MCP 对 ember-unity-framework@dfae45d36eab59e6 两次显式请求 scripts 编译，程序集 MVID 从 d11449a4-abed-474a-8d5d-a7d5fe72713c 到 37d6d88a-cf9f-429b-a174-d80266874e89、2428571d-4b0b-4f2a-bf68-3c4e6c4bad72。域重载后非编译、非更新，编译检查 Console 无错误。六个预制体通过 PrefabUtility 保存和重载。相关 git diff --check 通过。

| 项目 | 操作及结果 | 证据 |
|---|---|---|
| R01 / AC01 入口缩小及命中 | 通过。3840×2160 Play，Canvas 比例 3，入口宽 48，拖动从 (604,284) 至 (-604,36)，点击展开，关闭返回，右键打开收藏，39.84 圆钮点击切换日志。 | before390、after390 为入口与面板同时展示的对照探针，实际展开隐藏入口 |
| R02 / AC02 紧凑布局 | 通过。1280×720 空面板从 460.8×619.2 到 358.4×304，390×844 四列、320×640 三列。Play 临时复制至 18 项，滚动到底归一值约 0.0000013，末行中心 -76 半高 42，底边等于视口 -118。 | before1280、panel1280、panel390、narrow320 |
| R03 / AC03 状态可读 | 通过。隔离场景深浅底分别预览普通、开启、不可用、危险色，时间暂停仍能打开面板和长按取消收藏。 | states1280、states390、live、detail |
| R04 / AC04 原交互 | 通过。FrameworkScene Play 用临时示例注册，模拟 Pointer 事件，面板拖动位移 (-80,-80)，时间滑条两时钟同步 1.5，复位至 1。短按开启日志，拖动未重复执行，右键收藏、快捷关闭、暂停长按取消，通过示例临时危险标记弹确认，取消后状态未变，禁用按钮不可交互。开发构建条件未变。 | live、detail 及本表，运行时示例非内置业务功能 |

实际 Play 为横屏，窄屏与竖屏为 Unity PreviewScene 合成数据。未跑全量测试、真机、正式包或跨模板部署。首次预览探针在编辑模式 SendMessage 触发两条 ShouldRunBehaviour 断言，后改为直接调用，非产品编译错误。Play 后示例注册在编辑器仍存留，已释放并复测，最终注册数 0。已退出 Play，场景 FrameworkScene 的 BootSplash Canvas 显示 dirty，比较磁盘预览仅发现对象和相机引用文件 ID 差异，未保存或重载场景。保留用户工程现场。

## 证据索引

同目录 detail.png 为实际运行截图局部，panel390.png 为竖屏布局预览。完整本地包 .utmp/ember-task-archives/20261214-gm-softglass-polish/evidence.zip 含 evidence/ 下 PNG、原始需求、改前备份和状态清单。回退仅核对本任务十个文件，避免覆盖后续改动。

SHA-256  450436B8CCAA919566C9E5FC540FAAC30C7011CB00B8AF00F04C4DF64100A15E

状态为本地自检完成。正式记录及证据包已核对。
