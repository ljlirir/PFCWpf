using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace PFCWpf;

internal enum UpdateState { Idle, Checking, Current, Available, NoRelease, Failed }

internal static class UpdateService
{
    internal const string ReleasePage = "https://github.com/ljlirir/PFCWpf/releases/latest";
    private const string Api = "https://api.github.com/repos/ljlirir/PFCWpf/releases/latest";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 1024 * 1024 };
    private static readonly Version Current = typeof(App).Assembly.GetName().Version!;
    internal static string VersionText => Current.ToString(Current.Revision > 0 ? 4 : Current.Build > 0 ? 3 : 2);

    internal static async Task<(UpdateState State, string? Version)> CheckAsync(HttpClient? client = null)//检查是否有新版本，若有则返回新版本号，client 为可选的 HttpClient 对象
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Api);
            request.Headers.UserAgent.ParseAdd($"PFCWpf/{VersionText}");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await (client ?? Client).SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotFound) return (UpdateState.NoRelease, null);
            response.EnsureSuccessStatusCode();
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = body.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tag_name", out var tag) ||
                tag.ValueKind != JsonValueKind.String || !Version.TryParse(tag.GetString()!.TrimStart('v', 'V'), out var release))
                return (UpdateState.Failed, null);
            var normalized = new Version(release.Major, release.Minor, Math.Max(0, release.Build), Math.Max(0, release.Revision));
            return normalized > Current ? (UpdateState.Available, release.ToString()) : (UpdateState.Current, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return (UpdateState.Failed, null);
        }
    }
}
