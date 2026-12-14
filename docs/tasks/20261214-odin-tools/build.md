# 20261214-odin-tools 实施 r1
2026-12-14 上海，/root/build，handoff r2、design r1，main b36f3fe8e，环境与交接一致。实施自检完成，待独立验收。

- AC1 仅 Packages/com.ember/Basic/Editor 下新增 EmberOdinToolGUI.cs 及 meta，共享 SirenixEditorGUI 分组、标题、消息、主操作配色及作用域恢复。两个窗口保持 EmberEditorWindow、原菜单和程序集，补齐双语标题。未动其余窗口及原有工作区改动。
- AC2 ImageBatchSettingsEditor.cs 支持窄窗路径分行、折叠仍可应用、通用设置、三平台覆写和固定底栏。增删排序及导入在遍历结束后处理，补 Undo/脏标记。PC 与通用上限 8192，移动 4096。原 Apply 与菜单属性文本比对一致，无数据模型改动。
- AC3 BatchRenamerEditor.cs 按规则、目标、预览和固定执行区分组。窄窗前后缀纵排。预览复用 GenerateName。修正窗口复用时 Assets 文件夹切换的旧路径缓存，选择框改用项目相对路径，避免项目外路径回落到 Assets。明确文件夹本身及直接子项均会改名。ExecuteRename、GenerateName 和菜单属性比对一致。
- AC4 git diff --check 两窗通过。Unity MCP ember-unity-framework@dfae45d36eab59e6 普通 AssetDatabase.Refresh() 后 RequestScriptCompilation()，请求成功。重载期间状态未响应，间隔 30 秒第 1 次恢复。编译完成 Unix ms 1797205679713，重载 1797205686739，idle、无更新、无待重载。Console 0 error/warning。Ember.Basic.Editor MVID ca051b01-ac4c-40d1-8537-9d1b7537662e → 4682c5c9-33de-4c66-b851-dadfac46d448，新助手已加载。未测引擎导入次数。
- Unity MCP 内存临时对象自检，三平台开关及不同尺寸的配置 JSON 往返文本一致，Logo 从 7 起，前后缀 a/b、D3 首项 a_Logo_007_b，无前后缀 D2 第二项 Logo_08，临时对象已销毁。未找到直接对应的既有测试。未执行真实批处理、磁盘 JSON 对话框或 UI 验收。原图片配置资产存在，验收请隔离临时数据，保留原资产。未提交、发布或操作模板。

## 实施 r2 · 2026-12-14 上海

按独立验收 r1 的两处观察定向修正。ImageBatchSettingsEditor.DrawEnum 仅在未定义枚举值的原生下拉框重绘时叠加“未指定 / Not set”，保留选择和原始值，覆盖三个平台格式及截图中同样空白的纹理形状。未改 Apply 或序列化。BatchRenamerEditor 单个目标英文为 RENAME 1 OBJECT，复数沿用原文。

Unity MCP 同实例 refresh_unity scripts compile=request，编译结束 1797205944616，重载结束 1797205951768，idle 无更新，Console error/warning 0，新 MVID 2c7d545b-72f6-4a30-aa47-8baa8f948fb7。临时单元格式和形状 IsDefined 均 false，JSON 往返一致，生成名称仍为 a_Logo_007_b 和 Logo_08。git diff --check 通过，配置 SHA256 与 check r1 相同。实际呈现和下拉操作待独立复验。
