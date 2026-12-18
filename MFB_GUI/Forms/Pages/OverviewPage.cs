using System;
using System.Drawing;
using System.Windows.Forms;

using Mfb.Gui.Common;
using Mfb.Gui.Controls;

namespace Mfb.Gui.Pages
{
    /// <summary>
    /// 设备概览页：连接状态、功能模块入口、硬件信息与引脚映射。
    /// </summary>
    public class OverviewPage : UserControl
    {
        private Label _connectionValueLabel;
        private Label _connectionDescLabel;

        /// <summary>
        /// 用户点击“刷新设备信息”时触发。
        /// </summary>
        public event Action RefreshRequested;

        public OverviewPage()
        {
            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            BuildLayout();
        }

        /// <summary>
        /// 更新概览页顶部的连接状态卡片。
        /// </summary>
        public void SetConnectionState(bool connected, string portName)
        {
            if (connected)
            {
                _connectionValueLabel.Text = "已连接";
                _connectionValueLabel.ForeColor = Theme.Green;
                _connectionDescLabel.Text = string.Format("{0} · USB CDC ACM", portName);
            }
            else
            {
                _connectionValueLabel.Text = "未连接";
                _connectionValueLabel.ForeColor = Theme.TextDim;
                _connectionDescLabel.Text = "请在顶部工具栏选择串口";
            }
        }

        private void BuildLayout()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = Theme.Background;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 98F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(root);

            root.Controls.Add(CreateHeader(), 0, 0);
            root.Controls.Add(CreateStats(), 0, 1);

            TableLayoutPanel mainGrid = new TableLayoutPanel();
            mainGrid.Dock = DockStyle.Fill;
            mainGrid.BackColor = Theme.Background;
            mainGrid.Margin = new Padding(0, 8, 0, 0);
            mainGrid.ColumnCount = 2;
            mainGrid.RowCount = 1;
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66F));
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(mainGrid, 0, 2);

            CardPanel modulesCard = CreateModulesCard();
            modulesCard.Dock = DockStyle.Fill;
            modulesCard.Margin = new Padding(0, 0, 12, 0);
            mainGrid.Controls.Add(modulesCard, 0, 0);
            mainGrid.Controls.Add(CreateRightColumn(), 1, 0);
        }

        private Panel CreateHeader()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = Theme.Background;
            header.Margin = new Padding(0);

            Label title = new Label();
            title.Text = "设备概览";
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Background;
            title.AutoSize = true;
            title.Location = new Point(0, 0);

            Label subtitle = new Label();
            subtitle.Text = "STM32F103 Multi-Function Board · USB 全速 12 Mbps · 原理图 V1.0";
            subtitle.Font = Theme.MonoSmallFont;
            subtitle.ForeColor = Theme.TextMuted;
            subtitle.BackColor = Theme.Background;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(0, 30);

            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            FlatButton refreshButton = new FlatButton();
            refreshButton.Text = "刷新设备信息";
            refreshButton.Size = new Size(108, 30);
            refreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refreshButton.Click += delegate
            {
                if (RefreshRequested != null)
                {
                    RefreshRequested();
                }
            };
            header.Controls.Add(refreshButton);
            EventHandler layoutButton = delegate
            {
                float scale = refreshButton.Height > 0 ? refreshButton.Height / 30F : 1F;
                refreshButton.Location = new Point(header.Width - refreshButton.Width,
                    (int)(4F * scale));
            };
            header.Resize += layoutButton;
            refreshButton.SizeChanged += layoutButton;

            return header;
        }

        private Panel CreateStats()
        {
            TableLayoutPanel stats = new TableLayoutPanel();
            stats.Dock = DockStyle.Fill;
            stats.BackColor = Theme.Background;
            stats.Margin = new Padding(0, 2, 0, 10);
            stats.ColumnCount = 4;
            stats.RowCount = 1;
            stats.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            for (int index = 0; index < 4; index++)
            {
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            }

            CardPanel connectCard = CreateStatCard("连接状态", "未连接", "请在顶部工具栏选择串口", Theme.TextDim);
            _connectionValueLabel = FindValueLabel(connectCard);
            _connectionDescLabel = FindDescLabel(connectCard);
            stats.Controls.Add(connectCard, 0, 0);

            stats.Controls.Add(CreateStatCard("固件版本", "待读取", "连接后读取设备信息", Theme.TextDim), 1, 0);
            stats.Controls.Add(CreateStatCard("当前工作模式", "UART 透传", "USB CDC ↔ USART1 桥接", Theme.Accent), 2, 0);
            stats.Controls.Add(CreateStatCard("板载电压", "5 V", "VBUS 标称 · LDO 输出 3.30 V", Theme.TextBright), 3, 0);
            return stats;
        }

        private CardPanel CreateStatCard(string title, string value, string description, Color valueColor)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 12, 0);
            card.BackColor = Theme.Background;

            Label titleLabel = CreateLabel(title, Theme.SmallFont, Theme.TextMuted, Theme.Panel);
            titleLabel.Location = new Point(14, 10);
            titleLabel.Tag = "title";

            Label valueLabel = CreateLabel(value, Theme.StatFont, valueColor, Theme.Panel);
            valueLabel.Location = new Point(14, 30);
            valueLabel.Tag = "value";

            Label descLabel = CreateLabel(description, Theme.SmallFont, Theme.TextDim, Theme.Panel);
            descLabel.Location = new Point(14, 63);
            descLabel.Tag = "desc";

            card.Controls.Add(titleLabel);
            card.Controls.Add(valueLabel);
            card.Controls.Add(descLabel);
            return card;
        }

        private static Label FindValueLabel(CardPanel card)
        {
            foreach (Control control in card.Controls)
            {
                if (control.Tag is string && (string)control.Tag == "value")
                {
                    return (Label)control;
                }
            }
            return null;
        }

        private static Label FindDescLabel(CardPanel card)
        {
            foreach (Control control in card.Controls)
            {
                if (control.Tag is string && (string)control.Tag == "desc")
                {
                    return (Label)control;
                }
            }
            return null;
        }

        private CardPanel CreateModulesCard()
        {
            CardPanel card = new CardPanel();
            card.BackColor = Theme.Background;
            card.Padding = new Padding(14, 12, 14, 14);
            card.Margin = new Padding(0);

            Label title = CreateLabel("功能模块", Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Top;
            title.Height = 26;
            title.TextAlign = ContentAlignment.MiddleLeft;

            TableLayoutPanel tiles = new TableLayoutPanel();
            tiles.Dock = DockStyle.Fill;
            tiles.BackColor = Theme.Panel;
            tiles.ColumnCount = 2;
            tiles.RowCount = 3;
            tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            tiles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            for (int index = 0; index < 3; index++)
            {
                tiles.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3F));
            }

            CardPanel uartTile = CreateModuleTile("USB-UART 透传",
                "USB CDC 虚拟串口 ↔ USART1，波特率由 Line Coding 下发",
                "PA9 TX · PA10 RX · 115200 8N1", "已支持", Theme.Green);
            uartTile.Margin = new Padding(0, 6, 10, 8);
            tiles.Controls.Add(uartTile, 0, 0);

            CardPanel i2cTile = CreateModuleTile("I2C 调试",
                "主机读写、总线扫描；双板从机 0x30",
                "PB6 SCL · PB7 SDA · ≤400 kHz", "桥接已通", Theme.Yellow);
            i2cTile.Margin = new Padding(0, 6, 0, 8);
            tiles.Controls.Add(i2cTile, 1, 0);

            CardPanel spiTile = CreateModuleTile("SPI 调试",
                "全双工传输、Mode 0-3、主从可切换",
                "PB12 CS · PB13 SCK · PB14 MISO · PB15 MOSI", "桥接已通", Theme.Yellow);
            spiTile.Margin = new Padding(0, 6, 10, 8);
            tiles.Controls.Add(spiTile, 0, 1);

            CardPanel dapTile = CreateModuleTile("DAPLink（简易 SWD）",
                "CMSIS-DAP：调试控制、内存读写、Flash 烧录",
                "PA13 SWDIO · PA14 SWCLK · nRESET", "规划中", Theme.TextMuted);
            dapTile.Margin = new Padding(0, 6, 0, 8);
            tiles.Controls.Add(dapTile, 1, 1);

            CardPanel bootTile = CreateModuleTile("Bootloader 固件升级",
                "进入 Bootloader、擦除 / 烧录 / 校验 / 跳转 APP，升级过程全程可视",
                "Flash 64 KB · Bootloader 0x08000000 · APP 0x08004000", "规划中", Theme.TextMuted);
            bootTile.Margin = new Padding(0, 6, 0, 8);
            tiles.Controls.Add(bootTile, 0, 2);
            tiles.SetColumnSpan(bootTile, 2);

            card.Controls.Add(tiles);
            card.Controls.Add(title);
            return card;
        }

        private CardPanel CreateModuleTile(string titleText, string descText, string pinsText,
            string statusText, Color statusColor)
        {
            CardPanel tile = new CardPanel();
            tile.Dock = DockStyle.Fill;
            tile.FillColor = Theme.PanelAlt;
            tile.BorderColor = Theme.BorderLight;
            tile.BackColor = Theme.Panel;
            tile.Padding = new Padding(12, 9, 12, 9);

            TableLayoutPanel inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Fill;
            inner.BackColor = Theme.PanelAlt;
            inner.ColumnCount = 2;
            inner.RowCount = 3;
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 74F));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 20F));

            Label titleLabel = CreateLabel(titleText, Theme.BaseFontBold, Theme.TextBright, Theme.PanelAlt);
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleLabel.AutoEllipsis = true;
            inner.Controls.Add(titleLabel, 0, 0);

            Label statusLabel = CreateLabel(statusText, Theme.SmallFont, statusColor, Theme.PanelAlt);
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.TextAlign = ContentAlignment.MiddleRight;
            inner.Controls.Add(statusLabel, 1, 0);

            Label descLabel = CreateLabel(descText, Theme.SmallFont, Theme.TextMuted, Theme.PanelAlt);
            descLabel.Dock = DockStyle.Fill;
            descLabel.TextAlign = ContentAlignment.MiddleLeft;
            descLabel.AutoEllipsis = true;
            inner.Controls.Add(descLabel, 0, 1);
            inner.SetColumnSpan(descLabel, 2);

            Label pinsLabel = CreateLabel(pinsText, Theme.MonoSmallFont,
                Color.FromArgb(0x6F, 0x7A, 0x87), Theme.PanelAlt);
            pinsLabel.Dock = DockStyle.Fill;
            pinsLabel.TextAlign = ContentAlignment.MiddleLeft;
            pinsLabel.AutoEllipsis = true;
            inner.Controls.Add(pinsLabel, 0, 2);
            inner.SetColumnSpan(pinsLabel, 2);

            tile.Controls.Add(inner);
            return tile;
        }

        private Panel CreateRightColumn()
        {
            TableLayoutPanel column = new TableLayoutPanel();
            column.Dock = DockStyle.Fill;
            column.BackColor = Theme.Background;
            column.Margin = new Padding(0);
            column.ColumnCount = 1;
            column.RowCount = 3;
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            column.RowStyles.Add(new RowStyle(SizeType.Absolute, 190F));
            column.RowStyles.Add(new RowStyle(SizeType.Absolute, 190F));
            column.RowStyles.Add(new RowStyle(SizeType.Absolute, 148F));

            CardPanel hardwareCard = CreateKvCard("硬件信息", new string[]
            {
                "MCU", "内核 / 主频", "Flash / SRAM", "外部晶振", "USB 接口", "LDO 输出"
            }, new string[]
            {
                "STM32F103C8T6", "Cortex-M3 · 72 MHz", "64 KB / 20 KB",
                "8 MHz (HSE)", "Type-C · USB FS 12 Mbps", "3.30 V"
            }, new Color[] { Theme.Text, Theme.Text, Theme.Text, Theme.Text, Theme.Text, Theme.Green }, false);
            hardwareCard.Margin = new Padding(0, 4, 0, 8);
            column.Controls.Add(hardwareCard, 0, 0);

            CardPanel pinsCard = CreateKvCard("引脚映射", new string[]
            {
                "USART1", "I2C1", "SPI2", "SWD", "LED", "KEY"
            }, new string[]
            {
                "PA9 TX / PA10 RX", "PB6 SCL / PB7 SDA", "PB12-PB15",
                "PA13 / PA14", "PC13 / PC14 / PC15", "PB4 / PB5"
            }, new Color[] { Theme.Accent, Theme.Accent, Theme.Accent, Theme.Accent, Theme.Accent, Theme.Accent }, true);
            pinsCard.Margin = new Padding(0, 0, 0, 8);
            column.Controls.Add(pinsCard, 0, 1);

            CardPanel peripheralCard = CreateKvCard("板载外设", new string[]
            {
                "指示灯", "调试串口", "用户按键"
            }, new string[]
            {
                "PC13 / PC14 / PC15", "USART1 (PA9 / PA10)", "PB4 / PB5"
            }, new Color[] { Theme.Text, Theme.Text, Theme.Text }, false);
            peripheralCard.Margin = new Padding(0, 0, 0, 0);
            column.Controls.Add(peripheralCard, 0, 2);

            return column;
        }

        private CardPanel CreateKvCard(string titleText, string[] keys, string[] values,
            Color[] valueColors, bool keyAsAccentMono)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(14, 10, 14, 10);
            card.BackColor = Theme.Background;
            card.Margin = new Padding(0);

            Label title = CreateLabel(titleText, Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Top;
            title.Height = 26;
            title.TextAlign = ContentAlignment.MiddleLeft;

            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.BackColor = Theme.Panel;
            table.ColumnCount = 2;
            table.RowCount = keys.Length;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            for (int index = 0; index < keys.Length; index++)
            {
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / keys.Length));

                Color keyColor = keyAsAccentMono ? Theme.Accent : Theme.TextMuted;
                Font keyFont = keyAsAccentMono ? Theme.MonoSmallFont : Theme.SmallFont;
                Label keyLabel = CreateLabel(keys[index], keyFont, keyColor, Theme.Panel);
                keyLabel.Dock = DockStyle.Fill;
                keyLabel.TextAlign = ContentAlignment.MiddleLeft;
                table.Controls.Add(keyLabel, 0, index);

                Label valueLabel = CreateLabel(values[index], Theme.MonoSmallFont,
                    valueColors[index], Theme.Panel);
                valueLabel.Dock = DockStyle.Fill;
                valueLabel.TextAlign = ContentAlignment.MiddleRight;
                table.Controls.Add(valueLabel, 1, index);
            }

            card.Controls.Add(table);
            card.Controls.Add(title);
            return card;
        }

        private static Label CreateLabel(string text, Font font, Color foreColor, Color backColor)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = foreColor;
            label.BackColor = backColor;
            label.AutoSize = true;
            label.UseMnemonic = false;
            return label;
        }
    }
}
