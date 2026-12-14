# VK M5 PRO 协议与硬件核对记录

## 核对对象

- Windows 11 家庭版中文版，x64，系统版本 `10.0.26300`。
- 设备枚举到 USB 复合设备：`VK M5 PRO`。
- 接收器设备实例父节点：`USB\VID_374A&PID_A329`。
- HID 厂商接口：`VID_374A` / `PID_A329`，厂商 Usage Page `0xFFFF`、Usage `0x0002`。
- 本机已安装 `Valkyrie Driver 3.2.13`，其 Electron 资源中的协议代码用于确认命令顺序和字段含义；没有复制或调用其可执行文件作为本项目运行依赖。

## 关键发现

第一次直接发送 `F7` 可能读到键盘通道或无法解释的报告。按 VK HUB 逻辑先发送 `F6 05` 选择鼠标，再发送 `F7`，并按 Windows HID Report ID 规则去掉第 0 字节后，可以得到鼠标报告。

2026-12-14 的真实探测结果：

```text
hardware.status=在线
hardware.online=True
hardware.battery=54
```

该记录只证明当前连接和唤醒状态下的真实读取成功；电量会随时间变化，不应把 `54` 当作固定值。

## 运行安全边界

软件只对目标接收器的 HID Feature report 发送 `F6 05` 和 `F7` 查询命令，不进行独占锁定，不写入灯效、DPI、按键、固件或设备配置。
