// Today List: a minimal desktop checklist that matches the "Minimal Clock" wallpaper.
// Build: see build.ps1 (uses the C# compiler that ships with Windows, no SDK needed).
//
// Data:  %APPDATA%\TodayList\tasks.txt   (plain text, editable in Notepad: "[ ] task" / "[x] done")
//        %APPDATA%\TodayList\settings.ini (window position, lock)
// Daily: at the first moment of a new day, finished tasks are cleared and unfinished ones carry over.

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
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: System.Reflection.AssemblyTitle("Today List")]
[assembly: System.Reflection.AssemblyProduct("Today List")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace TodayList
{
    class TaskItem
    {
        public string Text;
        public bool Done;
        public TaskItem(string text, bool done) { Text = text; Done = done; }
    }

    static class Program
    {
        public static string DataDir;
        public static bool Quitting;

        [STAThread]
        static int Main(string[] args)
        {
            DataDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TodayList");
            string snapshot = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--data") DataDir = args[i + 1];
                if (args[i] == "--snapshot") snapshot = args[i + 1];
            }
            Directory.CreateDirectory(DataDir);

            if (snapshot != null)
            {
                // Render the widget to a PNG without showing it (used to preview the design).
                new TodayWindow().SaveSnapshot(snapshot);
                return 0;
            }

            bool created;
            var mutex = new System.Threading.Mutex(true, "TodayList.SingleInstance", out created);
            if (!created) return 0;

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Startup += delegate { Log("started"); OpenWindow(); };
            app.SessionEnding += delegate { Quitting = true; };
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }

        // Small diagnostics log: %APPDATA%\TodayList\debug.log (only notes unusual events).
        public static void Log(string msg)
        {
            try
            {
                string p = System.IO.Path.Combine(DataDir, "debug.log");
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 200000) fi.Delete();
                File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + msg + "\r\n");
            }
            catch (Exception) { }
        }

        public static void OpenWindow()
        {
            var w = new TodayWindow();
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop != IntPtr.Zero)
            {
                // Owned by the desktop: sits just above the wallpaper and survives Win+D.
                new WindowInteropHelper(w).Owner = desktop;
            }
            w.Closed += delegate
            {
                if (Quitting) { Application.Current.Shutdown(); return; }
                Log("window was destroyed (Explorer restart?), reopening");
                // Explorer restarted and took our owner with it: come back once the desktop is ready.
                var t = new DispatcherTimer();
                t.Interval = TimeSpan.FromSeconds(3);
                t.Tick += delegate { t.Stop(); OpenWindow(); };
                t.Start();
            };
            w.Show();
        }
    }

    static class Native
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WM_SHOWWINDOW = 0x0018, WM_WINDOWPOSCHANGED = 0x0047, WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;
        public const int SW_SHOWNOACTIVATE = 4;
        public const int DWMWA_CLOAKED = 14;
        public const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;
        public const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_HIDEWINDOW = 0x0080;

        public static string Describe(IntPtr h)
        {
            if (h == IntPtr.Zero) return "none";
            var sb = new StringBuilder(128);
            GetClassName(h, sb, 128);
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            string proc = "?";
            try { proc = Process.GetProcessById((int)pid).ProcessName; } catch (Exception) { }
            return proc + "/" + sb;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x, y, cx, cy;
            public uint flags;
        }
    }

    class TodayWindow : Window
    {
        // ---- palette: same ink as the wallpaper clock ------------------------------------
        static readonly Color InkColor = Color.FromRgb(0xEC, 0xEB, 0xE8);
        static Brush Ink(double a)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(a * 255), InkColor.R, InkColor.G, InkColor.B));
            b.Freeze();
            return b;
        }
        static readonly Brush Ink1 = Ink(0.94), Ink2 = Ink(0.60), Ink3 = Ink(0.34), Ink4 = Ink(0.15);

        const double Pad = 64;            // room for the soft dark pool around the text
        const double ContentWidth = 340;
        const double ItemSize = 18;

        readonly FontFamily sans, serif;
        readonly string tasksPath, settingsPath;
        readonly List<TaskItem> tasks = new List<TaskItem>();
        string day;
        bool locked;
        string lastWritten = "";

        Grid root;
        StackPanel list;
        TextBlock counter, pctText, addHint;
        Grid progressRow;
        ColumnDefinition doneCol, leftCol;
        TextBox addBox;
        MenuItem lockItem;
        DispatcherTimer dayTimer, guard;
        FileSystemWatcher watcher;
        IntPtr hwnd;
        int lastCloak;

        public TodayWindow()
        {
            string fontDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fonts");
            if (Directory.Exists(fontDir))
            {
                var baseUri = new Uri(fontDir.TrimEnd('\\') + "\\");
                sans = new FontFamily(baseUri, "./#Inter Tight, Segoe UI Variable Display, Segoe UI");
                serif = new FontFamily(baseUri, "./#Instrument Serif, Georgia");
            }
            else
            {
                sans = new FontFamily("Segoe UI Variable Display, Segoe UI");
                serif = new FontFamily("Georgia");
            }
            tasksPath = System.IO.Path.Combine(Program.DataDir, "tasks.txt");
            settingsPath = System.IO.Path.Combine(Program.DataDir, "settings.ini");

            Title = "Today";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = ContentWidth + Pad * 2;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = sans;
            Foreground = Ink1;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);

            LoadTasks();
            LoadSettings();
            RollOverIfNewDay();
            Content = BuildUI();
            Render();

            dayTimer = new DispatcherTimer();
            dayTimer.Interval = TimeSpan.FromSeconds(30);
            dayTimer.Tick += delegate { if (RollOverIfNewDay()) Render(); };
            dayTimer.Start();

            Opacity = 0;
            Loaded += delegate
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(700)));
                WatchFile();
                guard = new DispatcherTimer();
                guard.Interval = TimeSpan.FromSeconds(2);
                guard.Tick += delegate { Guard(); };
                guard.Start();
            };
            // When you click away, settle back just above the desktop.
            Deactivated += delegate { Dispatcher.BeginInvoke(new Action(SitOnDesktop), DispatcherPriority.Background); };
            // Alt+F4 etc. can't close it by accident; use right-click > Quit.
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!Program.Quitting) { e.Cancel = true; Program.Log("blocked a close request (use right-click > Quit)"); }
            };
            Closed += delegate
            {
                dayTimer.Stop();
                if (guard != null) guard.Stop();
                if (watcher != null) watcher.Dispose();
            };
        }

        // ---- window plumbing ---------------------------------------------------------------
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            // Tool window: no taskbar button, not in Alt+Tab.
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW);
            HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            SitOnDesktop();
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_SYSCOMMAND && ((int)wParam & 0xFFF0) == Native.SC_MINIMIZE)
            {
                handled = true;                       // Win+M / minimize: stay put
                Program.Log("blocked a minimize");
            }
            else if (msg == Native.WM_SHOWWINDOW && wParam == IntPtr.Zero && lParam != IntPtr.Zero)
            {
                // Windows hides desktop-owned windows when the desktop window itself hides/minimizes
                // for a moment (lParam = why). Refuse, so the list never blinks out.
                handled = true;
                Program.Log("refused a system hide (reason " + lParam + ")");
            }
            else if (msg == Native.WM_WINDOWPOSCHANGED)
            {
                var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(Native.WINDOWPOS));
                if ((wp.flags & Native.SWP_HIDEWINDOW) != 0) Program.Log("was hidden via SetWindowPos");
            }
            return IntPtr.Zero;
        }

        // Place the list directly above the desktop: behind every app, never behind the wallpaper.
        void SitOnDesktop()
        {
            if (hwnd == IntPtr.Zero) return;
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop == IntPtr.Zero) return;
            IntPtr above = Native.GetWindow(desktop, Native.GW_HWNDPREV);
            if (above == IntPtr.Zero || above == hwnd) return;
            Native.SetWindowPos(hwnd, above, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        bool IsBelowDesktop()
        {
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop == IntPtr.Zero) return false;
            for (IntPtr w = Native.GetWindow(desktop, Native.GW_HWNDNEXT); w != IntPtr.Zero; w = Native.GetWindow(w, Native.GW_HWNDNEXT))
                if (w == hwnd) return true;
            return false;
        }

        // Every 2s: if anything hid, minimized or buried the list, put it back (and note what happened).
        void Guard()
        {
            if (hwnd == IntPtr.Zero) return;
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
                Program.Log("was minimized, restored");
            }
            if (!Native.IsWindowVisible(hwnd))
            {
                Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
                Program.Log("was hidden, shown again");
            }
            if (IsBelowDesktop())
            {
                Program.Log("was behind the desktop, moved back (window above desktop: " + Native.Describe(Native.GetWindow(Native.FindWindow("Progman", null), Native.GW_HWNDPREV)) + ")");
                SitOnDesktop();
            }
            int cloak;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out cloak, 4) == 0 && cloak != lastCloak)
            {
                Program.Log(cloak == 0 ? "uncloaked" : "cloaked by Windows (" + cloak + ")");
                lastCloak = cloak;
            }
        }

        // ---- UI ----------------------------------------------------------------------------
        FrameworkElement BuildUI()
        {
            root = new Grid();
            root.Focusable = true;
            root.FocusVisualStyle = null;
            var scrim = new RadialGradientBrush();
            scrim.Center = new Point(0.42, 0.5);
            scrim.GradientOrigin = new Point(0.42, 0.5);
            scrim.RadiusX = 0.58;
            scrim.RadiusY = 0.56;
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(105, 0, 0, 0), 0));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(62, 0, 0, 0), 0.55));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            root.Background = scrim;
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == root) { DropFocus(); StartDrag(); }
            };

            var stack = new StackPanel();
            stack.Width = ContentWidth;
            stack.Margin = new Thickness(Pad, Pad - 10, Pad, Pad);
            root.Children.Add(stack);

            // header:  Today ..................... 3 LEFT
            var header = new Grid();
            header.Background = Brushes.Transparent;
            header.Margin = new Thickness(0, 0, 0, 16);
            header.ColumnDefinitions.Add(new ColumnDefinition());
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock();
            title.Text = "Today";
            title.FontFamily = serif;
            title.FontStyle = FontStyles.Italic;
            title.FontSize = 40;
            title.Foreground = Ink1;
            header.Children.Add(title);
            counter = Caps("", Ink3);
            counter.VerticalAlignment = VerticalAlignment.Bottom;
            counter.Margin = new Thickness(0, 0, 0, 11);
            Grid.SetColumn(counter, 1);
            header.Children.Add(counter);
            header.MouseLeftButtonDown += delegate { DropFocus(); StartDrag(); };
            stack.Children.Add(header);

            list = new StackPanel();
            stack.Children.Add(list);

            // add row:  +  add something…
            var addRow = new Grid();
            addRow.Margin = new Thickness(0, 2, 0, 0);
            addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            addRow.ColumnDefinitions.Add(new ColumnDefinition());
            var plus = new TextBlock();
            plus.Text = "+";
            plus.FontSize = 19;
            plus.FontWeight = FontWeights.Light;
            plus.Foreground = Ink3;
            plus.Margin = new Thickness(0, -1, 0, 0);
            plus.VerticalAlignment = VerticalAlignment.Center;
            addRow.Children.Add(plus);
            addBox = MakeTextBox();
            Grid.SetColumn(addBox, 1);
            addRow.Children.Add(addBox);
            addHint = new TextBlock();
            addHint.Text = "add something…";
            addHint.FontFamily = serif;
            addHint.FontStyle = FontStyles.Italic;
            addHint.FontSize = 19.5;
            addHint.Foreground = Ink3;
            addHint.IsHitTestVisible = false;
            addHint.VerticalAlignment = VerticalAlignment.Center;
            addHint.Margin = new Thickness(2, 0, 0, 1);
            Grid.SetColumn(addHint, 1);
            addRow.Children.Add(addHint);
            addBox.TextChanged += delegate { addHint.Visibility = addBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            addBox.KeyDown += OnAddKey;
            stack.Children.Add(addRow);

            // progress:  DONE ──────────── 40%   (mirrors the clock's DAY line)
            progressRow = new Grid();
            progressRow.Margin = new Thickness(0, 28, 0, 0);
            progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            progressRow.ColumnDefinitions.Add(new ColumnDefinition());
            progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            var lbl = Caps("done", Ink3);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            progressRow.Children.Add(lbl);
            var track = new Grid();
            track.Height = 1;
            track.Margin = new Thickness(14, 0, 14, 0);
            track.VerticalAlignment = VerticalAlignment.Center;
            doneCol = new ColumnDefinition();
            leftCol = new ColumnDefinition();
            track.ColumnDefinitions.Add(doneCol);
            track.ColumnDefinitions.Add(leftCol);
            var fill = new Border();
            fill.Background = Ink2;
            track.Children.Add(fill);
            var rest = new Border();
            rest.Background = Ink4;
            Grid.SetColumn(rest, 1);
            track.Children.Add(rest);
            Grid.SetColumn(track, 1);
            progressRow.Children.Add(track);
            pctText = Caps("0%", Ink3);
            pctText.VerticalAlignment = VerticalAlignment.Center;
            pctText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(pctText, 2);
            progressRow.Children.Add(pctText);
            stack.Children.Add(progressRow);

            root.ContextMenu = BuildMenu();
            return root;
        }

        FrameworkElement BuildRow(TaskItem item)
        {
            var row = new Grid();
            row.Background = Brushes.Transparent;
            row.Margin = new Thickness(0, 0, 0, 12);
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });

            // circle: click to tick off
            var dot = new Ellipse();
            dot.Width = 11;
            dot.Height = 11;
            dot.StrokeThickness = 1;
            dot.Stroke = item.Done ? Ink2 : Ink3;
            dot.Fill = item.Done ? Ink2 : Brushes.Transparent;
            dot.HorizontalAlignment = HorizontalAlignment.Left;
            dot.VerticalAlignment = VerticalAlignment.Top;
            dot.Margin = new Thickness(1, 8, 0, 0);
            var dotHit = new Border();
            dotHit.Background = Brushes.Transparent;
            dotHit.Cursor = Cursors.Hand;
            dotHit.Child = dot;
            dotHit.MouseEnter += delegate { if (!item.Done) dot.Stroke = Ink1; };
            dotHit.MouseLeave += delegate { dot.Stroke = item.Done ? Ink2 : Ink3; };
            dotHit.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            dotHit.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                item.Done = !item.Done;
                SaveTasks();
                Render();
                e.Handled = true;
            };
            row.Children.Add(dotHit);

            // text: click to edit in place
            var text = MakeTextBox();
            text.Text = item.Text;
            text.TextWrapping = TextWrapping.Wrap;
            text.Foreground = item.Done ? Ink3 : Ink1;
            if (item.Done) text.TextDecorations = TextDecorations.Strikethrough;
            Grid.SetColumn(text, 1);
            string original = item.Text;
            bool cancelled = false;
            text.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { DropFocus(); e.Handled = true; }
                else if (e.Key == Key.Escape) { cancelled = true; text.Text = original; DropFocus(); e.Handled = true; }
            };
            text.LostKeyboardFocus += delegate
            {
                if (cancelled) { cancelled = false; return; }
                string t = text.Text.Trim();
                if (t == original) return;
                if (!tasks.Contains(item)) return;
                if (t.Length == 0) tasks.Remove(item); else item.Text = t;
                SaveTasks();
                Dispatcher.BeginInvoke(new Action(Render));
            };
            row.Children.Add(text);

            // ×: appears on hover, deletes
            var x = new TextBlock();
            x.Text = "×";
            x.FontSize = 19;
            x.FontWeight = FontWeights.Light;
            x.Foreground = Ink3;
            x.Opacity = 0;
            x.Cursor = Cursors.Hand;
            x.HorizontalAlignment = HorizontalAlignment.Right;
            x.VerticalAlignment = VerticalAlignment.Top;
            x.Margin = new Thickness(0, 0, 2, 0);
            x.MouseEnter += delegate { x.Foreground = Ink1; };
            x.MouseLeave += delegate { x.Foreground = Ink3; };
            x.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; };
            x.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                tasks.Remove(item);
                SaveTasks();
                Render();
                e.Handled = true;
            };
            Grid.SetColumn(x, 2);
            row.Children.Add(x);

            row.MouseEnter += delegate { x.Opacity = 1; };
            row.MouseLeave += delegate { x.Opacity = 0; };
            return row;
        }

        void Render()
        {
            list.Children.Clear();
            int done = 0;
            foreach (var t in tasks)
            {
                list.Children.Add(BuildRow(t));
                if (t.Done) done++;
            }
            int left = tasks.Count - done;
            counter.Text = tasks.Count == 0 ? "" : (left == 0 ? Track("all clear") : Track(left + " left"));
            progressRow.Visibility = tasks.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            double frac = tasks.Count == 0 ? 0 : (double)done / tasks.Count;
            doneCol.Width = new GridLength(frac, GridUnitType.Star);
            leftCol.Width = new GridLength(1 - frac, GridUnitType.Star);
            pctText.Text = Track(((int)Math.Round(frac * 100)) + "%");
        }

        TextBox MakeTextBox()
        {
            var tb = new TextBox();
            tb.Background = Brushes.Transparent;
            tb.BorderThickness = new Thickness(0);
            tb.Padding = new Thickness(0);
            tb.Foreground = Ink1;
            tb.CaretBrush = Ink2;
            tb.SelectionBrush = Ink2;
            tb.SelectionOpacity = 0.35;
            tb.FontFamily = sans;
            tb.FontSize = ItemSize;
            tb.FontWeight = FontWeights.Light;
            tb.VerticalContentAlignment = VerticalAlignment.Center;
            tb.FocusVisualStyle = null;
            tb.AcceptsReturn = false;
            return tb;
        }

        TextBlock Caps(string s, Brush brush)
        {
            var t = new TextBlock();
            t.Text = Track(s);
            t.FontSize = 10.5;
            t.FontWeight = FontWeights.Medium;
            t.Foreground = brush;
            return t;
        }

        // WPF has no letter-spacing, so track caps with thin spaces (like the clock's .3em).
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

        void OnAddKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                string t = addBox.Text.Trim();
                if (t.Length > 0)
                {
                    tasks.Add(new TaskItem(t, false));
                    addBox.Clear();
                    SaveTasks();
                    Render();
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                addBox.Clear();
                DropFocus();
                e.Handled = true;
            }
        }

        void DropFocus()
        {
            if (root != null) Keyboard.Focus(root);
        }

        void StartDrag()
        {
            if (locked) return;
            try { DragMove(); } catch (InvalidOperationException) { return; }
            SaveSettings();
        }

        // ---- right-click menu ---------------------------------------------------------------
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
            m.FontFamily = sans;
            m.FontWeight = FontWeights.Medium;
            m.FontSize = 13;
            m.Foreground = Ink1;
            var itemTemplate = (ControlTemplate)XamlReader.Parse(ItemXaml);

            m.Items.Add(MakeItem(itemTemplate, "Clear finished", delegate
            {
                tasks.RemoveAll(t => t.Done);
                SaveTasks();
                Render();
            }));
            m.Items.Add(MakeItem(itemTemplate, "Edit list in Notepad", delegate
            {
                SaveTasks();
                try { Process.Start("notepad.exe", "\"" + tasksPath + "\""); } catch (Exception) { }
            }));
            lockItem = MakeItem(itemTemplate, "Lock position", delegate
            {
                locked = !locked;
                SaveSettings();
            });
            m.Items.Add(lockItem);
            m.Items.Add(MakeItem(itemTemplate, "Reset position", delegate
            {
                PlaceDefault();
                SaveSettings();
            }));
            var sep = new Separator();
            sep.Template = (ControlTemplate)XamlReader.Parse(SepXaml);
            m.Items.Add(sep);
            m.Items.Add(MakeItem(itemTemplate, "Quit", delegate
            {
                Program.Quitting = true;
                Program.Log("quit from menu");
                Close();
            }));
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

        // ---- data ---------------------------------------------------------------------------
        void LoadTasks()
        {
            tasks.Clear();
            day = null;
            if (!File.Exists(tasksPath)) return;
            string content;
            try { content = File.ReadAllText(tasksPath, Encoding.UTF8); } catch (IOException) { return; }
            lastWritten = content;
            foreach (string raw in content.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                string trimmed = line.Trim();
                if (trimmed.Length == 0) continue;
                if (trimmed.StartsWith("# day:")) { day = trimmed.Substring(6).Trim(); continue; }
                if (trimmed.StartsWith("#")) continue;
                if (trimmed.StartsWith("[x]", StringComparison.OrdinalIgnoreCase)) tasks.Add(new TaskItem(trimmed.Substring(3).Trim(), true));
                else if (trimmed.StartsWith("[ ]")) tasks.Add(new TaskItem(trimmed.Substring(3).Trim(), false));
                else tasks.Add(new TaskItem(trimmed, false));
            }
            tasks.RemoveAll(t => t.Text.Length == 0);
        }

        void SaveTasks()
        {
            var sb = new StringBuilder();
            sb.Append("# Today List: one task per line. [ ] = to do, [x] = done.\r\n");
            sb.Append("# day: ").Append(day ?? "").Append("\r\n");
            foreach (var t in tasks) sb.Append(t.Done ? "[x] " : "[ ] ").Append(t.Text.Replace("\r", " ").Replace("\n", " ")).Append("\r\n");
            string content = sb.ToString();
            lastWritten = content;
            try
            {
                string tmp = tasksPath + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(tasksPath)) File.Replace(tmp, tasksPath, null); else File.Move(tmp, tasksPath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Pick up edits made in Notepad.
        void WatchFile()
        {
            try
            {
                watcher = new FileSystemWatcher(Program.DataDir, "tasks.txt");
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler onChange = delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        string now;
                        try { now = File.ReadAllText(tasksPath, Encoding.UTF8); } catch (Exception) { return; }
                        if (now == lastWritten) return;
                        LoadTasks();
                        Render();
                    }), DispatcherPriority.Background);
                };
                watcher.Changed += onChange;
                watcher.Created += onChange;
                watcher.Renamed += delegate { onChange(null, null); };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception) { }
        }

        bool RollOverIfNewDay()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (day == today) return false;
            bool hadDay = !string.IsNullOrEmpty(day);
            day = today;
            if (hadDay) tasks.RemoveAll(t => t.Done);   // finished tasks clear, unfinished carry over
            SaveTasks();
            return true;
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
            if (double.IsNaN(l) || double.IsNaN(t) || !screen.Contains(new Point(l + Pad + 40, t + Pad + 20)))
                PlaceDefault();
            else { Left = l; Top = t; }
        }

        // Mirror the clock: same 7.5% margin from the left edge, same height band.
        void PlaceDefault()
        {
            Left = Math.Round(SystemParameters.PrimaryScreenWidth * 0.075 - Pad);
            Top = Math.Round(SystemParameters.PrimaryScreenHeight * 0.355 - (Pad - 10));
        }

        void SaveSettings()
        {
            try
            {
                File.WriteAllText(settingsPath,
                    "left=" + Left.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                    "top=" + Top.ToString(CultureInfo.InvariantCulture) + "\r\n" +
                    "locked=" + (locked ? "1" : "0") + "\r\n");
            }
            catch (IOException) { }
        }

        // ---- preview -----------------------------------------------------------------------
        public void SaveSnapshot(string path)
        {
            var el = (FrameworkElement)Content;
            el.Measure(new Size(Width, double.PositiveInfinity));
            el.Arrange(new Rect(el.DesiredSize));
            el.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth), (int)Math.Ceiling(el.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            rtb.Render(el);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(path)) enc.Save(fs);
            File.WriteAllText(path + ".pos.txt", Left.ToString(CultureInfo.InvariantCulture) + "," + Top.ToString(CultureInfo.InvariantCulture));
        }
    }
}
