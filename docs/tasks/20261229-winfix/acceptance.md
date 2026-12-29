# Windows 构建修复 · 20261229-winfix

两项中型任务共用框架工程。消费项目《找你粥》P7-BUILD 的 168811d062084d03bc552726370c6b42 在 Unity 6000.5.4f1、Ember 0.36.1、hidden-object 0.4.1 报 CS1061。模板与消费端源码 SHA256 均为 F62EFA1D49F9BA8C111193615130C5B96E8CBF117AF5AD092BE0F70BA20D236C。second-check.txt 另有两个尾缀为 ~ 的目录及其文件缺元数据，共四项。只读消费端证据。

## 实施和独立验收

- HO 由 ho 实施。AC1 与追加的引用错配 AC1.1 由 accept 独立检查源码、测试、原始日志和产物。Editor 生成完整展示签名并注入构建场景副本，Player 在注册前校验签名摘要及引用绑定。快照继续检查纹理更新、引用和 Sprite 描述。原几何与辅助认证沿用旧链路。实际执行与复核分离，验收人没有另起一次构建。
- META 由 meta 实施。AC2 与追加的 AC2.1 由 accept 独立核对。Unity 导入范围的目录按层过滤，保存覆盖仍比较完整内容。Runner 首次构建 0fa4c0bbf96e4dcf91c1f042b6786202 在场景回调因 Windows 分隔符不同失败。修正后仍严格验证平台及完整路径。
- META/TestResults.xml 有 16 项通过。另单跑 HO/metaResult.json 的显式测试，真实 Scan、一次原生预检和拒绝重复证明通过。覆盖混合嵌套、可见相似名、文件和目录缺 meta、孤立 meta、重复 GUID。HO/destResult.json 路径正反例通过。
- HO/compile5、idle5、console5 记录 MCP 主动重编及 Runtime MVID 96c1ec7f-0827-4a13-94f3-426791174a6d。无编译错误，保留空程序集提示。run5Result 六项通过，覆盖索引错配、损坏、像素变化、依赖过期、旧目录与几何。未进行全量重测。
- Windows64 Mono Dev 使用正式 Runner 和四个寻物场景。p4-result 的 b2ceb59af403438c8d8f507087151cc1 实跑退出 0，调换引用被拒，旧 c01-l01 成功校验 31 条索引、32 种物品、120 个实例，退出时有 Curl 42。去除探针后 f2-result 的 8cca2ea975e84f00a5089ecb1bf1a074 构建与产物验证通过，未另跑全流程。两份 Mono 程序集均无 get_imageContentsHash。
- 构建时框架 0.37.1 工作树已包含修复。原工程登记为 platformer-2d，四个旧场景失效。测试临时切换正确登记并恢复五项配置，见 restored5.json。原配置不能直接重建寻物 Player。未接触消费项目存档或制作历史。

## 消费端回归

待正式发布后在有备份的工程升级 UPM，再按项目中心同模板补丁增量预览并核对冲突。保持现有目录和关卡，重新成包。验证正式扫描无忽略目录误报，正常资源仍受检。运行旧关卡并验证制作端替换图标后的失效行为。向原任务反馈版本、构建记录、运行结果及异常。消费端尚未验收。
框架侧验收原件保存在项目本地 .utmp/ember-task-archives/20261229-winfix/evidence.zip，SHA256 9287323E5346E3F3EFC8BED49F3CA45080B6EB243AD18E10FC644BE0CF6B7E79。解压后从 tasks/HO 和 tasks/META 查阅上列记录。归档含原始日志、测试记录、设置和封存前备份，未纳入 Git。

## 正式封存及交付核对

2026-12-29 用户批准临时登记及封存后切换模板。Windows 构建改写的动态字体图集和渲染预过滤设置已按构建前原件恢复。正式保存差异仅限五个寻物模块文件。Save ad31320bc30c4ff08978953918ac8439、Bump 2c4debb5fa09434b91edd404d5cae2c2 完成且清理成功。切换前恢复 platformer-2d 登记，原内存七行和五项配置与备份一致。

hidden-object 0.4.2 内容和封存哈希均为 73c4fc4d4c9d91d19eb3e8f1b76a1b69。ui-game 0.3.13 父快照 1089 个文件一致，未重复同步。原有三个文件 GUID 不变，新增索引及 meta，无删除。模板技能无变化。项目中心 GetTemplateUpgradeLevel 返回 Patch。

平台跳跃 Load bec08aaaaac740868451d002c60daf1e 及 scene_restore a7b3dd6fc9d94feaa9772672210d74c6 均完成。目标模板 0.14.13 的 2291 个文件与项目对应内容相同。MCP 主动编译及域重载完成，Game.Player.Runtime MVID 7153d935-bfa2-4c4c-b23a-e7bb401e146d。恢复 FrameworkScene，Console 无错误或警告。Unity 识别 0.37.2 后正式扫描和原生预检显式测试 dfcd7d09258c41bba557c6c109b247dd 通过。原七行登记适用于平台跳跃，不能直接拿来构建寻物。

[0.37.2 本地补丁说明](../../dev/release-0.37.2.md)与依赖声明已准备。封存时的兼容字段保留 0.37.1，同主次版本补丁可复用。未发布，未验证远程安装或实际消费端升级。待消费端验收，保留任务资料。

版本与切换证据保存在 .utmp/ember-task-archives/20261229-winfix/version.zip，SHA256 370D84D41666E219B09110D2962E1CF9F8DB40DEBA0A15DC7AD5AC77B447B065。解压查看 version 下的 saved、bumped、audit、loadfinal、loaded2、ptres 和 finalCheck 等记录。
