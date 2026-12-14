using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace ExcelPasteTool;

/// <summary>
/// 「紅白聖誕」主題的雪花飄落圖層：偶爾有幾片雪花慢慢飄下、左右輕輕擺動。
/// - 只在 <see cref="AppTheme.Christmas"/> 啟用；切到其他主題就停掉計時器、移除雪花並隱藏。
/// - 視窗最小化、縮到工作列（隱藏）或不是目前作用中的視窗（例如正在用 Excel）時暫停，雪花停在原地，不耗 CPU。
/// - 不攔截任何滑鼠操作（IsHitTestVisible = false），只負責畫圖。
/// - 雪花數量少（最多 <see cref="MaxFlakes"/> 片）、半透明、速度慢，刻意做成「零星飄雪」而不是大雪。
/// 效能：每片雪花是一個只畫一次的小元件，每格只改它的 TranslateTransform，
/// 合成器只重畫雪花經過的小區塊，不會整個視窗重畫。
/// </summary>
public sealed class SnowfallOverlay : Canvas
{
    /// <summary>
    /// 是否播放動畫。UI 測試設成 false：改畫一組固定位置的雪花（固定亂數種子），基準圖才會穩定。
    /// </summary>
    public static bool AnimationsEnabled { get; set; } = true;

    private const int MaxFlakes = 12;
    private const int InitialFlakes = 4;
    private const int StaticFlakes = 8;
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(100); // 10 fps：Windows 用軟體繪製（見 Program.cs），每格都要送出整個視窗；雪花飄得慢，10 fps 看起來仍順又省 CPU

    private readonly List<FlakeControl> _flakes = new();
    private readonly Stopwatch _clock = new();
    private Random _rng = new();
    private DispatcherTimer? _timer;
    private TimeSpan _lastTick;
    private double _time;
    private double _spawnCountdown;
    private Window? _window;

    public SnowfallOverlay()
    {
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        IsVisible = false;
    }

    /// <summary>目前是否正在跑動畫（測試用）。</summary>
    public bool IsAnimating => _timer?.IsEnabled == true;

    /// <summary>畫面上的雪花數（測試用）。</summary>
    public int FlakeCount => _flakes.Count;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeManager.ThemeChanged += UpdateState;
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window != null)
            _window.PropertyChanged += OnWindowPropertyChanged;
        UpdateState();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeManager.ThemeChanged -= UpdateState;
        if (_window != null)
            _window.PropertyChanged -= OnWindowPropertyChanged;
        _window = null;
        StopTimer();
        ClearFlakes();
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == IsVisibleProperty || e.Property == WindowBase.IsActiveProperty)
            UpdateState();
    }

    /// <summary>依主題與視窗狀態決定要顯示 / 播放 / 停止。</summary>
    private void UpdateState()
    {
        bool themeActive = ThemeManager.CurrentTheme == AppTheme.Christmas;
        IsVisible = themeActive;

        if (!themeActive)
        {
            StopTimer();
            ClearFlakes();
            return;
        }

        if (!AnimationsEnabled)
        {
            // 靜態雪花：固定種子，位置用比例記錄，版面排好時換算成實際座標
            StopTimer();
            ClearFlakes();
            _rng = new Random(1225);
            _time = 0;
            for (int i = 0; i < StaticFlakes; i++)
                AddFlake(_rng.NextDouble());
            UpdatePositions(Bounds.Size);
            return;
        }

        bool windowShown = _window == null || (_window.IsVisible && _window.IsActive && _window.WindowState != WindowState.Minimized);
        if (windowShown)
            StartTimer();
        else
            StopTimer();
    }

    private void StartTimer()
    {
        if (_timer?.IsEnabled == true) return;

        if (_flakes.Count == 0)
        {
            _rng = new Random();
            _time = 0;
            _spawnCountdown = 1.0;
            // 一開始先散落幾片在畫面中，不用等好幾秒才看到第一片
            for (int i = 0; i < InitialFlakes; i++)
                AddFlake(_rng.NextDouble() * 0.8);
        }

        _timer ??= new DispatcherTimer(FrameInterval, DispatcherPriority.Background, OnTick);
        _clock.Restart();
        _lastTick = TimeSpan.Zero;
        _timer.Start();
    }

    private void StopTimer()
    {
        _timer?.Stop();
        _clock.Stop();
    }

    private void ClearFlakes()
    {
        _flakes.Clear();
        Children.Clear();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed;
        double dt = Math.Min((now - _lastTick).TotalSeconds, 0.1); // 卡頓後不要一次跳太遠
        _lastTick = now;
        _time += dt;

        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;

        // 偶爾生一片新的：間隔 0.8～2.6 秒，數量有上限
        _spawnCountdown -= dt;
        if (_spawnCountdown <= 0)
        {
            if (_flakes.Count < MaxFlakes)
                AddFlake(null);
            _spawnCountdown = 0.8 + _rng.NextDouble() * 1.8;
        }

        for (int i = _flakes.Count - 1; i >= 0; i--)
        {
            var f = _flakes[i];
            if (f.YFraction is null)
                f.Y += f.Speed * dt;
            if (f.Y - f.Radius > size.Height + 4)
            {
                _flakes.RemoveAt(i);
                Children.Remove(f);
            }
        }

        UpdatePositions(size);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        UpdatePositions(finalSize);
        return result;
    }

    /// <summary>把每片雪花移到目前位置（只改 TranslateTransform，不觸發版面計算）。</summary>
    private void UpdatePositions(Size size)
    {
        if (size.Width <= 0 || size.Height <= 0) return;
        foreach (var f in _flakes)
        {
            if (f.YFraction is { } frac)
            {
                f.Y = frac * size.Height;
                f.YFraction = null;
            }
            double x = f.XFraction * size.Width + Math.Sin(_time * f.SwayFrequency + f.Phase) * f.SwayAmplitude;
            f.Translate.X = x - f.Radius - 1;
            f.Translate.Y = f.Y - f.Radius - 1;
        }
    }

    /// <summary>新增一片雪花。yFraction 為 null 表示從畫面上緣外生出來。</summary>
    private void AddFlake(double? yFraction)
    {
        var rng = _rng;
        bool crystal = rng.NextDouble() < 0.3;
        // 冰藍雪花在白底上才看得到；約三成是大一號的六角雪片，其餘是小雪點
        double opacity = 0.6 + rng.NextDouble() * 0.35;
        double radius = crystal ? 6.8 + rng.NextDouble() * 4.2 : 2.1 + rng.NextDouble() * 2.6;
        var flake = new FlakeControl(radius, crystal, opacity, rng.NextDouble() * Math.PI)
        {
            XFraction = rng.NextDouble(),
            YFraction = yFraction,
            Y = -radius - 4,
            Speed = 10 + rng.NextDouble() * 12,           // 每秒 10～22 px，慢慢飄
            SwayAmplitude = 6 + rng.NextDouble() * 14,    // 左右擺動幅度
            SwayFrequency = 0.4 + rng.NextDouble() * 0.6,
            Phase = rng.NextDouble() * Math.PI * 2,
        };
        _flakes.Add(flake);
        Children.Add(flake);
    }

    /// <summary>一片雪花：尺寸固定、只畫一次，移動靠 RenderTransform。</summary>
    private sealed class FlakeControl : Control
    {
        // 淡冰藍填色 + 藍灰描邊：白色面板、雪地底色與紅色側邊欄上都看得到
        private static readonly Color FillColor = Color.FromRgb(0xC4, 0xD9, 0xEF);
        private static readonly Color EdgeColor = Color.FromRgb(0x5E, 0x84, 0xAD);

        private readonly bool _crystal;
        private readonly double _angle;
        private readonly IBrush _fill;
        private readonly IPen _edge;

        public double Radius { get; }
        public double XFraction;
        public double? YFraction;
        public double Y;
        public double Speed;
        public double SwayAmplitude;
        public double SwayFrequency;
        public double Phase;
        public TranslateTransform Translate { get; } = new();

        public FlakeControl(double radius, bool crystal, double opacity, double angle)
        {
            Radius = radius;
            _crystal = crystal;
            _angle = angle;
            _fill = new ImmutableSolidColorBrush(FillColor, Math.Min(1, opacity * 1.25));
            _edge = new ImmutablePen(new ImmutableSolidColorBrush(EdgeColor, Math.Min(1, opacity * (crystal ? 1.1 : 0.95))),
                crystal ? 1.4 : 0.8, lineCap: PenLineCap.Round);
            Width = Height = radius * 2 + 2;
            IsHitTestVisible = false;
            Focusable = false;
            RenderTransformOrigin = RelativePoint.TopLeft;
            RenderTransform = Translate;
        }

        public override void Render(DrawingContext context)
        {
            var center = new Point(Radius + 1, Radius + 1);
            if (_crystal)
            {
                // 六角雪花：三條過中心的線（6 支臂）+ 冰藍小圓心
                for (int k = 0; k < 3; k++)
                {
                    double a = _angle + k * Math.PI / 3;
                    var d = new Vector(Math.Cos(a), Math.Sin(a)) * Radius;
                    context.DrawLine(_edge, center - d, center + d);
                }
                context.DrawEllipse(_fill, null, center, Radius * 0.35, Radius * 0.35);
            }
            else
            {
                context.DrawEllipse(_fill, _edge, center, Radius, Radius);
            }
        }
    }
}
