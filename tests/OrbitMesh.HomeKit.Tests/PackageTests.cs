namespace OrbitMesh.HomeKit.Tests;

public class PackageTests
{
    [Theory]
    [InlineData("http://192.168.1.20:8480", true)]
    [InlineData("https://home.example/hap", true)]
    [InlineData("  http://gw:8480  ", true)]
    [InlineData("192.168.1.20:8480", false)]
    [InlineData("ftp://gw", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_gateway_url_must_be_an_http_address(string? url, bool valid) =>
        Assert.Equal(valid, HomeKitPackage.TryParseGatewayUrl(url, out _));

    [Theory]
    [InlineData(22.499999, 7.2, 33.3, 0.1, 22.5)]   // float noise is removed
    [InlineData(22.54, 7.2, 33.3, 0.1, 22.5)]       // snapped to the step, counted from the minimum
    [InlineData(99.0, 7.2, 33.3, 0.1, 33.3)]          // above the range
    [InlineData(-5.0, 7.2, 33.3, 0.1, 7.2)]           // below it
    [InlineData(21.0, null, null, null, 21.0)]          // nothing announced: left alone
    [InlineData(35.4, 20.0, 50.0, 1.0, 35.0)]
    public void A_value_is_fitted_to_what_the_accessory_accepts(double value, double? min, double? max, double? step, double expected) =>
        Assert.Equal(expected, HomeKitPackage.Fit(value, min, max, step), precision: 6);
}
