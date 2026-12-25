using System.Runtime.InteropServices;

/// <summary>
/// Windows 原生互操作结构统一定义。
/// 窗口拖拽、置顶、任务栏吸附、边缘隐藏等脚本共用，避免每个脚本重复声明 POINT / RECT。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AQWinPoint
{
    public int X;
    public int Y;
}

/// <summary>Win32 RECT：屏幕坐标系下的左、上、右、下边界。</summary>
[StructLayout(LayoutKind.Sequential)]
public struct AQWinRect
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}
