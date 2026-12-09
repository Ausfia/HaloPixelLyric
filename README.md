# HaloPixelLyric — 网易云歌词 → 花再 Halo PixelBar 像素屏

轻量级单文件工具：把网易云音乐正在播放的歌词实时推送到 **花再 Halo PixelBar** 像素屏。

> 🇨🇳 国内用户：下载与克隆建议走 [Gitee 镜像](https://gitee.com/xia-qiuyu/HaloPixelLyric)（同步更新，附件下载更快）。
> **三个型号均已支持：旧款、2026 强化版、AI 版（v1.4.7 起经 AI 版用户实测确认），直接下载最新版即可。**
> **AI 版用户：第一次使用前，记得先在官方 TempoHub 里把「情绪歌词」打开一次**，之后可以关掉官方软件。
> 这一步只需做一次，不做的话屏幕不会显示歌词（旧款和强化版不需要）。

它通过 **CDP（Chrome DevTools Protocol）** 读取网易云 CEF 页面里的**原生播放进度事件**
（`audioplayer.onPlayProgress`，30Hz），再用歌曲时间轴对歌词定位与分页。
不注入 DLL、不读写进程内存、不依赖网易云版本偏移；网易云窗口最小化、切到托盘、
不开桌面歌词，都不影响歌词同步。

![界面](./docs/screenshot.png)

> 本项目是完全 vibe coding 的产物：由 [ZCode](https://zcode.dev)（模型 **GLM-5.3**）与本人
> 通过自然语言协作完成——从方案调研、可行性实测、全部代码到发布打包，均由 AI 编写，
> 本人仅仅负责提出需求、实测体验与方向决策。功劳归于 AI 协作，不归于个人。

## 特性

- **与网易云 UI 彻底解耦**：订阅原生进度事件流，而不是读 DOM 的“当前歌词”标记；
  托盘运行、最小化、关闭桌面歌词都能持续工作
- **进度驱动显示**：当前行与翻页由歌曲时间轴决定，暂停/拖动进度条/切歌天然正确
- **自动返回主屏幕**：暂停约 5 秒、纯音乐 3 秒后，或同一句歌词 15 秒没有更新（长间奏）时，
  像素屏自动回到它原本的主屏幕场景；继续播放立即恢复歌词
- **长句智能分页**：超过屏幕宽度（全角 16 字 / 半角 32 字符）自动分页，优先在空格/标点处断开，
  两页均衡，不出现孤字尾页
- **间奏异常钳制**：识别网易云“间奏前一句 + 整段间奏”被计为单句时长的时间戳问题
- **无歌词歌曲处理**：纯音乐/无词歌曲显示一次歌名，随后返回主屏幕，不反复刷屏
- **断线自愈**：网易云 CEF 的 watchdog 约每 31 秒断开一次 CDP 连接，自动重连并重新注入（约 0.2 秒）
- **苹果风格界面**：浅色/深色主题、启动动画、页面切换动画、状态呼吸灯、歌词淡入淡出、
  内嵌确认框与 Toast；参数滑块、运行日志、系统托盘
- 文件日志：exe 同目录 `halolyric.log`（超 2MB 自动轮转），排障无需盯界面
- 退出时自动返回主屏幕

## 系统要求

- Windows 10/11 x64（单文件自带运行时，无需安装 .NET）
- 漫步者花再 Halo PixelBar（USB 连接电脑）
- 网易云音乐 PC 版（任意较新版本；开发验证于 3.1.36）

## 快速开始

1. **AI 版先做这一步（只需一次）**：打开官方 TempoHub，在「像素屏 → 音乐可视化」里把
   **「情绪歌词」打开**，然后可以关掉官方软件。旧款和强化版跳过，直接看下一步
2. 解压任意目录，双击 `HaloPixelLyric.exe`
3. 点击控制台页的 **启动同步**；如果网易云没有开启调试端口，会询问是否带
   `--remote-debugging-port=9222` 重启网易云，确认后自动完成
4. 正常播放即可。**不需要打开播放页，也不需要开启桌面歌词**；网易云在后台、最小化或托盘都能工作
5. 关闭窗口 = 最小化到系统托盘继续工作；托盘右键 **退出** 才真正退出
   （会自动返回主屏幕）

界面上可实时调整显示参数（翻页提前量、预推提前量、屏幕容量、间奏钳制倍数），
保存后立即生效并持久化到 `settings.json`。

## 显示参数

| 参数 | 默认 | 作用 |
|---|---|---|
| 翻页提前量 | 280 ms | 句内换页提前触发，抵消轮询 + HID + 固件动画的链路延迟 |
| 预推提前量 | 350 ms | 每句第一屏的独立提前量；编排时间与实际演唱存在系统偏差，通常比翻页略大 |
| 屏幕容量 | 16.0 全角单位 | 像素屏一行可容纳的字数（半角算 0.5） |
| 间奏钳制倍数 | 3.0× | 官方句长超过按字数估算时长的 N 倍时，按间奏处理 |

调参建议：如果换页**抢拍**（歌词比演唱早），调小提前量；**慢半拍**，调大提前量。

## 工作原理

```
网易云音乐（CEF/Chromium，启动参数 --remote-debugging-port=9222）
  → CDP 注入 watcher：注册 audioplayer.onPlayProgress（原生 30Hz 进度流）
  → 60ms 轮询读取 playId / 进度 / 歌词 / 歌名
  → 新播放会话需连续 3 次进度递增才采纳（过滤托盘时的预加载会话）
  → 进度映射到歌词时间轴 → 分页 / 预推 / 间奏钳制 / 空闲回主屏幕
  → USB HID 推送到像素屏（静态居中布局）
```

歌词优先取逐字 `yrc`；部分歌曲 `lv=1` 返回空歌词，watcher 会自动回退到 `lv=-1` 重取。
歌名优先来自 `player.setInfo` 钩子，若新版网易云未触发，则用 `song/detail` API 兜底。

## 命令行参数

| 参数 | 作用 |
|---|---|
| （无） | 启动图形界面 |
| `--state` | 打印像素屏型号与当前场景后退出（只读，用于排查） |
| `--clock` | 返回主屏幕后退出 |
| `--calibrate` | 屏宽标定：汉字 4~14（默认）/ `--calibrate en` 半角 20~40 |

## 已知问题

- **像素屏字库缺字**：个别生僻日文汉字/符号无法渲染（设备字库覆盖问题，缺字处显示空白）
- 请勿与官方客户端 / 其他工具的歌词推送同时开启（多程序写同一 HID 设备会互相覆盖）
- CDP 调试端口 9222 仅监听本机；不想要调试口时正常重启网易云即可
- 个别网易云前端大改版可能需要调整 `WatcherScript.cs` 中的接口名
- 三个型号（旧款 / 2026 强化版 / AI 版）协议不同，软件按 PID 自动分流；
  若仍不显示，请用下方「设备诊断」流程排查。
- AI 版需要先在官方 app 里把「情绪歌词」打开一次，否则屏幕不显示歌词
  （本软件启动时会在日志里提示）。

## 设备协议说明（逆向自官方 TempoHub 1.3.3）

逆向 `EDIFIER TempoHub.exe`（PyInstaller 打包的 Python 3.9 程序）中的
`driver/edifier_driver.py` / `driver/common.py` / `app/bean/product_type.py` /
`app/frame/home/view/device/module_sound_box*` 确认：

- 帧格式：`2E AA <设备类型> <命令> <长度高> <长度低> <载荷> <校验>`，64 字节报文；
  设备类型字节 `0xEC`（旧代）/ `0xED`（新代）；长度为大端、不含校验；
  校验 = 从 `AA` 起所有字节求和 mod 256。设备响应帧头为 `2F BB`。
- **设备型号（官方 PID 枚举）**：`0xA106` = `HALO_PIXEL_BAR`（旧款）、
  `0xA160` = `HALO_PIXEL_BAR_PRO`（2026 强化版）、`0xA147` = `HALO_PIXEL_BAR_AI`（AI 版）。
  三代 HID 接口布局一致（MI_04 col02 / UsagePage 0xFF14 / 64 字节报告），VID 均为 `0x2D99`。
- 官方歌词推送（`hz_sound_box_qq_music_model._on_lyric_text_changed`）：
  命令 `0xE8`，载荷 `[0x0E, 全文总长, UTF-8 文本(≤55B/包)]`（0x0E 为歌词通道）；
  超过 55 字节按 55 字节分片，每帧仍带全文总长。
- **AI 版（A147）走花再 HZ 专用协议，不能发 `CM_EF`**：
  该代固件会把 `0xEF` 像素设置帧当成"关闭音乐可视化"，屏幕立即黑掉（文字其实仍在写入设备，
  可用 `0xE7` 回读确认）。正确做法是用 ED 线 `CM_ED02` 维持显示层：
  `2E AA ED 02 00 03 01 00 01`（打开显示层，CRC `0x9E`），2 秒心跳重发。
  歌词开关的官方帧为 `CM_ED02 [mode_group, 0x03, 0x00, 开关, 显示模式]`；
  对应状态查询 `CM_ED01` 响应字段 `[mode_group, screen_switch, lyrics_combo[0, 开关, 模式], ...]`。
  本软件不替用户开启情绪歌词，也不修改歌词样式——这两项在官方 app 里设置一次即可，
  之后不必保持官方软件运行。AI 版的「返回主屏幕」与官方关闭按钮是同一帧：
  发送关闭帧并原样回填设备回报的样式值，来歌词时再按同一样式开回来。
- **强化版（A160）走通用 `sound_box` 模块**，用 `CM_EF` 像素设置帧
  `[action=2, R, G, B, mode_group_index=0, mode_index=0(MUSIC), opt0=0(开启), 0xFF, 0xFF]`
  声明音乐/歌词模式后才会渲染文字；否则屏幕停在自己的场景（如律动波浪）。
- **旧款（A106）** 文字直显，与屏幕模式无关，无需模式帧。
- 像素屏状态查询 `CM_EE`（旧款/强化版），响应载荷
  `[action, R, G, B, mode_group_index, mode_index, opt0..opt5]`，
  `mode_index=0` 音乐/歌词、`1` 场景（`opt0` 为场景模板号）。
- 基础查询命令 `0x65`（官方唯一免加密命令），响应载荷为
  `[协议版本, 加密方式, 最大长度]`：加密 0x00=无、0x10=XOR 0xA5、0x30=按位取反、0x31=XTEA。
- 本软件按型号分流：AI 版只发 `CM_ED02` 显示层帧 + `CM_E8` 文字帧；
  其余型号发四种文字帧（旧 EC、官方 EC、社区 ED、官方 ED），设备忽略不认识的帧。
- **返回主屏幕**：连接时先用 `CM_EE` 读一次设备状态，记下它当时所在的场景
  （`mode_index=1` 时的颜色、分组与模板号）。需要回主屏幕时发
  `CM_EF [action=2, R, G, B, group, mode_index=1, 模板号, 0xFF, 0xFF]` 原样恢复；
  没读到状态时回到时钟（模板 0）。AI 版不读 `CM_EE`，改为读 `CM_ED01` 的歌词开关。
- 设备应答带校验和（从 `BB` 起求和 mod 256），软件只采信校验通过的上报。

## 设备诊断（PixelBarProbe）

遇到"软件运行正常但屏幕无歌词"时，运行诊断包（随安装包分发，或从 Releases 下载）：

```bash
PixelBarProbe.exe                 # 只读：枚举 VID_2D99 全部 HID 接口（看 PID/接口布局）
PixelBarProbe.exe --query-base    # 查询固件协议代际与加密状态（判读自动输出）
PixelBarProbe.exe --query-pixel   # 查询像素屏当前模式（是否停在律动/场景模式）
PixelBarProbe.exe --lyric-mode    # 实测：先切歌词模式再推文字，逐步观察屏幕
PixelBarProbe.exe --send-test     # 逐帧发测试文字，观察屏幕哪一步亮起
```

生成的 `report.txt` 包含完整结果，可直接回传给开发者分析。

## 构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/)。

```bash
# 调试构建
dotnet build -c Debug

# 发布单文件（自包含，免安装运行时）
dotnet publish -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true
```

## 致谢与开源许可

本项目采用 MIT 许可（见 [LICENSE](./LICENSE)）。

- USB HID 通信层源自 [XFEstudio/HaloPixelToolBox](https://github.com/XFEstudio/HaloPixelToolBox)（MIT）
- 设备协议文档参考 [Seraph310/halo-pixelbar-mcp](https://github.com/Seraph310/halo-pixelbar-mcp)（MIT）
- 界面图标由 GPT-Image 生成后做透明化与切图处理

本项目仅用于个人学习与研究，与漫步者/网易官方无关。
