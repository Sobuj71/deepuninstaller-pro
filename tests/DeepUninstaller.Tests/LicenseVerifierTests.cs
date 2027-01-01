using DeepUninstaller.Security;
using Xunit;

namespace DeepUninstaller.Tests;

public sealed class LicenseVerifierTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    [InlineData("%%% .%%%")]
    [InlineData("e30.YQ==")]
    public void VerifySignedLicenseRejectsMalformedTokens(string token)
    {
        bool valid = LicenseVerifier.VerifySignedLicense(token, out LicensePayload? payload);

        Assert.False(valid);
        Assert.Null(payload);
    }

    [Fact]
    public void VerifySignedLicenseRejectsNullToken()
    {
        bool valid = LicenseVerifier.VerifySignedLicense(null!, out LicensePayload? payload);

        Assert.False(valid);
        Assert.Null(payload);
    }

    [Fact]
    public void IsPayloadValidRejectsNullAndExpiredPayloadsWithoutReadingMachineId()
    {
        DateTime now = DateTime.UtcNow;
        Func<string> unexpectedMachineIdLookup = () => throw new InvalidOperationException("Machine ID should not be read.");

        Assert.False(LicenseVerifier.IsPayloadValid(null, now, unexpectedMachineIdLookup));
        Assert.False(
            LicenseVerifier.IsPayloadValid(
                new LicensePayload { HardwareId = "device", ExpiresUtc = now.AddTicks(-1) },
                now,
                unexpectedMachineIdLookup));
    }

    [Fact]
    public void IsPayloadValidAcceptsWildcardWithoutReadingMachineId()
    {
        var payload = new LicensePayload { HardwareId = "*", ExpiresUtc = DateTime.UtcNow.AddDays(1) };
        Func<string> unexpectedMachineIdLookup = () => throw new InvalidOperationException("Machine ID should not be read.");

        Assert.True(LicenseVerifier.IsPayloadValid(payload, DateTime.UtcNow, unexpectedMachineIdLookup));
    }

    [Fact]
    public void IsPayloadValidMatchesMachineIdWithoutCaseSensitivity()
    {
        var payload = new LicensePayload { HardwareId = "DEVICE-123", ExpiresUtc = DateTime.UtcNow.AddDays(1) };

        Assert.True(LicenseVerifier.IsPayloadValid(payload, DateTime.UtcNow, () => "device-123"));
        Assert.False(LicenseVerifier.IsPayloadValid(payload, DateTime.UtcNow, () => "different-device"));
    }

    [Fact]
    public void IsPayloadValidAcceptsPayloadExpiringAtValidationTime()
    {
        DateTime now = DateTime.UtcNow;
        var payload = new LicensePayload { HardwareId = "device", ExpiresUtc = now };

        Assert.True(LicenseVerifier.IsPayloadValid(payload, now, () => "device"));
    }
}
