# Ember 0.37.11

Ember Starter 预装 Unity MCP、Rainbow Folders、Rainbow Hierarchy 和 Console Pro，共八个本地包。UPM Manager 将这四项列为必装工具，InputDeviceDetector 和 Feel 仍可选。

## 新建项目验收

1. 在 Unity Hub 选择 6000.5.4f1 和 Ember Starter。首次启动等待 Registry 依赖解析、导入和编译完成。
2. 打开 Ember UPM Manager，确认 Ember 0.37.11、Odin 4.0.3、DOTween 1.2.815、UniRx 7.1.1 和四项编辑器工具均已安装。
3. 在「编辑器工具（必装）」核对 Unity MCP 10.3.0、Rainbow Folders 2.4.5、Rainbow Hierarchy 2.6.5、Console Pro 3.9.81。Unity MCP 服务和客户端连接需另行配置。
4. 检查 Console 和项目中心。已有项目升级框架后，可在必装分组补齐缺失项，原有插件来源保持不变。

Starter 仅供具备相应插件授权的团队内部使用。业务模板内容与第三方版本未变。

## 验证

Unity 6000.5.4f1 框架工作区编译、域重载完成，UPM 管理器定向 EditMode 测试 43/43 通过。已核验八包预览归档。未在干净标签环境重测，实际建项待验收。
