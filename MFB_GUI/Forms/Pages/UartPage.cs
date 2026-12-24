using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO.Ports;
using System.Text;
using System.Windows.Forms;

using Mfb.Gui.Common;
using Mfb.Gui.Controls;
using Mfb.Gui.Services;

namespace Mfb.Gui.Pages
{
    /// <summary>
    /// USB-UART 透传页：配置串口参数、收发数据与流量统计。
    /// 只做界面绑定与数据展示，串口操作全部交给 UartService。
    /// </summary>
    public class UartPage : UserControl
    {
        private const int MaxReceiveLines = 2000;
        private const int HexBytesPerLine = 16;
        private const int RxIdleBreakMs = 60;

        private readonly UartService _uart;
        private readonly MfbClient _mfb;
        private readonly Timer _rxFlushTimer;
        private readonly Timer _autoSendTimer;

        private Panel _headerPanel;
        private StatusPill _pageStatusPill;
        private FlatButton _clearButton;
        private ComboBox _baudCombo;
        private ComboBox _dataBitsCombo;
        private ComboBox _parityCombo;
        private ComboBox _stopBitsCombo;
        private RichTextBox _receiveBox;
        private TextBox _sendBox;
        private DarkCheckBox _hexReceiveCheck;
        private DarkCheckBox _timestampCheck;
        private DarkCheckBox _autoScrollCheck;
        private DarkCheckBox _hexSendCheck;
        private DarkCheckBox _newLineCheck;
        private DarkCheckBox _autoSendCheck;
        private TextBox _autoSendIntervalBox;
        private bool _suppressAutoSendEvent;
        private Label _rxTxLabel;
        private Label _statRxValue;
        private Label _statTxValue;
        private Label _paramPortValue;
        private Label _paramBaudValue;
        private Label _paramFormatValue;
        private Label _paramStateValue;
        private int _rxBytes;
        private int _txBytes;
        private bool _receiveAtLineStart = true;
        private bool _receiveLineHasPayload;
        private bool _rxPendingCr;
        private int _rxHexBytesOnLine;
        private readonly object _rxLock = new object();
        private readonly List<byte> _rxPending = new List<byte>();
        private bool _rxDrainScheduled;
        private readonly StringBuilder _segBuilder = new StringBuilder();
        private Color _segColor = Color.Empty;

        /// <summary>
        /// 串口当前是否已打开。
        /// </summary>
        public bool IsOpen
        {
            get { return _uart.IsOpen; }
        }

        /// <summary>
        /// 创建 USB-UART 页并共享外部传入的串口服务与协议客户端。
        /// </summary>
        public UartPage(UartService uart, MfbClient mfb)
        {
            _uart = uart;
            _mfb = mfb;

            BackColor = Theme.Background;
            Dock = DockStyle.Fill;
            Padding = new Padding(22, 18, 22, 16);

            _rxFlushTimer = new Timer();
            _rxFlushTimer.Interval = RxIdleBreakMs;
            _rxFlushTimer.Tick += OnRxFlushTimerTick;

            _autoSendTimer = new Timer();
            _autoSendTimer.Interval = 1000;
            _autoSendTimer.Tick += OnAutoSendTimerTick;

            BuildLayout();

            _mfb.UartDataReceived += OnDataReceived;
            _mfb.InfoChanged += OnMfbInfoChanged;
            _uart.StatusChanged += OnServiceStatusChanged;
            _uart.ErrorOccurred += OnServiceErrorOccurred;

            UpdateConnectionUi(false);
        }

        /// <summary>
        /// 按当前参数栏配置打开指定串口。失败时返回 false，并通过
        /// errorTitle（短状态标签）和 errorDetail（完整提示）告知原因。
        /// </summary>
        public bool OpenPort(string portName, out string errorTitle, out string errorDetail)
        {
            errorTitle = string.Empty;
            errorDetail = string.Empty;

            if (string.IsNullOrEmpty(portName))
            {
                errorTitle = "未选择设备";
                errorDetail = "未选择串口设备，请先刷新设备列表后再试。";
                AppendSystemLine(errorDetail, Theme.Yellow);
                return false;
            }

            int baudRate;
            int dataBits;
            Parity parity;
            StopBits stopBits;
            string error;
            if (!TryReadLineSettings(out baudRate, out dataBits, out parity, out stopBits, out error))
            {
                errorTitle = "参数无效";
                errorDetail = error;
                AppendSystemLine(error, Theme.Yellow);
                return false;
            }

            try
            {
                _uart.Open(portName, baudRate, dataBits, parity, stopBits);
                ProbeAfterOpen();
                return true;
            }
            catch (Exception ex)
            {
                DescribeOpenError(portName, ex, out errorTitle, out errorDetail);
                AppendSystemLine(errorDetail, Theme.Red);
                UpdateConnectionUi(false);
                return false;
            }
        }

        /// <summary>
        /// 把串口打开异常翻译成用户可读的标题和提示。
        /// </summary>
        private static void DescribeOpenError(string portName, Exception ex,
            out string errorTitle, out string errorDetail)
        {
            if (ex is UnauthorizedAccessException)
            {
                errorTitle = "端口被占用";
                errorDetail = string.Format(
                    "{0} 正被其他程序占用（访问被拒绝），无法连接。\r\n" +
                    "请关闭占用该 COM 口的程序（或另一个 MFB Studio 窗口）后重试。",
                    portName);
                return;
            }
            if (ex is System.IO.IOException)
            {
                errorTitle = "设备不可用";
                errorDetail = string.Format(
                    "{0} 无法打开：设备不存在或已断开。\r\n" +
                    "请检查 USB 连接后点击「刷新」，再重新连接。",
                    portName);
                return;
            }
            errorTitle = "连接失败";
            errorDetail = string.Format("打开 {0} 失败：{1}", portName, ex.Message);
        }

        /// <summary>
        /// 关闭串口。
        /// </summary>
        public void ClosePort()
        {
            _uart.Close();
        }

        /// <summary>
        /// 在接收区追加一条黄色提示（例如固件模式与当前页面不匹配）。
        /// </summary>
        public void ShowWarning(string message)
        {
            AppendSystemLine(message, Theme.Yellow);
        }

        private void ProbeAfterOpen()
        {
            if (_mfb.Probe())
            {
                MfbInfo info = _mfb.Info;
                if (info != null)
                {
                    AppendSystemLine(string.Format("已连接 MFB 固件 {0}（协议 v{1}），当前工作模式：{2}",
                        AppInfo.FirmwareVersionText(info), info.ProtocolVersion,
                        MfbProtocol.ModeName(info.ActiveMode)), Theme.TextDim);
                    if (info.ActiveMode != MfbProtocol.ModeUart)
                    {
                        ShowWarning(string.Format(
                            "当前设备工作模式为 {0}，不是 UART；请点击顶部「模式」按钮切换到 UART。",
                            MfbProtocol.ModeName(info.ActiveMode)));
                    }
                }
            }
            else
            {
                AppendSystemLine("未检测到 MFB 协议应答：请确认固件已升级为 MFB Studio 命令固件。", Theme.Yellow);
            }
        }

        private bool TryReadLineSettings(out int baudRate, out int dataBits,
            out Parity parity, out StopBits stopBits, out string error)
        {
            baudRate = 115200;
            dataBits = 8;
            parity = Parity.None;
            stopBits = StopBits.One;
            error = string.Empty;

            if (!int.TryParse(_baudCombo.Text, out baudRate) || baudRate <= 0)
            {
                error = "波特率无效: " + _baudCombo.Text;
                return false;
            }
            if (!int.TryParse(_dataBitsCombo.Text, out dataBits))
            {
                dataBits = 8;
            }
            if (_parityCombo.Text == "Odd")
            {
                parity = Parity.Odd;
            }
            else if (_parityCombo.Text == "Even")
            {
                parity = Parity.Even;
            }
            if (_stopBitsCombo.Text == "1.5")
            {
                stopBits = StopBits.OnePointFive;
            }
            else if (_stopBitsCombo.Text == "2")
            {
                stopBits = StopBits.Two;
            }
            return true;
        }

        private void ApplySerialSettings()
        {
            int baudRate;
            int dataBits;
            Parity parity;
            StopBits stopBits;
            string error;
            if (!TryReadLineSettings(out baudRate, out dataBits, out parity, out stopBits, out error))
            {
                AppendSystemLine(error, Theme.Yellow);
                return;
            }

            if (!_uart.IsOpen)
            {
                UpdateConnectionUi(false);
                AppendSystemLine(string.Format("参数已设为 {0} {1}，连接时生效",
                    baudRate, BuildFormatText()), Theme.TextDim);
                return;
            }

            try
            {
                _uart.ApplySettings(baudRate, dataBits, parity, stopBits);
            }
            catch (Exception ex)
            {
                AppendSystemLine("应用串口参数失败: " + ex.Message, Theme.Red);
                UpdateConnectionUi(false);
                return;
            }

            UpdateConnectionUi(true);
            ProbeAfterOpen();
            AppendSystemLine(string.Format("已应用串口参数: {0} {1}",
                baudRate, BuildFormatText()), Theme.Green);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _rxFlushTimer.Stop();
                _rxFlushTimer.Dispose();
                _autoSendTimer.Stop();
                _autoSendTimer.Dispose();
                _mfb.UartDataReceived -= OnDataReceived;
                _mfb.InfoChanged -= OnMfbInfoChanged;
                _uart.StatusChanged -= OnServiceStatusChanged;
                _uart.ErrorOccurred -= OnServiceErrorOccurred;
            }
            base.Dispose(disposing);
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

            TableLayoutPanel mainGrid = new TableLayoutPanel();
            mainGrid.Dock = DockStyle.Fill;
            mainGrid.BackColor = Theme.Background;
            mainGrid.Margin = new Padding(0, 8, 0, 0);
            mainGrid.ColumnCount = 2;
            mainGrid.RowCount = 1;
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 74F));
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26F));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(mainGrid, 0, 2);

            TableLayoutPanel leftColumn = new TableLayoutPanel();
            leftColumn.Dock = DockStyle.Fill;
            leftColumn.BackColor = Theme.Background;
            leftColumn.Margin = new Padding(0, 0, 12, 0);
            leftColumn.ColumnCount = 1;
            leftColumn.RowCount = 2;
            leftColumn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 71F));
            leftColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 29F));
            mainGrid.Controls.Add(leftColumn, 0, 0);

            leftColumn.Controls.Add(CreateReceiveCard(), 0, 0);
            leftColumn.Controls.Add(CreateSendCard(), 0, 1);
            mainGrid.Controls.Add(CreateRightColumn(), 1, 0);
        }

        private Panel CreateHeader()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            header.BackColor = Theme.Background;
            header.Margin = new Padding(0);
            _headerPanel = header;

            Label title = new Label();
            title.Text = "USB-UART 透传";
            title.Font = Theme.TitleFont;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Background;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(0, 0);

            Label subtitle = new Label();
            subtitle.Text = "USB CDC ↔ USART1 · PA9 (TX) / PA10 (RX)";
            subtitle.Font = Theme.MonoSmallFont;
            subtitle.ForeColor = Theme.TextMuted;
            subtitle.BackColor = Theme.Background;
            subtitle.AutoSize = true;
            subtitle.UseMnemonic = false;
            subtitle.Location = new Point(0, 30);

            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            _pageStatusPill = new StatusPill();
            _pageStatusPill.Location = new Point(500, 5);
            header.Controls.Add(_pageStatusPill);

            _clearButton = new FlatButton();
            _clearButton.Text = "清空接收";
            _clearButton.Size = new Size(78, 30);
            _clearButton.Click += delegate
            {
                ClearReceiveLog();
            };
            header.Controls.Add(_clearButton);

            header.Resize += delegate
            {
                LayoutHeaderButtons();
            };
            _pageStatusPill.SizeChanged += delegate
            {
                LayoutHeaderButtons();
            };
            _clearButton.SizeChanged += delegate
            {
                LayoutHeaderButtons();
            };
            return header;
        }

        private void LayoutHeaderButtons()
        {
            if (_headerPanel == null || _clearButton == null || _pageStatusPill == null)
            {
                return;
            }
            float scale = _clearButton.Height > 0 ? _clearButton.Height / 30F : 1F;
            int buttonX = _headerPanel.Width - _clearButton.Width;
            _clearButton.Location = new Point(buttonX, (int)(2F * scale));
            _pageStatusPill.Location = new Point(buttonX - _pageStatusPill.Width - (int)(10F * scale),
                (int)(5F * scale));
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutHeaderButtons();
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
            flow.Padding = new Padding(14, 8, 14, 6);
            card.Controls.Add(flow);

            _baudCombo = CreateCombo(new object[]
            {
                "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600"
            }, 92, 4);
            _baudCombo.DropDownStyle = ComboBoxStyle.DropDown;
            flow.Controls.Add(CreateFieldLabel("波特率"));
            flow.Controls.Add(_baudCombo);

            _dataBitsCombo = CreateCombo(new object[] { "5", "6", "7", "8" }, 52, 3);
            flow.Controls.Add(CreateFieldLabel("数据位"));
            flow.Controls.Add(_dataBitsCombo);

            _parityCombo = CreateCombo(new object[] { "None", "Odd", "Even" }, 80, 0);
            flow.Controls.Add(CreateFieldLabel("校验"));
            flow.Controls.Add(_parityCombo);

            _stopBitsCombo = CreateCombo(new object[] { "1", "1.5", "2" }, 62, 0);
            flow.Controls.Add(CreateFieldLabel("停止位"));
            flow.Controls.Add(_stopBitsCombo);

            FlatButton applyButton = new FlatButton();
            applyButton.Text = "应用设置";
            applyButton.ButtonStyle = FlatButtonStyle.Primary;
            applyButton.Size = new Size(84, 28);
            applyButton.Margin = new Padding(2, 0, 10, 0);
            applyButton.Click += delegate
            {
                ApplySerialSettings();
            };
            flow.Controls.Add(applyButton);

            return card;
        }

        private CardPanel CreateReceiveCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 12);
            card.Padding = new Padding(14, 10, 14, 12);
            card.BackColor = Theme.Background;

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Panel;
            body.ColumnCount = 1;
            body.RowCount = 2;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            card.Controls.Add(body);

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Fill;
            topBar.BackColor = Theme.Panel;
            topBar.Margin = new Padding(0);
            body.Controls.Add(topBar, 0, 0);

            Panel accent = new Panel();
            accent.BackColor = Theme.Green;
            accent.Size = new Size(3, 12);
            accent.Location = new Point(0, 7);
            topBar.Controls.Add(accent);

            Label title = new Label();
            title.Text = "接收区";
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Panel;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(9, 4);
            topBar.Controls.Add(title);

            _rxTxLabel = new Label();
            _rxTxLabel.Text = "RX 0 B · TX 0 B";
            _rxTxLabel.Font = Theme.MonoSmallFont;
            _rxTxLabel.ForeColor = Theme.TextMuted;
            _rxTxLabel.BackColor = Theme.Panel;
            _rxTxLabel.AutoSize = true;
            _rxTxLabel.UseMnemonic = false;
            _rxTxLabel.Location = new Point(66, 6);
            topBar.Controls.Add(_rxTxLabel);

            FlowLayoutPanel tools = new FlowLayoutPanel();
            tools.Dock = DockStyle.Right;
            tools.AutoSize = true;
            tools.BackColor = Theme.Panel;
            tools.FlowDirection = FlowDirection.LeftToRight;
            tools.WrapContents = false;
            tools.Padding = new Padding(0, 1, 0, 0);
            topBar.Controls.Add(tools);

            _hexReceiveCheck = CreateCheckBox("HEX", false);
            _timestampCheck = CreateCheckBox("时间戳", true);
            _autoScrollCheck = CreateCheckBox("自动滚动", true);
            tools.Controls.Add(_hexReceiveCheck);
            tools.Controls.Add(_timestampCheck);
            tools.Controls.Add(_autoScrollCheck);

            FlatButton clearSmall = new FlatButton();
            clearSmall.Text = "清空";
            clearSmall.Size = new Size(52, 24);
            clearSmall.Margin = new Padding(0, 0, 0, 0);
            clearSmall.Click += delegate
            {
                ClearReceiveLog();
            };
            tools.Controls.Add(clearSmall);

            Panel consoleWrapper = new Panel();
            consoleWrapper.Dock = DockStyle.Fill;
            consoleWrapper.BackColor = Theme.Input;
            consoleWrapper.Margin = new Padding(0, 2, 0, 0);
            consoleWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(consoleWrapper, 0, 1);

            _receiveBox = new RichTextBox();
            _receiveBox.Dock = DockStyle.Fill;
            _receiveBox.BackColor = Theme.Input;
            _receiveBox.ForeColor = Theme.Text;
            _receiveBox.Font = Theme.MonoFont;
            _receiveBox.BorderStyle = BorderStyle.None;
            _receiveBox.ReadOnly = true;
            _receiveBox.DetectUrls = false;
            _receiveBox.WordWrap = false;
            _receiveBox.HideSelection = false;
            _receiveBox.ScrollBars = RichTextBoxScrollBars.Both;
            consoleWrapper.Controls.Add(_receiveBox);

            return card;
        }

        private CardPanel CreateSendCard()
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
            body.RowCount = 3;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            card.Controls.Add(body);

            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Fill;
            topBar.BackColor = Theme.Panel;
            topBar.Margin = new Padding(0);
            body.Controls.Add(topBar, 0, 0);

            Label title = new Label();
            title.Text = "发送区";
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Panel;
            title.AutoSize = true;
            title.UseMnemonic = false;
            title.Location = new Point(0, 2);
            topBar.Controls.Add(title);

            FlowLayoutPanel topTools = new FlowLayoutPanel();
            topTools.Dock = DockStyle.Right;
            topTools.AutoSize = true;
            topTools.BackColor = Theme.Panel;
            topTools.FlowDirection = FlowDirection.LeftToRight;
            topTools.WrapContents = false;
            topTools.Padding = new Padding(0, 0, 0, 0);
            topBar.Controls.Add(topTools);

            _hexSendCheck = CreateCheckBox("HEX 发送", false);
            _newLineCheck = CreateCheckBox("发送新行 (CRLF)", true);
            topTools.Controls.Add(_hexSendCheck);
            topTools.Controls.Add(_newLineCheck);

            Panel inputWrapper = new Panel();
            inputWrapper.Dock = DockStyle.Fill;
            inputWrapper.BackColor = Theme.Input;
            inputWrapper.Margin = new Padding(0, 4, 0, 4);
            inputWrapper.Padding = new Padding(8, 6, 8, 6);
            body.Controls.Add(inputWrapper, 0, 1);

            _sendBox = new TextBox();
            _sendBox.Dock = DockStyle.Fill;
            _sendBox.Multiline = true;
            _sendBox.BorderStyle = BorderStyle.None;
            _sendBox.BackColor = Theme.Input;
            _sendBox.ForeColor = Theme.Text;
            _sendBox.Font = Theme.MonoFont;
            _sendBox.ScrollBars = ScrollBars.Vertical;
            inputWrapper.Controls.Add(_sendBox);

            Panel bottomBar = new Panel();
            bottomBar.Dock = DockStyle.Fill;
            bottomBar.BackColor = Theme.Panel;
            bottomBar.Margin = new Padding(0);
            body.Controls.Add(bottomBar, 0, 2);

            FlowLayoutPanel leftTools = new FlowLayoutPanel();
            leftTools.Dock = DockStyle.Left;
            leftTools.AutoSize = true;
            leftTools.BackColor = Theme.Panel;
            leftTools.FlowDirection = FlowDirection.LeftToRight;
            leftTools.WrapContents = false;
            leftTools.Padding = new Padding(0, 5, 0, 0);
            bottomBar.Controls.Add(leftTools);

            _autoSendCheck = CreateCheckBox("定时发送", false);
            _autoSendCheck.CheckedChanged += OnAutoSendCheckChanged;
            leftTools.Controls.Add(_autoSendCheck);

            _autoSendIntervalBox = new TextBox();
            _autoSendIntervalBox.Text = "1000";
            _autoSendIntervalBox.Width = 64;
            _autoSendIntervalBox.Font = Theme.MonoSmallFont;
            _autoSendIntervalBox.BackColor = Theme.Input;
            _autoSendIntervalBox.ForeColor = Theme.Text;
            _autoSendIntervalBox.BorderStyle = BorderStyle.FixedSingle;
            _autoSendIntervalBox.Margin = new Padding(0, 3, 4, 0);
            _autoSendIntervalBox.TextChanged += OnAutoSendIntervalChanged;
            leftTools.Controls.Add(_autoSendIntervalBox);

            Label intervalUnit = new Label();
            intervalUnit.Text = "ms";
            intervalUnit.Font = Theme.SmallFont;
            intervalUnit.ForeColor = Theme.TextMuted;
            intervalUnit.BackColor = Theme.Panel;
            intervalUnit.AutoSize = true;
            intervalUnit.UseMnemonic = false;
            intervalUnit.Margin = new Padding(0, 7, 0, 0);
            leftTools.Controls.Add(intervalUnit);

            FlowLayoutPanel rightTools = new FlowLayoutPanel();
            rightTools.Dock = DockStyle.Right;
            rightTools.AutoSize = true;
            rightTools.BackColor = Theme.Panel;
            rightTools.FlowDirection = FlowDirection.LeftToRight;
            rightTools.WrapContents = false;
            rightTools.Padding = new Padding(0, 4, 4, 0);
            bottomBar.Controls.Add(rightTools);

            FlatButton sendButton = new FlatButton();
            sendButton.Text = "发送";
            sendButton.ButtonStyle = FlatButtonStyle.Primary;
            sendButton.Size = new Size(92, 28);
            sendButton.Margin = new Padding(0, 0, 0, 0);
            sendButton.Click += delegate { SendCurrentInput(false); };
            rightTools.Controls.Add(sendButton);

            return card;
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
            column.RowStyles.Add(new RowStyle(SizeType.Percent, 30F));
            column.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));
            column.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));

            CardPanel statsCard = CreateKvCard("流量统计",
                new string[] { "RX 接收", "TX 发送", "帧错误", "溢出 / 丢弃" },
                new string[] { "0 B", "0 B", "0", "0 / 0" },
                new Color[] { Theme.Green, Theme.Accent, Theme.Text, Theme.Text }, true);
            statsCard.Margin = new Padding(0, 0, 0, 12);
            column.Controls.Add(statsCard, 0, 0);

            CardPanel paramsCard = CreateKvCard("串口参数",
                new string[] { "端口", "波特率", "格式", "状态" },
                new string[] { "--", "--", "--", "已关闭" },
                new Color[] { Theme.Text, Theme.Text, Theme.Text, Theme.TextDim }, false);
            paramsCard.Margin = new Padding(0, 0, 0, 12);
            column.Controls.Add(paramsCard, 0, 1);

            // CreateKvCard 把值标签按顺序挂在 Tag 上不方便，这里单独再存一次引用
            Label[] statValues = CollectValueLabels(statsCard);
            if (statValues.Length >= 2)
            {
                _statRxValue = statValues[0];
                _statTxValue = statValues[1];
            }
            Label[] paramValues = CollectValueLabels(paramsCard);
            if (paramValues.Length >= 4)
            {
                _paramPortValue = paramValues[0];
                _paramBaudValue = paramValues[1];
                _paramFormatValue = paramValues[2];
                _paramStateValue = paramValues[3];
            }

            CardPanel noteCard = CreateNoteCard();
            column.Controls.Add(noteCard, 0, 2);

            return column;
        }

        private CardPanel CreateKvCard(string titleText, string[] keys, string[] values,
            Color[] valueColors, bool showResetButton)
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.BackColor = Theme.Background;
            card.Padding = new Padding(14, 12, 14, 12);
            card.Margin = new Padding(0);

            Label title = new Label();
            title.Text = titleText;
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Panel;
            title.AutoSize = false;
            title.Dock = DockStyle.Top;
            title.Height = 24;
            title.TextAlign = ContentAlignment.MiddleLeft;

            TableLayoutPanel table = new TableLayoutPanel();
            table.Dock = DockStyle.Fill;
            table.BackColor = Theme.Panel;
            table.ColumnCount = 2;
            table.RowCount = keys.Length;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48F));
            for (int index = 0; index < keys.Length; index++)
            {
                table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / keys.Length));

                Label keyLabel = new Label();
                keyLabel.Text = keys[index];
                keyLabel.Font = Theme.SmallFont;
                keyLabel.ForeColor = Theme.TextMuted;
                keyLabel.BackColor = Theme.Panel;
                keyLabel.Dock = DockStyle.Fill;
                keyLabel.TextAlign = ContentAlignment.MiddleLeft;
                keyLabel.UseMnemonic = false;
                table.Controls.Add(keyLabel, 0, index);

                Label valueLabel = new Label();
                valueLabel.Text = values[index];
                valueLabel.Font = Theme.MonoSmallFont;
                valueLabel.ForeColor = valueColors[index];
                valueLabel.BackColor = Theme.Panel;
                valueLabel.Dock = DockStyle.Fill;
                valueLabel.TextAlign = ContentAlignment.MiddleRight;
                valueLabel.UseMnemonic = false;
                valueLabel.Tag = "value";
                table.Controls.Add(valueLabel, 1, index);
            }

            if (showResetButton)
            {
                Panel header = new Panel();
                header.Dock = DockStyle.Top;
                header.Height = 28;
                header.BackColor = Theme.Panel;

                title.Dock = DockStyle.Fill;
                header.Controls.Add(title);

                FlatButton resetButton = new FlatButton();
                resetButton.Text = "清零";
                resetButton.ButtonStyle = FlatButtonStyle.Ghost;
                resetButton.Font = Theme.SmallFont;
                resetButton.Size = new Size(56, 24);
                resetButton.Dock = DockStyle.Right;
                resetButton.Click += delegate
                {
                    ResetCounters();
                };
                header.Controls.Add(resetButton);

                card.Controls.Add(table);
                card.Controls.Add(header);
            }
            else
            {
                card.Controls.Add(table);
                card.Controls.Add(title);
            }
            return card;
        }

        private void ResetCounters()
        {
            _rxBytes = 0;
            _txBytes = 0;
            UpdateCounters();
            AppendSystemLine("流量统计已清零", Theme.TextDim);
        }

        private static Label[] CollectValueLabels(CardPanel card)
        {
            System.Collections.Generic.List<Label> labels =
                new System.Collections.Generic.List<Label>();
            foreach (Control control in card.Controls)
            {
                CollectValueLabelsRecursive(control, labels);
            }
            return labels.ToArray();
        }

        private static void CollectValueLabelsRecursive(Control parent,
            System.Collections.Generic.List<Label> labels)
        {
            foreach (Control control in parent.Controls)
            {
                Label label = control as Label;
                if (label != null && label.Tag is string && (string)label.Tag == "value")
                {
                    labels.Add(label);
                }
                else
                {
                    CollectValueLabelsRecursive(control, labels);
                }
            }
        }

        private CardPanel CreateNoteCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.BackColor = Theme.Background;
            card.Padding = new Padding(14, 12, 14, 12);
            card.Margin = new Padding(0);

            Label title = new Label();
            title.Text = "说明";
            title.Font = Theme.BaseFontBold;
            title.ForeColor = Theme.TextBright;
            title.BackColor = Theme.Panel;
            title.AutoSize = false;
            title.Dock = DockStyle.Top;
            title.Height = 24;
            title.TextAlign = ContentAlignment.MiddleLeft;

            Label body = new Label();
            body.Text = "固件通过 MFB 命令协议将 UART 数据转发到 USART1（PA9 TX / PA10 RX），波特率等参数由 CDC Line Coding 下发。请先确认顶部「模式」为 UART。";
            body.Font = Theme.SmallFont;
            body.ForeColor = Theme.TextMuted;
            body.BackColor = Theme.Panel;
            body.AutoSize = false;
            body.Dock = DockStyle.Fill;
            body.UseMnemonic = false;

            card.Controls.Add(body);
            card.Controls.Add(title);
            return card;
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

        private static ComboBox CreateCombo(object[] items, int width, int selectedIndex)
        {
            ComboBox combo = new ComboBox();
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.FlatStyle = FlatStyle.Flat;
            combo.BackColor = Theme.Input;
            combo.ForeColor = Theme.Text;
            combo.Font = Theme.BaseFont;
            combo.Width = width;
            combo.Margin = new Padding(0, 0, 12, 0);
            combo.Items.AddRange(items);
            if (selectedIndex >= 0 && selectedIndex < items.Length)
            {
                combo.SelectedIndex = selectedIndex;
            }
            return combo;
        }

        private static DarkCheckBox CreateCheckBox(string text, bool isChecked)
        {
            DarkCheckBox checkBox = new DarkCheckBox();
            checkBox.Text = text;
            checkBox.Checked = isChecked;
            checkBox.ForeColor = Theme.TextDim;
            checkBox.Font = Theme.SmallFont;
            checkBox.Margin = new Padding(0, 4, 10, 0);
            return checkBox;
        }

        private void SendCurrentInput(bool quiet)
        {
            if (!_uart.IsOpen)
            {
                if (!quiet)
                {
                    AppendSystemLine("串口未打开，请先在顶部工具栏连接设备", Theme.Yellow);
                }
                return;
            }

            byte[] data = BuildSendBytes(quiet);
            if (data == null || data.Length == 0)
            {
                return;
            }

            if (!_mfb.IsProtocolAvailable)
            {
                if (!quiet)
                {
                    AppendSystemLine("MFB 协议未就绪，无法发送；请重新连接或升级固件。", Theme.Yellow);
                }
                return;
            }

            byte status = _mfb.UartSend(data);
            if (status == MfbProtocol.StatusOk)
            {
                _txBytes += data.Length;
                UpdateCounters();
                string body = _hexSendCheck.Checked
                    ? FormatHex(data)
                    : EscapeText(Encoding.UTF8.GetString(data));
                AppendLine("TX", Theme.Accent, body, Theme.Text);
            }
            else if (!quiet)
            {
                AppendSystemLine("串口发送失败: " + MfbProtocol.StatusText(status), Theme.Red);
            }
        }

        private byte[] BuildSendBytes(bool quiet)
        {
            if (_hexSendCheck.Checked)
            {
                string raw = _sendBox.Text ?? string.Empty;
                string[] tokens = raw.Split(new char[] { ' ', '\t', '\r', '\n', ',' },
                    StringSplitOptions.RemoveEmptyEntries);
                byte[] result = new byte[tokens.Length];
                for (int index = 0; index < tokens.Length; index++)
                {
                    string token = tokens[index];
                    if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    {
                        token = token.Substring(2);
                    }
                    byte value;
                    if (token.Length == 0 || token.Length > 2
                        || !byte.TryParse(token, NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture, out value))
                    {
                        if (!quiet)
                        {
                            AppendSystemLine("HEX 格式错误: " + tokens[index], Theme.Yellow);
                        }
                        return null;
                    }
                    result[index] = value;
                }
                return result;
            }

            string text = _sendBox.Text ?? string.Empty;
            if (_newLineCheck.Checked)
            {
                text += "\r\n";
            }
            if (text.Length == 0)
            {
                return null;
            }
            return Encoding.UTF8.GetBytes(text);
        }

        private void OnAutoSendCheckChanged(object sender, EventArgs e)
        {
            if (_suppressAutoSendEvent)
            {
                return;
            }
            if (!_autoSendCheck.Checked)
            {
                _autoSendTimer.Stop();
                AppendSystemLine("已停止定时发送", Theme.TextDim);
                return;
            }

            if (!_uart.IsOpen)
            {
                SetAutoSendCheckedSilently(false);
                AppendSystemLine("请先连接串口再开启定时发送", Theme.Yellow);
                return;
            }

            int interval;
            if (!int.TryParse(_autoSendIntervalBox.Text, out interval) || interval <= 0)
            {
                SetAutoSendCheckedSilently(false);
                AppendSystemLine("定时发送间隔无效（单位 ms）", Theme.Yellow);
                return;
            }
            if (interval < 10)
            {
                interval = 10;
                _autoSendIntervalBox.Text = interval.ToString();
            }

            _autoSendTimer.Interval = interval;
            _autoSendTimer.Start();
            AppendSystemLine(string.Format("已开启定时发送，间隔 {0} ms", interval), Theme.TextDim);
        }

        private void OnAutoSendIntervalChanged(object sender, EventArgs e)
        {
            if (!_autoSendTimer.Enabled)
            {
                return;
            }
            int interval;
            if (int.TryParse(_autoSendIntervalBox.Text, out interval) && interval >= 10)
            {
                _autoSendTimer.Interval = interval;
            }
        }

        private void OnAutoSendTimerTick(object sender, EventArgs e)
        {
            if (!_uart.IsOpen)
            {
                _autoSendTimer.Stop();
                SetAutoSendCheckedSilently(false);
                return;
            }
            SendCurrentInput(true);
        }

        private void SetAutoSendCheckedSilently(bool checkedValue)
        {
            _suppressAutoSendEvent = true;
            _autoSendCheck.Checked = checkedValue;
            _suppressAutoSendEvent = false;
        }

        private void OnDataReceived(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return;
            }

            /* 串口线程收到数据先入队，只调度一次 UI 批量刷新，
               避免每帧/每字节一次 BeginInvoke 把 UI 消息队列塞满（BUG-001）。 */
            bool schedule = false;
            lock (_rxLock)
            {
                _rxPending.AddRange(data);
                if (!_rxDrainScheduled)
                {
                    _rxDrainScheduled = true;
                    schedule = true;
                }
            }

            if (schedule)
            {
                try
                {
                    BeginInvoke(new Action(DrainPendingRx));
                }
                catch (InvalidOperationException)
                {
                    lock (_rxLock)
                    {
                        _rxDrainScheduled = false;
                    }
                }
            }
        }

        private void DrainPendingRx()
        {
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                lock (_rxLock)
                {
                    _rxPending.Clear();
                    _rxDrainScheduled = false;
                }
                return;
            }

            byte[] chunk;
            lock (_rxLock)
            {
                if (_rxPending.Count == 0)
                {
                    _rxDrainScheduled = false;
                    return;
                }
                chunk = _rxPending.ToArray();
                _rxPending.Clear();
            }

            _rxBytes += chunk.Length;
            UpdateCounters();

            _rxFlushTimer.Stop();
            _rxFlushTimer.Start();
            AppendReceivedStream(chunk);

            bool reschedule;
            lock (_rxLock)
            {
                reschedule = _rxPending.Count > 0;
                if (!reschedule)
                {
                    _rxDrainScheduled = false;
                }
            }
            if (reschedule)
            {
                try
                {
                    BeginInvoke(new Action(DrainPendingRx));
                }
                catch (InvalidOperationException)
                {
                    lock (_rxLock)
                    {
                        _rxDrainScheduled = false;
                    }
                }
            }
        }

        private void OnRxFlushTimerTick(object sender, EventArgs e)
        {
            _rxFlushTimer.Stop();
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                return;
            }
            if (!_receiveAtLineStart)
            {
                EndReceiveLine();
                _rxPendingCr = false;
                ScrollReceiveToEnd();
            }
        }

        private void OnMfbInfoChanged(MfbInfo info)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<MfbInfo>(OnMfbInfoChanged), info);
                return;
            }
            UpdateConnectionUi(_uart.IsOpen);
        }

        private void OnServiceStatusChanged(string status)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnServiceStatusChanged), status);
                return;
            }

            UpdateConnectionUi(_uart.IsOpen);
            AppendSystemLine(status, _uart.IsOpen ? Theme.Green : Theme.TextDim);
        }

        private void OnServiceErrorOccurred(string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnServiceErrorOccurred), message);
                return;
            }

            UpdateConnectionUi(false);
            AppendSystemLine(message, Theme.Red);
        }

        private void UpdateConnectionUi(bool connected)
        {
            if (!connected && _autoSendTimer != null && _autoSendTimer.Enabled)
            {
                _autoSendTimer.Stop();
                SetAutoSendCheckedSilently(false);
                AppendSystemLine("串口已断开，定时发送已停止", Theme.Yellow);
            }
            MfbInfo info = _mfb.Info;
            bool uartActive = !_mfb.IsProtocolAvailable || info == null ||
                              info.ActiveMode == MfbProtocol.ModeUart;
            string modeName = (info != null) ? MfbProtocol.ModeName(info.ActiveMode) : string.Empty;

            if (connected && !uartActive)
            {
                _pageStatusPill.SetPill("已连接 · " + modeName + " 模式（非 UART）",
                    Theme.Yellow, Theme.Yellow,
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.12F),
                    UiUtils.Blend(Theme.Panel, Theme.Yellow, 0.40F));
            }
            else if (connected)
            {
                _pageStatusPill.SetPill("串口已打开", Theme.Green, Theme.Green,
                    UiUtils.Blend(Theme.Panel, Theme.Green, 0.12F),
                    UiUtils.Blend(Theme.Panel, Theme.Green, 0.40F));
            }
            else
            {
                _pageStatusPill.SetPill("未连接", Theme.TextDim, Theme.TextMuted,
                    Theme.PanelAlt, Theme.Border);
            }
            LayoutHeaderButtons();

            if (_paramPortValue != null)
            {
                _paramPortValue.Text = connected ? _uart.PortName : "--";
                _paramBaudValue.Text = connected ? _baudCombo.Text : "--";
                _paramFormatValue.Text = BuildFormatText();
                if (!connected)
                {
                    _paramStateValue.Text = "未连接";
                    _paramStateValue.ForeColor = Theme.TextDim;
                }
                else if (!uartActive)
                {
                    _paramStateValue.Text = "未启用（" + modeName + " 模式）";
                    _paramStateValue.ForeColor = Theme.Yellow;
                }
                else
                {
                    _paramStateValue.Text = "已打开";
                    _paramStateValue.ForeColor = Theme.Green;
                }
            }
        }

        private string BuildFormatText()
        {
            char parityChar = 'N';
            if (_parityCombo.Text == "Odd")
            {
                parityChar = 'O';
            }
            else if (_parityCombo.Text == "Even")
            {
                parityChar = 'E';
            }
            return string.Format("{0}{1}{2}", _dataBitsCombo.Text, parityChar, _stopBitsCombo.Text);
        }

        private void UpdateCounters()
        {
            string summary = string.Format("RX {0:N0} B · TX {1:N0} B", _rxBytes, _txBytes);
            if (_rxTxLabel != null)
            {
                _rxTxLabel.Text = summary;
            }
            if (_statRxValue != null)
            {
                _statRxValue.Text = string.Format("{0:N0} B", _rxBytes);
            }
            if (_statTxValue != null)
            {
                _statTxValue.Text = string.Format("{0:N0} B", _txBytes);
            }
        }

        private void AppendSystemLine(string message, Color color)
        {
            AppendLine("SYS", color, message, Theme.TextMuted);
        }

        private void AppendLine(string tag, Color tagColor, string body, Color bodyColor)
        {
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                return;
            }

            TrimReceiveBoxIfNeeded();
            FlushReceiveSegment();

            if (!_receiveAtLineStart)
            {
                EndReceiveLine();
            }

            if (_timestampCheck.Checked)
            {
                AppendReceiveText("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] ", Theme.TextMuted);
            }
            AppendReceiveText(tag + " ", tagColor);
            AppendReceiveText(body + Environment.NewLine, bodyColor);

            _receiveAtLineStart = true;
            _receiveLineHasPayload = false;
            _rxPendingCr = false;
            ScrollReceiveToEnd();
        }

        /// <summary>
        /// 接收数据按“字节流”连续显示：同一行内不因为 USB/串口分包而换行，
        /// 只有数据本身带 CR/LF 时才换行；HEX 模式按空格分隔连续追加。
        /// </summary>
        private void AppendReceivedStream(byte[] data)
        {
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                return;
            }

            try
            {
                TrimReceiveBoxIfNeeded();

                if (_hexReceiveCheck.Checked)
                {
                    for (int index = 0; index < data.Length; index++)
                    {
                        byte value = data[index];

                        if (_rxHexBytesOnLine >= HexBytesPerLine)
                        {
                            EndReceiveLine();
                        }
                        if (_rxPendingCr && value != 0x0A)
                        {
                            _rxPendingCr = false;
                            EndReceiveLine();
                        }

                        EnsureReceivePrefix();
                        if (_receiveLineHasPayload)
                        {
                            EmitReceiveText(" ", Theme.Text);
                        }
                        EmitReceiveText(value.ToString("X2"), Theme.Text);
                        _receiveLineHasPayload = true;
                        _rxHexBytesOnLine++;

                        if (value == 0x0A)
                        {
                            _rxPendingCr = false;
                            EndReceiveLine();
                        }
                        else if (value == 0x0D)
                        {
                            _rxPendingCr = true;
                        }
                    }
                }
                else
                {
                    for (int index = 0; index < data.Length; index++)
                    {
                        byte value = data[index];
                        if (value == 0x0D)
                        {
                            _rxPendingCr = true;
                            continue;
                        }
                        if (value == 0x0A)
                        {
                            _rxPendingCr = false;
                            if (!_receiveAtLineStart)
                            {
                                EndReceiveLine();
                            }
                            continue;
                        }
                        if (_rxPendingCr)
                        {
                            _rxPendingCr = false;
                            if (!_receiveAtLineStart)
                            {
                                EndReceiveLine();
                            }
                        }

                        EnsureReceivePrefix();
                        string text = (value >= 0x20 && value <= 0x7E)
                            ? ((char)value).ToString()
                            : ".";
                        EmitReceiveText(text, Theme.Text);
                        _receiveLineHasPayload = true;
                    }
                }
            }
            finally
            {
                FlushReceiveSegment();
            }

            ScrollReceiveToEnd();
        }

        private void EnsureReceivePrefix()
        {
            if (!_receiveAtLineStart)
            {
                return;
            }
            if (_timestampCheck.Checked)
            {
                EmitReceiveText("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] ", Theme.TextMuted);
            }
            EmitReceiveText("RX ", Theme.Green);
            _receiveAtLineStart = false;
            _receiveLineHasPayload = false;
        }

        private void EndReceiveLine()
        {
            EmitReceiveText(Environment.NewLine, Theme.Text);
            FlushReceiveSegment();
            _receiveAtLineStart = true;
            _receiveLineHasPayload = false;
            _rxHexBytesOnLine = 0;
        }

        private void EmitReceiveText(string text, Color color)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }
            if (_segBuilder.Length > 0 && color != _segColor)
            {
                FlushReceiveSegment();
            }
            if (_segBuilder.Length == 0)
            {
                _segColor = color;
            }
            _segBuilder.Append(text);
        }

        private void FlushReceiveSegment()
        {
            if (_segBuilder.Length == 0)
            {
                return;
            }
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                _segBuilder.Length = 0;
                return;
            }
            _receiveBox.SelectionStart = _receiveBox.TextLength;
            _receiveBox.SelectionLength = 0;
            _receiveBox.SelectionColor = _segColor;
            _receiveBox.AppendText(_segBuilder.ToString());
            _segBuilder.Length = 0;
        }

        private void AppendReceiveText(string text, Color color)
        {
            _receiveBox.SelectionStart = _receiveBox.TextLength;
            _receiveBox.SelectionLength = 0;
            _receiveBox.SelectionColor = color;
            _receiveBox.AppendText(text);
        }

        private void ScrollReceiveToEnd()
        {
            if (_receiveBox == null || _receiveBox.IsDisposed)
            {
                return;
            }
            if (_autoScrollCheck.Checked)
            {
                _receiveBox.SelectionStart = _receiveBox.TextLength;
                _receiveBox.SelectionLength = 0;
                _receiveBox.ScrollToCaret();
            }
        }

        private void TrimReceiveBoxIfNeeded()
        {
            if (_receiveBox != null && !_receiveBox.IsDisposed
                && _receiveBox.Lines.Length > MaxReceiveLines)
            {
                _receiveBox.Clear();
                ResetReceiveState();
            }
        }

        private void ClearReceiveLog()
        {
            lock (_rxLock)
            {
                _rxPending.Clear();
            }
            _segBuilder.Length = 0;
            if (_receiveBox != null && !_receiveBox.IsDisposed)
            {
                _receiveBox.Clear();
            }
            ResetReceiveState();
        }

        private void ResetReceiveState()
        {
            if (_rxFlushTimer != null)
            {
                _rxFlushTimer.Stop();
            }
            _segBuilder.Length = 0;
            _receiveAtLineStart = true;
            _receiveLineHasPayload = false;
            _rxPendingCr = false;
            _rxHexBytesOnLine = 0;
        }

        private static string FormatHex(byte[] data)
        {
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

        private static string EscapeText(string text)
        {
            return text.Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }
}
