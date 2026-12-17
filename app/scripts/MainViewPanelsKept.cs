// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Ui;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// View panels, step four (VP-4, to the approved P1 page; answer
/// 3 of 2026-12-02, D-221): the panels are kept. Between runs, with the
/// window's layout (P1-prefs: Between runs, Keep them or Start without;
/// Keep them until Preferences has its window, VP-5): the panels open over
/// the scan on show are kept as they change and as Bones closes, and open
/// again at the next start once that scan is on show. With a bookmark:
/// Bookmark this view keeps the panels open over the view with it, and
/// going to the bookmark opens them in place of those open (a bookmark that
/// keeps none leaves the panels open as they are). Each keeps its scan (the
/// scan on show, or another, to compare), its view, its name, its link
/// (with its turning relative to the main view, so that it keeps its side),
/// Show marks and measurements, its own display, its place over the view
/// (as shares of the view, for a window of another size) and which was in
/// use. A panel's menu › Bookmark this panel's view keeps its scan and view
/// as a bookmark of their own, its picture taken from the panel; Picture of
/// this panel… is in MainPictures.cs.
/// </summary>
public partial class Main
{
    /// <summary>P1-prefs' Between runs: Keep them (as Bones starts) or Start without. Its line in Preferences comes with VP-5; kept in the layout.</summary>
    private bool _panelsBetweenRuns = true;
    /// <summary>The panels kept with the layout, waiting at start for their scan to be on show: then opened; dropped if another is shown first.</summary>
    private (string Scan, List<KeptPanel> Panels)? _panelsToRestore;
    /// <summary>Frames the view has stood at one size with the scan on show, before the kept panels are placed in it.</summary>
    private int _restoreFrames;
    /// <summary>The panels as the layout last kept them, as they were last looked at, and when: the layout is written again once they have changed and stood still a moment.</summary>
    private string _panelsKeptText = "", _panelsSeenText = "";
    private ulong _panelsSeenAt, _panelsLookedAt;
    /// <summary>
    /// Panels just opened at kept places, with their places as shares of the
    /// view: placed again from them if the view changes size in the next few
    /// frames (the line under the scan's name that counts the panels takes a
    /// line of the view as they open), so that they sit where they were kept.
    /// </summary>
    private readonly List<(ViewPanel Panel, double[] Place)> _placesSettling = new();
    private int _placesSettleFrames;
    private const int PlacesSettleFrames = 12;

    // ---- Keeping them ---------------------------------------------------------------------------

    /// <summary>The open view panels as a bookmark or the layout keeps them, in the order they were opened.</summary>
    private List<KeptPanel> KeepPanels()
    {
        List<KeptPanel> kept = new();
        if (_viewPanelLayer == null) return kept;
        Vector2 room = _viewPanelLayer.Size;
        foreach (ViewPanel panel in _viewPanels)
        {
            if (!IsInstanceValid(panel)) continue;
            HeldScan? held = HeldOf(panel);
            Quaternion turn = panel.Rig.Orientation;
            float distance = panel.Rig.Distance;
            // The spot in the middle of its view, so that a view slid off centre is kept as it was seen.
            Vector3 centre = panel.Rig.ViewCentre;
            if (held is { IsReady: false })
            {
                // Its other scan still being read: the view it waits to show, or its scan's starting view (no distance).
                if (_panelsWaiting.TryGetValue(panel, out PanelView? waiting) && waiting is { } wanted) (turn, distance, centre) = (wanted.Turn, wanted.Distance, wanted.Pivot);
                else distance = 0f;
            }
            PanelDisplay display = DisplayOf(panel);
            Quaternion relation = panel.Relation;
            kept.Add(new KeptPanel
            {
                Scan = held?.Specimen.Id ?? "",
                Name = panel.Title,
                Named = panel.NamedByPerson,
                Orientation = new double[] { turn.X, turn.Y, turn.Z, turn.W },
                Distance = distance,
                Centre = new double[] { centre.X, centre.Y, centre.Z },
                Linked = panel.Linked,
                Relation = new double[] { relation.X, relation.Y, relation.Z, relation.W },
                Marks = panel.ShowsMarks,
                OwnDisplay = !display.AsMain,
                Surface = display.AsMain ? "" : SurfaceWord(display.Surface),
                Relief = display.AsMain ? "" : KeptPanels.ReliefWords[(int)display.Relief],
                Map = display.AsMain ? "" : KeptPanels.MapWords[(int)display.Map],
                Place = room.X >= 1f && room.Y >= 1f
                    ? new double[] { panel.Position.X / room.X, panel.Position.Y / room.Y, panel.Size.X / room.X, panel.Size.Y / room.Y }
                    : (double[])KeptPanels.StartingPlace.Clone(),
                InUse = panel == _panelInUse,
            });
        }
        return KeptPanels.Kept(kept);
    }

    // ---- Opening them again ---------------------------------------------------------------------

    /// <summary>
    /// Open view panels as a bookmark or the layout kept them, over the scan
    /// on show: each with its scan, view, name, link, marks, display and
    /// place, the one that was in use in front. A panel of a scan that is no
    /// longer here is left out and counted in <paramref name="gone"/>; those
    /// past the limit are refused with the limit's word, nothing closed.
    /// Returns how many opened.
    /// </summary>
    private int OpenKeptPanels(IReadOnlyList<KeptPanel> kept, out int gone)
    {
        gone = 0;
        if (_subject == null || _specimenOnShow == null || _pack == null) return 0;
        _placesSettling.Clear();
        int opened = 0, refused = 0;
        ViewPanel? inUse = null;
        foreach (KeptPanel one in kept)
        {
            if (_viewPanels.Count >= _viewPanelLimit)
            {
                refused++;
                continue;
            }
            if (OpenKeptPanel(one, ref gone) is not { } panel) continue;
            opened++;
            if (one.InUse) inUse = panel;
        }
        if (inUse != null) UsePanel(inUse);
        if (opened > 0) _placesSettleFrames = PlacesSettleFrames;
        if (refused > 0) ShowPanelLimit(refused == 1 ? "One of the view panels kept could not be opened. " : $"{refused} of the view panels kept could not be opened. ");
        return opened;
    }

    /// <summary>A kept place, as shares of the view, in the view as it is now; null while the view has no size yet.</summary>
    private Rect2? PlaceInView(double[] shares)
    {
        Vector2 room = _viewPanelLayer.Size;
        if (room.X < 1f || room.Y < 1f) return null;
        return new Rect2((float)shares[0] * room.X, (float)shares[1] * room.Y, (float)shares[2] * room.X, (float)shares[3] * room.Y);
    }

    private ViewPanel? OpenKeptPanel(KeptPanel kept, ref int gone)
    {
        Quaternion Turning(double[] q) => new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]).Normalized();
        Quaternion turn = Turning(kept.Orientation);
        Quaternion? relation = kept.Linked ? Turning(kept.Relation) : null;
        Rect2? place = PlaceInView(kept.Place);
        // No distance: a panel of another scan kept while that scan was still being read opens at its starting view.
        PanelView? view = kept.Distance > 0 ? new PanelView(turn, (float)kept.Distance, V(kept.Centre), relation) : null;
        ViewPanel? panel;
        if (kept.Scan.Length == 0 || kept.Scan == _specimenOnShow?.Id)
        {
            PanelView here = view ?? new PanelView(_rig.Orientation, _rig.Distance, _rig.Pivot, relation);
            panel = NewViewPanel(kept.Name, here.Turn, here.Distance, here.Pivot, place, kept.Linked, here.Relation);
        }
        else
        {
            // Another scan, to compare (VP-3): read again as Open into existing view reads it.
            if (ScanById(kept.Scan) is not { } specimen || _pack == null || !File.Exists(ScanFileOf(_pack, specimen)))
            {
                gone++;
                return null;
            }
            HeldScan held = HoldScan(specimen);
            panel = NewHeldPanel(kept.Name, held, view, place, kept.Linked);
            if (panel == null && !_panelScans.ContainsValue(held)) ReleaseHeld(held);
        }
        if (panel == null) return null;
        if (place != null) _placesSettling.Add((panel, kept.Place));
        if (kept.Named) panel.SetTitle(kept.Name, byPerson: true);
        panel.ShowsMarks = kept.Marks;
        if (kept.OwnDisplay)
        {
            PanelDisplay display = DisplayOf(panel);
            display.AsMain = false;
            display.Surface = SurfaceOfWord(kept.Surface) ?? SurfaceMode.AsScanned;
            display.Relief = (Relief)Mathf.Max(0, System.Array.IndexOf(KeptPanels.ReliefWords, kept.Relief));
            display.Map = (ColourMap)Mathf.Max(0, System.Array.IndexOf(KeptPanels.MapWords, kept.Map));
            panel.Due();
        }
        return panel;
    }

    /// <summary>Going to a bookmark that keeps view panels: they open in place of those open, once its scan is on show.</summary>
    private void OpenBookmarkPanels(Bookmark bookmark)
    {
        // Panels kept with the layout and not yet opened give way to the bookmark's.
        _panelsToRestore = null;
        CloseEveryViewPanel();
        OpenKeptPanels(bookmark.Panels, out int gone);
        if (gone > 0)
            Notice(gone == 1 ? $"{bookmark.Name}: one of its view panels showed a scan that is no longer here, so it was left out."
                : $"{bookmark.Name}: {gone} of its view panels showed scans that are no longer here, so they were left out.");
    }

    // ---- With the window's layout, between runs -------------------------------------------------

    /// <summary>The panels as the layout keeps them, as one line: the scan they are over and the panels; empty for none.</summary>
    private string KeptPanelsLine()
    {
        if (_panelsToRestore is { } waiting) return waiting.Scan + "|" + KeptPanels.ToText(waiting.Panels);
        if (!_panelsBetweenRuns || _specimenOnShow == null || _viewPanels.Count == 0) return "";
        return _specimenOnShow.Id + "|" + KeptPanels.ToText(KeepPanels());
    }

    /// <summary>Into the layout: Between runs, and the panels open over the scan on show (those still waiting to open at start, as they were).</summary>
    private void SaveKeptPanels(ConfigFile file)
    {
        file.SetValue("panels", "between_runs", _panelsBetweenRuns ? "keep" : "start-without");
        string line = KeptPanelsLine();
        int bar = line.IndexOf('|');
        file.SetValue("panels", "scan", bar > 0 ? line[..bar] : "");
        file.SetValue("panels", "kept", bar > 0 ? line[(bar + 1)..] : "");
        _panelsKeptText = line;
    }

    /// <summary>From the layout, at start: Between runs, and the panels kept, to open once their scan is on show.</summary>
    private void ReadKeptPanels(ConfigFile file)
    {
        _panelsBetweenRuns = file.GetValue("panels", "between_runs", "keep").AsString() != "start-without";
        string scan = file.GetValue("panels", "scan", "").AsString();
        List<KeptPanel> panels = KeptPanels.FromText(file.GetValue("panels", "kept", "").AsString());
        _panelsToRestore = _panelsBetweenRuns && scan.Length > 0 && panels.Count > 0 ? (scan, panels) : null;
        _restoreFrames = 0;
    }

    /// <summary>
    /// Each frame (from PollViewPanels): the panels kept with the layout open
    /// once their scan is on show and the view has stood at one size for a
    /// few frames (so that their places are taken from the view as it is
    /// laid out); if another scan is shown first, they are dropped. Then the
    /// layout is written again when the open panels have changed and stood
    /// still a moment.
    /// </summary>
    private void PollKeptPanels(bool resized)
    {
        if (_placesSettling.Count > 0)
        {
            // Panels just opened at kept places: placed again in the view as it is laid out with them open.
            if (resized)
                foreach ((ViewPanel panel, double[] place) in _placesSettling)
                    if (_viewPanels.Contains(panel) && PlaceInView(place) is { } again) panel.Place(again);
            if (--_placesSettleFrames <= 0) _placesSettling.Clear();
        }
        if (_panelsToRestore is { } waiting)
        {
            if (_subject == null || ScanIsLoading || resized) _restoreFrames = 0;
            else if (_specimenOnShow?.Id != waiting.Scan) _panelsToRestore = null;
            else if (_viewPanelLayer.Size.X >= 1f && _viewPanelLayer.Size.Y >= 1f && ++_restoreFrames >= 3)
            {
                _panelsToRestore = null;
                int opened = OpenKeptPanels(waiting.Panels, out int gone);
                if (gone > 0) GD.Print($"{gone} of the view panels kept showed scans that are no longer here; {opened} opened again.");
            }
        }
        WatchPanelsForLayout();
    }

    /// <summary>Write the layout again when the panels kept would differ from what it holds, once they have stood still a moment (not every frame of a turn).</summary>
    private void WatchPanelsForLayout()
    {
        if (!LayoutIsKept || !_interfaceBuilt || _panelsToRestore != null) return;
        ulong now = Time.GetTicksMsec();
        if (now - _panelsLookedAt < 500) return;
        _panelsLookedAt = now;
        string line = KeptPanelsLine();
        if (!PanelsLayoutDue(line, now)) return;
        _panelsKeptText = line;
        SaveLayout();
    }

    /// <summary>Whether the layout is to be written now for the panels, as they are now (<paramref name="line"/>): once they differ from what it holds and have stood still a second.</summary>
    private bool PanelsLayoutDue(string line, ulong now)
    {
        if (line != _panelsSeenText)
        {
            _panelsSeenText = line;
            _panelsSeenAt = now;
            return false;
        }
        return line != _panelsKeptText && now - _panelsSeenAt >= 1000;
    }

    // ---- A panel's menu › Bookmark this panel's view --------------------------------------------

    /// <summary>A panel's scan and view as a bookmark keeps a view: the scan it shows, its turn, zoom and centre, how it draws the scan, and the section of the scan on show (another scan is never cut). Null while its scan is not there.</summary>
    private BookmarkView? PanelBookmarkView(ViewPanel panel)
    {
        if (_pack == null || !_viewPanels.Contains(panel)) return null;
        HeldScan? held = HeldOf(panel);
        if (held != null ? !held.IsReady : _subject == null) return null;
        if ((held?.Specimen ?? _specimenOnShow) is not { } scan || _pack.BoneById(scan.Bone) is not { } bone) return null;
        Quaternion turn = panel.Rig.Orientation;
        Vector3 centre = panel.Rig.ViewCentre;
        PanelDisplay display = DisplayOf(panel);
        return new BookmarkView(scan.Id, _pack.BoneDisplayName(bone), new double[] { turn.X, turn.Y, turn.Z, turn.W }, panel.Rig.Distance, new double[] { centre.X, centre.Y, centre.Z },
            SurfaceWord(display.AsMain ? _surfaceMode : display.Surface), held == null ? SectionWord() : "");
    }

    /// <summary>
    /// A panel's menu › Bookmark this panel's view: its scan and view kept as
    /// a bookmark (no panels with it), named by its bone and the panel, to
    /// come back to in the main view; its picture taken from the panel.
    /// Returns the bookmark, or null while the panel's scan is not there.
    /// </summary>
    private Bookmark? BookmarkPanelView(ViewPanel panel)
    {
        if (PanelBookmarkView(panel) is not { } view) return null;
        string name = panel.Title.StartsWith(view.BoneName, System.StringComparison.OrdinalIgnoreCase) ? panel.Title : $"{view.BoneName} · {panel.Title}";
        Bookmark bookmark = _bookmarksPanel.AddView(view, name: name, picture: false);
        TakeBookmarkPicture(bookmark.Id, panel);
        return bookmark;
    }
}
