using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Management;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// 串口服务：扫描 / 打开 / 关闭 / 收发，纯逻辑，零 UI 依赖。
    /// </summary>
    public class UartService
    {
        private SerialPort _serialPort;

        /// <summary>
        /// 串口是否已打开。
        /// </summary>
        public bool IsOpen
        {
            get { return _serialPort != null && _serialPort.IsOpen; }
        }

        /// <summary>
        /// 当前打开的串口名，未打开时为空字符串。
        /// </summary>
        public string PortName
        {
            get
            {
                if (_serialPort == null)
                {
                    return string.Empty;
                }
                return _serialPort.PortName;
            }
        }

        /// <summary>
        /// 收到数据时触发（在 UI 线程之外调用，订阅者需自行封送）。
        /// </summary>
        public event Action<byte[]> DataReceived;

        /// <summary>
        /// 连接状态变化时触发。
        /// </summary>
        public event Action<string> StatusChanged;

        /// <summary>
        /// 串口异常断开或读写失败时触发。
        /// </summary>
        public event Action<string> ErrorOccurred;

        /// <summary>
        /// 枚举当前可用串口名称。
        /// </summary>
        public string[] GetPortNames()
        {
            string[] names = SerialPort.GetPortNames();
            Array.Sort(names, ComparePortName);
            return names;
        }

        /// <summary>
        /// 枚举串口并附带设备信息：优先返回本项目多功能板，其余按 COM 编号排序。
        /// WMI 不可用时自动退回 SerialPort.GetPortNames()。
        /// </summary>
        public PortInfo[] GetPorts()
        {
            List<PortInfo> ports = new List<PortInfo>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, DeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'"))
                {
                    foreach (ManagementBaseObject item in searcher.Get())
                    {
                        string name = item["Name"] as string;
                        string deviceId = item["DeviceID"] as string;
                        string portName = ExtractComPort(name);
                        if (portName.Length == 0)
                        {
                            continue;
                        }
                        ports.Add(new PortInfo(portName, StripPortSuffix(name), deviceId));
                    }
                }
            }
            catch
            {
                /* WMI 不可用时忽略，后面用基础枚举补全 */
            }

            string[] simpleNames = SerialPort.GetPortNames();
            foreach (string portName in simpleNames)
            {
                bool exists = false;
                foreach (PortInfo info in ports)
                {
                    if (string.Equals(info.PortName, portName, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    ports.Add(new PortInfo(portName, string.Empty, string.Empty));
                }
            }

            ports.Sort(ComparePortInfo);
            return ports.ToArray();
        }

        private static int ComparePortInfo(PortInfo left, PortInfo right)
        {
            if (left.IsMfbBoard != right.IsMfbBoard)
            {
                return left.IsMfbBoard ? -1 : 1;
            }
            return ComparePortName(left.PortName, right.PortName);
        }

        private static string ExtractComPort(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName))
            {
                return string.Empty;
            }
            int start = deviceName.IndexOf("(COM", StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return string.Empty;
            }
            int end = deviceName.IndexOf(')', start + 1);
            if (end < 0)
            {
                return string.Empty;
            }
            return deviceName.Substring(start + 1, end - start - 1);
        }

        private static string StripPortSuffix(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName))
            {
                return string.Empty;
            }
            int index = deviceName.IndexOf("(COM", StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                return deviceName.Substring(0, index).Trim();
            }
            return deviceName;
        }

        /// <summary>
        /// 按 COM 编号排序，避免 COM10 排在 COM2 前面。
        /// </summary>
        private static int ComparePortName(string left, string right)
        {
            int leftNumber = ExtractPortNumber(left);
            int rightNumber = ExtractPortNumber(right);
            if (leftNumber >= 0 && rightNumber >= 0)
            {
                return leftNumber.CompareTo(rightNumber);
            }
            return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        }

        private static int ExtractPortNumber(string portName)
        {
            if (string.IsNullOrEmpty(portName) || portName.Length <= 3)
            {
                return -1;
            }
            int number;
            if (int.TryParse(portName.Substring(3), out number))
            {
                return number;
            }
            return -1;
        }

        /// <summary>
        /// 打开串口。失败时抛出异常，由调用方负责提示。
        /// </summary>
        public void Open(string portName, int baudRate, int dataBits, Parity parity, StopBits stopBits)
        {
            if (IsOpen)
            {
                Close();
            }

            SerialPort port = new SerialPort(portName, baudRate, parity, dataBits, stopBits);
            port.WriteTimeout = 500;
            port.ReadTimeout = 500;
            port.DataReceived += OnDataReceived;
            try
            {
                port.Open();
            }
            catch
            {
                port.DataReceived -= OnDataReceived;
                port.Dispose();
                throw;
            }

            _serialPort = port;
            if (StatusChanged != null)
            {
                StatusChanged(string.Format("已连接 {0} @ {1}", portName, baudRate));
            }
        }

        /// <summary>
        /// 运行中应用新的串口参数：关闭并按新参数重新打开当前端口，
        /// 让 Windows 重新下发 CDC SET_LINE_CODING。
        /// 失败时抛出异常，由调用方提示。
        /// </summary>
        public void ApplySettings(int baudRate, int dataBits, Parity parity, StopBits stopBits)
        {
            if (!IsOpen)
            {
                return;
            }
            string portName = PortName;
            Close();
            Open(portName, baudRate, dataBits, parity, stopBits);
        }

        /// <summary>
        /// 关闭串口。
        /// </summary>
        public void Close()
        {
            SerialPort port = _serialPort;
            if (port == null)
            {
                return;
            }

            _serialPort = null;
            try
            {
                port.DataReceived -= OnDataReceived;
            }
            catch
            {
            }

            try
            {
                if (port.IsOpen)
                {
                    port.Close();
                }
            }
            catch
            {
            }

            try
            {
                port.Dispose();
            }
            catch
            {
            }

            if (StatusChanged != null)
            {
                StatusChanged("已断开");
            }
        }

        /// <summary>
        /// 发送字节数组。成功返回 true，写失败时自动关闭串口并通知上层。
        /// </summary>
        public bool Send(byte[] data)
        {
            if (!IsOpen || data == null || data.Length == 0)
            {
                return false;
            }

            try
            {
                _serialPort.Write(data, 0, data.Length);
                return true;
            }
            catch (Exception ex)
            {
                string message = string.Format("串口写入失败: {0}", ex.Message);
                Close();
                if (ErrorOccurred != null)
                {
                    ErrorOccurred(message);
                }
                return false;
            }
        }

        private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            SerialPort port = _serialPort;
            if (port == null)
            {
                return;
            }

            try
            {
                int bytesToRead = port.BytesToRead;
                if (bytesToRead <= 0)
                {
                    return;
                }

                byte[] buffer = new byte[bytesToRead];
                int bytesRead = port.Read(buffer, 0, bytesToRead);
                if (bytesRead > 0)
                {
                    if (bytesRead != buffer.Length)
                    {
                        byte[] trimmed = new byte[bytesRead];
                        Array.Copy(buffer, trimmed, bytesRead);
                        buffer = trimmed;
                    }
                    if (DataReceived != null)
                    {
                        DataReceived(buffer);
                    }
                }
            }
            catch (Exception ex)
            {
                /* 读取失败 = 串口丢失，自动清理 */
                string message = string.Format("串口读取失败: {0}", ex.Message);
                Close();
                if (ErrorOccurred != null)
                {
                    ErrorOccurred(message);
                }
            }
        }
    }
}
