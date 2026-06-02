using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AutomaticPvPSwitch.Models;

namespace AutomaticPvPSwitch.Services;

public static class BuildStorage
{
    private static readonly Dictionary<ulong, PlayerData> _builds = new();
    private static string _filePath;
    private static string _globalFilePath;

    public static bool GlobalEnabled { get; private set; } = true;
    public static int PvpBuildCount { get; private set; }

    public static void Init(string configDir)
    {
        var dir = Path.Combine(configDir, "AutomaticPvPSwitch");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "builds.json");
        _globalFilePath = Path.Combine(dir, "global_enabled");
        LoadGlobalState();
        Load();
    }

    public static bool HasBuild(ulong platformId, string mode)
    {
        if (!_builds.TryGetValue(platformId, out var data)) return false;
        var build = mode == "pvp" ? data.Pvp : data.Pve;
        return build != null && !build.IsEmpty;
    }

    public static PlayerBuild GetBuild(ulong platformId, string mode)
    {
        if (!_builds.TryGetValue(platformId, out var data)) return null;
        return mode == "pvp" ? data.Pvp : data.Pve;
    }

    public static void RemovePlayer(ulong platformId)
    {
        if (_builds.TryGetValue(platformId, out var data))
        {
            if (data.Pvp != null && !data.Pvp.IsEmpty) PvpBuildCount--;
            _builds.Remove(platformId);
            Save();
        }
    }

    public static void ResetAllBuilds()
    {
        _builds.Clear();
        PvpBuildCount = 0;
        Save();
        Plugin.Logger.LogInfo("[BuildStorage] All builds reset.");
    }

    public static void SetGlobalEnabled(bool enabled)
    {
        GlobalEnabled = enabled;
        try { File.WriteAllText(_globalFilePath, enabled ? "1" : "0"); }
        catch (Exception ex) { Plugin.Logger.LogError($"[BuildStorage] Global state save failed: {ex.Message}"); }
    }

    private static void LoadGlobalState()
    {
        if (!File.Exists(_globalFilePath)) return;
        try
        {
            var text = File.ReadAllText(_globalFilePath).Trim();
            GlobalEnabled = text != "0";
        }
        catch { }
    }

    public static bool IsAutoEnabled(ulong platformId)
    {
        if (!_builds.TryGetValue(platformId, out var data)) return true;
        return data.AutoEnabled;
    }

    public static void SetAutoEnabled(ulong platformId, bool enabled)
    {
        if (!_builds.TryGetValue(platformId, out var data))
        {
            data = new PlayerData();
            _builds[platformId] = data;
        }
        data.AutoEnabled = enabled;
        Save();
    }

    public static void SaveBuild(ulong platformId, string mode, PlayerBuild build)
    {
        if (!_builds.TryGetValue(platformId, out var data))
        {
            data = new PlayerData();
            _builds[platformId] = data;
        }

        if (mode == "pvp")
        {
            bool hadPvp = data.Pvp != null && !data.Pvp.IsEmpty;
            bool hasPvp = build != null && !build.IsEmpty;
            data.Pvp = build;
            if (!hadPvp && hasPvp) PvpBuildCount++;
            else if (hadPvp && !hasPvp) PvpBuildCount--;
        }
        else
        {
            data.Pve = build;
        }

        Save();
    }

    private static void Load()
    {
        if (!File.Exists(_filePath)) return;

        try
        {
            var json = File.ReadAllText(_filePath);
            var parsed = SimpleJson.Deserialize(json);
            foreach (var kvp in parsed)
            {
                if (!ulong.TryParse(kvp.Key, out var platformId)) continue;
                _builds[platformId] = kvp.Value;
            }
            PvpBuildCount = 0;
            foreach (var d in _builds.Values)
            {
                if (d.Pvp != null && !d.Pvp.IsEmpty) PvpBuildCount++;
            }
            Plugin.Logger.LogInfo($"[BuildStorage] Loaded {_builds.Count} players, {PvpBuildCount} PvP builds.");
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[BuildStorage] Load failed: {ex.Message}");
        }
    }

    private static void Save()
    {
        try
        {
            var json = SimpleJson.Serialize(_builds);
            var tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Plugin.Logger.LogError($"[BuildStorage] Save failed: {ex.Message}");
        }
    }
}

internal static class SimpleJson
{
    public static string Serialize(Dictionary<ulong, PlayerData> data)
    {
        var sb = new StringBuilder(256);
        sb.Append('{');
        bool first = true;
        foreach (var kvp in data)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(kvp.Key).Append("\":{");

            bool innerFirst = true;
            if (kvp.Value.Pvp != null)
            {
                sb.Append("\"pvp\":");
                SerializeBuild(sb, kvp.Value.Pvp);
                innerFirst = false;
            }
            if (kvp.Value.Pve != null)
            {
                if (!innerFirst) sb.Append(',');
                sb.Append("\"pve\":");
                SerializeBuild(sb, kvp.Value.Pve);
                innerFirst = false;
            }
            if (!kvp.Value.AutoEnabled)
            {
                if (!innerFirst) sb.Append(',');
                sb.Append("\"auto\":false");
            }

            sb.Append('}');
            first = false;
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static void SerializeBuild(StringBuilder sb, PlayerBuild b)
    {
        sb.Append('{');
        sb.Append("\"s1\":").Append(b.Spell1);
        sb.Append(",\"s2\":").Append(b.Spell2);
        sb.Append(",\"ult\":").Append(b.Ultimate);
        sb.Append(",\"tr\":").Append(b.Travel);
        sb.Append('}');
    }

    public static Dictionary<string, PlayerData> Deserialize(string json)
    {
        var result = new Dictionary<string, PlayerData>();
        int idx = 0;
        SkipWhitespace(json, ref idx);
        if (idx >= json.Length || json[idx] != '{') return result;
        idx++; // skip {

        while (idx < json.Length)
        {
            SkipWhitespace(json, ref idx);
            if (idx >= json.Length || json[idx] == '}') break;
            if (json[idx] == ',') { idx++; continue; }

            var key = ReadString(json, ref idx);
            SkipWhitespace(json, ref idx);
            if (idx < json.Length && json[idx] == ':') idx++;

            var playerData = ReadPlayerData(json, ref idx);
            result[key] = playerData;
        }

        return result;
    }

    private static PlayerData ReadPlayerData(string json, ref int idx)
    {
        var data = new PlayerData();
        SkipWhitespace(json, ref idx);
        if (idx >= json.Length || json[idx] != '{') return data;
        idx++;

        while (idx < json.Length)
        {
            SkipWhitespace(json, ref idx);
            if (idx >= json.Length || json[idx] == '}') { idx++; break; }
            if (json[idx] == ',') { idx++; continue; }

            var key = ReadString(json, ref idx);
            SkipWhitespace(json, ref idx);
            if (idx < json.Length && json[idx] == ':') idx++;

            if (key == "auto")
            {
                var boolVal = ReadBool(json, ref idx);
                data.AutoEnabled = boolVal;
                continue;
            }
            var build = ReadBuild(json, ref idx);
            if (key == "pvp") data.Pvp = build;
            else if (key == "pve") data.Pve = build;
        }

        return data;
    }

    private static PlayerBuild ReadBuild(string json, ref int idx)
    {
        var build = new PlayerBuild();
        SkipWhitespace(json, ref idx);
        if (idx >= json.Length || json[idx] != '{') return build;
        idx++;

        while (idx < json.Length)
        {
            SkipWhitespace(json, ref idx);
            if (idx >= json.Length || json[idx] == '}') { idx++; break; }
            if (json[idx] == ',') { idx++; continue; }

            var key = ReadString(json, ref idx);
            SkipWhitespace(json, ref idx);
            if (idx < json.Length && json[idx] == ':') idx++;

            var val = ReadInt(json, ref idx);
            switch (key)
            {
                case "s1": build.Spell1 = val; break;
                case "s2": build.Spell2 = val; break;
                case "ult": build.Ultimate = val; break;
                case "tr": build.Travel = val; break;
            }
        }

        return build;
    }

    private static string ReadString(string json, ref int idx)
    {
        SkipWhitespace(json, ref idx);
        if (idx >= json.Length || json[idx] != '"') return "";
        idx++; // skip opening "
        var start = idx;
        while (idx < json.Length && json[idx] != '"')
        {
            if (json[idx] == '\\') idx++; // skip escaped char
            idx++;
        }
        var val = json[start..idx];
        if (idx < json.Length) idx++; // skip closing "
        return val;
    }

    private static bool ReadBool(string json, ref int idx)
    {
        SkipWhitespace(json, ref idx);
        if (idx + 4 <= json.Length && json.Substring(idx, 4) == "true")
        {
            idx += 4;
            return true;
        }
        if (idx + 5 <= json.Length && json.Substring(idx, 5) == "false")
        {
            idx += 5;
            return false;
        }
        return true; // default
    }

    private static int ReadInt(string json, ref int idx)
    {
        SkipWhitespace(json, ref idx);
        var start = idx;
        if (idx < json.Length && json[idx] == '-') idx++;
        while (idx < json.Length && char.IsDigit(json[idx])) idx++;
        if (start == idx) return 0;
        return int.TryParse(json[start..idx], out var val) ? val : 0;
    }

    private static void SkipWhitespace(string json, ref int idx)
    {
        while (idx < json.Length && char.IsWhiteSpace(json[idx])) idx++;
    }
}
