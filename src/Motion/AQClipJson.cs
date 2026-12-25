using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>AQClip 校验结果（错误为阻塞项，警告仅供提示）。</summary>
public sealed class AQClipValidationResult
{
    public readonly List<string> Errors = new List<string>();
    public readonly List<string> Warnings = new List<string>();

    public bool IsValid { get { return Errors.Count == 0; } }

    public string Summary
    {
        get
        {
            if (Errors.Count == 0 && Warnings.Count == 0)
            {
                return "通过";
            }
            return "错误 " + Errors.Count + "，警告 " + Warnings.Count;
        }
    }

    public void AddError(string code, string message)
    {
        Errors.Add(code + " " + message);
    }

    public void AddWarning(string message)
    {
        Warnings.Add(message);
    }
}

/// <summary>
/// AQCLIP-1.0 校验器。
/// 在播放前检查版本、时长、骨骼名、关键帧时间/四元数/位移/表情与缓动参数；
/// 循环片段的首尾差异只给警告，不阻塞播放。
/// </summary>
public static class AQClipValidator
{
    public const int MaxBones = 64;
    public const int MaxKeysPerTrack = 512;
    public const int MaxTotalKeys = 20000;
    public const float MaxDuration = 3600f;
    public const float MaxRootOffset = 1f;
    public const float QuaternionTolerance = 0.01f;

    public static AQClipValidationResult Validate(AQClip clip)
    {
        AQClipValidationResult result = new AQClipValidationResult();
        if (clip == null)
        {
            result.AddError("AQCLIP_E002", "片段为空");
            return result;
        }

        if (clip.Version != AQClip.CurrentVersion)
        {
            result.AddError("AQCLIP_E001", "不支持的 version：" + clip.Version);
        }

        if (!IsFinite(clip.Duration) || clip.Duration <= 0f || clip.Duration > MaxDuration)
        {
            result.AddError("AQCLIP_E003", "duration 必须是 (0, " + MaxDuration + "] 的有限秒数");
        }

        if (clip.Bones == null)
        {
            clip.Bones = Array.Empty<AQClipBoneTrack>();
        }
        if (clip.Morphs == null)
        {
            clip.Morphs = Array.Empty<AQClipMorphTrack>();
        }

        if (clip.Bones.Length == 0 && clip.Morphs.Length == 0)
        {
            result.AddError("AQCLIP_E004", "bones 和 morphs 不能同时为空");
        }
        if (clip.Bones.Length > MaxBones)
        {
            result.AddError("AQCLIP_E004", "骨骼轨道数量 " + clip.Bones.Length + " 超过上限 " + MaxBones);
        }

        HashSet<string> boneNames = new HashSet<string>();
        int totalKeys = 0;

        for (int i = 0; i < clip.Bones.Length; i++)
        {
            AQClipBoneTrack track = clip.Bones[i];
            string path = "bones[" + i + "]";
            if (track == null)
            {
                result.AddError("AQCLIP_E004", path + " 为空");
                continue;
            }

            HumanBodyBones bone;
            if (!AQBoneAliasMap.TryParseBone(track.Bone, out bone))
            {
                result.AddError("AQCLIP_E004", path + ".bone 不是标准 Humanoid 骨骼名：" + track.Bone);
            }
            else if (!boneNames.Add(track.Bone))
            {
                result.AddError("AQCLIP_E005", path + ".bone 重复：" + track.Bone);
            }

            if (track.Rotations == null)
            {
                track.Rotations = Array.Empty<AQClipRotationKey>();
            }
            if (track.Positions == null)
            {
                track.Positions = Array.Empty<AQClipPositionKey>();
            }
            if (track.Rotations.Length == 0 && track.Positions.Length == 0)
            {
                result.AddError("AQCLIP_E004", path + " 没有任何关键帧");
                continue;
            }
            if (track.Rotations.Length > MaxKeysPerTrack || track.Positions.Length > MaxKeysPerTrack)
            {
                result.AddError("AQCLIP_E012", path + " 关键帧数量超过上限 " + MaxKeysPerTrack);
            }

            totalKeys += track.Rotations.Length + track.Positions.Length;
            ValidateRotationKeys(track, path, clip.Duration, result);
            ValidatePositionKeys(track, path, clip.Duration, result);
        }

        HashSet<string> morphNames = new HashSet<string>();
        for (int i = 0; i < clip.Morphs.Length; i++)
        {
            AQClipMorphTrack track = clip.Morphs[i];
            string path = "morphs[" + i + "]";
            if (track == null)
            {
                result.AddError("AQCLIP_E009", path + " 为空");
                continue;
            }
            if (string.IsNullOrWhiteSpace(track.Morph))
            {
                result.AddError("AQCLIP_E009", path + ".name 不能为空");
            }
            else if (!morphNames.Add(track.Morph))
            {
                result.AddError("AQCLIP_E009", path + ".name 重复：" + track.Morph);
            }

            if (track.Keys == null || track.Keys.Length == 0)
            {
                result.AddError("AQCLIP_E009", path + " 没有关键帧");
                continue;
            }
            if (track.Keys.Length > MaxKeysPerTrack)
            {
                result.AddError("AQCLIP_E012", path + " 关键帧数量超过上限 " + MaxKeysPerTrack);
            }

            totalKeys += track.Keys.Length;
            ValidateMorphKeys(track, path, clip.Duration, result);
        }

        if (totalKeys > MaxTotalKeys)
        {
            result.AddError("AQCLIP_E012", "关键帧总数 " + totalKeys + " 超过上限 " + MaxTotalKeys);
        }

        CheckLoopSeam(clip, result);
        return result;
    }

    private static void ValidateRotationKeys(AQClipBoneTrack track, string path, float duration, AQClipValidationResult result)
    {
        float previousTime = -1f;
        for (int i = 0; i < track.Rotations.Length; i++)
        {
            AQClipRotationKey key = track.Rotations[i];
            string keyPath = path + ".rotation[" + i + "]";

            ValidateKeyTime(key.Time, previousTime, duration, keyPath, ref previousTime, result);

            Quaternion q = key.Value;
            float lengthSqr = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (!IsFinite(q.x) || !IsFinite(q.y) || !IsFinite(q.z) || !IsFinite(q.w) || lengthSqr < 1e-8f)
            {
                result.AddError("AQCLIP_E007", keyPath + ".value 四元数非法");
            }
            else
            {
                float error = Mathf.Abs(Mathf.Sqrt(lengthSqr) - 1f);
                if (error > QuaternionTolerance)
                {
                    result.AddError("AQCLIP_E007", keyPath + ".value 未归一化，长度误差 " + error.ToString("F4"));
                }
            }

            ValidateEase(key.Ease, keyPath + ".ease", result);
        }
    }

    private static void ValidatePositionKeys(AQClipBoneTrack track, string path, float duration, AQClipValidationResult result)
    {
        if (track.Positions.Length == 0)
        {
            return;
        }

        if (!string.Equals(track.Bone, HumanBodyBones.Hips.ToString(), StringComparison.Ordinal))
        {
            result.AddError("AQCLIP_E008", path + ".position 只允许出现在 Hips 上");
        }

        float previousTime = -1f;
        for (int i = 0; i < track.Positions.Length; i++)
        {
            AQClipPositionKey key = track.Positions[i];
            string keyPath = path + ".position[" + i + "]";

            ValidateKeyTime(key.Time, previousTime, duration, keyPath, ref previousTime, result);

            Vector3 v = key.Value;
            if (!IsFinite(v.x) || !IsFinite(v.y) || !IsFinite(v.z))
            {
                result.AddError("AQCLIP_E008", keyPath + ".value 位移非法");
            }
            else if (v.magnitude > MaxRootOffset + 0.0001f)
            {
                result.AddError("AQCLIP_E008", keyPath + ".value 位移超过 " + MaxRootOffset + " 米");
            }

            ValidateEase(key.Ease, keyPath + ".ease", result);
        }
    }

    private static void ValidateMorphKeys(AQClipMorphTrack track, string path, float duration, AQClipValidationResult result)
    {
        float previousTime = -1f;
        for (int i = 0; i < track.Keys.Length; i++)
        {
            AQClipMorphKey key = track.Keys[i];
            string keyPath = path + ".keys[" + i + "]";

            ValidateKeyTime(key.Time, previousTime, duration, keyPath, ref previousTime, result);

            if (!IsFinite(key.Value) || key.Value < 0f || key.Value > 1f)
            {
                result.AddError("AQCLIP_E009", keyPath + ".value 必须在 0~1 之间");
            }

            ValidateEase(key.Ease, keyPath + ".ease", result);
        }
    }

    private static void ValidateKeyTime(float time, float previousTime, float duration, string path, ref float previousTimeOut, AQClipValidationResult result)
    {
        if (!IsFinite(time))
        {
            result.AddError("AQCLIP_E006", path + ".time 不是有限数");
            previousTimeOut = time;
            return;
        }
        if (time < 0f || time > duration + 0.0001f)
        {
            result.AddError("AQCLIP_E006", path + ".time 超出 [0, " + duration + "]：" + time);
        }
        if (time <= previousTime)
        {
            result.AddError("AQCLIP_E006", path + ".time 必须严格递增");
        }
        previousTimeOut = time;
    }

    private static void ValidateEase(AQClipEase ease, string path, AQClipValidationResult result)
    {
        if (ease.IsLinear)
        {
            return;
        }
        if (!IsFinite(ease.X1) || !IsFinite(ease.Y1) || !IsFinite(ease.X2) || !IsFinite(ease.Y2))
        {
            result.AddError("AQCLIP_E010", path + " 缓动参数不是有限数");
            return;
        }
        if (ease.X1 < 0f || ease.X1 > 1f || ease.X2 < 0f || ease.X2 > 1f)
        {
            result.AddError("AQCLIP_E010", path + " 缓动 x 必须位于 0~1");
        }
        if (ease.Y1 < -2f || ease.Y1 > 3f || ease.Y2 < -2f || ease.Y2 > 3f)
        {
            result.AddError("AQCLIP_E010", path + " 缓动 y 必须位于 -2~3");
        }
    }

    private static void CheckLoopSeam(AQClip clip, AQClipValidationResult result)
    {
        if (!clip.Loop || clip.Duration <= 0f)
        {
            return;
        }

        float tail = clip.Duration - 0.001f;
        for (int i = 0; i < clip.Bones.Length; i++)
        {
            AQClipBoneTrack track = clip.Bones[i];
            if (track == null)
            {
                continue;
            }

            if (track.Rotations.Length > 1)
            {
                AQClipRotationKey first = track.Rotations[0];
                AQClipRotationKey last = track.Rotations[track.Rotations.Length - 1];
                if (first.Time <= 0.001f && last.Time >= tail && Quaternion.Angle(first.Value, last.Value) > 1f)
                {
                    result.AddWarning("循环片段 " + track.Bone + " 的首尾旋转相差 "
                        + Quaternion.Angle(first.Value, last.Value).ToString("F1") + "°，循环时会出现跳变");
                }
            }

            if (track.Positions.Length > 1)
            {
                AQClipPositionKey first = track.Positions[0];
                AQClipPositionKey last = track.Positions[track.Positions.Length - 1];
                if (first.Time <= 0.001f && last.Time >= tail && Vector3.Distance(first.Value, last.Value) > 0.01f)
                {
                    result.AddWarning("循环片段 " + track.Bone + " 的首尾位移相差超过 1cm");
                }
            }
        }

        for (int i = 0; i < clip.Morphs.Length; i++)
        {
            AQClipMorphTrack track = clip.Morphs[i];
            if (track == null || track.Keys.Length < 2)
            {
                continue;
            }
            AQClipMorphKey first = track.Keys[0];
            AQClipMorphKey last = track.Keys[track.Keys.Length - 1];
            if (first.Time <= 0.001f && last.Time >= tail && Mathf.Abs(first.Value - last.Value) > 0.01f)
            {
                result.AddWarning("循环片段表情 " + track.Morph + " 的首尾权重不一致");
            }
        }
    }

    public static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}

/// <summary>
/// AQCLIP-1.0 JSON 解析器。
/// 严格模式：未知字段、类型错误、非法骨骼名、未归一化四元数都会拒绝整个片段；
/// duration 省略时按最后一个关键帧自动推导。
/// </summary>
public static class AQClipJson
{
    private static readonly string[] RootFields = { "version", "name", "space", "duration", "loop", "bones", "morphs" };
    private static readonly string[] BoneFields = { "bone", "rotation", "position" };
    private static readonly string[] RotationKeyFields = { "time", "value", "ease" };
    private static readonly string[] PositionKeyFields = { "time", "value", "ease" };
    private static readonly string[] MorphFields = { "name", "keys" };
    private static readonly string[] MorphKeyFields = { "time", "value", "ease" };

    /// <summary>
    /// 把片段序列化成 AQCLIP JSON：主进程解析完动作后下发给子进程，
    /// 子进程直接播放片段，不必再解析 VMD / VRMA 原始文件。
    /// </summary>
    public static string ToJson(AQClip clip)
    {
        if (clip == null)
            return null;

        JObject root = new JObject();
        root["version"] = clip.Version;
        root["space"] = "RestRelative";
        root["name"] = clip.Name ?? string.Empty;
        root["duration"] = clip.Duration;
        root["loop"] = clip.Loop;

        JArray bones = new JArray();
        if (clip.Bones != null)
        {
            for (int i = 0; i < clip.Bones.Length; i++)
            {
                AQClipBoneTrack track = clip.Bones[i];
                if (track == null)
                    continue;

                JObject bone = new JObject();
                bone["bone"] = track.Bone;

                if (track.Rotations != null && track.Rotations.Length > 0)
                {
                    JArray rotations = new JArray();
                    for (int k = 0; k < track.Rotations.Length; k++)
                    {
                        rotations.Add(BuildKey(
                            track.Rotations[k].Time,
                            new JArray(
                                track.Rotations[k].Value.x,
                                track.Rotations[k].Value.y,
                                track.Rotations[k].Value.z,
                                track.Rotations[k].Value.w),
                            track.Rotations[k].Ease));
                    }
                    bone["rotation"] = rotations;
                }

                if (track.Positions != null && track.Positions.Length > 0)
                {
                    JArray positions = new JArray();
                    for (int k = 0; k < track.Positions.Length; k++)
                    {
                        positions.Add(BuildKey(
                            track.Positions[k].Time,
                            new JArray(
                                track.Positions[k].Value.x,
                                track.Positions[k].Value.y,
                                track.Positions[k].Value.z),
                            track.Positions[k].Ease));
                    }
                    bone["position"] = positions;
                }

                bones.Add(bone);
            }
        }
        root["bones"] = bones;

        JArray morphs = new JArray();
        if (clip.Morphs != null)
        {
            for (int i = 0; i < clip.Morphs.Length; i++)
            {
                AQClipMorphTrack track = clip.Morphs[i];
                if (track == null || track.Keys == null || track.Keys.Length == 0)
                    continue;

                JObject morph = new JObject();
                morph["name"] = track.Morph;

                JArray keys = new JArray();
                for (int k = 0; k < track.Keys.Length; k++)
                {
                    keys.Add(BuildKey(track.Keys[k].Time, track.Keys[k].Value, track.Keys[k].Ease));
                }
                morph["keys"] = keys;

                morphs.Add(morph);
            }
        }
        root["morphs"] = morphs;

        return root.ToString(Newtonsoft.Json.Formatting.None);
    }

    private static JObject BuildKey(float time, JToken value, AQClipEase ease)
    {
        JObject key = new JObject();
        key["time"] = time;
        key["value"] = value;

        // 线性缓动是默认值，省略后解析端会按线性处理
        if (!ease.IsLinear)
            key["ease"] = new JArray(ease.X1, ease.Y1, ease.X2, ease.Y2);

        return key;
    }

    /// <summary>解析 JSON；失败时返回 null，errors 中给出 AQCLIP 错误码。</summary>
    public static AQClip Parse(string json, out AQClipValidationResult result)
    {
        return ParseInternal(json, true, out result);
    }

    /// <summary>
    /// 解析片段但跳过规模与语义校验：主进程经本地通道下发的数据是可信的，
    /// 长动作的关键帧总量会超过格式上限，严格校验会让整段被拒绝。
    /// </summary>
    public static AQClip ParseUnchecked(string json, out AQClipValidationResult result)
    {
        return ParseInternal(json, false, out result);
    }

    private static AQClip ParseInternal(string json, bool validate, out AQClipValidationResult result)
    {
        result = new AQClipValidationResult();
        if (string.IsNullOrWhiteSpace(json))
        {
            result.AddError("AQCLIP_E002", "JSON 为空");
            return null;
        }

        JToken token;
        try
        {
            token = JToken.Parse(json);
        }
        catch (Exception e)
        {
            result.AddError("AQCLIP_E002", "JSON 解析失败：" + e.Message);
            return null;
        }

        JObject root = token as JObject;
        if (root == null)
        {
            result.AddError("AQCLIP_E002", "JSON 根节点必须是对象");
            return null;
        }

        CheckFields(root, result, "$", RootFields);

        int version;
        if (!TryReadInt(root["version"], "$.version", result, out version))
        {
            return null;
        }
        if (version != AQClip.CurrentVersion)
        {
            result.AddError("AQCLIP_E001", "不支持的 version：" + version);
            return null;
        }

        string space;
        if (!TryReadString(root["space"], "$.space", result, out space))
        {
            return null;
        }
        if (!string.Equals(space, "RestRelative", StringComparison.Ordinal))
        {
            result.AddError("AQCLIP_E003", "v1 只支持 \"RestRelative\"，收到：" + space);
            return null;
        }

        AQClip clip = new AQClip { Version = version };

        string name;
        if (root["name"] != null && TryReadString(root["name"], "$.name", result, out name))
        {
            clip.Name = name;
        }

        bool hasDuration = false;
        if (root["duration"] != null)
        {
            float duration;
            if (!TryReadFloat(root["duration"], "$.duration", result, out duration))
            {
                return null;
            }
            clip.Duration = duration;
            hasDuration = true;
        }

        if (root["loop"] != null)
        {
            if (root["loop"].Type != JTokenType.Boolean)
            {
                result.AddError("AQCLIP_E002", "$.loop 必须是布尔值");
            }
            else
            {
                clip.Loop = root["loop"].Value<bool>();
            }
        }

        clip.Bones = ParseBones(root["bones"], result);
        clip.Morphs = ParseMorphs(root["morphs"], result);

        if (!hasDuration)
        {
            clip.Duration = clip.ComputeDuration();
        }

        if (!validate)
            return clip;

        AQClipValidationResult semantic = AQClipValidator.Validate(clip);
        result.Errors.AddRange(semantic.Errors);
        result.Warnings.AddRange(semantic.Warnings);

        return result.IsValid ? clip : null;
    }

    private static AQClipBoneTrack[] ParseBones(JToken token, AQClipValidationResult result)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return Array.Empty<AQClipBoneTrack>();
        }
        if (token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E004", "$.bones 必须是数组");
            return Array.Empty<AQClipBoneTrack>();
        }

        JArray array = (JArray)token;
        List<AQClipBoneTrack> tracks = new List<AQClipBoneTrack>(array.Count);
        for (int i = 0; i < array.Count; i++)
        {
            string path = "$.bones[" + i + "]";
            JObject obj = array[i] as JObject;
            if (obj == null)
            {
                result.AddError("AQCLIP_E004", path + " 必须是对象");
                continue;
            }

            CheckFields(obj, result, path, BoneFields);

            string bone;
            if (!TryReadString(obj["bone"], path + ".bone", result, out bone))
            {
                continue;
            }

            AQClipBoneTrack track = new AQClipBoneTrack { Bone = bone };
            track.Rotations = ParseRotationKeys(obj["rotation"], path + ".rotation", result);
            track.Positions = ParsePositionKeys(obj["position"], path + ".position", result);
            tracks.Add(track);
        }
        return tracks.ToArray();
    }

    private static AQClipRotationKey[] ParseRotationKeys(JToken token, string path, AQClipValidationResult result)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return Array.Empty<AQClipRotationKey>();
        }
        if (token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E004", path + " 必须是数组");
            return Array.Empty<AQClipRotationKey>();
        }

        JArray array = (JArray)token;
        AQClipRotationKey[] keys = new AQClipRotationKey[array.Count];
        for (int i = 0; i < array.Count; i++)
        {
            string keyPath = path + "[" + i + "]";
            JObject obj = array[i] as JObject;
            if (obj == null)
            {
                result.AddError("AQCLIP_E004", keyPath + " 必须是对象");
                continue;
            }

            CheckFields(obj, result, keyPath, RotationKeyFields);

            float time;
            Quaternion value;
            AQClipEase ease;
            TryReadFloat(obj["time"], keyPath + ".time", result, out time);
            TryReadQuaternion(obj["value"], keyPath + ".value", result, out value);
            ParseEase(obj["ease"], keyPath + ".ease", result, out ease);

            keys[i] = new AQClipRotationKey
            {
                Time = time,
                Value = value,
                Ease = ease
            };
        }
        return keys;
    }

    private static AQClipPositionKey[] ParsePositionKeys(JToken token, string path, AQClipValidationResult result)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return Array.Empty<AQClipPositionKey>();
        }
        if (token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E008", path + " 必须是数组");
            return Array.Empty<AQClipPositionKey>();
        }

        JArray array = (JArray)token;
        AQClipPositionKey[] keys = new AQClipPositionKey[array.Count];
        for (int i = 0; i < array.Count; i++)
        {
            string keyPath = path + "[" + i + "]";
            JObject obj = array[i] as JObject;
            if (obj == null)
            {
                result.AddError("AQCLIP_E008", keyPath + " 必须是对象");
                continue;
            }

            CheckFields(obj, result, keyPath, PositionKeyFields);

            float time;
            Vector3 value;
            AQClipEase ease;
            TryReadFloat(obj["time"], keyPath + ".time", result, out time);
            TryReadVector3(obj["value"], keyPath + ".value", result, out value);
            ParseEase(obj["ease"], keyPath + ".ease", result, out ease);

            keys[i] = new AQClipPositionKey
            {
                Time = time,
                Value = value,
                Ease = ease
            };
        }
        return keys;
    }

    private static AQClipMorphTrack[] ParseMorphs(JToken token, AQClipValidationResult result)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return Array.Empty<AQClipMorphTrack>();
        }
        if (token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E009", "$.morphs 必须是数组");
            return Array.Empty<AQClipMorphTrack>();
        }

        JArray array = (JArray)token;
        List<AQClipMorphTrack> tracks = new List<AQClipMorphTrack>(array.Count);
        for (int i = 0; i < array.Count; i++)
        {
            string path = "$.morphs[" + i + "]";
            JObject obj = array[i] as JObject;
            if (obj == null)
            {
                result.AddError("AQCLIP_E009", path + " 必须是对象");
                continue;
            }

            CheckFields(obj, result, path, MorphFields);

            string name;
            if (!TryReadString(obj["name"], path + ".name", result, out name))
            {
                continue;
            }

            AQClipMorphTrack track = new AQClipMorphTrack { Morph = name };
            track.Keys = ParseMorphKeys(obj["keys"], path + ".keys", result);
            tracks.Add(track);
        }
        return tracks.ToArray();
    }

    private static AQClipMorphKey[] ParseMorphKeys(JToken token, string path, AQClipValidationResult result)
    {
        if (token == null || token.Type == JTokenType.Null)
        {
            return Array.Empty<AQClipMorphKey>();
        }
        if (token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E009", path + " 必须是数组");
            return Array.Empty<AQClipMorphKey>();
        }

        JArray array = (JArray)token;
        AQClipMorphKey[] keys = new AQClipMorphKey[array.Count];
        for (int i = 0; i < array.Count; i++)
        {
            string keyPath = path + "[" + i + "]";
            JObject obj = array[i] as JObject;
            if (obj == null)
            {
                result.AddError("AQCLIP_E009", keyPath + " 必须是对象");
                continue;
            }

            CheckFields(obj, result, keyPath, MorphKeyFields);

            float time;
            float value;
            AQClipEase ease;
            TryReadFloat(obj["time"], keyPath + ".time", result, out time);
            TryReadFloat(obj["value"], keyPath + ".value", result, out value);
            ParseEase(obj["ease"], keyPath + ".ease", result, out ease);

            keys[i] = new AQClipMorphKey
            {
                Time = time,
                Value = value,
                Ease = ease
            };
        }
        return keys;
    }

    private static void CheckFields(JObject obj, AQClipValidationResult result, string path, string[] allowed)
    {
        foreach (JProperty property in obj.Properties())
        {
            bool known = false;
            for (int i = 0; i < allowed.Length; i++)
            {
                if (allowed[i] == property.Name)
                {
                    known = true;
                    break;
                }
            }
            if (!known)
            {
                result.AddError("AQCLIP_E011", path + " 出现未知字段：" + property.Name);
            }
        }
    }

    private static bool TryReadString(JToken token, string path, AQClipValidationResult result, out string value)
    {
        value = null;
        if (token == null)
        {
            result.AddError("AQCLIP_E002", path + " 缺失");
            return false;
        }
        if (token.Type != JTokenType.String)
        {
            result.AddError("AQCLIP_E002", path + " 必须是字符串");
            return false;
        }
        value = token.Value<string>();
        return true;
    }

    private static bool TryReadInt(JToken token, string path, AQClipValidationResult result, out int value)
    {
        value = 0;
        if (token == null)
        {
            result.AddError("AQCLIP_E002", path + " 缺失");
            return false;
        }
        if (token.Type != JTokenType.Integer)
        {
            result.AddError("AQCLIP_E002", path + " 必须是整数");
            return false;
        }
        value = token.Value<int>();
        return true;
    }

    private static bool TryReadFloat(JToken token, string path, AQClipValidationResult result, out float value)
    {
        value = 0f;
        if (token == null)
        {
            result.AddError("AQCLIP_E002", path + " 缺失");
            return false;
        }
        if (token.Type != JTokenType.Float && token.Type != JTokenType.Integer)
        {
            result.AddError("AQCLIP_E002", path + " 必须是数字");
            return false;
        }

        double number = token.Value<double>();
        if (double.IsNaN(number) || double.IsInfinity(number))
        {
            result.AddError("AQCLIP_E002", path + " 不是有限数");
            return false;
        }

        value = (float)number;
        return true;
    }

    private static bool TryReadQuaternion(JToken token, string path, AQClipValidationResult result, out Quaternion value)
    {
        value = Quaternion.identity;
        float[] numbers;
        if (!TryReadFloatArray(token, path, 4, result, out numbers))
        {
            return false;
        }

        float lengthSqr = numbers[0] * numbers[0] + numbers[1] * numbers[1] + numbers[2] * numbers[2] + numbers[3] * numbers[3];
        if (lengthSqr < 1e-8f)
        {
            result.AddError("AQCLIP_E007", path + " 不能是全 0 四元数");
            return false;
        }

        float length = Mathf.Sqrt(lengthSqr);
        if (Mathf.Abs(length - 1f) > AQClipValidator.QuaternionTolerance)
        {
            result.AddError("AQCLIP_E007", path + " 未归一化，长度误差 " + Mathf.Abs(length - 1f).ToString("F4"));
            return false;
        }

        value = new Quaternion(numbers[0] / length, numbers[1] / length, numbers[2] / length, numbers[3] / length);
        return true;
    }

    private static bool TryReadVector3(JToken token, string path, AQClipValidationResult result, out Vector3 value)
    {
        value = Vector3.zero;
        float[] numbers;
        if (!TryReadFloatArray(token, path, 3, result, out numbers))
        {
            return false;
        }
        value = new Vector3(numbers[0], numbers[1], numbers[2]);
        return true;
    }

    private static bool TryReadFloatArray(JToken token, string path, int count, AQClipValidationResult result, out float[] values)
    {
        values = null;
        if (token == null || token.Type != JTokenType.Array)
        {
            result.AddError("AQCLIP_E002", path + " 必须是长度 " + count + " 的数组");
            return false;
        }

        JArray array = (JArray)token;
        if (array.Count != count)
        {
            result.AddError("AQCLIP_E002", path + " 长度必须是 " + count);
            return false;
        }

        values = new float[count];
        for (int i = 0; i < count; i++)
        {
            float number;
            if (!TryReadFloat(array[i], path + "[" + i + "]", result, out number))
            {
                return false;
            }
            values[i] = number;
        }
        return true;
    }

    private static void ParseEase(JToken token, string path, AQClipValidationResult result, out AQClipEase ease)
    {
        ease = AQClipEase.Linear;
        if (token == null || token.Type == JTokenType.Null)
        {
            return;
        }

        if (token.Type == JTokenType.String)
        {
            string text = token.Value<string>();
            if (string.Equals(text, "linear", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            result.AddError("AQCLIP_E010", path + " 只支持 \"linear\" 或 [x1,y1,x2,y2]");
            return;
        }

        float[] numbers;
        if (!TryReadFloatArray(token, path, 4, result, out numbers))
        {
            return;
        }

        ease = AQClipEase.Bezier(numbers[0], numbers[1], numbers[2], numbers[3]);
    }
}
