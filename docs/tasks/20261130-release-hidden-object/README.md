# Ember 0.29.1 与寻物模板发布记录

2026-11-30（Asia/Shanghai）。框架 **0.29.1** 与新寻物模板 **hidden-object 0.1.1（preview）已正式发布**。完成正式封存、发布候选准备、独立审查、选择性提交、HEAD检查、annotated tag、atomic push和远端核验。发布内容及边界见[0.29.1发布说明](../../dev/release-0.29.1.md)。

## 发布身份

| 项目 | 实际值 |
| --- | --- |
| 远端 | https://github.com/wsydet/ember-unity-framework.git |
| 发布提交 | `cbc1354aecad970873ece66bed55cba1e19ac3bf` |
| 唯一父提交 | `f0e347a69a5f7cbd502ad47ff99f1a076d147635`（v0.29.0） |
| 发布tree | `0d084ab2f458234a0aa1e9908fe3e452845102c4` |
| annotated tag | `v0.29.1`，tag对象`7d598501976dfc48c7388f1715727455371afcc0` |
| 远端main / tag peeled | 均为上述发布提交；实施与根分别直接查询核实。 |
| 实际提交 | 2563文件，2557新增＋6修改、无删除。完整模板/父快照2548，正式玩法记录6，发行资料9。 |
| 模板内容/封存hash | `af8546053deae55359a463e0f159d4d1` |
| 模板父基线 | ui-game0.3.2 / `e0cdcc1f8db23a24b444ed4a188660b2` |

候选清单SHA-256：`980f36ad433d5edbfb3f2bc10424e9039791cdb6a4777ac78ef5d055be146321`。根在无私有Git环境的正常仓库中读取已提交全部2563项blob，核变更路径/action和SHA一致，实际对象可独立读取，不依赖归档中的私有objects。暂存区为空；778项排除路径原字节/缺失状态和Git状态保留，当前开发Assets、本机设置、无关字体草稿、fixture删除及其他任务不混入发布。

## 发布验证

hidden-object由正式项目中心operation `b93a5b44c825431eb36aca55482df4f7` patch封存0.1.1，filesCommitted/cleanup均completed；没有手改快照/hash或重复Save/Bump/Load。其他七模板版本、内容、父谱系及兼容0.29.0声明不变；同major/minor包补丁无需批量重封。第三方依赖和14技能/38文件bundle保持0.29.0基线，原bundle sourceCommit不变。

R1由Unity MCP普通Refresh及显式编译，确认本轮compile/domain完成、实际embedded包0.29.1、Console error0。复用与同源/资源/生成器/模板及父hash绑定的初版V01–V08真实三关和真实FileIO重进证据，不重玩三关或追加性能/矩阵。

候选独立A1通过，详[独立审查](acceptance.md)。完整2548模板及父快照在autocrlf=false/true干净检出均逐字节一致、无LFS指针，四根正式内容校验匹配封存hash。候选与实际HEAD的共享二进制、字体静态策略、技能bundle检查均通过；没有把静态字体检查写成新渲染验收。原失败工具/临时清理及unknown项留在证据中。

P06首次push进程启动前被自动审批拒绝，原因是要求明确具体提交和外部GitHub默认分支目标；没有绕过。用户随后明确授权同一提交/目标的发布推送，才执行同一精确payload。实际push进程只执行一次，没有重做commit/tag、移动旧tag或force。

## 网络时间与实际结果

- atomic push：2026-11-30T11:27:11.355351Z开始，11:27:24.422601Z完成，exit0（北京时间19:27:24）；进程wall13.067250秒。
- 远端核验：11:27:29.339107Z开始，11:27:30.942698Z完成，exit0（北京时间19:27:30）；main与tag peeled均精确匹配。
- Git进度：1734 objects、显示6.14MiB/6.44MiB每秒、delta562。显示量为四舍五入，不等于精确物理网络字节；纯上传时间、exact pack bytes与协议总量unknown。
- 根另直接查询远端main/tag、tag对象类型与本地HEAD，结果相同；未创建GitHub Release页面。

## 已知限制与消费入口

旧Hard seed **-1413436804** 在64M仍AdaptiveQualityUnmet，尚未修复；一次正常新局成功仅证明该次恢复，随机成功率未知。旧9.5708ms/正常8.8907ms仍超过8ms。完整矩阵/300压力、性能、自然违规空区修复、取消回滚、完整GUI/设备/动效组合按用户决定延期，发布没有改签为通过。详情见[后续待办](../20261126-hidden-object-distribution/backlog.md)。本次验收地点为Unity编辑器，没有新增Windows/真机或消费项目认证。

消费端先通过 `Ember/UPM Manager` 升级框架到0.29.1，再在项目中心显示预览模板并选择“寻物游戏”0.1.1部署或更新，预览并保留业务定制。框架升级和业务模板部署是两步；不要手改manifest/lock或PackageCache。本轮未升级任何消费项目。

## 完整证据归档

完整证据目录：`.utmp/ember-task-archives/20261130-release-hidden-object/`。已逐文件校验移动前后原件一致，归档包含4252文件、112,442,416字节（不含manifest/index自身）；只在原件全部核对后更新根交接和协调状态，并重新取这两项指纹。

| 索引 | SHA-256 / 用途 |
| --- | --- |
| [archive-index.json](../../../.utmp/ember-task-archives/20261130-release-hidden-object/archive-index.json) | `e1d2fd4829dcf05a271b21173d45e0eb497161d2d09ae8f78dd94183bb1ae211`；完成状态、发布身份和manifest指纹。 |
| [archive-file-manifest.json](../../../.utmp/ember-task-archives/20261130-release-hidden-object/archive-file-manifest.json) | `786a801d2756a01b75ac41409e96b686215e01eb48c2ec72a58a27a0a00b1c35`；逐文件长度与SHA。 |

- [最终交接H6](../../../.utmp/ember-task-archives/20261130-release-hidden-object/handoff.md)
- [R1候选实施](../../../.utmp/ember-task-archives/20261130-release-hidden-object/implementation-release-R1.md)与[逐路径候选](../../../.utmp/ember-task-archives/20261130-release-hidden-object/candidate-files.json)
- [原独立审查](../../../.utmp/ember-task-archives/20261130-release-hidden-object/acceptance-release-A1.md)与[独立证据](../../../.utmp/ember-task-archives/20261130-release-hidden-object/evidence/release-a1/README.md)
- [R2发布回执](../../../.utmp/ember-task-archives/20261130-release-hidden-object/implementation-release-R2.md)及[原始Git/HEAD检查/网络账本](../../../.utmp/ember-task-archives/20261130-release-hidden-object/evidence/publish/README.md)
- [根独立提交与远端核验](../../../.utmp/ember-task-archives/20261130-release-hidden-object/evidence/root-published-receipt.json)

归档已用实际index路径确认命中项目`.gitignore:13:.utmp/`，归档没有已跟踪文件。精确工作目录`.utmp/ember-workflow/20261130-release-hidden-object/`通过同卷Move-Item收束，当前不存在；移动前检查绝对路径、任务归属和无symlink/junction/reparse，其他目录未移动或删除。已有玩法5GB归档只读引用，没有复制/重hash或改写。

本地完整证据与发布后的本正式回执用于复核，不声称已上传到GitHub；远端发行内容以本页记录的commit/tag为准。历史脚本/index中的绝对临时路径保留为取证原件，不应直接重放旧发布请求。跨机器复核需另行携带此完整目录。

