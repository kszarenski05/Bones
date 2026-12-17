// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Bones.Core.Study;

/// <summary>How sure the person said they were of an answer (L-14), asked after answering when the planner turns it on.</summary>
public enum Sureness
{
    /// <summary>A guess: right, it is rated hard.</summary>
    Guess,
    /// <summary>Think so: right, it is rated good at best.</summary>
    ThinkSo,
    /// <summary>Sure: right and quick, it is rated easy; wrong, it is listed first at the end.</summary>
    Sure,
}

/// <summary>
/// The study log (L-63): every answer, with its time, kind, thing, scan,
/// verdict, rating, time taken, hint and how sure (and for a piece, its
/// recipe and which piece, PC-3), written as a CSV file in
/// the person's own data folder (%APPDATA%\Bones) for research such as a
/// thesis. Off until the person switches it on (<see cref="StudySettings.StudyLog"/>);
/// nothing leaves the computer.
/// </summary>
public static class StudyLog
{
    public const string FileName = "study-log.csv";

    public static readonly string[] Columns =
    {
        "time", "session", "kind", "thing", "bone", "scan", "question", "answer", "right answer", "result", "counted", "rating", "seconds", "hint", "sure", "gave up", "time ran out",
        // Pieces and Refit, PC-3: a piece's recipe (the way, how many pieces, the seed: PieceView.ToWord) and which piece, counted from 1, so that the same piece can be made again.
        "piece recipe", "piece",
    };

    /// <summary>How many columns the log had before the piece's two were added: a file begun then has its heading brought up to date.</summary>
    public const int ColumnsBeforePieces = 17;

    /// <summary>Where the log is kept: in the person's own data folder, and nowhere else.</summary>
    public static string PathIn(string userDataFolder) => Path.Combine(userDataFolder, FileName);

    /// <summary>One answer as a line of the log (without its line ending).</summary>
    public static string Line(StudyAnswer answer, string session, DateTimeOffset at, bool counted)
    {
        Question q = answer.Question;
        string[] cells =
        {
            at.ToString("yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture),
            session,
            StudyKinds.IdOf(q.Kind),
            q.Key,
            q.BoneId,
            q.SpecimenId,
            q.Prompt,
            answer.Given + (answer.SideGiven is Side.Left ? " (left)" : answer.SideGiven is Side.Right ? " (right)" : ""),
            q.Kind == QuestionKind.FindFeature ? q.Answer : q.Answer + (q.SideAsked && q.SideWanted is { } side ? side == Side.Left ? " (left)" : " (right)" : ""),
            answer.Mark.ToString().ToLowerInvariant(),
            counted && !answer.Repeat ? "yes" : "no",
            answer.Rating.ToString().ToLowerInvariant(),
            answer.Seconds > 0 ? answer.Seconds.ToString("0.0", CultureInfo.InvariantCulture) : "",
            answer.HintUsed ? "yes" : "no",
            answer.Sure switch { Sureness.Sure => "sure", Sureness.ThinkSo => "think so", Sureness.Guess => "guess", _ => "" },
            answer.GaveUp ? "yes" : "no",
            answer.TimedOut ? "yes" : "no",
            q.Piece?.ToWord() ?? "",
            q.Piece is { } piece ? (piece.Number + 1).ToString(CultureInfo.InvariantCulture) : "",
        };
        return string.Join(",", cells.Select(Cell));
    }

    /// <summary>
    /// A log begun before a column was added keeps its lines; its heading is
    /// written again with every column's name, so that the new cells of the
    /// lines added after it have names (the lines before simply have none of
    /// them). A heading that is not an earlier one of the log's is left alone.
    /// </summary>
    private static void BringHeadingUpToDate(string path)
    {
        string heading = string.Join(",", Columns);
        string first;
        using (StreamReader reader = new(path, new UTF8Encoding(false))) first = reader.ReadLine() ?? "";
        if (first == heading || first != string.Join(",", Columns.Take(ColumnsBeforePieces))) return;
        string all = File.ReadAllText(path, new UTF8Encoding(false));
        string rest = all.Length > first.Length ? all[first.Length..] : "\n";
        string fresh = path + ".heading";
        File.WriteAllText(fresh, heading + rest, new UTF8Encoding(false));
        File.Move(fresh, path, overwrite: true);
    }

    /// <summary>A cell as CSV writes it: quoted when it holds a comma, a quote or a line break.</summary>
    public static string Cell(string text)
    {
        text = (text ?? "").Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
        // A cell that a spreadsheet would read as a formula is written as text.
        if (text.Length > 0 && "=+-@".Contains(text[0])) text = "'" + text;
        return text.Contains(',') || text.Contains('"') ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
    }

    /// <summary>
    /// Add answers to the log, when the person has switched it on: nothing
    /// is written otherwise. The file and its heading are made when there is
    /// none. Returns how many answers were written.
    /// </summary>
    public static int Write(StudySettings settings, string userDataFolder, string session, IEnumerable<StudyAnswer> answers, DateTimeOffset at, bool counted)
    {
        if (!settings.StudyLog || string.IsNullOrEmpty(userDataFolder)) return 0;
        List<StudyAnswer> list = answers.ToList();
        if (list.Count == 0) return 0;
        Directory.CreateDirectory(userDataFolder);
        string path = PathIn(userDataFolder);
        StringBuilder text = new();
        if (!File.Exists(path) || new FileInfo(path).Length == 0) text.Append(string.Join(",", Columns)).Append('\n');
        else BringHeadingUpToDate(path);
        foreach (StudyAnswer answer in list) text.Append(Line(answer, session, at, counted)).Append('\n');
        File.AppendAllText(path, text.ToString(), new UTF8Encoding(false));
        return list.Count;
    }
}

/// <summary>
/// A name to speak (L-71): the name itself, or how the collection says it
/// should be said (its <c>say</c> field), either as a respelling for the voice
/// ("HYOO-mer-us") or as IPA between slashes or brackets ("/ˈhjuːmərəs/"),
/// which a voice that reads SSML speaks exactly.
/// </summary>
public sealed record SpokenName(string Name, string Text, string Ipa)
{
    public bool HasIpa => Ipa.Length > 0;

    /// <summary>The name with its <c>say</c> field: empty says the name as written.</summary>
    public static SpokenName Of(string name, string say)
    {
        name = name.Trim();
        say = (say ?? "").Trim();
        if (say.Length >= 2 && ((say[0] == '/' && say[^1] == '/') || (say[0] == '[' && say[^1] == ']')))
            return new SpokenName(name, name, say[1..^1].Trim());
        return new SpokenName(name, say.Length > 0 ? say : name, "");
    }

    /// <summary>A bone's name to speak: the name shown, with the bone's own <c>say</c> when that name is the English one.</summary>
    public static SpokenName Of(ContentPack pack, Bone bone, NameForms forms = NameForms.English)
    {
        string shown = StudyNames.Shown(pack, bone, forms);
        return Of(shown, shown == pack.BoneName(bone) ? bone.Say : "");
    }

    /// <summary>A landmark's name to speak: Latin when chosen and there is one; its <c>say</c> with its English name.</summary>
    public static SpokenName Of(Landmark landmark, NameForms forms = NameForms.English) =>
        forms == NameForms.Latin && landmark.Latin.Trim().Length > 0 ? Of(landmark.Latin, "") : Of(landmark.En, landmark.Say);

    /// <summary>What is wrong with a <c>say</c> field, or empty: IPA opened and not closed, or markup.</summary>
    public static string Problem(string say)
    {
        say = (say ?? "").Trim();
        if (say.Length == 0) return "";
        if (say.IndexOfAny(new[] { '<', '>', '&' }) >= 0) return "holds <, > or &";
        bool opensIpa = say[0] is '/' or '[', closesIpa = say[^1] is '/' or ']';
        if (opensIpa != closesIpa || (opensIpa && say.Length < 3) || (say[0] == '/' && say[^1] != '/') || (say[0] == '[' && say[^1] != ']'))
            return "IPA is written between slashes or square brackets";
        return "";
    }

    /// <summary>The name as SSML for a voice that reads it, with the IPA as the way to say it where there is one.</summary>
    public string Ssml(string language = "en-GB")
    {
        string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        string body = HasIpa ? $"<phoneme alphabet=\"ipa\" ph=\"{Escape(Ipa)}\">{Escape(Name)}</phoneme>" : Escape(Text);
        return $"<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"{Escape(language)}\">{body}</speak>";
    }
}
