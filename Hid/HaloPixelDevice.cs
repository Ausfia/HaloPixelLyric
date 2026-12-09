using System.Threading;
using HaloPixelLyric.Hid.Models;
using HidSharp;

namespace HaloPixelLyric.Hid;

/// <summary>连接时读到的像素屏场景（旧款 / 强化版 CM_EE 状态包）。</summary>
public sealed record PixelScene(byte R, byte G, byte B, byte Group, byte ModeIndex, byte Template);

/// <summary>AI 版歌词层状态（ED 01 状态包）：情绪歌词开关与歌词样式。</summary>
public sealed record AiLyricState(int Switch, byte Style);

public partial class HaloPixelDevice
{
    public HidDevice? CurrentDevice { get; set; }

    /// <summary>设备 PID（旧款 0xA106，强化版 PRO 0xA160，AI 版 0xA147），用于日志与支持排查。</summary>
    public int ProductId => CurrentDevice?.ProductID ?? 0;

    /// <summary>型号名（依据 TempoHub 官方枚举），用于日志显示。</summary>
    public string ModelName => ProductId switch
    {
        PidLegacy => "旧款",
        PidPro => "强化版PRO",
        PidAi => "AI版",
        _ => "未知型号",
    };

    /// <summary>
    /// 设备型号常量（TempoHub 1.3.3 官方 ProductOptionPid 枚举逆向）。
    /// </summary>
    public const int PidLegacy = 0xA106;  // HALO_PIXEL_BAR 旧款：文字帧直显，无需模式帧
    public const int PidPro = 0xA160;     // HALO_PIXEL_BAR_PRO 强化版：需 CM_EF 开歌词模式（实测有效）
    public const int PidAi = 0xA147;      // HALO_PIXEL_BAR_AI：模式帧语义不同（opt0=1+选项索引），
                                          // PRO 的模式帧会导致灭屏/固件复位（两位 AI 版用户实测），
                                          // 文字帧有效。只发 EC 官方文字帧，其余全部禁发。

    /// <summary>上次发送「音乐/歌词模式」帧的时间，用于节流重发。</summary>
    private DateTime _lastMusicModeUtc = DateTime.MinValue;

    /// <summary>连接时设备所在的场景（仅当当时处于场景模式）。旧款 / 强化版回主屏幕时原样恢复。</summary>
    private PixelScene? _homeScene;

    /// <summary>连接时 AI 版的情绪歌词开关与样式。</summary>
    private AiLyricState? _aiLyric;

    /// <summary>AI 版歌词层状态（连接时读取；回主屏幕 / 恢复后同步更新）。非 AI 版为 null。</summary>
    public AiLyricState? AiLyric => _aiLyric;

    /// <summary>回主屏幕时本软件临时关闭了 AI 版歌词层，下一次推文字时按原样式开回来。</summary>
    private bool _aiLyricSuspended;

    /// <summary>AI 版歌词层当前是否处于「本软件临时关闭」状态（供 LyricService 持久化记录）。</summary>
    public bool AiLyricSuspended => _aiLyricSuspended;

    public bool Initialize()
    {
        if (GetPixelDevice().FirstOrDefault() is HidDevice device)
        {
            CurrentDevice = device;
            return true;
        }
        else
        {
            return false;
        }
    }

    /// <summary>AI 版像素屏模式组索引（官方 ED01 状态 Byte0，Halo PixelBar AI 固定 0x01）。</summary>
    private const byte HzModeGroupIndex = 0x01;

    /// <summary>
    /// 按型号声明显示状态。
    /// - 强化版 PRO（0xA160）：CM_EF action=2 进歌词模式（实测有效），30 秒节流。
    /// - AI 版（0xA147）：ED02 维持显示层，2 秒节流。严禁发 0xEF——会被这代固件当成关闭音乐可视化而黑屏。
    ///   不替用户开情绪歌词、不改歌词样式（由用户在官方 app 里设置）；
    ///   唯一例外是回主屏幕时临时关过歌词层，这时按原样式开回来。
    /// - 旧款（0xA106）：应答但不执行，无需发送。
    /// </summary>
    private void EnsureMusicMode(HidStream stream)
    {
        if (ProductId != PidPro && ProductId != PidAi)
            return;
        if (ProductId == PidPro)
        {
            if ((DateTime.UtcNow - _lastMusicModeUtc).TotalSeconds < 30)
                return;
            // 官方代码为 EC 线 CM_EF（sound_box_pixel_music_lyric_model），只发 EC 版
            stream.Write(HidPacketBuilder.BuildPixelModeSet(
                0xEC, 0x02, HidPacketBuilder.MusicModeIndex, 0x00, 0xFF, 0xFF));
        }
        else
        {
            // AI 版（A147）：只用 ED02，禁止发任何 0xEF 帧
            // （0xEF 会被固件当成「关闭音乐可视化」，屏幕黑一下；社区实测结论）。
            // [01,00,01] 打开显示层（否则整屏黑）。
            if (_aiLyricSuspended && _aiLyric is { Switch: 1 })
            {
                stream.Write(HidPacketBuilder.BuildHzLyricSwitch(HzModeGroupIndex, true, _aiLyric.Style));
                _aiLyricSuspended = false;
                Thread.Sleep(10);
            }
            if ((DateTime.UtcNow - _lastMusicModeUtc).TotalSeconds < 2)
                return;
            stream.Write(HidPacketBuilder.BuildHzScreenOn());
        }
        Thread.Sleep(5);
        _lastMusicModeUtc = DateTime.UtcNow;
    }

    public void ShowText(string text)
    {
        using var stream = CurrentDevice?.Open();
        if (stream != null)
            EnsureMusicMode(stream);
        List<byte[]> frames;
        if (ProductId == PidAi)
        {
            // AI 版（A147）：官方 EC 歌词帧实测有效（用户反馈"官方打开后出现几秒歌词"即此帧）。
            // 其余帧（旧 EC/社区 ED/官方 ED/模式帧）语义不明且有灭屏/复位风险，禁发。
            // 长行按官方规则分片（每帧 ≤55 字节，payload 仍带全文总长），不截断。
            frames = HidPacketBuilder.BuildLyricTextChunks(0xEC, text);
        }
        else
        {
            // 旧款/PRO/未知型号：四帧覆盖策略（依据 TempoHub 1.3.3 官方协议逆向 + 社区实机验证）：
            // 1. 旧 EC 帧（本机旧款实机验证有效）
            // 2. 官方 EC 歌词通道帧 source_id=0x0E（TempoHub 推 PixelBar 歌词的确切发法）
            // 3. 社区 ED 帧 source_id=0x00（Seraph310 实机验证格式）
            // 4. 官方 ED 歌词通道帧 source_id=0x0E（新设备线格式 + 官方载荷结构）
            // 不认识的帧被固件静默忽略，多帧无副作用；若设备启用加密（encryption≠0）则全部无效，
            // 需用诊断包 PixelBarProbe 的 CM_65 基础查询确认。
            frames =
            [
                HidPacketBuilder.BuildText(text),
                .. HidPacketBuilder.BuildLyricTextChunks(0xEC, text),
                HidPacketBuilder.BuildTextEd(text),
                .. HidPacketBuilder.BuildLyricTextChunks(0xED, text),
            ];
        }
        foreach (var frame in frames)
        {
            stream?.Write(frame);
            Thread.Sleep(5); // HID 写间隔，避免连续 64B 报文挤占设备缓冲
        }
        stream?.Close();
    }

    /// <summary>
    /// 返回主屏幕。按型号分流：
    /// - 旧款 / 强化版：切回连接时读到的场景（没读到则回时钟），颜色与模板原样恢复。
    /// - AI 版：临时关闭歌词层（官方「关闭情绪歌词」按钮同款帧），样式值原样回填；
    ///   用户本来就没开情绪歌词、或状态未知时不动设备。
    /// 之后下一次推文字会重新声明歌词模式。
    /// </summary>
    public void ShowHome()
    {
        using var stream = CurrentDevice?.Open();
        if (stream == null) return;
        if (ProductId == PidAi)
        {
            if (_aiLyric is { Switch: 1 })
            {
                stream.Write(HidPacketBuilder.BuildHzLyricSwitch(HzModeGroupIndex, false, _aiLyric.Style));
                _aiLyricSuspended = true;
            }
        }
        else
        {
            var scene = _homeScene;
            var color = HidPacketBuilder.CurrentColor;
            stream.Write(HidPacketBuilder.BuildPixelSceneSet(
                scene?.R ?? color.R, scene?.G ?? color.G, scene?.B ?? color.B,
                scene?.Group ?? 0x00, scene?.Template ?? 0x00));
        }
        // 强化版 / AI 版的歌词模式是节流重发的，回主屏幕后必须强制重发，否则文字出不来
        _lastMusicModeUtc = DateTime.MinValue;
    }

    /// <summary>
    /// 连接后调用一次：查询像素屏状态，记下「主屏幕」的原始样子。只读，不改设备。
    /// 返回用于日志的描述。
    /// </summary>
    public string ReadDeviceState()
    {
        using var stream = CurrentDevice?.Open();
        if (stream == null)
            return "设备句柄打不开，未读取状态";
        var (scene, ai) = QueryState(stream);
        if (ProductId == PidAi)
        {
            _aiLyric = ai;
            return ai is null
                ? "未读到像素屏状态"
                : $"情绪歌词{(ai.Switch == 1 ? "已开启" : "未开启")}（样式 {ai.Style}）";
        }
        _homeScene = scene is { ModeIndex: 1 } ? scene : null;
        return scene is null
            ? "未读到像素屏状态，回主屏幕时使用时钟"
            : scene.ModeIndex == 1
                ? $"主屏幕场景：模板 {scene.Template}"
                : $"屏幕处于模式 {scene.ModeIndex}，回主屏幕时使用时钟";
    }

    /// <summary>
    /// AI 版：上一次回主屏幕后，程序在恢复前退出了（LyricService 持久化记录了这一点）。
    /// 启动时把歌词层按原样式开回来——只恢复本软件自己关掉的，不替用户新开。
    /// 返回用于日志的描述。
    /// </summary>
    public string RestoreAiLyric()
    {
        if (ProductId != PidAi || _aiLyric is not { Switch: 0 })
            return "无需恢复";
        using var stream = CurrentDevice?.Open();
        if (stream == null)
            return "设备句柄打不开，未能恢复情绪歌词";
        var style = _aiLyric.Style;
        stream.Write(HidPacketBuilder.BuildHzLyricSwitch(HzModeGroupIndex, true, style));
        Thread.Sleep(200);
        var (_, ai) = QueryState(stream);
        if (ai is { Switch: 1 })
        {
            _aiLyric = ai;
            return $"已恢复上次临时关闭的情绪歌词（样式 {ai.Style}）";
        }
        _aiLyric = ai ?? _aiLyric;
        return $"已发送恢复帧，但设备回报的情绪歌词开关为 {(ai is null ? "未读到" : ai.Switch.ToString())}";
    }

    /// <summary>发状态查询并等应答。两种应答同出一条查询：旧款 / 强化版回 EC EE，AI 版回 ED 01。</summary>
    private static (PixelScene? Scene, AiLyricState? Ai) QueryState(HidStream stream)
    {
        stream.Write(HidPacketBuilder.BuildPixelStateQuery());
        PixelScene? scene = null;
        AiLyricState? ai = null;
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (scene is null && ai is null && DateTime.UtcNow < deadline)
        {
            var report = ReadReport(stream, 400);
            if (report is null) continue;
            ParseStateReport(report, ref scene, ref ai);
        }
        return (scene, ai);
    }

    /// <summary>
    /// 从一条设备上报里解析状态应答。同一个查询两种应答：旧款 / 强化版回 EC EE，AI 版回 ED 01。
    /// 输入队列里可能夹着文字回执（2F CC）等其它上报，所以按 2F BB 帧头逐个找，只认这两种。
    /// - EC EE（官方 pixel_screen_parse）：[action, r, g, b, mode_group_index, mode_index, opt0..]
    /// - ED 01（官方 hz_pixel_screen_parse）：payload[3]=lyrics_switch，payload[4]=lyrics_display_mode。
    ///   三位 AI 版用户实测状态包交叉验证：情绪歌词开着时 payload[3]=01，关着时为 00。
    /// </summary>
    public static void ParseStateReport(byte[] report, ref PixelScene? scene, ref AiLyricState? ai)
    {
        for (var i = 0; i + 6 <= report.Length; i++)
        {
            if (report[i] != 0x2F || report[i + 1] != 0xBB) continue;
            var type = report[i + 2];
            var cmd = report[i + 3];
            var len = (report[i + 4] << 8) | report[i + 5];
            if (len < 5 || i + 7 + len > report.Length) continue;
            // 帧尾校验和 = Σ(从 AA 起到载荷末尾) & 0xFF，与发送方向相同（官方 add_crc）。
            // AI 版状态包、文字回执、基础查询等用户实测应答全部符合，不符合的不是完整帧。
            var end = i + 6 + len;
            var acc = 0;
            for (var j = i + 1; j < end; j++)
                acc += report[j];
            if ((acc & 0xFF) != report[end]) continue;
            var p = i + 6;
            if (type == 0xED && cmd == 0x01)
                ai = new AiLyricState(report[p + 3], report[p + 4]);
            else if (cmd == 0xEE)
                scene = new PixelScene(report[p + 1], report[p + 2], report[p + 3],
                    report[p + 4], report[p + 5], report[p + 6]);
        }
    }

    /// <summary>
    /// 读一条设备上报，最多等 timeoutMs。HidSharp 的 Read 没有超时参数且会阻塞，
    /// 所以放到后台线程；超时后由调用方的 using 关闭句柄，让挂起的读取以异常结束。
    /// </summary>
    private static byte[]? ReadReport(HidStream stream, int timeoutMs)
    {
        byte[]? report = null;
        using var done = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            try
            {
                var buffer = new byte[65];
                if (stream.Read(buffer) > 0)
                    report = buffer;
            }
            catch { /* 句柄关闭时读取以异常结束，属预期 */ }
            finally { done.Set(); }
        }) { IsBackground = true, Name = "HaloPixelLyric.HidRead" };
        reader.Start();
        return done.Wait(timeoutMs) ? report : null;
    }

    public void SetTextLayout(HaloPixelTextLayout layout)
    {
        if (ProductId == PidAi)
            return; // AI 版布局帧语义不明（SPACE 类载荷），实测会造成异常，禁发
        using var stream = CurrentDevice?.Open();
        var package = new byte[64];
        var data = HidPacketBuilder.Build(HidPacketBuilder.ConvertLayout(layout));
        Array.Copy(data, package, data.Length);
        stream?.Write(package);

        var edData = HidPacketBuilder.ConvertLayoutEd(layout);
        if (edData.Length > 0)
        {
            var edPackage = new byte[64];
            Array.Copy(edData, edPackage, edData.Length);
            stream?.Write(edPackage);
        }
        stream?.Close();
    }

    public void SetUIModel(HaloPixelUIModel haloPixelUIModel)
    {
        if (haloPixelUIModel == HaloPixelUIModel.Clock)
        {
            ShowHome();
            return;
        }
        if (ProductId == PidAi)
            return; // AI 版场景帧语义不同，禁发
        using var stream = CurrentDevice?.Open();
        var package = new byte[64];
        var data = HidPacketBuilder.Build(HidPacketBuilder.ConvertUIModel(haloPixelUIModel));
        Array.Copy(data, package, data.Length);
        stream?.Write(package);
        stream?.Close();
    }

    public static IEnumerable<HidDevice> GetPixelDevice()
    {
        var byName = new List<HidDevice>();
        var byVendor = new List<HidDevice>();
        foreach (var device in DeviceList.Local.GetHidDevices())
        {
            // 漫步者/花再 USB VID（社区生态全部项目一致使用 0x2D99）
            if (device.VendorID != 0x2D99)
                continue;
            try
            {
                if (device.GetMaxInputReportLength() == 64)
                {
                    byVendor.Add(device);
                    if (device.GetFriendlyName().Contains("花再 Halo PixelBar"))
                        byName.Add(device);
                }
            }
            catch { }
        }
        // 优先名称匹配；名称变化（如新硬件型号）时回退到 VID+64字节报告匹配
        return byName.Count > 0 ? byName : byVendor;
    }
}
