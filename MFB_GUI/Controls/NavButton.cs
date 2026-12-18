using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 左侧导航项对应的功能图标。
    /// </summary>
    public enum NavIcon
    {
        Overview = 0,
        Uart,
        I2c,
        Spi,
        Daplink,
        Bootloader,
        Logs,
        Settings
    }

    /// <summary>
    /// 左侧导航按钮：图标 + 文字 + 可选小标签，选中时左侧带高亮条。
    /// </summary>
    public class NavButton : Control
    {
        private const float LogicalHeight = 36F;

        private NavIcon _icon = NavIcon.Overview;
        private bool _active;
        private bool _hover;
        private string _badgeText = string.Empty;

        /// <summary>
        /// 导航项图标。
        /// </summary>
        public NavIcon Icon
        {
            get { return _icon; }
            set
            {
                _icon = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 是否为当前选中项。
        /// </summary>
        public bool Active
        {
            get { return _active; }
            set
            {
                _active = value;
                Invalidate();
            }
        }

        /// <summary>
        /// 右侧小标签文字，留空则不显示。
        /// </summary>
        public string BadgeText
        {
            get { return _badgeText; }
            set
            {
                _badgeText = value ?? string.Empty;
                Invalidate();
            }
        }

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint
                | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable, true);
            BackColor = Theme.Sidebar;
            Font = Theme.BaseFont;
            Cursor = Cursors.Hand;
            Height = 36;
            Width = 172;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Theme.Sidebar);

            float scale = Height > 0 ? Height / LogicalHeight : 1F;

            Color activeFill = UiUtils.Blend(Theme.Sidebar, Theme.Accent, 0.13F);
            if (_active)
            {
                RectangleF rect = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
                using (GraphicsPath path = UiUtils.CreateRoundedRect(rect, 6F * scale))
                using (SolidBrush brush = new SolidBrush(activeFill))
                {
                    graphics.FillPath(brush, path);
                }

                using (SolidBrush barBrush = new SolidBrush(Theme.Accent))
                {
                    graphics.FillRectangle(barBrush, 0F, 8F * scale, 3F * scale, Height - 16F * scale);
                }
            }
            else if (_hover)
            {
                RectangleF rect = new RectangleF(0F, 0F, Width - 1F, Height - 1F);
                using (GraphicsPath path = UiUtils.CreateRoundedRect(rect, 6F * scale))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(0x22, 0x26, 0x2E)))
                {
                    graphics.FillPath(brush, path);
                }
            }

            Color iconColor = _active ? Theme.Accent : Theme.TextDim;
            GraphicsState state = graphics.Save();
            try
            {
                graphics.TranslateTransform(10F * scale, (Height - 16F * scale) / 2F);
                graphics.ScaleTransform(scale, scale);
                DrawIcon(graphics, iconColor, new RectangleF(0F, 0F, 16F, 16F));
            }
            finally
            {
                graphics.Restore(state);
            }

            Color textColor = _active ? Theme.TextBright : Color.FromArgb(0xA8, 0xAE, 0xB6);
            int textLeft = (int)(34F * scale);
            int badgeReserve = 0;
            Rectangle badgeRect = Rectangle.Empty;

            if (!string.IsNullOrEmpty(_badgeText))
            {
                Size badgeTextSize = TextRenderer.MeasureText(_badgeText, Theme.SmallFont);
                int badgeHeight = (int)(16F * scale);
                int badgeWidth = badgeTextSize.Width + (int)(8F * scale);
                int badgeRight = (int)(8F * scale);
                badgeRect = new Rectangle(Width - badgeWidth - badgeRight,
                    (Height - badgeHeight) / 2, badgeWidth, badgeHeight);
                badgeReserve = badgeWidth + badgeRight;
            }

            int textWidth = Width - textLeft - badgeReserve - (int)(4F * scale);
            if (textWidth > 0)
            {
                Rectangle textRect = new Rectangle(textLeft, 0, textWidth, Height);
                TextRenderer.DrawText(graphics, Text, Font, textRect, textColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            if (badgeRect.Width > 0)
            {
                using (GraphicsPath path = UiUtils.CreateRoundedRect(badgeRect, badgeRect.Height / 2F))
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(0x28, 0x2D, 0x36)))
                {
                    graphics.FillPath(brush, path);
                }
                TextRenderer.DrawText(graphics, _badgeText, Theme.SmallFont, badgeRect,
                    Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawIcon(Graphics graphics, Color color, RectangleF area)
        {
            using (Pen pen = new Pen(color, 1.6F))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                float left = area.Left;
                float top = area.Top;
                float right = area.Right;
                float bottom = area.Bottom;
                float midX = area.Left + area.Width / 2F;
                float midY = area.Top + area.Height / 2F;

                switch (_icon)
                {
                    case NavIcon.Overview:
                        graphics.DrawRectangle(pen, left + 1F, top + 1F, 5.5F, 5.5F);
                        graphics.DrawRectangle(pen, left + 9.5F, top + 1F, 5.5F, 5.5F);
                        graphics.DrawRectangle(pen, left + 1F, top + 9.5F, 5.5F, 5.5F);
                        graphics.DrawRectangle(pen, left + 9.5F, top + 9.5F, 5.5F, 5.5F);
                        break;

                    case NavIcon.Uart:
                        graphics.DrawRectangle(pen, left + 1F, top + 2F, right - left - 2F, bottom - top - 4F);
                        graphics.DrawLines(pen, new PointF[]
                        {
                            new PointF(left + 4F, top + 6F),
                            new PointF(left + 7F, top + 8F),
                            new PointF(left + 4F, top + 10F)
                        });
                        graphics.DrawLine(pen, left + 9F, top + 10.5F, left + 13F, top + 10.5F);
                        break;

                    case NavIcon.I2c:
                        graphics.DrawRectangle(pen, left + 4F, top + 4F, right - left - 8F, bottom - top - 8F);
                        graphics.DrawLine(pen, left + 6F, top, left + 6F, top + 4F);
                        graphics.DrawLine(pen, right - 6F, top, right - 6F, top + 4F);
                        graphics.DrawLine(pen, left + 6F, bottom - 4F, left + 6F, bottom);
                        graphics.DrawLine(pen, right - 6F, bottom - 4F, right - 6F, bottom);
                        graphics.DrawLine(pen, left, top + 6F, left + 4F, top + 6F);
                        graphics.DrawLine(pen, left, bottom - 6F, left + 4F, bottom - 6F);
                        graphics.DrawLine(pen, right - 4F, top + 6F, right, top + 6F);
                        graphics.DrawLine(pen, right - 4F, bottom - 6F, right, bottom - 6F);
                        break;

                    case NavIcon.Spi:
                        graphics.DrawLines(pen, new PointF[]
                        {
                            new PointF(left, midY),
                            new PointF(left + 3F, midY),
                            new PointF(left + 5F, top + 2F),
                            new PointF(left + 9F, bottom - 2F),
                            new PointF(left + 11F, midY),
                            new PointF(right, midY)
                        });
                        break;

                    case NavIcon.Daplink:
                        graphics.DrawEllipse(pen, left + 2F, top + 2F, right - left - 4F, bottom - top - 4F);
                        graphics.DrawEllipse(pen, midX - 2F, midY - 2F, 4F, 4F);
                        graphics.DrawLine(pen, midX, top, midX, top + 3F);
                        graphics.DrawLine(pen, midX, bottom - 3F, midX, bottom);
                        graphics.DrawLine(pen, left, midY, left + 3F, midY);
                        graphics.DrawLine(pen, right - 3F, midY, right, midY);
                        break;

                    case NavIcon.Bootloader:
                        graphics.DrawLine(pen, midX, top + 1F, midX, bottom - 5F);
                        graphics.DrawLines(pen, new PointF[]
                        {
                            new PointF(midX - 3.5F, bottom - 8.5F),
                            new PointF(midX, bottom - 5F),
                            new PointF(midX + 3.5F, bottom - 8.5F)
                        });
                        graphics.DrawLines(pen, new PointF[]
                        {
                            new PointF(left + 2F, bottom - 3F),
                            new PointF(left + 2F, bottom),
                            new PointF(right - 2F, bottom),
                            new PointF(right - 2F, bottom - 3F)
                        });
                        break;

                    case NavIcon.Logs:
                        graphics.DrawLine(pen, left + 2F, top + 3F, right - 2F, top + 3F);
                        graphics.DrawLine(pen, left + 2F, top + 8F, right - 2F, top + 8F);
                        graphics.DrawLine(pen, left + 2F, top + 13F, right - 5F, top + 13F);
                        break;

                    case NavIcon.Settings:
                        graphics.DrawEllipse(pen, midX - 3F, midY - 3F, 6F, 6F);
                        graphics.DrawLine(pen, midX, top, midX, top + 4F);
                        graphics.DrawLine(pen, midX, bottom - 4F, midX, bottom);
                        graphics.DrawLine(pen, left, midY, left + 4F, midY);
                        graphics.DrawLine(pen, right - 4F, midY, right, midY);
                        break;

                    default:
                        graphics.DrawEllipse(pen, left + 2F, top + 2F, 12F, 12F);
                        break;
                }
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
            Invalidate();
        }
    }
}
