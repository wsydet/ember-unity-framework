# 0.28.0统一发布补记

2026-11-22。当前统一版本与发布边界见[本任务当前记录](README.md)及[0.28.0发布说明](../../dev/release-0.28.0.md)。原暂停/未提交/待另行授权状态仅属下列历史；原实现/验收结论及失败证据保持，不改写远端回执。

## 原记录（历史）

# 主聊天最终交接

状态：完成工作区修复及独立验收。主聊天01a1f2a7-d1b7-7073-b4d0-4331239ed002；实施01a1f366-9c93-7cc0-b2dd-3f29baa7c3b1；独立验收01a1f39c-e305-7490-93a6-2f8bafb4524c，hostId均local。沿用既有完整模式及调度授权。

主聊天已读I1/I2、V1/V2完整结果，V2正常完成（游标59424389-fce7-4c81-ab8e-1200fa479e35:190）。NL01—NL05均满足，V1-NL-001已关闭。没有未决必要验证。生产改动仅构建脚本、精确attributes、相关CLI测试和当前维护说明；源码/生产bundle/sourceCommit原样，真实Check均0且只读。

本轮不包含提交、tag或push，工作区修复仍未暂存；已发布e30a81c/v0.27.0不变。两字体缓存和QualitySettings原有修改及EditorSettings字节保持。仅在Windows两PowerShell运行相关CLI测试，没有Unity业务改动或Linux/macOS实测。

完整证据与所有阶段记录已承接到本任务独立归档，详见README及archive.json。归档复制hash、ZIP CRC与文档链接核验后，只清理本任务工作目录；清理状态记录于archive.json和归档cleanup.json。原GM/发布归档保持不变。
