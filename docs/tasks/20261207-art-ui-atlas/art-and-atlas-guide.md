# 图片、UI Prefab 与图集规则

入口为 `Ember/资源/美术与图集管理`。项目唯一配置是 `Assets/Ember/Editor/SOs/EmberArtResourceRules.asset`；UI中心、BUI/Maker、图片表与模板作者入口共用解析，不各自维护活动UI根。配置记录路径及目录GUID；GUID失效、旧字段冲突、扫描根重叠须明确修复，不静默回落。

| 用途 | 位置与加载责任 |
|---|---|
| 正式页面、运行组件与正式库控件 | UI根下 `Common/Prefabs` 或 `Module/<module>/Prefabs`，Runtime交付 |
| 共同使用、共同生命周期的小Sprite | 对应 `Atlas/<group>`；显式登记分组后生成图集 |
| 固定独立图片、较大背景或图标 | `StaticTexture`；不为入集重制、缩图 |
| 表或业务配置选择的头像、立绘、背景、皮肤 | `DynamicTexture`；Sprite/Texture2D按真实消费者明确 |
| 公共展示、Ownership、候选制作与列表演示 | `Samples/UIFoundation/<group>/Prefabs`，显式Sample交付，不在默认Resources |
| 世界物品、TMP/SDF、特效数据 | 保各自专用目录和几何/渲染语义，不自动纳入UI图集 |

base配置五个共同使用组：Controls（DefaultLight圆角表面）、Navigation（BuiPilot）、Settings（BuiSettings）、Backdrop（OverlayGradient）、UIFoundationSelection（Runtime OptionRow Checkmark）。已有1254²独立图标保持原图和导入设置。更新保图集GUID、有效显式成员、目录成员及平台/packing/includeInBuild；无效成员或关闭出包状态明确阻断，不能偷偷删成员或强开。

模板仍保留既有TMP Essentials前置依赖：SDF shaders，以及lane部分控件的默认LiberationSans SDF。全八序列化引用审查可解析这些GUID；git HEAD核对证明并非本任务新增。它们位于工程的TextMesh Pro目录，不应据此声称模板资产完全自包含；消费项目需保持其原有TMP资源安装前置。本轮不迁移或重制字体。

首次图集默认2048、padding4、rotation/tight关闭、sRGB、无mipmap/readable。保存与当前平台打包分开记回执；仅重打不改packables，不调用全项目PackAll或切换全平台。没有测量，不承诺包体、内存或批次收益。

公共四Alert/Confirm和运行控件保持Runtime。`EUIDynamicListItem`、`EUIDynamicOptionRowItem`由ui-game/hidden-object正式业务复用，也保持原Runtime路径；其余15项为Sample。结构复用 `NoCodeGeneration` Prefab不生成独立逻辑文件。

独立示例场景为 `Assets/GameResource/Samples/UIFoundation/Scenes/UIFoundationSamples.unity`，直接持有15项表，不进默认BuildSettings。场景作用域Provider只处理准确表项并委托原Provider；关闭先清租约再恢复原Provider，没有新增资源后端。正式业务仍使用Default Provider正常路径。GM是DevelopmentRuntime例外，现有Resources资产仍可能出包，代码开关不等于资源剔除。

Editor AssetDatabase直载不证明实际Player加载。本任务按用户R2只核框架与模板正确性，不创建消费/隔离项目或构建运行Player。完整通用说明见[包内规则](../../../Packages/com.ember/Documentation~/resource/art-and-atlas.md)。


## AAT-001完整性与新增组

Preview从显式scope反查全部Atlas候选，未归组必须阻断并列路径/归属，不能只检查已登记组。Selection生命周期为Runtime OptionRow选择控件会话；Progress独立固定制作图保留于StaticTexture，不强入组。source3d另有独立SceneUIEventBubbles（两张场景交互气泡，非世界美术），使用既有UI scanRoot。日常先具名Preview再Apply，更新保GUID/平台/有效成员；repackOnly只打已有图集，保存成功不等于packed=true。原生崩溃保回执不重放，恢复后只在明确授权下fresh单组重打。当前base五图集、source3d六图集均有实际打包证据。
