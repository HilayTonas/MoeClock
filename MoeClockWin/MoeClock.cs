// MoeClock for Windows — experimental port of https://github.com/zerftein/MoeClock
// A desktop clock assembled from animated pixel-art GIF digits.
//
// The original is a GNOME Shell extension written in GJS. This Windows build is
// a standalone WPF executable compiled against the .NET Framework that ships
// with Windows, so no PowerShell (and nothing else) has to be installed.
//
// SPDX-License-Identifier: GPL-2.0-or-later
//
// Usage:
//   MoeClock.exe
//   MoeClock.exe --selftest
//   MoeClock.exe --autoclose 3000 --opensettings

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace MoeClock
{
    internal static class Native
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int processId);
    }

    public sealed class Settings
    {
        public int clockSize = 0;
        public bool showSeconds = false;
        public bool showDate = true;
        public bool blinkColon = true;
        public bool showBackdrop = true;
        public string clockFormat = "system";
        public bool alwaysOnTop = false;
        public double animationSpeed = 0.5;
        public bool hasPosition = false;
        public int x = -1;
        public int y = -1;

        private static readonly Regex PairPattern = new Regex(
            "\"(?<k>[A-Za-z0-9_]+)\"\\s*:\\s*(?<v>\"[^\"]*\"|true|false|-?[0-9]+(?:\\.[0-9]+)?)",
            RegexOptions.Compiled);

        public static Settings Load(string path)
        {
            Settings s = new Settings();
            if (!File.Exists(path))
            {
                return s;
            }

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                bool sawHasPosition = false;
                foreach (Match m in PairPattern.Matches(json))
                {
                    string key = m.Groups["k"].Value;
                    string value = m.Groups["v"].Value;
                    switch (key)
                    {
                        case "clockSize":
                            s.clockSize = (int)ParseNumber(value, 0);
                            break;
                        case "showSeconds":
                            s.showSeconds = value == "true";
                            break;
                        case "showDate":
                            s.showDate = value == "true";
                            break;
                        case "blinkColon":
                            s.blinkColon = value == "true";
                            break;
                        case "showBackdrop":
                            s.showBackdrop = value == "true";
                            break;
                        case "clockFormat":
                            s.clockFormat = value.Trim('"');
                            break;
                        case "alwaysOnTop":
                            s.alwaysOnTop = value == "true";
                            break;
                        case "animationSpeed":
                            s.animationSpeed = ParseNumber(value, 0.5);
                            break;
                        case "x":
                            s.x = (int)ParseNumber(value, -1);
                            break;
                        case "y":
                            s.y = (int)ParseNumber(value, -1);
                            break;
                        case "hasPosition":
                            s.hasPosition = value == "true";
                            sawHasPosition = true;
                            break;
                    }
                }

                if (!sawHasPosition)
                {
                    // Migrate settings written before the explicit flag: -1/-1
                    // meant "center the window", anything else was a position.
                    s.hasPosition = !(s.x == -1 && s.y == -1);
                }
            }
            catch
            {
                // A broken settings file simply falls back to defaults.
            }

            if (s.clockSize != 0)
            {
                s.clockSize = Math.Max(60, Math.Min(600, s.clockSize));
            }
            if (s.clockFormat != "24h" && s.clockFormat != "12h")
            {
                s.clockFormat = "system";
            }
            if (s.animationSpeed < 0.0)
            {
                s.animationSpeed = 0.0;
            }
            if (s.animationSpeed > 2.0)
            {
                s.animationSpeed = 2.0;
            }
            return s;
        }

        private static double ParseNumber(string text, double fallback)
        {
            double value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            return fallback;
        }

        public void Save(string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("    \"clockSize\": " + clockSize + ",");
            sb.AppendLine("    \"showSeconds\": " + (showSeconds ? "true" : "false") + ",");
            sb.AppendLine("    \"showDate\": " + (showDate ? "true" : "false") + ",");
            sb.AppendLine("    \"blinkColon\": " + (blinkColon ? "true" : "false") + ",");
            sb.AppendLine("    \"showBackdrop\": " + (showBackdrop ? "true" : "false") + ",");
            sb.AppendLine("    \"clockFormat\": \"" + clockFormat.Replace("\"", "\\\"") + "\",");
            sb.AppendLine("    \"alwaysOnTop\": " + (alwaysOnTop ? "true" : "false") + ",");
            sb.AppendLine("    \"animationSpeed\": " + animationSpeed.ToString(CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("    \"hasPosition\": " + (hasPosition ? "true" : "false") + ",");
            sb.AppendLine("    \"x\": " + x + ",");
            sb.AppendLine("    \"y\": " + y);
            sb.AppendLine("}");

            UTF8Encoding utf8 = new UTF8Encoding(false);
            File.WriteAllText(path, sb.ToString(), utf8);
        }

        public bool GetBool(string key)
        {
            switch (key)
            {
                case "showSeconds": return showSeconds;
                case "showDate": return showDate;
                case "blinkColon": return blinkColon;
                case "showBackdrop": return showBackdrop;
                case "alwaysOnTop": return alwaysOnTop;
            }
            return false;
        }

        public void SetBool(string key, bool value)
        {
            switch (key)
            {
                case "showSeconds": showSeconds = value; break;
                case "showDate": showDate = value; break;
                case "blinkColon": blinkColon = value; break;
                case "showBackdrop": showBackdrop = value; break;
                case "alwaysOnTop": alwaysOnTop = value; break;
            }
        }
    }

    public sealed class DigitAsset
    {
        public BitmapFrame[] Frames;
        public int[] Delays;
    }

    public sealed class DigitState
    {
        // Two stacked images are used for a short cross-fade. The incoming
        // frame is brought to the top and faded in, so transitions are smooth
        // and the digit never flickers through the transparent background.
        public Grid Visual;
        public Image[] Layers = new Image[2];
        public BitmapFrame[] Frames = new BitmapFrame[0];
        public int[] Delays = new int[0];
        public double Cycle = 1000;
        public double Phase;
        public int FrameIndex = -1;
        public string Value;
        public bool Active;

        private int topIndex;
        private int zCounter;
        private int transitionId;

        public DigitState()
        {
            Visual = new Grid();
            Visual.SnapsToDevicePixels = true;
            Visual.IsHitTestVisible = false;

            for (int i = 0; i < 2; i++)
            {
                Image image = new Image();
                image.Stretch = Stretch.Uniform;
                image.StretchDirection = StretchDirection.Both;
                image.SnapsToDevicePixels = true;
                image.IsHitTestVisible = false;
                image.Opacity = 0;
                image.HorizontalAlignment = HorizontalAlignment.Center;
                image.VerticalAlignment = VerticalAlignment.Center;
                // High-quality resampling keeps the neon digits smooth when
                // they are scaled up or down, without nearest-neighbour edges.
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                Layers[i] = image;
                Visual.Children.Add(image);
            }
            topIndex = 0;
        }

        public void SetSize(double width, double height)
        {
            Visual.Width = width;
            Visual.Height = height;
            foreach (Image image in Layers)
            {
                image.Width = width;
                image.Height = height;
            }
        }

        public void SetActive(bool active)
        {
            Active = active;
        }

        public void ApplyAsset(DigitAsset asset, bool resetPhase)
        {
            Frames = asset.Frames;
            Delays = asset.Delays;

            Cycle = 0;
            for (int i = 0; i < Delays.Length; i++)
            {
                Cycle += Math.Max(20, Delays[i]);
            }
            if (Cycle <= 0)
            {
                Cycle = 1000;
            }
            if (Frames.Length == 0)
            {
                FrameIndex = -1;
                return;
            }

            if (resetPhase)
            {
                Phase = 0;
            }
            else
            {
                Phase = Phase % Cycle;
                if (Phase < 0)
                {
                    Phase += Cycle;
                }
            }

            FrameIndex = FrameForPhase(Phase);
            // A digit change should be instant: cross-fading two different
            // numerals would look like a ghost, not like the original clock.
            ShowFrame(Frames[FrameIndex], 0);
        }

        public void Step(double deltaMs, double speed)
        {
            if (!Active || Frames.Length == 0 || speed <= 0 || deltaMs <= 0)
            {
                return;
            }

            Phase += deltaMs * speed;
            if (Phase >= Cycle)
            {
                Phase = Phase % Cycle;
            }

            int index = FrameForPhase(Phase);
            if (index != FrameIndex)
            {
                FrameIndex = index;
                double interval = Math.Max(20, Delays[index]) / speed;
                double fade = Math.Min(140.0, Math.Max(40.0, interval * 0.45));
                fade = Math.Min(fade, interval * 0.9);
                ShowFrame(Frames[index], fade);
            }
        }

        public int FrameForPhase(double phase)
        {
            double remaining = phase;
            for (int i = 0; i < Delays.Length; i++)
            {
                int delay = Math.Max(20, Delays[i]);
                if (remaining < delay)
                {
                    return i;
                }
                remaining -= delay;
            }
            return Math.Max(0, Delays.Length - 1);
        }

        private void ShowFrame(BitmapFrame frame, double fadeMs)
        {
            // Any new frame invalidates the completion callback of an older
            // fade, so it cannot later clear a layer that is visible again.
            int id = ++transitionId;

            // Make sure the outgoing frame is fully opaque before the next
            // cross-fade starts. Otherwise a frame that arrives while the
            // previous fade is still running would blend three images at once.
            Image previous = Layers[topIndex];
            previous.BeginAnimation(UIElement.OpacityProperty, null);
            previous.Opacity = 1;

            int incoming = 1 - topIndex;
            Image image = Layers[incoming];

            image.BeginAnimation(UIElement.OpacityProperty, null);
            image.Source = frame;
            Panel.SetZIndex(image, ++zCounter);

            if (fadeMs <= 1)
            {
                image.Opacity = 1;
                // No blend needed: drop the old frame, so transparency in the
                // new GIF frame cannot reveal a stale "ghost" underneath.
                previous.Opacity = 0;
                previous.Source = null;
            }
            else
            {
                Image outgoing = previous;
                image.Opacity = 0;
                DoubleAnimation animation = new DoubleAnimation();
                animation.From = 0;
                animation.To = 1;
                animation.Duration = new Duration(TimeSpan.FromMilliseconds(fadeMs));
                QuadraticEase ease = new QuadraticEase();
                ease.EasingMode = EasingMode.EaseOut;
                animation.EasingFunction = ease;
                animation.Completed += delegate
                {
                    // Only remove the layer if no newer fade has started, so
                    // we never clear the frame that is currently visible.
                    if (id == transitionId)
                    {
                        outgoing.BeginAnimation(UIElement.OpacityProperty, null);
                        outgoing.Opacity = 0;
                        outgoing.Source = null;
                    }
                };
                image.BeginAnimation(UIElement.OpacityProperty, animation);
            }

            topIndex = incoming;
        }

        public void FinishTransition()
        {
            foreach (Image image in Layers)
            {
                image.BeginAnimation(UIElement.OpacityProperty, null);
                image.Opacity = 1;
            }
        }
    }

    public sealed class ColonWidget
    {
        public Canvas Canvas;
        public System.Windows.Shapes.Ellipse Glow1;
        public System.Windows.Shapes.Ellipse Glow2;
        public System.Windows.Shapes.Ellipse Core1;
        public System.Windows.Shapes.Ellipse Core2;

        public ColonWidget()
        {
            Canvas = new Canvas();
            Canvas.IsHitTestVisible = false;

            Brush glowFill = Solid(26, 237, 240, 255);
            Brush coreFill = Solid(242, 245, 247, 255);

            Glow1 = new System.Windows.Shapes.Ellipse();
            Glow2 = new System.Windows.Shapes.Ellipse();
            Core1 = new System.Windows.Shapes.Ellipse();
            Core2 = new System.Windows.Shapes.Ellipse();
            Glow1.Fill = glowFill;
            Glow2.Fill = glowFill;
            Core1.Fill = coreFill;
            Core2.Fill = coreFill;

            Canvas.Children.Add(Glow1);
            Canvas.Children.Add(Glow2);
            Canvas.Children.Add(Core1);
            Canvas.Children.Add(Core2);
        }

        private static Brush Solid(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public void SetSize(double width, double height)
        {
            Canvas.Width = width;
            Canvas.Height = height;

            double radius = Math.Min(width * 0.30, height * 0.045);
            double cx = width / 2.0;
            double y1 = height * 0.37;
            double y2 = height * 0.63;

            SetEllipse(Glow1, cx, y1, radius * 2.2);
            SetEllipse(Glow2, cx, y2, radius * 2.2);
            SetEllipse(Core1, cx, y1, radius);
            SetEllipse(Core2, cx, y2, radius);
        }

        private static void SetEllipse(System.Windows.Shapes.Ellipse ellipse, double cx, double cy, double radius)
        {
            ellipse.Width = radius * 2;
            ellipse.Height = radius * 2;
            Canvas.SetLeft(ellipse, cx - radius);
            Canvas.SetTop(ellipse, cy - radius);
        }
    }

    public sealed class PreviewInfo
    {
        public int Width;
        public int Height;
    }

    public sealed class ClockApp
    {
        private static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        private static readonly string AssetsDir = Path.Combine(Root, "assets\\source");
        private static readonly string SettingsPath = Path.Combine(Root, "settings.json");

        private Settings settings;
        private Dictionary<string, DigitAsset> assets;
        private Window window;
        private Border panel;
        private StackPanel stack;
        private StackPanel row;
        private TextBlock dateLabel;
        private List<DigitState> digits = new List<DigitState>();
        private List<ColonWidget> colons = new List<ColonWidget>();
        private ContextMenu menu;
        private WinForms.NotifyIcon tray;
        private Drawing.Icon trayIcon;
        private DispatcherTimer clockTimer;
        private DispatcherTimer animTimer;
        private DispatcherTimer autoCloseTimer;
        private DispatcherTimer openSettingsTimer;
        private DateTime lastAnimTick;
        private bool dragging;
        private int lastSecond = -1;
        private double lastColonTarget = -1.0;
        private double digitHeight = 100;
        private double gap = 8;
        private double sourceAspect = 0.45;

        private bool noSave;
        private int autoCloseMs;
        private bool openSettings;

        private MenuItem checkSeconds;
        private MenuItem checkDate;
        private MenuItem checkBlink;
        private MenuItem checkBackdrop;
        private MenuItem checkTopmost;
        private List<MenuItem> formatItems = new List<MenuItem>();
        private List<MenuItem> sizeItems = new List<MenuItem>();
        private List<MenuItem> animationItems = new List<MenuItem>();

        private static readonly double[] AnimSpeeds = new double[] { 0.0, 0.25, 0.5, 0.75, 1.0, 1.5 };
        private static readonly string[] AnimLabels = new string[]
        {
            "Без анимации", "Очень медленная", "Спокойная", "Средняя", "Обычная", "Быстрая"
        };

        private Window settingsWindow;
        private CheckBox cbAuto;
        private CheckBox cbSeconds;
        private CheckBox cbDate;
        private CheckBox cbBlink;
        private CheckBox cbBackdrop;
        private CheckBox cbTopmost;
        private Slider slider;
        private TextBlock sizeLabel;
        private ComboBox cbFormat;
        private ComboBox cbAnimation;
        private bool settingsSyncing;

        public ClockApp()
        {
            settings = Settings.Load(SettingsPath);
            assets = LoadAssets();
            BuildUi();
            ApplySizes();
            UpdateClock(true, null);
        }

        public static string ErrorLogPath
        {
            get { return Path.Combine(Root, "error.log"); }
        }

        public static void WriteError(Exception ex)
        {
            try
            {
                string text = DateTime.Now.ToString("o") + Environment.NewLine
                    + ex.ToString() + Environment.NewLine;
                File.WriteAllText(ErrorLogPath, text, new UTF8Encoding(false));
            }
            catch
            {
                // Diagnostics must never crash the clock.
            }
        }

        // -------------------------------------------------------------------
        // Assets: decode the original animated GIF digits, keeping delays
        // -------------------------------------------------------------------
        private Dictionary<string, DigitAsset> LoadAssets()
        {
            if (!Directory.Exists(AssetsDir))
            {
                throw new DirectoryNotFoundException("Assets folder not found: " + AssetsDir);
            }

            Dictionary<string, DigitAsset> result = new Dictionary<string, DigitAsset>();
            for (int d = 0; d <= 9; d++)
            {
                string path = Path.Combine(AssetsDir, d + ".gif");
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException("Missing GIF: " + path);
                }

                byte[] bytes = File.ReadAllBytes(path);
                using (MemoryStream stream = new MemoryStream(bytes))
                {
                    GifBitmapDecoder decoder = new GifBitmapDecoder(
                        stream,
                        BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);

                    List<BitmapFrame> frames = new List<BitmapFrame>();
                    List<int> delays = new List<int>();

                    foreach (BitmapFrame frame in decoder.Frames)
                    {
                        int delayMs = 100;
                        BitmapMetadata metadata = frame.Metadata as BitmapMetadata;
                        if (metadata != null && metadata.ContainsQuery("/grctlext/Delay"))
                        {
                            // GIF frame delay is stored in hundredths of a second.
                            delayMs = Convert.ToInt32(metadata.GetQuery("/grctlext/Delay")) * 10;
                        }
                        if (delayMs <= 0)
                        {
                            delayMs = 100;
                        }

                        frame.Freeze();
                        frames.Add(frame);
                        delays.Add(Math.Max(20, delayMs));
                    }

                    if (d == 0 && frames.Count > 0)
                    {
                        sourceAspect = (double)frames[0].PixelWidth / (double)frames[0].PixelHeight;
                    }

                    DigitAsset asset = new DigitAsset();
                    asset.Frames = frames.ToArray();
                    asset.Delays = delays.ToArray();
                    result.Add(d.ToString(CultureInfo.InvariantCulture), asset);
                }
            }
            return result;
        }

        // -------------------------------------------------------------------
        // WPF helpers
        // -------------------------------------------------------------------
        internal static Brush Solid(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        private static void AnimateOpacity(Canvas canvas, double to)
        {
            DoubleAnimation anim = new DoubleAnimation();
            anim.To = to;
            anim.Duration = new Duration(TimeSpan.FromMilliseconds(220));
            QuadraticEase ease = new QuadraticEase();
            ease.EasingMode = EasingMode.EaseInOut;
            anim.EasingFunction = ease;
            canvas.BeginAnimation(UIElement.OpacityProperty, anim);
        }

        // -------------------------------------------------------------------
        // Main window
        // -------------------------------------------------------------------
        private void BuildUi()
        {
            window = new Window();
            window.Title = "MoeClock";
            window.WindowStyle = WindowStyle.None;
            window.AllowsTransparency = true;
            window.Background = Brushes.Transparent;
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.ResizeMode = ResizeMode.NoResize;
            window.SizeToContent = SizeToContent.WidthAndHeight;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Topmost = settings.alwaysOnTop;
            window.UseLayoutRounding = true;
            window.SnapsToDevicePixels = true;

            panel = new Border();
            panel.Background = Brushes.Transparent;
            panel.SnapsToDevicePixels = true;
            window.Content = panel;

            stack = new StackPanel();
            stack.Orientation = Orientation.Vertical;
            panel.Child = stack;

            row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(row);

            for (int i = 0; i < 6; i++)
            {
                digits.Add(new DigitState());
            }

            ColonWidget colon1 = new ColonWidget();
            ColonWidget colon2 = new ColonWidget();
            colons.Add(colon1);
            colons.Add(colon2);

            // d0 d1 : d2 d3 : d4 d5
            row.Children.Add(digits[0].Visual);
            row.Children.Add(digits[1].Visual);
            row.Children.Add(colon1.Canvas);
            row.Children.Add(digits[2].Visual);
            row.Children.Add(digits[3].Visual);
            row.Children.Add(colon2.Canvas);
            row.Children.Add(digits[4].Visual);
            row.Children.Add(digits[5].Visual);

            dateLabel = new TextBlock();
            dateLabel.HorizontalAlignment = HorizontalAlignment.Center;
            dateLabel.TextAlignment = TextAlignment.Center;
            dateLabel.Foreground = Solid(199, 255, 255, 255);
            dateLabel.FontWeight = FontWeights.Medium;
            dateLabel.IsHitTestVisible = false;
            stack.Children.Add(dateLabel);

            menu = BuildMenu();
            panel.ContextMenu = menu;

            panel.MouseLeftButtonDown += PanelMouseDown;

            window.SourceInitialized += delegate { HideFromAltTab(window); };
            window.Loaded += WindowLoaded;
            window.Closed += WindowClosed;
        }

        private void PanelMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (dragging)
            {
                return;
            }

            dragging = true;
            try
            {
                window.DragMove();
            }
            catch
            {
                // DragMove throws if the button was already released.
            }
            dragging = false;

            settings.x = (int)Math.Round(window.Left);
            settings.y = (int)Math.Round(window.Top);
            settings.hasPosition = true;
            SaveSettings();
        }

        private static void HideFromAltTab(Window target)
        {
            try
            {
                WindowInteropHelper helper = new WindowInteropHelper(target);
                IntPtr handle = helper.Handle;
                int exStyle = Native.GetWindowLong(handle, -20);
                Native.SetWindowLong(handle, -20, exStyle | 0x00000080);
            }
            catch
            {
                // Hiding from Alt-Tab is cosmetic; ignore failures.
            }
        }

        private void SaveSettings()
        {
            if (noSave)
            {
                return;
            }
            try
            {
                settings.Save(SettingsPath);
            }
            catch
            {
                // Persisting settings must never crash the clock.
            }
        }

        // -------------------------------------------------------------------
        // Context menu
        // -------------------------------------------------------------------
        private ContextMenu BuildMenu()
        {
            ContextMenu result = new ContextMenu();

            checkSeconds = CheckItem("Показывать секунды", "showSeconds", settings.showSeconds);
            checkDate = CheckItem("Показывать дату", "showDate", settings.showDate);
            checkBlink = CheckItem("Мигать двоеточием", "blinkColon", settings.blinkColon);
            checkBackdrop = CheckItem("Фоновая подложка", "showBackdrop", settings.showBackdrop);
            checkTopmost = CheckItem("Поверх других окон", "alwaysOnTop", settings.alwaysOnTop);

            result.Items.Add(checkSeconds);
            result.Items.Add(checkDate);
            result.Items.Add(checkBlink);
            result.Items.Add(checkBackdrop);
            result.Items.Add(checkTopmost);
            result.Items.Add(new Separator());

            MenuItem formatMenu = new MenuItem();
            formatMenu.Header = "Формат времени";
            formatMenu.Items.Add(FormatItem("Как в системе", "system"));
            formatMenu.Items.Add(FormatItem("24 часа", "24h"));
            formatMenu.Items.Add(FormatItem("12 часов", "12h"));
            result.Items.Add(formatMenu);

            MenuItem sizeMenu = new MenuItem();
            sizeMenu.Header = "Размер часов";
            sizeMenu.Items.Add(SizeItem("Авто (по экрану)", 0));
            sizeMenu.Items.Add(new Separator());
            int[] presets = new int[] { 80, 100, 120, 150, 180, 220, 260, 300 };
            foreach (int preset in presets)
            {
                sizeMenu.Items.Add(SizeItem(preset + " px", preset));
            }
            result.Items.Add(sizeMenu);

            MenuItem animMenu = new MenuItem();
            animMenu.Header = "Скорость анимации";
            for (int i = 0; i < AnimSpeeds.Length; i++)
            {
                animMenu.Items.Add(AnimationItem(AnimLabels[i], AnimSpeeds[i]));
            }
            result.Items.Add(animMenu);

            MenuItem settingsItem = new MenuItem();
            settingsItem.Header = "Настройки…";
            settingsItem.Click += delegate { OpenSettingsWindow(); };
            result.Items.Add(settingsItem);

            result.Items.Add(new Separator());

            MenuItem reset = new MenuItem();
            reset.Header = "Сбросить положение";
            reset.Click += delegate
            {
                settings.hasPosition = false;
                settings.x = -1;
                settings.y = -1;
                SaveSettings();
                PlaceWindow(0, 0);
            };
            result.Items.Add(reset);

            MenuItem exit = new MenuItem();
            exit.Header = "Выход";
            exit.Click += delegate { window.Close(); };
            result.Items.Add(exit);

            result.Opened += delegate { SyncMenuChecks(); };
            return result;
        }

        private MenuItem CheckItem(string header, string key, bool value)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.IsCheckable = true;
            item.IsChecked = value;
            item.Tag = key;
            item.Click += MenuCheckClicked;
            return item;
        }

        private MenuItem FormatItem(string header, string value)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.IsCheckable = true;
            item.Tag = "clockFormat";
            item.CommandParameter = value;
            item.Click += delegate { SetClockFormat((string)item.CommandParameter); };
            formatItems.Add(item);
            return item;
        }

        private MenuItem SizeItem(string header, int value)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.IsCheckable = true;
            item.Tag = "clockSize";
            item.CommandParameter = value;
            item.Click += delegate { SetClockSize((int)item.CommandParameter); };
            sizeItems.Add(item);
            return item;
        }

        private MenuItem AnimationItem(string header, double value)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            item.IsCheckable = true;
            item.Tag = "animationSpeed";
            item.CommandParameter = value;
            item.Click += delegate { SetAnimationSpeed((double)item.CommandParameter); };
            animationItems.Add(item);
            return item;
        }

        private void MenuCheckClicked(object sender, RoutedEventArgs e)
        {
            MenuItem item = (MenuItem)sender;
            string key = (string)item.Tag;
            settings.SetBool(key, item.IsChecked);
            SaveSettings();
            ApplySettingKey(key);
            SyncMenuChecks();
            UpdateSettingsWindow();
        }

        private void SyncMenuChecks()
        {
            if (checkSeconds == null)
            {
                return;
            }

            checkSeconds.IsChecked = settings.showSeconds;
            checkDate.IsChecked = settings.showDate;
            checkBlink.IsChecked = settings.blinkColon;
            checkBackdrop.IsChecked = settings.showBackdrop;
            checkTopmost.IsChecked = settings.alwaysOnTop;

            foreach (MenuItem item in sizeItems)
            {
                item.IsChecked = (int)item.CommandParameter == settings.clockSize;
            }
            foreach (MenuItem item in formatItems)
            {
                item.IsChecked = (string)item.CommandParameter == settings.clockFormat;
            }
            foreach (MenuItem item in animationItems)
            {
                item.IsChecked = Math.Abs((double)item.CommandParameter - settings.animationSpeed) < 0.001;
            }
        }

        private void ApplySettingKey(string key)
        {
            switch (key)
            {
                case "showSeconds":
                    ApplySizes();
                    UpdateClock(true, null);
                    break;
                case "showDate":
                case "blinkColon":
                    UpdateClock(true, null);
                    break;
                case "showBackdrop":
                    ApplyPanelStyle();
                    UpdateWindowFrame();
                    break;
                case "alwaysOnTop":
                    window.Topmost = settings.alwaysOnTop;
                    break;
                case "animationSpeed":
                    // The shared loop reads the speed on every tick.
                    break;
                default:
                    UpdateWindowFrame();
                    break;
            }
        }

        public void SetClockSize(int size)
        {
            size = Math.Max(0, Math.Min(600, size));
            if (size > 0 && size < 60)
            {
                size = 60;
            }
            settings.clockSize = size;
            SaveSettings();
            ApplySizes();
            UpdateClock(true, null);
            SyncMenuChecks();
            UpdateSettingsWindow();
        }

        public void SetClockFormat(string value)
        {
            if (value != "24h" && value != "12h")
            {
                value = "system";
            }
            settings.clockFormat = value;
            SaveSettings();
            UpdateClock(true, null);
            SyncMenuChecks();
            UpdateSettingsWindow();
        }

        public void SetAnimationSpeed(double value)
        {
            if (value < 0.0)
            {
                value = 0.0;
            }
            if (value > 2.0)
            {
                value = 2.0;
            }
            settings.animationSpeed = value;
            SaveSettings();
            SyncMenuChecks();
            UpdateSettingsWindow();
        }

        // -------------------------------------------------------------------
        // Layout / styling
        // -------------------------------------------------------------------
        private void ApplyPanelStyle()
        {
            if (settings.showBackdrop)
            {
                panel.Background = Solid(184, 16, 14, 24);
                panel.BorderBrush = Solid(26, 255, 255, 255);
                panel.BorderThickness = new Thickness(1);
            }
            else
            {
                panel.Background = Brushes.Transparent;
                panel.BorderBrush = null;
                panel.BorderThickness = new Thickness(0);
            }
        }

        private void UpdateRowMargins()
        {
            double margin = gap;
            bool first = true;
            foreach (UIElement child in row.Children)
            {
                if (child.Visibility != Visibility.Visible)
                {
                    continue;
                }
                if (first)
                {
                    child.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(0));
                    first = false;
                }
                else
                {
                    child.SetCurrentValue(FrameworkElement.MarginProperty, new Thickness(margin, 0, 0, 0));
                }
            }
        }

        private void ApplySizes()
        {
            double clockSize = settings.clockSize;
            double height;

            if (clockSize > 0)
            {
                // Explicit size chosen by the user: digit height in pixels.
                height = clockSize;
            }
            else
            {
                // Automatic size, as in the original extension.
                Rect workArea = SystemParameters.WorkArea;
                double baseSize = Math.Min(230.0, Math.Max(96.0, workArea.Height * 0.16));
                double factor = settings.showSeconds ? 0.82 : 1.0;
                height = Math.Round(baseSize * factor);
            }
            if (height < 60)
            {
                height = 60;
            }
            if (height > 600)
            {
                height = 600;
            }

            double newGap = Math.Max(4, Math.Round(height * 0.08));
            double colonWidth = Math.Max(14, Math.Round(height * 0.24));
            // Exact (fractional) width from the GIF aspect ratio. Together with
            // Stretch=Uniform this guarantees the digit is never distorted.
            double digitWidth = height * sourceAspect;

            digitHeight = height;
            gap = newGap;

            foreach (DigitState digit in digits)
            {
                digit.SetSize(digitWidth, height);
            }
            foreach (ColonWidget colon in colons)
            {
                colon.SetSize(colonWidth, height);
            }

            dateLabel.FontSize = Math.Max(12, Math.Round(height * 0.105));
            dateLabel.Margin = new Thickness(0, Math.Max(4, Math.Round(height * 0.055)), 0, 0);

            double padY = Math.Round(height * 0.14);
            double padX = Math.Round(height * 0.20);
            panel.Padding = new Thickness(padX, padY, padX, padY);
            panel.CornerRadius = new CornerRadius(Math.Min(26, Math.Round(height * 0.16)));

            ApplyPanelStyle();
            UpdateRowMargins();
        }

        private void SetDigitValue(DigitState digit, string value)
        {
            if (digit.Value == value)
            {
                return;
            }

            DigitAsset asset;
            if (!assets.TryGetValue(value, out asset))
            {
                return;
            }

            digit.Value = value;
            digit.ApplyAsset(asset, true);
        }

        private void SetDigitActive(DigitState digit, bool active)
        {
            if (digit.Active == active)
            {
                return;
            }

            digit.SetActive(active);
        }

        // -------------------------------------------------------------------
        // Clock logic (mirrors the original extension.js)
        // -------------------------------------------------------------------
        private static string SystemFormat()
        {
            string pattern = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern;
            return pattern.IndexOf('H') >= 0 ? "24h" : "12h";
        }

        private string EffectiveFormat()
        {
            if (settings.clockFormat != "system")
            {
                return settings.clockFormat;
            }
            return SystemFormat();
        }

        private static string Capitalize(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }
            CultureInfo culture = CultureInfo.CurrentCulture;
            if (text.Length == 1)
            {
                return text.ToUpper(culture);
            }
            return text.Substring(0, 1).ToUpper(culture) + text.Substring(1);
        }

        private void UpdateDateText(DateTime now, string meridiem)
        {
            CultureInfo culture = CultureInfo.CurrentCulture;
            string dateText = "";

            if (settings.showDate)
            {
                string weekday = now.ToString("dddd", culture);
                string monthDay = now.ToString(culture.DateTimeFormat.MonthDayPattern, culture);
                dateText = Capitalize(weekday + ", " + monthDay);
            }

            string text = dateText;
            if (!string.IsNullOrEmpty(meridiem))
            {
                if (!string.IsNullOrEmpty(text))
                {
                    text = text + " · " + meridiem;
                }
                else
                {
                    text = meridiem;
                }
            }

            if (dateLabel.Text != text)
            {
                dateLabel.Text = text;
            }
            dateLabel.Visibility = string.IsNullOrEmpty(text)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        private void UpdateColonBlink(int second, bool force)
        {
            if (colons.Count == 0)
            {
                return;
            }

            if (!settings.blinkColon)
            {
                if (!force && lastColonTarget >= 0 &&
                    Math.Abs(lastColonTarget - 1.0) < 0.01)
                {
                    return;
                }
                lastColonTarget = 1.0;
                foreach (ColonWidget colon in colons)
                {
                    colon.Canvas.BeginAnimation(UIElement.OpacityProperty, null);
                    colon.Canvas.Opacity = 1.0;
                }
                return;
            }

            double target = (second % 2 != 0) ? 90.0 / 255.0 : 1.0;
            if (!force && lastColonTarget >= 0 &&
                Math.Abs(lastColonTarget - target) < 0.01)
            {
                return;
            }

            lastColonTarget = target;
            foreach (ColonWidget colon in colons)
            {
                AnimateOpacity(colon.Canvas, target);
            }
        }

        private void UpdateClock(bool force, DateTime? nowValue)
        {
            if (window == null)
            {
                return;
            }

            DateTime now = nowValue.HasValue ? nowValue.Value : DateTime.Now;
            if (!force && now.Second == lastSecond)
            {
                return;
            }
            lastSecond = now.Second;

            string format = EffectiveFormat();
            int displayHour = now.Hour;
            string meridiem = "";
            if (format == "12h")
            {
                displayHour = now.Hour % 12;
                if (displayHour == 0)
                {
                    displayHour = 12;
                }
                meridiem = now.ToString("tt", CultureInfo.CurrentCulture);
            }

            string hours = displayHour.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0');
            string minutes = now.Minute.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0');
            string seconds = now.Second.ToString(CultureInfo.InvariantCulture).PadLeft(2, '0');

            SetDigitValue(digits[0], hours.Substring(0, 1));
            SetDigitValue(digits[1], hours.Substring(1, 1));
            SetDigitValue(digits[2], minutes.Substring(0, 1));
            SetDigitValue(digits[3], minutes.Substring(1, 1));

            bool blankHourTens = format == "12h" && displayHour < 10;
            SetDigitActive(digits[0], !blankHourTens);
            SetDigitActive(digits[1], true);
            SetDigitActive(digits[2], true);
            SetDigitActive(digits[3], true);
            digits[0].Visual.Visibility = blankHourTens ? Visibility.Collapsed : Visibility.Visible;

            if (settings.showSeconds)
            {
                SetDigitValue(digits[4], seconds.Substring(0, 1));
                SetDigitValue(digits[5], seconds.Substring(1, 1));
                SetDigitActive(digits[4], true);
                SetDigitActive(digits[5], true);
                colons[1].Canvas.Visibility = Visibility.Visible;
                digits[4].Visual.Visibility = Visibility.Visible;
                digits[5].Visual.Visibility = Visibility.Visible;
            }
            else
            {
                SetDigitActive(digits[4], false);
                SetDigitActive(digits[5], false);
                colons[1].Canvas.Visibility = Visibility.Collapsed;
                digits[4].Visual.Visibility = Visibility.Collapsed;
                digits[5].Visual.Visibility = Visibility.Collapsed;
            }

            UpdateDateText(now, meridiem);
            UpdateRowMargins();
            UpdateColonBlink(now.Second, force);
            UpdateWindowFrame();
        }

        // -------------------------------------------------------------------
        // Window sizing / placement
        // -------------------------------------------------------------------
        private void UpdateWindowFrame()
        {
            if (window == null || dragging)
            {
                return;
            }

            try
            {
                window.UpdateLayout();
            }
            catch
            {
            }

            double width = window.ActualWidth;
            double height = window.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                Size infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
                panel.Measure(infinite);
                width = panel.DesiredSize.Width;
                height = panel.DesiredSize.Height;
            }
            PlaceWindow(width, height);
        }

        private void PlaceWindow(double width, double height)
        {
            if (window == null)
            {
                return;
            }

            Size infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);

            if (width <= 0)
            {
                width = window.ActualWidth;
                if (width <= 0)
                {
                    panel.Measure(infinite);
                    width = panel.DesiredSize.Width;
                }
            }
            if (height <= 0)
            {
                height = window.ActualHeight;
                if (height <= 0)
                {
                    panel.Measure(infinite);
                    height = panel.DesiredSize.Height;
                }
            }

            Rect workArea = SystemParameters.WorkArea;
            double x;
            double y;

            if (!settings.hasPosition)
            {
                x = workArea.Left + (workArea.Width - width) / 2.0;
                y = workArea.Top + (workArea.Height - height) / 2.0;
            }
            else
            {
                x = settings.x;
                y = settings.y;
            }

            // Keep the widget inside the whole virtual desktop, so it can live
            // on a secondary monitor placed to the left of / above the primary.
            double left = SystemParameters.VirtualScreenLeft;
            double top = SystemParameters.VirtualScreenTop;
            double right = left + SystemParameters.VirtualScreenWidth;
            double bottom = top + SystemParameters.VirtualScreenHeight;

            if (x < left)
            {
                x = left;
            }
            if (y < top)
            {
                y = top;
            }
            if (x + width > right)
            {
                x = right - width;
            }
            if (y + height > bottom)
            {
                y = bottom - height;
            }

            double newLeft = Math.Round(x);
            double newTop = Math.Round(y);
            if (Math.Abs(window.Left - newLeft) > 0.01)
            {
                window.Left = newLeft;
            }
            if (Math.Abs(window.Top - newTop) > 0.01)
            {
                window.Top = newTop;
            }
        }

        // -------------------------------------------------------------------
        // Startup / shutdown
        // -------------------------------------------------------------------
        private void WindowLoaded(object sender, RoutedEventArgs e)
        {
            window.UpdateLayout();
            PlaceWindow(0, 0);

            clockTimer = new DispatcherTimer();
            clockTimer.Interval = TimeSpan.FromMilliseconds(200);
            clockTimer.Tick += delegate { UpdateClock(false, null); };
            clockTimer.Start();

            // One shared animation loop for all six digits. Driving the digits
            // from a single clock keeps them in sync, avoids six independent
            // timers fighting for the dispatcher, and lets the phase advance
            // from real elapsed time instead of accumulating timer drift.
            animTimer = new DispatcherTimer(DispatcherPriority.Render);
            animTimer.Interval = TimeSpan.FromMilliseconds(40);
            lastAnimTick = DateTime.UtcNow;
            animTimer.Tick += delegate { AnimateDigits(); };
            animTimer.Start();

            if (openSettings)
            {
                openSettingsTimer = new DispatcherTimer();
                openSettingsTimer.Interval = TimeSpan.FromMilliseconds(400);
                openSettingsTimer.Tick += delegate
                {
                    openSettingsTimer.Stop();
                    OpenSettingsWindow();
                };
                openSettingsTimer.Start();
            }

            if (autoCloseMs > 0)
            {
                autoCloseTimer = new DispatcherTimer();
                autoCloseTimer.Interval = TimeSpan.FromMilliseconds(autoCloseMs);
                autoCloseTimer.Tick += delegate
                {
                    autoCloseTimer.Stop();
                    window.Close();
                };
                autoCloseTimer.Start();
            }
        }

        private void AnimateDigits()
        {
            DateTime now = DateTime.UtcNow;
            double delta = (now - lastAnimTick).TotalMilliseconds;
            lastAnimTick = now;

            // Recover gracefully from sleep/hibernate or a stalled dispatcher
            // instead of jumping through a burst of frames.
            if (delta <= 0 || delta > 1000)
            {
                delta = 40;
            }

            double speed = settings.animationSpeed;
            if (speed <= 0)
            {
                return;
            }

            for (int i = 0; i < digits.Count; i++)
            {
                digits[i].Step(delta, speed);
            }
        }

        private void WindowClosed(object sender, EventArgs e)
        {
            try
            {
                if (clockTimer != null)
                {
                    clockTimer.Stop();
                }
                if (animTimer != null)
                {
                    animTimer.Stop();
                }
                if (autoCloseTimer != null)
                {
                    autoCloseTimer.Stop();
                }
                if (openSettingsTimer != null)
                {
                    openSettingsTimer.Stop();
                }
            }
            catch
            {
            }

            if (settingsWindow != null)
            {
                try
                {
                    settingsWindow.Close();
                }
                catch
                {
                }
            }

            if (tray != null)
            {
                try
                {
                    tray.Visible = false;
                    tray.Dispose();
                }
                catch
                {
                }
            }
            if (trayIcon != null)
            {
                try
                {
                    trayIcon.Dispose();
                }
                catch
                {
                }
            }

            SaveSettings();
        }

        // -------------------------------------------------------------------
        // Settings window
        // -------------------------------------------------------------------
        private void UpdateSizeLabel()
        {
            if (sizeLabel != null)
            {
                sizeLabel.Text = "Высота цифр: " + (int)Math.Round(digitHeight) + " px";
            }
        }

        private CheckBox AddSettingsCheck(StackPanel parent, string header, string key)
        {
            CheckBox box = new CheckBox();
            box.Content = header;
            box.IsChecked = settings.GetBool(key);
            box.Margin = new Thickness(0, 5, 0, 0);
            box.Tag = key;
            box.Click += SettingsCheckClicked;
            parent.Children.Add(box);
            return box;
        }

        private void SettingsCheckClicked(object sender, RoutedEventArgs e)
        {
            if (settingsSyncing)
            {
                return;
            }

            CheckBox box = (CheckBox)sender;
            string key = (string)box.Tag;
            settings.SetBool(key, box.IsChecked == true);
            SaveSettings();
            ApplySettingKey(key);
            SyncMenuChecks();
            UpdateSettingsWindow();
        }

        private void UpdateSettingsWindow()
        {
            if (settingsWindow == null)
            {
                return;
            }

            settingsSyncing = true;
            try
            {
                bool auto = settings.clockSize <= 0;
                if (cbAuto != null)
                {
                    cbAuto.IsChecked = auto;
                }
                if (slider != null)
                {
                    slider.IsEnabled = !auto;
                    double value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, digitHeight));
                    slider.Value = value;
                }
                if (cbSeconds != null)
                {
                    cbSeconds.IsChecked = settings.showSeconds;
                }
                if (cbDate != null)
                {
                    cbDate.IsChecked = settings.showDate;
                }
                if (cbBlink != null)
                {
                    cbBlink.IsChecked = settings.blinkColon;
                }
                if (cbBackdrop != null)
                {
                    cbBackdrop.IsChecked = settings.showBackdrop;
                }
                if (cbTopmost != null)
                {
                    cbTopmost.IsChecked = settings.alwaysOnTop;
                }
                if (cbFormat != null)
                {
                    string[] values = new string[] { "system", "24h", "12h" };
                    int index = Array.IndexOf(values, settings.clockFormat);
                    if (index < 0)
                    {
                        index = 0;
                    }
                    cbFormat.SelectedIndex = index;
                }
                if (cbAnimation != null)
                {
                    int index = Array.IndexOf(AnimSpeeds, settings.animationSpeed);
                    if (index < 0)
                    {
                        index = 2;
                    }
                    cbAnimation.SelectedIndex = index;
                }
                UpdateSizeLabel();
            }
            finally
            {
                settingsSyncing = false;
            }
        }

        private void OpenSettingsWindow()
        {
            if (settingsWindow != null)
            {
                settingsWindow.Activate();
                return;
            }

            Window win = new Window();
            win.Title = "Настройки MoeClock";
            win.Width = 460;
            win.SizeToContent = SizeToContent.Height;
            win.ResizeMode = ResizeMode.NoResize;
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ShowInTaskbar = false;
            win.Topmost = settings.alwaysOnTop;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(18);
            win.Content = root;

            TextBlock sizeHeader = new TextBlock();
            sizeHeader.Text = "Размер часов";
            sizeHeader.FontWeight = FontWeights.SemiBold;
            sizeHeader.FontSize = 14;
            root.Children.Add(sizeHeader);

            CheckBox auto = new CheckBox();
            auto.Content = "Автоматически (по высоте экрана)";
            auto.Margin = new Thickness(0, 6, 0, 0);
            auto.IsChecked = settings.clockSize <= 0;
            root.Children.Add(auto);

            TextBlock label = new TextBlock();
            label.Margin = new Thickness(0, 8, 0, 2);
            root.Children.Add(label);

            Slider sizeSlider = new Slider();
            sizeSlider.Minimum = 60;
            sizeSlider.Maximum = 360;
            sizeSlider.TickFrequency = 2;
            sizeSlider.IsSnapToTickEnabled = true;
            sizeSlider.Value = digitHeight;
            sizeSlider.IsEnabled = settings.clockSize > 0;
            root.Children.Add(sizeSlider);

            TextBlock displayHeader = new TextBlock();
            displayHeader.Text = "Отображение";
            displayHeader.FontWeight = FontWeights.SemiBold;
            displayHeader.FontSize = 14;
            displayHeader.Margin = new Thickness(0, 18, 0, 0);
            root.Children.Add(displayHeader);

            CheckBox seconds = AddSettingsCheck(root, "Показывать секунды", "showSeconds");
            CheckBox date = AddSettingsCheck(root, "Показывать дату", "showDate");
            CheckBox blink = AddSettingsCheck(root, "Мигать двоеточием", "blinkColon");
            CheckBox backdrop = AddSettingsCheck(root, "Фоновая подложка", "showBackdrop");
            CheckBox topmost = AddSettingsCheck(root, "Поверх других окон", "alwaysOnTop");

            TextBlock formatHeader = new TextBlock();
            formatHeader.Text = "Формат времени";
            formatHeader.Margin = new Thickness(0, 14, 0, 4);
            root.Children.Add(formatHeader);

            ComboBox format = new ComboBox();
            string[] labels = new string[] { "Как в системе", "24 часа", "12 часов" };
            string[] values = new string[] { "system", "24h", "12h" };
            for (int i = 0; i < labels.Length; i++)
            {
                ComboBoxItem entry = new ComboBoxItem();
                entry.Content = labels[i];
                entry.Tag = values[i];
                format.Items.Add(entry);
            }
            root.Children.Add(format);

            TextBlock animHeader = new TextBlock();
            animHeader.Text = "Скорость анимации";
            animHeader.Margin = new Thickness(0, 14, 0, 4);
            root.Children.Add(animHeader);

            ComboBox animation = new ComboBox();
            for (int i = 0; i < AnimLabels.Length; i++)
            {
                ComboBoxItem entry = new ComboBoxItem();
                entry.Content = AnimLabels[i];
                entry.Tag = AnimSpeeds[i];
                animation.Items.Add(entry);
            }
            root.Children.Add(animation);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.Margin = new Thickness(0, 20, 0, 0);
            root.Children.Add(buttons);

            Button reset = new Button();
            reset.Content = "Сбросить положение";
            reset.Padding = new Thickness(10, 4, 10, 4);
            buttons.Children.Add(reset);

            Button close = new Button();
            close.Content = "Закрыть";
            close.Padding = new Thickness(10, 4, 10, 4);
            close.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(close);

            settingsWindow = win;
            cbAuto = auto;
            slider = sizeSlider;
            sizeLabel = label;
            cbSeconds = seconds;
            cbDate = date;
            cbBlink = blink;
            cbBackdrop = backdrop;
            cbTopmost = topmost;
            cbFormat = format;
            cbAnimation = animation;

            auto.Click += delegate
            {
                if (settingsSyncing)
                {
                    return;
                }
                if (auto.IsChecked == true)
                {
                    SetClockSize(0);
                }
                else
                {
                    SetClockSize((int)Math.Round(sizeSlider.Value));
                }
            };

            sizeSlider.ValueChanged += delegate
            {
                if (settingsSyncing)
                {
                    return;
                }
                SetClockSize((int)Math.Round(sizeSlider.Value));
                UpdateSizeLabel();
            };

            format.SelectionChanged += delegate
            {
                if (settingsSyncing)
                {
                    return;
                }
                ComboBoxItem selected = format.SelectedItem as ComboBoxItem;
                if (selected != null)
                {
                    SetClockFormat((string)selected.Tag);
                }
            };

            animation.SelectionChanged += delegate
            {
                if (settingsSyncing)
                {
                    return;
                }
                ComboBoxItem selected = animation.SelectedItem as ComboBoxItem;
                if (selected != null)
                {
                    SetAnimationSpeed((double)selected.Tag);
                }
            };

            reset.Click += delegate
            {
                settings.hasPosition = false;
                settings.x = -1;
                settings.y = -1;
                SaveSettings();
                PlaceWindow(0, 0);
            };

            close.Click += delegate { win.Close(); };

            win.SourceInitialized += delegate { HideFromAltTab(win); };

            win.Closed += delegate
            {
                settingsWindow = null;
                cbAuto = null;
                slider = null;
                sizeLabel = null;
                cbSeconds = null;
                cbDate = null;
                cbBlink = null;
                cbBackdrop = null;
                cbTopmost = null;
                cbFormat = null;
                cbAnimation = null;
            };

            UpdateSettingsWindow();
            win.Show();
            win.Activate();
        }

        // -------------------------------------------------------------------
        // Tray icon
        // -------------------------------------------------------------------
        private void SetupTray()
        {
            try
            {
                tray = new WinForms.NotifyIcon();
                trayIcon = (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
                tray.Icon = trayIcon;
                tray.Text = "MoeClock";
                tray.Visible = true;

                WinForms.ContextMenuStrip trayMenu = new WinForms.ContextMenuStrip();
                WinForms.ToolStripMenuItem show = (WinForms.ToolStripMenuItem)trayMenu.Items.Add("Показать / скрыть");
                show.Click += delegate { ToggleWindow(); };
                WinForms.ToolStripMenuItem traySettings = (WinForms.ToolStripMenuItem)trayMenu.Items.Add("Настройки…");
                traySettings.Click += delegate { OpenSettingsWindow(); };
                trayMenu.Items.Add(new WinForms.ToolStripSeparator());
                WinForms.ToolStripMenuItem quit = (WinForms.ToolStripMenuItem)trayMenu.Items.Add("Выход");
                quit.Click += delegate { window.Close(); };

                tray.ContextMenuStrip = trayMenu;
                tray.DoubleClick += delegate { ToggleWindow(); };
            }
            catch
            {
                // A tray icon is a convenience only; keep the clock running.
            }
        }

        private void ToggleWindow()
        {
            if (window == null)
            {
                return;
            }

            if (window.Visibility == Visibility.Visible)
            {
                window.Hide();
            }
            else
            {
                window.Show();
                window.Activate();
            }
        }

        // -------------------------------------------------------------------
        // Entry point / self-test
        // -------------------------------------------------------------------
        public void Run(int autoClose, bool showSettings)
        {
            autoCloseMs = autoClose;
            openSettings = showSettings;

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            SetupTray();
            app.Run(window);
        }

        private PreviewInfo RenderPreview(string path)
        {
            Size infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);

            panel.InvalidateMeasure();
            panel.InvalidateArrange();
            panel.Measure(infinite);
            Size desired = panel.DesiredSize;
            int width = (int)Math.Ceiling(desired.Width);
            int height = (int)Math.Ceiling(desired.Height);
            if (width <= 0 || height <= 0)
            {
                return null;
            }

            panel.Arrange(new Rect(0, 0, width, height));
            panel.UpdateLayout();

            RenderTargetBitmap bitmap = new RenderTargetBitmap(
                width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(panel);

            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }

            PreviewInfo info = new PreviewInfo();
            info.Width = width;
            info.Height = height;
            return info;
        }

        public int SelfTest()
        {
            StringBuilder report = new StringBuilder();
            int failures = 0;

            Action<string> log = delegate(string line)
            {
                report.AppendLine(line);
                Console.WriteLine(line);
            };

            Action<string, object, object> check = delegate(string name, object actual, object expected)
            {
                string a = Convert.ToString(actual, CultureInfo.InvariantCulture);
                string e = Convert.ToString(expected, CultureInfo.InvariantCulture);
                if (a == e)
                {
                    log("PASS        : " + name + " = " + a);
                }
                else
                {
                    failures++;
                    log("FAIL        : " + name + " (expected '" + e + "', got '" + a + "')");
                }
            };

            noSave = true;
            // The window is never shown in self-test mode; detach the panel so
            // it can be measured and rendered directly.
            window.Content = null;

            log("root        : " + Root);
            log("apartment   : " + System.Threading.Thread.CurrentThread.GetApartmentState());
            log("assets      : " + AssetsDir);
            log("culture     : " + CultureInfo.CurrentCulture.Name);

            int totalFrames = 0;
            for (int d = 0; d <= 9; d++)
            {
                DigitAsset asset = assets[d.ToString(CultureInfo.InvariantCulture)];
                int cycle = 0;
                foreach (int delay in asset.Delays)
                {
                    cycle += delay;
                }
                log("digit " + d + "     : frames=" + asset.Frames.Length + " cycle=" + cycle + "ms");
                totalFrames += asset.Frames.Length;
            }
            log("total frames: " + totalFrames);

            DateTime fixedTime = new DateTime(2026, 12, 6, 12, 34, 56);

            // Deterministic previews, independent of the user's current size.
            settings.clockSize = 0;
            settings.clockFormat = "24h";
            settings.showSeconds = false;
            ApplySizes();
            UpdateClock(true, fixedTime);
            PreviewInfo info = RenderPreview(Path.Combine(Root, "preview.png"));
            log("preview 1   : 12:34 (no seconds), panel " + info.Width + " x " + info.Height);

            double actualRatio = digits[0].Visual.ActualWidth / digits[0].Visual.ActualHeight;
            check("rendered digit keeps 45:100 ratio", Math.Round(actualRatio, 2), Math.Round(sourceAspect, 2));

            settings.showSeconds = true;
            ApplySizes();
            UpdateClock(true, fixedTime);
            info = RenderPreview(Path.Combine(Root, "preview_seconds.png"));
            log("preview 2   : 12:34:56 (seconds), panel " + info.Width + " x " + info.Height);

            // Functional checks: the right GIF lands in the right slot and the
            // optional parts are shown/hidden as in the original extension.
            settings.clockFormat = "24h";
            settings.showSeconds = false;
            UpdateClock(true, fixedTime);
            string values = digits[0].Value + digits[1].Value + digits[2].Value + digits[3].Value;
            check("24h digits (12:34)", values, "1234");
            check("seconds hidden by default", digits[4].Visual.Visibility, "Collapsed");
            check("second colon hidden", colons[1].Canvas.Visibility, "Collapsed");

            settings.showSeconds = true;
            UpdateClock(true, fixedTime);
            values = digits[0].Value + digits[1].Value + digits[2].Value + digits[3].Value
                + digits[4].Value + digits[5].Value;
            check("digits + seconds (12:34:56)", values, "123456");
            check("seconds visible", digits[4].Visual.Visibility, "Visible");
            check("second colon visible", colons[1].Canvas.Visibility, "Visible");

            settings.clockFormat = "12h";
            DateTime early = new DateTime(2026, 12, 6, 5, 4, 7);
            UpdateClock(true, early);
            check("12h leading hour digit hidden", digits[0].Visual.Visibility, "Collapsed");
            values = digits[1].Value + digits[2].Value + digits[3].Value;
            check("12h digits (05:04 -> 504)", values, "504");

            settings.clockFormat = "24h";
            settings.showSeconds = false;
            UpdateClock(true, fixedTime);

            // Animation: the shared loop advances the phase from elapsed time,
            // so a frame boundary is crossed exactly once per GIF delay.
            DigitState digit = digits[2];
            digit.Active = true;
            digit.Phase = 0;
            digit.FrameIndex = digit.FrameForPhase(0);
            int firstDelay = digit.Delays[0];
            digit.Step(firstDelay + 1, 1.0);
            check("animation frame advanced", digit.FrameIndex, 1);
            check("animation phase advanced", (int)Math.Round(digit.Phase), firstDelay + 1);

            // Colon blink: even seconds fully opaque, odd seconds dimmed.
            settings.blinkColon = true;
            UpdateColonBlink(56, true);
            check("colon opaque on even second", Math.Round(lastColonTarget, 3), 1);
            UpdateColonBlink(55, true);
            check("colon dimmed on odd second", Math.Round(lastColonTarget, 3), Math.Round(90.0 / 255.0, 3));

            // Size: explicit digit height in pixels, aspect ratio preserved.
            SetClockSize(150);
            check("size menu sets digit height", (int)digits[0].Visual.Height, 150);
            check("digit stretch mode is Uniform", digits[0].Layers[0].Stretch, "Uniform");
            double ratio = digits[0].Visual.Width / digits[0].Visual.Height;
            check("digit aspect ratio preserved", Math.Round(ratio, 4), Math.Round(sourceAspect, 4));

            SetClockSize(0);
            check("auto size resets clockSize", settings.clockSize, 0);
            ratio = digits[0].Visual.Width / digits[0].Visual.Height;
            check("auto size still matches aspect", Math.Round(ratio, 4), Math.Round(sourceAspect, 4));

            log("failures    : " + failures);
            noSave = false;

            try
            {
                File.WriteAllText(Path.Combine(Root, "selftest.log"), report.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }

            return failures;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool selfTest = false;
            bool openSettings = false;
            int autoClose = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].ToLowerInvariant();
                switch (arg)
                {
                    case "--selftest":
                        selfTest = true;
                        break;
                    case "--opensettings":
                        openSettings = true;
                        break;
                    case "--autoclose":
                        if (i + 1 < args.Length)
                        {
                            int.TryParse(args[++i], out autoClose);
                        }
                        break;
                }
            }

            try
            {
                Native.SetProcessDPIAware();
            }
            catch
            {
            }

            if (selfTest)
            {
                TryAttachConsole();
            }

            try
            {
                ClockApp app = new ClockApp();
                if (selfTest)
                {
                    return app.SelfTest();
                }

                app.Run(autoClose, openSettings);
                return 0;
            }
            catch (Exception ex)
            {
                ClockApp.WriteError(ex);
                if (!selfTest && autoClose <= 0)
                {
                    try
                    {
                        MessageBox.Show(
                            "MoeClock failed to start:\n\n" + ex.Message + "\n\nSee " + ClockApp.ErrorLogPath,
                            "MoeClock", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    catch
                    {
                    }
                }
                return 1;
            }
        }

        private static void TryAttachConsole()
        {
            try
            {
                if (Native.AttachConsole(-1))
                {
                    StreamWriter writer = new StreamWriter(Console.OpenStandardOutput());
                    writer.AutoFlush = true;
                    Console.SetOut(writer);
                }
            }
            catch
            {
            }
        }
    }
}
