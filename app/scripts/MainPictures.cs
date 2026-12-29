// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Stage 5 of the viewer plan, output: a picture of the view (V-50) and the
/// six named views on one sheet at one scale (V-51). Both are drawn by
/// views of their own, off the screen, so the window does not change while
/// they are made. A picture of the view shares the scene and the eye of the
/// window's view, so it shows the scan as it is seen, with its features, its
/// section and its colour map. The sheet draws a copy of the scan's surface
/// in a scene of its own, each view lit from its own eye. Each can carry a
/// scale bar and a caption with the scan's credit line, which the pack's
/// licences ask for wherever a picture of a scan is used. A picture of a
/// view panel (VP-4, its menu › Picture of this panel…) is drawn the same
/// way from the panel's eye, in the panel's own world, with its scan's
/// caption and units. This scan › Save a picture of the view… and Six
/// views on one sheet… open the window of choices; "--picture=" and
/// "--sheet=" with "--show=" make them too.
/// </summary>
public partial class Main
{
    /// <summary>What a picture is to carry, beside the bone.</summary>
    private sealed record PictureOptions(Vector2I Size, PictureBackground Background, bool ScaleBar, bool Caption);

    private static readonly Color DarkInk = new(0.10f, 0.11f, 0.13f), LightInk = new(0.91f, 0.92f, 0.94f);

    /// <summary>The colour behind the bone, or clear.</summary>
    private Color PictureBackgroundColour(PictureBackground background) => background switch
    {
        PictureBackground.White => Colors.White,
        PictureBackground.Black => Colors.Black,
        PictureBackground.Clear => new Color(0f, 0f, 0f, 0f),
        _ => ColourOf(_backdrop),
    };

    /// <summary>Dark words on a white, mid grey or clear background; light ones on black or the dark view.</summary>
    private Color PictureInk(PictureBackground background) =>
        background is PictureBackground.White or PictureBackground.Clear || (background == PictureBackground.View && _backdrop is Backdrop.White or Backdrop.Mid) ? DarkInk : LightInk;

    /// <summary>The model's units in one of the unit shown, as the rulers have it.</summary>
    private static double ModelUnitsPerShownUnit() => Measure.MillimetresPer(Measure.Unit) / (Measure.ModelScale > 0 ? Measure.ModelScale : 1.0);

    /// <summary>The name of the named view the eye is looking from now, if it is one of the six (within two degrees); empty otherwise.</summary>
    private string NamedViewOnShow() => NamedViewFrom(_rig.Camera, _modelPanel.Model?.Views, _subject);

    /// <summary>The name of the named view an eye looks at a scan from, if it is one of the scan's six (within two degrees); empty otherwise, and for a scan not set up.</summary>
    private static string NamedViewFrom(Camera3D eye, ModelSettings? views, Node3D? scan)
    {
        if (scan == null || !IsInstanceValid(scan) || views is not { Orientation: { } orientation } settings) return "";
        Vector3 seen = eye.GlobalBasis.Z;
        foreach (BodyDirection direction in AnatomicalFrame.Directions)
        {
            Vector3 from = (scan.GlobalBasis * V(AnatomicalFrame.DirectionOf(orientation, direction))).Normalized();
            if (from.Dot(seen) > Mathf.Cos(Mathf.DegToRad(2f))) return settings.Labels.Of(direction).ToLowerInvariant() + " view";
        }
        return "";
    }

    /// <summary>The caption's lines for the scan on show.</summary>
    private List<string> PictureCaption(string viewWords) =>
        _specimenOnShow is { } scan ? PictureCaptionOf(scan, viewWords, !_rulers.Unconfirmed) : new List<string>();

    /// <summary>The caption's lines for a scan: its bone and the view, then its credit line and licence.</summary>
    private List<string> PictureCaptionOf(Specimen scan, string viewWords, bool scaleConfirmed)
    {
        if (_pack == null) return new List<string>();
        string bone = _pack.BoneById(scan.Bone) is { } known ? _pack.BoneDisplayName(known) : scan.Bone;
        return Pictures.Caption(bone, viewWords, scan.Provenance.Attribution, scan.Provenance.Licence, scaleConfirmed);
    }

    /// <summary>
    /// Draw a scene from an eye, off the screen, on a clear background: the
    /// window's own scene, or (VP-4) a view panel's world, with the
    /// surroundings (contact shading, ambient light) given. Null when there
    /// is no window to draw with, or the panel closed meanwhile.
    /// </summary>
    private async Task<Image?> RenderOffScreen(Vector2I size, Transform3D eye, Camera3D like, float verticalSize, Node? into = null, Godot.Environment? surroundings = null)
    {
        if (DisplayServer.GetName() == "headless") return null;
        into ??= this;
        if (!IsInstanceValid(into)) return null;
        SubViewport view = new()
        {
            Name = "PictureView",
            Size = size,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        Godot.Environment environment = (Godot.Environment)(surroundings ?? _environment).Duplicate();
        environment.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        Camera3D camera = new()
        {
            Name = "Eye",
            Environment = environment,
            Projection = like.Projection,
            Fov = like.Fov,
            Size = verticalSize,
            Near = like.Near,
            Far = like.Far,
            Current = true,
        };
        view.AddChild(camera);
        // Under the window, it draws the window's scene; under a panel's own view, the panel's world.
        into.AddChild(view);
        camera.GlobalTransform = eye;
        camera.MakeCurrent();
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        // A panel closed while it was drawn took the view with it.
        if (!IsInstanceValid(view)) return null;
        Image image = view.GetTexture().GetImage();
        view.GetParent()?.RemoveChild(view);
        view.QueueFree();
        return image;
    }

    /// <summary>One part of a sheet: a picture, or a line of words, at a place on it.</summary>
    private sealed record SheetPart(Rect2 Place, Image? Picture = null, string Words = "", int FontSize = 0, HorizontalAlignment Align = HorizontalAlignment.Left);

    /// <summary>
    /// A caption's words laid out in lines no wider than the room, measured
    /// in the font the sheet draws them in: words fill each line; a piece
    /// longer than a line (a web address in a credit line) is cut after a
    /// / - . or _ where it can be, otherwise where the line ends. Nothing is
    /// left out.
    /// </summary>
    private static List<string> WrapForPicture(string words, float room, int fontSize)
    {
        Font font = Bones.Ui.Look.Regular;
        float Wide(string text) => font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X;
        room = Mathf.Max(room, fontSize * 4f);
        List<string> pieces = new();
        foreach (string word in words.Split(' ', System.StringSplitOptions.RemoveEmptyEntries))
        {
            string rest = word;
            while (Wide(rest) > room)
            {
                int fits = 1;
                while (fits < rest.Length && Wide(rest[..(fits + 1)]) <= room) fits++;
                int cut = rest.LastIndexOfAny(new[] { '/', '-', '.', '_' }, fits - 1);
                int at = cut >= fits / 3 ? cut + 1 : fits;
                pieces.Add(rest[..at]);
                rest = rest[at..];
            }
            pieces.Add(rest);
        }
        List<string> lines = new();
        string line = "";
        foreach (string piece in pieces)
        {
            string longer = line.Length == 0 ? piece : line + " " + piece;
            if (line.Length > 0 && Wide(longer) > room)
            {
                lines.Add(line);
                line = piece;
            }
            else line = longer;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>How many lines a caption's words take across a width.</summary>
    private static int LinesFor(string words, float room, int fontSize) => Mathf.Max(1, WrapForPicture(words, room, fontSize).Count);

    /// <summary>
    /// Put pictures and words together on a sheet of one size and read it
    /// back: the background, then each part, then a scale bar (its left end,
    /// its length in pixels and its words) if one is given.
    /// </summary>
    private async Task<Image?> ComposeSheet(Vector2I size, PictureBackground background, IEnumerable<SheetPart> parts, (Vector2 At, float Pixels, string Words, int FontSize)? bar)
    {
        if (DisplayServer.GetName() == "headless") return null;
        SubViewport sheet = new()
        {
            Name = "PictureSheet",
            Size = size,
            TransparentBg = background == PictureBackground.Clear,
            Disable3D = true,
            GuiDisableInput = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        Control page = new() { Name = "Page", Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        sheet.AddChild(page);
        if (background != PictureBackground.Clear)
            page.AddChild(new ColorRect { Color = PictureBackgroundColour(background), Size = size, MouseFilter = Control.MouseFilterEnum.Ignore });
        Color ink = PictureInk(background);
        foreach (SheetPart part in parts)
        {
            if (part.Picture != null)
                page.AddChild(new TextureRect
                {
                    Texture = ImageTexture.CreateFromImage(part.Picture),
                    Position = part.Place.Position,
                    Size = part.Place.Size,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
            if (part.Words.Length > 0)
            {
                Label words = new()
                {
                    // Laid out in lines here, so that a credit line is never cut short.
                    Text = string.Join("\n", WrapForPicture(part.Words, part.Place.Size.X, part.FontSize)),
                    Position = part.Place.Position,
                    Size = part.Place.Size,
                    HorizontalAlignment = part.Align,
                    VerticalAlignment = VerticalAlignment.Top,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                words.AddThemeFontSizeOverride("font_size", part.FontSize);
                words.AddThemeFontOverride("font", Bones.Ui.Look.Regular);
                words.AddThemeColorOverride("font_color", ink);
                page.AddChild(words);
            }
        }
        if (bar is { } scale && scale.Pixels > 1f)
        {
            float thick = Mathf.Max(2f, scale.FontSize * 0.22f), tick = thick * 3f;
            page.AddChild(new ColorRect { Color = ink, Position = scale.At - new Vector2(0f, thick), Size = new Vector2(scale.Pixels, thick), MouseFilter = Control.MouseFilterEnum.Ignore });
            page.AddChild(new ColorRect { Color = ink, Position = scale.At - new Vector2(0f, tick), Size = new Vector2(thick * 0.7f, tick), MouseFilter = Control.MouseFilterEnum.Ignore });
            page.AddChild(new ColorRect { Color = ink, Position = scale.At + new Vector2(scale.Pixels - thick * 0.7f, -tick), Size = new Vector2(thick * 0.7f, tick), MouseFilter = Control.MouseFilterEnum.Ignore });
            Label words = new() { Text = scale.Words, Position = scale.At + new Vector2(0f, thick), MouseFilter = Control.MouseFilterEnum.Ignore };
            words.AddThemeFontSizeOverride("font_size", scale.FontSize);
            words.AddThemeFontOverride("font", Bones.Ui.Look.Regular);
            words.AddThemeColorOverride("font_color", ink);
            page.AddChild(words);
        }
        AddChild(sheet);
        sheet.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = sheet.GetTexture().GetImage();
        RemoveChild(sheet);
        sheet.QueueFree();
        return image;
    }

    /// <summary>
    /// V-50: a picture of the view as it is now, at a chosen size, on a
    /// chosen background, with a scale bar and a caption if wanted (in a strip
    /// at its foot, so that neither covers the bone). The eye keeps the
    /// view's height; a wider or narrower picture shows more or less at the
    /// sides. Null when there is nothing to draw or no window to draw with.
    /// </summary>
    private async Task<Image?> PictureOfTheView(PictureOptions options)
    {
        if (_subject == null) return null;
        // Side by side (page S6): the picture is of the scan on show, centred as in the whole view, not set in the left half.
        if (_side is { } side) _rig.SetArea(Vector2.Zero, Mathf.Max(side.AreaFitSet, 1f));
        try
        {
            return await PictureFrom(_rig.Camera, _rig.ViewCentre, null, null, options.Caption ? PictureCaption(NamedViewOnShow()) : new List<string>(),
                ModelUnitsPerShownUnit(), !_rulers.Unconfirmed, options);
        }
        finally
        {
            if (_side != null) _side.AreaSet = new Vector2(float.NaN, float.NaN);
        }
    }

    /// <summary>
    /// VP-4, a panel's menu › Picture of this panel…: a picture of the scan as
    /// the panel shows it now (its own scan, view, marks and display), drawn
    /// from the panel's eye in the panel's own world, at a chosen size, with
    /// a scale bar in its scan's units and a caption with its scan's credit
    /// line, as a picture of the view is. Null when there is nothing to draw
    /// (its scan still being read), no window to draw with, or the panel was
    /// closed.
    /// </summary>
    private async Task<Image?> PictureOfPanel(ViewPanel panel, PictureOptions options)
    {
        if (!_viewPanels.Contains(panel)) return null;
        HeldScan? held = HeldOf(panel);
        if (held != null ? !held.IsReady : _subject == null) return null;
        Specimen? scan = held?.Specimen ?? _specimenOnShow;
        double scale = held != null ? held.Model?.Product.Scale?.Factor ?? 1.0 : Measure.ModelScale;
        bool confirmed = held != null ? !HeldScaleUnconfirmed(held) : !_rulers.Unconfirmed;
        string viewWords = NamedViewFrom(panel.Rig.Camera, held != null ? held.Model?.Views : _modelPanel.Model?.Views, held != null ? held.Root : _subject);
        List<string> caption = options.Caption && scan != null ? PictureCaptionOf(scan, viewWords, confirmed) : new List<string>();
        return await PictureFrom(panel.Rig.Camera, panel.Rig.ViewCentre, panel.View, panel.OwnEnvironment, caption,
            Measure.MillimetresPer(Measure.Unit) / (scale > 0 ? scale : 1.0), confirmed, options);
    }

    /// <summary>
    /// A picture from an eye: drawn off the screen (the window's scene, or a
    /// panel's world under <paramref name="into"/>), then laid on the chosen
    /// background with a scale bar (<paramref name="unitsPerShown"/>: the
    /// scan's units in one of the unit shown) and the caption's lines in a
    /// strip at its foot.
    /// </summary>
    private async Task<Image?> PictureFrom(Camera3D eye, Vector3 viewCentre, Node? into, Godot.Environment? surroundings, List<string> caption, double unitsPerShown, bool scaleConfirmed, PictureOptions options)
    {
        (int width, int height) = Pictures.Size(options.Size.X, options.Size.Y);
        int fontSize = Mathf.Max(12, Mathf.RoundToInt(height * 0.022f));
        float room = width - 2f * fontSize;
        int lines = caption.Sum(line => LinesFor(line, room, fontSize)) + (options.ScaleBar ? 2 : 0);
        int foot = lines == 0 ? 0 : Mathf.RoundToInt(fontSize * (1.5f * lines + 1.2f));
        Vector2I drawn = new(width, Mathf.Max(Pictures.Smallest, height - foot));
        if (await RenderOffScreen(drawn, eye.GlobalTransform, eye, eye.Size, into, surroundings) is not { } bone) return null;

        float margin = fontSize;
        List<SheetPart> parts = new() { new SheetPart(new Rect2(0f, 0f, drawn.X, drawn.Y), bone) };
        float y = drawn.Y + fontSize * 0.4f;
        (Vector2 At, float Pixels, string Words, int FontSize)? bar = null;
        if (options.ScaleBar)
        {
            // Units of the model a pixel, at the centre of the view in perspective and everywhere in the parallel view.
            float depth = (viewCentre - eye.GlobalPosition).Dot(-eye.GlobalBasis.Z);
            double unitsPerPixel = eye.Projection == Camera3D.ProjectionType.Orthogonal ? eye.Size / drawn.Y : 2.0 * depth * System.Math.Tan(Mathf.DegToRad(eye.Fov) * 0.5) / drawn.Y;
            (double shown, double pixels) = Pictures.ScaleBar(unitsPerPixel / unitsPerShown, width * 0.25);
            if (shown > 0)
            {
                string words = Pictures.LengthWords(shown, Measure.NameOf(Measure.Unit), scaleConfirmed) + (eye.Projection == Camera3D.ProjectionType.Orthogonal ? "" : ", at the centre of the view");
                bar = (new Vector2(margin, y + fontSize * 0.8f), (float)pixels, words, fontSize);
                y += fontSize * 3f;
            }
        }
        foreach (string line in caption)
        {
            int taken = LinesFor(line, room, fontSize);
            parts.Add(new SheetPart(new Rect2(margin, y, room, fontSize * 1.5f * taken), Words: line, FontSize: fontSize));
            y += fontSize * 1.5f * taken;
        }
        return await ComposeSheet(new Vector2I(width, height), options.Background, parts, bar);
    }

    /// <summary>
    /// A copy of the scan's surface, as it is drawn now (its colours and any
    /// colour map), for a scene of its own; and the two lights that ride with
    /// the window's eye, to ride with another.
    /// </summary>
    private (Node3D Scan, Node3D Lights) CopyForSheet()
    {
        Node3D scan = new() { Name = "Scan" };
        foreach (MeshInstance3D mesh in _meshes.Where(m => IsInstanceValid(m) && m.IsVisibleInTree()))
        {
            MeshInstance3D copy = new() { Mesh = mesh.Mesh, MaterialOverride = mesh.MaterialOverride, Transform = mesh.GlobalTransform, CastShadow = mesh.CastShadow };
            for (int i = 0; i < mesh.GetSurfaceOverrideMaterialCount(); i++) copy.SetSurfaceOverrideMaterial(i, mesh.GetSurfaceOverrideMaterial(i));
            scan.AddChild(copy);
        }
        Node3D lights = new() { Name = "Lights" };
        foreach (DirectionalLight3D light in _rig.Camera.GetChildren().OfType<DirectionalLight3D>())
            lights.AddChild((Node)light.Duplicate());
        return (scan, lights);
    }

    /// <summary>
    /// V-51: the six named views of the scan on show, in the parallel view,
    /// all at one scale, three over three with each view above its opposite,
    /// each named under it, with one scale bar and the caption at the foot.
    /// A scan whose views are not set up yet is shown from the ends of its
    /// own axes, named so. The window's view does not change.
    /// </summary>
    private async Task<Image?> SixViewSheetImage(PictureOptions options)
    {
        if (_subject == null || _meshes.Count == 0 || _pack == null || _specimenOnShow is not { } scan) return null;
        (int width, int height) = Pictures.Size(options.Size.X, options.Size.Y);
        ModelSettings? settings = _modelPanel.Model?.Views;
        Bones.Core.Side side = _pack.BoneById(scan.Bone)?.Side ?? Bones.Core.Side.Midline;
        BodyDirection[] views = Pictures.SixViews(side);
        Basis toWorld = _subject.GlobalBasis.Orthonormalized();
        // Each view's eye (from the bone towards the eye) and the screen's upright, in the world.
        (Vector3 From, Vector3 Up, string Name)[] eyes = views.Select(direction =>
        {
            if (settings?.Orientation is { } orientation)
            {
                (double[] seenFrom, double[] upright) = AnatomicalFrame.ViewOf(orientation, direction);
                return ((toWorld * V(seenFrom)).Normalized(), (toWorld * V(upright)).Normalized(), settings.Labels.Of(direction));
            }
            // Not set up: the ends of the scan's own axes, named so.
            (Vector3 from, Vector3 up, string name) = direction switch
            {
                BodyDirection.Anterior => (Vector3.Back, Vector3.Up, "+z"),
                BodyDirection.Posterior => (Vector3.Forward, Vector3.Up, "−z"),
                BodyDirection.Superior => (Vector3.Up, Vector3.Forward, "+y"),
                BodyDirection.Inferior => (Vector3.Down, Vector3.Back, "−y"),
                BodyDirection.Right => (Vector3.Left, Vector3.Up, "−x"),
                _ => (Vector3.Right, Vector3.Up, "+x"),
            };
            return ((toWorld * from).Normalized(), (toWorld * up).Normalized(), name);
        }).ToArray();

        // Each view's extent across and up, from the corners of each part's box, in the world's units.
        List<Vector3> corners = new();
        foreach (MeshInstance3D mesh in _meshes.Where(m => IsInstanceValid(m) && m.IsVisibleInTree()))
        {
            Aabb box = mesh.GetAabb();
            for (int i = 0; i < 8; i++) corners.Add(mesh.GlobalTransform * box.GetEndpoint(i));
        }
        double[] widths = new double[6], heights = new double[6];
        Vector3[] middles = new Vector3[6];
        for (int i = 0; i < 6; i++)
        {
            Vector3 right = eyes[i].Up.Cross(eyes[i].From).Normalized(), up = eyes[i].From.Cross(right).Normalized();
            float left = corners.Min(c => c.Dot(right)), rightmost = corners.Max(c => c.Dot(right)), low = corners.Min(c => c.Dot(up)), high = corners.Max(c => c.Dot(up));
            widths[i] = rightmost - left;
            heights[i] = high - low;
            Vector3 centre = corners.Aggregate(Vector3.Zero, (sum, c) => sum + c) / corners.Count;
            middles[i] = centre + right * ((left + rightmost) * 0.5f - centre.Dot(right)) + up * ((low + high) * 0.5f - centre.Dot(up));
        }
        int fontSize = Mathf.Max(12, Mathf.RoundToInt(height * 0.02f));
        string viewWords = settings?.Orientation == null ? "six views from the ends of the scan's own axes (its views are not set up)" : "six views, one scale";
        List<string> caption = options.Caption ? PictureCaption(viewWords) : new List<string>();
        // The caption sits to the right of the scale bar, from three tenths of the way across.
        float captionRoom = (width - 2f * Mathf.Round(Mathf.Min(width, height) * 0.04f)) * 0.7f;
        int captionLines = caption.Sum(line => LinesFor(line, captionRoom, fontSize));
        SixViewSheet sheet = Pictures.Layout(width, height, views, widths, heights, footHeight: (captionLines * 1.5 + 0.6) * fontSize);
        float reach = corners.Max(c => c.DistanceTo(middles[0])) + 1f;

        List<SheetPart> parts = new();
        for (int i = 0; i < 6; i++)
        {
            PictureRect cell = sheet.Cells[i];
            Vector2I pixels = new(Mathf.Max(8, (int)cell.Width), Mathf.Max(8, (int)cell.Height));
            (Node3D copy, Node3D lights) = CopyForSheet();
            Transform3D eye = new Transform3D(Basis.LookingAt(-eyes[i].From, eyes[i].Up), middles[i] + eyes[i].From * reach * 3f);
            // The copy lives in the sheet's own scene: it goes in with the eye and out with it.
            Image? picture = await RenderInOwnWorld(pixels, eye, (float)(pixels.Y * sheet.UnitsPerPixel), reach * 0.01f, reach * 6f, copy, lights);
            if (picture == null) return null;
            parts.Add(new SheetPart(new Rect2((float)cell.X, (float)cell.Y, (float)cell.Width, (float)cell.Height), picture));
            PictureRect label = sheet.Labels[i];
            parts.Add(new SheetPart(new Rect2((float)label.X, (float)label.Y, (float)label.Width, (float)label.Height), Words: eyes[i].Name, FontSize: fontSize, Align: HorizontalAlignment.Center));
        }

        (Vector2 At, float Pixels, string Words, int FontSize)? bar = null;
        float footY = (float)sheet.Foot.Y;
        if (options.ScaleBar)
        {
            (double shown, double barPixels) = Pictures.ScaleBar(sheet.UnitsPerPixel / ModelUnitsPerShownUnit(), sheet.Foot.Width * 0.25);
            if (shown > 0) bar = (new Vector2((float)sheet.Foot.X, footY + fontSize * 1.2f), (float)barPixels, Pictures.LengthWords(shown, Measure.NameOf(Measure.Unit), !_rulers.Unconfirmed), fontSize);
        }
        float captionX = (float)(sheet.Foot.X + sheet.Foot.Width * 0.3), captionY = footY;
        foreach (string line in caption)
        {
            int taken = LinesFor(line, (float)(sheet.Foot.Right - captionX), fontSize);
            parts.Add(new SheetPart(new Rect2(captionX, captionY, (float)(sheet.Foot.Right - captionX), fontSize * 1.5f * taken), Words: line, FontSize: fontSize));
            captionY += fontSize * 1.5f * taken;
        }
        return await ComposeSheet(new Vector2I(width, height), options.Background, parts, bar);
    }

    /// <summary>Draw a copy of the scan, alone in a scene of its own, in the parallel view from an eye that carries its own lights; the copy is freed after.</summary>
    private async Task<Image?> RenderInOwnWorld(Vector2I size, Transform3D eye, float verticalSize, float near, float far, Node3D scan, Node3D lights)
    {
        if (DisplayServer.GetName() == "headless") { scan.Free(); lights.Free(); return null; }
        SubViewport view = new()
        {
            Name = "SheetView",
            Size = size,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            GuiDisableInput = true,
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
        };
        Godot.Environment environment = (Godot.Environment)_environment.Duplicate();
        environment.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        Camera3D camera = new() { Name = "Eye", Environment = environment, Projection = Camera3D.ProjectionType.Orthogonal, Size = verticalSize, Near = near, Far = far, Current = true };
        view.AddChild(scan);
        view.AddChild(camera);
        camera.AddChild(lights);
        AddChild(view);
        camera.GlobalTransform = eye;
        camera.MakeCurrent();
        view.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        Image image = view.GetTexture().GetImage();
        RemoveChild(view);
        view.QueueFree();
        return image;
    }

    /// <summary>Save a picture as a PNG file. False when it could not be written.</summary>
    private static bool SavePicture(Image? picture, string file)
    {
        if (picture == null || file.Length == 0) return false;
        string? folder = System.IO.Path.GetDirectoryName(file);
        if (!string.IsNullOrEmpty(folder)) System.IO.Directory.CreateDirectory(folder);
        return picture.SavePng(file) == Error.Ok;
    }

    // ---- Copying the view (This scan › Copy a picture of the view), V-50's other half ----------

    /// <summary>
    /// Put a picture of the view, as it is on the screen (its size, its
    /// background, nothing added), on the clipboard, for pasting into a
    /// document or a slide. The engine puts only text on the clipboard, so
    /// on Windows the picture goes straight to Windows; elsewhere the person
    /// is told to save it instead. Returns true when it was copied.
    /// </summary>
    private async Task<bool> CopyViewToClipboard()
    {
        if (_subject == null) return false;
        Vector2I size = PictureSizes(sheet: false)[0];
        Image? picture = await PictureOfTheView(new PictureOptions(size, PictureBackground.View, ScaleBar: false, Caption: false));
        if (picture == null)
        {
            Notice("The picture of the view could not be made: there is no window to draw it with.");
            return false;
        }
        if (OS.GetName() != "Windows")
        {
            Notice("Copying a picture works on Windows. Save a picture of the view… (This scan) saves it as a file instead.");
            return false;
        }
        picture.Convert(Image.Format.Rgba8);
        bool copied = WindowsClipboard.PutBitmap(ClipboardPicture.Dib(picture.GetWidth(), picture.GetHeight(), picture.GetData()));
        Notice(copied ? $"Copied a picture of the view ({picture.GetWidth()} × {picture.GetHeight()}): paste it into a document or a slide."
            : "The picture could not be put on the clipboard: another program may be holding it. Try again in a moment.");
        return copied;
    }

    /// <summary>The Windows clipboard, for a picture: the bitmap Windows programs paste (CF_DIB).</summary>
    private static class WindowsClipboard
    {
        private const uint BitmapFormat = 8;          // CF_DIB
        private const uint Movable = 0x0002;          // GMEM_MOVEABLE

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool OpenClipboard(System.IntPtr owner);
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool EmptyClipboard();
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern System.IntPtr SetClipboardData(uint format, System.IntPtr memory);
        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool CloseClipboard();
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern System.IntPtr GlobalAlloc(uint flags, System.UIntPtr bytes);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern System.IntPtr GlobalLock(System.IntPtr memory);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalUnlock(System.IntPtr memory);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern System.IntPtr GlobalFree(System.IntPtr memory);

        /// <summary>Put a bitmap on the clipboard, in place of what was there. False when the clipboard could not be had.</summary>
        public static bool PutBitmap(byte[] dib)
        {
            System.IntPtr memory = GlobalAlloc(Movable, (System.UIntPtr)dib.Length);
            if (memory == System.IntPtr.Zero) return false;
            System.IntPtr at = GlobalLock(memory);
            if (at == System.IntPtr.Zero)
            {
                GlobalFree(memory);
                return false;
            }
            System.Runtime.InteropServices.Marshal.Copy(dib, 0, at, dib.Length);
            GlobalUnlock(memory);
            // Another program may hold the clipboard for a moment: try a few times.
            bool open = false;
            for (int tries = 0; tries < 5 && !open; tries++)
            {
                open = OpenClipboard(System.IntPtr.Zero);
                if (!open) System.Threading.Thread.Sleep(20);
            }
            if (!open)
            {
                GlobalFree(memory);
                return false;
            }
            try
            {
                EmptyClipboard();
                // Once it is on the clipboard, the memory belongs to Windows.
                if (SetClipboardData(BitmapFormat, memory) != System.IntPtr.Zero) return true;
                GlobalFree(memory);
                return false;
            }
            finally
            {
                CloseClipboard();
            }
        }
    }

    // ---- The window of choices (This scan › Save a picture of the view…, Six views on one sheet…) ----

    private Window? _pictureWindow;
    private Label _pictureTitle = null!, _pictureSaid = null!;
    private Bones.Ui.ChoiceRow _pictureSizes = null!, _pictureBackgrounds = null!;
    private CheckBox _pictureBar = null!, _pictureCaption = null!;
    private Button _pictureSave = null!;
    private FileDialog? _pictureDialog;
    /// <summary>True while the window is choosing for the six-view sheet, false for a picture of the view.</summary>
    private bool _pictureForSheet;
    /// <summary>The view panel the window is choosing a picture of (VP-4), or null for the main view.</summary>
    private ViewPanel? _pictureForPanel;
    /// <summary>The choices last made, kept while the app runs: the picture's and the sheet's own size, and the rest shared.</summary>
    private int _pictureSizeChosen = 1, _sheetSizeChosen;
    private PictureBackground _pictureBackgroundChosen = PictureBackground.White;
    private bool _pictureBarChosen = true, _pictureCaptionChosen = true;
    private static readonly PictureBackground[] PictureBackgrounds = { PictureBackground.View, PictureBackground.White, PictureBackground.Black, PictureBackground.Clear };

    /// <summary>The sizes offered: for a picture, the view's own size first (a view panel's, for a picture of a panel); for the sheet, three sheets in the proportions of a page on its side.</summary>
    private List<Vector2I> PictureSizes(bool sheet, ViewPanel? panel = null)
    {
        if (sheet) return new() { new(3000, 2000), new(4500, 3000), new(6000, 4000) };
        Vector2I view = panel != null && IsInstanceValid(panel) && panel.Body.Size.X > 10f ? new Vector2I(Mathf.RoundToInt(panel.Body.Size.X), Mathf.RoundToInt(panel.Body.Size.Y))
            : _viewArea != null && _viewArea.Size.X > 10f ? new Vector2I(Mathf.RoundToInt(_viewArea.Size.X), Mathf.RoundToInt(_viewArea.Size.Y)) : new Vector2I(1280, 960);
        return new() { view, new(1920, 1080), new(3000, 2000), new(4000, 3000) };
    }

    /// <summary>Open the window of choices for a picture of the view, for the six-view sheet, or (VP-4) for a picture of a view panel.</summary>
    private void OpenPictureWindow(bool sheet, ViewPanel? panel = null)
    {
        if (!IsInsideTree() || (sheet && _specimenOnShow == null)) return;
        if (panel != null ? !_viewPanels.Contains(panel) || (HeldOf(panel) is { } held ? !held.IsReady : _subject == null) : _subject == null) return;
        BuildPictureWindow();
        _pictureForSheet = sheet;
        _pictureForPanel = sheet ? null : panel;
        _pictureTitle.Text = sheet ? "Six views on one sheet" : panel != null ? $"A picture of this panel: {panel.Title}" : "A picture of the view";
        _pictureWindow!.Title = sheet ? "Six views on one sheet" : panel != null ? "Save a picture of this panel" : "Save a picture of the view";
        List<Vector2I> sizes = PictureSizes(sheet, _pictureForPanel);
        string own = panel != null ? "the panel" : "the view";
        _pictureSizes.Make(sizes.Select((s, i) => ($"{s.X} × {s.Y}" + (!sheet && i == 0 ? $" ({own})" : ""),
            Bones.Ui.Tips.Text(!sheet && i == 0 ? $"As large as {own} is on the screen now" : $"{s.X} pixels across and {s.Y} down"))).ToList(), sheet ? _sheetSizeChosen : _pictureSizeChosen);
        _pictureBackgrounds.On = System.Array.IndexOf(PictureBackgrounds, _pictureBackgroundChosen);
        _pictureBar.ButtonPressed = _pictureBarChosen;
        _pictureCaption.ButtonPressed = _pictureCaptionChosen;
        _pictureSaid.Text = sheet
            ? "The scan's six named views, side by side at one scale, each named, in parallel projection."
            : panel != null ? "The panel as it is now: its scan, the marks it shows and how it draws them, in its own view."
            : "The view as it is now: the scan, its features and what is drawn on it.";
        _pictureSave.Disabled = false;
        _pictureWindow.ResetSize();
        _pictureWindow.PopupCentered();
    }

    private void BuildPictureWindow()
    {
        if (_pictureWindow != null) return;
        _pictureWindow = new Window
        {
            Name = "PictureChoices",
            Title = "Save a picture of the view",
            Visible = false,
            Transient = true,
            Exclusive = false,
            Unresizable = true,
            WrapControls = true,
        };
        _pictureWindow.CloseRequested += () => _pictureWindow.Hide();
        _pictureWindow.WindowInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) _pictureWindow.Hide();
        };
        AddChild(_pictureWindow);
        Panel backing = new();
        backing.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _pictureWindow.AddChild(backing);
        MarginContainer margin = new();
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) margin.AddThemeConstantOverride(side, 14);
        _pictureWindow.AddChild(margin);
        VBoxContainer column = new() { Name = "Column" };
        column.AddThemeConstantOverride("separation", 10);
        margin.AddChild(column);

        _pictureTitle = new Label { Name = "PictureTitle" };
        Bones.Ui.Look.FontSize(_pictureTitle, 17);
        column.AddChild(_pictureTitle);
        _pictureSaid = new Label { Name = "PictureSaid", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(520f, 0f) };
        _pictureSaid.AddThemeColorOverride("font_color", Bones.Ui.Look.Hint);
        column.AddChild(_pictureSaid);

        GridContainer grid = new() { Name = "Choices", Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 10);
        column.AddChild(grid);
        grid.AddChild(new Label { Text = "Size", CustomMinimumSize = new Vector2(110f, 0f) });
        _pictureSizes = new Bones.Ui.ChoiceRow { Name = "Sizes" };
        _pictureSizes.Chosen += i => { if (_pictureForSheet) _sheetSizeChosen = i; else _pictureSizeChosen = i; };
        grid.AddChild(_pictureSizes);
        grid.AddChild(new Label { Text = "Background" });
        _pictureBackgrounds = new Bones.Ui.ChoiceRow { Name = "Backgrounds" };
        _pictureBackgrounds.Make(new List<(string, string)>
        {
            ("As the view", Bones.Ui.Tips.Text("The view's own background, as on the screen")),
            ("White", Bones.Ui.Tips.Text("White, for a page or a report")),
            ("Black", Bones.Ui.Tips.Text("Black, for slides")),
            ("See-through", Bones.Ui.Tips.Text("No background: the bone alone, to lay over something else (the words are drawn dark)")),
        }, 1);
        _pictureBackgrounds.Chosen += i => _pictureBackgroundChosen = PictureBackgrounds[i];
        grid.AddChild(_pictureBackgrounds);

        _pictureBar = new CheckBox { Name = "ScaleBar", Text = "Scale bar", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("A bar of a round length under the picture, in the units you use; it says so when the scan's scale is not confirmed") };
        _pictureBar.Toggled += on => _pictureBarChosen = on;
        _pictureCaption = new CheckBox { Name = "Caption", Text = "Caption", FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("The bone and the view under the picture, then the scan's credit line and licence, as its licence asks") };
        _pictureCaption.Toggled += on => _pictureCaptionChosen = on;
        HBoxContainer ticks = new();
        ticks.AddThemeConstantOverride("separation", 18);
        ticks.AddChild(_pictureBar);
        ticks.AddChild(_pictureCaption);
        grid.AddChild(new Label { Text = "Under it" });
        grid.AddChild(ticks);

        HBoxContainer buttons = new() { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 8);
        column.AddChild(buttons);
        Button cancel = new() { Name = "Cancel", Text = "Cancel", CustomMinimumSize = new Vector2(110f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Close this window without saving (Esc)") };
        cancel.Pressed += () => _pictureWindow.Hide();
        buttons.AddChild(cancel);
        _pictureSave = new Button { Name = "Save", Text = "Save…", CustomMinimumSize = new Vector2(110f, 34f), FocusMode = Control.FocusModeEnum.None,
            TooltipText = Bones.Ui.Tips.Text("Choose where to save it, as a PNG picture") };
        _pictureSave.Pressed += AskWhereToSavePicture;
        buttons.AddChild(_pictureSave);
    }

    /// <summary>The choices as they stand in the window.</summary>
    private PictureOptions PictureChoices() =>
        new(PictureSizes(_pictureForSheet, _pictureForPanel)[Mathf.Clamp(_pictureForSheet ? _sheetSizeChosen : _pictureSizeChosen, 0, PictureSizes(_pictureForSheet, _pictureForPanel).Count - 1)],
            _pictureBackgroundChosen, _pictureBarChosen, _pictureCaptionChosen);

    private void AskWhereToSavePicture()
    {
        if (_subject == null || !IsInsideTree()) return;
        // A picture of a panel: of its own scan (VP-4).
        string scanId = _pictureForPanel != null && IsInstanceValid(_pictureForPanel) && HeldOf(_pictureForPanel) is { } held ? held.Specimen.Id : _specimenOnShow?.Id ?? (_mapOnShow ? "whole-skeleton" : "view");
        if (_pictureDialog == null)
        {
            _pictureDialog = new FileDialog
            {
                Unresizable = false,
                FileMode = FileDialog.FileModeEnum.SaveFile,
                Access = FileDialog.AccessEnum.Filesystem,
                Filters = new[] { "*.png ; A picture (PNG)" },
                Size = new Vector2I(900, 600),
            };
            _pictureDialog.FileSelected += path => _ = SavePictureTo(path);
            AddChild(_pictureDialog);
        }
        _pictureDialog.Title = _pictureForSheet ? "Save the six views" : "Save the picture";
        _pictureDialog.CurrentFile = Pictures.FileName(scanId, _pictureForSheet ? "six-views" : _pictureForPanel != null ? "panel" : "view");
        _pictureDialog.PopupCentered();
    }

    /// <summary>Make the picture or the sheet with the window's choices and save it (".png" is added when the name has no ending); the person is told either way.</summary>
    private async Task<bool> SavePictureTo(string path)
    {
        if (System.IO.Path.GetExtension(path).Length == 0) path += ".png";
        bool sheet = _pictureForSheet;
        ViewPanel? panel = sheet ? null : _pictureForPanel;
        // The panel whose picture was asked for may have been closed while the window was open.
        if (panel != null && !_viewPanels.Contains(panel))
        {
            _pictureWindow?.Hide();
            Notice("The view panel was closed, so its picture could not be made.");
            return false;
        }
        _pictureSave.Disabled = true;
        _pictureSaid.Text = sheet ? "Making the sheet…" : "Making the picture…";
        Image? made = sheet ? await SixViewSheetImage(PictureChoices()) : panel != null ? await PictureOfPanel(panel, PictureChoices()) : await PictureOfTheView(PictureChoices());
        bool saved;
        try
        {
            saved = SavePicture(made, path);
        }
        catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException or System.ArgumentException or System.NotSupportedException)
        {
            saved = false;
        }
        _pictureSave.Disabled = false;
        _pictureWindow?.Hide();
        if (saved) LessonSaw("picture saved");
        Notice(saved ? $"Saved {(sheet ? "the six views" : "the picture")} as {path}." : $"Could not save {(sheet ? "the six views" : "the picture")} as {path}: the folder may not be writable.");
        return saved;
    }

    /// <summary>
    /// The options a picture or a sheet is made with, from the command line:
    /// "--picture-size=1600x1200", "--picture-background=white" (or black,
    /// clear, view), "--picture-bar=no", "--picture-caption=no".
    /// </summary>
    private static PictureOptions PictureOptionsFromCommandLine(Vector2I standard)
    {
        string[] args = OS.GetCmdlineUserArgs();
        string Value(string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? "";
        Vector2I size = standard;
        string[] wanted = Value("--picture-size").Split('x');
        if (wanted.Length == 2 && int.TryParse(wanted[0], out int w) && int.TryParse(wanted[1], out int h)) size = new Vector2I(w, h);
        PictureBackground background = Value("--picture-background") switch
        {
            "black" => PictureBackground.Black,
            "clear" => PictureBackground.Clear,
            "view" => PictureBackground.View,
            _ => PictureBackground.White,
        };
        return new PictureOptions(size, background, Value("--picture-bar") != "no", Value("--picture-caption") != "no");
    }

    /// <summary>With "--show=…": "--picture=<file>" saves a picture of the view, "--sheet=<file>" the six-view sheet ({id} is the scan's id).</summary>
    private async Task MakePicturesFromCommandLine(string id)
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith("--picture="))?["--picture=".Length..] is { } pictureFile)
        {
            string file = pictureFile.Replace("{id}", id);
            GD.Print(SavePicture(await PictureOfTheView(PictureOptionsFromCommandLine(new Vector2I(2000, 1500))), file) ? $"picture of the view: {file}" : $"picture of the view: not made ({file})");
        }
        if (args.FirstOrDefault(a => a.StartsWith("--sheet="))?["--sheet=".Length..] is { } sheetFile)
        {
            string file = sheetFile.Replace("{id}", id);
            GD.Print(SavePicture(await SixViewSheetImage(PictureOptionsFromCommandLine(new Vector2I(3000, 2000))), file) ? $"six-view sheet: {file}" : $"six-view sheet: not made ({file})");
        }
    }
}
