using System;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Services;

namespace RustPlusDesktop.Tests;

[TestClass]
public sealed class RustPlusAuthTokenTests
{
    [TestMethod]
    public void ParseJwtClaims_ReadsSteamIdAndUtcDates()
    {
        var issued = DateTimeOffset.FromUnixTimeSeconds(1_900_000_000).ToUnixTimeSeconds();
        var expires = issued + 14 * 24 * 60 * 60;
        var token = MakeToken(new { iat = issued, exp = expires, steamId = "76561198000000001", version = 2 });

        var claims = RustCompanionAuthService.ParseJwtClaims(token);

        Assert.IsTrue(claims.IsWellFormed);
        Assert.AreEqual(76561198000000001UL, claims.SteamId);
        Assert.AreEqual(2, claims.Version);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(issued).UtcDateTime, claims.IssuedAtUtc);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(expires).UtcDateTime, claims.ExpiresAtUtc);
    }

    [TestMethod]
    public void ParseJwtClaims_ReadsFacepunchExpiryFromProtectedHeader()
    {
        var issued = DateTimeOffset.FromUnixTimeSeconds(1_900_000_000).ToUnixTimeSeconds();
        var expires = issued + 14 * 24 * 60 * 60;
        var token = MakeToken(
            new { alg = "none", exp = expires, iat = issued },
            new { steamId = "76561198000000001" });

        var claims = RustCompanionAuthService.ParseJwtClaims(token);

        Assert.IsTrue(claims.IsWellFormed, claims.Error);
        Assert.AreEqual(76561198000000001UL, claims.SteamId);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(issued).UtcDateTime, claims.IssuedAtUtc);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(expires).UtcDateTime, claims.ExpiresAtUtc);
    }

    [TestMethod]
    public void ParseJwtClaims_RejectsTokenWithoutExpiryInHeaderOrPayload()
    {
        var token = MakeToken(new { alg = "none" }, new { steamId = "76561198000000001" });

        var claims = RustCompanionAuthService.ParseJwtClaims(token);

        Assert.IsFalse(claims.IsWellFormed);
        Assert.IsNull(claims.ExpiresAtUtc);
        StringAssert.Contains(claims.Error!, "payload or protected header");
    }

    [TestMethod]
    public async System.Threading.Tasks.Task CheckTokenStatusAsync_ExpiredTokenDoesNotCallNetwork()
    {
        var expires = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
        var token = MakeToken(new { exp = expires, steam_id = "76561198000000001" });

        var result = await RustCompanionAuthService.CheckTokenStatusAsync(token);

        Assert.AreEqual(RustPlusTokenStatus.Expired, result.Status);
    }

    [TestMethod]
    public void AuthModuleIsLoadedByTheDesktopProvider()
    {
        Assert.IsTrue(RustPlusAuthAssembly.IsAvailable);
        Assert.IsTrue(CompanionAuthManager.Provider.IsAvailable);
    }

    [TestMethod]
    public void ParseJwtClaims_ReadsTwoPartFacepunchClaims()
    {
        const long expiry = 1_900_000_000;
        var token = EncodeSegment(new { exp = expiry, steamId = "76561198000000001", version = 2 }) + ".c2ln";

        var claims = RustCompanionAuthService.ParseJwtClaims(token);

        Assert.IsTrue(claims.IsWellFormed, claims.Error);
        Assert.AreEqual(DateTimeOffset.FromUnixTimeSeconds(expiry).UtcDateTime, claims.ExpiresAtUtc);
        Assert.AreEqual(76561198000000001UL, claims.SteamId);
        Assert.AreEqual(2, claims.Version);
        Assert.IsNull(claims.IssuedAtUtc);
    }

    [TestMethod]
    public void ParseJwtClaims_RejectsInvalidTwoPartTokens()
    {
        Assert.IsFalse(RustCompanionAuthService.ParseJwtClaims(EncodeSegment(new { sub = "1" }) + ".c2ln").IsWellFormed);
        Assert.IsFalse(RustCompanionAuthService.ParseJwtClaims(EncodeSegment(new { exp = 1900000000 }) + ".!").IsWellFormed);
        Assert.IsFalse(RustCompanionAuthService.ParseJwtClaims(EncodeSegment(new[] { 1, 2 }) + ".c2ln").IsWellFormed);
    }

    [TestMethod]
    public async System.Threading.Tasks.Task CheckTokenStatusAsync_ExpiredTwoPartTokenDoesNotCallNetwork()
    {
        var token = EncodeSegment(new { exp = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds() }) + ".c2ln";
        var result = await RustCompanionAuthService.CheckTokenStatusAsync(token);
        Assert.AreEqual(RustPlusTokenStatus.Expired, result.Status);
    }

    [TestMethod]
    public void ParseJwtClaims_RejectsMalformedTokens()
    {
        var claims = RustCompanionAuthService.ParseJwtClaims("not-a-jwt");

        Assert.IsFalse(claims.IsWellFormed);
        Assert.IsNull(claims.ExpiresAtUtc);
    }

    [TestMethod]
    public void RustPlusCallbackValidation_AcceptsTheCallback()
    {
        var callback = "Location: \"rust-plus://rust-auth-session?steamId=76561198000000001&token=test-token\"";

        Assert.IsTrue(NativeFcmRegistrationService.IsValidRustPlusCallback(callback));
    }

    [TestMethod]
    public void RustPlusCallbackValidation_RejectsSteamAndAnalyticsUrls()
    {
        Assert.IsFalse(NativeFcmRegistrationService.IsValidRustPlusCallback(
            "https://steamcommunity.com/openid/login?openid.mode=checkid_setup"));
        Assert.IsFalse(NativeFcmRegistrationService.IsValidRustPlusCallback(
            "https://analytics.google.com/g/collect?en=page_view"));
        Assert.IsFalse(NativeFcmRegistrationService.IsValidRustPlusCallback(null));
    }

    private static string MakeToken<T>(T payload) =>
        MakeToken(new { alg = "none" }, payload);

    private static string MakeToken<THeader, TPayload>(THeader header, TPayload payload) =>
        EncodeSegment(header) + "." + EncodeSegment(payload) + ".test-signature";

    private static string EncodeSegment<T>(T value) =>
        Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(value))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
