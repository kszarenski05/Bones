// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using Bones.Core;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Spin in any direction (R-02 of the rework plan): Spin turns the model on
/// its own across the screen at any angle (left to right, top to bottom,
/// the diagonals or any angle between, chosen on a dial), rolls it in the
/// plane of the screen, or turns it about one of the scan's own axes (its
/// length, breadth or depth), either way round. It is always about the
/// turning point, so the model stays where it is on the screen (D-169).
/// The direction is chosen on Spin's right-click and kept between runs.
/// Under Spin, on the Turning part, its four ways across the screen are
/// buttons of their own (left to right, right to left, top to bottom,
/// bottom to top) and "More directions…" opens the rest (as requested
/// on 2026-12-02, D-212): pressing one turns the model that way, starting
/// Spin; pressing the one it already turns stops it.
/// </summary>
public partial class Main
{
    /// <summary>What Spin turns the model about.</summary>
    public enum SpinWay { Across, Roll, ScanAxis }

    private const int SpinLeftToRight = 1, SpinRightToLeft = 2, SpinTopToBottom = 3, SpinBottomToTop = 4, SpinDiagonalDown = 5, SpinDiagonalUp = 6,
        SpinAnyAngle = 7, SpinRollClockwise = 8, SpinRollAnticlockwise = 9, SpinLongAxis = 10, SpinMiddleAxis = 11, SpinShortAxis = 12, SpinReverse = 13;

    private SpinWay _spinWay = SpinWay.Across;
    /// <summary>Across the screen: the way the model's front moves, in degrees, 0 left to right and 90 top to bottom. Right to left, as Spin always turned, as the app starts.</summary>
    private float _spinAngle = 180f;
    /// <summary>Rolling or about a scan's axis: 1 or -1, which way round.</summary>
    private int _spinSign = 1;
    /// <summary>About a scan's axis: 0 its length, 1 its breadth, 2 its depth.</summary>
    private int _spinAxis;
    private PopupMenu? _spinMenu;
    private PopupPanel? _spinDialPanel;
    private SpinDial? _spinDial;
    private Label? _spinDialWords;
    private Bones.Ui.ChoiceRow? _spinAcrossRow, _spinUpDownRow;
    private Label? _spinWayNow;
    private Button? _spinMoreWays;
    /// <summary>The scan's own three axes, in its own coordinates, for the scan they were worked out for.</summary>
    private (Node3D For, Vector3[] Axes)? _scanAxes;
    private bool _spinShownOn;

    /// <summary>Spin's direction, in words, as the line at the foot of the view and its menu give it.</summary>
    private string SpinWords()
    {
        if (_spinWay == SpinWay.Roll) return _spinSign > 0 ? "rolling clockwise" : "rolling anticlockwise";
        if (_spinWay == SpinWay.ScanAxis)
            return $"about the scan's {new[] { "long", "middle", "short" }[_spinAxis]} axis{(_spinSign < 0 ? ", the other way round" : "")}";
        float a = Mathf.PosMod(Mathf.Round(_spinAngle), 360f);
        return a switch
        {
            0f => "left to right",
            90f => "top to bottom",
            180f => "right to left",
            270f => "bottom to top",
            45f => "top left to bottom right",
            315f => "bottom left to top right",
            135f => "top right to bottom left",
            225f => "bottom right to top left",
            _ => $"at {a:0}°",
        };
    }

    /// <summary>Each frame while Spin is on: turn the model a little the chosen way, a whole turn in the chosen time.</summary>
    private void SpinStep(double seconds)
    {
        if (_subject == null) return;
        float angle = (float)seconds * Mathf.Tau / _spinTurnSeconds;
        switch (_spinWay)
        {
            case SpinWay.Roll:
                _rig.RollBy(angle * _spinSign);
                break;
            case SpinWay.ScanAxis:
                _rig.TurnAboutWorldAxis(ScanAxisInWorld(_spinAxis), angle * _spinSign);
                break;
            default:
                float way = Mathf.DegToRad(_spinAngle);
                _rig.SpinAcross(new Vector2(Mathf.Cos(way), Mathf.Sin(way)), angle);
                break;
        }
    }

    /// <summary>One of the scan's own axes (0 its length, 1 its breadth, 2 its depth) as a way in the world, worked out once for each scan from its points.</summary>
    private Vector3 ScanAxisInWorld(int which)
    {
        if (_subject == null) return Vector3.Up;
        if (_scanAxes is not { } known || known.For != _subject)
        {
            List<float> points = new();
            foreach (MeshInstance3D mesh in _meshes)
            {
                if (mesh.Mesh == null) continue;
                Transform3D toSubject = _subject.GlobalTransform.AffineInverse() * mesh.GlobalTransform;
                for (int part = 0; part < mesh.Mesh.GetSurfaceCount(); part++)
                {
                    Vector3[] vertices = mesh.Mesh.SurfaceGetArrays(part)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    int step = System.Math.Max(1, vertices.Length / 50000);
                    for (int i = 0; i < vertices.Length; i += step)
                    {
                        Vector3 at = toSubject * vertices[i];
                        points.Add(at.X); points.Add(at.Y); points.Add(at.Z);
                    }
                }
            }
            (_, double[][] axes, _) = PrincipalAxes.Of(points.ToArray());
            known = (_subject, axes.Select(a => new Vector3((float)a[0], (float)a[1], (float)a[2])).ToArray());
            _scanAxes = known;
        }
        return (_subject.GlobalTransform.Basis * known.Axes[Mathf.Clamp(which, 0, 2)]).Normalized();
    }

    private void SetSpin(SpinWay way, float angle, int sign, int axis)
    {
        _spinWay = way;
        _spinAngle = Mathf.PosMod(angle, 360f);
        _spinSign = sign >= 0 ? 1 : -1;
        _spinAxis = Mathf.Clamp(axis, 0, 2);
        if (_spinDial != null) _spinDial.Angle = _spinAngle;
        if (_spinDialWords != null) _spinDialWords.Text = $"Spinning {SpinWords()}";
        RefreshSpinTips();
        SaveLayout();
        RefreshStateLine();
    }

    private void RefreshSpinTips()
    {
        RefreshSpinWays();
        if (_spinButton == null) return;
        string pace = $"one turn in {_spinTurnSeconds:0.#} seconds";
        _spinButton.TooltipText = Bones.Ui.Tips.Text($"Turn the model on its own, {SpinWords()}: {pace}. It turns in place, about its middle. The buttons under it choose the way: left to right, right to left, top to bottom or bottom to top; More directions… (or a right-click here) has the diagonals, any angle, rolling and the scan's own axes; − and + change the speed");
    }

    /// <summary>The four ways under Spin: each its arrow and words, the way the model's front moves (degrees, 0 left to right, 90 top to bottom), and its tooltip.</summary>
    private static readonly (string Text, float Angle, string Tip)[] SpinAcrossWays =
    {
        ("\u2192  Left to right", 0f, "Spin the model left to right: its front moves to the right, turning about the screen's upright. Press again while it turns this way to stop it"),
        ("\u2190  Right to left", 180f, "Spin the model right to left: its front moves to the left, turning about the screen's upright. How Spin starts. Press again while it turns this way to stop it"),
    };

    private static readonly (string Text, float Angle, string Tip)[] SpinUpDownWays =
    {
        ("\u2193  Top to bottom", 90f, "Spin the model top to bottom: its front moves down, turning about the screen's level. Press again while it turns this way to stop it"),
        ("\u2191  Bottom to top", 270f, "Spin the model bottom to top: its front moves up, turning about the screen's level. Press again while it turns this way to stop it"),
    };

    /// <summary>The ways under Spin: two rows of two (across, and up and down), and "More directions…" with the way Spin is set to when it is none of the four.</summary>
    private Control BuildSpinWays()
    {
        VBoxContainer ways = new() { Name = "SpinWays", MouseFilter = Control.MouseFilterEnum.Ignore };
        ways.AddThemeConstantOverride("separation", 4);
        Bones.Ui.ChoiceRow Row(string name, (string Text, float Angle, string Tip)[] choices)
        {
            Bones.Ui.ChoiceRow row = new() { Name = name, Fill = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0f, 32f) };
            row.Make(choices.Select(c => (c.Text, c.Tip)).ToArray(), -1);
            row.Chosen += index => SpinWayPressed(choices[index].Angle);
            ways.AddChild(row);
            return row;
        }
        _spinAcrossRow = Row("SpinAcross", SpinAcrossWays);
        _spinUpDownRow = Row("SpinUpDown", SpinUpDownWays);
        HBoxContainer more = new() { Name = "SpinMore", MouseFilter = Control.MouseFilterEnum.Ignore };
        more.AddThemeConstantOverride("separation", 8);
        _spinMoreWays = LinkButton("More directions\u2026", "Every way Spin can turn: the diagonals, any angle on a dial, rolling clockwise or anticlockwise, about the scan's own long, middle or short axis, and the other way round (also on Spin's right-click)",
            () => OpenSpinMenu(_spinMoreWays!.GetScreenPosition() + new Vector2(0f, _spinMoreWays.Size.Y)));
        _spinMoreWays.Name = "SpinMoreWays";
        Bones.Ui.Look.FontSize(_spinMoreWays, 13);
        more.AddChild(_spinMoreWays);
        _spinWayNow = new Label { Name = "SpinWayNow", ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Stop };
        _spinWayNow.AddThemeColorOverride("font_color", Bones.Ui.Look.Quiet);
        Bones.Ui.Look.FontSize(_spinWayNow, 13);
        more.AddChild(_spinWayNow);
        ways.AddChild(more);
        RefreshSpinWays();
        return ways;
    }

    /// <summary>One of the four ways under Spin pressed: Spin turns that way, started if it was off; pressed while Spin already turns that way, Spin stops.</summary>
    private void SpinWayPressed(float angle)
    {
        bool same = _spinWay == SpinWay.Across && Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(_spinAngle), Mathf.DegToRad(angle))) < 1e-3f;
        if (same && _spinButton.ButtonPressed)
        {
            _spinButton.ButtonPressed = false;
            RefreshSpinWays();
            return;
        }
        SetSpin(SpinWay.Across, angle, 1, _spinAxis);
        if (_subject != null) _spinButton.ButtonPressed = true;
    }

    /// <summary>The ways under Spin lit as Spin is set: one of the four, or none of them and the way it is set to beside "More directions…".</summary>
    private void RefreshSpinWays()
    {
        if (_spinAcrossRow == null || _spinUpDownRow == null || _spinWayNow == null) return;
        float a = Mathf.PosMod(Mathf.Round(_spinAngle), 360f);
        bool across = _spinWay == SpinWay.Across;
        _spinAcrossRow.On = across && a == 0f ? 0 : across && a == 180f ? 1 : -1;
        _spinUpDownRow.On = across && a == 90f ? 0 : across && a == 270f ? 1 : -1;
        bool oneOfThem = _spinAcrossRow.On >= 0 || _spinUpDownRow.On >= 0;
        _spinWayNow.Text = oneOfThem ? "" : $"now {SpinWords()}";
        _spinWayNow.TooltipText = Bones.Ui.Tips.Text(oneOfThem ? $"Spin turns the model {SpinWords()}, lit above"
            : $"Spin is set to turn the model {SpinWords()}, one of the ways under More directions…; the buttons above choose one of the four ways across the screen");
    }

    /// <summary>Spin's right-click: the directions.</summary>
    private void OpenSpinMenu(Vector2 at)
    {
        if (_spinMenu == null)
        {
            _spinMenu = new PopupMenu { Name = "SpinMenu" };
            _spinMenu.IdPressed += id => SpinChosen((int)id);
            AddChild(_spinMenu);
        }
        PopupMenu menu = _spinMenu;
        menu.Clear(false);
        void OneOf(string text, int id, bool chosen, string tip)
        {
            menu.AddRadioCheckItem(text, id);
            menu.SetItemChecked(menu.GetItemIndex(id), chosen);
            menu.SetItemTooltip(menu.GetItemIndex(id), Bones.Ui.Tips.Text(tip));
        }
        bool across = _spinWay == SpinWay.Across;
        float a = Mathf.PosMod(Mathf.Round(_spinAngle), 360f);
        OneOf("Left to right", SpinLeftToRight, across && a == 0f, "The model's front moves to the right, turning about the screen's upright");
        OneOf("Right to left", SpinRightToLeft, across && a == 180f, "The model's front moves to the left. How Spin starts");
        OneOf("Top to bottom", SpinTopToBottom, across && a == 90f, "The model's front moves down, turning about the screen's level");
        OneOf("Bottom to top", SpinBottomToTop, across && a == 270f, "The model's front moves up");
        OneOf("Top left to bottom right", SpinDiagonalDown, across && a == 45f, "Across the screen on the diagonal, downward");
        OneOf("Bottom left to top right", SpinDiagonalUp, across && a == 315f, "Across the screen on the diagonal, upward");
        OneOf(across && a % 45f != 0f ? $"Any angle…  (now {a:0}°)" : "Any angle…", SpinAnyAngle, across && a % 45f != 0f, "Choose any direction across the screen on a dial");
        menu.AddSeparator();
        OneOf("Roll clockwise", SpinRollClockwise, _spinWay == SpinWay.Roll && _spinSign > 0, "Turn the model in the plane of the screen, clockwise, about the turning point");
        OneOf("Roll anticlockwise", SpinRollAnticlockwise, _spinWay == SpinWay.Roll && _spinSign < 0, "Turn the model in the plane of the screen, anticlockwise");
        menu.AddSeparator();
        OneOf("About the scan's long axis", SpinLongAxis, _spinWay == SpinWay.ScanAxis && _spinAxis == 0, "Turn the scan about its own length (the way its points spread most), through its middle: a long bone turns about its shaft");
        OneOf("About the scan's middle axis", SpinMiddleAxis, _spinWay == SpinWay.ScanAxis && _spinAxis == 1, "Turn the scan about its own breadth (the way its points spread second most)");
        OneOf("About the scan's short axis", SpinShortAxis, _spinWay == SpinWay.ScanAxis && _spinAxis == 2, "Turn the scan about its own depth (the way its points spread least): a flat bone turns like a wheel");
        menu.AddSeparator();
        menu.AddItem("The other way round", SpinReverse);
        menu.SetItemTooltip(menu.GetItemIndex(SpinReverse), Bones.Ui.Tips.Text("Spin the opposite way, in the same direction"));
        menu.Position = new Vector2I((int)at.X, (int)at.Y);
        menu.ResetSize();
        menu.Popup();
    }

    private void SpinChosen(int id)
    {
        switch (id)
        {
            case SpinLeftToRight: SetSpin(SpinWay.Across, 0f, 1, _spinAxis); break;
            case SpinRightToLeft: SetSpin(SpinWay.Across, 180f, 1, _spinAxis); break;
            case SpinTopToBottom: SetSpin(SpinWay.Across, 90f, 1, _spinAxis); break;
            case SpinBottomToTop: SetSpin(SpinWay.Across, 270f, 1, _spinAxis); break;
            case SpinDiagonalDown: SetSpin(SpinWay.Across, 45f, 1, _spinAxis); break;
            case SpinDiagonalUp: SetSpin(SpinWay.Across, 315f, 1, _spinAxis); break;
            case SpinAnyAngle: OpenSpinDial(); break;
            case SpinRollClockwise: SetSpin(SpinWay.Roll, _spinAngle, 1, _spinAxis); break;
            case SpinRollAnticlockwise: SetSpin(SpinWay.Roll, _spinAngle, -1, _spinAxis); break;
            case SpinLongAxis: SetSpin(SpinWay.ScanAxis, _spinAngle, 1, 0); break;
            case SpinMiddleAxis: SetSpin(SpinWay.ScanAxis, _spinAngle, 1, 1); break;
            case SpinShortAxis: SetSpin(SpinWay.ScanAxis, _spinAngle, 1, 2); break;
            case SpinReverse:
                if (_spinWay == SpinWay.Across) SetSpin(SpinWay.Across, _spinAngle + 180f, 1, _spinAxis);
                else SetSpin(_spinWay, _spinAngle, -_spinSign, _spinAxis);
                break;
        }
    }

    /// <summary>The dial for any angle across the screen, beside Spin.</summary>
    private void OpenSpinDial()
    {
        if (_spinDialPanel == null)
        {
            _spinDialPanel = new PopupPanel { Name = "SpinDialWindow" };
            VBoxContainer box = new();
            box.AddThemeConstantOverride("separation", 6);
            _spinDialPanel.AddChild(box);
            box.AddChild(new Label { Text = "Drag the arrow: the way the model's front moves.\nHold Shift to keep to whole 15°." });
            _spinDial = new SpinDial { Name = "SpinDial", TooltipText = Bones.Ui.Tips.Text("Spin's direction across the screen: drag the arrow round. Right is left to right, down is top to bottom"), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
            _spinDial.Changed += angle => SetSpin(SpinWay.Across, angle, 1, _spinAxis);
            box.AddChild(_spinDial);
            _spinDialWords = new Label { HorizontalAlignment = HorizontalAlignment.Center };
            box.AddChild(_spinDialWords);
            AddChild(_spinDialPanel);
        }
        if (_spinWay != SpinWay.Across) SetSpin(SpinWay.Across, _spinAngle, 1, _spinAxis);
        _spinDial!.Angle = _spinAngle;
        _spinDialWords!.Text = $"Spinning {SpinWords()}";
        _spinDialPanel.ResetSize();
        Vector2 near = _spinButton.GetScreenPosition() - new Vector2(_spinDialPanel.Size.X + 8f, _spinDialPanel.Size.Y * 0.5f);
        _spinDialPanel.Position = new Vector2I((int)Mathf.Max(near.X, 0f), (int)Mathf.Max(near.Y, 0f));
        _spinDialPanel.Popup();
    }

    /// <summary>Each frame: the line at the foot of the view names Spin while it is on.</summary>
    private void PollSpin(double delta)
    {
        bool on = _spinButton.ButtonPressed && _subject != null;
        if (on) SpinStep(delta);
        if (on != _spinShownOn)
        {
            _spinShownOn = on;
            RefreshStateLine();
        }
    }

    private void LoadSpin(ConfigFile file)
    {
        string way = file.GetValue("view", "spin_way", "across").AsString();
        _spinWay = way == "roll" ? SpinWay.Roll : way == "axis" ? SpinWay.ScanAxis : SpinWay.Across;
        _spinAngle = Mathf.PosMod((float)file.GetValue("view", "spin_angle", 180.0).AsDouble(), 360f);
        _spinSign = file.GetValue("view", "spin_sign", 1).AsInt32() >= 0 ? 1 : -1;
        _spinAxis = Mathf.Clamp(file.GetValue("view", "spin_axis", 0).AsInt32(), 0, 2);
        RefreshSpinTips();
    }

    private void SaveSpin(ConfigFile file)
    {
        file.SetValue("view", "spin_way", _spinWay switch { SpinWay.Roll => "roll", SpinWay.ScanAxis => "axis", _ => "across" });
        file.SetValue("view", "spin_angle", _spinAngle);
        file.SetValue("view", "spin_sign", _spinSign);
        file.SetValue("view", "spin_axis", _spinAxis);
    }
}
