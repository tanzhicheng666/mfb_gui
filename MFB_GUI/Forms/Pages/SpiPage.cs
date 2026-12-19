using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

using Mfb.Gui.Common;
using Mfb.Gui.Controls;
using Mfb.Gui.Services;

namespace Mfb.Gui.Pages
{
    /// <summary>
    /// USB-SPI 页：上位机运行时切换主机 / 从机模式。
    /// 主机：Mode 0-3、预分频、位序配置，写 / 读(FF) / 全双工传输与事务记录；
    /// 从机：CS 边沿定界（PB12），接收数据、应答数据与事务记录。
    /// </summary>
    public class SpiPage : UserControl
    {
        private readonly MfbClient _mfb;

        private Panel _headerPanel;
        private StatusPill _pagePill;
        private FlatButton _masterRoleButton;
        private FlatButton _slaveRoleButton;
        private ComboBox _modeCombo;
        private ComboBox _prescCombo;
        private ComboBox _firstBitCombo;
        private FlatButton _applyConfigButton;

        private Panel _masterPanel;
        private Panel _slavePanel;

        // ---- Master ----
        private TextBox _txBox;
        private TextBox _readLenBox;
        private TextBox _resultBox;
        private FlatButton _writeButton;
        private FlatButton _readButton;
        private FlatButton _xferButton;
        private RichTextBox _txnLogBox;
        private Label _stateLabel;

        // ---- Slave ----
        private Label _slaveStatusLabel;
        private RichTextBox _slaveRxBox;
        private TextBox _slaveTxBox;
        private FlatButton _slaveTxButton;
        private FlatButton _slaveRxClearButton;
        private RichTextBox _eventLogBox;
        private Label _slaveModeLabel;
        private ComboBox _slaveModeCombo;
        private Label _slaveTxTitleLabel;
        private RegisterGrid _slaveRegGrid;
        private FlatButton _regRefreshButton;

        // ---- 主机器件模板 ----
        private Label _deviceLabel;
        private ComboBox _deviceCombo;
        private Panel _leftHost;
        private Panel _rawPanel;
        private Panel _w25qPanel;
        private TextBox _w25qAddrBox;
        private TextBox _w25qLenBox;
        private TextBox _w25qDataBox;
        private TextBox _w25qResultBox;
        private FlatButton _w25qJedecButton;
        private FlatButton _w25qStatusButton;
        private FlatButton _w25qReadButton;
        private FlatButton _w25qWriteButton;
        private FlatButton _w25qEraseButton;

        private byte _role = MfbProtocol.SpiRoleMaster;
        private byte _slaveMode = MfbProtocol.SpiSlaveModeRaw;
        private int _slaveRxTotal;
        private int _slaveLastRxLen;
        private bool _pendingRxValid;
        private byte[] _pendingRxData;

        public SpiPage(MfbClient mfb)
        {
            _mfb = mfb;

            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            BuildLayout();

            _mfb.InfoChanged += OnMfbInfoChanged;
            _mfb.SpiEventReceived += OnSpiEventReceived;

            UpdateEnableState(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _mfb.InfoChanged -= OnMfbInfoChanged;
                _mfb.SpiEventReceived -= OnSpiEventReceived;
            }
            base.Dispose(disposing);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutHeader();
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
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(root);

            root.Controls.Add(CreateHeader(), 0, 0);
            root.Controls.Add(CreateConfigBar(), 0, 1);

            Panel content = new Panel();
            content.Dock = DockStyle.Fill;
            content.BackColor = Theme.Background;
            content.Margin = new Padding(0, 8, 0, 0);
            root.Controls.Add(content, 0, 2);

            _masterPanel = CreateMasterPanel();
            _masterPanel.Dock = DockStyle.Fill;
            _masterPanel.Visible = true;
            content.Controls.Add(_masterPanel);

            _slavePanel = CreateSlavePanel();
            _slavePanel.Dock = DockStyle.Fill;
            _slavePanel.Visible = false;
            content.Controls.Add(_slavePanel);
        }

        private Panel CreateHeader()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = Theme.Background;
            header.Margin = new Padding(0);
            _headerPanel = header;

            Label title = CreateLabel("USB-SPI", Theme.TitleFont, Theme.SurfaceText, Theme.Background);
            title.Location = new Point(0, 0);

            Label subtitle = CreateLabel(
                "USB ↔ SPI2 · PB13 (SCK) / PB14 (MISO) / PB15 (MOSI) / PB12 (CS) · 8-bit · Mode 0-3 · ≤18 MHz",
                Theme.MonoSmallFont, Theme.SurfaceTextDim, Theme.Background);
            subtitle.Location = new Point(0, 30);

            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            _pagePill = new StatusPill();
            header.Controls.Add(_pagePill);
            header.Resize += delegate { LayoutHeader(); };
            _pagePill.SizeChanged += delegate { LayoutHeader(); };

            return header;
        }

        private void LayoutHeader()
        {
            if (_headerPanel == null || _pagePill == null)
            {
                return;
            }
            _pagePill.Location = new Point(_headerPanel.Width - _pagePill.Width, 6);
        }

        private CardPanel CreateConfigBar()
        {
            CardPanel card = CreateSurfaceCard();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 2, 0, 10);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.BackColor = Theme.Surface;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.WrapContents = false;
            flow.Padding = new Padding(14, 9, 14, 6);
            card.Controls.Add(flow);

            flow.Controls.Add(CreateFieldLabel("角色"));

            _masterRoleButton = new FlatButton();
            _masterRoleButton.Text = "主机";
            _masterRoleButton.Size = new Size(64, 28);
            _masterRoleButton.Margin = new Padding(0, 0, 6, 0);
            _masterRoleButton.Click += delegate
            {
                ChangeRole(MfbProtocol.SpiRoleMaster);
            };
            flow.Controls.Add(_masterRoleButton);

            _slaveRoleButton = new FlatButton();
            _slaveRoleButton.Text = "从机";
            _slaveRoleButton.Size = new Size(64, 28);
            _slaveRoleButton.Margin = new Padding(0, 0, 14, 0);
            _slaveRoleButton.Click += delegate
            {
                ChangeRole(MfbProtocol.SpiRoleSlave);
            };
            flow.Controls.Add(_slaveRoleButton);

            flow.Controls.Add(CreateFieldLabel("模式"));
            _modeCombo = new ComboBox();
            _modeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _modeCombo.FlatStyle = FlatStyle.Flat;
            _modeCombo.BackColor = Theme.SurfaceAlt;
            _modeCombo.ForeColor = Theme.SurfaceText;
            _modeCombo.Font = Theme.BaseFont;
            _modeCombo.Width = 186;
            _modeCombo.Margin = new Padding(0, 0, 12, 0);
            _modeCombo.Items.AddRange(new object[] { "Mode 0 (0,0)", "Mode 1 (0,1)", "Mode 2 (1,0)", "Mode 3 (1,1)" });
            _modeCombo.SelectedIndex = 0;
            flow.Controls.Add(_modeCombo);

            flow.Controls.Add(CreateFieldLabel("速率(主机)"));
            _prescCombo = new ComboBox();
            _prescCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _prescCombo.FlatStyle = FlatStyle.Flat;
            _prescCombo.BackColor = Theme.SurfaceAlt;
            _prescCombo.ForeColor = Theme.SurfaceText;
            _prescCombo.Font = Theme.BaseFont;
            _prescCombo.Width = 122;
            _prescCombo.Margin = new Padding(0, 0, 12, 0);
            _prescCombo.Items.AddRange(new object[] { "18 MHz", "9 MHz", "4.5 MHz", "2.25 MHz", "1.125 MHz", "562.5 kHz", "281.25 kHz", "140.6 kHz" });
            _prescCombo.SelectedIndex = 4;
            flow.Controls.Add(_prescCombo);

            flow.Controls.Add(CreateFieldLabel("位序"));
            _firstBitCombo = new ComboBox();
            _firstBitCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _firstBitCombo.FlatStyle = FlatStyle.Flat;
            _firstBitCombo.BackColor = Theme.SurfaceAlt;
            _firstBitCombo.ForeColor = Theme.SurfaceText;
            _firstBitCombo.Font = Theme.BaseFont;
            _firstBitCombo.Width = 92;
            _firstBitCombo.Margin = new Padding(0, 0, 12, 0);
            _firstBitCombo.Items.AddRange(new object[] { "MSB first", "LSB first" });
            _firstBitCombo.SelectedIndex = 0;
            flow.Controls.Add(_firstBitCombo);

            _slaveModeLabel = CreateFieldLabel("从机格式");
            flow.Controls.Add(_slaveModeLabel);
            _slaveModeCombo = new ComboBox();
            _slaveModeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _slaveModeCombo.FlatStyle = FlatStyle.Flat;
            _slaveModeCombo.BackColor = Theme.SurfaceAlt;
            _slaveModeCombo.ForeColor = Theme.SurfaceText;
            _slaveModeCombo.Font = Theme.BaseFont;
            _slaveModeCombo.Width = 150;
            _slaveModeCombo.Margin = new Padding(0, 0, 10, 0);
            _slaveModeCombo.Items.AddRange(new object[] { "原始应答缓冲", "寄存器 (命令+地址)" });
            _slaveModeCombo.SelectedIndex = 0;
            flow.Controls.Add(_slaveModeCombo);

            _deviceLabel = CreateFieldLabel("功能");
            flow.Controls.Add(_deviceLabel);
            _deviceCombo = new ComboBox();
            _deviceCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _deviceCombo.FlatStyle = FlatStyle.Flat;
            _deviceCombo.BackColor = Theme.SurfaceAlt;
            _deviceCombo.ForeColor = Theme.SurfaceText;
            _deviceCombo.Font = Theme.BaseFont;
            _deviceCombo.Width = 150;
            _deviceCombo.Margin = new Padding(0, 0, 10, 0);
            _deviceCombo.Items.AddRange(new object[] { "原始调试", "器件: W25Q Flash" });
            _deviceCombo.SelectedIndex = 0;
            _deviceCombo.SelectedIndexChanged += delegate { UpdateMasterModeUi(); };
            flow.Controls.Add(_deviceCombo);

            _applyConfigButton = new FlatButton();
            _applyConfigButton.Text = "应用";
            _applyConfigButton.ButtonStyle = FlatButtonStyle.Primary;
            _applyConfigButton.Size = new Size(68, 28);
            _applyConfigButton.Margin = new Padding(0, 0, 0, 0);
            _applyConfigButton.Click += delegate
            {
                ApplyConfig();
            };
            flow.Controls.Add(_applyConfigButton);

            return card;
        }

        private Panel CreateMasterPanel()
        {
            TableLayoutPanel panel = new TableLayoutPanel();
            panel.BackColor = Theme.Background;
            panel.ColumnCount = 2;
            panel.RowCount = 1;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.BackColor = Theme.Background;
            left.Margin = new Padding(0, 0, 12, 0);
            left.ColumnCount = 1;
            left.RowCount = 1;
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _leftHost = new Panel();
            _leftHost.Dock = DockStyle.Fill;
            _leftHost.BackColor = Theme.Background;
            _rawPanel = CreateTransferCard();
            _rawPanel.Dock = DockStyle.Fill;
            _w25qPanel = CreateW25qCard();
            _w25qPanel.Dock = DockStyle.Fill;
            _w25qPanel.Visible = false;
            _leftHost.Controls.Add(_rawPanel);
            _leftHost.Controls.Add(_w25qPanel);
            left.Controls.Add(_leftHost, 0, 0);
            panel.Controls.Add(left, 0, 0);

            TableLayoutPanel right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Theme.Background;
            right.Margin = new Padding(0);
            right.ColumnCount = 1;
            right.RowCount = 2;
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 30F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 70F));
            right.Controls.Add(CreateStateCard(), 0, 0);
            right.Controls.Add(CreateLogCard("事务记录", out _txnLogBox, Theme.Accent), 0, 1);
            panel.Controls.Add(right, 1, 0);

            return panel;
        }

        private CardPanel CreateTransferCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Surface;
            body.ColumnCount = 1;
            body.RowCount = 5;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(body);

            Label title;
            Panel header = CreateCardTitleBar("SPI 传输（MOSI 同步收 MISO）", Theme.Accent, out title);
            body.Controls.Add(header, 0, 0);

            FlowLayoutPanel txFields = new FlowLayoutPanel();
            txFields.Dock = DockStyle.Fill;
            txFields.BackColor = Theme.Surface;
            txFields.FlowDirection = FlowDirection.LeftToRight;
            txFields.WrapContents = false;
            txFields.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(txFields, 0, 1);

            txFields.Controls.Add(CreateFieldLabel("发送数据(HEX，≤64B)"));
            _txBox = CreateInputBox("01 02 03 04", 360);
            _txBox.Margin = new Padding(0, 3, 0, 0);
            txFields.Controls.Add(_txBox);

            FlowLayoutPanel readFields = new FlowLayoutPanel();
            readFields.Dock = DockStyle.Fill;
            readFields.BackColor = Theme.Surface;
            readFields.FlowDirection = FlowDirection.LeftToRight;
            readFields.WrapContents = false;
            readFields.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(readFields, 0, 2);

            readFields.Controls.Add(CreateFieldLabel("读长度（「读(FF)」发送的 0xFF 哑元字节数）"));
            _readLenBox = CreateInputBox("4", 60);
            readFields.Controls.Add(_readLenBox);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.BackColor = Theme.Surface;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(buttons, 0, 3);

            _writeButton = new FlatButton();
            _writeButton.Text = "写";
            _writeButton.Size = new Size(64, 28);
            _writeButton.Margin = new Padding(0, 0, 8, 0);
            _writeButton.Click += delegate { DoMasterWrite(); };
            buttons.Controls.Add(_writeButton);

            _readButton = new FlatButton();
            _readButton.Text = "读(FF)";
            _readButton.Size = new Size(76, 28);
            _readButton.Margin = new Padding(0, 0, 8, 0);
            _readButton.Click += delegate { DoMasterRead(); };
            buttons.Controls.Add(_readButton);

            _xferButton = new FlatButton();
            _xferButton.Text = "全双工";
            _xferButton.ButtonStyle = FlatButtonStyle.Primary;
            _xferButton.Size = new Size(80, 28);
            _xferButton.Margin = new Padding(0, 0, 0, 0);
            _xferButton.Click += delegate { DoMasterXfer(); };
            buttons.Controls.Add(_xferButton);

            Panel resultWrapper = new Panel();
            resultWrapper.Dock = DockStyle.Fill;
            resultWrapper.BackColor = Theme.SurfaceAlt;
            resultWrapper.Margin = new Padding(0, 4, 0, 0);
            resultWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(resultWrapper, 0, 4);
            _resultBox = new TextBox();
            _resultBox.Dock = DockStyle.Fill;
            _resultBox.Multiline = true;
            _resultBox.ReadOnly = true;
            _resultBox.BorderStyle = BorderStyle.None;
            _resultBox.BackColor = Theme.SurfaceAlt;
            _resultBox.ForeColor = Theme.SurfaceText;
            _resultBox.Font = Theme.MonoFont;
            _resultBox.ScrollBars = ScrollBars.Vertical;
            resultWrapper.Controls.Add(_resultBox);

            return card;
        }

        private CardPanel CreateStateCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);

            Label title;
            Panel header = CreateCardTitleBar("SPI 状态", Theme.Accent, out title);

            _stateLabel = CreateLabel("", Theme.BaseFont, Theme.SurfaceText, Theme.Surface);
            _stateLabel.Dock = DockStyle.Fill;
            _stateLabel.AutoSize = false;
            _stateLabel.Padding = new Padding(9, 8, 0, 0);

            card.Controls.Add(_stateLabel);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateSlavePanel_StatusCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);

            Label title;
            Panel header = CreateCardTitleBar("从机状态", Theme.Green, out title);

            _slaveStatusLabel = CreateLabel("", Theme.BaseFont, Theme.SurfaceText, Theme.Surface);
            _slaveStatusLabel.Dock = DockStyle.Fill;
            _slaveStatusLabel.AutoSize = false;
            _slaveStatusLabel.Padding = new Padding(9, 8, 0, 0);

            card.Controls.Add(_slaveStatusLabel);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateSlaveRxCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 12);

            Label title;
            Panel header = CreateCardTitleBar("接收数据（主机 MOSI）", Theme.Green, out title);

            _slaveRxClearButton = new FlatButton();
            _slaveRxClearButton.Text = "清空";
            _slaveRxClearButton.Size = new Size(52, 24);
            _slaveRxClearButton.Dock = DockStyle.Right;
            _slaveRxClearButton.Click += delegate
            {
                ClearSlaveRx();
            };
            header.Controls.Add(_slaveRxClearButton);

            Panel wrapper = new Panel();
            wrapper.Dock = DockStyle.Fill;
            wrapper.BackColor = Theme.SurfaceAlt;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);

            _slaveRxBox = new RichTextBox();
            _slaveRxBox.Dock = DockStyle.Fill;
            _slaveRxBox.BackColor = Theme.SurfaceAlt;
            _slaveRxBox.ForeColor = Theme.SurfaceText;
            _slaveRxBox.Font = Theme.MonoFont;
            _slaveRxBox.BorderStyle = BorderStyle.None;
            _slaveRxBox.ReadOnly = true;
            _slaveRxBox.DetectUrls = false;
            _slaveRxBox.WordWrap = true;
            _slaveRxBox.HideSelection = false;
            _slaveRxBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            wrapper.Controls.Add(_slaveRxBox);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateSlaveTxCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);

            Panel header = CreateCardTitleBar("应答数据", Theme.Green, out _slaveTxTitleLabel);

            _regRefreshButton = new FlatButton();
            _regRefreshButton.Text = "刷新";
            _regRefreshButton.Size = new Size(56, 24);
            _regRefreshButton.Dock = DockStyle.Right;
            _regRefreshButton.Click += delegate
            {
                RefreshSlaveRegs();
            };
            header.Controls.Add(_regRefreshButton);

            _slaveTxButton = new FlatButton();
            _slaveTxButton.Text = "更新应答数据";
            _slaveTxButton.ButtonStyle = FlatButtonStyle.Primary;
            _slaveTxButton.Size = new Size(104, 24);
            _slaveTxButton.Dock = DockStyle.Right;
            _slaveTxButton.Click += delegate
            {
                UpdateSlaveTx();
            };
            header.Controls.Add(_slaveTxButton);

            Panel wrapper = new Panel();
            wrapper.Dock = DockStyle.Fill;
            wrapper.BackColor = Theme.SurfaceAlt;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);

            _slaveTxBox = new TextBox();
            _slaveTxBox.Dock = DockStyle.Fill;
            _slaveTxBox.Multiline = true;
            _slaveTxBox.BorderStyle = BorderStyle.None;
            _slaveTxBox.BackColor = Theme.SurfaceAlt;
            _slaveTxBox.ForeColor = Theme.SurfaceText;
            _slaveTxBox.Font = Theme.MonoFont;
            _slaveTxBox.ScrollBars = ScrollBars.Vertical;
            _slaveTxBox.Text = "01 02 03 04";
            wrapper.Controls.Add(_slaveTxBox);

            _slaveRegGrid = new RegisterGrid();
            _slaveRegGrid.Dock = DockStyle.Fill;
            _slaveRegGrid.Visible = false;
            _slaveRegGrid.ValueEdited += OnSlaveRegEdited;
            wrapper.Controls.Add(_slaveRegGrid);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateLogCard(string titleText, out RichTextBox box, Color accentColor)
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);

            Label title;
            Panel header = CreateCardTitleBar(titleText, accentColor, out title);

            RichTextBox logBox = new RichTextBox();
            logBox.Dock = DockStyle.Fill;
            logBox.BackColor = Theme.SurfaceAlt;
            logBox.ForeColor = Theme.SurfaceText;
            logBox.Font = Theme.MonoFont;
            logBox.BorderStyle = BorderStyle.None;
            logBox.ReadOnly = true;
            logBox.DetectUrls = false;
            logBox.WordWrap = true;
            logBox.HideSelection = false;
            logBox.ScrollBars = RichTextBoxScrollBars.Vertical;
            box = logBox;

            FlatButton clearButton = new FlatButton();
            clearButton.Text = "清空";
            clearButton.Size = new Size(52, 24);
            clearButton.Dock = DockStyle.Right;
            clearButton.Click += delegate { logBox.Clear(); };
            header.Controls.Add(clearButton);

            Panel wrapper = new Panel();
            wrapper.Dock = DockStyle.Fill;
            wrapper.BackColor = Theme.SurfaceAlt;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);
            wrapper.Controls.Add(logBox);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
        }

        private static CardPanel CreateSurfaceCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.FillColor = Theme.Surface;
            card.BorderColor = Theme.SurfaceBorder;
            card.BackColor = Theme.Background;
            return card;
        }

        private static Panel CreateCardTitleBar(string titleText, Color accentColor, out Label titleLabel)
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = Theme.Surface;
            header.Margin = new Padding(0);

            Panel accent = new Panel();
            accent.BackColor = accentColor;
            accent.Size = new Size(3, 13);
            accent.Location = new Point(0, 7);
            header.Controls.Add(accent);

            Label title = new Label();
            title.Text = titleText;
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.SurfaceText;
            title.BackColor = Theme.Surface;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(9, 4);
            header.Controls.Add(title);
            titleLabel = title;
            return header;
        }

        private Panel CreateSlavePanel()
        {
            TableLayoutPanel panel = new TableLayoutPanel();
            panel.BackColor = Theme.Background;
            panel.ColumnCount = 2;
            panel.RowCount = 1;
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62F));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38F));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.BackColor = Theme.Background;
            left.Margin = new Padding(0, 0, 12, 0);
            left.ColumnCount = 1;
            left.RowCount = 3;
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 24F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 34F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 42F));
            left.Controls.Add(CreateSlavePanel_StatusCard(), 0, 0);
            left.Controls.Add(CreateSlaveRxCard(), 0, 1);
            left.Controls.Add(CreateSlaveTxCard(), 0, 2);
            panel.Controls.Add(left, 0, 0);

            panel.Controls.Add(CreateLogCard("事务记录", out _eventLogBox, Theme.Green), 1, 0);
            return panel;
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

        private static Label CreateFieldLabel(string text)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.SmallFont;
            label.ForeColor = Theme.SurfaceTextDim;
            label.BackColor = Theme.Surface;
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.Margin = new Padding(0, 6, 4, 0);
            return label;
        }

        private static TextBox CreateInputBox(string text, int width)
        {
            TextBox box = new TextBox();
            box.Text = text;
            box.Width = width;
            box.Font = Theme.MonoSmallFont;
            box.BackColor = Theme.SurfaceAlt;
            box.ForeColor = Theme.SurfaceText;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Margin = new Padding(0, 3, 12, 0);
            return box;
        }

        // ================= 状态与模式 =================

        private bool EnsureReady()
        {
            MfbInfo info = _mfb.Info;
            return _mfb.IsProtocolAvailable && info != null &&
                   info.ActiveMode == MfbProtocol.ModeSpi;
        }

        private void OnMfbInfoChanged(MfbInfo info)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<MfbInfo>(OnMfbInfoChanged), info);
                return;
            }
            UpdateEnableState(info);
            if (info != null && info.ActiveMode == MfbProtocol.ModeSpi)
            {
                RefreshState();
            }
        }

        private void UpdateEnableState(MfbInfo info)
        {
            bool connected = _mfb.IsProtocolAvailable && info != null;
            bool spiMode = connected && info.ActiveMode == MfbProtocol.ModeSpi;

            if (!connected)
            {
                SetPill("未连接", Theme.TextDim, Theme.TextMuted, Theme.PanelAlt, Theme.Border);
            }
            else if (!spiMode)
            {
                SetPill("当前模式：" + MfbProtocol.ModeName(info.ActiveMode) +
                        "（请点击顶部「模式」切到 SPI）", Theme.Yellow, Theme.Yellow,
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.10F),
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.40F));
            }
            else
            {
                UpdateRolePill();
            }

            _masterRoleButton.Enabled = spiMode;
            _slaveRoleButton.Enabled = spiMode;
            _modeCombo.Enabled = spiMode;
            _prescCombo.Enabled = spiMode;
            _firstBitCombo.Enabled = spiMode;
            _applyConfigButton.Enabled = spiMode;

            _masterPanel.Visible = (_role == MfbProtocol.SpiRoleMaster);
            _slavePanel.Visible = (_role == MfbProtocol.SpiRoleSlave);
            _writeButton.Enabled = spiMode;
            _readButton.Enabled = spiMode;
            _xferButton.Enabled = spiMode;
            _slaveTxButton.Enabled = spiMode;
            _regRefreshButton.Enabled = spiMode;
            _slaveRxClearButton.Enabled = spiMode;
            bool showSlave = (_role == MfbProtocol.SpiRoleSlave);
            _slaveModeLabel.Visible = showSlave;
            _slaveModeCombo.Visible = showSlave;
            _slaveModeCombo.Enabled = spiMode && showSlave;
            _deviceLabel.Visible = !showSlave;
            _deviceCombo.Visible = !showSlave;
            _deviceCombo.Enabled = spiMode && !showSlave;
            _w25qJedecButton.Enabled = spiMode;
            _w25qStatusButton.Enabled = spiMode;
            _w25qReadButton.Enabled = spiMode;
            _w25qWriteButton.Enabled = spiMode;
            _w25qEraseButton.Enabled = spiMode;

            UpdateRoleButtons();
            UpdateMasterModeUi();
            UpdateSlaveModeUi();
            LayoutHeader();
        }

        private void SetPill(string text, Color textColor, Color dotColor,
            Color fillColor, Color borderColor)
        {
            _pagePill.SetPill(text, textColor, dotColor, fillColor, borderColor);
            LayoutHeader();
        }

        private void UpdateRolePill()
        {
            if (_role == MfbProtocol.SpiRoleMaster)
            {
                SetPill("主机模式 (Master)", Theme.Accent, Theme.Accent,
                    UiUtils.Blend(Theme.Panel, Theme.Accent, 0.10F),
                    UiUtils.Blend(Theme.Panel, Theme.Accent, 0.40F));
            }
            else
            {
                SetPill("从机模式 (Slave)", Theme.Green, Theme.Green,
                    UiUtils.Blend(Theme.Panel, Theme.Green, 0.10F),
                    UiUtils.Blend(Theme.Panel, Theme.Green, 0.40F));
            }
        }

        private void UpdateRoleButtons()
        {
            _masterRoleButton.ButtonStyle =
                (_role == MfbProtocol.SpiRoleMaster) ? FlatButtonStyle.Primary : FlatButtonStyle.Default;
            _slaveRoleButton.ButtonStyle =
                (_role == MfbProtocol.SpiRoleSlave) ? FlatButtonStyle.Primary : FlatButtonStyle.Default;
        }

        private void RefreshState()
        {
            SpiState state;
            byte status = _mfb.SpiGetState(out state);
            if (status != MfbProtocol.StatusOk || state == null)
            {
                _stateLabel.Text = "读取 SPI 状态失败: " + MfbProtocol.StatusText(status);
                return;
            }
            _role = state.Role;
            if (state.Mode < _modeCombo.Items.Count)
            {
                _modeCombo.SelectedIndex = state.Mode;
            }
            if (state.PrescCode < _prescCombo.Items.Count)
            {
                _prescCombo.SelectedIndex = state.PrescCode;
            }
            if (state.FirstBit < _firstBitCombo.Items.Count)
            {
                _firstBitCombo.SelectedIndex = state.FirstBit;
            }
            _slaveMode = state.SlaveMode;
            if (_slaveMode < _slaveModeCombo.Items.Count)
            {
                _slaveModeCombo.SelectedIndex = _slaveMode;
            }
            UpdateEnableState(_mfb.Info);
            UpdateStateLabels(state);
            if (state.Role == MfbProtocol.SpiRoleSlave &&
                _slaveMode == MfbProtocol.SpiSlaveModeReg)
            {
                RefreshSlaveRegs();
            }
        }

        private void UpdateStateLabels(SpiState state)
        {
            if (state == null)
            {
                return;
            }
            string roleName = (state.Role == MfbProtocol.SpiRoleMaster) ? "主机 (Master)" : "从机 (Slave)";
            string modeName = MfbProtocol.SpiModeName(state.Mode);
            string prescName = MfbProtocol.SpiPrescalerName(state.PrescCode);
            string bitName = (state.FirstBit == MfbProtocol.SpiFirstBitLsb) ? "LSB first" : "MSB first";
            string csName = (state.Role == MfbProtocol.SpiRoleMaster) ? "软件控制 PB12（帧内低）" : "硬件 NSS 输入 PB12（CS 定界）";

            _stateLabel.Text = string.Format(
                "角色: {0}\r\n模式: {1}\r\n主机速率: {2}\r\n位序: {3}\r\nCS: {4}\r\n最近错误: {5}",
                roleName, modeName, prescName, bitName, csName,
                MfbProtocol.StatusText(state.LastError));

            string slaveModeName = (state.SlaveMode == MfbProtocol.SpiSlaveModeReg) ?
                "寄存器 (bit7=R/W, 7位地址)" : "原始应答缓冲";
            _slaveStatusLabel.Text = string.Format(
                "角色: 从机 (Slave) · CS(PB12) 边沿定界\r\n监听状态: {0}\r\n最近接收: {1} B · 累计: {2} B\r\n从机格式: {3} · 模式: {4}",
                state.Armed != 0 ? "监听中" : "未监听",
                _slaveLastRxLen, _slaveRxTotal, slaveModeName, modeName);
        }

        private void ChangeRole(byte role)
        {
            if (!EnsureReady() || role == _role)
            {
                return;
            }
            byte oldRole = _role;
            _role = role;
            UpdateEnableState(_mfb.Info);
            byte status = _mfb.SpiSetRole(role);
            if (status != MfbProtocol.StatusOk)
            {
                _role = oldRole;
                UpdateEnableState(_mfb.Info);
                AppendActiveLog("切换角色失败: " + MfbProtocol.StatusText(status));
                return;
            }
            RefreshState();
        }

        private void ApplyConfig()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte mode = (byte)_modeCombo.SelectedIndex;
            byte presc = (byte)_prescCombo.SelectedIndex;
            byte firstBit = (byte)_firstBitCombo.SelectedIndex;
            byte status = _mfb.SpiSetConfig(mode, presc, firstBit);
            if (status != MfbProtocol.StatusOk)
            {
                AppendActiveLog("应用配置失败: " + MfbProtocol.StatusText(status));
                return;
            }
            if (_role == MfbProtocol.SpiRoleSlave)
            {
                byte slaveMode = (byte)_slaveModeCombo.SelectedIndex;
                status = _mfb.SpiSlaveSetMode(slaveMode);
                if (status != MfbProtocol.StatusOk)
                {
                    AppendActiveLog("应用从机格式失败: " + MfbProtocol.StatusText(status));
                    return;
                }
            }
            RefreshState();
            AppendActiveLog(string.Format("配置已应用: {0} · {1} · {2}",
                MfbProtocol.SpiModeName(mode), MfbProtocol.SpiPrescalerName(presc),
                firstBit == MfbProtocol.SpiFirstBitLsb ? "LSB first" : "MSB first"));
        }

        // ================= 主机操作 =================

        private void DoMasterWrite()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte[] tx;
            string error;
            if (!ParseHexBytes(_txBox.Text, out tx, out error))
            {
                SetResult("输入错误: " + error);
                AppendMasterTxn("WRITE", "--", "--", "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] rx;
            byte status = _mfb.SpiMasterXfer(tx, out rx);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && rx != null)
            {
                SetResult("写入完成 (" + tx.Length + " B)\r\n发送: " + HexString(tx) +
                    "\r\n同时收到 RX: " + HexString(rx) + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendMasterTxn("WRITE", HexString(tx), HexString(rx),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("写入失败: " + reason);
                AppendMasterTxn("WRITE", HexString(tx), "--", "FAIL: " + reason);
            }
        }

        private void DoMasterRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            string error;
            int length;
            if (!ParseLength(_readLenBox.Text, out length, out error))
            {
                SetResult("输入错误: " + error);
                AppendMasterTxn("READ", "--", "--", "输入错误: " + error);
                return;
            }
            byte[] tx = new byte[length];
            for (int index = 0; index < length; index++)
            {
                tx[index] = 0xFF;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] rx;
            byte status = _mfb.SpiMasterXfer(tx, out rx);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && rx != null)
            {
                SetResult(FormatResult(rx) + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendMasterTxn("READ", length + " B 0xFF", HexString(rx),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("读取失败: " + reason);
                AppendMasterTxn("READ", length + " B 0xFF", "--", "FAIL: " + reason);
            }
        }

        private void DoMasterXfer()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte[] tx;
            string error;
            if (!ParseHexBytes(_txBox.Text, out tx, out error))
            {
                SetResult("输入错误: " + error);
                AppendMasterTxn("XFER", "--", "--", "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] rx;
            byte status = _mfb.SpiMasterXfer(tx, out rx);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && rx != null)
            {
                SetResult("全双工完成 (" + tx.Length + " B)\r\nTX: " + HexString(tx) +
                    "\r\nRX: " + HexString(rx) + "\r\nASCII: " + AsciiString(rx) +
                    "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendMasterTxn("XFER", HexString(tx), HexString(rx),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("全双工失败: " + reason);
                AppendMasterTxn("XFER", HexString(tx), "--", "FAIL: " + reason);
            }
        }

        // ================= 从机操作 =================

        private void UpdateSlaveTx()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte[] data;
            string error;
            if (!ParseHexBytes(_slaveTxBox.Text, out data, out error))
            {
                AppendActiveLog("应答数据错误: " + error);
                return;
            }
            byte status = _mfb.SpiSlaveSetTx(data);
            if (status != MfbProtocol.StatusOk)
            {
                AppendActiveLog("更新应答数据失败: " + MfbProtocol.StatusText(status));
                return;
            }
            AppendActiveLog("应答数据已更新 (" + data.Length + " B): " + HexString(data));
            RefreshState();
        }

        private void OnSlaveRegEdited(int index, byte value)
        {
            if (!EnsureReady())
            {
                return;
            }
            byte status = _mfb.SpiSlaveSetMem((byte)index, new byte[] { value });
            if (status != MfbProtocol.StatusOk)
            {
                AppendActiveLog(string.Format("写寄存器 0x{0:X2} 失败: {1}",
                    index, MfbProtocol.StatusText(status)));
            }
        }

        private void RefreshSlaveRegs()
        {
            if (!EnsureReady() || _role != MfbProtocol.SpiRoleSlave ||
                _slaveMode != MfbProtocol.SpiSlaveModeReg)
            {
                return;
            }
            byte[] data;
            byte status = _mfb.SpiSlaveGetMem(out data);
            if (status == MfbProtocol.StatusOk && data != null)
            {
                _slaveRegGrid.LoadValues(data);
            }
        }

        private void UpdateSlaveModeUi()
        {
            if (_slaveTxTitleLabel == null)
            {
                return;
            }
            if (_slaveMode == MfbProtocol.SpiSlaveModeReg)
            {
                _slaveTxTitleLabel.Text = "寄存器文件（64 B · 命令 byte0: bit7=R/W, bits6..0=地址；读需 1 字节哑元）";
                _slaveTxBox.Visible = false;
                _slaveRegGrid.Visible = true;
                _slaveTxButton.Visible = false;
                _regRefreshButton.Visible = true;
            }
            else
            {
                _slaveTxTitleLabel.Text = "应答数据（CS 帧内从第 0 字节起，HEX，≤64 字节）";
                _slaveTxBox.Visible = true;
                _slaveRegGrid.Visible = false;
                _slaveTxButton.Visible = true;
                _regRefreshButton.Visible = false;
            }
        }

        private void ClearSlaveRx()
        {
            _slaveRxBox.Clear();
            _pendingRxValid = false;
            _pendingRxData = null;
            _slaveLastRxLen = 0;
            _slaveRxTotal = 0;
            if (EnsureReady())
            {
                _mfb.SpiSlaveClearRx();
                RefreshState();
            }
        }

        private void OnSpiEventReceived(SpiEvent spiEvent)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<SpiEvent>(OnSpiEventReceived), spiEvent);
                return;
            }
            if (spiEvent == null)
            {
                return;
            }

            byte[] data = spiEvent.Data ?? new byte[0];
            switch (spiEvent.EventType)
            {
                case MfbProtocol.SpiEventRxDone:
                    _slaveLastRxLen = data.Length;
                    _slaveRxTotal += data.Length;
                    _pendingRxValid = true;
                    _pendingRxData = data;
                    AppendLogLine(_slaveRxBox, string.Format("[{0}] RX {1} B: {2}",
                        DateTime.Now.ToString("HH:mm:ss.fff"), data.Length, HexString(data)));
                    RefreshState();
                    break;

                case MfbProtocol.SpiEventTxDone:
                    if (_pendingRxValid && _pendingRxData != null)
                    {
                        AppendSlaveTxn("XFER", _pendingRxData, data);
                        _pendingRxValid = false;
                        _pendingRxData = null;
                    }
                    else
                    {
                        AppendSlaveTxn("TX", new byte[0], data);
                    }
                    RefreshState();
                    break;

                case MfbProtocol.SpiEventError:
                    AppendActiveLog("ERROR 溢出或总线错误");
                    RefreshState();
                    break;

                default:
                    AppendActiveLog("EVENT " + spiEvent.EventType.ToString());
                    break;
            }
        }

        // ================= 器件模板（主机） =================

        private void UpdateMasterModeUi()
        {
            if (_leftHost == null || _deviceCombo == null)
            {
                return;
            }
            bool device = (_deviceCombo.SelectedIndex == 1);
            _rawPanel.Visible = !device;
            _w25qPanel.Visible = device;
            if (device)
            {
                _w25qPanel.BringToFront();
            }
            else
            {
                _rawPanel.BringToFront();
            }
        }

        private Panel CreateW25qCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Surface;
            body.ColumnCount = 1;
            body.RowCount = 5;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(body);

            Label title;
            Panel header = CreateCardTitleBar("器件模板 · W25Qxx SPI Flash", Theme.Accent, out title);
            body.Controls.Add(header, 0, 0);

            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill;
            row1.BackColor = Theme.Surface;
            row1.FlowDirection = FlowDirection.LeftToRight;
            row1.WrapContents = false;
            row1.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row1, 0, 1);
            row1.Controls.Add(CreateFieldLabel("起始地址(HEX, 24-bit)"));
            _w25qAddrBox = CreateInputBox("000000", 96);
            row1.Controls.Add(_w25qAddrBox);
            row1.Controls.Add(CreateFieldLabel("读长度"));
            _w25qLenBox = CreateInputBox("16", 44);
            row1.Controls.Add(_w25qLenBox);
            _w25qJedecButton = new FlatButton();
            _w25qJedecButton.Text = "读 JEDEC ID";
            _w25qJedecButton.Size = new Size(104, 28);
            _w25qJedecButton.Margin = new Padding(0, 0, 8, 0);
            _w25qJedecButton.Click += delegate { DoW25qJedecId(); };
            row1.Controls.Add(_w25qJedecButton);
            _w25qStatusButton = new FlatButton();
            _w25qStatusButton.Text = "读状态";
            _w25qStatusButton.Size = new Size(70, 28);
            _w25qStatusButton.Margin = new Padding(0, 0, 8, 0);
            _w25qStatusButton.Click += delegate { DoW25qStatus(); };
            row1.Controls.Add(_w25qStatusButton);
            _w25qReadButton = new FlatButton();
            _w25qReadButton.Text = "读数据";
            _w25qReadButton.ButtonStyle = FlatButtonStyle.Primary;
            _w25qReadButton.Size = new Size(76, 28);
            _w25qReadButton.Margin = new Padding(0, 0, 0, 0);
            _w25qReadButton.Click += delegate { DoW25qRead(); };
            row1.Controls.Add(_w25qReadButton);

            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.BackColor = Theme.Surface;
            row2.FlowDirection = FlowDirection.LeftToRight;
            row2.WrapContents = false;
            row2.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row2, 0, 2);
            row2.Controls.Add(CreateFieldLabel("写入数据(HEX，≤1024B)"));
            _w25qDataBox = CreateInputBox("01 02 03 04", 320);
            row2.Controls.Add(_w25qDataBox);

            FlowLayoutPanel row3 = new FlowLayoutPanel();
            row3.Dock = DockStyle.Fill;
            row3.BackColor = Theme.Surface;
            row3.FlowDirection = FlowDirection.LeftToRight;
            row3.WrapContents = false;
            row3.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row3, 0, 3);
            _w25qWriteButton = new FlatButton();
            _w25qWriteButton.Text = "写数据（页编程，写前需先擦除）";
            _w25qWriteButton.ButtonStyle = FlatButtonStyle.Primary;
            _w25qWriteButton.Size = new Size(216, 28);
            _w25qWriteButton.Margin = new Padding(0, 0, 8, 0);
            _w25qWriteButton.Click += delegate { DoW25qWrite(); };
            row3.Controls.Add(_w25qWriteButton);
            _w25qEraseButton = new FlatButton();
            _w25qEraseButton.Text = "擦除扇区 4KB";
            _w25qEraseButton.Size = new Size(104, 28);
            _w25qEraseButton.Margin = new Padding(0, 0, 0, 0);
            _w25qEraseButton.Click += delegate { DoW25qErase(); };
            row3.Controls.Add(_w25qEraseButton);

            Panel resultWrapper = new Panel();
            resultWrapper.Dock = DockStyle.Fill;
            resultWrapper.BackColor = Theme.SurfaceAlt;
            resultWrapper.Margin = new Padding(0, 4, 0, 0);
            resultWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(resultWrapper, 0, 4);
            _w25qResultBox = new TextBox();
            _w25qResultBox.Dock = DockStyle.Fill;
            _w25qResultBox.Multiline = true;
            _w25qResultBox.ReadOnly = true;
            _w25qResultBox.BorderStyle = BorderStyle.None;
            _w25qResultBox.BackColor = Theme.SurfaceAlt;
            _w25qResultBox.ForeColor = Theme.SurfaceText;
            _w25qResultBox.Font = Theme.MonoFont;
            _w25qResultBox.ScrollBars = ScrollBars.Vertical;
            resultWrapper.Controls.Add(_w25qResultBox);

            return card;
        }

        private void DoW25qJedecId()
        {
            if (!EnsureReady())
            {
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte[] id;
            byte status = DeviceTemplates.W25qReadJedecId(_mfb, out id);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && id != null)
            {
                _w25qResultBox.Text = string.Format(
                    "JEDEC ID: {0}  (manufacturer=0x{1:X2}, type=0x{2:X2}, capacity=0x{3:X2})\r\n耗时 {4} ms",
                    HexString(id), id[0], id[1], id[2], watch.ElapsedMilliseconds);
                AppendDeviceSpiTxn("FLASH_ID", "—", "9F 00 00 00 -> " + HexString(id),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _w25qResultBox.Text = "读取 JEDEC ID 失败: " + reason;
                AppendDeviceSpiTxn("FLASH_ID", "—", "9F 00 00 00", "FAIL: " + reason);
            }
        }

        private void DoW25qStatus()
        {
            if (!EnsureReady())
            {
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte statusReg;
            byte status = DeviceTemplates.W25qReadStatus(_mfb, out statusReg);
            watch.Stop();
            if (status == MfbProtocol.StatusOk)
            {
                _w25qResultBox.Text = string.Format(
                    "状态寄存器 1: 0x{0:X2}  BUSY={1}  WEL={2}\r\n耗时 {3} ms",
                    statusReg, (statusReg & 0x01) != 0 ? 1 : 0,
                    (statusReg & 0x02) != 0 ? 1 : 0, watch.ElapsedMilliseconds);
                AppendDeviceSpiTxn("FLASH_ST", "—", string.Format("05 00 -> 0x{0:X2}", statusReg),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _w25qResultBox.Text = "读取状态失败: " + reason;
                AppendDeviceSpiTxn("FLASH_ST", "—", "05 00", "FAIL: " + reason);
            }
        }

        private void DoW25qRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            int address;
            int length;
            string error;
            if (!ParseHexInt(_w25qAddrBox.Text, 0xFFFFFF, out address, out error) ||
                !ParseLengthRange(_w25qLenBox.Text, 1, 4096, out length, out error))
            {
                _w25qResultBox.Text = "输入错误: " + error;
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = DeviceTemplates.W25qReadData(_mfb, (uint)address, length, out data);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && data != null)
            {
                _w25qResultBox.Text = string.Format("地址 0x{0:X6}，{1} B，耗时 {2} ms\r\n{3}",
                    address, data.Length, watch.ElapsedMilliseconds, FormatResult(data));
                AppendDeviceSpiTxn("FLASH_RD", "—",
                    string.Format("0x{0:X6} -> {1} B", address, length),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _w25qResultBox.Text = "读取失败: " + reason;
                AppendDeviceSpiTxn("FLASH_RD", "—",
                    string.Format("0x{0:X6} -> {1} B", address, length),
                    "FAIL: " + reason);
            }
        }

        private void DoW25qWrite()
        {
            if (!EnsureReady())
            {
                return;
            }
            int address;
            byte[] data;
            string error;
            if (!ParseHexInt(_w25qAddrBox.Text, 0xFFFFFF, out address, out error) ||
                !ParseHexBytesMax(_w25qDataBox.Text, 1024, out data, out error))
            {
                _w25qResultBox.Text = "输入错误: " + error;
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            int pages;
            byte status = DeviceTemplates.W25qWriteData(_mfb, (uint)address, data, out pages);
            watch.Stop();
            if (status == MfbProtocol.StatusOk)
            {
                _w25qResultBox.Text = string.Format("页编程完成: 地址 0x{0:X6}，{1} B，{2} 页，耗时 {3} ms",
                    address, data.Length, pages, watch.ElapsedMilliseconds);
                AppendDeviceSpiTxn("FLASH_WR", "—",
                    string.Format("0x{0:X6} <- {1} B ({2} 页)", address, data.Length, pages),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _w25qResultBox.Text = string.Format("写入失败（已完成 {0} 页）: {1}", pages, reason);
                AppendDeviceSpiTxn("FLASH_WR", "—",
                    string.Format("0x{0:X6} <- {1} B", address, data.Length),
                    "FAIL: " + reason);
            }
        }

        private void DoW25qErase()
        {
            if (!EnsureReady())
            {
                return;
            }
            int address;
            string error;
            if (!ParseHexInt(_w25qAddrBox.Text, 0xFFFFFF, out address, out error))
            {
                _w25qResultBox.Text = "输入错误: " + error;
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte statusReg;
            byte status = DeviceTemplates.W25qSectorErase(_mfb, (uint)address, out statusReg);
            watch.Stop();
            if (status == MfbProtocol.StatusOk)
            {
                _w25qResultBox.Text = string.Format("扇区擦除完成: 地址 0x{0:X6}，耗时 {1} ms，状态 0x{2:X2}",
                    address, watch.ElapsedMilliseconds, statusReg);
                AppendDeviceSpiTxn("FLASH_ER", "—",
                    string.Format("sector 0x{0:X6}", address),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _w25qResultBox.Text = "擦除失败: " + reason;
                AppendDeviceSpiTxn("FLASH_ER", "—",
                    string.Format("sector 0x{0:X6}", address),
                    "FAIL: " + reason);
            }
        }

        private void AppendDeviceSpiTxn(string operation, string target, string data, string result)
        {
            string line = string.Format("[{0}] {1,-8} {2,-4} {3}  {4}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation, target, data, result);
            AppendLogLine(_txnLogBox, line);
        }

        // ================= 日志 / 工具 =================

        private void AppendActiveLog(string text)
        {
            RichTextBox box = (_role == MfbProtocol.SpiRoleSlave) ? _eventLogBox : _txnLogBox;
            AppendLogLine(box, string.Format("[{0}] {1}",
                DateTime.Now.ToString("HH:mm:ss.fff"), text));
        }

        private static void AppendLogLine(RichTextBox box, string line)
        {
            box.AppendText(line + Environment.NewLine);
            box.SelectionStart = box.TextLength;
            box.ScrollToCaret();
        }

        private void AppendMasterTxn(string operation, string txText, string rxText, string result)
        {
            string line = string.Format("[{0}] {1,-5} tx: {2} -> rx: {3}  {4}{5}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation, txText, rxText, result,
                Environment.NewLine);
            AppendLogLine(_txnLogBox, line);
        }

        private void AppendSlaveTxn(string operation, byte[] rxData, byte[] txData)
        {
            string line = string.Format("[{0}] {1,-5} rx({2}B): {3} -> tx({4}B): {5}{6}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation,
                rxData == null ? 0 : rxData.Length, HexString(rxData),
                txData == null ? 0 : txData.Length, HexString(txData),
                Environment.NewLine);
            AppendLogLine(_eventLogBox, line);
        }

        private void SetResult(string text)
        {
            _resultBox.Text = text;
        }

        private static bool ParseLength(string text, out int length, out string error)
        {
            return ParseLengthRange(text, 1, 64, out length, out error);
        }

        private static bool ParseLengthRange(string text, int min, int max,
            out int length, out string error)
        {
            length = 0;
            error = string.Empty;
            if (!int.TryParse((text ?? string.Empty).Trim(), out length) ||
                length < min || length > max)
            {
                error = string.Format("长度无效（{0}-{1}）", min, max);
                return false;
            }
            return true;
        }

        private static bool ParseHexInt(string text, int max, out int value, out string error)
        {
            value = 0;
            error = string.Empty;
            string raw = (text ?? string.Empty).Trim();
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                raw = raw.Substring(2);
            }
            int parsed;
            if (raw.Length == 0 || raw.Length > 6 ||
                !int.TryParse(raw, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out parsed) ||
                parsed < 0 || parsed > max)
            {
                error = "地址无效（HEX 24-bit）";
                return false;
            }
            value = parsed;
            return true;
        }

        private static bool ParseHexBytes(string text, out byte[] data, out string error)
        {
            return ParseHexBytesMax(text, 64, out data, out error);
        }

        private static bool ParseHexBytesMax(string text, int maxCount,
            out byte[] data, out string error)
        {
            data = null;
            error = string.Empty;
            string raw = text ?? string.Empty;
            string[] tokens = raw.Split(new char[] { ' ', '\t', '\r', '\n', ',' },
                StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                error = "数据不能为空";
                return false;
            }
            if (tokens.Length > maxCount)
            {
                error = "数据超过 " + maxCount + " 字节";
                return false;
            }
            byte[] result = new byte[tokens.Length];
            for (int index = 0; index < tokens.Length; index++)
            {
                string token = tokens[index];
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    token = token.Substring(2);
                }
                byte value;
                if (token.Length == 0 || token.Length > 2 ||
                    !byte.TryParse(token, NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out value))
                {
                    error = "HEX 格式错误: " + tokens[index];
                    return false;
                }
                result[index] = value;
            }
            data = result;
            return true;
        }

        private static string HexString(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return string.Empty;
            }
            StringBuilder builder = new StringBuilder(data.Length * 3);
            for (int index = 0; index < data.Length; index++)
            {
                if (index > 0)
                {
                    builder.Append(' ');
                }
                builder.Append(data[index].ToString("X2"));
            }
            return builder.ToString();
        }

        private static string AsciiString(byte[] data)
        {
            if (data == null)
            {
                return string.Empty;
            }
            StringBuilder builder = new StringBuilder(data.Length);
            for (int index = 0; index < data.Length; index++)
            {
                byte value = data[index];
                builder.Append((value >= 0x20 && value <= 0x7E) ? (char)value : '.');
            }
            return builder.ToString();
        }

        private static string FormatResult(byte[] data)
        {
            return "HEX: " + HexString(data) + "\r\nASCII: " + AsciiString(data);
        }
    }
}
