// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQWindowsTrayManager.cs
// 功能：Windows 系统托盘图标、右键菜单、显示/恢复窗口与退出。
// 说明：依赖 Win32 Shell API，仅适用于 Windows 独立版。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using UnityEngine;
using System;
using System.Runtime.InteropServices;

/// <summary>
/// Windows 系统托盘管理器：创建托盘图标、右键菜单，处理托盘点击事件，
/// 支持显示窗口、复位窗口位置、退出程序、最小化到托盘。
/// 窗口隐藏（沉浸模式）时自动进入低占用状态，重新显示时恢复。
/// </summary>
public class AQWindowsTrayManager : MonoBehaviour
{
    [Header("托盘悬浮提示文字")]
    public string trayTipText = "Toppeting";

    [Header("托盘图标文件名（StreamingAssets 下）")]
    public string trayIconFileName = "Toppeting32px.ico";

    [Header("窗口可见性检测间隔（秒）")]
    [SerializeField] private float windowStateCheckInterval = 0.5f;

    [SerializeField] private AQQuitButton quitButton;

    private IntPtr _mainWindowHandle;
    private const int WM_TRAYMESSAGE = 0x0400 + 2001;
    private IntPtr _oldWndProc = IntPtr.Zero;
    private IntPtr _trayMenuHandle = IntPtr.Zero;
    private readonly uint _trayIconId = 0x1001;
    private bool _isTrayCreated = false;
    private IntPtr _customTrayHIcon = IntPtr.Zero;

    private float _windowStateTimer;

    // 窗口消息委托，必须持有引用避免 GC 回收
    private WndProcDelegate _messageDelegate;
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    // IL2CPP 要求交给原生代码的回调必须是静态方法，通过静态实例转发
    private static AQWindowsTrayManager _instance;

    #region Win32 常量定义
    private const int SW_HIDE = 0;
    private const int SW_SHOW = 5;
    private const int WM_RBUTTONUP = 0x0205;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_COMMAND = 0x0111;
    private const uint WM_NULL = 0x0000;

    private const uint NIM_ADD = 0x00;
    private const uint NIM_DELETE = 0x02;
    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;

    private const int GWLP_WNDPROC = -4;
    private const uint MF_STRING = 0x0000;
    private const uint MF_SEPARATOR = 0x0800;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_BOTTOMALIGN = 0x0020;
    private const uint SWP_NOACTIVATE = 0x0010;

    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x00000010;
    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    #endregion

    void Awake()
    {
        // 子角色进程不创建托盘图标，避免多个托盘图标互相干扰
        if (AQCloneRuntime.IsClone)
        {
            enabled = false;
            return;
        }

        DontDestroyOnLoad(gameObject);
        _instance = this;
        _mainWindowHandle = GetActiveWindow();

        BuildTrayContextMenu();
        CreateTrayNotifyIcon();

#if !UNITY_EDITOR
        _messageDelegate = WindowMessageProc;
        IntPtr procPtr = Marshal.GetFunctionPointerForDelegate(_messageDelegate);
        _oldWndProc = SetWindowLongPtr(_mainWindowHandle, GWLP_WNDPROC, procPtr);
#endif
    }

    /// <summary>
    /// UI 按钮调用：最小化窗口到托盘（沉浸模式）。
    /// </summary>
    public void MinimizeToTray()
    {
        if (_mainWindowHandle == IntPtr.Zero && AQWindowSetting.AQInstance != null)
            _mainWindowHandle = AQWindowSetting.AQInstance.GetWindowHandle();
        if (_mainWindowHandle == IntPtr.Zero)
            return;

        ShowWindow(_mainWindowHandle, SW_HIDE);
        AQPerformanceMode.SetImmersive(true);
    }

    private void RestoreMainWindow()
    {
        AQPerformanceMode.SetImmersive(false);
        ShowWindow(_mainWindowHandle, SW_SHOW);
        SetForegroundWindow(_mainWindowHandle);
    }

    private void Update()
    {
        if (Application.isEditor)
            return;

        if (_mainWindowHandle == IntPtr.Zero)
        {
            _mainWindowHandle = AQWindowSetting.AQInstance != null
                ? AQWindowSetting.AQInstance.GetWindowHandle()
                : IntPtr.Zero;
            if (_mainWindowHandle == IntPtr.Zero)
                return;
        }

        // 兜底检测：Win+D、系统最小化等非托盘路径也会进入低占用状态
        _windowStateTimer += Time.unscaledDeltaTime;
        if (_windowStateTimer < Mathf.Max(0.1f, windowStateCheckInterval))
            return;

        _windowStateTimer = 0f;
        bool hidden = !IsWindowVisible(_mainWindowHandle) || IsIconic(_mainWindowHandle);
        AQPerformanceMode.SetImmersive(hidden);
    }

    private void OpenMenuUI()
    {
        AQRoleRightClickMenu menu = AQRoleRightClickMenu.Instance;
        if (menu != null)
            menu.OpenMainMenu();
    }

    private void ResetWindowPosition()
    {
        if (Application.isEditor)
            return;

        if (_mainWindowHandle == IntPtr.Zero)
            return;

        // 窗口隐藏，直接跳过执行
        if (!IsWindowVisible(_mainWindowHandle))
            return;

        int screenW = GetSystemMetrics(0);
        int screenH = GetSystemMetrics(1);
        IntPtr taskBar = FindWindow("Shell_TrayWnd", null);
        GetWindowRect(taskBar, out AQWinRect taskRect);
        int taskBarHeight = taskRect.Bottom - taskRect.Top;

        int winSize = AQWindowSetting.ComputeWindowSize(screenH, taskBarHeight,
            AQWindowSetting.SizeScales[AQWindowSetting.GetSavedSizeIndex()]);
        int winX = screenW / 2 - winSize / 2;
        int winY = 0;

        SetWindowPos(_mainWindowHandle, IntPtr.Zero, winX, winY, winSize, winSize, SWP_NOACTIVATE);
    }

    private void CreateTrayNotifyIcon()
    {
        NOTIFYICONDATAW nid = new NOTIFYICONDATAW();
        nid.cbSize = Marshal.SizeOf(nid);
        nid.hWnd = _mainWindowHandle;
        nid.uID = _trayIconId;
        nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        nid.uCallbackMessage = WM_TRAYMESSAGE;
        nid.szTip = trayTipText;
        nid.hIcon = LoadTrayIcon();
        _isTrayCreated = Shell_NotifyIconW(NIM_ADD, ref nid);
    }

    private IntPtr LoadTrayIcon()
    {
        string iconPath = System.IO.Path.Combine(Application.streamingAssetsPath, trayIconFileName);

        if (System.IO.File.Exists(iconPath))
        {
            int cx = GetSystemMetrics(SM_CXSMICON);
            int cy = GetSystemMetrics(SM_CYSMICON);

            IntPtr hIcon = LoadImage(
                IntPtr.Zero,
                iconPath,
                IMAGE_ICON,
                cx,
                cy,
                LR_LOADFROMFILE
            );

            if (hIcon != IntPtr.Zero)
            {
                _customTrayHIcon = hIcon;
                return hIcon;
            }
        }

        // 没找到自定义图标就回退系统默认图标
        return LoadIcon(IntPtr.Zero, (IntPtr)32512);
    }

    private void BuildTrayContextMenu()
    {
        _trayMenuHandle = CreatePopupMenu();
        AppendMenu(_trayMenuHandle, MF_STRING, 1001, "显示窗口");
        AppendMenu(_trayMenuHandle, MF_STRING, 1004, "打开菜单界面");
        AppendMenu(_trayMenuHandle, MF_SEPARATOR, 0, null);
        AppendMenu(_trayMenuHandle, MF_STRING, 1003, "复位角色位置");
        AppendMenu(_trayMenuHandle, MF_SEPARATOR, 0, null);
        AppendMenu(_trayMenuHandle, MF_STRING, 1002, "退出程序");
    }

    private void PopupTrayMenu()
    {
        // 托盘菜单必须先置前台再弹出，否则菜单不会随点击消失，表现为整个程序卡死
        SetForegroundWindow(_mainWindowHandle);
        GetCursorPos(out AQWinPoint cursor);
        TrackPopupMenu(_trayMenuHandle, TPM_RIGHTBUTTON | TPM_BOTTOMALIGN, cursor.X, cursor.Y, 0, _mainWindowHandle, IntPtr.Zero);
        PostMessage(_mainWindowHandle, WM_NULL, IntPtr.Zero, IntPtr.Zero);
    }

    // 供 Windows 调用的窗口过程必须是静态方法（IL2CPP 不支持把实例方法交给原生代码）
    [AOT.MonoPInvokeCallback(typeof(WndProcDelegate))]
    private static IntPtr WindowMessageProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        AQWindowsTrayManager self = _instance;
        if (self == null)
            return IntPtr.Zero;

        return self.HandleMessage(hWnd, msg, wParam, lParam);
    }

    private IntPtr HandleMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_TRAYMESSAGE)
        {
            uint mouseMsg = (uint)lParam;
            switch (mouseMsg)
            {
                case WM_LBUTTONDBLCLK:
                    RestoreMainWindow();
                    break;
                case WM_RBUTTONUP:
                    PopupTrayMenu();
                    break;
            }
            return IntPtr.Zero;
        }

        if (msg == WM_COMMAND)
        {
            uint menuId = (uint)wParam;
            switch (menuId)
            {
                case 1001:
                    RestoreMainWindow();
                    break;
                case 1004:
                    RestoreMainWindow();
                    OpenMenuUI();
                    break;
                case 1003:
                    ResetWindowPosition();
                    break;
                case 1002:
                    if (quitButton != null)
                    {
                        quitButton.QuitGame();
                    }
                    else
                    {
                        Application.Quit();
                    }
                    break;
            }
            return IntPtr.Zero;
        }

        return CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    void OnDestroy()
    {
        if (_isTrayCreated)
        {
            NOTIFYICONDATAW nid = new NOTIFYICONDATAW();
            nid.cbSize = Marshal.SizeOf(nid);
            nid.hWnd = _mainWindowHandle;
            nid.uID = _trayIconId;
            Shell_NotifyIconW(NIM_DELETE, ref nid);
        }

        if (_customTrayHIcon != IntPtr.Zero)
        {
            DestroyIcon(_customTrayHIcon);
            _customTrayHIcon = IntPtr.Zero;
        }

#if !UNITY_EDITOR
        if (_oldWndProc != IntPtr.Zero)
            SetWindowLongPtr(_mainWindowHandle, GWLP_WNDPROC, _oldWndProc);
#endif

        if (_trayMenuHandle != IntPtr.Zero)
            DestroyMenu(_trayMenuHandle);

#if !UNITY_EDITOR
        // 清空委托引用
        _messageDelegate = null;
#endif

        if (_instance == this)
            _instance = null;
    }

    #region Win32 结构体与外部 API
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out AQWinRect lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProc(IntPtr lpPrevWndFunc, IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, uint uIDNewItem, string lpNewItem);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out AQWinPoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(
        IntPtr hInst,
        string lpszName,
        uint uType,
        int cxDesired,
        int cyDesired,
        uint fuLoad
    );

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
    #endregion
}