// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// "About this scan": the whole scan's figures on one page (its size, area,
/// volume when it is closed, pieces, and how fine it is), with what its
/// record says of where it came from. The figures are worked out off the
/// main thread from the scan's surface, once for each scan on show.
/// </summary>
public partial class Main
{
    private Window? _aboutWindow;
    private RichTextLabel _aboutText = null!;
    private Button _aboutCopy = null!;
    /// <summary>The figures worked out, the surface they are for and the set-up directions they used; and the work still going on.</summary>
    private ScanFigures? _aboutFigures;
    private SurfaceGraph? _aboutSurface;
    private string _aboutDirections = "";
    private Task<ScanFigures>? _aboutTask;
    /// <summary>What the page was last filled for (the scan, the figures, the unit, the scale), so that it is filled again when one changes.</summary>
    private string _aboutFilledFor = "";
    /// <summary>The page as plain text, for copying.</summary>
    private string _aboutPlain = "";

    /// <summary>The words of the menus' line that opens it.</summary>
    private const string AboutText = "About this scan…";

    private void BuildAboutWindow()
    {
        _aboutWindow = new Window
        {
            Name = "AboutScan",
            Title = "About this scan",
            Visible = false,
            Transient = true,
            Exclusive = false,
            Unresizable = false,
            WrapControls = true,
            MinSize = new Vector2I(520, 300),
        };
        _aboutWindow.CloseRequested += () => _aboutWindow.Hide();
        _aboutWindow.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _aboutWindow.Hide();
        };
        AddChild(_aboutWindow);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _aboutWindow.AddChild(backing);
        MarginContainer margin = new();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) margin.AddThemeConstantOverride(side, 14);
        _aboutWindow.AddChild(margin);
        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);
        _aboutText = new RichTextLabel
        {
            Name = "AboutText",
            BbcodeEnabled = true,
            // A set height that fits the app's window, the rest scrolled to: the page is longer than a 900-line screen allows.
            FitContent = false,
            ScrollActive = true,
            SelectionEnabled = true,
            CustomMinimumSize = new Vector2(580f, 420f),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        Bones.Ui.Look.FontSize(_aboutText, 15, "normal_font_size");
        Bones.Ui.Look.FontSize(_aboutText, 15, "bold_font_size");
        column.AddChild(_aboutText);
        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 10);
        column.AddChild(buttons);
        _aboutCopy = new Button
        {
            Text = "Copy",
            TooltipText = Bones.Ui.Tips.Text("Put all of this on the clipboard as text, to paste into notes or a lab book"),
            CustomMinimumSize = new Vector2(110f, 36f),
        };
        _aboutCopy.Pressed += () => DisplayServer.ClipboardSet(_aboutPlain);
        buttons.AddChild(_aboutCopy);
        Button close = new() { Text = "Close", CustomMinimumSize = new Vector2(110f, 36f), TooltipText = Bones.Ui.Tips.Text("Close this window (Escape)") };
        close.Pressed += () => _aboutWindow.Hide();
        buttons.AddChild(close);
    }

    /// <summary>Open "About this scan" for the scan on show. Its figures follow once they are worked out.</summary>
    private void OpenAboutScan()
    {
        if (_specimenOnShow == null) return;
        if (_aboutWindow == null) BuildAboutWindow();
        // The figures come from the scan's surface: have it prepared if it is not yet.
        if (_surface == null) EnsureSurface();
        FillAbout();
        if (!IsInsideTree()) return;
        if (_aboutWindow!.Visible)
        {
            _aboutWindow.GrabFocus();
            return;
        }
        // As tall as the app's window allows, leaving room for the window's title, its buttons and a margin.
        float room = GetViewport().GetVisibleRect().Size.Y;
        _aboutText.CustomMinimumSize = new Vector2(580f, Mathf.Clamp(room - 230f, 240f, 640f));
        _aboutWindow.ResetSize();
        _aboutWindow.PopupCentered();
    }

    /// <summary>For tests: whether the page, its title bar included, lies inside the app's window.</summary>
    private bool AboutFitsInWindow()
    {
        if (_aboutWindow == null) return false;
        Vector2 room = GetViewport().GetVisibleRect().Size;
        int title = _aboutWindow.GetThemeConstant("title_height");
        return _aboutWindow.Position.Y - title >= 0 && _aboutWindow.Position.Y + _aboutWindow.Size.Y <= room.Y
            && _aboutWindow.Position.X >= 0 && _aboutWindow.Position.X + _aboutWindow.Size.X <= room.X;
    }

    /// <summary>For tests: whether the page is open, its text as it would be copied, and waiting for its figures.</summary>
    private bool AboutIsOpen => _aboutWindow is { Visible: true };
    private string AboutTextNow => _aboutPlain;
    private void FinishAboutNow()
    {
        _surfaceTask?.Wait();
        PollSurface();
        PollAbout();
        _aboutTask?.Wait();
        PollAbout();
    }

    /// <summary>Each frame: start or collect the figures for the scan on show, and fill the page again when what it shows has changed.</summary>
    private void PollAbout()
    {
        if (_aboutWindow == null) return;
        string directions = AboutDirectionsWord();
        if (_aboutTask is { IsCompleted: true } task)
        {
            _aboutTask = null;
            // Figures for a surface that has since gone are dropped.
            if (task.IsCompletedSuccessfully && ReferenceEquals(_aboutSurface, _surface)) _aboutFigures = task.Result;
        }
        // Figures for another surface, or other set-up directions, are dropped; new ones are worked out while the page is open.
        bool stale = !ReferenceEquals(_aboutSurface, _surface) || _aboutDirections != directions;
        if (stale && _aboutTask == null)
        {
            _aboutFigures = null;
            if (_surface != null && (_aboutWindow.Visible || AboutPartOpen))
            {
                SurfaceGraph surface = _surface;
                ModelOrientation? orientation = _modelPanel.Model?.Views.Orientation;
                _aboutSurface = surface;
                _aboutDirections = directions;
                _aboutTask = LongWork.Start(() => ScanFigures.Of(surface, orientation));
            }
        }
        if ((_aboutWindow.Visible || AboutPartOpen) && AboutKey() != _aboutFilledFor) FillAbout();
    }

    /// <summary>The right edge's About this scan part is open and can be seen: its figures are worked out as for the window.</summary>
    private bool AboutPartOpen => _aboutPart != null && _aboutPart.Open && !_rightDock.Collapsed;

    /// <summary>The scan's set-up directions as one word: the figures along the body's directions follow them.</summary>
    private string AboutDirectionsWord() => _modelPanel.Model?.Views.Orientation is { } o
        ? string.Join(",", o.Superior.Concat(o.Right).Concat(o.Anterior).Select(v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))
        : "";

    private string AboutKey() =>
        $"{_specimenOnShow?.Id}|{(_aboutFigures == null ? 0 : _aboutFigures.GetHashCode())}|{_surface != null}|{Measure.Unit}|{Measure.ModelScale}|{Measure.ScaleUnconfirmed}";

    /// <summary>Fill the page: the scan's name and record, then its figures, or what they are waiting on.</summary>
    private void FillAbout()
    {
        if (_aboutWindow == null) return;
        _aboutFilledFor = AboutKey();
        List<(string Heading, List<string> Lines)> parts = new();
        Specimen? scan = _specimenOnShow;
        if (scan == null)
        {
            _aboutText.Text = "No scan is on show.";
            _aboutPlain = _aboutText.Text;
            if (_aboutPartText != null) _aboutPartText.Text = _aboutText.Text;
            return;
        }
        string title = ScanListName(scan);
        _aboutWindow.Title = "About this scan: " + title;
        parts.Add(("Record", AboutRecord(scan)));
        if (_aboutFigures is { } figures && ReferenceEquals(_aboutSurface, _surface)) parts.AddRange(figures.Lines());
        else parts.Add(("Figures", new List<string> { _surface == null ? "Preparing the scan's surface…" : "Working out the figures…" }));

        System.Text.StringBuilder rich = new(), plain = new();
        rich.Append("[b]").Append(Escape(title)).Append("[/b]\n");
        plain.Append(title).Append('\n');
        foreach ((string heading, List<string> lines) in parts)
        {
            rich.Append("\n[b]").Append(Escape(heading)).Append("[/b]\n");
            plain.Append('\n').Append(heading).Append('\n');
            foreach (string line in lines)
            {
                rich.Append(Escape(line)).Append('\n');
                plain.Append(line).Append('\n');
            }
        }
        _aboutText.Text = rich.ToString().TrimEnd();
        _aboutPlain = plain.ToString().TrimEnd() + "\n";
        _aboutCopy.Disabled = _aboutFigures == null;
        // The same page in the right edge's About this scan part, without the scan's name, which is over the view.
        if (_aboutPartText != null)
        {
            _aboutPartText.Text = rich.ToString()[(rich.ToString().IndexOf('\n') + 1)..].Trim();
            _aboutPartCopy.Disabled = _aboutFigures == null;
        }
        // The page keeps its size as its text changes: the text scrolls within it.
    }

    private static string Escape(string text) => text.Replace("[", "[lb]");

    /// <summary>What the scan's record says: what it is, where it came from, how it was scanned, its units, and anything still to confirm.</summary>
    private List<string> AboutRecord(Specimen scan)
    {
        List<string> lines = new();
        bool own = _pack?.IsOwn(scan) ?? false;
        string kind = DescribeKind(scan);
        lines.Add(own ? "Your own scan, from your model folders: " + OwnFile(scan) : char.ToUpperInvariant(kind[0]) + kind[1..] + " in the collection");
        Provenance from = scan.Provenance;
        if (!own && from.Attribution.Trim().Length > 0) lines.Add("Credit: " + from.Attribution.Trim());
        else if (!own && from.Source.Trim().Length > 0) lines.Add("Source: " + from.Source.Trim());
        if (from.Licence.Trim().Length > 0) lines.Add("Licence: " + from.Licence.Trim());
        if (from.Method.Trim().Length > 0) lines.Add("How it was scanned: " + from.Method.Trim());
        if (from.Resolution.Trim().Length > 0) lines.Add("Resolution: " + from.Resolution.Trim());
        if (from.Repairs.Count > 0) lines.Add("Changes made to the mesh: " + string.Join("; ", from.Repairs));
        ModelScale scale = _modelPanel.Model?.Product.Scale ?? new ModelScale();
        lines.Add(scale.Confirmed
            ? $"Units: {(Measure.Unit == LengthUnit.Inches ? "shown in inches" : "millimetres")}; the scale is confirmed{(scale.ConfirmedBy == ModelScale.ByFile ? " by the scan's file" : " by a person")}."
            : "Units: the scale is not confirmed, so every size here is marked (?) while the warning is shown: the model's menu › This scan › Units and scale… settles it.");
        if (scan.Review.Trim().Length > 0) lines.Add("To confirm: " + scan.Review.Trim());
        return lines;
    }
}
