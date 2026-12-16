using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SahandNama;

public partial class MainWindow : Window
{
    Preferences preferences = new();
    Preferences editorBaseline = new();
    List<Photo> photos = [];
    Photo Selected => Gallery.SelectedItem as Photo ?? throw new InvalidOperationException("ابتدا یک تصویر انتخاب کنید.");
    bool busy;
    DiagnosticReport? diagnosticReport;
    System.Windows.Interop.HwndSource? hwndSource;

    public MainWindow()
    {
        InitializeComponent();
        Title = Brand.Title;
        MarketBox.ItemsSource = BingClient.Markets; LockMarketBox.ItemsSource = BingClient.Markets;
        ResolutionBox.ItemsSource = BingClient.Resolutions;
        FitBox.ItemsSource = new[] { "Fill", "Fit", "Stretch", "Center", "Span" };
        try { preferences = Store.Settings; }
        catch (Exception ex) { StatusText.Text = "خطا در خواندن تنظیمات؛ پیش‌فرض‌ها نمایش داده می‌شوند: " + ex.Message; }
        editorBaseline = Store.CloneSettings(preferences);
        DesktopSourceBox.ItemsSource = SourceCatalog.Options; LockSourceBox.ItemsSource = SourceCatalog.Options;
        DesktopSourceBox.SelectedValue = preferences.DesktopSource; LockSourceBox.SelectedValue = preferences.LockSource;
        DesktopFolderBox.Text = string.IsNullOrWhiteSpace(preferences.DesktopFolder) ? preferences.NetworkSharePath : preferences.DesktopFolder;
        LockFolderBox.Text = string.IsNullOrWhiteSpace(preferences.LockFolder) ? preferences.LockNetworkSharePath : preferences.LockFolder;
        MarketBox.SelectedItem = preferences.Market; LockMarketBox.SelectedItem = preferences.LockMarket;
        ResolutionBox.SelectedItem = preferences.Resolution; FitBox.SelectedItem = preferences.Fit;
        DesktopModeBox.SelectedIndex = PhotoSelection.DesktopMode(preferences) == "Random" ? 1 : 0;
        LockModeBox.SelectedIndex = PhotoSelection.LockMode(preferences) switch { "Daily" => 1, "Random" => 2, "Previous" => 3, _ => 0 };
        DesktopCheck.IsChecked = preferences.Desktop; LockCheck.IsChecked = preferences.LockScreen;
        TimeBox.Text = preferences.DailyTime;
        QuickSourceBox.ItemsSource = SourceCatalog.Options; QuickSourceBox.SelectedIndex = 0;
        ServerModeCheck.IsChecked = preferences.IsServerMode || WindowsIntegration.IsWindowsServer();
        ServerShareBox.Text = WindowsIntegration.GetDefaultServerSharePath(preferences.ServerShareName);
        HotkeysCheck.IsChecked = preferences.EnableGlobalHotkeys;
        DesktopWidgetCheck.IsChecked = preferences.ShowDesktopWidget;
        AccentColorCheck.IsChecked = preferences.SyncWindowsAccentColor;

        // Desktop Widget rich controls initialization
        WidgetCityBox.ItemsSource = WeatherService.Cities.Select(c => c.PersianName).ToList();
        WidgetCityBox.SelectedItem = WeatherService.FindCity(preferences.WidgetCity).PersianName;
        WidgetWeatherRefreshBox.SelectedIndex = WeatherService.SupportedRefreshIntervalMinutes
            .ToList()
            .IndexOf(preferences.WidgetWeatherUpdateIntervalMinutes);
        if (WidgetWeatherRefreshBox.SelectedIndex < 0)
            WidgetWeatherRefreshBox.SelectedIndex = 2;
        WidgetHardwareRefreshBox.SelectedIndex = HardwareMonitor.SupportedSampleIntervalsSeconds
            .ToList()
            .IndexOf(preferences.WidgetHardwareUpdateIntervalSeconds);
        if (WidgetHardwareRefreshBox.SelectedIndex < 0)
            WidgetHardwareRefreshBox.SelectedIndex = 0;
        WidgetPinModeBox.SelectedIndex = preferences.WidgetPinMode switch { "Normal" => 1, "TopMost" => 2, _ => 0 };
        WidgetOpacitySlider.Value = Math.Round(Math.Clamp(preferences.WidgetOpacity, 0.0, 1.0) * 100.0);
        WidgetOpacityText.Text = (int)WidgetOpacitySlider.Value == 0 ? "۰٪ (بدون کادر)" : $"{(int)WidgetOpacitySlider.Value}%";
        WidgetWeatherOpacitySlider.Value = Math.Round(Math.Clamp(preferences.WidgetWeatherOpacity, 0.2, 1.0) * 100.0);
        WidgetWeatherOpacityText.Text = $"{(int)WidgetWeatherOpacitySlider.Value}%";
        WidgetHardwareOpacitySlider.Value = Math.Round(Math.Clamp(preferences.WidgetHardwareOpacity, 0.2, 1.0) * 100.0);
        WidgetHardwareOpacityText.Text = $"{(int)WidgetHardwareOpacitySlider.Value}%";
        WidgetWallpaperOpacitySlider.Value = Math.Round(Math.Clamp(preferences.WidgetWallpaperOpacity, 0.2, 1.0) * 100.0);
        WidgetWallpaperOpacityText.Text = $"{(int)WidgetWallpaperOpacitySlider.Value}%";
        WidgetWeatherCheck.IsChecked = preferences.WidgetShowWeather;
        WidgetHardwareCheck.IsChecked = preferences.WidgetShowHardware;
        WidgetClockCheck.IsChecked = preferences.WidgetShowClock;
        WidgetSecondsCheck.IsChecked = preferences.WidgetShowSeconds;
        WidgetPersianDateCheck.IsChecked = preferences.WidgetShowPersianDate;
        WidgetGregorianDateCheck.IsChecked = preferences.WidgetShowGregorianDate;
        WidgetHijriDateCheck.IsChecked = preferences.WidgetShowHijriDate;
        WidgetAutostartCheck.IsChecked = WindowsIntegration.IsWidgetAutostartEnabled();
        WidgetCompactModeCheck.IsChecked = preferences.WidgetCompactMode;
        WidgetWallpaperInfoCheck.IsChecked = preferences.WidgetShowWallpaperInfo;
        WidgetQuickActionsCheck.IsChecked = preferences.WidgetShowQuickActions;
        WidgetWeatherSolarDetailsCheck.IsChecked = preferences.WidgetShowWeatherSolarDetails;
        WidgetWeatherAirQualityCheck.IsChecked = preferences.WidgetShowWeatherAirQuality;
        WidgetDiskInfoCheck.IsChecked = preferences.WidgetShowDiskInfo;
        WidgetNetworkInfoCheck.IsChecked = preferences.WidgetShowNetworkInfo;
        WallpaperSchedulePausedCheck.IsChecked = preferences.WallpaperSchedulePaused;

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        if (preferences.ShowDesktopWidget && App.ActiveWidget == null)
        {
            App.ToggleWidget();
        }
        UpdateSourceControls();
        try { LoadArchive(); } catch (Exception ex) { StatusText.Text = ex.Message; }
    }

    async Task Work(Func<Task> action, string success)
    {
        if (busy) return;
        busy = true; Tabs.IsEnabled = false; BusyBar.Visibility = Visibility.Visible; StatusText.Text = "در حال انجام…";
        try { await action(); StatusText.Text = success; }
        catch (Exception ex)
        {
            Store.Log(ex.ToString());
            var summary = ex.Message.ReplaceLineEndings(" • ");
            StatusText.Text = "عملیات کامل نشد: " + (summary.Length > 240 ? summary[..240] + "… جزئیات در گزارش اجراها." : summary);
            AppDialog.Show(this, ex.Message, "گزارش عملیات");
        }
        finally { busy = false; Tabs.IsEnabled = true; BusyBar.Visibility = Visibility.Collapsed; }
    }

    void SavePreferences()
    {
        if (!TimeOnly.TryParseExact(TimeBox.Text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new ArgumentException("ساعت را با ارقام انگلیسی به شکل 09:00 وارد کنید.");
        preferences.DesktopSource = DesktopSourceBox.SelectedValue as string ?? throw new InvalidOperationException("منبع دسکتاپ را انتخاب کنید.");
        preferences.LockSource = LockSourceBox.SelectedValue as string ?? throw new InvalidOperationException("منبع لاک‌اسکرین را انتخاب کنید.");
        preferences.DesktopFolder = DesktopFolderBox.Text.Trim(); preferences.LockFolder = LockFolderBox.Text.Trim();
        preferences.NetworkSharePath = DesktopFolderBox.Text.Trim(); preferences.LockNetworkSharePath = LockFolderBox.Text.Trim();
        preferences.Market = MarketBox.SelectedItem as string ?? throw new InvalidOperationException("منطقه را انتخاب کنید.");
        preferences.LockMarket = LockMarketBox.SelectedItem as string ?? throw new InvalidOperationException("منطقه دوم را انتخاب کنید.");
        preferences.Resolution = ResolutionBox.SelectedItem as string ?? "UHD";
        preferences.Fit = FitBox.SelectedItem as string ?? "Fill";
        preferences.DesktopMode = (DesktopModeBox.SelectedItem as ComboBoxItem)?.Tag.ToString() ?? "Daily";
        preferences.LockMode = (LockModeBox.SelectedItem as ComboBoxItem)?.Tag.ToString() ?? "Follow";
        preferences.Mode = "Same"; // New independent modes supersede the legacy combined mode.
        preferences.Desktop = DesktopCheck.IsChecked == true; preferences.LockScreen = LockCheck.IsChecked == true;
        preferences.DailyTime = TimeBox.Text;
        preferences.IsServerMode = ServerModeCheck.IsChecked == true;
        preferences.EnableGlobalHotkeys = HotkeysCheck.IsChecked == true;
        preferences.ShowDesktopWidget = DesktopWidgetCheck.IsChecked == true;
        preferences.SyncWindowsAccentColor = AccentColorCheck.IsChecked == true;

        // Save widget customizations
        preferences.WidgetPinMode = (WidgetPinModeBox.SelectedItem as ComboBoxItem)?.Tag.ToString() ?? "Desktop";
        preferences.WidgetCity = WidgetCityBox.SelectedItem as string ?? "تهران";
        if (!int.TryParse(
                (WidgetWeatherRefreshBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var weatherIntervalMinutes) ||
            !WeatherService.IsSupportedRefreshIntervalMinutes(weatherIntervalMinutes))
        {
            throw new InvalidOperationException("بازهٔ به‌روزرسانی آب و هوا را انتخاب کنید.");
        }
        preferences.WidgetWeatherUpdateIntervalMinutes = weatherIntervalMinutes;
        if (!int.TryParse(
                (WidgetHardwareRefreshBox.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var hardwareIntervalSeconds) ||
            !HardwareMonitor.IsSupportedSampleIntervalSeconds(hardwareIntervalSeconds))
        {
            throw new InvalidOperationException("بازهٔ نمونه‌گیری سخت‌افزار را انتخاب کنید.");
        }
        preferences.WidgetHardwareUpdateIntervalSeconds = hardwareIntervalSeconds;
        preferences.WidgetOpacity = WidgetOpacitySlider.Value / 100.0;
        preferences.WidgetWeatherOpacity = WidgetWeatherOpacitySlider.Value / 100.0;
        preferences.WidgetHardwareOpacity = WidgetHardwareOpacitySlider.Value / 100.0;
        preferences.WidgetWallpaperOpacity = WidgetWallpaperOpacitySlider.Value / 100.0;
        preferences.WidgetShowWeather = WidgetWeatherCheck.IsChecked == true;
        preferences.WidgetShowHardware = WidgetHardwareCheck.IsChecked == true;
        preferences.WidgetShowClock = WidgetClockCheck.IsChecked == true;
        preferences.WidgetShowSeconds = WidgetSecondsCheck.IsChecked == true;
        preferences.WidgetShowPersianDate = WidgetPersianDateCheck.IsChecked == true;
        preferences.WidgetShowGregorianDate = WidgetGregorianDateCheck.IsChecked == true;
        preferences.WidgetShowHijriDate = WidgetHijriDateCheck.IsChecked == true;
        preferences.WidgetAutostart = WidgetAutostartCheck.IsChecked == true;
        WindowsIntegration.SetWidgetAutostart(preferences.WidgetAutostart);
        preferences.WidgetShowWallpaperInfo = WidgetWallpaperInfoCheck.IsChecked == true;
        preferences.WidgetShowQuickActions = WidgetQuickActionsCheck.IsChecked == true;
        preferences.WidgetCompactMode = WidgetCompactModeCheck.IsChecked == true;
        preferences.WidgetShowWeatherSolarDetails = WidgetWeatherSolarDetailsCheck.IsChecked == true;
        preferences.WidgetShowWeatherAirQuality = WidgetWeatherAirQualityCheck.IsChecked == true;
        preferences.WidgetShowDiskInfo = WidgetDiskInfoCheck.IsChecked == true;
        preferences.WidgetShowNetworkInfo = WidgetNetworkInfoCheck.IsChecked == true;
        preferences.WallpaperSchedulePaused = WallpaperSchedulePausedCheck.IsChecked == true;

        var edited = Store.CloneSettings(preferences);
        preferences = Store.SaveEditorSettings(edited, editorBaseline);
        editorBaseline = edited;
        RegisterHotkeys();
        App.ApplyWidgetPreferences();
    }

    void WidgetOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidgetOpacityText != null)
        {
            var val = (int)e.NewValue;
            WidgetOpacityText.Text = val == 0 ? "۰٪ (بدون کادر)" : $"{val}%";
        }
    }

    void WidgetWeatherOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidgetWeatherOpacityText != null)
            WidgetWeatherOpacityText.Text = $"{(int)e.NewValue}%";
    }

    void WidgetHardwareOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidgetHardwareOpacityText != null)
            WidgetHardwareOpacityText.Text = $"{(int)e.NewValue}%";
    }

    void WidgetWallpaperOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidgetWallpaperOpacityText != null)
            WidgetWallpaperOpacityText.Text = $"{(int)e.NewValue}%";
    }

    public void SynchronizeSchedulePaused(bool paused)
    {
        WallpaperSchedulePausedCheck.IsChecked = paused;
    }

    void LoadArchive(string? root = null)
    {
        photos = Store.Read(Path.Combine(root ?? Store.Root, "archive.json"), new List<Photo>()).Where(p => File.Exists(p.FilePath)).OrderByDescending(p => p.Date).ToList();
        Filter();
    }

    bool onlyFavorites;
    void Filter()
    {
        Gallery.ItemsSource = photos.Where(p => !onlyFavorites || preferences.Favorites.Contains(p.Id)).ToList();
        if (Gallery.Items.Count > 0) Gallery.SelectedIndex = 0;
    }

    void Gallery_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Gallery.SelectedItem is not Photo photo) { Preview.Source = null; PhotoTitle.Text = ""; PhotoCredit.Text = ""; EmptyPreview.Visibility = Visibility.Visible; return; }
        try { Preview.Source = Store.LoadImage(photo.FilePath); EmptyPreview.Visibility = Visibility.Collapsed; PhotoTitle.Text = photo.Title; PhotoCredit.Text = photo.Copyright; }
        catch (Exception ex) { Preview.Source = null; StatusText.Text = ex.Message; }
    }

    async Task FetchSource(bool lockScreen)
    {
        SavePreferences();
        photos = await new SourceCatalog().FetchAsync(PhotoSelection.Request(preferences, lockScreen));
        onlyFavorites = false;
        Filter();
        if (photos.Count == 0) throw new InvalidOperationException("منبع انتخاب‌شده تصویری ندارد.");
    }

    async void FetchSource_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        SavePreferences();
        var selectedSource = QuickSourceBox.SelectedValue as string ?? "Bing";
        var req = new SourceRequest(selectedSource, preferences.Market, preferences.Resolution, preferences.DesktopFolder, preferences.NetworkSharePath);
        photos = await new SourceCatalog().FetchAsync(req);
        onlyFavorites = false;
        Filter();
        if (photos.Count == 0)
        {
            if (selectedSource == "Spotlight")
                throw new InvalidOperationException("کش محلی تصاویر Spotlight ویندوز در حال حاضر خالی است. برای بارگذاری مجدد، در تب «سلامت، عیب‌یابی و تعمیر» روی «بازنشانی کامل Spotlight» کلیک کنید یا در تنظیمات ویندوز حالت Lock Screen را روی Spotlight قرار داده و سیستم را قفل (Win+L) کنید.");
            throw new InvalidOperationException("منبع انتخاب‌شده تصویری ندارد.");
        }
    }, "تصاویر منبع با موفقیت دریافت و آماده شدند.");

    void ShowArchive_Click(object sender, RoutedEventArgs e) { onlyFavorites = false; LoadArchive(); }
    void ShowFavorites_Click(object sender, RoutedEventArgs e) { onlyFavorites = !onlyFavorites; Filter(); }
    void OpenImagesFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(Store.Root, "Images");
        Directory.CreateDirectory(dir);
        WindowsIntegration.Open(dir);
    }

    async void CreateServerShare_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        var shareName = string.IsNullOrWhiteSpace(preferences.ServerShareName) ? "Wallpapers" : preferences.ServerShareName;
        var unc = await WindowsIntegration.CreateOrUpdateSmbShareAsync(shareName, Store.Root);
        ServerShareBox.Text = unc;
        ServerShareStatusText.Text = $"وضعیت اشتراک: ✓ اشتراک شبکه ویندوز فعال است ({unc})";
        ServerShareStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x52, 0xD1, 0xB2));
        AppDialog.Show(this, $"پوشه مخزن تصاویر سرور با موفقیت در ویندوز به اشتراک گذاشته شد (SMB Share):\n\nنام اشتراک: {shareName}\nمسیر محلی: {Store.Root}\nآدرس شبکه برای کلاینت‌ها:\n{unc}\n\nمجوز خواندن (Read-Only) به کاربران شبکه اختصاص یافت.", "اشتراک‌گذاری در سرور");
    }, "اشتراک شبکه ویندوز با موفقیت ایجاد و فعال شد.");

    async void CheckServerShare_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        var shareName = string.IsNullOrWhiteSpace(preferences.ServerShareName) ? "Wallpapers" : preferences.ServerShareName;
        var active = await WindowsIntegration.IsSmbShareActiveAsync(shareName);
        if (active)
        {
            var unc = WindowsIntegration.GetDefaultServerSharePath(shareName);
            ServerShareStatusText.Text = $"وضعیت اشتراک: ✓ اشتراک فعال و در دسترس است ({unc})";
            ServerShareStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x52, 0xD1, 0xB2));
            AppDialog.Show(this, $"اشتراک شبکه ویندوز با نام '{shareName}' فعال است و کلاینت‌ها می‌توانند از مسیر زیر استفاده کنند:\n\n{unc}", "بررسی اشتراک سرور");
        }
        else
        {
            ServerShareStatusText.Text = "وضعیت اشتراک: ✕ اشتراک در ویندوز تعریف نشده است. روی دکمه «ایجاد و فعال‌سازی Share» کلیک کنید.";
            ServerShareStatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE2, 0x61, 0x61));
            AppDialog.Show(this, $"اشتراک شبکه با نام '{shareName}' هنوز در ویندوز ایجاد نشده است.\nبرای فعال‌سازی خودکار، روی دکمه «ایجاد و فعال‌سازی Share در ویندوز» کلیک فرمایید.", "بررسی اشتراک سرور");
        }
    }, "وضعیت اشتراک شبکه بررسی شد.");

    void CopyServerShare_Click(object sender, RoutedEventArgs e)
    {
        var unc = ServerShareBox.Text.Trim();
        Clipboard.SetText(unc);
        AppDialog.Show(this, $"آدرس اشتراکی زیر در کلیپ‌بورد کپی شد:\n\n{unc}\n\nکلاینت‌ها می‌توانند در سیستم‌های خود، منبع دسکتاپ/لاک‌اسکرین را روی «مخزن اشتراکی سرور» گذاشته و این آدرس را وارد کنند.", "کپی آدرس مخزن سرور");
    }

    async void SyncAllSources_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        var catalog = new SourceCatalog();
        var synced = await catalog.SyncAllOnlineSourcesAsync(ResolutionBox.SelectedItem as string ?? "UHD");
        LoadArchive();
        AppDialog.Show(this, $"همگام‌سازی تمامی گالری‌ها با موفقیت انجام شد.\nتعداد {synced} رکورد تصویر از منابع آنلاین بررسی و در مخزن سرور آماده شد.", "همگام‌سازی مخزن سرور");
    }, "همگام‌سازی تمامی گالری‌های سرور انجام شد.");

    void OpenServerFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = Store.Root;
        Directory.CreateDirectory(path);
        WindowsIntegration.Open(path);
    }

    void ServerShareGuide_Click(object sender, RoutedEventArgs e)
    {
        var machine = Environment.MachineName;
        var physicalPath = Store.Root;
        var guide = $"راهنمای راه‌اندازی مخزن مرکزی تصاویر در سرور:\n\n" +
                    $"۱. پوشه محلی داده‌های سرور:\n{physicalPath}\n\n" +
                    $"۲. برای اشتراک‌گذاری خودکار، روی دکمه «ایجاد و فعال‌سازی Share در ویندوز» کلیک کنید یا در PowerShell با دسترسی Administrator دستور زیر را اجرا فرمایید:\n" +
                    $"New-SmbShare -Name Wallpapers -Path \"{physicalPath}\" -ReadAccess \"Everyone\"\n\n" +
                    $"۳. آدرس قابل استفاده برای کاربران و کلاینت‌ها:\n\\\\{machine}\\Wallpapers\n\n" +
                    $"۴. در کلاینت‌ها، در بخش منابع گزینه «مخزن اشتراکی سرور (شبکه سازمانی / UNC)» را انتخاب و آدرس بالا را درج فرمایید.";
        AppDialog.Show(this, guide, "راهنمای اشتراک‌گذاری در سرور");
    }

    async void Fetch_Click(object sender, RoutedEventArgs e) => await Work(() => FetchSource(false), "تصاویر منبع دسکتاپ آماده شد.");
    async void FetchLock_Click(object sender, RoutedEventArgs e) => await Work(() => FetchSource(true), "تصاویر منبع مؤثر لاک‌اسکرین آماده شد.");
    void SourceSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSourceControls();

    void UpdateSourceControls()
    {
        if (LockFolderBox == null || DesktopModeBox == null || LockModeBox == null) return;
        var lockModeTag = (LockModeBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? preferences.LockMode;
        var independent = lockModeTag is "Daily" or "Random";
        LockSourceBox.IsEnabled = independent;
        MarketBox.IsEnabled = DesktopSourceBox.SelectedValue as string == "Bing";
        LockMarketBox.IsEnabled = independent && LockSourceBox.SelectedValue as string == "Bing";
        DesktopFolderBox.IsEnabled = DesktopSourceBox.SelectedValue as string is "Folder" or "SharedNetwork";
        LockFolderBox.IsEnabled = independent && LockSourceBox.SelectedValue as string is "Folder" or "SharedNetwork";
    }

    void PickFolder(System.Windows.Controls.TextBox target)
    {
        var dialog = new OpenFolderDialog { Title = "انتخاب پوشه محلی یا مخزن شبکه سرور" };
        if (dialog.ShowDialog(this) == true) target.Text = dialog.FolderName;
    }

    void DesktopFolder_Click(object sender, RoutedEventArgs e) => PickFolder(DesktopFolderBox);
    void LockFolder_Click(object sender, RoutedEventArgs e) => PickFolder(LockFolderBox);

    async void SourcePage_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var page = Selected.SourcePage;
        if (!Uri.TryCreate(page, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length > 0 ||
            uri.Host is not ("www.bing.com" or "www.nasa.gov" or "images.nasa.gov" or "commons.wikimedia.org" or "esahubble.org" or "www.eso.org" or "unsplash.com" or "www.usgs.gov" or "usgs.gov" or "eros.usgs.gov" or "wallhaven.cc" or "www.artic.edu" or "artic.edu" or "fa.wikipedia.org" or "en.wikipedia.org"))
            throw new InvalidOperationException("صفحه اصلی قابل اعتماد برای این تصویر موجود نیست.");
        WindowsIntegration.Open(uri.AbsoluteUri); return Task.CompletedTask;
    }, "صفحه اصلی تصویر باز شد.");

    async void Archive_Click(object sender, RoutedEventArgs e) => await Work(() => { LoadArchive(); return Task.CompletedTask; }, "آرشیو محلی باز شد.");
    void Filter_Click(object sender, RoutedEventArgs e) => Filter();
    async void Import_Click(object sender, RoutedEventArgs e) => await Work(async () => { var imported = await Task.Run(() => WindowsIntegration.ImportSpotlight()); LoadArchive(); if (imported.Count == 0) throw new InvalidOperationException("تصویر مناسب در کش Spotlight یافت نشد."); }, "تصاویر موجود در کش Spotlight وارد شدند.");
    async void Desktop_Click(object sender, RoutedEventArgs e) => await Work(() => { WindowsIntegration.SetDesktop(Selected.FilePath, FitBox.SelectedItem as string ?? "Fill"); Store.RecordDesktopPhoto(Selected); Store.RecordWallpaperUpdateSucceeded(); App.UpdateWidgetInfo(); return Task.CompletedTask; }, "تصویر دسکتاپ اعمال شد.");
    async void Lock_Click(object sender, RoutedEventArgs e) => await Work(async () => { await WindowsIntegration.SetLockScreenAsync(Selected.FilePath); }, "ویندوز درخواست تغییر تصویر لاک‌اسکرین را پذیرفت.");

    async Task ManagedLockAction(string action)
    {
        var image = action == "Apply" ? Selected.FilePath : "";
        var script = Path.Combine(AppContext.BaseDirectory, "Scripts", "Set-ManagedLockScreen.ps1");
        var command = "& " + WindowsIntegration.QuotePS(script) + " -Action " + action + " -ImagePath " + WindowsIntegration.QuotePS(image) + "; exit $LASTEXITCODE";
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe")) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        info.Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(command));
        using var process = Process.Start(info) ?? throw new IOException("Cannot launch policy helper.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException("اعمال سیاست کامل نشد؛ این قابلیت مخصوص Server/Enterprise/Education خارج از دامنه است. گزارش BingWallpaperPro-LockScreen-Setup.log در پوشه موقت Administrator را بررسی کنید.");
    }

    async void ManagedLock_Click(object sender, RoutedEventArgs e)
    {
        if (!AppDialog.Show(this, "تصویر انتخاب‌شده به عنوان سیاست لاک‌اسکرین کل دستگاه ثبت می‌شود. این روش مخصوص Server/Enterprise/Education خارج از دامنه است؛ ممکن است ورود مجدد لازم باشد. ادامه؟", "لاک‌اسکرین مدیریتی", true)) return;
        await Work(() => ManagedLockAction("Apply"), "سیاست لاک‌اسکرین ثبت شد؛ نمایش تصویر را پس از ورود مجدد بررسی کنید.");
    }

    async void RestorePolicy_Click(object sender, RoutedEventArgs e) => await Work(() => ManagedLockAction("Restore"), "سیاست لاک‌اسکرین به وضعیت قبلی بازگردانده شد.");
    async void Favorite_Click(object sender, RoutedEventArgs e) => await Work(() => { var id = Selected.Id; preferences = Store.UpdateSettings(p => { if (!p.Favorites.Remove(id)) p.Favorites.Add(id); }); Filter(); return Task.CompletedTask; }, "علاقه‌مندی‌ها ذخیره شدند.");
    async void Export_Click(object sender, RoutedEventArgs e) => await Work(() => { var photo = Selected; var dialog = new SaveFileDialog { Filter = "Image (*.jpg)|*.jpg", FileName = photo.Date + "-" + photo.Id + ".jpg" }; if (dialog.ShowDialog(this) == true) File.Copy(photo.FilePath, dialog.FileName, true); return Task.CompletedTask; }, "عملیات ذخیره تصویر پایان یافت.");
    async void Save_Click(object sender, RoutedEventArgs e) => await Work(() => { SavePreferences(); return Task.CompletedTask; }, "تنظیمات ذخیره شد؛ برای تغییر ساعت، زمان‌بندی را نیز اصلاح کنید.");
    async void Update_Click(object sender, RoutedEventArgs e) => await Work(async () => { SavePreferences(); await new WallpaperEngine().UpdateAsync(); LoadArchive(); }, "به‌روزرسانی انتخاب‌های روزانه انجام شد.");
    async void Schedule_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        SavePreferences();
        await WindowsIntegration.InstallScheduleAsync(preferences.DailyTime);
        preferences = Store.UpdateSettings(p => p.WallpaperScheduleEnabled = true);
        App.ApplyWidgetPreferences();
    }, "زمان‌بندی روزانه و هنگام ورود فعال شد.");
    async void Unschedule_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        await WindowsIntegration.RemoveScheduleAsync();
        preferences = Store.UpdateSettings(p => { p.WallpaperScheduleEnabled = false; p.WallpaperSchedulePaused = false; });
        WallpaperSchedulePausedCheck.IsChecked = false;
        App.ApplyWidgetPreferences();
    }, "زمان‌بندی حذف شد.");

    async void Diagnose_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        DiagnosisSummary.Text = "در حال بررسی؛ آزمون شبکه ممکن است تا ۴۵ ثانیه زمان ببرد…";
        diagnosticReport = await Diagnostics.RunAsync(NetworkDiagnosticsCheck.IsChecked == true);
        DiagnosticText.Text = diagnosticReport.ToText();
        DiagnosisSummary.Text = diagnosticReport.Summary;
    }, "عیب‌یابی کامل شد؛ وضعیت هر بخش و راهکار اصلاح در گزارش آمده است.");

    async void AutoRepair_Click(object sender, RoutedEventArgs e)
    {
        if (!AppDialog.Show(this, "برنامه تنظیمات، کش فایل‌ها، فایل‌های تکراری و زمان‌بندی روزانه را بررسی و خودکار اصلاح خواهد کرد. ادامه می‌دهید؟", "رفع خودکار تمام ایرادات", true)) return;
        await Work(async () =>
        {
            var result = await Diagnostics.AutoRepairAllAsync();
            diagnosticReport = result.UpdatedReport;
            DiagnosticText.Text = result.Summary + result.ErrorSummary + "\n\n" + new string('─', 40) + "\n\n" + diagnosticReport.ToText();
            DiagnosisSummary.Text = diagnosticReport.Summary;
            preferences = Store.Settings;
            DesktopCheck.IsChecked = preferences.Desktop; LockCheck.IsChecked = preferences.LockScreen;
            TimeBox.Text = preferences.DailyTime;
            LoadArchive();
            if (result.Errors.Count > 0) throw new InvalidOperationException(result.ErrorSummary);
        }, "عملیات رفع خودکار ایرادات انجام شد؛ گزارش وضعیت به‌روزرسانی شد.");
    }

    async void RepairSettings_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        preferences = Diagnostics.RepairSettings();
        DesktopCheck.IsChecked = preferences.Desktop; LockCheck.IsChecked = preferences.LockScreen;
        TimeBox.Text = preferences.DailyTime;
        return Task.CompletedTask;
    }, "تنظیمات بررسی، تعمیر و ذخیره شدند.");

    async void RepairArchive_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var count = Diagnostics.RepairArchive();
        LoadArchive();
        return Task.CompletedTask;
    }, "آرشیو بررسی شد و موارد آسیب‌دیده و تکراری پاک‌سازی شدند.");

    async void PurgeDuplicates_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var purged = SourceCatalog.PurgeDuplicates();
        LoadArchive();
        return Task.CompletedTask;
    }, "فایل‌های تکراری بر اساس محتوا بررسی و حذف شدند.");

    async void RepairSchedule_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        SavePreferences();
        await WindowsIntegration.InstallScheduleAsync(preferences.DailyTime);
        preferences = Store.UpdateSettings(p => p.WallpaperScheduleEnabled = true);
        App.ApplyWidgetPreferences();
    }, "زمان‌بندی روزانه با مسیر فعلی برنامه مجدداً تعمیر و ثبت شد.");

    async void Settings_Click(object sender, RoutedEventArgs e) => await Work(() => { WindowsIntegration.Open("ms-settings:lockscreen"); return Task.CompletedTask; }, "تنظیمات ویندوز باز شد.");
    async void Log_Click(object sender, RoutedEventArgs e) => await Work(async () => { diagnosticReport = null; var path = Path.Combine(Store.Root, "activity.log"); DiagnosticText.Text = File.Exists(path) ? await File.ReadAllTextAsync(path) : "هنوز گزارشی ثبت نشده است."; }, "گزارش اجراها نمایش داده شد.");
    async void Report_Click(object sender, RoutedEventArgs e) => await Work(() => { var dialog = new SaveFileDialog { Filter = diagnosticReport == null ? "Text (*.txt)|*.txt" : "Text (*.txt)|*.txt|JSON (*.json)|*.json", FileName = "SahandNama-diagnostics", AddExtension = true }; if (dialog.ShowDialog(this) == true) { if (dialog.FilterIndex == 2 && diagnosticReport != null) Store.Write(dialog.FileName, diagnosticReport); else File.WriteAllText(dialog.FileName, DiagnosticText.Text); } return Task.CompletedTask; }, "عملیات خروجی گزارش پایان یافت.");

    async void Repair_Click(object sender, RoutedEventArgs e)
    {
        if (!AppDialog.Show(this, "ابتدا حالت لاک‌اسکرین را در Settings ویندوز روی Picture بگذارید و پنجره Settings را ببندید. کلیه تنظیمات، کش ناقص، کلیدهای رجیستری و پکیج‌های Spotlight تعمیر و بازنشانی می‌شوند. ادامه می‌دهید؟", "بازنشانی کامل Spotlight", true)) return;
        await Work(async () => { diagnosticReport = null; DiagnosticText.Text = await WindowsIntegration.ResetSpotlightAsync(); }, "فرآیند کامل تعمیر و بازنشانی Spotlight انجام شد.");
    }

    async void Restore_Click(object sender, RoutedEventArgs e) => await Work(() => { WindowsIntegration.RestoreDesktop(); return Task.CompletedTask; }, "پس‌زمینه اولیه بازیابی شد.");
    async void Backups_Click(object sender, RoutedEventArgs e) => await Work(() => { var path = Path.Combine(Store.Root, "Backups"); Directory.CreateDirectory(path); WindowsIntegration.Open(path); return Task.CompletedTask; }, "پوشه پشتیبان‌ها باز شد.");

    async void InstallService_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        var msg = await WindowsIntegration.InstallServiceAsync();
        AppDialog.Show(this, msg, "سرویس ویندوز");
    }, "سرویس دانلود نصب و راه‌اندازی شد.");

    async void RemoveService_Click(object sender, RoutedEventArgs e) => await Work(async () =>
    {
        var msg = await WindowsIntegration.RemoveServiceAsync();
        AppDialog.Show(this, msg, "سرویس ویندوز");
    }, "سرویس حذف شد؛ تصاویر آرشیو حفظ شده‌اند.");
    async void ServiceArchive_Click(object sender, RoutedEventArgs e) => await Work(() => { LoadArchive(Store.SharedRoot); if (photos.Count == 0) throw new InvalidOperationException("آرشیو سرویس هنوز تصویری ندارد."); Tabs.SelectedIndex = 0; return Task.CompletedTask; }, "آرشیو سرویس باز شد.");
    async void Company_Click(object sender, RoutedEventArgs e) => await Work(() => { WindowsIntegration.Open(Brand.Website); return Task.CompletedTask; }, "وب‌سایت شرکت باز شد.");
    void Company_Navigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e) { Company_Click(sender, e); e.Handled = true; }
    async void Help_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Guide.fa.html"),
            Path.Combine(Environment.CurrentDirectory, "Guide.fa.html"),
            Path.Combine(AppContext.BaseDirectory, "..", "Guide.fa.html"),
            Path.Combine(AppContext.BaseDirectory, "README.md"),
            Path.Combine(Environment.CurrentDirectory, "README.md")
        };
        var path = candidates.FirstOrDefault(File.Exists);
        if (path != null)
        {
            WindowsIntegration.Open(path);
            return Task.CompletedTask;
        }
        WindowsIntegration.Open(Brand.Website);
        return Task.CompletedTask;
    }, "راهنمای برنامه باز شد.");
    async void OpenData_Click(object sender, RoutedEventArgs e) => await Work(() => { Directory.CreateDirectory(Store.Root); WindowsIntegration.Open(Store.Root); return Task.CompletedTask; }, "پوشه داده‌های برنامه باز شد.");

    void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            hwndSource = System.Windows.Interop.HwndSource.FromHwnd(handle);
            hwndSource?.AddHook(HwndHook);
            RegisterHotkeys();
            TrayManager.Initialize(handle);
        }
        catch (Exception ex)
        {
            Store.Log("MainWindow_Loaded warning: " + ex.Message);
        }
    }

    void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!App.IsExiting)
        {
            e.Cancel = true;
            Hide();
            TrayManager.ShowBalloon("سهند نما", "برنامه در سینی ویندوز فعال است. برای دسترسی به امکانات یا خروج کامل روی آیکون برنامه در کنار ساعت کلیک کنید.");
            return;
        }
        UnregisterHotkeys();
    }

    void RegisterHotkeys()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            UnregisterHotkeys();
            if (preferences.EnableGlobalHotkeys)
            {
                // Win + Alt + W (Next Wallpaper)
                WindowsIntegration.RegisterHotKey(handle, WindowsIntegration.HOTKEY_ID_NEXT_WALLPAPER, WindowsIntegration.MOD_WIN | WindowsIntegration.MOD_ALT | WindowsIntegration.MOD_NOREPEAT, 0x57);
                // Win + Alt + S (Favorite Wallpaper)
                WindowsIntegration.RegisterHotKey(handle, WindowsIntegration.HOTKEY_ID_FAVORITE, WindowsIntegration.MOD_WIN | WindowsIntegration.MOD_ALT | WindowsIntegration.MOD_NOREPEAT, 0x53);
            }
        }
        catch (Exception ex)
        {
            Store.Log("RegisterHotkeys warning: " + ex.Message);
        }
    }

    void UnregisterHotkeys()
    {
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                WindowsIntegration.UnregisterHotKey(handle, WindowsIntegration.HOTKEY_ID_NEXT_WALLPAPER);
                WindowsIntegration.UnregisterHotKey(handle, WindowsIntegration.HOTKEY_ID_FAVORITE);
            }
        }
        catch (Exception ex)
        {
            Store.Log("UnregisterHotkeys warning: " + ex.Message);
        }
    }

    IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WindowsIntegration.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (id == WindowsIntegration.HOTKEY_ID_NEXT_WALLPAPER)
            {
                Update_Click(this, new RoutedEventArgs());
                handled = true;
            }
            else if (id == WindowsIntegration.HOTKEY_ID_FAVORITE)
            {
                FavoriteCurrentDesktop();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }
    async void FavoriteCurrentDesktop() => await Work(() =>
    {
        var current = Store.CurrentDesktopPhoto() ?? throw new InvalidOperationException("تصویر فعال ثبت نشده است؛ ابتدا از برنامه تصویر دسکتاپ را اعمال کنید.");
        preferences = Store.UpdateSettings(p => { if (!p.Favorites.Contains(current.Id)) p.Favorites.Add(current.Id); });
        Filter(); App.UpdateWidgetInfo(); return Task.CompletedTask;
    }, "تصویر فعال دسکتاپ به علاقه‌مندی‌ها افزوده شد.");

    async void MultiMonitor_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var count = WindowsIntegration.GetMonitorCount();
        for (uint i = 0; i < count; i++)
        {
            WindowsIntegration.SetMonitorWallpaper(i, Selected.FilePath);
        }
        Store.RecordDesktopPhoto(Selected);
        App.UpdateWidgetInfo();
        return Task.CompletedTask;
    }, "تصویر روی تمامی مانیتورهای سیستم اعمال شد.");

    async void ShareCard_Click(object sender, RoutedEventArgs e) => await Work(() =>
    {
        var path = CardGenerator.GenerateShareableCard(Selected);
        WindowsIntegration.Open(Path.GetDirectoryName(path)!);
        return Task.CompletedTask;
    }, "کارت گرافیکی منظره ایجاد شد و پوشه مربوطه باز گردید.");

    void OpenDesktopWidget_Click(object sender, RoutedEventArgs e)
    {
        SavePreferences();
        DesktopWidgetCheck.IsChecked = true;
        preferences.ShowDesktopWidget = true;
        preferences = Store.UpdateSettings(p => p.ShowDesktopWidget = true);
        if (App.ActiveWidget == null || !App.ActiveWidget.IsVisible)
        {
            App.ToggleWidget();
        }
        App.ApplyWidgetPreferences();
        DesktopWidgetCheck.IsChecked = Store.Settings.ShowDesktopWidget;
    }

    void ToggleDesktopIcons_Click(object sender, RoutedEventArgs e)
    {
        WindowsIntegration.ToggleDesktopIcons();
        StatusText.Text = "فرمان پنهان/نمایان‌سازی آیکون‌های دسکتاپ ارسال شد.";
    }
}
