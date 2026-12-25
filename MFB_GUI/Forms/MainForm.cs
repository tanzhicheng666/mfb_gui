using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using Mfb.Gui.Common;
using Mfb.Gui.Controls;
using Mfb.Gui.Pages;
using Mfb.Gui.Services;

namespace Mfb.Gui.Forms
{
    /// <summary>
    /// 主窗口外壳：顶部工具栏 + 左侧导航 + 页面容器 + 底部状态栏。
    /// </summary>
    public class MainForm : Form
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int WmDeviceChange = 0x0219;
        private const int DeviceChangeRefreshDelayMs = 400;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute,
            ref int attributeValue, int attributeSize);

        private readonly UartService _uart = new UartService();
        private readonly MfbClient _mfb;
        private readonly Timer _deviceChangeTimer = new Timer();
        private readonly List<NavButton> _navButtons = new List<NavButton>();
        private readonly Dictionary<NavIcon, NavButton> _navMap = new Dictionary<NavIcon, NavButton>();
        private readonly Dictionary<NavIcon, UserControl> _pages = new Dictionary<NavIcon, UserControl>();

        private OverviewPage _overviewPage;
        private UartPage _uartPage;
        private ComboBox _portCombo;
        private StatusPill _connectPill;
        private FlatButton _connectButton;
        private FlatButton _modeButton;
        private Panel _contentPanel;
        private Label _statusConnLabel;
        private Label _statusFwLabel;

        public MainForm()
        {
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "MFB Studio " + AppInfo.GuiVersionText + " — STM32F103 Multi-Function Board Utility";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize = new Size(1400, 800);
            MinimumSize = new Size(1220, 740);
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Background;
            Font = Theme.BaseFont;
            DoubleBuffered = true;

            _mfb = new MfbClient(_uart);
            _deviceChangeTimer.Interval = DeviceChangeRefreshDelayMs;
            _deviceChangeTimer.Tick += OnDeviceChangeTimerTick;
            InitPages();
            BuildLayout();
            AddPagesToContent();
            ShowPage(NavIcon.Overview);

            _uart.StatusChanged += OnUartStatusChanged;
            _uart.ErrorOccurred += OnUartErrorOccurred;
            _mfb.InfoChanged += OnMfbInfoChanged;

            RefreshPorts();
            UpdateConnectionUi(false, string.Empty);
            UpdateModeButton(null);
        }

        protected override void OnLoad(EventArgs e)
        {
            // 界面按 96 DPI 的像素尺寸编写，启动时按当前 DPI 整体缩放一次，
            // 避免系统对 DPI 不感知程序做位图拉伸导致发虚。
            AutoScaleDimensions = new SizeF(96F, 96F);
            base.OnLoad(e);
            PerformAutoScale();
            CenterOnScreen();
        }

        private void CenterOnScreen()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            if (Width > area.Width)
            {
                Width = area.Width;
            }
            if (Height > area.Height)
            {
                Height = area.Height;
            }
            Location = new Point(area.Left + (area.Width - Width) / 2,
                area.Top + (area.Height - Height) / 2);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmDeviceChange && _deviceChangeTimer != null)
            {
                /* USB 插拔会连续来多条 WM_DEVICECHANGE，等消息安静后再刷新 */
                _deviceChangeTimer.Stop();
                _deviceChangeTimer.Start();
            }
        }

        private void OnDeviceChangeTimerTick(object sender, EventArgs e)
        {
            _deviceChangeTimer.Stop();
            RefreshPorts();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int enabled = 1;
                DwmSetWindowAttribute(Handle, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
            }
            catch
            {
                /* 旧系统不支持深色标题栏时忽略，不影响功能 */
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _uart.Close();
            base.OnFormClosing(e);
        }

        private void InitPages()
        {
            _overviewPage = new OverviewPage();
            _uartPage = new UartPage(_uart, _mfb);

            _pages[NavIcon.Overview] = _overviewPage;
            _pages[NavIcon.Uart] = _uartPage;
            _pages[NavIcon.I2c] = new I2cPage(_mfb);
            _pages[NavIcon.Spi] = new SpiPage(_mfb);
            _pages[NavIcon.Daplink] = new PlaceholderPage(
                "DAPLink · SWD 调试",
                "简易 CMSIS-DAP · SWD: PA13 (SWDIO) / PA14 (SWCLK) / nRESET",
                "规划中",
                Theme.TextDim,
                "DAPLink 模式作为 CMSIS-DAP HID 设备枚举，除本页调试面板外，也可被 Keil MDK / OpenOCD 直接识别使用。",
                new string[]
                {
                    "目标连接、复位 / 暂停 / 运行控制",
                    "内存读写与 hexdump 查看",
                    "Flash 选择文件、擦除、烧录、校验",
                    "目标电压与 DP IDCODE 识别"
                });
            _pages[NavIcon.Bootloader] = new PlaceholderPage(
                "Bootloader 固件升级",
                "USB DFU / IAP 升级 · STM32F103C8T6 · 64 KB Flash",
                "规划中",
                Theme.TextDim,
                "分区布局为建议方案（Bootloader 16 KB / APP 46 KB / 参数区 2 KB），升级协议确定后再细化界面。",
                new string[]
                {
                    "读取当前固件版本、大小与 CRC32",
                    "选择固件文件并校验固件头",
                    "进入 Bootloader → 擦除 → 写入 → 校验",
                    "清除升级标志并跳转 APP"
                });
            _pages[NavIcon.Logs] = new PlaceholderPage(
                "运行日志",
                "全局操作日志 · 导出为 txt / csv",
                "规划中",
                Theme.TextDim,
                "后续把所有页面的操作记录汇总到这里，支持按关键字过滤和导出。",
                new string[]
                {
                    "记录设备连接、断开与异常",
                    "记录发包 / 收包摘要",
                    "按关键字过滤与导出"
                });
            _pages[NavIcon.Settings] = new PlaceholderPage(
                "设置",
                "界面主题、默认串口参数、日志路径、固件文件路径",
                "规划中",
                Theme.TextDim,
                "配置保存到 settings.json，启动时自动加载。",
                new string[]
                {
                    "默认串口参数（波特率 / 数据位 / 校验 / 停止位）",
                    "日志与固件文件默认目录",
                    "界面缩放与字体"
                });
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
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            Controls.Add(root);

            root.Controls.Add(CreateToolbar(), 0, 0);
            root.Controls.Add(CreateBody(), 0, 1);
            root.Controls.Add(CreateStatusBar(), 0, 2);
        }

        private Panel CreateToolbar()
        {
            Panel toolbar = new Panel();
            toolbar.Dock = DockStyle.Fill;
            toolbar.BackColor = Theme.Toolbar;
            toolbar.Margin = new Padding(0);

            FlowLayoutPanel left = new FlowLayoutPanel();
            left.Dock = DockStyle.Left;
            left.AutoSize = true;
            left.FlowDirection = FlowDirection.LeftToRight;
            left.WrapContents = false;
            left.BackColor = Theme.Toolbar;
            left.Padding = new Padding(14, 10, 0, 0);
            toolbar.Controls.Add(left);

            Label deviceLabel = CreateToolbarLabel("USB 设备", Theme.TextMuted, Theme.SmallFont);
            deviceLabel.Margin = new Padding(0, 8, 6, 0);
            left.Controls.Add(deviceLabel);

            _portCombo = new ComboBox();
            _portCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _portCombo.FlatStyle = FlatStyle.Flat;
            _portCombo.BackColor = Theme.Input;
            _portCombo.ForeColor = Theme.Text;
            _portCombo.Font = Theme.BaseFont;
            _portCombo.Width = 310;
            _portCombo.Margin = new Padding(0, 2, 6, 0);
            left.Controls.Add(_portCombo);

            FlatButton refreshButton = new FlatButton();
            refreshButton.Text = "刷新";
            refreshButton.Size = new Size(54, 30);
            refreshButton.Margin = new Padding(0, 1, 8, 0);
            refreshButton.Click += delegate
            {
                RefreshPorts();
            };
            left.Controls.Add(refreshButton);

            _connectPill = new StatusPill();
            _connectPill.SetPill("未连接", Theme.TextDim, Theme.TextMuted,
                Theme.PanelAlt, Theme.Border);
            _connectPill.Margin = new Padding(0, 4, 8, 0);
            left.Controls.Add(_connectPill);

            _connectButton = new FlatButton();
            _connectButton.Text = "连接";
            _connectButton.ButtonStyle = FlatButtonStyle.Primary;
            _connectButton.Size = new Size(64, 30);
            _connectButton.Margin = new Padding(0, 0, 0, 0);
            _connectButton.Click += delegate
            {
                OnConnectClicked();
            };
            left.Controls.Add(_connectButton);

            _modeButton = new FlatButton();
            _modeButton.Text = "模式: --";
            _modeButton.Size = new Size(118, 30);
            _modeButton.Margin = new Padding(8, 0, 0, 0);
            _modeButton.Enabled = false;
            _modeButton.Click += delegate
            {
                ShowModeMenu();
            };
            left.Controls.Add(_modeButton);

            return toolbar;
        }

        private static Label CreateToolbarLabel(string text, Color color, Font font)
        {
            Label label = new Label();
            label.Text = text;
            label.ForeColor = color;
            label.BackColor = Theme.Toolbar;
            label.Font = font;
            label.AutoSize = true;
            label.UseMnemonic = false;
            return label;
        }

        private TableLayoutPanel CreateBody()
        {
            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Background;
            body.Margin = new Padding(0);
            body.ColumnCount = 2;
            body.RowCount = 1;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196F));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            body.Controls.Add(CreateSidebar(), 0, 0);

            _contentPanel = new Panel();
            _contentPanel.Dock = DockStyle.Fill;
            _contentPanel.BackColor = Theme.Background;
            _contentPanel.Margin = new Padding(0);
            body.Controls.Add(_contentPanel, 1, 0);

            return body;
        }

        private TableLayoutPanel CreateSidebar()
        {
            TableLayoutPanel sidebar = new TableLayoutPanel();
            sidebar.Dock = DockStyle.Fill;
            sidebar.BackColor = Theme.Sidebar;
            sidebar.Margin = new Padding(0);
            sidebar.Padding = new Padding(10, 10, 10, 8);
            sidebar.ColumnCount = 1;
            sidebar.RowCount = 2;
            sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 112F));

            FlowLayoutPanel navFlow = new FlowLayoutPanel();
            navFlow.Dock = DockStyle.Fill;
            navFlow.BackColor = Theme.Sidebar;
            navFlow.FlowDirection = FlowDirection.TopDown;
            navFlow.WrapContents = false;
            navFlow.Margin = new Padding(0);
            sidebar.Controls.Add(navFlow, 0, 0);

            AddGroupLabel(navFlow, "工具");
            AddNavButton(navFlow, NavIcon.Overview, "概览", string.Empty);
            AddNavButton(navFlow, NavIcon.Uart, "USB-UART", string.Empty);
            AddNavButton(navFlow, NavIcon.I2c, "USB-I2C", string.Empty);
            AddNavButton(navFlow, NavIcon.Spi, "USB-SPI", string.Empty);
            AddNavButton(navFlow, NavIcon.Daplink, "DAPLink", "规划");
            AddNavButton(navFlow, NavIcon.Bootloader, "Bootloader", "规划");

            AddGroupLabel(navFlow, "系统");
            AddNavButton(navFlow, NavIcon.Logs, "运行日志", string.Empty);
            AddNavButton(navFlow, NavIcon.Settings, "设置", string.Empty);

            sidebar.Controls.Add(CreateSidebarDeviceCard(), 0, 1);
            return sidebar;
        }

        private static void AddGroupLabel(FlowLayoutPanel parent, string text)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.SmallFont;
            label.ForeColor = Color.FromArgb(0x55, 0x5B, 0x64);
            label.BackColor = Theme.Sidebar;
            label.AutoSize = false;
            label.Size = new Size(172, 24);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            label.Margin = new Padding(6, 6, 0, 4);
            parent.Controls.Add(label);
        }

        private void AddNavButton(FlowLayoutPanel parent, NavIcon icon, string text, string badge)
        {
            NavButton button = new NavButton();
            button.Icon = icon;
            button.Text = text;
            button.BadgeText = badge;
            button.Size = new Size(172, 36);
            button.Margin = new Padding(0, 0, 0, 2);
            button.Click += delegate
            {
                ShowPage(icon);
            };
            parent.Controls.Add(button);
            _navButtons.Add(button);
            _navMap[icon] = button;
        }

        private CardPanel CreateSidebarDeviceCard()
        {
            CardPanel card = new CardPanel();
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 8, 0, 0);
            card.FillColor = Theme.Panel;
            card.BorderColor = Theme.Border;
            card.BackColor = Theme.Sidebar;

            Label name = new Label();
            name.Text = "STM32F103C8T6";
            name.Font = Theme.BaseFontBold;
            name.ForeColor = Theme.TextBright;
            name.BackColor = Theme.Panel;
            name.AutoSize = true;
            name.UseMnemonic = false;
            name.Location = new Point(12, 12);
            card.Controls.Add(name);

            Label sub = new Label();
            sub.Text = "多功能板 · USB 全速设备";
            sub.Font = Theme.SmallFont;
            sub.ForeColor = Theme.TextMuted;
            sub.BackColor = Theme.Panel;
            sub.AutoSize = true;
            sub.UseMnemonic = false;
            sub.Location = new Point(12, 34);
            card.Controls.Add(sub);

            Label ledRun = new Label();
            ledRun.Text = "LED_RUN    PC14";
            ledRun.Font = Theme.MonoSmallFont;
            ledRun.ForeColor = Theme.TextDim;
            ledRun.BackColor = Theme.Panel;
            ledRun.AutoSize = true;
            ledRun.UseMnemonic = false;
            ledRun.Location = new Point(12, 58);
            card.Controls.Add(ledRun);

            Label ledDebug = new Label();
            ledDebug.Text = "LED_DEBUG  PC13";
            ledDebug.Font = Theme.MonoSmallFont;
            ledDebug.ForeColor = Theme.TextDim;
            ledDebug.BackColor = Theme.Panel;
            ledDebug.AutoSize = true;
            ledDebug.UseMnemonic = false;
            ledDebug.Location = new Point(12, 78);
            card.Controls.Add(ledDebug);

            return card;
        }

        private Panel CreateStatusBar()
        {
            Panel statusBar = new Panel();
            statusBar.Dock = DockStyle.Fill;
            statusBar.BackColor = Theme.StatusBar;
            statusBar.Margin = new Padding(0);
            statusBar.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Border))
                {
                    e.Graphics.DrawLine(pen, 0, 0, statusBar.Width, 0);
                }
            };

            FlowLayoutPanel left = new FlowLayoutPanel();
            left.Dock = DockStyle.Left;
            left.AutoSize = true;
            left.FlowDirection = FlowDirection.LeftToRight;
            left.WrapContents = false;
            left.BackColor = Theme.StatusBar;
            left.Padding = new Padding(14, 6, 0, 0);
            statusBar.Controls.Add(left);

            _statusConnLabel = new Label();
            _statusConnLabel.Text = "● 未连接";
            _statusConnLabel.Font = Theme.SmallFont;
            _statusConnLabel.ForeColor = Theme.TextMuted;
            _statusConnLabel.BackColor = Theme.StatusBar;
            _statusConnLabel.AutoSize = true;
            _statusConnLabel.UseMnemonic = false;
            _statusConnLabel.Margin = new Padding(0, 0, 14, 0);
            left.Controls.Add(_statusConnLabel);

            left.Controls.Add(CreateStatusLabel("USB FS · 12 Mbps", Theme.TextDim));
            _statusFwLabel = CreateStatusLabel("固件: --", Theme.TextMuted);
            left.Controls.Add(_statusFwLabel);

            FlowLayoutPanel right = new FlowLayoutPanel();
            right.Dock = DockStyle.Right;
            right.AutoSize = true;
            right.FlowDirection = FlowDirection.LeftToRight;
            right.WrapContents = false;
            right.BackColor = Theme.StatusBar;
            right.Padding = new Padding(0, 6, 14, 0);
            statusBar.Controls.Add(right);

            right.Controls.Add(CreateStatusLabel("MFB Studio " + AppInfo.GuiVersionText, Theme.TextMuted));

            return statusBar;
        }

        private static Label CreateStatusLabel(string text, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = Theme.SmallFont;
            label.ForeColor = color;
            label.BackColor = Theme.StatusBar;
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.Margin = new Padding(0, 0, 14, 0);
            return label;
        }

        private void AddPagesToContent()
        {
            foreach (UserControl page in _pages.Values)
            {
                page.Dock = DockStyle.Fill;
                page.Visible = false;
                _contentPanel.Controls.Add(page);
            }
        }

        private void ShowPage(NavIcon icon)
        {
            UserControl target;
            if (!_pages.TryGetValue(icon, out target))
            {
                return;
            }

            foreach (UserControl page in _pages.Values)
            {
                page.Visible = (page == target);
            }
            target.BringToFront();

            NavButton activeButton;
            if (_navMap.TryGetValue(icon, out activeButton))
            {
                foreach (NavButton button in _navButtons)
                {
                    button.Active = (button == activeButton);
                }
            }
        }

        private void RefreshPorts()
        {
            PortInfo previous = _portCombo.SelectedItem as PortInfo;
            string previousPort = previous != null ? previous.PortName : string.Empty;
            PortInfo[] ports = _uart.GetPorts();

            if (!_uart.IsOpen)
            {
                /* 清除上一次连接失败留下的错误胶囊/状态栏 */
                UpdateConnectionUi(false, string.Empty);
            }

            /* 当前连接的串口已经不在场：设备被拔出，强制断开并同步所有页面 */
            if (_uart.IsOpen && !ContainsPort(ports, _uart.PortName))
            {
                string lostPort = _uart.PortName;
                _uartPage.ClosePort();
                SetErrorPill("设备已拔出");
                _statusConnLabel.Text = string.Format("● {0} 设备已拔出，连接已断开", lostPort);
                _statusConnLabel.ForeColor = Theme.Red;
                _uartPage.ShowWarning(string.Format("设备 {0} 已拔出，连接已断开", lostPort));
            }

            _portCombo.Items.Clear();
            foreach (PortInfo port in ports)
            {
                _portCombo.Items.Add(port);
            }
            if (ports.Length == 0)
            {
                return;
            }

            int selectedIndex = -1;
            if (!string.IsNullOrEmpty(previousPort))
            {
                for (int index = 0; index < ports.Length; index++)
                {
                    if (string.Equals(ports[index].PortName, previousPort,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                        break;
                    }
                }
            }
            if (selectedIndex < 0)
            {
                for (int index = 0; index < ports.Length; index++)
                {
                    if (ports[index].IsMfbBoard)
                    {
                        selectedIndex = index;
                        break;
                    }
                }
            }
            if (selectedIndex < 0)
            {
                selectedIndex = 0;
            }
            _portCombo.SelectedIndex = selectedIndex;
        }

        private static bool ContainsPort(PortInfo[] ports, string portName)
        {
            if (ports == null || string.IsNullOrEmpty(portName))
            {
                return false;
            }
            foreach (PortInfo port in ports)
            {
                if (string.Equals(port.PortName, portName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void OnConnectClicked()
        {
            if (_uart.IsOpen)
            {
                _uartPage.ClosePort();
                return;
            }

            PortInfo portInfo = _portCombo.SelectedItem as PortInfo;
            if (portInfo == null || string.IsNullOrEmpty(portInfo.PortName))
            {
                UpdateConnectionUi(false, string.Empty);
                _connectPill.SetPill("未检测到设备", Theme.Yellow, Theme.Yellow,
                    UiUtils.Blend(Theme.Toolbar, Theme.Yellow, 0.10F),
                    UiUtils.Blend(Theme.Toolbar, Theme.Yellow, 0.38F));
                _statusConnLabel.Text = "● 未检测到 USB 设备";
                _statusConnLabel.ForeColor = Theme.Yellow;
                MessageBox.Show(this,
                    "未检测到可用的 USB 设备。\r\n请确认板子已插好，然后点击「刷新」重试。",
                    "MFB Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string errorTitle;
            string errorDetail;
            if (!_uartPage.OpenPort(portInfo.PortName, out errorTitle, out errorDetail))
            {
                UpdateConnectionUi(false, string.Empty);
                ShowConnectionError(portInfo.PortName, errorTitle, errorDetail);
                return;
            }

            if (portInfo.IsMfbBoard && !portInfo.IsMfbUartMode)
            {
                _uartPage.ShowWarning(string.Format(
                    "设备枚举为「{0}」，不是 UART 透传模式，数据不会送到 USART1。",
                    portInfo.FirmwareModeText));
                _uartPage.ShowWarning(
                    "请将固件 usbd_conf.h 的 USB_APP_MODE 改为 USB_APP_MODE_UART 后重新编译烧录。");
            }
        }

        private void SetErrorPill(string text)
        {
            _connectPill.SetPill(text, Theme.Red, Theme.Red,
                UiUtils.Blend(Theme.Toolbar, Theme.Red, 0.12F),
                UiUtils.Blend(Theme.Toolbar, Theme.Red, 0.40F));
        }

        private void ShowConnectionError(string portName, string errorTitle, string errorDetail)
        {
            SetErrorPill(errorTitle);
            _statusConnLabel.Text = string.Format("● {0} {1}", portName, errorTitle);
            _statusConnLabel.ForeColor = Theme.Red;
            MessageBox.Show(this, errorDetail, "MFB Studio — " + errorTitle,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void OnUartStatusChanged(string status)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnUartStatusChanged), status);
                return;
            }
            UpdateConnectionUi(_uart.IsOpen, _uart.PortName);
        }

        private void OnUartErrorOccurred(string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(OnUartErrorOccurred), message);
                return;
            }
            UpdateConnectionUi(false, string.Empty);
            _statusConnLabel.Text = "● 串口断开，详见接收区日志";
            _statusConnLabel.ForeColor = Theme.Red;
        }

        private void OnMfbInfoChanged(MfbInfo info)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<MfbInfo>(OnMfbInfoChanged), info);
                return;
            }
            UpdateModeButton(info);
            UpdateFirmwareVersion(info);
        }

        private void UpdateFirmwareVersion(MfbInfo info)
        {
            if (_statusFwLabel == null)
            {
                return;
            }
            if (info == null || !_mfb.IsProtocolAvailable)
            {
                _statusFwLabel.Text = "固件: --";
                _statusFwLabel.ForeColor = Theme.TextMuted;
                return;
            }
            _statusFwLabel.Text = "固件: " + AppInfo.FirmwareVersionText(info);
            _statusFwLabel.ForeColor = Theme.TextDim;
        }

        private void UpdateModeButton(MfbInfo info)
        {
            if (_modeButton == null)
            {
                return;
            }
            if (info == null || !_mfb.IsProtocolAvailable)
            {
                _modeButton.Text = "模式: --";
                _modeButton.Enabled = false;
                return;
            }
            _modeButton.Text = "模式: " + MfbProtocol.ModeName(info.ActiveMode);
            _modeButton.Enabled = true;
        }

        private void ShowModeMenu()
        {
            MfbInfo info = _mfb.Info;
            if (info == null)
            {
                return;
            }
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.BackColor = Theme.Panel;
            menu.ForeColor = Theme.Text;
            menu.ShowImageMargin = false;

            AddModeMenuItem(menu, MfbProtocol.ModeUart);
            AddModeMenuItem(menu, MfbProtocol.ModeI2c);
            AddModeMenuItem(menu, MfbProtocol.ModeSpi);

            menu.Show(_modeButton, new Point(0, _modeButton.Height));
        }

        private void AddModeMenuItem(ContextMenuStrip menu, byte mode)
        {
            MfbInfo info = _mfb.Info;
            bool isCurrent = info != null && info.ActiveMode == mode;
            ToolStripMenuItem item = new ToolStripMenuItem(
                isCurrent ? "● " + MfbProtocol.ModeName(mode) + "（当前）"
                          : "    切换到 " + MfbProtocol.ModeName(mode));
            item.ForeColor = isCurrent ? Theme.TextDim : Theme.Text;
            item.BackColor = Theme.Panel;
            item.Click += delegate
            {
                ApplyDeviceMode(mode);
            };
            menu.Items.Add(item);
        }

        private void ApplyDeviceMode(byte mode)
        {
            MfbInfo info = _mfb.Info;
            if (info == null)
            {
                return;
            }
            if (info.ActiveMode == mode)
            {
                return;
            }
            byte status = _mfb.ModeSet(mode);
            if (status != MfbProtocol.StatusOk)
            {
                _mfb.Probe();
                MessageBox.Show(this,
                    "切换工作模式失败: " + MfbProtocol.StatusText(status),
                    "MFB Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UpdateModeButton(_mfb.Info);
        }

        private void UpdateConnectionUi(bool connected, string portName)
        {
            if (connected)
            {
                _connectPill.SetPill("已连接", Theme.Green, Theme.Green,
                    UiUtils.Blend(Theme.Toolbar, Theme.Green, 0.12F),
                    UiUtils.Blend(Theme.Toolbar, Theme.Green, 0.40F));
                _connectButton.Text = "断开";
                _connectButton.ButtonStyle = FlatButtonStyle.Default;
                _statusConnLabel.Text = string.Format("● 已连接 · {0}", portName);
                _statusConnLabel.ForeColor = Theme.Green;
            }
            else
            {
                _connectPill.SetPill("未连接", Theme.TextDim, Theme.TextMuted,
                    Theme.PanelAlt, Theme.Border);
                _connectButton.Text = "连接";
                _connectButton.ButtonStyle = FlatButtonStyle.Primary;
                _statusConnLabel.Text = "● 未连接";
                _statusConnLabel.ForeColor = Theme.TextMuted;
            }
            _overviewPage.SetConnectionState(connected, portName);
        }
    }
}
