namespace CotizacionesBolsaWeb.Models;

public sealed record QuoteConfig(string Name, string Symbol, string? Isin = null, string? CountryCode = null, string? Market = null);

public sealed class QuoteMeta
{
    public decimal? FiftyTwoWeekHigh { get; set; }
    public decimal? FiftyTwoWeekLow { get; set; }
    public string? Exchange { get; set; }
    public string? Currency { get; set; }
    public string? InstrumentType { get; set; }
}

public sealed class Quote
{
    private static readonly System.Globalization.CultureInfo SpanishCulture = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

    public string Name { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public string Isin { get; set; } = string.Empty;
    public string CountryCode { get; set; } = string.Empty;
    public string Market { get; set; } = string.Empty;
    public decimal? Price { get; set; }
    public decimal? PercentChange { get; set; }
    public decimal? Open { get; set; }
    public decimal? PreviousClose { get; set; }
    public decimal? High { get; set; }
    public decimal? Low { get; set; }
    public long? Volume { get; set; }
    public DateTimeOffset? LastUpdated { get; set; }

    // Se rellena cuando el precio ya se ha convertido a euros (p. ej. valores de EE. UU. de la cartera).
    public bool ConvertedToEur { get; set; }

    public string CurrencySymbol => ConvertedToEur ? "€" : CountryCode switch
    {
        "US" => "$",
        "GB" => "£",
        "JP" => "¥",
        "CH" => "CHF",
        "HK" => "HK$",
        _ => "€"
    };

    public string DisplayPrice => Price.HasValue ? Price.Value.ToString("N2", SpanishCulture) : "N/A";
    public string DisplayPercent => PercentChange.HasValue ? $"{PercentChange.Value.ToString("0.00", SpanishCulture)}% {(PercentChange.Value >= 0 ? "▲" : "▼")}" : "N/A";
    public string DisplayOpen => Open.HasValue ? Open.Value.ToString("N2", SpanishCulture) : "N/A";
    public string DisplayPreviousClose => PreviousClose.HasValue ? PreviousClose.Value.ToString("N2", SpanishCulture) : "N/A";
    public string DisplayHigh => High.HasValue ? High.Value.ToString("N2", SpanishCulture) : "N/A";
    public string DisplayLow => Low.HasValue ? Low.Value.ToString("N2", SpanishCulture) : "N/A";
    public string DisplayVolume => Volume.HasValue ? Volume.Value.ToString("N0", SpanishCulture) : "N/A";
    public decimal? Change => Price.HasValue && PreviousClose.HasValue ? Price.Value - PreviousClose.Value : null;
    public string DisplayChange => Change.HasValue ? Change.Value.ToString("+#,##0.00;-#,##0.00;0.00", SpanishCulture) : "N/A";
    public string DisplaySymbol => Symbol.TrimStart('^');
    public string DisplayIsin => string.IsNullOrWhiteSpace(Isin) ? "—" : Isin;
    public string DisplayMarket => string.IsNullOrWhiteSpace(Market) ? "—" : Market;
    public string UpdatedText => LastUpdated.HasValue ? TimeZoneInfo.ConvertTime(LastUpdated.Value, SpainTimeZone).ToString("dd/MM/yyyy HH:mm") : "N/A";
    public long? UpdatedEpochMs => LastUpdated?.ToUnixTimeMilliseconds();
    public string IntervalText => LastUpdated.HasValue ? FormatInterval(DateTimeOffset.UtcNow - LastUpdated.Value) : "N/A";
    public string UpdatedDateText => LastUpdated.HasValue ? TimeZoneInfo.ConvertTime(LastUpdated.Value, SpainTimeZone).ToString("dd/MM/yyyy") : "N/A";
    public string UpdatedTimeText => LastUpdated.HasValue ? TimeZoneInfo.ConvertTime(LastUpdated.Value, SpainTimeZone).ToString("HH:mm") : string.Empty;
    public string TrendCssClass => PercentChange.HasValue && PercentChange.Value >= 0 ? "text-success" : "text-danger";
    public bool IsMarketOpen => ComputeMarketOpen(CountryCode, Symbol);
    public string MarketStatusLabel => string.Empty;
    public string FlagUrl => GetFlagUrl(CountryCode);

    public static string FormatInterval(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            elapsed = TimeSpan.Zero;
        }

        if (elapsed.TotalMinutes < 1)
        {
            return $"{(int)elapsed.TotalSeconds} s";
        }

        if (elapsed.TotalHours < 1)
        {
            return $"{elapsed.Minutes} min {elapsed.Seconds:00} s";
        }

        if (elapsed.TotalDays < 1)
        {
            return $"{elapsed.Hours} h {elapsed.Minutes:00} min";
        }

        return $"{(int)elapsed.TotalDays} d {elapsed.Hours} h";
    }

    public static string GetFlagUrl(string? countryCode) => string.IsNullOrWhiteSpace(countryCode) ? "https://flagcdn.com/w40/gb.png" : countryCode switch
    {
        "ES" => "https://flagcdn.com/w40/es.png",
        "DE" => "https://flagcdn.com/w40/de.png",
        "EU" => "https://flagcdn.com/w40/eu.png",
        "US" => "https://flagcdn.com/w40/us.png",
        "FR" => "https://flagcdn.com/w40/fr.png",
        "JP" => "https://flagcdn.com/w40/jp.png",
        "IT" => "https://flagcdn.com/w40/it.png",
        "CH" => "https://flagcdn.com/w40/ch.png",
        "LU" => "https://flagcdn.com/w40/lu.png",
        "HK" => "https://flagcdn.com/w40/hk.png",
        _ => "https://flagcdn.com/w40/gb.png"
    };

    internal static readonly TimeZoneInfo SpainTimeZone = ResolveTimeZone("Romance Standard Time", "Europe/Madrid");

    private static TimeZoneInfo ResolveTimeZone(string windowsId, string ianaId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.Utc;
            }
        }
    }

    private static bool ComputeMarketOpen(string countryCode, string symbol)
    {
        // Los futuros de materias primas (oro, plata, petróleo...) cotizan en CME/NYMEX/ICE
        // casi 24h/día de domingo a viernes, no en el horario bursátil estándar de acciones.
        if (!string.IsNullOrEmpty(symbol) && symbol.EndsWith("=F", StringComparison.Ordinal))
        {
            return ComputeCommodityFuturesMarketOpen();
        }

        var (windowsId, ianaId, openTime, closeTime) = countryCode switch
        {
            "ES" or "FR" => ("Romance Standard Time", "Europe/Madrid", new TimeSpan(9, 0, 0), new TimeSpan(17, 30, 0)),
            "DE" or "EU" => ("W. Europe Standard Time", "Europe/Berlin", new TimeSpan(9, 0, 0), new TimeSpan(17, 30, 0)),
            "IT" => ("W. Europe Standard Time", "Europe/Rome", new TimeSpan(9, 0, 0), new TimeSpan(17, 30, 0)),
            "CH" => ("W. Europe Standard Time", "Europe/Zurich", new TimeSpan(9, 0, 0), new TimeSpan(17, 30, 0)),
            "LU" => ("W. Europe Standard Time", "Europe/Luxembourg", new TimeSpan(9, 0, 0), new TimeSpan(17, 30, 0)),
            "GB" => ("GMT Standard Time", "Europe/London", new TimeSpan(8, 0, 0), new TimeSpan(16, 30, 0)),
            "US" => ("Eastern Standard Time", "America/New_York", new TimeSpan(9, 30, 0), new TimeSpan(16, 0, 0)),
            "JP" => ("Tokyo Standard Time", "Asia/Tokyo", new TimeSpan(9, 0, 0), new TimeSpan(15, 0, 0)),
            "HK" => ("China Standard Time", "Asia/Hong_Kong", new TimeSpan(9, 30, 0), new TimeSpan(16, 0, 0)),
            _ => (string.Empty, string.Empty, TimeSpan.Zero, TimeSpan.Zero)
        };

        if (string.IsNullOrEmpty(windowsId))
        {
            return false;
        }

        var timeZone = ResolveTimeZone(windowsId, ianaId);
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone);

        if (localNow.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        var timeOfDay = localNow.TimeOfDay;
        return timeOfDay >= openTime && timeOfDay <= closeTime;
    }

    private static bool ComputeCommodityFuturesMarketOpen()
    {
        // Horario CME Globex/NYMEX/ICE (hora de Nueva York): abre domingo 18:00 y cierra
        // viernes 17:00, con una pausa diaria de mantenimiento de 17:00 a 18:00 (lunes-jueves).
        var timeZone = ResolveTimeZone("Eastern Standard Time", "America/New_York");
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone);
        var dailyBreakStart = new TimeSpan(17, 0, 0);
        var dailyBreakEnd = new TimeSpan(18, 0, 0);
        var timeOfDay = localNow.TimeOfDay;

        return localNow.DayOfWeek switch
        {
            DayOfWeek.Saturday => false,
            DayOfWeek.Sunday => timeOfDay >= dailyBreakEnd,
            DayOfWeek.Friday => timeOfDay < dailyBreakStart,
            _ => timeOfDay < dailyBreakStart || timeOfDay >= dailyBreakEnd
        };
    }
}
