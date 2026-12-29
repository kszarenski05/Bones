// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Bones.Core.Study;

/// <summary>
/// How far a typed answer may be from the right spelling and still be
/// accepted: the person's own choice (D-210). Whatever is chosen, a spelling
/// error is always pointed out.
/// </summary>
public enum Spelling
{
    /// <summary>Spelt exactly as one of the right name's forms, as exams that mark spelling ask.</summary>
    Exact,
    /// <summary>One letter off in a name of up to six letters, two in a longer one. How a session starts.</summary>
    Close,
    /// <summary>About a quarter of the letters off, for whoever is learning the words.</summary>
    Loose,
}

/// <summary>What a typed answer turned out to be.</summary>
public enum AnswerVerdict
{
    /// <summary>Nothing was typed.</summary>
    Empty,
    /// <summary>Spelt as one of the right name's forms.</summary>
    Right,
    /// <summary>The right name with a slip the spelling setting accepts: right, with the spelling pointed out; it counts as hard.</summary>
    RightWithSlip,
    /// <summary>The right name, but spelt further from it than the setting accepts (under Exact, any slip): refused, with the spelling pointed out.</summary>
    SpeltWrong,
    /// <summary>The right name, but the side the question asks for was not given.</summary>
    SideMissing,
    /// <summary>The right name with the wrong side.</summary>
    WrongSide,
    /// <summary>Another structure's name, or nearer to another's than to the right one.</summary>
    OtherName,
    /// <summary>Nothing that is recognised.</summary>
    Wrong,
}

/// <summary>One thing that can be named in an answer: its id and every form of its name that counts as right (English, Latin, UK and US spellings, synonyms, eponyms, everyday names).</summary>
public sealed class NameEntry
{
    public string Id { get; init; } = "";
    /// <summary>The forms of its name, the first being the one shown.</summary>
    public IReadOnlyList<string> Forms { get; init; } = Array.Empty<string>();

    public NameEntry() { }

    public NameEntry(string id, params string[] forms)
    {
        Id = id;
        Forms = forms.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The form shown for it.</summary>
    public string Shown => Forms.Count > 0 ? Forms[0] : Id;
}

/// <summary>A typed answer, judged.</summary>
public sealed class AnswerResult
{
    public AnswerVerdict Verdict { get; init; }
    /// <summary>The right spelling of the form the answer was nearest, when the name was right or nearly so.</summary>
    public string SpeltAs { get; init; } = "";
    /// <summary>How many letters were off from that form: 0 when spelt right.</summary>
    public int Slips { get; init; }
    /// <summary>The structure the answer named instead (<see cref="AnswerVerdict.OtherName"/>), by its entry.</summary>
    public NameEntry? Other { get; init; }
    /// <summary>The side the answer gave, if any.</summary>
    public Side? SideGiven { get; init; }

    /// <summary>The answer counts as right.</summary>
    public bool Accepted => Verdict is AnswerVerdict.Right or AnswerVerdict.RightWithSlip;

    /// <summary>Right, but with a slip: counted as hard, so that the spelling comes back sooner (D-210, L-04).</summary>
    public bool Hard => Verdict == AnswerVerdict.RightWithSlip;

    /// <summary>A spelling error to point out, accepted or not (D-210: always pointed out).</summary>
    public bool SpellingPointedOut => Slips > 0 && SpeltAs.Length > 0 && Verdict is AnswerVerdict.RightWithSlip or AnswerVerdict.SpeltWrong or AnswerVerdict.SideMissing or AnswerVerdict.WrongSide;

    /// <summary>A line to show under the answer: the spelling, the side, or what was named instead. Empty when spelt right and right.</summary>
    public string Advice => Verdict switch
    {
        AnswerVerdict.RightWithSlip => $"Right; it is spelt “{SpeltAs}”.",
        AnswerVerdict.SpeltWrong => $"The right structure, spelt wrong: it is spelt “{SpeltAs}”.",
        AnswerVerdict.SideMissing => "The right structure; the side was asked for too." + (Slips > 0 ? $" It is spelt “{SpeltAs}”." : ""),
        AnswerVerdict.WrongSide => "The right structure, the wrong side." + (Slips > 0 ? $" It is spelt “{SpeltAs}”." : ""),
        AnswerVerdict.OtherName when Other != null => $"That is {StudyNames.WithThe(Other.Shown)}.",
        _ => "",
    };
}

/// <summary>
/// The one answer matcher (L-02, D-210): every typed answer of a study
/// session, and the box that filters names as they are typed, are judged
/// here. An answer is tidied (letter case, accents, hyphens and spaces,
/// "the", "of", "bone", the side and where it is written), compared with
/// every form of every name (and, for a slip in one of those small words,
/// with the name whole), and accepted when it is one of the right
/// name's forms or, as the person's spelling setting allows, a slip of one
/// that is nearer to the right name than to any other: a slip that is as
/// near another real name is never accepted (trapezium for trapezoid).
/// </summary>
public static class AnswerMatcher
{
    /// <summary>Words left out before comparing: they add nothing to a name.</summary>
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal) { "the", "a", "an", "of", "bone", "bones" };

    private static readonly Dictionary<string, Side> SideWords = new(StringComparer.Ordinal)
    {
        ["left"] = Side.Left, ["l"] = Side.Left, ["lt"] = Side.Left, ["sinister"] = Side.Left, ["sinistra"] = Side.Left, ["sinistrum"] = Side.Left,
        ["right"] = Side.Right, ["r"] = Side.Right, ["rt"] = Side.Right, ["dexter"] = Side.Right, ["dextra"] = Side.Right, ["dextrum"] = Side.Right,
    };

    /// <summary>A text tidied for comparing: its words, and the side it names (Midline when it names both).</summary>
    public readonly record struct Tidied(string Words, Side? Side)
    {
        /// <summary>The words run together, so that "collar bone" and "collarbone" compare alike.</summary>
        public string Compact => Words.Replace(" ", "");
    }

    /// <summary>
    /// Tidy a text for comparing: lower case; accents and joined letters
    /// plain (os coxæ, os coxae); everything but letters and digits a space;
    /// "the", "a", "of" and "bone" left out; side words taken out wherever
    /// they stand (left, right, L, R, lt, rt, and the Latin), and kept apart.
    /// </summary>
    public static Tidied Tidy(string text) => Tidy(text, keepFiller: false);

    /// <summary>
    /// The same, with the words that add nothing kept when asked: an answer
    /// with a slip in one of them ("hip bon") is compared whole, since the
    /// word is left out only when it is spelt right.
    /// </summary>
    private static Tidied Tidy(string text, bool keepFiller)
    {
        if (string.IsNullOrWhiteSpace(text)) return new Tidied("", null);
        string lower = text.ToLowerInvariant().Replace("æ", "ae").Replace("œ", "oe").Replace("ß", "ss");
        StringBuilder plain = new();
        foreach (char c in lower.Normalize(NormalizationForm.FormD))
        {
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark) continue;
            plain.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        List<string> words = new();
        Side? side = null;
        foreach (string word in plain.ToString().Normalize(NormalizationForm.FormC).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (SideWords.TryGetValue(word, out Side named))
            {
                side = side == null || side == named ? named : Side.Midline;
                continue;
            }
            if (!keepFiller && Filler.Contains(word)) continue;
            words.Add(word);
        }
        return new Tidied(string.Join(' ', words), side);
    }

    /// <summary>How many letters may be off from a name of this many letters under a setting.</summary>
    public static int SlipsAllowed(int letters, Spelling spelling) => spelling switch
    {
        Spelling.Exact => 0,
        Spelling.Close => letters <= 6 ? 1 : 2,
        _ => letters <= 3 ? 1 : letters <= 6 ? 2 : letters <= 13 ? 3 : 4,
    };

    /// <summary>
    /// How many single letters must be added, taken away, changed or swapped
    /// with the next to turn one text into the other (the optimal string
    /// alignment distance).
    /// </summary>
    public static int Distance(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        int[,] d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                int best = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) best = Math.Min(best, d[i - 2, j - 2] + 1);
                d[i, j] = best;
            }
        return d[a.Length, b.Length];
    }

    /// <summary>
    /// Judge a typed answer. <paramref name="rightId"/> is the entry that is
    /// right; <paramref name="names"/> every name that could be answered
    /// (the right one among them). <paramref name="sideWanted"/>: the side the
    /// question asks for, or null when it does not ask for one.
    /// </summary>
    public static AnswerResult Judge(string typed, string rightId, IReadOnlyList<NameEntry> names, Spelling spelling, Side? sideWanted = null)
    {
        Tidied answer = Tidy(typed);
        if (answer.Compact.Length == 0) return new AnswerResult { Verdict = AnswerVerdict.Empty, SideGiven = answer.Side };
        // A slip in "the" or "bone" leaves the word in the answer ("hip bon"): the answer is also compared with the name whole,
        // and with such words taken out, each counted as one letter off.
        Tidied kept = Tidy(typed, keepFiller: true);
        string whole = kept.Compact;
        string[] keptWords = kept.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        List<string> without = keptWords.Where(w => !Filler.Contains(w) && !IsFillerSlip(w)).ToList();
        int fillerSlips = keptWords.Count(IsFillerSlip);
        string spared = fillerSlips > 0 ? string.Concat(without) : "";

        // The nearest form of the right name, and of any other.
        (int Distance, string Form, int Letters) right = (int.MaxValue, "", 0);
        (int Distance, NameEntry? Entry, int Letters) other = (int.MaxValue, null, 0);
        foreach (NameEntry entry in names)
            foreach (string form in entry.Forms)
            {
                string compact = Tidy(form).Compact;
                if (compact.Length == 0) continue;
                int distance = Distance(answer.Compact, compact), letters = compact.Length;
                if (spared.Length > 0) distance = Math.Min(distance, Distance(spared, compact) + fillerSlips);
                string wholeForm = Tidy(form, keepFiller: true).Compact;
                if (wholeForm != compact || whole != answer.Compact)
                {
                    int wholly = Distance(whole, wholeForm);
                    if (wholly < distance || (wholly == distance && wholeForm.Length > letters)) (distance, letters) = (wholly, wholeForm.Length);
                }
                if (entry.Id == rightId)
                {
                    if (distance < right.Distance) right = (distance, form, letters);
                }
                else if (distance < other.Distance) other = (distance, entry, letters);
            }

        AnswerResult Named(AnswerVerdict verdict) => new()
        {
            Verdict = verdict, SpeltAs = right.Form, Slips = right.Distance == int.MaxValue ? 0 : right.Distance, SideGiven = answer.Side,
        };

        // Nearer to another name than to the right one (or as near): never a slip of the right one.
        bool nearerRight = right.Distance < other.Distance;
        if (right.Distance == 0 || (nearerRight && right.Distance <= SlipsAllowed(right.Letters, spelling)))
        {
            AnswerVerdict side = SideVerdict(answer.Side, sideWanted);
            if (side != AnswerVerdict.Right) return Named(side);
            return Named(right.Distance == 0 ? AnswerVerdict.Right : AnswerVerdict.RightWithSlip);
        }
        if (nearerRight && right.Distance <= SlipsAllowed(right.Letters, Spelling.Loose)) return Named(AnswerVerdict.SpeltWrong);
        if (other.Entry != null && (other.Distance == 0 || other.Distance < right.Distance) && other.Distance <= SlipsAllowed(other.Letters, Spelling.Loose))
            return new AnswerResult { Verdict = AnswerVerdict.OtherName, Other = other.Entry, Slips = other.Distance, SideGiven = answer.Side };
        return new AnswerResult { Verdict = AnswerVerdict.Wrong, SideGiven = answer.Side };
    }

    /// <summary>A word one letter off "the", "bone" or "bones" (and not a side word): a slip in a word that adds nothing to a name.</summary>
    private static bool IsFillerSlip(string word) =>
        word.Length >= 2 && !Filler.Contains(word) && !SideWords.ContainsKey(word) && Filler.Any(f => f.Length >= 3 && Distance(word, f) == 1);

    private static AnswerVerdict SideVerdict(Side? given, Side? wanted)
    {
        if (wanted is not (Side.Left or Side.Right)) return AnswerVerdict.Right;
        if (given == null) return AnswerVerdict.SideMissing;
        return given == wanted ? AnswerVerdict.Right : AnswerVerdict.WrongSide;
    }

    /// <summary>
    /// The names a box shows as it is typed in, best first: those with a
    /// form spelt as typed; then those with a form that starts with it; then
    /// those with a word that starts with it ("tub" finds "Greater tubercle");
    /// then, as the spelling setting allows, those with a form the typing is
    /// a slip of. Side words in the typing are passed over. Empty typing
    /// gives nothing.
    /// </summary>
    public static List<NameEntry> Filter(string typed, IEnumerable<NameEntry> names, Spelling spelling = Spelling.Close)
    {
        Tidied wanted = Tidy(typed);
        if (wanted.Compact.Length == 0) return new List<NameEntry>();
        List<(NameEntry Entry, int Rank, int Order)> found = new();
        int order = 0;
        foreach (NameEntry entry in names)
        {
            int best = int.MaxValue;
            foreach (string form in entry.Forms)
            {
                Tidied tidied = Tidy(form);
                if (tidied.Compact.Length == 0) continue;
                int rank = tidied.Compact == wanted.Compact ? 0
                    : tidied.Compact.StartsWith(wanted.Compact, StringComparison.Ordinal) ? 1
                    : ContainsEveryWordStart(tidied.Words, wanted.Words) ? 2
                    : Distance(wanted.Compact, tidied.Compact) <= SlipsAllowed(tidied.Compact.Length, spelling) ? 3
                    : int.MaxValue;
                best = Math.Min(best, rank);
            }
            if (best < int.MaxValue) found.Add((entry, best, order));
            order++;
        }
        return found.OrderBy(f => f.Rank).ThenBy(f => f.Order).Select(f => f.Entry).ToList();
    }

    /// <summary>Every word typed starts some word of the name ("gr tub" finds "greater tubercle").</summary>
    private static bool ContainsEveryWordStart(string nameWords, string typedWords)
    {
        string[] words = nameWords.Split(' ');
        return typedWords.Split(' ').All(t => words.Any(w => w.StartsWith(t, StringComparison.Ordinal)));
    }
}
