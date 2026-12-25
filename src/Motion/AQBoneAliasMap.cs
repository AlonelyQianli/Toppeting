using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 标准 Humanoid 骨骼与模型骨骼名的映射表。
/// MMD 名称沿用 LibMMD 的 Unity_MMDBoneNameDictionary（AvatarMaker 自动建 Avatar 用的同一套约定），
/// 只提供 Humanoid → 模型名 方向，不改变 AQVmdBoneMap 现有的 MMD → Humanoid 语义。
/// </summary>
public static class AQBoneAliasMap
{
    /// <summary>Humanoid 骨骼 → MMD 标准骨骼名候选（按优先级排列）。</summary>
    private static readonly Dictionary<HumanBodyBones, string[]> MmdNames =
        new Dictionary<HumanBodyBones, string[]>
    {
        { HumanBodyBones.Hips, new[] { "センター" } },
        { HumanBodyBones.Spine, new[] { "上半身" } },
        { HumanBodyBones.Chest, new[] { "上半身2" } },
        { HumanBodyBones.UpperChest, new[] { "上半身3" } },
        { HumanBodyBones.Neck, new[] { "首" } },
        { HumanBodyBones.Head, new[] { "頭" } },
        { HumanBodyBones.LeftEye, new[] { "左目" } },
        { HumanBodyBones.RightEye, new[] { "右目" } },

        { HumanBodyBones.LeftShoulder, new[] { "左肩" } },
        { HumanBodyBones.RightShoulder, new[] { "右肩" } },
        { HumanBodyBones.LeftUpperArm, new[] { "左腕" } },
        { HumanBodyBones.RightUpperArm, new[] { "右腕" } },
        { HumanBodyBones.LeftLowerArm, new[] { "左ひじ" } },
        { HumanBodyBones.RightLowerArm, new[] { "右ひじ" } },
        { HumanBodyBones.LeftHand, new[] { "左手首" } },
        { HumanBodyBones.RightHand, new[] { "右手首" } },

        { HumanBodyBones.LeftUpperLeg, new[] { "左足" } },
        { HumanBodyBones.RightUpperLeg, new[] { "右足" } },
        { HumanBodyBones.LeftLowerLeg, new[] { "左ひざ" } },
        { HumanBodyBones.RightLowerLeg, new[] { "右ひざ" } },
        { HumanBodyBones.LeftFoot, new[] { "左足首" } },
        { HumanBodyBones.RightFoot, new[] { "右足首" } },
        { HumanBodyBones.LeftToes, new[] { "左つま先" } },
        { HumanBodyBones.RightToes, new[] { "右つま先" } },

        // 手指（MMD 使用全角数字，拇指从 ０ 开始）
        { HumanBodyBones.LeftThumbProximal, new[] { "左親指０" } },
        { HumanBodyBones.LeftThumbIntermediate, new[] { "左親指１" } },
        { HumanBodyBones.LeftThumbDistal, new[] { "左親指２" } },
        { HumanBodyBones.LeftIndexProximal, new[] { "左人指１" } },
        { HumanBodyBones.LeftIndexIntermediate, new[] { "左人指２" } },
        { HumanBodyBones.LeftIndexDistal, new[] { "左人指３" } },
        { HumanBodyBones.LeftMiddleProximal, new[] { "左中指１" } },
        { HumanBodyBones.LeftMiddleIntermediate, new[] { "左中指２" } },
        { HumanBodyBones.LeftMiddleDistal, new[] { "左中指３" } },
        { HumanBodyBones.LeftRingProximal, new[] { "左薬指１" } },
        { HumanBodyBones.LeftRingIntermediate, new[] { "左薬指２" } },
        { HumanBodyBones.LeftRingDistal, new[] { "左薬指３" } },
        { HumanBodyBones.LeftLittleProximal, new[] { "左小指１" } },
        { HumanBodyBones.LeftLittleIntermediate, new[] { "左小指２" } },
        { HumanBodyBones.LeftLittleDistal, new[] { "左小指３" } },

        { HumanBodyBones.RightThumbProximal, new[] { "右親指０" } },
        { HumanBodyBones.RightThumbIntermediate, new[] { "右親指１" } },
        { HumanBodyBones.RightThumbDistal, new[] { "右親指２" } },
        { HumanBodyBones.RightIndexProximal, new[] { "右人指１" } },
        { HumanBodyBones.RightIndexIntermediate, new[] { "右人指２" } },
        { HumanBodyBones.RightIndexDistal, new[] { "右人指３" } },
        { HumanBodyBones.RightMiddleProximal, new[] { "右中指１" } },
        { HumanBodyBones.RightMiddleIntermediate, new[] { "右中指２" } },
        { HumanBodyBones.RightMiddleDistal, new[] { "右中指３" } },
        { HumanBodyBones.RightRingProximal, new[] { "右薬指１" } },
        { HumanBodyBones.RightRingIntermediate, new[] { "右薬指２" } },
        { HumanBodyBones.RightRingDistal, new[] { "右薬指３" } },
        { HumanBodyBones.RightLittleProximal, new[] { "右小指１" } },
        { HumanBodyBones.RightLittleIntermediate, new[] { "右小指２" } },
        { HumanBodyBones.RightLittleDistal, new[] { "右小指３" } }
    };

    /// <summary>缺失骨骼回退用的父骨骼（沿链向上找最近的已解析骨骼）。</summary>
    private static readonly Dictionary<HumanBodyBones, HumanBodyBones> Parents =
        new Dictionary<HumanBodyBones, HumanBodyBones>
    {
        { HumanBodyBones.Spine, HumanBodyBones.Hips },
        { HumanBodyBones.Chest, HumanBodyBones.Spine },
        { HumanBodyBones.UpperChest, HumanBodyBones.Chest },
        { HumanBodyBones.Neck, HumanBodyBones.UpperChest },
        { HumanBodyBones.Head, HumanBodyBones.Neck },
        { HumanBodyBones.LeftEye, HumanBodyBones.Head },
        { HumanBodyBones.RightEye, HumanBodyBones.Head },
        { HumanBodyBones.Jaw, HumanBodyBones.Head },

        { HumanBodyBones.LeftShoulder, HumanBodyBones.UpperChest },
        { HumanBodyBones.RightShoulder, HumanBodyBones.UpperChest },
        { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftShoulder },
        { HumanBodyBones.RightUpperArm, HumanBodyBones.RightShoulder },
        { HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftUpperArm },
        { HumanBodyBones.RightLowerArm, HumanBodyBones.RightUpperArm },
        { HumanBodyBones.LeftHand, HumanBodyBones.LeftLowerArm },
        { HumanBodyBones.RightHand, HumanBodyBones.RightLowerArm },

        { HumanBodyBones.LeftUpperLeg, HumanBodyBones.Hips },
        { HumanBodyBones.RightUpperLeg, HumanBodyBones.Hips },
        { HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftUpperLeg },
        { HumanBodyBones.RightLowerLeg, HumanBodyBones.RightUpperLeg },
        { HumanBodyBones.LeftFoot, HumanBodyBones.LeftLowerLeg },
        { HumanBodyBones.RightFoot, HumanBodyBones.RightLowerLeg },
        { HumanBodyBones.LeftToes, HumanBodyBones.LeftFoot },
        { HumanBodyBones.RightToes, HumanBodyBones.RightFoot },

        { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftHand },
        { HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbProximal },
        { HumanBodyBones.LeftThumbDistal, HumanBodyBones.LeftThumbIntermediate },
        { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftHand },
        { HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexProximal },
        { HumanBodyBones.LeftIndexDistal, HumanBodyBones.LeftIndexIntermediate },
        { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftHand },
        { HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleProximal },
        { HumanBodyBones.LeftMiddleDistal, HumanBodyBones.LeftMiddleIntermediate },
        { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftHand },
        { HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingProximal },
        { HumanBodyBones.LeftRingDistal, HumanBodyBones.LeftRingIntermediate },
        { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftHand },
        { HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleProximal },
        { HumanBodyBones.LeftLittleDistal, HumanBodyBones.LeftLittleIntermediate },

        { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightHand },
        { HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbProximal },
        { HumanBodyBones.RightThumbDistal, HumanBodyBones.RightThumbIntermediate },
        { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightHand },
        { HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexProximal },
        { HumanBodyBones.RightIndexDistal, HumanBodyBones.RightIndexIntermediate },
        { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightHand },
        { HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleProximal },
        { HumanBodyBones.RightMiddleDistal, HumanBodyBones.RightMiddleIntermediate },
        { HumanBodyBones.RightRingProximal, HumanBodyBones.RightHand },
        { HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingProximal },
        { HumanBodyBones.RightRingDistal, HumanBodyBones.RightRingIntermediate },
        { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightHand },
        { HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleProximal },
        { HumanBodyBones.RightLittleDistal, HumanBodyBones.RightLittleIntermediate }
    };

    /// <summary>取 MMD 骨骼名候选；没有对应 MMD 骨骼时返回 null。</summary>
    public static string[] GetMmdNames(HumanBodyBones bone)
    {
        string[] names;
        return MmdNames.TryGetValue(bone, out names) ? names : null;
    }

    /// <summary>取回退父骨骼；Hips 等根骨骼返回 false。</summary>
    public static bool TryGetParent(HumanBodyBones bone, out HumanBodyBones parent)
    {
        return Parents.TryGetValue(bone, out parent);
    }

    /// <summary>骨骼在标准骨架里的层级深度，用于把回退轨道按祖先优先排序。</summary>
    public static int Depth(HumanBodyBones bone)
    {
        int depth = 0;
        HumanBodyBones current = bone;
        HumanBodyBones parent;
        while (depth < 64 && TryGetParent(current, out parent))
        {
            depth++;
            current = parent;
        }
        return depth;
    }

    /// <summary>是否是可用于 AQClip 的标准骨骼。</summary>
    public static bool IsValidBone(HumanBodyBones bone)
    {
        return bone >= 0 && bone < HumanBodyBones.LastBone;
    }

    private static readonly HashSet<string> BoneNames =
        new HashSet<string>(Enum.GetNames(typeof(HumanBodyBones)));

    /// <summary>
    /// 严格按枚举名解析（区分大小写，拒绝数字和 LastBone）。
    /// </summary>
    public static bool TryParseBone(string name, out HumanBodyBones bone)
    {
        bone = HumanBodyBones.LastBone;
        if (string.IsNullOrEmpty(name) || !BoneNames.Contains(name))
        {
            return false;
        }
        return Enum.TryParse(name, out bone) && bone != HumanBodyBones.LastBone;
    }
}
