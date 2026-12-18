using System;
using System.Drawing;
using System.Windows.Forms;

using Mfb.Gui.Common;
using Mfb.Gui.Controls;

namespace Mfb.Gui.Pages
{
    /// <summary>
    /// 规划中的功能页占位：统一标题栏 + 提示条 + 规划内容列表。
    /// 后续实现 I2C / SPI / DAPLink / Bootloader 时逐个替换为正式页面。
    /// </summary>
    public class PlaceholderPage : UserControl
    {
        /// <summary>
        /// 创建占位页。
        /// </summary>
        public PlaceholderPage(string title, string subtitle, string badgeText,
            Color badgeColor, string bannerText, string[] bulletLines)
        {
            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.Background;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(root);

            root.Controls.Add(CreateHeader(title, subtitle, badgeText, badgeColor), 0, 0);
            root.Controls.Add(CreateBanner(bannerText), 0, 1);
            root.Controls.Add(CreateContent(bulletLines), 0, 2);
        }

        private Panel CreateHeader(string titleText, string subtitleText, string badgeText, Color badgeColor)
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = Theme.Background;
            header.Margin = new Padding(0);

            Label title = new Label();
            title.Text = titleText;
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Background;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(0, 0);

            Label subtitle = new Label();
            subtitle.Text = subtitleText;
            subtitle.Font = Theme.MonoSmallFont;
            subtitle.ForeColor = Theme.TextMuted;
            subtitle.BackColor = Theme.Background;
            subtitle.AutoSize = true;
            subtitle.UseMnemonic = false;
            subtitle.Location = new Point(0, 30);

            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            if (!string.IsNullOrEmpty(badgeText))
            {
                StatusPill badge = new StatusPill();
                Color fill = UiUtils.Blend(Theme.Background, badgeColor, 0.10F);
                Color border = UiUtils.Blend(Theme.Background, badgeColor, 0.35F);
                badge.SetPill(badgeText, badgeColor, badgeColor, fill, border);
                badge.ShowDot = false;
                header.Controls.Add(badge);
                EventHandler layoutBadge = delegate
                {
                    float scale = badge.Height > 0 ? badge.Height / 24F : 1F;
                    badge.Location = new Point(header.Width - badge.Width, (int)(6F * scale));
                };
                header.Resize += layoutBadge;
                badge.SizeChanged += layoutBadge;
            }

            return header;
        }

        private Panel CreateBanner(string bannerText)
        {
            CardPanel banner = new CardPanel();
            banner.Dock = DockStyle.Fill;
            banner.Margin = new Padding(0, 2, 0, 12);
            banner.FillColor = UiUtils.Blend(Theme.Background, Theme.Accent, 0.08F);
            banner.BorderColor = UiUtils.Blend(Theme.Background, Theme.Accent, 0.28F);
            banner.BackColor = Theme.Background;
            banner.Padding = new Padding(14, 0, 14, 0);

            Label text = new Label();
            text.Text = bannerText;
            text.Font = Theme.SmallFont;
            text.ForeColor = Color.FromArgb(0x9C, 0xC6, 0xE8);
            text.BackColor = banner.FillColor;
            text.AutoSize = false;
            text.Dock = DockStyle.Fill;
            text.TextAlign = ContentAlignment.MiddleLeft;
            text.UseMnemonic = false;
            text.AutoEllipsis = true;
            banner.Controls.Add(text);
            return banner;
        }

        private CardPanel CreateContent(string[] bulletLines)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 12, 14, 12);
            card.BackColor = Theme.Background;

            Label title = new Label();
            title.Text = "规划内容";
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Panel;
            title.AutoSize = false;
            title.Dock = DockStyle.Top;
            title.Height = 28;
            title.TextAlign = ContentAlignment.MiddleLeft;

            FlowLayoutPanel list = new FlowLayoutPanel();
            list.Dock = DockStyle.Fill;
            list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false;
            list.BackColor = Theme.Panel;
            list.Padding = new Padding(0, 6, 0, 0);

            if (bulletLines != null)
            {
                foreach (string line in bulletLines)
                {
                    Label item = new Label();
                    item.Text = "·  " + line;
                    item.Font = Theme.BaseFont;
                    item.ForeColor = Theme.Text;
                    item.BackColor = Theme.Panel;
                    item.AutoSize = true;
                    item.UseMnemonic = false;
                    item.Margin = new Padding(0, 0, 0, 8);
                    list.Controls.Add(item);
                }
            }

            card.Controls.Add(list);
            card.Controls.Add(title);
            return card;
        }
    }
}
