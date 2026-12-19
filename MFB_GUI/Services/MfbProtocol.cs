using System;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// MFB Studio 命令帧协议常量与编解码（纯函数，无 UI / 串口依赖）。
    ///
    /// 帧格式：AA 55 | CMD | SEQ | LEN | PAYLOAD[LEN] | CRC16(低字节在前)
    /// CRC16-CCITT-FALSE（poly 0x1021，init 0xFFFF），覆盖 CMD/SEQ/LEN/PAYLOAD。
    /// </summary>
    public static class MfbProtocol
    {
        // ---- 帧常量 ----
        public const byte Sof1 = 0xAA;
        public const byte Sof2 = 0x55;
        public const int MaxPayload = 80;

        // ---- 命令码 ----
        public const byte CmdSysGetInfo = 0x01;
        public const byte CmdModeSet = 0x02;
        public const byte CmdI2cGetState = 0x10;
        public const byte CmdI2cSetRole = 0x11;
        public const byte CmdI2cSetConfig = 0x12;
        public const byte CmdI2cScan = 0x20;
        public const byte CmdI2cMasterWrite = 0x21;
        public const byte CmdI2cMasterRead = 0x22;
        public const byte CmdI2cMasterWriteRead = 0x23;
        public const byte CmdI2cSlaveSetTx = 0x30;
        public const byte CmdI2cSlaveClearRx = 0x31;
        public const byte CmdI2cEvent = 0x32;
        public const byte CmdI2cGetRx = 0x33;
        public const byte CmdI2cSlaveSetMem = 0x34;
        public const byte CmdI2cSlaveGetMem = 0x35;
        public const byte CmdUartTx = 0x40;
        public const byte CmdUartRx = 0x41;
        public const byte CmdSpiGetState = 0x50;
        public const byte CmdSpiSetRole = 0x51;
        public const byte CmdSpiSetConfig = 0x52;
        public const byte CmdSpiMasterXfer = 0x60;
        public const byte CmdSpiSlaveSetTx = 0x70;
        public const byte CmdSpiSlaveClearRx = 0x71;
        public const byte CmdSpiEvent = 0x72;
        public const byte CmdSpiGetRx = 0x73;
        public const byte CmdSpiSlaveSetMode = 0x74;
        public const byte CmdSpiSlaveSetMem = 0x75;
        public const byte CmdSpiSlaveGetMem = 0x76;

        // ---- 模式 ----
        public const byte ModeUart = 0;
        public const byte ModeI2c = 1;
        public const byte ModeSpi = 2;

        // ---- I2C 角色 ----
        public const byte I2cRoleMaster = 0;
        public const byte I2cRoleSlave = 1;

        // ---- I2C 速率编码 ----
        public const byte I2cSpeed100K = 0;
        public const byte I2cSpeed400K = 1;

        // ---- I2C 事件 ----
        public const byte I2cEventRxDone = 1;
        public const byte I2cEventTxDone = 2;
        public const byte I2cEventError = 3;
        public const byte I2cEventAddrWrite = 4;
        public const byte I2cEventAddrRead = 5;

        // ---- SPI 角色 ----
        public const byte SpiRoleMaster = 0;
        public const byte SpiRoleSlave = 1;

        // ---- SPI 事件 ----
        public const byte SpiEventRxDone = 1;
        public const byte SpiEventTxDone = 2;
        public const byte SpiEventError = 3;

        // ---- SPI 从机应答模式 ----
        public const byte SpiSlaveModeRaw = 0;
        public const byte SpiSlaveModeReg = 1;

        public static readonly string[] SpiSlaveModeNames =
        {
            "原始应答缓冲",
            "寄存器 (命令+地址)"
        };

        // ---- SPI 位序 ----
        public const byte SpiFirstBitMsb = 0;
        public const byte SpiFirstBitLsb = 1;

        // ---- SPI 预分频档位（APB1 36 MHz）----
        public static readonly string[] SpiPrescalerNames =
        {
            "18 MHz (/2)",
            "9 MHz (/4)",
            "4.5 MHz (/8)",
            "2.25 MHz (/16)",
            "1.125 MHz (/32)",
            "562.5 kHz (/64)",
            "281.25 kHz (/128)",
            "140.6 kHz (/256)"
        };

        public static readonly string[] SpiModeNames =
        {
            "Mode 0 (CPOL=0 CPHA=0)",
            "Mode 1 (CPOL=0 CPHA=1)",
            "Mode 2 (CPOL=1 CPHA=0)",
            "Mode 3 (CPOL=1 CPHA=1)"
        };

        /// <summary>
        /// SPI 预分频编码转显示名称。
        /// </summary>
        public static string SpiPrescalerName(byte code)
        {
            if (code < SpiPrescalerNames.Length)
            {
                return SpiPrescalerNames[code];
            }
            return "未知(" + code.ToString() + ")";
        }

        /// <summary>
        /// SPI 模式编码转显示名称。
        /// </summary>
        public static string SpiModeName(byte mode)
        {
            if (mode < SpiModeNames.Length)
            {
                return SpiModeNames[mode];
            }
            return "未知(" + mode.ToString() + ")";
        }

        // ---- 状态码 ----
        public const byte StatusOk = 0;
        public const byte StatusNack = 1;
        public const byte StatusTimeout = 3;
        public const byte StatusBusError = 4;
        public const byte StatusInvalidParam = 5;
        public const byte StatusStateNotAllowed = 6;
        public const byte StatusNotSupported = 7;
        public const byte StatusCommTimeout = 0xFE;
        public const byte StatusCommError = 0xFF;

        /// <summary>
        /// CRC16-CCITT-FALSE。
        /// </summary>
        public static ushort Crc16(byte[] data, int offset, int count)
        {
            ushort crc = 0xFFFF;
            for (int index = 0; index < count; index++)
            {
                crc ^= (ushort)((ushort)data[offset + index] << 8);
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((crc & 0x8000) != 0)
                    {
                        crc = (ushort)((crc << 1) ^ 0x1021);
                    }
                    else
                    {
                        crc = (ushort)(crc << 1);
                    }
                }
            }
            return crc;
        }

        /// <summary>
        /// 组一帧完整数据（含帧头和 CRC）。
        /// </summary>
        public static byte[] BuildFrame(byte cmd, byte seq, byte[] payload)
        {
            int length = payload == null ? 0 : payload.Length;
            if (length > MaxPayload)
            {
                throw new ArgumentException("payload too long");
            }

            byte[] frame = new byte[7 + length];
            frame[0] = Sof1;
            frame[1] = Sof2;
            frame[2] = cmd;
            frame[3] = seq;
            frame[4] = (byte)length;
            for (int index = 0; index < length; index++)
            {
                frame[5 + index] = payload[index];
            }

            ushort crc = Crc16(frame, 2, 3 + length);
            frame[5 + length] = (byte)(crc & 0xFF);
            frame[6 + length] = (byte)((crc >> 8) & 0xFF);
            return frame;
        }

        /// <summary>
        /// 状态码转中文说明。
        /// </summary>
        public static string StatusText(byte status)
        {
            switch (status)
            {
                case StatusOk:
                    return "OK";
                case StatusNack:
                    return "NACK（设备无应答）";
                case StatusTimeout:
                    return "超时";
                case StatusBusError:
                    return "总线错误";
                case StatusInvalidParam:
                    return "参数无效";
                case StatusStateNotAllowed:
                    return "状态不允许";
                case StatusNotSupported:
                    return "不支持";
                case StatusCommTimeout:
                    return "通信超时（无应答）";
                case StatusCommError:
                    return "通信失败";
                default:
                    return "未知错误(" + status.ToString() + ")";
            }
        }

        /// <summary>
        /// 工作模式名称。
        /// </summary>
        public static string ModeName(byte mode)
        {
            switch (mode)
            {
                case ModeUart:
                    return "UART";
                case ModeI2c:
                    return "I2C";
                case ModeSpi:
                    return "SPI";
                default:
                    return "未知";
            }
        }
    }
}
