# MFB Studio — STM32F103 多功能板上位机

MFB Studio 是 **MFB 多功能板（STM32F103C8T6）** 的 Windows 上位机（C# / WinForms / .NET Framework 4.8），
通过 USB CDC 命令协议控制板子完成 USB ↔ UART / I2C / SPI 调试桥功能。

- 当前版本：**v0.2.8**（固件 v0.8.6）
- 运行环境：Windows + .NET Framework 4.8；直接运行 `MFB_GUI/bin/Debug/MFB_GUI.exe`
- 源码目录：`MFB_GUI/`（页面 `Forms/Pages/`：USART / I2C / SPI；协议层 `Services/MfbProtocol.cs`、`Services/MfbClient.cs`）

## 完整使用说明

**用户手册 / 接线 / 页面操作 / SPI `02`/`03` 读写命令 / 故障排查** 请见主仓库 README：

👉 https://github.com/tanzhicheng666/f103_multi_function_board#readme

## 主要功能（v0.2.8）

- USB-UART：文本 / HEX 收发、定时发送、时间戳、自动换行、长数据批量刷新（BUG-001 已修复）
- USB-I2C：主机（扫描、写、读、写后读、AT24Cxx / BQ76952 器件模板）与从机（64 B 寄存器文件、8 位指针）
- USB-SPI：主机（Mode 0~3、速率 8 档、MSB/LSB、W25Q 器件模板）与从机（寄存器模式，`02` 写 / `03` 读）
- 应用图标（MF）、暗色工业风界面、200% DPI 适配
