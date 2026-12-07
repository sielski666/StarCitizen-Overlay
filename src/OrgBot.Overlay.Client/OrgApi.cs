using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace OrgBot.Overlay.Client;

/// <summary>The bot's web API for a signed-in member. Features that are switched off answer 404, which comes back as null.</summary>
public sealed class OrgApi(HttpClient http)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public HttpClient Http => http;

    public void SignIn(string token) => http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public Task<Me?> GetMeAsync(CancellationToken ct = default) => GetAsync<Me>("auth/me", ct);

    public async Task<IReadOnlyList<Addon>> GetAddonsAsync(CancellationToken ct = default) =>
        await GetAsync<List<Addon>>("api/addons", ct) ?? [];

    public async Task<IReadOnlyList<Channel>> GetChannelsAsync(CancellationToken ct = default) =>
        await GetAsync<List<Channel>>("overlay/api/channels", ct) ?? [];

    public async Task<IReadOnlyList<Message>> GetMessagesAsync(string channelId, string? before = null, CancellationToken ct = default) =>
        await GetAsync<List<Message>>($"overlay/api/channels/{channelId}/messages" + (before is null ? "" : $"?before={before}"), ct) ?? [];

    public async Task<ApiResult> SendMessageAsync(string channelId, string content, CancellationToken ct = default) =>
        await ResultOf(await http.PostAsJsonAsync($"overlay/api/channels/{channelId}/messages", new { content }, Json, ct), ct);

    /// <summary>People who can see the channel, best matches for <paramref name="query"/> first (the @ popup).</summary>
    public async Task<IReadOnlyList<MemberSuggestion>> GetMentionSuggestionsAsync(string channelId, string query, CancellationToken ct = default) =>
        await GetAsync<List<MemberSuggestion>>($"overlay/api/channels/{channelId}/members?q={Uri.EscapeDataString(query)}", ct) ?? [];

    public async Task<IReadOnlyList<VoiceChannel>> GetVoiceAsync(CancellationToken ct = default) =>
        await GetAsync<List<VoiceChannel>>("overlay/api/voice", ct) ?? [];

    /// <summary>Moves you to the voice channel if you're already in voice; otherwise says which link opens it in Discord.</summary>
    public async Task<JoinVoiceResult?> JoinVoiceAsync(string channelId, CancellationToken ct = default)
    {
        using var response = await http.PostAsync($"overlay/api/voice/{channelId}/join", null, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignedOutException();
        }

        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<JoinVoiceResult>(Json, ct) : null;
    }

    /// <summary>Disconnects you from voice (the bot does it, so it needs Move Members).</summary>
    public async Task<LeaveVoiceResult?> LeaveVoiceAsync(CancellationToken ct = default)
    {
        using var response = await http.PostAsync("overlay/api/voice/leave", null, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignedOutException();
        }

        return response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<LeaveVoiceResult>(Json, ct) : null;
    }

    public async Task<IReadOnlyList<Job>> GetOpenJobsAsync(CancellationToken ct = default) =>
        await GetAsync<List<Job>>("jobs/api/open", ct) ?? [];

    public async Task<ApiResult> JoinJobAsync(string jobId, CancellationToken ct = default) =>
        await ResultOf(await http.PostAsync($"jobs/api/{jobId}/accept", null, ct), ct);

    public async Task<ApiResult> LeaveJobAsync(string jobId, CancellationToken ct = default) =>
        await ResultOf(await http.PostAsync($"jobs/api/{jobId}/leave", null, ct), ct);

    public Task<TreasuryStatus?> GetTreasuryAsync(CancellationToken ct = default) => GetAsync<TreasuryStatus>("treasury/api/status", ct);

    public Task<Account?> GetAccountAsync(CancellationToken ct = default) => GetAsync<Account>("accounts/api/me", ct);

    public async Task<IReadOnlyList<Bond>> GetBondsAsync(CancellationToken ct = default) =>
        await GetAsync<List<Bond>>("bonds/api/mine", ct) ?? [];

    public Task<Market?> GetMarketAsync(CancellationToken ct = default) => GetAsync<Market>("stocks/api/market", ct);

    public Task<Holding?> GetHoldingAsync(CancellationToken ct = default) => GetAsync<Holding>("stocks/api/mine", ct);

    private async Task<T?> GetAsync<T>(string path, CancellationToken ct) where T : class
    {
        using var response = await http.GetAsync(path, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.NoContent)
        {
            return null;
        }

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new SignedOutException();
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, ct);
    }

    private static async Task<ApiResult> ResultOf(HttpResponseMessage response, CancellationToken ct)
    {
        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                return new ApiResult(true, null);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new SignedOutException();
            }

            var text = await response.Content.ReadAsStringAsync(ct);
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("message", out var message))
                {
                    return new ApiResult(false, message.GetString());
                }
            }
            catch (JsonException)
            {
            }

            return new ApiResult(false, response.StatusCode switch
            {
                HttpStatusCode.Forbidden => "You can't post in that channel.",
                HttpStatusCode.NotFound => "That's gone, or the feature is switched off.",
                _ => string.IsNullOrWhiteSpace(text) ? $"The bot said {(int)response.StatusCode}." : text.Trim('"'),
            });
        }
    }
}

public sealed record ApiResult(bool Succeeded, string? Error);

/// <summary>The saved sign-in has expired or was revoked; the member needs to sign in again.</summary>
public sealed class SignedOutException() : Exception("Signed out: please sign in again.");
