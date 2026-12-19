using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrbitMesh.HomeKit;

/// <summary>The hap-gateway refused, or could not be reached. <see cref="Status"/> is the HTTP status, 0 when there was no answer.</summary>
internal sealed class GatewayException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

/// <summary>A change of one characteristic, as pushed on the gateway's event stream.</summary>
internal sealed record GatewayEvent(string Pairing, long Aid, long Iid, JsonElement Value);

/// <summary>The part of the hap-gateway's HTTP API this package uses: read the accessories, follow their changes
/// (server-sent events), write a characteristic. Every failure comes out as a <see cref="GatewayException"/> with a message fit to log.</summary>
internal sealed class GatewayClient : IDisposable
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    // The gateway sends a keepalive every 15 s: a stream silent for four times that is dead, even if TCP does not say so.
    private static readonly TimeSpan StreamIdleTimeout = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;

    /// <param name="baseUri">The gateway's address (a path prefix behind a reverse proxy is kept).</param>
    /// <param name="handler">Only for tests: replaces the network.</param>
    public GatewayClient(Uri baseUri, string apiKey, HttpMessageHandler? handler = null)
    {
        _http = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = Timeout.InfiniteTimeSpan; // per request below: the event stream must be able to stay open
        _http.BaseAddress = baseUri.AbsolutePath.EndsWith('/') ? baseUri : new Uri(baseUri.AbsoluteUri + "/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("OrbitMesh.HomeKit");
    }

    public void Dispose() => _http.Dispose();

    public async Task<List<HkAccessory>> GetAccessoriesAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(new HttpRequestMessage(HttpMethod.Get, "v1/accessories"), cancellationToken);
        var body = await ReadBodyAsync(response, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new GatewayException(0, "the gateway's accessory list is not a JSON array - is this a hap-gateway ?");
            }
            return document.RootElement.EnumerateArray().Select(HkAccessory.TryParse).OfType<HkAccessory>().ToList();
        }
        catch (JsonException)
        {
            throw new GatewayException(0, "the gateway's answer is not JSON - is GatewayUrl the address of a hap-gateway ?");
        }
    }

    /// <summary>Writes one characteristic and returns the value the gateway now holds for it.</summary>
    public async Task<JsonElement?> WriteAsync(string pairing, long aid, long iid, JsonNode? value, CancellationToken cancellationToken)
    {
        var path = $"v1/pairings/{Uri.EscapeDataString(pairing)}/accessories/{aid}/characteristics/{iid}";
        using var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = new StringContent(new JsonObject { ["value"] = value }.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        using var response = await SendAsync(request, cancellationToken);
        var body = await ReadBodyAsync(response, cancellationToken);
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("value", out var written) ? written.Clone() : null;
        }
        catch (JsonException)
        {
            return null; // written, the answer just is not what we expected
        }
    }

    /// <summary>The gateway's change events, until the stream ends or fails (which throws).</summary>
    public async IAsyncEnumerable<GatewayEvent> StreamEventsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "v1/events");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await SendAsync(request, cancellationToken, HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        string? eventName = null;
        var data = new StringBuilder();
        while (true)
        {
            var line = await ReadLineAsync(reader, cancellationToken);
            if (line == null)
            {
                yield break;
            }
            if (line.Length == 0)
            {
                if (eventName == "characteristic" && ParseEvent(data.ToString()) is { } change)
                {
                    yield return change;
                }
                eventName = null;
                data.Clear();
            }
            else if (line[0] == ':')
            {
                // keepalive comment
            }
            else if (line.StartsWith("event:", StringComparison.Ordinal))
            {
                eventName = line["event:".Length..].Trim();
            }
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                data.Append(line["data:".Length..].TrimStart());
            }
        }
    }

    internal static GatewayEvent? ParseEvent(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("pairing", out var pairing) && pairing.ValueKind == JsonValueKind.String
                && root.TryGetProperty("aid", out var aid) && aid.TryGetInt64(out var aidValue)
                && root.TryGetProperty("iid", out var iid) && iid.TryGetInt64(out var iidValue))
            {
                return new GatewayEvent(pairing.GetString()!, aidValue, iidValue, root.TryGetProperty("value", out var value) ? value.Clone() : default);
            }
        }
        catch (JsonException)
        {
            // a malformed event is ignored: the next refresh brings the value anyway
        }
        return null;
    }

    private static async Task<string?> ReadLineAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(StreamIdleTimeout);
        try
        {
            return await reader.ReadLineAsync(idle.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GatewayException(0, "the gateway's event stream went silent (no keepalive for 60 s)");
        }
        catch (IOException ex)
        {
            throw new GatewayException(0, $"the gateway's event stream broke: {ex.Message}");
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken, HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // The timeout covers getting the answer, not a stream that stays open on purpose.
        timeout.CancelAfter(RequestTimeout);
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, completion, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GatewayException(0, $"the gateway did not answer within {RequestTimeout.TotalSeconds:0} s");
        }
        catch (HttpRequestException ex)
        {
            throw new GatewayException(0, DescribeConnectionFailure(ex, _http.BaseAddress!));
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }
        using (response)
        {
            throw new GatewayException((int)response.StatusCode, await DescribeFailureAsync(response, cancellationToken));
        }
    }

    /// <summary>The real reason is in the inner exceptions ("The SSL connection could not be established, see inner exception"
    /// alone says nothing): they are put in the message, and a failed TLS handshake gets the usual cause.</summary>
    internal static string DescribeConnectionFailure(HttpRequestException failure, Uri address)
    {
        var reasons = new List<string>();
        for (Exception? current = failure; current != null; current = current.InnerException)
        {
            if (!reasons.Contains(current.Message))
            {
                reasons.Add(current.Message);
            }
        }
        var detail = string.Join(" -> ", reasons);

        var tls = false;
        for (Exception? current = failure; current != null; current = current.InnerException)
        {
            tls |= current is System.Security.Authentication.AuthenticationException;
        }
        if (!tls)
        {
            return $"cannot reach the gateway at {address.GetLeftPart(UriPartial.Authority)}: {detail}";
        }
        var certificate = detail.Contains("certificate", StringComparison.OrdinalIgnoreCase);
        if (certificate)
        {
            // UntrustedRoot, a name that does not match, an expired certificate: the TLS is fine, this machine does not accept the certificate.
            return $"TLS handshake with {address.Host} failed: {detail}. The gateway's certificate is not accepted by the machine running this package: "
                 + "install the certificate authority that signed it in that machine's trust store (or use a certificate from a public authority), "
                 + "and make sure GatewayUrl uses a host name the certificate is valid for";
        }
        return address.Scheme == Uri.UriSchemeHttps
            ? $"TLS handshake with {address.Host} failed: {detail}. The hap-gateway itself speaks plain HTTP: use an http:// GatewayUrl, "
              + "unless a reverse proxy terminates TLS in front of it, on the port GatewayUrl names"
            : $"TLS handshake with {address.Host} failed: {detail}";
    }

    private static async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new GatewayException(0, $"the gateway's answer was cut: {ex.Message}");
        }
    }

    private static async Task<string> DescribeFailureAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? message = null;
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (document.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("message", out var text))
            {
                message = text.GetString();
            }
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException)
        {
            // no readable body: the status is all there is
        }
        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "the gateway rejected the API key (is ApiKey right, and not revoked or expired ?)",
            // The gateway also answers 403 for a characteristic that is not writable: only a scope problem gets the scope hint.
            HttpStatusCode.Forbidden when message?.Contains("scope", StringComparison.OrdinalIgnoreCase) == true =>
                $"{message} - the API key needs accessories:read and accessories:write",
            HttpStatusCode.Forbidden => message ?? "the gateway answered 403 Forbidden",
            _ => message ?? $"the gateway answered {(int)response.StatusCode} {response.ReasonPhrase}",
        };
    }
}
