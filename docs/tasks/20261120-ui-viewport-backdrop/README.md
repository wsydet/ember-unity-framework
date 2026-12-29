# UI 安全区、外围背景与页面骨架

2026-11-22，Asia/Shanghai。任务 `20261120-ui-viewport-backdrop`，有效需求R8；D1及DR3/DR4/DR5设计、原实施/增量验收和最终七候选A2均已完成。成果纳入 **Ember v0.28.0** 统一发布内容，与FeatureGate、RedDot、技能bundle换行修复一起交付；第三方依赖保持原声明，BOOM音频排除。

发布身份、七模板版本/hash、真实验证范围和限制见 [0.28.0 发布说明](../../dev/release-0.28.0.md)。远端身份以origin/main与annotated v0.28.0的peeled commit一致为准，本文不代替实际推送回执。主对话在发布收束时生成发布证据索引（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/release-review/index.md`）和完整工作流ZIP（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/full-workflow.zip`），其中保留原失败、各次准确测试计数、用户效果确认、模板事务、原字节备份及推送核验。旧工作流不作为永久Markdown链接目的地。

## 正式成果

- 统一全屏底座、设备安全区和设计宽高比内容区。外围可选透明、实色、图片、同场景Backdrop及自定义宿主；纯UI图片等待/失败仍有不透明保证。
- 业务显式设置Main/Gameplay上下文；完整Page可接管，Popup默认继承，关闭/隐藏后恢复有效上下文。过期句柄、重入和迟到资源不能覆盖新代次。
- 页面保证层独立于内容动画；外围使用硬矩形完整覆盖，普通圆角保留透明角与clip/stencil。URP采样排除前景保证层。
- StandardPage/StandardPopup骨架、语义槽位、Binding所有权及精确库来源落实到base95项与六子22自有+22继承差异。原Prefab GUID/meta及业务特化保持，Item沿真实宿主适配。
- 76×76正圆GM入口传播七模板；默认SoftGlass右键/长按共享收藏HUD，短按保持控制中心。原收藏、拖动吸边与偏好保持。
- Alibaba PuHuiTi3 Regular55/RegularL3/SemiBold75、完整原许可和真实TMP/材质/Atlas进入源码包；可选皮肤5、八项目可写字体及七枚举保留原默认（Novel2，其余1）、固定/手动模式与特殊材质。
- Windows正式Save/Apply/Load共同目录保留、差异文件事务、技能严格restage及Recovery保留解决本轮真实保存/加载拒绝；默认Deploy/Patch/独立Skill策略不扩展。

用法：[视口背景手册](../../../Packages/com.ember/Documentation~/ui/viewport-background.md)、[字体皮肤](../../../Packages/com.ember/Documentation~/manual/font-skins.md)、[公共库](../../../Packages/com.ember/Documentation~/ui/prefab-library.md)。

## 七个已验收封存候选

| 模板 | 版本 | actual/content/sealed hash |
| --- | --- | --- |
| base | 0.13.0 | 6a2c3543fc345659529e4d905bd86b92 |
| lane-defense-2d | 0.2.0 | 354109259f1fee3f7227f1d824e7cfad |
| platformer-2d | 0.14.0 | fb189ed0eb513f80b0ed9c2171908d2c |
| source3d-2p5d | 0.7.0 | c5c395fa954c27fde0f16be8f51452a5 |
| topdown-2d | 0.2.0 | 7a9afaa2ee5174bec81627de0449a769 |
| ui-game | 0.3.0 | 849960b557b2f95977f7346b50baff2f |
| visual-novel | 0.23.0 | d6ed2661414f530782510600edcb81de |

六子父版本0.13.0、父hash和950文件ParentSnapshot逐字节一致。全部兼容0.28.0，15,113正式文件核对通过。实际中心Save/minor、父同步及最终base Load成功，未手写模板/hash。最终base库44条、current/Validate0/Match0，14个GM及meta同sealedbase；139份原Prefab meta和687项适用Variant来源保持。

## 验证与限制

原R2完整外围GPU/圆角/四尺寸、安全区与业务宿主、原增量独立33/33、GM横竖27状态/24射线及实际输入证据按同源连续性承接。P1逐候选真实路由包括HUD暂停、HealthRoot55/100、双SceneUI、三步Result、Novel黑底/姓名/8槽隔离IO。最终A2主动编译/域重载、Shader、精确能力9/9、七正式中心校验及58411项保护通过；没有重新打开每个Page、机械重跑全图库或全项目测试。

Save/Apply原独立35/35加两个caller探针、正式Load原独立10/10及真实lane Save/source3d与finalbase Load通过。原63unique最新61/2默认patch失败，以及DR4首25=21/4、修后5/5分开保留。不能称全测试全绿。

UIV-A01/02已闭环。**FONT02**原生DynamicTMP ImportResult一致性warning未修、具体engine字段未知；持久图、已列payload及无seed U+20003冷L3真实mesh/atlas/material通过，不冒称0.27同字节或完整Player构建。旧DingTalk默认2體/語glyph0另保留。**UIV-A03**旧Settings/DefaultVolumeProfile两失效活跃引用与v0.27原字节相同，当前实际GlobalSettings不走该链；Root明确为范围外原有非UI缺陷，未修复，不宣称全历史引用零缺失。**P1-DIR-LEGACY-01**旧默认patch恢复限制保持。

源码包共享TTF与许可原件逐字节一致；项目副本可清动态数据，未将本轮运行扩图冒充作者资源。149fixture/四注册、原五草稿和备份、Novel39/Topdown5用户文件、技能所有权与环境保持。开发工作区1099受管文件含149fixture，不能再次Save为950文件正式base。

## 永久证据入口

- 发布收尾与完整证据索引（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/release-review/index.md`）：由主对话收束生成，包含新增字体/GM有效实拍与准确发布回执。
- 完整工作流ZIP（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/full-workflow.zip`）：主对话收束生成并校验，包含原失败历史及全部保护原字节。
- R2冻结效果包（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/visual-review-r2/index.md`）、原图清单（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/visual-review-r2/preview/multisize/manifest.json`）、对比来源（原路径 `../../../.utmp/ember-task-archives/20261120-ui-viewport-backdrop/visual-review-r2/review/comparisons/manifest.json`）：保持原件，不覆盖V1/R2历史。
- [功能开放](../20261120-ui-feature-gate/README.md)、[通用红点](../20261120-ui-red-dot/README.md)、[bundle换行](../20261120-skill-bundle-newlines/README.md)：原开发与独立验收及本次统一发布补记。

已有消费项目须先经UPM Manager升级并编译，再独立预览/合并模板和显式更新技能。本次没有外部消费升级、全历史资源清理或完整Player构建。
