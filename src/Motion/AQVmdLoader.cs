using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// VMD 读取入口。打包后直接可用，不依赖编辑器：
/// 本地路径走 File，StreamingAssets 走 UnityWebRequest（Android / WebGL 同样可用）。
/// 解析放在线程池执行，避免大文件卡主线程。
/// </summary>
public static class AQVmdLoader
{
    private static readonly Dictionary<string, AQVmdFile> Cache = new Dictionary<string, AQVmdFile>();

    /// <summary>从内存字节解析（同步）。</summary>
    public static AQVmdFile LoadFromBytes(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0)
        {
            Debug.LogError("[VMD] 字节数据为空");
            return null;
        }

        try
        {
            return AQVmdReader.Read(bytes);
        }
        catch (Exception e)
        {
            Debug.LogError("[VMD] 解析失败：" + e.Message);
            return null;
        }
    }

    /// <summary>从内存字节解析（后台线程）。</summary>
    public static Task<AQVmdFile> LoadFromBytesAsync(byte[] bytes)
    {
        return Task.Run(() => LoadFromBytes(bytes));
    }

    /// <summary>从本地文件读取（带缓存，按文件修改时间失效）。</summary>
    public static AQVmdFile LoadFromFile(string path)
    {
        string key = GetCacheKey(path);
        if (key == null)
        {
            return null;
        }

        AQVmdFile cached;
        if (Cache.TryGetValue(key, out cached))
        {
            return cached;
        }

        try
        {
            AQVmdFile file = AQVmdReader.Read(File.ReadAllBytes(path));
            Cache[key] = file;
            return file;
        }
        catch (Exception e)
        {
            Debug.LogError("[VMD] 读取失败：" + path + "，" + e.Message);
            return null;
        }
    }

    /// <summary>从本地文件读取（后台线程 + 缓存）。</summary>
    public static async Task<AQVmdFile> LoadFromFileAsync(string path)
    {
        string key = GetCacheKey(path);
        if (key == null)
        {
            return null;
        }

        AQVmdFile cached;
        if (Cache.TryGetValue(key, out cached))
        {
            return cached;
        }

        try
        {
            byte[] bytes = await Task.Run(() => File.ReadAllBytes(path));
            AQVmdFile file = await Task.Run(() => AQVmdReader.Read(bytes));
            Cache[key] = file;
            return file;
        }
        catch (Exception e)
        {
            Debug.LogError("[VMD] 读取失败：" + path + "，" + e.Message);
            return null;
        }
    }

    /// <summary>
    /// 从 StreamingAssets 读取，必须用协程（Android / WebGL 无法直接 File.ReadAllBytes）。
    /// </summary>
    public static IEnumerator LoadFromStreamingAssets(string relativePath, Action<AQVmdFile> onCompleted, Action<string> onFailed = null)
    {
        string url = Path.Combine(Application.streamingAssetsPath, relativePath);
        UnityWebRequest request = UnityWebRequest.Get(url);

        yield return request.SendWebRequest();

        bool success = request.result == UnityWebRequest.Result.Success;
        byte[] data = success ? request.downloadHandler.data : null;
        string error = request.error;
        request.Dispose();

        if (!success)
        {
            if (onFailed != null)
            {
                onFailed(error);
            }
            yield break;
        }

        AQVmdFile file = LoadFromBytes(data);
        if (file == null)
        {
            if (onFailed != null)
            {
                onFailed("解析失败");
            }
            yield break;
        }

        if (onCompleted != null)
        {
            onCompleted(file);
        }
    }

    /// <summary>清空缓存（切换模型或热更新后调用）。</summary>
    public static void ClearCache()
    {
        Cache.Clear();
    }

    private static string GetCacheKey(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError("[VMD] 文件路径为空");
            return null;
        }

        if (!File.Exists(path))
        {
            Debug.LogError("[VMD] 文件不存在：" + path);
            return null;
        }

        return path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
    }
}
