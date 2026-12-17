// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>
/// Checks for the one answer matcher (L-02, D-210): a table of typed answers
/// with what each must come to under each spelling setting, names that are
/// near each other among them (trapezium and trapezoid, ilium and ischium,
/// malleus and malleolus), the side, and the box that filters as one types.
/// </summary>
public static class StudyMatcherTests
{
    private static readonly List<NameEntry> Names = new()
    {
        new("trapezium", "Trapezium", "Os trapezium", "Greater multangular"),
        new("trapezoid", "Trapezoid", "Os trapezoideum", "Lesser multangular"),
        new("clavicle", "Clavicle", "Clavicula", "Collar bone", "Collarbone"),
        new("humerus", "Humerus"),
        new("ilium", "Ilium", "Os ilium"),
        new("ischium", "Ischium", "Os ischii"),
        new("malleus", "Malleus"),
        new("malleolus", "Malleolus"),
        new("hip_bone", "Hip bone", "Os coxae", "Innominate bone", "Pelvic bone", "Coxal bone"),
        new("greater_tubercle", "Greater tubercle", "Tuberculum majus"),
        new("lesser_tubercle", "Lesser tubercle", "Tuberculum minus"),
        new("dorsal_tubercle", "Dorsal tubercle of radius", "Lister's tubercle"),
    };

    public static void Run(ContentPack pack)
    {
        Table();
        Sides();
        Filtering();
        FromThePack(pack);
    }

    /// <summary>The pack's own bone names as answers: every bone once, both sides together, the Latin and the everyday names right, and the near names never taken for each other.</summary>
    private static void FromThePack(ContentPack pack)
    {
        List<NameEntry> bones = StudyNames.Bones(pack);
        int paired = pack.Bones.Count(b => b.Kind == BoneKind.Bone && b.Side != Side.Midline);
        Check($"answer matcher, the pack: every bone once, the left and right as one ({bones.Count} names for {pack.Bones.Count} bones and teeth, {paired} of them paired)",
            bones.Count == pack.Bones.Count - paired / 2 && bones.Select(b => b.Id).Distinct().Count() == bones.Count
            && bones.Single(b => b.Id == "clavicle").Forms.Contains("Collar bone", System.StringComparer.OrdinalIgnoreCase));
        Check("answer matcher, the pack: the English, the Latin and an everyday name are each right; trapezium is never the trapezoid",
            AnswerMatcher.Judge("clavicle", "clavicle", bones, Spelling.Exact).Verdict == AnswerVerdict.Right
            && AnswerMatcher.Judge("os coxae", "hip_bone", bones, Spelling.Exact).Verdict == AnswerVerdict.Right
            && AnswerMatcher.Judge("kneecap", "patella", bones, Spelling.Exact).Verdict == AnswerVerdict.Right
            && AnswerMatcher.Judge("trapezium", "trapezoid", bones, Spelling.Loose).Verdict == AnswerVerdict.OtherName
            && AnswerMatcher.Judge("humerous", "humerus", bones, Spelling.Close).Verdict == AnswerVerdict.RightWithSlip);
        Bone tooth = pack.BoneById("tooth_11")!;
        Check("answer matcher, the pack: a tooth's side is part of its name, so the other side's tooth is wrong; a bone's side only when asked",
            AnswerMatcher.Judge("upper right central incisor", "tooth_11", bones, Spelling.Close, StudyNames.SideWanted(tooth, false)).Accepted
            && AnswerMatcher.Judge("upper left central incisor", "tooth_11", bones, Spelling.Close, StudyNames.SideWanted(tooth, false)).Verdict == AnswerVerdict.WrongSide
            && StudyNames.SideWanted(pack.BoneById("humerus_l")!, false) == null && StudyNames.SideWanted(pack.BoneById("humerus_l")!, true) == Side.Left
            && StudyNames.SideWanted(pack.BoneById("sternum")!, true) == null);
        Check("filter box, the pack: \"collar\" finds the clavicle and \"hum\" the humerus, each once",
            AnswerMatcher.Filter("collar", bones).Select(b => b.Id).SequenceEqual(new[] { "clavicle" })
            && AnswerMatcher.Filter("hum", bones).Count(b => b.Id == "humerus") == 1);
    }

    private static void Table()
    {
        // Typed, the right entry, the setting, what it must come to, and the spelling pointed out ("" when none).
        (string Typed, string Right, Spelling Spelling, AnswerVerdict Verdict, string SpeltAs)[] rows =
        {
            ("Clavicle", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("CLAVICLE", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("the clavicle", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("collarbone", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("collar bone", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("Collar-bone", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("clavicula", "clavicle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("os coxæ", "hip_bone", Spelling.Exact, AnswerVerdict.Right, ""),
            ("Os  Coxae", "hip_bone", Spelling.Exact, AnswerVerdict.Right, ""),
            ("innominate", "hip_bone", Spelling.Exact, AnswerVerdict.Right, ""),
            ("Lister's tubercle", "dorsal_tubercle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("listers tubercle", "dorsal_tubercle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("dorsal tubercle of the radius", "dorsal_tubercle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("tuberculum majus", "greater_tubercle", Spelling.Exact, AnswerVerdict.Right, ""),
            ("clavical", "clavicle", Spelling.Close, AnswerVerdict.RightWithSlip, "Clavicle"),
            ("clavical", "clavicle", Spelling.Loose, AnswerVerdict.RightWithSlip, "Clavicle"),
            ("clavical", "clavicle", Spelling.Exact, AnswerVerdict.SpeltWrong, "Clavicle"),
            ("clavicola", "clavicle", Spelling.Close, AnswerVerdict.RightWithSlip, "Clavicula"),
            ("humerous", "humerus", Spelling.Close, AnswerVerdict.RightWithSlip, "Humerus"),
            ("humerous", "humerus", Spelling.Exact, AnswerVerdict.SpeltWrong, "Humerus"),
            ("humreus", "humerus", Spelling.Close, AnswerVerdict.RightWithSlip, "Humerus"),
            ("hoomeros", "humerus", Spelling.Close, AnswerVerdict.SpeltWrong, "Humerus"),
            ("hoomeros", "humerus", Spelling.Loose, AnswerVerdict.RightWithSlip, "Humerus"),
            // As near another name (the hip bone's "hip") as the right one: not taken for either.
            ("hmrs", "humerus", Spelling.Loose, AnswerVerdict.Wrong, ""),
            ("greater tuberclee", "greater_tubercle", Spelling.Close, AnswerVerdict.RightWithSlip, "Greater tubercle"),
            // Never a slip that is as near another real name.
            ("trapezoid", "trapezoid", Spelling.Close, AnswerVerdict.Right, ""),
            ("trapezoim", "trapezoid", Spelling.Close, AnswerVerdict.RightWithSlip, "Trapezoid"),
            ("trapezium", "trapezoid", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("trapezim", "trapezoid", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("trapezoid", "trapezium", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("ilium", "ischium", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("ischum", "ischium", Spelling.Close, AnswerVerdict.RightWithSlip, "Ischium"),
            ("malleus", "malleolus", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("maleolus", "malleolus", Spelling.Close, AnswerVerdict.RightWithSlip, "Malleolus"),
            ("lesser tubercle", "greater_tubercle", Spelling.Loose, AnswerVerdict.OtherName, ""),
            ("femur", "humerus", Spelling.Loose, AnswerVerdict.Wrong, ""),
            ("", "humerus", Spelling.Close, AnswerVerdict.Empty, ""),
            ("  the  ", "humerus", Spelling.Close, AnswerVerdict.Empty, ""),
        };
        List<string> wrong = new();
        foreach ((string typed, string right, Spelling spelling, AnswerVerdict verdict, string speltAs) in rows)
        {
            AnswerResult result = AnswerMatcher.Judge(typed, right, Names, spelling);
            bool pointed = speltAs.Length == 0 ? !result.SpellingPointedOut : result.SpellingPointedOut && result.SpeltAs == speltAs && result.Advice.Contains(speltAs);
            if (result.Verdict != verdict || !pointed) wrong.Add($"\"{typed}\" for {right} under {spelling}: {result.Verdict} \"{result.SpeltAs}\" ({result.Advice})");
        }
        Check($"answer matcher: every row of the table of {rows.Length} typed answers comes out as it must{(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}", wrong.Count == 0);

        AnswerResult trapezium = AnswerMatcher.Judge("trapezium", "trapezoid", Names, Spelling.Loose);
        Check("answer matcher: trapezium for trapezoid is never accepted, whatever the setting, and says what was named",
            new[] { Spelling.Exact, Spelling.Close, Spelling.Loose }.All(s => !AnswerMatcher.Judge("trapezium", "trapezoid", Names, s).Accepted)
            && trapezium.Other?.Id == "trapezium" && trapezium.Advice == "That is the Trapezium.");
        AnswerResult slip = AnswerMatcher.Judge("clavical", "clavicle", Names, Spelling.Close), refused = AnswerMatcher.Judge("clavical", "clavicle", Names, Spelling.Exact);
        Check("answer matcher: a slip accepted counts as hard and says how it is spelt; refused under Exact, it says it was the right structure, spelt wrong",
            slip.Accepted && slip.Hard && slip.Slips == 2 && slip.Advice == "Right; it is spelt “Clavicle”."
            && !refused.Accepted && refused.Advice.StartsWith("The right structure, spelt wrong"));
        Check("answer matcher: how many letters may be off: Exact none; Close one up to six letters, two above; Loose about a quarter",
            AnswerMatcher.SlipsAllowed(7, Spelling.Exact) == 0 && AnswerMatcher.SlipsAllowed(6, Spelling.Close) == 1 && AnswerMatcher.SlipsAllowed(7, Spelling.Close) == 2
            && AnswerMatcher.SlipsAllowed(3, Spelling.Loose) == 1 && AnswerMatcher.SlipsAllowed(6, Spelling.Loose) == 2 && AnswerMatcher.SlipsAllowed(10, Spelling.Loose) == 3 && AnswerMatcher.SlipsAllowed(16, Spelling.Loose) == 4);
        Check("answer matcher: letters swapped with the next count as one slip",
            AnswerMatcher.Distance("humreus", "humerus") == 1 && AnswerMatcher.Distance("trapezium", "trapezoid") == 3 && AnswerMatcher.Distance("", "ulna") == 4);
    }

    private static void Sides()
    {
        (string Typed, Side? Wanted, AnswerVerdict Verdict)[] rows =
        {
            ("left humerus", Side.Left, AnswerVerdict.Right),
            ("humerus left", Side.Left, AnswerVerdict.Right),
            ("L humerus", Side.Left, AnswerVerdict.Right),
            ("humerus (L)", Side.Left, AnswerVerdict.Right),
            ("Lt. humerus", Side.Left, AnswerVerdict.Right),
            ("humerus sinister", Side.Left, AnswerVerdict.Right),
            ("right humerus", Side.Right, AnswerVerdict.Right),
            ("humerus", Side.Left, AnswerVerdict.SideMissing),
            ("right humerus", Side.Left, AnswerVerdict.WrongSide),
            ("left right humerus", Side.Left, AnswerVerdict.WrongSide),
            ("left humerus", null, AnswerVerdict.Right),
            ("left humerous", Side.Left, AnswerVerdict.RightWithSlip),
            ("left femur", Side.Left, AnswerVerdict.Wrong),
        };
        List<string> wrong = new();
        foreach ((string typed, Side? wanted, AnswerVerdict verdict) in rows)
        {
            AnswerResult result = AnswerMatcher.Judge(typed, "humerus", Names, Spelling.Close, wanted);
            if (result.Verdict != verdict) wrong.Add($"\"{typed}\" wanting {wanted?.ToString() ?? "no side"}: {result.Verdict}");
        }
        Check($"answer matcher: the side, in any order and any of its forms; without it, or the wrong one, when the question asks for it{(wrong.Count > 0 ? ": " + string.Join("; ", wrong) : "")}", wrong.Count == 0);
        AnswerResult missing = AnswerMatcher.Judge("humerous", "humerus", Names, Spelling.Close, Side.Right);
        Check("answer matcher: an answer without the side asked for is not accepted, and a spelling slip in it is still pointed out",
            !missing.Accepted && missing.Verdict == AnswerVerdict.SideMissing && missing.SpellingPointedOut && missing.Advice.Contains("Humerus"));
        AnswerResult bon = AnswerMatcher.Judge("Hip bon", "hip_bone", Names, Spelling.Close), bonExact = AnswerMatcher.Judge("Hip bon", "hip_bone", Names, Spelling.Exact);
        AnswerResult joined = AnswerMatcher.Judge("hipbone", "hip_bone", Names, Spelling.Exact), teh = AnswerMatcher.Judge("teh humerus", "humerus", Names, Spelling.Close);
        AnswerResult two = AnswerMatcher.Judge("hup bon", "hip_bone", Names, Spelling.Close), other = AnswerMatcher.Judge("humerus bon", "hip_bone", Names, Spelling.Loose);
        Check($"answer matcher: a slip in a word that adds nothing (\"Hip bon\", \"teh humerus\") is a slip, pointed out, not a wrong answer; \"hipbone\" is right; another bone with such a slip is still the other bone "
            + $"({bon.Verdict} {bon.Slips} \"{bon.SpeltAs}\", {bonExact.Verdict}, {joined.Verdict}, {teh.Verdict} {teh.Slips}, {two.Verdict}, {other.Verdict})",
            bon.Verdict == AnswerVerdict.RightWithSlip && bon.Slips == 1 && bon.SpeltAs == "Hip bone" && bon.Advice.Contains("Hip bone") && bonExact.Verdict == AnswerVerdict.SpeltWrong
            && joined.Verdict == AnswerVerdict.Right && teh.Verdict == AnswerVerdict.RightWithSlip && teh.Slips == 1
            && two.Verdict is AnswerVerdict.SpeltWrong or AnswerVerdict.RightWithSlip && !other.Accepted && other.Verdict == AnswerVerdict.OtherName);
        AnswerMatcher.Tidied tidied = AnswerMatcher.Tidy("  The LEFT Os Coxæ-bone ");
        Check("answer matcher: tidying takes off case, accents, joined letters, hyphens, \"the\" and \"bone\", and keeps the side apart",
            tidied.Words == "os coxae" && tidied.Side == Side.Left && tidied.Compact == "oscoxae");
    }

    private static void Filtering()
    {
        static string Ids(IEnumerable<NameEntry> found) => string.Join(",", found.Select(f => f.Id));
        Check("filter box: typing finds names by the start of the name or of any word, the start of the name first",
            Ids(AnswerMatcher.Filter("tub", Names)) == "greater_tubercle,lesser_tubercle,dorsal_tubercle"
            && Ids(AnswerMatcher.Filter("collar", Names)) == "clavicle"
            && Ids(AnswerMatcher.Filter("gr tub", Names)) == "greater_tubercle"
            && Ids(AnswerMatcher.Filter("os c", Names)) == "hip_bone");
        Check("filter box: a name spelt as typed comes first; side words are passed over; a slip still finds the name as the setting allows; nothing typed finds nothing",
            Ids(AnswerMatcher.Filter("malleus", Names)).StartsWith("malleus")
            && Ids(AnswerMatcher.Filter("left hum", Names)) == "humerus"
            && Ids(AnswerMatcher.Filter("humerous", Names, Spelling.Close)) == "humerus"
            && Ids(AnswerMatcher.Filter("humerous", Names, Spelling.Exact)) == ""
            && AnswerMatcher.Filter("  ", Names).Count == 0);
    }
}
