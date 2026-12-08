using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WinSpotlight.Services;

/// <summary>
/// Lightweight currency exchange rate provider with 6-hour local disk caching
/// and offline fallback rates (base: USD).
/// </summary>
public sealed class CurrencyService
{
    private const string RatesApiUrl = "https://open.er-api.com/v6/latest/USD";
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(6);

    private static readonly Dictionary<string, string> CurrencyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usd"] = "USD", ["$"] = "USD", ["dollar"] = "USD", ["dollars"] = "USD", ["dolar"] = "USD",
        ["eur"] = "EUR", ["€"] = "EUR", ["euro"] = "EUR", ["euros"] = "EUR",
        ["try"] = "TRY", ["₺"] = "TRY", ["tl"] = "TRY", ["lira"] = "TRY",
        ["gbp"] = "GBP", ["£"] = "GBP", ["pound"] = "GBP", ["sterlin"] = "GBP",
        ["jpy"] = "JPY", ["¥"] = "JPY", ["yen"] = "JPY",
        ["chf"] = "CHF", ["cad"] = "CAD", ["aud"] = "AUD", ["cny"] = "CNY", ["rmb"] = "CNY",
        ["inr"] = "INR", ["brl"] = "BRL", ["krw"] = "KRW", ["rub"] = "RUB", ["sek"] = "SEK",
        ["nok"] = "NOK", ["dkk"] = "DKK", ["pln"] = "PLN", ["czk"] = "CZK", ["huf"] = "HUF",
        ["aed"] = "AED", ["sar"] = "SAR", ["sgd"] = "SGD", ["hkd"] = "HKD", ["mxn"] = "MXN",
        ["zar"] = "ZAR", ["nzd"] = "NZD", ["ron"] = "RON", ["bgn"] = "BGN", ["uah"] = "UAH"
    };

    private static readonly Dictionary<string, double> FallbackRatesUsdBase = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 1.0,
        ["EUR"] = 0.92,
        ["TRY"] = 35.50,
        ["GBP"] = 0.79,
        ["JPY"] = 152.0,
        ["CHF"] = 0.88,
        ["CAD"] = 1.40,
        ["AUD"] = 1.54,
        ["CNY"] = 7.25,
        ["INR"] = 84.50,
        ["BRL"] = 5.80,
        ["KRW"] = 1400.0,
        ["RUB"] = 98.0,
        ["SEK"] = 10.85,
        ["NOK"] = 11.05,
        ["DKK"] = 6.86,
        ["PLN"] = 4.05,
        ["CZK"] = 23.40,
        ["HUF"] = 385.0,
        ["AED"] = 3.6725,
        ["SAR"] = 3.75,
        ["SGD"] = 1.34,
        ["HKD"] = 7.78,
        ["MXN"] = 20.10,
        ["ZAR"] = 18.20,
        ["NZD"] = 1.69,
        ["RON"] = 4.58,
        ["BGN"] = 1.80,
        ["UAH"] = 41.50
    };

    private readonly SettingsService _settingsService;
    private readonly string _cachePath;
    private readonly object _lock = new();

    private Dictionary<string, double> _rates = new(FallbackRatesUsdBase, StringComparer.OrdinalIgnoreCase);
    private DateTime _lastFetchedUtc = DateTime.MinValue;
    private bool _isLiveData;
    private int _isRefreshing;

    public CurrencyService(SettingsService settingsService)
    {
        _settingsService = settingsService;

        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinSpotlight");

        _cachePath = Path.Combine(dir, "rates.json");
        LoadFromDisk();
    }

    public bool TryNormalizeCurrency(string token, out string isoCode)
    {
        return CurrencyAliases.TryGetValue(token.Trim(), out isoCode!);
    }

    public bool TryConvert(double amount, string fromCode, string toCode, out double converted, out bool isLive)
    {
        converted = 0;
        isLive = false;

        if (!_settingsService.Current.EnableLiveCurrency)
        {
            return false;
        }

        // Trigger non-blocking refresh if stale
        if (DateTime.UtcNow - _lastFetchedUtc > RefreshInterval)
        {
            _ = RefreshRatesAsync();
        }

        lock (_lock)
        {
            if (!_rates.TryGetValue(fromCode, out double fromPerUsd) ||
                !_rates.TryGetValue(toCode, out double toPerUsd) ||
                fromPerUsd <= 0)
            {
                return false;
            }

            double inUsd = amount / fromPerUsd;
            converted = inUsd * toPerUsd;
            isLive = _isLiveData;
            return true;
        }
    }

    public Task RefreshRatesAsync(CancellationToken cancellationToken = default)
    {
        if (!_settingsService.Current.EnableLiveCurrency)
        {
            return Task.CompletedTask;
        }

        if (Interlocked.CompareExchange(ref _isRefreshing, 1, 0) != 0)
        {
            return Task.CompletedTask;
        }

        return Task.Run(async () =>
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                using HttpResponseMessage response = await http.GetAsync(RatesApiUrl, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return;
                }

                string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("rates", out JsonElement ratesEl) ||
                    ratesEl.ValueKind != JsonValueKind.Object)
                {
                    return;
                }

                var updated = new Dictionary<string, double>(FallbackRatesUsdBase, StringComparer.OrdinalIgnoreCase);
                foreach (JsonProperty prop in ratesEl.EnumerateObject())
                {
                    if (CurrencyAliases.ContainsKey(prop.Name) && prop.Value.TryGetDouble(out double rate) && rate > 0)
                    {
                        updated[prop.Name.ToUpperInvariant()] = rate;
                    }
                }

                DateTime now = DateTime.UtcNow;
                lock (_lock)
                {
                    _rates = updated;
                    _lastFetchedUtc = now;
                    _isLiveData = true;
                }

                SaveToDisk(updated, now);
            }
            catch
            {
                // Offline or blocked network: seamlessly keep cached/fallback rates
            }
            finally
            {
                Interlocked.Exchange(ref _isRefreshing, 0);
            }
        }, cancellationToken);
    }

    private void LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return;
            }

            string json = File.ReadAllText(_cachePath);
            CachedRatesPayload? payload = JsonSerializer.Deserialize<CachedRatesPayload>(json);
            if (payload?.Rates is null || payload.Rates.Count == 0)
            {
                return;
            }

            lock (_lock)
            {
                foreach (KeyValuePair<string, double> kvp in payload.Rates)
                {
                    if (kvp.Value > 0)
                    {
                        _rates[kvp.Key] = kvp.Value;
                    }
                }

                _lastFetchedUtc = payload.FetchedUtc;
                _isLiveData = true;
            }
        }
        catch
        {
            // Ignore corrupted cache
        }
    }

    private void SaveToDisk(Dictionary<string, double> rates, DateTime fetchedUtc)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_cachePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var payload = new CachedRatesPayload { FetchedUtc = fetchedUtc, Rates = rates };
            string json = JsonSerializer.Serialize(payload);
            string tempPath = _cachePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _cachePath, overwrite: true);
        }
        catch
        {
            // Ignore write errors
        }
    }

    private sealed class CachedRatesPayload
    {
        public DateTime FetchedUtc { get; set; }
        public Dictionary<string, double> Rates { get; set; } = [];
    }
}
