// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bones.Core;

/// <summary>
/// The tutorial's lessons: one plain text file each, in the help's lessons
/// folder, shipped with the app. A lesson is done in the app itself, on the
/// scans, a step at a time: each step says what to do, and ticks itself when
/// it has been done. The same file is the lesson's page in the help window.
///   # The lesson's title
///   Takes: 4 minutes
///   Opens on: humerus_l_kontny       (a scan's id, "skeleton", or "nothing": the window as it is)
///   Starts with: display, right-edge (what is put in order first; may be left out)
///   You will: one sentence, what the person can do at its end.
///   ## A step's title
///   What to do, in a sentence or two (a line begins a new paragraph).
///   Done when: turned 60             (one of <see cref="Checks"/>, with what it needs)
///   Point at: Model › Mark › Point   (what is ringed in the window; may be left out)
///   More: turning, gyro-ball         (the help's topics on it)
/// </summary>
public static class Lessons
{
    /// <summary>The folder of the lessons, in the help folder.</summary>
    public const string Folder = "lessons";

    /// <summary>What a check needs written after it.</summary>
    public enum Takes { Nothing, Number, Word }

    /// <summary>
    /// Every way a step can be done, and what it needs written after it. The
    /// app looks for each while its step is on show (its self-test does every
    /// lesson, so a check the app does not know, or that cannot be met, fails).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, Takes> Checks = new Dictionary<string, Takes>
    {
        // Nothing to do but read: the step is done when the person goes on.
        ["read"] = Takes.Nothing,

        // What is on show.
        ["showing"] = Takes.Word, ["bone chosen"] = Takes.Word, ["found by typing"] = Takes.Nothing,

        // Turning, sliding, zooming.
        ["turned"] = Takes.Number, ["rolled"] = Takes.Number, ["zoomed"] = Takes.Nothing, ["slid"] = Takes.Nothing, ["centred"] = Takes.Nothing, ["starting view"] = Takes.Nothing,
        ["looking along an end"] = Takes.Nothing, ["turning point chosen"] = Takes.Nothing, ["zoomed to a box"] = Takes.Nothing,
        ["spinning"] = Takes.Nothing, ["not spinning"] = Takes.Nothing, ["spin way changed"] = Takes.Nothing, ["rocking"] = Takes.Nothing, ["not rocking"] = Takes.Nothing,

        // The window.
        ["left panel"] = Takes.Word, ["left panel folded"] = Takes.Nothing, ["right edge open"] = Takes.Nothing, ["right edge folded"] = Takes.Nothing,
        ["part open"] = Takes.Word, ["part moved"] = Takes.Nothing, ["nothing on now"] = Takes.Nothing,
        ["text size changed"] = Takes.Nothing, ["full screen"] = Takes.Nothing, ["not full screen"] = Takes.Nothing,
        ["window as started"] = Takes.Nothing, ["window open"] = Takes.Word, ["window closed"] = Takes.Word, ["help opened"] = Takes.Nothing,

        // How the bone is drawn.
        ["surface"] = Takes.Word, ["relief"] = Takes.Word, ["edges on"] = Takes.Nothing, ["light"] = Takes.Word, ["light moved"] = Takes.Nothing, ["triangles on"] = Takes.Nothing,
        ["projection"] = Takes.Word, ["background"] = Takes.Word, ["scale bar on"] = Takes.Nothing, ["directions on"] = Takes.Nothing,
        ["rulers on"] = Takes.Nothing, ["grid on"] = Takes.Nothing, ["rulers and grid off"] = Takes.Nothing, ["units"] = Takes.Word, ["display as started"] = Takes.Nothing,
        ["map"] = Takes.Word, ["map read"] = Takes.Nothing, ["map detail"] = Takes.Word, ["map colours changed"] = Takes.Nothing, ["map colours as started"] = Takes.Nothing,

        // Slices.
        ["slice on"] = Takes.Nothing, ["slice off"] = Takes.Nothing, ["slice moved"] = Takes.Nothing, ["slice at"] = Takes.Number, ["slice flipped"] = Takes.Nothing,
        ["slice tilted"] = Takes.Nothing, ["slice two ends"] = Takes.Nothing, ["slice keeps outside"] = Takes.Nothing, ["slice box"] = Takes.Nothing,
        ["slice by three points"] = Takes.Nothing, ["slice kept"] = Takes.Nothing,

        // Marks and measurements.
        ["made"] = Takes.Word, ["mark chosen"] = Takes.Nothing, ["mark renamed"] = Takes.Nothing, ["mark noted"] = Takes.Nothing, ["mark coloured"] = Takes.Nothing,
        ["name moved"] = Takes.Nothing, ["mark hidden"] = Takes.Nothing, ["marks shown"] = Takes.Nothing, ["undone"] = Takes.Nothing, ["marks removed"] = Takes.Nothing,
        ["brush in hand"] = Takes.Nothing, ["brush put down"] = Takes.Nothing, ["brush resized"] = Takes.Nothing, ["painted"] = Takes.Nothing, ["unpainted"] = Takes.Nothing,
        ["magnifier switched"] = Takes.Nothing, ["landmarks marked"] = Takes.Number, ["names covered"] = Takes.Nothing, ["name uncovered"] = Takes.Nothing, ["names not covered"] = Takes.Nothing,
        ["table open"] = Takes.Nothing, ["table closed"] = Takes.Nothing, ["figures copied"] = Takes.Nothing,

        // Comparing.
        ["view panels"] = Takes.Number, ["no view panels"] = Takes.Nothing, ["view panel turned"] = Takes.Nothing, ["view panel linked"] = Takes.Nothing, ["view panels arranged"] = Takes.Nothing,
        ["view panel drawn its own way"] = Takes.Nothing, ["view panel swapped"] = Takes.Nothing,
        ["side by side"] = Takes.Nothing, ["not side by side"] = Takes.Nothing, ["side by side unlinked"] = Takes.Nothing, ["side by side linked"] = Takes.Nothing,

        // Keeping, sorting, taking away.
        ["bookmarks made"] = Takes.Number, ["bookmark renamed"] = Takes.Nothing, ["bookmark noted"] = Takes.Nothing, ["bookmark gone to"] = Takes.Nothing, ["folder made"] = Takes.Nothing,
        ["bookmarks in a folder"] = Takes.Number, ["bookmarks removed"] = Takes.Nothing, ["tour playing"] = Takes.Nothing, ["tour at stop"] = Takes.Number, ["no tour"] = Takes.Nothing,
        ["scan rated"] = Takes.Nothing, ["scan not rated"] = Takes.Nothing, ["colour code made"] = Takes.Nothing, ["colour code on the scan"] = Takes.Nothing, ["colour code removed"] = Takes.Nothing,
        ["scans chosen"] = Takes.Number, ["scan ignored"] = Takes.Nothing, ["no scan ignored"] = Takes.Nothing, ["picture saved"] = Takes.Nothing,

        // A scan's views.
        ["views set"] = Takes.Nothing, ["views put back"] = Takes.Nothing, ["named view"] = Takes.Nothing,

        // Facts, and learning before testing.
        ["own fact added"] = Takes.Nothing, ["own fact removed"] = Takes.Nothing, ["attachments on"] = Takes.Nothing, ["attachments off"] = Takes.Nothing,
        ["walking"] = Takes.Nothing, ["walk at step"] = Takes.Number, ["walk ended"] = Takes.Nothing, ["not walking"] = Takes.Nothing,

        // Studying.
        ["session started"] = Takes.Nothing, ["session answered"] = Takes.Number, ["session ended"] = Takes.Nothing, ["no session"] = Takes.Nothing,
        ["planner open"] = Takes.Nothing, ["plan asks only"] = Takes.Word, ["plan answers typed"] = Takes.Nothing,
        ["plan can start"] = Takes.Nothing, ["plan saved"] = Takes.Nothing, ["saved plan removed"] = Takes.Nothing,
        ["daily goal set"] = Takes.Nothing, ["daily goal off"] = Takes.Nothing,
        ["paper being made"] = Takes.Nothing, ["paper has stations"] = Takes.Number, ["paper saved"] = Takes.Nothing, ["paper on its first page"] = Takes.Nothing, ["paper started"] = Takes.Nothing,
        ["paper at station"] = Takes.Number, ["paper's sheet"] = Takes.Nothing, ["no paper"] = Takes.Nothing, ["paper removed"] = Takes.Nothing,

        // Preferences and keys.
        ["key given"] = Takes.Nothing, ["key taken back"] = Takes.Nothing, ["ball look changed"] = Takes.Nothing, ["ball look as started"] = Takes.Nothing,
    };

    /// <summary>What a lesson can put in order before it starts.</summary>
    public static readonly string[] Starts =
    {
        "display", "right-edge", "turning", "display-part", "measurements", "points", "checklist", "facts", "skeleton-panel", "bookmarks-panel", "study-panel", "panels-folded",
    };

    /// <summary>A step's check, read: the phrase of <see cref="Checks"/>, and the number or the word it was given.</summary>
    public sealed record Check(string Phrase, double Number, string Word)
    {
        public static readonly Check Read = new("read", 0, "");
        /// <summary>Nothing to do but read it.</summary>
        public bool IsReading => Phrase == "read";
        public override string ToString() => Word.Length > 0 ? $"{Phrase} {Word}" : Number != 0 ? $"{Phrase} {Number.ToString(CultureInfo.InvariantCulture)}" : Phrase;
    }

    /// <summary>One step of a lesson.</summary>
    public sealed class Step
    {
        public string Title = "";
        /// <summary>What to do, a paragraph to each line.</summary>
        public List<string> Lines = new();
        public Check Done = Check.Read;
        /// <summary>What is ringed in the window: a path through the menus or the right edge ("Model › Mark › Point"), or a control by name ("#GyroBall"); empty for nothing.</summary>
        public string PointAt = "";
        /// <summary>The help's topics on it.</summary>
        public List<string> More = new();
        public string Text => string.Join("\n", Lines);
    }

    /// <summary>One lesson, as read from its file.</summary>
    public sealed class Lesson
    {
        public string Id = "";
        public string Title = "";
        public int Minutes;
        /// <summary>The scan it opens on: an id, "skeleton", or "nothing".</summary>
        public string OpensOn = "";
        public List<string> StartsWith = new();
        public string YouWill = "";
        public List<Step> Steps = new();
        public List<string> Problems = new();

        /// <summary>All the lesson's words, for searching.</summary>
        public string Text => string.Join("\n", new[] { Title, YouWill }.Concat(Steps.SelectMany(s => s.Lines.Prepend(s.Title))));
    }

    /// <summary>What a lesson opens on when it leaves the window as it is.</summary>
    public const string OpensOnNothing = "nothing";

    private static readonly Regex MinutesLine = new(@"^(?<n>\d+) minutes?$");
    private static readonly Regex IdWord = new(@"^[a-z0-9-]+$");

    /// <summary>Read every lesson in a folder ("*.md"; the file's name without ".md" is the lesson's id).</summary>
    public static List<Lesson> ReadFolder(string folder)
    {
        if (!Directory.Exists(folder)) return new List<Lesson>();
        return Directory.GetFiles(folder, "*.md").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => ReadLesson(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f))).ToList();
    }

    /// <summary>Read one lesson from its text.</summary>
    public static Lesson ReadLesson(string id, string text)
    {
        Lesson lesson = new() { Id = id };
        if (!IdWord.IsMatch(id)) lesson.Problems.Add($"the file's name \"{id}\" is not lower-case letters, digits and -");
        Step? step = null;
        bool doneGiven = false;
        int lineNumber = 0;
        void EndStep()
        {
            if (step == null) return;
            if (step.Lines.Count == 0) lesson.Problems.Add($"the step \"{step.Title}\" says nothing to do");
            if (!doneGiven) lesson.Problems.Add($"the step \"{step.Title}\" has no \"Done when:\"");
        }
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            lineNumber++;
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("# "))
            {
                if (lesson.Title.Length > 0) lesson.Problems.Add($"line {lineNumber}: a second title");
                lesson.Title = line[2..].Trim();
                continue;
            }
            if (line.StartsWith("## "))
            {
                EndStep();
                step = new Step { Title = line[3..].Trim() };
                doneGiven = false;
                lesson.Steps.Add(step);
                continue;
            }
            if (step == null)
            {
                if (Value(line, "Takes:") is { } takes)
                {
                    Match minutes = MinutesLine.Match(takes);
                    if (minutes.Success) lesson.Minutes = int.Parse(minutes.Groups["n"].Value, CultureInfo.InvariantCulture);
                    else lesson.Problems.Add($"line {lineNumber}: \"{takes}\" is not a number of minutes");
                }
                else if (Value(line, "Opens on:") is { } on) lesson.OpensOn = on;
                else if (Value(line, "Starts with:") is { } with)
                {
                    lesson.StartsWith = with.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
                    foreach (string unknown in lesson.StartsWith.Where(w => !Starts.Contains(w))) lesson.Problems.Add($"line {lineNumber}: a lesson cannot start with \"{unknown}\"");
                }
                else if (Value(line, "You will:") is { } will) lesson.YouWill = will;
                else lesson.Problems.Add($"line {lineNumber}: text before the first step");
                continue;
            }
            if (Value(line, "Done when:") is { } when)
            {
                if (doneGiven) lesson.Problems.Add($"line {lineNumber}: a second \"Done when:\" in one step");
                doneGiven = true;
                if (ReadCheck(when, out Check check, out string problem)) step.Done = check;
                else lesson.Problems.Add($"line {lineNumber}: {problem}");
            }
            else if (Value(line, "Point at:") is { } at) step.PointAt = at;
            else if (Value(line, "More:") is { } more) step.More = more.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
            else step.Lines.Add(line);
        }
        EndStep();
        if (lesson.Title.Length == 0) lesson.Problems.Add("no title");
        if (lesson.Minutes <= 0) lesson.Problems.Add("no \"Takes:\" line");
        if (lesson.OpensOn.Length == 0) lesson.Problems.Add("no \"Opens on:\" line");
        if (lesson.YouWill.Length == 0) lesson.Problems.Add("no \"You will:\" line");
        if (lesson.Steps.Count < 2) lesson.Problems.Add("fewer than two steps");
        return lesson;
    }

    private static string? Value(string line, string name) => line.StartsWith(name, StringComparison.Ordinal) ? line[name.Length..].Trim() : null;

    /// <summary>Read a step's check: the longest phrase known that it begins with, then the number or the word that phrase takes.</summary>
    public static bool ReadCheck(string text, out Check check, out string problem)
    {
        check = Check.Read;
        problem = "";
        string phrase = Checks.Keys.Where(k => text == k || text.StartsWith(k + " ", StringComparison.Ordinal)).OrderByDescending(k => k.Length).FirstOrDefault() ?? "";
        if (phrase.Length == 0)
        {
            problem = $"\"{text}\" is not something a step can be done by";
            return false;
        }
        string rest = text[phrase.Length..].Trim();
        switch (Checks[phrase])
        {
            case Takes.Nothing when rest.Length > 0:
                problem = $"\"{phrase}\" takes nothing after it, and \"{rest}\" follows";
                return false;
            case Takes.Number:
                if (!double.TryParse(rest, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || number <= 0)
                {
                    problem = $"\"{phrase}\" needs a number after it, not \"{rest}\"";
                    return false;
                }
                check = new Check(phrase, number, "");
                return true;
            case Takes.Word:
                if (rest.Length == 0)
                {
                    problem = $"\"{phrase}\" needs a word after it";
                    return false;
                }
                check = new Check(phrase, 0, rest);
                return true;
            default:
                check = new Check(phrase, 0, "");
                return true;
        }
    }

    /// <summary>What is wrong across all the lessons: problems in each, topics that do not exist, two lessons of one title.</summary>
    public static List<string> ProblemsAcross(IReadOnlyList<Lesson> lessons, IEnumerable<string> topics)
    {
        HashSet<string> there = topics.ToHashSet();
        List<string> problems = new();
        foreach (Lesson lesson in lessons)
        {
            problems.AddRange(lesson.Problems.Select(p => $"{lesson.Id}: {p}"));
            foreach (Step step in lesson.Steps)
                foreach (string topic in step.More.Where(t => !there.Contains(t)))
                    problems.Add($"{lesson.Id}, \"{step.Title}\": the topic \"{topic}\" does not exist");
        }
        foreach (IGrouping<string, Lesson> twice in lessons.GroupBy(l => l.Title).Where(g => g.Count() > 1))
            problems.Add($"two lessons are called \"{twice.Key}\"");
        return problems;
    }

    /// <summary>The help's topics no lesson leads to: what the tutorial does not practise yet.</summary>
    public static List<string> TopicsWithNoLesson(IReadOnlyList<Lesson> lessons, IEnumerable<string> topics)
    {
        HashSet<string> led = lessons.SelectMany(l => l.Steps).SelectMany(s => s.More).ToHashSet();
        return topics.Where(t => !led.Contains(t)).ToList();
    }

    /// <summary>The lessons that lead to a topic, in the order given.</summary>
    public static List<Lesson> LessonsOn(IReadOnlyList<Lesson> lessons, string topic) => lessons.Where(l => l.Steps.Any(s => s.More.Contains(topic))).ToList();
}

/// <summary>
/// How far a person has come in the tutorial: the lessons done, and the
/// step a lesson was left at. Kept with the window's layout as two short
/// lines, on this computer only.
/// </summary>
public sealed class LessonProgress
{
    private readonly HashSet<string> _done = new();
    /// <summary>Each lesson begun and not finished, with the step it was left at (from 0) and the steps before it that were skipped.</summary>
    private readonly Dictionary<string, (int Step, int[] Skipped)> _left = new();

    public bool IsDone(string id) => _done.Contains(id);
    public int DoneCount => _done.Count;

    /// <summary>The step a lesson was left at; 0 for one not begun, or done.</summary>
    public int LeftAt(string id) => _left.TryGetValue(id, out (int Step, int[] Skipped) left) ? left.Step : 0;
    /// <summary>The steps before the one a lesson was left at that were skipped, not done (from 0).</summary>
    public IReadOnlyList<int> SkippedBefore(string id) => _left.TryGetValue(id, out (int Step, int[] Skipped) left) ? left.Skipped : Array.Empty<int>();
    public bool IsBegun(string id) => _left.ContainsKey(id);

    /// <summary>A lesson is on this step now, with these steps skipped so far.</summary>
    public void At(string id, int step, IEnumerable<int>? skipped = null)
    {
        if (step <= 0 && !_left.ContainsKey(id) && _done.Contains(id)) return;
        step = Math.Max(0, step);
        _left[id] = (step, (skipped ?? Array.Empty<int>()).Where(s => s >= 0 && s < step).Distinct().Order().ToArray());
    }

    /// <summary>A lesson was gone through to its end.</summary>
    public void Finish(string id)
    {
        _done.Add(id);
        _left.Remove(id);
    }

    /// <summary>Everything counts as not done yet.</summary>
    public void Forget()
    {
        _done.Clear();
        _left.Clear();
    }

    /// <summary>As kept: "id,id" and "id:step,id:step", a step followed by those skipped before it ("id:4/1/2").</summary>
    public (string Done, string Left) Kept() =>
        (string.Join(",", _done.OrderBy(d => d, StringComparer.Ordinal)), string.Join(",", _left.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l =>
            $"{l.Key}:{string.Join("/", l.Value.Skipped.Prepend(l.Value.Step).Select(n => n.ToString(CultureInfo.InvariantCulture)))}")));

    /// <summary>Read what was kept; what cannot be read is left out.</summary>
    public static LessonProgress From(string done, string left)
    {
        LessonProgress progress = new();
        foreach (string id in done.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) progress._done.Add(id);
        foreach (string one in left.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int colon = one.LastIndexOf(':');
            if (colon <= 0) continue;
            int[] numbers = one[(colon + 1)..].Split('/').Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1).ToArray();
            if (numbers[0] >= 0) progress._left[one[..colon]] = (numbers[0], numbers.Skip(1).Where(n => n >= 0 && n < numbers[0]).Distinct().Order().ToArray());
        }
        return progress;
    }

    /// <summary>The lesson to go on with: one begun and left, else the first not done, else none.</summary>
    public string? NextOf(IEnumerable<string> inOrder)
    {
        List<string> ids = inOrder.ToList();
        return ids.FirstOrDefault(id => _left.ContainsKey(id) && !_done.Contains(id)) ?? ids.FirstOrDefault(id => !_done.Contains(id));
    }
}
