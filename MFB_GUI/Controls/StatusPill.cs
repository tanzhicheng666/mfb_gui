using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 胶囊状态标签：可选状态圆点 + 文字 + 描边底色。
    /// </summary>
    public class StatusPill : Control
    {
        private string _pillText = string.Empty;
        private Color _pillTextColor = Theme.TextDim;
        private Color _dotColor = Theme.TextMuted;
        private Color _fillColor = Theme.PanelAlt;
        private Color _borderColor = Theme.Border;
        private bool _showDot = true;

        /// <summary>
        /// 标签文字。
        /// </summary>
        public string PillText
        {
            get { return _pillText; }
            set
            {
                _pillText = value ?? string.Empty;
                UpdateWidth();
                Invalidate();
            }
        }

        /// <summary>
        /// 是否绘制左侧状态圆点。
        /// </summary>
        public bool ShowDot
        {
            get { return _showDot; }
            set
            {
                _showDot = value;
                UpdateWidth();
                Invalidate();
            }
        }

        public StatusPill()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = Theme.SmallFont;
            Height = 24;
            Width = 90;
        }

        /// <summary>
        /// 一次性设置标签的文字、文字色、圆点色、底色与边框色。
        /// </summary>
        public void SetPill(string text, Color textColor, Color dotColor,
            Color fillColor, Color borderColor)
        {
            _pillText = text ?? string.Empty;
            _pillTextColor = textColor;
            _dotColor = dotColor;
            _fillColor = fillColor;
            _borderColor = borderColor;
            UpdateWidth();
            Invalidate();
        }

        private void UpdateWidth()
        {
            Size textSize = TextRenderer.MeasureText(_pillText, Font);
            int dotWidth = _showDot ? 12 : 0;
            Width = 20 + dotWidth + textSize.Width;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
            float radius = Height / 2F;

            using (GraphicsPath path = UiUtils.CreateRoundedRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(_fillColor))
            using (Pen pen = new Pen(_borderColor))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }

            int textLeft = 10;
            if (_showDot)
            {
                using (SolidBrush dotBrush = new SolidBrush(_dotColor))
                {
                    e.Graphics.FillEllipse(dotBrush, 10F, (Height - 7F) / 2F, 7F, 7F);
                }
                textLeft = 22;
            }

            Rectangle textRect = new Rectangle(textLeft, 0, Width - textLeft - 8, Height);
            TextRenderer.DrawText(e.Graphics, _pillText, Font, textRect, _pillTextColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
