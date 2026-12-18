using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Mfb.Gui.Common
{
    /// <summary>
    /// 自定义控件共用的绘图工具。
    /// </summary>
    public static class UiUtils
    {
        /// <summary>
        /// 当前控件的 DPI 缩放比例（96 DPI 为 1.0）。
        /// </summary>
        public static float GetScale(Control control)
        {
            if (control == null)
            {
                return 1F;
            }
            int dpi = control.DeviceDpi;
            if (dpi <= 0)
            {
                return 1F;
            }
            return dpi / 96F;
        }

        /// <summary>
        /// 生成圆角矩形路径。radius 会被限制为不超过矩形短边的一半。
        /// </summary>
        public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            float maxRadius = System.Math.Min(rect.Width, rect.Height) / 2F;
            if (radius > maxRadius)
            {
                radius = maxRadius;
            }
            if (radius <= 0F)
            {
                GraphicsPath square = new GraphicsPath();
                square.AddRectangle(rect);
                return square;
            }

            float diameter = radius * 2F;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(rect.X, rect.Y, diameter, diameter, 180F, 90F);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270F, 90F);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0F, 90F);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90F, 90F);
            path.CloseFigure();
            return path;
        }

        /// <summary>
        /// 把带透明度的颜色叠到不透明底色上，得到实色（用于不支持真透明绘制的控件）。
        /// </summary>
        public static Color Blend(Color background, Color foreground, float alpha)
        {
            int red = (int)(background.R + (foreground.R - background.R) * alpha);
            int green = (int)(background.G + (foreground.G - background.G) * alpha);
            int blue = (int)(background.B + (foreground.B - background.B) * alpha);
            return Color.FromArgb(red, green, blue);
        }
    }
}
