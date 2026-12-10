using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Windows.Media.Control;
using Windows.Storage.Streams;
using RepeatMode = global::Windows.Media.MediaPlaybackAutoRepeatMode;

namespace SpotifyNotch
{
    public partial class MainWindow : Window
    {
        private const double ExpandedWidth = 410;
        private const double ExpandedHeight = 196;
        private const double CollapsedHeight = 34;

        private static readonly Color SpotifyGreen = Color.FromRgb(0x1E, 0xD7, 0x60);
        private static readonly Brush InactiveIcon = Frozen(new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C)));
        private static readonly Brush MutedText = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A)));

        private GlobalSystemMediaTransportControlsSessionManager _manager;
        private GlobalSystemMediaTransportControlsSession _session;

        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly DispatcherTimer _collapseTimer = new() { Interval = TimeSpan.FromMilliseconds(260) };
        private readonly DispatcherTimer _expandTimer = new() { Interval = TimeSpan.FromMilliseconds(110) };
        private readonly SolidColorBrush _accent = new(SpotifyGreen);

        private bool _expanded;
        private bool _isPlaying;
        private bool? _eqRunning;
        private double _collapsedWidth = 230;
        private string _artKey;
        private TimeSpan _duration;
        private int _tickCount;

        private bool _canSeek = true;
        private bool _dragging;
        private bool _trackHover;
        private double _dragRatio;
        private TimeSpan _heldPos;
        private DateTime _heldAt, _holdUntil;

        private bool _shuffle;
        private RepeatMode _repeat = RepeatMode.None;

        // Animatable corner radius
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
            nameof(Radius), typeof(double), typeof(MainWindow),
            new PropertyMetadata(16.0, (d, e) => ((MainWindow)d).UpdateClip()));

        public double Radius
        {
            get => (double)GetValue(RadiusProperty);
            set => SetValue(RadiusProperty, value);
        }

        public MainWindow()
        {
            InitializeComponent();

            foreach (var r in Eq.Children.OfType<Rectangle>()) r.Fill = _accent;

            var menu = new ContextMenu();
            var exit = new MenuItem { Header = "Quit" };
            exit.Click += (_, _) => Application.Current.Shutdown();
            menu.Items.Add(exit);
            NotchRoot.ContextMenu = menu;

            SourceInitialized += (_, _) => MakeToolWindow();
            Loaded += async (_, _) =>
            {
                PositionWindow();
                UpdateClip();
                await InitMediaAsync();
            };

            _expandTimer.Tick += (_, _) =>
            {
                _expandTimer.Stop();
                SetExpanded(true);
            };
            _collapseTimer.Tick += (_, _) =>
            {
                _collapseTimer.Stop();
                if (_dragging || NotchRoot.IsMouseOver) return;
                SetExpanded(false);
            };

            _tick.Tick += (_, _) =>
            {
                _tickCount++;
                RefreshPlayback();
                UpdateTimeline();
                if (_tickCount % 10 == 0) PickSession(); // ~2 s
            };

            SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.Invoke(PositionWindow);
        }

        private static Brush Frozen(SolidColorBrush b) { b.Freeze(); return b; }

        private void PositionWindow()
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;
        }

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private void MakeToolWindow()
        {
            // Hide from Alt+Tab, never steal focus
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        // Flat top edge, rounded bottom corners
        private void Notch_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateClip();

        private void UpdateClip()
        {
            double w = Notch.ActualWidth, h = Notch.ActualHeight;
            if (w <= 0 || h <= 0) return;
            double r = Math.Min(Radius, Math.Min(w / 2, h));
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, 0), true, true);
                c.LineTo(new Point(w, 0), false, false);
                c.LineTo(new Point(w, h - r), false, false);
                c.ArcTo(new Point(w - r, h), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(r, h), false, false);
                c.ArcTo(new Point(0, h - r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            }
            g.Freeze();
            Notch.Clip = g;
        }

        private void NotchRoot_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();
            if (!_expanded) _expandTimer.Start();
        }

        private void NotchRoot_MouseLeave(object sender, MouseEventArgs e)
        {
            _expandTimer.Stop();
            if (NotchRoot.ContextMenu?.IsOpen == true || _dragging) return;
            _collapseTimer.Start();
        }

        private void SetExpanded(bool expand)
        {
            if (_expanded == expand) return;
            _expanded = expand;

            IEasingFunction ease = expand
                ? new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(expand ? 440 : 280);

            Animate(Notch, WidthProperty, expand ? ExpandedWidth : _collapsedWidth, dur, ease);
            Animate(Notch, HeightProperty, expand ? ExpandedHeight : CollapsedHeight, dur, ease);
            Animate(this, RadiusProperty, expand ? 32 : 16, dur, ease);

            // Keep colored content hidden while the notch grows
            Fade(CollapsedView, expand ? 0 : 1, expand ? 60 : 180, expand ? 0 : 160);
            Fade(ExpandedView, expand ? 1 : 0, expand ? 220 : 90, expand ? 170 : 0);
            Fade(BgArt, expand ? 0.42 : 0, expand ? 350 : 60, expand ? 320 : 0);
            ExpandedView.IsHitTestVisible = expand;

            if (expand) UpdateTimeline();
        }

        private static void Animate(IAnimatable target, DependencyProperty prop, double to, TimeSpan dur, IEasingFunction ease)
        {
            target.BeginAnimation(prop, new DoubleAnimation(to, dur) { EasingFunction = ease });
        }

        private static void Fade(UIElement el, double to, int ms, int delayMs = 0)
        {
            el.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
            {
                BeginTime = TimeSpan.FromMilliseconds(delayMs),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        }

        private static void Pop(FrameworkElement el, double from)
        {
            if (el.RenderTransform is not ScaleTransform st) return;
            var a = new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(420))
            {
                EasingFunction = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut }
            };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        private void SetEqualizer(bool running)
        {
            if (_eqRunning == running) return;
            _eqRunning = running;
            int[] durations = { 420, 330, 510, 380 };
            int i = 0;
            foreach (var r in Eq.Children.OfType<Rectangle>())
            {
                var st = (ScaleTransform)r.RenderTransform;
                if (running)
                {
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromMilliseconds(durations[i % 4]))
                    {
                        AutoReverse = true,
                        RepeatBehavior = RepeatBehavior.Forever,
                        BeginTime = TimeSpan.FromMilliseconds(i * 90),
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    });
                }
                else
                {
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.25, TimeSpan.FromMilliseconds(250)));
                }
                i++;
            }
            Fade(MiniTitle, running ? 1 : 0.6, 250);
        }

        private async Task InitMediaAsync()
        {
            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                _manager.SessionsChanged += (_, _) => Dispatcher.InvokeAsync(PickSession);
            }
            catch
            {
                // Without SMTC the notch stays in its empty state
            }
            PickSession();
            _tick.Start();
        }

        private async void PickSession()
        {
            if (_manager == null) { ApplyEmptyState(); return; }

            GlobalSystemMediaTransportControlsSession found = null;
            try
            {
                found = _manager.GetSessions().FirstOrDefault(s =>
                    s.SourceAppUserModelId?.IndexOf("spotify", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { }

            bool changed = (found == null) != (_session == null) ||
                           (found != null && found.SourceAppUserModelId != _session.SourceAppUserModelId);

            if (changed)
            {
                Detach();
                _session = found;
                Attach();
                _artKey = null;
                ApplyEmptyState();
                await RefreshMediaAsync();
            }

            RefreshPlayback();
            UpdateTimeline();
        }

        private void Attach()
        {
            if (_session == null) return;
            _session.MediaPropertiesChanged += OnMediaChanged;
            _session.PlaybackInfoChanged += OnPlaybackChanged;
            _session.TimelinePropertiesChanged += OnTimelineChanged;
        }

        private void Detach()
        {
            if (_session == null) return;
            try
            {
                _session.MediaPropertiesChanged -= OnMediaChanged;
                _session.PlaybackInfoChanged -= OnPlaybackChanged;
                _session.TimelinePropertiesChanged -= OnTimelineChanged;
            }
            catch { }
        }

        private void OnMediaChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e)
            => Dispatcher.InvokeAsync(async () => await RefreshMediaAsync());

        private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e)
            => Dispatcher.InvokeAsync(RefreshPlayback);

        private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e)
            => Dispatcher.InvokeAsync(UpdateTimeline);

        private void ApplyEmptyState()
        {
            bool has = _session != null;
            _collapsedWidth = has ? 230 : 150;
            CollapsedView.Width = _collapsedWidth;
            if (!_expanded)
                Animate(Notch, WidthProperty, _collapsedWidth, TimeSpan.FromMilliseconds(300),
                        new CubicEase { EasingMode = EasingMode.EaseOut });

            Eq.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            Controls.Opacity = has ? 1 : 0.35;
            Controls.IsEnabled = has;
            Track.Visibility = has ? Visibility.Visible : Visibility.Hidden;

            if (!has)
            {
                MiniTitle.Text = "Spotify";
                MiniTitle.Foreground = MutedText;
                BigTitle.Text = "Spotify is not running";
                BigArtist.Text = "Click the logo to open it";
                BigAlbum.Text = "";
                PosText.Text = DurText.Text = "";
                SetArt(null);
                SetEqualizer(false);
            }
            else
            {
                MiniTitle.Foreground = Brushes.White;
                PosText.Text = DurText.Text = "0:00";
            }
        }

        private async Task RefreshMediaAsync()
        {
            var session = _session;
            if (session == null) return;
            try
            {
                var p = await session.TryGetMediaPropertiesAsync();
                if (p == null || session != _session) return;

                string title = string.IsNullOrWhiteSpace(p.Title) ? "Spotify" : p.Title;
                MiniTitle.Text = title;
                BigTitle.Text = title;
                BigArtist.Text = p.Artist;
                BigAlbum.Text = p.AlbumTitle;

                string key = $"{p.Title}|{p.Artist}|{p.Thumbnail != null}";
                if (key == _artKey) return;
                _artKey = key;

                BitmapSource bmp = p.Thumbnail != null ? await LoadThumbnailAsync(p.Thumbnail) : null;
                if (key != _artKey) return;
                SetArt(bmp);

                if (bmp != null)
                {
                    Pop(BigArt, 0.88);
                    Pop(MiniArt, 0.7);
                    InfoPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
                }
            }
            catch { }
        }

        private static async Task<BitmapSource> LoadThumbnailAsync(IRandomAccessStreamReference reference)
        {
            try
            {
                using var stream = await reference.OpenReadAsync();
                if (stream.Size == 0) return null;
                using var reader = new DataReader(stream);
                uint size = (uint)stream.Size;
                await reader.LoadAsync(size);
                var bytes = new byte[size];
                reader.ReadBytes(bytes);

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = new MemoryStream(bytes);
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void SetArt(BitmapSource bmp)
        {
            if (bmp == null)
            {
                MiniArt.Background = BigArt.Background = new SolidColorBrush(Color.FromRgb(0x24, 0x24, 0x24));
                MiniLogo.Visibility = BigLogo.Visibility = Visibility.Visible;
                BgArt.Source = null;
                AnimateAccent(SpotifyGreen);
                return;
            }

            MiniArt.Background = MakeArtBrush(bmp);
            BigArt.Background = MakeArtBrush(bmp);
            MiniLogo.Visibility = BigLogo.Visibility = Visibility.Collapsed;
            BgArt.Source = bmp;
            AnimateAccent(ComputeAccent(bmp));
        }

        private static Brush MakeArtBrush(BitmapSource bmp)
        {
            var b = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            b.Freeze();
            return b;
        }

        private void AnimateAccent(Color c)
        {
            _accent.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(c, TimeSpan.FromMilliseconds(500)));
        }

        // Balanced accent color from the album art
        private static Color ComputeAccent(BitmapSource src)
        {
            try
            {
                var small = new TransformedBitmap(src, new ScaleTransform(24.0 / src.PixelWidth, 24.0 / src.PixelHeight));
                var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
                int w = conv.PixelWidth, h = conv.PixelHeight;
                var px = new byte[w * h * 4];
                conv.CopyPixels(px, w * 4, 0);

                double r = 0, g = 0, b = 0, total = 0, satSum = 0;
                for (int i = 0; i < px.Length; i += 4)
                {
                    double B = px[i] / 255.0, G = px[i + 1] / 255.0, R = px[i + 2] / 255.0;
                    double max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B));
                    double sat = max == 0 ? 0 : (max - min) / max;
                    double weight = sat * sat * max + 0.002;
                    r += R * weight; g += G * weight; b += B * weight; total += weight;
                    satSum += sat;
                }
                r /= total; g /= total; b /= total;

                // Neutral white for colorless covers
                if (satSum / (w * h) < 0.08) return Color.FromRgb(0xE6, 0xE6, 0xE6);

                RgbToHsl(r, g, b, out double hue, out double s, out _);
                s = Math.Clamp(s, 0.45, 0.75);
                return HslToRgb(hue, s, 0.66);
            }
            catch
            {
                return SpotifyGreen;
            }
        }

        private static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            if (max == min) { h = s = 0; return; }
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h /= 6;
        }

        private static Color HslToRgb(double h, double s, double l)
        {
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            static double Hue(double p, double q, double t)
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            }
            return Color.FromRgb((byte)(Hue(p, q, h + 1.0 / 3) * 255), (byte)(Hue(p, q, h) * 255), (byte)(Hue(p, q, h - 1.0 / 3) * 255));
        }

        private void RefreshPlayback()
        {
            GlobalSystemMediaTransportControlsSessionPlaybackInfo info = null;
            try { info = _session?.GetPlaybackInfo(); } catch { }

            _isPlaying = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            PlayIcon.Data = (Geometry)FindResource(_isPlaying ? "IcoPause" : "IcoPlay");
            SetEqualizer(_isPlaying && _session != null);

            var c = info?.Controls;
            _canSeek = c?.IsPlaybackPositionEnabled ?? false;
            Track.Cursor = _canSeek ? Cursors.Hand : Cursors.Arrow;

            ShuffleBtn.Visibility = c?.IsShuffleEnabled == true ? Visibility.Visible : Visibility.Collapsed;
            RepeatBtn.Visibility = c?.IsRepeatEnabled == true ? Visibility.Visible : Visibility.Collapsed;

            _shuffle = info?.IsShuffleActive ?? false;
            _repeat = info?.AutoRepeatMode ?? RepeatMode.None;

            ShuffleBtn.Foreground = _shuffle ? _accent : InactiveIcon;
            ShuffleDot.Visibility = _shuffle ? Visibility.Visible : Visibility.Hidden;
            bool rep = _repeat != RepeatMode.None;
            RepeatBtn.Foreground = rep ? _accent : InactiveIcon;
            RepeatDot.Visibility = rep ? Visibility.Visible : Visibility.Hidden;
            RepeatOne.Visibility = _repeat == RepeatMode.Track ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateTimeline()
        {
            if (_session == null) { SetProgress(0); return; }
            if (_dragging) return;
            try
            {
                var tl = _session.GetTimelineProperties();
                var end = tl.EndTime - tl.StartTime;
                TimeSpan pos;

                if (DateTime.Now < _holdUntil)
                {
                    // Until Spotify reports the new position
                    pos = _heldPos + (_isPlaying ? DateTime.Now - _heldAt : TimeSpan.Zero);
                }
                else
                {
                    pos = tl.Position - tl.StartTime;
                    if (_isPlaying) pos += DateTimeOffset.Now - tl.LastUpdatedTime;
                }

                if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
                if (end > TimeSpan.Zero && pos > end) pos = end;

                _duration = end;
                PosText.Text = Format(pos);
                DurText.Text = Format(end);
                SetProgress(end.TotalMilliseconds > 0 ? pos.TotalMilliseconds / end.TotalMilliseconds : 0);
            }
            catch { }
        }

        private void SetProgress(double ratio)
        {
            double w = Math.Max(0, Math.Min(Track.ActualWidth, Track.ActualWidth * ratio));
            Fill.Width = w;
            Knob.Margin = new Thickness(Math.Clamp(w - 6, -2, Math.Max(-2, Track.ActualWidth - 10)), 0, 0, 0);
        }

        private static string Format(TimeSpan t) =>
            t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

        private void Track_MouseEnter(object sender, MouseEventArgs e)
        {
            _trackHover = true;
            SetTrackActive(true);
        }

        private void Track_MouseLeave(object sender, MouseEventArgs e)
        {
            _trackHover = false;
            if (!_dragging) SetTrackActive(false);
        }

        private void SetTrackActive(bool active)
        {
            if (!_canSeek) active = false;
            var dur = TimeSpan.FromMilliseconds(160);
            var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            Animate(TrackBg, HeightProperty, active ? 6 : 4, dur, ease);
            Animate(Fill, HeightProperty, active ? 6 : 4, dur, ease);
            Fade(Knob, active ? 1 : 0, 160);
        }

        private void Track_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_session == null || !_canSeek || _duration <= TimeSpan.Zero || Track.ActualWidth <= 0) return;
            _dragging = true;
            Track.CaptureMouse();
            DragTo(e.GetPosition(Track).X);
            e.Handled = true;
        }

        private void Track_MouseMove(object sender, MouseEventArgs e)
        {
            if (_dragging) DragTo(e.GetPosition(Track).X);
        }

        private void Track_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            DragTo(e.GetPosition(Track).X);
            Track.ReleaseMouseCapture(); // LostMouseCapture -> CommitSeek
        }

        private void Track_LostCapture(object sender, MouseEventArgs e)
        {
            if (_dragging) CommitSeek();
        }

        private void DragTo(double x)
        {
            _dragRatio = Math.Clamp(x / Track.ActualWidth, 0, 1);
            SetProgress(_dragRatio);
            PosText.Text = Format(TimeSpan.FromTicks((long)(_duration.Ticks * _dragRatio)));
        }

        private async void CommitSeek()
        {
            _dragging = false;
            if (!_trackHover) SetTrackActive(false);
            if (!NotchRoot.IsMouseOver) _collapseTimer.Start();

            var target = TimeSpan.FromTicks((long)(_duration.Ticks * _dragRatio));
            _heldPos = target;
            _heldAt = DateTime.Now;
            _holdUntil = DateTime.Now.AddMilliseconds(1500);
            try { if (_session != null) await _session.TryChangePlaybackPositionAsync(target.Ticks); } catch { }
        }

        private async void Play_Click(object sender, RoutedEventArgs e)
        {
            if (_session == null) return;
            _isPlaying = !_isPlaying;
            PlayIcon.Data = (Geometry)FindResource(_isPlaying ? "IcoPause" : "IcoPlay");
            SetEqualizer(_isPlaying);
            try { await _session.TryTogglePlayPauseAsync(); } catch { }
        }

        private async void Next_Click(object sender, RoutedEventArgs e)
        {
            try { if (_session != null) await _session.TrySkipNextAsync(); } catch { }
        }

        private async void Prev_Click(object sender, RoutedEventArgs e)
        {
            try { if (_session != null) await _session.TrySkipPreviousAsync(); } catch { }
        }

        private async void Shuffle_Click(object sender, RoutedEventArgs e)
        {
            try { if (_session != null) await _session.TryChangeShuffleActiveAsync(!_shuffle); } catch { }
            RefreshPlayback();
        }

        private async void Repeat_Click(object sender, RoutedEventArgs e)
        {
            var next = _repeat switch
            {
                RepeatMode.None => RepeatMode.List,
                RepeatMode.List => RepeatMode.Track,
                _ => RepeatMode.None
            };
            try { if (_session != null) await _session.TryChangeAutoRepeatModeAsync(next); } catch { }
            RefreshPlayback();
        }

        private void BigArt_Click(object sender, MouseButtonEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); } catch { }
        }
    }
}
