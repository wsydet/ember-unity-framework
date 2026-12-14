# 20261214-odin-resources · 实施 r1
2026-12-14 上海 /root/build，handoff r2、design r1，main b36f3fe8e、环境同交接。实施自检完成，待独立验收。

仅 Packages/com.ember/Basic/Editor 三窗和首批 EmberOdinToolGUI.cs 的 PrimaryButton 兼容 GUIContent 重载。三窗复用 Odin 分组、消息、固定主操作和滚动内容，补中英标题。未改首批两窗、菜单、模板或处理方法。

- AC1 SecondaryTextureBinderTool 两个独立折叠区，路径字段接收原本丢弃的文本编辑，保留浏览并对无效路径提示。后缀示例动态更新，Dry Run 移至主按钮上方常驻，沿用预览和写入两组图标与文字。
- AC2 SpriteBatchImportAndPivotTool 文件夹及拖拽、参考、尺寸、五项覆写和锚点分组，保留默认值与原始枚举映射。原先有多组时每次绘制会扫描，切到全部却不刷新。现改为筛选开关或选中组变化时刷新，增加手动刷新，原快开、偏好读取、目录和拖放触发保留。
- AC3 SpriteFrameFolderReplacerTool 文件夹、选项和预览分组，更换目录清空过期预览。预览缓存改为帧数，语言切换实时更新，不要求预览后才能执行。第二种模式原实现还会写新帧 .meta，增加警告，未改写入逻辑。
- AC4 逐文件核对菜单属性及下列方法起至文件末尾与改前一致：ExecuteBinding、HandleDragAndDrop、ScanFrames。三窗 git diff --check 通过。未找到直接对应测试。Unity MCP dfae45d36eab59e6 refresh_unity scripts compile=request 已送达，状态查询重载期间未响应，30 秒首次重连成功。Unix ms 1797206351406 编译结束、1797206360927 重载结束，idle、无更新无待重载，Console warning/error 0，Ember.Basic.Editor MVID 4bc6b9a1-40d7-42fb-a985-a39b9fca70d7。MCP 临时内存窗口注入帧数核对 PreviewMessage，未刷新及空目录提示正常，旧 3 新 2/3/5 时差 -1/0/+2，分别配对 2/3/3，默认备份 true。临时实例已销毁。

未执行真实资产批处理、确认对话框或实际界面验收。预览数量为内存自检，实际扫描、交互及截图待 /root/check。未提交或发布。

## 实施 r2 · P1 / AC2
2026-12-14 上海，核对 pivot-cn.png、pivot-en.png 后仅修改 SpriteBatchImportAndPivotTool.DrawFolder。原先以空内容测量导致宽度退化，改为 EditorGUILayout.GetControlRect(false, 40f, GUILayout.ExpandWidth(true))，背景、双语居中提示与 HandleDragAndDrop 使用同一矩形，未改拖放回调和处理逻辑。
Unity MCP 同实例 refresh_unity scripts compile=request，Unix ms 1797206584860 编译结束、1797206591460 重载结束，idle、无更新或待重载，Console warning/error 0，新模块 MVID 3c377e27-4572-433a-8d64-9221d786f75d。git diff --check 通过。405 和 580 宽实际绘制与中心命中待独立复验。
