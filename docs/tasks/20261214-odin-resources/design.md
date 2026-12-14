# 20261214-odin-resources · design r1
2026-12-14 /root/design，依据 handoff r1、b36f3fe8e 与工作区第一批助手。仅方案，未验收。

局限于 Packages/com.ember/Basic/Editor 三窗绘制。沿用 EmberEditorWindow、菜单及原字段默认值，复用 EmberOdinToolGUI 分组、Message、PrimaryButton 和 L10n。窄窗长标签上下排，内容可滚动，早退前闭合布局，恢复颜色与禁用状态。避免改变回调、扫描和写入时机。

- R1/AC1 SecondaryTextureBinderTool.cs 52 起。保留两个独立折叠区、主副目录输入和浏览、后缀与 Shader 属性提示。DryRun 切换须保留按钮文案与图标差异，可给共享按钮兼容性重载。验证折叠状态、无效目录提示、预览与写入明确可辨。保留 ExecuteBinding 的验证、匹配及跳过逻辑。
- R2/AC2 SpriteBatchImportAndPivotTool.cs 93 起。目录选择、Assets 快开、拖放热区与 Ember_SpritePivot_Folder 偏好保持一致。无路径只显示引导。核对参考 Sprite 读取、尺寸组与全部切换和数量、五项独立覆写、锚点开关与自定义坐标。保留枚举映射、预览刷新和执行确认，勿在重绘中扫描。
- R3/AC3 SpriteFrameFolderReplacerTool.cs 76 起。快开先填旧目录，再填新目录。缺任一目录显示引导。保留导入模式顺序、重写动画、默认备份和自定义导入条件。刷新预览与确认执行分开，预览不作执行前置。核对空目录、帧数差、取消确认。仅直属纹理按忽略大小写的路径排序，以较少数量逐对替换，保留原图和 meta 备份逻辑。
- R4/AC4 按 unity-validation.md 经 MCP 请求并确认本轮编译重载，实际打开三窗检查中英文、窄宽、折叠及条件切换和 Console，留截图或记录。只做无写入交互，恢复偏好与选择。处理逻辑用源码差异核对，明确未实测写入。回退仅撤本批差异，保留首批改动。
