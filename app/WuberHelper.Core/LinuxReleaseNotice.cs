using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WuberHelper.Core;

/// <summary>Asks GitHub once a day whether this Linux Helper is behind the latest fork release.</summary>
public sealed class LinuxReleaseNotice
{
    public const string LatestApi = "https://api.github.com/repos/uncleLukie/wuber-helper-linux/releases/latest";
    public const string ReleasesPage = "https://github.com/uncleLukie/wuber-helper-linux/releases/latest";
    private static readonly TimeSpan Every = TimeSpan.FromHours(24);
    private static readonly Regex Tag = new(@"\Alinux-[0-9]{1,3}(\.[0-9]{1,3}){2}-[0-9a-f]{7,40}\z", RegexOptions.CultureInvariant);

    private readonly HttpClient _http;
    private readonly HelperSettings _settings;
    private readonly Action _save;
    private readonly string? _currentTag;
    private DateTimeOffset? _askedAt;
    private HelperRelease? _newer;

    public LinuxReleaseNotice(HttpClient http, HelperSettings settings, Action save, string? currentTag)
    {
        _http = http;
        _settings = settings;
        _save = save;
        _currentTag = string.IsNullOrWhiteSpace(currentTag) ? null : currentTag;
        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WuberHelper", _currentTag ?? "linux"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public HelperRelease? Visible => _newer is not null && _newer.Latest != _settings.DismissedUpdate ? _newer : null;

    public async Task<bool> CheckIfDueAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        if (_settings.Paused || _currentTag is null || (_askedAt is DateTimeOffset at && now - at < Every)) return false;
        _askedAt = now;
        HelperRelease? release = await FetchLatestAsync(ct);
        if (release is not null) _newer = IsNewer(release.Latest, _currentTag) ? release : null;
        return true;
    }

    public void Dismiss()
    {
        if (_newer is null) return;
        _settings.DismissedUpdate = _newer.Latest;
        _save();
    }

    public async Task<HelperRelease?> FetchLatestAsync(CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage res = await _http.GetAsync(LatestApi, ct);
            if (!res.IsSuccessStatusCode) return null;
            string? body = await HelperSettings.ReadBodyAsync(res.Content, HelperSettings.MaxApiResponseBytes, ct);
            return body is null ? null : Parse(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    internal static HelperRelease? Parse(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (!root.TryGetProperty("tag_name", out JsonElement tagEl) || tagEl.ValueKind != JsonValueKind.String) return null;
        if (!root.TryGetProperty("html_url", out JsonElement urlEl) || urlEl.ValueKind != JsonValueKind.String) return null;
        string tag = tagEl.GetString()!, url = urlEl.GetString()!;
        return Tag.IsMatch(tag) && IsAllowedReleaseUrl(url) ? new HelperRelease(tag, url) : null;
    }

    internal static bool IsNewer(string latest, string current) =>
        Tag.IsMatch(latest) && Tag.IsMatch(current) && !string.Equals(latest, current, StringComparison.Ordinal);

    public static bool IsAllowedReleaseUrl(string? url) =>
        !string.IsNullOrEmpty(url) &&
        !url.Any(char.IsControl) &&
        Uri.TryCreate(url, UriKind.Absolute, out Uri? u) &&
        u.Scheme == Uri.UriSchemeHttps &&
        u.IsDefaultPort &&
        string.IsNullOrEmpty(u.UserInfo) &&
        u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        u.AbsolutePath.StartsWith("/uncleLukie/wuber-helper-linux/", StringComparison.OrdinalIgnoreCase);
}
