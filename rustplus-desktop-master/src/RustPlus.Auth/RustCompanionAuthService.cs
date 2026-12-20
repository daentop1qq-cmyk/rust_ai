using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace RustPlusDesk.Services;

/// <summary>Reads and checks the desktop's Rust+ Companion login token.</summary>
public static class RustCompanionAuthService
{
    private const string HistoryEndpoint = "https://companion-rust.facepunch.com/api/history/read";
    private const string NativeUserAgent = "okhttp/4.9.2";
    private static readonly HttpClient s_httpClient = CreateHttpClient();

    private static string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RustPlusDesk", "rustplusjs-config.json");

    private static HttpClient CreateHttpClient() => new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    /// <summary>Reads the Rust+ auth token from the local app config without logging or exposing it.</summary>
    public static string? ReadCurrentToken()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            var root = doc.RootElement;
            return ReadString(root, "rustplus_auth_token")
                ?? ReadString(root, "rustplus_token")
                ?? ReadString(root, "auth_token")
                ?? ReadString(root, "token");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Decodes public claims from a three-part JWT or a two-part Facepunch token whose first
    /// segment contains JSON claims. Three-part tokens may also carry expiry in the header.
    /// This does not validate the signature; callers that need
    /// server-side validity must use <see cref="CheckTokenStatusAsync"/>.
    /// </summary>
    public static RustPlusAuthTokenClaims ParseJwtClaims(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return RustPlusAuthTokenClaims.Invalid("Token is empty.");

        var parts = token.Split('.');
        if ((parts.Length != 2 && parts.Length != 3) || parts.Any(string.IsNullOrWhiteSpace))
            return RustPlusAuthTokenClaims.Invalid("Token is not a supported two- or three-part format.");

        try
        {
            if (parts.Length == 2)
            {
                // Facepunch also returns a compact claims.signature format, not a JWT.
                // Decoding does not authenticate either segment: Facepunch must validate it.
                using var claimsDocument = JsonDocument.Parse(DecodeBase64Url(parts[0]));
                if (claimsDocument.RootElement.ValueKind != JsonValueKind.Object ||
                    DecodeBase64Url(parts[1]).Length == 0)
                    return RustPlusAuthTokenClaims.Invalid("Two-part token has invalid claims or signature encoding.");
                var root = claimsDocument.RootElement;
                if (!TryReadUnixDate(root, "exp", out var expiry) || expiry is null)
                    return RustPlusAuthTokenClaims.Invalid("Two-part token has no valid exp claim.");
                TryReadUnixDate(root, "iat", out var issued);
                return new RustPlusAuthTokenClaims(true, null,
                    TryReadUnsigned(root, "steamid", "steam_id", "steamId", "player_id", "playerId", "sub"),
                    TryReadInt(root, "version", "ver"), issued, expiry);
            }

            var headerBytes = DecodeBase64Url(parts[0]);
            var payloadBytes = DecodeBase64Url(parts[1]);
            using var headerDocument = JsonDocument.Parse(headerBytes);
            using var payloadDocument = JsonDocument.Parse(payloadBytes);
            if (headerDocument.RootElement.ValueKind != JsonValueKind.Object)
                return RustPlusAuthTokenClaims.Invalid("JWT header is not an object.");
            if (payloadDocument.RootElement.ValueKind != JsonValueKind.Object)
                return RustPlusAuthTokenClaims.Invalid("JWT payload is not an object.");

            var header = headerDocument.RootElement;
            var payload = payloadDocument.RootElement;
            if (!TryReadUnixDate(payload, "exp", out var expiresAt) || expiresAt is null)
            {
                // exp normally belongs in the payload. Preserve compatibility with Facepunch's
                // token variant that carries the signed expiry in the protected JWT header.
                if (!TryReadUnixDate(header, "exp", out expiresAt) || expiresAt is null)
                    return RustPlusAuthTokenClaims.Invalid("JWT has no valid exp claim in payload or protected header.");
            }

            TryReadUnixDate(payload, "iat", out var issuedAt);
            if (issuedAt is null) TryReadUnixDate(header, "iat", out issuedAt);
            var steamId = TryReadUnsigned(payload, "steamid", "steam_id", "steamId", "player_id", "playerId", "sub");
            if (steamId == 0)
                steamId = TryReadUnsigned(header, "steamid", "steam_id", "steamId", "player_id", "playerId", "sub");
            var version = TryReadInt(payload, "version", "ver");
            if (version == 0) version = TryReadInt(header, "version", "ver");
            return new RustPlusAuthTokenClaims(true, null, steamId, version, issuedAt, expiresAt);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException or OverflowException)
        {
            return RustPlusAuthTokenClaims.Invalid("JWT payload could not be decoded.");
        }
    }

    /// <summary>
    /// Checks expiry locally, then asks Facepunch's notification-history endpoint to validate the
    /// token. A network failure is reported separately from an invalid or expired token.
    /// </summary>
    public static async Task<RustPlusTokenCheckResult> CheckTokenStatusAsync(
        string? token = null,
        CancellationToken ct = default)
    {
        bool usingSavedToken = string.IsNullOrWhiteSpace(token);
        token = usingSavedToken ? ReadCurrentToken() : token!.Trim();
        if (string.IsNullOrWhiteSpace(token))
            return new RustPlusTokenCheckResult(RustPlusTokenStatus.Missing, "No Rust+ token is saved on this device.", 0, 0, null, null);

        var claims = ParseJwtClaims(token);
        ulong steamId = claims.SteamId;
        if (steamId == 0 && usingSavedToken)
            steamId = ReadSavedSteamId();

        if (!claims.IsWellFormed)
            return new RustPlusTokenCheckResult(
                RustPlusTokenStatus.Corrupt,
                claims.Error ?? "The saved Rust+ token is malformed.",
                steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);

        if (claims.ExpiresAtUtc <= DateTime.UtcNow)
            return new RustPlusTokenCheckResult(
                RustPlusTokenStatus.Expired,
                "The Rust+ token has expired. Sign in again to renew it.",
                steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, HistoryEndpoint);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.TryAddWithoutValidation("User-Agent", NativeUserAgent);
            request.Content = new StringContent(
                JsonSerializer.Serialize(new { AuthToken = token }),
                Encoding.UTF8,
                "application/json");

            using var response = await s_httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                ct).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                return new RustPlusTokenCheckResult(
                    RustPlusTokenStatus.Valid,
                    "Facepunch accepted the token.",
                    steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                return new RustPlusTokenCheckResult(
                    RustPlusTokenStatus.LoggedOutOrInvalid,
                    $"Facepunch rejected the token (HTTP {(int)response.StatusCode}). Sign in again.",
                    steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);
            }

            return new RustPlusTokenCheckResult(
                RustPlusTokenStatus.NetworkError,
                $"Facepunch token check could not be completed (HTTP {(int)response.StatusCode}).",
                steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return new RustPlusTokenCheckResult(
                RustPlusTokenStatus.NetworkError,
                "Could not reach Facepunch to verify the token. Check the internet connection and retry.",
                steamId, claims.Version, claims.IssuedAtUtc, claims.ExpiresAtUtc);
        }
    }

    /// <summary>
    /// Requests local logout. The desktop stops the listener and clears its local config after this
    /// call. The public RustPlusApi package does not expose a documented remote device-unregister
    /// operation, so this intentionally does not claim to revoke the push registration on Facepunch.
    /// </summary>
    public static Task<(bool Success, string Message)> LogoutCurrentDeviceAsync(
        string? deviceId = null,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult((true,
            "Local credentials will be cleared by the desktop after it stops the listener. The Facepunch push registration is not remotely revoked."));
    }

    /// <summary>Global invalidation is not available through the documented public API.</summary>
    public static Task<(bool Success, string Message)> LogoutAllDevicesAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult((false,
            "The documented Rust+ API exposes no global token-invalidation operation. No sessions were revoked."));
    }

    private static ulong ReadSavedSteamId()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return 0;
            using var doc = JsonDocument.Parse(File.ReadAllText(ConfigPath));
            var value = ReadString(doc.RootElement, "steam_id");
            return ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static byte[] DecodeBase64Url(string input)
    {
        var base64 = input.Replace('-', '+').Replace('_', '/');
        var remainder = base64.Length % 4;
        if (remainder == 1) throw new FormatException("Invalid base64url length.");
        if (remainder != 0) base64 = base64.PadRight(base64.Length + (4 - remainder), '=');
        return Convert.FromBase64String(base64);
    }

    private static bool TryReadUnixDate(JsonElement root, string name, out DateTime? value)
    {
        value = null;
        if (!root.TryGetProperty(name, out var element)) return false;

        long timestamp;
        if (element.ValueKind == JsonValueKind.Number)
        {
            if (!element.TryGetInt64(out timestamp)) return false;
        }
        else if (element.ValueKind == JsonValueKind.String &&
                 long.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            timestamp = parsed;
        }
        else
        {
            return false;
        }

        try
        {
            var date = timestamp > 9_999_999_999L
                ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp)
                : DateTimeOffset.FromUnixTimeSeconds(timestamp);
            value = date.UtcDateTime;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static ulong TryReadUnsigned(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (!root.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt64(out var number)) return number;
            if (value.ValueKind == JsonValueKind.String &&
                ulong.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out number)) return number;
        }
        return 0;
    }

    private static int TryReadInt(JsonElement root, params string[] names)
    {
        foreach (var name in names)
        {
            if (!root.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
            if (value.ValueKind == JsonValueKind.String &&
                int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return number;
        }
        return 0;
    }
}

public sealed record RustPlusAuthTokenClaims(
    bool IsWellFormed,
    string? Error,
    ulong SteamId,
    int Version,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc)
{
    public static RustPlusAuthTokenClaims Invalid(string error) =>
        new(false, error, 0, 0, null, null);
}
