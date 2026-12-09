namespace HaloPixelLyric;

/// <summary>
/// 「返回主屏幕」状态机（纯逻辑，无 IO，便于脱离设备推演）。
///
/// 三种情况回主屏幕：
///   Paused    暂停 / 停止播放（进度流断开 3 秒）
///   NoLyric   纯音乐等没有歌词的歌（歌名显示 3 秒后）
///   StaleLine 同一句歌词超过 15 秒没有更新（长间奏、整首只有一行的「纯音乐，请欣赏」）
///
/// 恢复策略不同：
///   暂停 / 无歌词 → 恢复播放时立即重推当前句，不必等到下一句；
///   歌词停太久   → 停留在主屏幕，直到出现新的歌词行才回来
///                  （否则同一句会被反复重推，屏幕来回跳）。
///
/// 实例需跨 CDP 重连保持：网易云约 31 秒断开一次调试口，每次重连都会重新从进度定位当前句，
/// 若状态随之重置，会出现「回主屏幕 → 重连重推同一句 → 又回主屏幕」的抖动。
/// </summary>
public sealed class HomeScreenTracker
{
    /// <summary>暂停 / 无歌词多少秒后回主屏幕。</summary>
    public const double PauseSeconds = 3;

    /// <summary>同一句歌词多少秒没有更新后回主屏幕。</summary>
    public const double StaleSeconds = 15;

    public enum HomeReason
    {
        None,
        Paused,
        NoLyric,
        StaleLine,
    }

    public enum Step
    {
        None,
        GoHome,
        Resume,
    }

    private DateTimeOffset _idleSince = DateTimeOffset.MinValue;
    private DateTimeOffset _lastTextAt = DateTimeOffset.MinValue;
    private string _stalePlayId = "";
    private double _staleLineStartMs = -1;

    /// <summary>屏幕当前是否处于主屏幕（由本软件切过去的）。</summary>
    public bool AtHome { get; private set; }

    public HomeReason Reason { get; private set; }

    /// <summary>
    /// 每个轮询周期调用一次。
    /// streamAlive：播放进度流是否活跃；noLyric：当前歌曲确认没有歌词。
    /// </summary>
    public Step Tick(bool streamAlive, bool noLyric, DateTimeOffset now)
    {
        if (!streamAlive || noLyric)
        {
            if (_idleSince == DateTimeOffset.MinValue)
                _idleSince = now;
            if (!AtHome && (now - _idleSince).TotalSeconds >= PauseSeconds)
            {
                AtHome = true;
                Reason = noLyric ? HomeReason.NoLyric : HomeReason.Paused;
                return Step.GoHome;
            }
            return Step.None;
        }

        _idleSince = DateTimeOffset.MinValue;
        if (AtHome)
        {
            if (Reason == HomeReason.StaleLine)
                return Step.None;   // 等新的歌词行，不主动回来
            AtHome = false;
            Reason = HomeReason.None;
            return Step.Resume;
        }

        if (_lastTextAt != DateTimeOffset.MinValue && (now - _lastTextAt).TotalSeconds >= StaleSeconds)
        {
            AtHome = true;
            Reason = HomeReason.StaleLine;
            return Step.GoHome;
        }
        return Step.None;
    }

    /// <summary>
    /// 因歌词停太久回主屏幕时调用，记下当时屏幕上那一句。
    /// 之后仍定位到这一句（包括 CDP 重连后重新定位）就不重推，直到换行。
    /// </summary>
    public void MarkStaleLine(string playId, LyricLine? line)
    {
        _stalePlayId = playId;
        _staleLineStartMs = line?.StartMs ?? -1;
    }

    public bool IsStaleLine(string playId, double lineStartMs) =>
        AtHome && Reason == HomeReason.StaleLine
        && playId == _stalePlayId
        && Math.Abs(lineStartMs - _staleLineStartMs) < 0.5;

    /// <summary>每次成功向屏幕推送文字后调用。</summary>
    public void TextPushed(DateTimeOffset now)
    {
        _lastTextAt = now;
        _idleSince = DateTimeOffset.MinValue;
        AtHome = false;
        Reason = HomeReason.None;
        _staleLineStartMs = -1;
    }
}
