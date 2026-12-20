using System;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace CodexDesktopPet
{
    internal static class Program
    {
        private static Mutex instanceMutex;

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            instanceMutex = new Mutex(true, "Local\\CodexDesktopPet.DesktopPet", out createdNew);
            if (!createdNew)
                return;

            App app = new App();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new PetWindow());
            GC.KeepAlive(instanceMutex);
        }
    }

    internal sealed class App : Application
    {
    }

    internal sealed class PetWindow : Window
    {
        private const string CodexAppId = "OpenAI.Codex_2p2nqsd0c76g0!App";
        private const string StartupValueName = "CodexDesktopPet";

        private readonly Image petImage;
        private readonly ScaleTransform scaleTransform;
        private readonly RotateTransform rotateTransform;
        private readonly TranslateTransform floatTransform;
        private readonly Storyboard idleStoryboard;
        private readonly Forms.NotifyIcon trayIcon;
        private readonly string settingsDirectory;
        private readonly string positionFile;

        private bool animationsPaused;
        private bool shuttingDown;
        private bool navigationRunning;

        internal PetWindow()
        {
            Title = "Codex Desktop Pet";
            Width = 220;
            Height = 205;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;

            settingsDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenAI", "CodexDesktopPet");
            positionFile = Path.Combine(settingsDirectory, "position.txt");

            Grid root = new Grid();
            Content = root;

            petImage = new Image
            {
                Source = LoadEmbeddedPng("CodexDesktopPet.desktop-pet.png"),
                Width = 205,
                Height = 190,
                Stretch = Stretch.Uniform,
                Cursor = Cursors.Hand,
                ToolTip = "轻点启动异世界导航 · 拖动移动 · 右键查看更多"
            };

            scaleTransform = new ScaleTransform(1, 1);
            rotateTransform = new RotateTransform(0);
            floatTransform = new TranslateTransform(0, 0);
            TransformGroup transforms = new TransformGroup();
            transforms.Children.Add(scaleTransform);
            transforms.Children.Add(rotateTransform);
            transforms.Children.Add(floatTransform);
            petImage.RenderTransform = transforms;
            petImage.RenderTransformOrigin = new Point(0.5, 0.5);
            root.Children.Add(petImage);

            petImage.MouseLeftButtonDown += OnPetMouseLeftButtonDown;
            petImage.MouseRightButtonUp += OnPetMouseRightButtonUp;
            MouseWheel += OnMouseWheel;
            Closing += OnWindowClosing;
            Loaded += OnLoaded;

            idleStoryboard = CreateIdleStoryboard();
            trayIcon = CreateTrayIcon();
        }

        private static BitmapImage LoadEmbeddedPng(string resourceName)
        {
            Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
            if (stream == null)
                throw new InvalidOperationException("Missing embedded pet image: " + resourceName);

            using (stream)
            {
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        private Storyboard CreateIdleStoryboard()
        {
            Storyboard storyboard = new Storyboard();

            DoubleAnimation floatAnimation = new DoubleAnimation
            {
                From = -4,
                To = 4,
                Duration = TimeSpan.FromSeconds(1.8),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(floatAnimation, floatTransform);
            Storyboard.SetTargetProperty(floatAnimation, new PropertyPath(TranslateTransform.YProperty));
            storyboard.Children.Add(floatAnimation);

            DoubleAnimation breatheX = new DoubleAnimation
            {
                From = 0.985,
                To = 1.015,
                Duration = TimeSpan.FromSeconds(2.2),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(breatheX, scaleTransform);
            Storyboard.SetTargetProperty(breatheX, new PropertyPath(ScaleTransform.ScaleXProperty));
            storyboard.Children.Add(breatheX);

            DoubleAnimation breatheY = breatheX.Clone();
            Storyboard.SetTarget(breatheY, scaleTransform);
            Storyboard.SetTargetProperty(breatheY, new PropertyPath(ScaleTransform.ScaleYProperty));
            storyboard.Children.Add(breatheY);

            return storyboard;
        }

        private Forms.NotifyIcon CreateTrayIcon()
        {
            Forms.NotifyIcon icon = new Forms.NotifyIcon();
            icon.Text = "Codex 桌面宠物";
            icon.Visible = true;
            icon.Icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("启动异世界导航", null, delegate { Dispatcher.BeginInvoke(new Action(RunNavigationSequence)); });
            menu.Items.Add("显示宠物", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Show();
                    Activate();
                }));
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出桌面宠物", null, delegate
            {
                Dispatcher.BeginInvoke(new Action(ClosePet));
            });
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Show();
                    Activate();
                }));
            };
            return icon;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            LoadPosition();
            idleStoryboard.Begin(this, true);
        }

        private void OnPetMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                double previousLeft = Left;
                double previousTop = Top;
                try
                {
                    DragMove();
                }
                catch (InvalidOperationException)
                {
                }

                if (Math.Abs(Left - previousLeft) < 3 && Math.Abs(Top - previousTop) < 3)
                {
                    PlayHappyAnimation();
                    RunNavigationSequence();
                }
            }
        }

        private void OnPetMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            ContextMenu menu = BuildPetMenu();
            menu.IsOpen = true;
            e.Handled = true;
        }

        private ContextMenu BuildPetMenu()
        {
            ContextMenu menu = new ContextMenu();

            MenuItem openItem = new MenuItem { Header = "启动异世界导航" };
            openItem.Click += delegate { PlayHappyAnimation(); RunNavigationSequence(); };
            menu.Items.Add(openItem);

            MenuItem topmostItem = new MenuItem { Header = "保持在最前", IsCheckable = true, IsChecked = Topmost };
            topmostItem.Click += delegate { Topmost = topmostItem.IsChecked; };
            menu.Items.Add(topmostItem);

            MenuItem animationItem = new MenuItem { Header = "暂停动画", IsCheckable = true, IsChecked = animationsPaused };
            animationItem.Click += delegate { SetAnimationsPaused(animationItem.IsChecked); };
            menu.Items.Add(animationItem);

            MenuItem startupItem = new MenuItem { Header = "随 Windows 启动", IsCheckable = true, IsChecked = IsStartupEnabled() };
            startupItem.Click += delegate { SetStartupEnabled(startupItem.IsChecked); };
            menu.Items.Add(startupItem);

            menu.Items.Add(new Separator());

            MenuItem resetItem = new MenuItem { Header = "回到右下角" };
            resetItem.Click += delegate { MoveToDefaultPosition(); };
            menu.Items.Add(resetItem);

            MenuItem exitItem = new MenuItem { Header = "退出桌面宠物" };
            exitItem.Click += delegate { ClosePet(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double delta = e.Delta > 0 ? 12 : -12;
            double newWidth = Math.Max(110, Math.Min(320, Width + delta));
            double ratio = newWidth / Width;
            Width = newWidth;
            Height = Math.Max(100, Math.Min(300, Height * ratio));
            petImage.Width = Width - 10;
            petImage.Height = Height - 10;
            KeepOnScreen();
        }

        private void PlayHappyAnimation()
        {
            DoubleAnimation wiggle = new DoubleAnimation
            {
                From = -4,
                To = 4,
                Duration = TimeSpan.FromMilliseconds(90),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(3)
            };
            rotateTransform.BeginAnimation(RotateTransform.AngleProperty, wiggle);
        }

        private static void OpenCodex()
        {
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "shell:AppsFolder\\" + CodexAppId,
                    UseShellExecute = true
                };
                Process.Start(startInfo);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开 Codex：" + ex.Message, "Codex 桌面宠物", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RunNavigationSequence()
        {
            if (navigationRunning)
                return;

            navigationRunning = true;
            NavigationOverlay overlay = new NavigationOverlay(delegate
            {
                navigationRunning = false;
                OpenCodex();
            });
            overlay.Show();
            overlay.Activate();
        }

        private void SetAnimationsPaused(bool paused)
        {
            animationsPaused = paused;
            if (paused)
            {
                idleStoryboard.Pause(this);
            }
            else
            {
                idleStoryboard.Resume(this);
            }
        }

        private static bool IsStartupEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                return key != null && key.GetValue(StartupValueName) != null;
        }

        private static void SetStartupEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
            {
                if (key == null)
                    return;

                if (enabled)
                    key.SetValue(StartupValueName, "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                else
                    key.DeleteValue(StartupValueName, false);
            }
        }

        private void LoadPosition()
        {
            try
            {
                if (File.Exists(positionFile))
                {
                    string[] parts = File.ReadAllText(positionFile).Split('|');
                    double left;
                    double top;
                    double width;
                    double height;
                    if (parts.Length == 4 &&
                        double.TryParse(parts[0], out left) &&
                        double.TryParse(parts[1], out top) &&
                        double.TryParse(parts[2], out width) &&
                        double.TryParse(parts[3], out height))
                    {
                        Left = left;
                        Top = top;
                        Width = Math.Max(110, Math.Min(320, width));
                        Height = Math.Max(100, Math.Min(300, height));
                        petImage.Width = Width - 10;
                        petImage.Height = Height - 10;
                        KeepOnScreen();
                        return;
                    }
                }
            }
            catch
            {
            }

            MoveToDefaultPosition();
        }

        private void SavePosition()
        {
            try
            {
                Directory.CreateDirectory(settingsDirectory);
                File.WriteAllText(positionFile,
                    Left.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                    Top.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                    Width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                    Height.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            catch
            {
            }
        }

        private void MoveToDefaultPosition()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 30;
            Top = workArea.Bottom - Height - 50;
        }

        private void KeepOnScreen()
        {
            Rect workArea = SystemParameters.WorkArea;
            if (Left < workArea.Left)
                Left = workArea.Left;
            if (Top < workArea.Top)
                Top = workArea.Top;
            if (Left + Width > workArea.Right)
                Left = workArea.Right - Width;
            if (Top + Height > workArea.Bottom)
                Top = workArea.Bottom - Height;
        }

        private void ClosePet()
        {
            shuttingDown = true;
            Close();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SavePosition();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            if (!shuttingDown)
                shuttingDown = true;
        }
    }

    internal sealed class NavigationOverlay : Window
    {
        private readonly Action completed;
        private readonly NavigationEffectSurface surface;
        private readonly Stopwatch timer = new Stopwatch();
        private SoundPlayer soundPlayer;
        private MemoryStream soundStream;
        private bool finished;

        internal NavigationOverlay(Action completedAction)
        {
            completed = completedAction;
            surface = new NavigationEffectSurface();
            Content = surface;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
            Loaded += OnLoaded;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                    Finish(false);
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            soundStream = new MemoryStream(CreateNavigationSound());
            soundPlayer = new SoundPlayer(soundStream);
            soundPlayer.Play();
            timer.Start();
            CompositionTarget.Rendering += OnRendering;
        }

        private void OnRendering(object sender, EventArgs e)
        {
            double seconds = timer.Elapsed.TotalSeconds;
            surface.Progress = Math.Min(1.0, seconds / 2.35);
            surface.InvalidateVisual();
            if (seconds >= 2.35)
                Finish(true);
        }

        private void Finish(bool openCodex)
        {
            if (finished)
                return;
            finished = true;
            CompositionTarget.Rendering -= OnRendering;
            if (soundPlayer != null)
                soundPlayer.Stop();
            Close();
            if (openCodex && completed != null)
                completed();
        }

        private static byte[] CreateNavigationSound()
        {
            const int sampleRate = 44100;
            const int durationSamples = 88200;
            MemoryStream stream = new MemoryStream();
            BinaryWriter writer = new BinaryWriter(stream);
            writer.Write(new char[] { 'R', 'I', 'F', 'F' });
            writer.Write(36 + durationSamples * 2);
            writer.Write(new char[] { 'W', 'A', 'V', 'E' });
            writer.Write(new char[] { 'f', 'm', 't', ' ' });
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(new char[] { 'd', 'a', 't', 'a' });
            writer.Write(durationSamples * 2);

            Random random = new Random(505);
            for (int i = 0; i < durationSamples; i++)
            {
                double t = i / (double)sampleRate;
                double envelope = Math.Min(1.0, t * 8.0) * Math.Min(1.0, (2.0 - t) * 2.5);
                double sweep = Math.Sin(2.0 * Math.PI * (95.0 * t + 310.0 * t * t));
                double pulse = Math.Sin(2.0 * Math.PI * 44.0 * t) * (0.5 + 0.5 * Math.Sin(2.0 * Math.PI * 7.0 * t));
                double glitch = ((random.NextDouble() * 2.0) - 1.0) * ((i / 420) % 7 == 0 ? 0.32 : 0.035);
                double value = (sweep * 0.46 + pulse * 0.25 + glitch) * envelope;
                value = Math.Max(-1.0, Math.Min(1.0, value));
                writer.Write((short)(value * 18000));
            }
            writer.Flush();
            return stream.ToArray();
        }
    }

    internal sealed class NavigationEffectSurface : FrameworkElement
    {
        internal double Progress { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth;
            double h = ActualHeight;
            if (w <= 0 || h <= 0)
                return;

            double p = Progress;
            double fadeIn = Math.Min(1.0, p / 0.10);
            double fadeOut = p > 0.82 ? Math.Max(0.0, (1.0 - p) / 0.18) : 1.0;
            byte alpha = (byte)(235 * fadeIn * fadeOut);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(alpha, 4, 3, 6)), null, new Rect(0, 0, w, h));

            Point center = new Point(w * 0.5, h * 0.5);
            double pulse = 0.5 + 0.5 * Math.Sin(p * Math.PI * 18.0);
            for (int i = 0; i < 8; i++)
            {
                double phase = (p * 3.2 + i / 8.0) % 1.0;
                double radius = phase * Math.Max(w, h) * 0.72;
                byte ringAlpha = (byte)(210 * (1.0 - phase) * fadeOut);
                Pen pen = new Pen(new SolidColorBrush(Color.FromArgb(ringAlpha, 245, 18, 45)), 3.0 + pulse * 5.0);
                dc.DrawEllipse(null, pen, center, radius, radius * 0.48);
            }

            for (int i = 0; i < 14; i++)
            {
                double y = ((i * 83.0 + p * h * 1.8) % (h + 160.0)) - 80.0;
                double offset = Math.Sin(i * 2.1 + p * 40.0) * 75.0;
                Point[] shard = new Point[]
                {
                    new Point(-80 + offset, y),
                    new Point(w * (0.28 + (i % 3) * 0.08) + offset, y - 28),
                    new Point(w * (0.72 + (i % 2) * 0.12) + offset, y + 18),
                    new Point(w + 100 + offset, y + 4)
                };
                DrawPolygon(dc, shard, new SolidColorBrush(Color.FromArgb((byte)(70 * fadeOut), 225, 10, 35)));
            }

            double eyeWidth = Math.Min(w, h * 1.8) * (0.24 + pulse * 0.015);
            StreamGeometry eye = new StreamGeometry();
            using (StreamGeometryContext ctx = eye.Open())
            {
                ctx.BeginFigure(new Point(center.X - eyeWidth, center.Y), true, true);
                ctx.QuadraticBezierTo(new Point(center.X, center.Y - eyeWidth * 0.36), new Point(center.X + eyeWidth, center.Y), true, false);
                ctx.QuadraticBezierTo(new Point(center.X, center.Y + eyeWidth * 0.36), new Point(center.X - eyeWidth, center.Y), true, false);
            }
            eye.Freeze();
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(225 * fadeOut), 245, 18, 45)), null, eye);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(235 * fadeOut), 8, 6, 10)), null, center, eyeWidth * 0.115, eyeWidth * 0.115);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(245 * fadeOut), 245, 245, 238)), null, center, eyeWidth * 0.042, eyeWidth * 0.042);

            DrawCenteredText(dc, "异世界导航", center.Y + eyeWidth * 0.31, Math.Max(24, Math.Min(58, w / 24)), Brushes.White);
            DrawCenteredText(dc, "METAVERSE  NAVIGATION  //  TARGET  LOCKED", center.Y + eyeWidth * 0.31 + 62, Math.Max(12, Math.Min(22, w / 62)), new SolidColorBrush(Color.FromRgb(245, 18, 45)));

            if (p > 0.63 && p < 0.76)
            {
                double flash = 1.0 - Math.Abs(p - 0.695) / 0.065;
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Max(0, flash)), 255, 255, 248)), null, new Rect(0, 0, w, h));
            }
        }

        private void DrawCenteredText(DrawingContext dc, string value, double y, double size, Brush brush)
        {
            FormattedText text = new FormattedText(
                value,
                System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal),
                size,
                brush);
            dc.DrawText(text, new Point((ActualWidth - text.Width) / 2.0, y));
        }

        private static void DrawPolygon(DrawingContext dc, Point[] points, Brush brush)
        {
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                ctx.BeginFigure(points[0], true, true);
                for (int i = 1; i < points.Length; i++)
                    ctx.LineTo(points[i], true, false);
            }
            geometry.Freeze();
            dc.DrawGeometry(brush, null, geometry);
        }
    }
}
