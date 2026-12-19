using System;
using System.Threading;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// 常用器件的高层操作（器件模板）：全部通过 MfbClient 的通用主机接口
    /// 下发 I2C / SPI 事务，固件不需要知道具体器件。
    /// </summary>
    public static class DeviceTemplates
    {
        public const byte EepromDefaultAddr = 0x50;
        public const byte Bq76952DefaultAddr = 0x08;

        // ---- W25Q 命令码 ----
        public const byte W25qCmdWriteEnable = 0x06;
        public const byte W25qCmdReadStatus1 = 0x05;
        public const byte W25qCmdReadData = 0x03;
        public const byte W25qCmdPageProgram = 0x02;
        public const byte W25qCmdJdecId = 0x9F;
        public const byte W25qCmdSectorErase = 0x20;

        /// <summary>
        /// 把寄存器地址转成大端 1/2 字节数组。
        /// </summary>
        public static byte[] BuildRegAddr(int address, int addrWidth)
        {
            if (addrWidth >= 2)
            {
                return new byte[]
                {
                    (byte)((address >> 8) & 0xFF),
                    (byte)(address & 0xFF)
                };
            }
            return new byte[] { (byte)(address & 0xFF) };
        }

        // ================= AT24Cxx EEPROM（I2C） =================

        /// <summary>
        /// 随机读：写 1/2 字节地址（repeated START）后读 length 字节，
        /// 自动按单帧 64 字节分块。
        /// </summary>
        public static byte EepromRead(MfbClient mfb, byte addr7, int addrWidth,
            int address, int length, out byte[] data)
        {
            data = null;
            if (length <= 0 || length > 4096 || address < 0)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] result = new byte[length];
            int done = 0;
            while (done < length)
            {
                int chunk = Math.Min(64, length - done);
                byte[] regAddr = BuildRegAddr(address + done, addrWidth);
                byte[] block;
                byte status = mfb.I2cMasterWriteRead(addr7, regAddr, (byte)chunk, out block);
                if (status != MfbProtocol.StatusOk || block == null)
                {
                    return status == MfbProtocol.StatusOk ?
                        MfbProtocol.StatusCommError : status;
                }
                Array.Copy(block, 0, result, done, chunk);
                done += chunk;
            }
            data = result;
            return MfbProtocol.StatusOk;
        }

        /// <summary>
        /// 页写：按页边界和单帧上限自动分包，每页后等待 6 ms 写周期。
        /// </summary>
        public static byte EepromWrite(MfbClient mfb, byte addr7, int addrWidth,
            int pageSize, int address, byte[] data, out int pages)
        {
            pages = 0;
            if (data == null || data.Length == 0 || address < 0 ||
                pageSize <= 0 || pageSize > 1024)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            int done = 0;
            while (done < data.Length)
            {
                int current = address + done;
                int pageRemain = pageSize - (current % pageSize);
                int maxData = 64 - addrWidth;
                int chunk = Math.Min(pageRemain, data.Length - done);
                chunk = Math.Min(chunk, maxData);

                byte[] payload = new byte[addrWidth + chunk];
                byte[] regAddr = BuildRegAddr(current, addrWidth);
                Array.Copy(regAddr, 0, payload, 0, addrWidth);
                Array.Copy(data, done, payload, addrWidth, chunk);

                byte status = mfb.I2cMasterWrite(addr7, payload);
                if (status != MfbProtocol.StatusOk)
                {
                    return status;
                }
                pages++;
                done += chunk;
                Thread.Sleep(6);
            }
            return MfbProtocol.StatusOk;
        }

        // ================= BQ76952 AFE（I2C） =================

        /// <summary>
        /// 读 AFE 寄存器（1 字节寄存器地址，repeated START）。地址与寄存器
        /// 含义以芯片手册为准；默认地址 0x08 需按实际配置确认。
        /// </summary>
        public static byte BqReadRegister(MfbClient mfb, byte addr7, byte reg,
            int length, out byte[] data)
        {
            data = null;
            if (length <= 0 || length > 32)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            return mfb.I2cMasterWriteRead(addr7, new byte[] { reg },
                (byte)length, out data);
        }

        /// <summary>
        /// 写 AFE 寄存器：寄存器地址 + 数据字节。调用方必须先做写保护确认。
        /// </summary>
        public static byte BqWriteRegister(MfbClient mfb, byte addr7, byte reg,
            byte[] data)
        {
            if (data == null || data.Length == 0 || data.Length > 63)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] payload = new byte[1 + data.Length];
            payload[0] = reg;
            Array.Copy(data, 0, payload, 1, data.Length);
            return mfb.I2cMasterWrite(addr7, payload);
        }

        // ================= W25Qxx SPI NOR Flash =================

        public static byte W25qReadJedecId(MfbClient mfb, out byte[] id)
        {
            id = null;
            byte[] rx;
            byte status = mfb.SpiMasterXfer(
                new byte[] { W25qCmdJdecId, 0x00, 0x00, 0x00 }, out rx);
            if (status != MfbProtocol.StatusOk || rx == null || rx.Length < 4)
            {
                return status == MfbProtocol.StatusOk ?
                    MfbProtocol.StatusCommError : status;
            }
            id = new byte[] { rx[1], rx[2], rx[3] };
            return MfbProtocol.StatusOk;
        }

        public static byte W25qReadStatus(MfbClient mfb, out byte statusReg)
        {
            statusReg = 0;
            byte[] rx;
            byte status = mfb.SpiMasterXfer(
                new byte[] { W25qCmdReadStatus1, 0x00 }, out rx);
            if (status != MfbProtocol.StatusOk || rx == null || rx.Length < 2)
            {
                return status == MfbProtocol.StatusOk ?
                    MfbProtocol.StatusCommError : status;
            }
            statusReg = rx[1];
            return MfbProtocol.StatusOk;
        }

        /// <summary>
        /// 读数据（0x03，无 dummy）。每帧最多 4 + 60 字节，自动分块续读。
        /// </summary>
        public static byte W25qReadData(MfbClient mfb, uint address, int length,
            out byte[] data)
        {
            data = null;
            if (length <= 0 || length > 65536)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            byte[] result = new byte[length];
            int done = 0;
            while (done < length)
            {
                int chunk = Math.Min(60, length - done);
                byte[] tx = new byte[4 + chunk];
                uint addr = address + (uint)done;
                tx[0] = W25qCmdReadData;
                tx[1] = (byte)((addr >> 16) & 0xFF);
                tx[2] = (byte)((addr >> 8) & 0xFF);
                tx[3] = (byte)(addr & 0xFF);
                for (int index = 4; index < tx.Length; index++)
                {
                    tx[index] = 0xFF;
                }
                byte[] rx;
                byte status = mfb.SpiMasterXfer(tx, out rx);
                if (status != MfbProtocol.StatusOk || rx == null || rx.Length < tx.Length)
                {
                    return status == MfbProtocol.StatusOk ?
                        MfbProtocol.StatusCommError : status;
                }
                Array.Copy(rx, 4, result, done, chunk);
                done += chunk;
            }
            data = result;
            return MfbProtocol.StatusOk;
        }

        /// <summary>
        /// 页编程：每 60 字节且不跨 256 字节页发一次 WREN + 0x02，轮询 BUSY。
        /// 调用方应先擦除目标扇区。
        /// </summary>
        public static byte W25qWriteData(MfbClient mfb, uint address, byte[] data,
            out int pages)
        {
            pages = 0;
            if (data == null || data.Length == 0)
            {
                return MfbProtocol.StatusInvalidParam;
            }
            int done = 0;
            while (done < data.Length)
            {
                uint current = address + (uint)done;
                int pageRemain = 256 - (int)(current % 256);
                int chunk = Math.Min(60, Math.Min(pageRemain, data.Length - done));

                byte status = W25qWriteEnable(mfb);
                if (status != MfbProtocol.StatusOk)
                {
                    return status;
                }

                byte[] tx = new byte[4 + chunk];
                tx[0] = W25qCmdPageProgram;
                tx[1] = (byte)((current >> 16) & 0xFF);
                tx[2] = (byte)((current >> 8) & 0xFF);
                tx[3] = (byte)(current & 0xFF);
                Array.Copy(data, done, tx, 4, chunk);
                byte[] rx;
                status = mfb.SpiMasterXfer(tx, out rx);
                if (status != MfbProtocol.StatusOk)
                {
                    return status;
                }

                byte statusReg;
                status = W25qWaitReady(mfb, 100, out statusReg);
                if (status != MfbProtocol.StatusOk)
                {
                    return status;
                }
                pages++;
                done += chunk;
            }
            return MfbProtocol.StatusOk;
        }

        public static byte W25qSectorErase(MfbClient mfb, uint address,
            out byte statusReg)
        {
            statusReg = 0;
            byte status = W25qWriteEnable(mfb);
            if (status != MfbProtocol.StatusOk)
            {
                return status;
            }
            byte[] rx;
            status = mfb.SpiMasterXfer(
                new byte[]
                {
                    W25qCmdSectorErase,
                    (byte)((address >> 16) & 0xFF),
                    (byte)((address >> 8) & 0xFF),
                    (byte)(address & 0xFF)
                }, out rx);
            if (status != MfbProtocol.StatusOk)
            {
                return status;
            }
            return W25qWaitReady(mfb, 1000, out statusReg);
        }

        private static byte W25qWriteEnable(MfbClient mfb)
        {
            byte[] rx;
            return mfb.SpiMasterXfer(new byte[] { W25qCmdWriteEnable }, out rx);
        }

        private static byte W25qWaitReady(MfbClient mfb, int maxPollMs,
            out byte statusReg)
        {
            statusReg = 0;
            for (int attempt = 0; attempt < maxPollMs; attempt++)
            {
                byte status = W25qReadStatus(mfb, out statusReg);
                if (status != MfbProtocol.StatusOk)
                {
                    return status;
                }
                if ((statusReg & 0x01) == 0)
                {
                    return MfbProtocol.StatusOk;
                }
                Thread.Sleep(1);
            }
            return MfbProtocol.StatusTimeout;
        }
    }
}
