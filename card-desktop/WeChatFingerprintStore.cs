using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NAudio.Wave;

namespace CardDesk;

/// <summary>
/// 读取用户配置的固定微信新消息提示音文件，仅从中提取 33 维频谱指纹；
/// 指纹保存在数据目录，不保存原始提示音。
/// </summary>
public static class WeChatFingerprintStore
{
    public sealed class Model
    {
        public List<int> Bands { get; set; } = new();
        public string Source { get; set; } = "";
        public string UpdatedUtc { get; set; } = "";
    }

    public static string FilePath => Path.Combine(AppPaths.DataDirectory, "wechat-notification-fingerprint.json");
    private static WeChatFingerprint? _cached;
    private static DateTime _loadedUtc = DateTime.MinValue;
    private static bool _hasCached;

    public static WeChatFingerprint? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var stamp = File.GetLastWriteTimeUtc(FilePath);
            if (_hasCached && _cached is not null && stamp == _loadedUtc) return _cached;
            var model = JsonSerializer.Deserialize<Model>(File.ReadAllText(FilePath));
            if (model?.Bands is null || model.Bands.Count == 0) return null;
            _cached = new WeChatFingerprint(model.Bands.ToArray());
            _loadedUtc = stamp;
            _hasCached = true;
            return _cached;
        }
        catch
        {
            return null;
        }
    }

    public static WeChatFingerprint? Import(string audioPath)
    {
        if (string.IsNullOrWhiteSpace(audioPath)) return null;
        string? tempWav = null;
        try
        {
            var sourcePath = audioPath;
            if (!audioPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                && !audioPath.EndsWith(".wave", StringComparison.OrdinalIgnoreCase))
            {
                // 常见 mp3/m4a/ogg 需要依赖；WAV/PCM 为无额外解码依赖的推荐格式。
                throw new NotSupportedException("目前仅支持 WAV/PCM 提示音样本");
            }
            using var reader = new WaveFileReader(sourcePath);
            var targetFormat = new WaveFormat(reader.WaveFormat.SampleRate, 16, reader.WaveFormat.Channels);
            using var converted = new MediaFoundationResampler(reader, targetFormat);
            var pcm = new List<short>();
            var buffer = new byte[16384];
            for (; ; )
            {
                var read = converted.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                for (var i = 0; i + 1 < read; i += 2) pcm.Add(BitConverter.ToInt16(buffer, i));
            }
            if (pcm.Count < 2048) throw new InvalidDataException("提示音样本过短");
            var channels = targetFormat.Channels;
            var frames = pcm.Count / Math.Max(1, channels);
            var mono = new float[frames];
            for (var i = 0; i < frames; i++)
            {
                var sum = 0;
                for (var c = 0; c < channels; c++) sum += pcm[i * channels + c];
                mono[i] = sum / (Math.Max(1, channels) * 32768f);
            }
            // 固定新消息提示音通常只有 0.3–1 秒；单帧指纹更稳定，避免整段平均被静音尾部稀释。
            var analysis = WeChatAudioSpectrum.AnalyzeFrame(mono.AsSpan(0, Math.Min(mono.Length, 4096)), targetFormat.SampleRate);
            if (analysis.Fingerprint.Length == 0) return null;
            Directory.CreateDirectory(AppPaths.DataDirectory);
            var model = new Model
            {
                Bands = new List<int>(analysis.Fingerprint),
                Source = Path.GetFileName(audioPath),
                UpdatedUtc = DateTime.UtcNow.ToString("O"),
            };
            File.WriteAllText(FilePath, JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
            _cached = null;
            _hasCached = false;
            return Load();
        }
        finally
        {
            if (tempWav is not null) try { File.Delete(tempWav); } catch { }
        }
    }
}
