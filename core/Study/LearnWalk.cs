// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

// The study mode's Stage 7, second part (S4; D-254, D-255): Learn this bone
// (L-30) and tours (L-32). Engine-free: which steps a walk has and what its
// words are. Nothing of a walk or a tour is kept.

/// <summary>One step of Learn this bone: a mark of the scan, with what is shown and said for it.</summary>
public sealed record LearnStep(string MarkId, string Name, string Latin, string Note, AnnotationKind Kind, string Say);

/// <summary>
/// Learn this bone (L-30): a walk round one scan's marked landmarks, a
/// step at a time. Its steps are the scan's marks that may be studied and
/// have a name: those that are landmarks of the catalogue first, in the
/// catalogue's order, then the person's own names, in the order they were
/// marked.
/// </summary>
public static class LearnWalk
{
    /// <summary>A mark a walk can show: a point, a line, an area or a painted area that may be studied and has a name.</summary>
    public static bool Shows(Annotation mark) =>
        mark.Kind is AnnotationKind.Point or AnnotationKind.Line or AnnotationKind.Area or AnnotationKind.Brush && mark.Study && mark.Name.Trim().Length > 0;

    public static List<LearnStep> Steps(ContentPack pack, Bone bone, IEnumerable<Annotation> marks)
    {
        List<Landmark> catalogue = pack.LandmarksOf(bone);
        List<(int Order, int Made, LearnStep Step)> steps = new();
        int made = 0;
        foreach (Annotation mark in marks)
        {
            if (!Shows(mark)) continue;
            string id = StudyNames.LandmarkOf(pack, bone, mark.Name);
            int at = id.Length > 0 ? catalogue.FindIndex(l => l.Id == id) : -1;
            string note = mark.Note.Trim();
            if (at >= 0)
            {
                Landmark landmark = catalogue[at];
                steps.Add((at, made, new LearnStep(mark.Id, landmark.En.Trim().Length > 0 ? landmark.En.Trim() : mark.Name.Trim(), landmark.Latin.Trim(),
                    note.Length > 0 ? note : landmark.Note.Trim(), mark.Kind, SpokenName.Of(landmark).Text)));
            }
            else steps.Add((int.MaxValue, made, new LearnStep(mark.Id, mark.Name.Trim(), "", note, mark.Kind, SpokenVoice.Plain(mark.Name))));
            made++;
        }
        return steps.OrderBy(s => s.Order).ThenBy(s => s.Made).Select(s => s.Step).ToList();
    }

    /// <summary>"landmark 3 of 12"; at the end "all 12 seen".</summary>
    public static string CountWords(int step, int steps) => step >= steps ? (steps == 1 ? "its 1 seen" : $"all {steps} seen") : $"landmark {step + 1} of {steps}";

    /// <summary>How a step's mark is shown, in words under its note.</summary>
    public static string KindWords(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Line => "A line: drawn along the bone.",
        AnnotationKind.Area => "An area: shown ringed on the bone.",
        AnnotationKind.Brush => "A painted area: shown painted on the bone.",
        _ => "A point: marked on the bone.",
    };

    /// <summary>"Humerus · 12 marked" on the Study panel's button; with none, why it is greyed.</summary>
    public static string ButtonLine(string boneName, int steps) =>
        boneName.Length == 0 ? "no scan on show" : steps == 0 ? $"{boneName} · no marked landmark" : $"{boneName} · {steps} marked";

    /// <summary>The bone's name inside a sentence: "the humerus", "the atlas (C1)".</summary>
    public static string InSentence(string boneName)
    {
        string name = boneName.Trim();
        if (name.Length == 0) return "this bone";
        // A name that is all capitals, or begins with a letter and a number (C7, T1), keeps its capitals.
        bool keep = name.Length > 1 && (char.IsUpper(name[1]) || char.IsDigit(name[1]));
        return "the " + (keep ? name : char.ToLowerInvariant(name[0]) + name[1..]);
    }

    /// <summary>The end of a walk: "That is the humerus, once round."</summary>
    public static string EndTitle(string boneName) => $"That is {InSentence(boneName)}, once round.";

    public static string EndLine(int steps) =>
        steps == 1 ? "Its 1 marked landmark is on the bone now, named." : $"Its {steps} marked landmarks are all on the bone now, named.";

    /// <summary>What Test me on this bone starts, in words under the button.</summary>
    public static string TestWords(int steps) =>
        $"A session on {(steps == 1 ? "this 1" : $"these {steps}")}, on this scan, by Climb: each starts easy (2 choices) and climbs to typed as you get it right. Counted in your results like any session.";

    /// <summary>
    /// The session Test me on this bone starts: the scan's features named,
    /// every kind that can climb answered by Climb, each asked once, marked
    /// as it goes and counted like any session.
    /// </summary>
    public static StudyOptions TestOptions()
    {
        StudyOptions options = new() { Length = 0, Order = SessionOrder.Mixed };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = kind.Id == StudyKinds.Feature;
        options.ClimbForAll = true;
        return options;
    }
}

/// <summary>
/// A tour (L-32): a folder of bookmarks played in order, each stop with
/// its note. Engine-free: the stops and the strip's words.
/// </summary>
public sealed class TourPlay
{
    /// <summary>The folder being played.</summary>
    public string FolderId { get; }
    public string Name { get; }
    /// <summary>The bookmarks of the folder as the tour began, in the folder's order.</summary>
    public IReadOnlyList<string> Stops { get; }
    /// <summary>The stop on show, from 0.</summary>
    public int At { get; private set; }

    public TourPlay(BookmarkList bookmarks, string folderId)
    {
        FolderId = folderId;
        Name = bookmarks.FindFolder(folderId)?.Name ?? "";
        Stops = bookmarks.In(folderId).Select(b => b.Id).ToList();
    }

    public bool CanGoOn => At < Stops.Count - 1;
    public bool CanGoBack => At > 0;
    public string StopId => At >= 0 && At < Stops.Count ? Stops[At] : "";

    /// <summary>Go to a stop. Returns false when there is no such stop.</summary>
    public bool GoTo(int stop)
    {
        if (stop < 0 || stop >= Stops.Count) return false;
        At = stop;
        return true;
    }

    /// <summary>"stop 3 of 7".</summary>
    public string CountWords => $"stop {At + 1} of {Stops.Count}";

    /// <summary>A stop as the list of stops names it: "3. The socket: acetabulum".</summary>
    public static string StopLine(int stop, string name) => $"{stop + 1}. {(name.Trim().Length > 0 ? name.Trim() : "(no name)")}";
}
