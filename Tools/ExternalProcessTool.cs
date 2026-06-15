using System.Diagnostics;
using System.Text.Json;
using AgentHarness.Skills;

namespace AgentHarness.Tools;

public sealed class ExternalProcessTool : IAgentTool
{
    private const int MaxOutputLength = 32_000;
    private const int DefaultTimeoutSeconds = 30;

    private readonly SkillToolManifest _manifest;
    private readonly string _entryPath;
    private readonly string _workingDirectory;

    public ExternalProcessTool(
        string skillName,
        SkillToolManifest manifest,
        string entryPath,
        string workingDirectory)
    {
        SkillName = skillName;
        _manifest = manifest;
        _entryPath = entryPath;
        _workingDirectory = workingDirectory;
        Name = $"{skillName}__{manifest.Name}";
    }

    public string SkillName { get; }

    public string Name { get; }

    public string Description => _manifest.Description;

    public JsonElement ParametersSchema => _manifest.Parameters;

    public async Task<string> InvokeAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        if (!File.Exists(_entryPath) && !Directory.Exists(_entryPath))
        {
            throw new FileNotFoundException($"Skill tool entry not found: '{_entryPath}'.");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(DefaultTimeoutSeconds));

        var processStartInfo = BuildProcessStartInfo();
        processStartInfo.WorkingDirectory = _workingDirectory;
        processStartInfo.RedirectStandardInput = true;
        processStartInfo.RedirectStandardOutput = true;
        processStartInfo.RedirectStandardError = true;
        processStartInfo.UseShellExecute = false;
        processStartInfo.CreateNoWindow = true;

        using var process = new Process { StartInfo = processStartInfo };
        process.Start();

        await process.StandardInput.WriteAsync(arguments.GetRawText());
        await process.StandardInput.FlushAsync();
        process.StandardInput.Close();

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best effort if the process already exited.
            }

            throw new TimeoutException($"Skill tool '{Name}' timed out after {DefaultTimeoutSeconds} seconds.");
        }

        var stdout = Truncate(await stdoutTask);
        var stderr = Truncate(await stderrTask);

        if (process.ExitCode != 0)
        {
            var error = new
            {
                error = $"Skill tool '{Name}' failed with exit code {process.ExitCode}.",
                exit_code = process.ExitCode,
                stdout = stdout.Text,
                stderr = stderr.Text,
                stdout_truncated = stdout.Truncated,
                stderr_truncated = stderr.Truncated
            };

            return JsonSerializer.Serialize(error);
        }

        return stdout.Text;
    }

    private ProcessStartInfo BuildProcessStartInfo()
    {
        return _manifest.Runtime.ToLowerInvariant() switch
        {
            "shell" => BuildShellProcess(),
            "python" => new ProcessStartInfo
            {
                FileName = "python3",
                ArgumentList = { _entryPath }
            },
            "typescript" => new ProcessStartInfo
            {
                FileName = "npx",
                ArgumentList = { "--yes", "tsx", _entryPath }
            },
            "csharp" => new ProcessStartInfo
            {
                FileName = "dotnet",
                ArgumentList = { "run", "--project", _entryPath }
            },
            "executable" => new ProcessStartInfo
            {
                FileName = _entryPath
            },
            _ => throw new NotSupportedException(
                $"Unsupported skill tool runtime '{_manifest.Runtime}' for tool '{Name}'.")
        };
    }

    private ProcessStartInfo BuildShellProcess()
    {
        var processStartInfo = new ProcessStartInfo
        {
            FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/bash"
        };

        if (OperatingSystem.IsWindows())
        {
            processStartInfo.ArgumentList.Add("/c");
            processStartInfo.ArgumentList.Add(_entryPath);
        }
        else
        {
            processStartInfo.ArgumentList.Add(_entryPath);
        }

        return processStartInfo;
    }

    private static (string Text, bool Truncated) Truncate(string value)
    {
        if (value.Length <= MaxOutputLength)
        {
            return (value, false);
        }

        return (value[..MaxOutputLength], true);
    }
}
