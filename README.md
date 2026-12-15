# VK 鼠标电量监控

- **目标**：在 Windows 任务栏系统托盘中实时显示 VK M5 PRO 鼠标电量，并提供最近 7 天历史曲线。
- **当前阶段及状态**：v1.1.1 已更新，包含主面板 UI 与 DPI 适配、可选安装目录、更新时请求旧版主动退出、重复启动时唤出已有主面板，并支持直接双击卸载程序启动卸载。自动化测试基线为 10/10 通过；真实接收器在 2026-12-14 曾读到 **54%，在线**。
- **范围与权限**：仅支持 Windows 10/11 x64、VK M5 PRO 2.4G 接收器（USB `VID_374A` / `PID_A329`）；使用当前用户目录，不需要管理员权限；不修改鼠标配置，不安装新的鼠标驱动。
- **输入来源与版本**：本机设备枚举、VK HUB 3.2.13 安装文件中的协议实现，以及 2026-12-14 的真实 HID 读取结果；协议摘要见 [`inputs/vk-protocol-notes.md`](inputs/vk-protocol-notes.md)。
- **计划交付**：源码、自动化测试、构建脚本、使用说明、未签名单用户安装包。

## 运行或资料入口

- **源码**：[`source/VKMouseBattery`](source/VKMouseBattery)
- **安装器源码**：[`source/VKMouseBattery.Setup/SetupProgram.cs`](source/VKMouseBattery.Setup/SetupProgram.cs)
- **自动化测试**：[`tests`](tests)
- **构建脚本**：[`build.ps1`](build.ps1)
- **安装包**：[`outputs/VKMouseBattery-Setup-v1.1.1.exe`](outputs/VKMouseBattery-Setup-v1.1.1.exe)
- **支持平台**：Windows 10/11 x64；目标框架 .NET Framework 4.7.2（Windows 11 通常已具备兼容运行时）。
- **构建命令**：在项目目录执行 `powershell -ExecutionPolicy Bypass -File .\build.ps1`。
- **测试命令**：构建脚本会运行全部自动化测试；真实硬件探测可在构建后执行 `work\build\tests\VKMouseBattery.Tests.exe --hardware`。
- **安装位置**：安装器默认使用旧版安装位置或 `%LOCALAPPDATA%\Programs\VKMouseBattery`，也可浏览选择其他目录。只生成文件，不会自动安装当前工作区中的版本。
- **数据位置**：运行后数据写入 `%LOCALAPPDATA%\VKMouseBattery\battery-history.csv` 和 `low-alert.state`。

## 功能行为

- 托盘图标显示两位数字（例如 `54`）；悬停显示 `54%`、在线状态与最后有效更新时间。
- 每 2 秒读取一次接收器状态。读不到新电量时保留最后一次有效电量，并显示离线、休眠、占用或未提供有效电量等状态，不把异常读数当成 `0%`。
- 电量 `≤20%` 且鼠标在线时提醒一次；恢复到 `>20%` 后重新武装下一次提醒。
- 每分钟记录一次历史；电量或在线状态变化时立即记录；仅保留最近 7 天。
- 主面板将连接状态作为文字标签显示；7 天图表只绘制电量趋势，避免连接状态色条和密集采样点影响清晰度。
- 右键菜单可以打开主面板、立即刷新、设置开机启动和退出；关闭主面板只隐藏到托盘。

## 验收与证据

- 2026-12-14：应用与测试构建成功。
- 2026-12-14：自动化测试 **10 通过、0 失败**，覆盖协议解析、Report ID、无效/离线状态、托盘数字、低电量提醒、历史采样/清理、忙设备保留最后有效电量。
- 2026-12-14：真实硬件探测输出 `hardware.status=在线`、`hardware.online=True`、`hardware.battery=54`。
- 2026-12-14：安装包提取冒烟检查通过，提取出的 payload 与构建出的应用 SHA-256 相同。
- 未覆盖：未在当前会话中启动并与正在运行的 Valkyrie Driver/VK HUB 进程同时做完整交互测试；软件使用共享 HID 打开并在设备忙时重试/报状态，仍建议用户首次安装后在 VK HUB 运行与退出两种状态各复测一次。
- 未覆盖：未在当前电脑实际安装、未修改当前用户开机启动项。

## 决策与下一步

- 第一版不显示充电状态，不支持蓝牙和其他鼠标型号。
- 如果以后增加其他型号，应为每个厂商增加独立协议适配器和真实硬件验收，不要把通用 HID 的无效数据解释为电量。
