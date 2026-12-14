# 独立验收 r1 · 20261214-odin-resources
2026-12-14 上海，/root/check。handoff r3、design/build r1。Unity 6000.5.4f1 单实例 dfae45d36eab59e6，临时窗口 SendEvent、GUIViewDebuggerHelper 检查与 GUIView.GrabPixels 截图。AC2 有一处待修复。

- AC1 通过。405×610 的 binder-cn.png 显示无效路径提示、写入图标及一键智能绑定。点击 Dry Run、折叠主副文件夹，独立关闭及重开规则区，后缀改为 _Glow，binder-en.png 显示 Fire_01_Glow 及预览图标与文字。未触发写入。
- AC2 筛选部分通过。只读 Assets/GameResource/Resources/UI/Common/Atlas，5 组 6 文件。空目录选择时仅引导，256×256 默认 1 项，点击取消筛选即时变全部 6 项，切回 1 项。模拟 Unity PopupMenuChanged 选择 128×128，预览路径为 OverlayGradient。逐个点击五个覆写开关及锚点后均为 false。重启锚点并读取该参考 Sprite，显示 Custom 和 0.5、0.5，见 pivot-reference.png。
- AC2 问题 P1。405×610 中文 pivot-cn.png、580×750 英文 pivot-en.png 中，文件夹对象框下方约 40 高的拖放区仅左端细条，两种语言均无提示文本。绘制指令中 ObjectField y60 至路径 y126 间未见拖放文字。SpriteBatchImportAndPivotTool.cs 134–136 沿用原有 GUIContent.none 的 GetRect，建议明确 ExpandWidth(true) 并验证中心命中。此问题原代码已存在，影响本批 UI 可用性。未实际拖放。
- AC3 通过。缺目录时仅引导。只读 Atlas/DefaultLight、Atlas/BuiSettings、Atlas 本身和 UI/Module/Narrative/StaticTexture/Novel，点击刷新得到 (2,7)、(7,2)、(2,2)、(0,2)。405×610 的 frames-cn.png 显示 +5 配 2，frames-en.png 显示 -5 配 2，备份默认勾选，第二模式警告与点击自定义后的三项输入正常。空目录提示正常，预览与执行分开。
- AC4 已确认实施编译后的 MVID 4bc6b9a1-40d7-42fb-a985-a39b9fca70d7。原菜单、处理逻辑及确认取消分支静态核对。未操作原生确认框、快开或执行实际批处理。窗口已关，语言及目录偏好、选择保持原状。
关闭后 Console warning/error 0，EditorPrefs 两键均不存在，选择 0 项，与初始一致。

## 独立复验 r2 · 2026-12-14 上海
AC2/P1 已修复，通过。Unity 实例 dfae45d36eab59e6 加载模块 3c377e27-4572-433a-8d64-9221d786f75d。窗口实际绘制的提示居中，405×610 中文热区宽 354，580×750 英文宽 542，均高 40，见 pivot-cn-r2.png、pivot-en-r2.png。分别于 (202.5,102)、(290,102) 发送 DragUpdated、DragPerform，均返回 true，模式 Link。第一次为 Atlas，默认 256×256 预览 1 项，第二次为 Novel，同尺寸刷新为 7 项，偏好与实际路径均同步。仅拖入文件夹只读预览，未执行写入。关闭临时窗口后确认路径和引用拖放列表均空，拖放模式 None，语言和目录偏好均不存在、选择 0 项，Console warning/error 0。其他项沿用 r1 范围与限制。
