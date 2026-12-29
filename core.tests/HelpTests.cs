// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>Checks for the advanced help's topics (R-61): the files shipped with the app, and the reader that checks them.</summary>
public static class HelpTests
{
    /// <summary>The topics written first: the turning tools and the colour maps.</summary>
    public static readonly string[] FirstTopics = { "turning", "gyro-ball", "spin", "curvature-map", "thickness-map" };

    /// <summary>Stage 10's topics (D-287): the Facts part, attachments on the bone, the questions beyond names.</summary>
    public static readonly string[] FactTopics = { "facts", "attachments", "beyond-names" };

    public static void Run(ContentPack pack, string repo)
    {
        string folder = Path.Combine(repo, "app", "help");
        List<HelpTopics.Topic> topics = HelpTopics.ReadFolder(folder);
        List<string> problems = HelpTopics.ProblemsAcross(topics);
        foreach (string problem in problems) Console.WriteLine("  help: " + problem);
        Check($"help: the topics shipped with the app ({topics.Count}) are read with no problems", topics.Count >= FirstTopics.Length && problems.Count == 0);
        Check("help: the turning tools and the colour maps have topics first: turning, the gyro ball, Spin, the curvature map, the thickness map",
            FirstTopics.All(id => topics.Any(t => t.Id == id)));
        Check("help: Stage 10 has its topics: Facts, attachments on the bone and the questions beyond names, each linked to the other two, their pictures made with what they show opened for them",
            FactTopics.All(id => topics.Any(t => t.Id == id))
            && FactTopics.All(id => FactTopics.Where(other => other != id).All(other => topics.First(t => t.Id == id).Related.Any(r => r.Id == other)))
            && FactTopics.All(id => topics.First(t => t.Id == id).Pictures.All(p => p.Open.Length > 0)));
        Check("help: every topic has a title, where it is found, the seven parts in order, numbered steps and at least one picture",
            topics.All(t => t.Title.Length > 0 && t.FoundIn.Length > 0 && t.Sections.Select(s => s.Part).SequenceEqual(HelpTopics.Parts) && t.Steps.Count >= 2 && t.Pictures.Count >= 1));
        List<HelpTopics.Picture> pictures = topics.SelectMany(t => t.Pictures).ToList();
        List<HelpTopics.Picture> ofScans = pictures.Where(p => p.Scan != HelpTopics.WholeSkeleton).ToList();
        List<string> missingScans = ofScans.Where(p => pack.Specimens.All(s => s.Id != p.Scan)).Select(p => p.Name).ToList();
        Check($"help: every picture is of a scan in the pack, credited by its record, or of the whole skeleton ({pictures.Count} pictures{(missingScans.Count > 0 ? "; not in the pack: " + string.Join(", ", missingScans) : "")})",
            missingScans.Count == 0 && ofScans.All(p => pack.Specimens.First(s => s.Id == p.Scan).Provenance is { Licence.Length: > 0, Attribution.Length: > 0 }));
        List<string> notSaid = ofScans.Where(p => p.Subject == "bone" && pack.Specimens.First(s => s.Id == p.Scan).Generic && !p.Caption.Contains("not bone")).Select(p => p.Name).ToList();
        Check($"help: a picture of a generic model says that it is not bone{(notSaid.Count > 0 ? " (not said: " + string.Join(", ", notSaid) + ")" : "")}", notSaid.Count == 0);

        // The contents: every topic in one group, and the lessons in the tutorial's own list.
        List<HelpContents.Group> groups = HelpContents.Read(File.ReadAllText(Path.Combine(folder, "contents.txt")), out List<string> contentsProblems);
        contentsProblems.AddRange(HelpContents.ProblemsWith(groups, topics.Select(t => t.Id)));
        foreach (string problem in contentsProblems) Console.WriteLine("  help contents: " + problem);
        Check($"help: the contents list every topic once, in {groups.Count} groups", groups.Count > 4 && contentsProblems.Count == 0);

        // The tutorial's lessons (agreed on 2026-12-27).
        string lessonFolder = Path.Combine(folder, Lessons.Folder);
        List<Lessons.Lesson> lessons = Lessons.ReadFolder(lessonFolder);
        List<string> lessonProblems = Lessons.ProblemsAcross(lessons, topics.Select(t => t.Id));
        List<HelpContents.Group> lessonGroups = HelpContents.Read(File.ReadAllText(Path.Combine(lessonFolder, "contents.txt")), out List<string> lessonContents);
        lessonProblems.AddRange(lessonContents);
        lessonProblems.AddRange(HelpContents.ProblemsWith(lessonGroups, lessons.Select(l => l.Id)));
        lessonProblems.AddRange(lessons.Where(l => l.OpensOn is not (HelpTopics.WholeSkeleton or Lessons.OpensOnNothing) && pack.Specimens.All(s => s.Id != l.OpensOn)).Select(l => $"{l.Id}: opens on \"{l.OpensOn}\", which is not in the pack"));
        foreach (string problem in lessonProblems) Console.WriteLine("  tutorial: " + problem);
        Check($"tutorial: the {lessons.Count} lessons shipped with the app are read with no problems, each listed once, in {lessonGroups.Count} groups, and open on scans of the pack", lessons.Count > 20 && lessonProblems.Count == 0);
        Check("tutorial: every scan a lesson opens on is a real one, never a generic model", lessons.All(l => pack.Specimens.FirstOrDefault(s => s.Id == l.OpensOn) is not { Generic: true }));
        // Preparing the collection is the maintainers' work, not a student's: it has a topic and no lesson.
        List<string> unpractised = Lessons.TopicsWithNoLesson(lessons, topics.Select(t => t.Id)).Where(id => id != "adding-to-collection").ToList();
        Check($"tutorial: every feature the help explains is practised in a lesson that leads to its topic{(unpractised.Count > 0 ? " (not: " + string.Join(", ", unpractised) + ")" : "")}", unpractised.Count == 0);
        Check("tutorial: no lesson holds a banned word, and every step is short enough for its card (at most 60 words)",
            lessons.All(l => !WordList.Banned.In(l.Text) && l.Steps.All(s => s.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 60)));
        List<string> neverAsked = Lessons.Checks.Keys.Where(c => lessons.All(l => l.Steps.All(s => s.Done.Phrase != c))).ToList();
        Check($"tutorial: every way a step can be done is used by a lesson{(neverAsked.Count > 0 ? " (not: " + string.Join(", ", neverAsked) + ")" : "")}", neverAsked.Count == 0);
        string pictureFolder = Path.Combine(folder, "pictures");
        List<string> notMade = pictures.Where(p => !File.Exists(Path.Combine(pictureFolder, p.FileName))).Select(p => p.FileName).ToList();
        Check($"help: every topic's pictures have been made by the app's help-picture mode{(notMade.Count > 0 ? " (missing: " + string.Join(", ", notMade) + ")" : "")}", notMade.Count == 0);
        List<string> unused = Directory.Exists(pictureFolder)
            ? Directory.GetFiles(pictureFolder, "*.png").Select(Path.GetFileName).Where(f => pictures.All(p => p.FileName != f)).Select(f => f!).ToList() : new List<string>();
        Check($"help: no picture is left in the folder that no topic uses{(unused.Count > 0 ? " (" + string.Join(", ", unused) + ")" : "")}", unused.Count == 0);
        Check("help: no topic holds a banned word", topics.All(t => !WordList.Banned.In(t.Text) && !WordList.Banned.In(t.Id)));

        // The reader catches what it is there for.
        const string Sound = "# A tool\n\nFound in: Display > A tool\n\n## What it is\n\nA tool.\n\n## What it can show you\n\n![The tool on the hip bone](picture: a-tool | scan hip_bone_r_uncg | display curvature, plain | view turned | subject bone)\n\n"
            + "## When to use it, and why\n\nOften.\n\n## How to use it\n\n1. Choose it.\n2. Use it.\n\n## Reading the result\n\nRed is convex.\n\n## Limits and cautions\n\nNone.\n\n## Related topics\n\n- [Turning the model](turning)\n";
        HelpTopics.Topic sound = HelpTopics.Read("a-tool", Sound);
        Check("help reader: a sound topic is read whole: its parts, steps, picture recipe and related topic",
            sound.Problems.Count == 0 && sound.Steps.Count == 2 && sound.Pictures is [{ Name: "a-tool", Scan: "hip_bone_r_uncg", View: "turned", Subject: "bone" } p] && p.Display.SequenceEqual(new[] { "curvature", "plain" })
            && p.Caption == "The tool on the hip bone" && sound.Related.SequenceEqual(new[] { ("Turning the model", "turning") }) && sound.FoundIn == "Display > A tool");
        Check("help reader: a picture of one control is read with the control's name",
            HelpTopics.ReadRecipe(" key | scan hip_bone_r_uncg | display thickness | subject control ColourMapLegend", "The key", out HelpTopics.Picture? control, out _)
            && control is { Subject: "control", Control: "ColourMapLegend", View: "front" });
        Check("help reader: a picture with something opened for it (Facts, the attachments, the planner's Beyond names) is read with what is opened; an unknown opening is refused; most open nothing",
            HelpTopics.ReadRecipe("facts-part | scan humerus_l_kontny | display none | view front | subject control FactsPart | open facts", "Facts", out HelpTopics.Picture? opened, out _)
            && opened is { Open: "facts", Subject: "control", Control: "FactsPart" }
            && HelpTopics.ReadRecipe("plan | scan humerus_l_kontny | subject control BeyondNamesBody | open beyond-names", "Beyond names", out HelpTopics.Picture? planned, out _) && planned!.Open == "beyond-names"
            && !HelpTopics.ReadRecipe("x | scan humerus_l_kontny | subject bone | open everything", "X", out _, out string openProblem) && openProblem.Contains("what is opened must be")
            && control!.Open == "" && new[] { "facts", "attachments", "beyond-names" }.All(HelpTopics.Opens.Contains) && HelpTopics.Opens.Distinct().Count() == HelpTopics.Opens.Length);
        Check("help reader: a picture of a bone with what is drawn over it, of several controls together, and of one of the app's own windows",
            HelpTopics.ReadRecipe("a | scan humerus_l_kontny | subject bone with marks, CoverStrip", "A", out HelpTopics.Picture? over, out _) && over is { Subject: "bone" } && over.With.SequenceEqual(new[] { "marks", "CoverStrip" })
            && HelpTopics.ReadRecipe("b | scan skeleton | subject controls RockRow, RockFarRow | open study-settings", "B", out HelpTopics.Picture? together, out _)
            && together is { Subject: "control", Control: "RockRow", Scan: "skeleton" } && together.With.SequenceEqual(new[] { "RockFarRow" })
            && HelpTopics.ReadRecipe("c | scan humerus_l_kontny | subject window Preferences | open preferences", "C", out HelpTopics.Picture? window, out _) && window is { Subject: "window", Control: "Preferences" }
            && !HelpTopics.ReadRecipe("d | scan humerus_l_kontny | subject controls Alone", "D", out _, out _));
        ContentsAndLessonReaders();
        bool Refused(string text) => HelpTopics.Read("a-tool", text).Problems.Count > 0;
        Check("help reader: a topic missing a part, with its parts out of order, with a part of its own, or with no steps is refused",
            Refused(Sound.Replace("## Limits and cautions\n\nNone.\n\n", "")) && Refused(Sound.Replace("## When to use it, and why", "## SWAP").Replace("## How to use it", "## When to use it, and why").Replace("## SWAP", "## How to use it"))
            && Refused(Sound.Replace("## Reading the result", "## Tips")) && Refused(Sound.Replace("1. Choose it.\n2. Use it.", "Choose it and use it.")));
        Check("help reader: a picture with no scan, an unknown display word, an unknown view, an unknown subject or no words of its own is refused",
            Refused(Sound.Replace(" | scan hip_bone_r_uncg", "")) && Refused(Sound.Replace("curvature, plain", "sparkles")) && Refused(Sound.Replace("view turned", "view sideways"))
            && Refused(Sound.Replace("subject bone", "subject everything")) && Refused(Sound.Replace("![The tool on the hip bone]", "![]")) && Refused(Sound.Replace("(picture: a-tool", "(picture: A Tool")));
        Check("help reader: across topics, a related topic that does not exist and a picture name used twice are found",
            HelpTopics.ProblemsAcross(new[] { sound }).Any(x => x.Contains("\"turning\" does not exist"))
            && HelpTopics.ProblemsAcross(new[] { sound, HelpTopics.Read("other", Sound.Replace("# A tool", "# Another")) }).Any(x => x.Contains("\"a-tool\" is used more than once")));
        List<HelpTopics.Topic> found = HelpTopics.Search(topics, "thickness");
        Check($"help search: by a word in the title or in the text, case ignored; titles first ({string.Join(", ", found.Select(t => t.Id))})",
            found.Count >= 2 && found[0].Id == "thickness-map" && found.Any(t => t.Id == "curvature-map") && HelpTopics.Search(topics, "GYRO ball").FirstOrDefault()?.Id == "gyro-ball"
            && HelpTopics.Search(topics, "zzzz").Count == 0 && HelpTopics.Search(topics, " ").Count == 0);
        // R-60: every tooltip is given through the one shared function, so that a switch, keys and help pointers can be added in one place.
        List<string> raw = new();
        System.Text.RegularExpressions.Regex given = new(@"(?<![!=<>])\bTooltipText\s*=(?!=)(?>\s*)(?!Bones\.Ui\.Tips\.Text\()|\b(SetItemTooltip|SetTooltipText)\s*\([^,]*,(?>\s*)(?!Bones\.Ui\.Tips\.Text\()");
        foreach (string file in Directory.GetFiles(Path.Combine(repo, "app", "scripts"), "*.cs", SearchOption.AllDirectories))
        {
            if (Path.GetFileName(file).Contains("SelfTest") || Path.GetFileName(file) == "Tips.cs") continue;
            string text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match place in given.Matches(text))
                raw.Add($"{Path.GetFileName(file)}:{text[..place.Index].Count(c => c == '\n') + 1}");
        }
        foreach (string where in raw) Console.WriteLine("  a tooltip not given through Tips.Text: " + where);
        Check($"tooltips: every one in the app's code is given through the one shared function, Bones.Ui.Tips{(raw.Count > 0 ? $" ({raw.Count} are not)" : "")}",
            raw.Count == 0 && given.IsMatch("b.TooltipText = \"Go\";") && given.IsMatch("m.SetItemTooltip(at,\n  tip);") && !given.IsMatch("TooltipText = Bones.Ui.Tips.Text(\"Go\")")
            && !given.IsMatch("m.SetItemTooltip(at,\n  Bones.Ui.Tips.Text(tip));") && !given.IsMatch("if (b.TooltipText == \"\")"));
        // The banned-word check, tried on a made-up list: its words, its allowed phrases, and a picture's bytes.
        WordList madeUp = WordList.From(new[] { "# a note", "zorblax", "quuxtool", "allow: unzorblaxed" });
        Check("the banned-word check catches a word in a help topic and in a file's name",
            madeUp.In(Sound.Replace("A tool.", "Written with Zorblax.")) && madeUp.In("help/quuxtool-notes.md") && !madeUp.In(Sound) && madeUp.Count == 2);
        byte[] picture = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0xFF, 0x00 };
        byte[] marked = picture.Concat(System.Text.Encoding.ASCII.GetBytes("caBX" + "ZORBLAX")).Concat(new byte[] { 0xE2, 0x00, 0x10 }).ToArray();
        Check("the banned-word check also reads a picture's bytes: a word carried inside is caught, a plain picture passes",
            madeUp.InBytes(marked) && !madeUp.InBytes(picture));
        Check("an allowed phrase is not a match; the word alone still is; ordinary words are not",
            !madeUp.In("the bone was unzorblaxed") && madeUp.In("unzorblaxed, then zorblax") && !madeUp.In("a gentle curve, the pilot hole, the ilium"));
        Check("the maintainers' list, when this copy has it, catches each of its own words",
            WordList.Banned.Words.All(w => WordList.Banned.In("x " + w + " x")));
    }

    /// <summary>The readers of the contents and of the lessons catch what they are there for, and how far a person has come is kept and read back.</summary>
    private static void ContentsAndLessonReaders()
    {
        List<HelpContents.Group> groups = HelpContents.Read("# a note\nFirst\n- one\n- two\n\nSecond\n- three\n", out List<string> none);
        Check("help contents reader: groups with their topics, in order; notes left out",
            none.Count == 0 && groups.Select(g => g.Title).SequenceEqual(new[] { "First", "Second" }) && groups[0].Ids.SequenceEqual(new[] { "one", "two" }) && groups[1].Ids.SequenceEqual(new[] { "three" }));
        Check("help contents reader: a topic listed twice, one not listed, one that does not exist, and one before any group are found",
            HelpContents.ProblemsWith(groups, new[] { "one", "two", "four" }) is { Count: 2 } wrong && wrong.Any(w => w.Contains("three")) && wrong.Any(w => w.Contains("four"))
            && HelpContents.Read("A\n- one\n- one\n", out List<string> twice).Count == 1 && twice.Count == 1
            && HelpContents.Read("- one\nA\n- two\n", out List<string> early).Count >= 1 && early.Count == 1);

        const string Sound = "# A lesson\nTakes: 3 minutes\nOpens on: humerus_l_kontny\nStarts with: display, turning\nYou will: turn it.\n\n## Turn it\n\nDrag it.\nThen let go.\nDone when: turned 60\nPoint at: #GyroBall\nMore: turning, gyro-ball\n\n"
            + "## Read\nLook.\nDone when: read\n";
        Lessons.Lesson lesson = Lessons.ReadLesson("a-lesson", Sound);
        Check("lesson reader: a sound lesson is read whole: how long, what it opens on and starts with, each step's words, what it is done by, what it points at and its topics",
            lesson.Problems.Count == 0 && lesson is { Title: "A lesson", Minutes: 3, OpensOn: "humerus_l_kontny", YouWill: "turn it." } && lesson.StartsWith.SequenceEqual(new[] { "display", "turning" }) && lesson.Steps.Count == 2
            && lesson.Steps[0] is { Title: "Turn it", PointAt: "#GyroBall", Done: { Phrase: "turned", Number: 60 } } first && first.Lines.Count == 2 && first.More.SequenceEqual(new[] { "turning", "gyro-ball" }) && lesson.Steps[1].Done.IsReading);
        bool Refused(string from, string to) => Lessons.ReadLesson("a-lesson", Sound.Replace(from, to)).Problems.Count > 0;
        Check("lesson reader: a step with nothing to do, with no \"Done when\", with an unknown check, or a check given no number or a word it does not take, is refused",
            Refused("Drag it.\nThen let go.\n", "") && Refused("Done when: turned 60\n", "") && Refused("turned 60", "whirled 60") && Refused("turned 60", "turned") && Refused("turned 60", "turned far") && Refused("Done when: read", "Done when: read twice"));
        Check("lesson reader: a lesson with no minutes, no scan to open on, an unknown thing to start with, or one step alone is refused",
            Refused("Takes: 3 minutes\n", "") && Refused("Takes: 3 minutes", "Takes: ages") && Refused("Opens on: humerus_l_kontny\n", "") && Refused("display, turning", "display, fireworks") && Refused("## Read\nLook.\nDone when: read\n", ""));
        Check("lesson reader: the longest check that fits is taken (\"slice at 35\" is a place, \"slice off\" is not \"slice o…\"), and a word may hold spaces",
            Lessons.ReadCheck("slice at 35", out Lessons.Check at, out _) && at is { Phrase: "slice at", Number: 35 } && Lessons.ReadCheck("slice off", out Lessons.Check off, out _) && off.Phrase == "slice off"
            && Lessons.ReadCheck("part open Landmark checklist", out Lessons.Check part, out _) && part is { Phrase: "part open", Word: "Landmark checklist" } && Lessons.ReadCheck("names not covered", out Lessons.Check names, out _) && names.Phrase == "names not covered");
        Check("lessons: which lead to a topic, which topics none leads to, and a topic that does not exist",
            Lessons.LessonsOn(new[] { lesson }, "gyro-ball").Count == 1 && Lessons.LessonsOn(new[] { lesson }, "spin").Count == 0 && Lessons.TopicsWithNoLesson(new[] { lesson }, new[] { "turning", "spin" }).SequenceEqual(new[] { "spin" })
            && Lessons.ProblemsAcross(new[] { lesson }, new[] { "turning" }).Single().Contains("gyro-ball"));

        LessonProgress progress = new();
        progress.At("one", 2);
        progress.Finish("two");
        progress.At("three", 4);
        progress.Finish("three");
        (string done, string left) = progress.Kept();
        LessonProgress back = LessonProgress.From(done, left);
        Check("tutorial: what is done and where a lesson was left are kept and read back; a lesson finished is no longer left anywhere; the next is the first not done",
            back.IsDone("two") && back.IsDone("three") && !back.IsDone("one") && back.LeftAt("one") == 2 && back.IsBegun("one") && !back.IsBegun("three") && back.DoneCount == 2
            && back.NextOf(new[] { "two", "one", "three" }) == "one" && LessonProgress.From("two,,x y", "one:zebra,:3,four:1") is var rough && rough.IsDone("two") && rough.LeftAt("four") == 1 && !rough.IsBegun("one"));
        LessonProgress skipping = new();
        skipping.At("one", 4, new[] { 2, 0, 6 });
        skipping.At("two", 3);
        LessonProgress skippingBack = LessonProgress.From(skipping.Kept().Done, skipping.Kept().Left);
        Check("tutorial: the steps skipped before a lesson was left are kept with it (only those before it), and one kept without them reads as before",
            skippingBack.LeftAt("one") == 4 && skippingBack.SkippedBefore("one").SequenceEqual(new[] { 0, 2 }) && skippingBack.LeftAt("two") == 3 && skippingBack.SkippedBefore("two").Count == 0
            && LessonProgress.From("", "one:4").LeftAt("one") == 4 && LessonProgress.From("", "one:4/9/x/1").SkippedBefore("one").SequenceEqual(new[] { 1 }) && LessonProgress.From("", "one:/1") is var bad && !bad.IsBegun("one"));
        back.Forget();
        Check("tutorial: started afresh, nothing is done and nothing is left", back.DoneCount == 0 && !back.IsBegun("one") && back.Kept() is ("", ""));
    }
}
