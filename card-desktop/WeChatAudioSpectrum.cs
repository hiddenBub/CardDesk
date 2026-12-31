using System;
using System.Collections.Generic;

namespace CardDesk;

public sealed class WeChatAudioAnalysis
{
    public float LowEnergy { get; init; }
    public float MidEnergy { get; init; }
    public float HighEnergy { get; init; }
    public float TotalEnergy { get; init; }
    /// <summary>阿德莱德指纹：每帧 33 个频带按时间轴比较。</summary>
    public int[] Fingerprint { get; init; } = Array.Empty<int>();
    public float SpectralCentroidHz { get; init; }
    public float SpectralBandwidthHz { get; init; }
    public float TransientDensity { get; init; }
    public float BroadbandRatio { get; init; }
    public float LowHighRatio { get; init; }
    public float MidRatio { get; init; }
    public float RhythmStrength { get; init; }
}

public readonly record struct WeChatAudioFrame(
    float LowEnergy,
    float MidEnergy,
    float HighEnergy,
    float TotalEnergy,
    float SpectralCentroidHz,
    float SpectralBandwidthHz,
    int[] Fingerprint);

/// <summary>
/// 纯音频特征提取：不保留原始波形，只输出短时分频能量与不可逆的 33 维频谱指纹。
/// 输入应为一个已混成单声道的 16 kHz 或 44.1/48 kHz PCM 片段（长度至少 2048 样本）。
/// </summary>
public static class WeChatAudioSpectrum
{
    public const int FingerprintBands = 33;

    public static WeChatAudioFrame AnalyzeFrame(ReadOnlySpan<float> samples, int sampleRate)
    {
        if (samples.Length < 2048) throw new ArgumentException("至少需要 2048 个样本", nameof(samples));
        if (sampleRate < 8000) throw new ArgumentException("采样率过低", nameof(sampleRate));

        var fftSize = 1;
        while (fftSize * 2 <= samples.Length && fftSize < 8192) fftSize *= 2;
        if (fftSize < 2048) fftSize = 2048;
        if (fftSize > samples.Length) fftSize = samples.Length;
        if ((fftSize & (fftSize - 1)) != 0) fftSize = HighestPowerOfTwo(samples.Length);

        var real = new double[fftSize];
        var imag = new double[fftSize];
        for (var i = 0; i < fftSize; i++)
        {
            var window = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (fftSize - 1));
            real[i] = samples[i] * window;
        }
        Fft(real, imag);

        var nyquist = sampleRate / 2.0;
        var lowEnd = 300.0;
        var midEnd = 3400.0;
        double low = 0, mid = 0, high = 0, weighted = 0, weighted2 = 0, total = 0;
        var binCount = fftSize / 2 + 1;
        for (var k = 1; k < binCount; k++)
        {
            var hz = k * (double)sampleRate / fftSize;
            if (hz > nyquist) break;
            var magnitude = (real[k] * real[k] + imag[k] * imag[k]) / (double)fftSize / fftSize;
            total += magnitude;
            weighted += magnitude * hz;
            weighted2 += magnitude * hz * hz;
            if (hz < lowEnd) low += magnitude;
            else if (hz <= midEnd) mid += magnitude;
            else high += magnitude;
        }

        var centroid = total > 1e-12 ? weighted / total : 0;
        var bandwidth = total > 1e-12 ? Math.Sqrt(Math.Max(0, weighted2 / total - centroid * centroid)) : 0;
        var fingerprint = ComputeFingerprint(real, imag, fftSize, sampleRate);
        return new WeChatAudioFrame(
            (float)low,
            (float)mid,
            (float)high,
            (float)total,
            (float)centroid,
            (float)bandwidth,
            fingerprint);
    }

    public static WeChatAudioAnalysis Analyze(ReadOnlySpan<float> monoPcm, int sampleRate)
    {
        var frameSize = Math.Max(2048, sampleRate * 46 / 1000);
        var hopSize = Math.Max(1024, frameSize / 2);
        var frames = new List<WeChatAudioFrame>();
        for (var start = 0; start + frameSize <= monoPcm.Length; start += hopSize)
        {
            frames.Add(AnalyzeFrame(monoPcm.Slice(start, frameSize), sampleRate));
        }
        if (frames.Count == 0)
        {
            var copy = new float[Math.Max(2048, monoPcm.Length)];
            monoPcm.CopyTo(copy);
            frames.Add(AnalyzeFrame(copy, sampleRate));
        }
        var total = 0f;
        var low = 0f;
        var mid = 0f;
        var high = 0f;
        var centroid = 0f;
        var bandwidth = 0f;
        var prevTotal = 0f;
        var transient = 0;
        var rhythmDelta = 0f;
        var rhythmEnergy = 0f;
        var fp = new List<int>();
        for (var i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            low += f.LowEnergy;
            mid += f.MidEnergy;
            high += f.HighEnergy;
            total += f.TotalEnergy;
            centroid += f.SpectralCentroidHz;
            bandwidth += f.SpectralBandwidthHz;
            if (i > 0)
            {
                var delta = f.TotalEnergy - prevTotal;
                var energy = Math.Abs(delta);
                if (energy > 0.0005f && delta > 0.0005f) transient++;
                rhythmEnergy += energy;
                if (i > 1)
                {
                    var prevDelta = frames[i - 1].TotalEnergy - frames[i - 2].TotalEnergy;
                    if (delta * prevDelta < 0) rhythmDelta += Math.Max(energy, 0.0001f);
                }
            }
            prevTotal = f.TotalEnergy;
            if (f.Fingerprint.Length > 0)
            {
                if (fp.Count == 0) fp.AddRange(f.Fingerprint);
                else
                {
                    // 每帧只追加一维延迟指纹，限制长度，避免长时间活动增长。
                    fp.Add(f.Fingerprint[f.Fingerprint.Length - 1]);
                    if (fp.Count > 256) fp.RemoveAt(0);
                }
            }
        }
        var n = frames.Count;
        var safeTotal = Math.Max(total, 1e-12f);
        var safeHigh = Math.Max(high, 1e-12f);
        return new WeChatAudioAnalysis
        {
            LowEnergy = low,
            MidEnergy = mid,
            HighEnergy = high,
            TotalEnergy = total,
            Fingerprint = fp.ToArray(),
            SpectralCentroidHz = centroid / n,
            SpectralBandwidthHz = bandwidth / n,
            TransientDensity = transient / (float)Math.Max(1, n - 1),
            BroadbandRatio = (low + high) / safeTotal,
            LowHighRatio = low / safeHigh,
            MidRatio = mid / safeTotal,
            RhythmStrength = rhythmEnergy > 1e-12f ? Math.Clamp(rhythmDelta / rhythmEnergy, 0f, 1f) : 0f,
        };
    }

    private static int[] ComputeFingerprint(double[] real, double[] imag, int fftSize, int sampleRate)
    {
        // 33 个对数频率带，覆盖 40 Hz 到 Nyquist；每频带取峰值作为 Chroma 式声道指纹。
        var result = new int[FingerprintBands];
        var nyquist = sampleRate / 2.0;
        var first = Math.Max(1, (int)Math.Round(40.0 * fftSize / sampleRate));
        var last = Math.Min(fftSize / 2, (int)Math.Round(Math.Min(nyquist, 12000.0) * fftSize / sampleRate));
        if (last <= first) last = Math.Max(1, Math.Min(fftSize / 2, first + 1));
        var ratio = Math.Pow((double)last / first, 1.0 / FingerprintBands);
        for (var band = 0; band < FingerprintBands; band++)
        {
            var from = (int)Math.Floor(first * Math.Pow(ratio, band));
            var to = Math.Max(from + 1, (int)Math.Floor(first * Math.Pow(ratio, band + 1)));
            to = Math.Min(to, last);
            var peak = 0.0;
            for (var k = from; k < to && k <= last; k++)
            {
                var magnitude = real[k] * real[k] + imag[k] * imag[k];
                if (magnitude > peak) peak = magnitude;
            }
            result[band] = (int)Math.Round(Math.Sqrt(peak) * 1000.0);
        }
        return result;
    }

    private static int HighestPowerOfTwo(int value)
    {
        var result = 1;
        while (result * 2 <= value) result *= 2;
        return result;
    }

    private static void Fft(double[] real, double[] imag)
    {
        var n = real.Length;
        var j = 0;
        for (var i = 1; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (real[i], real[j]) = (real[j], real[i]);
                (imag[i], imag[j]) = (imag[j], imag[i]);
            }
        }
        for (var length = 2; length <= n; length <<= 1)
        {
            var angle = -2.0 * Math.PI / length;
            var wReal = Math.Cos(angle);
            var wImag = Math.Sin(angle);
            for (var i = 0; i < n; i += length)
            {
                var curReal = 1.0;
                var curImag = 0.0;
                for (var k = 0; k < length / 2; k++)
                {
                    var uReal = real[i + k];
                    var uImag = imag[i + k];
                    var vReal = real[i + k + length / 2] * curReal - imag[i + k + length / 2] * curImag;
                    var vImag = real[i + k + length / 2] * curImag + imag[i + k + length / 2] * curReal;
                    real[i + k] = uReal + vReal;
                    imag[i + k] = uImag + vImag;
                    real[i + k + length / 2] = uReal - vReal;
                    imag[i + k + length / 2] = uImag - vImag;
                    var next = curReal * wReal - curImag * wImag;
                    curImag = curReal * wImag + curImag * wReal;
                    curReal = next;
                }
            }
        }
    }
}
