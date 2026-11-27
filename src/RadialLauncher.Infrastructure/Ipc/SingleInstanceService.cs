using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Ipc;

public sealed class SingleInstanceService : ISingleInstanceService
{
    private const string DefaultPipeName = "RL.IPC.v1";

    private readonly IPlatformService _platform;
    private readonly ILogger<SingleInstanceService> _logger;
    private readonly string _pipeName;
    private readonly string _unixSocketPath;
    private readonly CancellationTokenSource _shutdownCts = new();

    private Task? _listenTask;
    private Socket? _unixListener;
    private Mutex? _primaryMutex;

    public SingleInstanceService(
        IPlatformService platform,
        ILogger<SingleInstanceService> logger,
        string? pipeNameOverride = null,
        string? unixSocketPathOverride = null)
    {
        _platform = platform;
        _logger = logger;
        _pipeName = pipeNameOverride ?? DefaultPipeName;
        _unixSocketPath = unixSocketPathOverride ?? Path.Combine(platform.GetRuntimeDirectory(), "ipc.sock");
    }

    public static string SerializeCommand(AppCommand command) => command.ToString().ToUpperInvariant();

    public static string SerializeLaunchNode(Guid nodeId) => $"LAUNCH:{nodeId:D}";

    public static bool TryParseCommand(string? raw, out AppCommand command)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            command = AppCommand.Show;
            return false;
        }

        return Enum.TryParse(raw.Trim(), ignoreCase: true, out command);
    }

    public static bool TryParseLaunchNode(string? raw, out Guid nodeId)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            nodeId = Guid.Empty;
            return false;
        }

        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("LAUNCH:", StringComparison.OrdinalIgnoreCase))
        {
            nodeId = Guid.Empty;
            return false;
        }

        return Guid.TryParse(trimmed["LAUNCH:".Length..].Trim(), out nodeId);
    }

    public async Task<bool> TryAcquirePrimaryAsync(
        Func<AppCommand, Task> onCommandReceived,
        CancellationToken cancellationToken = default,
        Func<Guid, Task>? onLaunchNodeReceived = null)
    {
        if (_platform.IsLinux)
        {
            return await TryAcquireUnixSocketPrimaryAsync(onCommandReceived, onLaunchNodeReceived, cancellationToken).ConfigureAwait(false);
        }

        return TryAcquirePipePrimary(onCommandReceived, onLaunchNodeReceived);
    }

    public Task<bool> SendCommandToPrimaryAsync(AppCommand command, CancellationToken cancellationToken = default)
        => SendPayloadToPrimaryAsync(SerializeCommand(command), cancellationToken);

    public Task<bool> SendLaunchNodeToPrimaryAsync(Guid nodeId, CancellationToken cancellationToken = default)
        => SendPayloadToPrimaryAsync(SerializeLaunchNode(nodeId), cancellationToken);

    private Task<bool> SendPayloadToPrimaryAsync(string payload, CancellationToken cancellationToken)
    {
        if (_platform.IsLinux)
        {
            return SendViaUnixSocketAsync(payload, cancellationToken);
        }

        return SendViaNamedPipeAsync(payload, cancellationToken);
    }

    private bool TryAcquirePipePrimary(Func<AppCommand, Task> onCommandReceived, Func<Guid, Task>? onLaunchNodeReceived)
    {
        var mutexName = $"Local\\{_pipeName}";
        var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return false;
        }

        _primaryMutex = mutex;
        var initialServer = new NamedPipeServerStream(
            _pipeName,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous);

        _listenTask = Task.Run(() => ListenNamedPipeLoopAsync(initialServer, onCommandReceived, onLaunchNodeReceived, _shutdownCts.Token));
        return true;
    }

    private async Task ListenNamedPipeLoopAsync(
        NamedPipeServerStream? initialServer,
        Func<AppCommand, Task> onCommandReceived,
        Func<Guid, Task>? onLaunchNodeReceived,
        CancellationToken ct)
    {
        var nextServer = initialServer;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = nextServer ?? new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                nextServer = null;

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);

                await HandleIncomingLineAsync(line, onCommandReceived, onLaunchNodeReceived).ConfigureAwait(false);

                await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                await writer.WriteLineAsync("ACK").ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error in named pipe IPC listener.");
            }
        }
    }

    private async Task<bool> SendViaNamedPipeAsync(string payload, CancellationToken cancellationToken)
    {
        try
        {
            await using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(2000, cancellationToken).ConfigureAwait(false);

            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            await writer.WriteLineAsync(payload).ConfigureAwait(false);

            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            _ = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send IPC payload {Payload} over named pipe.", payload);
            return false;
        }
    }

    private async Task<bool> TryAcquireUnixSocketPrimaryAsync(
        Func<AppCommand, Task> onCommandReceived,
        Func<Guid, Task>? onLaunchNodeReceived,
        CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(_unixSocketPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        if (Path.Exists(_unixSocketPath))
        {
            // Probe if an active primary is listening on this socket.
            if (await CanConnectUnixSocketAsync(cancellationToken).ConfigureAwait(false))
                return false;

            try
            {
                File.Delete(_unixSocketPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not delete stale Unix socket {SocketPath}.", _unixSocketPath);
                return false;
            }
        }

        try
        {
            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(_unixSocketPath));
            listener.Listen(8);
            _unixListener = listener;
            _listenTask = Task.Run(() => ListenUnixSocketLoopAsync(listener, onCommandReceived, onLaunchNodeReceived, _shutdownCts.Token));
            return true;
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "Failed to bind Unix domain socket at {SocketPath}.", _unixSocketPath);
            return false;
        }
    }

    private async Task<bool> CanConnectUnixSocketAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var probe = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(500);
            await probe.ConnectAsync(new UnixDomainSocketEndPoint(_unixSocketPath), timeoutCts.Token).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task ListenUnixSocketLoopAsync(
        Socket listener,
        Func<AppCommand, Task> onCommandReceived,
        Func<Guid, Task>? onLaunchNodeReceived,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var client = await listener.AcceptAsync(ct).ConfigureAwait(false);
                await using var stream = new NetworkStream(client, ownsSocket: false);
                using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);

                await HandleIncomingLineAsync(line, onCommandReceived, onLaunchNodeReceived).ConfigureAwait(false);

                await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                await writer.WriteLineAsync("ACK").ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error in Unix socket IPC listener.");
            }
        }
    }

    private async Task<bool> SendViaUnixSocketAsync(string payload, CancellationToken cancellationToken)
    {
        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(2000);
            await client.ConnectAsync(new UnixDomainSocketEndPoint(_unixSocketPath), timeoutCts.Token).ConfigureAwait(false);

            await using var stream = new NetworkStream(client, ownsSocket: false);
            await using var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            await writer.WriteLineAsync(payload).ConfigureAwait(false);

            using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
            _ = await reader.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send IPC payload {Payload} over Unix socket.", payload);
            return false;
        }
    }

    private async Task HandleIncomingLineAsync(
        string? line,
        Func<AppCommand, Task> onCommandReceived,
        Func<Guid, Task>? onLaunchNodeReceived)
    {
        if (TryParseLaunchNode(line, out var nodeId))
        {
            if (onLaunchNodeReceived is not null)
            {
                try
                {
                    await onLaunchNodeReceived(nodeId).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error handling IPC launch node {NodeId}.", nodeId);
                }
            }
            return;
        }

        if (TryParseCommand(line, out var cmd))
        {
            await DispatchSafeAsync(onCommandReceived, cmd).ConfigureAwait(false);
        }
    }

    private async Task DispatchSafeAsync(Func<AppCommand, Task> handler, AppCommand cmd)
    {
        try
        {
            await handler(cmd).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling IPC command {Command}.", cmd);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdownCts.Cancel();

        if (_unixListener is not null)
        {
            try
            {
                _unixListener.Dispose();
                if (Path.Exists(_unixSocketPath))
                    File.Delete(_unixSocketPath);
            }
            catch
            {
                // Ignore cleanup failure.
            }
        }

        if (_listenTask is not null)
        {
            try
            {
                await _listenTask.ConfigureAwait(false);
            }
            catch
            {
                // Ignore shutdown cancellation.
            }
        }

        _primaryMutex?.Dispose();
        _shutdownCts.Dispose();
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
