// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Import.Sources;
using Bones.Model;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The menus, split between the application and the model (M13, D-193,
/// approved in D-194). The bar across the top holds only the application:
/// Scans, Bookmarks, Display (the window) and Help, with the find box at
/// its right (Ctrl+F). Everything about the scan on show is in the model's
/// menu: a right-click anywhere on the model view, ⋯ Model on the scan's
/// title line, or a long press: this spot and what can be added there,
/// then Mark ›, Measure ›, View › and This scan › one level deep, then Undo
/// and Redo. How the model is drawn is on the right edge's Display part.
/// A line whose action is not built yet is shown, greyed, with a tooltip
/// saying what it will do.
/// </summary>
public partial class Main
{
    private MenuStrip _bar = null!;

    /// <summary>The bar's four menus, then the menus with no title: the model's menu and its four sub-menus, the section through a spot, a feature's right-click and the table's columns.</summary>
    private const int MenuScans = 0, MenuBookmarks = 1, MenuDisplay = 2, MenuHelp = 3,
        MenuModel = 4, MenuMark = 5, MenuMeasure = 6, MenuView = 7, MenuThisScan = 8, MenuSectionHere = 9;
    /// <summary>The bar's menus, for the checks that go along it.</summary>
    private const int BarMenus = 4;

    // Each menu's lines are numbered in a block of their own, clear of the Display menu's (10000 to 10099) and the colour codes' (200 up).
    private const int BarFirst = 20000, BarLast = 20799;
    private const int BarAbout = 20000, BarUnits = 20001, BarRename = 20002, BarDetails = 20003, BarAssign = 20004, BarSaveCopy = 20005, BarSaveOutline = 20006,
        BarPicture = 20007, BarSheet = 20008, BarIgnore = 20009, BarRemove = 20010, BarImport = 20011, BarFolders = 20012, BarCodes = 20013, BarMakeCode = 20014,
        BarRate = 20020, BarCode = 20030;
    private const int BarOpenAsLeft = 20204, BarSaveLandmarks = 20015, BarCopyView = 20016, BarLearn = 20017, BarShowOnMap = 20018, BarWholeSkeleton = 20605;
    private const int BarFit = 20200, BarZoomBox = 20201, BarCentre = 20202, BarStart = 20203, BarNamedView = 20210, BarSpin = 20220, BarSpinWay = 20221, BarResetTurn = 20222, BarRock = 20223;
    private const int BarSkeleton = 20300, BarBookmarks = 20301, BarRight = 20302, BarFoldAll = 20303, BarStudy = 20304, BarDetailsShown = 20310, BarBalls = 20311, BarTurnButtons = 20312, BarHints = 20313,
        BarStudioDark = 20320, BarTextSize = 20322, BarFullScreen = 20330, BarWindowBack = 20331, BarPreferences = 20332;
    private const int BarPoint = 20400, BarLineMark = 20401, BarArea = 20402, BarBrush = 20403, BarNote = 20404, BarChecklist = 20405, BarMagnifier = 20410, BarFinish = 20411, BarUndoPoint = 20412, BarCancel = 20413,
        BarNames = 20420, BarShowAll = 20421, BarHideAll = 20422, BarUndo = 20423, BarRedo = 20424, BarCover = 20425, BarAttachments = 20426, BarFactsPart = 20427;
    /// <summary>A feature's right-click: its lines are the panel's own numbers after BarFeature; its colours after BarFeatureColour. The table's columns after BarTableColumn.</summary>
    private const int BarFeature = 20800, BarFeatureColour = 20860, BarTableColumn = 20900;
    /// <summary>After the list's colours (at most <see cref="ColourList.Most"/>) in a feature's colour row: Other…, the palette.</summary>
    private const int BarFeatureColourOther = 19;
    /// <summary>A feature's right-click › Add to a paper (S5-files): the person's fixed papers after BarToPaper, the paper being made, A new paper…, and the line itself.</summary>
    private const int BarToPaper = 20920, BarToPaperMost = 26, BarToMaking = 20947, BarToNewPaper = 20948, BarSubToPaper = 20949;
    /// <summary>A mark's right-click › Facts…, Add a fact…, and in author mode Add a fact to the collection… (Stage 10, 10c-3; S7-facts).</summary>
    private const int BarMarkFacts = 20950, BarMarkAddFact = 20951, BarMarkAddCollectionFact = 20952;
    private int _featureMenu = -1, _columnsMenu = -1, _toPaperMenu = -1;
    private const int BarDistance = 20500, BarBoard = 20501, BarHeightPlane = 20502, BarHeightLine = 20503, BarAngleCorner = 20510, BarAngleLines = 20511, BarFitShape = 20520, BarPolygon = 20530,
        BarTable = 20540, BarFigures = 20541, BarCopyFigures = 20542, BarCopySection = 20543, BarSaveCsv = 20544, BarMillimetres = 20550, BarInches = 20551, BarMagnifierToo = 20552, BarConfirmScale = 20553, BarUnconfirmScale = 20554, BarResetScale = 20555;
    // The model's menu: this spot, add here, and its lines that open the sub-menus.
    private const int BarTurnHere = 20100, BarZoomHere = 20101, BarMapHere = 20102, BarPointHere = 20103, BarNoteHere = 20104, BarDistanceHere = 20105,
        BarSubSection = 20110, BarSubMark = 20111, BarSubMeasure = 20112, BarSubView = 20113, BarSubThisScan = 20114;
    private const int BarShowIgnored = 20604, BarExplanations = 20314, BarRulersShown = 20315, BarGridShown = 20316;
    private const int BarNextScan = 20600, BarPreviousScan = 20601, BarFindOnShow = 20602, BarBookmarkView = 20610, BarNextBookmark = 20611, BarPreviousBookmark = 20612,
        BarNumberKeys = 20613, BarFind = 20620;
    private const int BarHelpTopics = 20700, BarHelpHere = 20701, BarKeys = 20702, BarTooltips = 20703, BarTutorial = 20704, BarSources = 20710, BarAboutBones = 20711, BarLicence = 20712;

    /// <summary>The start of the tooltip of a line whose action is still to be built.</summary>
    private const string NotReady = "Not ready yet: ";

    /// <summary>Whether the gyro ball and the light ball are on the view (Display › Gyro and light balls).</summary>
    private bool _ballsShown = true;
    private Control _ballsRow = null!;

    // ---- Building -------------------------------------------------------------------------

    private Control BuildBar()
    {
        _bar = new MenuStrip(ProjectSettings.GetSetting("application/config/name", "Bones").AsString());
        // The bar: the application only (M13-bar, D-194).
        _bar.AddMenu("Scans", "The whole skeleton, going from scan to scan in the list, and the collection: importing, model folders, colour codes and the scans set aside as ignored. "
            + "What concerns the scan on show is on the model's menu (right-click the view, or ⋯ Model)", ScansLines);
        _bar.AddMenu("Bookmarks", "Keeping the view as a bookmark, going from bookmark to bookmark, and finding a bone, a scan, a bookmark or a menu option", BookmarksLines);
        _bar.AddMenu("Display", "The window: which panels are open, what is on the view beside the scan, the look, the text size and full screen. How the scan itself is drawn is on the right edge's Display part", DisplayLines);
        _bar.AddMenu("Help", "The tutorial and the help's topics, keys and mouse, where the scans come from and their licences, the app's licence and how it may be used, and about the app", HelpLines);
        // The model's menu and its sub-menus: no title anywhere; a right-click on the model view, ⋯ Model or a long press opens it (M13, M13-model).
        int model = _bar.AddPopupMenu("Model", ModelLines);
        int mark = _bar.AddPopupMenu("Mark", MarkLines);
        int measure = _bar.AddPopupMenu("Measure", MeasureLines);
        int view = _bar.AddPopupMenu("View", ViewLines);
        int thisScan = _bar.AddPopupMenu("This scan", ThisScanLines);
        int sectionHere = _bar.AddPopupMenu("Slice here", SectionHereLines);
        System.Diagnostics.Debug.Assert(model == MenuModel && mark == MenuMark && measure == MenuMeasure && view == MenuView && thisScan == MenuThisScan && sectionHere == MenuSectionHere);
        // Two more with no title: a feature's right-click (M12-chosen), and the table's choice of columns.
        _featureMenu = _bar.AddPopupMenu("Feature", FeatureLines);
        _toPaperMenu = _bar.AddPopupMenu("Add to a paper", ToPaperLines);
        _columnsMenu = _bar.AddPopupMenu("Columns", TableColumnLines);
        // View panels (P1): the sides a new panel can look from, arranging them, and a panel's own menu with its sides.
        _panelSidesMenu = _bar.AddPopupMenu("Open in a new panel", PanelSideLines);
        _arrangeMenu = _bar.AddPopupMenu("Arrange the view panels", ArrangeLines);
        _panelMenu = _bar.AddPopupMenu("View panel", PanelLines);
        _panelLookMenu = _bar.AddPopupMenu("Look from", PanelLookLines);
        _panelDisplayMenu = _bar.AddPopupMenu("Display", PanelDisplayLines);
        // A line chosen while a key waits to be given away takes the key instead of acting (MainKeys.cs).
        _bar.Chosen += id => Later(() => { if (!GiveArmedKeyTo("bar:" + id)) BarChosen(id); });
        _bar.BindWanted += (id, words, at) => OpenBindMenu("bar:" + id, at);
        _bar.KeyFor = (id, builtIn) => KeyShownFor("bar:" + id, builtIn);
        _bar.FindTyped += FindTyped;
        _bar.FoundChosen += FoundChosen;
        return _bar;
    }

    /// <summary>The scan on show, if one is (not the whole skeleton).</summary>
    private Specimen? ScanOnShow => _specimenOnShow;

    /// <summary>A line new with this stage: it carries the tag "new" until the next one.</summary>
    private static BarLine NewLine(BarLine line)
    {
        line.Tag = "new";
        return line;
    }

    /// <summary>The model's menu › This scan: what concerns the scan on show (M13-model).</summary>
    private List<BarLine> ThisScanLines()
    {
        List<BarLine> lines = new();
        Specimen? scan = ScanOnShow;
        bool any = scan != null, own = scan != null && _pack != null && _pack.IsOwn(scan);
        lines.Add(BarLine.Item(BarAbout, "About this scan…", "The scan's whole figures: its size along each direction, its surface area and volume, its pieces and how fine it is", disabled: !any));
        lines.Add(BarLine.Item(BarShowOnMap, "Show it on the whole skeleton", any ? "Show the whole skeleton in the view with this scan's bone chosen, its scans and models listed beside it" : "Show the whole skeleton with the bone of the scan on show chosen", disabled: !any || _pack?.Skeleton == null));
        lines.Add(BarLine.Item(BarUnits, "Units and scale…", "Which units the scan's file was taken to be in, who settled them, and whether its size has been confirmed", disabled: !any));
        int stars = any ? _marks.RatingOf(scan!.Id) : 0;
        lines.Add(BarLine.Row("Rating", "Rate the scan from 1 to 5 stars, for your own use: the bookmarks' groups gather scans by rating", Enumerable.Range(1, ScanMarks.MostStars).Select(star => new BarChoice
        {
            Id = BarRate + star,
            Look = ChoiceLook.Star,
            Text = $"{star} of 5",
            On = star <= stars,
            Disabled = !any,
            Tip = star == stars ? $"Rated {star} of 5: click again to take the rating away (0, with the scan chosen in the bone list)" : $"Rate it {star} of 5 ({star}, with the scan chosen in the bone list)",
        })));
        List<BarChoice> codes = new();
        for (int i = 0; i < _marks.Codes.Count && i < 70; i++)
        {
            ColourCode code = _marks.Codes[i];
            bool has = any && _marks.Has(scan!.Id, code.Id);
            codes.Add(new BarChoice
            {
                Id = BarCode + i, Look = ChoiceLook.Swatch, Colour = Swatches.ColourOf(code.Colour), Text = code.Name, On = has, Disabled = !any,
                Tip = has ? $"Marked \"{code.Name}\": click to take the mark off" : $"Mark the scan with your colour code \"{code.Name}\"",
            });
        }
        if (codes.Count == 0) codes.Add(new BarChoice { Id = BarMakeCode, Text = "Make one…", Tip = "Make a colour code of your own, to mark scans with" });
        lines.Add(BarLine.Row("Colour code", "Your colour codes: a bar of each code's colour shows beside the scan in the list, and the bookmarks' groups gather scans by code. Colour codes… below makes and changes them", codes));
        int learnSteps = any ? LearnStepsOnShow().Count : 0;
        lines.Add(NewLine(BarLine.Item(BarLearn, "Learn this bone", learnSteps > 0
            ? $"Before any testing: a walk round this scan's {learnSteps} marked landmark{(learnSteps == 1 ? "" : "s")}, one at a time, in the Study panel. The bone turns to each and shows it, with its name, its Latin and its note. Nothing is asked and nothing is kept"
            : "A walk round this scan's marked landmarks, one at a time. This scan has none marked yet: mark some from Mark, Landmark checklist", disabled: !LearnReady)));
        lines.Add(BarLine.Item(BarRename, "Rename…", NotReady + "give one of your own scans a new name, with everything that names it taken along", key: "F2", disabled: true, tag: "own"));
        lines.Add(BarLine.Item(BarDetails, "Details and notes…", NotReady + "the scan's title, details and your notes, in your own words, with the collection's kept", disabled: true));
        lines.Add(BarLine.Item(BarAssign, "Assign to a bone…", own ? "Say which bone this scan of yours is, when the app could not tell from its file's name" : "Only your own scans, read from your model folders, can be assigned to a bone", disabled: !own, tag: "own"));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarPicture, "Save a picture of the view…", "A picture of the view as it is, at a size of your choice, on the view's background, white, black or see-through, with a scale bar and a caption with the scan's credit line"));
        lines.Add(BarLine.Item(BarCopyView, "Copy a picture of the view", "Put the view, as it is on the screen, on the clipboard, to paste into a document or a slide (on Windows)"));
        lines.Add(BarLine.Item(BarSheet, "Six views on one sheet…", "The scan's six named views at one scale on one sheet, each named, in parallel projection, with a scale bar and a caption with the scan's credit line"));
        lines.Add(BarLine.Item(BarSaveCopy, "Save a copy with features…", "Save a copy of this model as a .glb file for other 3D programs, with every feature written into it (hidden ones marked hidden) and what is known about the scan: its bone, side, source, credit line, licence, views and units", disabled: _modelPanel.Model == null));
        int landmarkCount = Bones.Core.LandmarkExport.PointsOf(_modelPanel.AllAnnotations()).Count;
        lines.Add(BarLine.Item(BarSaveLandmarks, "Save the points as landmarks…", landmarkCount > 0
            ? $"Save the scan's {landmarkCount} point{(landmarkCount == 1 ? "" : "s")} as landmarks, in millimetres: a markups file that 3D Slicer and SlicerMorph read (.fcsv), or a table (.csv)"
            : "There are no points on this scan yet: the model's menu › Mark › Point adds one", disabled: landmarkCount == 0));
        lines.Add(BarLine.Item(BarSaveOutline, "Save the slice's outline…", CanSaveOutline ? "Save the outline of the slice on show as a file for drawing, CAD and measuring programs: a drawing at true size (SVG), a CAD drawing (DXF) or its points (CSV)" : "Save the outline of a slice: put a slice on the scan first (right-click the bone, Slice through here)", disabled: !CanSaveOutline));
        lines.Add(BarLine.Gap());
        bool ignored = any && _marks.IsIgnored(scan!.Id);
        lines.Add(BarLine.Item(BarIgnore, ignored ? "Stop ignoring it" : "Ignore it", ignored ? "Put it back in the list" : "Set it aside: off the list, nothing deleted. Scans › Show ignored scans lists it again", disabled: !any));
        lines.Add(BarLine.Item(BarRemove, "Remove…", !any ? "Remove the scan on show" : own ? "Remove this scan of yours from the app; you are asked whether to delete its file too"
            : MayRemove(scan!) ? "Take this scan out of the pack, while building content; you are asked first" : "Scans of the collection cannot be removed: Ignore it takes one off the list", disabled: !any || !MayRemove(scan!)));
        return lines;
    }

    /// <summary>The bar's Scans: the whole skeleton, going from scan to scan, and the collection (M13-bar, D-194: Go's scan lines first, with no heading).</summary>
    private List<BarLine> ScansLines()
    {
        bool scans = _pack != null && _pack.Specimens.Any(Listed);
        List<BarLine> lines = new()
        {
            BarLine.Item(BarWholeSkeleton, "The whole skeleton", _pack?.Skeleton != null
                ? "Show the whole skeleton in the view: a map of every bone, a reference model and not bone, to find a bone and open what there is of it" : "The collection has no whole skeleton", key: "Ctrl+0", disabled: _pack?.Skeleton == null),
            BarLine.Gap(),
            BarLine.Item(BarNextScan, "Next scan in the list", "Show the next scan in the bone list, in its order", disabled: !scans),
            BarLine.Item(BarPreviousScan, "Previous scan in the list", "Show the scan before this one in the bone list", disabled: !scans),
            BarLine.Item(BarFindOnShow, "Find the scan on show", "Open the bone list's groups down to the scan on show, and choose it there", disabled: _specimenOnShow == null),
        };
        lines.Add(BarLine.Heading("The collection"));
        if (AuthoringEnabled())
            lines.Add(BarLine.Item(BarImport, "Import a scan…", "Add a scan to the collection: from its page address, or from a file on this computer (while building content)", tag: "content"));
        lines.Add(BarLine.Item(BarFolders, "Model folders…", "Folders on this computer whose scans the app reads in as your own: add, read again or remove them"));
        lines.Add(BarLine.Item(BarCodes, "Colour codes…", "Make, rename, recolour or remove the colour codes you mark scans with"));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Tick(BarShowIgnored, "Show ignored scans", _showIgnored, "List the scans you set aside as ignored, dimmed, so that they can be looked at or brought back. The bone list's right-click has the same"));
        return lines;
    }

    /// <summary>The names of the six views when the scan on show has none yet.</summary>
    private static readonly string[] ViewNamesBeforeSetUp = { "Anterior", "Posterior", "Superior", "Inferior", "Right", "Left" };

    private List<BarLine> ViewLines()
    {
        bool shown = _subject != null;
        List<BarLine> lines = ViewPanelLines();
        lines.AddRange(new[]
        {
            BarLine.Heading("Move round the scan"),
            BarLine.Item(BarFit, "Fit the scan in the view", "Bring the whole model into view, turned as it is", disabled: !shown),
            BarLine.Item(BarZoomBox, _zoomBoxWanted ? "Zoom to a box: drag one now" : "Zoom to a box", "Then drag a box round a part of the model: the view closes in until that part fills it. Escape, or Z again, leaves without zooming", key: "Z", disabled: !shown),
            BarLine.Item(BarCentre, "Centre the scan", "Bring the middle of the scan back to the centre of the view and turn about it, keeping the zoom and the way it is turned", key: "F", disabled: !shown),
            BarLine.Item(BarStart, "Starting view", "Put the view back as it started: orientation, zoom and centre", key: "Home", disabled: !shown),
            BarLine.Heading("Named views"),
        });
        for (int i = 0; i < 6; i++)
        {
            bool ready = !_viewButtons[i].Disabled;
            lines.Add(BarLine.Item(BarNamedView + i, ready ? _viewButtons[i].Text : ViewNamesBeforeSetUp[i],
                ready ? $"Look at the {_viewButtons[i].Text.ToLowerInvariant()} side" : "One of the scan's six named views: they come once the scan's views have been set up (the Set up page)", disabled: !ready));
        }
        lines.Add(BarLine.Heading("Turning"));
        lines.Add(BarLine.Tick(BarSpin, "Spin", _spinButton.ButtonPressed, $"Turn the model on its own, {SpinWords()}, about its middle. The direction is chosen below", disabled: !shown));
        lines.Add(NewLine(BarLine.Tick(BarRock, "Rock", _rockOn, $"Rock the model a little to each side and back, {_studyFile.Settings.RockDegrees}° each way, so that its depth shows. It stops the moment you touch the model and starts again once the view has been still for 2 seconds. How far it rocks, and rocking by itself while you learn, are in Study settings", disabled: !shown)));
        lines.Add(BarLine.Item(BarSpinWay, "Spin's direction…", "Which way Spin turns the model: across at any angle, rolling, or about the scan's own axes", disabled: !shown));
        lines.Add(BarLine.Item(BarResetTurn, "Reset orientation", "Turn the model back to the view it starts in, keeping the zoom", disabled: !shown));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Tick(BarOpenAsLeft, "Open each scan as I left it", _openAsLeft,
            "Each scan opens turned, zoomed and placed as you last left it on this computer, with its surface and slice. Untick for each scan's starting view. Starting view (Home) always goes back; a bookmark always shows its own view"));
        return lines;
    }


    private List<BarLine> DisplayLines()
    {
        List<BarLine> lines = new()
        {
            BarLine.Heading("Panels"),
            BarLine.Tick(BarSkeleton, "Skeleton", SkeletonShown, "The Skeleton panel on the left edge: every bone and tooth by region; choose one to see its scan or its generic model. One panel at a time; the rail at the left edge does the same", key: "Alt+1"),
            BarLine.Tick(BarBookmarks, "Bookmarks", BookmarksShown, "The Bookmarks panel on the left edge, in place of the Skeleton: views of scans kept to come back to, and the groups made for you", key: "Alt+2"),
            BarLine.Tick(BarStudy, "Study", StudyShown, "The Study panel on the left edge, in place of the Skeleton: questions on the scans, your saved sessions and your results. The rail at the left edge does the same", key: "Alt+4"),
            BarLine.Tick(BarRight, "View and measurements", !_rightDock.Collapsed, "The panel on the right edge: what is on now, how the scan is drawn, turning, its measurements, points and notes, about the scan and, for scans you set up, its set-up", key: "Alt+3"),
            BarLine.Item(BarFoldAll, "Fold every panel", "Fold the left panel to its rail and the right one to its edge, leaving the view the width of the window. The rail's words and the strip at the right edge bring them back"),
            BarLine.Heading("On the window"),
            BarLine.Tick(BarDetailsShown, "Details under the title", _detailsShown, "Kind of specimen, source, side and anything awaiting review, under the name of the scan on show"),
            BarLine.Tick(BarBalls, "Gyro and light balls", _ballsShown, "The gyro ball and the light ball at the top right of the view. The keys, the mouse and the menus still turn the model and move the light while they are off"),
            BarLine.Tick(BarTurnButtons, "Turn buttons and Spin", TurningShown, "The Turning part of the right edge: the scan's named views, the buttons that turn the model by quarter and half turns, and Spin"),
            BarLine.Tick(BarHints, "Hints on the view", !_helpFold.Folded, "The lines of help under the view: the mouse, touch, keys and menus. Help › Keys and mouse has them too"),
            BarLine.Tick(BarExplanations, "Explanations in the panels", _modelPanel.ExplanationsShown, "The lines that explain each part of the right edge, under its heading. Their tooltips say the same while they are off"),
            BarLine.Tick(BarTooltips, "Tooltips", _tooltipsOn, TooltipsLineTip),
            BarLine.Heading("Look and feel"),
            BarLine.OneOf(BarStudioDark, "Studio dark", true, "The window's look: dark panels round the view, quiet words, one colour to mark what is chosen. The only look so far"),
            BarLine.Row("Text", "The size of the words in the window, kept on this computer. The rulers' numbers have a size of their own (Rulers and grid options…)",
                TextSize.Steps.Select(s => new BarChoice { Id = BarTextSize + s.Step, Text = s.Text, On = Look.Step == s.Step, Tip = s.Tip }), tag: "new"),
            BarLine.Tick(BarFullScreen, "Full screen", _fullScreen, "The window over the whole screen, with both side panels folded away. F11 or Escape comes back", key: "F11"),
            BarLine.Item(BarWindowBack, "Put the window back as it started", "Open the panels that are open at the start and fold the rest, at their first widths, with everything on the view shown as at the start. "
                + "The scan, how it is drawn, the light, the text size and your scans, bookmarks, colours and ratings are not touched"),
            BarLine.Item(BarPreferences, "Preferences…", "The choices kept on this computer, in one window: how a scan opens, units, tooltips and hints, performance, placing points, and the window's view panels", key: "Ctrl+,"),
        };
        return lines;
    }

    private List<BarLine> MarkLines()
    {
        bool can = _modelPanel.CanAddFeatures, placing = _modelPanel.IsPicking || _modelPanel.IsPainting;
        string none = "There is no scan on show to mark";
        return new List<BarLine>
        {
            BarLine.Heading("Add"),
            BarLine.Item(BarPoint, "Point", can ? "Mark one spot: click it on the model" : none, disabled: !can),
            BarLine.Item(BarLineMark, "Line", can ? "Mark a line that follows the surface: click where it starts, then where it stops" : none, disabled: !can),
            BarLine.Item(BarArea, "Area", can ? "Mark a round area: click its centre, then a spot on its edge" : none, disabled: !can),
            BarLine.Item(BarBrush, "Brush: paint the bone", can ? "Paint an area of any shape onto the model by dragging over it, and unpaint to trim it" : none, disabled: !can),
            BarLine.Item(BarNote, "Note on the bone", NotReady + "a note pinned to a spot on the bone, with simple formatting", disabled: true),
            BarLine.Item(BarChecklist, "Landmark checklist", can ? "The bone's landmarks from the names catalogue, each marked on this scan or still to do, on the right edge: Mark next marks them one after another" : none, disabled: !can),
            NewLine(BarLine.Item(BarFactsPart, "Facts…", can ? "Facts on the right edge: what attaches to the mark chosen, what passes, what it meets, what is felt through the skin, what is at risk if it breaks; with no mark chosen, the bone's" : none, disabled: !can)),
            BarLine.Heading("While placing"),
            BarLine.Tick(BarMagnifier, "Magnifier", _loupeOn, $"While a feature, a measurement or the spots of a slice are being placed, a round window beside the pointer shows the spot under it {Bones.View.Loupe.Strength:0} times closer", key: "M"),
            BarLine.Item(BarFinish, "Finish", placing ? "Finish the feature being placed with the points picked so far" : "Nothing is being placed", key: "Enter", disabled: !placing),
            BarLine.Item(BarUndoPoint, "Undo the last point", placing ? "Take back the last point picked" : "Nothing is being placed", key: "Backspace", disabled: !_modelPanel.IsPicking),
            BarLine.Item(BarCancel, "Cancel", placing ? "Stop placing, keeping nothing of the feature being placed" : "Nothing is being placed", key: "Esc", disabled: !placing),
            BarLine.Heading("On the model"),
            BarLine.Tick(BarNames, "Show names", _modelPanel.ShowNames, "Show each feature's name beside it, joined by a line. Drag a name to move it", disabled: !can),
            NewLine(BarLine.Tick(BarCover, "Cover the names", _cover.On, "Cover the name of every point, line, area and painted area on this scan, on the model and in Points and notes, to check yourself: say a name, click its mark, and see if you were right. A scan opened next starts covered again; nothing is marked or kept", disabled: !can)),
            NewLine(BarLine.Tick(BarAttachments, "Show attachments", _attachmentsOn, can ? "Draw where the muscles and ligaments attach, from the collection's facts and your own: origins red, insertions blue, hatched and named beside the bone. Drawn on the bone, not part of it, and never saved with the scan; an attachment shows where its landmark is marked on this scan" : none, disabled: !can)),
            BarLine.Item(BarShowAll, "Show every feature", "Show every feature on the model", disabled: !can),
            BarLine.Item(BarHideAll, "Hide every feature", "Hide every feature, leaving the bare model", disabled: !can),
        };
    }

    private List<BarLine> MeasureLines()
    {
        bool can = _modelPanel.CanAddFeatures, any = _specimenOnShow != null;
        string none = "There is no scan on show to measure";
        string Tip(string tip) => can ? tip : none;
        List<BarLine> lines = new()
        {
            BarLine.Heading("Lengths"),
            BarLine.Item(BarDistance, "Distance", Tip("Measure straight-line distances: click two or more points. Each step and the overall distance are shown"), disabled: !can, note: "two points, straight"),
            BarLine.Item(BarBoard, "Board: length and breadth", Tip("The scan's length or breadth between two boards, as with an osteometric board: choose the direction next"), disabled: !can, note: "the bone between two boards"),
            BarLine.Item(BarHeightPlane, "Height from a plane", Tip(ModelPanel.HeightChoices[0].Tip), disabled: !can, note: "a plane, then a point"),
            BarLine.Item(BarHeightLine, "Height from a line", Tip(ModelPanel.HeightChoices[1].Tip), disabled: !can, note: "a chord, then its arc"),
            BarLine.Heading("Angles"),
            BarLine.Item(BarAngleCorner, "Angle at a corner", Tip(ModelPanel.AngleChoices[0].Tip), disabled: !can, note: "three points"),
            BarLine.Item(BarAngleLines, "Angle between two lines", Tip(ModelPanel.AngleChoices[1].Tip), disabled: !can, note: "two lines, four points"),
            BarLine.Heading("Fitted shapes"),
        };
        for (int i = 0; i < FitMeasure.Shapes.Length; i++)
            lines.Add(BarLine.Item(BarFitShape + i, FitMeasure.Title(FitMeasure.Shapes[i]), Tip(ModelPanel.FitChoices[i].Tip + ". To fit one to a painted area, right-click the paint"), disabled: !can, note: "points you pick, or paint"));
        lines.Add(BarLine.Heading("Areas"));
        lines.Add(BarLine.Item(BarPolygon, "Polygon: an area", Tip("Measure an area: click three or more points round its outline"), disabled: !can, note: "corners on the surface"));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarTable, "Table of measurements…", any ? "Every feature and measurement of the scan in one table, to copy or save as a file a spreadsheet opens" : none, disabled: !any));
        lines.Add(BarLine.Tick(BarFigures, "Figures on the view", _modelPanel.AllFiguresShown, _modelPanel.HasFiguresToShow ? "Write every measurement's figures on the model, or leave them all off. Each measurement's own right-click does one" : "There is no measurement on this scan yet",
            disabled: !_modelPanel.HasFiguresToShow));
        lines.Add(BarLine.Item(BarCopyFigures, "Copy every figure", any ? "Put every figure on the clipboard, one to a row, in millimetres and degrees, ready to paste into a spreadsheet" : none, disabled: !any));
        bool sectionFigures = _section != null && _outline != null;
        lines.Add(BarLine.Item(BarCopySection, "Copy the slice's figures", sectionFigures ? "Put the figures of the slice on show on the clipboard as text" : "Put a slice on the scan first (right-click the bone, Slice through here)", disabled: !sectionFigures));
        lines.Add(BarLine.Item(BarSaveCsv, "Save as CSV…", any ? "Save every figure, one to a row, as a CSV file in millimetres and degrees, with each point's position, for a spreadsheet or a statistics program" : none, disabled: !any));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.OneOf(BarMillimetres, "Millimetres", Measure.Unit == LengthUnit.Millimetres, "Lengths in millimetres: on the rulers, the grid, the scale bar and every figure"));
        lines.Add(BarLine.OneOf(BarInches, "Inches", Measure.Unit == LengthUnit.Inches, "Lengths in inches: on the rulers, the grid, the scale bar and every figure"));
        lines.Add(BarLine.Item(BarConfirmScale, "Confirm the scale…", any ? "See whether this scan's units are confirmed, confirm or change them, and choose whether the warning shows" : none, disabled: !any));
        ModelScale? scaleNow = any ? ScaleOnShow() : null;
        bool maySettle = scaleNow != null && MaySettleScale();
        bool unconfirm = maySettle && scaleNow!.Confirmed;
        bool reset = maySettle && (scaleNow!.Confirmed || UnitsInFile.ShortName(scaleNow.Units) != UnitsInFile.ShortName(scaleNow.ImportedAs));
        lines.Add(BarLine.Item(BarUnconfirmScale, "Unconfirm the units", !any ? none : unconfirm ? "Take the confirmation of this scan's units back, keeping the units: it counts as unconfirmed again until they are confirmed anew" : !maySettle ? "Only whoever may change this scan can take its units' confirmation back" : "This scan's units are not confirmed", disabled: !unconfirm));
        lines.Add(BarLine.Item(BarResetScale, "Reset the units", !any ? none : reset ? "Put this scan's units back to those it was brought in with, unconfirmed" : !maySettle ? "Only whoever may change this scan can reset its units" : "This scan's units are as it was brought in, and not confirmed", disabled: !reset));
        return lines;
    }

    /// <summary>The bar's Bookmarks (Go renamed, D-194): keeping the view, going from bookmark to bookmark, and finding.</summary>
    private List<BarLine> BookmarksLines()
    {
        bool marks = _bookmarks.Bookmarks.Count > 0;
        List<BarLine> lines = new();
        lines.Add(BarLine.Item(BarBookmarkView, "Bookmark this view", _subject != null ? "Keep the view on show as a bookmark, with any view panels open over it, to come back to it" : "There is nothing on show to bookmark", key: "Ctrl+D", disabled: _subject == null));
        lines.Add(BarLine.Item(BarNextBookmark, "Next bookmark", "Go to the next bookmark in the bookmarks' order", key: "Page Down", disabled: !marks));
        lines.Add(BarLine.Item(BarPreviousBookmark, "Previous bookmark", "Go to the bookmark before", key: "Page Up", disabled: !marks));
        lines.Add(BarLine.Item(BarNumberKeys, "Bookmarks 1 to 9", "Ctrl+1 to Ctrl+9 go to the bookmarks given those keys (a bookmark's right-click gives it one). This line opens the bookmarks", key: "Ctrl+1–9"));
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarFind, "Find…", "Find a bone, a scan, a bookmark or any menu option by typing part of its name, in the box at the right of this bar", key: "Ctrl+F"));
        return lines;
    }

    private List<BarLine> HelpLines() => new()
    {
        NewLine(BarLine.Item(BarTutorial, "Tutorial…", $"Short lessons done in Bones itself, on the scans: each step says what to do and ticks itself when you have done it. {TutorialWords()}")),
        NewLine(BarLine.Item(BarHelpTopics, "Help topics…", "The help in a window of its own, topic by topic, with pictures: what each part of Bones is, what it can show you, when and how to use it. It can stay open while you work")),
        BarLine.Item(BarHelpHere, "Help on this item", "The help on whatever is under the pointer: a button, a menu's line, a part of the window, a mark on the bone. Point at it and press F1", key: "F1"),
        BarLine.Item(BarKeys, "Keys and mouse", "What the mouse, touch and the keys do in the view, in a window of its own"),
        BarLine.Tick(BarTooltips, "Tooltips", _tooltipsOn, TooltipsLineTip),
        BarLine.Gap(),
        BarLine.Item(BarSources, "Sources and licences…", "Where the scans come from, their licences and credit lines, sites to find more, and the type the app uses"),
        BarLine.Item(BarLicence, "Licence and usage…", "How Bones may be used, copied, shared and changed: free for noncommercial use, never to be sold in whole or in part; its authors, and its licence in full"),
        BarLine.Item(BarAboutBones, "About Bones", "The app's name and version, what it is for, and its authors"),
    };

    // ---- The model's menu (M13, M13-model) ---------------------------------------------------

    /// <summary>Where in the window the model's menu was opened.</summary>
    private Vector2 _modelMenuAt;

    /// <summary>
    /// Open the model's menu at a spot in the window: from a right-click on
    /// the model view (with the spot on the bone, if the click was on it), ⋯
    /// Model on the title line, or a long press.
    /// </summary>
    private void OpenModelMenu(Vector2 inWindow, Vector3? onBone = null)
    {
        if (!IsInsideTree()) return;
        _menuPoint = onBone;
        _modelMenuAt = inWindow;
        // The spot is the main view's: its lines act there, not in a view panel (D-227).
        _spotPanel = null;
        _bar.OpenAt(MenuModel, inWindow);
    }

    /// <summary>True while a feature, a measurement, paint or a section's three spots are being placed.</summary>
    private bool PlacingSomething => _modelPanel.IsPicking || _modelPanel.IsPainting || PickingThreePoints;

    /// <summary>
    /// The model's menu: only what concerns the scan on show (D-190, M13).
    /// Its heading is the scan's name. On the bone, what can be done at that
    /// spot and added there; then Mark, Measure, View and This scan, each a
    /// menu beside its line; then Undo and Redo. While something is being
    /// placed, finishing, taking back a point and cancelling come first.
    /// </summary>
    private List<BarLine> ModelLines()
    {
        List<BarLine> lines = new();
        bool shown = _subject != null, any = _specimenOnShow != null;
        if (PlacingSomething)
        {
            bool picking = _modelPanel.IsPicking, painting = _modelPanel.IsPainting;
            lines.Add(BarLine.Heading(PickingThreePoints ? "Placing a slice's three spots" : _modelPanel.PlacingHeading is { Length: > 0 } placing ? placing : "Placing"));
            lines.Add(BarLine.Item(BarFinish, painting ? "Finish painting" : "Finish", picking || painting ? "Finish the feature being placed with the points picked so far" : "A slice through three spots is laid once the third is clicked",
                key: "Enter", disabled: !(picking || painting)));
            lines.Add(BarLine.Item(BarUndoPoint, "Undo the last point", picking ? "Take back the last point picked" : "Nothing to take back: no point is being picked", key: "Backspace", disabled: !picking));
            lines.Add(BarLine.Item(BarCancel, "Cancel", "Stop placing, keeping nothing of what was being placed", key: "Esc"));
            lines.Add(BarLine.Tick(BarMagnifier, "Magnifier", _loupeOn, $"A round window beside the pointer that shows the spot under it {Bones.View.Loupe.Strength:0} times closer, while points are placed", key: "M"));
            lines.Add(BarLine.Gap());
            const string later = "Finish or cancel what is being placed first";
            lines.Add(BarLine.Sub(BarSubMark, MenuMark, "Mark", later, disabled: true));
            lines.Add(BarLine.Sub(BarSubMeasure, MenuMeasure, "Measure", later, disabled: true));
            lines.Add(BarLine.Sub(BarSubView, MenuView, "View", "Moving round the scan while you place: fitting it in, zooming to a box, centring it, its named views and spinning"));
            if (!StudyHidesScan) lines.Add(BarLine.Sub(BarSubThisScan, MenuThisScan, "This scan", later, disabled: true));
            AddRulersAndGrid(lines);
            return lines;
        }
        lines.Add(BarLine.Heading(shown && _titleLabel.Text.Trim().Length > 0 ? _titleLabel.Text.Trim() : "Nothing on show"));
        if (shown && _menuPoint != null) AddSpotLines(lines, inPanel: false);
        string none = "There is no scan on show";
        lines.Add(BarLine.Sub(BarSubMark, MenuMark, "Mark", shown ? "Points, lines, areas and paint; the magnifier while placing; names, showing and hiding every feature" : none, disabled: !shown));
        lines.Add(BarLine.Sub(BarSubMeasure, MenuMeasure, "Measure", shown ? "Lengths, angles, fitted shapes and areas; the table of measurements; copying and saving the figures; units and scale" : none, disabled: !shown));
        lines.Add(BarLine.Sub(BarSubView, MenuView, "View", shown ? "Moving round the scan: fitting it in, zooming to a box, centring it, the starting view, its named views and spinning" : none, disabled: !shown));
        // During a study question the scan is not named: This scan ›, which names it, comes back once it is answered.
        if (!StudyHidesScan) lines.Add(BarLine.Sub(BarSubThisScan, MenuThisScan, "This scan", any ? "The scan on show: its figures, units, rating, colour codes, pictures, saving a copy, ignoring or removing it" : "The sample is not one of the collection's scans", disabled: !any));
        AddRulersAndGrid(lines);
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Item(BarUndo, "Undo", _modelPanel.CanUndo ? $"Undo {_modelPanel.UndoWhat}" : "Nothing to take back yet", key: "Ctrl+Z", disabled: !_modelPanel.CanUndo));
        lines.Add(BarLine.Item(BarRedo, "Redo", _modelPanel.CanRedo ? $"Redo {_modelPanel.RedoWhat}" : "Nothing to do again", key: "Ctrl+Y", disabled: !_modelPanel.CanRedo));
        return lines;
    }

    /// <summary>
    /// What can be done at the spot right-clicked on the bone, and what can
    /// be added there: This spot and Add here, at the top of the model's
    /// menu, and at the top of a view panel's own menu when the right-click
    /// in the panel was on the bone (BN, answer 1, D-227), where
    /// they act in that panel: it turns about the spot and zooms in, the
    /// point and the distance are placed where it sees the bone, and a
    /// section facing the view faces it.
    /// </summary>
    private void AddSpotLines(List<BarLine> lines, bool inPanel, bool otherScan = false)
    {
        lines.Add(BarLine.Heading("This spot"));
        lines.Add(BarLine.Item(BarTurnHere, "Turn about this point", inPanel
            ? "Bring this spot to the centre of this panel and turn the panel about it from now on, until Fit the scan in the panel brings the whole scan back. The main view is not touched"
            : "Bring this spot to the centre of the view and turn the model about it from now on, until you centre the scan again (F)"));
        lines.Add(BarLine.Item(BarZoomHere, "Zoom in here", inPanel
            ? "Bring this spot to the centre of this panel and come in closer to it, turning the panel about it from then on. Fit the scan in the panel goes back to the whole scan; the main view is not touched"
            : "Bring this spot to the centre of the view and come in closer to it, turning about it from then on. View › Centre the scan (F) goes back to the middle"));
        // Another scan in a panel (VP-3a): a section is laid through the scan on show, and marks are placed on it there, so only turning and zooming act here.
        lines.Add(BarLine.Sub(BarSubSection, MenuSectionHere, "Slice through here", otherScan
            ? "A slice is laid through the scan on show; this panel shows another scan. Show it in the main view to cut it"
            : inPanel
            ? "Cut the scan with a plane through this spot, to look inside. The cut shows in every view; a plane facing the view lies flat to this panel"
            : "Cut the scan with a plane through this spot, to look inside", disabled: otherScan));
        if (_colourMap != ColourMap.None && !otherScan)
        {
            (string here, _) = _spotPanel is { } panel && _viewPanels.Contains(panel) ? InPanel(panel, () => MapValueAt(_modelMenuAt)) : MapValueAt(_modelMenuAt);
            if (here.Length > 0)
                lines.Add(BarLine.Item(BarMapHere, (_colourMap == ColourMap.Thickness ? "Thickness " : "Curvature ") + (here.StartsWith("Here: ") ? "here: " + here["Here: ".Length..] : here),
                    "What the colour map on show gives at this spot, as under the pointer on its key", disabled: true));
        }
        bool can = _modelPanel.CanAddFeatures && !otherScan;
        // Another scan's marks are shown in its panel, not placed there (answer, D-229): they are placed with it in the main view.
        string cannot = otherScan
            ? "This panel shows another scan: its points and measurements are placed with it in the main view. Show it, on its right-click in the bone list, to mark it"
            : "Features can be added to a scan from the bone list; the whole skeleton is a map and takes none";
        lines.Add(BarLine.Heading("Add here"));
        lines.Add(BarLine.Item(BarPointHere, "Point", !can ? cannot : inPanel
            ? "Mark this spot with a point, named and coloured like the others: one set for the scan, shown in every view and saved as from the main view"
            : "Mark this spot with a point, named and coloured like the others", disabled: !can));
        lines.Add(BarLine.Item(BarNoteHere, "Note on the bone", NotReady + "a note pinned to this spot on the bone, with simple formatting", disabled: true));
        lines.Add(BarLine.Item(BarDistanceHere, "Distance from here", !can ? cannot : inPanel
            ? "Measure a distance starting at this spot: click the next point, in this panel or in any other view, or more, then Finish"
            : "Measure a distance starting at this spot: click the next point, or more, then Finish", disabled: !can));
        lines.Add(BarLine.Gap());
    }

    /// <summary>The lines of This spot and Add here (and the planes of Section through here), which act where the spot was right-clicked: the main view, or a view panel (D-227).</summary>
    private static bool IsSpotLine(int id) =>
        id is BarTurnHere or BarZoomHere or BarPointHere or BarDistanceHere or SectionHereThreePoints || SectionChoices.Any(c => c.Here == id);

    /// <summary>The eye and turning that This spot's lines move: the view panel the spot was right-clicked in, or the main view's.</summary>
    private Bones.View.OrbitCameraRig SpotRig => _spotPanel is { } panel && _viewPanels.Contains(panel) ? panel.Rig : _rig;

    /// <summary>
    /// The rulers and the grid, switched on and off from the model's menu
    /// (2026-12-02 19:12: always there, whatever is on show or being
    /// placed). Only on and off: how they look stays in Rulers and grid
    /// options… on the right edge's Display part.
    /// </summary>
    private void AddRulersAndGrid(List<BarLine> lines)
    {
        lines.Add(BarLine.Gap());
        lines.Add(BarLine.Tick(BarRulersShown, "Rulers", _rulerSettings.Rulers,
            "Rulers along the top and left of the model view, on or off. How they look (their marks, colour and numbers) is set in Rulers and grid options… on the right edge's Display part"));
        lines.Add(BarLine.Tick(BarGridShown, "Grid", _rulerSettings.Grid,
            "A grid behind the model at the rulers' marks, on or off. How it looks (its colours and strength) is set in Rulers and grid options… on the right edge's Display part"));
        lines.Add(BarLine.Tick(BarTooltips, "Tooltips", _tooltipsOn, TooltipsLineTip));
    }

    /// <summary>Show or hide the rulers or the grid, as the right edge's switches do: their options are left as they are.</summary>
    private void SetRulersOrGrid(bool rulers, bool on)
    {
        if (rulers) _rulerSettings.Rulers = on;
        else _rulerSettings.Grid = on;
        if (_rulersButton != null) _rulersButton.SetPressedNoSignal(_rulerSettings.Rulers);
        if (_gridButton != null) _gridButton.SetPressedNoSignal(_rulerSettings.Grid);
        SaveLayout();
        RefreshStateLine();
    }

    /// <summary>The model's menu › Section through here: the planes through the spot clicked.</summary>
    private List<BarLine> SectionHereLines()
    {
        if (_sectionHere == null)
        {
            _sectionHere = new PopupMenu { Name = "SectionHereLines" };
            AddChild(_sectionHere);
        }
        _sectionHere.Clear(false);
        FillSectionPlanes(_sectionHere, here: true);
        return LinesOf(_sectionHere);
    }

    /// <summary>The lines of a menu written for the older kind of menu, as lines of the window's own menus: the same numbers, words, ticks and tooltips.</summary>
    private static List<BarLine> LinesOf(PopupMenu menu)
    {
        List<BarLine> lines = new();
        for (int i = 0; i < menu.ItemCount; i++)
        {
            if (menu.IsItemSeparator(i))
            {
                lines.Add(BarLine.Gap());
                continue;
            }
            int id = menu.GetItemId(i);
            string text = menu.GetItemText(i), tip = menu.GetItemTooltip(i);
            bool disabled = menu.IsItemDisabled(i);
            lines.Add(!menu.IsItemCheckable(i) ? BarLine.Item(id, text, tip, disabled: disabled)
                : menu.IsItemRadioCheckable(i) ? BarLine.OneOf(id, text, menu.IsItemChecked(i), tip, disabled: disabled)
                : BarLine.Tick(id, text, menu.IsItemChecked(i), tip, disabled: disabled));
        }
        return lines;
    }

    /// <summary>A right-click on a side panel: the window's own menu (Display), at the pointer.</summary>
    private void OpenWindowMenu(Vector2 inWindow) => _bar.OpenAt(MenuDisplay, inWindow);

    /// <summary>Where on the screen a menu of choices opened from a line of the menus goes: at the pointer.</summary>
    private static Vector2 PointerOnScreen => DisplayServer.MouseGetPosition();

    // ---- What the lines do ---------------------------------------------------------------

    private void BarChosen(int id)
    {
        // A line of This spot or Add here chosen on a view panel's menu acts in that panel, seeing the spot with its eye (D-227); never in the main view.
        if (_spotPanel is { } spotPanel && _panelEye == null && IsSpotLine(id))
        {
            // In a panel of another scan only turning and zooming about the spot act; a section and marks are the scan on show's (VP-3a).
            if (_viewPanels.Contains(spotPanel) && (HeldOf(spotPanel) == null || id is BarTurnHere or BarZoomHere)) InPanel(spotPanel, () => BarChosen(id));
            return;
        }
        Specimen? scan = ScanOnShow;
        switch (id)
        {
            // A feature's right-click
            case BarFeatureColour + BarFeatureColourOther:
            {
                string forId = _modelPanel.MenuForId;
                if (_modelPanel.FeatureById(forId) is { } recoloured) OpenColourWindow(AnnotationLayer.ColourOf(recoloured), hex => _modelPanel.RecolourFor(forId, hex));
                break;
            }
            case >= BarFeatureColour and < BarFeatureColour + 20:
                if (id - BarFeatureColour < ModelPanel.Palette.Length) _modelPanel.RecolourFor(_modelPanel.MenuForId, ModelPanel.Palette[id - BarFeatureColour].Hex);
                break;
            case >= BarFeature and < BarFeature + 50: _modelPanel.MenuAction(_modelPanel.MenuForId, id - BarFeature); break;
            case >= BarTableColumn and < BarTableColumn + 10: TableColumnChosen(id - BarTableColumn); break;
            case >= BarToPaper and < BarToPaper + BarToPaperMost: AddMarkToPaper(id - BarToPaper); break;
            case BarToMaking: AddMarkToPaper(-1); break;
            case BarToNewPaper: AddMarkToNewPaper(); break;
            case BarMarkFacts: ShowFactsOf(_modelPanel.MenuForId); break;
            case BarMarkAddFact: AddFactAboutMark(_modelPanel.MenuForId, collection: false); break;
            case BarMarkAddCollectionFact: AddFactAboutMark(_modelPanel.MenuForId, collection: true); break;
            // The model's menu: this spot, and adding there
            case BarTurnHere: if (_menuPoint is { } turnAt) SpotRig.SetPivot(turnAt); break;
            case BarZoomHere: if (_menuPoint is { } zoomAt) SpotRig.ZoomTo(zoomAt, 0.5f); break;
            // The spot is taken again from where the menu was opened (the view cannot move while it is open), in the model's own coordinates as a click places it;
            // in a view panel, with the panel's eye (this runs inside InPanel then).
            case BarPointHere or BarDistanceHere when _menuPoint != null && _modelPanel.CanAddFeatures && TryPickSurface(_modelMenuAt, out Vector3 addAt, out Vector3 addNormal):
                _modelPanel.StartPicking(id == BarPointHere ? AnnotationKind.Point : AnnotationKind.Distance);
                _modelPanel.Picked(addAt, addNormal);
                break;
            // A section through the spot clicked (the older menus' numbers)
            case >= DisplayFirst and <= DisplayLast: DisplayChosen(id); break;
            // Scan
            case BarAbout: OpenAboutScan(); break;
            case BarUnits or BarConfirmScale: if (scan != null) OpenScaleWindow(); break;
            case BarUnconfirmScale: UnconfirmScale(resetUnits: false); break;
            case BarResetScale: UnconfirmScale(resetUnits: true); break;
            case > BarRate and <= BarRate + ScanMarks.MostStars:
                if (scan != null) RateScan(scan.Id, _marks.RatingOf(scan.Id) == id - BarRate ? 0 : id - BarRate);
                break;
            case >= BarCode and < BarCode + 70 when scan != null && id - BarCode < _marks.Codes.Count:
                string code = _marks.Codes[id - BarCode].Id;
                if (_marks.Assign(scan.Id, code, !_marks.Has(scan.Id, code))) MarksChanged();
                break;
            case BarMakeCode or BarCodes: OpenColourCodes(); break;
            case BarAssign: if (scan != null) OpenAssignFor(scan); break;
            case BarSaveCopy: if (_modelPanel.Model != null) AskWhereToExport(); break;
            case BarPicture: OpenPictureWindow(sheet: false); break;
            case BarSheet: OpenPictureWindow(sheet: true); break;
            case BarCopyView: _ = CopyViewToClipboard(); break;
            case BarSaveOutline: if (CanSaveOutline) AskWhereToSaveOutline(); break;
            case BarSaveLandmarks: AskWhereToSaveLandmarks(); break;
            case BarIgnore: if (scan != null) SetIgnored(scan.Id, !_marks.IsIgnored(scan.Id)); break;
            case BarRemove: if (scan != null && MayRemove(scan)) AskToRemoveScan(scan.Id); break;
            case BarImport: OpenImportWizard(); break;
            case BarFolders: OpenModelFolders(); break;
            // View
            case BarFit: _rig.Fit(); break;
            case BarZoomBox: if (_subject != null) SetZoomBox(!_zoomBoxWanted); break;
            case BarCentre: _rig.CentreTheScan(); break;
            case BarStart: _rig.ResetView(); break;
            case >= BarNamedView and < BarNamedView + 6: if (!_viewButtons[id - BarNamedView].Disabled) LookAtEnd(id - BarNamedView); break;
            case BarSpin: if (_subject != null) _spinButton.ButtonPressed = !_spinButton.ButtonPressed; break;
            case BarRock: if (_subject != null) SetRock(!_rockOn); break;
            case BarLearn: StartLearn(); break;
            case BarSpinWay: OpenSpinMenu(PointerOnScreen); break;
            case BarResetTurn: _rig.ResetOrientation(); break;
            case BarOpenAsLeft: _openAsLeft = !_openAsLeft; SaveLayout(); break;
            // View panels (P1)
            case >= BarPanelFirst and <= BarPanelLast: ViewPanelChosen(id); break;
            case BarSideBySide: OpenSidePick(); break;
            case BarEndSideBySide: EndSideBySide(); break;
            // Display
            case BarSkeleton: SetSkeletonShown(!SkeletonShown); break;
            case BarBookmarks: SetBookmarksShown(!BookmarksShown); break;
            case BarStudy: SetStudyShown(!StudyShown); break;
            case BarRight: _rightDock.Collapsed = !_rightDock.Collapsed; WindowChanged(); break;
            case BarFoldAll: _leftDock.Collapsed = true; _rightDock.Collapsed = true; WindowChanged(); break;
            case BarDetailsShown: SetDetailsShown(!_detailsShown); WindowChanged(); break;
            case BarBalls: SetBallsShown(!_ballsShown); WindowChanged(); break;
            case BarTurnButtons: SetTurningShown(!TurningShown); WindowChanged(); break;
            case BarHints: _helpFold.Folded = !_helpFold.Folded; WindowChanged(); break;
            case BarStudioDark: break;
            case >= BarTextSize - 1 and <= BarTextSize + 1: SetTextSize(id - BarTextSize); break;
            case BarFullScreen: SetFullScreen(!_fullScreen); break;
            case BarWindowBack: PutTheWindowBack(); break;
            case BarPreferences: OpenPreferences(); break;
            // Mark
            case BarPoint: _modelPanel.StartPicking(AnnotationKind.Point); break;
            case BarLineMark: _modelPanel.StartPicking(AnnotationKind.Line); break;
            case BarArea: _modelPanel.StartPicking(AnnotationKind.Area); break;
            case BarBrush: _modelPanel.StartPicking(AnnotationKind.Brush); break;
            case BarChecklist: ShowChecklist(); break;
            case BarMagnifier or BarMagnifierToo: SetLoupe(!_loupeOn); break;
            case BarRulersShown: SetRulersOrGrid(true, !_rulerSettings.Rulers); break;
            case BarGridShown: SetRulersOrGrid(false, !_rulerSettings.Grid); break;
            case BarFinish:
                if (_modelPanel.IsPainting) _modelPanel.StopPainting();
                else _modelPanel.FinishPicking();
                break;
            case BarUndoPoint: _modelPanel.UndoPoint(); break;
            case BarCancel:
                if (PickingThreePoints) CancelThreePoints();
                else if (_modelPanel.IsPainting) _modelPanel.StopPainting();
                else _modelPanel.CancelPicking();
                break;
            case BarNames: _modelPanel.SetShowNames(!_modelPanel.ShowNames); break;
            case BarCover: SetCover(!_cover.On); break;
            case BarAttachments: SetAttachments(!_attachmentsOn); break;
            case BarFactsPart: ShowFactsPart(); break;
            case BarShowAll: _modelPanel.SetAllShown(true); break;
            case BarHideAll: _modelPanel.SetAllShown(false); break;
            case BarUndo: _modelPanel.Undo(); break;
            case BarRedo: _modelPanel.Redo(); break;
            // Measure
            case BarDistance: _modelPanel.StartPicking(AnnotationKind.Distance); break;
            case BarBoard: _modelPanel.OpenBoardMenuAt(PointerOnScreen); break;
            case BarHeightPlane: _modelPanel.WantHeight(HeightMeasure.Plane); break;
            case BarHeightLine: _modelPanel.WantHeight(HeightMeasure.Line); break;
            case BarAngleCorner: _modelPanel.WantAngle(lines: false); break;
            case BarAngleLines: _modelPanel.WantAngle(lines: true); break;
            case >= BarFitShape and < BarFitShape + 4: _modelPanel.WantFit(FitMeasure.Shapes[id - BarFitShape]); break;
            case BarPolygon: _modelPanel.StartPicking(AnnotationKind.Polygon); break;
            case BarTable: OpenMeasurementTable(); break;
            case BarFigures: _modelPanel.SetAllFigures(!_modelPanel.AllFiguresShown); break;
            case BarCopyFigures: if (_specimenOnShow != null) CopyFigures(); break;
            case BarCopySection: if (_section != null && _outline != null) MenuChosen(SectionCopy); break;
            case BarSaveCsv: AskWhereToSaveTable(); break;
            case BarMillimetres: SetUnits(LengthUnit.Millimetres); break;
            case BarInches: SetUnits(LengthUnit.Inches); break;
            case BarExplanations: _modelPanel.ExplanationsShown = !_modelPanel.ExplanationsShown; WindowChanged(); break;
            case BarTooltips: SetTooltipsShown(!_tooltipsOn); break;
            case BarShowIgnored: SetShowIgnored(!_showIgnored); break;
            // Scans and Bookmarks
            case BarNextScan: GoToNeighbourScan(forward: true); break;
            case BarPreviousScan: GoToNeighbourScan(forward: false); break;
            case BarFindOnShow: if (_specimenOnShow != null) SelectInList(_specimenOnShow.Id); break;
            case BarWholeSkeleton: ShowWholeSkeleton(); break;
            case BarShowOnMap: if (_specimenOnShow != null) ShowWholeSkeleton(_specimenOnShow.Bone); break;
            case BarBookmarkView: AddBookmark(); break;
            case BarNextBookmark: GoToNeighbourBookmark(forward: true); break;
            case BarPreviousBookmark: GoToNeighbourBookmark(forward: false); break;
            case BarNumberKeys: SetBookmarksShown(true); break;
            case BarFind: _bar.FocusFind(); break;
            // Help
            case BarTutorial: OpenTutorial(); break;
            case BarHelpTopics: OpenHelp(); break;
            // Chosen with the mouse, the pointer is on the menu itself: the topic then says how F1 is used.
            case BarHelpHere: OpenHelpHere(); break;
            case BarKeys: OpenKeysWindow(); break;
            case BarSources: OpenSources(); break;
            case BarLicence: OpenLicence(); break;
            case BarAboutBones: OpenAboutBones(); break;
        }
    }

    /// <summary>A panel or a part of the window was shown or hidden from the bar: keep it, and bring the right-click menu's ticks into step.</summary>
    private void WindowChanged()
    {
        SaveLayout();
        RefreshViewTicks();
    }

    /// <summary>Open the Skeleton panel on the left edge (Display › Skeleton, Alt+1, the rail), or fold it to the rail.</summary>
    private void SetSkeletonShown(bool shown)
    {
        SetLeftShown(LeftSkeleton, shown);
        WindowChanged();
    }

    /// <summary>Open the Bookmarks panel on the left edge (Display › Bookmarks, Alt+2, the rail), or fold it to the rail.</summary>
    private void SetBookmarksShown(bool shown)
    {
        SetLeftShown(LeftBookmarks, shown);
        WindowChanged();
    }

    /// <summary>Open the Study panel on the left edge (Display › Study, Alt+4, the rail), or fold it to the rail.</summary>
    private void SetStudyShown(bool shown)
    {
        SetLeftShown(LeftStudy, shown);
        WindowChanged();
    }

    private void SetBallsShown(bool shown)
    {
        _ballsShown = shown;
        if (_ballsRow != null) _ballsRow.Visible = shown;
    }

    /// <summary>
    /// Display › Put the window back as it started: the panels and the parts
    /// of the window as they start, at their first sizes. How the scan is
    /// drawn, the light, the camera, the rulers and grid, the units, the text
    /// size and everything the person has made are left as they are.
    /// </summary>
    private void PutTheWindowBack()
    {
        // The table gives the right edge back first, so that its width and the left panel are put back from where they were.
        if (_tableWindow != null) CloseTable();
        _tableAsWindow = _tableGrouped = false;
        _tableColumnsOff.Clear();
        if (_tableWindow != null) SetTableColumns();
        _layoutLoading = true;
        if (_fullScreen) SetFullScreen(false);
        _leftDock.Width = DefaultLeftWidth;
        _rightDock.Width = DefaultRightWidth;
        _bookmarksPanel.OpenAutoGroups = "";
        _listOpen.Clear();
        foreach (ViewPart part in _viewParts.Where(p => p.Name is not ("Rulers" or "Grid")))
            if (part.Shown() != part.StartsShown) part.Set(part.StartsShown);
        SetBallsShown(true);
        StartLeftAsStarted();
        PutRightPartsBack();
        _layoutLoading = false;
        ListAsStarted();
        WindowChanged();
        LessonSaw("window as started");
    }

    // ---- Keys --------------------------------------------------------------------------

    /// <summary>The bar's own keys: Ctrl+F for the find box, Alt+1 to Alt+4 for the panels.</summary>
    private bool BarKey(InputEventKey key)
    {
        bool control = key.IsCommandOrControlPressed();
        if (control && !key.AltPressed && !key.ShiftPressed && key.Keycode == Key.F)
        {
            _bar.FocusFind();
            return true;
        }
        // Scans › The whole skeleton (G4).
        if (control && !key.AltPressed && !key.ShiftPressed && key.Keycode is Key.Key0 or Key.Kp0)
            return ShowWholeSkeleton();
        // Display › Preferences… (VP-5).
        if (control && !key.AltPressed && !key.ShiftPressed && key.Keycode == Key.Comma)
        {
            OpenPreferences();
            return true;
        }
        if (key.AltPressed && !control && !key.ShiftPressed)
            switch (key.Keycode)
            {
                case Key.Key1: SetSkeletonShown(!SkeletonShown); return true;
                case Key.Key2: SetBookmarksShown(!BookmarksShown); return true;
                case Key.Key3: _rightDock.Collapsed = !_rightDock.Collapsed; WindowChanged(); return true;
                case Key.Key4: SetStudyShown(!StudyShown); return true;
            }
        return false;
    }

    // ---- Text size --------------------------------------------------------------------

    /// <summary>Display › Text: make the window's words smaller or larger. Kept on this computer.</summary>
    private bool SetTextSize(int step)
    {
        if (!Look.SetStep(GetTree().Root, step)) return false;
        GiveEveryTickItsLook();
        SaveLayout();
        return true;
    }

    /// <summary>The text size kept on this computer, read before anything is built, so that every part starts at it.</summary>
    private static int KeptTextSize()
    {
        if (!LayoutIsKept) return TextSize.AsStarted;
        ConfigFile file = new();
        return file.Load(LayoutFile) == Error.Ok ? TextSize.Valid(file.GetValue("window", "text_size", TextSize.AsStarted).AsInt32()) : TextSize.AsStarted;
    }

    // ---- The find box ----------------------------------------------------------------------

    private List<Found> _found = new();

    /// <summary>Everything the find box can find: every bone (with its everyday names), every scan listed (with its source), every bookmark (with its scan).</summary>
    private List<FindEntry> FindEntries()
    {
        List<FindEntry> entries = new();
        if (_pack != null)
        {
            foreach (Bone bone in _pack.Bones)
                entries.Add(new FindEntry(FoundKind.Bone, bone.Id, _pack.BoneDisplayName(bone), string.Join(' ', _pack.EverydayNames(bone)) + " " + _pack.StandardDisplayName(bone)));
            foreach (Specimen scan in _pack.Specimens.Where(Listed))
                entries.Add(new FindEntry(FoundKind.Scan, scan.Id, ScanListName(scan), SourceOf(scan)));
        }
        foreach (Bookmark mark in _bookmarks.Bookmarks)
        {
            Specimen? scan = ScanById(mark.Scan);
            entries.Add(new FindEntry(FoundKind.Bookmark, mark.Id, mark.Name.Length > 0 ? mark.Name : "(no name)", scan != null ? ScanListName(scan) : ""));
        }
        return entries;
    }

    // ---- Menu options in the find box (2026-12-10) ------------------------------------

    /// <summary>A menu option the find box can find: what choosing it does, whether it can be chosen now, and its tooltip.</summary>
    private sealed record MenuOption(System.Action Do, bool Disabled, string Tip, string Name = "", string Key = "");

    private readonly Dictionary<string, MenuOption> _menuOptions = new();

    /// <summary>
    /// Every option of every menu, as the menus stand now: the bar's four, the
    /// model's menu with Mark, Measure, View and This scan, and the Display
    /// choices of the right edge (surface, relief, light, slice, colour map…).
    /// Each is named by its path ("Display › Tooltips"), and found by the
    /// words of its tooltip too.
    /// </summary>
    private List<FindEntry> MenuFindEntries()
    {
        _menuOptions.Clear();
        List<FindEntry> entries = new();
        void Add(string key, string name, string tip, bool disabled, System.Action act, string builtInKey = "")
        {
            if (name.Trim().Length == 0 || _menuOptions.ContainsKey(key)) return;
            _menuOptions[key] = new MenuOption(act, disabled, tip, name, builtInKey);
            entries.Add(new FindEntry(FoundKind.Menu, key, name, tip));
        }
        void Lines(string path, List<BarLine> lines, int depth)
        {
            foreach (BarLine line in lines)
            {
                switch (line.Kind)
                {
                    case LineKind.Heading or LineKind.Gap:
                        break;
                    case LineKind.Choices:
                        foreach (BarChoice choice in line.Choices)
                        {
                            int choiceId = choice.Id;
                            string word = choice.Text.Length > 0 ? choice.Text : choice.Tip;
                            Add("bar:" + choiceId, $"{path} › {line.Text}: {word}", line.Tip + " " + choice.Tip, choice.Disabled, () => BarChosen(choiceId));
                        }
                        break;
                    case LineKind.Sub:
                        if (depth < 3 && line.SubMenu >= 0 && !line.Disabled) Lines($"{path} › {line.Text}", _bar.LinesNow(line.SubMenu), depth + 1);
                        break;
                    default:
                        if (line.Id < 0) break;
                        int id = line.Id;
                        Add("bar:" + id, $"{path} › {line.Text}", line.Tip, line.Disabled, () => BarChosen(id), line.Key);
                        break;
                }
            }
        }
        string[] titles = { "Scans", "Bookmarks", "Display", "Help" };
        for (int menu = 0; menu < BarMenus; menu++) Lines(titles[menu], _bar.LinesNow(menu), 0);
        Lines("Model", _bar.LinesNow(MenuModel), 0);
        // The right edge's Display choices, as its older menus hold them.
        void Popup(string path, PopupMenu menu, int depth)
        {
            for (int i = 0; i < menu.ItemCount; i++)
            {
                if (menu.IsItemSeparator(i)) continue;
                string text = menu.GetItemText(i).Trim();
                if (menu.GetItemSubmenuNode(i) is { } sub)
                {
                    if (depth < 3) Popup($"{path} › {text}", sub, depth + 1);
                    continue;
                }
                int id = menu.GetItemId(i);
                Add("display:" + id, $"{path} › {text}", menu.GetItemTooltip(i), menu.IsItemDisabled(i), () => { DisplayChosen(id); RefreshDisplayMenus(); });
            }
        }
        if (_displayMenus.Count > 0 && _specimenOnShow != null) Popup("Scan display", _displayMenus[0].Menu, 0);
        return entries;
    }

    private void FindTyped(string typed)
    {
        // Bones, scans and bookmarks first, as before; menu options take the room that is left.
        _found = Finding.Search(typed, FindEntries());
        List<Found> options = Finding.Search(typed, MenuFindEntries(), most: 10);
        _found.AddRange(options.Take(System.Math.Max(4, 14 - _found.Count)));
        string Tip(Found found) => found.Kind switch
        {
            FoundKind.Menu when _menuOptions.TryGetValue(found.Id, out MenuOption? option) =>
                (option.Disabled ? "Not available now. " : "Choose this menu option. ") + option.Tip,
            FoundKind.Bone => _pack?.SpecimensOf(found.Id).Any(Listed) == true ? "Show this bone's scan, and choose it in the bone list"
                : _pack?.Skeleton != null ? "Show the whole skeleton with this bone chosen, its card beside it (it has no scan or model yet)"
                : "Choose this bone in the bone list (it has no scan or model yet)",
            FoundKind.Scan => "Show this scan, and choose it in the bone list",
            _ => "Go to this bookmark",
        };
        _bar.ShowFound(_found.Select(f => (f.Name, Finding.KindWord(f.Kind), Tip(f))).ToList(), typed.Trim().Length > 0 ? "Nothing found by that name" : "");
    }

    private void FoundChosen(int at)
    {
        if (at < 0 || at >= _found.Count) return;
        Found found = _found[at];
        LessonSaw("found by typing");
        switch (found.Kind)
        {
            case FoundKind.Menu:
                if (!_menuOptions.TryGetValue(found.Id, out MenuOption? option)) break;
                // An option that cannot be chosen now says why, as its tooltip does in its menu.
                if (option.Disabled) Notice($"{found.Name} is not available now.\n\n{option.Tip}");
                else Later(option.Do);
                break;
            case FoundKind.Scan:
                SelectInList(found.Id);
                break;
            case FoundKind.Bookmark:
                SetBookmarksShown(true);
                GoToBookmark(found.Id);
                break;
            default:
                ChooseBone(found.Id);
                break;
        }
    }

    /// <summary>
    /// A bone found: its scan is shown if it has one (as before G4); a bone with
    /// no scan opens the whole skeleton with it chosen and its card beside it
    /// (G4-where, D-266's reading a); with no whole skeleton in the collection,
    /// its row in the bone list is chosen.
    /// </summary>
    private void ChooseBone(string boneId)
    {
        if (_pack?.SpecimensOf(boneId).FirstOrDefault(Listed) is { } scan)
        {
            SelectInList(scan.Id);
            return;
        }
        if (_pack?.Skeleton != null && _pack.BoneById(boneId) != null && ShowWholeSkeleton(boneId)) return;
        if (RowWith(boneId) is not { } row) return;
        SetSkeletonShown(true);
        for (TreeItem? parent = row.GetParent(); parent != null; parent = parent.GetParent()) parent.Collapsed = false;
        row.Select(0);
        _tree.ScrollToItem(row);
    }

    // ---- Help's windows: keys and mouse, and about the app ---------------------------------

    /// <summary>What the mouse, touch and keys do: the lines of help under the view, and Help › Keys and mouse.</summary>
    private const string KeysAndMouse =
        "Mouse: drag to rotate, right-drag to slide, wheel to zoom; right-click the view for the model's menu.\n"
        + "Touch: one finger rotates; two fingers slide, pinch and twist.\n"
        + "Keys: arrows rotate (Shift slides), + and - zoom, Q and E roll, F centres the scan, Home resets.\n"
        + "Gyro ball: drag to turn, round its ring to roll, click the ring to flip, press an end to face it.\n"
        + "Light: drag the sun mark, or Alt-drag on the model; brightness is set under it; double-click resets.\n"
        + "Features: drag a name to move it; right-click one, or its name, for more. Slices: drag an edge to size.\n"
        + "Menus: right-click the view (or ⋯ Model) for the scan's, the bar for the app's; Ctrl+F finds.\n"
        + "Display: O, perspective or parallel; W, the triangles; Z then a drag, zoom to a box; F11, full screen.";

    private AcceptDialog? _keysWindow, _aboutBones;

    private void OpenKeysWindow()
    {
        if (_keysWindow == null)
        {
            _keysWindow = new AcceptDialog { Name = "KeysAndMouse", Title = "Keys and mouse", OkButtonText = "Close", MinSize = new Vector2I(760, 0), Exclusive = false };
            Label text = new() { Text = KeysAndMouse.Replace("\n", "\n\n"), AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(720f, 0f) };
            Look.FontSize(text, 15);
            _keysWindow.AddChild(text);
            _keysWindow.GetOkButton().TooltipText = Bones.Ui.Tips.Text("Close this window");
            AddChild(_keysWindow);
        }
        _keysWindow.PopupCentered();
    }

    /// <summary>The words of About Bones: the app, its original authors always first, the contributing authors beneath them, and its licence in a line.</summary>
    private string AboutBonesText()
    {
        string version = ProjectSettings.GetSetting("application/config/version", "").AsString();
        System.Text.StringBuilder text = new();
        text.Append($"{ProjectSettings.GetSetting("application/config/name", "Bones").AsString()}{(version.Length > 0 ? ", version " + version : "")}\n\n");
        text.Append("For learning the human skeleton in 3D: BodyParts3D's generic models of the bones and teeth, and real scans of real bone beside them. Inspect every bone, mark and measure it, and study it.\n\n");
        text.Append("Original authors\n").Append(Authorship.OriginalAuthors).Append("\n\n");
        IReadOnlyList<string> contributors = Authorship.ContributingAuthors(ContributorsText());
        if (contributors.Count > 0) text.Append("Contributing authors\n").Append(string.Join("\n", contributors)).Append("\n\n");
        text.Append(Authorship.CopyrightLine).Append("\n");
        text.Append("Free to use, copy, share and change for noncommercial purposes; it may not be sold, in whole or in part. Help › Licence and usage… has the terms.\n\n");
        text.Append("Every scan of the collection is credited, with its licence, under Help › Sources and licences….");
        return text.ToString();
    }

    private void OpenAboutBones()
    {
        if (_aboutBones == null)
        {
            _aboutBones = new AcceptDialog { Name = "AboutBones", Title = "About Bones", OkButtonText = "Close", MinSize = new Vector2I(560, 0), Exclusive = false };
            Label text = new() { Name = "Words", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(520f, 0f) };
            Look.FontSize(text, 15);
            _aboutBones.AddChild(text);
            _aboutBones.GetOkButton().TooltipText = Bones.Ui.Tips.Text("Close this window");
            AddChild(_aboutBones);
        }
        _aboutBones.GetNode<Label>("Words").Text = AboutBonesText();
        _aboutBones.PopupCentered();
    }

    // ---- For the inventory --------------------------------------------------------------

    /// <summary>The bar's menus as the inventory writes them: each line's words, number, key, tick and tooltip.</summary>
    private void WriteBarInventory(System.Text.StringBuilder text)
    {
        _bar.FillAll();
        for (int menu = 0; menu < _bar.MenuCount; menu++)
        {
            text.AppendLine();
            string where = menu == _featureMenu ? "a feature's right-click, as the feature then chosen has it" : menu == _columnsMenu ? "the table of measurements' Columns…"
                : menu == _toPaperMenu ? "a feature's right-click › Add to a paper, as the feature then chosen has it"
                : menu == MenuModel ? "the model's menu: a right-click on the model view, ⋯ Model on the title line, or a long press; as it stands now"
                : menu == MenuSectionHere ? "the model's menu › Slice through here, on the bone" : $"the model's menu › {_bar.TitleOf(menu)}";
            text.AppendLine(_bar.IsPopup(menu) ? $"## POP-UP MENU {_bar.TitleOf(menu)} (no title; opened where it is asked for: {where})" : $"## BAR MENU {_bar.TitleOf(menu)}");
            foreach (BarLine line in _bar.LinesOf(menu))
            {
                string tip = line.Tip.Replace("\n", " ");
                switch (line.Kind)
                {
                    case LineKind.Heading: text.AppendLine($"- ---- {line.Text}"); break;
                    case LineKind.Gap: text.AppendLine("- ----"); break;
                    case LineKind.Choices:
                        text.AppendLine($"- {line.Text} (one click each){(line.Tag.Length > 0 ? " [" + line.Tag + "]" : "")} | tip: {tip}");
                        foreach (BarChoice choice in line.Choices)
                            text.AppendLine($"  - {(choice.On ? "(o) " : "( ) ")}{choice.Text} | id {choice.Id} | {(choice.Disabled ? "disabled | " : "")}tip: {choice.Tip.Replace("\n", " ")}");
                        break;
                    case LineKind.Sub:
                        text.AppendLine($"- {line.Text} › (opens {_bar.TitleOf(line.SubMenu)}) | id {line.Id} | {(line.Disabled ? "disabled | " : "")}tip: {tip}");
                        break;
                    default:
                        string tick = line.Kind == LineKind.Tick ? (line.On ? "[x] " : "[ ] ") : line.Kind == LineKind.OneOf ? (line.On ? "(o) " : "( ) ") : "";
                        text.AppendLine($"- {tick}{line.Text}{(line.Tag.Length > 0 ? " [" + line.Tag + "]" : "")} | id {line.Id} | key {line.Key} | {(line.Disabled ? "disabled | " : "")}tip: {tip}");
                        break;
                }
            }
        }
    }

    /// <summary>
    /// A feature's right-click (M12-chosen): its name as the heading, going to
    /// it, what it shows, renaming it and its note, its colour as one row of
    /// the palette's colours, its place, its figures, hiding and deleting it.
    /// </summary>
    private List<BarLine> FeatureLines()
    {
        List<BarLine> lines = new();
        string id = _modelPanel.MenuForId;
        Annotation? feature = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == id);
        if (feature == null) return lines;
        lines.Add(BarLine.Heading(feature.Name.Trim().Length > 0 ? feature.Name.Trim() : "(no name yet)"));
        List<(int Id, string Text, bool Available)> items = _modelPanel.MenuFor(id);
        bool editable = items.Any(m => m.Id == ModelPanel.MenuDelete);
        foreach ((int action, string text, bool available) in items)
        {
            // Facts… and Add a fact… (S7-facts), then Add to a paper (S5-files): after the measurements, before hiding.
            if (action == ModelPanel.MenuShowHide && MarkFactLines(feature) is { Count: > 0 } factLines)
            {
                lines.Add(BarLine.Gap());
                lines.AddRange(factLines);
            }
            if (action == ModelPanel.MenuShowHide && ToPaperLine(feature) is { } toPaper) lines.Add(toPaper);
            if (action is ModelPanel.MenuCopy or ModelPanel.MenuShowHide) lines.Add(BarLine.Gap());
            string tip = _modelPanel.MenuTipFor(id, action);
            lines.Add(action is ModelPanel.MenuFigures or ModelPanel.MenuStudy
                ? BarLine.Tick(BarFeature + action, text, _modelPanel.MenuTicked(id, action), tip, disabled: !available)
                : BarLine.Item(BarFeature + action, text, tip, key: ModelPanel.MenuKey(action), disabled: !available,
                    note: action == ModelPanel.MenuGoTo ? "turns it to face you" : ""));
            // The colours come as one row, after the note.
            if (action == ModelPanel.MenuNotes && editable)
            {
                Color now = AnnotationLayer.ColourOf(feature);
                lines.Add(BarLine.Row("Colour", "The feature's colour on the model and in the list",
                    ModelPanel.Palette.Select((p, i) => new BarChoice
                    {
                        Id = BarFeatureColour + i,
                        Text = p.Name,
                        Look = ChoiceLook.Swatch,
                        Colour = new Color(p.Hex),
                        On = string.Equals(feature.Colour, p.Hex, System.StringComparison.OrdinalIgnoreCase) || (feature.Colour.Length == 0 && now.IsEqualApprox(new Color(p.Hex))),
                        Tip = p.Name,
                    }).Append(new BarChoice { Id = BarFeatureColour + BarFeatureColourOther, Text = "Other…", Tip = "Open the colour palette to choose any colour at all" })));
            }
        }
        return lines;
    }
}
