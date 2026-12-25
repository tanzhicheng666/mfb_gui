using System;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// 串口设备信息：端口名、系统描述，以及是否为本项目多功能板及当前固件模式。
    /// </summary>
    public class PortInfo
    {
        /// <summary>
        /// 端口名，例如 COM11。
        /// </summary>
        public string PortName { get; private set; }

        /// <summary>
        /// 系统设备描述（去掉末尾的端口名）。
        /// </summary>
        public string Description { get; private set; }

        /// <summary>
        /// 即插即用设备 ID，例如 USB\VID_0483&amp;PID_5746\...。
        /// </summary>
        public string DeviceId { get; private set; }

        /// <summary>
        /// 是否为 STM32 / 本项目的 USB 设备（VID 0x0483）。
        /// </summary>
        public bool IsMfbBoard { get; private set; }

        /// <summary>
        /// 根据 USB PID 推断的固件模式文字；非本项目设备时为空。
        /// </summary>
        public string FirmwareModeText { get; private set; }

        /// <summary>
        /// 固件是否处于 USB CDC ↔ UART 透传模式（PID 0x5740）。
        /// </summary>
        public bool IsMfbUartMode { get; private set; }

        public PortInfo(string portName, string description, string deviceId)
        {
            PortName = portName ?? string.Empty;
            Description = description ?? string.Empty;
            DeviceId = deviceId ?? string.Empty;
            FirmwareModeText = string.Empty;
            IsMfbBoard = false;
            IsMfbUartMode = false;
            ParseDeviceId();
        }

        private void ParseDeviceId()
        {
            if (string.IsNullOrEmpty(DeviceId))
            {
                return;
            }
            string upper = DeviceId.ToUpperInvariant();
            if (!upper.Contains("VID_0483"))
            {
                return;
            }
            IsMfbBoard = true;
            FirmwareModeText = ResolveFirmwareMode(upper);
            IsMfbUartMode = upper.Contains("PID_5740");
        }

        private static string ResolveFirmwareMode(string upperDeviceId)
        {
            if (upperDeviceId.Contains("PID_5740"))
            {
                return "协议固件";   /* ToString() prepends "MFB " */
            }
            if (upperDeviceId.Contains("PID_5743"))
            {
                return "USB-SPI 模式";
            }
            if (upperDeviceId.Contains("PID_5745"))
            {
                return "USB-I2C 从机模式";
            }
            if (upperDeviceId.Contains("PID_5746"))
            {
                return "USB-I2C 主机模式";
            }
            if (upperDeviceId.Contains("PID_5741"))
            {
                return "HID 鼠标模式";
            }
            return "STM32 串口";
        }

        /// <summary>
        /// 下拉框显示文本：端口名 + 设备/固件模式。
        /// </summary>
        public override string ToString()
        {
            if (IsMfbBoard)
            {
                return PortName + " · MFB " + FirmwareModeText;
            }
            if (!string.IsNullOrEmpty(Description))
            {
                return PortName + " · " + Description;
            }
            return PortName;
        }
    }
}
