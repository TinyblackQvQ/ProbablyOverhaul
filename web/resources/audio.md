# 音频系统

## 一、基本用法（注册本地音频与在通道里播放）

框架支持 **WAV（PCM / float32）**、**Ogg Vorbis** 和 **MP3** 三种音频格式。和图片一样，只需要把音频文件放进自己的 Mod 目录并在 `BuiltInFlows.Audio` 阶段注册路径。

### 第一步：注册音效或音乐

```csharp
using ProbablyOverhaul.Audio;
using ProbablyOverhaul.Content;
using ProbablyOverhaul.Resources;

private static readonly ResourceId ChimeSound = new("myfirstmod", "sound", "ui/chime");
private static readonly ResourceId ThemeMusic = new("myfirstmod", "sound", "music/workshop_night");

public override void ConfigureRegistration(RegistrationPlan plan)
{
    plan.OnRegister(BuiltInFlows.Audio, audio =>
    {
        // 自动判定长度：短音效走预解码，长音轨按流式分段解码
        audio.RegisterSound(ChimeSound, "Audio/chime.wav");

        // 也可以显式指定加载模式，例如长背景音轨指定为 RuntimeDecode
        audio.RegisterSound(ThemeMusic, "Audio/workshop_night.ogg", AudioLoadMode.RuntimeDecode);
    });
}
```

### 第二步：在运行时播放

框架默认提供两个常用通道：`EffectsChannel`（短音效）和 `BackgroundChannel`（背景音乐）。从运行时的 `AudioSystem` 取得通道即可播放：

```csharp
var effects = audioSystem.Channel<EffectsChannel>();
effects.Play(ChimeSound);

// 切背景音乐并带 1.5 秒平滑过渡
var bgm = audioSystem.Channel<BackgroundChannel>();
AudioPlayback handle = bgm.Play(ThemeMusic, Transition.Smooth(1.5), Transition.Smooth(1.5));

// 之后可随时控制这条播放实例
handle.Gain = 0.8f;
handle.Pause();
handle.Resume();
handle.Stop();
```

---

## 二、核心 API 与通道体系

### `AudioWriter`（`src/feature/audio/AudioCatalog.cs`）

```csharp
public sealed class AudioWriter : ContentContext
{
    public void RegisterSound(ResourceId id, string relativePath, AudioLoadMode mode = AudioLoadMode.Auto);
    public void RegisterSound(ResourceId id, AudioCue cue);
    public void RegisterChannel<T>(ResourceId id, Func<AudioSystem, T> factory) where T : class, IAudioChannel;
    public void RegisterDecoder(string extension, AudioDecoder decode);
}
```

- `id.Kind` 对声音必须是 `"sound"`，对自定义音频通道必须是 `"audio_channel"`。
- 如果你想支持新的音频编码格式，可以通过 `RegisterDecoder(".flac", stream => new MyReader(stream))` 扩展自定义解码器，只需要实现 `IAudioSampleReader`。

### `AudioSystem`、`AudioChannel` 与 `AudioPlayback`

- **`AudioSystem`**（实现 `IComponentHost`）：通过 `audioSystem.Channel<T>()` 取得注册好的通道实例（如 `EffectsChannel`、`BackgroundChannel` 或你自己的通道）。
- **`AudioChannel`**：
  - `Play(ResourceId sound, Transition? prevEnd = null, Transition? play = null)`
  - `Play(AudioCue cue, Transition? prevEnd = null, Transition? play = null)`
  - `PlayAt(AudioCue cue, double dspTime, Transition? prevEnd = null, Transition? play = null)`
  - `Stop(Transition? transition = null)`
- **`AudioPlayback`**：代表一次具体的播放，支持 `Pause()`、`Resume()`、`Stop()`、`Gain` 和只读状态 `Finished`。即使资产仍在后台异步加载中，调用 `Play` 也能立即拿到同一个 `AudioPlayback` 句柄并在准备就绪后自动开播。

---

## 三、内部解码与缓冲机制

- **短音效与长音轨分流（`AudioLoadMode.Auto`）**：
  - 按「每声道帧数 × 声道数 × 4 字节」估算解出来的浮点 PCM 大小；
  - 不超过 `4 MiB` 时在后台解码，主线程仅在就绪后填入 `AudioClip`；
  - 超过 `4 MiB` 时切换为流式解码（`RuntimeDecode`），每个播放实例单独维护一个 `32,768` 帧环形缓冲和 `4,096` 帧解码工作区，缓冲消费到一半时再向后台提交一小批解码工作，避免整首长曲一次性把内存撑爆。
- **异步并行解码**：音频解码独立运行（至多 2 个后台任务），不会阻塞资源发布阶段的同步等待。
