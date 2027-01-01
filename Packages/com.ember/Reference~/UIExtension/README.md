# UIExtension 历史源码

本目录保留原注释实现及原始许可证。Unity 忽略带波浪号后缀的 Reference~ 目录。历史代码不参与当前运行、Binding 生成或编辑器菜单注册。

[index.csv](index.csv) 中 Original 和 Archived 均相对仓库根目录。SHA256 为迁移现场原始字节，Git 在其他系统检出时可能规范化行尾。每个脚本与同名 .meta 一同归档。完全腾空的子目录也保留原目录 .meta。

回退前确认目标空闲且 GUID 未被复用。按索引将 Archived 移回 Original，目录与对应元数据一同恢复，随后执行普通刷新、脚本编译与引用复查。不要将同一 GUID 的两个副本同时放进 Unity 导入目录。

原目录中 UIPreviewConfig.cs 仍由 UIPreviewConfig.asset 的 m_Script 引用（881830ac3fd33364b96fff354cadbca2），原件与元数据保留。历史审计清单继续记录当时的路径。
