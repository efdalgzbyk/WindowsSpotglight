using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace WinSpotlight.Services;

/// <summary>
/// Registers the per-user winspotlight:// URI protocol and .wstheme file association (no Admin rights required),
/// and relays incoming theme installation requests to the already-running instance via a lightweight Named Pipe.
/// </summary>
public sealed class ProtocolHandlerService : IDisposable
{
    public const string PipeName = "WinSpotlight_ThemeIpc_v1";

    private CancellationTokenSource? _cts;
    private bool _disposed;

    public event EventHandler<string>? IncomingPayloadReceived;

    /// <summary>
    /// Registers HKCU\Software\Classes\winspotlight and .wstheme for the current executable path.
    /// </summary>
    public static void EnsureProtocolRegistered()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return;
            }

            // Do not register dotnet.exe during `dotnet run` development unless running the compiled WinSpotlight.exe
            if (Path.GetFileName(exePath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // 1. winspotlight:// custom URI scheme
            using (RegistryKey protoKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\winspotlight"))
            {
                protoKey.SetValue(string.Empty, "URL:WinSpotlight Theme Protocol");
                protoKey.SetValue("URL Protocol", string.Empty);

                using RegistryKey iconKey = protoKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue(string.Empty, $"\"{exePath}\",0");

                using RegistryKey cmdKey = protoKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue(string.Empty, $"\"{exePath}\" \"%1\"");
            }

            // 2. .wstheme double-click file association
            using (RegistryKey extKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.wstheme"))
            {
                extKey.SetValue(string.Empty, "WinSpotlight.ThemeFile");
            }

            using (RegistryKey progIdKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\WinSpotlight.ThemeFile"))
            {
                progIdKey.SetValue(string.Empty, "WinSpotlight Theme File");

                using RegistryKey iconKey = progIdKey.CreateSubKey("DefaultIcon");
                iconKey.SetValue(string.Empty, $"\"{exePath}\",0");

                using RegistryKey cmdKey = progIdKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue(string.Empty, $"\"{exePath}\" \"%1\"");
            }
        }
        catch
        {
            // Registry write may be blocked by restricted sandbox/enterprise policy
        }
    }

    /// <summary>
    /// Sends a protocol URI or .wstheme file path from a secondary launch to the running primary instance.
    /// </summary>
    public static bool TryForwardToRunningInstance(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(timeout: 1500);
            using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: false);
            writer.Write(payload);
            writer.Flush();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartListening()
    {
        if (_cts is not null)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        maxNumberOfServerInstances: 1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    string payload = await reader.ReadToEndAsync(token).ConfigureAwait(false);

                    if (!string.IsNullOrWhiteSpace(payload))
                    {
                        IncomingPayloadReceived?.Invoke(this, payload.Trim());
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }
        }, token);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }
        catch
        {
            // Ignore cleanup errors
        }
    }
}
