using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Core.Mind.Learn;

/// <summary>0.28: her fixed lines about studying (said as they are, never logged: they carry his source's name).</summary>
public static class LearnText
{
    public static string Added(string label) => $"تمام، رح أدرس «{label}» 📖 وبقلّك بس خلّص.";
    public const string AlreadyThere = "هاد عندي من قبل بمكتبتي 📚";
    public const string NotKept = "ما قدرت حطّو بمكتبتي هلق.";
    public static string Started(string label) => $"عم أدرس «{label}» 📖";
    /// <summary>After the first minutes of a long recording: what is left, as it goes on this laptop.</summary>
    public static string Listening(string label, int minutes) => FormattableString.Invariant($"عم اسمع «{label}» 🎧 باقيلي تقريباً {minutes} دقيقة، وإذا اشتغلت بشي تقيل بوقّف وبرجع كمّل.");
    public static string Done(string label, int quiz) => FormattableString.Invariant($"خلّصت دراسة «{label}» ✨ امتحنت حالي وجاوبت {quiz}/{StudyRunner.Questions}.");

    public static string Announce(HelperPin pin)
    {
        int mb = (int)Math.Round(pin.Bytes / 1e6);
        return pin.Id == HelperPin.YtDlp.Id
            ? FormattableString.Invariant($"عم نزّل أداة صغيرة ({mb} ميغا) لاقرا الكلام المكتوب لفيديوهات يوتيوب. مرة وحدة بس.")
            : FormattableString.Invariant($"عم نزّل الملف يلي بخلّيني دوّر بمكتبتي حسب المعنى ({mb} ميغا). مرة وحدة بس، وبقدر أدرس قبل ما يخلص.");
    }

    public static string Failed(string label, string code) => $"ما قدرت أدرس «{label}»: " + code switch
    {
        ReadCode.Empty => "ما لقيت فيه كلام ينقرا.",
        ReadCode.TooBig => "كبير علي كتير. جرّب جزء منو.",
        ReadCode.Unreadable => "ما عرفت افتح هالنوع.",
        ReadCode.Scanned => "صفحاتو صور، وعيوني لسا ما نزلت. شغّل «عيوني» من الإعدادات وبقراه صفحة صفحة.",
        ReadCode.Reversed => "الكلام العربي فيه مكتوب بالمقلوب وما قدرت صلّحو.",
        ReadCode.Unreachable => "ما وصلت للرابط. جرّب بعدين.",
        ReadCode.NoSubtitles => "الفيديو ما فيه كلام مكتوب، أو يوتيوب منعني. إذا عندك الملف عطيني ياه وبسمعو.",
        ReadCode.NoHelper => "ما نزلت الأداة يلي بحتاجها. شوف النت واكبس «جرّبي كمان مرة» من صفحة «مهاراتي».",
        ReadCode.NoEyes => "بدي عيوني لشوفو. شغّل «عيوني» من الإعدادات.",
        ReadCode.NoEar => "بدي سمعي لاسمعو. شغّلو من صفحة «الاستماع» بالإعدادات.",
        ReadCode.Missing => "ما لقيت الملف بمكانو.",
        "bad-output" => "ما طلع معي ولا ملاحظة مفيدة منو.",
        _ => "صار معي خطأ.",
    };
}

/// <summary>What she heard, cut by cut, as pieces of about a minute with their time.</summary>
public static class HeardParts
{
    public static IReadOnlyList<Piece> Pieces(IReadOnlyList<double> starts, IReadOnlyList<string?> texts)
    {
        var pieces = new List<Piece>();
        var now = new System.Text.StringBuilder();
        double start = 0;
        for (int i = 0; i < texts.Count && i < starts.Count; i++)
        {
            if (now.Length > 0 && starts[i] - start >= 60)
            {
                pieces.Add(new Piece(now.ToString(), VttText.Clock(start)));
                now.Clear();
            }
            if (string.IsNullOrWhiteSpace(texts[i])) continue;
            if (now.Length == 0) start = starts[i];
            else now.Append('\n');
            now.Append(texts[i]!.Trim());
        }
        if (now.Length > 0) pieces.Add(new Piece(now.ToString(), VttText.Clock(start)));
        return pieces;
    }
}

/// <summary>Where a long recording is cut for her ear: at the quietest moment of the last seconds before the limit.</summary>
public static class WavCuts
{
    public const int MaxSeconds = 26, LookBack = 10;

    public static IReadOnlyList<(int From, int To)> Of(ReadOnlySpan<short> s, int rate)
    {
        var cuts = new List<(int, int)>();
        int from = 0, window = rate / 5;
        while (from < s.Length)
        {
            int end = Math.Min(s.Length, from + MaxSeconds * rate);
            if (end < s.Length)
            {
                long best = long.MaxValue;
                int at = end;
                for (int w = end - window; w >= end - LookBack * rate; w -= window)
                {
                    long sum = 0;
                    foreach (var x in s.Slice(w, window)) sum += Math.Abs((int)x);
                    if (sum < best) (best, at) = (sum, w + window / 2);
                }
                end = at;
            }
            cuts.Add((from, end));
            from = end;
        }
        return cuts;
    }
}
