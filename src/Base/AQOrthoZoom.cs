// -----------------------------------------------------------------------------
// Toppeting 开源脚本
// 文件：AQOrthoZoom.cs
// 功能：正交相机缩放（角色大小）与滚轮缩放控制。
// 说明：依赖 AQAppSettings 保存数值。
// 许可：本文件为 Toppeting 自研代码，遵循仓库 LICENSE；不含美术资产与第三方插件。
// -----------------------------------------------------------------------------
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// 正交相机(角色大小)缩放控制器：通过鼠标滚轮缩放正交相机，支持菜单遮挡判断，
/// 并在停止操作后保存缩放值到 setting.json。
/// </summary>
public class AQOrthoZoom : MonoBehaviour
{
    [Header("正交相机缩放范围")]
    public float minOrthoSize = 0.9f;
    public float maxOrthoSize = 4.5f;

    [Header("滚轮灵敏度")]
    public float zoomSpeed = 0.6f;

    [Tooltip("菜单物体，物体激活状态决定滚轮是否生效")]
    public GameObject menuObject;

    [Tooltip("外部控制总开关，由 FreedomCamera 赋值，默认开启")]
    public bool zoomEnable = true;

    private const string OrthoSizeSaveKey = "CameraOrthoSize";
    private const float SaveDelay = 1f; // 停止变动 1 秒后保存

    private Camera _camera;
    private float _lastValue;
    private float _saveTimer;
    private bool _waitForSave;

    void Awake()
    {
        _camera = GetComponent<Camera>();
    }

    void Start()
    {
        // 读取存档
        float loadSize = AQAppSettings.GetFloat(OrthoSizeSaveKey, _camera.orthographicSize);
        _camera.orthographicSize = Mathf.Clamp(loadSize, minOrthoSize, maxOrthoSize);
        _lastValue = _camera.orthographicSize;
    }

    void Update()
    {
        // 双重条件：总开关开启且菜单激活
        if (!zoomEnable) return;
        if (menuObject == null || !menuObject.activeSelf) return;
        if (!_camera || !_camera.orthographic) return;

        // 鼠标位于菜单 UI 上则忽略滚轮
        RectTransform rectTransform = menuObject.GetComponent<RectTransform>();
        if (rectTransform != null)
        {
            Vector2 mousePos = Input.mousePosition;
            if (RectTransformUtility.RectangleContainsScreenPoint(rectTransform, mousePos, null))
            {
                return;
            }
        }

        // 任意 UI 遮挡时都不算在角色身上
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        // 鼠标必须落在角色身上才允许缩放
        if (!IsPointerOverCharacter())
            return;

        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (Mathf.Abs(scroll) > 0.001f)
        {
            _camera.orthographicSize = Mathf.Clamp(
                _camera.orthographicSize - scroll * zoomSpeed,
                minOrthoSize,
                maxOrthoSize
            );
        }

        // 检测数值发生变化
        if (!Mathf.Approximately(_camera.orthographicSize, _lastValue))
        {
            _lastValue = _camera.orthographicSize;
            _saveTimer = SaveDelay;
            _waitForSave = true;
        }

        // 倒计时等待静止后保存
        if (_waitForSave)
        {
            _saveTimer -= Time.deltaTime;
            if (_saveTimer <= 0f)
            {
                AQAppSettings.SetFloat(OrthoSizeSaveKey, _camera.orthographicSize);
                _waitForSave = false;
            }
        }
    }

    /// <summary>
    /// 鼠标是否在角色身上：优先用点击穿透组件的像素检测；
    /// 场景没有该组件时，退化为按模型包围盒的屏幕投影判断，避免在空白处误缩放。
    /// </summary>
    private bool IsPointerOverCharacter()
    {
        AQWindowClickThrough clickThrough = AQWindowClickThrough.Instance;
        if (clickThrough != null)
            return clickThrough.IsPointerOverCharacter();

        AQModelImportManager manager = AQModelImportManager.AQInstance;
        GameObject model = manager != null ? manager.CurrentModel : null;
        if (model == null)
            return false;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds bounds = default(Bounds);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled)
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
            return false;

        Camera camera = _camera != null ? _camera : Camera.main;
        if (camera == null)
            return false;

        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;
        Vector2 mouse = Input.mousePosition;
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = center + new Vector3(
                (i & 1) == 0 ? -extents.x : extents.x,
                (i & 2) == 0 ? -extents.y : extents.y,
                (i & 4) == 0 ? -extents.z : extents.z);

            Vector3 screen = camera.WorldToScreenPoint(corner);
            if (screen.z <= 0f)
                return false;

            minX = Mathf.Min(minX, screen.x);
            maxX = Mathf.Max(maxX, screen.x);
            minY = Mathf.Min(minY, screen.y);
            maxY = Mathf.Max(maxY, screen.y);
        }

        return mouse.x >= minX && mouse.x <= maxX && mouse.y >= minY && mouse.y <= maxY;
    }

    /// <summary>供设置面板调用：直接设置缩放值；save 为 false 时只改内存，由面板松手后统一保存。</summary>
    public void SetOrthoSize(float size, bool save = true)
    {
        if (!_camera || !_camera.orthographic)
            return;

        _camera.orthographicSize = Mathf.Clamp(size, minOrthoSize, maxOrthoSize);
        _lastValue = _camera.orthographicSize;
        _waitForSave = false;

        if (save)
            AQAppSettings.SetFloat(OrthoSizeSaveKey, _camera.orthographicSize);
        else
            AQAppSettings.SetFloatSilent(OrthoSizeSaveKey, _camera.orthographicSize);
    }
}