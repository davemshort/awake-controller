using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Awake Controller")]
[assembly: AssemblyDescription("Keyboard shortcuts and power automation for Microsoft PowerToys Awake")]
[assembly: AssemblyProduct("Awake Controller")]
[assembly: AssemblyVersion("0.2.0.0")]
[assembly: AssemblyFileVersion("0.2.0.0")]

namespace AwakeController
{
    internal static class Program
    {
        private const string MutexName = "Local\\AwakeController-7F9654A3-DC42-42B7-9500-5E2F8B78CD52";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--smoke-test")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (SettingsForm form = new SettingsForm(new ControllerSettings()))
                {
                    form.Shown += delegate { form.BeginInvoke(new Action(form.Close)); };
                    Application.Run(form);
                }
                return;
            }

            if (args.Length > 0 && string.Equals(args[0], "--preview-settings", StringComparison.OrdinalIgnoreCase))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (SettingsForm form = new SettingsForm(ControllerSettings.Load())) form.ShowDialog();
                return;
            }

            if (args.Length > 1 && string.Equals(args[0], "--apply", StringComparison.OrdinalIgnoreCase))
            {
                string output = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "AwakeController-apply.txt");
                try
                {
                    AwakeAction action;
                    if (!Enum.TryParse(args[1], true, out action)) throw new ArgumentException("Unknown action: " + args[1]);
                    AwakeState state = new PowerToysAwake().Apply(action);
                    File.WriteAllText(output, "Mode=" + state.Mode + "\r\nKeepDisplayOn=" + state.KeepDisplayOn);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(output, "FAILED\r\n" + ex);
                    Environment.ExitCode = 1;
                }
                return;
            }

            if (args.Length > 0 && string.Equals(args[0], "--diagnose", StringComparison.OrdinalIgnoreCase))
            {
                string output = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "AwakeController-diagnostic.txt");
                try
                {
                    PowerToysAwake powerToys = new PowerToysAwake();
                    AwakeState state = powerToys.GetState();
                    powerToys.TestState(state);
                    File.WriteAllText(output, "PowerToys detected\r\nMode=" + state.Mode + "\r\nKeepDisplayOn=" + state.KeepDisplayOn + "\r\nConfiguration input accepted");
                }
                catch (Exception ex)
                {
                    File.WriteAllText(output, "FAILED\r\n" + ex);
                    Environment.ExitCode = 1;
                }
                return;
            }

            bool created;
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    MessageBox.Show("Awake Controller is already running in the notification area.", "Awake Controller", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new ControllerContext());
            }
        }
    }

    internal enum AwakeAction
    {
        Off = 0,
        Awake = 1,
        ScreenOn = 2
    }

    internal sealed class ControllerSettings
    {
        public bool AutomationEnabled = true;
        public bool StartWithWindows = true;
        public bool ShowNotifications = true;
        public AwakeAction AcAction = AwakeAction.ScreenOn;
        public AwakeAction BatteryAction = AwakeAction.Off;

        public static string SettingsDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AwakeController"); }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.json"); }
        }

        public static ControllerSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    ControllerSettings value = new JavaScriptSerializer().Deserialize<ControllerSettings>(File.ReadAllText(SettingsPath));
                    if (value != null) return value;
                }
            }
            catch { }
            return new ControllerSettings();
        }

        public void Save()
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath, new JavaScriptSerializer().Serialize(this));
        }
    }

    internal sealed class AwakeState
    {
        public int Mode;
        public bool KeepDisplayOn;
    }

    internal sealed class PowerToysAwake
    {
        private readonly string executablePath;

        public PowerToysAwake()
        {
            executablePath = FindExecutable();
        }

        public AwakeState GetState()
        {
            string output = Run("get --resource settings --module Awake");
            Dictionary<string, object> root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(output);
            Dictionary<string, object> settings = AsDictionary(root["settings"]);
            Dictionary<string, object> properties = AsDictionary(settings["properties"]);
            return new AwakeState
            {
                Mode = Convert.ToInt32(properties["mode"]),
                KeepDisplayOn = Convert.ToBoolean(properties["keepDisplayOn"])
            };
        }

        public AwakeState Apply(AwakeAction action)
        {
            int mode = action == AwakeAction.Off ? 0 : 1;
            bool display = action == AwakeAction.ScreenOn;
            if (action == AwakeAction.Awake) display = false;

            string json = CreateInput(mode, display);
            Run("set --resource settings --module Awake --input \"" + json.Replace("\"", "\\\"") + "\"");
            return GetState();
        }

        public void TestState(AwakeState state)
        {
            string json = CreateInput(state.Mode, state.KeepDisplayOn);
            Run("test --resource settings --module Awake --input \"" + json.Replace("\"", "\\\"") + "\"");
        }

        public AwakeState ToggleAwake()
        {
            AwakeState state = GetState();
            return Apply(state.Mode == 0 ? (state.KeepDisplayOn ? AwakeAction.ScreenOn : AwakeAction.Awake) : AwakeAction.Off);
        }

        public AwakeState ToggleDisplay()
        {
            AwakeState state = GetState();
            return Apply(state.Mode == 0 || !state.KeepDisplayOn ? AwakeAction.ScreenOn : AwakeAction.Awake);
        }

        private string Run(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(executablePath, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using (Process process = Process.Start(info))
            {
                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(15000))
                {
                    try { process.Kill(); } catch { }
                    throw new InvalidOperationException("PowerToys did not respond within 15 seconds.");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? "PowerToys returned error " + process.ExitCode : stderr.Trim());
                return stdout.Trim();
            }
        }

        private static string CreateInput(int mode, bool display)
        {
            Dictionary<string, object> properties = new Dictionary<string, object>();
            properties["mode"] = mode;
            properties["keepDisplayOn"] = display;
            Dictionary<string, object> settings = new Dictionary<string, object>();
            settings["properties"] = properties;
            settings["name"] = "Awake";
            settings["version"] = "1.0";
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["settings"] = settings;
            return new JavaScriptSerializer().Serialize(root);
        }

        private static Dictionary<string, object> AsDictionary(object value)
        {
            Dictionary<string, object> result = value as Dictionary<string, object>;
            if (result == null) throw new InvalidOperationException("PowerToys returned an unexpected settings format.");
            return result;
        }

        private static string FindExecutable()
        {
            string configured = Environment.GetEnvironmentVariable("AWAKE_CONTROLLER_DSC");
            if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;

            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerToys", "PowerToys.DSC.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "PowerToys", "PowerToys.DSC.exe")
            };
            foreach (string candidate in candidates)
                if (File.Exists(candidate)) return candidate;
            throw new FileNotFoundException("PowerToys.DSC.exe was not found. Install or update Microsoft PowerToys.");
        }
    }

    internal sealed class ControllerContext : ApplicationContext
    {
        private const int HotkeyToggleAwake = 1001;
        private const int HotkeyToggleScreen = 1002;
        private const int HotkeyOff = 1003;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModShift = 0x0004;

        private readonly NotifyIcon tray;
        private readonly HotkeyWindow hotkeyWindow;
        private readonly Control dispatcher;
        private readonly PowerToysAwake powerToys;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem automationItem;
        private readonly ToolStripMenuItem startupItem;
        private readonly ToolStripMenuItem offItem;
        private readonly ToolStripMenuItem awakeItem;
        private readonly ToolStripMenuItem screenItem;
        private ControllerSettings settings;
        private bool busy;
        private PowerLineStatus lastPowerStatus;

        public ControllerContext()
        {
            settings = ControllerSettings.Load();
            powerToys = new PowerToysAwake();
            dispatcher = new Control();
            dispatcher.CreateControl();
            hotkeyWindow = new HotkeyWindow();
            hotkeyWindow.HotkeyPressed += HotkeyPressed;

            statusItem = new ToolStripMenuItem("Reading PowerToys state...");
            statusItem.Enabled = false;
            offItem = new ToolStripMenuItem("Off", null, delegate { RunAction(delegate { return powerToys.Apply(AwakeAction.Off); }, "Awake turned off"); });
            awakeItem = new ToolStripMenuItem("Keep computer awake", null, delegate { RunAction(delegate { return powerToys.Apply(AwakeAction.Awake); }, "Computer will remain awake"); });
            screenItem = new ToolStripMenuItem("Keep computer + screen awake", null, delegate { RunAction(delegate { return powerToys.Apply(AwakeAction.ScreenOn); }, "Screen will remain on"); });
            automationItem = new ToolStripMenuItem("AC/battery automation");
            automationItem.Checked = settings.AutomationEnabled;
            automationItem.CheckOnClick = true;
            automationItem.CheckedChanged += delegate { settings.AutomationEnabled = automationItem.Checked; SaveSettings(); };
            startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.Checked = settings.StartWithWindows;
            startupItem.CheckOnClick = true;
            startupItem.CheckedChanged += delegate { settings.StartWithWindows = startupItem.Checked; SaveSettings(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(offItem);
            menu.Items.Add(awakeItem);
            menu.Items.Add(screenItem);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem toggleAwakeItem = new ToolStripMenuItem("Toggle Awake", null, delegate { RunAction(delegate { return powerToys.ToggleAwake(); }, "Awake toggled"); });
            toggleAwakeItem.ShortcutKeyDisplayString = "Ctrl+Alt+A";
            ToolStripMenuItem toggleScreenItem = new ToolStripMenuItem("Toggle Keep Screen On", null, delegate { RunAction(delegate { return powerToys.ToggleDisplay(); }, "Screen setting toggled"); });
            toggleScreenItem.ShortcutKeyDisplayString = "Ctrl+Alt+S";
            ToolStripMenuItem turnOffItem = new ToolStripMenuItem("Turn Off", null, delegate { RunAction(delegate { return powerToys.Apply(AwakeAction.Off); }, "Awake turned off"); });
            turnOffItem.ShortcutKeyDisplayString = "Ctrl+Alt+O";
            menu.Items.Add(toggleAwakeItem);
            menu.Items.Add(toggleScreenItem);
            menu.Items.Add(turnOffItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(automationItem);
            menu.Items.Add(startupItem);
            menu.Items.Add("Settings...", null, delegate { ShowSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitThread(); });

            tray = new NotifyIcon();
            tray.Text = "Awake Controller";
            tray.Icon = IconFactory.Off;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;
            tray.DoubleClick += delegate { RunAction(delegate { return powerToys.ToggleAwake(); }, "Awake toggled"); };

            RegisterHotkeys();
            ApplyStartupSetting();
            lastPowerStatus = SystemInformation.PowerStatus.PowerLineStatus;
            SystemEvents.PowerModeChanged += PowerModeChanged;
            if (settings.AutomationEnabled)
            {
                AwakeAction initialAction = lastPowerStatus == PowerLineStatus.Online ? settings.AcAction : settings.BatteryAction;
                RunAction(delegate { return powerToys.Apply(initialAction); }, "Power automation applied");
            }
            else
            {
                RefreshState();
            }
        }

        private void RegisterHotkeys()
        {
            hotkeyWindow.UnregisterAll();
            List<string> failures = new List<string>();
            if (!hotkeyWindow.Register(HotkeyToggleAwake, ModControl | ModAlt, Keys.A)) failures.Add("Ctrl+Alt+A");
            if (!hotkeyWindow.Register(HotkeyToggleScreen, ModControl | ModAlt, Keys.S)) failures.Add("Ctrl+Alt+S");
            if (!hotkeyWindow.Register(HotkeyOff, ModControl | ModAlt, Keys.O)) failures.Add("Ctrl+Alt+O");
            if (failures.Count > 0)
                ShowMessage("Hotkey unavailable", "Windows could not register: " + string.Join(", ", failures.ToArray()), ToolTipIcon.Warning);
        }

        private void HotkeyPressed(int id)
        {
            if (id == HotkeyToggleAwake) RunAction(delegate { return powerToys.ToggleAwake(); }, "Awake toggled");
            else if (id == HotkeyToggleScreen) RunAction(delegate { return powerToys.ToggleDisplay(); }, "Screen setting toggled");
            else if (id == HotkeyOff) RunAction(delegate { return powerToys.Apply(AwakeAction.Off); }, "Awake turned off");
        }

        private void PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.StatusChange || !settings.AutomationEnabled) return;
            PowerLineStatus current = SystemInformation.PowerStatus.PowerLineStatus;
            if (current == lastPowerStatus) return;
            lastPowerStatus = current;
            AwakeAction action = current == PowerLineStatus.Online ? settings.AcAction : settings.BatteryAction;
            Post(delegate { RunAction(delegate { return powerToys.Apply(action); }, current == PowerLineStatus.Online ? "AC power connected" : "Running on battery"); });
        }

        private void RunAction(Func<AwakeState> operation, string heading)
        {
            if (busy) return;
            busy = true;
            statusItem.Text = "Applying change...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    AwakeState result = operation();
                    Post(delegate
                    {
                        busy = false;
                        UpdateState(result);
                        ShowMessage(heading, Describe(result), ToolTipIcon.Info);
                    });
                }
                catch (Exception ex)
                {
                    Post(delegate
                    {
                        busy = false;
                        statusItem.Text = "PowerToys control unavailable";
                        ShowMessage("Awake Controller", ex.Message, ToolTipIcon.Error);
                    });
                }
            });
        }

        private void RefreshState()
        {
            if (busy) return;
            busy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    AwakeState result = powerToys.GetState();
                    Post(delegate { busy = false; UpdateState(result); });
                }
                catch (Exception ex)
                {
                    Post(delegate { busy = false; statusItem.Text = "PowerToys control unavailable"; ShowMessage("Awake Controller", ex.Message, ToolTipIcon.Error); });
                }
            });
        }

        private void UpdateState(AwakeState state)
        {
            string description = Describe(state);
            statusItem.Text = "Status: " + description;
            offItem.Checked = state.Mode == 0;
            awakeItem.Checked = state.Mode != 0 && !state.KeepDisplayOn;
            screenItem.Checked = state.Mode != 0 && state.KeepDisplayOn;
            tray.Text = "Awake Controller — " + description;
            tray.Icon = state.Mode == 0 ? IconFactory.Off : (state.KeepDisplayOn ? IconFactory.ScreenOn : IconFactory.Awake);
        }

        private static string Describe(AwakeState state)
        {
            if (state.Mode == 0) return "Off";
            return state.KeepDisplayOn ? "Awake + screen on" : "Awake; screen may turn off";
        }

        private void ShowSettings()
        {
            using (SettingsForm form = new SettingsForm(settings))
            {
                if (form.ShowDialog() == DialogResult.OK)
                {
                    settings = form.Result;
                    automationItem.Checked = settings.AutomationEnabled;
                    startupItem.Checked = settings.StartWithWindows;
                    SaveSettings();
                }
            }
        }

        private void SaveSettings()
        {
            settings.Save();
            ApplyStartupSetting();
        }

        private void ApplyStartupSetting()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (key == null) return;
                    if (settings.StartWithWindows)
                        key.SetValue("AwakeController", "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                    else
                        key.DeleteValue("AwakeController", false);
                }
            }
            catch (Exception ex)
            {
                ShowMessage("Startup setting", "Could not update startup: " + ex.Message, ToolTipIcon.Warning);
            }
        }

        private void ShowMessage(string title, string message, ToolTipIcon icon)
        {
            if (tray != null && settings.ShowNotifications)
                tray.ShowBalloonTip(2500, title, message, icon);
        }

        private void Post(Action action)
        {
            if (!dispatcher.IsDisposed && dispatcher.IsHandleCreated)
                dispatcher.BeginInvoke(action);
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.PowerModeChanged -= PowerModeChanged;
            hotkeyWindow.Dispose();
            dispatcher.Dispose();
            tray.Visible = false;
            tray.Dispose();
            base.ExitThreadCore();
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly CheckBox automation;
        private readonly CheckBox startup;
        private readonly CheckBox notifications;
        private readonly ComboBox acAction;
        private readonly ComboBox batteryAction;
        public ControllerSettings Result { get; private set; }

        public SettingsForm(ControllerSettings current)
        {
            Text = "Awake Controller Settings";
            Icon = IconFactory.ScreenOn;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(246, 248, 251);
            ClientSize = new Size(520, 445);
            Font = new Font("Segoe UI", 9F);

            Panel header = new Panel { BackColor = Color.FromArgb(7, 31, 68), Location = new Point(0, 0), Size = new Size(520, 96) };
            PictureBox mark = new PictureBox { Image = IconFactory.ScreenOn.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(20, 16), Size = new Size(64, 64) };
            Label title = new Label { Text = "Awake Controller", ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 18F), AutoSize = true, Location = new Point(96, 18) };
            Label subtitle = new Label { Text = "Fast controls for Microsoft PowerToys Awake", ForeColor = Color.FromArgb(178, 218, 245), AutoSize = true, Location = new Point(99, 58) };
            header.Controls.AddRange(new Control[] { mark, title, subtitle });

            GroupBox powerGroup = new GroupBox { Text = "Power automation", BackColor = Color.White, Location = new Point(18, 112), Size = new Size(484, 142) };
            automation = new CheckBox { Text = "Automatically respond to AC and battery changes", AutoSize = true, Location = new Point(18, 27), Checked = current.AutomationEnabled };
            Label acLabel = new Label { Text = "When plugged in", AutoSize = true, Location = new Point(18, 65) };
            acAction = CreateActionCombo(new Point(180, 59), current.AcAction);
            Label batteryLabel = new Label { Text = "When on battery", AutoSize = true, Location = new Point(18, 103) };
            batteryAction = CreateActionCombo(new Point(180, 97), current.BatteryAction);
            powerGroup.Controls.AddRange(new Control[] { automation, acLabel, acAction, batteryLabel, batteryAction });

            GroupBox behaviorGroup = new GroupBox { Text = "App behavior", BackColor = Color.White, Location = new Point(18, 266), Size = new Size(234, 112) };
            startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Location = new Point(17, 29), Checked = current.StartWithWindows };
            notifications = new CheckBox { Text = "Show status notifications", AutoSize = true, Location = new Point(17, 61), Checked = current.ShowNotifications };
            behaviorGroup.Controls.AddRange(new Control[] { startup, notifications });

            GroupBox hotkeyGroup = new GroupBox { Text = "Global shortcuts", BackColor = Color.White, Location = new Point(268, 266), Size = new Size(234, 112) };
            Label hotkeys = new Label { Text = "Ctrl+Alt+A   Toggle Awake\r\nCtrl+Alt+S   Toggle screen\r\nCtrl+Alt+O   Turn off", AutoSize = true, Location = new Point(17, 26), Font = new Font("Segoe UI", 9F) };
            hotkeyGroup.Controls.Add(hotkeys);

            Label version = new Label { Text = "Version 0.2  •  PowerToys integration", ForeColor = Color.DimGray, AutoSize = false, AutoEllipsis = true, Location = new Point(20, 384), Size = new Size(300, 20) };
            Button save = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(342, 407), Width = 75, Height = 28 };
            Button cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(427, 407), Width = 75, Height = 28 };
            save.Click += delegate
            {
                Result = new ControllerSettings
                {
                    AutomationEnabled = automation.Checked,
                    StartWithWindows = startup.Checked,
                    ShowNotifications = notifications.Checked,
                    AcAction = (AwakeAction)acAction.SelectedIndex,
                    BatteryAction = (AwakeAction)batteryAction.SelectedIndex
                };
            };

            Controls.AddRange(new Control[] { header, powerGroup, behaviorGroup, hotkeyGroup, version, save, cancel });
            AcceptButton = save;
            CancelButton = cancel;
        }

        private static ComboBox CreateActionCombo(Point location, AwakeAction selected)
        {
            ComboBox combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = location, Width = 280 };
            combo.Items.AddRange(new object[] { "Off", "Keep computer awake", "Keep computer and screen awake" });
            combo.SelectedIndex = (int)selected;
            return combo;
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const int WmHotkey = 0x0312;
        private readonly List<int> registered = new List<int>();
        public event Action<int> HotkeyPressed;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public bool Register(int id, uint modifiers, Keys key)
        {
            bool result = RegisterHotKey(Handle, id, modifiers, (uint)key);
            if (result) registered.Add(id);
            return result;
        }

        public void UnregisterAll()
        {
            foreach (int id in registered) UnregisterHotKey(Handle, id);
            registered.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey && HotkeyPressed != null) HotkeyPressed(m.WParam.ToInt32());
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            UnregisterAll();
            DestroyHandle();
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }

    internal static class IconFactory
    {
        public static readonly Icon Off = Create(Color.FromArgb(125, 135, 148));
        public static readonly Icon Awake = Create(Color.FromArgb(0, 174, 239));
        public static readonly Icon ScreenOn = Create(Color.FromArgb(42, 214, 111));

        public static Icon Create(Color color)
        {
            Bitmap bitmap = new Bitmap(32, 32);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Brush badge = new SolidBrush(color))
            using (Pen border = new Pen(Color.White, 2F))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(Color.Transparent);
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AwakeController.Icon"))
                using (Image image = Image.FromStream(stream))
                    graphics.DrawImage(image, 1, 1, 30, 30);
                graphics.FillEllipse(badge, 20, 20, 11, 11);
                graphics.DrawEllipse(border, 20, 20, 11, 11);
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }
    }
}
