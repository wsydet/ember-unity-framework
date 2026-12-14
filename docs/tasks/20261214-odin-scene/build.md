# 20261214-odin-scene · 实施 r1
2026-12-14 上海 /root/build，handoff r2、design r1，main b36f3fe8e。仅 Basic/Editor 四窗改用 EmberOdinToolGUI 分组、提示、主操作与双语标题，保留原菜单和前批改动。实施自检完成，待独立验收。

- AC1 PrefabApplyTool 显示数量、空态和可滚动的实例名称、完整路径提示及行操作。逐行应用/还原等遍历结束再处理并重扫，批量操作保留确认和倒序。
- AC2 PrefabReplacerEditor 目标、预览、四项开关、选择数量及固定替换按钮。预留 100 高预览空间，监听选择刷新，无预制体或无选择时禁用。保留快捷入口、缓存和替换逻辑。
- AC3 ScriptFinderEditor 保留双向输入、搜索及全选和定位，增加空态和上次结果数量。三个结果列表均在遍历前清除失效引用。
- AC4 MissingScriptFinderWindow 在 Scan 记下 _scannedTarget 并重置滚动，绘制时对目标失效或不一致清空旧结果并引导重扫，RemoveAll 再核对目标。按命中物体显示数量，保留扫描范围、确认、Undo 及预制体处理。
- AC5 四文件 git diff --check 通过。各菜单属性和核心方法区逐文件比对一致，例外仅 AC4 提到的 Scan 两行和 RemoveAll 目标检查。未找到直接关联的既有用例。Unity MCP dfae45d36eab59e6 refresh_unity scripts compile=request，Unix ms 1797207500878 编译结束、1797207509948 重载结束，idle、无更新无待重载，Console warning/error 0，新模块 MVID 351ff661-8800-4ab0-8aae-d1283e2ca2de。MCP 只读反射自检，GetAllSceneObjects 返回 287，默认预制体扫描 6 项，丢失脚本扫描首个对象时目标记录一致，清空目标再调用 Scan 后结果和记录均清空，已销毁临时窗口实例。

未写真实资产或场景，未触发应用、还原、替换、清理或原生确认框。实际绘制、目标切换时无需重新扫描即清空旧列表等交互待独立验收。未提交或发布。
