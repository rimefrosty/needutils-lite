#if LITE
using System.Text;

namespace RimeToolsNext.Core;

/// <summary>
/// Minimal .ini reader/editor for the add-on settings files. Edits a value in place and leaves every other line
/// (comments, blank lines, keys it does not know) exactly as it was, so the notes inside the file survive.
/// Bytes are round-tripped as Latin-1 so nothing in the file is re-encoded.
/// </summary>
internal sealed class IniFile
{
    readonly List<string> lines;
    readonly string newline;

    IniFile(List<string> lines, string newline)
    {
        this.lines = lines;
        this.newline = newline;
    }

    public static IniFile Load(string path)
    {
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        var newline = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : "\r\n";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        return new IniFile(lines, newline);
    }

    /// <summary>The value of the first matching key in the section, or null when it is not in the file.</summary>
    public string? Get(string section, string key)
    {
        var (start, end) = SectionRange(section);
        if (start < 0) return null;
        for (var i = start + 1; i < end; i++)
        {
            if (TryKey(lines[i], out var k, out var v) && string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return v;
        }
        return null;
    }

    /// <summary>Changes the key's line in place, or adds it to the end of its section (the section is created if missing).</summary>
    public void Set(string section, string key, string value)
    {
        var (start, end) = SectionRange(section);
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
            lines.Add("[" + section + "]");
            lines.Add(key + "=" + value);
            return;
        }

        var lastKey = start;
        for (var i = start + 1; i < end; i++)
        {
            if (!TryKey(lines[i], out var k, out _)) continue;
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = k + "=" + value;
                return;
            }
            lastKey = i;
        }

        lines.Insert(lastKey + 1, key + "=" + value);
    }

    /// <summary>Writes the file through a temp file, so a crash cannot leave half a settings file behind.</summary>
    public void Save(string path)
    {
        var text = string.Join(newline, lines) + newline;
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, Encoding.Latin1.GetBytes(text));
        File.Move(temp, path, true);
    }

    (int Start, int End) SectionRange(string section)
    {
        var start = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!TrySection(lines[i], out var name)) continue;
            if (start >= 0) return (start, i);
            if (string.Equals(name, section, StringComparison.OrdinalIgnoreCase)) start = i;
        }
        return start >= 0 ? (start, lines.Count) : (-1, -1);
    }

    static bool TrySection(string line, out string name)
    {
        var t = line.Trim();
        if (t.Length > 2 && t[0] == '[' && t[^1] == ']')
        {
            name = t[1..^1].Trim();
            return true;
        }
        name = "";
        return false;
    }

    static bool TryKey(string line, out string key, out string value)
    {
        key = value = "";
        var t = line.TrimStart();
        if (t.Length == 0 || t[0] == ';' || t[0] == '[') return false;
        var eq = t.IndexOf('=');
        if (eq <= 0) return false;
        key = t[..eq].Trim();
        value = t[(eq + 1)..].Trim();
        return key.Length > 0;
    }
}
#endif
