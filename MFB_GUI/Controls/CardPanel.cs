using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 圆角卡片容器：暗色面板 + 细边框。
    /// </summary>
    public class CardPanel : Panel
    {
        private int _cornerRadius = 8;
        private Color _fillColor = Theme.Panel;
        private Color _borderColor = Theme.Border;

        /// <summary>
        /// 圆角半径，单位像素。
        /// </summary>
        public int CornerRadius
        {
            get { return _cornerRadius; }
            set
            {
                _cornerRadius = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 卡片填充色。
        /// </summary>
        public Color FillColor
        {
            get { return _fillColor; }
            set
            {
                _fillColor = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 卡片边框色。
        /// </summary>
        public Color BorderColor
        {
            get { return _borderColor; }
            set
            {
                _borderColor = value;
                Invalidate();
            }
        }

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = UiUtils.GetScale(this);
            RectangleF rect = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
            using (GraphicsPath path = UiUtils.CreateRoundedRect(rect, _cornerRadius * scale))
            using (SolidBrush brush = new SolidBrush(_fillColor))
            using (Pen pen = new Pen(_borderColor, scale))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
            base.OnPaint(e);
        }
    }
}
