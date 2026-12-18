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
    /// I2C 调试页：支持上位机运行时切换主机 / 从机模式。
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
        private TextBox _ownAddrBox;
        private FlatButton _applyConfigButton;

        private Panel _masterPanel;
        private Panel _slavePanel;

        // ---- Master ----
        private FlatButton _scanButton;
        private FlowLayoutPanel _scanResultsPanel;
        private TextBox _targetAddrBox;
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
        private TextBox _slaveTxBox;
        private FlatButton _slaveTxButton;
        private FlatButton _slaveRxClearButton;
        private RichTextBox _eventLogBox;

        private byte _role = MfbProtocol.I2cRoleMaster;
        private int _slaveRxTotal;
        private int _slaveLastRxLen;
        private int _slaveTxLen;

        public I2cPage(MfbClient mfb)
        {
            _mfb = mfb;

            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            BuildLayout();

            _mfb.InfoChanged += OnMfbInfoChanged;
            _mfb.I2cEventReceived += OnI2cEventReceived;

            UpdateEnableState(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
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

            Label title = CreateLabel("I2C 调试器", Theme.TitleFont, Theme.TextBright, Theme.Background);
            title.Location = new Point(0, 0);

            Label subtitle = CreateLabel(
                "USB ↔ I2C1 · PB6 (SCL) / PB7 (SDA) · 板载 4.7 kΩ 上拉 · 100 / 400 kHz",
                Theme.MonoSmallFont, Theme.TextMuted, Theme.Background);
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
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 2, 0, 10);
            card.BackColor = Theme.Background;

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.BackColor = Theme.Panel;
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
            _speedCombo.BackColor = Theme.Input;
            _speedCombo.ForeColor = Theme.Text;
            _speedCombo.Font = Theme.BaseFont;
            _speedCombo.Width = 96;
            _speedCombo.Margin = new Padding(0, 0, 14, 0);
            _speedCombo.Items.AddRange(new object[] { "100 kHz", "400 kHz" });
            _speedCombo.SelectedIndex = 1;
            flow.Controls.Add(_speedCombo);

            flow.Controls.Add(CreateFieldLabel("本机地址"));
            _ownAddrBox = CreateInputBox("0x30", 64);
            _ownAddrBox.Margin = new Padding(0, 0, 10, 0);
            flow.Controls.Add(_ownAddrBox);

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
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 27F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 73F));
            left.Controls.Add(CreateScanCard(), 0, 0);
            left.Controls.Add(CreateTransactionCard(), 0, 1);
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
            right.Controls.Add(CreateLogCard("事务记录", out _txnLogBox), 0, 1);
            panel.Controls.Add(right, 1, 0);

            return panel;
        }

        private CardPanel CreateScanCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);
            card.BackColor = Theme.Background;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = Theme.Panel;

            Label title = CreateLabel("总线扫描  (0x08 - 0x77)", Theme.BaseFontBold,
                Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(title);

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
            _scanResultsPanel.BackColor = Theme.Panel;
            _scanResultsPanel.FlowDirection = FlowDirection.LeftToRight;
            _scanResultsPanel.WrapContents = true;
            _scanResultsPanel.Padding = new Padding(0, 6, 0, 0);

            Label hint = CreateLabel("点击扫描总线查找设备", Theme.SmallFont,
                Theme.TextMuted, Theme.Panel);
            hint.Margin = new Padding(0, 2, 0, 0);
            _scanResultsPanel.Controls.Add(hint);

            card.Controls.Add(_scanResultsPanel);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateTransactionCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);
            card.BackColor = Theme.Background;

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Panel;
            body.ColumnCount = 1;
            body.RowCount = 4;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(body);

            Label title = CreateLabel("读写事务", Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            body.Controls.Add(title, 0, 0);

            FlowLayoutPanel fields = new FlowLayoutPanel();
            fields.Dock = DockStyle.Fill;
            fields.BackColor = Theme.Panel;
            fields.FlowDirection = FlowDirection.LeftToRight;
            fields.WrapContents = false;
            fields.Padding = new Padding(0, 2, 0, 0);
            body.Controls.Add(fields, 0, 1);

            fields.Controls.Add(CreateFieldLabel("目标地址"));
            _targetAddrBox = CreateInputBox("0x50", 64);
            fields.Controls.Add(_targetAddrBox);
            fields.Controls.Add(CreateFieldLabel("写入数据(HEX)"));
            _writeDataBox = CreateInputBox("00", 180);
            fields.Controls.Add(_writeDataBox);
            fields.Controls.Add(CreateFieldLabel("读长度"));
            _readLenBox = CreateInputBox("1", 44);
            _readLenBox.Margin = new Padding(0, 0, 0, 0);
            fields.Controls.Add(_readLenBox);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.BackColor = Theme.Panel;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.Padding = new Padding(0, 2, 0, 0);
            body.Controls.Add(buttons, 0, 2);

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
            resultWrapper.BackColor = Theme.Input;
            resultWrapper.Margin = new Padding(0, 4, 0, 0);
            resultWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(resultWrapper, 0, 3);
            _resultBox = new TextBox();
            _resultBox.Dock = DockStyle.Fill;
            _resultBox.Multiline = true;
            _resultBox.ReadOnly = true;
            _resultBox.BorderStyle = BorderStyle.None;
            _resultBox.BackColor = Theme.Input;
            _resultBox.ForeColor = Theme.Text;
            _resultBox.Font = Theme.MonoFont;
            _resultBox.ScrollBars = ScrollBars.Vertical;
            resultWrapper.Controls.Add(_resultBox);

            return card;
        }

        private CardPanel CreateStateCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);
            card.BackColor = Theme.Background;

            Label title = CreateLabel("I2C 状态", Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Top;
            title.Height = 24;
            title.TextAlign = ContentAlignment.MiddleLeft;

            _stateLabel = CreateLabel("", Theme.MonoSmallFont, Theme.TextDim, Theme.Panel);
            _stateLabel.Dock = DockStyle.Fill;
            _stateLabel.AutoSize = false;

            card.Controls.Add(_stateLabel);
            card.Controls.Add(title);
            return card;
        }

        private CardPanel CreateSlavePanel_StatusCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 10);
            card.BackColor = Theme.Background;

            Label title = CreateLabel("从机状态", Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Top;
            title.Height = 24;
            title.TextAlign = ContentAlignment.MiddleLeft;

            _slaveStatusLabel = CreateLabel("", Theme.MonoSmallFont, Theme.TextDim, Theme.Panel);
            _slaveStatusLabel.Dock = DockStyle.Fill;
            _slaveStatusLabel.AutoSize = false;

            card.Controls.Add(_slaveStatusLabel);
            card.Controls.Add(title);
            return card;
        }

        private CardPanel CreateSlaveRxCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 12);
            card.BackColor = Theme.Background;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = Theme.Panel;

            Label title = CreateLabel("接收数据（主机写入）", Theme.BaseFontBold,
                Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(title);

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
            wrapper.BackColor = Theme.Input;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);

            _slaveRxBox = new RichTextBox();
            _slaveRxBox.Dock = DockStyle.Fill;
            _slaveRxBox.BackColor = Theme.Input;
            _slaveRxBox.ForeColor = Theme.Text;
            _slaveRxBox.Font = Theme.MonoFont;
            _slaveRxBox.BorderStyle = BorderStyle.None;
            _slaveRxBox.ReadOnly = true;
            _slaveRxBox.DetectUrls = false;
            _slaveRxBox.WordWrap = false;
            _slaveRxBox.HideSelection = false;
            _slaveRxBox.ScrollBars = RichTextBoxScrollBars.Both;
            wrapper.Controls.Add(_slaveRxBox);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateSlaveTxCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);
            card.BackColor = Theme.Background;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = Theme.Panel;

            Label title = CreateLabel("应答数据（从机发送，HEX，≤64 字节）", Theme.BaseFontBold,
                Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(title);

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
            wrapper.BackColor = Theme.Input;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);

            _slaveTxBox = new TextBox();
            _slaveTxBox.Dock = DockStyle.Fill;
            _slaveTxBox.Multiline = true;
            _slaveTxBox.BorderStyle = BorderStyle.None;
            _slaveTxBox.BackColor = Theme.Input;
            _slaveTxBox.ForeColor = Theme.Text;
            _slaveTxBox.Font = Theme.MonoFont;
            _slaveTxBox.ScrollBars = ScrollBars.Vertical;
            _slaveTxBox.Text = "01 02 03 04";
            wrapper.Controls.Add(_slaveTxBox);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
        }

        private CardPanel CreateLogCard(string titleText, out RichTextBox box)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0);
            card.Padding = new Padding(14, 10, 14, 12);
            card.BackColor = Theme.Background;

            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 28;
            header.BackColor = Theme.Panel;

            Label title = CreateLabel(titleText, Theme.BaseFontBold, Theme.TextBright, Theme.Panel);
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            header.Controls.Add(title);

            RichTextBox logBox = new RichTextBox();
            logBox.Dock = DockStyle.Fill;
            logBox.BackColor = Theme.Input;
            logBox.ForeColor = Theme.Text;
            logBox.Font = Theme.MonoSmallFont;
            logBox.BorderStyle = BorderStyle.None;
            logBox.ReadOnly = true;
            logBox.DetectUrls = false;
            logBox.WordWrap = false;
            logBox.HideSelection = false;
            logBox.ScrollBars = RichTextBoxScrollBars.Both;
            box = logBox;

            FlatButton clearButton = new FlatButton();
            clearButton.Text = "清空";
            clearButton.Size = new Size(52, 24);
            clearButton.Dock = DockStyle.Right;
            clearButton.Click += delegate { logBox.Clear(); };
            header.Controls.Add(clearButton);

            Panel wrapper = new Panel();
            wrapper.Dock = DockStyle.Fill;
            wrapper.BackColor = Theme.Input;
            wrapper.Margin = new Padding(0, 2, 0, 0);
            wrapper.Padding = new Padding(8, 6, 8, 6);
            wrapper.Controls.Add(logBox);

            card.Controls.Add(wrapper);
            card.Controls.Add(header);
            return card;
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
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 46F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 30F));
            left.Controls.Add(CreateSlavePanel_StatusCard(), 0, 0);
            left.Controls.Add(CreateSlaveRxCard(), 0, 1);
            left.Controls.Add(CreateSlaveTxCard(), 0, 2);
            panel.Controls.Add(left, 0, 0);

            panel.Controls.Add(CreateLogCard("事件记录", out _eventLogBox), 1, 0);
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
            label.ForeColor = Theme.TextMuted;
            label.BackColor = Theme.Panel;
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
            box.BackColor = Theme.Input;
            box.ForeColor = Theme.Text;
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
            _ownAddrBox.Enabled = i2cMode && (_role == MfbProtocol.I2cRoleSlave);
            _applyConfigButton.Enabled = i2cMode;

            _masterPanel.Visible = (_role == MfbProtocol.I2cRoleMaster);
            _slavePanel.Visible = (_role == MfbProtocol.I2cRoleSlave);
            _masterPanel.Enabled = i2cMode;
            _slavePanel.Enabled = i2cMode;

            UpdateRoleButtons();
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
        }

        private void UpdateStateLabels(I2cState state)
        {
            if (state == null)
            {
                return;
            }
            string roleName = (state.Role == MfbProtocol.I2cRoleMaster) ? "主机 (Master)" : "从机 (Slave)";
            string speedName = (state.SpeedCode == MfbProtocol.I2cSpeed100K) ? "100 kHz" : "400 kHz";
            _stateLabel.Text = string.Format(
                "角色: {0}\r\n速率: {1}\r\n本机地址: 0x{2:X2}\r\n监听中: {3}\r\n最近错误: {4}",
                roleName, speedName, state.OwnAddr7,
                state.Listening != 0 ? "是" : "否",
                MfbProtocol.StatusText(state.LastError));

            _slaveStatusLabel.Text = string.Format(
                "本机地址: 0x{0:X2}  ·  速率: {1}\r\n监听状态: {2}\r\n最近接收: {3} B  ·  累计: {4} B\r\n应答长度: {5} B",
                state.OwnAddr7, speedName,
                state.Listening != 0 ? "监听中" : "未监听",
                _slaveLastRxLen, _slaveRxTotal, _slaveTxLen);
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
                Label fail = CreateLabel(message, Theme.SmallFont, Theme.Red, Theme.Panel);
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
                    Theme.SmallFont, Theme.TextMuted, Theme.Panel);
                none.Margin = new Padding(0, 2, 0, 0);
                _scanResultsPanel.Controls.Add(none);
            }
            else
            {
                for (int index = 0; index < found.Count; index++)
                {
                    int addressValue = found[index];
                    FlatButton chip = new FlatButton();
                    chip.Text = "0x" + addressValue.ToString("X2");
                    chip.ButtonStyle = FlatButtonStyle.Ghost;
                    chip.Font = Theme.MonoSmallFont;
                    chip.Size = new Size(58, 24);
                    chip.Margin = new Padding(0, 0, 6, 6);
                    chip.Click += delegate
                    {
                        _targetAddrBox.Text = "0x" + addressValue.ToString("X2");
                    };
                    _scanResultsPanel.Controls.Add(chip);
                }
            }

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
            byte[] writeData;
            string error;
            int length;
            if (!ParseAddr7(_targetAddrBox.Text, out addr, out error) ||
                !ParseHexBytes(_writeDataBox.Text, out writeData, out error) ||
                !ParseLength(_readLenBox.Text, out length, out error))
            {
                SetResult("输入错误: " + error);
                AppendTxn("WR_READ", "--", "--", "输入错误: " + error);
                return;
            }

            Stopwatch watch = Stopwatch.StartNew();
            byte[] data;
            byte status = _mfb.I2cMasterWriteRead(addr, writeData, (byte)length, out data);
            watch.Stop();
            string addrText = "0x" + addr.ToString("X2");
            string dataText = HexString(writeData);
            if (status == MfbProtocol.StatusOk && data != null)
            {
                SetResult(FormatResult(data) + "\r\n耗时 " + watch.ElapsedMilliseconds + " ms");
                AppendTxn("WR_READ", addrText, dataText + " -> " + length + " B",
                    HexString(data));
            }
            else
            {
                string reason = MfbProtocol.StatusText(status);
                SetResult("写后读失败: " + reason);
                AppendTxn("WR_READ", addrText, dataText, "FAIL: " + reason);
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
                AppendEventLine("应答数据错误: " + error);
                return;
            }
            byte status = _mfb.I2cSlaveSetTx(data);
            if (status != MfbProtocol.StatusOk)
            {
                AppendEventLine("更新应答数据失败: " + MfbProtocol.StatusText(status));
                return;
            }
            _slaveTxLen = data.Length;
            AppendEventLine("应答数据已更新 (" + data.Length + " B): " + HexString(data));
            I2cState state;
            if (_mfb.I2cGetState(out state) == MfbProtocol.StatusOk && state != null)
            {
                UpdateStateLabels(state);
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
                    AppendEventLine("ADDR+W " + addrText);
                    break;
                case MfbProtocol.I2cEventAddrRead:
                    AppendEventLine("ADDR+R " + addrText);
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
                        AppendEventLine("RX_DONE " + data.Length + " B: " + HexString(data));
                        RefreshSlaveStatusOnly();
                    }
                    break;
                case MfbProtocol.I2cEventTxDone:
                    AppendEventLine("TX_DONE (" + _slaveTxLen + " B)");
                    break;
                case MfbProtocol.I2cEventError:
                    AppendEventLine("ERROR 总线错误");
                    break;
                default:
                    AppendEventLine("EVENT " + i2cEvent.EventType.ToString());
                    break;
            }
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

        // ================= 工具 =================

        private void AppendTxn(string operation, string address, string data, string result)
        {
            string line = string.Format("[{0}] {1,-7} {2,-8} {3} -> {4}{5}",
                DateTime.Now.ToString("HH:mm:ss.fff"), operation, address, data, result,
                Environment.NewLine);
            _txnLogBox.AppendText(line);
            _txnLogBox.SelectionStart = _txnLogBox.TextLength;
            _txnLogBox.ScrollToCaret();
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
            length = 0;
            error = string.Empty;
            if (!int.TryParse((text ?? string.Empty).Trim(), out length) ||
                length < 1 || length > 64)
            {
                error = "读长度无效（1-64）";
                return false;
            }
            return true;
        }

        private static bool ParseHexBytes(string text, out byte[] data, out string error)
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
            if (tokens.Length > 64)
            {
                error = "数据超过 64 字节";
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
