// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// The left edge of the window, built to M12 (D-185) in stage B2 (D-188):
/// the rail (Skeleton, Bookmarks, and Study since S1's Stage 2) and beside
/// it one full panel at a time.
/// Pressing a word of the rail opens its panel in place of the other;
/// pressing the word of the panel that is open, or « in its heading, folds
/// it to the rail. The Skeleton panel has a box to find a bone and a row of
/// filters (All, Scanned, My scans, To verify) over the bone list; ⋯ in its
/// heading has the list's own lines (open or close every group, show
/// ignored scans, colour codes). On a window under 1500 pixels wide the
/// Skeleton panel starts folded to its rail.
/// </summary>
public partial class Main
{
    private Bones.Ui.Rail _leftRail = null!;
    private VBoxContainer _skeletonPage = null!;
    private LineEdit _boneFind = null!;
    private Bones.Ui.ChoiceRow _boneFilters = null!;

    private const int LeftSkeleton = 0, LeftBookmarks = 1, LeftStudy = 2;
    private const int BoneFilterAll = 0, BoneFilterScanned = 1, BoneFilterMine = 2, BoneFilterToVerify = 3;
    /// <summary>A window narrower than this, in pixels, starts with the Skeleton panel folded to its rail (D-185: a 1366 × 768 laptop).</summary>
    private const int NarrowWindowWidth = 1500;

    /// <summary>The panel of the left edge open (or last open, while it is folded to the rail).</summary>
    private int _leftPage = LeftSkeleton;
    /// <summary>The quiet words beside the Skeleton panel's title, and their tooltip (the collection's name, any problem in it).</summary>
    private string _skeletonWords = "", _skeletonTip = "";

    private bool SkeletonShown => !_leftDock.Collapsed && _leftPage == LeftSkeleton;
    private bool BookmarksShown => !_leftDock.Collapsed && _leftPage == LeftBookmarks;
    private bool StudyShown => !_leftDock.Collapsed && _leftPage == LeftStudy;

    /// <summary>The window, in the screen's own pixels, is narrower than a desktop's: the Skeleton panel starts folded to its rail. A run with no window (the self-test's) has no width to go by.</summary>
    private bool NarrowWindow => IsInsideTree() && DisplayServer.GetName() != "headless" && GetWindow().Size.X < NarrowWindowWidth;

    /// <summary>Open a panel of the left edge in place of the other, or fold it to the rail if it is the one open. Nothing is saved here.</summary>
    private void SetLeftShown(int page, bool shown)
    {
        if (shown)
        {
            _leftPage = page;
            _leftDock.Collapsed = false;
        }
        else if (_leftPage == page) _leftDock.Collapsed = true;
        ApplyLeftPage();
    }

    /// <summary>A word of the rail was pressed: its panel opens, or folds if it was the one open.</summary>
    private void RailPressed(int page)
    {
        SetLeftShown(page, !(!_leftDock.Collapsed && _leftPage == page));
        WindowChanged();
    }

    /// <summary>Show the page of the panel that is open, its title and quiet words, and light its word on the rail.</summary>
    private void ApplyLeftPage()
    {
        // While a study session is on, the panel stays on Study: the other pages would name the scan.
        if (_session != null) _leftPage = LeftStudy;
        if (_leftDock == null || _skeletonPage == null || _bookmarksPanel == null || _leftRail == null) return;
        bool skeleton = _leftPage == LeftSkeleton, study = _leftPage == LeftStudy && _studyPanel != null;
        if (_leftPage == LeftStudy && !study) skeleton = true;
        _skeletonPage.Visible = skeleton;
        _bookmarksPanel.Visible = !skeleton && !study;
        // The planner is the Study panel widened over the window: another page, or the panel folded, puts the window back.
        if (_planOpen && (!study || _leftDock.Collapsed)) PutWindowBackFromPlan();
        // The end of a session is left by going to another page or to the planner: the window is put as it was before the session.
        if (_sessionEndOn && _session == null && (!study || _planOpen)) LeaveSessionEnd();
        bool planning = study && _planOpen;
        bool asking = study && _session != null;
        bool ended = study && !planning && !asking && _sessionEndOn;
        // An exam paper's first page is left by another page, the planner, a session or an end.
        if (_paperFirstOn && (!study || planning || asking || ended)) LeavePaperFirst();
        bool paperFirst = study && _paperFirstOn;
        // A paper's answer sheet is its end, widened; folded to the rail, it gives the window back and the usual end stays.
        if (_paperSheetOn && (!ended || _leftDock.Collapsed))
        {
            _paperSheetOn = false;
            NarrowFromPaperSheet();
        }
        bool sheet = ended && _paperSheetOn;
        // Learn this bone lives on the Study page: another page, the planner or a session leaves the walk.
        if (LearnOn && (!study || planning || asking || ended || paperFirst)) LeaveLearn();
        bool learning = study && LearnOn;
        if (_studyPanel != null) _studyPanel.Visible = study && !planning && !asking && !ended && !learning && !paperFirst;
        if (_learnPage != null) _learnPage.Visible = learning;
        if (_sessionPage != null) _sessionPage.Visible = asking && !PaperOn;
        if (_paperPage != null) _paperPage.Visible = asking && PaperOn;
        if (_paperFirstPage != null) _paperFirstPage.Visible = paperFirst;
        if (_sessionEndPage != null) _sessionEndPage.Visible = ended && !sheet;
        if (_paperSheetPage != null) _paperSheetPage.Visible = sheet;
        if (_paperShrink != null)
        {
            _paperShrink.Visible = ended && _paperSheet != null;
            _paperShrink.Text = sheet ? "⤡" : "⤢";
            _paperShrink.TooltipText = Bones.Ui.Tips.Text(sheet ? "Narrow the answer sheet to the usual end of a session: what was missed, each with Show it, and the scan beside it"
                : "Widen to the paper's answer sheet again, over the window");
        }
        for (int word = 0; word < 3; word++) _leftRail.ButtonAt(word).Modulate = _session != null && word != LeftStudy ? new Color(1f, 1f, 1f, 0.4f) : Colors.White;
        if (_planPage != null) _planPage.Visible = planning;
        if (_planBack != null) _planBack.Visible = planning;
        if (_planShrink != null) _planShrink.Visible = planning;
        _leftDock.Title = skeleton ? "Skeleton" : planning ? (_makeOn ? MakeTitle : PlanTitle) : sheet ? "Answer sheet" : study ? "Study" : "Bookmarks";
        int marks = _bookmarks.Bookmarks.Count;
        _leftDock.Subtitle.Text = skeleton ? _skeletonWords : planning ? (_makeOn ? MakeSubtitle() : "starting from: " + _planFrom) : sheet ? _sessionName : asking || ended ? "· " + _sessionName
            : paperFirst ? "· Exam paper" : learning ? "· Learn this bone" : study ? "" : marks == 0 ? "none yet" : marks == 1 ? "1 bookmark" : $"{marks} bookmarks";
        _leftDock.Subtitle.TooltipText = Bones.Ui.Tips.Text(skeleton ? _skeletonTip : planning ? (_makeOn ? "The paper being made, and whose it is. Put the choices back returns to it as it was opened" : "What these choices started from. Put the choices back returns to it") : study ? "" : "Your bookmarks: views of scans kept to come back to");
        _leftDock.MoreTip = skeleton
            ? "The Skeleton panel's menu: open or close every group, show the scans you ignored, colour codes"
            : "The Bookmarks panel's menu: new folder, sorting, pictures in the list, bringing bookmarks in from a file or saving them to one, taking changes back";
        // The Study panel has no menu of its own (S1): its lines are on the panel.
        if (_leftDock.MoreButton != null) _leftDock.MoreButton.Visible = !study;
        _leftRail.SetOn(_leftDock.Collapsed ? -1 : skeleton ? LeftSkeleton : _leftPage);
    }

    /// <summary>The words beside the Skeleton panel's title (how many bones are scanned) and their tooltip.</summary>
    private void SetSkeletonWords(string words, string tip)
    {
        _skeletonWords = words;
        _skeletonTip = tip;
        ApplyLeftPage();
    }

    /// <summary>⋯ in the heading of the left panel: the menu of the page open.</summary>
    private void OpenLeftMenu(Vector2 onScreen)
    {
        if (_leftPage == LeftSkeleton) OpenScanMenu("", onScreen, forList: true);
        else if (_leftPage == LeftBookmarks) _bookmarksPanel.OpenMoreMenu(onScreen);
    }

    /// <summary>The left edge as it starts: the Skeleton panel, all its bones, nothing typed to find; folded to its rail on a narrow window.</summary>
    private void StartLeftAsStarted()
    {
        _leftPage = LeftSkeleton;
        _boneFilters.On = BoneFilterAll;
        _boneFind.Text = "";
        _leftDock.Collapsed = NarrowWindow;
        ApplyLeftPage();
        FillBoneList();
    }

    // ---- Finding and filtering the bone list -----------------------------------------------

    /// <summary>True while the find box or a filter narrows the bone list: its groups then open by themselves, and how the person left them is not changed.</summary>
    private bool ListNarrowed => _boneFind != null && (_boneFind.Text.Trim().Length > 0 || _boneFilters.On != BoneFilterAll);

    /// <summary>Whether a bone is listed with the find box and the filter as they are; <paramref name="scans"/> are its listed scans.</summary>
    private bool BoneWanted(Bone bone, IReadOnlyList<Specimen> scans)
    {
        if (_boneFind == null) return true;
        bool filtered = _boneFilters.On switch
        {
            BoneFilterScanned => scans.Count > 0,
            BoneFilterMine => _pack != null && scans.Any(_pack.IsOwn),
            BoneFilterToVerify => false,
            _ => true,
        };
        if (!filtered) return false;
        string typed = _boneFind.Text;
        if (typed.Trim().Length == 0 || _pack == null) return true;
        return Finding.Matches(typed, _pack.BoneDisplayName(bone),
            string.Join(' ', _pack.EverydayNames(bone)) + " " + _pack.StandardDisplayName(bone) + " " + bone.Latin);
    }

    /// <summary>Whether one of the person's scans whose bone is still to be settled is listed (under Unknown bones, or Verify) with the find box and the filter as they are.</summary>
    private bool UnsettledWanted(Specimen scan)
    {
        if (_boneFind == null) return true;
        if (_boneFilters.On == BoneFilterScanned) return false;
        string typed = _boneFind.Text;
        return typed.Trim().Length == 0 || Finding.Matches(typed, OwnFile(scan), scan.Provenance.Source);
    }

    /// <summary>The count beside "To verify": the person's scans whose bone is still to be settled.</summary>
    private void ShowToVerifyCount(int unsettled)
    {
        if (_boneFilters == null || _boneFilters.Count < 4) return;
        _boneFilters.SetText(BoneFilterToVerify, unsettled > 0 ? $"To verify  {unsettled}" : "To verify");
    }
}
