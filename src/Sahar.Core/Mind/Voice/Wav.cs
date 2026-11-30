using System.Buffers.Binary;

namespace Sahar.Core.Mind.Voice;

/// <summary>0.23: RIFF/WAVE PCM16 — written for whisper and the recordings (16 kHz mono), read for her test file and the
/// voice she plays (any rate, mono or stereo PCM16; resampled to 16 kHz mono for the ear). Pure.</summary>
public static class Wav
{
    public static byte[] Write(ReadOnlySpan<short> samples, int rate = EnergyVad.Rate)
    {
        var b = new byte[44 + samples.Length * 2];
        "RIFF"u8.CopyTo(b);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 36 + samples.Length * 2);
        "WAVEfmt "u8.CopyTo(b.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), rate);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(28), rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(34), 16);
        "data"u8.CopyTo(b.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), samples.Length * 2);
        for (int i = 0; i < samples.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44 + i * 2), samples[i]);
        return b;
    }

    public sealed record Info(int Rate, int Channels, int Bits, int DataOffset, int DataBytes)
    {
        public TimeSpan Duration => Rate <= 0 || Channels <= 0 || Bits <= 0 ? TimeSpan.Zero
            : TimeSpan.FromSeconds(DataBytes / (double)(Rate * Channels * (Bits / 8)));
    }

    /// <summary>The format and where the samples are; null when it is not a PCM WAVE file.</summary>
    public static Info? Read(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav.Slice(8, 4).SequenceEqual("WAVE"u8)) return null;
        int at = 12, rate = 0, channels = 0, bits = 0;
        bool fmt = false;
        while (at + 8 <= wav.Length)
        {
            var id = wav.Slice(at, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(at + 4, 4));
            if (size < 0) return null;
            int body = at + 8;
            if (id.SequenceEqual("fmt "u8) && body + 16 <= wav.Length)
            {
                int format = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(body, 2));
                channels = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(body + 2, 2));
                rate = BinaryPrimitives.ReadInt32LittleEndian(wav.Slice(body + 4, 4));
                bits = BinaryPrimitives.ReadInt16LittleEndian(wav.Slice(body + 14, 2));
                fmt = format is 1 or -2 /* 0xFFFE extensible */;
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (!fmt) return null;
                int len = Math.Min(size, wav.Length - body);
                // a streamed WAV may say 0 or 0xFFFFFFFF: the rest of the file
                if (size == 0 || size == -1) len = wav.Length - body;
                return new Info(rate, channels, bits, body, len);
            }
            at = body + size + (size & 1);
        }
        return null;
    }

    /// <summary>The samples as 16 kHz mono PCM16 (a stereo file is mixed, another rate resampled linearly); null when not
    /// PCM16.</summary>
    public static short[]? Mono16k(ReadOnlySpan<byte> wav)
    {
        if (Read(wav) is not { Bits: 16, Channels: 1 or 2 } info || info.Rate is < 4000 or > 192000) return null;
        int frames = info.DataBytes / (2 * info.Channels);
        var mono = new short[frames];
        var data = wav.Slice(info.DataOffset, frames * 2 * info.Channels);
        for (int i = 0; i < frames; i++)
        {
            int s = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(i * 2 * info.Channels, 2));
            if (info.Channels == 2) s = (s + BinaryPrimitives.ReadInt16LittleEndian(data.Slice(i * 4 + 2, 2))) / 2;
            mono[i] = (short)s;
        }
        if (info.Rate == EnergyVad.Rate) return mono;
        int n = (int)((long)frames * EnergyVad.Rate / info.Rate);
        var res = new short[n];
        for (int i = 0; i < n; i++)
        {
            double src = i * (double)info.Rate / EnergyVad.Rate;
            int a = (int)src;
            int b = Math.Min(a + 1, frames - 1);
            double t = src - a;
            res[i] = (short)Math.Round(mono[Math.Min(a, frames - 1)] * (1 - t) + mono[b] * t);
        }
        return res;
    }
}
