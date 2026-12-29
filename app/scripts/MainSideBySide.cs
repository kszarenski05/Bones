// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Side by side (the study mode's Stage 9, page S6 with the answers,
/// D-272; V-30): the view split in two. The scan on show stays on the left
/// with its tools; another scan is on the right, shown only (as a view
/// panel shows another scan, D-229), with its own marks. Linked (⛓ on the
/// bar between them), the two turn together, by the body when both are set
/// up in anatomical position (else alike as their files sit), at the same
/// scale, so that a centimetre is as long in each; a drag in either half,
/// the gyro or the wheel turns and zooms both. Unlinked, each turns and
/// zooms on its own; linked again, the right takes the left's turn and
/// scale. The bar is dragged to give one half more room. View panels close
/// while it is open, and New view panel is greyed; × on the right's strip
/// ends it, as does opening another scan in the view.
///
/// It is opened from ⋯ Model › View › Side by side with… (a pick list, the
/// bone's other scans first), from a scan's right-click in the bone list,
/// by Compare after a miss in a session, and by Compare in My mix-ups.
/// When the bone to compare with has no scan, the right half shows the
/// whole skeleton instead (a map, not bone): the bone asked about teal,
/// the one named amber (answer 3).
/// </summary>
public partial class Main
{
    private const int BarSideBySide = 20230, BarEndSideBySide = 20231;

    private sealed class SideBySide
    {
        /// <summary>The right half's scan, or null when it shows the whole skeleton.</summary>
        public Specimen? Specimen;
        public HeldScan? Held;
        public ViewPanel? Right;
        public SkeletonFigure? Figure;
        /// <summary>On the figure: the bone asked about (teal), and the stem of the one named (amber).</summary>
        public string FigureAsked = "", FigureNamed = "";
        public bool Linked = true;
        /// <summary>The left half's share of the view's width.</summary>
        public float Share = 0.5f;
        /// <summary>What was on show as it opened: another scan opening in the view ends it.</summary>
        public string Key = "";
        /// <summary>Both have been framed together once the right half's scan was there.</summary>
        public bool Fitted;
        /// <summary>The words on each half's strip: a tag ("Asked", "You chose") and the scan.</summary>
        public string LeftTag = "", RightTag = "", RightWords = "";
        /// <summary>Opened by Compare after a miss: Next question ends it.</summary>
        public bool FromMiss;
        public Vector2 AreaSet = new(float.NaN, float.NaN);
        public float AreaFitSet = -1f, RightFitSet = -1f;
    }

    private SideBySide? _side;
    private Control? _sideLayer;
    private Control? _sideBar;
    private ColorRect? _sideBacking;
    private Button? _sideLink, _sideMenuButton, _sideClose;
    private PanelContainer? _sideLeftPill, _sideRightPill;
    private Label? _sideLeftTag, _sideLeftWords, _sideRightTag, _sideRightWords;
    private HalfScaleBar? _sideLeftScale, _sideRightScale;
    private PopupMenu? _sideMenu;
    private bool _sideDragging;

    /// <summary>Side by side is open.</summary>
    private bool SideBySideOn => _side != null;

    private const string SideOnWords = "Side by side is open: View › End side by side, or × on the right half, closes it first";

    private void BuildSideBySide()
    {
        if (_sideLayer != null) return;
        _sideLayer = new Control { Name = "SideBySide", MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true, Visible = false };
        // Under the window's own parts (so that the gyro and the light ball stay over the right half, as S6-side draws them,
        // and the panels and lines round the view stay over both), over the main view's rulers and names.
        Node holder = _viewPanelLayer.GetParent();
        holder.AddChild(_sideLayer);
        holder.MoveChild(_sideLayer, holder.GetNodeOrNull("Window") is { } window ? window.GetIndex() : _viewPanelLayer.GetIndex());
        // The right half's own backdrop: nothing of the main view shows through it.
        _sideBacking = new ColorRect { Name = "RightBacking", MouseFilter = Control.MouseFilterEnum.Stop, Color = Look.ViewDark };
        _sideLayer.AddChild(_sideBacking);

        // The bar between the halves: dragged for more room on one side; ⛓ in its middle links and unlinks them.
        _sideBar = new Panel { Name = "Bar", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Hsize };
        _sideBar.AddThemeStyleboxOverride("panel", Look.Box(Look.Line, 0, 0));
        _sideBar.TooltipText = Bones.Ui.Tips.Text("The bar between the two halves: drag it to give one more room");
        _sideBar.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                    _sideDragging = press.Pressed;
                    _sideBar.AcceptEvent();
                    break;
                case InputEventMouseMotion motion when _sideDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0 && _side != null:
                    Rect2 area = _viewArea.GetGlobalRect();
                    _side.Share = Mathf.Clamp((motion.GlobalPosition.X - area.Position.X) / Mathf.Max(area.Size.X, 1f), 0.25f, 0.75f);
                    _sideBar.AcceptEvent();
                    break;
            }
        };
        _sideLayer.AddChild(_sideBar);
        _sideLink = new Button { Name = "Link", Text = "⛓", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(34f, 34f) };
        _sideLink.AddThemeStyleboxOverride("normal", Look.Box(Look.Field, 17, 0, Look.Accent, 1));
        _sideLink.AddThemeStyleboxOverride("hover", Look.Box(Look.Hover, 17, 0, Look.Accent, 1));
        _sideLink.AddThemeStyleboxOverride("pressed", Look.Box(Look.Chosen, 17, 0, Look.Accent, 1));
        Look.FontSize(_sideLink, 15);
        _sideLink.Pressed += () =>
        {
            if (_side != null) SetSideLinked(!_side.Linked);
        };
        _sideLayer.AddChild(_sideLink);

        (_sideLeftPill, _sideLeftTag, _sideLeftWords) = SidePill("LeftStrip");
        (_sideRightPill, _sideRightTag, _sideRightWords) = SidePill("RightStrip");
        HBoxContainer rightRow = _sideRightPill.GetChild<HBoxContainer>(0);
        _sideMenuButton = new Button { Name = "Menu", Text = "⋯", Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(24f, 22f),
            TooltipText = Bones.Ui.Tips.Text("The right half's menu: fitting both in their halves, turning together, its marks and measurements, and ending side by side") };
        _sideMenuButton.AddThemeColorOverride("font_color", Look.Quiet);
        _sideMenuButton.Pressed += () => OpenSideMenu(new Vector2(_sideMenuButton.GetGlobalRect().Position.X, _sideMenuButton.GetGlobalRect().End.Y + 2f));
        rightRow.AddChild(_sideMenuButton);
        _sideClose = new Button { Name = "End", Text = "×", Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(24f, 22f),
            TooltipText = Bones.Ui.Tips.Text("End side by side: the view whole again, with the scan on show") };
        _sideClose.AddThemeColorOverride("font_color", Look.Quiet);
        _sideClose.Pressed += () => Later(EndSideBySide);
        rightRow.AddChild(_sideClose);

        _sideLeftScale = new HalfScaleBar { Name = "LeftScale", MillimetresPerPixel = LeftMillimetresPerPixel };
        _sideRightScale = new HalfScaleBar { Name = "RightScale", MillimetresPerPixel = RightMillimetresPerPixel };
        _sideLayer.AddChild(_sideLeftScale);
        _sideLayer.AddChild(_sideRightScale);

        _sideMenu = new PopupMenu { Name = "SideMenu" };
        _sideMenu.IdPressed += SideMenuChosen;
        AddChild(_sideMenu);
    }

    private (PanelContainer Pill, Label Tag, Label Words) SidePill(string name)
    {
        PanelContainer pill = new() { Name = name, MouseFilter = Control.MouseFilterEnum.Stop };
        StyleBoxFlat look = Look.Box(Look.OverViewStrong, 5, 0, Look.Line, 1);
        look.ContentMarginLeft = 10;
        look.ContentMarginRight = 4;
        look.ContentMarginTop = 3;
        look.ContentMarginBottom = 3;
        pill.AddThemeStyleboxOverride("panel", look);
        HBoxContainer row = new() { Name = "Row", MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        pill.AddChild(row);
        Label tag = new() { Name = "Tag", Visible = false, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Look.FontSize(tag, 12);
        Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Look.Window);
        tag.AddThemeStyleboxOverride("normal", Look.Box(Look.Accent, 3, 2));
        row.AddChild(tag);
        Label words = new() { Name = "Words", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(words, 13);
        row.AddChild(words);
        _sideLayer!.AddChild(pill);
        return (pill, tag, words);
    }

    // ---- Opening and ending ------------------------------------------------------------------

    /// <summary>
    /// Open side by side with another scan on the right: view panels close
    /// first. The scan on show itself, a scan whose file is missing, or none
    /// on show is refused with a word. Returns whether it opened.
    /// </summary>
    private bool OpenSideBySide(string scanId, string leftTag = "", string rightTag = "", bool fromMiss = false)
    {
        if (_subject == null || _specimenOnShow == null || _pack == null || ScanById(scanId) is not { } specimen) return false;
        if (scanId == _specimenOnShow.Id)
        {
            Notice("Side by side compares the scan on show with another: choose another scan.");
            return false;
        }
        if (!File.Exists(ScanFileOf(_pack, specimen)))
        {
            Notice($"{PanelTitleOf(specimen)}: its scan's file is not there, so it cannot be opened.");
            return false;
        }
        BuildSideBySide();
        if (_side != null) EndSideBySide(refit: false);
        if (_viewPanels.Count > 0) CloseEveryViewPanel();
        HeldScan held = HoldScan(specimen);
        ViewPanel right = new(PanelTitleOf(specimen))
        {
            Name = "RightHalf",
            Docked = true,
            Source = () => held.Root,
            Marks = () => held.Layer,
            MainOrientation = () => _rig.Orientation,
            MainParallel = () => _rig.Parallel,
            Background = () => _grid.Background,
            MainKeyLight = _keyLight,
            MainFillLight = _rig.Camera.GetNodeOrNull<DirectionalLight3D>("FillLight"),
            MainEnvironment = _environment,
            OwnRadius = () => held.Radius,
            What = "another scan beside the scan on show, side by side, to compare the two",
        };
        GiveDisplay(right);
        right.Labels.Fixed = true;
        right.MenuWanted += (_, at) => OpenSideMenu(at);
        _sideLayer!.AddChild(right);
        _sideLayer.MoveChild(right, _sideBacking!.GetIndex() + 1);
        _side = new SideBySide
        {
            Specimen = specimen, Held = held, Right = right, Key = PanelsKey(), LeftTag = leftTag, RightTag = rightTag, FromMiss = fromMiss,
            RightWords = PanelTitleOf(specimen),
        };
        _panelScans[right] = held;
        _panelsWaiting[right] = null;
        if (held.IsReady) StartPanelOn(right, held);
        else right.SetWord(held.Problem.Length > 0 ? "This scan could not be read. " + held.Problem : ReadingWord);
        SetSideLinked(true);
        ShowSideBySide();
        UpdateStatus();
        return true;
    }

    /// <summary>
    /// Side by side with the whole skeleton on the right (Compare when the
    /// bone named has no scan, answer 3): the scan on show on the
    /// left, and on the right the map with the bone asked about teal and the
    /// one named (both its sides) amber.
    /// </summary>
    private bool OpenSideBySideMap(string askedBone, string namedStem, string leftTag, string rightTag, string rightWords, bool fromMiss)
    {
        if (_subject == null || _pack?.Skeleton == null) return false;
        BuildSideBySide();
        if (_side != null) EndSideBySide(refit: false);
        if (_viewPanels.Count > 0) CloseEveryViewPanel();
        SkeletonFigure figure = AddFigure(new SkeletonFigure
        {
            Name = "RightMap",
            TooltipText = Bones.Ui.Tips.Text("The whole skeleton (a map, not bone): the bone asked about in teal, the one you named in amber. A drag turns it, the wheel zooms about the pointer"),
        });
        _side = new SideBySide { Figure = figure, FigureAsked = askedBone, FigureNamed = namedStem, Key = PanelsKey(), LeftTag = leftTag, RightTag = rightTag, RightWords = rightWords, FromMiss = fromMiss, Linked = false };
        figure.ColourOf = SideFigureColour;
        _sideLayer!.AddChild(figure);
        _sideLayer.MoveChild(figure, _sideBacking!.GetIndex() + 1);
        ShowSideBySide();
        UpdateStatus();
        return true;
    }

    private Color SideFigureColour(string bone)
    {
        if (_side == null || _pack == null) return SkeletonLook.Grey;
        if (bone == _side.FigureAsked) return SkeletonLook.Teal;
        if (_pack.BoneById(bone) is { } b && StudyKeys.BoneOf(b) == _side.FigureNamed) return SkeletonLook.Shaky;
        return SkeletonLook.Grey;
    }

    /// <summary>Put the halves up: the layer shown, the strips' words, both framed in their halves.</summary>
    private void ShowSideBySide()
    {
        if (_side == null || _sideLayer == null) return;
        _sideLayer.Visible = true;
        bool map = _side.Figure != null;
        _sideLink!.Visible = !map;
        _sideMenuButton!.Visible = !map;
        _sideRightScale!.Visible = !map;
        SetTag(_sideLeftTag!, _side.LeftTag);
        SetTag(_sideRightTag!, _side.RightTag);
        ShowSideBySideWords();
        _sideLeftPill!.TooltipText = Bones.Ui.Tips.Text("The scan on show, on the left: every tool works on it as usual");
        _sideRightPill!.TooltipText = Bones.Ui.Tips.Text(map ? "The whole skeleton, a map rather than bone: the bone asked about in teal, the one you named in amber"
            : "Another scan, on the right: shown with its own marks and measurements, not changed from here (as in a view panel). A right-click or ⋯ opens its menu");
        _side.AreaSet = new Vector2(float.NaN, float.NaN);
        // Framed in its half first; once the right scan is there, both are framed together (FitSideTogether).
        _rig.Fit();
        PollSideBySide();
    }

    private void ShowSideBySideWords()
    {
        if (_side == null || _sideLeftWords == null || _sideRightWords == null) return;
        bool map = _side.Figure != null;
        _sideLeftWords.Text = (_specimenOnShow != null ? PanelTitleOf(_specimenOnShow) : _subjectLabel.Split('\n')[0]) + (_side.LeftTag.Length > 0 ? "" : "  ·  on show, with its tools");
        _sideRightWords.Text = _side.RightWords + (map || _side.RightTag.Length > 0 ? "" : "  ·  shown only");
    }

    /// <summary>A half's strip kept within its half: its words cut short with "…" when they would not fit.</summary>
    private static void FitPill(PanelContainer pill, Label words, float room)
    {
        Font font = words.GetThemeFont("font");
        int size = words.GetThemeFontSize("font_size");
        float text = font.GetStringSize(words.Text, HorizontalAlignment.Left, -1, size).X + 2f;
        float others = 16f;
        foreach (Node child in words.GetParent().GetChildren())
            if (child != words && child is Control { Visible: true } control) others += control.GetCombinedMinimumSize().X + 8f;
        float want = Mathf.Max(40f, Mathf.Min(text, room - others));
        if (!Mathf.IsEqualApprox(words.CustomMinimumSize.X, want)) words.CustomMinimumSize = new Vector2(want, 0f);
        pill.Size = Vector2.Zero;
    }

    private static void SetTag(Label tag, string text)
    {
        tag.Text = text;
        tag.Visible = text.Length > 0;
    }

    /// <summary>End side by side: the right half's scan goes back among those kept ready, and the view is whole again. With <paramref name="refit"/>, the scan on show is framed in the whole view.</summary>
    private void EndSideBySide() => EndSideBySide(refit: true);

    private void EndSideBySide(bool refit)
    {
        if (_side is not { } side) return;
        _side = null;
        if (side.Right is { } right)
        {
            _panelDisplays.Remove(right);
            _panelsWaiting.Remove(right);
            if (_panelScans.Remove(right, out HeldScan? held) && !_panelScans.ContainsValue(held)) ReleaseHeld(held);
            right.Visible = false;
            right.QueueFree();
        }
        if (side.Figure is { } figure)
        {
            _figures.Remove(figure);
            figure.Visible = false;
            figure.QueueFree();
        }
        if (_sideLayer != null) _sideLayer.Visible = false;
        _sideDragging = false;
        _rig.ClearArea();
        if (refit && _subject != null) _rig.Fit();
        UpdateStatus();
    }

    // ---- Each frame --------------------------------------------------------------------------

    /// <summary>Each frame while open: the halves laid out over the view, the main view framed in the left one, the right framed and kept in step; ended when another scan opens.</summary>
    private void PollSideBySide()
    {
        if (_side is not { } side || _sideLayer == null) return;
        if (_subject == null || PanelsKey() != side.Key)
        {
            EndSideBySide(refit: false);
            return;
        }
        Rect2 area = _viewArea.GetGlobalRect();
        _sideLayer.Position = area.Position;
        _sideLayer.Size = area.Size;
        float bar = 6f, split = Mathf.Round(area.Size.X * side.Share);
        Rect2 left = new(0f, 0f, Mathf.Max(split - bar * 0.5f, 1f), area.Size.Y);
        Rect2 right = new(split + bar * 0.5f, 0f, Mathf.Max(area.Size.X - split - bar * 0.5f, 1f), area.Size.Y);
        _sideBar!.Position = new Vector2(split - bar * 0.5f, 0f);
        _sideBar.Size = new Vector2(bar, area.Size.Y);
        _sideLink!.Position = new Vector2(split - 17f, area.Size.Y * 0.5f - 17f);
        _sideLink.Text = side.Linked ? "⛓" : "⇹";
        _sideLink.TooltipText = Bones.Ui.Tips.Text(side.Linked ? "Linked: turning together at the same scale. Press to unlink" : "Unlinked: each turns on its own. Press to link");
        _sideBacking!.Position = right.Position;
        _sideBacking.Size = right.Size;
        _sideBacking.Color = _grid.Background;
        if (side.Right is { } panel && (panel.Position != right.Position || panel.Size != right.Size))
        {
            panel.Position = right.Position;
            panel.Size = right.Size;
        }
        if (side.Figure is { } figure && (figure.Position != right.Position || figure.Size != right.Size))
        {
            figure.Position = right.Position;
            figure.Size = right.Size;
        }
        _sideLeftPill!.Position = left.Position + new Vector2(12f, 12f);
        FitPill(_sideLeftPill, _sideLeftWords!, left.Size.X - 24f);
        _sideRightPill!.Position = right.Position + new Vector2(12f, 12f);
        FitPill(_sideRightPill, _sideRightWords!, right.Size.X - 24f);
        _sideLeftScale!.Position = new Vector2(left.GetCenter().X - _sideLeftScale.Size.X * 0.5f, left.End.Y - 62f);
        _sideRightScale!.Position = new Vector2(right.GetCenter().X - _sideRightScale.Size.X * 0.5f, right.End.Y - 62f);

        // The main view's scan in the middle of the left half, framed to fit it.
        Vector2 window = GetViewport().GetVisibleRect().Size;
        Vector2 middle = area.Position + left.GetCenter();
        Vector2 offset = (middle - window * 0.5f) / Mathf.Max(window.Y, 1f);
        float fit = window.Y / Mathf.Max(Mathf.Min(left.Size.X, left.Size.Y), 1f);
        if (offset != side.AreaSet || !Mathf.IsEqualApprox(fit, side.AreaFitSet))
        {
            side.AreaSet = offset;
            side.AreaFitSet = fit;
            _rig.SetArea(offset, fit);
        }
        if (side.Right is { } half)
        {
            // The right half's own framing, for when it is unlinked: its scan fits its width as well as its height.
            float rightFit = half.Size.Y / Mathf.Max(Mathf.Min(half.Size.X, half.Size.Y), 1f);
            if (!Mathf.IsEqualApprox(rightFit, side.RightFitSet))
            {
                side.RightFitSet = rightFit;
                half.Rig.SetArea(Vector2.Zero, rightFit);
            }
            // Once its scan is there: both framed together, the larger of the two fitting its half at the one scale.
            if (!side.Fitted && side.Held is { IsReady: true } held && !_panelsWaiting.ContainsKey(half))
            {
                side.Fitted = true;
                FitSideTogether();
            }
        }
    }

    /// <summary>Both scans framed at one scale: the main view stands back far enough for the larger of the two to fit its half.</summary>
    private void FitSideTogether()
    {
        if (_side is not { Right: { } right, Held: { IsReady: true } held } || !_side.Linked) return;
        float mainHome = _rig.HomeDistanceWhole * Mathf.Max(_side.AreaFitSet, 1f);
        float rightHome = right.Rig.HomeDistanceWhole * Mathf.Max(_side.RightFitSet, 1f);
        float heightMain = Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f), heightRight = Mathf.Max(right.View.Size.Y, 1f);
        // The right's home distance as the main view's distance that gives the same scale.
        float rightAsMain = rightHome * heightMain / heightRight * (float)(HeldMillimetresPerUnit(held) / MainMillimetresPerUnit());
        _rig.GoTo(_rig.OrientationGoal, Mathf.Max(mainHome, rightAsMain), _rig.PivotGoal);
    }

    private double MainMillimetresPerUnit() => Measure.ModelScale > 0 ? Measure.ModelScale : 1.0;

    private static double HeldMillimetresPerUnit(HeldScan held) => held.Model?.Product.Scale?.Factor is double factor && factor > 0 ? factor : 1.0;

    /// <summary>The right half's distance for the same scale as the main view's.</summary>
    private float? SideScaledDistance()
    {
        if (_side is not { Right: { } right, Held: { IsReady: true } held, Linked: true }) return null;
        float heightMain = Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f), heightRight = Mathf.Max(right.View.Size.Y, 1f);
        return _rig.Distance * heightRight / heightMain * (float)(MainMillimetresPerUnit() / HeldMillimetresPerUnit(held));
    }

    /// <summary>The right half's turning while linked: the main view's, carried to its scan by the body when both are set up, else alike.</summary>
    private Quaternion? SideTurn()
    {
        if (_side is not { Held: { IsReady: true } held, Linked: true }) return null;
        ModelOrientation? ours = OrientationOnShow(), theirs = held.Model?.Views.Orientation;
        return ours != null && theirs != null ? TurnCarried(_rig.Orientation, ours, theirs) : _rig.Orientation;
    }

    /// <summary>Linked: the two turn together at one scale, and a drag in the right half turns the main view; unlinked, each on its own. Linked again, the right takes the left's turn and scale.</summary>
    private void SetSideLinked(bool on)
    {
        if (_side == null) return;
        _side.Linked = on && _side.Right != null;
        if (_side.Right is { } right)
        {
            right.FollowedTurn = _side.Linked ? SideTurn : null;
            right.ScaledDistance = _side.Linked ? SideScaledDistance : null;
            right.TurnHandedOn = _side.Linked ? by => { if (!StudyViewFixed) { _rig.OrbitBy(by); HandsOn(); } } : null;
            right.ZoomHandedOn = _side.Linked ? by => { if (!StudyViewFixed) { _rig.ZoomBy(by); HandsOn(); } } : null;
            right.RollHandedOn = _side.Linked ? by => { if (!StudyViewFixed) { _rig.RollBy(by); HandsOn(); } } : null;
            right.Due();
        }
    }

    /// <summary>Millimetres a pixel covers at the middle of each half, for its scale bar.</summary>
    private double LeftMillimetresPerPixel() =>
        _subject == null ? 0 : _rig.UnitsPerPixel(GetViewport().GetVisibleRect().Size.Y) * MainMillimetresPerUnit();

    private double RightMillimetresPerPixel() =>
        _side is { Right: { } right, Held: { IsReady: true } held } ? right.Rig.UnitsPerPixel(right.View.Size.Y) * HeldMillimetresPerUnit(held) : 0;

    // ---- Same scale as the main view, on a view panel showing another scan (page S6, answer 1: both) ----

    /// <summary>
    /// Keep a panel showing another scan at the main view's scale, or let it
    /// frame its scan whole again: its eye stands where a millimetre is as
    /// long as in the main view, the wheel in it zooms the main view (so that
    /// both keep the scale), and its strip says 1 : 1 (D-272's reading g).
    /// </summary>
    private void SetPanelAtMainScale(ViewPanel panel, bool on)
    {
        if (HeldOf(panel) is not { } held) return;
        if (on)
        {
            _panelsAtMainScale.Add(panel);
            panel.ScaledDistance = () => held.IsReady && _panelsAtMainScale.Contains(panel)
                ? _rig.Distance * Mathf.Max(panel.View.Size.Y, 1f) / Mathf.Max(GetViewport().GetVisibleRect().Size.Y, 1f) * (float)(MainMillimetresPerUnit() / HeldMillimetresPerUnit(held))
                : null;
            panel.ZoomHandedOn = by => { if (!StudyViewFixed) { _rig.ZoomBy(by); HandsOn(); } };
            panel.SetScaleWord("1 : 1");
        }
        else
        {
            _panelsAtMainScale.Remove(panel);
            panel.ScaledDistance = null;
            panel.ZoomHandedOn = null;
            panel.SetScaleWord("");
            panel.Rig.Fit();
        }
        panel.Due();
    }

    // ---- The right half's menu ---------------------------------------------------------------

    private const int SideFit = 1, SideLinked = 2, SideMarks = 3, SideEnd = 4;

    private void OpenSideMenu(Vector2 at)
    {
        if (_side?.Right is not { } right || _sideMenu == null) return;
        _sideMenu.Clear();
        _sideMenu.AddItem("Fit both in their halves", SideFit);
        _sideMenu.SetItemTooltip(_sideMenu.GetItemIndex(SideFit), Bones.Ui.Tips.Text("Frame both scans again at one scale, the larger fitting its half"));
        _sideMenu.AddCheckItem("Turn together at the same scale", SideLinked);
        _sideMenu.SetItemChecked(_sideMenu.GetItemIndex(SideLinked), _side.Linked);
        _sideMenu.SetItemTooltip(_sideMenu.GetItemIndex(SideLinked), Bones.Ui.Tips.Text("Linked: a drag in either half turns both, the wheel zooms both, at the same scale (⛓ on the bar does the same)"));
        _sideMenu.AddCheckItem("Show its marks and measurements", SideMarks);
        _sideMenu.SetItemChecked(_sideMenu.GetItemIndex(SideMarks), right.ShowsMarks);
        _sideMenu.SetItemTooltip(_sideMenu.GetItemIndex(SideMarks), Bones.Ui.Tips.Text("The right scan's own marks and measurements, with their names, shown or hidden here"));
        _sideMenu.AddSeparator();
        _sideMenu.AddItem("End side by side", SideEnd);
        _sideMenu.SetItemTooltip(_sideMenu.GetItemIndex(SideEnd), Bones.Ui.Tips.Text("The view whole again, with the scan on show"));
        _sideMenu.Position = new Vector2I(Mathf.RoundToInt(at.X), Mathf.RoundToInt(at.Y));
        _sideMenu.ResetSize();
        _sideMenu.Popup();
    }

    private void SideMenuChosen(long id)
    {
        if (_side?.Right is not { } right) return;
        switch (id)
        {
            case SideFit:
                _rig.Fit();
                right.Rig.Fit();
                _side.Fitted = false;
                break;
            case SideLinked: SetSideLinked(!_side.Linked); break;
            case SideMarks:
                right.ShowsMarks = !right.ShowsMarks;
                right.Due();
                break;
            case SideEnd: Later(EndSideBySide); break;
        }
    }

    // ---- Side by side with… : the pick list --------------------------------------------------

    private Window? _sidePick;
    private LineEdit? _sidePickFind;
    private VBoxContainer? _sidePickRows;
    private Label? _sidePickTitle;
    private bool _sidePickDragging;

    /// <summary>⋯ Model › View › Side by side with…: the other scans of the same bone first (either side, the collection's and the person's own), then every other scan; one typed name finds it.</summary>
    private void OpenSidePick()
    {
        if (_subject == null || _specimenOnShow == null || _pack == null) return;
        BuildSidePick();
        _sidePickTitle!.Text = "Side by side with the " + SideBoneWords(_specimenOnShow);
        _sidePickFind!.Text = "";
        FillSidePick();
        _sidePick!.PopupCentered(new Vector2I(Look.Px(560), Look.Px(520)));
        _sidePickFind.GrabFocus();
    }

    /// <summary>"humerus (left)": a scan's bone as said after "the".</summary>
    private string SideBoneWords(Specimen specimen)
    {
        if (_pack?.BoneById(specimen.Bone) is not { } bone) return "scan on show";
        string name = _pack.BoneDisplayName(bone);
        return name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1]) ? char.ToLowerInvariant(name[0]) + name[1..] : name;
    }

    private void BuildSidePick()
    {
        if (_sidePick != null) return;
        Window window = new()
        {
            Name = "SideBySidePick", Title = "Side by side with…", Visible = false, Transient = true, Exclusive = false, Borderless = true, Unresizable = false, WrapControls = false,
            MinSize = new Vector2I(Look.Px(420), Look.Px(300)),
        };
        _sidePick = window;
        window.CloseRequested += () => window.Hide();
        window.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) window.Hide();
        };
        AddChild(window);
        Panel backing = new() { Name = "Backing" };
        backing.AddThemeStyleboxOverride("panel", Look.Box(Look.Panel, 10, 0, Look.FieldLine));
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        window.AddChild(backing);
        MarginContainer margin = new();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach ((string side, int px) in new[] { ("margin_left", 16), ("margin_top", 10), ("margin_right", 12), ("margin_bottom", 14) }) margin.AddThemeConstantOverride(side, px);
        window.AddChild(margin);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 8);
        margin.AddChild(column);
        HBoxContainer heading = new() { Name = "Heading", MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.Move };
        heading.TooltipText = Bones.Ui.Tips.Text("Choose the scan to show beside the scan on show. Drag here to move the window");
        heading.GuiInput += e =>
        {
            switch (e)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } press: _sidePickDragging = press.Pressed; break;
                case InputEventMouseMotion motion when _sidePickDragging && (motion.ButtonMask & MouseButtonMask.Left) != 0:
                    window.Position += new Vector2I(Mathf.RoundToInt(motion.Relative.X), Mathf.RoundToInt(motion.Relative.Y));
                    break;
            }
        };
        column.AddChild(heading);
        _sidePickTitle = new Label { Name = "Title", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(_sidePickTitle, 16);
        Look.MakeStrong(_sidePickTitle);
        heading.AddChild(_sidePickTitle);
        Button close = new() { Name = "Close", Text = "×", Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(32f, 28f),
            TooltipText = Bones.Ui.Tips.Text("Close this list (Escape): nothing is opened") };
        close.Pressed += () => window.Hide();
        heading.AddChild(close);
        _sidePickFind = new LineEdit { Name = "Find", PlaceholderText = "Find a scan", ClearButtonEnabled = true,
            TooltipText = Bones.Ui.Tips.Text("Type a bone's name or a source: the list keeps the scans that match. Enter opens the first") };
        Look.FontSize(_sidePickFind, 14);
        _sidePickFind.TextChanged += _ => FillSidePick();
        _sidePickFind.TextSubmitted += _ =>
        {
            if (_sidePickRows?.FindChildren("SideBySide", "Button", true, false).OfType<Button>().FirstOrDefault() is { } first) first.EmitSignal(BaseButton.SignalName.Pressed);
        };
        column.AddChild(_sidePickFind);
        ScrollContainer scroll = new() { Name = "Scroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(scroll);
        _sidePickRows = new VBoxContainer { Name = "Rows", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _sidePickRows.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_sidePickRows);
    }

    /// <summary>The scans the pick list offers: the bone's other scans (either side), then every other, the collection's order; each a list name and a line of where it is from.</summary>
    private (List<Specimen> Same, List<Specimen> Other) SidePickScans(string find)
    {
        List<Specimen> same = new(), other = new();
        if (_pack == null || _specimenOnShow == null) return (same, other);
        string stem = _pack.BoneById(_specimenOnShow.Bone) is { } bone ? StudyKeys.BoneOf(bone) : _specimenOnShow.Bone;
        string wanted = find.Trim();
        foreach (Specimen scan in _pack.Specimens)
        {
            if (scan.Id == _specimenOnShow.Id || _marks.IsIgnored(scan.Id) || _pack.BoneById(scan.Bone) is not { } of) continue;
            if (wanted.Length > 0 && !(ScanListName(scan) + " " + scan.Provenance.Method).Contains(wanted, System.StringComparison.OrdinalIgnoreCase)) continue;
            (StudyKeys.BoneOf(of) == stem ? same : other).Add(scan);
        }
        return (same, other);
    }

    private void FillSidePick()
    {
        if (_sidePickRows == null || _pack == null || _specimenOnShow == null) return;
        foreach (Node child in _sidePickRows.GetChildren())
        {
            _sidePickRows.RemoveChild(child);
            child.QueueFree();
        }
        (List<Specimen> same, List<Specimen> other) = SidePickScans(_sidePickFind?.Text ?? "");
        string stemWords = _pack.BoneById(_specimenOnShow.Bone) is { } bone ? MixUpWords(StudyKeys.BoneOf(bone)) : "bone";
        _sidePickRows.AddChild(PickHeading($"OTHER SCANS OF THE {stemWords.ToUpperInvariant()}, EITHER SIDE"));
        if (same.Count == 0)
        {
            HBoxContainer none = new() { Name = "NoneYet" };
            Label words = new() { Text = "None yet, in the collection or your model folders.", VerticalAlignment = VerticalAlignment.Center };
            Look.FontSize(words, 13);
            words.AddThemeColorOverride("font_color", Look.Quiet);
            none.AddChild(words);
            Button more = new() { Name = "FindMore", Text = "Find more scans…", Flat = true, FocusMode = Control.FocusModeEnum.None,
                TooltipText = Bones.Ui.Tips.Text("Sources and licences: the sites where scans of real bone can be found") };
            Look.FontSize(more, 13);
            more.AddThemeColorOverride("font_color", Look.Accent);
            more.Pressed += () =>
            {
                _sidePick?.Hide();
                OpenSources();
            };
            none.AddChild(more);
            _sidePickRows.AddChild(none);
        }
        foreach (Specimen scan in same) _sidePickRows.AddChild(PickRow(scan));
        _sidePickRows.AddChild(PickHeading("ANY OTHER SCAN"));
        foreach (Specimen scan in other) _sidePickRows.AddChild(PickRow(scan));
        if (other.Count == 0)
        {
            Label nothing = new() { Text = (_sidePickFind?.Text ?? "").Trim().Length > 0 ? "No other scan matches." : "No other scan yet." };
            Look.FontSize(nothing, 13);
            nothing.AddThemeColorOverride("font_color", Look.Quiet);
            _sidePickRows.AddChild(nothing);
        }
    }

    /// <summary>A bone's name by its stem, said inside a sentence ("humerus", "hip bone").</summary>
    private string MixUpWords(string stem) => _pack == null ? stem : StudyMixUps.InWords(_pack, stem);

    private static Label PickHeading(string text)
    {
        Label heading = new() { Text = text };
        Look.FontSize(heading, 12);
        Look.MakeStrong(heading);
        heading.AddThemeColorOverride("font_color", Look.Dim);
        return heading;
    }

    private Control PickRow(Specimen scan)
    {
        PanelContainer row = new() { Name = "Scan_" + scan.Id, MouseFilter = Control.MouseFilterEnum.Pass };
        row.AddThemeStyleboxOverride("panel", Look.Box(Look.Field, 5, 6, Look.Line, 1));
        HBoxContainer line = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", 10);
        row.AddChild(line);
        VBoxContainer words = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        line.AddChild(words);
        Bone? bone = _pack?.BoneById(scan.Bone);
        Label name = new() { Text = bone != null && _pack != null ? _pack.BoneDisplayName(bone) : scan.Id, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(name, 14);
        Look.MakeStrong(name);
        words.AddChild(name);
        bool own = _pack?.IsOwn(scan) == true;
        string from = own ? OwnFile(scan) : SourceOf(scan);
        Label detail = new() { Text = string.Join(" · ", new[] { from, scan.Provenance.Method, own ? "your own" : "the collection" }.Where(w => w.Trim().Length > 0)), ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        Look.FontSize(detail, 12);
        detail.AddThemeColorOverride("font_color", Look.Quiet);
        words.AddChild(detail);
        Button open = new() { Name = "SideBySide", Text = "Side by side", FocusMode = Control.FocusModeEnum.None, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            TooltipText = Bones.Ui.Tips.Text("Show this scan on the right of the view, beside the scan on show: turning together at the same scale") };
        Look.FontSize(open, 13);
        string id = scan.Id;
        open.Pressed += () =>
        {
            _sidePick?.Hide();
            OpenSideBySide(id);
        };
        line.AddChild(open);
        return row;
    }

    // ---- Compare: after a miss, and from My mix-ups -----------------------------------------

    /// <summary>Compare is offered after a wrong bone in one of the three bone questions, while answers are marked as they go (not an exam, not a paper).</summary>
    private bool SessionCanCompare() =>
        _session is { Answered: true, MarksAsItGoes: true } session && !PaperOn && session.LastAnswer is { IsMixUp: true, Right: false } last
        && session.Current is { } question && ReferenceEquals(last.Question, question) && _subject != null && _pack != null;

    /// <summary>
    /// Compare after a miss (L-16): the scan asked about on the left, as the
    /// question left it, and a scan of the bone named on the right, side by
    /// side; when the bone named has no scan, the whole skeleton on the right
    /// with both lit (answer 3). Pressed again, it ends.
    /// </summary>
    private void SessionCompare()
    {
        if (!SessionCanCompare() || _session?.LastAnswer is not { } last || _session.Current is not { } question || _pack == null) return;
        if (_side is { FromMiss: true })
        {
            EndSideBySide(refit: false);
            ShowSessionWords();
            return;
        }
        if (!CompareBones(question.BoneId, last.BoneNamed, last.SideGiven, fromMiss: true))
            Notice($"The {MixUpWords(last.BoneNamed)} has no scan or model yet, and the whole skeleton is not in the collection, so there is nothing to compare with.");
        ShowSessionWords();
    }

    /// <summary>
    /// Compare a bone asked about (the scan on show is one of it) with a bone
    /// named for it: a scan of the named bone on the right (of the side named,
    /// when one was), labelled Asked and You chose; with no scan of it, the
    /// whole skeleton on the right with both lit. False when neither can be shown.
    /// </summary>
    private bool CompareBones(string askedBone, string namedStem, Bones.Core.Side? sideNamed, bool fromMiss)
    {
        if (_pack == null) return false;
        string name = StudyMixUps.NameOf(_pack, namedStem);
        if (ScanOfStem(namedStem, sideNamed) is { } scan && scan.Id != _specimenOnShow?.Id)
        {
            if (!OpenSideBySide(scan.Id, "Asked", "You chose", fromMiss)) return false;
            if (_side != null)
            {
                _side.RightWords = $"{name}  ·  its {ModelWords.One(scan)}: {PanelTitleOf(scan)}";
                ShowSideBySideWords();
            }
            return true;
        }
        return OpenSideBySideMap(askedBone, namedStem, "Asked", "You chose", $"{name}  ·  no scan or model yet: both on the whole skeleton (a map, not bone)", fromMiss);
    }

    /// <summary>
    /// The scan of a bone (by its stem) to compare with: of the side named
    /// when one was, else the first the map's card would open (D-268): the
    /// one last opened, else the collection's first. Null when it has none.
    /// </summary>
    private Specimen? ScanOfStem(string stem, Bones.Core.Side? side = null)
    {
        if (_pack == null) return null;
        List<Bone> bones = _pack.Bones.Where(b => StudyKeys.BoneOf(b) == stem).OrderBy(b => side != null && b.Side == side ? 0 : 1).ToList();
        foreach (Bone bone in bones)
            if (SkeletonMap.ScanToOpen(_pack, bone.Id, _lastScanOfBone.GetValueOrDefault(bone.Id, ""), s => _marks.IsIgnored(s.Id), ToVerify) is { } scan
                && File.Exists(ScanFileOf(_pack, scan)))
                return scan;
        return null;
    }
}
