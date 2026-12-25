// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQWindowClickThrough.cs
// 功能：Windows 像素级点击穿透：UI 可点击，透明区域（或开启穿透时的角色）让点击落到下层窗口。
// 说明：依赖 Win32 API、UGUI EventSystem 与项目内的窗口/模型管理脚本，按需裁剪。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 像素级点击穿透：鼠标落在角色像素或 UI 上时窗口正常接收点击，
/// 其余透明区域的点击交给桌面/下层窗口（WS_EX_TRANSPARENT）。
/// 仅处理 Windows 播放器；编辑器内不操作窗口，保持原样。
/// </summary>
public class AQWindowClickThrough : MonoBehaviour
{
    /// <summary>设置文件中保存该开关的键名，默认关闭（保持角色可点击）。</summary>
    public const string SettingKey = "MouseClickThrough";

    public static AQWindowClickThrough Instance { get; private set; }

    [Header("像素检测")]
    [Tooltip("角色遮罩渲染使用的 Layer，默认 31（AQHitMask）")]
    public int maskLayer = 31;
    [Tooltip("遮罩渲染分辨率，越大鼠标判定越精确")]
    public int maskResolution = 512;
    [Tooltip("鼠标移动时的检测间隔（秒），0 表示每帧检测")]
    public float sampleInterval = 0f;
    [Tooltip("鼠标静止时的检测间隔（秒）")]
    public float idleSampleInterval = 0.2f;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;
    private const int VK_MBUTTON = 0x04;

    #region Win32
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out AQWinPoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(IntPtr hWnd, ref AQWinPoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out AQWinRect lpRect);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);
    #endregion

    private IntPtr _windowHandle;
    private Camera _maskCamera;
    private RenderTexture _maskTarget;
    private PointerEventData _pointerData;
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>();
    private bool _clickThrough;
    private bool _enabled = true;
    private bool _hasState;
    private float _nextSampleTime;
    private float _nextLayerRefreshTime;
    private Vector2 _lastSamplePosition = new Vector2(-1000f, -1000f);
    private bool _readbackPending;
    private bool _lastPixelHit;
    private Texture2D _pixelReader;
    private Renderer[] _modelRenderers;
    private Rect _modelScreenRect;
    private float _nextBoundsRefreshTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!Application.isPlaying || Application.isEditor)
            return;

        GameObject go = new GameObject("AQWindowClickThrough");
        DontDestroyOnLoad(go);
        go.AddComponent<AQWindowClickThrough>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _enabled = AQAppSettings.GetBool(SettingKey, false);

        _maskTarget = new RenderTexture(maskResolution, maskResolution, 16, RenderTextureFormat.ARGB32);
        _maskTarget.Create();
        _pixelReader = new Texture2D(1, 1, TextureFormat.RGBA32, false);

        BuildMaskCamera();
        AQModelImportManager.OnModelChanged += OnModelChanged;
    }

    private void Start()
    {
        RefreshModelLayer();
    }

    private void OnDestroy()
    {
        AQModelImportManager.OnModelChanged -= OnModelChanged;

        // 退出时恢复窗口可点击，避免窗口一直处于穿透状态
        if (_windowHandle != IntPtr.Zero)
            SetClickThrough(false);

        if (_maskTarget != null)
        {
            _maskTarget.Release();
            Destroy(_maskTarget);
        }

        if (_pixelReader != null)
            Destroy(_pixelReader);

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        AQWindowSetting setting = AQWindowSetting.AQInstance;
        if (setting == null)
            return;

        if (_windowHandle == IntPtr.Zero)
            _windowHandle = setting.GetWindowHandle();
        if (_windowHandle == IntPtr.Zero)
            return;

        // 窗口隐藏（沉浸模式）时跳过命中检测，避免无效的遮挡渲染与射线检测
        if (!Application.isEditor && !IsWindowVisible(_windowHandle))
            return;

        bool keepClickable = (AQWindowDragTool.AQInstance != null && AQWindowDragTool.AQInstance.isDragging)
            || AQFreedomCamera.IsFreeModeActive
            || Cursor.lockState != CursorLockMode.None;

        // 拖拽窗口、自由视角或锁定鼠标时必须保持可点击；
        // 普通模式下按住鼠标也保持可点击，穿透模式则让按键继续传给下层窗口
        if (keepClickable || (!_enabled && IsMousePressed()))
        {
            SetClickThrough(false);
            return;
        }

        float now = Time.unscaledTime;
        if (now >= _nextLayerRefreshTime)
        {
            _nextLayerRefreshTime = now + 0.5f;
            RefreshModelLayer();
        }

        if (!GetCursorPos(out AQWinPoint point))
            return;

        ScreenToClient(_windowHandle, ref point);
        if (!GetClientRect(_windowHandle, out AQWinRect clientRect))
            return;

        int clientWidth = clientRect.Right - clientRect.Left;
        int clientHeight = clientRect.Bottom - clientRect.Top;
        if (clientWidth <= 0 || clientHeight <= 0)
            return;

        // 用客户区尺寸换算到 Unity 屏幕坐标，避免 DPI 缩放导致偏移
        int mouseX = Mathf.RoundToInt(point.X / (float)clientWidth * Screen.width);
        int mouseY = Mathf.RoundToInt((clientHeight - point.Y) / (float)clientHeight * Screen.height);

        if (mouseX < 0 || mouseY < 0 || mouseX >= Screen.width || mouseY >= Screen.height)
        {
            SetClickThrough(true);
            return;
        }

        // 鼠标移动时每帧检测，静止时才降低频率
        Vector2 mousePosition = new Vector2(mouseX, mouseY);
        bool moved = (mousePosition - _lastSamplePosition).sqrMagnitude >= 1f;
        if (!moved && now < _nextSampleTime)
            return;

        _nextSampleTime = now + (moved ? Mathf.Max(0f, sampleInterval) : Mathf.Max(0.02f, idleSampleInterval));
        _lastSamplePosition = mousePosition;

        bool overUI = IsOverUI(new Vector2(mouseX, mouseY));
        if (_enabled)
        {
            // 鼠标穿透：除界面外的区域（含角色本身）都让点击落到下层窗口
            SetClickThrough(!overUI);
            return;
        }

        bool overModel = !overUI && IsOverModelPixel(mouseX, mouseY, false);
        SetClickThrough(!(overUI || overModel));
    }

    #region 命中检测

    /// <summary>鼠标是否落在任意可接收射线的 UI 上。</summary>
    private bool IsOverUI(Vector2 screenPosition)
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
            return false;

        if (_pointerData == null)
            _pointerData = new PointerEventData(eventSystem);

        _pointerData.position = screenPosition;
        _raycastResults.Clear();
        eventSystem.RaycastAll(_pointerData, _raycastResults);
        return _raycastResults.Count > 0;
    }

    /// <summary>
    /// 按像素判断鼠标是否落在角色可见区域。
    /// synchronous 为 true 时同步读取当前帧像素（用于点击判定），
    /// 否则异步回读（用于更新窗口穿透样式，避免每帧阻塞 GPU）。
    /// </summary>
    private bool IsOverModelPixel(int screenX, int screenY, bool synchronous)
    {
        if (_maskCamera == null || _maskTarget == null || _pixelReader == null)
            return false;

        // 每帧刷新包围盒，避免角色移动后预判区域过期
        RefreshModelBounds();

        // 先做屏幕包围盒预判，鼠标离角色很远时直接跳过遮罩渲染
        if (_modelScreenRect.width > 0f && _modelScreenRect.height > 0f)
        {
            Rect probeRect = new Rect(
                _modelScreenRect.x - 4f,
                _modelScreenRect.y - 4f,
                _modelScreenRect.width + 8f,
                _modelScreenRect.height + 8f);
            if (!probeRect.Contains(new Vector2(screenX, screenY)))
            {
                _lastPixelHit = false;
                return false;
            }
        }

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return false;

        Transform camTransform = _maskCamera.transform;
        camTransform.SetPositionAndRotation(mainCamera.transform.position, mainCamera.transform.rotation);
        _maskCamera.aspect = mainCamera.aspect;
        _maskCamera.fieldOfView = mainCamera.fieldOfView;
        _maskCamera.nearClipPlane = mainCamera.nearClipPlane;
        _maskCamera.farClipPlane = mainCamera.farClipPlane;
        _maskCamera.orthographic = mainCamera.orthographic;
        _maskCamera.orthographicSize = mainCamera.orthographicSize;
        _maskCamera.targetTexture = _maskTarget;

        _maskCamera.Render();

        int pixelX = Mathf.Clamp(Mathf.FloorToInt(screenX / (float)Screen.width * maskResolution), 0, maskResolution - 1);
        int pixelY = Mathf.Clamp(Mathf.FloorToInt(screenY / (float)Screen.height * maskResolution), 0, maskResolution - 1);

        if (!synchronous)
        {
            // 异步回读，只用于更新窗口样式，允许一帧延迟
            if (!_readbackPending)
            {
                _readbackPending = true;
                AsyncGPUReadback.Request(_maskTarget, 0, pixelX, 1, pixelY, 1, 0, 1, TextureFormat.RGBA32, OnMaskReadback);
            }

            return _lastPixelHit;
        }

        // 点击判定必须使用当前帧的真实像素，避免快速点击用到过期结果
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = _maskTarget;
        _pixelReader.ReadPixels(new Rect(pixelX, pixelY, 1, 1), 0, 0, false);
        _pixelReader.Apply(false, false);
        RenderTexture.active = previous;

        Color32 pixel = _pixelReader.GetPixel(0, 0);
        _lastPixelHit = pixel.a > 12 || pixel.r + pixel.g + pixel.b > 12;
        return _lastPixelHit;
    }

    private void OnMaskReadback(AsyncGPUReadbackRequest request)
    {
        _readbackPending = false;
        if (request.hasError)
            return;

        var data = request.GetData<Color32>();
        if (data.Length < 1)
            return;

        Color32 pixel = data[0];
        _lastPixelHit = pixel.a > 12 || pixel.r + pixel.g + pixel.b > 12;
    }

    /// <summary>同步判断鼠标当前是否落在角色像素上，供点击入口做二次校验。</summary>
    public bool IsPointerOverCharacter()
    {
        if (_maskCamera == null)
            return false;

        if (_windowHandle == IntPtr.Zero && AQWindowSetting.AQInstance != null)
            _windowHandle = AQWindowSetting.AQInstance.GetWindowHandle();
        if (_windowHandle == IntPtr.Zero)
        {
#if UNITY_EDITOR
            // 编辑器里没有真实窗口句柄，直接用 Game 视图鼠标坐标做像素判定
            return IsOverModelPixel(Mathf.RoundToInt(Input.mousePosition.x), Mathf.RoundToInt(Input.mousePosition.y), true);
#else
            return false;
#endif
        }

        if (!GetCursorPos(out AQWinPoint point))
            return false;

        ScreenToClient(_windowHandle, ref point);
        if (!GetClientRect(_windowHandle, out AQWinRect clientRect))
            return false;

        int clientWidth = clientRect.Right - clientRect.Left;
        int clientHeight = clientRect.Bottom - clientRect.Top;
        if (clientWidth <= 0 || clientHeight <= 0)
            return false;

        int mouseX = Mathf.RoundToInt(point.X / (float)clientWidth * Screen.width);
        int mouseY = Mathf.RoundToInt((clientHeight - point.Y) / (float)clientHeight * Screen.height);
        if (mouseX < 0 || mouseY < 0 || mouseX >= Screen.width || mouseY >= Screen.height)
            return false;

        return IsOverModelPixel(mouseX, mouseY, true);
    }

    private static bool IsMousePressed()
    {
        return (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0
            || (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0
            || (GetAsyncKeyState(VK_MBUTTON) & 0x8000) != 0;
    }

    #endregion

    #region 角色遮罩

    private void BuildMaskCamera()
    {
        GameObject camObject = new GameObject("AQClickMaskCamera");
        camObject.transform.SetParent(transform, false);

        _maskCamera = camObject.AddComponent<Camera>();
        _maskCamera.enabled = false;
        _maskCamera.clearFlags = CameraClearFlags.SolidColor;
        _maskCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        _maskCamera.cullingMask = 1 << maskLayer;
        _maskCamera.allowHDR = false;
        _maskCamera.allowMSAA = false;
        _maskCamera.useOcclusionCulling = false;

        UniversalAdditionalCameraData data = _maskCamera.GetUniversalAdditionalCameraData();
        data.renderShadows = false;
        data.renderPostProcessing = false;
        data.requiresDepthTexture = false;
        data.requiresColorTexture = false;
    }

    private void OnModelChanged(AQModelBoneReferences boneRefs)
    {
        RefreshModelLayer();
    }

    /// <summary>把当前模型的渲染器放到遮罩 Layer，供像素检测相机单独渲染。</summary>
    private void RefreshModelLayer()
    {
        AQModelImportManager manager = AQModelImportManager.AQInstance;
        if (manager == null)
            return;

        GameObject model = manager.CurrentModel;
        if (model == null)
            return;

        _modelRenderers = model.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < _modelRenderers.Length; i++)
        {
            if (_modelRenderers[i].gameObject.layer != maskLayer)
                _modelRenderers[i].gameObject.layer = maskLayer;
        }
    }

    /// <summary>计算角色在屏幕上的包围盒，鼠标离角色很远时跳过逐像素检测。</summary>
    private void RefreshModelBounds()
    {
        _modelScreenRect = new Rect();
        if (_modelRenderers == null || _modelRenderers.Length == 0)
            return;

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
            return;

        bool hasBounds = false;
        Bounds bounds = default(Bounds);
        for (int i = 0; i < _modelRenderers.Length; i++)
        {
            Renderer renderer = _modelRenderers[i];
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                continue;

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds)
            return;

        float minX = float.PositiveInfinity;
        float minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float maxY = float.NegativeInfinity;
        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = center + new Vector3(
                (i & 1) == 0 ? -extents.x : extents.x,
                (i & 2) == 0 ? -extents.y : extents.y,
                (i & 4) == 0 ? -extents.z : extents.z);

            Vector3 screen = mainCamera.WorldToScreenPoint(corner);
            if (screen.z <= 0f)
                continue;

            minX = Mathf.Min(minX, screen.x);
            minY = Mathf.Min(minY, screen.y);
            maxX = Mathf.Max(maxX, screen.x);
            maxY = Mathf.Max(maxY, screen.y);
        }

        if (minX > maxX || minY > maxY)
            return;

        _modelScreenRect = Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    #endregion

    #region 窗口样式

    /// <summary>设置鼠标穿透：开启后除 UI 外的区域（含角色）都会把点击传给下层窗口；关闭恢复默认像素判定。</summary>
    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            SetClickThrough(false);
    }

    private void SetClickThrough(bool enable)
    {
        if (_hasState && _clickThrough == enable)
            return;

        _clickThrough = enable;
        _hasState = true;

        if (_windowHandle == IntPtr.Zero)
            return;

        int exStyle = GetWindowLong(_windowHandle, GWL_EXSTYLE);
        int target = enable ? (exStyle | WS_EX_TRANSPARENT) : (exStyle & ~WS_EX_TRANSPARENT);
        if (target != exStyle)
            SetWindowLong(_windowHandle, GWL_EXSTYLE, target);
    }

    #endregion
}
