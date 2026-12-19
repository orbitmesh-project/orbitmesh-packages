using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace OrbitMesh.HomeKit.Tests;

public class GatewayClientTests
{
    private sealed class FakeGateway(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static GatewayClient Client(FakeGateway gateway, string url = "http://gw:8480") => new(new Uri(url), "hapgw_abc_secret", gateway);

    [Fact]
    public async Task It_reads_the_accessories_with_the_api_key_as_bearer()
    {
        var gateway = new FakeGateway(_ => Json(HttpStatusCode.OK, Fixtures.Ecobee));
        using var client = Client(gateway);

        var accessories = await client.GetAccessoriesAsync(CancellationToken.None);

        Assert.Equal(2, accessories.Count);
        var request = Assert.Single(gateway.Requests);
        Assert.Equal("http://gw:8480/v1/accessories", request.Url);
        Assert.Equal("Bearer hapgw_abc_secret", request.Authorization);
    }

    [Fact]
    public async Task A_path_prefix_behind_a_reverse_proxy_is_kept()
    {
        var gateway = new FakeGateway(_ => Json(HttpStatusCode.OK, "[]"));
        using var client = Client(gateway, "https://home.example/hap");
        await client.GetAccessoriesAsync(CancellationToken.None);
        Assert.Equal("https://home.example/hap/v1/accessories", gateway.Requests[0].Url);
    }

    [Fact]
    public async Task It_writes_a_characteristic_and_returns_the_value_the_gateway_holds()
    {
        var gateway = new FakeGateway(_ => Json(HttpStatusCode.OK, """{"pairing":"ecobee","aid":1,"iid":20,"type":"temperature_target","value":22.5}"""));
        using var client = Client(gateway);

        var written = await client.WriteAsync("ecobee", 1, 20, JsonValue.Create(22.5), CancellationToken.None);

        Assert.Equal(22.5, written!.Value.GetDouble());
        var request = Assert.Single(gateway.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("http://gw:8480/v1/pairings/ecobee/accessories/1/characteristics/20", request.Url);
        Assert.Equal("""{"value":22.5}""", request.Body);
    }

    [Fact]
    public async Task A_large_accessory_id_is_written_to_the_right_path()
    {
        var gateway = new FakeGateway(_ => Json(HttpStatusCode.OK, "{}"));
        using var client = Client(gateway);
        await client.WriteAsync("ecobee", 4297546316, 209, JsonValue.Create(true), CancellationToken.None);
        Assert.EndsWith("/accessories/4297546316/characteristics/209", gateway.Requests[0].Url);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":{"code":"invalid_credentials","message":"nope"}}""", "rejected the API key")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":"forbidden","message":"this credential lacks the 'accessories:write' scope"}}""", "needs accessories:read and accessories:write")]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":"forbidden","message":"characteristic is not writable"}}""", "characteristic is not writable")]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"error":{"code":"invalid_value","message":"value above maximum 33.3"}}""", "value above maximum 33.3")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":{"code":"unavailable","message":"the accessory is unreachable"}}""", "the accessory is unreachable")]
    [InlineData(HttpStatusCode.BadGateway, "not json at all", "502")]
    public async Task A_refusal_becomes_a_message_fit_to_log(HttpStatusCode status, string body, string expected)
    {
        using var client = Client(new FakeGateway(_ => Json(status, body)));

        var failure = await Assert.ThrowsAsync<GatewayException>(() => client.WriteAsync("ecobee", 1, 20, JsonValue.Create(99), CancellationToken.None));

        Assert.Equal((int)status, failure.Status);
        Assert.Contains(expected, failure.Message);
        Assert.DoesNotContain("hapgw_abc_secret", failure.Message); // the key never reaches a log
    }

    [Fact]
    public async Task An_unreachable_gateway_is_a_GatewayException_with_status_zero()
    {
        using var client = Client(new FakeGateway(_ => throw new HttpRequestException("Connection refused")));
        var failure = await Assert.ThrowsAsync<GatewayException>(() => client.GetAccessoriesAsync(CancellationToken.None));
        Assert.Equal(0, failure.Status);
        Assert.Contains("cannot reach the gateway at http://gw:8480", failure.Message);
    }

    [Fact]
    public async Task A_failed_tls_handshake_names_its_cause_and_the_usual_fix()
    {
        var tls = new HttpRequestException(
            "The SSL connection could not be established, see inner exception.",
            new System.Security.Authentication.AuthenticationException("Authentication failed because the remote party sent a TLS alert: 'ProtocolVersion'."));
        using var client = Client(new FakeGateway(_ => throw tls), "https://192.168.1.20:8480");

        var failure = await Assert.ThrowsAsync<GatewayException>(() => client.GetAccessoriesAsync(CancellationToken.None));

        Assert.Equal(0, failure.Status);
        Assert.Contains("TLS handshake with 192.168.1.20 failed", failure.Message);
        Assert.Contains("TLS alert", failure.Message);              // the inner exception, not just "see inner exception"
        Assert.Contains("use an http:// GatewayUrl", failure.Message);
        Assert.DoesNotContain("hapgw_abc_secret", failure.Message);
    }

    [Fact]
    public void An_untrusted_certificate_is_not_blamed_on_http_versus_https()
    {
        var failure = new HttpRequestException(
            "The SSL connection could not be established, see inner exception.",
            new System.Security.Authentication.AuthenticationException("The remote certificate is invalid because of errors in the certificate chain: UntrustedRoot"));

        var message = GatewayClient.DescribeConnectionFailure(failure, new Uri("https://hap.example"));

        Assert.Contains("UntrustedRoot", message);
        Assert.Contains("trust store", message);
        Assert.DoesNotContain("plain HTTP", message);
    }

    [Fact]
    public void A_connection_failure_shows_its_inner_reasons_and_the_address_without_any_path()
    {
        var failure = new HttpRequestException("Connection refused", new System.Net.Sockets.SocketException(10061));
        var message = GatewayClient.DescribeConnectionFailure(failure, new Uri("http://gw:8480/hap/"));
        Assert.StartsWith("cannot reach the gateway at http://gw:8480: Connection refused -> ", message);
        Assert.DoesNotContain("/hap", message);
    }

    [Fact]
    public async Task Something_that_is_not_a_hap_gateway_is_recognised()
    {
        using var html = Client(new FakeGateway(_ => Json(HttpStatusCode.OK, "<html>router login</html>")));
        var notJson = await Assert.ThrowsAsync<GatewayException>(() => html.GetAccessoriesAsync(CancellationToken.None));
        Assert.Contains("is GatewayUrl the address of a hap-gateway", notJson.Message);

        using var object_ = Client(new FakeGateway(_ => Json(HttpStatusCode.OK, "{}")));
        var notArray = await Assert.ThrowsAsync<GatewayException>(() => object_.GetAccessoriesAsync(CancellationToken.None));
        Assert.Contains("not a JSON array", notArray.Message);
    }

    [Fact]
    public async Task Accessories_of_an_unexpected_shape_are_skipped_not_fatal()
    {
        using var client = Client(new FakeGateway(_ => Json(HttpStatusCode.OK, """[ 5, {"aid": "x"}, {"pairing":"a","aid":2,"services":[]} ]""")));
        var accessories = await client.GetAccessoriesAsync(CancellationToken.None);
        Assert.Equal("a/2", Assert.Single(accessories).DeviceId);
    }

    [Fact]
    public async Task It_follows_the_event_stream_ignoring_keepalives_and_other_events()
    {
        const string stream =
            "event: hello\ndata: {\"version\": \"0.1.0\"}\n\n" +
            ": ping\n\n" +
            "event: characteristic\ndata: {\"pairing\":\"ecobee\",\"aid\":1,\"iid\":19,\"type\":\"temperature_current\",\"value\":22.4,\"ts\":\"2026-12-18T10:00:00Z\"}\n\n" +
            "event: somethingelse\ndata: {\"pairing\":\"x\",\"aid\":1,\"iid\":1,\"value\":0}\n\n" +
            "event: characteristic\ndata: {\"pairing\":\"ecobee\",\"aid\":4297546316,\"iid\":65,\"value\":true}\r\n\r\n" +
            "event: characteristic\ndata: not json\n\n" +
            "event: characteristic\ndata: {\"pairing\":\"ecobee\",\"aid\":1,\"iid\":20,\"value\":null}\n\n";
        var gateway = new FakeGateway(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(stream, Encoding.UTF8, "text/event-stream") });
        using var client = Client(gateway);

        var events = new List<GatewayEvent>();
        await foreach (var change in client.StreamEventsAsync(CancellationToken.None))
        {
            events.Add(change);
        }

        Assert.Equal(["ecobee/1/19", "ecobee/4297546316/65", "ecobee/1/20"], events.Select(e => $"{e.Pairing}/{e.Aid}/{e.Iid}"));
        Assert.Equal(22.4, events[0].Value.GetDouble());
        Assert.True(events[1].Value.GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, events[2].Value.ValueKind);
        Assert.Equal("http://gw:8480/v1/events", gateway.Requests[0].Url);
    }

    [Fact]
    public async Task A_refused_event_stream_throws_before_any_event()
    {
        using var client = Client(new FakeGateway(_ => Json(HttpStatusCode.Unauthorized, "{}")));
        await Assert.ThrowsAsync<GatewayException>(async () =>
        {
            await foreach (var _ in client.StreamEventsAsync(CancellationToken.None)) { }
        });
    }

    [Fact]
    public async Task Cancelling_stops_the_stream_without_a_GatewayException()
    {
        using var cts = new CancellationTokenSource();
        var gateway = new FakeGateway(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NeverEndingStream()) });
        using var client = Client(gateway);
        cts.CancelAfter(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in client.StreamEventsAsync(cts.Token)) { }
        });
    }

    /// <summary>A body that stays open and silent until cancelled, like an idle event stream.</summary>
    private sealed class NeverEndingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
