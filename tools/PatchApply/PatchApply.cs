using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Minimal unified-diff applier, so the setup kit works without Git installed.
// Each hunk's old lines (context and removed) must match the file, ignoring line endings and
// trailing whitespace. The hunk is searched for near its stated line, then anywhere in the file.
public static class PatchApply
{
    public static string Apply(string patchPath, string targetDir)
    {
        var log = new StringBuilder();
        string[] lines = File.ReadAllLines(patchPath);
        int i = 0;
        while (i < lines.Length)
        {
            if (!lines[i].StartsWith("--- ")) { i++; continue; }
            string path = StripPrefix(lines[i + 1].Substring(4).Trim());
            i += 2;
            string full = Path.Combine(targetDir, path.Replace('/', Path.DirectorySeparatorChar));
            string text = File.ReadAllText(full);
            string eol = text.Contains("\r\n") ? "\r\n" : "\n";
            var file = new List<string>(text.Replace("\r\n", "\n").Split('\n'));
            int offset = 0;
            int hunks = 0;
            while (i < lines.Length && lines[i].StartsWith("@@"))
            {
                // @@ -start,count +start,count @@
                string[] parts = lines[i].Split(' ');
                int oldStart = int.Parse(parts[1].Substring(1).Split(',')[0]);
                i++;
                var oldBlock = new List<string>();
                var newBlock = new List<string>();
                while (i < lines.Length && !lines[i].StartsWith("@@") && !lines[i].StartsWith("diff ") && !lines[i].StartsWith("--- "))
                {
                    string l = lines[i];
                    if (l.StartsWith("\\")) { i++; continue; } // "\ No newline at end of file"
                    char tag = l.Length > 0 ? l[0] : ' ';
                    string body = l.Length > 0 ? l.Substring(1) : "";
                    if (tag == ' ') { oldBlock.Add(body); newBlock.Add(body); }
                    else if (tag == '-') { oldBlock.Add(body); }
                    else if (tag == '+') { newBlock.Add(body); }
                    i++;
                }
                int at = Find(file, oldBlock, Math.Max(0, oldStart - 1 + offset));
                if (at < 0) throw new InvalidOperationException("Patch does not fit " + path + " near line " + oldStart);
                file.RemoveRange(at, oldBlock.Count);
                file.InsertRange(at, newBlock);
                offset += newBlock.Count - oldBlock.Count;
                hunks++;
            }
            File.WriteAllText(full, string.Join(eol, file));
            log.AppendLine("patched " + path + " (" + hunks + " hunks)");
        }
        return log.ToString();
    }

    static string StripPrefix(string p)
    {
        int tab = p.IndexOf('\t');
        if (tab >= 0) p = p.Substring(0, tab);
        if (p.StartsWith("a/") || p.StartsWith("b/")) p = p.Substring(2);
        return p;
    }

    static int Find(List<string> file, List<string> block, int hint)
    {
        if (Matches(file, block, hint)) return hint;
        for (int d = 1; d < file.Count; d++)
        {
            if (hint - d >= 0 && Matches(file, block, hint - d)) return hint - d;
            if (hint + d < file.Count && Matches(file, block, hint + d)) return hint + d;
        }
        return -1;
    }

    static bool Matches(List<string> file, List<string> block, int at)
    {
        if (at + block.Count > file.Count) return false;
        for (int k = 0; k < block.Count; k++)
        {
            if (file[at + k].TrimEnd() != block[k].TrimEnd()) return false;
        }
        return true;
    }
}
