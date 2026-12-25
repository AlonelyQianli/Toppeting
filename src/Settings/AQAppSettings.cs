// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQAppSettings.cs
// 功能：轻量级 setting.json 读写，负责设置的加载、缓存、保存与静默写入。
// 说明：仅依赖 .NET 与 Unity，无第三方依赖，可作为独立配置模块参考。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// 应用设置存储：统一读写 AQAppPaths.DataRoot/setting.json，替代 PlayerPrefs。
/// 主进程首次运行且 setting.json 不存在时，会尝试把旧 PlayerPrefs 中已存在的键迁移过来；
/// 子角色进程使用独立目录，始终以空配置启动，不读取主进程数据。
/// </summary>
public static class AQAppSettings
{
    private const string FileName = "setting.json";

    private static JObject _data;
    private static bool _loaded;

    /// <summary>设置文件完整路径。</summary>
    public static string FilePath => Path.Combine(AQAppPaths.DataRoot, FileName);

    private static JObject Data
    {
        get
        {
            EnsureLoaded();
            return _data;
        }
    }

    public static int GetInt(string key, int defaultValue = 0)
    {
        JToken token = Data[key];
        if (token == null || token.Type == JTokenType.Null)
            return defaultValue;

        try
        {
            switch (token.Type)
            {
                case JTokenType.Integer:
                    return token.Value<int>();
                case JTokenType.Float:
                    return Mathf.RoundToInt(token.Value<float>());
                case JTokenType.Boolean:
                    return token.Value<bool>() ? 1 : 0;
                case JTokenType.String:
                    return int.TryParse(token.Value<string>(), out int parsed) ? parsed : defaultValue;
                default:
                    return defaultValue;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[AQAppSettings] 读取 {key} 失败：{e.Message}");
            return defaultValue;
        }
    }

    public static float GetFloat(string key, float defaultValue = 0f)
    {
        JToken token = Data[key];
        if (token == null || token.Type == JTokenType.Null)
            return defaultValue;

        try
        {
            switch (token.Type)
            {
                case JTokenType.Float:
                case JTokenType.Integer:
                    return token.Value<float>();
                case JTokenType.Boolean:
                    return token.Value<bool>() ? 1f : 0f;
                case JTokenType.String:
                    return float.TryParse(token.Value<string>(), out float parsed) ? parsed : defaultValue;
                default:
                    return defaultValue;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[AQAppSettings] 读取 {key} 失败：{e.Message}");
            return defaultValue;
        }
    }

    public static string GetString(string key, string defaultValue = "")
    {
        JToken token = Data[key];
        if (token == null || token.Type == JTokenType.Null)
            return defaultValue;

        return token.Type == JTokenType.String ? token.Value<string>() : token.ToString();
    }

    public static bool GetBool(string key, bool defaultValue = false)
    {
        return GetInt(key, defaultValue ? 1 : 0) == 1;
    }

    public static void SetInt(string key, int value)
    {
        Data[key] = value;
        Save();
    }

    public static void SetFloat(string key, float value)
    {
        Data[key] = value;
        Save();
    }

    /// <summary>只更新内存值，不立即写文件；拖动滑杆时使用，松手后再统一 Save。</summary>
    public static void SetIntSilent(string key, int value)
    {
        Data[key] = value;
    }

    public static void SetFloatSilent(string key, float value)
    {
        Data[key] = value;
    }

    public static void SetString(string key, string value)
    {
        Data[key] = value ?? string.Empty;
        Save();
    }

    public static void SetBool(string key, bool value)
    {
        SetInt(key, value ? 1 : 0);
    }

    /// <summary>立即把内存中的设置写入 setting.json。</summary>
    public static void Save()
    {
        EnsureLoaded();

        try
        {
            string path = FilePath;
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string json = _data.ToString(Formatting.Indented);
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));

            if (File.Exists(path))
                File.Delete(path);
            File.Move(tempPath, path);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[AQAppSettings] 保存设置失败：{e.Message}");
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded)
            return;

        _loaded = true;

        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    _data = new JObject();
                    return;
                }

                try
                {
                    _data = JObject.Parse(json);
                }
                catch
                {
                    // 文件损坏时保留备份，避免直接覆盖用户数据
                    File.Copy(FilePath, FilePath + ".bak", true);
                    _data = new JObject();
                }

                return;
            }

            _data = new JObject();

            // 独立数据目录（子角色）保持全新状态，不迁移主进程的旧设置
            if (!AQAppPaths.IsOverridden)
                MigrateFromPlayerPrefs();

            Save();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[AQAppSettings] 读取设置失败：{e.Message}");
            _data = new JObject();
        }
    }

    /// <summary>一次性把旧 PlayerPrefs 中已存在的键迁移到 setting.json。</summary>
    private static void MigrateFromPlayerPrefs()
    {
        string[] intKeys =
        {
            "ModelPoolSize",
            "VmdLoopSingle",
            "VmdLoopList",
            "VolumeDance_Toggle",
            "HeadFollowEnable",
            "FrameRate",
            "SitDetector_Enabled",
            "HandFollowEnable",
            "WindowTopMost"
        };

        string[] floatKeys =
        {
            "VolumeDance_Threshold",
            "SitDetector_SeatYOffset",
            "CameraOrthoSize"
        };

        string[] stringKeys =
        {
            "VolumeDance_Motion"
        };

        foreach (string key in intKeys)
        {
            if (PlayerPrefs.HasKey(key))
                _data[key] = PlayerPrefs.GetInt(key);
        }

        foreach (string key in floatKeys)
        {
            if (PlayerPrefs.HasKey(key))
                _data[key] = PlayerPrefs.GetFloat(key);
        }

        foreach (string key in stringKeys)
        {
            if (PlayerPrefs.HasKey(key))
                _data[key] = PlayerPrefs.GetString(key);
        }

        if (_data.Count == 0)
            return;

        foreach (string key in intKeys)
            PlayerPrefs.DeleteKey(key);
        foreach (string key in floatKeys)
            PlayerPrefs.DeleteKey(key);
        foreach (string key in stringKeys)
            PlayerPrefs.DeleteKey(key);
        PlayerPrefs.Save();
    }
}
