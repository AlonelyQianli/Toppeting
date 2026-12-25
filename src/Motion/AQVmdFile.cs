using System;
using UnityEngine;

/// <summary>VMD 骨骼关键帧（原始数据，未做坐标换算）。</summary>
public struct AQVmdBoneKeyframe
{
    public float Frame;
    public Vector3 Position;
    public Quaternion Rotation;
    public byte[] Interpolation;
}

/// <summary>VMD 表情（Morph）关键帧。</summary>
public struct AQVmdMorphKeyframe
{
    public float Frame;
    public float Weight;
}

/// <summary>VMD IK 关键帧（足ＩＫ / つま先ＩＫ 等）。</summary>
public struct AQVmdIkKeyframe
{
    public float Frame;
    public bool Enabled;
    public Vector3 Position;
    public Quaternion Rotation;
}

/// <summary>同一根骨骼的全部关键帧。</summary>
public class AQVmdBoneTrack
{
    public string Name;
    public AQVmdBoneKeyframe[] Frames;
}

/// <summary>同一个表情的全部关键帧。</summary>
public class AQVmdMorphTrack
{
    public string Name;
    public AQVmdMorphKeyframe[] Frames;
}

/// <summary>同一条 IK 的全部关键帧。</summary>
public class AQVmdIkTrack
{
    public string Name;
    public AQVmdIkKeyframe[] Frames;
}

/// <summary>
/// 解析后的 VMD 文件（与具体模型无关）。
/// 播放前由 AQVmdBoneMap 绑定到目标骨架，得到 AQVmdBinding。
/// </summary>
public class AQVmdFile
{
    public string ModelName = string.Empty;
    public float Length;
    public AQVmdBoneTrack[] BoneTracks = Array.Empty<AQVmdBoneTrack>();
    public AQVmdMorphTrack[] MorphTracks = Array.Empty<AQVmdMorphTrack>();
    public AQVmdIkTrack[] IkTracks = Array.Empty<AQVmdIkTrack>();

    /// <summary>是否包含足 IK 数据。</summary>
    public bool HasIk
    {
        get { return IkTracks != null && IkTracks.Length > 0; }
    }
}
