using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OnyxColor.Models;

namespace OnyxColor.Services;

/// <summary>
/// Discovers installed PC games across Steam, Epic Games, and Riot Games, resolving full .exe paths
/// AND official icons (Steam librarycache icon -> SHGetFileInfo high-res .exe icon -> folder .ico).
/// </summary>
public static partial class GameScannerService
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Dictionary<string, ImageSource?> IconCache = new(StringComparer.OrdinalIgnoreCase);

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
        "3DMark",
        "Godot Engine",
        "tModLoader",
        "Soundpad",
        "ShareX",
        "Voicemod",
        "Borderless Gaming",
        "FPS Monitor",
        "DisplayFusion",
        "VTube Studio",
        "Streamlabs",
        "Krita",
        "RPG Maker",
        "GameMaker",
        "Substance 3D"
    ];

    private static readonly string[] IgnoredExeFragments =
    [
        "unins", "crash", "report", "redist", "vcredist", "dxsetup", "ue4prereq",
        "ueprereq", "easyanticheat", "battleye", "beclient", "launcher", "updater",
        "setup", "install", "helper", "cefprocess", "webhelper", "vc_redist", "dotnet",
        "activation", "cleanup", "benchmark", "config", "server", "srcds", "compiler",
        "qc_eyes", "hammer", "studiomdl", "vbsp", "vrad", "vvis", "vpk", "vtex",
        "vtf2tga", "bspzip", "dmxconvert", "dmxedit", "elementviewer", "hlfaceposer",
        "hlmv", "motionmapper", "glview", "mksheet", "simdtest", "shadercompile",
        "makescenesimage", "pfm2tgas", "height2normal", "height2ssbump", "normal2ssbump"
    ];

    private static readonly Dictionary<string, string> KnownPreferredExes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Counter-Strike 2"] = "cs2.exe",
            ["Counter-Strike: Source"] = "cstrike_win64.exe",
            ["Team Fortress 2"] = "tf_win64.exe",
            ["Garry's Mod"] = "gmod.exe",
            ["Left 4 Dead 2"] = "left4dead2.exe",
            ["Half-Life 2"] = "hl2.exe",
            ["VALORANT"] = "VALORANT-Win64-Shipping.exe",
            ["Apex Legends"] = "r5apex.exe",
            ["PUBG: BATTLEGROUNDS"] = "TslGame.exe",
            ["Escape from Tarkov"] = "EscapeFromTarkov.exe",
            ["Fortnite"] = "FortniteClient-Win64-Shipping.exe",
            ["Rust"] = "RustClient.exe",
            ["Tom Clancy's Rainbow Six Siege"] = "RainbowSix.exe",
            ["Call of Duty"] = "cod.exe",
            ["Overwatch 2"] = "Overwatch.exe",
            ["League of Legends"] = "League of Legends.exe",
            ["Dota 2"] = "dota2.exe",
            ["Grand Theft Auto V"] = "GTA5.exe",
            ["Cyberpunk 2077"] = "Cyberpunk2077.exe",
            ["Red Dead Redemption 2"] = "RDR2.exe",
            ["The Finals"] = "Discovery.exe",
            ["Marvel Rivals"] = "Marvel-Win64-Shipping.exe",
            ["Rocket League"] = "RocketLeague.exe",
            ["DayZ"] = "DayZ_x64.exe"
        };

    public static bool IsExcludedAppName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        ExcludedSteamNames.Any(ex => name.Contains(ex, StringComparison.OrdinalIgnoreCase));

    public static bool IsValidInstalledRule(GameProfileRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.ExecutablePath)) return false;
        if (!File.Exists(rule.ExecutablePath)) return false;
        if (IsExcludedAppName(rule.GameName)) return false;
        string exeLower = Path.GetFileName(rule.ExecutablePath).ToLowerInvariant();
        if (IgnoredExeFragments.Any(f => exeLower.Contains(f))) return false;
        return true;
    }

    public static List<GameProfileRule> ScanInstalledGames()
    {
        var found = new List<GameProfileRule>();
        var seenExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string name, string exeFullPath, string? iconPath, string source)
        {
            // Strict physical verification: only include games whose .exe actually exists on disk!
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exeFullPath)) return;
            if (!File.Exists(exeFullPath)) return;
            if (IsExcludedAppName(name)) return;

            string cleanExe = Path.GetFileName(exeFullPath).Trim();
            if (!cleanExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return;

            string key = cleanExe[..^4].ToLowerInvariant();
            string cleanName = name.Trim();
            if (seenExes.Add(key) && seenNames.Add(cleanName))
            {
                found.Add(new GameProfileRule
                {
                    GameName = cleanName,
                    ProcessName = cleanExe,
                    ExecutablePath = Path.GetFullPath(exeFullPath),
                    IconPath = !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath) ? iconPath : string.Empty,
                    Source = source,
                    PresetName = string.Empty,
                    UseCustomProfile = false,
                    Enabled = false
                });
            }
        }

        ScanSteam(TryAdd);
        ScanEpic(TryAdd);
        ScanRiot(TryAdd);

        return found.OrderBy(g => g.GameName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static ImageSource? GetGameIcon(GameProfileRule rule) =>
        GetGameIcon(rule.ExecutablePath, rule.IconPath);

    public static ImageSource? GetGameIcon(string? exePath, string? iconPath = null)
    {
        string cacheKey = $"{iconPath}|{exePath}";
        if (string.IsNullOrWhiteSpace(iconPath) && string.IsNullOrWhiteSpace(exePath))
            return null;

        lock (IconCache)
        {
            if (IconCache.TryGetValue(cacheKey, out var cached))
                return cached;

            ImageSource? loaded = null;

            // 1. Prefer official Steam/Epic icon image (.jpg/.png/.ico) when present
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                loaded = TryLoadImageFile(iconPath);
            }

            // 2. High-res Shell icon from the .exe itself via SHGetFileInfo
            if (loaded is null && !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                loaded = TryExtractExeIcon(exePath);
            }

            // 3. Fallback: look for an .ico inside the game's root folder
            if (loaded is null && !string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                string? dir = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    var icoFile = Directory.EnumerateFiles(dir, "*.ico").FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(icoFile))
                        loaded = TryLoadImageFile(icoFile);
                }
            }

            IconCache[cacheKey] = loaded;
            return loaded;
        }
    }

    private static ImageSource? TryLoadImageFile(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 48;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource? TryExtractExeIcon(string exePath)
    {
        try
        {
            if (SHGetFileInfo(exePath, 0, out var shfi, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON) != IntPtr.Zero
                && shfi.hIcon != IntPtr.Zero)
            {
                try
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(
                        shfi.hIcon,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    src.Freeze();
                    return src;
                }
                finally
                {
                    DestroyIcon(shfi.hIcon);
                }
            }

            using var icon = Icon.ExtractAssociatedIcon(exePath);
            if (icon is null) return null;
            var bmpSource = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(32, 32));
            bmpSource.Freeze();
            return bmpSource;
        }
        catch
        {
            return null;
        }
    }

    private static void ScanSteam(Action<string, string, string?, string> onFound)
    {
        try
        {
            string? steamPath =
                Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")?.GetValue("InstallPath") as string
                ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam")?.GetValue("InstallPath") as string;

            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
                return;

            string libraryCache = Path.Combine(steamPath, "appcache", "librarycache");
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
                        string appId = AcfAppIdRegex().Match(content).Groups[1].Value.Trim();
                        string name = AcfNameRegex().Match(content).Groups[1].Value.Trim();
                        string installDir = AcfInstallDirRegex().Match(content).Groups[1].Value.Trim();
                        string stateFlagsStr = AcfStateFlagsRegex().Match(content).Groups[1].Value.Trim();
                        string sizeStr = AcfSizeOnDiskRegex().Match(content).Groups[1].Value.Trim();

                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir))
                            continue;

                        // Require Steam StateFullyInstalled bit (4) and non-zero SizeOnDisk
                        if (int.TryParse(stateFlagsStr, out int stateFlags) && (stateFlags & 4) == 0)
                            continue;
                        if (long.TryParse(sizeStr, out long sizeOnDisk) && sizeOnDisk <= 0)
                            continue;

                        if (IsExcludedAppName(name))
                            continue;

                        string gameFolder = Path.Combine(steamapps, "common", installDir);
                        if (!Directory.Exists(gameFolder))
                            continue;

                        string? preferred = KnownPreferredExes.TryGetValue(name, out var hintExe) ? hintExe : null;
                        string? bestExePath = FindPrimaryExecutablePath(gameFolder, name, preferred);
                        if (string.IsNullOrWhiteSpace(bestExePath) || !File.Exists(bestExePath))
                            continue;

                        // Look up official Steam icon from Steam's local librarycache!
                        string? steamIcon = FindSteamCachedIcon(libraryCache, appId);
                        onFound(name, bestExePath, steamIcon, "Steam");
                    }
                    catch { }
                }
            }
        }
        catch { }
    }

    private static string? FindSteamCachedIcon(string libraryCacheDir, string appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || !Directory.Exists(libraryCacheDir))
            return null;

        // Newer Steam stores icons in librarycache\<appId>\*.jpg OR flat librarycache\<appId>_icon.jpg
        string[] flatCandidates =
        [
            Path.Combine(libraryCacheDir, $"{appId}_icon.jpg"),
            Path.Combine(libraryCacheDir, $"{appId}_icon.png")
        ];
        foreach (var c in flatCandidates)
            if (File.Exists(c)) return c;

        string subDir = Path.Combine(libraryCacheDir, appId);
        if (Directory.Exists(subDir))
        {
            // Look for small square icon first (usually 32x32 or 64x64 hash.jpg, excluding header/hero/library_600x900)
            var smallIcon = Directory.EnumerateFiles(subDir, "*.jpg")
                .Where(f =>
                {
                    string fn = Path.GetFileName(f).ToLowerInvariant();
                    return !fn.Contains("hero") && !fn.Contains("header") && !fn.Contains("capsule") && !fn.Contains("library_600") && !fn.Contains("logo");
                })
                .OrderBy(f => new FileInfo(f).Length)
                .FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(smallIcon))
                return smallIcon;
        }

        return null;
    }

    private static void ScanEpic(Action<string, string, string?, string> onFound)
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
                    if (root.TryGetProperty("bIsIncompleteInstall", out var incEl) && incEl.ValueKind == JsonValueKind.True)
                        continue;

                    string name = root.TryGetProperty("DisplayName", out var nEl) ? nEl.GetString() ?? "" : "";
                    string installLoc = root.TryGetProperty("InstallLocation", out var lEl) ? lEl.GetString() ?? "" : "";
                    string launchExe = root.TryGetProperty("LaunchExecutable", out var eEl) ? eEl.GetString() ?? "" : "";

                    if (string.IsNullOrWhiteSpace(name) || !Directory.Exists(installLoc)) continue;

                    string? fullExe = !string.IsNullOrWhiteSpace(launchExe)
                        ? Path.Combine(installLoc, launchExe)
                        : null;

                    if (string.IsNullOrWhiteSpace(fullExe) || !File.Exists(fullExe))
                    {
                        string? preferred = KnownPreferredExes.TryGetValue(name, out var hintExe) ? hintExe : null;
                        fullExe = FindPrimaryExecutablePath(installLoc, name, preferred);
                    }

                    if (!string.IsNullOrWhiteSpace(fullExe) && File.Exists(fullExe))
                        onFound(name, fullExe, null, "Epic");
                }
                catch { }
            }
        }
        catch { }
    }

    private static void ScanRiot(Action<string, string, string?, string> onFound)
    {
        try
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                string riotRoot = Path.Combine(drive.RootDirectory.FullName, "Riot Games");
                if (!Directory.Exists(riotRoot)) continue;

                string valDir = Path.Combine(riotRoot, "VALORANT");
                if (Directory.Exists(valDir))
                {
                    string? valExe = FindPrimaryExecutablePath(valDir, "VALORANT", "VALORANT-Win64-Shipping.exe");
                    if (!string.IsNullOrWhiteSpace(valExe) && File.Exists(valExe))
                        onFound("VALORANT", valExe, null, "Riot");
                }

                string lolDir = Path.Combine(riotRoot, "League of Legends");
                if (Directory.Exists(lolDir))
                {
                    string? lolExe = FindPrimaryExecutablePath(lolDir, "League of Legends", "League of Legends.exe");
                    if (!string.IsNullOrWhiteSpace(lolExe) && File.Exists(lolExe))
                        onFound("League of Legends", lolExe, null, "Riot");
                }
            }
        }
        catch { }
    }

    private static string? FindPrimaryExecutablePath(string rootDir, string gameName, string? preferredFileName = null)
    {
        if (!Directory.Exists(rootDir)) return null;

        try
        {
            var candidates = new List<(string FullPath, long Size, int Score)>();
            string normalizedGame = Regex.Replace(gameName.ToLowerInvariant(), @"[^a-z0-9]", "");

            void InspectDir(string dir, int depth)
            {
                if (depth > 4) return;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.exe"); }
                catch { return; }

                foreach (var file in files)
                {
                    string fileName = Path.GetFileName(file);
                    if (!string.IsNullOrEmpty(preferredFileName) &&
                        string.Equals(fileName, preferredFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add((file, long.MaxValue, 1000));
                        continue;
                    }

                    string lower = fileName.ToLowerInvariant();
                    if (IgnoredExeFragments.Any(f => lower.Contains(f))) continue;

                    long size = 0;
                    try { size = new FileInfo(file).Length; } catch { }
                    if (size < (depth == 0 ? 100_000 : 180_000)) continue;

                    int score = 0;
                    string baseNorm = Regex.Replace(Path.GetFileNameWithoutExtension(lower), @"[^a-z0-9]", "");
                    if (lower.Contains("win64-shipping")) score += 65;
                    if (normalizedGame.Length >= 3 && (baseNorm.Contains(normalizedGame) || normalizedGame.Contains(baseNorm))) score += 50;
                    if (depth == 0) score += 15;
                    score += (int)Math.Min(35, size / (2 * 1024 * 1024));

                    candidates.Add((file, size, score));
                }

                if (depth < 4)
                {
                    try
                    {
                        foreach (var sub in Directory.EnumerateDirectories(dir))
                        {
                            string subName = Path.GetFileName(sub);
                            if (subName.StartsWith('_') ||
                                subName.Equals("Redist", StringComparison.OrdinalIgnoreCase) ||
                                subName.Equals("DirectX", StringComparison.OrdinalIgnoreCase))
                                continue;
                            InspectDir(sub, depth + 1);
                        }
                    }
                    catch { }
                }
            }

            InspectDir(rootDir, 0);
            return candidates.OrderByDescending(c => c.Score).ThenByDescending(c => c.Size).FirstOrDefault().FullPath;
        }
        catch
        {
            return null;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex SteamPathRegex();

    [GeneratedRegex("\"appid\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfAppIdRegex();

    [GeneratedRegex("\"name\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfNameRegex();

    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfInstallDirRegex();

    [GeneratedRegex("\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfStateFlagsRegex();

    [GeneratedRegex("\"SizeOnDisk\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex AcfSizeOnDiskRegex();
}
