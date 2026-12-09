using HaloPixelLyric.Hid.Models;
using System.Text;

namespace HaloPixelLyric.Hid;

public class HidPacketBuilder
{
    /// <summary>
    /// 文本头
    /// </summary>
    public static readonly byte[] TextHeader =
    [
        0x2E, 0xAA, 0xEC, 0xE8, 0x00
    ];

    /// <summary>
    /// 布局头
    /// </summary>
    public static readonly byte[] LayoutHeader =
    [
        0x2E, 0xAA, 0xEC, 0xEF, 0x00, 0x09, 0x01, 0xf0, 0xb4, 0xc8, 0x00, 0x02, 0x00
    ];

    /// <summary>
    /// 固定包长度（64 bytes）
    /// </summary>
    private const int FixedPacketLength = 64;

    /// <summary>
    /// 旧格式文字帧里文本最多能放的 UTF-8 字节数：
    /// 64 - 帧头 4 - 固定 0x00 1 - 总长 2 - 文本长度 1 - 校验 1 = 55。
    /// </summary>
    public const int LegacyTextMaxBytes = 55;

    /// <summary>
    /// 构造 HID 协议包（旧格式 EC 文字帧）
    /// </summary>
    public static byte[] BuildText(string text)
    {
        // 必须按 UTF-8 字节数截断。原来按「50 个字符」截断：50 个汉字是 150 字节，
        // 会拼出超过 64 字节的帧，真机写入直接报参数错误，这一条文字（连同后面的分片帧）
        // 整个发不出去。v1.4.7 上表现为：超过 18 个汉字的歌名不显示。
        var textBytes = Encoding.UTF8.GetBytes(text);
        if (textBytes.Length > LegacyTextMaxBytes)
            textBytes = TruncateUtf8(textBytes, LegacyTextMaxBytes);
        var textLen = (byte)textBytes.Length;
        // 有效载荷长度 = TextLen(1) + Text(N) + Checksum(1)
        var totalLen = (ushort)(1 + textLen + 1);

        var list = TextHeader.ToList();

        // TotalLen (2 bytes, little-endian)
        list.AddRange(BitConverter.GetBytes(totalLen));

        // TextLen (1 byte)
        list.Add(textLen);

        // Text bytes
        list.AddRange(textBytes);

        // Checksum (1 byte)
        list.Add(byte.Parse(Checksum(textBytes).ToString()));

        return Build(list);
    }

    /// <summary>
    /// 转换布局枚举到对应的 HID 包字节数组
    /// </summary>
    public static (byte R, byte G, byte B) CurrentColor { get; set; } = (0xf0, 0xb4, 0xc8);

    /// <summary>
    /// 转换布局枚举到对应的 HID 包字节数组
    /// </summary>
    public static byte[] ConvertLayout(HaloPixelTextLayout haloPixelTextLayout)
    {
        byte[] payload = haloPixelTextLayout switch
        {
            HaloPixelTextLayout.Left => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x00, 0xff],
            HaloPixelTextLayout.Center => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x01, 0xff],
            HaloPixelTextLayout.Right => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x02, 0xff],
            HaloPixelTextLayout.Stretch => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x03, 0xff],
            HaloPixelTextLayout.ScrollLeftToRight => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x01, 0x00, 0xff],
            HaloPixelTextLayout.ScrollRightToLeft => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x01, 0x01, 0xff],
            _ => [],
        };

        if (payload.Length == 0) return [];

        var list = new List<byte> { 0x2e, 0xaa, 0xec, 0xef, 0x00, 0x09 };
        list.AddRange(payload);

        int acc = 124;
        foreach (var b in payload)
        {
            acc += b + 2;
        }
        list.Add((byte)(acc % 256));
        list.Add(0x00);

        return Build(list);
    }

    public static byte[] ConvertUIModel(HaloPixelUIModel haloPixelUIModel)
    {
        byte[] payload = haloPixelUIModel switch
        {
            HaloPixelUIModel.Clock => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x00, 0xff, 0xff],
            HaloPixelUIModel.Game => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x01, 0xff, 0xff],
            HaloPixelUIModel.Work => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x02, 0xff, 0xff],
            HaloPixelUIModel.Read => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x03, 0xff, 0xff],
            HaloPixelUIModel.Cats => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x04, 0xff, 0xff],
            HaloPixelUIModel.Dogs => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x05, 0xff, 0xff],
            HaloPixelUIModel.Memes => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x06, 0xff, 0xff],
            HaloPixelUIModel.Cyber => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x07, 0xff, 0xff],
            HaloPixelUIModel.Waves => [0x02, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x01, 0x08, 0xff, 0xff],
            _ => [],
        };

        if (payload.Length == 0) return [];

        var list = new List<byte> { 0x2e, 0xaa, 0xec, 0xef, 0x00, 0x09 };
        list.AddRange(payload);

        int acc = 124;
        foreach (var b in payload)
        {
            acc += b + 2;
        }
        list.Add((byte)(acc % 256));
        list.Add(0x00);

        return Build(list);
    }

    /// <summary>
    /// 构造 HID 协议包
    /// </summary>
    public static byte[] Build(byte[] bytes) => Build(bytes.ToList());

    /// <summary>
    /// 构造 HID 协议包
    /// </summary>
    public static byte[] Build(List<byte> bytes)
    {
        // Padding 补 0 到固定长度（64 字节）
        while (bytes.Count < FixedPacketLength)
            bytes.Add(0x00);

        return [.. bytes];
    }

    /// <summary>
    /// 校验算法
    /// </summary>
    public static int Checksum(byte[] textBytes)
    {
        var acc = 128;
        foreach (var ch in textBytes.Select(v => (char)v))
        {
            acc += ch + 2;
        }
        return acc % 256;
    }

    /// <summary>
    /// 构造 ED 变体文字包（2026 新固件协议：设备类型字节 0xED，长度大端，校验和 = 从 AA 起求和）。
    /// 旧固件对 ED 帧静默忽略（实测），因此与 EC 帧同时发送可兼容两代固件。
    /// 参考实机验证记录：2E AA ED E8 | lenHi lenLo | 00 textLen utf8... | Σ(pkt[1:])&0xFF
    /// </summary>
    public static byte[] BuildTextEd(string text)
    {
        var textBytes = Encoding.UTF8.GetBytes(text);
        // ED 规范按 UTF-8 字节数限 48（新固件文档：≤48 字节）
        if (textBytes.Length > 48)
        {
            var cut = new byte[48];
            Array.Copy(textBytes, cut, 48);
            textBytes = cut;
        }
        var textLen = (byte)textBytes.Length;
        var payloadLen = (ushort)(2 + textLen + 1); // 00 + textLen 字节 + Checksum

        var list = new List<byte> { 0x2E, 0xAA, 0xED, 0xE8 };
        // 长度字段：高字节在前（大端），与 BitConverter 小端相反
        list.Add((byte)(payloadLen >> 8));
        list.Add((byte)(payloadLen & 0xFF));
        list.Add(0x00);
        list.Add(textLen);
        list.AddRange(textBytes);
        // 校验和：从 AA（index 1）到文本末尾求和 mod 256
        var acc = 0;
        for (var i = 1; i < list.Count; i++)
            acc += list[i];
        list.Add((byte)(acc % 256));

        return Build(list);
    }

    /// <summary>
    /// 构造 ED 变体布局包（与 ConvertLayout 同 payload，ED 帧头/长度/校验规范）。
    /// </summary>
    public static byte[] ConvertLayoutEd(HaloPixelTextLayout haloPixelTextLayout)
    {
        byte[] payload = haloPixelTextLayout switch
        {
            HaloPixelTextLayout.Left => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x00, 0xff],
            HaloPixelTextLayout.Center => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x01, 0xff],
            HaloPixelTextLayout.Right => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x02, 0xff],
            HaloPixelTextLayout.Stretch => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x00, 0x03, 0xff],
            HaloPixelTextLayout.ScrollLeftToRight => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x01, 0x00, 0xff],
            HaloPixelTextLayout.ScrollRightToLeft => [0x01, CurrentColor.R, CurrentColor.G, CurrentColor.B, 0x00, 0x02, 0x01, 0x01, 0xff],
            _ => [],
        };

        if (payload.Length == 0) return [];

        return BuildEdFrame(0xEF, payload);
    }

    /// <summary>
    /// 按 ED 规范组帧：2E AA ED cmd | lenHi lenLo | payload | Σ(pkt[1:])&0xFF
    /// </summary>
    private static byte[] BuildEdFrame(byte cmd, byte[] payload)
    {
        var totalLen = (ushort)(payload.Length + 1);
        var list = new List<byte> { 0x2E, 0xAA, 0xED, cmd };
        list.Add((byte)(totalLen >> 8));
        list.Add((byte)(totalLen & 0xFF));
        list.AddRange(payload);
        var acc = 0;
        for (var i = 1; i < list.Count; i++)
            acc += list[i];
        list.Add((byte)(acc % 256));
        return Build(list);
    }

    /// <summary>
    /// TempoHub 1.3.3 官方通用组帧（逆向自 EDIFIER TempoHub.exe 内 driver/edifier_driver.py）：
    /// COMMON=0x2E, HEADER=0xAA, DEVICE_TYPES=[EC,ED]，帧 = [2E AA type cmd] + 大端长度(payload 长度，不含 CRC) + payload + Σ(从 AA 起全部字节)&0xFF。
    /// 官方软件对 EC/ED 两代设备统一使用此组帧。
    /// </summary>
    public static byte[] BuildOfficialFrame(byte deviceType, byte cmd, byte[] payload)
    {
        var list = new List<byte> { 0x2E, 0xAA, deviceType, cmd };
        list.Add((byte)(payload.Length >> 8));
        list.Add((byte)(payload.Length & 0xFF));
        list.AddRange(payload);
        var acc = 0;
        for (var i = 1; i < list.Count; i++)
            acc += list[i];
        list.Add((byte)(acc & 0xFF));
        return Build(list);
    }

    /// <summary>
    /// 官方歌词文本帧（TempoHub hz_sound_box_qq_music_model._on_lyric_text_changed 逆向）：
    /// CM_E8(0xE8) 命令，payload = [source_id=0x0E, 全文总字节长, UTF-8 分片(≤55B/包)]。
    /// 日志原文："[QQMusic Model] CM_E8 发送歌词行, source_id=0x0E, 长度="。
    /// deviceType 传 0xEC（旧设备线格式）或 0xED（新设备线格式）。
    /// </summary>
    public const byte LyricSourceId = 0x0E;

    public static byte[] BuildLyricTextOfficial(byte deviceType, string text)
    {
        var textBytes = Encoding.UTF8.GetBytes(text);
        if (textBytes.Length > 55)
        {
            var cut = new byte[55];
            Array.Copy(textBytes, cut, 55);
            textBytes = cut;
        }
        return BuildOfficialFrame(deviceType, 0xE8, BuildLyricPayload(textBytes, textBytes.Length));
    }

    /// <summary>单帧歌词分片上限（官方 _on_lyric_text_changed 的 package_max_length=55）。</summary>
    public const int LyricChunkBytes = 55;

    /// <summary>
    /// 按官方分片规则构造歌词帧列表：
    /// 每帧 payload 都是 [0x0E, 全文总字节长, 本片字节(≤55B)]，长行分多帧发送而不是截断。
    /// </summary>
    public static List<byte[]> BuildLyricTextChunks(byte deviceType, string text)
    {
        var all = Encoding.UTF8.GetBytes(text);
        var frames = new List<byte[]>();
        if (all.Length == 0)
        {
            frames.Add(BuildOfficialFrame(deviceType, 0xE8, BuildLyricPayload([], 0)));
            return frames;
        }
        var total = all.Length;
        var offset = 0;
        while (offset < total)
        {
            var size = Math.Min(LyricChunkBytes, total - offset);
            // 分片起点落在字符边界上，避免把一个汉字切成两半
            while (size > 1 && offset + size < total && (all[offset + size] & 0xC0) == 0x80)
                size--;
            var chunk = new byte[size];
            Array.Copy(all, offset, chunk, 0, size);
            frames.Add(BuildOfficialFrame(deviceType, 0xE8, BuildLyricPayload(chunk, total)));
            offset += size;
        }
        return frames;
    }

    /// <summary>把 UTF-8 字节截到不超过 maxBytes，且不留下半个字符。</summary>
    private static byte[] TruncateUtf8(byte[] bytes, int maxBytes)
    {
        var size = Math.Min(maxBytes, bytes.Length);
        // 0b10xxxxxx 是续字节：截断点落在字符中间时往前退
        while (size > 0 && (bytes[size] & 0xC0) == 0x80)
            size--;
        var cut = new byte[size];
        Array.Copy(bytes, cut, size);
        return cut;
    }

    private static byte[] BuildLyricPayload(byte[] chunk, int totalLength)
    {
        var payload = new byte[2 + chunk.Length];
        payload[0] = LyricSourceId;
        payload[1] = (byte)Math.Min(totalLength, 255);
        Array.Copy(chunk, 0, payload, 2, chunk.Length);
        return payload;
    }

    /// <summary>
    /// TempoHub 基础信息查询帧（CM_65，官方代码中唯一免加密命令）。
    /// 响应 payload 含 [version, encryption, max_length]（driver/common.encrypt 逆向：
    /// encryption 0x10=XOR 0xA5、0x30=按位取反、0x31=XTEA、0=不加密）。
    /// </summary>
    public static byte[] BuildBaseQuery(byte deviceType) =>
        BuildOfficialFrame(deviceType, 0x65, []);

    /// <summary>
    /// 像素屏模式帧（TempoHub pixel_screen_set 逆向，命令 CM_EF）：
    /// payload = [action, r, g, b, mode_group_index, mode_index, opt0, opt1, opt2]。
    /// action=2 为开关/模式设置；mode_index=0 表示音乐/歌词（MUSIC），1 表示场景（SCENE）。
    /// 官方歌词路径（通用 sound_box 模块，2026 强化版 PRO 走此路径）在推文字前必须先发
    /// action=2 / mode_index=0 / opt0=0 的「音乐模式开启」帧，否则屏幕停在自己的场景（如律动波浪）。
    /// 旧款固件会应答该帧但不切换（其歌词模式走 ED 线 CM_ED02），因此对旧款无副作用。
    /// </summary>
    public const byte MusicModeIndex = 0x00;

    /// <summary>场景模式（DevicePixelSettingType.SCENE=1）：回主屏幕时用它恢复设备原有场景。</summary>
    public const byte SceneModeIndex = 0x01;

    /// <summary>
    /// 花再（HZ）/AI 版像素屏设置帧 —— CM_ED02，走 ED 线：
    /// 2E AA ED 02 &lt;lenHi lenLo&gt; &lt;payload&gt; &lt;CRC&gt;
    /// 官方 ECDriver.hz_pixel_screen_set → edifier_send_payload(CM_ED02=258) → devType=0xED, cmd=0x02。
    /// payload 两种已知用法：
    ///   打开显示层： [0x01, 0x00, 0x01]                    （Halo Pixelbar AI 实测有效）
    ///   歌词开关  ： [group, 0x03, 0x00, 开关, 显示模式]    （HzSoundBoxPixelMusicLyricModel 逆向）
    /// 对 AI 版禁止再发 0xEF —— 实测会关闭显示层导致黑屏。
    /// </summary>
    public static byte[] BuildHzPixelScreenSet(params byte[] payload) =>
        BuildOfficialFrame(0xED, 0x02, payload);

    /// <summary>AI 版打开显示层帧：ED02 [01, 00, 01]。</summary>
    public static byte[] BuildHzScreenOn() => BuildHzPixelScreenSet(0x01, 0x00, 0x01);

    /// <summary>
    /// AI 版歌词开关帧：ED02 [group, 03, 00, 开关, 歌词样式]。
    /// 官方「开启 / 关闭情绪歌词」按钮发的就是它（HzSoundBoxPixelMusicLyricModel 逆向）。
    /// 最后一个字节是设备状态包 payload[4] 的 lyrics_display_mode，必须原样回填设备回报的值：
    /// 它的取值编码没有完全吃透（三台 AI 版实测回报都是 0，而官方代码在未取到状态时默认发 1），
    /// 自行填值会改掉用户在官方 app 里选的歌词动画。
    /// 本软件不主动替用户开启情绪歌词，只在「回主屏幕」时临时关闭、来歌词时按原样式恢复。
    /// </summary>
    public static byte[] BuildHzLyricSwitch(byte modeGroupIndex, bool enabled, byte displayMode) =>
        BuildHzPixelScreenSet(modeGroupIndex, 0x03, 0x00, (byte)(enabled ? 1 : 0), displayMode);

    /// <summary>
    /// 像素屏状态查询帧（CM_EE）。旧款 / 强化版应答 payload =
    /// [action, r, g, b, mode_group_index, mode_index, opt0..opt5]（官方 pixel_screen_parse），
    /// mode_index=1 时 opt0 是当前场景模板（0 = 时钟）。
    /// AI 版对同一查询回的是 ED 01 状态包，见 HaloPixelDevice.ReadDeviceState。
    /// </summary>
    public static byte[] BuildPixelStateQuery() => BuildOfficialFrame(0xEC, 0xEE, []);

    public static byte[] BuildPixelModeSet(byte deviceType, byte action, byte modeIndex,
        byte opt0, byte opt1, byte opt2)
    {
        var payload = new byte[]
        {
            action, CurrentColor.R, CurrentColor.G, CurrentColor.B,
            0x00, modeIndex, opt0, opt1, opt2,
        };
        return BuildOfficialFrame(deviceType, 0xEF, payload);
    }

    /// <summary>
    /// 场景恢复帧（旧款 / 强化版回主屏幕用）：CM_EF action=2，切回场景模式并指定模板。
    /// payload = [2, r, g, b, group, SCENE(1), template, 0xFF, 0xFF]，颜色 / 分组 / 模板
    /// 取自连接时读到的设备状态，因此回到的是设备原本的场景，而不是一律改成时钟。
    /// 模板 0 = 时钟。
    /// </summary>
    public static byte[] BuildPixelSceneSet(byte r, byte g, byte b, byte group, byte template) =>
        BuildOfficialFrame(0xEC, 0xEF, [0x02, r, g, b, group, SceneModeIndex, template, 0xFF, 0xFF]);
}
