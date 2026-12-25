using System;
using System.Collections.Generic;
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
    /// USB-I2C 页：支持上位机运行时切换主机 / 从机模式。
    /// 主机模式：总线扫描、写、读、写后读、事务记录；
    /// 从机模式：地址设置、接收数据显示、应答数据下发、事件记录。
    /// </summary>
    public class I2cPage : UserControl
    {
        private readonly MfbClient _mfb;

        private Panel _headerPanel;
        private StatusPill _pagePill;
        private FlatButton _masterRoleButton;
        private FlatButton _slaveRoleButton;
        private ComboBox _speedCombo;
        private Label _ownAddrLabel;
        private TextBox _ownAddrBox;
        private FlatButton _applyConfigButton;

        private Panel _masterPanel;
        private Panel _slavePanel;

        // ---- Master ----
        private FlatButton _scanButton;
        private FlowLayoutPanel _scanResultsPanel;
        private TextBox _targetAddrBox;
        private TextBox _regAddrBox;
        private TextBox _writeDataBox;
        private TextBox _readLenBox;
        private TextBox _resultBox;
        private FlatButton _writeButton;
        private FlatButton _readButton;
        private FlatButton _writeReadButton;
        private RichTextBox _txnLogBox;
        private Label _stateLabel;

        // ---- Slave ----
        private Label _slaveStatusLabel;
        private RichTextBox _slaveRxBox;
        private RegisterGrid _slaveRegGrid;
        private FlatButton _regRefreshButton;
        private FlatButton _slaveRxClearButton;
        private RichTextBox _eventLogBox;

        private const int SlaveTxnFlushMs = 40;

        private readonly Timer _slaveTxnTimer;

        private byte _role = MfbProtocol.I2cRoleMaster;
        private int _slaveRxTotal;
        private int _slaveLastRxLen;

        // ---- 主机器件模板 ----
        private Label _deviceLabel;
        private ComboBox _deviceCombo;
        private Panel _leftHost;
        private Panel _rawPanel;
        private Panel _eepromPanel;
        private Panel _bqPanel;
        private TextBox _eepAddrBox;
        private ComboBox _eepWidthCombo;
        private TextBox _eepPageBox;
        private TextBox _eepStartBox;
        private TextBox _eepLenBox;
        private TextBox _eepDataBox;
        private TextBox _eepromResultBox;
        private FlatButton _eepromReadButton;
        private FlatButton _eepromWriteButton;
        private TextBox _bqAddrBox;
        private TextBox _bqRegBox;
        private TextBox _bqLenBox;
        private TextBox _bqDataBox;
        private TextBox _bqResultBox;
        private DarkCheckBox _bqWriteAllow;
        private FlatButton _bqReadButton;
        private FlatButton _bqWriteButton;

        // 从机事务聚合：ADDR_WRITE/RX_DONE/ADDR_READ/TX_DONE 合成一条记录
        private bool _slaveTxnPending;
        private bool _slaveTxnCombined;
        private byte _slaveTxnAddr;
        private int _slaveTxnWriteMs;
        private DateTime _slaveTxnStart;
        private byte[] _slaveTxnWriteData;

        public I2cPage(MfbClient mfb)
        {
            _mfb = mfb;

            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            _slaveTxnTimer = new Timer();
            _slaveTxnTimer.Interval = SlaveTxnFlushMs;
            _slaveTxnTimer.Tick += OnSlaveTxnTimerTick;

            BuildLayout();

            _mfb.InfoChanged += OnMfbInfoChanged;
            _mfb.I2cEventReceived += OnI2cEventReceived;

            UpdateEnableState(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _slaveTxnTimer.Stop();
                _slaveTxnTimer.Dispose();
                _mfb.InfoChanged -= OnMfbInfoChanged;
                _mfb.I2cEventReceived -= OnI2cEventReceived;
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

            Label title = CreateLabel("USB-I2C", Theme.TitleFont, Theme.SurfaceText, Theme.Background);
            title.Location = new Point(0, 0);

            Label subtitle = CreateLabel(
                "USB ↔ I2C1 · PB6 (SCL) / PB7 (SDA) · 板载 4.7 kΩ 上拉 · 100 / 400 kHz",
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
                ChangeRole(MfbProtocol.I2cRoleMaster);
            };
            flow.Controls.Add(_masterRoleButton);

            _slaveRoleButton = new FlatButton();
            _slaveRoleButton.Text = "从机";
            _slaveRoleButton.Size = new Size(64, 28);
            _slaveRoleButton.Margin = new Padding(0, 0, 14, 0);
            _slaveRoleButton.Click += delegate
            {
                ChangeRole(MfbProtocol.I2cRoleSlave);
            };
            flow.Controls.Add(_slaveRoleButton);

            flow.Controls.Add(CreateFieldLabel("速率"));
            _speedCombo = new ComboBox();
            _speedCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _speedCombo.FlatStyle = FlatStyle.Flat;
            _speedCombo.BackColor = Theme.SurfaceAlt;
            _speedCombo.ForeColor = Theme.SurfaceText;
            _speedCombo.Font = Theme.BaseFont;
            _speedCombo.Width = 96;
            _speedCombo.Margin = new Padding(0, 0, 14, 0);
            _speedCombo.Items.AddRange(new object[] { "100 kHz", "400 kHz" });
            _speedCombo.SelectedIndex = 1;
            flow.Controls.Add(_speedCombo);

            _ownAddrLabel = CreateFieldLabel("本机地址");
            flow.Controls.Add(_ownAddrLabel);
            _ownAddrBox = CreateInputBox("0x30", 64);
            _ownAddrBox.Margin = new Padding(0, 0, 10, 0);
            flow.Controls.Add(_ownAddrBox);

            _deviceLabel = CreateFieldLabel("功能");
            flow.Controls.Add(_deviceLabel);
            _deviceCombo = new ComboBox();
            _deviceCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _deviceCombo.FlatStyle = FlatStyle.Flat;
            _deviceCombo.BackColor = Theme.SurfaceAlt;
            _deviceCombo.ForeColor = Theme.SurfaceText;
            _deviceCombo.Font = Theme.BaseFont;
            _deviceCombo.Width = 176;
            _deviceCombo.Margin = new Padding(0, 0, 10, 0);
            _deviceCombo.Items.AddRange(new object[] { "原始调试", "器件: AT24Cxx EEPROM", "器件: BQ76952 AFE" });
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
            left.RowCount = 2;
            left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 31F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 69F));
            left.Controls.Add(CreateScanCard(), 0, 0);

            _leftHost = new Panel();
            _leftHost.Dock = DockStyle.Fill;
            _leftHost.BackColor = Theme.Background;
            _rawPanel = CreateTransactionCard();
            _rawPanel.Dock = DockStyle.Fill;
            _eepromPanel = CreateEepromCard();
            _eepromPanel.Dock = DockStyle.Fill;
            _eepromPanel.Visible = false;
            _bqPanel = CreateBqCard();
            _bqPanel.Dock = DockStyle.Fill;
            _bqPanel.Visible = false;
            _leftHost.Controls.Add(_rawPanel);
            _leftHost.Controls.Add(_eepromPanel);
            _leftHost.Controls.Add(_bqPanel);
            left.Controls.Add(_leftHost, 0, 1);
            panel.Controls.Add(left, 0, 0);

            TableLayoutPanel right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Theme.Background;
            right.Margin = new Padding(0);
            right.ColumnCount = 1;
            right.RowCount = 2;
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 27F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 73F));
            right.Controls.Add(CreateStateCard(), 0, 0);
            right.Controls.Add(CreateLogCard("事务记录", out _txnLogBox, Theme.Accent), 0, 1);
            panel.Controls.Add(right, 1, 0);

            return panel;
        }

        private CardPanel CreateScanCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);

            Label title;
            Panel header = CreateCardTitleBar("总线扫描  (0x08 - 0x77)", Theme.Accent, out title);

            _scanButton = new FlatButton();
            _scanButton.Text = "扫描总线";
            _scanButton.Size = new Size(88, 24);
            _scanButton.Dock = DockStyle.Right;
            _scanButton.Click += delegate
            {
                ScanBus();
            };
            header.Controls.Add(_scanButton);

            _scanResultsPanel = new FlowLayoutPanel();
            _scanResultsPanel.Dock = DockStyle.Fill;
            _scanResultsPanel.BackColor = Theme.Surface;
            _scanResultsPanel.FlowDirection = FlowDirection.LeftToRight;
            _scanResultsPanel.WrapContents = true;
            _scanResultsPanel.AutoScroll = true;
            _scanResultsPanel.Padding = new Padding(0, 6, 0, 0);

            Label hint = CreateLabel("点击扫描总线查找设备", Theme.SmallFont,
                Theme.SurfaceTextDim, Theme.Surface);
            hint.Margin = new Padding(0, 2, 0, 0);
            _scanResultsPanel.Controls.Add(hint);

            card.Controls.Add(_scanResultsPanel);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateTransactionCard()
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
            Panel header = CreateCardTitleBar("读写事务", Theme.Accent, out title);
            body.Controls.Add(header, 0, 0);

            FlowLayoutPanel fields = new FlowLayoutPanel();
            fields.Dock = DockStyle.Fill;
            fields.BackColor = Theme.Surface;
            fields.FlowDirection = FlowDirection.LeftToRight;
            fields.WrapContents = false;
            fields.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(fields, 0, 1);

            fields.Controls.Add(CreateFieldLabel("目标地址"));
            _targetAddrBox = CreateInputBox("0x50", 64);
            fields.Controls.Add(_targetAddrBox);
            fields.Controls.Add(CreateFieldLabel("寄存器地址(HEX)"));
            _regAddrBox = CreateInputBox("00", 96);
            fields.Controls.Add(_regAddrBox);
            fields.Controls.Add(CreateFieldLabel("读长度"));
            _readLenBox = CreateInputBox("1", 44);
            _readLenBox.Margin = new Padding(0, 0, 0, 0);
            fields.Controls.Add(_readLenBox);

            FlowLayoutPanel writeFields = new FlowLayoutPanel();
            writeFields.Dock = DockStyle.Fill;
            writeFields.BackColor = Theme.Surface;
            writeFields.FlowDirection = FlowDirection.LeftToRight;
            writeFields.WrapContents = false;
            writeFields.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(writeFields, 0, 2);

            writeFields.Controls.Add(CreateFieldLabel("写入数据(HEX)"));
            _writeDataBox = CreateInputBox("00", 220);
            _writeDataBox.Margin = new Padding(0, 3, 0, 0);
            writeFields.Controls.Add(_writeDataBox);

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
            _readButton.Text = "读";
            _readButton.Size = new Size(64, 28);
            _readButton.Margin = new Padding(0, 0, 8, 0);
            _readButton.Click += delegate { DoMasterRead(); };
            buttons.Controls.Add(_readButton);

            _writeReadButton = new FlatButton();
            _writeReadButton.Text = "写后读";
            _writeReadButton.ButtonStyle = FlatButtonStyle.Primary;
            _writeReadButton.Size = new Size(76, 28);
            _writeReadButton.Margin = new Padding(0, 0, 0, 0);
            _writeReadButton.Click += delegate { DoMasterWriteRead(); };
            buttons.Controls.Add(_writeReadButton);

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
            Panel header = CreateCardTitleBar("I2C 状态", Theme.Accent, out title);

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
            Panel header = CreateCardTitleBar("接收数据（主机写入）", Theme.Green, out title);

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

            Label title;
            Panel header = CreateCardTitleBar("寄存器文件（64 B · 8 位指针，写后自增）", Theme.Green, out title);

            _regRefreshButton = new FlatButton();
            _regRefreshButton.Text = "刷新";
            _regRefreshButton.Size = new Size(56, 24);
            _regRefreshButton.Dock = DockStyle.Right;
            _regRefreshButton.Click += delegate
            {
                RefreshSlaveRegs();
            };
            header.Controls.Add(_regRefreshButton);

            Panel wrapper = new Panel();
            wrapper.Dock = DockStyle.Fill;
            wrapper.BackColor = Theme.SurfaceAlt;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(0);

            _slaveRegGrid = new RegisterGrid();
            _slaveRegGrid.Dock = DockStyle.Fill;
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
                   info.ActiveMode == MfbProtocol.ModeI2c;
        }

        private void OnMfbInfoChanged(MfbInfo info)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<MfbInfo>(OnMfbInfoChanged), info);
                return;
            }
            UpdateEnableState(info);
            if (info != null && info.ActiveMode == MfbProtocol.ModeI2c)
            {
                RefreshState();
            }
        }

        private void UpdateEnableState(MfbInfo info)
        {
            bool connected = _mfb.IsProtocolAvailable && info != null;
            bool i2cMode = connected && info.ActiveMode == MfbProtocol.ModeI2c;

            if (!connected)
            {
                SetPill("未连接", Theme.TextDim, Theme.TextMuted, Theme.PanelAlt, Theme.Border);
            }
            else if (!i2cMode)
            {
                SetPill("当前模式：" + MfbProtocol.ModeName(info.ActiveMode) +
                        "（请点击顶部「模式」切到 I2C）", Theme.Yellow, Theme.Yellow,
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.10F),
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.40F));
            }
            else
            {
                UpdateRolePill();
            }

            _masterRoleButton.Enabled = i2cMode;
            _slaveRoleButton.Enabled = i2cMode;
            _speedCombo.Enabled = i2cMode;
            bool showOwnAddr = (_role == MfbProtocol.I2cRoleSlave);
            _ownAddrLabel.Visible = showOwnAddr;
            _ownAddrBox.Visible = showOwnAddr;
            _ownAddrBox.Enabled = i2cMode && showOwnAddr;
            _applyConfigButton.Enabled = i2cMode;

            _masterPanel.Visible = (_role == MfbProtocol.I2cRoleMaster);
            _slavePanel.Visible = (_role == MfbProtocol.I2cRoleSlave);
            _scanButton.Enabled = i2cMode;
            _writeButton.Enabled = i2cMode;
            _readButton.Enabled = i2cMode;
            _writeReadButton.Enabled = i2cMode;
            _regRefreshButton.Enabled = i2cMode;
            _slaveRxClearButton.Enabled = i2cMode;
            bool showDevice = (_role == MfbProtocol.I2cRoleMaster);
            _deviceLabel.Visible = showDevice;
            _deviceCombo.Visible = showDevice;
            _deviceCombo.Enabled = i2cMode && showDevice;
            _eepromReadButton.Enabled = i2cMode;
            _eepromWriteButton.Enabled = i2cMode;
            _bqReadButton.Enabled = i2cMode;
            _bqWriteButton.Enabled = i2cMode;

            UpdateRoleButtons();
            UpdateMasterModeUi();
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
            if (_role == MfbProtocol.I2cRoleMaster)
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
                (_role == MfbProtocol.I2cRoleMaster) ? FlatButtonStyle.Primary : FlatButtonStyle.Default;
            _slaveRoleButton.ButtonStyle =
                (_role == MfbProtocol.I2cRoleSlave) ? FlatButtonStyle.Primary : FlatButtonStyle.Default;
        }

        private void RefreshState()
        {
            I2cState state;
            byte status = _mfb.I2cGetState(out state);
            if (status != MfbProtocol.StatusOk || state == null)
            {
                _stateLabel.Text = "读取 I2C 状态失败: " + MfbProtocol.StatusText(status);
                return;
            }
            _role = state.Role;
            _speedCombo.SelectedIndex = (state.SpeedCode == MfbProtocol.I2cSpeed100K) ? 0 : 1;
            _ownAddrBox.Text = "0x" + state.OwnAddr7.ToString("X2");
            UpdateEnableState(_mfb.Info);
            UpdateStateLabels(state);
            if (state.Role == MfbProtocol.I2cRoleSlave)
            {
                RefreshSlaveRegs();
            }
        }

        private void UpdateStateLabels(I2cState state)
        {
            if (state == null)
            {
                return;
            }
            string roleName = (state.Role == MfbProtocol.I2cRoleMaster) ? "主机 (Master)" : "从机 (Slave)";
            string speedName = (state.SpeedCode == MfbProtocol.I2cSpeed100K) ? "100 kHz" : "400 kHz";
            if (state.Role == MfbProtocol.I2cRoleMaster)
            {
                _stateLabel.Text = string.Format(
                    "角色: {0}\r\n速率: {1}\r\n最近错误: {2}",
                    roleName, speedName,
                    MfbProtocol.StatusText(state.LastError));
            }
            else
            {
                _stateLabel.Text = string.Format(
                    "角色: {0}\r\n速率: {1}\r\n本机地址: 0x{2:X2}\r\n监听中: {3}\r\n最近错误: {4}",
                    roleName, speedName, state.OwnAddr7,
                    state.Listening != 0 ? "是" : "否",
                    MfbProtocol.StatusText(state.LastError));
            }

            _slaveStatusLabel.Text = string.Format(
                "本机地址: 0x{0:X2}  ·  速率: {1}\r\n监听状态: {2}\r\n最近接收: {3} B  ·  累计: {4} B\r\n寄存器: 64 B · 8 位指针（STOP 复位）",
                state.OwnAddr7, speedName,
                state.Listening != 0 ? "监听中" : "未监听",
                _slaveLastRxLen, _slaveRxTotal);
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
            byte status = _mfb.I2cSetRole(role);
            if (status != MfbProtocol.StatusOk)
            {
                _role = oldRole;
                UpdateEnableState(_mfb.Info);
                AppendEventLine("切换角色失败: " + MfbProtocol.StatusText(status));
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
            byte speedCode = (_speedCombo.SelectedIndex == 0)
                ? MfbProtocol.I2cSpeed100K : MfbProtocol.I2cSpeed400K;
            byte ownAddr;
            string error;
            if (!ParseAddr7(_ownAddrBox.Text, out ownAddr, out error))
            {
                AppendEventLine("应用配置失败: " + error);
                return;
            }
            byte status = _mfb.I2cSetConfig(speedCode, ownAddr);
            if (status != MfbProtocol.StatusOk)
            {
                AppendEventLine("应用配置失败: " + MfbProtocol.StatusText(status));
                return;
            }
            RefreshState();
        }

        // ================= 主机操作 =================

        private void ScanBus()
        {
            if (!EnsureReady())
            {
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte[] bitmap;
            byte status = _mfb.I2cScan(0x08, 0x77, out bitmap);
            watch.Stop();

            _scanResultsPanel.Controls.Clear();
            if (status != MfbProtocol.StatusOk || bitmap == null)
            {
                string message = "扫描失败: " + MfbProtocol.StatusText(status);
                Label fail = CreateLabel(message, Theme.SmallFont, Theme.Red, Theme.Surface);
                fail.Margin = new Padding(0, 2, 0, 0);
                _scanResultsPanel.Controls.Add(fail);
                AppendTxn("SCAN", "--", "--", message);
                return;
            }

            List<int> found = new List<int>();
            for (int addr = 0x08; addr <= 0x77; addr++)
            {
                int offset = addr - 0x08;
                if ((bitmap[offset >> 3] & (1 << (offset & 7))) != 0)
                {
                    found.Add(addr);
                }
            }

            if (found.Count == 0)
            {
                Label none = CreateLabel("总线上未发现设备（0x08 - 0x77）",
                    Theme.SmallFont, Theme.SurfaceTextDim, Theme.Surface);
                none.Margin = new Padding(0, 2, 0, 0);
                _scanResultsPanel.Controls.Add(none);
            }
            else
            {
                float scale = UiUtils.GetScale(this);
                Label count = CreateLabel(string.Format("发现 {0} 个设备:", found.Count),
                    Theme.SmallFont, Theme.SurfaceText, Theme.Surface);
                count.Margin = new Padding(0, 2, 8, 0);
                _scanResultsPanel.Controls.Add(count);

                for (int index = 0; index < found.Count; index++)
                {
                    int addressValue = found[index];
                    FlatButton chip = new FlatButton();
                    chip.Text = "0x" + addressValue.ToString("X2");
                    chip.ButtonStyle = FlatButtonStyle.Ghost;
                    chip.Font = Theme.MonoSmallFont;
                    /* 扫描结果按钮是运行时创建的，不会被 PerformAutoScale 缩放 */
                    chip.Size = new Size((int)(64F * scale), (int)(24F * scale));
                    chip.Margin = new Padding(0, 0, (int)(6F * scale), (int)(6F * scale));
                    chip.Click += delegate
                    {
                        _targetAddrBox.Text = "0x" + addressValue.ToString("X2");
                    };
                    _scanResultsPanel.Controls.Add(chip);
                }
            }
            _scanResultsPanel.AutoScrollPosition = new Point(0, 0);

            StringBuilder builder = new StringBuilder();
            for (int index = 0; index < found.Count; index++)
            {
                if (index > 0)
                {
                    builder.Append(", ");
                }
                builder.Append("0x");
                builder.Append(found[index].ToString("X2"));
            }
            string summary = string.Format("发现 {0} 个设备 ({1} ms) {2}",
                found.Count, watch.ElapsedMilliseconds,
                found.Count > 0 ? ": " + builder.ToString() : string.Empty);
            AppendTxn("SCAN", "08..77", "--", summary);
        }

        private void DoMasterWrite()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            byte[] data;
            string error;
            if (!ParseAddr7(_targetAddrBox.Text, out addr, out error) ||
                !ParseHexBytes(_writeDataBox.Text, out data, out error))
            {
                SetResult("输入错误: " + error);
                AppendTxn("WRITE", "--", "--", "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte status = _mfb.I2cMasterWrite(addr, data);
            watch.Stop();
            string addrText = "0x" + addr.ToString("X2");
            string dataText = HexString(data);
            if (status == MfbProtocol.StatusOk)
            {
                SetResult("写入成功: " + dataText + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendTxn("WRITE", addrText, dataText, "ACK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("写入失败: " + reason);
                AppendTxn("WRITE", addrText, dataText, "FAIL: " + reason);
            }
        }

        private void DoMasterRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            string error;
            int length;
            if (!ParseAddr7(_targetAddrBox.Text, out addr, out error) ||
                !ParseLength(_readLenBox.Text, out length, out error))
            {
                SetResult("输入错误: " + error);
                AppendTxn("READ", "--", "--", "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = _mfb.I2cMasterRead(addr, (byte)length, out data);
            watch.Stop();
            string addrText = "0x" + addr.ToString("X2");
            if (status == MfbProtocol.StatusOk && data != null)
            {
                SetResult(FormatResult(data) + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendTxn("READ", addrText, length + " B", HexString(data));
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("读取失败: " + reason);
                AppendTxn("READ", addrText, length + " B", "FAIL: " + reason);
            }
        }

        private void DoMasterWriteRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            byte[] regAddr;
            string error;
            int length;
            if (!ParseAddr7(_targetAddrBox.Text, out addr, out error) ||
                !ParseHexBytes(_regAddrBox.Text, out regAddr, out error) ||
                !ParseLength(_readLenBox.Text, out length, out error))
            {
                SetResult("输入错误: " + error);
                AppendTxn("WR_READ", "--", "--", "输入错误: " + error);
                return;
            }
            if (regAddr.Length > 2)
            {
                error = "寄存器地址只能是 1~2 字节（通常 1 字节 8 位指针如 00；2 字节时首字节为指针、第 2 字节按写入数据处理）";
                SetResult("输入错误: " + error);
                AppendTxn("WR_READ", "--", HexString(regAddr), "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = _mfb.I2cMasterWriteRead(addr, regAddr, (byte)length, out data);
            watch.Stop();
            string addrText = "0x" + addr.ToString("X2");
            string regText = HexString(regAddr);
            if (status == MfbProtocol.StatusOk && data != null)
            {
                SetResult(FormatResult(data) + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendTxn("WR_READ", addrText, "reg " + regText + " -> " + length + " B",
                    HexString(data));
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("写后读失败: " + reason);
                AppendTxn("WR_READ", addrText, "reg " + regText, "FAIL: " + reason);
            }
        }

        // ================= 从机操作 =================

        private void OnSlaveRegEdited(int index, byte value)
        {
            if (!EnsureReady())
            {
                return;
            }
            byte status = _mfb.I2cSlaveSetMem((byte)index, new byte[] { value });
            if (status != MfbProtocol.StatusOk)
            {
                AppendEventLine(string.Format("写寄存器 0x{0:X2} 失败: {1}",
                    index, MfbProtocol.StatusText(status)));
            }
        }

        private void RefreshSlaveRegs()
        {
            if (!EnsureReady() || _role != MfbProtocol.I2cRoleSlave)
            {
                return;
            }
            byte[] data;
            byte status = _mfb.I2cSlaveGetMem(out data);
            if (status == MfbProtocol.StatusOk && data != null)
            {
                _slaveRegGrid.LoadValues(data);
            }
        }

        private void ClearSlaveRx()
        {
            _slaveRxBox.Clear();
            _slaveLastRxLen = 0;
            _slaveRxTotal = 0;
            if (EnsureReady())
            {
                _mfb.I2cSlaveClearRx();
                I2cState state;
                if (_mfb.I2cGetState(out state) == MfbProtocol.StatusOk && state != null)
                {
                    UpdateStateLabels(state);
                }
            }
        }

        private void OnI2cEventReceived(I2cEvent i2cEvent)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<I2cEvent>(OnI2cEventReceived), i2cEvent);
                return;
            }
            if (i2cEvent == null)
            {
                return;
            }

            string addrText = "0x" + i2cEvent.Address.ToString("X2");
            switch (i2cEvent.EventType)
            {
                case MfbProtocol.I2cEventAddrWrite:
                    FlushSlaveWriteTxn();
                    _slaveTxnPending = true;
                    _slaveTxnCombined = false;
                    _slaveTxnAddr = i2cEvent.Address;
                    _slaveTxnStart = DateTime.Now;
                    _slaveTxnWriteMs = 0;
                    _slaveTxnWriteData = null;
                    break;

                case MfbProtocol.I2cEventAddrRead:
                    if (!_slaveTxnPending)
                    {
                        ResetSlaveTxn();
                        _slaveTxnPending = true;
                        _slaveTxnCombined = false;
                        _slaveTxnAddr = i2cEvent.Address;
                        _slaveTxnStart = DateTime.Now;
                        _slaveTxnWriteData = null;
                    }
                    else
                    {
                        /* 紧跟写阶段之后的 repeated start：写后读 */
                        _slaveTxnTimer.Stop();
                        if (_slaveTxnWriteData != null && _slaveTxnWriteData.Length > 0)
                        {
                            _slaveTxnCombined = true;
                        }
                    }
                    break;

                case MfbProtocol.I2cEventRxDone:
                    {
                        byte[] data = i2cEvent.Data ?? new byte[0];
                        _slaveLastRxLen = data.Length;
                        _slaveRxTotal += data.Length;
                        string line = string.Format("[{0}] RX {1} B ({2}): {3}",
                            DateTime.Now.ToString("HH:mm:ss.fff"), data.Length,
                            addrText, HexString(data));
                        _slaveRxBox.AppendText(line + Environment.NewLine);
                        _slaveRxBox.SelectionStart = _slaveRxBox.TextLength;
                        _slaveRxBox.ScrollToCaret();

                        if (!_slaveTxnPending)
                        {
                            _slaveTxnPending = true;
                            _slaveTxnCombined = false;
                            _slaveTxnAddr = i2cEvent.Address;
                            _slaveTxnStart = DateTime.Now;
                        }
                        _slaveTxnWriteData = data;
                        if (!_slaveTxnCombined)
                        {
                            _slaveTxnWriteMs = (int)(DateTime.Now - _slaveTxnStart).TotalMilliseconds;
                            _slaveTxnTimer.Stop();
                            _slaveTxnTimer.Start();
                        }
                        RefreshSlaveStatusOnly();
                        RefreshSlaveRegs();
                    }
                    break;

                case MfbProtocol.I2cEventTxDone:
                    {
                        byte[] data = i2cEvent.Data ?? new byte[0];
                        if (_slaveTxnPending && _slaveTxnCombined &&
                            _slaveTxnWriteData != null)
                        {
                            AppendTxnLine(_eventLogBox, "WR_READ",
                                "0x" + _slaveTxnAddr.ToString("X2"),
                                "reg " + HexString(_slaveTxnWriteData) +
                                " -> " + data.Length + " B",
                                HexString(data));
                        }
                        else
                        {
                            AppendTxnLine(_eventLogBox, "READ",
                                "0x" + i2cEvent.Address.ToString("X2"),
                                data.Length + " B", HexString(data));
                        }
                        ResetSlaveTxn();
                    }
                    break;

                case MfbProtocol.I2cEventError:
                    FlushSlaveWriteTxn();
                    AppendEventLine("ERROR 总线错误");
                    break;

                default:
                    AppendEventLine("EVENT " + i2cEvent.EventType.ToString());
                    break;
            }
        }

        private void OnSlaveTxnTimerTick(object sender, EventArgs e)
        {
            FlushSlaveWriteTxn();
        }

        private void FlushSlaveWriteTxn()
        {
            if (_slaveTxnPending && !_slaveTxnCombined &&
                _slaveTxnWriteData != null)
            {
                AppendTxnLine(_eventLogBox, "WRITE",
                    "0x" + _slaveTxnAddr.ToString("X2"),
                    HexString(_slaveTxnWriteData),
                    string.Format("ACK ({0} ms)", _slaveTxnWriteMs));
            }
            ResetSlaveTxn();
        }

        private void ResetSlaveTxn()
        {
            _slaveTxnTimer.Stop();
            _slaveTxnPending = false;
            _slaveTxnCombined = false;
            _slaveTxnWriteData = null;
            _slaveTxnWriteMs = 0;
        }

        private void RefreshSlaveStatusOnly()
        {
            if (!EnsureReady())
            {
                return;
            }
            I2cState state;
            if (_mfb.I2cGetState(out state) == MfbProtocol.StatusOk && state != null)
            {
                UpdateStateLabels(state);
            }
        }

        // ================= 器件模板（主机） =================

        private void UpdateMasterModeUi()
        {
            if (_leftHost == null || _deviceCombo == null)
            {
                return;
            }
            int mode = _deviceCombo.SelectedIndex;
            _rawPanel.Visible = (mode == 0);
            _eepromPanel.Visible = (mode == 1);
            _bqPanel.Visible = (mode == 2);
            if (mode == 1)
            {
                _eepromPanel.BringToFront();
            }
            else if (mode == 2)
            {
                _bqPanel.BringToFront();
            }
            else
            {
                _rawPanel.BringToFront();
            }
        }

        private Panel CreateEepromCard()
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
            Panel header = CreateCardTitleBar("器件模板 · AT24Cxx EEPROM (I2C)", Theme.Accent, out title);
            body.Controls.Add(header, 0, 0);

            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill;
            row1.BackColor = Theme.Surface;
            row1.FlowDirection = FlowDirection.LeftToRight;
            row1.WrapContents = false;
            row1.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row1, 0, 1);
            row1.Controls.Add(CreateFieldLabel("器件地址"));
            _eepAddrBox = CreateInputBox("0x50", 64);
            row1.Controls.Add(_eepAddrBox);
            row1.Controls.Add(CreateFieldLabel("地址宽度"));
            _eepWidthCombo = new ComboBox();
            _eepWidthCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _eepWidthCombo.FlatStyle = FlatStyle.Flat;
            _eepWidthCombo.BackColor = Theme.SurfaceAlt;
            _eepWidthCombo.ForeColor = Theme.SurfaceText;
            _eepWidthCombo.Font = Theme.BaseFont;
            _eepWidthCombo.Width = 86;
            _eepWidthCombo.Margin = new Padding(0, 2, 12, 0);
            _eepWidthCombo.Items.AddRange(new object[] { "1 字节", "2 字节" });
            _eepWidthCombo.SelectedIndex = 0;
            row1.Controls.Add(_eepWidthCombo);
            row1.Controls.Add(CreateFieldLabel("页大小(B)"));
            _eepPageBox = CreateInputBox("8", 44);
            row1.Controls.Add(_eepPageBox);

            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.BackColor = Theme.Surface;
            row2.FlowDirection = FlowDirection.LeftToRight;
            row2.WrapContents = false;
            row2.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row2, 0, 2);
            row2.Controls.Add(CreateFieldLabel("起始地址(HEX)"));
            _eepStartBox = CreateInputBox("0000", 80);
            row2.Controls.Add(_eepStartBox);
            row2.Controls.Add(CreateFieldLabel("读长度"));
            _eepLenBox = CreateInputBox("8", 44);
            row2.Controls.Add(_eepLenBox);
            _eepromReadButton = new FlatButton();
            _eepromReadButton.Text = "读数据";
            _eepromReadButton.Size = new Size(76, 28);
            _eepromReadButton.Margin = new Padding(0, 0, 8, 0);
            _eepromReadButton.Click += delegate { DoEepromRead(); };
            row2.Controls.Add(_eepromReadButton);
            _eepromWriteButton = new FlatButton();
            _eepromWriteButton.Text = "写数据";
            _eepromWriteButton.ButtonStyle = FlatButtonStyle.Primary;
            _eepromWriteButton.Size = new Size(76, 28);
            _eepromWriteButton.Margin = new Padding(0, 0, 0, 0);
            _eepromWriteButton.Click += delegate { DoEepromWrite(); };
            row2.Controls.Add(_eepromWriteButton);

            FlowLayoutPanel row3 = new FlowLayoutPanel();
            row3.Dock = DockStyle.Fill;
            row3.BackColor = Theme.Surface;
            row3.FlowDirection = FlowDirection.LeftToRight;
            row3.WrapContents = false;
            row3.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row3, 0, 3);
            row3.Controls.Add(CreateFieldLabel("写入数据(HEX，≤1024B)"));
            _eepDataBox = CreateInputBox("01 02 03 04", 360);
            row3.Controls.Add(_eepDataBox);

            Panel resultWrapper = new Panel();
            resultWrapper.Dock = DockStyle.Fill;
            resultWrapper.BackColor = Theme.SurfaceAlt;
            resultWrapper.Margin = new Padding(0, 4, 0, 0);
            resultWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(resultWrapper, 0, 4);
            _eepromResultBox = new TextBox();
            _eepromResultBox.Dock = DockStyle.Fill;
            _eepromResultBox.Multiline = true;
            _eepromResultBox.ReadOnly = true;
            _eepromResultBox.BorderStyle = BorderStyle.None;
            _eepromResultBox.BackColor = Theme.SurfaceAlt;
            _eepromResultBox.ForeColor = Theme.SurfaceText;
            _eepromResultBox.Font = Theme.MonoFont;
            _eepromResultBox.ScrollBars = ScrollBars.Vertical;
            resultWrapper.Controls.Add(_eepromResultBox);

            return card;
        }

        private Panel CreateBqCard()
        {
            CardPanel card = CreateSurfaceCard();
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Surface;
            body.ColumnCount = 1;
            body.RowCount = 6;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(body);

            Label title;
            Panel header = CreateCardTitleBar("器件模板 · BQ76952 AFE (I2C，默认只读)", Theme.Accent, out title);
            body.Controls.Add(header, 0, 0);

            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill;
            row1.BackColor = Theme.Surface;
            row1.FlowDirection = FlowDirection.LeftToRight;
            row1.WrapContents = false;
            row1.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row1, 0, 1);
            row1.Controls.Add(CreateFieldLabel("器件地址"));
            _bqAddrBox = CreateInputBox("0x08", 64);
            row1.Controls.Add(_bqAddrBox);
            row1.Controls.Add(CreateFieldLabel("寄存器地址(HEX)"));
            _bqRegBox = CreateInputBox("12", 64);
            row1.Controls.Add(_bqRegBox);
            row1.Controls.Add(CreateFieldLabel("长度"));
            _bqLenBox = CreateInputBox("2", 44);
            row1.Controls.Add(_bqLenBox);

            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill;
            row2.BackColor = Theme.Surface;
            row2.FlowDirection = FlowDirection.LeftToRight;
            row2.WrapContents = false;
            row2.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row2, 0, 2);
            row2.Controls.Add(CreateFieldLabel("写入数据(HEX)"));
            _bqDataBox = CreateInputBox("00 00", 260);
            row2.Controls.Add(_bqDataBox);

            FlowLayoutPanel row3 = new FlowLayoutPanel();
            row3.Dock = DockStyle.Fill;
            row3.BackColor = Theme.Surface;
            row3.FlowDirection = FlowDirection.LeftToRight;
            row3.WrapContents = false;
            row3.Padding = new Padding(0, 2, 0, 0);
            body.Controls.Add(row3, 0, 3);
            _bqWriteAllow = new DarkCheckBox();
            _bqWriteAllow.Text = "允许写寄存器（危险：会修改 AFE 保护 / FET / 校准配置）";
            _bqWriteAllow.ForeColor = Theme.Yellow;
            _bqWriteAllow.Margin = new Padding(0, 2, 0, 0);
            row3.Controls.Add(_bqWriteAllow);

            FlowLayoutPanel row4 = new FlowLayoutPanel();
            row4.Dock = DockStyle.Fill;
            row4.BackColor = Theme.Surface;
            row4.FlowDirection = FlowDirection.LeftToRight;
            row4.WrapContents = false;
            row4.Padding = new Padding(0, 4, 0, 0);
            body.Controls.Add(row4, 0, 4);
            _bqReadButton = new FlatButton();
            _bqReadButton.Text = "读寄存器";
            _bqReadButton.Size = new Size(86, 28);
            _bqReadButton.Margin = new Padding(0, 0, 8, 0);
            _bqReadButton.Click += delegate { DoBqRead(); };
            row4.Controls.Add(_bqReadButton);
            _bqWriteButton = new FlatButton();
            _bqWriteButton.Text = "写寄存器";
            _bqWriteButton.Size = new Size(86, 28);
            _bqWriteButton.Margin = new Padding(0, 0, 10, 0);
            _bqWriteButton.Click += delegate { DoBqWrite(); };
            row4.Controls.Add(_bqWriteButton);
            Label note = CreateLabel("地址 / 寄存器含义以 TI 数据手册与实板配置为准；CRC 模式未支持",
                Theme.SmallFont, Theme.SurfaceTextDim, Theme.Surface);
            note.Margin = new Padding(0, 7, 0, 0);
            row4.Controls.Add(note);

            Panel resultWrapper = new Panel();
            resultWrapper.Dock = DockStyle.Fill;
            resultWrapper.BackColor = Theme.SurfaceAlt;
            resultWrapper.Margin = new Padding(0, 4, 0, 0);
            resultWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(resultWrapper, 0, 5);
            _bqResultBox = new TextBox();
            _bqResultBox.Dock = DockStyle.Fill;
            _bqResultBox.Multiline = true;
            _bqResultBox.ReadOnly = true;
            _bqResultBox.BorderStyle = BorderStyle.None;
            _bqResultBox.BackColor = Theme.SurfaceAlt;
            _bqResultBox.ForeColor = Theme.SurfaceText;
            _bqResultBox.Font = Theme.MonoFont;
            _bqResultBox.ScrollBars = ScrollBars.Vertical;
            resultWrapper.Controls.Add(_bqResultBox);

            return card;
        }

        private void DoEepromRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            string error;
            int start;
            int length;
            if (!ParseAddr7(_eepAddrBox.Text, out addr, out error) ||
                !ParseHexInt(_eepStartBox.Text, 0xFFFF, out start, out error) ||
                !ParseLengthRange(_eepLenBox.Text, 1, 1024, out length, out error))
            {
                _eepromResultBox.Text = "输入错误: " + error;
                return;
            }
            int addrWidth = (_eepWidthCombo.SelectedIndex == 0) ? 1 : 2;
            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = DeviceTemplates.EepromRead(_mfb, addr, addrWidth, start, length, out data);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && data != null)
            {
                _eepromResultBox.Text = string.Format("起始 0x{0:X4}，{1} B，耗时 {2} ms\r\n{3}",
                    start, data.Length, watch.ElapsedMilliseconds, FormatResult(data));
                AppendDeviceTxn("EEPROM_RD", "0x" + addr.ToString("X2"),
                    string.Format("addr 0x{0:X4} -> {1} B", start, length),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _eepromResultBox.Text = "读取失败: " + reason;
                AppendDeviceTxn("EEPROM_RD", "0x" + addr.ToString("X2"),
                    string.Format("addr 0x{0:X4} -> {1} B", start, length),
                    "FAIL: " + reason);
            }
        }

        private void DoEepromWrite()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            string error;
            int start;
            int pageSize;
            byte[] data;
            if (!ParseAddr7(_eepAddrBox.Text, out addr, out error) ||
                !ParseHexInt(_eepStartBox.Text, 0xFFFF, out start, out error))
            {
                _eepromResultBox.Text = "输入错误: " + error;
                return;
            }
            if (!int.TryParse(_eepPageBox.Text.Trim(), out pageSize) ||
                pageSize < 1 || pageSize > 1024)
            {
                _eepromResultBox.Text = "输入错误: 页大小无效（1-1024）";
                return;
            }
            if (!ParseHexBytesMax(_eepDataBox.Text, 1024, out data, out error))
            {
                _eepromResultBox.Text = "输入错误: " + error;
                return;
            }
            int addrWidth = (_eepWidthCombo.SelectedIndex == 0) ? 1 : 2;
            Stopwatch watch = Stopwatch.StartNew();
            int pages;
            byte status = DeviceTemplates.EepromWrite(_mfb, addr, addrWidth, pageSize, start, data, out pages);
            watch.Stop();
            if (status == MfbProtocol.StatusOk)
            {
                _eepromResultBox.Text = string.Format("写入成功: {0} B，分 {1} 页（每页等待 6 ms），耗时 {2} ms",
                    data.Length, pages, watch.ElapsedMilliseconds);
                AppendDeviceTxn("EEPROM_WR", "0x" + addr.ToString("X2"),
                    string.Format("addr 0x{0:X4} <- {1} B ({2} 页)", start, data.Length, pages),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _eepromResultBox.Text = string.Format("写入失败（已完成 {0} 页）: {1}", pages, reason);
                AppendDeviceTxn("EEPROM_WR", "0x" + addr.ToString("X2"),
                    string.Format("addr 0x{0:X4} <- {1} B", start, data.Length),
                    "FAIL: " + reason);
            }
        }

        private void DoBqRead()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            byte reg;
            int length;
            string error;
            if (!ParseAddr7(_bqAddrBox.Text, out addr, out error) ||
                !ParseHexByte(_bqRegBox.Text, out reg, out error) ||
                !ParseLengthRange(_bqLenBox.Text, 1, 32, out length, out error))
            {
                _bqResultBox.Text = "输入错误: " + error;
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = DeviceTemplates.BqReadRegister(_mfb, addr, reg, length, out data);
            watch.Stop();
            if (status == MfbProtocol.StatusOk && data != null)
            {
                _bqResultBox.Text = string.Format("寄存器 0x{0:X2}，{1} B，耗时 {2} ms\r\n{3}",
                    reg, data.Length, watch.ElapsedMilliseconds, FormatResult(data));
                AppendDeviceTxn("AFE_RD", "0x" + addr.ToString("X2"),
                    string.Format("reg 0x{0:X2} -> {1} B: {2}", reg, data.Length, HexString(data)),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _bqResultBox.Text = "读取失败: " + reason;
                AppendDeviceTxn("AFE_RD", "0x" + addr.ToString("X2"),
                    string.Format("reg 0x{0:X2} -> {1} B", reg, length),
                    "FAIL: " + reason);
            }
        }

        private void DoBqWrite()
        {
            if (!EnsureReady())
            {
                return;
            }
            byte addr;
            byte reg;
            byte[] data;
            string error;
            if (!ParseAddr7(_bqAddrBox.Text, out addr, out error) ||
                !ParseHexByte(_bqRegBox.Text, out reg, out error))
            {
                _bqResultBox.Text = "输入错误: " + error;
                return;
            }
            if (!ParseHexBytesMax(_bqDataBox.Text, 63, out data, out error))
            {
                _bqResultBox.Text = "输入错误: " + error;
                return;
            }
            if (!_bqWriteAllow.Checked)
            {
                _bqResultBox.Text = "写操作已禁用：请先勾选「允许写寄存器」";
                AppendDeviceTxn("AFE_WR", "0x" + addr.ToString("X2"),
                    string.Format("reg 0x{0:X2} <- {1}", reg, HexString(data)),
                    "BLOCKED: 未勾选允许写寄存器");
                return;
            }
            Stopwatch watch = Stopwatch.StartNew();
            byte status = DeviceTemplates.BqWriteRegister(_mfb, addr, reg, data);
            watch.Stop();
            if (status == MfbProtocol.StatusOk)
            {
                _bqResultBox.Text = string.Format("写入完成: reg 0x{0:X2} <- {1}，耗时 {2} ms",
                    reg, HexString(data), watch.ElapsedMilliseconds);
                AppendDeviceTxn("AFE_WR", "0x" + addr.ToString("X2"),
                    string.Format("reg 0x{0:X2} <- {1} ({2} B)", reg, HexString(data), data.Length),
                    "OK (" + watch.ElapsedMilliseconds + " ms)");
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                _bqResultBox.Text = "写入失败: " + reason;
                AppendDeviceTxn("AFE_WR", "0x" + addr.ToString("X2"),
                    string.Format("reg 0x{0:X2} <- {1}", reg, HexString(data)),
                    "FAIL: " + reason);
            }
        }

        private static void AppendLogLine(RichTextBox box, string line)
        {
            box.AppendText(line + Environment.NewLine);
            box.SelectionStart = box.TextLength;
            box.ScrollToCaret();
        }

        private void AppendDeviceTxn(string operation, string target, string data, string result)
        {
            string line = string.Format("[{0}] {1,-9} {2,-6} {3}  {4}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation, target, data, result);
            AppendLogLine(_txnLogBox, line);
        }

        // ================= 工具 =================

        private void AppendTxn(string operation, string address, string data, string result)
        {
            AppendTxnLine(_txnLogBox, operation, address, data, result);
        }

        private static void AppendTxnLine(RichTextBox box, string operation,
            string address, string data, string result)
        {
            string line = string.Format("[{0}] {1,-7} {2,-8} {3} -> {4}{5}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation, address, data, result,
                Environment.NewLine);
            box.AppendText(line);
            box.SelectionStart = box.TextLength;
            box.ScrollToCaret();
        }

        private void AppendEventLine(string text)
        {
            _eventLogBox.AppendText(string.Format("[{0}] {1}{2}",
                DateTime.Now.ToString("HH:mm:ss.fff"), text, Environment.NewLine));
            _eventLogBox.SelectionStart = _eventLogBox.TextLength;
            _eventLogBox.ScrollToCaret();
        }

        private void SetResult(string text)
        {
            _resultBox.Text = text;
        }

        private static bool ParseAddr7(string text, out byte address, out string error)
        {
            address = 0;
            error = string.Empty;
            string value = (text ?? string.Empty).Trim();
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                value = value.Substring(2);
            }
            byte parsed;
            if (!byte.TryParse(value, NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out parsed) || parsed > 0x7F)
            {
                error = "目标地址无效（7-bit 十六进制，0x00-0x7F）";
                return false;
            }
            address = parsed;
            return true;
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

        private static bool ParseHexByte(string text, out byte value, out string error)
        {
            value = 0;
            error = string.Empty;
            string raw = (text ?? string.Empty).Trim();
            if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                raw = raw.Substring(2);
            }
            if (raw.Length == 0 || raw.Length > 2 ||
                !byte.TryParse(raw, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out value))
            {
                error = "字节值无效（HEX 00-FF）";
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
                error = string.Format("地址无效（HEX 0x0000-0x{0:X4}）", max);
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
