# 独立验收 r1 · 20261214-odin-tools
2026-12-14 上海，/root/check，handoff r3，design/build r1。两窗本批检查通过。其余 14 窗不在本批范围。

- AC1 通过。Unity 6000.5.4f1，GUIView.GrabPixels 实际窗口图 image-cn.png、image-en.png（1000×800）、rename-cn.png、rename-en.png（500×700），长单元名见 long-cn.png。两窗保留 EmberEditorWindow 与菜单，复用 Odin 分组、消息和主按钮。中英标题、固定底栏、纵排前后缀正常。英文单目标按钮仍为 RENAME 1 OBJECTS，语法可改善。
- AC2 已验证部分通过。临时 ImageSettingData 挂接窗口，SendEvent 点击添加、首项下移、折叠，得到 New Unit 折叠、A 展开，折叠项仍有应用按钮。Android 已开启，点击 PC/Mac 和 iOS，两个开关均变 true。ToJson → FromJson → ToJson 文本一致。删除确认后延迟 RemoveAt、Assets 快加、导入导出文件框及 Apply 只核对代码，未动态执行。临时单元未指定格式时格式下拉为空白。
- AC3 已验证部分通过。无目标按钮置灰，临时对象加入 PendingTargets 后启用。Logo、前后缀 a/b、起始 7 和三位预览 a_Logo_007_b，点击位数滑条至 8 后读取实际绘制 a_Logo_00000007_b。三入口、拖放、文件夹选择与清空、优先级和 ExecuteRename 静态核对，未动态操作真实目标。沿用原逻辑，空文件夹无子项时提前返回。
- AC4 通过。MCP dfae45d36eab59e6 单实例，核对加载模块 MVID 4682c5c9-33de-4c66-b851-dadfac46d448 与 build.md 本轮编译重载结果一致。交互后 Console warning/error 0。原无两窗，验收后关闭临时实例、清除临时数据 Undo、销毁临时数据，语言偏好恢复原缺省。EmberImageBatchSettings.asset 前后 SHA256 均为 A1A8E32E9D83E568A3D84E00DEA04236AF1ACCFFB1ED5212E723B182F4DD5231。首次屏幕取样受遮挡，误截其他窗口的临时图已删除，留存均为 Unity 窗口渲染图。

## 独立复验 r2 · 2026-12-14 上海
- AC1/2 通过。Unity 6000.5.4f1 的 TextureImporterFormat 值 0 经 Enum.IsDefined 确认为未定义，故原生枚举框原先空白。临时单元 PC/Mac、Android、iOS 和纹理形状均显示未指定或 Not set，重绘前后 JSON 一致，见 image-cn-r2.png、image-en-r2.png。
- 选择行为通过。Shift+Tab 从质量输入定位 Android 格式控件 632，模拟 Unity PopupMenuChanged 选项回调，实际字段及绘制均为 DXT1，其他平台保留未指定，JSON 往返一致。见 image-selected-r2.png。未人工点击操作系统弹出菜单，未应用真实纹理。
- AC3 通过。rename-en-r2.png 显示 RENAME 1 OBJECT，两个目标时读取绘制文本 RENAME 2 OBJECTS。
- AC4 实例 dfae45d36eab59e6 已加载实施 r2 的 2c7d545b-72f6-4a30-aa47-8baa8f948fb7。临时窗口、数据和偏好已清理恢复，Console warning/error 0。r1 原始证据保留，以上四张为定向复验最终图。
