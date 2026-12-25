using UnityEngine;

/// <summary>
/// VMD 关键帧自带的贝塞尔缓动。
/// 每帧后面跟 64 字节插值数据：4 条通道（X / Y / Z / 旋转），
/// 每条通道占 16 字节，实际使用的是偏移 0 / 4 / 8 / 12 处的 x1、y1、x2、y2，取值 0~127。
/// 不做缓动直接用线性插值，动作会明显发僵。
/// </summary>
public static class AQVmdBezier
{
    private const int ChannelStride = 16;
    private const float InterpolationMax = 127f;

    /// <summary>按通道计算缓动后的插值系数。</summary>
    /// <param name="interpolation">关键帧自带的 64 字节插值数据</param>
    /// <param name="channel">0=X 1=Y 2=Z 3=旋转</param>
    /// <param name="t">线性时间比例 0~1</param>
    public static float Ease(byte[] interpolation, int channel, float t)
    {
        t = Mathf.Clamp01(t);

        if (interpolation == null || interpolation.Length < 64)
        {
            return t;
        }

        int offset = channel * ChannelStride;
        float x1 = interpolation[offset] / InterpolationMax;
        float y1 = interpolation[offset + 4] / InterpolationMax;
        float x2 = interpolation[offset + 8] / InterpolationMax;
        float y2 = interpolation[offset + 12] / InterpolationMax;

        // 以 x 轴为参数解出 u，再取 y(u)，两次迭代足够（MMD 曲线本身很平缓）
        float u = t;
        for (int i = 0; i < 4; i++)
        {
            float x = Cubic(x1, x2, u) - t;
            float dx = Derivative(x1, x2, u);
            if (Mathf.Abs(dx) < 1e-5f)
            {
                break;
            }
            u = Mathf.Clamp01(u - x / dx);
        }

        return Cubic(y1, y2, u);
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
