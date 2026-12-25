using System;
using UnityEngine;

/// <summary>
/// VMD 原始数据与 Unity 场景之间的换算设置。
/// 注意：LibMMD 解析 PMX/PMD 时统一做了「X/Z 取反 + 0.08 缩放」（见 MMDReaderUtil），
/// 所以 VMD 的位置必须使用同一套换算，否则动作会整体镜像或错位。
/// </summary>
[Serializable]
public struct AQVmdCoordinate
{
    [Tooltip("MMD 单位到 Unity 单位的缩放，需与模型加载时保持一致")]
    public float unitScale;

    [Tooltip("是否做 X/Z 取反（LibMMD 的 PMX/PMD 解析默认如此）")]
    public bool flipXZ;

    [Tooltip("是否在骨骼 rest 局部旋转上叠加（VRM 等自带 rest 姿态的人形骨架需要打开）")]
    public bool restRelative;

    [Tooltip("rest 叠加后出现反关节 / 扭曲时打开")]
    public bool conjugateRest;

    /// <summary>与 PMX/PMD 运行时模型匹配的默认换算。</summary>
    public static AQVmdCoordinate Default
    {
        get
        {
            return new AQVmdCoordinate
            {
                unitScale = 0.08f,
                flipXZ = true,
                restRelative = false,
                conjugateRest = false
            };
        }
    }

    /// <summary>把 VMD 的位移偏移换算到 Unity 局部空间。</summary>
    public Vector3 Position(Vector3 mmdPosition)
    {
        if (flipXZ)
        {
            mmdPosition = new Vector3(-mmdPosition.x, mmdPosition.y, -mmdPosition.z);
        }
        return mmdPosition * unitScale;
    }

    /// <summary>把 VMD 的局部旋转换算到目标骨骼的局部旋转。</summary>
    public Quaternion Rotation(Quaternion restLocal, Quaternion mmdRotation)
    {
        Quaternion r = flipXZ
            ? new Quaternion(-mmdRotation.x, mmdRotation.y, -mmdRotation.z, mmdRotation.w)
            : mmdRotation;

        if (!restRelative)
        {
            return r;
        }

        return conjugateRest ? restLocal * r * Quaternion.Inverse(restLocal) : restLocal * r;
    }
}
