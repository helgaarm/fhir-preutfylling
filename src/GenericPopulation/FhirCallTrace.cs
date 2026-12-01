using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace GenericPopulation;

/// <summary>Opt-in, request-scoped HTTP inspection. Never persisted or shared between users/runs.</summary>
public sealed class FhirCallTrace
{
    public const int MaxCalls = 64, MaxBodyCharacters = 128 * 1024, MaxTotalCharacters = 1024 * 1024;
    private readonly List<FhirCallRecord> calls = [];
    private readonly HashSet<string> secrets = new(StringComparer.Ordinal);
    private int remaining = MaxTotalCharacters;
    public int TotalCalls { get; private set; }

    internal async Task<FhirCallRecord?> StartAsync(HttpClient client, HttpRequestMessage request, string sourceId, CancellationToken ct)
    {
        TotalCalls++;
        // An omitted call may introduce credentials already present in a retained next-page link.
        // Keep learning request secrets after the display limit; suppress only stored call details.
        var headers = Headers(client.DefaultRequestHeaders, request.Headers, request.Content?.Headers);
        var url = CleanUrl(request.RequestUri!.AbsoluteUri);
        if (calls.Count == MaxCalls) return null;
        headers.TryAdd("Host", [request.RequestUri!.Authority]);
        var call = new FhirCallRecord
        {
            Number = TotalCalls, SourceId = sourceId, StartedAt = DateTimeOffset.UtcNow,
            Request = new() { Method = request.Method.Method, Url = url, Headers = headers }
        };
        if (request.Content is not null)
            Body(call.Request, await request.Content.ReadAsStringAsync(ct), false);
        calls.Add(call);
        return call;
    }

    internal void Response(FhirCallRecord call, HttpResponseMessage response) => call.Response = new()
    {
        Status = (int)response.StatusCode, Version = response.Version.ToString(),
        Headers = Headers(response.Headers, response.Content.Headers)
    };

    internal void ResponseTrailers(FhirCallRecord call, HttpResponseMessage response)
        => call.Response!.Trailers = Headers(response.TrailingHeaders);

    internal void RequestHeaders(FhirCallRecord call, HttpClient client, HttpRequestMessage request)
    {
        // HttpClient can add content/default headers while sending. Refresh after the attempt.
        call.Request.Headers = Headers(client.DefaultRequestHeaders, request.Headers, request.Content?.Headers);
        call.Request.Headers.TryAdd("Host", [request.RequestUri!.Authority]);
    }

    internal void Body(FhirCallMessage message, string text, bool incomplete)
    {
        text = Redact(text);
        var length = Math.Min(text.Length, Math.Min(MaxBodyCharacters, remaining));
        message.Body = text[..length];
        message.BodyTruncated = incomplete || length < text.Length;
        remaining -= length;
    }

    internal void Complete(FhirCallRecord call, string? error)
    {
        call.DurationMs = Math.Round(Stopwatch.GetElapsedTime(call.StartTick).TotalMilliseconds, 1);
        call.Error = error;
    }

    // Redact again at delivery, including secrets learned from later calls in the same run.
    public object Snapshot()
    {
        foreach (var call in calls)
        {
            foreach (var message in new[] { call.Request, call.Response }.OfType<FhirCallMessage>())
            {
                if (message.Url is not null) message.Url = Redact(message.Url);
                if (message.Body is not null) message.Body = Redact(message.Body);
                foreach (var headers in new[] { message.Headers, message.Trailers })
                    foreach (var key in headers.Keys.ToArray())
                        headers[key] = headers[key].Select(Redact).ToArray();
            }
        }
        return new { totalCalls = TotalCalls, omittedCalls = TotalCalls - calls.Count, calls,
            maxBodyCharacters = MaxBodyCharacters, maxTotalCharacters = MaxTotalCharacters };
    }

    private Dictionary<string, string[]> Headers(params HttpHeaders?[] groups)
    {
        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in groups.OfType<HttpHeaders>().SelectMany(h => h))
        {
            if (Sensitive(header.Key))
            {
                foreach (var value in header.Value)
                {
                    secrets.Add(value);
                    if (header.Key.Contains("Authorization", StringComparison.OrdinalIgnoreCase))
                        secrets.Add(value.Split(' ', 2).Last());
                    if (header.Key.Contains("Cookie", StringComparison.OrdinalIgnoreCase))
                        // Set-Cookie attributes (Path=/, Max-Age=0, etc.) are not credentials.
                        foreach (var part in header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)
                            ? value.Split(';').Take(1) : value.Split(';'))
                            if (part.Split('=', 2) is [_, var secret]) secrets.Add(secret.Trim());
                }
                result[header.Key] = ["[MASKERT]"];
            }
            else result[header.Key] = header.Value.Select(v => v.Length <= 8192 ? v : v[..8192] + " [AVKORTET]").ToArray();
        }
        return result;
    }

    private string CleanUrl(string value)
    {
        var split = value.Split('?', 2);
        if (split.Length == 1) return value;
        return split[0] + "?" + string.Join('&', split[1].Split('&').Select(part =>
        {
            var pair = part.Split('=', 2);
            if (!Sensitive(Uri.UnescapeDataString(pair[0])) || pair.Length != 2) return part;
            secrets.Add(Uri.UnescapeDataString(pair[1]));
            return pair[0] + "=[MASKERT]";
        }));
    }

    private static bool Sensitive(string name) => new[] { "authorization", "cookie", "token", "secret", "api-key", "apikey", "api_key", "dpop", "authentication-info" }
        .Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

    private string Redact(string value)
    {
        foreach (var secret in secrets.Where(s => !string.IsNullOrEmpty(s)).OrderByDescending(s => s.Length))
        {
            value = value.Replace(secret, "[MASKERT]", StringComparison.Ordinal);
            value = value.Replace(Uri.EscapeDataString(secret), "[MASKERT]", StringComparison.Ordinal);
        }
        return value;
    }
}

public sealed class FhirCallRecord
{
    public int Number { get; init; }
    public string SourceId { get; init; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public double DurationMs { get; set; }
    public FhirCallMessage Request { get; init; } = new();
    public FhirCallMessage? Response { get; set; }
    public string? Error { get; set; }
    [JsonIgnore] internal long StartTick { get; } = Stopwatch.GetTimestamp();
}

public sealed class FhirCallMessage
{
    public string? Method { get; init; }
    public string? Url { get; set; }
    public int? Status { get; init; }
    public string? Version { get; init; }
    public Dictionary<string, string[]> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string[]> Trailers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? Body { get; set; }
    public bool BodyTruncated { get; set; }
}
