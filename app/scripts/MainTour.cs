// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Tours (L-32; page S4's board S4-tour, D-255): a folder of bookmarks
/// played in order, in a strip over the view. The strip has the tour's
/// name, "stop 3 of 7", Back, Next, Stops ▾ (the list of its stops) and ×
/// to stop, and under them the stop's name with its speaker and its note.
/// Each stop goes to its bookmark as Go to it does, so a tour can cross
/// scans; the bone turns freely at a stop. Page Down and Page Up go on
/// and back, Escape stops. Started from a bookmark folder's right-click ›
/// Play as a tour. The Bookmarks panel is not needed while it plays.
/// Nothing is kept: a tour is its folder, made and shared as bookmarks are.
/// </summary>
public partial class Main
{
    private TourPlay? _tour;
    private PanelContainer? _tourStrip;
    private HFlowContainer _tourRow = null!;
    private Label _tourName = null!, _tourCount = null!, _tourStopName = null!, _tourNote = null!;
    private Button _tourBack = null!, _tourNext = null!, _tourStops = null!, _tourStop = null!;
    private SpeakerButton _tourSpeaker = null!;
    private PopupMenu? _tourMenu;
    private string _tourSaidFor = "";

    /// <summary>A tour is playing.</summary>
    private bool TourOn => _tour != null;

    /// <summary>Play a folder of bookmarks as a tour, from its first stop.</summary>
    private void StartTour(string folderId)
    {
        if (StudySessionOn || _sessionEndOn) return;
        TourPlay tour = new(_bookmarks, folderId);
        if (tour.Stops.Count == 0)
        {
            Notice("Play as a tour: this folder has no bookmark yet. Bookmark the views you want as its stops, in order, and write a note on each.");
            return;
        }
        LeaveLearn();
        _tour = tour;
        _tourSaidFor = "";
        TourGoTo(0);
    }

    /// <summary>Stop the tour: its strip goes; the view stays where the last stop left it.</summary>
    private void StopTour()
    {
        if (_tour == null) return;
        _tour = null;
        if (_tourStrip != null) _tourStrip.Visible = false;
        PlaceCoverStrip();
    }

    /// <summary>Go to a stop of the tour: its bookmark is gone to as Go to it does, and the strip shows its name and note.</summary>
    private void TourGoTo(int stop)
    {
        if (_tour is not { } tour || !tour.GoTo(stop)) return;
        if (_bookmarks.Find(tour.StopId) != null) GoToBookmark(tour.StopId);
        ShowTourStrip();
        string saidFor = $"{tour.FolderId}|{tour.At}";
        if (saidFor != _tourSaidFor)
        {
            _tourSaidFor = saidFor;
            SayByItself(_bookmarks.Find(tour.StopId)?.Name ?? "");
        }
    }

    /// <summary>Each frame: a tour stops when a study session starts or its folder is removed; its strip keeps its place.</summary>
    private void PollTour()
    {
        if (_tour is not { } tour) return;
        if (StudySessionOn || !_bookmarks.IsFolder(tour.FolderId))
        {
            StopTour();
            return;
        }
        PlaceTourStrip();
    }

    private void EnsureTourStrip()
    {
        if (_tourStrip != null) return;
        _tourStrip = new PanelContainer { Name = "TourStrip", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop };
        _tourStrip.AddThemeStyleboxOverride("panel", Bones.Ui.Look.Box(Bones.Ui.Look.Panel, 6, 8, Bones.Ui.Look.Accent));
        _tourStrip.TooltipText = Bones.Ui.Tips.Text("A tour: a folder of bookmarks played in order. The bone turns freely at each stop. The Bookmarks panel is not needed while it plays");
        VBoxContainer rows = new() { Name = "Rows", MouseFilter = Control.MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 4);
        // The first line flows onto a second where the view's middle is narrow.
        _tourRow = new HFlowContainer { Name = "TourRow", MouseFilter = Control.MouseFilterEnum.Ignore };
        _tourRow.AddThemeConstantOverride("h_separation", 10);
        _tourRow.AddThemeConstantOverride("v_separation", 6);
        Label tag = new() { Name = "Tag", Text = "TOUR", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        Bones.Ui.Look.FontSize(tag, 11);
        Bones.Ui.Look.MakeStrong(tag);
        tag.AddThemeColorOverride("font_color", Bones.Ui.Look.Window);
        tag.AddThemeStyleboxOverride("normal", Bones.Ui.Look.Box(Bones.Ui.Look.Accent, 3, 3));
        _tourRow.AddChild(tag);
        _tourName = new Label { Name = "TourName", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_tourName, 13);
        Bones.Ui.Look.MakeStrong(_tourName);
        _tourRow.AddChild(_tourName);
        _tourCount = new Label { Name = "TourCount", VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tourCount.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_tourCount, 13);
        _tourRow.AddChild(_tourCount);
        _tourBack = BannerButton("TourBack", "‹ Back", "Back to the stop before this one (Page Up)", () => TourGoTo((_tour?.At ?? 0) - 1));
        _tourRow.AddChild(_tourBack);
        _tourNext = BannerButton("TourNext", "Next ›", "On to the next stop (Page Down)", () => TourGoTo((_tour?.At ?? 0) + 1));
        _tourRow.AddChild(_tourNext);
        _tourStops = BannerButton("TourStops", "Stops ▾", "The tour's stops, in order: choose one to go to it", OpenTourStops);
        _tourRow.AddChild(_tourStops);
        _tourStop = BannerButton("TourStop", "×", "Stop the tour (Escape): the view stays as it is", StopTour);
        _tourRow.AddChild(_tourStop);
        rows.AddChild(_tourRow);
        // The stop: its name with a speaker, and its note.
        HBoxContainer stop = new() { Name = "Stop", MouseFilter = Control.MouseFilterEnum.Ignore };
        stop.AddThemeConstantOverride("separation", 8);
        _tourStopName = new Label { Name = "StopName", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_tourStopName, 16);
        Bones.Ui.Look.MakeStrong(_tourStopName);
        stop.AddChild(_tourStopName);
        _tourSpeaker = NewSpeaker("SayStop", () => _tour is { } tour ? _bookmarks.Find(tour.StopId)?.Name ?? "" : "");
        stop.AddChild(_tourSpeaker);
        rows.AddChild(stop);
        _tourNote = new Label { Name = "StopNote", AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore };
        Bones.Ui.Look.FontSize(_tourNote, 13);
        _tourNote.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        rows.AddChild(_tourNote);
        _tourStrip.AddChild(rows);
        // Over the view, not laid out with it (as the covered names' strip is).
        _tourStrip.TopLevel = true;
        _tourStrip.ZIndex = 5;
        _viewArea.AddChild(_tourStrip);
    }

    private void ShowTourStrip()
    {
        if (_tour is not { } tour)
        {
            if (_tourStrip != null) _tourStrip.Visible = false;
            return;
        }
        EnsureTourStrip();
        Bookmark? stop = _bookmarks.Find(tour.StopId);
        // A long name is cut short, so that the strip's first line keeps its buttons in reach; the whole name is in its tooltip.
        _tourName.Text = tour.Name.Length > 36 ? tour.Name[..35].TrimEnd() + "…" : tour.Name;
        _tourName.TooltipText = Bones.Ui.Tips.Text($"The tour being played: the folder \"{tour.Name}\"");
        _tourName.MouseFilter = Control.MouseFilterEnum.Pass;
        _tourCount.Text = tour.CountWords;
        _tourBack.Disabled = !tour.CanGoBack;
        _tourNext.Disabled = !tour.CanGoOn;
        _tourStopName.Text = stop == null ? "This stop's bookmark has been removed" : stop.Name.Trim().Length > 0 ? stop.Name.Trim() : "(no name)";
        _tourSpeaker.Visible = SpeakersShown && stop != null && stop.Name.Trim().Length > 0;
        _tourNote.Text = stop?.Note.Trim() ?? "";
        _tourNote.Visible = _tourNote.Text.Length > 0;
        _tourStrip!.Visible = true;
        PlaceTourStrip();
        PlaceCoverStrip();
    }

    /// <summary>Keep the tour's strip at the top left of the view's open middle, clear of the light and the turning ball; the covered names' strip stands under it.</summary>
    private void PlaceTourStrip()
    {
        if (_tourStrip is not { Visible: true } strip || _viewArea == null) return;
        Rect2 view = _viewArea.GetGlobalRect();
        // Wide enough for its first line where there is room, and never so narrow that a note is a thin column.
        float width = Mathf.Max(StripWidth(_tourRow, view), Mathf.Min(340f, view.Size.X - 48f));
        Vector2 size = new(width, strip.GetCombinedMinimumSize().Y);
        if (strip.Size != size) strip.Size = size;
        Vector2 at = new(view.Position.X + 24f, view.Position.Y + 14f + StripsAbove(strip));
        if (strip.GlobalPosition != at) strip.GlobalPosition = at;
    }

    /// <summary>Stops ▾: the tour's stops in order, the one on show ticked; choosing one goes to it.</summary>
    private void OpenTourStops()
    {
        if (_tour is not { } tour) return;
        if (_tourMenu == null)
        {
            _tourMenu = new PopupMenu { Name = "TourMenu" };
            _tourMenu.IdPressed += id => TourGoTo((int)id);
            AddChild(_tourMenu);
        }
        _tourMenu.Clear(false);
        foreach ((int Id, string Text, bool Here) line in TourStopLines())
        {
            _tourMenu.AddRadioCheckItem(line.Text, line.Id);
            _tourMenu.SetItemChecked(line.Id, line.Here);
            _tourMenu.SetItemTooltip(line.Id, Bones.Ui.Tips.Text(line.Here ? "The stop on show" : "Go to this stop"));
        }
        Vector2 at = _tourStops.GetGlobalRect().Position + new Vector2(0f, _tourStops.Size.Y);
        _tourMenu.Position = new Vector2I((int)at.X, (int)at.Y);
        _tourMenu.ResetSize();
        _tourMenu.Popup();
    }

    /// <summary>The lines of Stops ▾ as they stand: each stop's number and name, and which is on show.</summary>
    private List<(int Id, string Text, bool Here)> TourStopLines()
    {
        List<(int, string, bool)> lines = new();
        if (_tour is not { } tour) return lines;
        for (int i = 0; i < tour.Stops.Count; i++)
            lines.Add((i, TourPlay.StopLine(i, _bookmarks.Find(tour.Stops[i])?.Name ?? "(removed)"), i == tour.At));
        return lines;
    }

    /// <summary>A tour's keys: Page Down and Page Up go on and back (as between bookmarks, but within the tour); Escape stops it.</summary>
    private bool TourKey(InputEventKey key)
    {
        if (_tour is not { } tour || StudySessionOn || !key.Pressed || key.Echo || key.AltPressed || key.CtrlPressed || key.MetaPressed || key.ShiftPressed) return false;
        if (GetViewport().GuiGetFocusOwner() is LineEdit { Editable: true }) return false;
        switch (key.Keycode)
        {
            case Key.Pagedown: TourGoTo(tour.At + 1); return true;
            case Key.Pageup: TourGoTo(tour.At - 1); return true;
            case Key.Escape: StopTour(); return true;
        }
        return false;
    }
}
