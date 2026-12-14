# 20261214-gm-tabs · GM 页签和时间条

2026-12-14 简化模式续接 20261214-gm-softglass-polish，用户以标注和草图调整需求。main b36f3fe8e 加上轮未提交改动，活动模板 visual-novel 0.23.11。当前工程定向自检完成。未切换、保存、发布模板，未提交。保留已有场景未保存标记。

- AC1 通过。GMControlLayout 和 EUISoftGlassGMCenterItem 改为固定高 494，固定区到 224，页签从 232 开始，操作视口 178 正好容纳 84×2 加 10 间距。按窗口宽度自适应列数，短屏缩放。GMControlCenterAuthoring 与 CenterItem、StateItem、TimeItem 三个 SoftGlass GM 预制体同步。原帧率档位和摘要移入通用页。项目默认展示全部注册项。Play 下示例 2 项，切通用可见帧率摘要、操作区隐藏，收藏从 0 项更新至 1 项，返回项目恢复 2 项。low390.png 为 390×640 Unity 预览，使用合成列表核对两行四列。
- AC2 通过。倍率独立展示，滑块圆心行程 58，圆角半径 20。FrameworkScene 横屏 Play 中 0.1、0.2、1、3 倍对应高度 40、42、58、98，宽度均 40。指针拖动上中下对应 3、1.55、0.1，复位 1。detail.png 为 0.1 倍实际 Play 局部，临时示例已释放。未执行移动真机、全量测试和独立验收。
- Unity 6000.5.4f1，MCP scripts 显式请求编译，域重载后程序集 MVID a23ba493-d4ef-4aa0-b276-b6786cbf2c38，非编译、非更新，Console 错误 0，git diff --check 通过。预制体用 PrefabUtility 保存重载，现有绑定不变。退出 Play，未保存场景。
- 本地证据包 .utmp/ember-task-archives/20261214-gm-tabs/evidence.zip 含改前备份、状态、完整截图和预览。仅在核对当前文件差异后按本轮六个文件回退。

SHA-256  78C6C2F1A45E9849529CACEA4C476E228C2A99F39E221DDB4B844AE062C62E71
