// Converts an Xbox 360 XACT wave bank (big-endian, XMA) into a PC wave bank
// (little-endian, 16-bit PCM) by decoding every entry with ffmpeg.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

class Program
{
    static byte[] d;
    static bool be;

    static uint U32(int o) => be
        ? (uint)((d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3])
        : BitConverter.ToUInt32(d, o);

    static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.WriteLine("usage: WaveBankConvert <in.xwb> <out.xwb> <ffmpeg.exe> <workdir> [--dump]");
            return 1;
        }
        string inPath = args[0], outPath = args[1], ffmpeg = args[2], work = args[3];
        bool dumpOnly = args.Length > 4 && args[4] == "--dump";
        d = File.ReadAllBytes(inPath);
        string sig = Encoding.ASCII.GetString(d, 0, 4);
        be = sig == "DNBW";
        uint version = U32(4), headerVersion = U32(8);
        var segOff = new uint[5];
        var segLen = new uint[5];
        for (int i = 0; i < 5; i++) { segOff[i] = U32(12 + i * 8); segLen[i] = U32(16 + i * 8); }
        int bank = (int)segOff[0];
        uint flags = U32(bank);
        uint count = U32(bank + 4);
        byte[] nameBytes = new byte[64];
        Array.Copy(d, bank + 8, nameBytes, 0, 64);
        string bankName = Encoding.ASCII.GetString(nameBytes).TrimEnd('\0');
        uint metaSize = U32(bank + 72), nameSize = U32(bank + 76), alignment = U32(bank + 80);
        Console.WriteLine($"sig {sig} ver {version}/{headerVersion} flags 0x{flags:X} count {count} name '{bankName}' meta {metaSize} align {alignment}");
        for (int i = 0; i < 5; i++) Console.WriteLine($"  seg{i} off {segOff[i]} len {segLen[i]}");

        Directory.CreateDirectory(work);
        var pcm = new List<byte[]>();
        var fmt = new List<(int ch, int rate)>();
        var loops = new List<(uint start, uint len)>();
        var durations = new List<uint>();
        var entryFlags = new List<uint>();

        for (int i = 0; i < count; i++)
        {
            int m = (int)segOff[1] + i * (int)metaSize;
            uint flagsDur = U32(m);
            uint format = U32(m + 4);
            uint playOff = U32(m + 8), playLen = U32(m + 12);
            uint loopStart = U32(m + 16), loopLen = U32(m + 20);
            int tag = (int)(format & 3);
            int ch = (int)((format >> 2) & 7);
            int rate = (int)((format >> 5) & 0x3FFFF);
            int blockAlign = (int)((format >> 23) & 0xFF);
            int bits = (int)((format >> 31) & 1);
            if (tag == 1)
            {
                // XMA hardware only runs at these rates; XACT stores a slightly-off value.
                int best = 44100;
                foreach (int r in new[] { 24000, 32000, 44100, 48000 })
                    if (Math.Abs(r - rate) < Math.Abs(best - rate)) best = r;
                rate = best;
            }
            Console.WriteLine($"  [{i}] tag {tag} ch {ch} rate {rate} align {blockAlign} bits {bits} data {playOff}+{playLen} loop {loopStart}+{loopLen} dur {flagsDur >> 4}");
            if (dumpOnly) continue;

            byte[] raw = new byte[playLen];
            Array.Copy(d, segOff[4] + playOff, raw, 0, playLen);
            byte[] samples;
            if (tag == 1)
            {
                samples = DecodeXma(raw, ch, rate, flagsDur >> 4, ffmpeg, Path.Combine(work, $"e{i}"));
            }
            else if (tag == 0)
            {
                samples = raw;
                if (bits == 1 && be)
                {
                    for (int k = 0; k + 1 < samples.Length; k += 2) { (samples[k], samples[k + 1]) = (samples[k + 1], samples[k]); }
                }
                if (bits == 0)
                {
                    // 8-bit PCM: widen to 16-bit so every entry has one format.
                    var w = new byte[samples.Length * 2];
                    for (int k = 0; k < samples.Length; k++) { short s = (short)((samples[k] - 128) << 8); w[k * 2] = (byte)s; w[k * 2 + 1] = (byte)(s >> 8); }
                    samples = w;
                }
            }
            else if (tag == 3)
            {
                samples = DecodeWma(raw, ch, rate, blockAlign, bits, flagsDur >> 4, ffmpeg, Path.Combine(work, $"e{i}"));
            }
            else
            {
                Console.WriteLine("    unsupported format tag, writing silence");
                samples = new byte[2 * ch];
            }
            pcm.Add(samples);
            fmt.Add((ch, rate));
            loops.Add((loopStart, loopLen));
            uint frames = (uint)(samples.Length / (2 * ch));
            durations.Add(frames);
            entryFlags.Add(flagsDur & 0xF);
        }
        if (dumpOnly) return 0;

        WritePcBank(outPath, version, headerVersion, flags, bankName, alignment, pcm, fmt, loops, durations, entryFlags);
        Console.WriteLine("wrote " + outPath);
        return 0;
    }

    static byte[] DecodeXma(byte[] raw, int ch, int rate, uint durationSamples, string ffmpeg, string basePath)
    {
        // Wrap the raw XMA packets in a RIFF WAV with an XMA2WAVEFORMATEX header.
        string wav = basePath + ".xma.wav";
        string outRaw = basePath + ".pcm";
        int blockSize = 0x10000;
        int blockCount = (raw.Length + blockSize - 1) / blockSize;
        using (var fs = File.Create(wav))
        using (var w = new BinaryWriter(fs))
        {
            int fmtLen = 18 + 34;
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(4 + (8 + fmtLen) + (8 + raw.Length));
            w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt "));
            w.Write(fmtLen);
            w.Write((ushort)0x166);           // WAVE_FORMAT_XMA2
            w.Write((ushort)ch);
            w.Write(rate);
            w.Write(rate * ch * 2);
            w.Write((ushort)(ch * 2));
            w.Write((ushort)16);
            w.Write((ushort)34);              // cbSize
            w.Write((ushort)((ch + 1) / 2));  // NumStreams
            w.Write(ch == 1 ? 4u : 3u);       // ChannelMask
            w.Write(durationSamples);         // SamplesEncoded
            w.Write(blockSize);               // BytesPerBlock
            w.Write(0u);                      // PlayBegin
            w.Write(durationSamples);         // PlayLength
            w.Write(0u); w.Write(0u);         // LoopBegin, LoopLength
            w.Write((byte)0);                 // LoopCount
            w.Write((byte)4);                 // EncoderVersion
            w.Write((ushort)blockCount);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(raw.Length);
            w.Write(raw);
        }
        return RunFfmpeg(wav, ch, rate, durationSamples, ffmpeg, outRaw);
    }

    // XACT stores WMA block align / byte rate as indexes into these tables (same as FAudio's FACT).
    static readonly int[] WmaBlockAlign = { 929, 1487, 1280, 2230, 8917, 8192, 4459, 5945, 2304, 1536, 1485, 1008, 2731, 4096, 6827, 5462, 1280 };
    static readonly int[] WmaAvgBytesPerSec = { 12000, 24000, 4000, 6000, 8000, 20000, 2500 };

    static byte[] DecodeWma(byte[] raw, int ch, int rate, int blockAlignCode, int bits, uint durationSamples, string ffmpeg, string basePath)
    {
        // Wrap the raw xWMA packets in a RIFF 'XWMA' file.
        string wav = basePath + ".xwma";
        string outRaw = basePath + ".pcm";
        int blockAlign = WmaBlockAlign[blockAlignCode & 0x1F];
        int avgBytes = WmaAvgBytesPerSec[Math.Min(blockAlignCode >> 5, WmaAvgBytesPerSec.Length - 1)];
        using (var fs = File.Create(wav))
        using (var w = new BinaryWriter(fs))
        {
            int fmtLen = 18;
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(4 + (8 + fmtLen) + (8 + raw.Length));
            w.Write(Encoding.ASCII.GetBytes("XWMA"));
            w.Write(Encoding.ASCII.GetBytes("fmt "));
            w.Write(fmtLen);
            w.Write((ushort)(bits == 0 ? 0x161 : 0x162)); // WMAv2 or WMA Pro
            w.Write((ushort)ch);
            w.Write(rate);
            w.Write(avgBytes);
            w.Write((ushort)blockAlign);
            w.Write((ushort)16);
            w.Write((ushort)0);
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(raw.Length);
            w.Write(raw);
        }
        return RunFfmpeg(wav, ch, rate, durationSamples, ffmpeg, outRaw);
    }

    static byte[] RunFfmpeg(string wav, int ch, int rate, uint durationSamples, string ffmpeg, string outRaw)
    {
        var psi = new ProcessStartInfo(ffmpeg)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y", "-i", wav, "-f", "s16le", "-acodec", "pcm_s16le", "-ac", ch.ToString(), "-ar", rate.ToString(), outRaw })
            psi.ArgumentList.Add(a);
        var p = Process.Start(psi);
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 || !File.Exists(outRaw))
        {
            Console.WriteLine("    ffmpeg failed: " + err.Trim());
            return new byte[2 * ch];
        }
        var pcm = File.ReadAllBytes(outRaw);
        long want = (long)durationSamples * ch * 2;
        int decoded = pcm.Length / (2 * ch);
        // Make every sound exactly the length the game's sound bank expects. Older ffmpeg builds decode
        // the XMA pre-roll too (a little long); newer ones skip it and stop slightly early, so pad with silence.
        if (durationSamples > 0 && pcm.Length != want) Array.Resize(ref pcm, (int)want);
        Console.WriteLine($"    decoded {decoded} frames (expected {durationSamples})" + (err.Length > 0 ? " warn: " + err.Trim().Split('\n')[0] : ""));
        return pcm;
    }

    static void WritePcBank(string path, uint version, uint headerVersion, uint flags, string name, uint alignment,
        List<byte[]> pcm, List<(int ch, int rate)> fmt, List<(uint start, uint len)> loops, List<uint> durations, List<uint> entryFlags)
    {
        const int metaSize = 24;
        if (alignment == 0) alignment = 4;
        alignment = Math.Max(alignment, 4);
        // Drop name/seek-table/compact flags: we write no names, no seek tables, full-size entries.
        uint outFlags = flags & 0x00000001; // keep TYPE_STREAMING if it was set
        int headerLen = 12 + 5 * 8;
        int bankOff = headerLen;
        int bankLen = 96;
        int metaOff = bankOff + bankLen;
        int metaLen = metaSize * pcm.Count;
        int seekOff = metaOff + metaLen;
        int namesOff = seekOff;
        uint dataOff = Align((uint)namesOff, Math.Max(alignment, 2048u));

        var offsets = new List<uint>();
        uint cursor = 0;
        foreach (var s in pcm)
        {
            offsets.Add(cursor);
            cursor = Align(cursor + (uint)s.Length, alignment);
        }
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write(Encoding.ASCII.GetBytes("WBND"));
        w.Write(version);
        w.Write(headerVersion);
        w.Write(bankOff); w.Write(bankLen);
        w.Write(metaOff); w.Write(metaLen);
        w.Write(seekOff); w.Write(0);
        w.Write(namesOff); w.Write(0);
        w.Write(dataOff); w.Write(cursor);
        // Bank data
        w.Write(outFlags);
        w.Write(pcm.Count);
        var nb = new byte[64];
        Encoding.ASCII.GetBytes(name, 0, Math.Min(63, name.Length), nb, 0);
        w.Write(nb);
        w.Write(metaSize);
        w.Write(64);          // entry name element size
        w.Write(alignment);
        w.Write(0u);          // compact format
        w.Write(0L);          // build time
        // Entry metadata
        for (int i = 0; i < pcm.Count; i++)
        {
            var (ch, rate) = fmt[i];
            uint format = 0u /* PCM */ | ((uint)ch << 2) | ((uint)rate << 5) | ((uint)(ch * 2) << 23) | (1u << 31);
            w.Write((durations[i] << 4) | entryFlags[i]);
            w.Write(format);
            w.Write(offsets[i]);
            w.Write(pcm[i].Length);
            uint ls = loops[i].start, ll = loops[i].len;
            if (ls >= durations[i]) { ls = 0; ll = 0; }
            if (ls + ll > durations[i]) ll = durations[i] - ls;
            w.Write(ls);
            w.Write(ll);
        }
        while (fs.Position < dataOff) w.Write((byte)0);
        for (int i = 0; i < pcm.Count; i++)
        {
            fs.Position = dataOff + offsets[i];
            w.Write(pcm[i]);
        }
        fs.SetLength(dataOff + cursor);
    }

    static uint Align(uint v, uint a) => (v + a - 1) / a * a;
}
