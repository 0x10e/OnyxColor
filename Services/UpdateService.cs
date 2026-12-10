using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace OnyxColor.Services;

public sealed record UpdateCheckResult(
    bool UpdateAvailable,
    Version CurrentVersion,
    Version? LatestVersion,
    string LatestTag,
    string DownloadUrl,
    string ReleaseNotes,
    string? Error = null
);

/// <summary>
/// Lightweight GitHub Releases auto-updater for 0x10e/OnyxColor.
/// Checks releases/latest on demand or once after startup (0% idle CPU), verifies PE header,
/// and performs an atomic Windows EXE replacement + automatic relaunch.
/// </summary>
public static class UpdateService
{
    public const string RepoOwner = "0x10e";
    public const string RepoName = "OnyxColor";
    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? new Version(1, 5, 4) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionTag => $"v{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static Version? ParseVersionTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        string cleaned = tag.Trim().TrimStart('v', 'V');
        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0) cleaned = cleaned[..dashIdx];
        if (!Version.TryParse(cleaned, out var parsed)) return null;
        return new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
    }

    public static bool IsNewerVersion(Version current, Version candidate)
    {
        var c1 = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        var c2 = new Version(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build));
        return c2 > c1;
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var current = CurrentVersion;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
            using var resp = await Http.GetAsync(LatestReleaseApiUrl, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, current, null, string.Empty, string.Empty, string.Empty,
                    $"HTTP {(int)resp.StatusCode}");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
            string notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
            var latestVer = ParseVersionTag(tag);

            string downloadUrl = string.Empty;
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() ?? "" : "";
                        break;
                    }
                }
            }

            bool available = latestVer is not null
                && IsNewerVersion(current, latestVer)
                && !string.IsNullOrWhiteSpace(downloadUrl);

            return new UpdateCheckResult(available, current, latestVer, tag, downloadUrl, notes);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, null, string.Empty, string.Empty, string.Empty, ex.Message);
        }
    }

    public static async Task<string?> DownloadUpdateAsync(string downloadUrl, Action<int>? onProgress = null, CancellationToken ct = default)
    {
        try
        {
            string updateDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OnyxColor", "Updates");
            Directory.CreateDirectory(updateDir);

            string stagedPath = Path.Combine(updateDir, "OnyxColor.new.exe");
            if (File.Exists(stagedPath)) File.Delete(stagedPath);

            using var resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long? totalBytes = resp.Content.Headers.ContentLength;
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using (var dst = File.Create(stagedPath))
            {
                var buffer = new byte[65536];
                long readTotal = 0;
                int lastPercent = -1;
                int n;
                while ((n = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                    readTotal += n;
                    if (totalBytes.HasValue && totalBytes.Value > 0)
                    {
                        int pct = (int)Math.Clamp(readTotal * 100 / totalBytes.Value, 0, 100);
                        if (pct != lastPercent)
                        {
                            lastPercent = pct;
                            onProgress?.Invoke(pct);
                        }
                    }
                }
            }

            if (!IsValidWindowsExecutable(stagedPath))
            {
                try { File.Delete(stagedPath); } catch { }
                return null;
            }

            onProgress?.Invoke(100);
            return stagedPath;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsValidWindowsExecutable(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists || fi.Length < 100_000) return false;
            using var fs = File.OpenRead(path);
            return fs.ReadByte() == 'M' && fs.ReadByte() == 'Z';
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Spawns a silent, self-deleting Windows helper that waits for this process to exit,
    /// atomically replaces the running OnyxColor.exe with the verified new binary, and relaunches it.
    /// </summary>
    public static bool LaunchAtomicSwapAndRestart(string stagedNewExePath, bool relaunchMinimized)
    {
        try
        {
            string? currentExe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(stagedNewExePath))
                return false;

            // Avoid overwriting dotnet.exe during `dotnet run` dev sessions
            if (Path.GetFileName(currentExe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
                return false;

            int pid = Environment.ProcessId;
            string scriptPath = Path.Combine(Path.GetTempPath(), $"onyxcolor-update-{pid}.cmd");
            string args = relaunchMinimized ? "--minimized" : "";

            string cmdContent = $"""
                @echo off
                setlocal
                set "PID={pid}"
                set "SRC={stagedNewExePath}"
                set "DST={currentExe}"
                for /L %%i in (1,1,40) do (
                    tasklist /FI "PID eq %PID%" 2>NUL | find /I "%PID%" >NUL
                    if errorlevel 1 goto :swap
                    ping -n 1 -w 250 127.0.0.1 >NUL
                )
                :swap
                for /L %%r in (1,1,10) do (
                    copy /Y "%SRC%" "%DST%" >NUL 2>&1
                    if not errorlevel 1 goto :launch
                    ping -n 1 -w 300 127.0.0.1 >NUL
                )
                :launch
                del /F /Q "%SRC%" >NUL 2>&1
                start "" "%DST%" {args}
                del /F /Q "%~f0" >NUL 2>&1
                """;

            File.WriteAllText(scriptPath, cmdContent);

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{scriptPath}\"",
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                UseShellExecute = false
            };

            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("OnyxColor-Updater/1.5");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
