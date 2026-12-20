using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using RustPlusApi.Fcm.Registration;
using RustPlusApi.Fcm.Registration.Steps;

namespace RustPlusDesk.Services;

/// <summary>
/// Non-modal, in-app Steam login fallback. It captures Facepunch's custom URI directly
/// from WebView2, so the user never needs DevTools or to copy an auth token by hand.
/// </summary>
internal sealed class RustPlusLoginWebViewWindow : Window
{
    private static readonly string s_userDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RustPlusDesk", "AuthWebView2");

    private readonly string _loginUrl;
    private readonly Action<string> _log;
    private readonly TaskCompletionSource<SteamLoginResult?> _completion;
    private readonly TextBlock _status;
    private readonly WebView2 _webView;
    private bool _completed;

    private RustPlusLoginWebViewWindow(
        string loginUrl,
        Action<string> log,
        TaskCompletionSource<SteamLoginResult?> completion)
    {
        _loginUrl = loginUrl;
        _log = log;
        _completion = completion;

        Title = "Вход в Rust+ через Steam";
        Background = System.Windows.Media.Brushes.White;
        Foreground = System.Windows.Media.Brushes.Black;
        Width = 1040;
        Height = 780;
        MinWidth = 760;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = true;

        var root = new DockPanel { Background = System.Windows.Media.Brushes.White };
        var header = new DockPanel
        {
            Margin = new Thickness(12),
            Background = System.Windows.Media.Brushes.White
        };
        var cancelButton = new Button
        {
            Content = "Отмена",
            Padding = new Thickness(14, 6, 14, 6),
            Margin = new Thickness(12, 0, 0, 0),
            Foreground = System.Windows.Media.Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        cancelButton.Click += (_, _) => CancelLogin();
        DockPanel.SetDock(cancelButton, Dock.Right);

        _status = new TextBlock
        {
            Text = "Войди через Steam в этом окне. После возврата Facepunch приложение сохранит вход автоматически.",
            Foreground = System.Windows.Media.Brushes.Black,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        header.Children.Add(cancelButton);
        header.Children.Add(_status);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        _webView = new WebView2();
        root.Children.Add(_webView);
        Content = root;

        Loaded += async (_, _) => await InitializeBrowserAsync();
        Closed += (_, _) =>
        {
            if (!_completed) _completion.TrySetResult(null);
        };
    }

    public static Task<SteamLoginResult?> ShowAsync(
        string loginUrl,
        Action<string> log,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(loginUrl);
        ArgumentNullException.ThrowIfNull(log);

        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<SteamLoginResult?>(cancellationToken);

        var app = Application.Current;
        if (app is null)
            return Task.FromException<SteamLoginResult?>(
                new InvalidOperationException("The Rust+ login window is unavailable."));

        var completion = new TaskCompletionSource<SteamLoginResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        RustPlusLoginWebViewWindow? window = null;
        app.Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    completion.TrySetCanceled(cancellationToken);
                    return;
                }

                window = new RustPlusLoginWebViewWindow(loginUrl, log, completion);
                if (app.MainWindow is { IsVisible: true } owner && !ReferenceEquals(owner, window))
                    window.Owner = owner;
                window.Show(); // Deliberately modeless: the browser must not lock the desktop UI.
                window.Activate();
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        }));

        var cancellation = cancellationToken.Register(() =>
            app.Dispatcher.BeginInvoke(new Action(() => window?.CancelLogin(cancellationToken))));
        return DisposeRegistrationWhenDoneAsync(completion.Task, cancellation);
    }

    private static async Task<SteamLoginResult?> DisposeRegistrationWhenDoneAsync(
        Task<SteamLoginResult?> task,
        CancellationTokenRegistration cancellation)
    {
        try { return await task.ConfigureAwait(false); }
        finally { cancellation.Dispose(); }
    }

    private async Task InitializeBrowserAsync()
    {
        try
        {
            Directory.CreateDirectory(s_userDataFolder);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: s_userDataFolder);
            await _webView.EnsureCoreWebView2Async(environment);

            var core = _webView.CoreWebView2;
            await ConfigureLinuxUserAgentAsync(core);
            core.Settings.IsWebMessageEnabled = true;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(s_reactNativeBridgeScript);
            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationStarting += OnNavigationStarting;
            core.LaunchingExternalUriScheme += OnLaunchingExternalUriScheme;
            core.WebResourceResponseReceived += OnWebResourceResponseReceived;
            core.NavigationCompleted += OnNavigationCompleted;
            if (!Uri.TryCreate(_loginUrl, UriKind.Absolute, out var loginUri) ||
                !loginUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !IsFacepunchHost(loginUri.Host))
            {
                throw new InvalidOperationException("The registration package returned an unexpected login URL.");
            }

            var returnUrlState = HasQueryKey(loginUri, "returnUrl") ? "returnUrl present" : "returnUrl missing";
            _log($"[auth] Starting Facepunch login at {loginUri.Host}{loginUri.AbsolutePath} ({returnUrlState}).");
            core.Navigate(_loginUrl);
            _log("[auth] Opened the in-app Steam login window; callback capture is automatic.");
        }
        catch (Exception ex)
        {
            _status.Text = "Не удалось открыть окно входа. Закрой его кнопкой «Отмена» и повтори попытку.";
            _log("[auth] In-app login browser failed to initialize (" + ex.GetType().Name + ").");
        }
    }

    private async Task ConfigureLinuxUserAgentAsync(CoreWebView2 core)
    {
        var userAgent = core.Settings.UserAgent;
        var start = userAgent.IndexOf('(');
        var end = start >= 0 ? userAgent.IndexOf(')', start + 1) : -1;
        if (start >= 0 && end > start)
            userAgent = userAgent[..start] + "(X11; Linux x86_64)" + userAgent[(end + 1)..];
        userAgent = userAgent.Replace("Windows", "Linux", StringComparison.OrdinalIgnoreCase);

        core.Settings.UserAgent = userAgent;

        var versionMatch = System.Text.RegularExpressions.Regex.Match(userAgent, @"(?:Edg|Chrome)/(?<version>\d+(?:\.\d+){1,3})");
        var fullVersion = versionMatch.Success ? versionMatch.Groups["version"].Value : "120.0.0.0";
        var majorVersion = fullVersion.Split('.')[0];
        var metadata = new
        {
            userAgent,
            acceptLanguage = "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7",
            platform = "Linux x86_64",
            userAgentMetadata = new
            {
                brands = new[]
                {
                    new { brand = "Not_A Brand", version = "99" },
                    new { brand = "Chromium", version = majorVersion },
                    new { brand = "Microsoft Edge", version = majorVersion }
                },
                fullVersionList = new[]
                {
                    new { brand = "Not_A Brand", version = "99.0.0.0" },
                    new { brand = "Chromium", version = fullVersion },
                    new { brand = "Microsoft Edge", version = fullVersion }
                },
                fullVersion,
                platform = "Linux",
                platformVersion = "6.6.0",
                architecture = "x86",
                model = "",
                mobile = false,
                bitness = "64",
                wow64 = false
            }
        };

        // Keep the platform hint consistent with the rewritten UA. Facepunch's login
        // has historically rejected requests that identify the browser as Windows.
        try
        {
            await core.CallDevToolsProtocolMethodAsync("Network.setUserAgentOverride", JsonSerializer.Serialize(metadata));
        }
        catch (Exception ex)
        {
            // The standard WebView2 UserAgent override above remains active if a particular
            // runtime rejects the optional Client Hints metadata.
            _log("[auth] Browser platform hints could not be fully overridden (" + ex.GetType().Name + "); continuing with the in-app login.");
        }
    }

    private const string s_reactNativeBridgeScript = """
        (() => {
            const host = location.hostname.toLowerCase();
            if (host !== 'facepunch.com' && !host.endsWith('.facepunch.com')) return;
            const bridge = {
                postMessage: data => window.chrome.webview.postMessage(
                    typeof data === 'string' ? data : JSON.stringify(data))
            };
            try {
                Object.defineProperty(window, 'ReactNativeWebView', {
                    configurable: true,
                    value: bridge
                });
            } catch (_) {
                window.ReactNativeWebView = bridge;
            }
        })();
        """;

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_completed || !IsTrustedFacepunchSource(e.Source)) return;

        var message = e.WebMessageAsJson;
        if (message.Length > 128 * 1024 || !TryParseAuthMessage(message, out var login))
        {
            _log("[auth] Ignored an invalid Facepunch WebView message; message contents were not logged.");
            return;
        }

        var claims = RustCompanionAuthService.ParseJwtClaims(login!.Token);
        if (!claims.IsWellFormed || claims.ExpiresAtUtc is null)
        {
            // A bridge message can be an error or a wrapped value rather than a usable token.
            // Do not close the window or send an unverified value to device registration.
            _log("[auth] Ignored a WebView sign-in payload with unreadable token expiry: " +
                 DescribeTokenShape(login.Token) + ". Token contents were not logged.");
            _status.Text = "Facepunch вернул неподходящий ответ входа. Окно оставлено открытым; попробуй войти снова или отмени вход.";
            return;
        }

        _log("[auth] Captured the Rust+ sign-in payload from Facepunch's WebView bridge.");
        CompleteLogin(login);
    }

    // Only fixed labels and aggregate properties are logged; neither token nor arbitrary JSON
    // keys are safe to print (a server response could put credentials in a key or error text).
    private static string DescribeTokenShape(string token)
    {
        var trimmed = token.TrimStart();
        return $"length={token.Length}, dots={token.Count(c => c == '.')}, " +
               $"startsWithBrace={trimmed.StartsWith("{", StringComparison.Ordinal)}, " +
               $"startsWithBracket={trimmed.StartsWith("[", StringComparison.Ordinal)}, " +
               DescribeTokenSegments(token);
    }

    // Do not log decoded content, property names supplied by the server, or claim values.
    private static string DescribeTokenSegments(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return "twoPartSegments=not-applicable";
        return "segment1=" + DescribeTokenSegment(parts[0]) +
               ", segment2=" + DescribeTokenSegment(parts[1]);
    }

    private static string DescribeTokenSegment(string segment)
    {
        try
        {
            var encoded = segment.Replace('-', '+').Replace('_', '/');
            if (encoded.Length % 4 == 1) return "not-base64";
            encoded = encoded.PadRight(encoded.Length + (4 - encoded.Length % 4) % 4, '=');
            var bytes = Convert.FromBase64String(encoded);
            try
            {
                using var document = JsonDocument.Parse(bytes);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return "json-non-object";
                var exp = TryGetPropertyIgnoreCase(root, "exp", out _);
                var iat = TryGetPropertyIgnoreCase(root, "iat", out _);
                return $"json-object(exp={exp},iat={iat})";
            }
            catch (JsonException) { return "base64-non-json"; }
        }
        catch (FormatException) { return "not-base64"; }
    }

    private static bool IsTrustedFacepunchSource(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
        uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
        (uri.Host.Equals("companion-rust.facepunch.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("auth.facepunch.com", StringComparison.OrdinalIgnoreCase));

    private static bool TryParseAuthMessage(string message, out SteamLoginResult? login)
    {
        login = null;
        try
        {
            using var document = JsonDocument.Parse(message);
            if (!TryReadAuthPayload(document.RootElement, 0, out var steamId, out var token)) return false;
            if (!ulong.TryParse(steamId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedSteamId) ||
                parsedSteamId == 0 || string.IsNullOrWhiteSpace(token) || token.Length > 16 * 1024)
            {
                return false;
            }

            login = new SteamLoginResult(parsedSteamId, token);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool TryReadAuthPayload(JsonElement element, int depth, out string steamId, out string token)
    {
        steamId = string.Empty;
        token = string.Empty;
        if (depth > 2) return false;

        if (element.ValueKind == JsonValueKind.String)
        {
            var nestedJson = element.GetString();
            if (string.IsNullOrWhiteSpace(nestedJson) || nestedJson.Length > 128 * 1024) return false;
            try
            {
                using var nested = JsonDocument.Parse(nestedJson);
                return TryReadAuthPayload(nested.RootElement, depth + 1, out steamId, out token);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        if (element.ValueKind != JsonValueKind.Object) return false;

        if (TryGetPropertyIgnoreCase(element, "SteamId", out var idElement) ||
            TryGetPropertyIgnoreCase(element, "steam_id", out idElement))
        {
            steamId = idElement.ValueKind == JsonValueKind.String
                ? idElement.GetString() ?? string.Empty
                : idElement.ValueKind == JsonValueKind.Number ? idElement.ToString() : string.Empty;
        }

        if (TryGetPropertyIgnoreCase(element, "Token", out var tokenElement) ||
            TryGetPropertyIgnoreCase(element, "AuthToken", out tokenElement))
        {
            token = tokenElement.ValueKind == JsonValueKind.String
                ? tokenElement.GetString() ?? string.Empty
                : string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(steamId) && !string.IsNullOrWhiteSpace(token)) return true;
        return TryGetPropertyIgnoreCase(element, "data", out var data) &&
               TryReadAuthPayload(data, depth + 1, out steamId, out token);
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsRustPlusCallback(e.Uri))
        {
            // Cancel before WebView2 can ask Windows to open the custom URI externally.
            e.Cancel = true;
            if (TryCaptureCallback(e.Uri, out var login))
                CompleteLogin(login!);
            else
                _status.Text = "Facepunch вернул некорректный ответ Rust+. Повтори вход или отмени его.";
            return;
        }

        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
            (uri.Host.EndsWith("facepunch.com", StringComparison.OrdinalIgnoreCase) ||
             uri.Host.Equals("steamcommunity.com", StringComparison.OrdinalIgnoreCase)))
        {
            _status.Text = "Вход через Steam открыт. После возврата Facepunch в Rust+ окно закроется автоматически.";
        }
    }

    private void OnLaunchingExternalUriScheme(object? sender, CoreWebView2LaunchingExternalUriSchemeEventArgs e)
    {
        // Only intercept the Rust+ callback; leave unrelated external schemes to WebView2.
        if (!IsRustPlusCallback(e.Uri)) return;

        e.Cancel = true;
        if (TryCaptureCallback(e.Uri, out var login))
            CompleteLogin(login!);
        else
            _status.Text = "Facepunch вернул некорректный ответ Rust+. Повтори вход или отмени его.";
    }

    private void OnWebResourceResponseReceived(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        if (_completed ||
            !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var requestUri) ||
            !IsFacepunchHost(requestUri.Host))
        {
            return;
        }

        var isAppEndpoint = requestUri.AbsolutePath.Equals("/app", StringComparison.OrdinalIgnoreCase);
        var isFailureEndpoint = IsLoginFailedPath(requestUri.AbsolutePath);
        if (!isAppEndpoint && !isFailureEndpoint) return;

        var hasLocation = e.Response.Headers.Contains("Location");
        var location = hasLocation ? e.Response.Headers.GetHeader("Location") : string.Empty;
        var locationKind = IsRustPlusCallback(location)
            ? "rust-plus callback"
            : hasLocation ? DescribeNonRustPlusRedirect(location, requestUri) : "no redirect";
        var returnUrlState = HasQueryKey(requestUri, "returnUrl") ? "returnUrl present" : "returnUrl missing";
        // Never log the Location value or query string: either can contain credentials.
        _log($"[auth] Facepunch endpoint {requestUri.Host}{requestUri.AbsolutePath}: HTTP {e.Response.StatusCode}, {locationKind}, {returnUrlState}.");

        if (isFailureEndpoint)
        {
            _status.Text = GetLoginFailureMessage(requestUri.AbsoluteUri)
                ?? "Facepunch отказал в завершении Rust+ входа. Steam-вход прошёл, но callback не получен.";
            return;
        }

        if (e.Response.StatusCode is >= 300 and < 400 &&
            IsRustPlusCallback(location) && TryCaptureCallback(location, out var login))
        {
            _log("[auth] Captured the Rust+ sign-in response from Facepunch.");
            CompleteLogin(login!);
        }
        else if (e.Response.StatusCode >= 400 || !IsRustPlusCallback(location))
        {
            _status.Text = GetLoginFailureMessage(location, requestUri)
                ?? "Facepunch пока не вернул callback Rust+. Если страница входа уже завершилась, отмени вход и попробуй ещё раз.";
        }
    }

    private static string DescribeNonRustPlusRedirect(string location, Uri sourceUri)
    {
        if (!TryResolveLocation(location, sourceUri, out var target))
            return "non-Rust+ redirect";

        if (IsFacepunchHost(target.Host))
        {
            if (IsLoginFailedPath(target.AbsolutePath))
            {
                var reason = TryReadSafeFailureReason(target);
                return reason is null
                    ? "redirect to Facepunch login-failed page"
                    : "redirect to Facepunch login-failed page (reason: " + reason + ")";
            }

            var knownPath = target.AbsolutePath.Equals("/", StringComparison.OrdinalIgnoreCase) ||
                            target.AbsolutePath.Equals("/companion", StringComparison.OrdinalIgnoreCase)
                ? target.AbsolutePath
                : target.AbsolutePath.Equals("/app", StringComparison.OrdinalIgnoreCase)
                    ? "/app"
                    : "another page";
            var returnUrlState = HasQueryKey(target, "returnUrl") ? " (returnUrl present)" : " (returnUrl missing)";
            return "redirect to Facepunch " + knownPath + returnUrlState;
        }

        return "redirect to another HTTPS page";
    }

    private static string? GetLoginFailureMessage(string location, Uri? sourceUri = null)
    {
        if (!TryResolveLocation(location, sourceUri, out var target) ||
            !IsFacepunchHost(target.Host) || !IsLoginFailedPath(target.AbsolutePath))
        {
            return null;
        }

        var reason = TryReadSafeFailureReason(target);
        return reason is null
            ? "Facepunch отказал в завершении Rust+ входа. Steam-вход прошёл, но callback не получен."
            : "Facepunch отказал в завершении Rust+ входа (" + reason + "). Callback не получен.";
    }

    private static bool TryResolveLocation(string location, Uri? sourceUri, out Uri target)
    {
        if (Uri.TryCreate(location, UriKind.Absolute, out var absolute))
        {
            target = absolute;
            return true;
        }

        if (sourceUri is not null && Uri.TryCreate(sourceUri, location, out var relative))
        {
            target = relative;
            return true;
        }

        target = null!;
        return false;
    }

    private static bool HasQueryKey(Uri uri, string key)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var name = separator < 0 ? part : part[..separator];
            try
            {
                if (Uri.UnescapeDataString(name).Equals(key, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (UriFormatException)
            {
                return false;
            }
        }

        return false;
    }

    private static string? TryReadSafeFailureReason(Uri uri)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator < 0 || !Uri.UnescapeDataString(part[..separator]).Equals("reason", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                var value = Uri.UnescapeDataString(part[(separator + 1)..].Replace('+', ' '));
                if (value.Length is > 0 and <= 64 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
                    return value;
            }
            catch (UriFormatException)
            {
                return null;
            }
        }

        return null;
    }

    private static bool IsFacepunchHost(string host) =>
        host.Equals("facepunch.com", StringComparison.OrdinalIgnoreCase) ||
        host.EndsWith(".facepunch.com", StringComparison.OrdinalIgnoreCase);

    private static bool IsLoginFailedPath(string path) =>
        path.Equals("/login-failed", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/login-failed/", StringComparison.OrdinalIgnoreCase);

    private static bool IsRustPlusCallback(string address) =>
        address.StartsWith("rust-plus://rust-auth-session", StringComparison.OrdinalIgnoreCase);

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess && _webView.Source is { } source &&
            source.Host.Contains("facepunch.com", StringComparison.OrdinalIgnoreCase))
        {
            _status.Text = "Facepunch не завершил вход. Попробуй ещё раз или отмени вход; токен не получен.";
        }
    }

    private static bool TryCaptureCallback(string address, out SteamLoginResult? login)
    {
        login = null;
        if (!address.StartsWith("rust-plus://rust-auth-session", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var parsed = SteamLoginService.ParsePastedAddress(address);
            if (parsed.SteamId == 0 || string.IsNullOrWhiteSpace(parsed.Token)) return false;
            login = parsed;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    private void CompleteLogin(SteamLoginResult login)
    {
        if (_completed) return;
        _completed = true;
        _status.Text = "Вход завершён. Сохраняю Rust+ и FCM данные локально…";
        _completion.TrySetResult(login);
        Close();
    }

    private void CancelLogin() => CancelLogin(CancellationToken.None);

    private void CancelLogin(CancellationToken cancellationToken)
    {
        if (!_completed)
        {
            _completed = true;
            if (cancellationToken.IsCancellationRequested)
                _completion.TrySetCanceled(cancellationToken);
            else
                _completion.TrySetResult(null);
        }
        if (IsVisible) Close();
    }
}
