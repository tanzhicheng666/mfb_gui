using System;
using System.Collections.Generic;
using System.Threading;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// 固件信息（SYS_GET_INFO 应答）。
    /// </summary>
    public class MfbInfo
    {
        public byte ProtocolVersion { get; set; }
        public byte FirmwareMajor { get; set; }
        public byte FirmwareMinor { get; set; }
        public byte FirmwarePatch { get; set; }
        public byte ActiveMode { get; set; }
        public byte Capabilities { get; set; }
        public byte I2cRole { get; set; }
        public byte I2cSpeedCode { get; set; }
        public byte I2cOwnAddr7 { get; set; }

        /// <summary>固件版本号文本，如 "0.7.1"。</summary>
        public string FirmwareVersion
        {
            get
            {
                return string.Format("{0}.{1}.{2}", FirmwareMajor, FirmwareMinor, FirmwarePatch);
            }
        }
    }

    /// <summary>
    /// I2C 状态（I2C_GET_STATE 应答）。
    /// </summary>
    public class I2cState
    {
        public byte Role { get; set; }
        public byte SpeedCode { get; set; }
        public byte OwnAddr7 { get; set; }
        public byte AddrMode { get; set; }
        public byte Listening { get; set; }
        public byte LastError { get; set; }
    }

    /// <summary>
    /// I2C 异步事件（从机收到数据 / 应答完成 / 地址匹配 / 错误）。
    /// </summary>
    public class I2cEvent
    {
        public byte EventType { get; set; }
        public byte Address { get; set; }
        public byte[] Data { get; set; }
    }

    /// <summary>
    /// SPI 状态（SPI_GET_STATE 应答）。
    /// </summary>
    public class SpiState
    {
        public byte Role { get; set; }
        public byte Mode { get; set; }
        public byte PrescCode { get; set; }
        public byte FirstBit { get; set; }
        public byte Armed { get; set; }
        public byte LastError { get; set; }
        public byte SlaveMode { get; set; }
    }

    /// <summary>
    /// SPI 从机异步事件（一帧完成 / 错误）。
    /// </summary>
    public class SpiEvent
    {
        public byte EventType { get; set; }
        public byte[] Data { get; set; }
    }

    /// <summary>
    /// MFB 协议客户端：在 UartService 字节流之上收发命令帧，零 UI 依赖。
    /// DataReceived / 事件在后台线程触发，订阅者需自行封送 UI 线程。
    /// </summary>
    public class MfbClient
    {
        private class MfbFrame
        {
            public byte Cmd;
            public byte Seq;
            public byte[] Payload;
        }

        private readonly UartService _uart;
        private readonly object _sync = new object();
        private readonly object _requestLock = new object();
        private readonly List<byte> _rxBuffer = new List<byte>();
        private readonly ManualResetEvent _responseEvent = new ManualResetEvent(false);

        private byte _seq;
        private bool _waiting;
        private byte _waitCmd;
        private byte _waitSeq;
        private byte[] _waitPayload;
        private bool _waitOk;

        private bool _protocolAvailable;
        private MfbInfo _info;

        /// <summary>
        /// 是否已通过 SYS_GET_INFO 探测到 MFB 协议。
        /// </summary>
        public bool IsProtocolAvailable
        {
            get
            {
                lock (_sync)
                {
                    return _protocolAvailable;
                }
            }
        }

        /// <summary>
        /// 最近一次 SYS_GET_INFO 信息，未探测到时为 null。
        /// </summary>
        public MfbInfo Info
        {
            get
            {
                lock (_sync)
                {
                    return _info;
                }
            }
        }

        /// <summary>
        /// 协议状态或固件信息变化（连接/断开/模式切换/探测结果）。
        /// </summary>
        public event Action<MfbInfo> InfoChanged;

        /// <summary>
        /// UART 模式收到串口数据。
        /// </summary>
        public event Action<byte[]> UartDataReceived;

        /// <summary>
        /// I2C 从机事件。
        /// </summary>
        public event Action<I2cEvent> I2cEventReceived;

        /// <summary>
        /// SPI 从机事件。
        /// </summary>
        public event Action<SpiEvent> SpiEventReceived;

        public MfbClient(UartService uart)
        {
            _uart = uart;
            _uart.DataReceived += OnTransportData;
            _uart.StatusChanged += OnTransportStatusChanged;
            _uart.ErrorOccurred += OnTransportError;
        }

        /// <summary>
        /// 探测固件协议（发送 SYS_GET_INFO）。返回是否探测成功。
        /// </summary>
        public bool Probe()
        {
            byte[] resp;
            bool ok = SendRequest(MfbProtocol.CmdSysGetInfo, new byte[0], out resp, 300);

            MfbInfo info = null;
            if (ok && resp != null && resp.Length >= 9 && resp[0] == MfbProtocol.StatusOk)
            {
                info = new MfbInfo();
                info.ProtocolVersion = resp[1];
                info.FirmwareMajor = resp[2];
                info.FirmwareMinor = resp[3];
                info.ActiveMode = resp[4];
                info.Capabilities = resp[5];
                info.I2cRole = resp[6];
                info.I2cSpeedCode = resp[7];
                info.I2cOwnAddr7 = resp[8];
                info.FirmwarePatch = (resp.Length >= 10) ? resp[9] : (byte)0;
            }

            lock (_sync)
            {
                _protocolAvailable = info != null;
                _info = info;
            }
            RaiseInfoChanged(info);
            return info != null;
        }

        /// <summary>
        /// 清空协议状态（串口关闭时调用）。
        /// </summary>
        public void ResetProtocol()
        {
            lock (_sync)
            {
                _protocolAvailable = false;
                _info = null;
                _rxBuffer.Clear();
                _waiting = false;
            }
            RaiseInfoChanged(null);
        }

        /// <summary>
        /// 切换固件工作模式（UART / I2C / SPI）。
        /// </summary>
        public byte ModeSet(byte mode)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdModeSet, new byte[] { mode }, 400);
            byte status = GetStatus(resp);
            if (status == MfbProtocol.StatusOk)
            {
                MfbInfo info = null;
                lock (_sync)
                {
                    if (_info != null)
                    {
                        _info.ActiveMode = mode;
                        info = _info;
                    }
                }
                if (info != null)
                {
                    RaiseInfoChanged(info);
                }
            }
            return status;
        }

        /// <summary>
        /// 读取 I2C 状态。
        /// </summary>
        public byte I2cGetState(out I2cState state)
        {
            state = null;
            byte[] resp = SendCommand(MfbProtocol.CmdI2cGetState, new byte[0], 300);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 7)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            state = new I2cState();
            state.Role = resp[1];
            state.SpeedCode = resp[2];
            state.OwnAddr7 = resp[3];
            state.AddrMode = resp[4];
            state.Listening = resp[5];
            state.LastError = resp[6];
            return status;
        }

        /// <summary>
        /// 切换 I2C 主 / 从角色。
        /// </summary>
        public byte I2cSetRole(byte role)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSetRole, new byte[] { role }, 400);
            byte status = GetStatus(resp);
            if (status == MfbProtocol.StatusOk)
            {
                UpdateInfoI2c(role, null, null);
            }
            return status;
        }

        /// <summary>
        /// 设置 I2C 速率（100k/400k 编码）和本机从机地址。
        /// </summary>
        public byte I2cSetConfig(byte speedCode, byte ownAddr7)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSetConfig,
                new byte[] { speedCode, ownAddr7, 0 }, 400);
            byte status = GetStatus(resp);
            if (status == MfbProtocol.StatusOk)
            {
                UpdateInfoI2c(null, speedCode, ownAddr7);
            }
            return status;
        }

        /// <summary>
        /// 扫描 I2C 总线，返回 14 字节地址位图（0x08..0x77）。
        /// </summary>
        public byte I2cScan(byte startAddr, byte endAddr, out byte[] bitmap)
        {
            bitmap = null;
            byte[] resp = SendCommand(MfbProtocol.CmdI2cScan,
                new byte[] { startAddr, endAddr }, 2000);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 15)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            bitmap = new byte[14];
            Array.Copy(resp, 1, bitmap, 0, 14);
            return status;
        }

        /// <summary>
        /// 主机写。
        /// </summary>
        public byte I2cMasterWrite(byte addr7, byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] payload = new byte[1 + data.Length];
            payload[0] = addr7;
            Array.Copy(data, 0, payload, 1, data.Length);
            byte[] resp = SendCommand(MfbProtocol.CmdI2cMasterWrite, payload, 500);
            return GetStatus(resp);
        }

        /// <summary>
        /// 主机读。
        /// </summary>
        public byte I2cMasterRead(byte addr7, byte length, out byte[] data)
        {
            data = null;
            if (length == 0 || length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] resp = SendCommand(MfbProtocol.CmdI2cMasterRead,
                new byte[] { addr7, length }, 500);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 1 + length)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            data = new byte[length];
            Array.Copy(resp, 1, data, 0, length);
            return status;
        }

        /// <summary>
        /// 主机写后读：先写 1~2 字节寄存器地址（repeated start），再读 readLength 字节。
        /// 16 位寄存器地址高字节在前。
        /// </summary>
        public byte I2cMasterWriteRead(byte addr7, byte[] regAddr, byte readLength,
            out byte[] data)
        {
            data = null;
            if (regAddr == null || regAddr.Length == 0 || regAddr.Length > 2 ||
                readLength == 0 || readLength > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] payload = new byte[3 + regAddr.Length];
            payload[0] = addr7;
            payload[1] = (byte)regAddr.Length;
            payload[2] = readLength;
            Array.Copy(regAddr, 0, payload, 3, regAddr.Length);
            byte[] resp = SendCommand(MfbProtocol.CmdI2cMasterWriteRead, payload, 600);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 1 + readLength)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            data = new byte[readLength];
            Array.Copy(resp, 1, data, 0, readLength);
            return status;
        }

        /// <summary>
        /// 设置从机应答数据（TX 缓冲）。
        /// </summary>
        public byte I2cSlaveSetTx(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSlaveSetTx, data, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 清空从机最近一次接收缓存。
        /// </summary>
        public byte I2cSlaveClearRx()
        {
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSlaveClearRx, new byte[0], 300);
            return GetStatus(resp);
        }

        /// <summary>
        /// 主动读取从机最近一次接收到的数据。
        /// </summary>
        public byte I2cGetRx(out byte[] data)
        {
            data = null;
            byte[] resp = SendCommand(MfbProtocol.CmdI2cGetRx, new byte[0], 300);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 2)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            int length = resp[1];
            if (resp.Length < 2 + length)
            {
                return MfbProtocol.StatusCommError;
            }
            data = new byte[length];
            if (length > 0)
            {
                Array.Copy(resp, 2, data, 0, length);
            }
            return status;
        }

        /// <summary>
        /// UART 模式发送数据（固件转发到 USART1）。
        /// </summary>
        public byte UartSend(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] resp = SendCommand(MfbProtocol.CmdUartTx, data, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 读取 SPI 状态。
        /// </summary>
        public byte SpiGetState(out SpiState state)
        {
            state = null;
            byte[] resp = SendCommand(MfbProtocol.CmdSpiGetState, new byte[0], 300);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 7)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            state = new SpiState();
            state.Role = resp[1];
            state.Mode = resp[2];
            state.PrescCode = resp[3];
            state.FirstBit = resp[4];
            state.Armed = resp[5];
            state.LastError = resp[6];
            state.SlaveMode = (resp.Length >= 8) ? resp[7] : MfbProtocol.SpiSlaveModeRaw;
            return status;
        }

        /// <summary>
        /// 切换 SPI 主 / 从角色。
        /// </summary>
        public byte SpiSetRole(byte role)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSetRole, new byte[] { role }, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 设置 SPI 模式（0-3）、预分频编码（0-7）和位序（0=MSB, 1=LSB）。
        /// </summary>
        public byte SpiSetConfig(byte mode, byte prescCode, byte firstBit)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSetConfig,
                new byte[] { mode, prescCode, firstBit }, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 主机全双工传输：发送 tx（1~64 字节），返回同时收到的 rx（等长）。
        /// </summary>
        public byte SpiMasterXfer(byte[] tx, out byte[] rx)
        {
            rx = null;
            if (tx == null || tx.Length == 0 || tx.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] resp = SendCommand(MfbProtocol.CmdSpiMasterXfer, tx, 600);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 1 + tx.Length)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            rx = new byte[tx.Length];
            Array.Copy(resp, 1, rx, 0, tx.Length);
            return status;
        }

        /// <summary>
        /// 设置 SPI 从机应答数据（TX 缓冲，1~64 字节）。
        /// </summary>
        public byte SpiSlaveSetTx(byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSlaveSetTx, data, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 清空 SPI 从机最近一次接收缓存。
        /// </summary>
        public byte SpiSlaveClearRx()
        {
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSlaveClearRx, new byte[0], 300);
            return GetStatus(resp);
        }

        /// <summary>
        /// 主动读取 SPI 从机最近一次接收到的数据。
        /// </summary>
        public byte SpiGetRx(out byte[] data)
        {
            data = null;
            byte[] resp = SendCommand(MfbProtocol.CmdSpiGetRx, new byte[0], 300);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 2)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            int length = resp[1];
            if (resp.Length < 2 + length)
            {
                return MfbProtocol.StatusCommError;
            }
            data = new byte[length];
            if (length > 0)
            {
                Array.Copy(resp, 2, data, 0, length);
            }
            return status;
        }

        /// <summary>
        /// 写 I2C 从机寄存器文件（offset 0..63，最多写到 63）。
        /// </summary>
        public byte I2cSlaveSetMem(byte offset, byte[] data)
        {
            if (data == null || data.Length == 0 || offset >= 64 ||
                offset + data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] payload = new byte[1 + data.Length];
            payload[0] = offset;
            Array.Copy(data, 0, payload, 1, data.Length);
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSlaveSetMem, payload, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 读取 I2C 从机 64 字节寄存器文件。
        /// </summary>
        public byte I2cSlaveGetMem(out byte[] data)
        {
            data = null;
            byte[] resp = SendCommand(MfbProtocol.CmdI2cSlaveGetMem, new byte[0], 400);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 65)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            data = new byte[64];
            Array.Copy(resp, 1, data, 0, 64);
            return status;
        }

        /// <summary>
        /// 设置 SPI 从机应答模式（原始缓冲 / 寄存器模式）。
        /// </summary>
        public byte SpiSlaveSetMode(byte mode)
        {
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSlaveSetMode, new byte[] { mode }, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 写 SPI 从机寄存器文件（offset 0..63）。
        /// </summary>
        public byte SpiSlaveSetMem(byte offset, byte[] data)
        {
            if (data == null || data.Length == 0 || offset >= 64 ||
                offset + data.Length > 64)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] payload = new byte[1 + data.Length];
            payload[0] = offset;
            Array.Copy(data, 0, payload, 1, data.Length);
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSlaveSetMem, payload, 400);
            return GetStatus(resp);
        }

        /// <summary>
        /// 读取 SPI 从机 64 字节寄存器文件。
        /// </summary>
        public byte SpiSlaveGetMem(out byte[] data)
        {
            data = null;
            byte[] resp = SendCommand(MfbProtocol.CmdSpiSlaveGetMem, new byte[0], 400);
            byte status = GetStatus(resp);
            if (status != MfbProtocol.StatusOk || resp.Length < 65)
            {
                return status == MfbProtocol.StatusOk ? MfbProtocol.StatusCommError : status;
            }
            data = new byte[64];
            Array.Copy(resp, 1, data, 0, 64);
            return status;
        }

        private byte[] SendCommand(byte cmd, byte[] payload, int timeoutMs)
        {
            byte[] resp;
            if (!SendRequest(cmd, payload, out resp, timeoutMs))
            {
                return null;
            }
            return resp;
        }

        private bool SendRequest(byte cmd, byte[] payload, out byte[] resp, int timeoutMs)
        {
            resp = null;
            lock (_requestLock)
            {
                if (!_uart.IsOpen)
                {
                    return false;
                }

                byte seq;
                lock (_sync)
                {
                    _seq++;
                    seq = _seq;
                    _waiting = true;
                    _waitCmd = cmd;
                    _waitSeq = seq;
                    _waitPayload = null;
                    _waitOk = false;
                    _responseEvent.Reset();
                }

                byte[] frame = MfbProtocol.BuildFrame(cmd, seq, payload);
                if (!_uart.Send(frame))
                {
                    lock (_sync)
                    {
                        _waiting = false;
                    }
                    return false;
                }

                bool signaled = _responseEvent.WaitOne(timeoutMs);
                lock (_sync)
                {
                    _waiting = false;
                    if (signaled && _waitOk)
                    {
                        resp = _waitPayload;
                        return true;
                    }
                }
                return false;
            }
        }

        private static byte GetStatus(byte[] resp)
        {
            if (resp == null)
            {
                return MfbProtocol.StatusCommTimeout;
            }
            if (resp.Length == 0)
            {
                return MfbProtocol.StatusCommError;
            }
            return resp[0];
        }

        private void UpdateInfoI2c(byte? role, byte? speedCode, byte? ownAddr)
        {
            MfbInfo info = null;
            lock (_sync)
            {
                if (_info != null)
                {
                    if (role.HasValue)
                    {
                        _info.I2cRole = role.Value;
                    }
                    if (speedCode.HasValue)
                    {
                        _info.I2cSpeedCode = speedCode.Value;
                    }
                    if (ownAddr.HasValue)
                    {
                        _info.I2cOwnAddr7 = ownAddr.Value;
                    }
                    info = _info;
                }
            }
            if (info != null)
            {
                RaiseInfoChanged(info);
            }
        }

        private void OnTransportStatusChanged(string status)
        {
            if (!_uart.IsOpen)
            {
                ResetProtocol();
            }
        }

        private void OnTransportError(string message)
        {
            ResetProtocol();
        }

        private void OnTransportData(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return;
            }

            List<MfbFrame> frames = new List<MfbFrame>();
            lock (_sync)
            {
                _rxBuffer.AddRange(data);
                ParseFrames(frames);
            }

            for (int index = 0; index < frames.Count; index++)
            {
                MfbFrame frame = frames[index];

                if (frame.Cmd == MfbProtocol.CmdUartRx)
                {
                    Action<byte[]> uartHandler = UartDataReceived;
                    if (uartHandler != null)
                    {
                        uartHandler(frame.Payload);
                    }
                    continue;
                }
                if (frame.Cmd == MfbProtocol.CmdI2cEvent)
                {
                    I2cEvent i2cEvent = ParseI2cEvent(frame.Payload);
                    if (i2cEvent != null)
                    {
                        Action<I2cEvent> i2cHandler = I2cEventReceived;
                        if (i2cHandler != null)
                        {
                            i2cHandler(i2cEvent);
                        }
                    }
                    continue;
                }
                if (frame.Cmd == MfbProtocol.CmdSpiEvent)
                {
                    SpiEvent spiEvent = ParseSpiEvent(frame.Payload);
                    if (spiEvent != null)
                    {
                        Action<SpiEvent> spiHandler = SpiEventReceived;
                        if (spiHandler != null)
                        {
                            spiHandler(spiEvent);
                        }
                    }
                    continue;
                }

                bool matched = false;
                lock (_sync)
                {
                    if (_waiting && frame.Cmd == _waitCmd && frame.Seq == _waitSeq)
                    {
                        _waitPayload = frame.Payload;
                        _waitOk = true;
                        matched = true;
                    }
                }
                if (matched)
                {
                    _responseEvent.Set();
                }
            }
        }

        private void ParseFrames(List<MfbFrame> frames)
        {
            while (true)
            {
                int count = _rxBuffer.Count;
                if (count < 2)
                {
                    break;
                }

                int sof = -1;
                for (int index = 0; index < count - 1; index++)
                {
                    if (_rxBuffer[index] == MfbProtocol.Sof1 &&
                        _rxBuffer[index + 1] == MfbProtocol.Sof2)
                    {
                        sof = index;
                        break;
                    }
                }
                if (sof < 0)
                {
                    if (_rxBuffer[count - 1] == MfbProtocol.Sof1)
                    {
                        byte last = _rxBuffer[count - 1];
                        _rxBuffer.Clear();
                        _rxBuffer.Add(last);
                    }
                    else
                    {
                        _rxBuffer.Clear();
                    }
                    break;
                }
                if (sof > 0)
                {
                    _rxBuffer.RemoveRange(0, sof);
                }
                if (_rxBuffer.Count < 5)
                {
                    break;
                }

                int length = _rxBuffer[4];
                if (length > MfbProtocol.MaxPayload)
                {
                    _rxBuffer.RemoveAt(0);
                    continue;
                }
                int total = 7 + length;
                if (_rxBuffer.Count < total)
                {
                    break;
                }

                byte[] raw = _rxBuffer.GetRange(0, total).ToArray();
                ushort crcCalc = MfbProtocol.Crc16(raw, 2, 3 + length);
                ushort crcRx = (ushort)(raw[5 + length] | (raw[6 + length] << 8));
                if (crcCalc != crcRx)
                {
                    _rxBuffer.RemoveAt(0);
                    continue;
                }

                MfbFrame frame = new MfbFrame();
                frame.Cmd = raw[2];
                frame.Seq = raw[3];
                frame.Payload = new byte[length];
                if (length > 0)
                {
                    Array.Copy(raw, 5, frame.Payload, 0, length);
                }
                frames.Add(frame);
                _rxBuffer.RemoveRange(0, total);
            }
        }

        private static I2cEvent ParseI2cEvent(byte[] payload)
        {
            if (payload == null || payload.Length < 3)
            {
                return null;
            }
            int length = payload[2];
            if (length > payload.Length - 3)
            {
                length = payload.Length - 3;
            }
            I2cEvent i2cEvent = new I2cEvent();
            i2cEvent.EventType = payload[0];
            i2cEvent.Address = payload[1];
            i2cEvent.Data = new byte[length];
            if (length > 0)
            {
                Array.Copy(payload, 3, i2cEvent.Data, 0, length);
            }
            return i2cEvent;
        }

        private static SpiEvent ParseSpiEvent(byte[] payload)
        {
            if (payload == null || payload.Length < 2)
            {
                return null;
            }
            int length = payload[1];
            if (length > payload.Length - 2)
            {
                length = payload.Length - 2;
            }
            SpiEvent spiEvent = new SpiEvent();
            spiEvent.EventType = payload[0];
            spiEvent.Data = new byte[length];
            if (length > 0)
            {
                Array.Copy(payload, 2, spiEvent.Data, 0, length);
            }
            return spiEvent;
        }

        private void RaiseInfoChanged(MfbInfo info)
        {
            Action<MfbInfo> handler = InfoChanged;
            if (handler != null)
            {
                handler(info);
            }
        }
    }
}
