using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Globalization;

namespace SahandNama;

public partial class DesktopWidgetWindow : Window
{
    readonly DispatcherTimer clockTimer;
    readonly DispatcherTimer hardwareTimer;
    readonly DispatcherTimer weatherTimer;
    readonly DispatcherTimer weatherPopupCloseTimer;
    readonly DispatcherTimer hardwarePopupCloseTimer;
    readonly DispatcherTimer wallpaperPopupCloseTimer;
    Preferences preferences;
    Photo? currentPhoto;
    WeatherInfo? currentWeather;

    [DllImport("user32.dll")]
    static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [StructLayout(LayoutKind.Sequential)]
    struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    public DesktopWidgetWindow()
    {
        InitializeComponent();
        preferences = Store.ReadSettingsForStartup();

        // Position restoring
        if (preferences.WidgetLeft >= 0 && preferences.WidgetTop >= 0 &&
            preferences.WidgetLeft < SystemParameters.VirtualScreenWidth &&
            preferences.WidgetTop < SystemParameters.VirtualScreenHeight)
        {
            Left = preferences.WidgetLeft;
            Top = preferences.WidgetTop;
        }
        else
        {
            var initialW = (double.IsNaN(Width) || Width <= 0) ? (ActualWidth > 0 ? ActualWidth : 340) : Width;
            Left = Math.Max(20, SystemParameters.WorkArea.Right - initialW - 30);
            Top = Math.Max(20, SystemParameters.WorkArea.Top + 40);
        }

        weatherTimer = new DispatcherTimer();
        weatherTimer.Tick += async (_, _) => await UpdateWeatherAsync();
        hardwareTimer = new DispatcherTimer();
        hardwareTimer.Tick += (_, _) => UpdateHardware();
        ApplyPreferences();
        UpdateClock();

        WeatherPopup.PlacementTarget = WeatherChip;
        weatherPopupCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        weatherPopupCloseTimer.Tick += (_, _) =>
        {
            weatherPopupCloseTimer.Stop();
            WeatherPopup.IsOpen = false;
        };
        HardwarePopup.PlacementTarget = HardwareChip;
        hardwarePopupCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        hardwarePopupCloseTimer.Tick += (_, _) =>
        {
            hardwarePopupCloseTimer.Stop();
            HardwarePopup.IsOpen = false;
        };
        WallpaperPopup.PlacementTarget = WallpaperPanel;
        wallpaperPopupCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        wallpaperPopupCloseTimer.Tick += (_, _) =>
        {
            wallpaperPopupCloseTimer.Stop();
            WallpaperPopup.IsOpen = false;
        };

        clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        clockTimer.Tick += (_, _) => UpdateClock();
        clockTimer.Start();

        hardwareTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(preferences.WidgetHardwareUpdateIntervalSeconds, 2, 30));
        hardwareTimer.Start();

        weatherTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(preferences.WidgetWeatherUpdateIntervalMinutes, 5, 60));
        weatherTimer.Start();
    }

    void Window_Loaded(object sender, RoutedEventArgs e)
    {
        EnableAcrylicBlur();
        ApplyPinMode();
    }

    void Window_Activated(object sender, EventArgs e)
    {
        if (preferences.WidgetPinMode?.Equals("Desktop", StringComparison.OrdinalIgnoreCase) == true)
        {
            DesktopPinning.SendToBottom(this);
        }
    }

    void UpdateHardwarePopup(HardwareInfo hardware)
    {
        HardwarePopupCpuText.Text = $"🧠 پردازنده: {Math.Round(hardware.CpuPercent)}%";
        HardwarePopupRamText.Text = $"💾 حافظه: {hardware.RamPercent}% ({hardware.RamUsedGb:F1}/{hardware.RamTotalGb:F1} GB)";
        HardwarePopupBatteryText.Text = hardware.HasBattery
            ? (hardware.IsCharging
                ? $"⚡ باتری: {hardware.BatteryPercent}% • در حال شارژ"
                : $"🔋 باتری: {hardware.BatteryPercent}% • روی باتری" +
                    (hardware.BatteryRemainingTime is TimeSpan remaining ? $" • {FormatUptime(remaining)} باقی" : string.Empty))
            : "🔌 باتری: سیستم بدون باتری";
        HardwarePopupProcessorText.Text = $"⚙️ هسته‌های پردازنده: {hardware.ProcessorCount}";
        HardwarePopupUptimeText.Text = $"🕒 زمان فعالیت: {FormatUptime(hardware.Uptime)}";
        HardwarePopupUpdatedText.Text = $"🔄 به‌روزرسانی: {DateTime.Now:HH:mm:ss}";
        HardwareRefreshIntervalText.Text = $"نمونه‌گیری هر {preferences.WidgetHardwareUpdateIntervalSeconds} ثانیه";
        HardwarePopupDiskText.Visibility = preferences.WidgetShowDiskInfo ? Visibility.Visible : Visibility.Collapsed;
        if (preferences.WidgetShowDiskInfo)
            HardwarePopupDiskText.Text = hardware.DiskMetricsAvailable
                ? $"💽 دیسک ویندوز: {hardware.DiskFreeGb:0.#} گیگابایت آزاد از {hardware.DiskTotalGb:0.#}"
                : "💽 اطلاعات دیسک ویندوز در دسترس نیست";
        HardwarePopupNetworkText.Visibility = preferences.WidgetShowNetworkInfo ? Visibility.Visible : Visibility.Collapsed;
        if (preferences.WidgetShowNetworkInfo)
            HardwarePopupNetworkText.Text = !hardware.NetworkMetricsAvailable
                ? "🌐 آمار شبکه در دسترس نیست"
                : hardware.NetworkSampleReady
                    ? $"🌐 دریافت {hardware.NetworkDownloadKilobytesPerSecond:0.#} KB/s • ارسال {hardware.NetworkUploadKilobytesPerSecond:0.#} KB/s"
                    : "🌐 در حال نمونه‌گیری ترافیک شبکه…";
    }

    static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.TotalDays >= 1) return $"{(int)uptime.TotalDays} روز و {uptime.Hours} ساعت";
        if (uptime.TotalHours >= 1) return $"{(int)uptime.TotalHours} ساعت و {uptime.Minutes} دقیقه";
        return $"{uptime.Minutes} دقیقه و {uptime.Seconds} ثانیه";
    }

    void Window_Deactivated(object sender, EventArgs e)
    {
        if (preferences.WidgetPinMode?.Equals("Desktop", StringComparison.OrdinalIgnoreCase) == true)
        {
            DesktopPinning.SendToBottom(this);
        }
    }

    void EnableAcrylicBlur()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            var op = Math.Clamp(preferences.WidgetOpacity, 0.0, 1.0);
            if (op <= 0.05)
            {
                // Disable DWM acrylic blur for 0% opacity - completely crystal transparent background
                var disableAccent = new AccentPolicy { AccentState = 0 }; // ACCENT_DISABLED
                var structSize = Marshal.SizeOf(disableAccent);
                var ptr = Marshal.AllocHGlobal(structSize);
                Marshal.StructureToPtr(disableAccent, ptr, false);
                var disableData = new WindowCompositionAttributeData
                {
                    Attribute = 19,
                    SizeOfData = structSize,
                    Data = ptr
                };
                SetWindowCompositionAttribute(hwnd, ref disableData);
                Marshal.FreeHGlobal(ptr);
                return;
            }

            byte alpha = (byte)Math.Clamp((int)(op * 120), 10, 200); // Tint alpha
            int gradientColor = unchecked((int)((alpha << 24) | 0x00201408)); // ABGR
            var accent = new AccentPolicy
            {
                AccentState = 4, // ACCENT_ENABLE_ACRYLICBLURBEHIND
                AccentFlags = 2,
                GradientColor = gradientColor
            };
            var accentStructSize = Marshal.SizeOf(accent);
            var accentPtr = Marshal.AllocHGlobal(accentStructSize);
            Marshal.StructureToPtr(accent, accentPtr, false);
            var data = new WindowCompositionAttributeData
            {
                Attribute = 19, // WCA_ACCENT_POLICY
                SizeOfData = accentStructSize,
                Data = accentPtr
            };
            SetWindowCompositionAttribute(hwnd, ref data);
            Marshal.FreeHGlobal(accentPtr);
        }
        catch (Exception ex)
        {
            Store.Log("Widget EnableAcrylicBlur warning: " + ex.Message);
        }
    }

    public void ApplyPreferences()
    {
        preferences = Store.ReadSettingsForStartup();
        var restartWeatherTimer = weatherTimer.IsEnabled;
        weatherTimer.Stop();
        weatherTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(preferences.WidgetWeatherUpdateIntervalMinutes, 5, 60));
        if (restartWeatherTimer) weatherTimer.Start();
        var restartHardwareTimer = hardwareTimer.IsEnabled;
        hardwareTimer.Stop();
        hardwareTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(preferences.WidgetHardwareUpdateIntervalSeconds, 2, 30));
        if (restartHardwareTimer) hardwareTimer.Start();

        // 1. Background-only Opacity (Foreground texts, clock and buttons remain 100% crisp & solid)
        var op = Math.Clamp(preferences.WidgetOpacity, 0.0, 1.0);
        var weatherOp = Math.Clamp(preferences.WidgetWeatherOpacity, 0.2, 1.0);
        var hardwareOp = Math.Clamp(preferences.WidgetHardwareOpacity, 0.2, 1.0);
        var wallpaperOp = Math.Clamp(preferences.WidgetWallpaperOpacity, 0.2, 1.0);
        GlassRootBorder.Opacity = 1.0;
        HeaderActionsStack.Opacity = op <= 0.05 ? 0.0 : 0.35;
        WeatherPopupBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(weatherOp * 255), 0x16, 0x29, 0x38));
        HardwarePopupBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(hardwareOp * 255), 0x16, 0x29, 0x38));
        WallpaperPopupBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(wallpaperOp * 255), 0x16, 0x29, 0x38));

        if (op <= 0.05)
        {
            // 0% Opacity: Pure floating text/controls directly on desktop wallpaper with zero container or box outline
            GlassRootBorder.Background = Brushes.Transparent;
            GlassRootBorder.BorderBrush = Brushes.Transparent;
            GlassRootBorder.BorderThickness = new Thickness(0);
            GlassRootBorder.Effect = null;

            WeatherChip.Background = Brushes.Transparent;
            WeatherChip.BorderBrush = Brushes.Transparent;
            WeatherChip.BorderThickness = new Thickness(0);

            HardwareChip.Background = Brushes.Transparent;
            HardwareChip.BorderBrush = Brushes.Transparent;
            HardwareChip.BorderThickness = new Thickness(0);

            WallpaperPanel.Background = Brushes.Transparent;
            WallpaperPanel.BorderBrush = Brushes.Transparent;
            WallpaperPanel.BorderThickness = new Thickness(0);
        }
        else
        {
            GlassRootBorder.BorderThickness = new Thickness(1.2);
            GlassRootBorder.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 24, ShadowDepth = 4, Opacity = Math.Clamp(op * 0.7, 0.2, 0.6) };

            byte bgAlpha = (byte)Math.Clamp((int)(op * 255), 10, 255);
            byte borderAlpha = (byte)Math.Clamp((int)(op * 180 + 35), 20, 240);
            byte chipBgAlpha = (byte)Math.Clamp((int)(op * 38), 6, 75);
            byte chipBorderAlpha = (byte)Math.Clamp((int)(op * 51), 10, 100);

            GlassRootBorder.Background = new SolidColorBrush(Color.FromArgb(bgAlpha, 0x0B, 0x1A, 0x28));
            GlassRootBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(borderAlpha, 0x4D, 0x7B, 0x99));

            WeatherChip.Background = new SolidColorBrush(Color.FromArgb(chipBgAlpha, 0x00, 0x20, 0x33));
            WeatherChip.BorderBrush = new SolidColorBrush(Color.FromArgb(chipBorderAlpha, 0x4A, 0x80, 0xA3));
            WeatherChip.BorderThickness = new Thickness(1);

            HardwareChip.Background = new SolidColorBrush(Color.FromArgb(chipBgAlpha, 0x00, 0x20, 0x33));
            HardwareChip.BorderBrush = new SolidColorBrush(Color.FromArgb(chipBorderAlpha, 0x4A, 0x80, 0xA3));
            HardwareChip.BorderThickness = new Thickness(1);

            WallpaperPanel.Background = new SolidColorBrush(Color.FromArgb(chipBgAlpha, 0x00, 0x00, 0x00));
            WallpaperPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(chipBorderAlpha, 0x40, 0x6B, 0x87));
            WallpaperPanel.BorderThickness = new Thickness(1);
        }

        EnableAcrylicBlur();

        // 2. Compact Mode & Container Padding
        if (preferences.WidgetCompactMode)
        {
            CompactModeBtn.Content = "🗖";
            CompactModeBtn.ToolTip = "حالت نمایش: گسترده (Expanded Mode)";
            WallpaperPanel.Visibility = Visibility.Collapsed;
            QuickActionsPanel.Visibility = Visibility.Collapsed;
            GlassRootBorder.Padding = new Thickness(10, 8, 10, 8);
        }
        else
        {
            CompactModeBtn.Content = "🗕";
            CompactModeBtn.ToolTip = "حالت نمایش: فشرده (Compact Mode)";
            WallpaperPanel.Visibility = preferences.WidgetShowWallpaperInfo ? Visibility.Visible : Visibility.Collapsed;
            QuickActionsPanel.Visibility = preferences.WidgetShowQuickActions ? Visibility.Visible : Visibility.Collapsed;
            GlassRootBorder.Padding = new Thickness(14);
        }

        // 3. Digital Clock & Calendar Badges (Adaptive Zero-Gap Layout)
        ClockRow.Visibility = preferences.WidgetShowClock ? Visibility.Visible : Visibility.Collapsed;
        PersianDateBadge.Visibility = preferences.WidgetShowPersianDate ? Visibility.Visible : Visibility.Collapsed;
        GregorianDateBadge.Visibility = preferences.WidgetShowGregorianDate ? Visibility.Visible : Visibility.Collapsed;
        HijriDateBadge.Visibility = preferences.WidgetShowHijriDate ? Visibility.Visible : Visibility.Collapsed;

        var anyDate = preferences.WidgetShowPersianDate || preferences.WidgetShowGregorianDate || preferences.WidgetShowHijriDate;
        CalendarBadgesWrap.Visibility = anyDate ? Visibility.Visible : Visibility.Collapsed;
        TimeAndDateStack.Visibility = (preferences.WidgetShowClock || anyDate) ? Visibility.Visible : Visibility.Collapsed;

        // 4. Smart Adaptive Weather & Hardware Chips Row (Zero Empty Space)
        var showWeather = preferences.WidgetShowWeather;
        var showHardware = preferences.WidgetShowHardware;
        if (!showWeather && !showHardware)
        {
            ChipsWrap.Visibility = Visibility.Collapsed;
        }
        else
        {
            ChipsWrap.Visibility = Visibility.Visible;
            WeatherChip.Visibility = showWeather ? Visibility.Visible : Visibility.Collapsed;
            HardwareChip.Visibility = showHardware ? Visibility.Visible : Visibility.Collapsed;
            WeatherChip.Margin = (showWeather && showHardware)
                ? new Thickness(0, 0, 8, 4)
                : new Thickness(0, 0, 0, 4);
            HardwareChip.Margin = new Thickness(0, 0, 0, 4);
        }

        // 5. Adaptive Vertical Spacing (Eliminates orphan gaps when bottom cards collapse)
        bool hasAfterClock = ChipsWrap.Visibility == Visibility.Visible || WallpaperPanel.Visibility == Visibility.Visible || QuickActionsPanel.Visibility == Visibility.Visible;
        ClockPanel.Margin = new Thickness(0, 0, 0, hasAfterClock ? 8 : 0);

        bool hasAfterChips = WallpaperPanel.Visibility == Visibility.Visible || QuickActionsPanel.Visibility == Visibility.Visible;
        ChipsWrap.Margin = new Thickness(0, 0, 0, hasAfterChips ? 8 : 0);

        bool hasAfterWallpaper = QuickActionsPanel.Visibility == Visibility.Visible;
        WallpaperPanel.Margin = new Thickness(0, 0, 0, hasAfterWallpaper ? 8 : 0);

        // 6. Context Menu checkmarks
        MenuToggleCompact.IsChecked = preferences.WidgetCompactMode;
        MenuToggleClock.IsChecked = preferences.WidgetShowClock;
        MenuToggleSeconds.IsChecked = preferences.WidgetShowSeconds;
        MenuTogglePersianDate.IsChecked = preferences.WidgetShowPersianDate;
        MenuToggleGregorianDate.IsChecked = preferences.WidgetShowGregorianDate;
        MenuToggleHijriDate.IsChecked = preferences.WidgetShowHijriDate;
        MenuToggleWeather.IsChecked = preferences.WidgetShowWeather;
        MenuToggleHardware.IsChecked = preferences.WidgetShowHardware;
        MenuToggleWallpaper.IsChecked = preferences.WidgetShowWallpaperInfo;
        MenuToggleActions.IsChecked = preferences.WidgetShowQuickActions;
        MenuToggleAutostart.IsChecked = WindowsIntegration.IsWidgetAutostartEnabled();

        ApplyPinMode();
        UpdateHardware();
        UpdateWallpaperInfo();
        _ = UpdateWeatherAsync();
    }

    void ApplyPinMode()
    {
        var mode = preferences.WidgetPinMode ?? "Desktop";
        DesktopPinning.ApplyPinMode(this, mode);

        PinModeBtn.Content = mode switch
        {
            "TopMost" => "📌",
            "Normal" => "🔲",
            _ => "🪟"
        };
        PinModeBtn.ToolTip = mode switch
        {
            "TopMost" => "حالت: همیشه روی همه پنجره‌ها (TopMost)",
            "Normal" => "حالت: پنجره عادی",
            _ => "حالت: چسبیده به پس‌زمینه دسکتاپ (والپیپر)"
        };
    }

    protected override void OnClosed(EventArgs e)
    {
        clockTimer.Stop(); hardwareTimer.Stop(); weatherTimer.Stop(); weatherPopupCloseTimer.Stop(); hardwarePopupCloseTimer.Stop(); wallpaperPopupCloseTimer.Stop();
        base.OnClosed(e);
    }

    void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = preferences.WidgetShowSeconds ? now.ToString("HH:mm:ss") : now.ToString("HH:mm");
        PersianDateText.Text = PersianDateHelper.GetFormattedPersianDate(now);
        GregorianDateText.Text = PersianDateHelper.GetFormattedGregorianDate(now);
        HijriDateText.Text = PersianDateHelper.GetFormattedHijriDate(now);
    }

    void UpdateHardware()
    {
        if (!preferences.WidgetShowHardware) return;
        try
        {
            var hw = HardwareMonitor.GetCurrentStatus(
                preferences.WidgetShowDiskInfo,
                preferences.WidgetShowNetworkInfo);
            CpuText.Text = hw.CpuSummary;
            CpuText.Foreground = hw.CpuPercent switch
            {
                > 85 => new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B)),
                > 60 => new SolidColorBrush(Color.FromRgb(0xF5, 0xD0, 0x61)),
                _ => new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0xD4))
            };
            RamAndBatteryText.Text = hw.HasBattery 
                ? $"{hw.RamSummary} | {hw.BatterySummary}" 
                : hw.RamSummary;
            UpdateHardwarePopup(hw);
        }
        catch (Exception ex)
        {
            Store.Log("Widget Hardware update warning: " + ex.Message);
        }
    }

    public async Task UpdateWeatherAsync(bool force = false)
    {
        if (!preferences.WidgetShowWeather) return;
        try
        {
            var city = string.IsNullOrWhiteSpace(preferences.WidgetCity) ? "تهران" : preferences.WidgetCity;
            currentWeather = await WeatherService.GetWeatherAsync(
                city,
                force,
                preferences.WidgetWeatherUpdateIntervalMinutes,
                preferences.WidgetShowWeatherAirQuality);
            if (currentWeather != null)
            {
                WeatherIconText.Text = currentWeather.ConditionIcon;
                WeatherCityText.Text = currentWeather.City;
                WeatherTempText.Text = currentWeather.FormattedTemperature;
                WeatherConditionText.Text = currentWeather.ConditionText;
                UpdateWeatherTooltip(currentWeather);
                UpdateWallpaperStatus();
            }
        }
        catch (Exception ex)
        {
            Store.Log("Widget Weather update warning: " + ex.Message);
        }
    }

    public async Task RefreshWidgetAsync()
    {
        UpdateClock();
        UpdateHardware();
        UpdateWallpaperInfo();
        await UpdateWeatherAsync(true);
    }

    void UpdateWeatherTooltip(WeatherInfo weather)
    {
        TooltipCityText.Text = weather.City;
        TooltipConditionText.Text = weather.ConditionText;
        TooltipTempText.Text = weather.FormattedTemperature;
        TooltipIconText.Text = weather.ConditionIcon;
        TooltipFeelsLikeText.Text = $"🌡️ دمای حسی: {Math.Round(weather.ApparentTemperatureC, 1)}°";
        TooltipHumidityText.Text = $"💧 رطوبت: {weather.RelativeHumidity}%";
        TooltipVisibilityText.Text = $"👁️ دید: {weather.VisibilityMeters / 1000d:0.#} km";
        TooltipWindText.Text = $"💨 باد: {weather.WindSpeedKmh:0.#} km/h";
        TooltipPressureText.Text = $"🧭 فشار: {weather.SurfacePressureHpa:0} hPa";
        TooltipUpdatedText.Text = $"🕘 بروزرسانی: {weather.LastUpdated:HH:mm}";
        WeatherSolarDetailsText.Visibility = preferences.WidgetShowWeatherSolarDetails ? Visibility.Visible : Visibility.Collapsed;
        if (preferences.WidgetShowWeatherSolarDetails)
        {
            var sunrise = weather.Sunrise?.ToString("HH:mm") ?? "—";
            var sunset = weather.Sunset?.ToString("HH:mm") ?? "—";
            var uvIndex = weather.UvIndexMaximum is double uv ? uv.ToString("0.#", CultureInfo.InvariantCulture) : "—";
            WeatherSolarDetailsText.Text = $"🌅 طلوع {sunrise} • غروب {sunset}   ☀️ بیشینه UV: {uvIndex}";
        }
        WeatherAirQualityText.Visibility = preferences.WidgetShowWeatherAirQuality ? Visibility.Visible : Visibility.Collapsed;
        if (preferences.WidgetShowWeatherAirQuality)
        {
            var aqi = weather.UsAirQualityIndex;
            var pm25 = weather.FineParticulateMicrogramsPerCubicMeter?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—";
            var pm10 = weather.CoarseParticulateMicrogramsPerCubicMeter?.ToString("0.#", CultureInfo.InvariantCulture) ?? "—";
            WeatherAirQualityText.Text = $"🌫️ کیفیت هوا: {WeatherService.AirQualityDescription(aqi)} (US AQI {aqi?.ToString(CultureInfo.InvariantCulture) ?? "—"}) • PM2.5 {pm25} • PM10 {pm10}";
        }

        ForecastDaysPanel.Children.Clear();
        var culture = new CultureInfo("fa-IR");
        foreach (var day in weather.Forecast.Take(4))
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dayText = new TextBlock { Text = day.Date.ToString("dddd", culture), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xC6, 0xD9, 0xE2)) };
            var condition = new TextBlock { Text = $"{day.ConditionIcon}  {day.ConditionText}", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xEB, 0xD9)), TextTrimming = TextTrimming.CharacterEllipsis };
            var temperatures = new TextBlock { Text = $"{Math.Round(day.MaximumTemperatureC)}° / {Math.Round(day.MinimumTemperatureC)}°  💧{day.PrecipitationProbability}%", FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0xEA, 0xF2)), FlowDirection = FlowDirection.LeftToRight };
            Grid.SetColumn(dayText, 0); Grid.SetColumn(condition, 1); Grid.SetColumn(temperatures, 2);
            row.Children.Add(dayText); row.Children.Add(condition); row.Children.Add(temperatures);
            ForecastDaysPanel.Children.Add(row);
        }
    }

    public void UpdateWallpaperInfo()
    {
        try
        {
            currentPhoto = Store.CurrentDesktopPhoto();
            if (currentPhoto != null)
            {
                WallpaperTitleText.Text = string.IsNullOrWhiteSpace(currentPhoto.Title) ? "منظره روز ویندوز" : currentPhoto.Title;
                WallpaperCreditText.Text = string.IsNullOrWhiteSpace(currentPhoto.Copyright) ? $"{currentPhoto.Source} • {currentPhoto.Market}" : currentPhoto.Copyright;
                WallpaperPopupFavoriteButton.Content = preferences.Favorites.Contains(currentPhoto.Id)
                    ? "ستاره‌دار ⭐"
                    : "علاقه‌مندی ❤️";
                WallpaperSourceButton.IsEnabled = false;
                var resolution = "وضوح نامشخص";
                if (File.Exists(currentPhoto.FilePath))
                {
                    using (var stream = File.OpenRead(currentPhoto.FilePath))
                    {
                        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        if (decoder.Frames.Count > 0)
                            resolution = $"{decoder.Frames[0].PixelWidth}×{decoder.Frames[0].PixelHeight}";
                    }

                    var thumbnail = new BitmapImage();
                    thumbnail.BeginInit();
                    thumbnail.CacheOption = BitmapCacheOption.OnLoad;
                    thumbnail.DecodePixelWidth = 480;
                    thumbnail.UriSource = new Uri(Path.GetFullPath(currentPhoto.FilePath));
                    thumbnail.EndInit();
                    thumbnail.Freeze();
                    WallpaperPreviewImage.Source = thumbnail;
                    WallpaperPreviewImage.Visibility = Visibility.Visible;
                    WallpaperDetailsText.Text = $"{currentPhoto.Source} • {currentPhoto.Date} • {resolution}";
                }
                else
                {
                    WallpaperPreviewImage.Source = null;
                    WallpaperPreviewImage.Visibility = Visibility.Collapsed;
                    WallpaperDetailsText.Text = $"{currentPhoto.Source} • {currentPhoto.Date} • فایل تصویر موجود نیست";
                }
                FavoriteBtn.Content = WallpaperPopupFavoriteButton.Content;
                try
                {
                    SourceHttp.Validate(currentPhoto.SourcePage);
                    WallpaperSourceButton.IsEnabled = true;
                }
                catch (InvalidDataException)
                {
                    WallpaperSourceButton.IsEnabled = false;
                }
            }
            else
            {
                WallpaperPreviewImage.Source = null;
                WallpaperPreviewImage.Visibility = Visibility.Collapsed;
                WallpaperDetailsText.Text = "اطلاعات والپیپر فعال در دسترس نیست.";
                WallpaperSourceButton.IsEnabled = false;
            }

            UpdateWallpaperStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException or FormatException)
        {
            Store.Log("Widget Wallpaper info warning: " + ex.Message);
        }
    }

    void UpdateWallpaperStatus()
    {
        try
        {
            var status = Store.ReadWallpaperUpdateStatus();
            var culture = new CultureInfo("fa-IR");
            var lastSuccess = status.LastSuccessfulAtUtc is DateTimeOffset success
                ? success.ToLocalTime().ToString("yyyy/MM/dd HH:mm", culture)
                : "هنوز ثبت نشده";
            var lastAttempt = status.LastAttemptAtUtc is DateTimeOffset attempt
                ? attempt.ToLocalTime().ToString("HH:mm", culture)
                : "هنوز ثبت نشده";
            var runState = status.LastRunState switch
            {
                "Running" => "در حال اجرا",
                "Succeeded" => "موفق",
                "Failed" => "ناموفق",
                "Paused" => "مکث‌شده",
                _ => "ثبت نشده"
            };
            var nextRun = "فعال نیست";
            if (preferences.WallpaperScheduleEnabled == true && preferences.WallpaperSchedulePaused)
            {
                nextRun = "مکث شده";
            }
            else if (preferences.WallpaperScheduleEnabled == true &&
                TimeOnly.TryParseExact(preferences.DailyTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dailyTime))
            {
                var next = WallpaperEngine.GetNextScheduledRun(DateTime.Now, dailyTime);
                nextRun = next.ToString("yyyy/MM/dd HH:mm", culture);
            }
            else if (preferences.WallpaperScheduleEnabled is null)
            {
                nextRun = $"وضعیت تسک نامشخص • ساعت تنظیم‌شده {preferences.DailyTime}";
            }

            UpdateStatusText.Text = $"وضعیت اجرا: {runState} • آخرین تلاش: {lastAttempt}\nآخرین موفقیت: {lastSuccess}\nاجرای روزانه بعدی: {nextRun}";
            WeatherConnectivityText.Text = currentWeather == null
                ? "🌐 اتصال هواشناسی: هنوز بررسی نشده"
                : currentWeather.IsSuccess
                    ? $"🌐 اتصال هواشناسی: آنلاین • {currentWeather.LastUpdated:HH:mm}"
                    : "🌐 اتصال هواشناسی: آفلاین";
            UpdateErrorText.Text = string.IsNullOrWhiteSpace(status.LastError)
                ? string.Empty
                : $"آخرین خطا: {status.LastError}";
            UpdateErrorText.Visibility = string.IsNullOrWhiteSpace(status.LastError)
                ? Visibility.Collapsed
                : Visibility.Visible;
            WallpaperScheduleButton.Content = preferences.WallpaperScheduleEnabled == false
                ? "زمان‌بندی تنظیم نشده"
                : preferences.WallpaperScheduleEnabled == true && preferences.WallpaperSchedulePaused
                    ? "ادامهٔ زمان‌بندی"
                    : preferences.WallpaperScheduleEnabled == true
                        ? "مکث زمان‌بندی"
                        : "مکث/ادامه (وضعیت نامشخص)";
            WallpaperScheduleButton.IsEnabled = preferences.WallpaperScheduleEnabled != false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Store.Log("Widget update status warning: " + ex.Message);
            UpdateStatusText.Text = "وضعیت به‌روزرسانی قابل خواندن نیست.";
            UpdateErrorText.Text = ex.Message;
            UpdateErrorText.Visibility = Visibility.Visible;
        }
    }

    void Window_MouseEnter(object sender, MouseEventArgs e)
    {
        HeaderActionsStack.Opacity = 1.0;
    }

    void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        var op = Math.Clamp(preferences.WidgetOpacity, 0.0, 1.0);
        HeaderActionsStack.Opacity = op <= 0.05 ? 0.0 : 0.35;
    }

    void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
            SnapToScreenEdges();
        }
    }

    void SnapToScreenEdges()
    {
        const double snapThreshold = 24.0;
        var workArea = SystemParameters.WorkArea;

        var curW = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? 320 : Width);
        var curH = ActualHeight > 0 ? ActualHeight : (double.IsNaN(Height) ? 140 : Height);
        if (Math.Abs(Left - workArea.Left) < snapThreshold) Left = workArea.Left + 10;
        if (Math.Abs((Left + curW) - workArea.Right) < snapThreshold) Left = workArea.Right - curW - 10;
        if (Math.Abs(Top - workArea.Top) < snapThreshold) Top = workArea.Top + 10;
        if (Math.Abs((Top + curH) - workArea.Bottom) < snapThreshold) Top = workArea.Bottom - curH - 10;

        preferences = Store.UpdateSettings(p => { p.WidgetLeft = Left; p.WidgetTop = Top; });
    }

    void Window_LocationChanged(object sender, EventArgs e)
    {
        if (IsLoaded && WindowState == WindowState.Normal)
        {
            try
            {
                preferences = Store.UpdateSettings(p => { p.WidgetLeft = Left; p.WidgetTop = Top; });
            }
            catch (Exception ex)
            {
                Store.Log("Widget LocationChanged save warning: " + ex.Message);
            }
        }
    }

    void PinModeBtn_Click(object sender, RoutedEventArgs e)
    {
        var currentMode = Store.Settings.WidgetPinMode ?? "Desktop";
        preferences.WidgetPinMode = currentMode switch
        {
            "Desktop" => "Normal",
            "Normal" => "TopMost",
            _ => "Desktop"
        };
        preferences = Store.UpdateSettings(p => p.WidgetPinMode = preferences.WidgetPinMode);
        ApplyPinMode();
    }

    void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.ShowDesktopWidget = false);
        Hide();
    }

    async void NextWallpaper_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            WallpaperTitleText.Text = "در حال دریافت تصویر بعدی…";
            await new WallpaperEngine().UpdateAsync();
            UpdateWallpaperInfo();
        }
        catch (Exception ex)
        {
            WallpaperTitleText.Text = "خطا در تغییر تصویر: " + ex.Message;
        }
    }

    void Favorite_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (currentPhoto == null) return;
            preferences = Store.UpdateSettings(p => { if (!p.Favorites.Remove(currentPhoto.Id)) p.Favorites.Add(currentPhoto.Id); });
            FavoriteBtn.Content = preferences.Favorites.Contains(currentPhoto.Id) ? "ستاره‌دار ⭐" : "علاقه‌مندی ❤️";
        }
        catch (Exception ex)
        {
            Store.Log("Widget Favorite_Click warning: " + ex.Message);
        }
    }

    void SyncAccent_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (currentPhoto != null && File.Exists(currentPhoto.FilePath))
            {
                WindowsIntegration.SyncWindowsAccentColor(currentPhoto.FilePath);
            }
        }
        catch (Exception ex)
        {
            Store.Log("Widget SyncAccent_Click warning: " + ex.Message);
        }
    }

    void OpenApp_Click(object sender, RoutedEventArgs e)
    {
        App.ShowMainWindow();
    }

    void WallpaperCard_MouseEnter(object sender, MouseEventArgs e)
    {
        wallpaperPopupCloseTimer.Stop();
        UpdateWallpaperInfo();
        WallpaperPopup.IsOpen = true;
    }

    void WallpaperCard_MouseLeave(object sender, MouseEventArgs e)
    {
        wallpaperPopupCloseTimer.Stop();
        wallpaperPopupCloseTimer.Start();
    }

    void WallpaperPopup_MouseEnter(object sender, MouseEventArgs e)
    {
        wallpaperPopupCloseTimer.Stop();
    }

    void WallpaperPopup_MouseLeave(object sender, MouseEventArgs e)
    {
        wallpaperPopupCloseTimer.Stop();
        wallpaperPopupCloseTimer.Start();
    }

    void CachedPreviousWallpaper_Click(object sender, RoutedEventArgs e)
        => ChangeCachedWallpaper(older: true);

    void CachedNextWallpaper_Click(object sender, RoutedEventArgs e)
        => ChangeCachedWallpaper(older: false);

    void ChangeCachedWallpaper(bool older)
    {
        try
        {
            var current = currentPhoto ?? throw new InvalidOperationException("اطلاعات والپیپر فعال در دسترس نیست.");
            var archive = Store.Read(Path.Combine(Store.Root, "archive.json"), new List<Photo>())
                .Where(photo => File.Exists(photo.FilePath))
                .OrderByDescending(photo => photo.Date, StringComparer.Ordinal)
                .ToList();
            var currentIndex = archive.FindIndex(photo => photo.Id == current.Id);
            if (currentIndex < 0)
                throw new InvalidOperationException("والپیپر فعلی در آرشیو محلی پیدا نشد.");

            var targetIndex = currentIndex + (older ? 1 : -1);
            if (targetIndex < 0 || targetIndex >= archive.Count)
                throw new InvalidOperationException(older
                    ? "تصویر قدیمی‌تری در آرشیو موجود نیست."
                    : "تصویر جدیدتری در آرشیو موجود نیست.");

            var photo = archive[targetIndex];
            WindowsIntegration.SetDesktop(photo.FilePath, preferences.Fit);
            Store.RecordDesktopPhoto(photo);
            Store.RecordWallpaperUpdateSucceeded();
            UpdateWallpaperInfo();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.ComponentModel.Win32Exception or JsonException or ArgumentException)
        {
            Store.Log("Widget cached wallpaper navigation warning: " + ex.Message);
            UpdateErrorText.Text = "تغییر والپیپر انجام نشد: " + ex.Message;
            UpdateErrorText.Visibility = Visibility.Visible;
        }
    }

    void OpenWallpaperSource_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var photo = currentPhoto ?? throw new InvalidOperationException("اطلاعات والپیپر فعال در دسترس نیست.");
            var uri = SourceHttp.Validate(photo.SourcePage);
            WindowsIntegration.Open(uri.AbsoluteUri);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException)
        {
            Store.Log("Widget wallpaper source open warning: " + ex.Message);
            UpdateErrorText.Text = "صفحهٔ منبع باز نشد: " + ex.Message;
            UpdateErrorText.Visibility = Visibility.Visible;
        }
    }

    void ToggleWallpaperSchedule_Click(object sender, RoutedEventArgs e)
    {
        if (preferences.WallpaperScheduleEnabled == false)
        {
            App.ShowMainWindow();
            return;
        }

        try
        {
            preferences = Store.UpdateSettings(settings => settings.WallpaperSchedulePaused = !settings.WallpaperSchedulePaused);
            WallpaperSchedulePausedCheckSync();
            UpdateWallpaperStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Store.Log("Widget schedule toggle warning: " + ex.Message);
            UpdateErrorText.Text = "وضعیت زمان‌بندی ذخیره نشد: " + ex.Message;
            UpdateErrorText.Visibility = Visibility.Visible;
        }
    }

    void WallpaperSchedulePausedCheckSync()
    {
        if (Application.Current?.MainWindow is MainWindow mainWindow)
            mainWindow.SynchronizeSchedulePaused(preferences.WallpaperSchedulePaused);
    }

    async void WeatherChip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        WeatherConditionText.Text = "در حال به‌روزرسانی…";
        await UpdateWeatherAsync(true);
    }

    void WeatherChip_MouseEnter(object sender, MouseEventArgs e)
    {
        weatherPopupCloseTimer.Stop();
        WeatherPopup.IsOpen = true;
    }

    void WeatherChip_MouseLeave(object sender, MouseEventArgs e)
    {
        weatherPopupCloseTimer.Stop();
        weatherPopupCloseTimer.Start();
    }

    void HardwareChip_MouseEnter(object sender, MouseEventArgs e)
    {
        hardwarePopupCloseTimer.Stop();
        HardwarePopup.IsOpen = true;
    }

    void HardwareChip_MouseLeave(object sender, MouseEventArgs e)
    {
        hardwarePopupCloseTimer.Stop();
        hardwarePopupCloseTimer.Start();
    }

    void HardwarePopup_MouseEnter(object sender, MouseEventArgs e)
    {
        hardwarePopupCloseTimer.Stop();
    }

    void HardwarePopup_MouseLeave(object sender, MouseEventArgs e)
    {
        hardwarePopupCloseTimer.Stop();
        hardwarePopupCloseTimer.Start();
    }

    void HardwarePopupRefresh_Click(object sender, RoutedEventArgs e)
    {
        HardwarePopupRefreshButton.IsEnabled = false;
        HardwarePopupRefreshButton.Content = "در حال به‌روزرسانی…";
        try
        {
            UpdateHardware();
        }
        finally
        {
            HardwarePopupRefreshButton.Content = "🔄 به‌روزرسانی اکنون";
            HardwarePopupRefreshButton.IsEnabled = true;
        }
    }

    void WeatherPopup_MouseEnter(object sender, MouseEventArgs e)
    {
        weatherPopupCloseTimer.Stop();
    }

    void WeatherPopup_MouseLeave(object sender, MouseEventArgs e)
    {
        weatherPopupCloseTimer.Stop();
        weatherPopupCloseTimer.Start();
    }

    async void TooltipRefresh_Click(object sender, RoutedEventArgs e)
    {
        TooltipRefreshButton.IsEnabled = false;
        TooltipRefreshButton.Content = "در حال به‌روزرسانی…";
        try
        {
            await RefreshWidgetAsync();
        }
        finally
        {
            TooltipRefreshButton.Content = "🔄 به‌روزرسانی همهٔ اطلاعات";
            TooltipRefreshButton.IsEnabled = true;
        }
    }

    async void MenuRefreshWidget_Click(object sender, RoutedEventArgs e)
    {
        MenuRefreshWidget.IsEnabled = false;
        try
        {
            await RefreshWidgetAsync();
        }
        finally
        {
            MenuRefreshWidget.IsEnabled = true;
        }
    }

    // Context Menu Handlers
    void MenuPinDesktop_Click(object sender, RoutedEventArgs e)
    {
        preferences.WidgetPinMode = "Desktop";
        preferences = Store.UpdateSettings(p => p.WidgetPinMode = preferences.WidgetPinMode);
        ApplyPinMode();
    }

    void MenuPinNormal_Click(object sender, RoutedEventArgs e)
    {
        preferences.WidgetPinMode = "Normal";
        preferences = Store.UpdateSettings(p => p.WidgetPinMode = preferences.WidgetPinMode);
        ApplyPinMode();
    }

    void MenuPinTopMost_Click(object sender, RoutedEventArgs e)
    {
        preferences.WidgetPinMode = "TopMost";
        preferences = Store.UpdateSettings(p => p.WidgetPinMode = preferences.WidgetPinMode);
        ApplyPinMode();
    }

    void MenuToggleWeather_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowWeather = !p.WidgetShowWeather);
        ApplyPreferences();
    }

    void MenuToggleHardware_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowHardware = !p.WidgetShowHardware);
        ApplyPreferences();
    }

    void MenuToggleClock_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowClock = !p.WidgetShowClock);
        ApplyPreferences();
    }

    void CompactModeBtn_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetCompactMode = !p.WidgetCompactMode);
        ApplyPreferences();
    }

    void MenuToggleCompact_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetCompactMode = !p.WidgetCompactMode);
        ApplyPreferences();
    }

    void MenuToggleSeconds_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowSeconds = !p.WidgetShowSeconds);
        UpdateClock();
        ApplyPreferences();
    }

    void MenuTogglePersianDate_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowPersianDate = !p.WidgetShowPersianDate);
        ApplyPreferences();
    }

    void MenuToggleGregorianDate_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowGregorianDate = !p.WidgetShowGregorianDate);
        ApplyPreferences();
    }

    void MenuToggleHijriDate_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowHijriDate = !p.WidgetShowHijriDate);
        ApplyPreferences();
    }

    void MenuToggleAutostart_Click(object sender, RoutedEventArgs e)
    {
        var isEnabled = WindowsIntegration.IsWidgetAutostartEnabled();
        var desired = !isEnabled;
        WindowsIntegration.SetWidgetAutostart(desired);
        preferences = Store.UpdateSettings(p => p.WidgetAutostart = desired);
        ApplyPreferences();
    }

    void MenuToggleWallpaper_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowWallpaperInfo = !p.WidgetShowWallpaperInfo);
        ApplyPreferences();
    }

    void MenuToggleActions_Click(object sender, RoutedEventArgs e)
    {
        preferences = Store.UpdateSettings(p => p.WidgetShowQuickActions = !p.WidgetShowQuickActions);
        ApplyPreferences();
    }

    void MenuOpacity_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem item && TryParseOpacity(item.Tag?.ToString(), out var op))
        {
            preferences = Store.UpdateSettings(p => p.WidgetOpacity = op);
            ApplyPreferences();
        }
    }
    internal static bool TryParseOpacity(string? value, out double opacity) => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out opacity);
}
