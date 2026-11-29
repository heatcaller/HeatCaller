using System.Text.Json;

namespace HeatCaller;

/// <summary>What obs-websocket's own settings file says: whether its server is on, its port, and its password.</summary>
public sealed record ObsWebSocketConfig(bool ServerEnabled, int Port, bool AuthRequired, string Password)
{
    /// <summary>Never the password, so a log line or a test failure can't show it.</summary>
    public override string ToString() => $"ObsWebSocketConfig {{ ServerEnabled = {ServerEnabled}, Port = {Port}, AuthRequired = {AuthRequired} }}";
}

/// <summary>Where OBS's current profile sends its stream, and whether OBS's own YouTube account is connected. Never the key itself.</summary>
public sealed record ObsProfileFacts(
    string ProfileName,
    string ServiceType,
    string ServiceName,
    string Server,
    bool HasKey,
    bool YouTubeAccountConnected,
    string OutputMode,
    int? SimpleVideoKbps,
    bool? Reconnect,
    int? RetryDelaySeconds);

/// <summary>
/// OBS'S OWN SETTINGS FILES, READ ON THIS LAPTOP (28 Nov 2026, stream setup
/// plan S2.1, S0.7, S0.7b, S4.1). Only ever read, never written.
///
/// WHY (28 Nov 2026, stream setup plan S2.1): when OBS is on the same laptop
/// the director shouldn't have to type OBS's port and password at all. They
/// are in obs-websocket's config.json (checked on Asher's laptop: OBS 33.0.3,
/// obs-websocket 5.7.6, keys server_enabled, server_port, auth_required,
/// server_password). On 28 Nov the password changed in OBS at 3:33 PM and
/// HeatCaller kept the old one; the new one was sitting in this file.
///
/// The profile's service.json and basic.ini say where OBS streams to and
/// whether OBS's own "Connect Account" to YouTube is in use (S4.1): that
/// makes its own broadcast, which is the 16 Nov "No data" failure.
///
/// Every reader is tolerant: a missing or half-written file is null, never
/// an exception, since OBS may be writing it at the moment it is read.
/// </summary>
public static class ObsConfigFile
{
    /// <summary>OBS's settings folder: %APPDATA%\obs-studio.</summary>
    public static string ObsFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");

    /// <summary>obs-websocket's config.json inside <paramref name="obsFolder"/>.</summary>
    public static string WebSocketConfigPath(string obsFolder) =>
        Path.Combine(obsFolder, "plugin_config", "obs-websocket", "config.json");

    /// <summary>What obs-websocket's config.json says, or null when it isn't that file.</summary>
    public static ObsWebSocketConfig? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("server_port", out var portElement))
            {
                return null;
            }

            var port = portElement.ValueKind switch
            {
                JsonValueKind.Number when portElement.TryGetInt32(out var n) => n,
                JsonValueKind.String when int.TryParse(portElement.GetString(), out var n) => n,
                _ => 0,
            };

            if (port is < 1 or > 65535)
            {
                return null;
            }

            return new ObsWebSocketConfig(
                Bool(root, "server_enabled") ?? true,
                port,
                Bool(root, "auth_required") ?? false,
                root.TryGetProperty("server_password", out var password) && password.ValueKind == JsonValueKind.String ? password.GetString() ?? string.Empty : string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>obs-websocket's settings on this laptop, or null when OBS (or its WebSocket server) has never been set up here.</summary>
    public static ObsWebSocketConfig? TryRead(string? path = null)
    {
        var text = ReadAllTextOrNull(path ?? WebSocketConfigPath(ObsFolder()));
        return text is null ? null : Parse(text);
    }

    /// <summary>An ini file as sections of keys, case-insensitive. Lines before any section go under "".</summary>
    public static Dictionary<string, Dictionary<string, string>> ParseIni(string text)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        sections[string.Empty] = current;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().TrimStart('﻿');

            if (line.Length == 0 || line[0] is ';' or '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                var name = line[1..^1].Trim();

                if (!sections.TryGetValue(name, out current!))
                {
                    current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    sections[name] = current;
                }

                continue;
            }

            var equals = line.IndexOf('=');

            if (equals > 0)
            {
                current[line[..equals].Trim()] = line[(equals + 1)..].Trim();
            }
        }

        return sections;
    }

    /// <summary>One value from a parsed ini, or null.</summary>
    public static string? IniValue(Dictionary<string, Dictionary<string, string>> ini, string section, string key) =>
        ini.TryGetValue(section, out var keys) && keys.TryGetValue(key, out var value) ? value : null;

    /// <summary>
    /// The current profile's folder name, from user.ini (OBS 31 and later)
    /// or global.ini (older), [Basic] ProfileDir, falling back to Profile.
    /// </summary>
    public static string? CurrentProfileDir(string? userIni, string? globalIni)
    {
        foreach (var text in new[] { userIni, globalIni })
        {
            if (text is null)
            {
                continue;
            }

            var ini = ParseIni(text);

            if ((IniValue(ini, "Basic", "ProfileDir") ?? IniValue(ini, "Basic", "Profile")) is { Length: > 0 } dir)
            {
                return dir;
            }
        }

        return null;
    }

    /// <summary>
    /// Where the profiles folder is: global.ini's [Locations] Profiles names a
    /// base folder that holds obs-studio\basic\profiles; otherwise it's under
    /// <paramref name="obsFolder"/>.
    /// </summary>
    public static string ProfilesFolder(string obsFolder, string? globalIni)
    {
        if (globalIni is not null
            && IniValue(ParseIni(globalIni), "Locations", "Profiles") is { Length: > 0 } baseFolder)
        {
            return Path.Combine(baseFolder.Replace(@"\\", @"\"), "obs-studio", "basic", "profiles");
        }

        return Path.Combine(obsFolder, "basic", "profiles");
    }

    /// <summary>What a profile's service.json says: the service type, its name, the server, and whether a key is set. Null when it isn't that file.</summary>
    public static (string Type, string Service, string Server, bool HasKey)? ParseService(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var type = Text(root, "type");
            var settings = root.TryGetProperty("settings", out var s) && s.ValueKind == JsonValueKind.Object ? s : default;

            return (
                type,
                settings.ValueKind == JsonValueKind.Object ? Text(settings, "service") : string.Empty,
                settings.ValueKind == JsonValueKind.Object ? Text(settings, "server") : string.Empty,
                settings.ValueKind == JsonValueKind.Object && Text(settings, "key").Length > 0);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether OBS's own YouTube account is connected: its sign-in keeps a
    /// token in basic.ini's [YouTube] section (RefreshToken, Token). The
    /// section's other keys (ChannelName, Title, Privacy...) stay after a
    /// disconnect, so they don't count. Checked 28 Nov 2026: Asher's
    /// profile has a [YouTube] section with ChannelName and no token, and
    /// streams with a key.
    /// </summary>
    public static bool YouTubeAccountConnected(Dictionary<string, Dictionary<string, string>> basicIni) =>
        basicIni.TryGetValue("YouTube", out var keys)
        && keys.Any(k => k.Key.Contains("Token", StringComparison.OrdinalIgnoreCase) && k.Value.Length > 0);

    /// <summary>The profile's facts from its basic.ini and service.json text. Either may be missing.</summary>
    public static ObsProfileFacts ProfileFacts(string profileName, string? basicIni, string? serviceJson)
    {
        var ini = ParseIni(basicIni ?? string.Empty);
        var service = serviceJson is null ? null : ParseService(serviceJson);

        return new ObsProfileFacts(
            IniValue(ini, "General", "Name") ?? profileName,
            service?.Type ?? string.Empty,
            service?.Service ?? string.Empty,
            service?.Server ?? string.Empty,
            service?.HasKey ?? false,
            YouTubeAccountConnected(ini),
            IniValue(ini, "Output", "Mode") is { Length: > 0 } mode ? mode : "Simple",
            int.TryParse(IniValue(ini, "SimpleOutput", "VBitrate"), out var kbps) ? kbps : null,
            bool.TryParse(IniValue(ini, "Output", "Reconnect"), out var reconnect) ? reconnect : null,
            int.TryParse(IniValue(ini, "Output", "RetryDelay"), out var delay) ? delay : null);
    }

    /// <summary>The current profile's facts on this laptop, or null when OBS has never been set up here.</summary>
    public static ObsProfileFacts? TryReadProfile(string? obsFolder = null)
    {
        var folder = obsFolder ?? ObsFolder();
        var globalIni = ReadAllTextOrNull(Path.Combine(folder, "global.ini"));
        var userIni = ReadAllTextOrNull(Path.Combine(folder, "user.ini"));

        if (CurrentProfileDir(userIni, globalIni) is not { } dir || dir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        var profile = Path.Combine(ProfilesFolder(folder, globalIni), dir);
        var basic = ReadAllTextOrNull(Path.Combine(profile, "basic.ini"));
        var service = ReadAllTextOrNull(Path.Combine(profile, "service.json"));

        return basic is null && service is null ? null : ProfileFacts(dir, basic, service);
    }

    private static bool? Bool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static string? ReadAllTextOrNull(string path)
    {
        try
        {
            // OBS may have the file open; share it rather than fail.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
