using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// VMD 二进制解析。格式固定，按字节偏移读即可：
/// 30 字节表头 + 20 字节模型名 + 骨骼帧 + Morph 帧 + 相机 / 光照 / 阴影 / IK。
/// 相机、光照、阴影本项目用不到，直接跳过。
/// </summary>
public static class AQVmdReader
{
    /// <summary>VMD 的时间轴固定是 30fps。</summary>
    public const float FrameRate = 30f;

    private const int HeaderSize = 30;
    private const int CameraFrameSize = 61;
    private const int LightFrameSize = 28;
    private const int ShadowFrameSize = 9;
    private const int IkNameSize = 20;
    private const int MaxTrackCount = 1000000;

    private static Encoding _japanese;

    /// <summary>Shift-JIS 编码，加载失败时回退 UTF-8 并给出一次警告。</summary>
    public static Encoding Japanese
    {
        get
        {
            if (_japanese == null)
                _japanese = AQJapaneseEncoding.Get();
            return _japanese;
        }
    }

    /// <summary>解析 VMD 字节数据。</summary>
    public static AQVmdFile Read(byte[] bytes)
    {
        if (bytes == null || bytes.Length < HeaderSize)
        {
            throw new InvalidDataException("VMD 数据为空或长度不足");
        }

        AQVmdFile file = new AQVmdFile();

        using (MemoryStream stream = new MemoryStream(bytes, false))
        using (BinaryReader reader = new BinaryReader(stream))
        {
            string magic = ReadFixedString(reader, HeaderSize).Trim();
            bool isVersion2 = magic.Contains("0002");
            int modelNameSize = isVersion2 ? 20 : 10;
            file.ModelName = ReadFixedString(reader, modelNameSize).Trim();

            float maxFrame = 0f;

            // 骨骼帧
            int boneCount = ReadCount(reader, "骨骼");
            Dictionary<string, List<AQVmdBoneKeyframe>> boneMap = new Dictionary<string, List<AQVmdBoneKeyframe>>();
            for (int i = 0; i < boneCount; i++)
            {
                string name = ReadFixedString(reader, 15).Trim();
                AQVmdBoneKeyframe keyframe = new AQVmdBoneKeyframe
                {
                    Frame = reader.ReadInt32(),
                    Position = ReadVector3(reader),
                    Rotation = ReadQuaternion(reader),
                    Interpolation = reader.ReadBytes(64)
                };

                if (keyframe.Frame > maxFrame)
                {
                    maxFrame = keyframe.Frame;
                }

                AddBoneKeyframe(boneMap, name, keyframe);
            }

            // 表情帧
            int morphCount = ReadCount(reader, "表情");
            Dictionary<string, List<AQVmdMorphKeyframe>> morphMap = new Dictionary<string, List<AQVmdMorphKeyframe>>();
            for (int i = 0; i < morphCount; i++)
            {
                string name = ReadFixedString(reader, 15).Trim();
                AQVmdMorphKeyframe keyframe = new AQVmdMorphKeyframe
                {
                    Frame = reader.ReadInt32(),
                    Weight = reader.ReadSingle()
                };

                if (keyframe.Frame > maxFrame)
                {
                    maxFrame = keyframe.Frame;
                }

                List<AQVmdMorphKeyframe> list;
                if (!morphMap.TryGetValue(name, out list))
                {
                    list = new List<AQVmdMorphKeyframe>();
                    morphMap[name] = list;
                }
                list.Add(keyframe);
            }

            // 相机 / 光照 / 阴影：跳过失败不影响已解析的骨骼与表情
            try
            {
                SkipFrames(reader, stream, CameraFrameSize);
                SkipFrames(reader, stream, LightFrameSize);
                SkipFrames(reader, stream, ShadowFrameSize);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[VMD] 相机 / 光照段解析异常，已忽略：" + e.Message);
                stream.Position = stream.Length;
            }

            // IK 帧（可能不存在或格式异常，失败时放弃不影响骨骼播放）
            file.IkTracks = ReadIkTracks(reader, stream);

            file.BoneTracks = BuildBoneTracks(boneMap);
            file.MorphTracks = BuildMorphTracks(morphMap);
            file.Length = maxFrame / FrameRate;
        }

        return file;
    }

    private static AQVmdIkTrack[] ReadIkTracks(BinaryReader reader, MemoryStream stream)
    {
        try
        {
            if (stream.Position + 4 > stream.Length)
            {
                return Array.Empty<AQVmdIkTrack>();
            }

            // 有些 VMD 没有 IK 段，末尾会读到其它数据；数量非法时按“无 IK”处理，不报警
            int ikFrameCount = reader.ReadInt32();
            if (ikFrameCount < 0 || ikFrameCount > MaxTrackCount)
            {
                return Array.Empty<AQVmdIkTrack>();
            }

            // 每个 IK 帧至少 9 字节；剩余长度不够说明当前位置不是 IK 段
            if (stream.Position + (long)ikFrameCount * 9 > stream.Length)
            {
                return Array.Empty<AQVmdIkTrack>();
            }
            Dictionary<string, List<AQVmdIkKeyframe>> map = new Dictionary<string, List<AQVmdIkKeyframe>>();

            for (int i = 0; i < ikFrameCount; i++)
            {
                int frame = reader.ReadInt32();
                reader.ReadByte(); // show 标志
                int ikCount = ReadCount(reader, "IK 链");

                for (int j = 0; j < ikCount; j++)
                {
                    string name = ReadFixedString(reader, IkNameSize).Trim();
                    bool enabled = reader.ReadByte() != 0;

                    AQVmdIkKeyframe keyframe = new AQVmdIkKeyframe
                    {
                        Frame = frame,
                        Enabled = enabled,
                        Position = Vector3.zero,
                        Rotation = Quaternion.identity
                    };

                    if (enabled)
                    {
                        keyframe.Position = ReadVector3(reader);
                        keyframe.Rotation = ReadQuaternion(reader);
                    }

                    List<AQVmdIkKeyframe> list;
                    if (!map.TryGetValue(name, out list))
                    {
                        list = new List<AQVmdIkKeyframe>();
                        map[name] = list;
                    }
                    list.Add(keyframe);
                }
            }

            List<AQVmdIkTrack> tracks = new List<AQVmdIkTrack>(map.Count);
            foreach (KeyValuePair<string, List<AQVmdIkKeyframe>> pair in map)
            {
                AQVmdIkKeyframe[] frames = pair.Value.ToArray();
                Array.Sort(frames, CompareIk);
                tracks.Add(new AQVmdIkTrack { Name = pair.Key, Frames = frames });
            }
            return tracks.ToArray();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[VMD] IK 数据解析失败，已跳过：" + e.Message);
            return Array.Empty<AQVmdIkTrack>();
        }
    }

    private static void SkipFrames(BinaryReader reader, MemoryStream stream, int frameSize)
    {
        if (stream.Position + 4 > stream.Length)
        {
            return;
        }

        int count = ReadCount(reader, "跳过段");
        long skip = (long)count * frameSize;
        if (stream.Position + skip > stream.Length)
        {
            skip = stream.Length - stream.Position;
        }
        stream.Seek(skip, SeekOrigin.Current);
    }

    private static int ReadCount(BinaryReader reader, string section)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > MaxTrackCount)
        {
            throw new InvalidDataException("VMD " + section + " 数量异常：" + count);
        }
        return count;
    }

    private static void AddBoneKeyframe(Dictionary<string, List<AQVmdBoneKeyframe>> map, string name, AQVmdBoneKeyframe keyframe)
    {
        List<AQVmdBoneKeyframe> list;
        if (!map.TryGetValue(name, out list))
        {
            list = new List<AQVmdBoneKeyframe>();
            map[name] = list;
        }
        list.Add(keyframe);
    }

    private static AQVmdBoneTrack[] BuildBoneTracks(Dictionary<string, List<AQVmdBoneKeyframe>> map)
    {
        AQVmdBoneTrack[] tracks = new AQVmdBoneTrack[map.Count];
        int index = 0;
        foreach (KeyValuePair<string, List<AQVmdBoneKeyframe>> pair in map)
        {
            AQVmdBoneKeyframe[] frames = pair.Value.ToArray();
            Array.Sort(frames, CompareBone);
            tracks[index++] = new AQVmdBoneTrack { Name = pair.Key, Frames = frames };
        }
        return tracks;
    }

    private static AQVmdMorphTrack[] BuildMorphTracks(Dictionary<string, List<AQVmdMorphKeyframe>> map)
    {
        AQVmdMorphTrack[] tracks = new AQVmdMorphTrack[map.Count];
        int index = 0;
        foreach (KeyValuePair<string, List<AQVmdMorphKeyframe>> pair in map)
        {
            AQVmdMorphKeyframe[] frames = pair.Value.ToArray();
            Array.Sort(frames, CompareMorph);
            tracks[index++] = new AQVmdMorphTrack { Name = pair.Key, Frames = frames };
        }
        return tracks;
    }

    private static int CompareBone(AQVmdBoneKeyframe a, AQVmdBoneKeyframe b)
    {
        return a.Frame.CompareTo(b.Frame);
    }

    private static int CompareMorph(AQVmdMorphKeyframe a, AQVmdMorphKeyframe b)
    {
        return a.Frame.CompareTo(b.Frame);
    }

    private static int CompareIk(AQVmdIkKeyframe a, AQVmdIkKeyframe b)
    {
        return a.Frame.CompareTo(b.Frame);
    }

    private static string ReadFixedString(BinaryReader reader, int length)
    {
        byte[] bytes = reader.ReadBytes(length);
        string text = Japanese.GetString(bytes);
        int end = text.IndexOf('\0');
        if (end >= 0)
        {
            text = text.Substring(0, end);
        }
        return text;
    }

    private static Vector3 ReadVector3(BinaryReader reader)
    {
        return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    private static Quaternion ReadQuaternion(BinaryReader reader)
    {
        return new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
