using System.Collections.Concurrent;
using System.Diagnostics;

namespace ShopEase.Tests.Integration;

internal sealed class TestApplication : IAsyncDisposable
{
    private const string ListeningPrefix = "Now listening on: ";
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(45);
    private readonly ConcurrentQueue<string> _output = new();
    private readonly TaskCompletionSource<Uri> _listening =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Process _process;

    private TestApplication(ProcessStartInfo startInfo)
    {
        _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        _process.OutputDataReceived += (_, args) => ReadOutput(args.Data);
        _process.ErrorDataReceived += (_, args) => ReadOutput(args.Data);
        _process.Exited += (_, _) => _listening.TrySetException(
            new InvalidOperationException($"The process exited with code {_process.ExitCode}."));
    }

    public Uri Address => _listening.Task.GetAwaiter().GetResult();

    public static async Task<TestApplication> StartAsync<TProgram>(
        string workingDirectory,
        Dictionary<string, string> settings)
    {
        var assembly = typeof(TProgram).Assembly;
        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add(assembly.Location);
        startInfo.ArgumentList.Add("--urls=http://127.0.0.1:0");
        startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "SmokeTest";
        startInfo.Environment["DOTNET_ENVIRONMENT"] = "SmokeTest";
        startInfo.Environment["Logging__LogLevel__Default"] = "Warning";
        startInfo.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";

        foreach (var (key, value) in settings)
        {
            startInfo.Environment[key] = value;
        }

        var application = new TestApplication(startInfo);
        if (!application._process.Start())
        {
            application._process.Dispose();
            throw new InvalidOperationException($"Could not start {assembly.GetName().Name}.");
        }

        try
        {
            application._process.BeginOutputReadLine();
            application._process.BeginErrorReadLine();
            await application._listening.Task.WaitAsync(StartupTimeout);
            return application;
        }
        catch (Exception exception)
        {
            await application.DisposeAsync();
            throw new InvalidOperationException(
                $"{assembly.GetName().Name} did not start.{Environment.NewLine}" +
                string.Join(Environment.NewLine, application._output), exception);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                try
                {
                    _process.Kill();
                }
                catch (InvalidOperationException) when (_process.HasExited)
                {
                    // The process exited after the check above.
                }
            }

            await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            _process.Dispose();
        }
    }

    private void ReadOutput(string? line)
    {
        if (line is null)
        {
            return;
        }

        _output.Enqueue(line);
        var prefix = line.IndexOf(ListeningPrefix, StringComparison.Ordinal);
        if (prefix >= 0 && Uri.TryCreate(
            line[(prefix + ListeningPrefix.Length)..].Trim(),
            UriKind.Absolute, out var address))
        {
            _listening.TrySetResult(address);
        }
    }
}
