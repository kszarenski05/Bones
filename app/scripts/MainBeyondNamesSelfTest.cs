// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Data;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of Stage 10's fifth piece, its first part (10e-1; page S7 as
/// answered, D-275): the planner's Beyond names group (S7-plan) and the
/// questions asked from the facts in a session (S7-ask): several right
/// answers, typed one by one, ticked or chosen, then Check; what was missed
/// and what does not belong said; the facts' lines and where they came
/// from after the answer; a question with no scan. Run within the Facts
/// part's checks, with the collection's facts in memory only (never the
/// pack's file), the session's results kept apart and dropped, the left
/// edge and the planner put back.
/// </summary>
public partial class Main
{
    private async Task BeyondNamesSelfTest(System.Action<string, bool> Check, Landmark landmark, Annotation mark)
    {
        if (_pack == null || _modelPanel.Model is not { } model || _subject == null) return;
        string stem = ContentPack.StemOf(model.Bone);
        string scanId = model.Specimen.Id;
        IReadOnlyList<Fact> packBefore = _pack.Facts;
        string nameBefore = mark.Name;
        bool studyBefore = mark.Study;
        mark.Name = landmark.En;
        mark.Study = true;
        List<Landmark> others = LandmarkChecklist.Listed(_pack, model.Bone).Where(l => l.Id != landmark.Id).Take(2).ToList();
        FactsFile made = new();
        made.Add(new Fact { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Sternocleidomastoid", Role = FactRoles.Origin, Where = "sternal head", Source = "Test source", Drawn = FactDrawing.OnLandmark });
        made.Add(new Fact { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Sternohyoid", Role = FactRoles.Origin, Source = "Test source", Drawn = FactDrawing.OnLandmark });
        if (others.Count > 0)
        {
            made.Add(new Fact { Bone = stem, Landmark = others[0].Id, Kind = FactKinds.Attaches, What = "Pectoralis major", Role = FactRoles.Origin, Source = "Test source", Drawn = FactDrawing.OnLandmark });
            made.Add(new Fact { Bone = stem, Landmark = others[^1].Id, Kind = FactKinds.Attaches, What = "Rectus abdominis", Role = FactRoles.Insertion, Source = "Test source", Drawn = FactDrawing.OnLandmark });
        }
        made.Add(new Fact { Bone = stem, Kind = FactKinds.KindOfBone, What = "Flat bone", Source = "Test source" });
        // A bone with no scan at all, in the collection or the model folders, for a question with no scan.
        HashSet<string> scanned = StudyScanSources().Select(s => ContentPack.StemOf(s.Bone)).ToHashSet();
        foreach (Specimen specimen in _pack.Specimens)
            if (_pack.BoneById(specimen.Bone) is { } withScan) scanned.Add(ContentPack.StemOf(withScan));
        string lonely = new[] { "pisiform", "patella", "hyoid", "calcaneus", "lunate" }.Concat(_pack.Bones.Select(ContentPack.StemOf))
            .FirstOrDefault(s => !scanned.Contains(s) && _pack.Bones.Any(b => ContentPack.StemOf(b) == s)) ?? "femur";
        Bone lonelyBone = _pack.Bones.First(b => ContentPack.StemOf(b) == lonely);
        string lonelyPrompt = StudyFacts.Prompt(QuestionKind.KindOfBone, 1, "", StudyNames.Shown(_pack, lonelyBone, NameForms.English));
        made.Add(new Fact { Bone = lonely, Kind = FactKinds.KindOfBone, What = "Short bone", Source = "Test source" });
        _pack.Facts = made.Facts.ToList();

        System.Func<List<StudyScan>, List<StudyScan>>? scansBefore = _sessionScansOverride;
        StudyProgress progressBefore = _studyProgress;
        StudyOptions? lastBefore = _studyFile.Last?.Copy();
        StudyOptions planBefore = _planOptions.Copy(), planStartBefore = _planStart.Copy();
        string planFromBefore = _planFrom;
        bool planBegunBefore = _planBegun;
        int leftPageBefore = _leftPage;
        bool leftFoldedBefore = _leftDock.Collapsed;
        List<SavedSession>? readyMadeBefore = null;
        InputEventKey Pressed(Key code, bool ctrl = false) => new() { Pressed = true, Keycode = code, CtrlPressed = ctrl };
        List<string> AskedLines() => _sessionAskedLines.GetChildren().OfType<HBoxContainer>().Select(l => l.GetNode<Label>("Kind").Text + l.GetNode<Label>("How").Text).ToList();
        List<string> YourAnswer() => (_sessionAnswers.GetNodeOrNull("YourAnswer/Lines") as Container)?.GetChildren().OfType<Label>().Select(l => l.Text).ToList() ?? new List<string>();
        StudyOptions Only(string kind, AnswerMode answer)
        {
            StudyOptions options = new() { Length = 0, AskMissedAgain = false, FactsFrom = FactsFrom.Collection };
            foreach (StudyKind each in StudyKinds.All) options.Choice(each.Id).On = each.Id == kind;
            options.Choice(kind).Answer = answer;
            return options;
        }
        async Task Leave()
        {
            if (StudySessionOn) EndStudySession();
            await Frames(3);
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
        }
        try
        {
            // ---- The planner's group, Beyond names (S7-plan).
            _planBegun = true;
            PlanFrom(new StudyOptions(), "the choices as Bones starts");
            _planBeyondOpen = false;
            OpenPlan();
            await Frames(3);
            Control? head = _planBeyondFold.GetParent() as Control;
            Control? rows = head?.GetParent() as Control;
            bool afterOnTheBone = head != null && rows != null && _planOnTheBone.GetParent() == rows && head.GetIndex() > _planOnTheBone.GetIndex()
                && StudyKinds.All.Where(k => k.OnTheBone).All(k => _planKinds[k.Id].Tick.FindParent("Kind_" + k.Id) is Control card && card.GetIndex() < head.GetIndex());
            bool folded = !_planBeyondBody.Visible && _planBeyondFold.Text == "›  BEYOND NAMES" && _planBeyondCount.Text == "8 kinds · none ticked"
                && head?.FindChild("New", false, false) is Label { Text: "NEW" } && _planBeyondFold.TooltipText.Length > 0;
            Check($"beyond names: the planner's What to ask gains a third group after On the bone, folded as Bones starts, NEW and its count beside it (\"{_planBeyondFold.Text}\" · \"{_planBeyondCount.Text}\")",
                afterOnTheBone && folded);
            _planBeyondFold.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            ChoiceRow? from = _planBeyondBody.FindChild("FactsFrom", true, false) as ChoiceRow;
            List<string> fromWords = from == null ? new List<string>() : Enumerable.Range(0, from.Count).Select(i => from.ButtonAt(i).Text).ToList();
            List<string> cards = _planBeyondBody.GetChildren().OfType<PanelContainer>().Select(c => c.Name.ToString()).ToList();
            (CheckBox Tick, Label Count, Label About) centre = _planKinds[StudyKinds.Centre], shows = _planKinds[StudyKinds.Shows], attaches = _planKinds[StudyKinds.Attaches];
            ChoiceRow? kindAnswer = _planKinds[StudyKinds.KindOfBone].Tick.FindParent("Kind_" + StudyKinds.KindOfBone)?.FindChild("Answer", true, false) as ChoiceRow;
            Check($"beyond names: unfolded, Facts from ({string.Join(" · ", fromWords)}, Both lit) and its eight kinds ({string.Join(", ", cards)}), each with its tick, count and how it is answered; what kind of bone answered from 5 choices",
                _planBeyondBody.Visible && _planBeyondFold.Text == "⌄  BEYOND NAMES" && fromWords.SequenceEqual(new[] { "The collection's", "My own", "Both" }) && from!.On == 2
                && cards.SequenceEqual(StudyKinds.All.Where(k => k.BeyondNames).Select(k => "Kind_" + k.Id))
                && !attaches.Tick.Disabled && attaches.Tick.Text == "What attaches here?" && kindAnswer != null && kindAnswer.ButtonAt(1).Text == "5 choices"
                && _planBeyondBody.FindChild("Note", false, false) is Label { Text.Length: > 0 } note && note.Text.StartsWith("Several right answers: all must be named"));
            Check($"beyond names: Which centre is this? and What does this scan show? greyed, saying why (\"{centre.About.Text}\" / \"{shows.About.Text}\")",
                centre.Tick.Disabled && shows.Tick.Disabled && centre.About.Text == "A juvenile scan: none in the collection yet." && shows.About.Text == "A recorded condition: none recorded yet."
                && centre.Tick.TooltipText.StartsWith("Not asked yet"));
            attaches.Tick.ButtonPressed = true;
            from!.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            for (int i = 0; i < 600 && (_planCounting != null || _planCountDue); i++) await Frames(1);
            await Frames(2);
            // For the picture: the column scrolled to the group.
            if (head != null) _planAskScroll.ScrollVertical = Mathf.Max(0, Mathf.RoundToInt(head.GlobalPosition.Y - _planAskScroll.GlobalPosition.Y + _planAskScroll.ScrollVertical) - 4);
            await Frames(3);
            await Snapshot("beyond-1-planner");
            Check($"beyond names: a kind ticked is planned and counted, and Facts from is chosen (\"{_planBeyondCount.Text}\"; What attaches here? \"{attaches.Count.Text}\", \"{attaches.About.Text}\")",
                _planOptions.IsOn(StudyKinds.Attaches) && _planOptions.FactsFrom == FactsFrom.Collection && _planBeyondCount.Text == "8 kinds · 1 ticked" && attaches.Count.Text.Length > 0);
            _planOptions = planBefore.Copy();
            _planBeyondOpen = false;
            ClosePlan();
            await Frames(2);

            // ---- A session: What attaches here?, two right answers, typed one by one, then Check (S7-ask).
            List<Annotation> live = _modelPanel.AllAnnotations().ToList();
            _sessionScansOverride = scans => scans.Select(s => s.Specimen.Id != scanId ? s : new StudyScan
            {
                Specimen = s.Specimen, Bone = s.Bone, SideBasis = s.SideBasis, Features = live, Own = s.Own, Rating = s.Rating, Codes = s.Codes, SetUp = s.SetUp, Labels = s.Labels,
            }).ToList();
            _studyProgress = new StudyProgress();
            StartStudySession(Only(StudyKinds.Attaches, AnswerMode.Typed), "Beyond names test", onlyScan: scanId);
            await SessionReady();
            Question? typedQuestion = _session?.Current;
            bool lit = _annotationLayer.ShowAnyway?.Contains(mark.Id) ?? false;
            Check($"beyond names, typed: the session asks What attaches here? on the scan, the landmark lit, saying how many (\"{_sessionPrompt.Text}\"; \"{_sessionWords.Text}\"; keys \"{_sessionKeys.Text}\")",
                typedQuestion is { Kind: QuestionKind.AttachesHere, Mode: AnswerMode.Typed } && typedQuestion.SpecimenId == scanId && _sessionPrompt.Text == "What attaches here? Name both."
                && _sessionWords.Text == "The place lit on the bone. Type each name, then Enter; Check (Ctrl+Enter) when all are in." && lit
                && _sessionBox != null && _sessionCheck is { Disabled: true, Text: "Check" } && _sessionKeys.Text == "Enter adds · Ctrl+Enter checks · Esc end");
            List<string> askedFirst = AskedLines();
            Check($"beyond names, typed: ASKED IN THIS SESSION at the foot of the Study panel, the kind asked so far with how it is answered ({string.Join(" | ", askedFirst)})",
                _sessionAsked.IsVisibleInTree() && _sessionAsked.GetNode<Label>("Heading").Text == "ASKED IN THIS SESSION" && askedFirst.SequenceEqual(new[] { "What attaches here? · typed" })
                && _sessionAsked.GetIndex() > _sessionHelp.GetIndex());
            SessionListSubmitted("sternocleidomastoid");
            await Frames(2);
            List<string> soFar = _sessionListBox?.GetChildren().OfType<Control>().Select(c => c is Label l ? l.Text : (c.FindChild("Words", false, false) as Label)?.Text ?? "").ToList() ?? new List<string>();
            bool oneIn = _sessionList.Count == 1 && soFar.SequenceEqual(new[] { "Your answer so far · 1 of 2", "sternocleidomastoid" }) && _sessionBox!.Text == "" && _sessionCheck is { Disabled: false, Text: "Check: 1 named of 2" }
                && _session is { Answered: false };
            await Snapshot("beyond-2-typed-one-in");
            _sessionBox!.Text = "Sternohyoid";
            SessionCheckList();
            await Frames(3);
            List<string> given = YourAnswer();
            Check($"beyond names, typed: Enter adds a name to the list (with ×), Check judges them all with what is still in the box: \"{_sessionVerdict.Text}\" ({string.Join(" | ", given)})",
                oneIn && _session is { Answered: true, LastAnswer.Right: true } && _sessionVerdict.Text == "Right: both." && !_sessionAdvice.Visible
                && given.SequenceEqual(new[] { "You typed:", "✓  sternocleidomastoid", "✓  Sternohyoid" }) && _sessionBox is { Visible: false });
            Check($"beyond names, typed: after the answer, the facts' lines and where they came from (\"{_sessionNote.Text}\"; \"{_sessionFrom.Text}\"), the landmark named on the bone, its results kept by landmark and kind",
                _sessionNote is { Visible: true } && _sessionNote.Text == "Sternocleidomastoid · origin · sternal head\nSternohyoid · origin"
                && _sessionFrom is { Visible: true } && _sessionFrom.Text == "From the collection's facts, written by the team: Test source · not yet checked by an anatomist."
                && !_sessionFacts.Visible && _studyProgress.Items.Keys.Any(k => k == $"fact:{stem}:{landmark.Id}:attaches"));
            await Snapshot("beyond-3-typed-right");
            await Leave();

            // ---- From choices: tick every right one, then Check; one missed is wrong, saying which.
            StartStudySession(Only(StudyKinds.Attaches, AnswerMode.Choices), "Beyond names test", onlyScan: scanId);
            await SessionReady();
            Question? ticking = _session?.Current;
            bool ticks = ticking != null && _sessionChoices.Count == ticking.Choices.Count && _sessionChoices.All(c => c is CheckBox) && ticking.Rights.Count == 2
                && _sessionCheck is { Disabled: true } && _sessionWords.Text == "The place lit on the bone. Tick every right one, then Check.";
            if (ticking != null && ticking.Rights.Count == 2)
            {
                StudyKey(Pressed(Key.Key1 + ticking.Rights[0]));
                await Frames(1);
                bool oneTicked = _sessionTicks.SequenceEqual(new[] { ticking.Rights[0] }) && _sessionCheck is { Disabled: false, Text: "Check: 1 ticked of 2" };
                StudyKey(Pressed(Key.Enter));
                await Frames(3);
                string missedName = ticking.Choices[ticking.Rights[1]];
                List<string> marks = _sessionChoices.Select(c => c.Text).ToList();
                await Snapshot("beyond-4-choices-missed");
                Check($"beyond names, from choices: a number ticks a choice, Enter checks (Check then gone); one of two missed is wrong, saying which (\"{_sessionVerdict.Text}\" \"{_sessionAdvice.Text}\"; {string.Join(" | ", marks)})",
                    ticks && oneTicked && _session is { Answered: true, LastAnswer.Right: false } && _sessionVerdict.Text == "Not quite: 1 of 2."
                    && _sessionAdvice.Text == $"Missed: {char.ToLowerInvariant(missedName[0])}{missedName[1..]}. Counted wrong."
                    && marks[ticking.Rights[0]].EndsWith("✓   · ticked") && marks[ticking.Rights[1]].EndsWith("✓") && marks.Count(m => m.Contains("· ticked")) == 1
                    && _sessionCheck is { Visible: false });
            }
            else Check("beyond names, from choices: the question has its two right answers among others", false);
            await Leave();

            // ---- From every name: each chosen added, × takes one out, Ctrl+Enter checks; a name that does not belong is wrong, saying which.
            StartStudySession(Only(StudyKinds.Attaches, AnswerMode.EveryName), "Beyond names test", onlyScan: scanId);
            await SessionReady();
            bool tree = _sessionTree != null && _sessionNames.Any(n => n.Id == "pectoralis_major") && _sessionNames.All(n => _session?.Current?.NameList.Any(e => e.Id == n.Id) ?? false);
            SessionListAdd("pectoralis_major");
            SessionListAdd("sternocleidomastoid");
            await Frames(2);
            (_sessionListBox?.FindChild("Given0", false, false)?.FindChild("Remove", false, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            bool removed = _sessionList.SequenceEqual(new[] { "sternocleidomastoid" });
            SessionListAdd("pectoralis_major");
            SessionListAdd("sternohyoid");
            StudyKey(Pressed(Key.Enter, ctrl: true));
            await Frames(3);
            List<string> chosen = YourAnswer();
            Check($"beyond names, from every name: a click adds a name, × takes it out, Ctrl+Enter checks; a name that does not belong makes it wrong, saying which (\"{_sessionVerdict.Text}\" \"{_sessionAdvice.Text}\"; {string.Join(" | ", chosen)})",
                tree && removed && _session is { Answered: true, LastAnswer.Right: false } && _sessionVerdict.Text == "Not quite: 2 of 2."
                && _sessionAdvice.Text == "Pectoralis major does not attach here. Counted wrong."
                && chosen.SequenceEqual(new[] { "You chose:", "✓  Sternocleidomastoid", "✗  Pectoralis major", "✓  Sternohyoid" }));
            await Snapshot("beyond-5-every-name");
            await Leave();

            // ---- A question with no scan: what kind of bone it is, for a bone with none; the scan on show hidden, the bone lit on a small figure; back afterwards.
            StudyOptions noScan = Only(StudyKinds.KindOfBone, AnswerMode.Choices);
            noScan.Regions = new List<string> { lonely };
            StartStudySession(noScan, "Beyond names test");
            await SessionReady();
            Question? kind = _session?.Current;
            bool hidden = _subject is { Visible: false } && _specimenOnShow?.Id == scanId;
            await Frames(3);
            await Snapshot("beyond-6-no-scan");
            Check($"beyond names, no scan: {lonelyPrompt} asked with the scan on show hidden and the bone lit on a small figure of the whole skeleton (\"{_sessionPrompt.Text}\"; \"{_sessionWords.Text}\"; title \"{_titleLabel.Text}\")",
                kind is { Kind: QuestionKind.KindOfBone, SpecimenId.Length: 0 } && _sessionPrompt.Text == lonelyPrompt && lonelyPrompt.StartsWith("What kind of bone is the ") && hidden
                && _sessionFigure.Visible == (_pack.Skeleton != null) && SessionFigureColour(lonelyBone.Id) == Bones.View.SkeletonLook.Teal
                && SessionFigureColour(model.Bone.Id) == Bones.View.SkeletonLook.Grey && _sessionFigure.FramedOn.Contains(lonelyBone.Id)
                && _sessionWords.Text == "No scan or model of it in what is chosen: the question names the bone." && _titleLabel.Text.EndsWith("No scan: the question names the bone")
                && _sessionChoices.Count == 5 && _sessionChoices.All(c => c is not CheckBox));
            // The fifth kind answers by its number too.
            bool fifth = _sessionKeys.Text == "1–5 answer · Esc end" && AskedLines().SequenceEqual(new[] { "What kind of bone is it? · 5 choices" });
            if (kind != null) StudyKey(Pressed(Key.Key1 + kind.Correct));
            await Frames(3);
            bool right = _session is { Answered: true, LastAnswer.Right: true } && _sessionVerdict.Text == "Right." && _sessionChoices[kind?.Correct ?? 0].Text.EndsWith("✓   · your answer");
            await Leave();
            Check($"beyond names, no scan: answered from its five kinds by their numbers, 1 to 5 (\"{_sessionVerdict.Text}\"); the scan on show is seen again as the session ends, the same scan",
                right && fifth && _subject is { Visible: true } && _specimenOnShow?.Id == scanId && !_sessionFigure.IsVisibleInTree());

            // ---- The ready-made session Beyond names (S7-plan's note): greyed while there are no facts of its kinds, as the collection ships;
            // ready once there are, and started from the Study panel.
            // The model part's collection is a cut-down copy: the ready-made sessions are the collection's own, read for the test and put back after.
            readyMadeBefore = _studyReadyMade;
            _studyReadyMade = StudySessionsFile.ReadyMadeIn(Path.Combine(PackLocator.PacksDirectory(), "human-adult"), out _);
            int readyAt = _studyReadyMade.FindIndex(r => r.Id == "beyond_names");
            _pack.Facts = packBefore;
            ShowStudyWords();
            await Frames(2);
            Button? greyRow = readyAt >= 0 && _studyPanel != null ? _studyPanel.SessionAt(readyAt) : null;
            string why = readyAt >= 0 ? StudyFacts.NothingToAsk(_pack, _studyReadyMade[readyAt].Options, _ownFacts.Facts) : "";
            bool greyed = why.Length == 0 || greyRow is { Disabled: true } && greyRow.GetNode<Label>("Lines/Line").Text == "beyond names · no facts yet"
                && greyRow.TooltipText.StartsWith("\"Beyond names\" asks the questions beyond names, from the facts. Nothing yet: " + why[..System.Math.Min(20, why.Length)]);
            await Snapshot("beyond-7-no-collection-facts");
            _pack.Facts = made.Facts.ToList();
            ShowStudyWords();
            await Frames(2);
            Button? readyRow = readyAt >= 0 && _studyPanel != null ? _studyPanel.SessionAt(readyAt) : null;
            string readyLine = readyAt >= 0 ? StudyPlanner.Describe(_pack, _studyReadyMade[readyAt].Options) : "";
            string readyWords = readyRow?.GetNode<Label>("Lines/Line").Text ?? "";
            await Snapshot("beyond-8-ready-made");
            Check($"beyond names, ready-made: the Study panel's Beyond names is greyed with no facts of its kinds, saying why (\"{why}\"), and ready once there are (\"{readyWords}\")",
                greyed && readyRow is { Disabled: false } && readyWords == readyLine && readyLine == "beyond names · 12 questions · answers after each"
                && readyRow.TooltipText.StartsWith("Start \"Beyond names\" at once"));
            readyRow?.EmitSignal(BaseButton.SignalName.Pressed);
            await SessionReady();
            Question? firstAsked = _session?.Current;
            List<string> askedReady = AskedLines();
            Check($"beyond names, ready-made: it starts a session of the kinds beyond names alone, named Beyond names (\"{_leftDock.Subtitle.Text}\"; {_session?.Count} questions; {string.Join(" | ", askedReady)})",
                _session != null && _leftDock.Subtitle.Text == "· Beyond names" && firstAsked != null && _session.Questions.All(q => StudyFacts.IsFactKind(q.Kind))
                && askedReady.Count == 1 && askedReady[0].StartsWith(StudyKinds.Of(firstAsked.Kind).Title + " · "));
            await Leave();
        }
        finally
        {
            await Leave();
            if (readyMadeBefore != null) _studyReadyMade = readyMadeBefore;
            _planOptions = planBefore;
            _planStart = planStartBefore;
            _planFrom = planFromBefore;
            _planBegun = planBegunBefore;
            _planBeyondOpen = false;
            ClosePlan();
            _sessionScansOverride = scansBefore;
            _studyProgress = progressBefore;
            _studyFile.Last = lastBefore;
            _pack.Facts = packBefore;
            mark.Name = nameBefore;
            mark.Study = studyBefore;
            _rightDock.Collapsed = false;
            _leftPage = leftPageBefore;
            _leftDock.Collapsed = leftFoldedBefore;
            ApplyLeftPage();
            WindowChanged();
            _modelPanel.Select("");
            RefreshFacts();
            await Frames(2);
        }
    }
}
