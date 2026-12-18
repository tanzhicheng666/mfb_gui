using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 按钮样式。
    /// </summary>
    public enum FlatButtonStyle
    {
        Default = 0,
        Primary,
        Ghost
    }

    /// <summary>
    /// 暗色扁平圆角按钮，支持悬停/按下/禁用状态。
    /// </summary>
    public class FlatButton : Control
    {
        private FlatButtonStyle _buttonStyle = FlatButtonStyle.Default;
        private int _cornerRadius = 5;
        private bool _hover;
        private bool _pressed;

        /// <summary>
        /// 按钮样式：默认 / 主操作 / 透明描边。
        /// </summary>
        public FlatButtonStyle ButtonStyle
        {
            get { return _buttonStyle; }
            set
            {
                _buttonStyle = value;
                Invalidate();
            }
        }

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

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Font = Theme.BaseFont;
            Cursor = Cursors.Hand;
            Height = 30;
            Width = 72;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = UiUtils.GetScale(this);

            Color fillColor;
            Color borderColor;
            Color textColor;
            ResolveColors(out fillColor, out borderColor, out textColor);

            RectangleF rect = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
            using (GraphicsPath path = UiUtils.CreateRoundedRect(rect, _cornerRadius * scale))
            using (SolidBrush brush = new SolidBrush(fillColor))
            using (Pen pen = new Pen(borderColor, scale))
            {
                if (fillColor != Color.Transparent)
                {
                    e.Graphics.FillPath(brush, path);
                }
                e.Graphics.DrawPath(pen, path);
            }

            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.EndEllipsis);
        }

        private void ResolveColors(out Color fillColor, out Color borderColor, out Color textColor)
        {
            if (!Enabled)
            {
                fillColor = Theme.PanelAlt;
                borderColor = Theme.Border;
                textColor = Theme.TextMuted;
                return;
            }

            switch (_buttonStyle)
            {
                case FlatButtonStyle.Primary:
                    fillColor = _pressed ? Theme.AccentPressed
                        : (_hover ? Theme.AccentHover : Theme.Accent);
                    borderColor = fillColor;
                    textColor = Color.White;
                    break;

                case FlatButtonStyle.Ghost:
                    fillColor = _pressed ? Theme.Bar
                        : (_hover ? Theme.PanelAlt : Color.Transparent);
                    borderColor = Theme.BorderLight;
                    textColor = Theme.Text;
                    break;

                default:
                    fillColor = _pressed ? Theme.Panel
                        : (_hover ? Theme.Bar : Theme.PanelAlt);
                    borderColor = Theme.BorderLight;
                    textColor = Theme.Text;
                    break;
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            _pressed = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Invalidate();
        }
    }
}
