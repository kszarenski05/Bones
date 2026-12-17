// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bones.Core;
using Godot;

namespace Bones;

/// <summary>
/// Maps prepared in the background (R-40): once a scan is on show and
/// settled, its maps (curvature at medium, fine and broad detail, and the
/// thickness) are worked out quietly on the long-work threads, below the
/// window's priority and after anything the person is waiting for, and
/// kept on the computer, so that choosing a colour map shows it at once.
/// While that goes on, "Preparing maps…" is on the line at the foot of the
/// view; clicking it stops the preparing for this scan. Background work
/// stands still while the person turns the model or draws.
/// </summary>
public partial class Main
{
    /// <summary>Whether maps are prepared in the background: in the app, yes; in a test run only when a test asks for it.</summary>
    private bool _prepareMaps = LayoutIsKept;
    private Task<MapFigures>? _prepTask;
    private CancellationTokenSource? _prepCancel;
    private (SurfaceGraph Surface, ColourMap Kind, SurfaceCurvature.Detail Detail)? _prepWhat;
    private Node3D? _prepFor;
    private ulong _prepSettledAt;
    private bool _prepStopped;
    /// <summary>The first of the scan's maps has been started: the words stay until all are prepared, even while held.</summary>
    private bool _prepBegun;
    /// <summary>Maps of the scan on show already prepared, or given up on, this time it is on show.</summary>
    private readonly HashSet<string> _prepDone = new();
    private bool _preparingShown;
    private ulong _handsOnAt;

    /// <summary>The words on the line at the foot of the view while maps are being prepared.</summary>
    private const string PreparingWords = "Preparing maps…";

    /// <summary>How long a scan must have been on show, still, before its maps are prepared.</summary>
    private const ulong PrepareAfterMsec = 1500;

    /// <summary>How long after the person last turned the model or drew background work stays held.</summary>
    private const ulong HandsOnMsec = 400;
    /// <summary>The same, as used: tests make it longer, since a drawn test run's frames are slow.</summary>
    private ulong _handsOnMsec = HandsOnMsec;

    /// <summary>The maps prepared for a scan, in the order they are prepared: the one a colour map starts with first.</summary>
    private static readonly (ColourMap Kind, SurfaceCurvature.Detail Detail)[] MapsToPrepare =
    {
        (ColourMap.Curvature, SurfaceCurvature.Detail.Medium),
        (ColourMap.Thickness, SurfaceCurvature.Detail.Medium),
        (ColourMap.Curvature, SurfaceCurvature.Detail.Fine),
        (ColourMap.Curvature, SurfaceCurvature.Detail.Broad),
    };

    /// <summary>Note the person's hands on the model: turning it, sliding it, zooming, rolling, painting or moving the light.</summary>
    private void WatchHandsOn()
    {
        _input.Orbit += _ => HandsOn();
        _input.Pan += _ => HandsOn();
        _input.Zoom += _ => HandsOn();
        _input.Roll += _ => HandsOn();
        _input.Paint += (_, _) => HandsOn();
        _input.LightDrag += _ => HandsOn();
    }

    private void HandsOn() => _handsOnAt = Time.GetTicksMsec();

    /// <summary>
    /// Each frame: background work is held while the person's hands are on
    /// the model (a button held, or a turn, zoom or stroke in the last moment),
    /// unless they are waiting for a map themselves.
    /// </summary>
    private void HoldBackgroundWhileHandsOn()
    {
        bool buttonDown = Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsMouseButtonPressed(MouseButton.Right) || Input.IsMouseButtonPressed(MouseButton.Middle);
        bool recently = _handsOnAt > 0 && Time.GetTicksMsec() - _handsOnAt < _handsOnMsec;
        LongWork.BackgroundHeld = _mapTask == null && (buttonDown || recently);
    }

    private static string PrepKey(SurfaceGraph surface, ColourMap kind, SurfaceCurvature.Detail detail) =>
        $"{surface.GetHashCode()}|{kind}|{(kind == ColourMap.Curvature ? detail : SurfaceCurvature.Detail.Medium)}";

    /// <summary>Stop preparing in the background (the scan was left, or the person asked for a map of their own).</summary>
    private void StopPreparingMaps()
    {
        _prepCancel?.Cancel();
        _prepCancel = null;
        _prepTask = null;
        _prepWhat = null;
    }

    /// <summary>The next map of the scan on show still to prepare, if any.</summary>
    private (ColourMap Kind, SurfaceCurvature.Detail Detail)? NextMapToPrepare(SurfaceGraph surface)
    {
        foreach ((ColourMap kind, SurfaceCurvature.Detail detail) in MapsToPrepare)
        {
            if (_prepDone.Contains(PrepKey(surface, kind, detail))) continue;
            if (_maps.Any(m => m.Surface == surface && m.Kind == kind && (kind != ColourMap.Curvature || m.Detail == detail))) continue;
            return (kind, detail);
        }
        return null;
    }

    /// <summary>Each frame: collect a map prepared, start the next once the scan has settled, and keep "Preparing maps…" on the line at the foot while it goes on.</summary>
    private void PollMapPreparation()
    {
        bool showing = false;
        try
        {
            if (!_prepareMaps || _subject == null || _specimenOnShow == null || _meshes.Count == 0)
            {
                if (_prepTask != null) StopPreparingMaps();
                return;
            }
            if (_prepFor != _subject)
            {
                StopPreparingMaps();
                _prepFor = _subject;
                _prepSettledAt = Time.GetTicksMsec();
                _prepStopped = false;
                _prepBegun = false;
                _prepDone.Clear();
            }
            if (_prepTask is { IsCompleted: true } done)
            {
                _prepTask = null;
                _prepCancel = null;
                if (_prepWhat is { } what) _prepDone.Add(PrepKey(what.Surface, what.Kind, what.Detail));
                _prepWhat = null;
                if (done.IsCompletedSuccessfully && done.Result.Surface == _surface)
                {
                    MapFigures made = done.Result;
                    _maps.RemoveAll(m => m.Surface == made.Surface && m.Kind == made.Kind && m.Detail == made.Detail);
                    _maps.Add(made);
                    while (_maps.Count > MapsKept) _maps.RemoveAt(0);
                }
            }
            if (_prepStopped) return;
            // Once begun, the words stay while any of the scan's maps is still to come, even while the work waits.
            showing = _prepBegun && (_prepTask != null || _surface == null || NextMapToPrepare(_surface) != null);
            // The scan must be whole on show, nothing the person waits for under way, and the view left alone a moment.
            if (ScanIsLoading || _subjectScan is { Pieces.Count: > 0 } || _mapTask != null)
            {
                _prepSettledAt = Time.GetTicksMsec();
                return;
            }
            if (_prepTask != null) return;
            if (Time.GetTicksMsec() - System.Math.Max(_prepSettledAt, _handsOnAt) < PrepareAfterMsec) return;
            if (_surfaceFor != _subject || _surface == null)
            {
                // The surface is needed first: it is built (or read back) on the long-work threads too.
                if (_surfaceTask == null) EnsureSurface();
                return;
            }
            SurfaceGraph surface = _surface;
            if (NextMapToPrepare(surface) is not { } next) return;
            _prepCancel = new CancellationTokenSource();
            CancellationToken cancel = _prepCancel.Token;
            _prepWhat = (surface, next.Kind, next.Detail);
            List<(int Mesh, int Part, int First, int Count)> parts = MapParts();
            string folder = MapStoreFolder(), scanId = _specimenOnShow.Id;
            _prepTask = LongWork.StartInBackground(() => MakeMap(surface, next.Kind, next.Detail, parts, folder, scanId, cancel), cancel);
            _prepBegun = true;
            showing = true;
        }
        finally
        {
            if (showing != _preparingShown)
            {
                _preparingShown = showing;
                RefreshStateLine();
            }
        }
    }

    /// <summary>"Preparing maps…" clicked: stop preparing this scan's maps (they are worked out when chosen, as before).</summary>
    private void StopPreparingForThisScan()
    {
        _prepStopped = true;
        StopPreparingMaps();
        _preparingShown = false;
        RefreshStateLine();
    }
}
