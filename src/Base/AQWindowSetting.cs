// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQWindowSetting.cs
// 功能：Windows 透明窗口（DWM）与窗口样式设置。
// 说明：依赖 Win32/DWM API，仅适用于 Windows 独立版。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// 窗口设置：负责 Unity 窗口的初始化，包括无边框、透明、尺寸适配、
/// 置顶状态读取与保存。提供窗口句柄供其他模块使用。
/// </summary>
public class AQWindowSetting : MonoBehaviour
{
    public static AQWindowSetting AQInstance;

    [Tooltip("等待有效窗口句柄的上限（秒）；不是固定延迟，拿到句柄就立即继续")]
    public float initDelay = 0.5f;

    private TaskCompletionSource<bool> _initCompletionSource = new TaskCompletionSource<bool>();
    public Task WindowInitTask => _initCompletionSource.Task;

    private const string PREFS_TOP_MOST = "WindowTopMost";

    #region Win32 API
    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out AQWinRect lpRect);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

    [DllImport("user32.dll")]
    private static extern bool EnableMenuItem(IntPtr hMenu, uint uIDEnableItem, uint uEnable);
    #endregion

    #region 窗口样式常量
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint MF_BYCOMMAND = 0x00000000;
    private const uint MF_GRAYED = 0x00000001;
    private const int SC_CLOSE = 0xF060;
    private const int SC_MINIMIZE = 0xF020;
    private const int SC_MAXIMIZE = 0xF030;
    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

    private struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }
    #endregion

    #region 界面尺寸
    /// <summary>界面尺寸档位存档键：0=×1/2，1=×1，2=×2。</summary>
    public const string SIZE_SCALE_KEY = "WindowSizeScale";

    /// <summary>界面尺寸倍数，默认档位为 ×1。</summary>
    public static readonly float[] SizeScales = { 0.5f, 1f, 2f };

    public const int DefaultSizeIndex = 1;

    /// <summary>读取已保存的界面尺寸档位。</summary>
    public static int GetSavedSizeIndex()
    {
        return Mathf.Clamp(AQAppSettings.GetInt(SIZE_SCALE_KEY, DefaultSizeIndex), 0, SizeScales.Length - 1);
    }

    /// <summary>按屏幕高度减任务栏高度得到基准边长，再乘以尺寸倍数。</summary>
    public static int ComputeWindowSize(int screenHeight, int taskbarHeight, float scale)
    {
        int baseSize = screenHeight - taskbarHeight;
        return Mathf.Max(1, Mathf.RoundToInt(baseSize * scale));
    }

    /// <summary>设置界面尺寸档位：保存到 setting.json，并在运行时立即应用。</summary>
    public void SetWindowSize(int sizeIndex)
    {
        sizeIndex = Mathf.Clamp(sizeIndex, 0, SizeScales.Length - 1);
        AQAppSettings.SetInt(SIZE_SCALE_KEY, sizeIndex);
        ApplyWindowSize(SizeScales[sizeIndex]);
    }
    #endregion

    private IntPtr _windowHandle;
    private bool _isTopMost = false;
    private bool _earlyApplied;
    private bool _transparencyApplied;

    public IntPtr GetWindowHandle() => _windowHandle;
    public bool IsTopMost => _isTopMost;

    void Awake()
    {
        if (AQInstance == null)
            AQInstance = this;
        else
        {
            Destroy(gameObject);
            return;
        }

#if !UNITY_EDITOR
        TryEarlyBorderRemoval();
#endif
    }

    void Start()
    {
        Application.runInBackground = true;
#if !UNITY_EDITOR
        StartCoroutine(InitWindowCoroutine());
#else
        _initCompletionSource.TrySetResult(true);
#endif
        if (Camera.main != null)
        {
#if UNITY_EDITOR
            // 编辑器不处理窗口透明，保持原来的白色背景方便预览
            Camera.main.backgroundColor = new Color32(1, 1, 1, 255);
#else
            // 透明窗口要求清屏色 Alpha = 0，DWM 才能按像素 Alpha 把桌面透出来
            Camera.main.backgroundColor = new Color(0f, 0f, 0f, 0f);
#endif
        }
    }

#if !UNITY_EDITOR
    /// <summary>
    /// 提前移除窗口边框和系统菜单，使窗口无边框。
    /// </summary>
    private void TryEarlyBorderRemoval()
    {
        IntPtr hWnd = GetActiveWindow();
        if (hWnd == IntPtr.Zero)
            hWnd = FindWindow(null, Application.productName);
        if (hWnd == IntPtr.Zero) return;

        _windowHandle = hWnd;

        int style = GetWindowLong(hWnd, GWL_STYLE);
        style &= ~(WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
        style |= WS_POPUP | WS_VISIBLE;
        SetWindowLong(hWnd, GWL_STYLE, style);

        SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        IntPtr hMenu = GetSystemMenu(hWnd, false);
        if (hMenu != IntPtr.Zero)
        {
            EnableMenuItem(hMenu, SC_CLOSE, MF_BYCOMMAND | MF_GRAYED);
            EnableMenuItem(hMenu, SC_MINIMIZE, MF_BYCOMMAND | MF_GRAYED);
            EnableMenuItem(hMenu, SC_MAXIMIZE, MF_BYCOMMAND | MF_GRAYED);
        }

        _earlyApplied = true;
    }
#endif

    private IEnumerator InitWindowCoroutine()
    {
#if !UNITY_EDITOR
        if (!_earlyApplied) TryEarlyBorderRemoval();
        yield return null;
        TryEarlyBorderRemoval();

        // 启动阶段窗口可能还没激活，GetActiveWindow 会返回 0；
        // 这里最多等待 initDelay 秒，拿到有效句柄后立即设置透明
        float waited = 0f;
        float timeout = Mathf.Max(0.1f, initDelay);
        while (waited < timeout && ResolveWindowHandle() == IntPtr.Zero)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        _windowHandle = ResolveWindowHandle();
        if (_windowHandle == IntPtr.Zero)
        {
            Debug.LogWarning("[AQWindowSetting] 未获取到窗口句柄，跳过透明设置");
            _initCompletionSource.TrySetResult(false);
            yield break;
        }

        // 透明设置偶尔会被 DWM/窗口状态影响，验证失败时短暂重试
        _transparencyApplied = false;
        for (int attempt = 0; attempt < 6 && !_transparencyApplied; attempt++)
        {
            if (attempt > 0)
                yield return new WaitForSecondsRealtime(0.25f);
            _transparencyApplied = ApplyTransparency(_windowHandle, true);
        }

        StartCoroutine(TransparencyWatchdog());
#endif

        yield return new WaitForEndOfFrame();

        ApplyWindowSize(SizeScales[GetSavedSizeIndex()]);

        bool savedTopMost = AQAppSettings.GetBool(PREFS_TOP_MOST, false);
        SetTopMost(savedTopMost);

        _initCompletionSource.TrySetResult(true);
    }

    /// <summary>优先取当前激活窗口，其次复用缓存句柄，最后按窗口标题查找。</summary>
    private IntPtr ResolveWindowHandle()
    {
        IntPtr hWnd = GetActiveWindow();
        if (hWnd != IntPtr.Zero)
            return hWnd;

        if (_windowHandle != IntPtr.Zero)
            return _windowHandle;

        return FindWindow(null, Application.productName);
    }

    /// <summary>启动后几秒内持续补设透明，覆盖启动视频/焦点变化/DWM 合成延迟等情况。</summary>
    private IEnumerator TransparencyWatchdog()
    {
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            if (_windowHandle == IntPtr.Zero)
                continue;

            _transparencyApplied = ApplyTransparency(_windowHandle, false);
        }

        if (!_transparencyApplied)
        {
            int exStyle = GetWindowLong(_windowHandle, GWL_EXSTYLE);
            Debug.LogWarning("[AQWindowSetting] 透明仍未生效: handle=" + _windowHandle
                             + ", layered=" + ((exStyle & WS_EX_LAYERED) != 0));
        }
    }

    /// <summary>应用分层窗口与 DWM 玻璃帧，并验证分层样式是否生效。</summary>
    private bool ApplyTransparency(IntPtr hWnd, bool logWarning)
    {
        SetWindowLong(hWnd, GWL_STYLE, WS_POPUP | WS_VISIBLE);

        int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
        SetWindowLong(hWnd, GWL_EXSTYLE, exStyle | WS_EX_LAYERED);

        MARGINS margins = new MARGINS
        {
            cxLeftWidth = -1,
            cxRightWidth = -1,
            cyTopHeight = -1,
            cyBottomHeight = -1
        };
        int dwmResult = DwmExtendFrameIntoClientArea(hWnd, ref margins);

        // 关闭 Win11 圆角，避免透明区域边缘被裁成圆角
        int cornerPreference = DWMWCP_DONOTROUND;
        DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPreference, sizeof(int));

        bool layered = (GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_LAYERED) != 0;
        bool ok = layered && dwmResult == 0;
        if (!ok && logWarning)
            Debug.LogWarning("[AQWindowSetting] 透明设置未生效: layered=" + layered + ", dwm=" + dwmResult);

        return ok;
    }

    /// <summary>
    /// 按当前界面尺寸档位调整窗口：以屏幕高减任务栏高为基准边长，保持顶部居中。
    /// 编辑器内只保存设置，不操作窗口。
    /// </summary>
    private void ApplyWindowSize(float scale)
    {
#if !UNITY_EDITOR
        IntPtr handle = _windowHandle != IntPtr.Zero ? _windowHandle : GetActiveWindow();
        if (handle == IntPtr.Zero)
            return;

        int screenW = GetSystemMetrics(0);
        int screenH = GetSystemMetrics(1);
        int winSize = ComputeWindowSize(screenH, GetTaskBarHeight(), scale);
        int winX = screenW / 2 - winSize / 2;

        SetWindowPos(handle, IntPtr.Zero, winX, 0, winSize, winSize, SWP_NOACTIVATE);
#endif
    }

    /// <summary>取任务栏高度；任务栏不存在时返回 0。</summary>
    private int GetTaskBarHeight()
    {
        IntPtr taskBar = FindWindow("Shell_TrayWnd", null);
        if (taskBar == IntPtr.Zero)
            return 0;
        if (!GetWindowRect(taskBar, out AQWinRect taskRect))
            return 0;
        return taskRect.Bottom - taskRect.Top;
    }

    /// <summary>
    /// 设置窗口置顶状态，并保存到 setting.json。
    /// </summary>
    public void SetTopMost(bool enable)
    {
        _isTopMost = enable;
        AQAppSettings.SetBool(PREFS_TOP_MOST, enable);

#if UNITY_EDITOR
        // 编辑器里不操作窗口句柄，避免把 Unity 编辑器本身设成置顶
        return;
#else
        if (AQWindowTaskBarHide.AQInstance != null)
            AQWindowTaskBarHide.AQInstance.SetTopMost(enable);
        else
            SetTopMostInternal(enable);
#endif
    }

    private void SetTopMostInternal(bool enable)
    {
        if (_windowHandle == IntPtr.Zero) return;

        if (enable)
        {
            int exStyle = GetWindowLong(_windowHandle, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOPMOST) == 0)
                SetWindowLong(_windowHandle, GWL_EXSTYLE, exStyle | WS_EX_TOPMOST);
            SetWindowPos(_windowHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
        else
        {
            int exStyle = GetWindowLong(_windowHandle, GWL_EXSTYLE);
            if ((exStyle & WS_EX_TOPMOST) != 0)
                SetWindowLong(_windowHandle, GWL_EXSTYLE, exStyle & ~WS_EX_TOPMOST);
            SetWindowPos(_windowHandle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }
}