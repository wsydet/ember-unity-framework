# Ember 配色板

2026-12-14 用户选择简化模式，当前对话完成框架侧自检。任务已完成，无子智能体、无消费端验收、无发布或模板变更。

## 需求与实现

在 Ember/UI/配色板 打开 Ember.Basic.Editor.EmberPaletteWindow。复用布局助手的窗口基类。内置 14 组，湖蓝和落日橙按色相归位，米白使用截图取样 #F5EACC。对比加载副本，支持互换、按当前活动组件取色、另存、编辑、删除、收藏和搜索。个人记录在本机 EditorPrefs 的 Ember.Basic.Palette.v1 中。点击色块修改所选场景对象自身的 Image 或 TMP_Text，保留透明度，记录 Undo 和 Prefab 实例修改。没有适用组件时点击复制，独立复制按钮始终仅复制。HEX、RGB 和不透明 Color32 均按 RGB 输出。

## 框架自检

- Unity 6000.5.4f1，ember-unity-framework@dfae45d36eab59e6。MCP 普通 AssetDatabase.Refresh() 后 RequestScriptCompilation()。新窗口类型已加载，MVID ca051b01-ac4c-40d1-8537-9d1b7537662e，编译和更新状态均为 false，Console 错误 0。实际资源导入次数未知。
- EditMode 作业 d1f9ae6685cd4d9ca37ee8e428dc5ed9，仅 Ember.Basic.Editor.Tests.EmberPaletteTests，3/3 通过。覆盖 28 个色值、复制格式、个人库序列化、无组件过滤、混合目标透明度及一次撤销。
- MCP 执行菜单后找到标题为配色板的窗口，440 × 552，Console 无警告或错误。未逐项模拟鼠标点击，未验证 Prefab 保存重开、跨编辑器重启或系统剪贴板粘贴。未运行全量。
- 变更为 Basic/Editor/EmberPaletteWindow.cs、Basic/Tests/Editor/EmberPaletteTests.cs 及相应 meta，测试程序集增加 UI 与 TMP 引用。与现有加载页、模板、字体改动隔离。
- 本地证据归档在 .utmp/ember-task-archives/20261214-palette/，无任务临时工作目录。
