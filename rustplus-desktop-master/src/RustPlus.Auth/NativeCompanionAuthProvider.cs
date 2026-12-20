using System;
using System.Threading;
using System.Threading.Tasks;

namespace RustPlusDesk.Services;

/// <summary>Public-API implementation of the Rust+ Companion authentication provider.</summary>
public sealed class NativeCompanionAuthProvider : IRustCompanionAuthProvider
{
    public bool IsAvailable => true;

    public Task<bool> RunRegistrationFlowAsync(Action<string> log, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(log);
        var path = NativeFcmRegistrationService.DefaultConfigPath;
        return NativeFcmRegistrationService.TryRegisterAsync(path, log, cancellationToken: ct);
    }

    public Task<RustPlusTokenCheckResult> CheckTokenStatusAsync(string? token = null, CancellationToken ct = default) =>
        RustCompanionAuthService.CheckTokenStatusAsync(token, ct);

    public Task<(bool Success, string Message)> LogoutCurrentDeviceAsync(string? deviceId = null, CancellationToken ct = default) =>
        RustCompanionAuthService.LogoutCurrentDeviceAsync(deviceId, ct);

    public Task<(bool Success, string Message)> LogoutAllDevicesAsync(CancellationToken ct = default) =>
        RustCompanionAuthService.LogoutAllDevicesAsync(ct);
}
