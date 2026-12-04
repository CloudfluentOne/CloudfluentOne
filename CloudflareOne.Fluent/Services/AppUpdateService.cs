using System.Net.Http;
using System.Text.Json;
using CloudflareOne.Core;

namespace CloudflareOne_Fluent.Services;

internal static class AppUpdateService
{
    // Placeholder requested until the project's release feed is published.
    internal static Uri FeedUri { get; } = new("https://example.com/cloudfluent-one/releases/latest.json");
    internal static bool IsConfigured => FeedUri.Host != "example.com";

    internal static async Task<AppRelease?> CheckLatestAsync(CancellationToken token)
    {
        if (!IsConfigured) return null;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
        using var request = new HttpRequestMessage(HttpMethod.Get, FeedUri);
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > 65536) throw new InvalidDataException("The app update feed is too large.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        await using var source = await response.Content.ReadAsStreamAsync(deadline.Token);
        using var data = new MemoryStream();
        var buffer = new byte[4096];
        int count;
        while ((count = await source.ReadAsync(buffer, deadline.Token)) > 0)
        {
            if (data.Length + count > 65536) throw new InvalidDataException("The app update feed is too large.");
            data.Write(buffer, 0, count);
        }
        data.Position = 0;
        using var json = await JsonDocument.ParseAsync(data, new JsonDocumentOptions { MaxDepth = 8 }, deadline.Token);
        return AppRelease.Parse(json.RootElement, FeedUri);
    }
}
