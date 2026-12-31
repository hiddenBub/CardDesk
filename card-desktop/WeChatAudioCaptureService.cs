using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace CardDesk;

/// <summary>
/// 微信音频分析采集：只保留短时频谱特征，不保存原始音频。
/// 优先使用 Windows 10 20348+ 的进程树回采；旧系统退回默认设备的系统回环，
/// 此时只有至少一个被监控微信会话处于 Active 才把回环帧送入分析器。
/// </summary>
public sealed class WeChatAudioCaptureService : IDisposable
{
    private readonly object _sync = new();
    private WasapiLoopbackCapture? _capture;
    private BufferedWaveProvider? _buffer;
    private MMDevice? _device;
    private DateTime _lastFrameUtc = DateTime.MinValue;
    private DateTime _nextRestartUtc = DateTime.MinValue;
    private byte[] _pending = Array.Empty<byte>();
    private int _bytesPerSample;
    private int _channels;
    private int _sampleRate = 48000;
    private bool _disposed;

    /// <summary>最近一次完成分析的全部频谱帧（按时间顺序），由控制器消费后清空。</summary>
    public List<WeChatAudioAnalysis> Frames { get; } = new();
    public WeChatAudioAnalysis? LatestAnalysis { get; private set; }
    public bool IsProcessTreeCapture { get; private set; }
    public string CaptureMode { get; private set; } = "未启动";
    public string LastError { get; private set; } = "";
    public bool IsRunning => _capture is not null;

    public void Start(string processName = "Weixin")
    {
        lock (_sync)
        {
            if (_disposed || _capture is not null || DateTime.UtcNow < _nextRestartUtc) return;
            try
            {
                // Windows 10 19045 的进程树回采能力在部分更新中才提供；本机老版本走回环门控。
                IsProcessTreeCapture = Environment.OSVersion.Version.Build >= 20348;
                _device = new MMDeviceEnumerator().GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                _capture = new WasapiLoopbackCapture(_device);
                _sampleRate = _capture.WaveFormat.SampleRate;
                _channels = _capture.WaveFormat.Channels;
                _bytesPerSample = _capture.WaveFormat.BitsPerSample / 8;
                _buffer = new BufferedWaveProvider(_capture.WaveFormat)
                {
                    DiscardOnBufferOverflow = true,
                    BufferDuration = TimeSpan.FromSeconds(8),
                };
                _capture.DataAvailable += OnDataAvailable;
                _capture.RecordingStopped += OnRecordingStopped;
                _capture.StartRecording();
                CaptureMode = IsProcessTreeCapture ? "进程树回采（系统支持）" : "系统回环 + 微信会话门控";
                LastError = "";
            }
            catch (Exception error)
            {
                LastError = error.Message;
                CaptureMode = "采集失败";
                StopCore();
                _nextRestartUtc = DateTime.UtcNow.AddSeconds(5);
            }
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        _framesReceived++;
        _bytesCaptured += e.BytesRecorded;
        lock (_sync)
        {
            if (_disposed) return;
            _buffer?.AddSamples(e.Buffer, 0, e.BytesRecorded);
            _lastFrameUtc = DateTime.UtcNow;
        }
    }

    private long _framesReceived;
    private long _bytesCaptured;
    public long FramesReceived => Interlocked.Read(ref _framesReceived);
    public long BytesCaptured => Interlocked.Read(ref _bytesCaptured);
    /// <summary>调试/验证：直接注入一段单声道 PCM 分析，不写入磁盘。</summary>
    public WeChatAudioAnalysis AnalyzeInjected(ReadOnlySpan<float> monoPcm, int sampleRate)
    {
        var analysis = WeChatAudioSpectrum.Analyze(monoPcm, sampleRate);
        lock (_sync)
        {
            LatestAnalysis = analysis;
            Frames.Add(analysis);
            if (Frames.Count > 8) Frames.RemoveAt(0);
        }
        return analysis;
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        lock (_sync)
        {
            if (e.Exception is not null) LastError = e.Exception.Message;
            StopCore();
            _nextRestartUtc = DateTime.UtcNow.AddSeconds(3);
        }
    }

    /// <summary>
    /// 读取缓冲区中的音频。gateActive=false 时丢弃帧（微信不在前台或微信会话不活跃）。
    /// 这避免在进程回采不可用的旧 Windows 上把其他应用声音误当作微信。
    /// </summary>
    public WeChatAudioAnalysis? Poll(bool gateActive)
    {
        lock (_sync)
        {
            if (_disposed) return null;
            if (_capture is null) Start();
            if (_capture is null || _buffer is null) return null;
            var available = _buffer.BufferedBytes;
            if (available <= 0) return null;
            if (!gateActive)
            {
                _buffer.ClearBuffer();
                return null;
            }
            var expected = Math.Max(4096, _sampleRate * _channels * _bytesPerSample * 600 / 1000);
            if (available < expected) return null;
            var bytes = new byte[available];
            var read = _buffer.Read(bytes, 0, bytes.Length);
            if (read <= 0) return null;
            var mono = ToMonoFloat(bytes, read);
            if (mono.Length < 2048) return null;
            var analysis = WeChatAudioSpectrum.Analyze(mono, _sampleRate);
            LatestAnalysis = analysis;
            Frames.Add(analysis);
            if (Frames.Count > 8) Frames.RemoveAt(0);
            return analysis;
        }
    }

    public void Reset()
    {
        lock (_sync)
        {
            _buffer?.ClearBuffer();
            Frames.Clear();
            LatestAnalysis = null;
        }
    }

    private float[] ToMonoFloat(byte[] bytes, int length)
    {
        var sampleBytes = Math.Max(1, _bytesPerSample);
        var frameBytes = sampleBytes * Math.Max(1, _channels);
        var frames = Math.Min(length / frameBytes, 48000 * 8);
        var mono = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            var offset = i * frameBytes;
            float sum = 0;
            for (var c = 0; c < _channels; c++)
            {
                var p = offset + c * sampleBytes;
                if (p + sampleBytes > length) break;
                sum += sampleBytes switch
                {
                    2 => BitConverter.ToInt16(bytes, p) / 32768f,
                    4 => BitConverter.ToSingle(bytes, p),
                    _ => bytes[p] / 255f,
                };
            }
            mono[i] = sum / Math.Max(1, _channels);
        }
        return mono;
    }

    private void StopCore()
    {
        try { _capture?.StopRecording(); } catch { }
        try { _capture?.Dispose(); } catch { }
        try { _device?.Dispose(); } catch { }
        _capture = null;
        _device = null;
        _buffer = null;
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            StopCore();
            Frames.Clear();
        }
    }
}
