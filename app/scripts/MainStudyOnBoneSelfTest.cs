// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the study mode's Stage 6, first part (S3): the planner's
/// long column with the Climb box and the kinds answered on the bone; a
/// session on Climb; the mystery bone. The planner's part runs with the
/// planner's own checks; the session's part runs with the sessions, after
/// everything else.
/// </summary>
public partial class Main
{
    /// <summary>The planner as S3 draws it. Run while the planner is open; the choices are put back as they were.</summary>
    private async Task PlanOnBoneSelfTest(System.Action<string, bool> Check)
    {
        bool windowed = DisplayServer.GetName() != "headless";
        StudyOptions before = _planOptions.Copy(), startBefore = _planStart.Copy();
        string fromBefore = _planFrom;
        ChoiceRow Choices(string under, string name) => (ChoiceRow)_planPage!.FindChild(under, true, false).FindChild(name, true, false);
        Control Card(string id) => (Control)_planPage!.FindChild("Kind_" + id, true, false);

        // ---- One long column: S1's six kinds, the spelling box, On the bone, the five kinds; the heading and the Climb box stay over it.
        Node rows = Card(StudyKinds.Bone).GetParent();
        List<string> order = rows.GetChildren().Select(n => n.Name.ToString()).ToList();
        // Beyond names (10e-1, S7-plan) follows as a group of its own: its heading, then its body with its eight kinds.
        List<string> wanted = new() { "Kind_bone", "Kind_side", "Kind_feature", "Kind_find", "Kind_part", "Kind_section", "Spelling", "OnTheBone", "Kind_orient", "Kind_trace", "Kind_paint", "Kind_label", "Kind_mystery", "BeyondNames", "BeyondNamesBody" };
        Control climbCard = (Control)_planPage!.FindChild("Climb", true, false);
        bool column = order.SequenceEqual(wanted) && _planOnTheBone.Text == "ON THE BONE" && _planAskScroll.IsAncestorOf(rows)
            && climbCard != null && !_planAskScroll.IsAncestorOf(climbCard) && _planAskTop.IsAncestorOf(climbCard) && _planAskTop.GetChild(0) is Label { Text: "2 · WHAT TO ASK, AND HOW TO ANSWER" };
        bool overTheKinds = !windowed || (climbCard!.GetGlobalRect().End.Y <= _planAskScroll.GetGlobalRect().Position.Y + 1f && climbCard.GetGlobalRect().Size.X > 100f);
        Check($"plan on the bone: What to ask is one long column: S1's six kinds, the spelling box, the heading On the bone and the five kinds answered on the bone, then the group Beyond names; its heading and the Climb box stay in place over it "
            + $"({string.Join(" ", order)}; column {column}, over {overTheKinds})", column && overTheKinds);

        // ---- The line at the foot, while the five kinds are below what is in view.
        _planAskScroll.ScrollVertical = 0;
        await Frames(3);
        bool lineShown = !windowed || (_planMore.Visible && _planMore.Text == "⌄ On the bone: five more kinds below");
        _planMore.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool wentDown = !windowed || (_planAskScroll.ScrollVertical > 0 && !_planMore.Visible
            && _planOnTheBone.GlobalPosition.Y >= _planAskScroll.GlobalPosition.Y - 1f && _planOnTheBone.GlobalPosition.Y < _planAskScroll.GlobalPosition.Y + _planAskScroll.Size.Y);
        await Snapshot("study-20-plan-on-the-bone");
        Check($"plan on the bone: a line at the column's foot says five more kinds are below; pressed, the column scrolls to them and the line goes (shown {lineShown}, went down {wentDown})", lineShown && wentDown);

        // ---- Each of the five says what it is and can be ticked; their own choices change the options.
        string[] built = { StudyKinds.Orient, StudyKinds.Trace, StudyKinds.Paint, StudyKinds.Label };
        bool waits = StudyKindsNotReady.Count == 0 && built.All(id => _planKinds[id].Tick is { Disabled: false } tick && !tick.TooltipText.StartsWith("Not ready") && !_planKinds[id].About.Text.StartsWith("Not ready"));
        bool mysteryLive = _planKinds[StudyKinds.Mystery].Tick is { Disabled: false } && !_planKinds[StudyKinds.Mystery].About.Text.StartsWith("Not ready");
        bool titles = StudyKinds.All.Where(k => k.OnTheBone).All(k => _planKinds[k.Id].Tick.Text == k.Title);
        Choices("Kind_orient", "Asked").ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_orient", "Near").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_trace", "Near").ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_paint", "Near").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_label", "Pins").ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_label", "Answer").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("Kind_mystery", "Looks").ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool chosen = _planOptions.Choice(StudyKinds.Orient) is { Asked: OrientAsk.Surface, Near: Nearness.Loose } && _planOptions.Choice(StudyKinds.Trace).Near == Nearness.Close
            && _planOptions.Choice(StudyKinds.Paint).Near == Nearness.Loose && _planOptions.Choice(StudyKinds.Label) is { Pins: 6, Answer: AnswerMode.Place } && _planOptions.Choice(StudyKinds.Mystery).Looks == 3
            && Choices("Kind_label", "Pins").On == 1 && Choices("Kind_mystery", "Looks").On == 0 && Choices("Kind_orient", "Asked").On == 1;
        bool labels = Choices("Kind_orient", "Asked").ButtonAt(0).Text == "Anatomical position" && Choices("Kind_label", "Pins").ButtonAt(2).Text == "Up to 8"
            && Choices("Kind_label", "Answer").ButtonAt(0).Text == "A bank" && Choices("Kind_label", "Answer").ButtonAt(2).Text == "Names to place" && Choices("Kind_mystery", "Looks").ButtonAt(1).Text == "4";
        // A saved session that asks one of them is planned, and asked, with it.
        StudyOptions asks = new();
        asks.Choice(StudyKinds.Trace).On = true;
        asks.Choice(StudyKinds.Mystery).On = true;
        PlanFrom(asks, "a test");
        bool leftOut = _planOptions.IsOn(StudyKinds.Trace) && _planOptions.IsOn(StudyKinds.Mystery) && SessionOptionsFor(asks).IsOn(StudyKinds.Trace) && SessionOptionsFor(asks).IsOn(StudyKinds.Mystery);
        Check($"plan on the bone: each of the five has its card with its own choices (asked for, near enough, pins, answer from, looks), which change the options; put it in position, trace it, paint it, label the bone "
            + $"and the mystery bone can all be ticked, and a saved session that asks one is planned with it (titles {titles}, live {waits}, mystery {mysteryLive}, chosen {chosen}, labels {labels}, kept {leftOut})",
            titles && waits && mysteryLive && chosen && labels && leftOut);

        // ---- The mystery bone ticked: counted, and named in This session.
        _planOptions = new StudyOptions { Length = 0 };
        foreach (StudyKind kind in StudyKinds.All) _planOptions.Choice(kind.Id).On = kind.Id == StudyKinds.Mystery;
        PlanChanged();
        await PlanCounted();
        int scans = _planCount?.Kinds.FirstOrDefault(k => k.Kind.Id == StudyKinds.Mystery)?.Count ?? 0;
        bool counted = scans > 0 && _planCount is { } count && count.Questions == scans && _planByKind.Text == $"{scans} mystery bone" && _planKinds[StudyKinds.Mystery].Count.Text == scans.ToString()
            && _planStartButton is { Disabled: false };
        Check($"plan on the bone: the mystery bone ticked alone: one question for each bone with a scan ({scans}), counted in This session as \"{_planByKind.Text}\", and Start is live", counted);

        // ---- Climb, both ways: the switch for the session, and each kind's own "answer from".
        _planOptions = new StudyOptions();
        _planOptions.Choice(StudyKinds.Bone).Answer = AnswerMode.Typed;
        PlanChanged();
        await Frames(2);
        _planAskScroll.ScrollVertical = 0;
        await Frames(2);
        ChoiceRow all = Choices("Climb", "ClimbAll"), boneAnswer = Choices("Kind_bone", "Answer"), featureAnswer = Choices("Kind_feature", "Answer");
        bool rows4 = boneAnswer.Count == 4 && featureAnswer.Count == 4 && boneAnswer.ButtonAt(3).Text == "Climb" && featureAnswer.ButtonAt(3).Text == "Climb" && boneAnswer.ButtonAt(0).Text == "Every bone"
            && featureAnswer.ButtonAt(0).Text == "Every name" && all.Count == 2 && all.ButtonAt(0).Text == "As set for each kind" && all.ButtonAt(1).Text == "Climb for all" && all.On == 0 && boneAnswer.On == 2;
        bool fits = !windowed || Enumerable.Range(0, 4).All(i => boneAnswer.ButtonAt(i).Size.X >= boneAnswer.ButtonAt(i).GetMinimumSize().X - 0.5f && featureAnswer.ButtonAt(i).Size.X >= featureAnswer.ButtonAt(i).GetMinimumSize().X - 0.5f
            && boneAnswer.ButtonAt(i).GetGlobalRect().End.X <= _planAskScroll.GetGlobalRect().End.X + 1f);
        if (windowed) PressAt(Middle(all.ButtonAt(1)));
        else all.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool forAll = _planOptions.ClimbForAll && all.On == 1 && boneAnswer.On == 3 && featureAnswer.On == 3 && _planOptions.Choice(StudyKinds.Bone).Answer == AnswerMode.Climb;
        await Snapshot("study-21-plan-climb");
        featureAnswer.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool oneApart = !_planOptions.ClimbForAll && all.On == 0 && boneAnswer.On == 3 && featureAnswer.On == 1;
        all.ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        all.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool putBack = !_planOptions.ClimbForAll && _planOptions.Choice(StudyKinds.Bone).Answer == AnswerMode.Typed && _planOptions.Choice(StudyKinds.Feature).Answer == AnswerMode.Choices && boneAnswer.On == 2 && featureAnswer.On == 1;
        bool says = ((Label)climbCard!.FindChild("About", true, false)).Text.StartsWith("Climb: the app picks the format for each thing, a rung at a time (2 choices, 4 choices, every name, typed).")
            && _planKinds[StudyKinds.Bone].About.Text.EndsWith("Climb: the app chooses, rung by rung.");
        Check($"plan on the bone: Climb both ways: \"answer from\" has Climb as a fourth choice on Which bone is this? and What is the marked feature?, all four fitting the column; Climb for all sets both in one press; "
            + $"one set by itself, the box says As set for each kind; As set for each kind puts each back as it was (rows {rows4}, fits {fits}, for all {forAll}, one apart {oneApart}, put back {putBack}, says {says})",
            rows4 && fits && forAll && oneApart && putBack && says);

        List<string> untipped = EveryNodeUnder(_planAskTop).Concat(EveryNodeUnder(_planAskScroll)).Append(_planMore).Where(n => n is BaseButton).Cast<Control>().Where(c => c.TooltipText.Length == 0)
            .Select(c => c.GetPath().ToString()).ToList();
        Check($"plan on the bone: every control of What to ask has a tooltip ({untipped.Count} without{(untipped.Count > 0 ? ": " + untipped[0] : "")})", untipped.Count == 0);

        _planOptions = before;
        _planStart = startBefore;
        _planFrom = fromBefore;
        PlanChanged();
        await PlanCounted();
    }

    /// <summary>A session on Climb, and the mystery bone. Run with the sessions, in their folder of results and on their day.</summary>
    private async Task SessionOnBoneSelfTest(System.Action<string, bool> Check)
    {
        ContentPack pack = _pack!;
        if (StudySessionOn) EndStudySession();
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);

        // ---- Climb: a bone never met on the ladder starts from two choices; right, the next session asks it from four.
        _studyProgress = new StudyProgress();
        SaveStudyResults();
        StudyOptions climb = new() { Length = 1, AskMissedAgain = false };
        foreach (StudyKind kind in StudyKinds.All) climb.Choice(kind.Id).On = kind.Id == StudyKinds.Bone;
        climb.ClimbForAll = true;
        StartStudySession(climb, "Climbing");
        await SessionReady();
        StudySession? session = _session;
        Question? first = session?.Current;
        List<Label> chips = _sessionRungs.GetChildren().OfType<Label>().Where(c => !c.IsQueuedForDeletion()).ToList();
        bool strip = first is { Climbs: true, Rung: 0, Mode: AnswerMode.Choices } && _sessionRungs.Visible && chips.Select(c => c.Text).SequenceEqual(new[] { "2 choices", "4 choices", "Every name", "Typed" })
            && _sessionChoices.Count == 2 && _sessionClimbNote.Visible && _sessionClimbNote.Text == "Climbing: new on the ladder, so this bone starts from two." && _sessionKeys.Text == "1–2 answer · Esc end"
            && chips.All(c => c.TooltipText.Length > 0);
        await Frames(10);
        await Snapshot("study-22-climb-two");
        string firstKey = first?.Key ?? "";
        if (session != null && first != null) SessionTestAnswer(true);
        await Frames(3);
        bool wentUp = session is { Answered: true, Right: 1 } && _studyProgress.Items.TryGetValue(firstKey, out StudyRecord? kept) && kept is { Climbed: true, Rung: 1, RungFrom: 0 } && !_sessionClimbNote.Visible;
        if (session != null) NextQuestion();
        await Frames(3);
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);

        // The same bone again: on the second rung, from four choices; then from every name; then typed; a miss there brings it down.
        List<string> ways = new();
        string note = "";
        for (int round = 0; round < 4; round++)
        {
            // Only that bone: everything else is left out by its scan's bone.
            StudyOptions again = climb.Copy();
            Bone asked = pack.BoneById(first?.BoneId ?? "")!;
            again.Regions = new List<string> { StudyKeys.BoneOf(asked) };
            StartStudySession(again, "Climbing");
            await SessionReady();
            Question? question = _session?.Current;
            List<Label> now = _sessionRungs.GetChildren().OfType<Label>().Where(c => !c.IsQueuedForDeletion()).ToList();
            ways.Add($"{question?.Rung}:{question?.Mode}:{_sessionChoices.Count}:{(_sessionTree != null ? "list" : _sessionBox != null ? "box" : "buttons")}:{string.Join(",", now.Where(c => c.Text.EndsWith("✓")).Select(c => c.Name.ToString()))}");
            if (round == 0)
            {
                note = _sessionClimbNote.Text;
                await Frames(10);
                await Snapshot("study-23-climb-four");
            }
            if (_session != null && question != null) SessionTestAnswer(round != 2);
            await Frames(3);
            if (_session != null) NextQuestion();
            await Frames(3);
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
        }
        bool climbed = ways.SequenceEqual(new[] { "1:Choices:4:buttons:Rung0", "2:EveryName:0:list:Rung0,Rung1", "3:Typed:0:box:Rung0,Rung1,Rung2", "2:EveryName:0:list:Rung0,Rung1" })
            && note == "Climbing: you had this bone right from two last time.";
        Check($"session on Climb: a bone new on the ladder is asked from two choices, with the strip of rungs and its line under the question; right, it is asked from four choices the next time, then from every name, then typed; "
            + $"a miss there brings it down a rung; the rungs passed are ticked (strip {strip}, went up {wentUp}, climbed {climbed}: {string.Join(" | ", ways)}; \"{note}\")", strip && wentUp && climbed);

        // ---- The mystery bone: a part very close, then less close, look by look.
        _studyProgress = new StudyProgress();
        StudyOptions mystery = new() { Length = 2, AskMissedAgain = false };
        foreach (StudyKind kind in StudyKinds.All) mystery.Choice(kind.Id).On = kind.Id == StudyKinds.Mystery;
        mystery.Choice(StudyKinds.Bone).Answer = AnswerMode.Choices;
        StartStudySession(mystery, "Mystery");
        await SessionReady();
        session = _session;
        Question? piece = session?.Current;
        float Across(double share) => (float)share * 2f * _rig.SubjectRadius;
        float DistanceFor(float across) => across / (2f * Mathf.Tan(Mathf.DegToRad(_rig.Camera.Fov * 0.5f)));
        Button? back = _sessionAnswers.FindChild("DrawBack", true, false) as Button;
        float firstDistance = _rig.DistanceGoal;
        bool starts = piece is { Kind: QuestionKind.MysteryBone, Looks.Count: 4, Part: not null } && session is { Look: 1 } && _sessionLook.Visible && _sessionLook.Text == "Look 1 of 4"
            && _sessionPrompt.Text.EndsWith("part of?") && _sessionChoices.Count == 4 && back is { Disabled: false, Text: "Draw back: the next look" } && back.TooltipText.Length > 0
            && Mathf.Abs(firstDistance - DistanceFor(Across(1.0 / 8))) < firstDistance * 0.001f && _sessionPart != null && _sessionKeys.Text == "1–4 answer · Space draws back · Esc end"
            && _sessionWords.Text.StartsWith("A part of the bone, very close");
        await Frames(20);
        await Snapshot("study-24-mystery-look-1");
        back?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool second = session is { Look: 2 } && _sessionLook.Text == "Look 2 of 4" && Mathf.Abs(_rig.DistanceGoal - DistanceFor(Across(0.25))) < _rig.DistanceGoal * 0.001f && _rig.DistanceGoal > firstDistance * 1.9f;
        // Held at its look: it cannot be drawn back by hand.
        _rig.ZoomBy(6f);
        await Frames(3);
        bool held = _sessionPart is { } hold && _rig.DistanceGoal <= hold.Farthest * 1.001f;
        bool key = StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Space });
        await Frames(40);
        bool third = key && session is { Look: 3 } && _sessionLook.Text == "Look 3 of 4";
        await Snapshot("study-25-mystery-look-3");
        StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Space });
        await Frames(3);
        back = _sessionAnswers.FindChild("DrawBack", true, false) as Button;
        bool whole = session is { Look: 4 } && _sessionLook.Text == "Look 4 of 4" && back is { Disabled: true } && _sessionWords.Text.StartsWith("The whole bone is in view")
            && _rig.DistanceGoal >= DistanceFor(_rig.SubjectRadius * 2f) * 0.99f;
        StudyKey(new InputEventKey { Pressed = true, Keycode = Key.Space });
        await Frames(2);
        bool noFurther = session is { Look: 4 };
        string pieceKey = piece?.Key ?? "";
        if (session != null && piece != null) SessionTestAnswer(true);
        await Frames(3);
        bool atLast = session is { Answered: true, Right: 1 } && session.LastAnswer is { Look: 4, Rating: Rating.Hard } && _sessionVerdict.Text == "Right." && _sessionLook.Text == "Look 4 of 4" && _sessionPart == null
            && _studyProgress.Items.ContainsKey(pieceKey) && pieceKey.StartsWith("mystery:");
        if (session != null) NextQuestion();
        await SessionReady();
        // The next one, named at once at the first look: easy.
        bool fresh = session is { Look: 1, Index: 1 } && _sessionLook.Text == "Look 1 of 4";
        if (session is { Current: not null }) SessionTestAnswer(true);
        await Frames(3);
        bool atFirst = session?.LastAnswer is { Look: 1, Rating: Rating.Easy };
        if (session != null) NextQuestion();
        await Frames(3);
        bool ended = _session == null && _sessionEndOn;
        if (_sessionEndOn) SessionEndBack();
        await Frames(2);
        Check($"session, a mystery bone: a part very close with Look 1 of 4; Draw back (or Space) shows more, look by look, held at each, until the whole bone is in view and the button rests; right at the last look is right and comes back "
            + $"soon (hard); the next starts from its closest look again, and named there it is easy (starts {starts}, second {second}, held {held}, third {third}, whole {whole}, no further {noFurther}, at last {atLast}, fresh {fresh}, "
            + $"at first {atFirst}, ended {ended})", starts && second && held && third && whole && noFurther && atLast && fresh && atFirst && ended);

        // ---- Put it in position, trace it, paint it and label the bone (Stage 6's second part).
        await SessionAnswersOnBoneSelfTest(Check);
        // ---- Stage 7, its first part: the speaker beside an answer (L-71).
        await SaySelfTest(Check);
        // ---- Stage 7, its second part: Learn this bone and tours (L-30, L-32).
        await LearnAndTourSelfTest(Check);
    }
}
