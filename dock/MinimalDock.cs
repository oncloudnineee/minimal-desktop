// Minimal Dock: a quiet row of monochrome app icons pinned to the desktop.
// Matches the "Minimal Clock" wallpaper. Build with build.ps1 (C# compiler that ships with Windows).
//
// Apps:   %APPDATA%\MinimalDock\apps.txt   one per line:  Label | glyph hex (Segoe Fluent Icons) | AppID
//         (AppIDs come from PowerShell: Get-StartApps)
// Idle cost: nothing runs until you hover or click (plus a tiny 2 s "am I still visible?" check).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: System.Reflection.AssemblyTitle("Minimal Dock")]
[assembly: System.Reflection.AssemblyProduct("Minimal Dock")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace MinimalDock
{
    class DockItem
    {
        public string Label, AppId;
        public int Glyph;
    }

    static class Program
    {
        public static string DataDir;
        public static bool Quitting;

        [STAThread]
        static int Main(string[] args)
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MinimalDock");
            string snapshot = null;
            int hover = -1;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--data") DataDir = args[i + 1];
                if (args[i] == "--snapshot") snapshot = args[i + 1];
                if (args[i] == "--hover") int.TryParse(args[i + 1], out hover);
            }
            Directory.CreateDirectory(DataDir);

            if (snapshot != null)
            {
                new DockWindow().SaveSnapshot(snapshot, hover);
                return 0;
            }

            bool created;
            var mutex = new System.Threading.Mutex(true, "MinimalDock.SingleInstance", out created);
            if (!created) return 0;
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Startup += delegate { OpenWindow(); };
            app.SessionEnding += delegate { Quitting = true; };
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }

        public static void OpenWindow()
        {
            var w = new DockWindow();
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop != IntPtr.Zero) new WindowInteropHelper(w).Owner = desktop;   // lives on the desktop, survives Win+D
            w.Closed += delegate
            {
                if (Quitting) { Application.Current.Shutdown(); return; }
                Log("window destroyed (Explorer restart?), reopening");
                var t = new DispatcherTimer();
                t.Interval = TimeSpan.FromSeconds(3);
                t.Tick += delegate { t.Stop(); OpenWindow(); };
                t.Start();
            };
            w.Show();
        }

        public static void Log(string msg)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + msg + "\r\n";
            try
            {
                string p = Path.Combine(DataDir, "debug.log");
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 100000) fi.Delete();
                File.AppendAllText(p, line);
            }
            catch (Exception ex)
            {
                // the data folder wasn't usable (seen once right at sign-in): leave a trail in %TEMP%
                try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "MinimalDock-debug.log"), line.TrimEnd() + "   [main log failed: " + ex.Message + "]\r\n"); }
                catch (Exception) { }
            }
        }
    }

    static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder name, int max);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        public const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;
        public const int WM_SHOWWINDOW = 0x0018, WM_SYSCOMMAND = 0x0112, SC_MINIMIZE = 0xF020, SW_SHOWNOACTIVATE = 4;
        public const int WM_WINDOWPOSCHANGING = 0x0046, DWMWA_CLOAKED = 14;
        public const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
    }

    class DockWindow : Window
    {
        static readonly Color InkColor = Color.FromRgb(0xEC, 0xEB, 0xE8);
        static Brush Ink(double a)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(a * 255), InkColor.R, InkColor.G, InkColor.B));
            b.Freeze();
            return b;
        }
        static readonly Brush Ink1 = Ink(0.95), Ink2 = Ink(0.6);

        const double Cell = 76, Pad = 70, GlyphSize = 22, RestOpacity = 0.55;
        static readonly Duration Fast = new Duration(TimeSpan.FromMilliseconds(180));
        static readonly Duration Slow = new Duration(TimeSpan.FromMilliseconds(320));
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        readonly FontFamily icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        readonly FontFamily labelFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        readonly string appsPath, settingsPath;
        readonly List<DockItem> items = new List<DockItem>();
        StackPanel row;
        Grid root;
        bool locked, customPos;
        IntPtr hwnd;
        DispatcherTimer guard;
        FileSystemWatcher watcher;
        MenuItem lockItem;

        public DockWindow()
        {
            appsPath = Path.Combine(Program.DataDir, "apps.txt");
            settingsPath = Path.Combine(Program.DataDir, "settings.ini");
            if (!File.Exists(appsPath)) WriteDefaultApps();

            Title = "Minimal Dock";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            root = new Grid();
            // soft dark pool behind the row (like the clock's and lyrics'), so icons read cleanly
            // over busy parts of the image; it also lets you grab the gaps to drag the row
            var scrim = new RadialGradientBrush();
            scrim.RadiusX = 0.5;
            scrim.RadiusY = 0.5;
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(175, 0, 0, 0), 0));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(120, 0, 0, 0), 0.55));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            scrim.Freeze();
            root.Background = scrim;
            row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Margin = new Thickness(Pad, 28, Pad, 24);
            root.Children.Add(row);
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.OriginalSource == root || e.OriginalSource == row) StartDrag(); };
            root.ContextMenu = BuildMenu();
            Content = root;

            LoadApps();
            Build();
            LoadSettings();

            Opacity = 0;
            Loaded += delegate
            {
                if (!customPos) PlaceDefault();
                SitOnDesktop();   // again after showing, in case Windows stacked the new window on top
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)));
                WatchApps();
                guard = new DispatcherTimer();
                guard.Interval = TimeSpan.FromSeconds(2);
                guard.Tick += delegate { Guard(); };
                guard.Start();
                // give back the startup memory WPF doesn't need while idle
                Dispatcher.BeginInvoke(new Action(delegate { Native.SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1)); }), DispatcherPriority.ApplicationIdle);
            };
            SizeChanged += delegate { if (!customPos && IsLoaded) PlaceDefault(); };
            Deactivated += delegate { Dispatcher.BeginInvoke(new Action(SitOnDesktop), DispatcherPriority.Background); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e) { if (!Program.Quitting) e.Cancel = true; };
            Closed += delegate { if (guard != null) guard.Stop(); if (watcher != null) watcher.Dispose(); };
        }

        // ---- icons ----------------------------------------------------------------------------
        void Build()
        {
            row.Children.Clear();
            foreach (var it in items) row.Children.Add(BuildIcon(it));
        }

        class IconParts { public TextBlock Glyph, Label; public TranslateTransform Lift, LabelShift; public ScaleTransform Press; }

        FrameworkElement BuildIcon(DockItem it)
        {
            var cell = new Grid();
            cell.Width = Cell;
            cell.Height = 74;
            cell.Background = Brushes.Transparent;
            cell.Cursor = Cursors.Hand;

            var p = new IconParts();
            p.Glyph = new TextBlock();
            p.Glyph.Text = char.ConvertFromUtf32(it.Glyph);
            p.Glyph.FontFamily = icons;
            p.Glyph.FontSize = GlyphSize;
            p.Glyph.Foreground = Ink1;
            p.Glyph.Opacity = RestOpacity;
            p.Glyph.HorizontalAlignment = HorizontalAlignment.Center;
            p.Glyph.VerticalAlignment = VerticalAlignment.Top;
            p.Glyph.Margin = new Thickness(0, 10, 0, 0);
            p.Glyph.RenderTransformOrigin = new Point(0.5, 0.5);
            p.Press = new ScaleTransform(1, 1);
            p.Lift = new TranslateTransform(0, 0);
            var tg = new TransformGroup();
            tg.Children.Add(p.Press);
            tg.Children.Add(p.Lift);
            p.Glyph.RenderTransform = tg;
            cell.Children.Add(p.Glyph);

            p.Label = new TextBlock();
            p.Label.Text = Track(it.Label);
            p.Label.FontFamily = labelFont;
            p.Label.FontSize = 9.5;
            p.Label.FontWeight = FontWeights.SemiBold;
            p.Label.Foreground = Ink2;
            p.Label.Opacity = 0;
            p.Label.HorizontalAlignment = HorizontalAlignment.Center;
            p.Label.VerticalAlignment = VerticalAlignment.Top;
            p.Label.Margin = new Thickness(0, 46, 0, 0);
            p.LabelShift = new TranslateTransform(0, 4);
            p.Label.RenderTransform = p.LabelShift;
            cell.Children.Add(p.Label);
            cell.Tag = p;

            cell.MouseEnter += delegate { Hover(p, true, true); };
            cell.MouseLeave += delegate { Hover(p, false, true); Press(p, false); };
            cell.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { Press(p, true); cell.CaptureMouse(); e.Handled = true; };
            cell.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                cell.ReleaseMouseCapture();
                Press(p, false);
                if (cell.IsMouseOver) { Pulse(p); Launch(it); }
                e.Handled = true;
            };
            return cell;
        }

        static void Animate(DependencyObject target, DependencyProperty prop, double to, Duration d)
        {
            var a = new DoubleAnimation(to, d);
            a.EasingFunction = EaseOut;
            ((IAnimatable)target).BeginAnimation(prop, a, HandoffBehavior.SnapshotAndReplace);
        }

        void Hover(IconParts p, bool on, bool animate)
        {
            if (!animate)
            {
                p.Glyph.Opacity = on ? 1 : RestOpacity; p.Lift.Y = on ? -3 : 0;
                p.Label.Opacity = on ? 1 : 0; p.LabelShift.Y = on ? 0 : 4;
                return;
            }
            Animate(p.Glyph, UIElement.OpacityProperty, on ? 1 : RestOpacity, Fast);
            Animate(p.Lift, TranslateTransform.YProperty, on ? -3 : 0, Slow);
            Animate(p.Label, UIElement.OpacityProperty, on ? 1 : 0, on ? Slow : Fast);
            Animate(p.LabelShift, TranslateTransform.YProperty, on ? 0 : 4, Slow);
        }

        void Press(IconParts p, bool down)
        {
            var a = new DoubleAnimation(down ? 0.86 : 1, new Duration(TimeSpan.FromMilliseconds(down ? 90 : 380)));
            a.EasingFunction = down ? (IEasingFunction)EaseOut : new ElasticEase { Oscillations = 1, Springiness = 6, EasingMode = EasingMode.EaseOut };
            p.Press.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            p.Press.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        // soft "it's opening" flash on the label
        void Pulse(IconParts p)
        {
            var a = new DoubleAnimationUsingKeyFrames();
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0.3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(420))));
            p.Label.BeginAnimation(UIElement.OpacityProperty, a);
        }

        void Launch(DockItem it)
        {
            try
            {
                var psi = new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\" + it.AppId);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { Program.Log("launch failed for " + it.Label + ": " + ex.Message); }
        }

        // WPF has no letter-spacing: track caps with thin spaces.
        static string Track(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s.ToUpperInvariant())
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(c == ' ' ? " " : c.ToString());
            }
            return sb.ToString();
        }

        // ---- apps file ---------------------------------------------------------------------------
        void WriteDefaultApps()
        {
            File.WriteAllText(appsPath,
                "# Minimal Dock: one app per line\r\n" +
                "#   Label | glyph (hex code from the Segoe Fluent Icons font) | AppID (PowerShell: Get-StartApps)\r\n" +
                "# Save the file and the dock updates by itself.\r\n" +
                "Spotify  | E8D6 | SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify\r\n" +
                "Opera GX | E774 | OperaSoftware.OperaGXWebBrowser.1772373991\r\n" +
                "WhatsApp | E8BD | 5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App\r\n" +
                "Files    | E8B7 | Microsoft.Windows.Explorer\r\n" +
                "VS Code  | E943 | Microsoft.VisualStudioCode\r\n" +
                "Claude   | F4A5 | Claude_pzs8sxrjxfjjc!Claude\r\n", new UTF8Encoding(false));
        }

        void LoadApps()
        {
            items.Clear();
            string[] lines;
            try { lines = File.ReadAllLines(appsPath); } catch (IOException) { return; }
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split('|');
                if (parts.Length < 3) continue;
                int code;
                if (!int.TryParse(parts[1].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)) code = 0xE71D;
                var it = new DockItem();
                it.Label = parts[0].Trim();
                it.Glyph = code;
                it.AppId = parts[2].Trim();
                items.Add(it);
            }
        }

        void WatchApps()
        {
            try
            {
                watcher = new FileSystemWatcher(Program.DataDir, "apps.txt");
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler h = delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate { LoadApps(); Build(); }), DispatcherPriority.Background);
                };
                watcher.Changed += h;
                watcher.Created += h;
                watcher.Renamed += delegate { h(null, null); };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception) { }
        }

        // ---- position --------------------------------------------------------------------------
        void PlaceDefault()
        {
            double w = ActualWidth > 0 ? ActualWidth : DesiredSize.Width, h = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
            Left = Math.Round((SystemParameters.PrimaryScreenWidth - w) / 2);
            Top = Math.Round(SystemParameters.PrimaryScreenHeight * 0.895 - h / 2);
        }

        void LoadSettings()
        {
            double l = double.NaN, t = double.NaN;
            if (File.Exists(settingsPath))
            {
                foreach (string line in File.ReadAllLines(settingsPath))
                {
                    string[] kv = line.Split(new[] { '=' }, 2);
                    if (kv.Length != 2) continue;
                    double v;
                    string k = kv[0].Trim();
                    if (k == "left" && double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) l = v;
                    else if (k == "top" && double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) t = v;
                    else if (k == "locked") locked = kv[1].Trim() == "1";
                }
            }
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                  SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!double.IsNaN(l) && !double.IsNaN(t) && screen.Contains(new Point(l + 60, t + 40)))
            {
                Left = l; Top = t; customPos = true;
            }
        }

        void SaveSettings()
        {
            try
            {
                File.WriteAllText(settingsPath, (customPos
                    ? "left=" + Left.ToString(CultureInfo.InvariantCulture) + "\r\ntop=" + Top.ToString(CultureInfo.InvariantCulture) + "\r\n"
                    : "") + "locked=" + (locked ? "1" : "0") + "\r\n");
            }
            catch (IOException) { }
        }

        void StartDrag()
        {
            if (locked) return;
            try { DragMove(); } catch (InvalidOperationException) { return; }
            customPos = true;
            SaveSettings();
        }

        // ---- right-click menu ----------------------------------------------------------------
        const string MenuXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ContextMenu'>" +
            "  <Border Background='#F2141416' BorderBrush='#26ECEBE8' BorderThickness='1' CornerRadius='8' Padding='5'>" +
            "    <StackPanel IsItemsHost='True'/>" +
            "  </Border>" +
            "</ControlTemplate>";
        const string ItemXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>" +
            "  <Border x:Name='Bd' Background='Transparent' CornerRadius='5' Padding='14,7,28,8'>" +
            "    <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>" +
            "  </Border>" +
            "  <ControlTemplate.Triggers>" +
            "    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Bd' Property='Background' Value='#1FECEBE8'/></Trigger>" +
            "  </ControlTemplate.Triggers>" +
            "</ControlTemplate>";
        const string SepXaml =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Separator'>" +
            "  <Border Height='1' Margin='10,5' Background='#1FECEBE8'/>" +
            "</ControlTemplate>";

        ContextMenu BuildMenu()
        {
            var m = new ContextMenu();
            m.Template = (ControlTemplate)XamlReader.Parse(MenuXaml);
            m.HasDropShadow = false;
            m.FontFamily = labelFont;
            m.FontSize = 13;
            m.Foreground = Ink1;
            var t = (ControlTemplate)XamlReader.Parse(ItemXaml);
            m.Items.Add(MakeItem(t, "Edit apps", delegate
            {
                try { Process.Start("notepad.exe", "\"" + appsPath + "\""); } catch (Exception) { }
            }));
            lockItem = MakeItem(t, "Lock position", delegate { locked = !locked; SaveSettings(); });
            m.Items.Add(lockItem);
            m.Items.Add(MakeItem(t, "Reset position", delegate { customPos = false; PlaceDefault(); SaveSettings(); }));
            var sep = new Separator();
            sep.Template = (ControlTemplate)XamlReader.Parse(SepXaml);
            m.Items.Add(sep);
            m.Items.Add(MakeItem(t, "Quit", delegate { Program.Quitting = true; Close(); }));
            m.Opened += delegate { lockItem.Header = locked ? "Unlock position" : "Lock position"; };
            return m;
        }

        static MenuItem MakeItem(ControlTemplate template, string header, Action onClick)
        {
            var mi = new MenuItem();
            mi.Template = template;
            mi.Header = header;
            mi.Click += delegate { onClick(); };
            return mi;
        }

        // ---- desktop pinning (same hardened approach as before) ------------------------------
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
            HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            SitOnDesktop();
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == Native.SC_MINIMIZE) handled = true;
            else if (msg == Native.WM_SHOWWINDOW && wParam == IntPtr.Zero && lParam != IntPtr.Zero) handled = true;
            else if (msg == Native.WM_WINDOWPOSCHANGING && !reseating && lParam != IntPtr.Zero)
            {
                // Nothing may lift the dock above your apps (a click, a fresh start, another program):
                // it only ever changes its stacking when it seats itself on the desktop.
                int off = IntPtr.Size * 2 + 16;   // WINDOWPOS.flags
                int flags = Marshal.ReadInt32(lParam, off);
                if ((flags & Native.SWP_NOZORDER) == 0) Marshal.WriteInt32(lParam, off, flags | (int)Native.SWP_NOZORDER);
            }
            return IntPtr.Zero;
        }

        bool reseating;
        void SitOnDesktop()
        {
            if (hwnd == IntPtr.Zero) return;
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop == IntPtr.Zero) return;
            IntPtr above = Native.GetWindow(desktop, Native.GW_HWNDPREV);
            if (above == hwnd) return;
            const uint flags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;
            reseating = true;
            try
            {
                // Tuck in just above the desktop. On newer Windows 11 the window right above the
                // desktop can belong to a protected system layer and Windows refuses ("access
                // denied"); then go to the bottom of the stack instead. Because the dock belongs to
                // the desktop window, Windows still keeps it above the desktop, under every app.
                bool ok = above != IntPtr.Zero && Native.SetWindowPos(hwnd, above, 0, 0, 0, 0, flags);
                if (!ok) ok = Native.SetWindowPos(hwnd, Native.HWND_BOTTOM, 0, 0, 0, 0, flags);
                if (!ok && !seatFailLogged) { seatFailLogged = true; Program.Log("couldn't move to the desktop layer: error " + Marshal.GetLastWin32Error()); }
            }
            finally { reseating = false; }
        }
        bool seatFailLogged;

        // true when some app window that we overlap sits below us (we ended up on top of it)
        bool AboveApps()
        {
            IntPtr desktop = Native.FindWindow("Progman", null);
            Native.RECT me;
            if (desktop == IntPtr.Zero || !Native.GetWindowRect(hwnd, out me)) return false;
            var cls = new StringBuilder(64);
            int n = 0;
            for (IntPtr w = Native.GetWindow(hwnd, Native.GW_HWNDNEXT); w != IntPtr.Zero && w != desktop && n < 400; w = Native.GetWindow(w, Native.GW_HWNDNEXT), n++)
            {
                if (!Native.IsWindowVisible(w) || Native.IsIconic(w)) continue;
                if ((Native.GetWindowLong(w, Native.GWL_EXSTYLE) & Native.WS_EX_TOOLWINDOW) != 0) continue;
                int cloaked;
                if (Native.DwmGetWindowAttribute(w, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) continue;
                cls.Length = 0;
                Native.GetClassName(w, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "WorkerW" || c == "Progman" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                    c == "EdgeUiInputTopWndClass" || c == "DummyDWMListenerWindow" || c == "ThumbnailDeviceHelperWnd") continue;
                Native.RECT r;
                if (!Native.GetWindowRect(w, out r) || r.Right - r.Left < 100 || r.Bottom - r.Top < 100) continue;
                if (r.Left < me.Right && me.Left < r.Right && r.Top < me.Bottom && me.Top < r.Bottom) return true;
            }
            return false;
        }

        void Guard()
        {
            if (hwnd == IntPtr.Zero) return;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (!Native.IsWindowVisible(hwnd)) { Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE); Program.Log("was hidden, shown again"); }
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop == IntPtr.Zero) return;
            for (IntPtr w = Native.GetWindow(desktop, Native.GW_HWNDNEXT); w != IntPtr.Zero; w = Native.GetWindow(w, Native.GW_HWNDNEXT))
                if (w == hwnd) { Program.Log("was behind the desktop, moved back"); SitOnDesktop(); return; }
            bool above = !IsActive && AboveApps();
            if (above) { if (!wasAbove) Program.Log("was above other windows, moved back"); SitOnDesktop(); }
            wasAbove = above;   // log once per episode, not every 2 s
        }
        bool wasAbove;

        // ---- preview -------------------------------------------------------------------------
        public void SaveSnapshot(string path, int hover)
        {
            if (hover >= 0 && hover < row.Children.Count) Hover((IconParts)((FrameworkElement)row.Children[hover]).Tag, true, false);
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Arrange(new Rect(root.DesiredSize));
            root.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
            double x = Math.Round((SystemParameters.PrimaryScreenWidth - root.ActualWidth) / 2);
            double y = Math.Round(SystemParameters.PrimaryScreenHeight * 0.895 - root.ActualHeight / 2);
            File.WriteAllText(path + ".pos.txt", x.ToString(CultureInfo.InvariantCulture) + "," + y.ToString(CultureInfo.InvariantCulture));
        }
    }
}
