// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// The help (R-61, page M11): the window of its topics (ui/HelpWindow.cs),
/// Help › Help topics… and Tutorial…, F1 on whatever is under the pointer
/// (a menu's line, a button, a part of the window, a window of the app's
/// own, a mark on the bone), and "F1 for more" at the end of a tooltip,
/// which Preferences › Tooltips and help switches. What each thing's topic
/// is, is said here in one place; the self-test walks every control and
/// every menu line and fails on any that leads to none.
/// </summary>
public partial class Main
{
    private HelpWindow? _helpWindow;
    private HelpBook? _helpBook;
    /// <summary>End tooltips with "F1 for more" (on as Bones starts). Kept with the preferences.</summary>
    private bool _helpHintOn = true;
    private readonly Dictionary<string, Texture2D?> _helpPictures = new();

    // ---- What the help holds --------------------------------------------------------------------

    /// <summary>Where the help is read from: the app itself, or the folder "--helpfolder=" names, for trying a topic.</summary>
    private static string HelpBase() =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--helpfolder="))?["--helpfolder=".Length..].TrimEnd('/', '\\') ?? "res://help";

    /// <summary>
    /// The topics and the lessons, read once, through the engine's own files:
    /// in the app a student has, the help is inside the program, not in a folder.
    /// </summary>
    private HelpBook Help => _helpBook ??= ReadHelp(HelpBase());

    private static HelpBook ReadHelp(string from)
    {
        HelpBook book = new();
        static string TextOf(string path) => FileAccess.FileExists(path) ? FileAccess.GetFileAsString(path) : "";
        book.TopicGroups = HelpContents.Read(TextOf($"{from}/{HelpContents.FileName}"), out List<string> problems);
        book.Problems.AddRange(problems);
        foreach (string id in book.TopicGroups.SelectMany(g => g.Ids))
            if (TextOf($"{from}/{id}.md") is { Length: > 0 } text) book.Topics.Add(HelpTopics.Read(id, text));
            else book.Problems.Add($"the topic \"{id}\" is not there");
        book.LessonGroups = HelpContents.Read(TextOf($"{from}/{Lessons.Folder}/{HelpContents.FileName}"), out problems);
        book.Problems.AddRange(problems);
        foreach (string id in book.LessonGroups.SelectMany(g => g.Ids))
            if (TextOf($"{from}/{Lessons.Folder}/{id}.md") is { Length: > 0 } text) book.Lessons.Add(Lessons.ReadLesson(id, text));
            else book.Problems.Add($"the lesson \"{id}\" is not there");
        book.Problems.AddRange(HelpTopics.ProblemsAcross(book.Topics));
        book.Problems.AddRange(Lessons.ProblemsAcross(book.Lessons, book.Topics.Select(t => t.Id)));
        return book;
    }

    /// <summary>A picture of the help, ready to be drawn smaller than it is; nothing while it has not been made.</summary>
    private Texture2D? HelpPictureOf(string file)
    {
        if (_helpPictures.TryGetValue(file, out Texture2D? known)) return known;
        string path = $"{HelpBase()}/pictures/{file}";
        Image? image = null;
        if (path.StartsWith("res://") && ResourceLoader.Exists(path)) image = GD.Load<Texture2D>(path)?.GetImage();
        else if (System.IO.File.Exists(ProjectSettings.GlobalizePath(path))) image = Image.LoadFromFile(ProjectSettings.GlobalizePath(path));
        Texture2D? texture = null;
        if (image != null && !image.IsEmpty())
        {
            if (image.IsCompressed()) image.Decompress();
            image.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(image);
        }
        _helpPictures[file] = texture;
        return texture;
    }

    /// <summary>Whose scan a help picture is of, in a line under it.</summary>
    private string HelpCreditOf(string scan)
    {
        if (scan == HelpTopics.WholeSkeleton) return _pack?.Skeleton is { } skeleton ? $"A map, not bone: BodyParts3D, {skeleton.Licence}" : "";
        if (_pack?.Specimens.FirstOrDefault(s => s.Id == scan) is not { } specimen) return "";
        return $"{(specimen.Generic ? "Generic model, not bone" : "Scan")}: {SourceOf(specimen)}{(specimen.Provenance.Licence.Length > 0 ? ", " + specimen.Provenance.Licence : "")}";
    }

    // ---- The window ----------------------------------------------------------------------------

    private void BuildHelpWindow()
    {
        if (_helpWindow != null) return;
        _helpWindow = new HelpWindow(Help) { PictureOf = HelpPictureOf, CreditOf = HelpCreditOf, Progress = () => _lessonsDone };
        _helpWindow.LessonWanted += (lesson, step) => Later(() => StartLesson(lesson, step));
        AddChild(_helpWindow);
    }

    /// <summary>Open the help at a page ("topic:turning", "lesson:first-look", "tutorial"); with none, where it was last.</summary>
    private void OpenHelp(string page = "")
    {
        BuildHelpWindow();
        _bar.Close();
        _helpWindow!.Open(page);
        LessonSaw("help opened");
    }

    /// <summary>Help › Help on this item, and F1: the topic of what is under the pointer.</summary>
    private void OpenHelpHere() => OpenHelp(HelpWindow.TopicPage + HelpTopicHere());

    /// <summary>
    /// Hear F1 wherever it is pressed: in the main window (MainKeys.cs asks
    /// first), and in every window and menu of the app's own, which have the
    /// keys to themselves while they are in use.
    /// </summary>
    private void WireHelp()
    {
        WatchTooltips();
        GetTree().NodeAdded += node =>
        {
            if (node is Window window && window != GetTree().Root) HearHelpKeyIn(window);
        };
        foreach (Window window in EveryNodeUnder(this).OfType<Window>().ToList()) HearHelpKeyIn(window);
    }

    private readonly HashSet<ulong> _helpHears = new();

    private void HearHelpKeyIn(Window window)
    {
        if (window is HelpWindow || !_helpHears.Add(window.GetInstanceId())) return;
        window.WindowInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Echo: false } key || !IsHelpKey(key)) return;
            window.SetInputAsHandled();
            string topic = HelpTopicHere();
            if (window is PopupMenu) window.Hide();
            Later(() => OpenHelp(HelpWindow.TopicPage + topic));
        };
    }

    /// <summary>F1, while it has not been given to something else or turned off (Preferences › Keys).</summary>
    private bool IsHelpKey(InputEventKey key) => key.Keycode == Key.F1 && !key.CtrlPressed && !key.AltPressed && !key.ShiftPressed && !key.MetaPressed && !_keys.ContainsKey("F1");

    // ---- "F1 for more" -------------------------------------------------------------------------

    private void SetHelpHint(bool on)
    {
        _helpHintOn = on;
        if (!_layoutLoading) SaveLayout();
    }

    /// <summary>The words that end a tooltip, on a line of their own in the accent colour, where what it is about has a topic.</summary>
    private const string HelpHintWords = "F1 for more";

    /// <summary>A tooltip is about to be shown: end it with where to read more (MainTooltips.cs calls this as the engine makes it).</summary>
    private void EndTooltipWithHelp(PopupPanel panel)
    {
        if (!_helpHintOn || _keys.ContainsKey("F1") || panel.GetChildren().OfType<Label>().FirstOrDefault() is not { } words || words.Text.Trim().Length == 0) return;
        if (panel.GetParent() is not Control about || HelpTopicOf(about).Length == 0) return;
        words.Text += "\n";
        Label more = new() { Name = "HelpHint", Text = HelpHintWords, MouseFilter = Control.MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Bottom };
        more.AddThemeColorOverride("font_color", Look.Accent);
        more.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        words.AddChild(more);
    }

    // ---- What is under the pointer, and its topic ---------------------------------------------

    /// <summary>The topic of what is under the pointer now: in a window of the app's own, on a menu, on a control, or on the view.</summary>
    private string HelpTopicHere()
    {
        Vector2 at = GetViewport().GetMousePosition();
        // The windows of the app's own lie over everything; the one opened last is the last among them.
        foreach (Window window in EveryNodeUnder(this).OfType<Window>().Where(w => w.Visible && w is not HelpWindow && w.ThemeTypeVariation != "TooltipPanel").Reverse())
        {
            if (!new Rect2(window.Position, window.Size).HasPoint(at)) continue;
            if (window is PopupMenu menu) return HelpTopicOf(menu, menu.GetFocusedItem());
            if (window.GuiGetHoveredControl() is { } inside && HelpTopicOf(inside) is { Length: > 0 } its) return its;
            return HelpTopicOf(window) is { Length: > 0 } windows ? windows : "help";
        }
        if (_helpWindow is { Visible: true } && new Rect2(_helpWindow.Position, _helpWindow.Size).HasPoint(at)) return "help";
        if (GetViewport().GuiGetHoveredControl() is { } control && HelpTopicOf(control) is { Length: > 0 } topic) return topic;
        return HelpTopicOfView(at);
    }

    /// <summary>The topic of a spot of the model view: the tool in use, a mark under the pointer, or turning the model.</summary>
    private string HelpTopicOfView(Vector2 at)
    {
        if (_modelPanel.IsPainting) return "brush";
        if (PickingThreePoints) return "slices";
        if (_modelPanel.Draft is { } draft) return HelpTopicOf(draft.Kind);
        if (_modelPanel.IsPicking) return _modelPanel.Placing is { } kind ? HelpTopicOf(kind) : "marks";
        if (_zoomBoxWanted) return "moving";
        if (_mapOnShow) return "skeleton";
        if (StudySessionOn) return HelpTopicOfSession();
        if (_subject == null) return "bone-list";
        if (_specimenOnShow != null && FeatureAt(at) is { Length: > 0 } id && _modelPanel.FeatureById(id) is { } feature) return HelpTopicOf(feature.Kind);
        return "turning";
    }

    /// <summary>The topic of a kind of mark or measurement.</summary>
    private static string HelpTopicOf(AnnotationKind kind) => kind switch
    {
        AnnotationKind.Brush => "brush",
        AnnotationKind.Distance or AnnotationKind.Polygon => "distance",
        AnnotationKind.Angle => "angles",
        AnnotationKind.Board => "board",
        AnnotationKind.Fit => "fitted-shapes",
        AnnotationKind.Height => "height",
        AnnotationKind.Section => "slice-figures",
        _ => "marks",
    };

    /// <summary>The topic of the study question on show.</summary>
    private string HelpTopicOfSession()
    {
        if (PaperOn) return "papers";
        if (_session?.Current is not { } question) return "session";
        if (question.Kind == Bones.Core.Study.QuestionKind.FindFeature || question.Kind == Bones.Core.Study.QuestionKind.MysteryBone || OnTheBone(question)) return "on-the-bone";
        return Bones.Core.Study.StudyKinds.All.Any(k => k.BeyondNames && k.Kind == question.Kind) ? "beyond-names" : "session";
    }

    /// <summary>The topic of the colour map on show, or of the curvature map while none is.</summary>
    private string HelpTopicOfMap => _colourMap == ColourMap.Thickness ? "thickness-map" : "curvature-map";

    /// <summary>
    /// The topic of a control: what is said of it, or of the nearest thing it
    /// sits in. Empty when nothing is said of any of them.
    /// </summary>
    private string HelpTopicOf(Node node)
    {
        for (Node? at = node; at != null && at != this; at = at.GetParent())
        {
            if (HelpTopicOfThis(at) is { Length: > 0 } topic) return topic;
            if (at is Window) return "";
        }
        return "";
    }

    /// <summary>What is said of one control, window or part itself.</summary>
    private string HelpTopicOfThis(Node node)
    {
        string name = node.Name;
        // A line or a choice of the menus is named by its number.
        if (name.StartsWith("Line") && int.TryParse(name[4..], out int line)) return HelpTopicOfLine(line);
        if (name.StartsWith("Choice") && int.TryParse(name[6..], out int choice) && choice >= 1000) return HelpTopicOfLine(choice);
        if (node == _edgesButton) return "relief-light";
        if (node == _trianglesButton || node == _insideButton) return "surface";
        if (node == _scaleBarButton || node == _directionsButton || node == _rulersButton || node == _gridButton) return "rulers";
        if (node == _spinButton || node == _spinSlower || node == _spinFaster) return "spin";
        if (node == _scaleWindow) return "scale";
        if (node == _notice) return "help";
        switch (name)
        {
            // The map's key and its range are of the map on show.
            case "ColourMap" or "Detail" or "MapKey" or "ColourMapLegend" or "ColourMapLegendHolder" or "ColourMapRange": return HelpTopicOfMap;
            // The planner's page is the paper maker's too.
            case "PlanPage" or "PlanShrink" or "PlanPutBack" or "PlanName": return _makeOn ? "make-paper" : "plan";
            case "SessionPage": return HelpTopicOfSession();
            // Preferences: the section on show.
            case "Preferences": return _prefsPart == PreferencePart.Keys ? "keys" : "preferences";
        }
        return HelpOfNames.GetValueOrDefault(name, "");
    }

    /// <summary>The parts of the window by their names in the code, and the topic of each. What sits in a part and is not named has the part's.</summary>
    private static readonly Dictionary<string, string> HelpOfNames = new()
    {
        // The bar.
        ["Scans"] = "bone-list", ["Display"] = "window", ["Help"] = "help", ["MenuBar"] = "window", ["FindBox"] = "find", ["Found"] = "find",
        // The left edge.
        ["Rail"] = "window", ["BonesSection"] = "window", ["Navigator"] = "skeleton", ["SkeletonPage"] = "bone-list", ["Bookmarks"] = "bookmarks",
        ["Study"] = "study", ["StudyHelp"] = "study", ["LearnThisBone"] = "learn", ["Settings"] = "study-settings", ["SeeAll"] = "results", ["ForgetRow"] = "results", ["Plan"] = "plan", ["MakePaper"] = "make-paper",
        ["OpenRow"] = "study-files", ["ExamPapers"] = "papers", ["BeyondNames"] = "beyond-names", ["BeyondNamesBody"] = "beyond-names", ["Kind_find"] = "on-the-bone", ["Kind_orient"] = "on-the-bone",
        ["Kind_trace"] = "on-the-bone", ["Kind_paint"] = "on-the-bone", ["Kind_label"] = "on-the-bone", ["Kind_mystery"] = "on-the-bone", ["PlanMore"] = "on-the-bone",
        ["SessionEndPage"] = "session", ["LearnPage"] = "learn", ["PaperFirstPage"] = "papers", ["PaperPage"] = "papers", ["PaperSheetPage"] = "papers", ["PaperSheetWidth"] = "papers",
        // The scan's title line, and what is over the view.
        ["DetailsArrow"] = "about-scan", ["FramesPerSecond"] = "preferences", ["SavedMark"] = "saving", ["ModelMenuButton"] = "window", ["AuthorModeTag"] = "adding-to-collection", ["MapColour"] = "skeleton", ["MapTag"] = "skeleton", ["MapBack"] = "skeleton",
        ["MapCard"] = "skeleton", ["MapLegend"] = "skeleton", ["GyroBall"] = "gyro-ball", ["LightArea"] = "relief-light", ["ScaleWarning"] = "scale", ["SectionControls"] = "slices", ["SectionSize"] = "two-ends",
        ["SectionSizeType"] = "two-ends", ["SectionFigures"] = "slice-figures", ["SectionHandle"] = "slices", ["ViewPanels"] = "view-panels", ["SideBySide"] = "side-by-side", ["RightStrip"] = "side-by-side",
        ["MarkingBanner"] = "checklist", ["AttachmentsStrip"] = "attachments", ["CoverStrip"] = "cover-names", ["TourStrip"] = "tours", ["LessonCard"] = "help", ["TutorialOffer"] = "help", ["KeyBanner"] = "keys",
        // The right edge.
        ["FeaturesSection"] = "window", ["KeysButton"] = "keys", ["OnNowPart"] = "on-now", ["DisplayPart"] = "on-now", ["Surface"] = "surface", ["Relief"] = "relief-light", ["Light"] = "relief-light", ["Slice"] = "slices",
        ["Projection"] = "projection", ["Background0"] = "surface", ["Background1"] = "surface", ["Background2"] = "surface", ["Background3"] = "surface", ["Units"] = "scale", ["RulerOptionsButton"] = "rulers",
        ["TurningPart"] = "named-views", ["SpinWays"] = "spin", ["PlacingBox"] = "marks", ["BrushButtons"] = "brush", ["MeasurementsPart"] = "table", ["ChosenFeature"] = "changing-marks", ["ChosenFeaturePark"] = "changing-marks",
        ["PointsPart"] = "marks", ["ChecklistPart"] = "checklist", ["FactsPart"] = "facts", ["AttachmentsChoices"] = "attachments", ["AboutPart"] = "about-scan", ["SetUpPart"] = "set-up", ["MeasurementTableBox"] = "table",
        ["PlacingRow"] = "table", ["ModelPanel"] = "table",
        // Windows of the app's own.
        ["StudySettings"] = "study-settings", ["ForgetResults"] = "results", ["StudyResults"] = "results", ["PlanRemove"] = "plan", ["PaperName"] = "make-paper", ["PaperRemove"] = "make-paper", ["FromFile"] = "study-files",
        ["PictureChoices"] = "pictures", ["RulerOptions"] = "rulers", ["AboutScan"] = "about-scan", ["ModelFolders"] = "model-folders", ["AssignBone"] = "model-folders", ["Sources"] = "sources", ["SiteEditor"] = "sources",
        ["ColourCodes"] = "sorting-scans", ["RemoveScan"] = "model-folders", ["DeleteForGood"] = "model-folders", ["MeasurementTable"] = "table", ["KeysAndMouse"] = "keys", ["KeyWindow"] = "keys", ["AboutBones"] = "sources",
        ["Licence"] = "sources", ["FactWindow"] = "facts", ["FactSources"] = "facts", ["RemoveCollectionFact"] = "facts", ["SpinDialWindow"] = "spin", ["SideBySidePick"] = "side-by-side", ["ClearKept"] = "preferences",
        ["ColourWindow"] = "changing-marks", ["ColourChooser"] = "changing-marks", ["ImportWizard"] = "adding-to-collection",
        // Menus of the older kind, by their names (a line of theirs that has a number of its own is found by it first).
        ["ScanMenu"] = "sorting-scans", ["NavigatorMenu"] = "skeleton", ["MapMenu"] = "skeleton", ["PlanCodes"] = "plan", ["PlanSessionMenu"] = "plan", ["PaperMenu"] = "papers", ["SectionMenu"] = "slices",
        ["SectionHereLines"] = "slices", ["SpinMenu"] = "spin", ["SideMenu"] = "side-by-side", ["TourMenu"] = "tours", ["SiteMenu"] = "sources", ["BindMenu"] = "keys", ["PaintFitMenu"] = "fitted-shapes", ["FitPaintMenu"] = "fitted-shapes",
        ["HeightMenu"] = "height", ["ChecklistMenu"] = "checklist", ["ChecklistMarks"] = "checklist", ["ChecklistMarkAs"] = "checklist", ["ChecklistAgainAs"] = "checklist", ["FactsMenu"] = "facts", ["FactLineMenu"] = "facts",
        ["LearnMenu"] = "learn", ["DisplayMenus"] = "surface", ["ColourMapLegendMenu"] = "curvature-map",
    };

    /// <summary>The topic of a line of a menu of the older kind: by its number where the number is one of the display's, else by the menu.</summary>
    private string HelpTopicOf(PopupMenu menu, int at)
    {
        int id = at >= 0 && at < menu.ItemCount ? menu.GetItemId(at) : -1;
        if (id is >= DisplayFirst and <= DisplayLast) return HelpTopicOfLine(id);
        if (menu.Name == "ScanMenu") return HelpTopicOfScanLine(id);
        return HelpTopicOf((Node)menu) is { Length: > 0 } topic ? topic : HelpTopicOfMenuLines(menu);
    }

    /// <summary>A menu with no name of its own (the bookmarks' and the marks' panels make a few): by the panel it belongs to.</summary>
    private string HelpTopicOfMenuLines(PopupMenu menu) =>
        _bookmarksPanel.IsAncestorOf(menu) ? "bookmarks" : _modelPanel.IsAncestorOf(menu) ? menu.ItemCount > 0 && menu.GetItemText(0).StartsWith("Greatest length") ? "board" : "fitted-shapes" : "help";

    /// <summary>A scan's right-click in the bone list.</summary>
    private static string HelpTopicOfScanLine(int id) => id switch
    {
        ScanScale => "scale",
        ScanAbout => "about-scan",
        ScanTable => "table",
        ScanSources => "sources",
        ScanAssign or ScanRemove or ScanFile => "model-folders",
        ScanOpenInView => "view-panels",
        ScanSideBySide => "side-by-side",
        ScanBookmark => "bookmarks",
        ScanShow or (>= ListOpenRow and <= ListCloseParent) or ListOpenAll or ListCloseAll => "bone-list",
        _ => "sorting-scans",
    };

    /// <summary>The topic of a line of the window's menus, by its number (MainBar.cs), or of the display's (MainViewer.cs).</summary>
    private string HelpTopicOfLine(int id) => id switch
    {
        // How the scan is drawn.
        DisplayPerspective or DisplayParallel or DisplaySubProjection => "projection",
        DisplayReset => "on-now",
        DisplayRaking or DisplayHeadlight or DisplayLightStart or DisplaySubLight or DisplaySubRelief or DisplayReliefOff or DisplayReliefSoft or DisplayReliefStrong or DisplayEdges => "relief-light",
        DisplayScaleBar or DisplayDirections => "rulers",
        DisplayLoupe => "magnifier",
        DisplayFit or DisplayZoomBox => "moving",
        DisplayFullScreen => "window",
        SectionSlabTick or SectionBoxTick or SectionTypeSize or SectionKeepInside or SectionKeepOutside => "two-ends",
        SectionSaveOutline or SectionKeep or SectionCopy => "slice-figures",
        >= DisplaySubColourMap and <= DisplayMapLookBack => id == DisplayMapThickness ? "thickness-map" : id is DisplayMapCurvature or DisplayMapFine or DisplayMapMedium or DisplayMapBroad ? "curvature-map" : HelpTopicOfMap,
        SectionThreePoints or SectionHereThreePoints or (>= SectionTransverse and <= SectionSquare) => "slices",
        >= DisplayFirst and <= DisplayLast => "surface",

        // Scans, and This scan.
        BarAbout => "about-scan",
        BarUnits or BarConfirmScale or BarUnconfirmScale or BarResetScale or BarMillimetres or BarInches => "scale",
        BarShowOnMap or BarWholeSkeleton => "skeleton",
        > BarRate and <= BarRate + 5 => "sorting-scans",
        BarCodes or BarMakeCode or BarIgnore or BarShowIgnored or (>= BarCode and < BarCode + 70) => "sorting-scans",
        BarLearn => "learn",
        BarRename or BarDetails or BarAssign or BarRemove or BarFolders => "model-folders",
        BarPicture or BarSheet or BarCopyView => "pictures",
        BarSaveCopy or BarSaveLandmarks or BarSaveOutline => "copies",
        BarNextScan or BarPreviousScan or BarFindOnShow => "bone-list",
        BarImport => "adding-to-collection",

        // Moving round the scan.
        BarFit or BarZoomBox or BarCentre or BarStart or BarOpenAsLeft or BarTurnHere or BarZoomHere => "moving",
        >= BarNamedView and < BarNamedView + 6 => "named-views",
        BarResetTurn => "named-views",
        BarSpin or BarSpinWay => "spin",
        BarRock => "rock",
        BarSideBySide or BarEndSideBySide => "side-by-side",
        >= BarPanelFirst and <= BarPanelLast => "view-panels",

        // Marking and measuring.
        BarBrush => "brush",
        BarChecklist => "checklist",
        BarFactsPart or BarMarkFacts or BarMarkAddFact or BarMarkAddCollectionFact => "facts",
        BarMagnifier or BarMagnifierToo => "magnifier",
        BarCover => "cover-names",
        BarAttachments => "attachments",
        BarNames or BarShowAll or BarHideAll => "changing-marks",
        BarUndo or BarRedo => "on-now",
        BarPoint or BarLineMark or BarArea or BarNote or BarFinish or BarUndoPoint or BarCancel or BarPointHere or BarNoteHere or BarSubMark => "marks",
        BarDistance or BarPolygon or BarDistanceHere => "distance",
        BarAngleCorner or BarAngleLines => "angles",
        BarBoard => "board",
        BarHeightPlane or BarHeightLine => "height",
        >= BarFitShape and < BarFitShape + 4 => "fitted-shapes",
        BarTable or BarFigures or BarCopyFigures or BarSaveCsv or BarSubMeasure or (>= BarTableColumn and < BarTableColumn + 10) => "table",
        BarCopySection => "slice-figures",
        BarSubSection => "slices",
        BarSubView => "moving",
        BarSubThisScan => "about-scan",
        BarRulersShown or BarGridShown => "rulers",
        BarFeature + Bones.Model.ModelPanel.MenuTable => "table",
        >= BarFeature and < BarTableColumn => "changing-marks",
        BarSubToPaper or (>= BarToPaper and <= BarToNewPaper) => "make-paper",

        // The window.
        BarBookmarkView or BarNextBookmark or BarPreviousBookmark or BarNumberKeys => "bookmarks",
        BarFind => "find",
        BarPreferences => "preferences",
        BarKeys => "keys",
        BarSources or BarLicence or BarAboutBones => "sources",
        BarHelpTopics or BarHelpHere or BarTutorial or BarTooltips or BarHints or BarExplanations => "help",
        BarDetailsShown => "about-scan",
        BarBalls => "gyro-ball",
        BarTurnButtons => "named-views",
        _ => "window",
    };
}
