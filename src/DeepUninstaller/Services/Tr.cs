using System.Text.RegularExpressions;

namespace DeepUninstaller.Services;

/// <summary>
/// Turns the app's English text into plain Bangla. The code keeps working with English;
/// only what is shown on screen is changed. Text that is not in the list (program names,
/// file paths) is returned as it is.
/// </summary>
public static partial class Tr
{
    public static bool Bangla { get; set; } = true;

    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal);
    private static readonly List<(Regex Pattern, string Bangla)> Patterns = new();

    static Tr()
    {
        var patterns = new List<(int Weight, Regex Pattern, string Bangla)>();
        foreach (string raw in Entries.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            int split = line.IndexOf(" => ", StringComparison.Ordinal);
            if (split <= 0) continue;
            string en = line[..split].Trim();
            string bn = line[(split + 4)..].Trim();
            if (!en.Contains("{0}")) { Exact[en] = bn; continue; }
            string regex = "^" + Regex.Replace(Regex.Escape(en), @"\\\{\d}", "(.*?)") + "$";
            int weight = Regex.Replace(en, @"\{\d}", "").Length;
            patterns.Add((weight, new Regex(regex, RegexOptions.CultureInvariant), bn));
        }
        // The most specific pattern is tried first.
        foreach (var p in patterns.OrderByDescending(p => p.Weight)) Patterns.Add((p.Pattern, p.Bangla));
    }

    public static string T(string? text)
    {
        if (string.IsNullOrEmpty(text) || !Bangla) return text ?? string.Empty;
        if (!text.Contains('\n')) return Line(text);
        return string.Join("\n", text.Split('\n').Select(l => Line(l.TrimEnd('\r'))));
    }

    private static string Line(string line)
    {
        string core = line.Trim();
        if (core.Length == 0) return line;
        string lead = line[..(line.Length - line.TrimStart().Length)];
        string tail = line[line.TrimEnd().Length..];

        foreach (string bullet in new[] { "- ", "•  ", "• " })
            if (core.StartsWith(bullet, StringComparison.Ordinal))
                return lead + bullet + Line(core[bullet.Length..]) + tail;

        if (TryWhole(core, out string? done)) return lead + done + tail;

        // Several sentences put together by the code: translate them one by one.
        string[] sentences = Regex.Split(core, @"(?<=[.?!])\s+");
        if (sentences.Length > 1)
        {
            var parts = sentences.Select(s => TryWhole(s, out string? one) ? one! : s).ToArray();
            if (!parts.SequenceEqual(sentences)) return lead + string.Join(" ", parts) + tail;
        }
        return Error(core) is string friendly ? lead + friendly + tail : line;
    }

    private static bool TryWhole(string text, out string? result)
    {
        if (Exact.TryGetValue(text, out result)) return true;
        foreach (var (pattern, bangla) in Patterns)
        {
            var m = pattern.Match(text);
            if (!m.Success) continue;
            var values = m.Groups.Cast<Group>().Skip(1)
                .Select(g => Exact.TryGetValue(g.Value, out var v) ? v : Error(g.Value) ?? g.Value)
                .Cast<object>().ToArray();
            result = string.Format(bangla, values);
            return true;
        }
        result = null;
        return false;
    }

    // Windows and .NET error texts, said so that anyone can act on them.
    private static string? Error(string text)
    {
        foreach (var (part, bangla) in new[]
                 {
                     ("No such host is known", "ইন্টারনেট পাওয়া যাচ্ছে না। নেট চালু আছে কি না দেখে আবার চেষ্টা করুন।"),
                     ("The SSL connection could not be established", "নিরাপদ সংযোগ করা যায়নি। পিসির তারিখ-সময় আর ইন্টারনেট দেখুন।"),
                     ("A connection attempt failed", "সার্ভারে পৌঁছানো যায়নি। ইন্টারনেট দেখে আবার চেষ্টা করুন।"),
                     ("actively refused", "সার্ভার সংযোগ নেয়নি। কিছুক্ষণ পরে আবার চেষ্টা করুন।"),
                     ("Response status code does not indicate success", "সার্ভার এখন উত্তর দিচ্ছে না। কিছুক্ষণ পরে আবার চেষ্টা করুন।"),
                     ("HttpClient.Timeout", "অনেক সময় লাগছে। ইন্টারনেট দেখে আবার চেষ্টা করুন।"),
                     ("A task was canceled", "অনেক সময় লাগছে, তাই থামানো হয়েছে। আবার চেষ্টা করুন।"),
                     ("being used by another process", "ফাইলটি অন্য একটি প্রোগ্রাম ব্যবহার করছে। সেটি বন্ধ করে আবার চেষ্টা করুন।"),
                     ("Access is denied", "অনুমতি নেই। অ্যাপটি বন্ধ করে \"Run as administrator\" দিয়ে খুলুন।"),
                     ("Access to the path", "এই ফাইল বা ফোল্ডারে হাত দেওয়ার অনুমতি নেই।"),
                     ("not enough space", "ড্রাইভে যথেষ্ট খালি জায়গা নেই।")
                 })
            if (text.Contains(part, StringComparison.OrdinalIgnoreCase)) return bangla;
        return null;
    }
}
