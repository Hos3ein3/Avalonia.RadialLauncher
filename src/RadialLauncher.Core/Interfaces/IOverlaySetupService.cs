using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Interfaces;

public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
    bool CommandExists(string commandName);
}

public interface IFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    void CreateDirectory(string path);
    string ReadAllText(string path);
    void WriteAllText(string path, string content);
    void CopyFile(string sourcePath, string destinationPath, bool overwrite = true);
    void DeleteFile(string path);
    string? GetEnvironmentVariable(string name);
    string GetUserHomeDirectory();
}

public interface IRegistryAccessor
{
    string? GetHkcuValue(string subKey, string valueName);
    void SetHkcuValue(string subKey, string valueName, string value);
    void DeleteHkcuValue(string subKey, string valueName);
    bool IsCurrentProcessElevated();
    bool IsForegroundAppElevated();
}

public interface IOverlaySelfTestHost
{
    Task<OverlayHostWindowSnapshot> RunFullscreenWindowProbeAsync(CancellationToken cancellationToken = default);
}

public interface IOverlaySetupService
{
    Task<OverlayStatusResult> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<OverlayConsentPreview> GetApplyConsentPreviewAsync(CancellationToken cancellationToken = default);
    Task<OverlayOperationResult> ApplyAsync(CancellationToken cancellationToken = default);
    Task<OverlayOperationResult> RemoveAsync(CancellationToken cancellationToken = default);
    Task<OverlaySelfTestReport> SelfTestAsync(IOverlaySelfTestHost? testHost = null, CancellationToken cancellationToken = default);
    Task<string> ReadScriptAsync(CancellationToken cancellationToken = default);
    Task<string> ReadLogAsync(CancellationToken cancellationToken = default);
    Task<bool> ShouldRunStartupSelfTestAsync(CancellationToken cancellationToken = default);
    Task<GameCompatCheckResult?> CheckGameExeAsync(string exePath, CancellationToken cancellationToken = default);
    Task<OverlayOperationResult> RemoveGameCompatFlagsAsync(string exePath, CancellationToken cancellationToken = default);
}
