// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The self-test of the study mode's planner (the rest of Stage 2): Plan a
/// session…, the panel widened over the window, every choice, the live
/// count, the saved sessions. It runs inside the study self-test, so
/// everything it keeps goes to that test's own folder.
/// </summary>
public partial class Main
{
    /// <summary>Wait until what the choices on show would ask has been counted.</summary>
    private async Task PlanCounted()
    {
        for (int i = 0; i < 1200 && (_planCounting != null || _planCountDue || _planStale); i++) await Frames(1);
        await Frames(2);
    }

    private async Task PlanSelfTest(System.Action<string, bool> Check, string sessionsPath)
    {
        ContentPack pack = _pack!;
        StudyPanel panel = _studyPanel!;
        bool windowed = DisplayServer.GetName() != "headless";
        SetLeftShown(LeftStudy, true);
        await Frames(2);
        float widthBefore = _leftDock.Width;
        int sessionsBefore = _studyFile.Sessions.Count;
        List<string> namesBefore = _studyFile.Sessions.Select(s => s.Name).ToList();
        StudyCount Direct() => StudyPlanner.Count(pack, ReadStudyScans(StudyScanSources()), _planOptions.Copy(), _studyProgress, null,
            new StudyContext { Day = StudyDay(), Settings = _studyFile.Settings.Copy(), BookmarkScans = _planOptions.BookmarkFolders.Count > 0 ? StudyPlanner.ScansInFolders(_bookmarks, _planOptions.BookmarkFolders) : null });
        bool CountShown(StudyCount count) => _planHeadline.Text == count.Headline && _planDetail.Text == count.Detail && _planByKind.Text == count.ByKind
            && count.Kinds.Where(k => _planKinds.ContainsKey(k.Kind.Id)).All(k => _planKinds[k.Kind.Id].Count.Text == k.Count.ToString());
        HBoxContainer? Row(string id) => _planOutline.GetNodeOrNull<HBoxContainer>("Row_" + id);
        ChoiceRow Choices(string under, string name) => (ChoiceRow)_planPage!.FindChild(under, true, false).FindChild(name, true, false);

        // ---- Plan a session… widens the panel over the window.
        bool live = panel.PlanButton is { Disabled: false };
        PressAt(Middle(panel.PlanButton));
        await Frames(3);
        await PlanCounted();
        float windowWidth = GetViewport().GetVisibleRect().Size.X;
        bool over = _planOpen && _planPage!.IsVisibleInTree() && !panel.IsVisibleInTree() && !_centreColumn.Visible && !_rightDock.Visible
            && _leftDock.GetGlobalRect().End.X >= windowWidth - 30f && _leftDock.Width == widthBefore;
        bool heading = _leftDock.Title == PlanTitle && _leftDock.Subtitle.Text == "starting from: the last session you started" && _planBack is { Visible: true, Disabled: true }
            && _planShrink is { Visible: true } && _studyHelp is { Visible: false } && _leftRail.ButtonAt(LeftStudy).On;
        Check($"plan: Plan a session… is live and widens the Study panel over the window, headed \"{_leftDock.Title}\", {_leftDock.Subtitle.Text}, with Put the choices back, ⤡ and « (live {live}, over {over}, heading {heading})",
            live && over && heading);
        ConfigFile layout = LayoutNow();
        Check("plan: while it is open the layout keeps the panel's own width and the Study page, not the widened panel",
            Mathf.IsEqualApprox((float)layout.GetValue("bones", "width", 0f).AsDouble(), widthBefore) && layout.GetValue("left", "page", "").AsString() == "study");

        // ---- This session: counted off the main thread, the same as the planner counts it.
        StudyCount first = Direct();
        Check($"plan: This session says what these choices would ask, counted off the main thread: {_planHeadline.Text}; {_planDetail.Text}; {_planByKind.Text}; each kind has its figure; All says how many there are ({_planLength.ButtonAt(2).Text})",
            first.Questions > 0 && CountShown(first) && _planLength.ButtonAt(2).Text == $"All {first.Available}" && _planLength.On == 2 && !_planLengthNote.Visible);
        StudyKind sideKind = StudyKinds.ById(StudyKinds.Side)!;
        KindCount sideCount = first.Kinds.First(k => k.Kind.Id == StudyKinds.Side);
        Check($"plan: a kind that cannot be asked says why in place of what it is (Which side: {_planKinds[StudyKinds.Side].About.Text})",
            sideCount.Count > 0 ? _planKinds[StudyKinds.Side].About.Text == sideKind.About : _planKinds[StudyKinds.Side].About.Text == sideCount.Why && sideCount.Why.Length > 0);
        // Pieces and Refit, PC-3: the piece question is in the core, its planner line page N1's to draw (hard rule 12).
        Check("plan: a piece's question has no card in the planner and is off, its line waiting on page N1",
            !_planKinds.ContainsKey(StudyKinds.Piece) && !_planOptions.IsOn(StudyKinds.Piece) && _planPage!.FindChild("Kind_" + StudyKinds.Piece, true, false) == null);
        Check("plan: Start is live while there is something to ask",
            _planStartButton is { Disabled: false, Text: "Start" } && _planStartButton.TooltipText.StartsWith("Start a session"));
        await Snapshot("study-5-planner");

        // ---- 1 · What to study: the outline's ticks and counts.
        List<StudyScanSource> scans = StudyScanSources();
        BoneGroup root = pack.RootGroups().First(g => g.Id != PlanSetsRow);
        int inRoot = scans.Count(s => pack.BonesInGroup(root.Id).Any(b => b.Id == s.Bone.Id));
        bool rootRow = Row(root.Id) is { } rootLine && rootLine.GetNode<CheckBox>("Tick").ButtonPressed && rootLine.GetNode<Button>("Name").Text == "▾ " + pack.GroupName(root.Id)
            && rootLine.GetNode<Label>("Count").Text == (inRoot == 0 ? "no scans" : inRoot == 1 ? "1 scan" : $"{inRoot} scans");
        bool listsRows = Row(PlanSetsRow) is { } setsLine && setsLine.GetNode<Button>("Name").Text.EndsWith("Study sets") && Row(PlanFoldersRow) != null
            && pack.RootGroups().Where(g => g.Id != PlanSetsRow).All(g => Row(g.Id) != null);
        // A region with a scan in it, two levels down: unticked, its scans are left out and the regions above stay ticked.
        Bone scanned = scans.First(s => pack.BonesInGroup(root.Id).Any(b => b.Id == s.Bone.Id)).Bone;
        string region = pack.ChildGroups(root.Id).SelectMany(c => pack.ChildGroups(c.Id)).First(g => pack.BonesInGroup(g.Id).Any(b => b.Id == scanned.Id)).Id;
        string above = pack.GroupById(region)!.Parent!;
        bool regionShown = Row(region) is { } regionLine && regionLine.GetNode<CheckBox>("Tick").ButtonPressed;
        PressAt(Middle(Row(region)!.GetNode<CheckBox>("Tick")));
        await Frames(2);
        await PlanCounted();
        StudyCount without = Direct();
        bool unticked = _planOptions.LeftOut.SequenceEqual(new[] { region }) && _planOptions.Regions.Count == 0 && !Row(region)!.GetNode<CheckBox>("Tick").ButtonPressed
            && Row(above)!.GetNode<CheckBox>("Tick").ButtonPressed && Row(root.Id)!.GetNode<CheckBox>("Tick").ButtonPressed && CountShown(without) && without.Available < first.Available
            && _planBack is { Disabled: false };
        // The root unticked, then the region alone ticked: only it is studied.
        TickPlanOutline(root.Id, isGroup: true, false);
        await Frames(2);
        bool noneTicked = !Row(root.Id)!.GetNode<CheckBox>("Tick").ButtonPressed && !Row(region)!.GetNode<CheckBox>("Tick").ButtonPressed;
        TickPlanOutline(region, isGroup: true, true);
        await Frames(2);
        await PlanCounted();
        StudyCount only = Direct();
        bool oneTicked = _planOptions.Regions.SequenceEqual(new[] { region }) && Row(region)!.GetNode<CheckBox>("Tick").ButtonPressed && !Row(root.Id)!.GetNode<CheckBox>("Tick").ButtonPressed
            && !Row(above)!.GetNode<CheckBox>("Tick").ButtonPressed && CountShown(only) && only.Available > 0 && only.Available == first.Available - without.Available;
        // Unticked again, nothing is ticked, and the session says why it would ask nothing.
        TickPlanOutline(region, isGroup: true, false);
        await Frames(2);
        await PlanCounted();
        bool nothing = _planHeadline.Text == "0 questions" && _planDetail.Text == "No scans in what is chosen." && _planStartButton.TooltipText.Contains("No scans in what is chosen.");
        _planBack!.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        await PlanCounted();
        bool putBack = _planOptions.LeftOut.Count == 0 && _planOptions.Regions.Count == 0 && _planBack.Disabled && CountShown(first);
        Check($"plan: the outline lists the skeleton with its ticks and how many scans each part has, then Study sets and My bookmark folders; a region unticked is left out while those above stay ticked; ticked alone it is all that is studied; "
            + $"with nothing ticked the session says why it asks nothing; Put the choices back restores them (root {rootRow}, lists {listsRows}, region {regionShown}, unticked {unticked}, none {noneTicked}, one {oneTicked}, nothing {nothing}, back {putBack})",
            rootRow && listsRows && regionShown && unticked && noneTicked && oneTicked && nothing && putBack);

        // A name pressed opens or closes its rows; the box finds a bone and opens the way to it.
        int rowsOpen = _planOutline.GetChildCount();
        PressAt(Middle(Row(root.Id)!.GetNode<Button>("Name")));
        await Frames(2);
        bool folded = _planOutline.GetChildCount() < rowsOpen && Row(region) == null && Row(root.Id)!.GetNode<Button>("Name").Text.StartsWith("› ");
        string stem = StudyKeys.BoneOf(scanned), boneName = pack.BoneName(scanned);
        _planFind.Text = boneName[..System.Math.Min(5, boneName.Length)];
        _planFind.EmitSignal(LineEdit.SignalName.TextChanged, _planFind.Text);
        await Frames(2);
        bool found = Row("bone_" + stem) is { } boneLine && boneLine.GetNode<CheckBox>("Tick").ButtonPressed && boneLine.GetNode<Label>("Count").Text != "no scans" && Row(region) != null
            && _planOutline.GetChildCount() < rowsOpen;
        PressAt(Middle(Row("bone_" + stem)!.GetNode<CheckBox>("Tick")));
        await Frames(2);
        bool boneOut = _planOptions.LeftOut.SequenceEqual(new[] { stem }) && !Row("bone_" + stem)!.GetNode<CheckBox>("Tick").ButtonPressed;
        _planFind.Text = "";
        _planFind.EmitSignal(LineEdit.SignalName.TextChanged, "");
        TogglePlanFold(root.Id);
        _planBack.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        await PlanCounted();
        Check($"plan: a name pressed closes and opens its rows; the box finds a bone ({boneName}) and opens the way to it; a bone can be left out on its own (folded {folded}, found {found}, bone {boneOut})",
            folded && found && boneOut && _planOutline.GetChildCount() == rowsOpen);

        // ---- 2 to 4: every choice changes the options, and the count follows.
        ChoiceRow answer = Choices("Kind_bone", "Answer");
        PressAt(Middle(answer.ButtonAt(2)));
        await Frames(2);
        bool typed = _planOptions.Choice(StudyKinds.Bone).Answer == AnswerMode.Typed && answer.On == 2;
        PressAt(Middle(Choices("Kind_bone", "Names").ButtonAt(1)));
        await Frames(2);
        bool latin = _planOptions.Choice(StudyKinds.Bone).Names == NameForms.Latin;
        _planKinds[StudyKinds.Find].Tick.ButtonPressed = false;
        await Frames(2);
        await PlanCounted();
        StudyCount noFind = Direct();
        bool findOff = !_planOptions.IsOn(StudyKinds.Find) && CountShown(noFind) && noFind.Questions == first.Questions - first.Kinds.First(k => k.Kind.Id == StudyKinds.Find).Count
            && _planKinds[StudyKinds.Find].Count.Text == first.Kinds.First(k => k.Kind.Id == StudyKinds.Find).Count.ToString();
        Choices("Spelling", "Accept").ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("ShownAndRuns", "StartView").ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("ShownAndRuns", "Hints").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("ShownAndRuns", "Order").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        Choices("ShownAndRuns", "Answers").ButtonAt(1).EmitSignal(BaseButton.SignalName.Pressed);
        ((CheckBox)_planPage!.FindChild("AskSure", true, false)).ButtonPressed = true;
        Choices("What", "Rating").ButtonAt(2).EmitSignal(BaseButton.SignalName.Pressed);
        bool rated = _planOptions.LeastRating == 3;
        Choices("What", "Rating").ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        _planLength.ButtonAt(3).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        await PlanCounted();
        bool timed = _planOptions is { Minutes: 10, Length: 0 } && _planHeadline.Text.StartsWith("up to ") && CountShown(Direct());
        _planLength.ButtonAt(0).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        await PlanCounted();
        StudyCount ten = Direct();
        bool others = _planOptions is { Spelling: Spelling.Exact, Start: StartView.NamedView, Hints: HintKind.FirstLetter, Order: SessionOrder.WeakFirst, AnswersAtEnd: true, AskSure: true, LeastRating: 0, Length: 10, Minutes: 0 }
            && rated && CountShown(ten) && ten.Questions == System.Math.Min(10, noFind.Available);
        Check($"plan: each choice changes the session and its count follows: bones typed, Latin names, Find a feature unticked (its figure stays), spelling, how it is shown and runs, how sure, a rating, ten minutes, ten questions "
            + $"({_planHeadline.Text}; typed {typed}, Latin {latin}, find off {findOff}, timed {timed}, others {others})",
            typed && latin && findOff && timed && others);
        string described = StudyPlanner.Describe(pack, _planOptions);

        // ---- Save these choices as…: kept at once, listed here and on the Study panel.
        PressAt(Middle(_planSave));
        await Frames(3);
        bool asked = _planNameDialog is { Visible: true, Title: "Save these choices as" } && _planNameBox.Text == "";
        _planNameBox.Text = "Skull, Latin names";
        _planNameDialog!.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _planNameDialog.Hide();
        await Frames(2);
        SavedSession? saved = _studyFile.Sessions.LastOrDefault();
        StudySessionsFile onDisk = StudySessionsFile.Load(sessionsPath, out _);
        bool kept = _studyFile.Sessions.Count == sessionsBefore + 1 && saved is { Name: "Skull, Latin names" } && saved.Options.ToText() == _planOptions.ToText()
            && onDisk.Sessions.Count == sessionsBefore + 1 && onDisk.Sessions[^1].Options.Choice(StudyKinds.Bone).Names == NameForms.Latin;
        HBoxContainer? savedRow = _planSessions.GetNodeOrNull<HBoxContainer>("Session_" + saved?.Id);
        bool listed = savedRow != null && savedRow.GetNode<Button>("Name").Text == "Skull, Latin names" && savedRow.GetNode<Label>("Whose").Text == "yours"
            && _planSessions.GetChildCount() == _studyReadyMade.Count + sessionsBefore + 1 && _planSessions.GetChild(0).GetNode<Label>("Whose").Text == "ready-made"
            && _leftDock.Subtitle.Text == "starting from: Skull, Latin names" && _planBack.Disabled
            && panel.Words.Sessions.Any(s => s.Name == "Skull, Latin names" && s.Line == "yours · " + described);
        _planRenaming = "";
        TakePlanName("Skull, Latin names");
        TakePlanName("   ");
        bool numbered = _studyFile.Sessions.Count == sessionsBefore + 2 && _studyFile.Sessions[^1].Name == "Skull, Latin names (2)";
        Check($"plan: Save these choices as… asks for a name and keeps the session at once: in the file, in the list here marked yours, on the Study panel; the planner now starts from it; a name already used gets a number, an empty one saves nothing "
            + $"(asked {asked}, kept {kept}, listed {listed}, numbered {numbered})", asked && kept && listed && numbered);
        await Snapshot("study-6-planner-choices-saved");

        // ---- A saved session's ⋯: a ready-made one can be taken and copied; one's own can be updated, renamed, moved and removed.
        string mine = saved!.Id, copy = _studyFile.Sessions[^1].Id, ready = _studyReadyMade[0].Id;
        List<string> Lines() => Enumerable.Range(0, _planSessionMenu.ItemCount).Where(i => !_planSessionMenu.IsItemSeparator(i)).Select(i => _planSessionMenu.GetItemText(i)).ToList();
        bool Tipped() => Enumerable.Range(0, _planSessionMenu.ItemCount).All(i => _planSessionMenu.IsItemSeparator(i) || _planSessionMenu.GetItemTooltip(i).Length > 0);
        OpenPlanSessionMenu(ready, true, new Vector2(900f, 300f));
        bool readyMenu = Lines().SequenceEqual(new[] { "Take these choices", "Make a copy of my own", "Save to a file…" }) && Tipped();
        _planSessionMenu.Hide();
        OpenPlanSessionMenu(mine, false, new Vector2(900f, 300f));
        bool ownMenu = Lines().SequenceEqual(new[] { "Take these choices", "Update to the choices on show", "Rename…", "Duplicate", "Save to a file…", "Move up", "Move down", "Remove…" }) && Tipped()
            && !_planSessionMenu.IsItemDisabled(_planSessionMenu.GetItemIndex(PlanSessionDown));
        _planSessionMenu.Hide();
        // A ready-made session's name pressed: its choices are the planner's.
        _planSessions.GetNode<Button>("Session_" + ready + "/Name").EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        await PlanCounted();
        bool taken = _planOptions.ToText() == _studyReadyMade[0].Options.Copy().ToText() && _leftDock.Subtitle.Text == "starting from: " + _studyReadyMade[0].Name && _planBack.Disabled && CountShown(Direct());
        // Update, rename, move, duplicate.
        _planOptions.Hints = HintKind.Region;
        DoPlanSession(mine, false, PlanSessionUpdate);
        bool updated = _studyFile.Find(mine)!.Options.Hints == HintKind.Region && _leftDock.Subtitle.Text == "starting from: Skull, Latin names";
        DoPlanSession(mine, false, PlanSessionRename);
        await Frames(2);
        bool renameAsked = _planNameDialog is { Visible: true, Title: "Rename \"Skull, Latin names\"" } && _planNameBox.Text == "Skull, Latin names";
        _planNameBox.Text = "Skull in Latin";
        _planNameDialog.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _planNameDialog.Hide();
        bool renamed = _studyFile.Find(mine)!.Name == "Skull in Latin" && _leftDock.Subtitle.Text == "starting from: Skull in Latin";
        DoPlanSession(copy, false, PlanSessionUp);
        bool moved = _studyFile.Sessions[^1].Id == mine && _studyFile.Sessions[^2].Id == copy;
        DoPlanSession(ready, true, PlanSessionDuplicate);
        bool copied = _studyFile.Sessions.Count == sessionsBefore + 3 && !_studyFile.Sessions[^1].ReadyMade && _studyFile.Sessions[^1].Options.ToText() == _studyReadyMade[0].Options.Copy().ToText()
            && _studyFile.Sessions[^1].Name != _studyReadyMade[0].Name && _studyReadyMade.Count == StudySessionsFile.ReadyMadeIn(_studyReadyMadeOverride ?? _packDirectory, out _).Count;
        string third = _studyFile.Sessions[^1].Id;
        // Remove… asks first.
        DoPlanSession(third, false, PlanSessionRemove);
        await Frames(2);
        bool removeAsked = _planRemoveDialog is { Visible: true } && _planRemoveDialog.DialogText.Contains(_studyFile.Find(third)!.Name) && _planRemoveDialog.DialogText.Contains("cannot be taken back")
            && _studyFile.Sessions.Count == sessionsBefore + 3;
        _planRemoveDialog!.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _planRemoveDialog.Hide();
        RemovePlanSession(copy);
        RemovePlanSession(mine);
        await Frames(2);
        onDisk = StudySessionsFile.Load(sessionsPath, out _);
        bool removed = _studyFile.Sessions.Select(s => s.Name).SequenceEqual(namesBefore) && onDisk.Sessions.Select(s => s.Name).SequenceEqual(namesBefore)
            && _planSessions.GetChildCount() == _studyReadyMade.Count + sessionsBefore && panel.Words.Sessions.All(s => s.Name != "Skull in Latin");
        Check($"plan: a ready-made session can be taken and copied, never changed; one of your own can be updated to the choices on show, renamed, moved, copied and, after asking, removed; each line has a tooltip; every change is kept at once "
            + $"(ready {readyMenu}, own {ownMenu}, taken {taken}, updated {updated}, rename {renameAsked} {renamed}, moved {moved}, copied {copied}, remove {removeAsked} {removed})",
            readyMenu && ownMenu && taken && updated && renameAsked && renamed && moved && copied && removeAsked && removed);

        // ---- Every control has a tooltip; nothing runs past the window.
        List<string> untipped = EveryNodeUnder(_planPage!).Where(n => n is BaseButton or LineEdit).Cast<Control>().Where(c => c.TooltipText.Length == 0).Select(c => c.GetPath().ToString()).ToList();
        foreach (string none in untipped) GD.Print("  no tooltip: " + none);
        Check($"plan: every button, tick and box of the planner has a tooltip ({(untipped.Count == 0 ? "all" : untipped.Count + " have none")}), Put the choices back and ⤡ too",
            untipped.Count == 0 && _planBack.TooltipText.Length > 0 && _planShrink!.TooltipText.Length > 0);
        if (windowed)
        {
            Rect2 pageRect = _planPage!.GetGlobalRect();
            List<string> outside = EveryNodeUnder(_planPage).OfType<Control>().Where(c => c.IsVisibleInTree() && c is BaseButton or Label or LineEdit)
                .Where(c => c.GetGlobalRect().End.X > pageRect.End.X + 1f || c.GetGlobalRect().Position.X < pageRect.Position.X - 1f).Select(c => c.GetPath().ToString()).ToList();
            foreach (string runs in outside) GD.Print("  runs past the planner's edges: " + runs);
            ScrollContainer what = (ScrollContainer)_planPage.FindChild("What", true, false), session = (ScrollContainer)_planPage.FindChild("Session", true, false);
            Check($"plan: the four columns stand side by side within the window, nothing running past its edges ({(outside.Count == 0 ? "nothing" : outside.Count + " do")})",
                outside.Count == 0 && what.GetGlobalRect().End.X < session.GetGlobalRect().Position.X && session.GetGlobalRect().End.X <= windowWidth + 1f
                && !((ScrollContainer)_planPage).GetHScrollBar().Visible);
        }

        // ---- ⤡ puts the window back; the choices stay for the next time; another page or « closes it too.
        _planOptions.Turning = Turning.Fixed;
        // ---- S3: the long column, the Climb box and the kinds answered on the bone.
        await PlanOnBoneSelfTest(Check);

        PressAt(Middle(_planShrink!));
        await Frames(3);
        bool shrunk = !_planOpen && !_planPage!.IsVisibleInTree() && panel.IsVisibleInTree() && _centreColumn.Visible && _rightDock.Visible && _leftDock.Title == "Study" && _leftDock.Subtitle.Text == ""
            && _planBack is { Visible: false } && _planShrink is { Visible: false } && Mathf.IsEqualApprox(_leftDock.Width, widthBefore)
            && (!windowed || _leftDock.GetGlobalRect().End.X < windowWidth * 0.7f);
        PressAt(Middle(panel.PlanButton));
        await Frames(3);
        await PlanCounted();
        bool again = _planOpen && _planOptions.Turning == Turning.Fixed && _leftDock.Subtitle.Text == "starting from: Skull in Latin";
        RailPressed(LeftSkeleton);
        await Frames(3);
        bool otherPage = !_planOpen && SkeletonShown && _centreColumn.Visible && _rightDock.Visible && !_planPage!.Visible && _leftDock.Title == "Skeleton";
        RailPressed(LeftStudy);
        await Frames(2);
        OpenPlan();
        await Frames(3);
        _leftDock.FoldButton.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(3);
        bool foldedAway = !_planOpen && _leftDock.Collapsed && _centreColumn.Visible && _rightDock.Visible;
        SetLeftShown(LeftStudy, true);
        await Frames(2);
        Check($"plan: ⤡ puts the window back as it was, the Study panel at its own width; opened again the choices are as they were left; another page of the rail and « close it too "
            + $"(⤡ {shrunk}, again {again}, page {otherPage}, « {foldedAway})", shrunk && again && otherPage && foldedAway);
    }
}
