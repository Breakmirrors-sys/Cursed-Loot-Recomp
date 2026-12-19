using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Minimal extractor for read-only Xbox 360 STFS packages (LIVE/PIRS).
public static class StfsExtract
{
    static byte[] data;
    static long baseOffset;
    static int tablesPerLevel;

    static int BE32(int o) { return (data[o] << 24) | (data[o + 1] << 16) | (data[o + 2] << 8) | data[o + 3]; }
    static int BE24(int o) { return (data[o] << 16) | (data[o + 1] << 8) | data[o + 2]; }
    static int LE24(int o) { return data[o] | (data[o + 1] << 8) | (data[o + 2] << 16); }
    static int BE16(int o) { return (short)((data[o] << 8) | data[o + 1]); }

    // Same mapping Xenia uses: count the hash tables that precede a data block.
    static long BlockToOffset(long blockIndex)
    {
        long b = blockIndex;
        long levelBase = 170;
        for (int i = 0; i < 3; i++)
        {
            b += ((blockIndex + levelBase) / levelBase) * tablesPerLevel;
            if (blockIndex < levelBase) break;
            levelBase *= 170;
        }
        return baseOffset + (b << 12);
    }

    // Level-0 hash entry for a block: gives the next block in a chain.
    static int NextBlock(int block)
    {
        long group = block / 170;
        long tableOffset = BlockToOffset(group * 170) - 0x1000L * tablesPerLevel;
        int entry = (int)(tableOffset + (block % 170) * 0x18);
        return BE24(entry + 0x15);
    }

    public static string Run(string pkg, string outDir)
    {
        var log = new StringBuilder();
        data = File.ReadAllBytes(pkg);
        int headerSize = BE32(0x340);
        baseOffset = (headerSize + 0xFFF) & ~0xFFFL;
        byte sep = data[0x37B];
        tablesPerLevel = (sep & 1) != 0 ? 1 : 2;
        int ftBlocks = data[0x37C] | (data[0x37D] << 8);
        int ftStart = LE24(0x37E);
        log.AppendLine(string.Format("header 0x{0:X} base 0x{1:X} sep {2} tables/level {3} ft {4}@{5}",
            headerSize, baseOffset, sep, tablesPerLevel, ftBlocks, ftStart));

        // Read file table blocks by following the hash chain.
        var entries = new List<byte[]>();
        int blk = ftStart;
        for (int i = 0; i < ftBlocks; i++)
        {
            long off = BlockToOffset(blk);
            for (int e = 0; e < 64; e++)
            {
                var ent = new byte[0x40];
                Array.Copy(data, off + e * 0x40, ent, 0, 0x40);
                entries.Add(ent);
            }
            blk = NextBlock(blk);
        }

        var names = new Dictionary<int, string>();
        var dirs = new Dictionary<int, int>();
        for (int i = 0; i < entries.Count; i++)
        {
            var ent = entries[i];
            int flags = ent[0x28];
            int len = flags & 0x3F;
            if (len == 0) continue;
            names[i] = Encoding.ASCII.GetString(ent, 0, len);
            dirs[i] = (short)((ent[0x32] << 8) | ent[0x33]);
        }

        Func<int, string> pathOf = null;
        pathOf = idx => dirs[idx] == -1 ? names[idx] : Path.Combine(pathOf(dirs[idx]), names[idx]);

        int count = 0;
        foreach (var kv in names)
        {
            var ent = entries[kv.Key];
            int flags = ent[0x28];
            string rel = pathOf(kv.Key);
            string full = Path.Combine(outDir, rel);
            if ((flags & 0x80) != 0) { Directory.CreateDirectory(full); continue; }
            int blocks = ent[0x29] | (ent[0x2A] << 8) | (ent[0x2B] << 16);
            int start = ent[0x2F] | (ent[0x30] << 8) | (ent[0x31] << 16);
            int size = (ent[0x34] << 24) | (ent[0x35] << 16) | (ent[0x36] << 8) | ent[0x37];
            bool consecutive = (flags & 0x40) != 0;
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            using (var o = File.Create(full))
            {
                int remaining = size;
                int b = start;
                for (int i = 0; i < blocks && remaining > 0; i++)
                {
                    int n = Math.Min(0x1000, remaining);
                    o.Write(data, (int)BlockToOffset(b), n);
                    remaining -= n;
                    b = consecutive ? b + 1 : NextBlock(b);
                }
            }
            count++;
        }
        log.AppendLine("extracted " + count + " files");
        return log.ToString();
    }
}
