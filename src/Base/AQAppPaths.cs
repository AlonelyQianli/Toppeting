// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQAppPaths.cs
// 功能：统一管理程序的数据目录、缓存目录等路径。
// 说明：仅依赖 Unity API，无第三方依赖。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using System.IO;
using UnityEngine;

/// <summary>
/// 应用数据根目录：主进程使用 Unity 默认的 persistentDataPath，
/// 子进程启动时会被重定向到 Clone/instance_N，保证各进程的配置与缓存互不污染。
/// </summary>
public static class AQAppPaths
{
    private static string _overrideRoot;

    /// <summary>当前进程实际使用的数据根目录。</summary>
    public static string DataRoot
    {
        get
        {
            if (!string.IsNullOrEmpty(_overrideRoot))
                return _overrideRoot;
            return Application.persistentDataPath;
        }
    }

    /// <summary>是否已经被重定向（子进程模式）。</summary>
    public static bool IsOverridden => !string.IsNullOrEmpty(_overrideRoot);

    /// <summary>设置数据根目录（只应由子进程启动流程调用）。</summary>
    public static void SetDataRoot(string path)
    {
        if (string.IsNullOrEmpty(path))
            return;

        _overrideRoot = Path.GetFullPath(path);
        Directory.CreateDirectory(_overrideRoot);
    }
}
