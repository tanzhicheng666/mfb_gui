using System.Drawing;

namespace Mfb.Gui.Common
{
    /// <summary>
    /// 暗色工业风配色与字体常量（与 BMS 上位机风格一致）。
    /// 所有界面颜色从这里取，不要在页面里写死色值。
    /// </summary>
    public static class Theme
    {
        // ---- 背景 / 面板 ----
        public static readonly Color Background = Color.FromArgb(0x1A, 0x1D, 0x23);
        public static readonly Color Panel = Color.FromArgb(0x21, 0x25, 0x2B);
        public static readonly Color PanelAlt = Color.FromArgb(0x25, 0x2A, 0x32);
        public static readonly Color Input = Color.FromArgb(0x15, 0x18, 0x1D);
        public static readonly Color TitleBar = Color.FromArgb(0x16, 0x18, 0x1D);
        public static readonly Color Toolbar = Color.FromArgb(0x1C, 0x1F, 0x25);
        public static readonly Color Sidebar = Color.FromArgb(0x1B, 0x1E, 0x24);
        public static readonly Color StatusBar = Color.FromArgb(0x15, 0x18, 0x1D);

        // ---- 边框 ----
        public static readonly Color Border = Color.FromArgb(0x2C, 0x31, 0x3A);
        public static readonly Color BorderLight = Color.FromArgb(0x35, 0x3B, 0x46);

        // ---- 文字 ----
        public static readonly Color Text = Color.FromArgb(0xD4, 0xD4, 0xD4);
        public static readonly Color TextBright = Color.FromArgb(0xE9, 0xEC, 0xF1);
        public static readonly Color TextDim = Color.FromArgb(0x8D, 0x93, 0x9C);
        public static readonly Color TextMuted = Color.FromArgb(0x6A, 0x6D, 0x73);

        // ---- 调试面板（较亮的蓝灰表面，避免整页过暗）----
        public static readonly Color Surface = Color.FromArgb(0x29, 0x30, 0x3B);
        public static readonly Color SurfaceAlt = Color.FromArgb(0x34, 0x3D, 0x4A);
        public static readonly Color SurfaceBorder = Color.FromArgb(0x47, 0x52, 0x62);
        public static readonly Color SurfaceText = Color.FromArgb(0xEC, 0xF1, 0xF8);
        public static readonly Color SurfaceTextDim = Color.FromArgb(0xB8, 0xC2, 0xD0);

        // ---- 状态色 ----
        public static readonly Color Accent = Color.FromArgb(0x39, 0x98, 0xE0);
        public static readonly Color AccentHover = Color.FromArgb(0x4A, 0xA6, 0xEA);
        public static readonly Color AccentPressed = Color.FromArgb(0x2C, 0x84, 0xC7);
        public static readonly Color Green = Color.FromArgb(0x3C, 0xB3, 0x71);
        public static readonly Color Yellow = Color.FromArgb(0xE5, 0xA8, 0x3C);
        public static readonly Color Red = Color.FromArgb(0xE0, 0x55, 0x65);
        public static readonly Color Bar = Color.FromArgb(0x2A, 0x2E, 0x36);

        // ---- 字体 ----
        public static readonly Font BaseFont = new Font("Microsoft YaHei UI", 9F);
        public static readonly Font BaseFontBold = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
        public static readonly Font TitleFont = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold);
        public static readonly Font SmallFont = new Font("Microsoft YaHei UI", 8.25F);
        public static readonly Font SmallFontBold = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Bold);
        public static readonly Font StatFont = new Font("Segoe UI", 15F, FontStyle.Bold);
        public static readonly Font MonoFont = new Font("Consolas", 9F);
        public static readonly Font MonoSmallFont = new Font("Consolas", 8.25F);
    }
}
