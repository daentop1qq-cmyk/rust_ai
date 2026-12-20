using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RustPlusApi.Fcm.Registration;
using RustPlusApi.Fcm.Registration.Steps;

namespace RustPlusDesk.Services;

/// <summary>Acquires FCM credentials and a Rust+ token through the public RustPlusApi registration package.</summary>
public static class NativeFcmRegistrationService
{
    private static readonly JsonSerializerOptions s_jsonOptions = new() { WriteIndented = true };

    public static string DefaultConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "RustPlusDesk", "rustplusjs-config.json");

    /// <summary>Returns true only when the value is a usable Facepunch Rust+ callback.</summary>
    public static bool IsValidRustPlusCallback(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;

        try
        {
            var login = SteamLoginService.ParsePastedAddress(address);
            return login.SteamId > 0 && !string.IsNullOrWhiteSpace(login.Token);
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    public static async Task<bool> TryRegisterAsync(
        string configPath,
        Action<string> log,
        string? browserPath = null,
        string? browserName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentNullException.ThrowIfNull(log);

        try
        {
            var usableBrowserPath = !string.IsNullOrWhiteSpace(browserPath) &&
                                    Path.IsPathRooted(browserPath) &&
                                    File.Exists(browserPath)
                ? browserPath
                : null;

            if (!string.IsNullOrWhiteSpace(browserPath) && usableBrowserPath is null)
                log("[auth] The selected browser was not found; RustPlusApi will search for Edge, Chrome, Brave, or Chromium.");

            var registration = new FcmRegistration
            {
                SteamLoginOptions = new SteamLoginOptions { BrowserPath = usableBrowserPath }
            };

            log("[auth] Registering this device for Rust+ notifications…");
            var credentials = await registration.AcquireCredentialsAsync(cancellationToken).ConfigureAwait(false);

            var browserLabel = usableBrowserPath is not null && !string.IsNullOrWhiteSpace(browserName)
                ? browserName
                : "a supported browser";
            string? loginUrl = null;
            SteamLoginResult login;
            bool registerDeviceWithCompanion = false;
            try
            {
                login = await registration.RegisterWithRustPlusAsync(
                        credentials,
                        url =>
                        {
                            loginUrl = url;
                            log($"[auth] Complete Steam sign-in in {browserLabel} when it opens.");
                        },
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (
                ex.Message.Contains("Facepunch refused the Steam login at its last step", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(loginUrl))
            {
                log("[auth] Facepunch rejected the first redirect. Opening the in-app Steam login window; no DevTools or manual token copying is needed.");
                var fallbackLogin = await RustPlusLoginWebViewWindow.ShowAsync(loginUrl!, log, cancellationToken)
                    .ConfigureAwait(false);
                if (fallbackLogin is null)
                {
                    log("[auth] Rust+ sign-in was canceled by the user.");
                    return false;
                }
                login = fallbackLogin;
                registerDeviceWithCompanion = true;
            }

            if (login.SteamId == 0 || string.IsNullOrWhiteSpace(login.Token))
                throw new InvalidDataException("Steam sign-in did not return a usable Rust+ identity.");

            var claims = RustCompanionAuthService.ParseJwtClaims(login.Token);
            if (!claims.IsWellFormed || claims.ExpiresAtUtc is null)
                throw new InvalidDataException(
                    "Facepunch returned a token with unreadable expiry metadata (" +
                    (claims.Error ?? "expiry claim missing") + ").");

            if (claims.ExpiresAtUtc <= DateTime.UtcNow)
                throw new InvalidDataException("Facepunch returned an expired token. Sign in again.");

            // Read token metadata before registering the push device. This does not verify its signature;
            // Facepunch validates the token when the device is registered.
            // This avoids a successful remote registration followed by a local parser failure.
            if (registerDeviceWithCompanion)
            {
                var expoPushToken = credentials.ExpoPushToken;
                if (string.IsNullOrWhiteSpace(expoPushToken))
                    throw new InvalidDataException("The registration package returned no Expo push token.");
                await new RustCompanionClient().RegisterAsync(
                        login.Token,
                        expoPushToken,
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }

            WriteConfig(configPath, credentials, login.SteamId, login.Token, claims);
            log("[auth] Rust+ sign-in and FCM registration completed; credentials were saved locally.");
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Registration libraries may include callback addresses in exception messages. Do not
            // write those addresses (or tokens) into the app log.
            var safeMessage = Regex.Replace(ex.Message, @"(?:https?|rust-plus)://\S+", "[address]");
            if (safeMessage.Length > 240) safeMessage = safeMessage[..240];
            log($"[auth] Registration failed ({ex.GetType().Name}): {safeMessage}");
            return false;
        }
    }

    /// <summary>Writes issue/expiry metadata while preserving the other local config settings.</summary>
    public static void StampConfigMetadata(
        string configPath,
        DateTime issuedAt,
        DateTime expiresAt,
        string? steamId,
        Action<string>? log = null)
    {
        try
        {
            var root = ReadConfigObject(configPath);
            var claims = RustCompanionAuthService.ParseJwtClaims(ReadString(root, "rustplus_auth_token"));
            if (claims.IsWellFormed)
            {
                if (claims.IssuedAtUtc.HasValue) issuedAt = claims.IssuedAtUtc.Value;
                if (claims.ExpiresAtUtc.HasValue) expiresAt = claims.ExpiresAtUtc.Value;
                if (claims.SteamId > 0) steamId = claims.SteamId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            root["issue_date"] = AsUtc(issuedAt).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            root["expiry_date"] = AsUtc(expiresAt).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(steamId)) root["steam_id"] = steamId;
            WriteAtomically(configPath, root);
        }
        catch (Exception ex)
        {
            log?.Invoke("[auth] Could not update local FCM metadata (" + ex.GetType().Name + ").");
        }
    }

    private static void WriteConfig(
        string configPath,
        RustPlusApi.Fcm.Data.Credentials credentials,
        ulong steamId,
        string token,
        RustPlusAuthTokenClaims claims)
    {
        var root = ReadConfigObject(configPath);
        var fcmCredentials = JsonNode.Parse(CredentialsStore.Serialize(credentials)) as JsonObject
            ?? throw new InvalidDataException("The registration package returned invalid FCM credentials.");

        root["fcm_credentials"] = fcmCredentials;
        root["expo_push_token"] = credentials.ExpoPushToken;
        root["rustplus_auth_token"] = token;
        root["steam_id"] = steamId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        root["issue_date"] = (claims.IssuedAtUtc ?? DateTime.UtcNow).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        root["expiry_date"] = claims.ExpiresAtUtc!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        WriteAtomically(configPath, root);
    }

    private static JsonObject ReadConfigObject(string path)
    {
        if (!File.Exists(path)) return new JsonObject();
        var node = JsonNode.Parse(File.ReadAllText(path));
        return node as JsonObject
            ?? throw new InvalidDataException("The existing Rust+ config is not a JSON object; it was left unchanged.");
    }

    private static string? ReadString(JsonObject obj, string propertyName)
    {
        try { return obj[propertyName]?.GetValue<string>(); }
        catch (InvalidOperationException) { return null; }
    }

    private static void WriteAtomically(string path, JsonObject root)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The config path has no parent directory.");
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(directory, ".rustplus-auth-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(tempPath, root.ToJsonString(s_jsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
    }

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
