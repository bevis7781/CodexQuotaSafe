using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace CodexQuotaSafe.Core;

public sealed class ProcessCodexRpcTransportFactory : ICodexRpcTransportFactory
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
    private static readonly string[] AllowedEnvironmentVariables =
    [
        "PATH",
        "PATHEXT",
        "HOME",
        "USERPROFILE",
        "LOCALAPPDATA",
        "APPDATA",
        "TEMP",
        "TMP",
        "SYSTEMROOT",
        "WINDIR",
        "COMSPEC",
        "CODEX_HOME",
        "HTTP_PROXY",
        "HTTPS_PROXY",
        "NO_PROXY"
    ];

    public ICodexRpcTransport Start(
        string executablePath,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment.Clear();
        foreach (var name in AllowedEnvironmentVariables)
        {
            var pair = environment.FirstOrDefault(candidate =>
                string.Equals(candidate.Key, name, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(pair.Key))
            {
                startInfo.Environment[name] = pair.Value;
            }
        }

        try
        {
            var process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("无法启动官方 Codex app-server。");
            return new ProcessCodexRpcTransport(process);
        }
        catch (Win32Exception error)
        {
            throw new InvalidOperationException(
                $"无法启动经过校验的官方 Codex CLI（Windows 错误 {error.NativeErrorCode}）：{error.Message}",
                error);
        }
    }
}

internal sealed class ProcessCodexRpcTransport : ICodexRpcTransport
{
    private readonly Process _process;
    private readonly Task _stderrDrain;

    public ProcessCodexRpcTransport(Process process)
    {
        _process = process;
        _stderrDrain = Task.Run(async () =>
        {
            try
            {
                while (await _process.StandardError.ReadLineAsync().ConfigureAwait(false) is not null)
                {
                    // Deliberately discard stderr: it may contain local paths.
                }
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    public async Task WriteLineAsync(string line, CancellationToken cancellationToken)
    {
        await _process.StandardInput.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        await _process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<string?> ReadLineAsync(CancellationToken cancellationToken) =>
        _process.StandardOutput.ReadLineAsync(cancellationToken).AsTask();

    public void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        Kill();
        try
        {
            await _stderrDrain.ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
        }

        _process.Dispose();
    }
}
