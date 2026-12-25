using System;
using System.Text;
using UnityEngine;

/// <summary>
/// Shift-JIS（代码页 932）编码获取：VMD 骨骼名与 PMD 旧格式文本都依赖它。
/// 编辑器 / Mono 播放器直接使用系统码表；IL2CPP 播放器没有 I18N 程序集，
/// 改用内置映射表的解码器，保证打包后日文名称不乱码。
/// </summary>
public static class AQJapaneseEncoding
{
    private static Encoding _encoding;

    public static Encoding Get()
    {
        if (_encoding != null)
            return _encoding;

        try
        {
            _encoding = Encoding.GetEncoding(932);
        }
        catch (Exception)
        {
            _encoding = null;
        }

        if (_encoding == null)
        {
            _encoding = new AQShiftJisEncoding();
            Debug.Log("[AQJapaneseEncoding] 当前平台没有系统 Shift-JIS 码表，已启用内置解码器");
        }

        return _encoding;
    }
}
