// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Bones.Core.Study;

// The study mode's Stage 10, piece 10c-3 (S7-facts, D-275): Test me on this
// landmark, under Facts, and the landmark a session's answer was about, for
// the facts shown after it. Engine-free.

/// <summary>
/// Test me on this landmark (S7-facts): a session on one landmark of the
/// scan on show, started from the Facts part. It names the landmark (by
/// Climb: 2 choices first, climbing to typed as it is got right), then finds
/// it on the bone; once the questions beyond names are on screen (10e) it
/// also asks what attaches, passes and meets there, whose attachment it is
/// and what is at risk if it breaks, from the collection's facts and one's
/// own. It is an ordinary session: marked as it goes, counted in results.
/// </summary>
public static class LandmarkTest
{
    /// <summary>The button's words under Facts (S7-facts).</summary>
    public const string ButtonText = "Test me on this landmark";
    /// <summary>The session's name, as its end and the Study panel show it.</summary>
    public const string SessionName = "Test me on this landmark";

    /// <summary>
    /// The kinds it asks, in this order: the landmark named, found on the
    /// bone, then the questions beyond names that are asked of a landmark
    /// (not what kind of bone: that is a question of the bone).
    /// </summary>
    public static readonly IReadOnlyList<string> Kinds = new[]
    {
        StudyKinds.Feature, StudyKinds.Find,
        StudyKinds.Attaches, StudyKinds.Whose, StudyKinds.Passes, StudyKinds.Meets, StudyKinds.Breaks,
    };

    /// <summary>
    /// Its choices: the kinds above and no others, every kind that can climb
    /// answered by Climb, every question there is asked once (a miss asked
    /// again later, as in any session), marked as it goes and counted; facts
    /// from the collection's and one's own.
    /// </summary>
    public static StudyOptions Options()
    {
        StudyOptions options = new() { Length = 0, Order = SessionOrder.Mixed, FactsFrom = FactsFrom.Both };
        foreach (StudyKind kind in StudyKinds.All) options.Choice(kind.Id).On = Kinds.Contains(kind.Id);
        options.ClimbForAll = true;
        return options;
    }

    /// <summary>The marks of a scan that stand for the landmark (named as it, by any of its names), in the scan's order.</summary>
    public static List<Annotation> Marks(ContentPack pack, Bone bone, IEnumerable<Annotation> marks, string landmarkId) =>
        landmarkId.Length == 0 ? new List<Annotation>()
        : marks.Where(m => LandmarkChecklist.LandmarkOfMark(pack, bone, m) == landmarkId).ToList();

    /// <summary>Whether a session on it has something to ask: one of its marks may be asked about in study sessions (named, a mark on the bone, "Ask about this in study sessions" ticked).</summary>
    public static bool CanTest(IEnumerable<Annotation> marks) => marks.Any(StudyBuilder.CanAsk);

    /// <summary>
    /// The questions about the landmark among a session's: those on one of
    /// its marks, or asked from its facts; the name first, then finding it,
    /// then the rest in the planner's order of kinds (questions of one kind
    /// keep their order).
    /// </summary>
    public static List<Question> Keep(IEnumerable<Question> questions, string landmarkId, IEnumerable<string> markIds)
    {
        HashSet<string> ids = new(markIds, StringComparer.Ordinal);
        List<QuestionKind> order = StudyKinds.All.Select(k => k.Kind).ToList();
        int Place(Question q) => order.IndexOf(q.Kind) is var at && at >= 0 ? at : int.MaxValue;
        return questions
            .Where(q => (landmarkId.Length > 0 && q.Landmark == landmarkId) || q.FeatureIds.Any(ids.Contains))
            .Select((q, i) => (Question: q, Made: i))
            .OrderBy(x => Place(x.Question)).ThenBy(x => x.Made)
            .Select(x => x.Question).ToList();
    }

    /// <summary>The button's tooltip: what it starts, or why it cannot.</summary>
    public static string Tip(string landmarkName, bool canTest) =>
        canTest
            ? $"A session on the {landmarkName.Trim().ToLowerInvariant()}, on this scan: its name, by Climb (2 choices first, climbing to typed as you get it right), then finding it on the bone. Marked as it goes and counted in your results like any session"
            : "This mark is not asked about in study sessions: tick \"Ask about this in study sessions\" on its right-click (in author mode), or mark the landmark again from the landmark checklist";

    /// <summary>
    /// The mark a session's question was about, for the landmark's facts shown
    /// after it is answered: a feature named, found, traced or painted; ""
    /// for a question of a bone, one asked from the facts (their lines are
    /// its note), and an exam paper's second part.
    /// </summary>
    public static string AnsweredMark(Question question) =>
        question.Kind is QuestionKind.NameFeature or QuestionKind.FindFeature or QuestionKind.TraceFeature or QuestionKind.PaintFeature
        && !question.FromFacts && question.StationPart == 0 && question.FeatureIds.Count > 0
            ? question.FeatureIds[0] : "";
}
