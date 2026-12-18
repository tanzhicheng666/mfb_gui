using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 暗色主题复选框：自绘方框与对勾，避免原生控件在深色背景下看不清状态。
    /// </summary>
    public class DarkCheckBox : Control
    {
        private bool _checked;

        /// <summary>
        /// 是否选中。
        /// </summary>
        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                }
            }
        }

        public DarkCheckBox()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Font = Theme.SmallFont;
            ForeColor = Theme.TextDim;
            Cursor = Cursors.Hand;
            Height = 20;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            UpdateWidth();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            UpdateWidth();
        }

        private void UpdateWidth()
        {
            Size textSize = TextRenderer.MeasureText(Text ?? string.Empty, Font);
            Width = 20 + textSize.Width;
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            const int BoxSize = 13;
            RectangleF boxRect = new RectangleF(1F, (Height - BoxSize) / 2F, BoxSize, BoxSize);

            if (_checked)
            {
                using (GraphicsPath path = UiUtils.CreateRoundedRect(boxRect, 3F))
                using (SolidBrush brush = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillPath(brush, path);
                }
                using (Pen checkPen = new Pen(Color.White, 1.8F))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    e.Graphics.DrawLines(checkPen, new PointF[]
                    {
                        new PointF(boxRect.Left + 3F, boxRect.Top + 6.5F),
                        new PointF(boxRect.Left + 5.6F, boxRect.Top + 9.2F),
                        new PointF(boxRect.Left + 10.2F, boxRect.Top + 3.8F)
                    });
                }
            }
            else
            {
                using (GraphicsPath path = UiUtils.CreateRoundedRect(boxRect, 3F))
                using (SolidBrush brush = new SolidBrush(Theme.Input))
                using (Pen pen = new Pen(Theme.BorderLight))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                }
            }

            Rectangle textRect = new Rectangle(20, 0, Width - 20, Height);
            TextRenderer.DrawText(e.Graphics, Text ?? string.Empty, Font, textRect, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
