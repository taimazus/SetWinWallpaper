using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace SahandNama;

public sealed class WeatherInfo
{
    public string City { get; set; } = "تهران";
    public double TemperatureC { get; set; }
    public string ConditionText { get; set; } = "در حال دریافت…";
    public string ConditionIcon { get; set; } = "🌤️";
    public int RelativeHumidity { get; set; }
    public double WindSpeedKmh { get; set; }
    public double ApparentTemperatureC { get; set; }
    public double SurfacePressureHpa { get; set; }
    public int VisibilityMeters { get; set; }
    public DateTime? Sunrise { get; set; }
    public DateTime? Sunset { get; set; }
    public double? UvIndexMaximum { get; set; }
    public int? UsAirQualityIndex { get; set; }
    public double? FineParticulateMicrogramsPerCubicMeter { get; set; }
    public double? CoarseParticulateMicrogramsPerCubicMeter { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.MinValue;
    public bool IsSuccess { get; set; }
    public List<WeatherForecastDay> Forecast { get; } = [];

    public string FormattedTemperature => $"{Math.Round(TemperatureC, 1)}°C";
    public string SummaryBadge => $"{ConditionIcon} {City}: {FormattedTemperature} ({ConditionText})";
    public string DetailedTooltip => $"شهر: {City}\nدما: {FormattedTemperature}\nوضعیت: {ConditionText}\nرطوبت: {RelativeHumidity}%\nسرعت باد: {WindSpeedKmh} کیلومتر/ساعت\nبه‌روزرسانی: {LastUpdated:HH:mm:ss}";
}

public sealed class WeatherForecastDay
{
    public DateTime Date { get; init; }
    public double MinimumTemperatureC { get; init; }
    public double MaximumTemperatureC { get; init; }
    public int PrecipitationProbability { get; init; }
    public string ConditionText { get; init; } = string.Empty;
    public string ConditionIcon { get; init; } = "🌤️";
}

public static class WeatherService
{
    public sealed record CityLocation(string PersianName, string EnglishName, double Latitude, double Longitude);

    public static readonly IReadOnlyList<CityLocation> Cities = new List<CityLocation>
    {
        new("تهران", "Tehran", 35.6892, 51.3890),
        new("مشهد", "Mashhad", 36.2972, 59.6067),
        new("اصفهان", "Isfahan", 32.6546, 51.6680),
        new("تبریز", "Tabriz", 38.0800, 46.2919),
        new("شیراز", "Shiraz", 29.5918, 52.5837),
        new("اهواز", "Ahvaz", 31.3183, 48.6706),
        new("رشت", "Rasht", 37.2808, 49.5832),
        new("کرمانشاه", "Kermanshah", 34.3277, 47.0778),
        new("یزد", "Yazd", 31.8974, 54.3569),
        new("ارومیه", "Urmia", 37.5527, 45.0761),
        new("کرج", "Karaj", 35.8400, 50.9391),
        new("قم", "Qom", 34.6401, 50.8764),
        new("کیش", "Kish Island", 26.5578, 53.9890),
        new("قزوین", "Qazvin", 36.2797, 50.0049),
        new("زنجان", "Zanjan", 36.6736, 48.4787),
        new("سنندج", "Sanandaj", 35.3144, 46.9961),
        new("گرگان", "Gorgan", 36.8456, 54.4393),
        new("ساری", "Sari", 36.5659, 53.0586),
        new("همدان", "Hamedan", 34.7983, 48.5146),
        new("خرم‌آباد", "Khorramabad", 33.4878, 48.3558),
        new("بوشهر", "Bushehr", 28.9234, 50.8203),
        new("بندرعباس", "Bandar Abbas", 27.1832, 56.2666),
        new("زاهدان", "Zahedan", 29.4963, 60.8629),
        new("کرمان", "Kerman", 30.2839, 57.0788),
        new("بیرجند", "Birjand", 32.8663, 59.2211),
        new("بجنورد", "Bojnord", 37.4761, 57.3283),
        new("سمنان", "Semnan", 35.5769, 53.3970),
        new("یاسوج", "Yasuj", 30.6684, 51.5876),
        new("ایلام", "Ilam", 33.6374, 46.4227),
        new("شهرکرد", "Shahrekord", 32.3256, 50.8644),
        new("اردبیل", "Ardabil", 38.2498, 48.2933),
        new("لندن", "London", 51.5074, -0.1278),
        new("پاریس", "Paris", 48.8566, 2.3522),
        new("استانبول", "Istanbul", 41.0082, 28.9784),
        new("دبی", "Dubai", 25.2048, 55.2708),
        new("توکیو", "Tokyo", 35.6762, 139.6503),
        new("نیویورک", "New York", 40.7128, -74.0060)
    };

    static WeatherInfo? cachedWeather;
    static string? cachedCity;
    static bool cachedIncludesAirQuality;
    static DateTime lastFetchTime = DateTime.MinValue;
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(10) };
    public static readonly IReadOnlyList<int> SupportedRefreshIntervalMinutes = [5, 10, 15, 30, 60];

    public static bool IsSupportedRefreshIntervalMinutes(int minutes)
        => SupportedRefreshIntervalMinutes.Contains(minutes);

    public static CityLocation FindCity(string cityName)
    {
        if (string.IsNullOrWhiteSpace(cityName)) return Cities[0];
        var found = Cities.FirstOrDefault(c =>
            string.Equals(c.PersianName, cityName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(c.EnglishName, cityName, StringComparison.OrdinalIgnoreCase) ||
            cityName.Contains(c.PersianName, StringComparison.OrdinalIgnoreCase) ||
            cityName.Contains(c.EnglishName, StringComparison.OrdinalIgnoreCase));

        return found ?? Cities[0];
    }

    public static async Task<WeatherInfo> GetWeatherAsync(string cityName, bool forceRefresh = false, int cacheDurationMinutes = 15, bool includeAirQuality = false)
    {
        var city = FindCity(cityName);
        var cacheDuration = TimeSpan.FromMinutes(Math.Clamp(cacheDurationMinutes, 5, 60));
        if (!forceRefresh && cachedWeather != null && cachedCity == city.PersianName &&
            (!includeAirQuality || cachedIncludesAirQuality) && DateTime.UtcNow - lastFetchTime < cacheDuration)
        {
            return cachedWeather;
        }

        var info = new WeatherInfo { City = city.PersianName };

        try
        {
            var url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,surface_pressure,visibility&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max,sunrise,sunset,uv_index_max&forecast_days=5&timezone=auto",
                city.Latitude, city.Longitude);

            using var response = await client.GetAsync(url);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("current", out var current))
            {
                if (current.TryGetProperty("temperature_2m", out var temp))
                    info.TemperatureC = temp.GetDouble();

                if (current.TryGetProperty("relative_humidity_2m", out var hum))
                    info.RelativeHumidity = hum.GetInt32();

                if (current.TryGetProperty("wind_speed_10m", out var wind))
                    info.WindSpeedKmh = wind.GetDouble();

                if (current.TryGetProperty("apparent_temperature", out var apparent))
                    info.ApparentTemperatureC = apparent.GetDouble();

                if (current.TryGetProperty("surface_pressure", out var pressure))
                    info.SurfacePressureHpa = pressure.GetDouble();

                if (current.TryGetProperty("visibility", out var visibility))
                    info.VisibilityMeters = ParseVisibilityMeters(visibility);

                if (current.TryGetProperty("weather_code", out var codeProp))
                {
                    var code = codeProp.GetInt32();
                    var (text, icon) = MapWeatherCode(code);
                    info.ConditionText = text;
                    info.ConditionIcon = icon;
                }

                info.LastUpdated = DateTime.Now;
                info.IsSuccess = true;
            }
            ParseForecast(doc.RootElement, info);
            if (info.IsSuccess && includeAirQuality)
            {
                try
                {
                    await UpdateAirQualityAsync(city, info);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or IOException)
                {
                    Store.Log($"Weather air quality fetch warning ({city.PersianName}): {ex.Message}");
                }
            }
            if (info.IsSuccess)
            {
                cachedWeather = info;
                cachedCity = city.PersianName;
                cachedIncludesAirQuality = includeAirQuality;
                lastFetchTime = DateTime.UtcNow;
            }
        }
        catch (Exception ex)
        {
            info.ConditionText = "آفلاین / بدون پاسخ";
            info.ConditionIcon = "☁️";
            info.IsSuccess = false;
            Store.Log($"Weather fetch error ({city.PersianName}): {ex.Message}");
        }

        return info;
    }

    internal static int ParseVisibilityMeters(JsonElement visibility)
        => (int)Math.Round(visibility.GetDouble());

    static async Task UpdateAirQualityAsync(CityLocation city, WeatherInfo info)
    {
        var url = string.Format(CultureInfo.InvariantCulture,
            "https://air-quality-api.open-meteo.com/v1/air-quality?latitude={0:F4}&longitude={1:F4}&current=us_aqi,pm2_5,pm10&timezone=auto",
            city.Latitude, city.Longitude);
        using var response = await client.GetAsync(url);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        ParseAirQuality(document.RootElement, info);
    }

    internal static void ParseAirQuality(JsonElement root, WeatherInfo info)
    {
        if (!root.TryGetProperty("current", out var current)) return;
        if (current.TryGetProperty("us_aqi", out var aqi) && aqi.ValueKind == JsonValueKind.Number)
            info.UsAirQualityIndex = (int)Math.Round(aqi.GetDouble());
        if (current.TryGetProperty("pm2_5", out var pm25) && pm25.ValueKind == JsonValueKind.Number)
            info.FineParticulateMicrogramsPerCubicMeter = pm25.GetDouble();
        if (current.TryGetProperty("pm10", out var pm10) && pm10.ValueKind == JsonValueKind.Number)
            info.CoarseParticulateMicrogramsPerCubicMeter = pm10.GetDouble();
    }

    internal static string AirQualityDescription(int? index) => index switch
    {
        null => "نامشخص",
        <= 50 => "خوب",
        <= 100 => "متوسط",
        <= 150 => "ناسالم برای گروه‌های حساس",
        <= 200 => "ناسالم",
        <= 300 => "بسیار ناسالم",
        _ => "خطرناک"
    };

    static void ParseForecast(JsonElement root, WeatherInfo info)
    {
        if (!root.TryGetProperty("daily", out var daily) ||
            !daily.TryGetProperty("time", out var dates) ||
            !daily.TryGetProperty("weather_code", out var codes) ||
            !daily.TryGetProperty("temperature_2m_max", out var maximums) ||
            !daily.TryGetProperty("temperature_2m_min", out var minimums) ||
            !daily.TryGetProperty("precipitation_probability_max", out var precipitation)) return;

        var count = new[] { dates.GetArrayLength(), codes.GetArrayLength(), maximums.GetArrayLength(), minimums.GetArrayLength(), precipitation.GetArrayLength() }.Min();
        if (daily.TryGetProperty("sunrise", out var sunrises) && sunrises.GetArrayLength() > 0 &&
            DateTime.TryParse(sunrises[0].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var sunrise))
            info.Sunrise = sunrise;
        if (daily.TryGetProperty("sunset", out var sunsets) && sunsets.GetArrayLength() > 0 &&
            DateTime.TryParse(sunsets[0].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var sunset))
            info.Sunset = sunset;
        if (daily.TryGetProperty("uv_index_max", out var uvIndexes) && uvIndexes.GetArrayLength() > 0 &&
            uvIndexes[0].ValueKind == JsonValueKind.Number)
            info.UvIndexMaximum = uvIndexes[0].GetDouble();

        for (var index = 1; index < count; index++)
        {
            if (!DateTime.TryParse(dates[index].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            var (text, icon) = MapWeatherCode(codes[index].GetInt32());
            info.Forecast.Add(new WeatherForecastDay
            {
                Date = date,
                MinimumTemperatureC = minimums[index].GetDouble(),
                MaximumTemperatureC = maximums[index].GetDouble(),
                PrecipitationProbability = precipitation[index].ValueKind == JsonValueKind.Null ? 0 : precipitation[index].GetInt32(),
                ConditionText = text,
                ConditionIcon = icon
            });
        }
    }

    public static (string Text, string Icon) MapWeatherCode(int code) => code switch
    {
        0 => ("صاف و آفتابی", "☀️"),
        1 => ("غالباً صاف", "🌤️"),
        2 => ("نیمه ابری", "⛅"),
        3 => ("ابری", "☁️"),
        45 or 48 => ("مه‌آلود", "🌫️"),
        51 or 53 or 55 => ("نم‌نم باران", "🌦️"),
        56 or 57 => ("باران یخی", "🌧️"),
        61 or 63 => ("بارانی", "🌧️"),
        65 => ("باران شدید", "🌧️"),
        66 or 67 => ("باران و تگرگ", "🌨️"),
        71 or 73 or 75 => ("برف", "❄️"),
        77 => ("دانه‌های برف", "🌨️"),
        80 or 81 or 82 => ("رگبار باران", "🌧️"),
        85 or 86 => ("رگبار برف", "🌨️"),
        95 => ("رعد و برق", "⛈️"),
        96 or 99 => ("رعد و برق و تگرگ", "⛈️"),
        _ => ("معتدل", "🌤️")
    };
}
