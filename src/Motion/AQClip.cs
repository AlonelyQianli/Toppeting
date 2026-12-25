using System;
using UnityEngine;

/// <summary>
/// AQClip 关键帧缓动：线性或三次贝塞尔（参数含义与 CSS cubic-bezier 一致）。
/// 缓动描述的是「当前关键帧 → 下一关键帧」这一段。
/// </summary>
public struct AQClipEase
{
    public bool IsLinear;
    public float X1;
    public float Y1;
    public float X2;
    public float Y2;

    /// <summary>线性缓动。</summary>
    public static AQClipEase Linear
    {
        get
        {
            return new AQClipEase
            {
                IsLinear = true,
                X1 = 0f,
                Y1 = 0f,
                X2 = 1f,
                Y2 = 1f
            };
        }
    }

    public static AQClipEase Bezier(float x1, float y1, float x2, float y2)
    {
        return new AQClipEase
        {
            IsLinear = false,
            X1 = x1,
            Y1 = y1,
            X2 = x2,
            Y2 = y2
        };
    }

    /// <summary>把线性时间比例 t 转成缓动后的比例。</summary>
    public float Evaluate(float t)
    {
        t = Mathf.Clamp01(t);
        if (IsLinear)
        {
            return t;
        }

        // 以 x 轴为参数解出 u，再取 y(u)。与 AQVmdBezier 相同的牛顿迭代。
        float u = t;
        for (int i = 0; i < 4; i++)
        {
            float x = Cubic(X1, X2, u) - t;
            float dx = Derivative(X1, X2, u);
            if (Mathf.Abs(dx) < 1e-5f)
            {
                break;
            }
            u = Mathf.Clamp01(u - x / dx);
        }

        return Cubic(Y1, Y2, u);
    }

    private static float Cubic(float c1, float c2, float u)
    {
        float v = 1f - u;
        return 3f * v * v * u * c1 + 3f * v * u * u * c2 + u * u * u;
    }

    private static float Derivative(float c1, float c2, float u)
    {
        float v = 1f - u;
        return 3f * v * v * c1 + 6f * v * u * (c2 - c1) + 3f * u * u * (1f - c2);
    }
}

/// <summary>标准骨骼旋转关键帧（单位四元数，标准 T-pose 相对旋转）。</summary>
public struct AQClipRotationKey
{
    public float Time;
    public Quaternion Value;
    public AQClipEase Ease;
}

/// <summary>根骨骼位移关键帧（米，相对标准 rest 的父空间偏移）。</summary>
public struct AQClipPositionKey
{
    public float Time;
    public Vector3 Value;
    public AQClipEase Ease;
}

/// <summary>表情关键帧（权重 0~1）。</summary>
public struct AQClipMorphKey
{
    public float Time;
    public float Value;
    public AQClipEase Ease;
}

/// <summary>同一根标准骨骼的旋转 / 位移轨道。</summary>
public sealed class AQClipBoneTrack
{
    /// <summary>标准骨骼名，必须与 HumanBodyBones 枚举名一致，例如 Hips、LeftUpperArm。</summary>
    public string Bone;

    public AQClipRotationKey[] Rotations = Array.Empty<AQClipRotationKey>();
    public AQClipPositionKey[] Positions = Array.Empty<AQClipPositionKey>();
}

/// <summary>同一条表情的权重轨道。</summary>
public sealed class AQClipMorphTrack
{
    /// <summary>表情名：标准表情槽（Smile / Blink / MouthA…）或模型真实 BlendShape 名。</summary>
    public string Morph;

    public AQClipMorphKey[] Keys = Array.Empty<AQClipMorphKey>();
}

/// <summary>
/// 标准动作片段（AQCLIP-1.0）。
/// 只描述「标准人形骨骼在标准 T-pose 上的相对旋转 / 根位移 / 表情」，
/// 与模型无关；由 AQModelAdapter 解析到具体模型后交给 AQClipPlayer 播放。
/// 时间单位统一为秒。
/// </summary>
public sealed class AQClip
{
    public const int CurrentVersion = 1;

    public int Version = CurrentVersion;
    public string Name = string.Empty;

    /// <summary>片段时长（秒），必须大于 0。</summary>
    public float Duration;

    /// <summary>片段自身是否建议循环；播放器可覆盖。</summary>
    public bool Loop;

    public AQClipBoneTrack[] Bones = Array.Empty<AQClipBoneTrack>();
    public AQClipMorphTrack[] Morphs = Array.Empty<AQClipMorphTrack>();

    /// <summary>统计所有旋转关键帧数量。</summary>
    public int RotationKeyCount
    {
        get
        {
            if (Bones == null)
            {
                return 0;
            }
            int count = 0;
            for (int i = 0; i < Bones.Length; i++)
            {
                if (Bones[i] != null && Bones[i].Rotations != null)
                {
                    count += Bones[i].Rotations.Length;
                }
            }
            return count;
        }
    }

    public bool HasMorphs
    {
        get { return Morphs != null && Morphs.Length > 0; }
    }

    /// <summary>从所有关键帧里推导时长，用于 JSON 省略 duration 的情况。</summary>
    public float ComputeDuration()
    {
        float max = 0f;
        if (Bones != null)
        {
            for (int i = 0; i < Bones.Length; i++)
            {
                AQClipBoneTrack track = Bones[i];
                if (track == null)
                {
                    continue;
                }
                if (track.Rotations != null && track.Rotations.Length > 0)
                {
                    max = Mathf.Max(max, track.Rotations[track.Rotations.Length - 1].Time);
                }
                if (track.Positions != null && track.Positions.Length > 0)
                {
                    max = Mathf.Max(max, track.Positions[track.Positions.Length - 1].Time);
                }
            }
        }

        if (Morphs != null)
        {
            for (int i = 0; i < Morphs.Length; i++)
            {
                AQClipMorphTrack track = Morphs[i];
                if (track != null && track.Keys != null && track.Keys.Length > 0)
                {
                    max = Mathf.Max(max, track.Keys[track.Keys.Length - 1].Time);
                }
            }
        }
        return max;
    }
}

/// <summary>
/// AQClip 采样器：按秒采样单条轨道，使用游标避免每帧二分查找。
/// 与 AQVmdBoneChannel 的采样语义保持一致：循环/跳转时调用方负责把游标重置为 0。
/// </summary>
public static class AQClipSampler
{
    public static Quaternion SampleRotation(AQClipRotationKey[] keys, float time, ref int cursor)
    {
        if (keys == null || keys.Length == 0)
        {
            return Quaternion.identity;
        }
        if (cursor < 0 || cursor >= keys.Length)
        {
            cursor = 0;
        }

        if (time <= keys[0].Time)
        {
            cursor = 0;
            return keys[0].Value;
        }

        int last = keys.Length - 1;
        if (time >= keys[last].Time)
        {
            cursor = last;
            return keys[last].Value;
        }

        while (cursor + 1 < keys.Length && keys[cursor + 1].Time <= time)
        {
            cursor++;
        }
        while (cursor > 0 && keys[cursor].Time > time)
        {
            cursor--;
        }

        AQClipRotationKey a = keys[cursor];
        AQClipRotationKey b = keys[cursor + 1];
        float span = b.Time - a.Time;
        float t = span <= 0.000001f ? 1f : (time - a.Time) / span;
        return Quaternion.Slerp(a.Value, b.Value, a.Ease.Evaluate(t));
    }

    public static Vector3 SamplePosition(AQClipPositionKey[] keys, float time, ref int cursor)
    {
        if (keys == null || keys.Length == 0)
        {
            return Vector3.zero;
        }
        if (cursor < 0 || cursor >= keys.Length)
        {
            cursor = 0;
        }

        if (time <= keys[0].Time)
        {
            cursor = 0;
            return keys[0].Value;
        }

        int last = keys.Length - 1;
        if (time >= keys[last].Time)
        {
            cursor = last;
            return keys[last].Value;
        }

        while (cursor + 1 < keys.Length && keys[cursor + 1].Time <= time)
        {
            cursor++;
        }
        while (cursor > 0 && keys[cursor].Time > time)
        {
            cursor--;
        }

        AQClipPositionKey a = keys[cursor];
        AQClipPositionKey b = keys[cursor + 1];
        float span = b.Time - a.Time;
        float t = span <= 0.000001f ? 1f : (time - a.Time) / span;
        return Vector3.Lerp(a.Value, b.Value, a.Ease.Evaluate(t));
    }

    public static float SampleMorph(AQClipMorphKey[] keys, float time, ref int cursor)
    {
        if (keys == null || keys.Length == 0)
        {
            return 0f;
        }
        if (cursor < 0 || cursor >= keys.Length)
        {
            cursor = 0;
        }

        if (time <= keys[0].Time)
        {
            cursor = 0;
            return keys[0].Value;
        }

        int last = keys.Length - 1;
        if (time >= keys[last].Time)
        {
            cursor = last;
            return keys[last].Value;
        }

        while (cursor + 1 < keys.Length && keys[cursor + 1].Time <= time)
        {
            cursor++;
        }
        while (cursor > 0 && keys[cursor].Time > time)
        {
            cursor--;
        }

        AQClipMorphKey a = keys[cursor];
        AQClipMorphKey b = keys[cursor + 1];
        float span = b.Time - a.Time;
        float t = span <= 0.000001f ? 1f : (time - a.Time) / span;
        return Mathf.Lerp(a.Value, b.Value, a.Ease.Evaluate(t));
    }
}
