// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for the study mode's Stage 7 (S4; D-254, D-255), its engine-free
/// part: the settings for saying names and for Rock, how a rock goes, and
/// which names are covered.
/// </summary>
public static class StudyLearnTests
{
    public static void Run(ContentPack pack)
    {
        Settings();
        Rock();
        Cover();
        Saying(pack);
        Walk(pack);
        Tour();
    }

    private static void Settings()
    {
        StudySettings start = new();
        Check("learn settings: as Bones starts, names are said when the speaker is pressed, at the usual pace, by the computer's own voice; Rock is off, 15° to each side (S4, D-255)",
            start.SayNames == SayNames.OnPress && start.VoicePace == VoicePace.Normal && start.Voice == "" && start.Rock == RockWhen.Off && start.RockDegrees == 15
            && StudySettings.RockChoices.SequenceEqual(new[] { 10, 15, 20 }));
        StudySettings odd = new() { SayNames = (SayNames)9, VoicePace = (VoicePace)(-1), Rock = (RockWhen)7, RockDegrees = 90, Voice = "  " + new string('v', 400) };
        odd.Tidy();
        StudySettings near = new() { RockDegrees = 12, Voice = null! };
        near.Tidy();
        StudySettings between = new() { RockDegrees = 18 };
        between.Tidy();
        Check("learn settings: what a file holds amiss is put right (a choice that is none of them, a rock that is none of 10°, 15° and 20°, a voice's name too long or missing)",
            odd.SayNames == SayNames.OnPress && odd.VoicePace == VoicePace.Normal && odd.Rock == RockWhen.Off && odd.RockDegrees == 20 && odd.Voice.Length == StudySettings.LongestVoice
            && near.RockDegrees == 10 && near.Voice == "" && between.RockDegrees == 20);
        StudySessionsFile file = new();
        file.Settings.SayNames = SayNames.Themselves;
        file.Settings.Voice = "Hazel";
        file.Settings.VoicePace = VoicePace.Slower;
        file.Settings.Rock = RockWhen.LearningAndAnswers;
        file.Settings.RockDegrees = 20;
        string text = file.ToText();
        StudySessionsFile again = StudySessionsFile.FromText(text);
        StudySessionsFile old = StudySessionsFile.FromText("{\"settings\":{\"retention\":0.85}}");
        Check("learn settings: kept in the saved sessions' file in words, and read back; a file from before them reads as Bones starts",
            text.Contains("\"sayNames\": \"themselves\"") && text.Contains("\"rock\": \"learningAndAnswers\"") && text.Contains("\"voicePace\": \"slower\"")
            && again.Settings.SayNames == SayNames.Themselves && again.Settings.Voice == "Hazel" && again.Settings.VoicePace == VoicePace.Slower
            && again.Settings.Rock == RockWhen.LearningAndAnswers && again.Settings.RockDegrees == 20
            && old.Settings.Retention == 0.85 && old.Settings.SayNames == SayNames.OnPress && old.Settings.Rock == RockWhen.Off && old.Settings.RockDegrees == 15);
    }

    private static void Rock()
    {
        Rocking rock = new();
        double turned = 0.0;
        // The view is still: nothing for two seconds.
        for (int i = 0; i < 119; i++) turned += rock.Step(1.0 / 60.0, true, false, 15.0);
        bool waited = !rock.Going && turned == 0.0 && rock.Offset == 0.0;
        // Then it rocks: out to one side, back through the middle, out to the other, never past how far was chosen.
        double most = 0.0, least = 0.0, fastest = 0.0;
        for (int i = 0; i < 60 * 10; i++)
        {
            double step = rock.Step(1.0 / 60.0, true, false, 15.0);
            turned += step;
            most = Math.Max(most, turned);
            least = Math.Min(least, turned);
            fastest = Math.Max(fastest, Math.Abs(step) * 60.0);
        }
        Check($"rock: nothing until the view has been still for {Rocking.StillSeconds:0} seconds; then to each side and back by as far as was chosen and no further, slowly (most {most:0.00}°, least {least:0.00}°, fastest {fastest:0.0}° a second)",
            waited && rock.Going && Math.Abs(most - 15.0) < 0.05 && Math.Abs(least + 15.0) < 0.05 && fastest < 13.0 && Math.Abs(turned - rock.Offset) < 1e-9
            && Math.Abs(Rocking.At(Rocking.Period / 4.0, 20.0) - 20.0) < 1e-9 && Math.Abs(Rocking.At(Rocking.Period, 20.0)) < 1e-9 && Math.Abs(Rocking.At(Rocking.Period * 0.75, 10.0) + 10.0) < 1e-9);

        // A touch stops it where it is, and the wait starts again.
        double atTouch = turned;
        double onTouch = rock.Step(1.0 / 60.0, true, true, 15.0);
        bool stopped = onTouch == 0.0 && !rock.Going && rock.Offset == 0.0;
        double after = 0.0;
        for (int i = 0; i < 100; i++) after += rock.Step(1.0 / 60.0, true, false, 15.0);
        bool waitsAgain = after == 0.0 && !rock.Going;
        for (int i = 0; i < 30; i++) after += rock.Step(1.0 / 60.0, true, false, 15.0);
        Check($"rock: it stops the moment the view is touched, leaving the view as it is (at {atTouch:0.0}°), and starts again only when the view has been still for {Rocking.StillSeconds:0} seconds more",
            stopped && waitsAgain && rock.Going && after != 0.0);

        // Switched off part way, it glides back to where it began; put back at once, it is there in one step.
        Rocking off = new();
        off.StartNow();
        double total = 0.0;
        for (int i = 0; i < 100; i++) total += off.Step(1.0 / 60.0, true, false, 20.0);
        double out_ = total;
        bool startedAtOnce = off.Going && Math.Abs(out_) > 5.0;
        int frames = 0;
        while (off.Offset != 0.0 && frames < 600)
        {
            total += off.Step(1.0 / 60.0, false, false, 20.0);
            frames++;
        }
        Rocking now = new();
        now.StartNow();
        double sum = 0.0;
        for (int i = 0; i < 90; i++) sum += now.Step(1.0 / 60.0, true, false, 10.0);
        double back = now.PutBack();
        Check($"rock: switched on by hand it starts at once; switched off it glides back to where it began ({out_:0.0}° in {frames} frames); put back at once it is there in one step",
            startedAtOnce && Math.Abs(total) < 1e-9 && !off.Going && frames > 5 && frames < 120 && Math.Abs(sum + back) < 1e-9 && now.Offset == 0.0 && !now.Going
            && now.Step(1.0 / 60.0, false, false, 10.0) == 0.0);

        // Wanted again while it glides back: it finishes coming back, waits, and begins from its middle.
        Rocking again = new();
        again.StartNow();
        double way = 0.0;
        for (int i = 0; i < 100; i++) way += again.Step(1.0 / 60.0, true, false, 20.0);
        way += again.Step(1.0 / 60.0, false, false, 20.0);
        bool cameBack = false;
        for (int i = 0; i < 400 && !again.Going; i++)
        {
            way += again.Step(1.0 / 60.0, true, false, 20.0);
            if (again.Offset == 0.0) cameBack = true;
        }
        Check("rock: wanted again while it glides back, it comes back first and begins again from its middle", cameBack && again.Going && Math.Abs(way) < 1e-9);
    }

    private static void Cover()
    {
        CoveredNames cover = new();
        string[] marks = { "a", "b", "c" };
        bool offCoversNothing = !cover.Covers("a") && !cover.Show("a");
        cover.Scan("humerus");
        cover.Set(true);
        bool allCovered = marks.All(cover.Covers) && cover.ShownOf(marks) == 0;
        bool shownOne = cover.Show("b") && !cover.Show("b") && !cover.Covers("b") && cover.Covers("a") && cover.ShownOf(marks) == 1;
        cover.ShowAll(marks);
        bool shownAll = !marks.Any(cover.Covers) && cover.ShownOf(marks) == 3;
        cover.CoverAgain();
        bool coveredAgain = marks.All(cover.Covers);
        cover.Show("a");
        cover.Scan("humerus");
        bool sameScanKeeps = !cover.Covers("a");
        cover.Scan("hip");
        bool nextScanCovered = cover.On && cover.Covers("a");
        cover.Show("a");
        cover.Set(false);
        cover.Set(true);
        Check("cover the names: off, nothing is covered; on, every mark's name is covered until it is clicked; Show all and Cover again; a scan opened next starts covered again, and so does switching it on again",
            offCoversNothing && allCovered && shownOne && shownAll && coveredAgain && sameScanKeeps && nextScanCovered && cover.Covers("a"));
        Check("cover the names: the strip's words count what is shown",
            CoveredNames.Words(2, 8) == "2 of 8 shown · click a mark to show its name" && CoveredNames.Words(8, 8) == "all 8 shown" && CoveredNames.Words(0, 0) == "no marks on this scan"
            && CoveredNames.Words(2, 8, brief: true) == "2 of 8 shown" && CoveredNames.Words(8, 8, brief: true) == "all 8 shown");
    }

    private static void Saying(ContentPack pack)
    {
        Check("say the name: words as shown are tidied for a voice (a bracket as a pause, a slash as a gap, what follows a middle dot left off)",
            SpokenVoice.Plain("Atlas (C1)") == "Atlas, C1" && SpokenVoice.Plain("Humerus \u00b7 12 marked") == "Humerus" && SpokenVoice.Plain("  Head  of humerus. ") == "Head of humerus"
            && SpokenVoice.Plain("Radius/Ulna") == "Radius Ulna" && SpokenVoice.Plain(null) == "");
        Check("say the name: slower and faster than the voice's usual pace",
            SpokenVoice.Rate(VoicePace.Slower) < 1f && SpokenVoice.Rate(VoicePace.Normal) == 1f && SpokenVoice.Rate(VoicePace.Faster) > 1f);
        (string, string)[] voices = { ("fr-1", "fr_FR"), ("hazel", "en_GB"), ("zira", "en_US") };
        Check("say the name: the voice chosen while the computer still has it; otherwise the first that speaks English, else the first; none when there is no voice",
            SpokenVoice.VoiceFor("zira", voices) == "zira" && SpokenVoice.VoiceFor("", voices) == "hazel" && SpokenVoice.VoiceFor("gone", voices) == "hazel"
            && SpokenVoice.VoiceFor("", new[] { ("fr-1", "fr_FR") }) == "fr-1" && SpokenVoice.VoiceFor("hazel", System.Array.Empty<(string, string)>()) == "");
        // The engine speaks only where the project asks for its text to speech.
        string project = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(pack.Directory.TrimEnd('/', '\\'))!)!, "app", "project.godot");
        Check("say the name: the project switches the engine's text to speech on",
            System.IO.File.Exists(project) && System.IO.File.ReadAllText(project).Replace("\r\n", "\n").Contains("[audio]\n\ngeneral/text_to_speech=true\n"));
        Check("say the name: every landmark of the collection gives something to say, in English and in Latin",
            pack.Landmarks.Count > 0 && pack.Landmarks.All(l => SpokenName.Of(l).Text.Length > 0 && SpokenName.Of(l, NameForms.Latin).Text.Length > 0));
    }

    private static void Walk(ContentPack pack)
    {
        Bone humerus = pack.Bones.First(b => b.Id.StartsWith("humerus"));
        List<Landmark> catalogue = pack.LandmarksOf(humerus);
        Landmark early = catalogue[1], late = catalogue[^2];
        Annotation Mark(string id, string name, AnnotationKind kind = AnnotationKind.Point, string note = "", bool study = true) => new() { Id = id, Name = name, Kind = kind, Note = note, Study = study };
        List<Annotation> marks = new()
        {
            Mark("own-b", "My second spot", AnnotationKind.Area),
            Mark("late", late.En.ToUpperInvariant(), AnnotationKind.Line, "my own note"),
            Mark("measure", "A distance", AnnotationKind.Distance),
            Mark("own-a", "My first spot"),
            Mark("unnamed", "  "),
            Mark("early", early.Latin.Length > 0 ? early.Latin : early.En, AnnotationKind.Brush),
            Mark("not-studied", catalogue[0].En, study: false),
        };
        List<LearnStep> steps = LearnWalk.Steps(pack, humerus, marks);
        Check($"learn this bone: a walk's steps are the scan's marks that may be studied and have a name, the catalogue's landmarks first in its order, then the person's own in the order marked ({string.Join(", ", steps.Select(s => s.MarkId))})",
            steps.Select(s => s.MarkId).SequenceEqual(new[] { "early", "late", "own-b", "own-a" }));
        Check("learn this bone: a step gives the catalogue's English name, its Latin, and the mark's own note or else the catalogue's; a person's own mark gives its name as written",
            steps[0].Name == early.En && steps[0].Latin == early.Latin && steps[0].Note == early.Note.Trim() && steps[0].Kind == AnnotationKind.Brush && steps[0].Say == SpokenName.Of(early).Text
            && steps[1].Name == late.En && steps[1].Note == "my own note" && steps[2] is { Name: "My second spot", Latin: "", Note: "", Say: "My second spot" }
            && LearnWalk.Steps(pack, humerus, Array.Empty<Annotation>()).Count == 0);
        Check("learn this bone: its words (the count, how a mark is shown, the button's line, the end)",
            LearnWalk.CountWords(2, 12) == "landmark 3 of 12" && LearnWalk.CountWords(12, 12) == "all 12 seen" && LearnWalk.CountWords(1, 1) == "its 1 seen"
            && LearnWalk.KindWords(AnnotationKind.Area) == "An area: shown ringed on the bone." && LearnWalk.KindWords(AnnotationKind.Point).StartsWith("A point") && LearnWalk.KindWords(AnnotationKind.Line).StartsWith("A line")
            && LearnWalk.ButtonLine("Humerus", 12) == "Humerus \u00b7 12 marked" && LearnWalk.ButtonLine("Humerus", 0) == "Humerus \u00b7 no marked landmark" && LearnWalk.ButtonLine("", 0) == "no scan on show"
            && LearnWalk.EndTitle("Humerus") == "That is the humerus, once round." && LearnWalk.EndTitle("Atlas (C1)") == "That is the atlas (C1), once round." && LearnWalk.EndTitle("T1") == "That is T1, once round."
            && LearnWalk.EndTitle("T3 vertebra") == "That is the T3 vertebra, once round." && LearnWalk.EndTitle("Rib 2") == "That is rib 2, once round."
            && LearnWalk.EndLine(12) == "Its 12 marked landmarks are all on the bone now, named." && LearnWalk.EndLine(1) == "Its 1 marked landmark is on the bone now, named."
            && LearnWalk.TestWords(12).StartsWith("A session on these 12, on this scan, by Climb") && LearnWalk.TestWords(1).StartsWith("A session on this 1,"));
        StudyOptions test = LearnWalk.TestOptions();
        Check("learn this bone: Test me on this bone is a session that names the scan's features, by Climb, each once, marked as it goes and counted",
            test.NameFeatures && !test.NameBones && !test.Sides && !test.FindFeatures && !test.Orients && !test.Traces && !test.Paints && !test.Labels && !test.Mysteries && !test.PartsOfBones && !test.Sections
            && test.Choice(StudyKinds.Feature).Answer == AnswerMode.Climb && test.Length == 0 && !test.AnswersAtEnd && test.CountResults);
    }

    private static void Tour()
    {
        BookmarkList list = new();
        BookmarkFolder round = list.AddFolder("Round the hip bone"), other = list.AddFolder("Other");
        string[] names = { "The hip bone, from the side", "Ilium, ischium, pubis", "The socket: acetabulum" };
        List<string> ids = new();
        for (int i = 0; i < names.Length; i++)
        {
            Bookmark stop = new() { Id = "b" + i, Name = names[i], Scan = "hip", Folder = round.Id, Note = "note " + i };
            list.Bookmarks.Add(stop);
            ids.Add(stop.Id);
        }
        list.Bookmarks.Add(new Bookmark { Id = "elsewhere", Name = "Elsewhere", Scan = "hip", Folder = other.Id });
        list.Bookmarks.Add(new Bookmark { Id = "loose", Name = "Loose", Scan = "hip" });
        TourPlay tour = new(list, round.Id);
        bool starts = tour.Name == "Round the hip bone" && tour.Stops.SequenceEqual(ids) && tour.At == 0 && tour.StopId == "b0" && !tour.CanGoBack && tour.CanGoOn && tour.CountWords == "stop 1 of 3";
        bool goes = tour.GoTo(2) && tour.StopId == "b2" && tour.CanGoBack && !tour.CanGoOn && tour.CountWords == "stop 3 of 3" && !tour.GoTo(3) && !tour.GoTo(-1) && tour.At == 2;
        Check("a tour: a folder's bookmarks in the folder's order are its stops, and no others; it goes to any of them and no further than its ends; its words count the stops",
            starts && goes && TourPlay.StopLine(2, "The socket: acetabulum") == "3. The socket: acetabulum" && TourPlay.StopLine(0, " ") == "1. (no name)"
            && new TourPlay(list, "no such folder").Stops.Count == 0);
    }
}
