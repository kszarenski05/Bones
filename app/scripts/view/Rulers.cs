// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Globalization;
using Bones.Core;
using Godot;

namespace Bones.View;

/// <summary>How the rulers and the grid behind the model are drawn. Kept per computer; a way of looking, not part of any model.</summary>
public sealed class RulerSettings
{
    /// <summary>Rulers along the top and left edges of the view.</summary>
    public bool Rulers { get; set; }
    /// <summary>A grid behind the model, at the rulers' marks.</summary>
    public bool Grid { get; set; }
    /// <summary>The spacing of the numbered marks in the unit shown, or 0 to let the zoom decide.</summary>
    public double MajorStep { get; set; }
    /// <summary>How many small steps make one numbered step, or 0 to let the spacing decide.</summary>
    public int Divisions { get; set; }
    /// <summary>How strongly the grid is drawn, 0 to 1.</summary>
    public float GridStrength { get; set; } = 0.5f;
    /// <summary>Which of <see cref="Colours"/> the grid is drawn in, or <see cref="OwnColours"/> for the person's own two.</summary>
    public int GridColour { get; set; }
    public int RulerColour { get; set; }
    /// <summary>The person's own colour for the grid's heavier lines, at the numbered marks. In force while <see cref="GridColour"/> is <see cref="OwnColours"/>.</summary>
    public Color GridOwnHeavy { get; set; } = DefaultGridInk;
    /// <summary>The person's own colour for the grid's small lines.</summary>
    public Color GridOwnSmall { get; set; } = DefaultGridInk;
    /// <summary>0 small, 1 medium, 2 large.</summary>
    public int TextSize { get; set; }

    public static readonly (string Name, Color Colour)[] Colours =
    {
        ("Light grey", new Color(0.86f, 0.88f, 0.92f)),
        ("Blue", new Color(0.45f, 0.70f, 1.00f)),
        ("Green", new Color(0.45f, 0.90f, 0.60f)),
        ("Amber", new Color(1.00f, 0.80f, 0.35f)),
        ("Red", new Color(1.00f, 0.50f, 0.45f)),
    };

    /// <summary>The place in the grid's colour choice, after the named colours, that stands for the person's own colours.</summary>
    public static int OwnColours => Colours.Length;
    public const string OwnColoursName = "Your own colours";
    private static readonly Color DefaultGridInk = new(0.86f, 0.88f, 0.92f);

    public static readonly string[] TextSizes = { "Small", "Medium", "Large" };

    /// <summary>The numbered-mark spacings offered for a unit; 0 stands for "automatic".</summary>
    public static double[] StepChoices(LengthUnit unit) => unit == LengthUnit.Inches
        ? new[] { 0, 0.1, 0.25, 0.5, 1, 2, 5 }
        : new[] { 0, 1.0, 2, 5, 10, 20, 50, 100 };

    public static readonly int[] DivisionChoices = { 0, 1, 2, 4, 5, 10 };

    public Color Ink => Colours[Math.Clamp(RulerColour, 0, Colours.Length - 1)].Colour;
    /// <summary>The colour of the grid's heavier lines: the named colour chosen, or the person's own.</summary>
    public Color GridHeavyInk => GridColour == OwnColours ? Opaque(GridOwnHeavy) : Colours[Math.Clamp(GridColour, 0, Colours.Length - 1)].Colour;
    /// <summary>The colour of the grid's small lines: the named colour chosen, or the person's own.</summary>
    public Color GridSmallInk => GridColour == OwnColours ? Opaque(GridOwnSmall) : Colours[Math.Clamp(GridColour, 0, Colours.Length - 1)].Colour;
    private static Color Opaque(Color colour) => new(colour.R, colour.G, colour.B, 1f);

    /// <summary>Take one of the grid's two colours as the person's own. Coming from a named colour, the other line keeps the colour it was drawn in.</summary>
    public void SetOwnGridColour(bool heavy, Color colour)
    {
        if (GridColour != OwnColours)
        {
            GridOwnHeavy = GridHeavyInk;
            GridOwnSmall = GridSmallInk;
            GridColour = OwnColours;
        }
        if (heavy) GridOwnHeavy = Opaque(colour); else GridOwnSmall = Opaque(colour);
    }
    public int FontSize => TextSize switch { 0 => 11, 2 => 16, _ => 13 };
    public float Band => TextSize switch { 0 => 24f, 2 => 34f, _ => 28f };

    public void Reset()
    {
        MajorStep = 0;
        Divisions = 0;
        GridStrength = 0.5f;
        GridColour = 0;
        GridOwnHeavy = DefaultGridInk;
        GridOwnSmall = DefaultGridInk;
        RulerColour = 0;
        TextSize = 0;
    }
}

/// <summary>
/// Rulers along the top and left edges of the model view, in millimetres
/// or inches as the app is set. The scale is the one at the centre of the
/// view; zero sits level with that centre, so the marks stay with the model
/// as it is slid and zoomed. It also works out the scale for the grid
/// behind the model, which is drawn at the same marks.
/// </summary>
public partial class Rulers : Control
{
    public RulerSettings Settings { get; set; } = new();

    /// <summary>The camera, and the point at the centre of the view.</summary>
    public Func<(Camera3D Camera, Vector3 Centre)?>? View { get; set; }

    /// <summary>Model units per pixel at the centre of the view, as last drawn.</summary>
    public double UnitsPerPixel { get; private set; }
    /// <summary>The spacing of the numbered marks, as last drawn, in model units (millimetres).</summary>
    public double Step { get; private set; }
    /// <summary>The spacing of the numbered marks in the unit shown: 1, 2, 5, 10… millimetres or inches, or the spacing chosen.</summary>
    public double ShownStep { get; private set; }
    /// <summary>How many small steps make one numbered step, as last drawn.</summary>
    public int Parts { get; private set; } = 5;
    /// <summary>True when a chosen spacing could not be used at this zoom (its marks would crowd together or leave the view) and the automatic one was drawn.</summary>
    public bool ChosenStepSetAside { get; private set; }
    /// <summary>The unit written in the rulers' corner.</summary>
    public string UnitName => Measure.NameOf(Measure.Unit);
    /// <summary>
    /// The scale of the model on show is not confirmed: the rulers are
    /// drawn in the warning colour, with a question mark beside the unit.
    /// </summary>
    public bool Unconfirmed { get; set; }
    /// <summary>The colour the rulers take while the scale is not confirmed.</summary>
    public static readonly Color WarningInk = new(1f, 0.72f, 0.22f);
    /// <summary>The colour the rulers were last drawn in. For checking.</summary>
    public Color InkDrawn { get; private set; }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Process(double delta)
    {
        if (Visible) QueueRedraw();
    }

    /// <summary>Work out the scale without drawing. Returns false when there is nothing to measure against. Zero is where the centre of the view falls, in this control's coordinates.</summary>
    /// <summary>True when the scale holds over the whole view (a parallel view), false when only at its centre (perspective).</summary>
    public bool TrueEverywhere { get; private set; }

    public bool WorkOutScale(out Vector2 zero)
    {
        zero = Vector2.Zero;
        if (View?.Invoke() is not { } view) return false;
        Camera3D camera = view.Camera;
        float depth = (view.Centre - camera.GlobalPosition).Dot(-camera.GlobalBasis.Z);
        if (depth <= 0f) return false;
        float height = GetViewportRect().Size.Y;
        if (height <= 0f) return false;
        // In a parallel view the scale is the same everywhere; in perspective it is the scale at the centre of the view.
        TrueEverywhere = camera.Projection == Camera3D.ProjectionType.Orthogonal;
        UnitsPerPixel = TrueEverywhere ? camera.Size / height : 2.0 * depth * Math.Tan(Mathf.DegToRad(camera.Fov) * 0.5) / height;
        if (!(UnitsPerPixel > 0)) return false;

        // How many of the model's own units make one of the unit shown. A model whose units were corrected after it was brought in is not one to one with millimetres.
        double perUnit = Measure.MillimetresPer(Measure.Unit) / (Measure.ModelScale > 0 ? Measure.ModelScale : 1.0);
        double shownPerPixel = UnitsPerPixel / perUnit;
        double step = Measure.RulerStep(shownPerPixel, 70);
        ChosenStepSetAside = false;
        if (Settings.MajorStep > 0)
        {
            // A chosen spacing is used while its numbered marks are neither crowded nor further apart than the view is wide.
            double pixels = Settings.MajorStep / shownPerPixel;
            if (pixels >= 24 && pixels <= 6000) step = Settings.MajorStep;
            else ChosenStepSetAside = true;
        }
        ShownStep = step;
        Step = step * perUnit;

        // Small marks: five to a numbered mark, four when the numbers go 2, 4, 6…, unless a number was chosen.
        double leading = ShownStep / Math.Pow(10, Math.Floor(Math.Log10(ShownStep) + 1e-9));
        Parts = Settings.Divisions > 0 ? Settings.Divisions : Math.Abs(leading - 2) < 0.01 || Math.Abs(leading - 2.5) < 0.01 ? 4 : 5;
        // Small marks closer than four pixels would run together: draw the numbered ones only.
        if (Step / Parts / UnitsPerPixel < 4) Parts = 1;

        zero = camera.UnprojectPosition(view.Centre) - GlobalPosition;
        return true;
    }

    public override void _Draw()
    {
        if (!Settings.Rulers || !WorkOutScale(out Vector2 zero)) return;
        Font font = GetThemeDefaultFont();
        Color ink = Unconfirmed ? WarningInk : Settings.Ink, paper = new(0.06f, 0.07f, 0.085f, 0.78f);
        InkDrawn = ink;
        float band = Settings.Band;
        int fontSize = Settings.FontSize;
        float gap = (float)(Step / Parts / UnitsPerPixel);
        if (gap < 2f) return;
        double smallShown = ShownStep / Parts;
        string Number(int mark) => Math.Abs(mark * smallShown).ToString(ShownStep < 1 ? "0.###" : "0.##", CultureInfo.InvariantCulture);

        DrawRect(new Rect2(0f, 0f, Size.X, band), paper);
        DrawRect(new Rect2(0f, band, band, Size.Y - band), paper);

        for (int mark = Mathf.CeilToInt((band - zero.X) / gap); zero.X + mark * gap <= Size.X; mark++)
        {
            float x = zero.X + mark * gap;
            bool numbered = mark % Parts == 0;
            DrawLine(new Vector2(x, band), new Vector2(x, band - (numbered ? 11f : 5f)), ink, 1f);
            if (numbered) DrawString(font, new Vector2(x + 3f, fontSize + 1f), Number(mark), HorizontalAlignment.Left, -1, fontSize, ink);
        }
        for (int mark = Mathf.CeilToInt((band - zero.Y) / gap); zero.Y + mark * gap <= Size.Y; mark++)
        {
            float y = zero.Y + mark * gap;
            bool numbered = mark % Parts == 0;
            DrawLine(new Vector2(band, y), new Vector2(band - (numbered ? 11f : 5f), y), ink, 1f);
            if (numbered) DrawString(font, new Vector2(2f, y - 3f), Number(mark), HorizontalAlignment.Left, -1, fontSize, ink);
        }
        DrawRect(new Rect2(0f, 0f, band, band), new Color(0.06f, 0.07f, 0.085f, 1f));
        DrawString(font, new Vector2(Measure.Unit == LengthUnit.Inches && !Unconfirmed ? band * 0.25f : 2f, band * 0.68f), Unconfirmed ? UnitName + "?" : UnitName, HorizontalAlignment.Left, -1, fontSize, ink);
    }
}

/// <summary>
/// The grid behind the model: a line at every ruler mark, the numbered
/// marks drawn heavier. It sits in the background of the 3D view, so the
/// model is in front of it.
/// </summary>
public partial class ViewGrid : Control
{
    /// <summary>The rulers, which work out the scale and say where the view is.</summary>
    public Rulers? Source { get; set; }
    /// <summary>The colour behind everything.</summary>
    public Color Background { get; set; } = new(0.075f, 0.082f, 0.095f);
    /// <summary>How many lines were drawn last time: (small, numbered). For checking.</summary>
    public (int Small, int Numbered) Drawn { get; private set; }
    /// <summary>The colours the small and the heavier lines were drawn in last time. For checking.</summary>
    public Color SmallDrawnIn { get; private set; }
    public Color HeavyDrawnIn { get; private set; }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Background);
        Drawn = (0, 0);
        if (Source is not { } rulers || !rulers.Settings.Grid || !rulers.WorkOutScale(out Vector2 zero)) return;
        float gap = (float)(rulers.Step / rulers.Parts / rulers.UnitsPerPixel);
        if (gap < 2f) return;

        // The view's own rectangle: lines stop at its edges.
        Vector2 origin = rulers.GlobalPosition - GlobalPosition, size = rulers.Size;
        zero += origin;
        float strength = Mathf.Clamp(rulers.Settings.GridStrength, 0f, 1f);
        Color smallInk = rulers.Settings.GridSmallInk, heavyInk = rulers.Settings.GridHeavyInk;
        Color small = new(smallInk.R, smallInk.G, smallInk.B, 0.04f + 0.22f * strength), numbered = new(heavyInk.R, heavyInk.G, heavyInk.B, 0.12f + 0.55f * strength);
        SmallDrawnIn = small;
        HeavyDrawnIn = numbered;
        int smallCount = 0, numberedCount = 0;

        for (int mark = Mathf.CeilToInt((origin.X - zero.X) / gap); zero.X + mark * gap <= origin.X + size.X; mark++)
        {
            float x = zero.X + mark * gap;
            bool heavy = mark % rulers.Parts == 0;
            DrawLine(new Vector2(x, origin.Y), new Vector2(x, origin.Y + size.Y), heavy ? numbered : small, heavy ? 1.6f : 1f);
            if (heavy) numberedCount++; else smallCount++;
        }
        for (int mark = Mathf.CeilToInt((origin.Y - zero.Y) / gap); zero.Y + mark * gap <= origin.Y + size.Y; mark++)
        {
            float y = zero.Y + mark * gap;
            bool heavy = mark % rulers.Parts == 0;
            DrawLine(new Vector2(origin.X, y), new Vector2(origin.X + size.X, y), heavy ? numbered : small, heavy ? 1.6f : 1f);
            if (heavy) numberedCount++; else smallCount++;
        }
        Drawn = (smallCount, numberedCount);
    }
}
