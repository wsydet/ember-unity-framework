# base 美术资源与图集维护

公共规则、API、迁移与回退以安装包的[美术资源与图集](../../../../Packages/com.ember/Documentation~/resource/art-and-atlas.md)为准。入口为`Ember/资源/美术与图集管理`，UI制作仍走EUI开发中心。

base公共控件图片按共同使用分组，不把整个Common或每个页面机械合为一集。DefaultLight圆角表面属于控件组；OverlayGradient属于独立Backdrop组。1254²独立图标保留原图与既有导入设置，不为入集自动缩图。大背景/空态固定图仍使用StaticTexture；由业务配置选择的内容使用DynamicTexture。TMP/SDF和特效数据不进入普通Atlas组。

项目规则资产为`Assets/Ember/Editor/SOs/EmberArtResourceRules.asset`。旧配置兼容预览不得产生资产写入；正式初始化后根与旧CSharp实现字段冲突须明确处理。已有图集更新保GUID、有效成员与平台设置，生成保存和当前平台打包分别执行/记录。

运行控件、示例、测试和制作源按实际使用区分。Editor中的AssetDatabase直载不能代替Player的Resources验证；资源清单需包含全部实际安装包，实际出包由具体BuildReport及依赖证明。模板仅在Assets维护并通过项目中心Save/Bump/父同步传播，不编辑快照/hash。

独立示例场景为`Assets/GameResource/Samples/UIFoundation/Scenes/UIFoundationSamples.unity`，直接持有示例Prefab表，不进入默认BuildSettings。编辑器入口`Ember/UI/打开公共UI示例场景`；需要交互时先运行正常FrameworkScene，再从该入口显式加载示例（避免默认Play前场景清理关闭作者场景）。其作用域Provider仅匹配表中准确地址，正式页面委托原Provider，结束先关示例页面/释放租约，再在仍持有Provider时恢复原Provider。示例扩展Item通过页面直接依赖提供，不回退旧Resources地址。

四个Alert/Confirm页面与正式运行组件继续Resources加载。GM是DevelopmentRuntime例外，现有运行资源仍可能随Resources出包；代码开发开关不等于资产剔除，不承诺因此减包。1254²图标继续独立StaticTexture；本轮不重制美术、字体或特效。

UIFoundationSelection组覆盖Module/UIFoundation/Atlas/BuiPilot/Checkmark.png（31×25，正式Runtime OptionRow选中状态，UI会话生命周期）。Progress.png为原S4/S5 BUI制作源360×6水平条，保GUID/导入设置独立保留于Module/UIFoundation/StaticTexture/BuiPilot/Progress.png，不因无当前命中删除或强并选中图集。旧Resources地址UI/Module/UIFoundation/Atlas/BuiPilot/Progress改为UI/Module/UIFoundation/StaticTexture/BuiPilot/Progress；历史制作回执是来源证据，外部/拼接地址仍须人工迁移。
