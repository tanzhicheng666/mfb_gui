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
        private const float LogicalHeight = 20F;

        private bool _checked;

        /// <summary>
        /// 选中状态变化时触发。
        /// </summary>
        public event EventHandler CheckedChanged;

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
                    if (CheckedChanged != null)
                    {
                        CheckedChanged(this, EventArgs.Empty);
                    }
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

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified);
            UpdateWidth();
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

        private float GetLayoutScale()
        {
            if (Height <= 0)
            {
                return 1F;
            }
            return Height / LogicalHeight;
        }

        private void UpdateWidth()
        {
            float scale = GetLayoutScale();
            Size textSize = TextRenderer.MeasureText(Text ?? string.Empty, Font);
            Width = (int)Math.Ceiling(20F * scale) + textSize.Width;
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = GetLayoutScale();

            float boxSize = 13F * scale;
            RectangleF boxRect = new RectangleF(1F * scale, (Height - boxSize) / 2F, boxSize, boxSize);

            if (_checked)
            {
                using (GraphicsPath path = UiUtils.CreateRoundedRect(boxRect, 3F * scale))
                using (SolidBrush brush = new SolidBrush(Theme.Accent))
                {
                    e.Graphics.FillPath(brush, path);
                }
                using (Pen checkPen = new Pen(Color.White, 1.8F * scale))
                {
                    checkPen.StartCap = LineCap.Round;
                    checkPen.EndCap = LineCap.Round;
                    checkPen.LineJoin = LineJoin.Round;
                    e.Graphics.DrawLines(checkPen, new PointF[]
                    {
                        new PointF(boxRect.Left + 3F * scale, boxRect.Top + 6.5F * scale),
                        new PointF(boxRect.Left + 5.6F * scale, boxRect.Top + 9.2F * scale),
                        new PointF(boxRect.Left + 10.2F * scale, boxRect.Top + 3.8F * scale)
                    });
                }
            }
            else
            {
                using (GraphicsPath path = UiUtils.CreateRoundedRect(boxRect, 3F * scale))
                using (SolidBrush brush = new SolidBrush(Theme.Input))
                using (Pen pen = new Pen(Theme.BorderLight, scale))
                {
                    e.Graphics.FillPath(brush, path);
                    e.Graphics.DrawPath(pen, path);
                }
            }

            Rectangle textRect = new Rectangle((int)(20F * scale), 0,
                Width - (int)(20F * scale), Height);
            TextRenderer.DrawText(e.Graphics, Text ?? string.Empty, Font, textRect, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
