# 20261214-odin-ui · 实施 r1
2026-12-14 上海 /root/build，handoff r2、design r1，main b36f3fe8e。仅 Packages/com.ember/Basic/Editor 三窗复用 EmberOdinToolGUI，保留菜单和前批工作。实施自检完成，待独立验收。

- AC1 FontReplacementTool 分为配置、批量替换、Legacy Text 转 TMP 和文本框适配四区。明确排除关键字的作用范围。两项替换共用缺字体弹窗，转换、适配仍独立。仅场景替换保存上次字体与排除词。核心方法区和菜单属性与改前一致。
- AC2 LayoutHelperEditor 增加选择变动重绘，名称单独换行显示，数量及图标按钮保留。零选均禁用、单选复制、多选打组，保留上次偏移和右键校验。核心方法区和菜单属性与改前一致。
- AC3 EmberPaletteWindow 修改前与 palette-before.txt 的 SHA256 均为 FFD3A25592951209823601146C741F89BB37F7210A2BE2B5EF85EC21809913F3。DrawContent 之前的偏好键、数据、收藏、序列化、应用、复制等与原文一致。保留自绘色块和预览，窄于 485 时草稿色块另起行，低于 580 时草稿、筛选和列表一起滚动，预览或编辑时回顶部。自定义删除确认后移至遍历结束执行。原 meta 未改。
- AC4 两跟踪文件 git diff --check 无错误，配色板对备份 --no-index --check 仅换行符提示。Unity MCP dfae45d36eab59e6 refresh_unity scripts compile=request，Unix ms 1797206935310 编译结束、1797206946299 重载结束，idle、无更新或待重载，Console warning/error 0，新模块 MVID 73ea9ca7-efe7-4d71-b7b6-cac8f35e41ce。MCP 内存反射直接调用 EmberPaletteTests.DefaultsMatchReference 与 FormatsAndPersonalLibraryRoundTrip 两个无场景写入测试方法，均通过。未运行 Test Runner 或包含场景对象和 Undo 操作的第三项测试。

未写用户偏好、场景或真实资产，未提交发布。界面截图、状态与交互待独立验收，写入操作只做静态比对。
