using System;

namespace Mfb.Gui.Services
{
    /// <summary>
    /// 上位机软件版本号（唯一来源，界面各处统一引用）。
    /// 固件版本号由 SYS_GET_INFO 读取，见 MfbInfo.FirmwareVersion。
    /// </summary>
    public static class AppInfo
    {
        public const string GuiVersion = "0.2.7";

        public static string GuiVersionText
        {
            get { return "v" + GuiVersion; }
        }

        /// <summary>
        /// 固件版本显示文本（未探测到时返回 "--"）。
        /// </summary>
        public static string FirmwareVersionText(MfbInfo info)
        {
            if (info == null)
            {
                return "--";
            }
            return "v" + info.FirmwareVersion;
        }
    }
}
