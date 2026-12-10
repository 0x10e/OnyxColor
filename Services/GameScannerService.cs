using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using OnyxColor.Models;

namespace OnyxColor.Services;

/// <summary>
/// Discovers installed PC games across Steam, Epic Games, Riot Games, and Windows Registry
/// so users can assign presets or per-game custom color profiles automatically.
/// </summary>
public static partial class GameScannerService
{
    private static readonly string[] ExcludedSteamNames =
    [
        "Steamworks Common Redistributables",
        "Steam Linux Runtime",
        "Proton ",
        "SteamVR",
        "Soundtrack",
        "Dedicated Server",
        "SDK",
        "Wallpaper Engine",
        "Blender",
        "OBS Studio",
        "Lossless Scaling",
        "Crosshair X",
        "Aseprite",
        "3DMark"
    ];

    private static readonly string[] IgnoredExeFragments =
    [
        "unins", "crash", "report", "redist", "vcredist", "dxsetup", "ue4prereq",
        "ueprereq", "easyanticheat", "battleye", "beclient", "launcher", "updater",
        "setup", "install", "helper", "cefprocess", "webhelper", "vc_redist", "dotnet"
    ];

    private static readonly Dictionary<string, (string Exe, string Preset)> KnownGameExeHints =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Counter-Strike 2"] = ("cs2.exe", "CS2 / Valorant"),
            ["VALORANT"] = ("VALORANT-Win64-Shipping.exe", "CS2 / Valorant"),
            ["Apex Legends"] = ("r5apex.exe", "Apex / CoD"),
            ["PUBG: BATTLEGROUNDS"] = ("TslGame.exe", "PUBG / Tarkov"),
            ["Escape from Tarkov"] = ("EscapeFromTarkov.exe", "PUBG / Tarkov"),
            ["Fortnite"] = ("FortniteClient-Win64-Shipping.exe", "Apex / CoD"),
            ["Rust"] = ("RustClient.exe", "PUBG / Tarkov"),
            ["Tom Clancy's Rainbow Six Siege"] = ("RainbowSix.exe", "PUBG / Tarkov"),
            ["Call of Duty"] = ("cod.exe", "Apex / CoD"),
            ["Overwatch 2"] = ("Overwatch.exe", "Apex / CoD"),
            ["League of Legends"] = ("League of Legends.exe", "Apex / CoD"),
            ["Dota 2"] = ("dota2.exe", "Apex / CoD"),
            ["Grand Theft Auto V"] = ("GTA5.exe", "Cinema"),
            ["Cyberpunk 2077"] = ("Cyberpunk2077.exe", "Cinema"),
            ["Red Dead Redemption 2"] = ("RDR2.exe", "Cinema"),
            ["The Finals"] = ("Discovery.exe", "Apex / CoD"),
            ["Marvel Rivals"] = ("Marvel-Win64-Shipping.exe", "Apex / CoD"),
            ["Rocket League"] = ("RocketLeague.exe", "Apex / CoD"),
            ["DayZ"] = ("DayZ_x64.exe", "PUBG / Tarkov")
        };

    public static List<GameProfileRule> ScanInstalledGames()
    {
        var found = new List<GameProfileRule>();
        var seenExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string name, string exe, string source)
        {
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exe)) return;
            string cleanExe = Path.GetFileName(exe).Trim();
            if (!cleanExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                cleanExe += ".exe";

            string key = cleanExe[..^4].ToLowerInvariant();
            if (seenExes.Add(key))
            {
                found.Add(new GameProfileRule
                {
                    GameName = name.Trim(),
                    ProcessName = cleanExe,
                    Source = source,
                    PresetName = SuggestPresetForGame(name, cleanExe),
                    Enabled = true
                });
            }
        }

        ScanSteam(TryAdd);
        ScanEpic(TryAdd);
        ScanRiot(TryAdd);
        ScanRegistryGames(TryAdd);

        return found.OrderBy(g => g.GameName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void ScanSteam(Action<string, string, string> onFound)
    {
        try
        {
            string? steamPath =
                Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")?.GetValue("InstallPath") as string
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam")?.GetValue("InstallPath") as string;

            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
                return;

            var libraryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(steamPath) };
            string vdfPath = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdfPath))
            {
                string vdf = File.ReadAllText(vdfPath);
                foreach (Match m in SteamPathRegex().Matches(vdf))
                {
                    string lib = m.Groups[1].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(lib))
                        libraryPaths.Add(Path.GetFullPath(lib));
                }
            }

            foreach (var lib in libraryPaths)
            {
                string steamapps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(steamapps)) continue;

                foreach (var acf in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
                {
                    try
                    {
                        string content = File.ReadAllText(acf);
                        string name = AcfNameRegex().Match(content).Groups[1].Value.Trim();
                        string installDir = AcfInstallDirRegex().Match(content).Groups[1].Value.Trim();
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir))
                            continue;

                        if (ExcludedSteamNames.Any(ex => name.Contains(ex, StringComparison.OrdinalIgnoreCase)))
                            continue;

                        if (KnownGameExeHints.TryGetValue(name, out var hint))
                        {
                            onFound(name, hint.Exe, "Steam");
                            continue;
                        }

                        string gameFolder = Path.Combine(steamapps, "common", installDir);
                        string? bestExe = FindPrimaryExecutable(gameFolder, name);
                        if (!string.IsNullOrWhiteSpace(bestExe))
                        {
                            onFound(name, bestExe, "Steam");
                        }
                    }
                    catch
                    {
                        // Skip unreadable manifest
                    }
                }
            }
        }
        catch
        {
            // Ignore Steam scan failure
        }
    }

    private static void ScanEpic(Action<string, string, string> onFound)
    {
        try
        {
            string manifestsDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");

            if (!Directory.Exists(manifestsDir)) return;

            foreach (var file in Directory.EnumerateFiles(manifestsDir, "*.item"))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var root = doc.RootElement;
                    string name = root.TryGetProperty("DisplayName", out var nEl) ? nEl.GetString() ?? "" : "";
                    string installLoc = root.TryGetProperty("InstallLocation", out var lEl) ? lEl.GetString() ?? "" : "";
                    string launchExe = root.TryGetProperty("LaunchExecutable", out var eEl) ? eEl.GetString() ?? "" : "";

                    if (string.IsNullOrWhiteSpace(name)) continue;

                    if (KnownGameExeHints.TryGetValue(name, out var hint))
                    {
                        onFound(name, hint.Exe, "Epic");
                        continue;
                    }

                    string? exe = !string.IsNullOrWhiteSpace(launchExe)
                        ? Path.GetFileName(launchExe)
                        : (!string.IsNullOrWhiteSpace(installLoc) ? FindPrimaryExecutable(installLoc, name) : null);

                    if (!string.IsNullOrWhiteSpace(exe))
                        onFound(name, exe, "Epic");
                }
                catch
                {
                    // Skip broken manifest
                }
            }
        }
        catch
        {
            // Ignore Epic scan failure
        }
    }

    private static void ScanRiot(Action<string, string, string> onFound)
    {
        try
        {
            string riotData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Riot Games", "RiotClientInstalls.json");

            if (File.Exists(riotData))
            {
                string json = File.ReadAllText(riotData);
                if (json.Contains("VALORANT", StringComparison.OrdinalIgnoreCase) ||
                    Directory.Exists(@"C:\Riot Games\VALORANT"))
                {
                    onFound("VALORANT", "VALORANT-Win64-Shipping.exe", "Riot");
                }
                if (json.Contains("League of Legends", StringComparison.OrdinalIgnoreCase) ||
                    Directory.Exists(@"C:\Riot Games\League of Legends"))
                {
                    onFound("League of Legends", "League of Legends.exe", "Riot");
                }
            }
            else
            {
                foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                {
                    if (Directory.Exists(Path.Combine(drive.RootDirectory.FullName, "Riot Games", "VALORANT")))
                        onFound("VALORANT", "VALORANT-Win64-Shipping.exe", "Riot");
                    if (Directory.Exists(Path.Combine(drive.RootDirectory.FullName, "Riot Games", "League of Legends")))
                        onFound("League of Legends", "League of Legends.exe", "Riot");
                }
            }
        }
        catch
        {
            // Ignore Riot scan failure
        }
    }

    private static void ScanRegistryGames(Action<string, string, string> onFound)
    {
        string[] uninstallRoots =
        [
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        ];

        foreach (var rootKey in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var path in uninstallRoots)
            {
                try
                {
                    using var key = rootKey.OpenSubKey(path);
                    if (key is null) continue;

                    foreach (var subName in key.GetSubKeyNames())
                    {
                        try
                        {
                            using var sub = key.OpenSubKey(subName);
                            string? displayName = sub?.GetValue("DisplayName") as string;
                            if (string.IsNullOrWhiteSpace(displayName)) continue;

                            foreach (var kv in KnownGameExeHints)
                            {
                                if (displayName.Contains(kv.Key, StringComparison.OrdinalIgnoreCase))
                                {
                                    onFound(kv.Key, kv.Value.Exe, "PC");
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }
    }

    private static string? FindPrimaryExecutable(string rootDir, string gameName)
    {
        if (!Directory.Exists(rootDir)) return null;

        try
        {
            var candidates = new List<(string Name, long Size, int Score)>();
            string normalizedGame = Regex.Replace(gameName.ToLowerInvariant(), @"[^a-z0-9]", "");

            void InspectDir(string dir, int depth)
            {
                if (depth > 3) return;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.exe"); }
                catch { return; }

                foreach (var file in files)
                {
                    string fileName = Path.GetFileName(file);
                    string lower = fileName.ToLowerInvariant();
                    if (IgnoredExeFragments.Any(f => lower.Contains(f))) continue;

                    long size = 0;
                    try { size = new FileInfo(file).Length; } catch { }
                    if (size < 150_000) continue; // Ignore tiny helper stubs

                    int score = 0;
                    string baseNorm = Regex.Replace(Path.GetFileNameWithoutExtension(lower), @"[^a-z0-9]", "");
                    if (lower.Contains("win64-shipping")) score += 60;
                    if (normalizedGame.Length >= 3 && (baseNorm.Contains(normalizedGame) || normalizedGame.Contains(baseNorm))) score += 45;
                    if (depth == 0) score += 15;
                    score += (int)Math.Min(35, size / (2 * 1024 * 1024));

                    candidates.Add((fileName, size, score));
                }

                if (depth < 3)
                {
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(dir))
                        {
                            string subName = Path.GetFileName(sub);
                            if (subName.StartsWith('_') || subName.Equals("Redist", StringComparison.OrdinalIgnoreCase))
                                continue;
                            InspectDir(sub, depth + 1);
                        }
                    }
                    catch { }
                }
            }

            InspectDir(rootDir, 0);
            return candidates.OrderByDescending(c => c.Score).ThenByDescending(c => c.Size).FirstOrDefault().Name;
        }
        catch
        {
            return null;
        }
    }

    private static string SuggestPresetForGame(string name, string exe)
    {
        if (KnownGameExeHints.TryGetValue(name, out var hint))
            return hint.Preset;

        string combined = $"{name} {exe}".ToLowerInvariant();
        if (combined.Contains("cs2") || combined.Contains("valorant") || combined.Contains("counter-strike"))
            return "CS2 / Valorant";
        if (combined.Contains("pubg") || combined.Contains("tarkov") || combined.Contains("rust") || combined.Contains("dayz") || combined.Contains("siege"))
            return "PUBG / Tarkov";
        if (combined.Contains("apex") || combined.Contains("fortnite") || combined.Contains("cod") || combined.Contains("overwatch"))
            return "Apex / CoD";
        return "Apex / CoD";
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamPathRegex();

    [GeneratedRegex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfNameRegex();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfInstallDirRegex();
}
