// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bones.Core;
using Bones.Core.Import;
using static Bones.Core.Tests.Program;

namespace Bones.Core.Tests;

/// <summary>Checks for model settings, anatomical directions and features that follow the surface.</summary>
public static class ModelTests
{
    public static void Run(ContentPack pack)
    {
        Directions(pack);
        Settings(pack);
        Surface();
        Sections();
        SlabsAndBoxes();
        ThreePointPlanes();
        OutlineFiles();
        Measuring();
        Angles();
        Boards();
        Fits();
        Cylinders();
        FitsToPaint();
        Heights();
        WholeScans();
        Curvature();
        Thickness();
        SpinAxes();
        MeasurementTables();
        Units();
        History();
        Bookmarks();
        FeaturesInModelFile();
        ModelRecordInFile(pack);
        Scale();
        UserData();
        Marks(pack);
    }

    private static void Marks(ContentPack pack)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-marks-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "scan-marks.json");
        try
        {
            ScanMarks marks = ScanMarks.Load(file, out string problem);
            Check("marks: with no file yet there are none, and that is not a problem", problem.Length == 0 && marks.Sources.Count == 0 && marks.Codes.Count == 0);
            bool given = marks.EnsureSources(new[] { "UNCG Imaging Lab", "Andreas Kontny", "", "UNCG Imaging Lab" });
            Check("marks: each source of scans is given a colour of its own, once",
                given && marks.Sources.Count == 2 && marks.SourceColour("Andreas Kontny") != marks.SourceColour("UNCG Imaging Lab")
                && ScanMarks.IsColour(marks.SourceColour("Andreas Kontny")) && !marks.EnsureSources(new[] { "Andreas Kontny" })
                && marks.SourceColour("Nobody") == ScanMarks.UnknownColour);
            string kept = marks.SourceColour("Andreas Kontny");
            marks.EnsureSources(new[] { "A third source" });
            Check("marks: a source keeps its colour when others arrive, and its colour can be changed",
                marks.SourceColour("Andreas Kontny") == kept && marks.SourceColour("A third source") != kept
                && marks.SetSourceColour("Andreas Kontny", "#112233") && marks.SourceColour("Andreas Kontny") == "#112233"
                && !marks.SetSourceColour("Andreas Kontny", "#112233") && !marks.SetSourceColour("Andreas Kontny", "blue"));
            ColourCode fracture = marks.Add("Fracture", "#FF0000");
            ColourCode second = marks.Add("fracture");
            Check("marks: a person's own codes have a name and a colour each, and names of their own",
                fracture.Colour == "#ff0000" && second.Name == "fracture 2" && second.Id != fracture.Id && ScanMarks.IsColour(second.Colour)
                && marks.Rename(second.Id, "Osteoporosis") && !marks.Rename(second.Id, " ") && marks.SetColour(second.Id, "#00ff00") && !marks.SetColour(second.Id, "green"));
            Check("marks: codes are put on scans and taken off; a scan can carry several",
                marks.Assign("hip_r", fracture.Id, true) && marks.Assign("hip_r", second.Id, true) && !marks.Assign("hip_r", second.Id, true) && !marks.Assign("hip_r", "no_such_code", true)
                && marks.CodesOn("hip_r").Select(c => c.Name).SequenceEqual(new[] { "Fracture", "Osteoporosis" }) && marks.Has("hip_r", fracture.Id)
                && marks.Assign("hip_r", second.Id, false) && marks.CodesOn("hip_r").Count == 1 && marks.CodesOn("rib_2").Count == 0);
            List<ColourMark> shown = marks.MarksOf("hip_r", "UNCG Imaging Lab");
            Check("marks: beside a scan, where it is from comes first, then the person's codes",
                shown.Count == 2 && shown[0].Name == "From UNCG Imaging Lab" && shown[0].Colour == marks.SourceColour("UNCG Imaging Lab") && shown[1] == new ColourMark("Fracture", "#ff0000"));
            Check("marks: a scan is rated from one star to five, or not at all",
                marks.Rate("hip_r", 4) && marks.RatingOf("hip_r") == 4 && !marks.Rate("hip_r", 4) && !marks.Rate("hip_r", 6) && marks.RatingOf("rib_2") == 0
                && ScanMarks.Stars(4) == "★★★★☆" && ScanMarks.Stars(0) == "" && marks.Rate("rib_2", 5) && marks.Rate("rib_2", 0) && marks.RatingOf("rib_2") == 0);
            Check("marks: a scan can be set aside as ignored, and brought back",
                marks.Ignore("rib_2", true) && marks.IsIgnored("rib_2") && !marks.Ignore("rib_2", true) && marks.Ignore("rib_2", false) && !marks.IsIgnored("rib_2") && marks.Ignore("rib_2", true));
            marks.Save(file);
            ScanMarks back = ScanMarks.Load(file, out _);
            Check("marks: all of it is kept in a file and comes back",
                back.SourceColour("Andreas Kontny") == "#112233" && back.Codes.Count == 2 && back.Has("hip_r", fracture.Id) && back.RatingOf("hip_r") == 4 && back.IsIgnored("rib_2"));
            Check("marks: taking a code away takes it off every scan", back.Remove(fracture.Id) && back.Codes.Count == 1 && back.CodesOn("hip_r").Count == 0 && !back.Remove(fracture.Id));
            Check("marks: when a scan goes, what was marked on it goes too", back.Forget("hip_r") && back.RatingOf("hip_r") == 0 && back.Forget("rib_2") && !back.IsIgnored("rib_2") && !back.Forget("rib_2"));
            File.WriteAllText(file, "{ not marks");
            Check("marks: a damaged file gives none, says why, and is copied aside", ScanMarks.Load(file, out string why).Codes.Count == 0 && why.Length > 0 && File.Exists(file + ".damaged"));

            // Where a scan belongs when it is known to be one of several bones.
            Check("groups: a scan that is one of the cervical vertebrae belongs with the cervical vertebrae",
                pack.NearestGroup(new[] { "c3", "c4", "c5", "c6", "c7" }) == "cervical" && pack.NearestGroup(new[] { "c3" }) == "cervical");
            string both = pack.NearestGroup(new[] { "femur_l", "femur_r" });
            Check("groups: a bone of unknown side belongs to the smallest group that holds both sides",
                both.Length > 0 && pack.BonesInGroup(both).Any(b => b.Id == "femur_l") && pack.BonesInGroup(both).Any(b => b.Id == "femur_r")
                && pack.BonesInGroup(both).Count < pack.Bones.Count && pack.NearestGroup(new[] { "no_such_bone" }) == "" && pack.NearestGroup(Array.Empty<string>()) == "");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void Scale()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-scale-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Check("scale: a statement of units is read however it is written",
                UnitsInFile.InText("# Units: mm") == "mm" && UnitsInFile.InText("comment units = Millimeters") == "mm" && UnitsInFile.InText("UNITS=CM") == "cm"
                && UnitsInFile.InText("# unit of measurement: inches") == "in" && UnitsInFile.InText("# File units are in metres") == "m" && UnitsInFile.InText("obj_info Units (mm)") == "mm");
            Check("scale: text that states no units is not read as doing so",
                UnitsInFile.InText("# 5 mm thick slices") == "" && UnitsInFile.InText("# made in Blender") == "" && UnitsInFile.InText("# vertices 1200 m") == ""
                && UnitsInFile.InText("solid femur") == "" && UnitsInFile.InText("# united in mm") == "");

            string Write(string name, string text)
            {
                string path = Path.Combine(folder, name);
                File.WriteAllText(path, text);
                return path;
            }
            Check("scale: an OBJ file's comments are looked through for its units, and only its comments",
                UnitsInFile.Find(Write("a.obj", "# scanner export\n# Units: cm\nv 0 0 0\n")) is { Units: "cm", Known: true }
                && !UnitsInFile.Find(Write("b.obj", "o units_mm\nv 0 0 0\n# 3 faces\n")).Known);
            Check("scale: a PLY file's header comments are looked through, in a binary file too",
                UnitsInFile.Find(Write("a.ply", "ply\nformat binary_little_endian 1.0\ncomment units: millimeters\nelement vertex 0\nend_header\n\u0001\u0002units: m")).Units == "mm"
                && !UnitsInFile.Find(Write("b.ply", "ply\nformat ascii 1.0\ncomment made by hand\nelement vertex 0\nend_header\n")).Known);
            byte[] stl = new byte[84 + 50];
            System.Text.Encoding.ASCII.GetBytes("Exported scan UNITS=mm").CopyTo(stl, 0);
            File.WriteAllBytes(Path.Combine(folder, "a.stl"), stl);
            Check("scale: an STL file's header is looked at, binary or text",
                UnitsInFile.Find(Path.Combine(folder, "a.stl")).Units == "mm" && UnitsInFile.Find(Write("b.stl", "solid bone units: inch\nendsolid bone\n")).Units == "in"
                && !UnitsInFile.Find(Write("c.stl", "solid bone\nendsolid bone\n")).Known);
            Check("scale: a glTF file is in metres by its standard; a file that is missing or of another kind states nothing",
                UnitsInFile.Find(Write("a.glb", "glTF")) is { Units: "m" } && !UnitsInFile.Find(Path.Combine(folder, "none.obj")).Known && !UnitsInFile.Find(Write("a.txt", "units: mm")).Known);

            ModelScale fresh = new();
            Check("scale: a model with no record of its scale is unconfirmed, taken as millimetres", !fresh.Confirmed && fresh.Units == "mm" && fresh.ImportedAs == "mm" && fresh.Factor == 1.0);
            ModelScale corrected = new() { ImportedAs = "mm", Units = "cm", ConfirmedBy = ModelScale.ByPerson };
            Check("scale: units corrected after import change what a stored length is worth, not the model",
                corrected.Confirmed && corrected.Factor == 10.0 && new ModelScale { ImportedAs = "m", Units = "mm" }.Factor == 0.001 && new ModelScale { ImportedAs = "in", Units = "in" }.Factor == 1.0);
            Check("scale: sizes a bone cannot have are told from those it can", ModelScale.Believable(4) && ModelScale.Believable(480) && !ModelScale.Believable(0.2) && !ModelScale.Believable(320000));
            StatedUnits says = new("mm", "a comment in the file says millimetres");
            Check("scale: at import the file's own statement settles it, then a person's check, otherwise nothing does",
                ModelScale.AtImport(says, "mm", false, 320).ConfirmedBy == ModelScale.ByFile
                && ModelScale.AtImport(StatedUnits.None, "cm", true, 320).ConfirmedBy == ModelScale.ByPerson
                && !ModelScale.AtImport(StatedUnits.None, "cm", false, 320).Confirmed
                && !ModelScale.AtImport(says, "cm", false, 3200).Confirmed
                && !ModelScale.AtImport(says, "mm", false, 320000).Confirmed
                && ModelScale.AtImport(says, "mm", true, 320000).ConfirmedBy == ModelScale.ByPerson);

            // Kept with the model's settings, and read back; settings written before this was kept still read.
            string settingsFile = Path.Combine(folder, "model.json");
            ModelSettings settings = new() { Scale = corrected };
            ModelSettingsStore.Save(settingsFile, settings);
            ModelSettings back = ModelSettingsStore.Load(settingsFile, out string problem);
            File.WriteAllText(settingsFile, "{ \"schema\": 1, \"termSet\": \"general\", \"annotations\": [] }");
            ModelSettings old = ModelSettingsStore.Load(settingsFile, out string oldProblem);
            ModelSettings into = new();
            ModelSettingsStore.CopyInto(back, into);
            Check("scale: it is kept with the model's settings; settings from before it was kept read as unconfirmed",
                problem.Length == 0 && back.Scale.ConfirmedBy == ModelScale.ByPerson && back.Scale.Units == "cm" && back.Scale.Factor == 10.0
                && oldProblem.Length == 0 && !old.Scale.Confirmed && old.Scale.Factor == 1.0 && into.Scale.Units == "cm" && into.Scale.Confirmed);

            // Every figure shown follows the scale of the model on show, and is marked while that is unconfirmed.
            LengthUnit unitBefore = Measure.Unit;
            Measure.Unit = LengthUnit.Millimetres;
            string plainLength = Measure.Show(12.5), plainArea = Measure.ShowArea(4);
            Measure.ModelScale = 10;
            string scaledLength = Measure.Show(12.5), scaledArea = Measure.ShowArea(4);
            Measure.ScaleUnconfirmed = true;
            string markedLength = Measure.Show(12.5), markedArea = Measure.ShowArea(4);
            Measure.ModelScale = 1;
            Measure.ScaleUnconfirmed = false;
            Measure.Unit = unitBefore;
            Check("scale: lengths follow the model's scale and areas its square",
                scaledLength == Measure.Show(125.0, LengthUnit.Millimetres) && scaledArea == Measure.ShowArea(400.0, LengthUnit.Millimetres) && plainLength != scaledLength && plainArea != scaledArea);
            Check("scale: while the scale is unconfirmed every figure carries a mark",
                markedLength == scaledLength + Measure.UnconfirmedMark && markedArea == scaledArea + Measure.UnconfirmedMark && !plainLength.Contains("?"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void UserData()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-userdata-" + Guid.NewGuid().ToString("N"));
        string old = Path.Combine(folder, "Godot", "app_userdata", "Bones"), now = Path.Combine(folder, "Bones");
        try
        {
            Directory.CreateDirectory(Path.Combine(old, "notes", "human-adult"));
            Directory.CreateDirectory(Path.Combine(old, "bookmarks-pictures"));
            Directory.CreateDirectory(Path.Combine(old, "logs"));
            File.WriteAllText(Path.Combine(old, "layout.cfg"), "layout");
            File.WriteAllText(Path.Combine(old, "bookmarks.json"), "bookmarks");
            File.WriteAllText(Path.Combine(old, "bookmarks-pictures", "b1.png"), "picture");
            File.WriteAllText(Path.Combine(old, "notes", "human-adult", "femur.json"), "notes");
            File.WriteAllText(Path.Combine(old, "logs", "godot.log"), "log");
            // The engine has already made the new folder and put its own things in it by the time the app looks.
            Directory.CreateDirectory(Path.Combine(now, "logs"));
            (List<string> moved, List<string> problems) = UserDataMove.Run(old, now);
            Check("user data: layout, bookmarks, their pictures and notes are moved to the app's own folder; the engine's files stay",
                problems.Count == 0 && moved.Count == 4 && File.ReadAllText(Path.Combine(now, "bookmarks.json")) == "bookmarks" && File.ReadAllText(Path.Combine(now, "layout.cfg")) == "layout"
                && File.Exists(Path.Combine(now, "bookmarks-pictures", "b1.png")) && File.ReadAllText(Path.Combine(now, "notes", "human-adult", "femur.json")) == "notes"
                && !File.Exists(Path.Combine(old, "bookmarks.json")) && !Directory.Exists(Path.Combine(old, "notes")) && File.Exists(Path.Combine(old, "logs", "godot.log")));
            File.WriteAllText(Path.Combine(old, "bookmarks.json"), "older");
            File.WriteAllText(Path.Combine(now, "bookmarks.json"), "newer");
            (List<string> again, _) = UserDataMove.Run(old, now);
            Check("user data: once the new folder holds data, nothing is moved over it",
                again.Count == 0 && File.ReadAllText(Path.Combine(now, "bookmarks.json")) == "newer" && File.ReadAllText(Path.Combine(old, "bookmarks.json")) == "older");
            Check("user data: with no old folder, or the same folder, nothing happens",
                UserDataMove.Run(Path.Combine(folder, "none"), Path.Combine(folder, "fresh")).Moved.Count == 0 && !Directory.Exists(Path.Combine(folder, "fresh"))
                && UserDataMove.Run(now, now).Moved.Count == 0);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void FeaturesInModelFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-features-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // A flat scan ten millimetres square, as a pack file.
            const int side = 11;
            Bones.Core.Import.ScanMesh mesh = new() { Positions = new float[side * side * 3], Normals = new float[side * side * 3], Indices = new int[(side - 1) * (side - 1) * 6] };
            for (int y = 0, i = 0; y < side; y++)
                for (int x = 0; x < side; x++, i++)
                {
                    mesh.Positions[i * 3] = x;
                    mesh.Positions[i * 3 + 1] = y;
                    mesh.Normals[i * 3 + 2] = 1f;
                }
            for (int y = 0, t = 0; y < side - 1; y++)
                for (int x = 0; x < side - 1; x++)
                {
                    int a = y * side + x;
                    foreach (int corner in new[] { a, a + 1, a + side, a + 1, a + side + 1, a + side }) mesh.Indices[t++] = corner;
                }
            string file = Path.Combine(folder, "display.glb");
            Bones.Core.Import.GlbWriter.Write(file, mesh, "plate");
            SurfaceGraph surface = new(mesh.Positions, mesh.Indices, mesh.Normals);
            Bones.Core.Import.ScanMesh scan = Bones.Core.Import.ScanReader.Read(file);
            long bareLength = new FileInfo(file).Length;

            List<Annotation> features = new()
            {
                new Annotation { Id = "a1", Kind = AnnotationKind.Point, Name = "Nutrient foramen", Note = "Where the artery enters.", Start = new double[] { 1, 1, 0 }, Colour = "#ff5a5f" },
                new Annotation { Id = "a2", Kind = AnnotationKind.Distance, Name = "Width", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 3, 4, 0 } } },
                new Annotation { Id = "a3", Kind = AnnotationKind.Polygon, Name = "Facet", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 4, 0, 0 }, new double[] { 4, 3, 0 } } },
                new Annotation { Id = "a4", Kind = AnnotationKind.Line, Name = "", Start = new double[] { 0, 5, 0 }, Path = { new double[] { 0, 5, 0 }, new double[] { 1, 5, 0 }, new double[] { 2, 5, 0 } } },
                new Annotation { Id = "a5", Kind = AnnotationKind.Area, Name = "Fossa", Start = new double[] { 5, 5, 0 }, Radius = 2 },
                new Annotation { Id = "a6", Kind = AnnotationKind.Brush, Name = "Attachment", Start = new double[] { 0, 0, 0 }, Painted = { 0, 24 }, PaintedOf = surface.PointCount },
                new Annotation { Id = "a7", Kind = AnnotationKind.Angle, Name = "Gonial angle", Start = new double[] { 3, 0, 0 }, Path = { new double[] { 3, 0, 0 }, new double[] { 0, 0, 0 }, new double[] { 0, 4, 0 } } },
                new Annotation { Id = "a9", Kind = AnnotationKind.Angle, Name = "Neck-shaft angle", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 2, 0, 0 }, new double[] { 0, 5, 0 }, new double[] { 0, 5, 3 } } },
                new Annotation { Id = "a10", Kind = AnnotationKind.Fit, Name = "Head", Fit = FitMeasure.Circle, Start = new double[] { 5, 0, 0 }, Path = { new double[] { 5, 0, 0 }, new double[] { 0, 5, 0 }, new double[] { -5, 0, 0 } } },
                new Annotation { Id = "a8", Kind = AnnotationKind.Board, Name = "Greatest length", Start = new double[] { 5, 2, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 10, 4, 0 } }, Board = BoardMeasure.Word(BoardMeasure.Greatest, new double[] { 1, 0, 0 }) },
                // Six spots on a shaft of radius 2 standing up at (5, 5), three round its foot and three round it 4 higher.
                new Annotation { Id = "a11", Kind = AnnotationKind.Fit, Name = "Shaft", Fit = FitMeasure.Cylinder, Start = new double[] { 7, 5, 0 },
                    Path = Enumerable.Range(0, 6).Select(i => new[] { 5 + 2 * Math.Cos(i * Math.PI / 3), 5 + 2 * Math.Sin(i * Math.PI / 3), i % 2 == 0 ? 0.0 : 4.0 }).ToList() },
                // A plane fitted to the whole plate, painted.
                new Annotation { Id = "a12", Kind = AnnotationKind.Fit, Name = "Plate", Fit = FitMeasure.Plane, Start = new double[] { 0, 0, 0 }, Painted = { 0, surface.PointCount }, PaintedOf = surface.PointCount },
                // A point 4 above a plane through three points, and 4 from a chord 10 long.
                new Annotation { Id = "a13", Kind = AnnotationKind.Height, Name = "Process height", Height = HeightMeasure.Plane, Start = new double[] { 2, 3, 4 },
                    Path = { new double[] { 0, 0, 0 }, new double[] { 10, 0, 0 }, new double[] { 0, 10, 0 }, new double[] { 2, 3, 4 } } },
                new Annotation { Id = "a14", Kind = AnnotationKind.Height, Name = "Subtense", Height = HeightMeasure.Line, Start = new double[] { 3, 4, 0 },
                    Path = { new double[] { 0, 0, 0 }, new double[] { 10, 0, 0 }, new double[] { 3, 4, 0 } } },
            };
            int written = GlbAnnotations.Write(file, features, surface, 7.0);
            List<string> names = GlbAnnotations.NamesIn(file), data = GlbAnnotations.DataIn(file);
            Check("model file: every feature is written into the .glb as a named part, an unnamed one by its kind",
                written == 14 && names.SequenceEqual(new[] { "Nutrient foramen", "Width", "Facet", "line", "Fossa", "Attachment", "Gonial angle", "Neck-shaft angle", "Head", "Greatest length", "Shaft", "Plate", "Process height", "Subtense" }));
            Check("model file: each carries its data: kind, name, note, colour, where it is and its measurements in millimetres",
                data.Count == 14 && data[0].Contains("\"kind\":\"point\"") && data[0].Contains("Where the artery enters.") && data[0].Contains("#ff5a5f") && data[0].Contains("\"position\":[1,1,0]")
                && data[1].Contains("\"length\":5") && data[2].Contains("\"area\":6") && data[2].Contains("\"perimeter\":12") && data[3].Contains("\"length_along_surface\":2")
                && data[4].Contains("\"reach_along_surface\":2") && data[4].Contains("\"surface_area\":") && data[5].Contains("\"surface_area\":"));
            Check("model file: an angle carries its kind, its three points, its angle in degrees and the lengths of its two arms",
                data[6].Contains("\"kind\":\"angle\"") && data[6].Contains("\"angle_degrees\":90") && data[6].Contains("\"arms\":[3,4]") && data[6].Contains("\"points\":[[3,0,0],[0,0,0],[0,4,0]]"));
            Check("model file: a board measurement carries its reading between the plates, its direction and how it was chosen",
                data[9].Contains("\"kind\":\"board\"") && data[9].Contains("\"length\":10") && data[9].Contains("\"direction\":[1,0,0]") && data[9].Contains("\"measured\":\"greatest\""));
            Check("model file: a fitted shape carries the shape, its centre, its diameter and how far its spots lie from it",
                data[8].Contains("\"kind\":\"fit\"") && data[8].Contains("\"shape\":\"circle\"") && data[8].Contains("\"diameter\":10") && data[8].Contains("\"centre\":[0,0,0]") && data[8].Contains("\"rms_deviation\":0"));
            Check("model file: a fitted cylinder carries its axis, its diameter, how far its spots reach along it, and that it was fitted to picked spots",
                data[10].Contains("\"shape\":\"cylinder\"") && data[10].Contains("\"axis\":[0,0,1]") && data[10].Contains("\"diameter\":4") && data[10].Contains("\"length\":4")
                && data[10].Contains("\"centre\":[5,5,2]") && data[10].Contains("\"fitted_to\":\"picked spots\"") && data[10].Contains("\"spots\":6") && !data[10].Contains("\"normal\""));
            Check($"model file: a shape fitted to paint says so, and how many painted points it was fitted to ({surface.PointCount}); it has no picked points",
                data[11].Contains("\"shape\":\"plane\"") && data[11].Contains("\"fitted_to\":\"painted surface\"") && data[11].Contains($"\"spots\":{surface.PointCount}")
                && data[11].Contains("\"rms_deviation\":0") && !data[11].Contains("\"points\""));
            Check("model file: a height carries how far the point is from the plane, the foot of the square from it, the plane's direction and what it was measured from",
                data[12].Contains("\"kind\":\"height\"") && data[12].Contains("\"height\":4") && data[12].Contains("\"foot\":[2,3,0]") && data[12].Contains("\"plane_normal\":[0,0,1]")
                && data[12].Contains("\"from\":\"plane through three points\""));
            Check("model file: a subtense carries its height, its chord and where the foot falls along the chord",
                data[13].Contains("\"height\":4") && data[13].Contains("\"chord\":10") && data[13].Contains("\"fraction\":0.3") && data[13].Contains("\"from\":\"line\""));
            Check("model file: an angle between two lines carries its angle, that it is between two lines, and each line's length",
                data[7].Contains("\"angle_degrees\":90") && data[7].Contains("\"between\":\"two lines\"") && data[7].Contains("\"lines\":[2,3]"));
            Bones.Core.Import.ScanMesh withFeatures = Bones.Core.Import.ScanReader.Read(file);
            Check("model file: the scan itself is untouched: read back, it is the same points and triangles, and the features are not mistaken for bone",
                new FileInfo(file).Length > bareLength && withFeatures.Positions.SequenceEqual(scan.Positions) && withFeatures.Indices.SequenceEqual(scan.Indices));
            byte[] first = File.ReadAllBytes(file);
            GlbAnnotations.Write(file, features, surface, 7.0);
            Check("model file: writing the same features again replaces them; the file does not grow", File.ReadAllBytes(file).SequenceEqual(first));
            Check("model file: the file says which features it holds, so that a change can be told",
                GlbAnnotations.StampIn(file) == GlbAnnotations.StampOf(features) && GlbAnnotations.StampIn(file).Length == 16);
            features[0].Name = "Nutrient foramen (posterior)";
            Check("model file: renaming a feature changes that mark", GlbAnnotations.StampOf(features) != GlbAnnotations.StampIn(file));

            string copy = Path.Combine(folder, "copy.glb");
            GlbAnnotations.Write(file, features.Take(2).ToList(), null, 7.0, copy);
            Check("model file: a copy can be written elsewhere, leaving the first file as it was",
                File.ReadAllBytes(file).SequenceEqual(first) && GlbAnnotations.NamesIn(copy).SequenceEqual(new[] { "Nutrient foramen (posterior)", "Width" }));
            GlbAnnotations.Write(copy, features, null, 7.0);
            Check("model file: without the scan's surface, areas are still written, as data; so is a shape fitted to paint, without its figures",
                GlbAnnotations.NamesIn(copy).Count == 14 && !GlbAnnotations.DataIn(copy)[5].Contains("surface_area")
                && GlbAnnotations.DataIn(copy)[11].Contains("\"fitted_to\":\"painted surface\"") && !GlbAnnotations.DataIn(copy)[11].Contains("\"centre\""));

            GlbAnnotations.Write(file, new List<Annotation>(), surface, 7.0);
            Bones.Core.Import.ScanMesh bare = Bones.Core.Import.ScanReader.Read(file);
            Check("model file: with no features left, they are taken out and the scan is as before",
                GlbAnnotations.NamesIn(file).Count == 0 && GlbAnnotations.StampIn(file) == "" && bare.Positions.SequenceEqual(scan.Positions) && bare.Indices.SequenceEqual(scan.Indices)
                && new FileInfo(file).Length <= bareLength + 16);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>D-090: the model file and a saved copy carry what Bones knows about the scan, every feature (hidden ones marked hidden), and, in a copy only, the person's own marks.</summary>
    private static void ModelRecordInFile(ContentPack pack)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-record-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // A flat scan ten millimetres square.
            const int side = 11;
            Bones.Core.Import.ScanMesh mesh = new() { Positions = new float[side * side * 3], Normals = new float[side * side * 3], Indices = new int[(side - 1) * (side - 1) * 6] };
            for (int y = 0, i = 0; y < side; y++)
                for (int x = 0; x < side; x++, i++)
                {
                    mesh.Positions[i * 3] = x;
                    mesh.Positions[i * 3 + 1] = y;
                    mesh.Normals[i * 3 + 2] = 1f;
                }
            for (int y = 0, t = 0; y < side - 1; y++)
                for (int x = 0; x < side - 1; x++)
                {
                    int a = y * side + x;
                    foreach (int corner in new[] { a, a + 1, a + side, a + 1, a + side + 1, a + side }) mesh.Indices[t++] = corner;
                }
            string file = Path.Combine(folder, "display.glb");
            Bones.Core.Import.GlbWriter.Write(file, mesh, "plate");
            byte[] bareBytes = File.ReadAllBytes(file);
            Bones.Core.Import.ScanMesh scan = Bones.Core.Import.ScanReader.Read(file);

            Specimen humerus = pack.Specimens.First(s => s.Id == "humerus_l_kontny");
            ModelSettings settings = new()
            {
                Orientation = new ModelOrientation { Right = new double[] { 1, 0, 0 }, Anterior = new double[] { 0, 1, 0 }, Superior = new double[] { 0, 0, 1 } },
                TermSet = "limb",
                Labels = new DirectionLabels { Superior = "Proximal", Inferior = "Distal", Right = "Lateral", Left = "Medial" },
                SideBasis = SideBasis.ReadFromScan,
                Scale = new ModelScale { Units = "mm", ImportedAs = "mm", Note = "The file does not say which units it uses." },
            };
            List<Annotation> features = new()
            {
                new Annotation { Id = "a1", Kind = AnnotationKind.Point, Name = "Nutrient foramen", Start = new double[] { 1, 1, 0 } },
                new Annotation { Id = "a2", Kind = AnnotationKind.Distance, Name = "Width", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 3, 4, 0 } }, Shown = false, Figures = false },
                new Annotation { Id = "a3", Kind = AnnotationKind.Polygon, Name = "Facet", Start = new double[] { 0, 0, 0 }, Path = { new double[] { 0, 0, 0 }, new double[] { 4, 0, 0 }, new double[] { 4, 3, 0 } }, Study = false },
            };
            ModelRecord record = ModelRecord.Of(pack, humerus, settings);
            GlbAnnotations.Write(file, features, null, 7.0, model: record);
            string model = GlbAnnotations.ModelIn(file);
            List<string> data = GlbAnnotations.DataIn(file);
            Check("record in the model file: the scan, its bone by its standard name, its side and how the side was settled",
                model.Contains("\"scan\":\"humerus_l_kontny\"") && model.Contains("\"bone\":\"Humerus (left)\"") && model.Contains("\"bone_id\":\"humerus_l\"")
                && model.Contains("\"side\":\"left\"") && model.Contains("\"side_settled\":\"read from the scan, not confirmed\"") && model.Contains("\"kind_of_bone\":\"bone\""));
            Check("record in the model file: where it came from, its credit line, its licence and the licence's own text",
                model.Contains("\"credit\":") && model.Contains("by Andreas Kontny is licensed under Creative Commons Attribution") && model.Contains("\"licence\":\"CC BY 4.0\"")
                && model.Contains("\"licence_text\":\"https://creativecommons.org/licenses/by/4.0/\"") && model.Contains("\"page\":\"https://skfb.ly/pxGDw\"")
                && model.Contains("\"collection\":{\"id\":\"human-adult\""));
            Check("record in the model file: what an anatomist still has to confirm, and the kind of specimen",
                model.Contains("\"awaiting_review\":\"Side is not stated by the source") && model.Contains("\"specimen\":\"reference\"") && !model.Contains("\"own_scan\""));
            Check("record in the model file: which way it sits and the names of its six views",
                model.Contains("\"set_up\":true") && model.Contains("\"superior\":\"Proximal\"") && model.Contains("\"left\":\"Medial\"") && model.Contains("\"names_from\":\"limb\"")
                && model.Contains("\"toward_right\":[1,0,0]") && model.Contains("\"toward_superior\":[0,0,1]") && !model.Contains("\"own\":true"));
            Check("record in the model file: its units and that they are not confirmed, with the reason, and how many features (and hidden)",
                model.Contains("\"coordinates\":\"millimetres\"") && model.Contains("\"confirmed\":false") && model.Contains("The file does not say which units it uses.")
                && model.Contains("\"features\":3") && model.Contains("\"hidden_features\":1") && !model.Contains("\"factor\""));
            Check("record in the model file: every feature is written, a hidden one too, each saying whether it is shown",
                GlbAnnotations.NamesIn(file).SequenceEqual(new[] { "Nutrient foramen", "Width", "Facet" }) && data[0].Contains("\"shown\":true") && data[1].Contains("\"shown\":false")
                && data[1].Contains("\"figures_shown\":false") && data[2].Contains("\"in_study\":false") && !data[0].Contains("\"in_study\""));
            (List<string> used, List<string> required) = GlbAnnotations.ExtensionsIn(file);
            Check("record in the model file: a hidden feature is marked hidden for programs that can hide a part, never required of the rest",
                GlbAnnotations.HiddenIn(file).SequenceEqual(new[] { "Width" }) && used.SequenceEqual(new[] { GlbAnnotations.VisibilityExtension }) && required.Count == 0);
            Check("record in the model file: no personal marks go into it, and no feature is marked as the person's own",
                GlbAnnotations.PersonalIn(file) == "" && data.All(d => !d.Contains("\"own\":true")));
            Bones.Core.Import.ScanMesh withRecord = Bones.Core.Import.ScanReader.Read(file);
            Check("record in the model file: the scan reads back as the same points and triangles",
                withRecord.Positions.SequenceEqual(scan.Positions) && withRecord.Indices.SequenceEqual(scan.Indices));

            string stamp = GlbAnnotations.StampIn(file);
            Check("record in the model file: its mark covers the record: the same features with no record give another", stamp == GlbAnnotations.StampOf(features, record) && stamp != GlbAnnotations.StampOf(features));
            byte[] once = File.ReadAllBytes(file);
            GlbAnnotations.Write(file, features, null, 7.0, model: record);
            Check("record in the model file: written again, the file is the same and lists the extension once",
                File.ReadAllBytes(file).SequenceEqual(once) && GlbAnnotations.ExtensionsIn(file).Used.Count == 1);
            settings.Labels.Superior = "Upper end";
            Check("record in the model file: renaming a view changes the mark, so the file is written again", GlbAnnotations.StampOf(features, ModelRecord.Of(pack, humerus, settings)) != stamp);
            features[1].Shown = true;
            GlbAnnotations.Write(file, features, null, 7.0, model: record);
            Check("record in the model file: with nothing hidden, the extension is taken off the list again",
                GlbAnnotations.HiddenIn(file).Count == 0 && GlbAnnotations.ExtensionsIn(file).Used.Count == 0 && !GlbAnnotations.ModelIn(file).Contains("hidden_features"));
            features[1].Shown = false;

            // A copy a person saves: their own features marked, and their own rating, colour codes and notes apart.
            ScanMarks marks = new();
            ColourCode code = marks.Add("Exam 2", "#ff5a5f");
            marks.Assign(humerus.Id, code.Id, true);
            marks.Rate(humerus.Id, 4);
            PersonalEdits edits = new();
            edits.Set(EditSubject.Scan, humerus.Id, PersonalEdits.Note, "Compare with the femur's head.", "");
            edits.Set(EditSubject.Bone, humerus.Bone, PersonalEdits.Name, "Arm bone (left)", "Humerus (left)");
            PersonalRecord personal = PersonalRecord.Of(humerus.Id, humerus.Bone, marks, edits);
            List<Annotation> own = new() { new Annotation { Id = "a1", Kind = AnnotationKind.Point, Name = "My spot", Start = new double[] { 5, 5, 0 } } };
            List<Annotation> all = features.Concat(own).ToList();
            string copy = Path.Combine(folder, "copy.glb");
            GlbAnnotations.Write(file, all, null, 7.0, copy, ModelRecord.Of(pack, humerus, settings, personal: personal), own);
            string mine = GlbAnnotations.PersonalIn(copy);
            List<string> copyData = GlbAnnotations.DataIn(copy);
            Check("saved copy: the person's own rating, colour codes and notes are in it, apart, saying they are not the collection's",
                mine.Contains("\"rating\":4") && mine.Contains("\"name\":\"Exam 2\"") && mine.Contains("\"colour\":\"#ff5a5f\"") && mine.Contains("Compare with the femur's head.")
                && mine.Contains("\"bone_name\":\"Arm bone (left)\"") && mine.Contains("not part of the collection") && !mine.Contains("\"title\""));
            Check("saved copy: the record keeps the bone's standard name, and only the person's own feature is marked as theirs",
                GlbAnnotations.ModelIn(copy).Contains("\"bone\":\"Humerus (left)\"") && copyData.Count == 4 && copyData[3].Contains("\"own\":true") && copyData.Take(3).All(d => !d.Contains("\"own\"")));
            Check("saved copy: the person's views are said to be their own when they are",
                GlbAnnotations.StampOf(all, ModelRecord.Of(pack, humerus, settings, settings, ownViews: true)) != GlbAnnotations.StampOf(all, ModelRecord.Of(pack, humerus, settings))
                && ModelRecord.Of(pack, humerus, settings, settings, ownViews: true).ToJson()["views"]!["own"]!.GetValue<bool>());
            Check("saved copy: nothing personal is written when the person has marked nothing",
                ModelRecord.Of(pack, humerus, settings, personal: PersonalRecord.Of(humerus.Id, humerus.Bone, new ScanMarks(), new PersonalEdits())).Personal == null);

            // Units corrected after import: positions stay the model's, figures are true millimetres.
            settings.Scale = new ModelScale { Units = "cm", ImportedAs = "mm", ConfirmedBy = ModelScale.ByPerson, Note = "Checked." };
            GlbAnnotations.Write(file, features, null, 7.0, model: ModelRecord.Of(pack, humerus, settings));
            List<string> scaled = GlbAnnotations.DataIn(file);
            string scaledModel = GlbAnnotations.ModelIn(file);
            Check("record in the model file: with units corrected after import, figures are in true millimetres and positions the model's own, with the factor given",
                scaled[1].Contains("\"length\":50") && scaled[2].Contains("\"area\":600") && scaled[2].Contains("\"perimeter\":120") && scaled[0].Contains("\"position\":[1,1,0]")
                && scaledModel.Contains("\"factor\":10") && scaledModel.Contains("\"confirmed\":true") && scaledModel.Contains("\"confirmed_by\":\"a person\""));

            // No features, only the record.
            GlbAnnotations.Write(file, new List<Annotation>(), null, 7.0, model: record);
            string json = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(file), 20, BitConverter.ToInt32(File.ReadAllBytes(file), 12));
            Bones.Core.Import.ScanMesh recordOnly = Bones.Core.Import.ScanReader.Read(file);
            Check("record in the model file: with no features, the record is still written, with no empty lists and the scan as it was",
                GlbAnnotations.NamesIn(file).Count == 0 && GlbAnnotations.ModelIn(file).Contains("\"features\":0") && GlbAnnotations.StampIn(file).Length == 16
                && !json.Contains(":[]") && recordOnly.Positions.SequenceEqual(scan.Positions) && recordOnly.Indices.SequenceEqual(scan.Indices));
            GlbAnnotations.Write(file, new List<Annotation>(), null, 7.0);
            Check("record in the model file: with neither features nor a record, the file is as it was before any were added",
                GlbAnnotations.ModelIn(file) == "" && GlbAnnotations.StampIn(file) == "" && File.ReadAllBytes(file).Length <= bareBytes.Length + 16);

            // A person's own scan says so, and names no collection.
            ModelRecord ownScan = new() { ScanId = "my_scan", BoneId = "humerus_l", BoneName = "Humerus (left)", OwnScan = true };
            string ownJson = ownScan.ToJson().ToJsonString();
            Check("record in the model file: a person's own scan says it is theirs and not the collection's, and names no collection",
                ownJson.Contains("own_scan") && !ownJson.Contains("collection\":") && !ownJson.Contains("\"source\":{"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Bookmarks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-bookmarks-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, "bookmarks.json");
        try
        {
            BookmarkList list = BookmarkList.Load(file, out string problem);
            Check("bookmarks: with no file yet there are none, and that is not a problem", list.Bookmarks.Count == 0 && problem.Length == 0);
            Bookmark first = list.Add(list.NameFor("Femur (left)"), "femur_l_a", new[] { 0.0, 0.7071, 0.0, 0.7071 }, 412.5, new[] { 1.0, 2.0, 3.0 });
            Bookmark second = list.Add(list.NameFor("Femur (left)"), "femur_l_a", new[] { 0.0, 0.0, 0.0, 1.0 }, 80, new[] { 0.0, 0.0, 0.0 });
            Bookmark third = list.Add(list.NameFor("Atlas (C1)"), "c1_b", new[] { 0.0, 0.0, 0.0, 1.0 }, 60, new[] { 0.0, 0.0, 0.0 });
            Check("bookmarks: each takes the bone's name, numbered when the name is taken, and an id of its own",
                first.Name == "Femur (left)" && second.Name == "Femur (left) 2" && third.Name == "Atlas (C1)" && new[] { first.Id, second.Id, third.Id }.Distinct().Count() == 3);
            list.Save(file);
            BookmarkList back = BookmarkList.Load(file, out _);
            Check("bookmarks: they are kept in a file and come back exactly: scan, turn, distance and centre",
                back.Bookmarks.Count == 3 && back.Bookmarks[0].Scan == "femur_l_a" && back.Bookmarks[0].Distance == 412.5
                && back.Bookmarks[0].Orientation.SequenceEqual(new[] { 0.0, 0.7071, 0.0, 0.7071 }) && back.Bookmarks[0].Centre.SequenceEqual(new[] { 1.0, 2.0, 3.0 }));
            Check("bookmarks: one can be renamed, but not to nothing", back.Rename(second.Id, "  Head of the femur ") && back.Find(second.Id)!.Name == "Head of the femur" && !back.Rename(second.Id, "  "));
            Check("bookmarks: one can be moved up and down the list, and stops at the ends",
                back.Move(third.Id, up: true) && back.Bookmarks[1].Id == third.Id && back.Move(third.Id, up: true) && !back.Move(third.Id, up: true) && back.Bookmarks[0].Id == third.Id
                && !back.Move(second.Id, up: false));
            Check("bookmarks: one can be deleted; the next new one does not take a name still in use",
                back.Remove(first.Id) && back.Bookmarks.Count == 2 && !back.Remove(first.Id) && back.NameFor("Atlas (C1)") == "Atlas (C1) 2");
            File.WriteAllText(file, "{ this is not a bookmarks file");
            Check("bookmarks: a damaged file gives an empty list and says why", BookmarkList.Load(file, out string why).Bookmarks.Count == 0 && why.Length > 0);
            Check("bookmarks: the damaged file is copied aside first, so a new list does not destroy it",
                File.Exists(file + ".damaged") && File.ReadAllText(file + ".damaged").StartsWith("{ this is not") && why.Contains(".damaged"));

            // A file from before folders, notes, colours and keys reads as it always did.
            File.WriteAllText(file, "{ \"bookmarks\": [ { \"id\": \"b1\", \"name\": \"Old one\", \"scan\": \"femur_l_a\", \"orientation\": [0,0,0,1], \"distance\": 90, \"centre\": [0,0,0] },"
                + " { \"id\": \"b2\", \"name\": \"Bad\", \"scan\": \"\", \"orientation\": [0,0,0,1], \"distance\": 1, \"centre\": [0,0,0] } ] }");
            BookmarkList old = BookmarkList.Load(file, out string oldProblem);
            Check("bookmarks: a file from the first layout is read as it was, and unusable entries are left out",
                oldProblem.Length == 0 && old.Bookmarks.Count == 1 && old.Bookmarks[0].Name == "Old one" && old.Bookmarks[0].Folder == "" && old.Bookmarks[0].Key == 0 && old.Folders.Count == 0);

            // ---- The way the surface is drawn is kept with the view.
            Check("bookmarks: one made before the surface was kept has none", old.Bookmarks[0].Surface == "");
            double[] level = { 0.0, 0.0, 0.0, 1.0 }, middle = { 0.0, 0.0, 0.0 };
            BookmarkList drawn = new();
            Bookmark shell = drawn.Add("Shell", "hip_r", level, 100, middle, surface: BookmarkSurface.SeeThrough);
            Bookmark plainOne = drawn.Add("Plain", "hip_r", level, 100, middle, surface: BookmarkSurface.PlainBone);
            Bookmark odd = drawn.Add("Odd", "hip_r", level, 50, middle, surface: "hologram");
            BookmarkList drawnBack = BookmarkList.FromText(drawn.ToText());
            Check("bookmarks: how the surface is drawn is kept with the view and comes back from the file",
                drawnBack.Find(shell.Id)!.Surface == BookmarkSurface.SeeThrough && drawnBack.Find(plainOne.Id)!.Surface == BookmarkSurface.PlainBone);
            Check("bookmarks: a word for the surface that is not known is not kept, when made or when read",
                odd.Surface == "" && BookmarkList.FromText(drawn.ToText().Replace("\"see-through\"", "\"hologram\"")).Find(shell.Id)!.Surface == "");
            Check("bookmarks: a copy is drawn as the first was", drawn.Duplicate(shell.Id)!.Surface == BookmarkSurface.SeeThrough);
            Check("bookmarks: updating one to the view on show takes how that is drawn, or none when none is given",
                drawn.Replace(plainOne.Id, "hip_r", level, 120, middle, BookmarkSurface.AsScanned) && plainOne.Surface == BookmarkSurface.AsScanned
                && drawn.Replace(odd.Id, "hip_r", level, 50, middle) && odd.Surface == "" && drawn.Replace(odd.Id, "hip_r", level, 50, middle, "hologram") && odd.Surface == "");
            BookmarkList other = new();
            other.Add("Shell", "hip_r", level, 100, middle, surface: BookmarkSurface.SeeThrough);
            other.Add("Shell", "hip_r", level, 100, middle, surface: BookmarkSurface.PlainBone);
            BookmarkImport broughtIn = drawn.Import(other);
            Check("bookmarks: the same view drawn another way is another bookmark when bringing a file in", broughtIn.Added == 1 && broughtIn.AlreadyHere == 1
                && drawn.Bookmarks[^1].Surface == BookmarkSurface.PlainBone);
            Check("bookmarks: a list saved for someone else carries how each is drawn", drawn.Export(new[] { shell.Id }).Bookmarks[0].Surface == BookmarkSurface.SeeThrough);

            // A bookmark also keeps the section that was on, as the plane's word.
            string planeWord = SectionPlane.Of(SectionKind.Transverse, new double[] { 0, 0, 1 }, 12.5)!.ToWord();
            Bookmark cut = drawn.Add("Cut", "hip_r", level, 100, middle, surface: BookmarkSurface.AsScanned, section: planeWord);
            Check("bookmarks: one keeps the section that was on, and it is saved and read back",
                cut.Section == planeWord && BookmarkList.FromText(drawn.ToText()).Find(cut.Id)!.Section == planeWord && SectionPlane.FromWord(cut.Section)!.At == 12.5);
            Check("bookmarks: one made with no section, and every one from before sections were kept, has none", shell.Section == "" && old.Bookmarks[0].Section == "");
            Check("bookmarks: a section that cannot be read is dropped, not kept as it stands",
                drawn.Add("Odd cut", "hip_r", level, 100, middle, section: "sideways").Section == "" && BookmarkList.FromText(drawn.ToText().Replace(planeWord, "transverse;0;0;0;1;near;0")).Find(cut.Id)!.Section == "");
            Check("bookmarks: a copy keeps the section, and so does a list saved for someone else",
                drawn.Duplicate(cut.Id)!.Section == planeWord && drawn.Export(new[] { cut.Id }).Bookmarks[0].Section == planeWord);
            Check("bookmarks: updated to another view, it takes that view's section, or none",
                drawn.Replace(cut.Id, "hip_r", level, 90, middle, BookmarkSurface.AsScanned, planeWord.Replace("12.5", "20")) && SectionPlane.FromWord(cut.Section)!.At == 20
                && drawn.Replace(cut.Id, "hip_r", level, 90, middle, BookmarkSurface.AsScanned) && cut.Section == "");
            Bookmark whole = new() { Scan = "hip_r", Orientation = level, Distance = 100, Centre = middle }, sliced = new() { Scan = "hip_r", Orientation = level, Distance = 100, Centre = middle, Section = planeWord };
            Check("bookmarks: the same view with and without a section are two different bookmarks", !BookmarkList.SameView(whole, sliced) && BookmarkList.SameView(sliced, sliced.Copy()));

            // ---- The view panels open over the view are kept with it (VP-4).
            KeptPanel Panel(string scan, string name, double distance) => new()
            {
                Scan = scan, Name = name, Orientation = new[] { 0.0, Math.Sin(0.3), 0.0, Math.Cos(0.3) }, Distance = distance, Centre = new[] { 1.0, 2.0, 3.0 },
                Place = new[] { 0.6, 0.1, 0.3, 0.4 },
            };
            KeptPanel behind = Panel("", "From behind", 120);
            behind.Linked = true;
            behind.Relation = new[] { 0.0, 1.0, 0.0, 0.0 };
            behind.OwnDisplay = true;
            behind.Surface = BookmarkSurface.PlainBone;
            behind.Relief = "strong";
            behind.Map = "curvature";
            KeptPanel besideIt = Panel("humerus_l", "Humerus (left)", 300);
            besideIt.Marks = false;
            besideIt.InUse = true;
            Bookmark compared = drawn.Add("Compared", "hip_r", level, 100, middle, surface: BookmarkSurface.AsScanned, panels: new[] { behind, besideIt });
            Bookmark comparedBack = BookmarkList.FromText(drawn.ToText()).Find(compared.Id)!;
            Check("bookmarks: the view panels open are kept with the view, in their order, and come back from the file: scan, name, view, link and its relation, marks, own display, place, the one in use",
                comparedBack.Panels.Count == 2 && KeptPanels.Same(comparedBack.Panels, compared.Panels)
                && comparedBack.Panels[0] is { Scan: "", Name: "From behind", Linked: true, OwnDisplay: true, Surface: "plain", Relief: "strong", Map: "curvature", Marks: true, InUse: false }
                && comparedBack.Panels[0].Relation.SequenceEqual(new[] { 0.0, 1.0, 0.0, 0.0 }) && comparedBack.Panels[0].Place.SequenceEqual(new[] { 0.6, 0.1, 0.3, 0.4 })
                && comparedBack.Panels[1] is { Scan: "humerus_l", Marks: false, OwnDisplay: false, Surface: "", Relief: "", Map: "", InUse: true } && comparedBack.Panels[1].Distance == 300);
            Check("bookmarks: one made with no panels open keeps none, and so does every one from before panels were kept", shell.Panels.Count == 0 && old.Bookmarks[0].Panels.Count == 0);
            Check("bookmarks: the panels given are copied, not shared; a copy of the bookmark and a list saved for someone else keep them",
                !ReferenceEquals(compared.Panels[0], behind) && drawn.Duplicate(compared.Id)!.Panels.Count == 2 && drawn.Export(new[] { compared.Id }).Bookmarks[0].Panels.Count == 2);
            Check("bookmarks: the same view with other panels is another bookmark when bringing a file in, and the same panels are found already here",
                new BookmarkList { Bookmarks = { compared.Copy() } }.Import(drawn.Export(new[] { compared.Id })) is { Added: 0, AlreadyHere: 1 }
                && !KeptPanels.Same(compared.Panels, new[] { behind }) && !KeptPanels.Same(compared.Panels, new[] { besideIt, behind }));
            Check("bookmarks: updated to the view on show, it takes the panels open then, or none when none are",
                drawn.Replace(compared.Id, "hip_r", level, 100, middle, BookmarkSurface.AsScanned, "", new[] { besideIt }) && compared.Panels.Count == 1 && compared.Panels[0].Scan == "humerus_l"
                && drawn.Replace(compared.Id, "hip_r", level, 100, middle, BookmarkSurface.AsScanned) && compared.Panels.Count == 0);
            KeptPanel odder = Panel("", "  ", 50);
            odder.Orientation = new[] { 0.0, 0.0, 0.0, 2.0 };
            odder.Relation = new[] { double.NaN, 0, 0, 1 };
            odder.Surface = "hologram";
            odder.Place = new[] { 0.9, -0.5, 0.5, 0.02 };
            List<KeptPanel> tidied = KeptPanels.Kept(new KeptPanel?[] { odder, null, new KeptPanel { Centre = new[] { 0.0, 0.0 } }, new KeptPanel { Orientation = null! } });
            Check("kept panels: those that cannot be used are left out; a name, a turning, a place and words are put right; with no display of its own its words are empty",
                tidied.Count == 1 && tidied[0].Name == "View" && tidied[0].Orientation.SequenceEqual(new[] { 0.0, 0.0, 0.0, 1.0 }) && tidied[0].Relation.SequenceEqual(new[] { 0.0, 0.0, 0.0, 1.0 })
                && tidied[0].Surface == "" && tidied[0].Place.SequenceEqual(new[] { 0.5, 0.0, 0.5, KeptPanels.SmallestShare }) && odder.Name == "  ");
            odder.OwnDisplay = true;
            odder.Relief = "glowing";
            odder.Map = "";
            Check("kept panels: with a display of its own, a word not known goes back to the panel's default (as scanned, soft relief, no map)",
                KeptPanels.Kept(new[] { odder })[0] is { Surface: BookmarkSurface.AsScanned, Relief: "soft", Map: "none" });
            List<KeptPanel> crowd = Enumerable.Range(0, 15).Select(i => { KeptPanel p = Panel("", "View " + i, 10 + i); p.InUse = i % 2 == 0; return p; }).ToList();
            List<KeptPanel> crowdKept = KeptPanels.Kept(crowd);
            Check($"kept panels: at most {KeptPanels.Most} are kept, and one at most is the one in use (the last marked)",
                crowdKept.Count == KeptPanels.Most && crowdKept.Count(p => p.InUse) == 1 && crowdKept[10].InUse && crowdKept[^1].Name == "View 11");
            string line = KeptPanels.ToText(new[] { behind, besideIt });
            Check("kept panels: as one line of text for the window's layout, and back; none from an empty or damaged line",
                !line.Contains('\n') && KeptPanels.Same(KeptPanels.FromText(line), KeptPanels.Kept(new[] { behind, besideIt })) && KeptPanels.FromText("").Count == 0
                && KeptPanels.FromText("[{ not panels").Count == 0 && KeptPanels.FromText("{\"scan\": \"x\"}").Count == 0);
            BookmarkList renamed = new();
            Bookmark seesIt = renamed.Add("Sees it", "hip_r", level, 100, middle, panels: new[] { besideIt });
            Check("bookmarks: when one of the person's own scans is renamed, the panels kept of it go with it",
                renamed.RenameScan("humerus_l", "humerus_left") == 1 && seesIt.Panels[0].Scan == "humerus_left" && seesIt.Scan == "hip_r");

            // ---- Managing a longer list.
            BookmarkList many = new();
            double[] Turn(double angle) => new[] { 0.0, Math.Sin(angle / 2), 0.0, Math.Cos(angle / 2) };
            Bookmark a = many.Add("Rib 10", "rib_10", Turn(0.1), 100, new[] { 0.0, 0.0, 0.0 });
            Bookmark b = many.Add("rib 2", "rib_2", Turn(0.2), 100, new[] { 0.0, 0.0, 0.0 });
            Bookmark c = many.Add("Acetabulum", "hip_r", Turn(0.3), 200, new[] { 5.0, 0.0, 0.0 });
            Bookmark d = many.Add("Zygomatic arch", "zygo_l", Turn(0.4), 40, new[] { 0.0, 1.0, 0.0 });
            BookmarkFolder skull = many.AddFolder("Skull");
            BookmarkFolder exam = many.AddFolder("Exam 1");
            Check("bookmarks: folders are added with names of their own", skull.Id != exam.Id && many.AddFolder("Skull").Name == "Skull 2" && many.Folders.Count == 3);
            many.RemoveFolder(many.Folders[2].Id, withBookmarks: true);
            Check("bookmarks: several can be put into a folder at once, keeping their order",
                many.MoveTo(new[] { d.Id, b.Id }, skull.Id) && many.In(skull.Id).Select(x => x.Id).SequenceEqual(new[] { b.Id, d.Id })
                && many.In("").Select(x => x.Id).SequenceEqual(new[] { a.Id, c.Id }) && !many.MoveTo(new[] { b.Id }, "no_such_folder"));
            Check("bookmarks: the list shows folders first, then those in no folder",
                many.InOrder().Select(x => x.Id).SequenceEqual(new[] { b.Id, d.Id, a.Id, c.Id }));
            Check("bookmarks: one can be dropped in front of another, in another folder or in none",
                many.MoveTo(new[] { c.Id }, skull.Id, before: d.Id) && many.In(skull.Id).Select(x => x.Id).SequenceEqual(new[] { b.Id, c.Id, d.Id })
                && many.MoveTo(new[] { d.Id }, "", before: a.Id) && many.In("").Select(x => x.Id).SequenceEqual(new[] { d.Id, a.Id })
                && !many.MoveTo(new[] { d.Id }, "", before: a.Id));
            Check("bookmarks: up and down move one within its own folder only",
                many.Move(c.Id, up: true) && many.In(skull.Id).First().Id == c.Id && !many.Move(c.Id, up: true) && many.In("").First().Id == d.Id);
            Check("bookmarks: folders can be put in another order", many.Move(exam.Id, up: true) && many.Folders[0].Id == exam.Id && many.MoveFolder(exam.Id) && many.Folders[1].Id == exam.Id
                && many.MoveFolder(exam.Id, before: skull.Id) && many.Folders[0].Id == exam.Id && !many.MoveFolder(exam.Id, before: skull.Id));
            Check("bookmarks: next and previous follow the order shown and go round at the ends",
                many.Neighbour(c.Id, forward: true)!.Id == b.Id && many.Neighbour(a.Id, forward: true)!.Id == c.Id && many.Neighbour(c.Id, forward: false)!.Id == a.Id
                && many.Neighbour("", forward: true)!.Id == c.Id && new BookmarkList().Neighbour("", true) == null);

            Check("bookmarks: a number key belongs to one bookmark at a time",
                many.SetKey(a.Id, 3) && many.SetKey(b.Id, 3) && many.ByKey(3)!.Id == b.Id && a.Key == 0 && !many.SetKey(b.Id, 3) && !many.SetKey(b.Id, 10)
                && many.SetKey(b.Id, 0) && many.ByKey(3) == null);
            many.SetKey(a.Id, 1);
            Check("bookmarks: notes and colours are kept with the bookmark",
                many.SetNote(a.Id, "  floating rib, look at the tip ") && a.Note == "floating rib, look at the tip" && !many.SetNote(a.Id, "floating rib, look at the tip")
                && many.SetColour(new[] { a.Id, b.Id }, "#ff5a5f") == 2 && many.SetColour(new[] { a.Id }, "#ff5a5f") == 0 && b.Colour == "#ff5a5f");
            string? Bone(string scan) => scan switch { "rib_10" => "Rib 10", "rib_2" => "Rib 2", "hip_r" => "Hip bone (right)", "zygo_l" => "Zygomatic bone (left)", _ => null };
            Check("bookmarks: a search looks at names, notes, folders and bones, and needs every word",
                many.Matches(a, "", Bone) && many.Matches(a, "TIP rib", Bone) && !many.Matches(b, "tip rib", Bone) && many.Matches(c, "skull", Bone) && many.Matches(c, "hip", Bone)
                && !many.Matches(d, "skull", Bone) && many.Matches(d, "zygo left", Bone));

            Bookmark? twin = many.Duplicate(a.Id);
            Check("bookmarks: a copy sits straight after the first, under a name that says so, without the key",
                twin != null && twin.Name == "Rib 10 copy" && twin.Key == 0 && twin.Note == a.Note && twin.Id != a.Id
                && many.In("").Select(x => x.Id).SequenceEqual(new[] { d.Id, a.Id, twin.Id }) && many.Duplicate(a.Id)!.Name == "Rib 10 copy 2");
            many.Remove(many.Bookmarks.Where(x => x.Name.Contains("copy")).Select(x => x.Id).ToList());
            Check("bookmarks: several can be deleted at once", many.Bookmarks.Count == 4);
            Bookmark fresh = many.Add("After a deletion", "rib_2", Turn(0.9), 10, new[] { 0.0, 0.0, 0.0 });
            Check("bookmarks: an id is never used twice, even after a deletion", fresh.Id != twin!.Id && many.Bookmarks.Select(x => x.Id).Distinct().Count() == 5);
            many.Remove(fresh.Id);

            Check("bookmarks: one can be pointed at another view, keeping its name, note, colour and key",
                many.Replace(a.Id, "rib_2", Turn(1.0), 55, new[] { 9.0, 9.0, 9.0 }) && a.Scan == "rib_2" && a.Distance == 55 && a.Name == "Rib 10" && a.Key == 1 && a.Colour == "#ff5a5f"
                && !many.Replace(a.Id, "", Turn(1.0), 55, new[] { 0.0, 0.0, 0.0 }));
            many.Replace(a.Id, "rib_10", Turn(0.1), 100, new[] { 0.0, 0.0, 0.0 });

            many.MoveTo(new[] { a.Id, b.Id, c.Id, d.Id }, "");
            Check("bookmarks: sorting by name goes A to Z without regard to capitals, numbers in counting order",
                many.Sort("", BookmarkOrder.Name) && many.In("").Select(x => x.Name).SequenceEqual(new[] { "Acetabulum", "rib 2", "Rib 10", "Zygomatic arch" }) && !many.Sort("", BookmarkOrder.Name));
            a.Created = "2026-11-01T10:00:00Z"; b.Created = "2026-11-03T10:00:00Z"; c.Created = "2026-11-02T10:00:00Z"; d.Created = "";
            Check("bookmarks: newest first puts those with no date last", many.Sort("", BookmarkOrder.NewestFirst) && many.In("").Select(x => x.Id).SequenceEqual(new[] { b.Id, c.Id, a.Id, d.Id }));
            Check("bookmarks: sorting by bone uses what each scan is called",
                many.Sort("", BookmarkOrder.Bone, Bone) && many.In("").Select(x => x.Scan).SequenceEqual(new[] { "hip_r", "rib_2", "rib_10", "zygo_l" }));
            many.Touch(d.Id);
            Check("bookmarks: recently used puts the one last gone to first", d.Used.Length > 0 && many.Sort("", BookmarkOrder.RecentlyUsed) && many.In("").First().Id == d.Id);
            Check("bookmarks: sorting everything by name puts the folders A to Z too", many.MoveFolder(skull.Id, before: exam.Id) && many.SortAll(BookmarkOrder.Name) && many.Folders[0].Id == exam.Id);

            // Taking a change back: the list is put back from its text.
            string before = many.ToText();
            many.RemoveFolder(skull.Id, withBookmarks: false);
            many.Remove(new[] { a.Id, b.Id });
            many.Restore(before);
            Check("bookmarks: the whole list can be put back as it was, for undo",
                many.ToText() == before && many.Bookmarks.Count == 4 && many.FindFolder(skull.Id) != null);
            many.MoveTo(new[] { c.Id, d.Id }, skull.Id);
            Check("bookmarks: removing a folder can keep its bookmarks or take them with it",
                many.RemoveFolder(skull.Id, withBookmarks: false) && many.Bookmarks.Count == 4 && many.Bookmarks.All(x => x.Folder == "")
                && many.MoveTo(new[] { c.Id }, exam.Id) && many.RemoveFolder(exam.Id, withBookmarks: true) && many.Bookmarks.Count == 3 && many.Folders.Count == 0);

            // Sharing: a file of bookmarks for someone else, brought in on their computer.
            BookmarkFolder shared = many.AddFolder("Ribs");
            many.MoveTo(new[] { a.Id, b.Id }, shared.Id);
            string exported = Path.Combine(folder, "shared.json");
            many.Export(new[] { a.Id }).Save(exported);
            BookmarkList theirs = new();
            theirs.AddFolder("ribs");
            Bookmark mine = theirs.Add("Mine", "rib_2", Turn(0.5), 70, new[] { 0.0, 0.0, 0.0 });
            theirs.SetKey(mine.Id, 1);
            BookmarkImport brought = theirs.ImportFile(exported);
            Check("bookmarks: chosen ones can be saved to a file and brought in elsewhere, joining the folder of the same name",
                brought is { Ok: true, Added: 1, AlreadyHere: 0, Folders: 0 } && theirs.Bookmarks.Count == 2 && theirs.Folders.Count == 1
                && theirs.Bookmarks[1].Name == "Rib 10" && theirs.Bookmarks[1].Folder == theirs.Folders[0].Id && theirs.Bookmarks[1].Note == a.Note);
            Check("bookmarks: a key already in use here stays with its owner, and ids do not clash", theirs.Bookmarks[1].Key == 0 && mine.Key == 1 && theirs.Bookmarks[1].Id != mine.Id);
            Check("bookmarks: bringing the same file in twice adds nothing", theirs.ImportFile(exported) is { Ok: true, Added: 0, AlreadyHere: 1 } && theirs.Bookmarks.Count == 2);
            many.Export().Save(exported);
            BookmarkImport all = new BookmarkList().ImportFile(exported);
            Check("bookmarks: the whole list can be saved and brought in, folders and all", all is { Ok: true, Added: 3, Folders: 1 });
            File.WriteAllText(exported, "not bookmarks");
            Check("bookmarks: a file that is not bookmarks is refused with a reason, and nothing changes",
                !theirs.ImportFile(exported).Ok && theirs.Bookmarks.Count == 2 && !theirs.ImportFile(Path.Combine(folder, "none.json")).Ok);

            // Pictures: one small file for each bookmark, beside the list.
            string pictures = BookmarkPictures.FolderFor(file);
            Directory.CreateDirectory(pictures);
            File.WriteAllText(BookmarkPictures.FileFor(file, a.Id), "picture");
            File.WriteAllText(BookmarkPictures.FileFor(file, "b999"), "picture");
            Check("bookmarks: pictures are kept beside the list, and those of deleted bookmarks are cleared away at the next start",
                pictures == Path.Combine(folder, "bookmarks-pictures") && BookmarkPictures.Prune(file, many) == 1 && File.Exists(BookmarkPictures.FileFor(file, a.Id))
                && !File.Exists(BookmarkPictures.FileFor(file, "b999")) && BookmarkPictures.FileFor("", a.Id) == "");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void Units()
    {
        Check("units: figures are in millimetres unless inches are asked for", Measure.Unit == LengthUnit.Millimetres && Measure.Show(12.34) == "12.3 mm" && Measure.ShowArea(1250) == "1,250 mm\u00b2");
        Check("units: 25.4 mm is one inch, and a square inch is 645.16 mm\u00b2",
            Measure.Show(25.4, LengthUnit.Inches) == "1.000 in" && Measure.Show(254, LengthUnit.Inches) == "10.00 in" && Measure.ShowArea(645.16, LengthUnit.Inches) == "1.00 in\u00b2");
        Check("units: small figures keep their detail in inches (0.42 mm, 3.2 mm\u00b2, 100 mm\u00b2)",
            Measure.Show(0.42, LengthUnit.Inches) == "0.017 in" && Measure.ShowArea(3.2, LengthUnit.Inches) == "0.0050 in\u00b2" && Measure.ShowArea(100, LengthUnit.Inches) == "0.155 in\u00b2");
        Measure.Unit = LengthUnit.Inches;
        bool inInches = Measure.Show(123) == "4.843 in" && Measure.NameOf(Measure.Unit) == "in" && Measure.MillimetresPer(Measure.Unit) == 25.4;
        Measure.Unit = LengthUnit.Millimetres;
        Check("units: the app's unit can be changed, and changed back", inInches && Measure.Show(123) == "123 mm");
        // A ruler in inches: at 0.2 mm to the pixel, 70 pixels is 0.55 in, so the marks are numbered every inch.
        Check("units: a ruler in inches is numbered at 1, 2 or 5 inches, tenths or hundredths, like one in millimetres",
            Math.Abs(Measure.RulerStep(0.2 / Measure.MillimetresPerInch, 70) - 1.0) < 1e-9 && Math.Abs(Measure.RulerStep(0.02 / Measure.MillimetresPerInch, 70) - 0.1) < 1e-9);
    }

    private static void History()
    {
        EditHistory history = new();
        Check("undo: there is nothing to take back to begin with", !history.CanUndo && !history.CanRedo && history.Undo("now") == null && history.Redo("now") == null);

        // Three changes: A becomes B becomes C becomes D.
        history.Record("adding a point", "A");
        history.Record("renaming it", "B");
        history.Record("deleting it", "C");
        Check("undo: the last change is the first to be taken back, and says what it was", history.UndoWhat == "deleting it" && history.Undo("D") == "C");
        Check("undo: each step back returns the state before that change", history.Undo("C") == "B" && history.UndoWhat == "adding a point");
        Check("redo: a step taken back can be put back, in the order they were made", history.RedoWhat == "renaming it" && history.Redo("B") == "C" && history.Redo("C") == "D" && !history.CanRedo);
        history.Undo("D");
        history.Record("something else", "C");
        Check("redo: a new change after stepping back leaves nothing to put back", !history.CanRedo && history.Steps == 3);

        // Typing a name letter by letter is one step.
        EditHistory typing = new();
        typing.Record("renaming Point 1", "P", "name:a1");
        typing.Record("renaming Point 1", "Pa", "name:a1");
        typing.Record("renaming Point 1", "Pat", "name:a1");
        Check("undo: changes of one kind in a row count as one step", typing.Steps == 1 && typing.Undo("Pate") == "P");
        typing.Redo("P");
        typing.Record("renaming Point 1", "Pate", "name:a1");
        Check("undo: after stepping back and forward, the same kind of change is a new step", typing.Steps == 2);
        typing.EndRun();
        typing.Record("renaming Point 1", "Patel", "name:a1");
        typing.Record("renaming Point 2", "x", "name:a2");
        Check("undo: a run ends when asked, or when something else is changed", typing.Steps == 4);
        typing.TrimTo(1);
        Check("undo: later steps can be forgotten", typing.Steps == 1 && !typing.CanRedo && typing.Undo("z") == "P");

        EditHistory many = new();
        for (int i = 0; i < EditHistory.Limit + 20; i++) many.Record("step", i.ToString());
        Check("undo: only the latest steps are kept", many.Steps == EditHistory.Limit && many.Undo("end") == (EditHistory.Limit + 19).ToString());

        // The state is the model's settings as text: a copy that later changes do not reach.
        ModelSettings settings = new() { SideBasis = SideBasis.StatedBySource };
        settings.Annotations.Add(new Annotation { Id = "a1", Name = "Deltoid tuberosity", Kind = AnnotationKind.Brush, Painted = { 4, 3, 20, 2 }, PaintedOf = 100, Label = new double[] { 1, 2, 3 } });
        string before = ModelSettingsStore.ToText(settings);
        List<Annotation> list = settings.Annotations;
        settings.Annotations[0].Name = "Changed";
        settings.Annotations[0].Painted.Add(50);
        settings.Annotations.Add(new Annotation { Id = "a2" });
        settings.SideBasis = "";
        ModelSettingsStore.CopyInto(ModelSettingsStore.FromText(before), settings);
        Annotation back = settings.Annotations[0];
        Check("undo: the settings return exactly as they were, paint and name places included",
            settings.Annotations.Count == 1 && back.Name == "Deltoid tuberosity" && back.Painted.SequenceEqual(new[] { 4, 3, 20, 2 }) && back.PaintedOf == 100
            && Same(back.Label, new double[] { 1, 2, 3 }) && settings.SideBasis == SideBasis.StatedBySource && ReferenceEquals(list, settings.Annotations));
    }

    private static bool Same(double[] a, double[] b) => a.Length == b.Length && a.Zip(b).All(p => Math.Abs(p.First - p.Second) < 1e-9);

    private static void Directions(ContentPack pack)
    {
        // Looking at the front of a bone with its top upward. Screen: x right, y up, z toward the viewer.
        ModelOrientation front = AnatomicalFrame.FromView(BodyDirection.Anterior, BodyDirection.Superior, new double[] { 0, 0, 1 }, new double[] { 0, 1, 0 });
        Check("orientation: facing the front with the top up puts anterior toward the viewer and superior up",
            Same(front.Anterior, new double[] { 0, 0, 1 }) && Same(front.Superior, new double[] { 0, 1, 0 }));
        Check("orientation: the body's right is then on the viewer's left", Same(front.Right, new double[] { -1, 0, 0 }));

        // The same bone seen from its left side must give the same orientation.
        ModelOrientation fromLeft = AnatomicalFrame.FromView(BodyDirection.Left, BodyDirection.Superior, new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 });
        Check("orientation: setting it from the left side gives the same answer as from the front",
            Same(fromLeft.Anterior, front.Anterior) && Same(fromLeft.Superior, front.Superior) && Same(fromLeft.Right, front.Right));
        ModelOrientation fromAbove = AnatomicalFrame.FromView(BodyDirection.Superior, BodyDirection.Anterior, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 });
        Check("orientation: setting it from above, with anterior at the top, gives the same answer too",
            Same(fromAbove.Anterior, front.Anterior) && Same(fromAbove.Superior, front.Superior) && Same(fromAbove.Right, front.Right));
        ModelOrientation fromBehindUpsideDown = AnatomicalFrame.FromView(BodyDirection.Posterior, BodyDirection.Inferior, new double[] { 0, 0, -1 }, new double[] { 0, -1, 0 });
        Check("orientation: and from behind with the bone held upside down",
            Same(fromBehindUpsideDown.Anterior, front.Anterior) && Same(fromBehindUpsideDown.Superior, front.Superior) && Same(fromBehindUpsideDown.Right, front.Right));

        ModelOrientation tilted = AnatomicalFrame.FromView(BodyDirection.Anterior, BodyDirection.Superior, new double[] { 0, 0, 2 }, new double[] { 0.3, 5, 0.4 });
        Check("orientation: a slightly crooked 'up' is squared to the line of sight",
            Math.Abs(tilted.Superior[2]) < 1e-9 && Math.Abs(tilted.Anterior[2] - 1) < 1e-9
            && ModelSettingsStore.Problems(new ModelSettings { Orientation = tilted }).Count == 0);
        Check("orientation: the facing side and the top cannot be the same axis",
            Throws(() => AnatomicalFrame.FromView(BodyDirection.Anterior, BodyDirection.Posterior, new double[] { 0, 0, 1 }, new double[] { 0, 1, 0 })));

        (double[] from, double[] up) = AnatomicalFrame.ViewOf(front, BodyDirection.Posterior);
        Check("views: the posterior view stands behind the bone with superior at the top", Same(from, new double[] { 0, 0, -1 }) && Same(up, new double[] { 0, 1, 0 }));
        (from, up) = AnatomicalFrame.ViewOf(front, BodyDirection.Superior);
        Check("views: the superior view looks down with anterior at the top", Same(from, new double[] { 0, 1, 0 }) && Same(up, new double[] { 0, 0, 1 }));
        (from, up) = AnatomicalFrame.ViewOf(front, BodyDirection.Left);
        Check("views: the left view stands on the body's left", Same(from, new double[] { 1, 0, 0 }) && Same(up, new double[] { 0, 1, 0 }));
        Check("views: every one of the six views looks along a different direction, each with its top square to it",
            AnatomicalFrame.Directions.Select(d => AnatomicalFrame.ViewOf(front, d)).All(v => Math.Abs(v.From[0] * v.Up[0] + v.From[1] * v.Up[1] + v.From[2] * v.Up[2]) < 1e-9)
            && AnatomicalFrame.Directions.Select(d => string.Join(",", AnatomicalFrame.ViewOf(front, d).From)).Distinct().Count() == 6);

        DirectionLabels left = AnatomicalFrame.LabelsFor("limb", Side.Left);
        Check("terms: a left limb bone has proximal and distal ends, lateral on the body's left and medial on its right",
            left is { Superior: "Proximal", Inferior: "Distal", Left: "Lateral", Right: "Medial", Anterior: "Anterior" });
        DirectionLabels right = AnatomicalFrame.LabelsFor("general", Side.Right);
        Check("terms: on a right-side bone lateral is the body's right", right is { Right: "Lateral", Left: "Medial", Superior: "Superior" });
        Check("terms: a midline bone has a right and a left", AnatomicalFrame.LabelsFor("general", Side.Midline) is { Right: "Right", Left: "Left" });
        Check("terms: the hand is palmar and dorsal; a tooth is facial, lingual, occlusal, apical, mesial and distal",
            AnatomicalFrame.LabelsFor("hand", Side.Left) is { Anterior: "Palmar", Posterior: "Dorsal" }
            && AnatomicalFrame.LabelsFor("tooth", Side.Right) is { Anterior: "Facial", Posterior: "Lingual", Superior: "Occlusal", Inferior: "Apical", Left: "Mesial", Right: "Distal" });
        Check("terms: an unknown family falls back to the general one", AnatomicalFrame.LabelsFor("nonsense", Side.Midline).Anterior == "Anterior");

        string TermsOf(string boneId) => AnatomicalFrame.DefaultTermSet(pack, pack.BoneById(boneId)!);
        Check("terms: each bone starts with the family that fits where it sits",
            TermsOf("femur_l") == "limb" && TermsOf("humerus_l") == "limb" && TermsOf("hand_distal_phalanx_2_l") == "hand"
            && TermsOf("calcaneus_l") == "foot" && TermsOf("tooth_11") == "tooth" && TermsOf("vomer") == "general"
            && TermsOf("hip_bone_r") == "general" && TermsOf("c1_atlas") == "general");
        Check("pairs: a left bone's partner is the right one, and back again",
            pack.MirrorOf(pack.BoneById("femur_l")!)?.Id == "femur_r" && pack.MirrorOf(pack.BoneById("femur_r")!)?.Id == "femur_l"
            && pack.MirrorOf(pack.BoneById("hand_distal_phalanx_2_l")!)?.Id == "hand_distal_phalanx_2_r" && pack.MirrorOf(pack.BoneById("rib_7_r")!)?.Id == "rib_7_l");
        Check("pairs: a tooth's partner is the same tooth across the midline (11 and 21, 36 and 46)",
            pack.MirrorOf(pack.BoneById("tooth_11")!)?.Id == "tooth_21" && pack.MirrorOf(pack.BoneById("tooth_36")!)?.Id == "tooth_46"
            && pack.MirrorOf(pack.BoneById("tooth_46")!)?.Id == "tooth_36");
        Check("pairs: a midline bone has no partner", pack.MirrorOf(pack.BoneById("vomer")!) == null);
        Check("pairs: every sided bone and tooth has a partner on the other side, and it leads back",
            pack.Bones.Where(b => b.Side != Side.Midline).All(b => pack.MirrorOf(b) is { } partner && partner.Side != b.Side && partner.Side != Side.Midline && pack.MirrorOf(partner)?.Id == b.Id));

        DirectionLabels labels = new();
        foreach (BodyDirection d in AnatomicalFrame.Directions) labels.Set(d, d + "!");
        Check("terms: each direction's name can be set and read back", AnatomicalFrame.Directions.All(d => labels.Of(d) == d + "!"));
    }

    private static void Settings(ContentPack pack)
    {
        string temp = Path.Combine(Path.GetTempPath(), "bones-model-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string path = Path.Combine(temp, "specimens", "x", "model.json");
            ModelSettings empty = ModelSettingsStore.Load(path, out string noProblem);
            Check("settings: a model with no settings file starts empty and not yet oriented", noProblem == "" && !empty.IsOriented && empty.Annotations.Count == 0);

            ModelSettings settings = new()
            {
                Orientation = AnatomicalFrame.FromView(BodyDirection.Anterior, BodyDirection.Superior, new double[] { 0, 0, 1 }, new double[] { 0, 1, 0 }),
                TermSet = "limb",
                Labels = AnatomicalFrame.LabelsFor("limb", Side.Left),
                SideBasis = SideBasis.ReadFromScan,
            };
            settings.Annotations.Add(new Annotation { Id = "a1", Kind = AnnotationKind.Point, Name = "Deltoid \"tuberosity\"", Note = "Attachment of deltoid & more", Colour = "#ff5a5f", Start = new double[] { 1.5, -2, 3 }, Normal = new double[] { 0, 0, 1 } });
            settings.Annotations.Add(new Annotation
            {
                Id = "a2", Kind = AnnotationKind.Line, Name = "A ridge", Start = new double[] { 0, 0, 0 }, Stop = new double[] { 2, 0, 0 },
                Path = { new double[] { 0, 0, 0 }, new double[] { 1, 0.2, 0 }, new double[] { 2, 0, 0 } }, Study = false,
            });
            settings.Annotations.Add(new Annotation { Id = "a3", Kind = AnnotationKind.Area, Name = "A fossa", Start = new double[] { 5, 5, 5 }, Stop = new double[] { 6, 5, 5 }, Radius = 1.25, Shown = false });
            ModelSettingsStore.Save(path, settings);

            ModelSettings back = ModelSettingsStore.Load(path, out string problem);
            Check("settings: orientation, terms, labels and the basis for the side are saved and read back",
                problem == "" && back.IsOriented && Same(back.Orientation!.Right, settings.Orientation!.Right) && back.TermSet == "limb"
                && back.Labels is { Superior: "Proximal", Left: "Lateral" } && back.SideBasis == SideBasis.ReadFromScan);
            Check("settings: annotations of all three kinds are saved and read back, with colour, note, path, reach and flags",
                back.Annotations.Count == 3
                && back.Annotations[0] is { Kind: AnnotationKind.Point, Name: "Deltoid \"tuberosity\"", Colour: "#ff5a5f", Study: true, Shown: true } && Same(back.Annotations[0].Start, new double[] { 1.5, -2, 3 })
                && back.Annotations[1] is { Kind: AnnotationKind.Line, Study: false } && back.Annotations[1].Path.Count == 3 && Same(back.Annotations[1].Path[1], new double[] { 1, 0.2, 0 })
                && back.Annotations[2] is { Kind: AnnotationKind.Area, Radius: 1.25, Shown: false });
            string written = File.ReadAllText(path);
            Check("settings: the file is plain readable text", written.Contains("\"kind\": \"line\"") && written.Contains("Attachment of deltoid & more") && !File.Exists(path + ".writing"));

            Equal("settings: a new annotation gets an id that is not in use", "a4", ModelSettingsStore.NewAnnotationId(back.Annotations));

            File.WriteAllText(path, written.Replace("\"right\": [\n      -1,", "\"right\": [\n      1,"));
            ModelSettings mirrored = ModelSettingsStore.Load(path, out string mirrorProblem);
            Check("settings: an orientation that would mirror the bone is refused and dropped, and the annotations are kept",
                mirrorProblem.Length > 0 && !mirrored.IsOriented && mirrored.Annotations.Count == 3);

            File.WriteAllText(path, "{ this is not json");
            ModelSettings damaged = ModelSettingsStore.Load(path, out string damage);
            Check("settings: a damaged file is reported and treated as empty, not crashed on", damage.Length > 0 && !damaged.IsOriented && damaged.Annotations.Count == 0);

            Check("settings: an annotation with no usable position is reported",
                ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "a1", Kind = AnnotationKind.Line, Start = new double[] { 0, 0, 0 } } } }).Count == 1
                && ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "a1", Start = new[] { double.NaN, 0, 0 } } } }).Count == 1);
            Check("settings: two annotations with the same id are reported",
                ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "a1" }, new Annotation { Id = "a1" } } }).Count == 1);

            Specimen specimen = pack.Specimens[0];
            Equal("settings: a scan's settings live beside its mesh file in the pack",
                Path.Combine(pack.Directory, "specimens", specimen.Id, "model.json"), ModelSettingsStore.PathFor(pack.Directory, specimen));
            Check("side: a side stated by the source or confirmed can be relied on; one read from the scan cannot",
                SideBasis.IsReliable(SideBasis.StatedBySource) && SideBasis.IsReliable(SideBasis.Confirmed) && !SideBasis.IsReliable(SideBasis.ReadFromScan) && !SideBasis.IsReliable(""));
        }
        finally
        {
            Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>A flat sheet of unit squares, side x side, in the z = 0 plane, with split vertices along one seam.</summary>
    private static (float[] Positions, int[] Indices) Sheet(int side)
    {
        List<float> positions = new();
        List<int> indices = new();
        // Every square gets its own four vertices, so neighbours share positions but not vertex numbers,
        // as scans with colour images do along their seams.
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                int first = positions.Count / 3;
                foreach ((int dx, int dy) in new[] { (0, 0), (1, 0), (1, 1), (0, 1) })
                {
                    positions.Add(x + dx); positions.Add(y + dy); positions.Add(0);
                }
                indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }
        return (positions.ToArray(), indices.ToArray());
    }

    private static void Fits()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        Random random = new(11);
        double[] centre = { 120.5, -40.25, 310 };
        // Spots on a cap of a sphere of radius 22.5 (as on a femoral head), far from the origin.
        List<double[]> cap = new();
        for (int i = 0; i < 40; i++)
        {
            double polar = random.NextDouble() * 1.2, around = random.NextDouble() * Math.PI * 2;
            cap.Add(new[] { centre[0] + 22.5 * Math.Sin(polar) * Math.Cos(around), centre[1] + 22.5 * Math.Sin(polar) * Math.Sin(around), centre[2] + 22.5 * Math.Cos(polar) });
        }
        FitMeasure.Fitted? sphere = FitMeasure.Of(FitMeasure.Sphere, cap, out string problem);
        Check($"fit: a sphere fitted to spots on part of a ball finds its centre and its diameter (45; got {sphere?.Diameter:0.######}), fitting exactly",
            sphere != null && problem.Length == 0 && Near(sphere.Diameter, 45, 1e-6) && Near(sphere.Centre[0], centre[0], 1e-6) && Near(sphere.Centre[1], centre[1], 1e-6)
            && Near(sphere.Centre[2], centre[2], 1e-6) && sphere.Rms < 1e-6 && sphere.Spots == 40);
        List<double[]> rough = cap.Select(p => { double[] d = { p[0] - centre[0], p[1] - centre[1], p[2] - centre[2] }; double k = 1 + (random.NextDouble() - 0.5) * 0.02; return new[] { centre[0] + d[0] * k, centre[1] + d[1] * k, centre[2] + d[2] * k }; }).ToList();
        FitMeasure.Fitted? roughSphere = FitMeasure.Of(FitMeasure.Sphere, rough, out _);
        Check($"fit: on a rough surface the fit is close, and says how far the spots lie from it (rms {roughSphere?.Rms:0.###}, at most {roughSphere?.Greatest:0.###})",
            roughSphere != null && Near(roughSphere.Diameter, 45, 0.3) && roughSphere.Rms > 0.01 && roughSphere.Rms < 0.25 && roughSphere.Greatest >= roughSphere.Rms && roughSphere.Greatest < 0.3);
        Check("fit: four spots not in one plane settle a sphere exactly; four in one plane, or fewer, do not, and say why",
            FitMeasure.Of(FitMeasure.Sphere, cap.Take(4).ToList(), out _) is { } four && Near(four.Radius, 22.5, 1e-6)
            && FitMeasure.Of(FitMeasure.Sphere, new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 1, 1, 0 }, new double[] { 0.5, 0.2, 0 } }, out string flat) == null && flat == FitMeasure.InOnePlane
            && FitMeasure.Of(FitMeasure.Sphere, cap.Take(3).ToList(), out string few) == null && few == FitMeasure.TooFew);
        // A circle of radius 16 on a tilted plane.
        double[] n = { 1 / Math.Sqrt(3), 1 / Math.Sqrt(3), 1 / Math.Sqrt(3) }, u = { 1 / Math.Sqrt(2), -1 / Math.Sqrt(2), 0 };
        double[] v = { n[1] * u[2] - n[2] * u[1], n[2] * u[0] - n[0] * u[2], n[0] * u[1] - n[1] * u[0] };
        List<double[]> rim = Enumerable.Range(0, 7).Select(i => { double t = 0.3 + i * 0.6; return new[] { 5 + 16 * (u[0] * Math.Cos(t) + v[0] * Math.Sin(t)), 6 + 16 * (u[1] * Math.Cos(t) + v[1] * Math.Sin(t)), 7 + 16 * (u[2] * Math.Cos(t) + v[2] * Math.Sin(t)) }; }).ToList();
        FitMeasure.Fitted? circle = FitMeasure.Of(FitMeasure.Circle, rim, out _);
        Check($"fit: a circle fitted to spots round part of a tilted ring finds its centre, its diameter (32; got {circle?.Diameter:0.######}) and the way it faces",
            circle != null && Near(circle.Diameter, 32, 1e-6) && Near(circle.Centre[0], 5, 1e-6) && Near(circle.Centre[1], 6, 1e-6) && Near(circle.Centre[2], 7, 1e-6)
            && Near(Math.Abs(circle.Normal[0] * n[0] + circle.Normal[1] * n[1] + circle.Normal[2] * n[2]), 1, 1e-9) && circle.Rms < 1e-6);
        Check("fit: three spots on one line settle no circle and no plane",
            FitMeasure.Of(FitMeasure.Circle, new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 1, 1, 1 }, new double[] { 2, 2, 2 } }, out string line) == null && line == FitMeasure.OnOneLine
            && FitMeasure.Of(FitMeasure.Plane, new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 1, 1, 1 }, new double[] { 3, 3, 3 } }, out _) == null);
        List<double[]> facet = new() { new double[] { 0, 0, 10.1 }, new double[] { 10, 0, 9.9 }, new double[] { 10, 10, 10.1 }, new double[] { 0, 10, 9.9 } };
        FitMeasure.Fitted? plane = FitMeasure.Of(FitMeasure.Plane, facet, out _);
        Check($"fit: a plane fitted to spots on a slightly warped facet lies through their middle, faces up, and says how flat they are (rms {plane?.Rms:0.###})",
            plane != null && Near(Math.Abs(plane.Normal[2]), 1, 1e-9) && Near(plane.Centre[2], 10, 1e-9) && Near(plane.Rms, 0.1, 1e-9) && Near(plane.Greatest, 0.1, 1e-9));
        ModelSettings settings = new();
        settings.Annotations.Add(new Annotation { Id = "f1", Kind = AnnotationKind.Fit, Name = "Sphere 1", Fit = FitMeasure.Sphere, Start = cap[0], Path = cap.Take(6).ToList(), Study = false });
        string text = ModelSettingsStore.ToText(settings);
        ModelSettings back = ModelSettingsStore.FromText(text);
        Check("fit: kept as its spots and the shape's name, which no other kind writes; read back, the same fit, and sound",
            text.Contains("\"fit\": \"sphere\"") || text.Contains("\"fit\":\"sphere\""));
        Check("fit: read back it fits the same, and is sound; a shape with too few spots is not",
            back.Annotations[0] is { Kind: AnnotationKind.Fit, Fit: FitMeasure.Sphere } f && FitMeasure.Of(f.Fit!, f.Path, out _) is { } again && Near(again.Radius, 22.5, 1e-6)
            && ModelSettingsStore.Problems(back).Count == 0 && ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "f2", Kind = AnnotationKind.Fit, Name = "Few", Fit = FitMeasure.Sphere, Path = cap.Take(3).ToList() } } }).Count == 1);
    }

    private static void Cylinders()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        static double[] Unit3(double[] a) { double l = Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]); return new[] { a[0] / l, a[1] / l, a[2] / l }; }
        static double[] Cross3(double[] a, double[] b) => new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        Random random = new(23);
        // A shaft of radius 12.5 on a tilted axis, far from the origin, as a femur's shaft might lie in a scan.
        double[] foot = { -210.5, 64.25, 880 }, axis = Unit3(new[] { 0.3, -0.2, 1.0 });
        double[] u = Unit3(Cross3(axis, new double[] { 1, 0, 0 })), w = Cross3(axis, u);
        double[] On(double around, double along, double radius = 12.5) => new[]
        {
            foot[0] + axis[0] * along + (u[0] * Math.Cos(around) + w[0] * Math.Sin(around)) * radius,
            foot[1] + axis[1] * along + (u[1] * Math.Cos(around) + w[1] * Math.Sin(around)) * radius,
            foot[2] + axis[2] * along + (u[2] * Math.Cos(around) + w[2] * Math.Sin(around)) * radius,
        };
        bool Settles(FitMeasure.Fitted? fit, double radius, double within)
        {
            if (fit == null) return false;
            double parallel = Math.Abs(fit.Normal[0] * axis[0] + fit.Normal[1] * axis[1] + fit.Normal[2] * axis[2]);
            double[] d = { fit.Centre[0] - foot[0], fit.Centre[1] - foot[1], fit.Centre[2] - foot[2] };
            double along = d[0] * axis[0] + d[1] * axis[1] + d[2] * axis[2];
            double off = Math.Sqrt(Math.Max(0, d[0] * d[0] + d[1] * d[1] + d[2] * d[2] - along * along));
            return fit.Shape == FitMeasure.Cylinder && Near(fit.Radius, radius, within) && Near(parallel, 1, within * 1e-2) && off < within;
        }
        List<double[]> shaft = Enumerable.Range(0, 30).Select(_ => On(random.NextDouble() * Math.PI * 1.5, 10 + random.NextDouble() * 60)).ToList();
        FitMeasure.Fitted? cylinder = FitMeasure.Of(FitMeasure.Cylinder, shaft, out string problem);
        double[] alongShaft = shaft.Select(p => (p[0] - foot[0]) * axis[0] + (p[1] - foot[1]) * axis[1] + (p[2] - foot[2]) * axis[2]).ToArray();
        Check($"fit: a cylinder fitted to spots round three quarters of a tilted shaft far from the origin finds its axis and its diameter (25; got {cylinder?.Diameter:0.######}), fitting exactly",
            Settles(cylinder, 12.5, 1e-6) && problem.Length == 0 && cylinder!.Rms < 1e-6 && cylinder.Spots == 30 && Near(cylinder.Length, alongShaft.Max() - alongShaft.Min(), 1e-6));
        double middleAlong = (alongShaft.Max() + alongShaft.Min()) / 2;
        Check("fit: a cylinder's middle is on its axis, halfway between where its spots end along it; its axis has its largest part positive",
            cylinder != null && Near((cylinder.Centre[0] - foot[0]) * axis[0] + (cylinder.Centre[1] - foot[1]) * axis[1] + (cylinder.Centre[2] - foot[2]) * axis[2], middleAlong, 1e-6)
            && cylinder.Normal[2] > 0 && Near(cylinder.Normal[0] * cylinder.Normal[0] + cylinder.Normal[1] * cylinder.Normal[1] + cylinder.Normal[2] * cylinder.Normal[2], 1, 1e-12));
        List<double[]> oneSide = Enumerable.Range(0, 24).Select(i => On(0.4 + (i % 6) * 0.35, (i / 6) * 15.0)).ToList();
        Check("fit: spots on one side of the shaft only (a third of the way round, at four heights) still settle it",
            Settles(FitMeasure.Of(FitMeasure.Cylinder, oneSide, out _), 12.5, 1e-6));
        // Rings at two heights close together: the spots spread most across the shaft, not along it, so the first start is wrong.
        List<double[]> squat = Enumerable.Range(0, 16).Select(i => On(i * Math.PI / 4 + (i >= 8 ? 0.2 : 0), i >= 8 ? 3 : -3)).ToList();
        FitMeasure.Fitted? squatFit = FitMeasure.Of(FitMeasure.Cylinder, squat, out _);
        Check($"fit: rings round a short stretch of shaft, wider than it is long, settle it too (25; got {squatFit?.Diameter:0.######})", Settles(squatFit, 12.5, 1e-6) && Near(squatFit!.Length, 6, 1e-6));
        List<double[]> rough = shaft.Select((_, i) => On(random.NextDouble() * Math.PI * 2, random.NextDouble() * 60, 12.5 * (1 + (random.NextDouble() - 0.5) * 0.02))).ToList();
        FitMeasure.Fitted? roughFit = FitMeasure.Of(FitMeasure.Cylinder, rough, out _);
        Check($"fit: on a rough shaft the cylinder is close, and says how far the spots lie from it (rms {roughFit?.Rms:0.###}, at most {roughFit?.Greatest:0.###})",
            Settles(roughFit, 12.5, 0.15) && roughFit!.Rms > 0.01 && roughFit.Rms < 0.15 && roughFit.Greatest >= roughFit.Rms && roughFit.Greatest <= 0.2);
        // Six spots as they might be picked: three round the shaft low down and three higher up, not evenly.
        List<double[]> six = new() { On(0, 0), On(1.1, 2), On(2.3, -1), On(0.5, 20), On(2.9, 22), On(4.4, 19) };
        // Six spots laid out evenly round the shaft, alternately low and high, lie exactly on a second cylinder as well: the first start (along the shaft) is kept.
        List<double[]> even = Enumerable.Range(0, 6).Select(i => On(i * Math.PI / 3, i % 2 == 0 ? 0 : 20)).ToList();
        Check("fit: six spots laid out evenly, which lie exactly on two cylinders, give the one along their greatest spread",
            Settles(FitMeasure.Of(FitMeasure.Cylinder, even, out _), 12.5, 1e-6));
        Check("fit: six spots settle a cylinder; five do not, nor a ring at one height (one plane), nor spots on one line, and each says why",
            Settles(FitMeasure.Of(FitMeasure.Cylinder, six, out _), 12.5, 1e-6)
            && FitMeasure.Of(FitMeasure.Cylinder, six.Take(5).ToList(), out string few) == null && few == FitMeasure.TooFew
            && FitMeasure.Of(FitMeasure.Cylinder, Enumerable.Range(0, 8).Select(i => On(i * 0.7, 5)).ToList(), out string flat) == null && flat == FitMeasure.InOnePlane
            && FitMeasure.Of(FitMeasure.Cylinder, Enumerable.Range(0, 8).Select(i => On(0, i * 5.0)).ToList(), out string line) == null && line == FitMeasure.OnOneLine
            && FitMeasure.Fewest(FitMeasure.Cylinder) == 6 && FitMeasure.Title(FitMeasure.Cylinder) == "Cylinder" && FitMeasure.Shapes.Contains(FitMeasure.Cylinder));
        List<List<double[]>> runs = cylinder == null ? new() : GlbAnnotations.FitRings(cylinder, 100);
        bool ringsRight = cylinder != null && runs.Count == 6 && runs.Take(2).All(r => r.Count == 65 && Near(r[0][0], r[^1][0], 1e-9))
            && runs.Skip(2).All(r => r.Count == 2) && runs.SelectMany(r => r).All(p =>
            {
                double[] d = { p[0] - cylinder.Centre[0], p[1] - cylinder.Centre[1], p[2] - cylinder.Centre[2] };
                double along = d[0] * cylinder.Normal[0] + d[1] * cylinder.Normal[1] + d[2] * cylinder.Normal[2];
                return Near(Math.Sqrt(Math.Max(0, d[0] * d[0] + d[1] * d[1] + d[2] * d[2] - along * along)), 12.5, 1e-6) && Math.Abs(along) <= cylinder.Length / 2 + 1e-6;
            });
        Check("fit: a cylinder is drawn as its two end rings, where its spots end along it, and four lines along its side, all on the cylinder", ringsRight);
        ModelSettings settings = new();
        settings.Annotations.Add(new Annotation { Id = "c1", Kind = AnnotationKind.Fit, Name = "Cylinder 1", Fit = FitMeasure.Cylinder, Start = six[0], Path = six, Study = false });
        ModelSettings back = ModelSettingsStore.FromText(ModelSettingsStore.ToText(settings));
        Check("fit: a cylinder is kept as its spots and its shape's name; read back, it fits the same, and five spots are not sound",
            back.Annotations[0] is { Fit: FitMeasure.Cylinder } c && Settles(FitMeasure.Of(c, null, out _), 12.5, 1e-6) && ModelSettingsStore.Problems(back).Count == 0
            && ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "c2", Kind = AnnotationKind.Fit, Name = "Few", Fit = FitMeasure.Cylinder, Path = six.Take(5).ToList() } } }).Count == 1);
    }

    /// <summary>A tube of the given radius along z, open at its ends, with this many points round it and along it.</summary>
    private static SurfaceGraph Tube(double radius, double length, int round, int along)
    {
        List<float> positions = new();
        List<int> indices = new();
        for (int j = 0; j < along; j++)
            for (int i = 0; i < round; i++)
            {
                double t = Math.PI * 2 * i / round;
                positions.Add((float)(radius * Math.Cos(t))); positions.Add((float)(radius * Math.Sin(t))); positions.Add((float)(length * j / (along - 1)));
            }
        for (int j = 0; j + 1 < along; j++)
            for (int i = 0; i < round; i++)
            {
                int a = j * round + i, b = j * round + (i + 1) % round;
                indices.AddRange(new[] { a, b, b + round, a, b + round, a + round });
            }
        return new SurfaceGraph(positions.ToArray(), indices.ToArray());
    }

    private static void FitsToPaint()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        SurfaceGraph tube = Tube(8, 40, 48, 21);
        // Paint a band round the tube, from a fifth of the way along it to four fifths.
        List<int> band = Enumerable.Range(0, tube.PointCount).Where(p => tube.PositionOf(p)[2] >= 8 - 1e-3 && tube.PositionOf(p)[2] <= 32 + 1e-3).ToList();
        Annotation shaft = new() { Id = "p1", Kind = AnnotationKind.Fit, Name = "Cylinder 1", Fit = FitMeasure.Cylinder, Start = tube.PositionOf(band[0]), Painted = Measure.ToRuns(band), PaintedOf = tube.PointCount, Study = false };
        FitMeasure.Fitted? fitted = FitMeasure.Of(shaft, tube, out string problem);
        List<double[]> spots = FitMeasure.SpotsOf(shaft, tube, out int painted);
        Check($"fit to paint: a cylinder fitted to a band painted round a tube of radius 8 is that tube ({fitted?.Radius:0.#####}), as long as the band (24; got {fitted?.Length:0.#####}), fitted to every painted point",
            FitMeasure.FromPaint(shaft) && fitted != null && problem.Length == 0 && Near(fitted.Radius, 8, 1e-4) && Near(Math.Abs(fitted.Normal[2]), 1, 1e-6)
            && Near(fitted.Length, 24, 1e-4) && Near(fitted.Centre[2], 20, 1e-4) && painted == band.Count && spots.Count == band.Count && fitted.Spots == band.Count);
        Check("fit to paint: it needs the surface it was painted on: none without it, or on a scan whose points number otherwise",
            FitMeasure.Of(shaft, null, out _) == null && FitMeasure.SpotsOf(shaft, null, out _).Count == 0
            && FitMeasure.Of(new Annotation { Kind = AnnotationKind.Fit, Fit = FitMeasure.Cylinder, Painted = shaft.Painted, PaintedOf = tube.PointCount + 1 }, tube, out _) == null);
        Check("fit to paint: picked spots, when there are any, are what a shape is fitted to; paint on its own is not a fit unless the feature is one",
            !FitMeasure.FromPaint(new Annotation { Kind = AnnotationKind.Fit, Fit = FitMeasure.Sphere, Path = { new double[] { 0, 0, 0 } }, Painted = { 0, 4 } })
            && !FitMeasure.FromPaint(new Annotation { Kind = AnnotationKind.Brush, Painted = { 0, 4 } }));
        // More painted points than are used: they are taken evenly.
        SurfaceGraph fine = Tube(5, 30, 240, 101);
        Annotation all = new() { Id = "p2", Kind = AnnotationKind.Fit, Fit = FitMeasure.Cylinder, Painted = { 0, fine.PointCount }, PaintedOf = fine.PointCount };
        List<double[]> thinned = FitMeasure.SpotsOf(all, fine, out int allPainted);
        FitMeasure.Fitted? fineFit = FitMeasure.Of(all, fine, out _);
        Check($"fit to paint: of {fine.PointCount} painted points, at most {FitMeasure.MostSpots} are used, taken evenly (got {thinned.Count}), and the fit is the same",
            allPainted == fine.PointCount && thinned.Count <= FitMeasure.MostSpots && thinned.Count >= FitMeasure.MostSpots / 2
            && fineFit != null && Near(fineFit.Radius, 5, 1e-4) && Near(fineFit.Length, 30, 1e-3) && fineFit.Spots == thinned.Count);
        Annotation flat = new() { Id = "p3", Kind = AnnotationKind.Fit, Fit = FitMeasure.Sphere, Painted = Measure.ToRuns(Enumerable.Range(0, 48)), PaintedOf = tube.PointCount };
        Check("fit to paint: paint that lies in one plane (a ring round the tube) settles no sphere, and says why",
            FitMeasure.Of(flat, tube, out string why) == null && why == FitMeasure.InOnePlane);
        ModelSettings settings = new() { Annotations = { shaft } };
        string text = ModelSettingsStore.ToText(settings);
        ModelSettings back = ModelSettingsStore.FromText(text);
        Check("fit to paint: kept as the shape's name and its paint, as a brush keeps paint, with no spots; read back it is sound and fits the same",
            back.Annotations[0] is { Kind: AnnotationKind.Fit, Fit: FitMeasure.Cylinder, Path.Count: 0 } again && again.Painted.SequenceEqual(shaft.Painted) && again.PaintedOf == tube.PointCount
            && ModelSettingsStore.Problems(back).Count == 0 && FitMeasure.Of(again, tube, out _) is { } same && Near(same.Radius, fitted?.Radius ?? 0, 1e-12));
        Check("fit to paint: a fit with neither spots nor sound paint is not sound",
            ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "p4", Kind = AnnotationKind.Fit, Name = "Nothing", Fit = FitMeasure.Plane } } }).Count == 1
            && ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "p5", Kind = AnnotationKind.Fit, Name = "Odd", Fit = FitMeasure.Plane, Painted = { 0, 4, 9 } } } }).Count == 1);
    }

    private static void Heights()
    {
        static bool Near(double a, double b, double within = 1e-9) => Math.Abs(a - b) <= within;
        static bool Same(double[] a, double[] b, double within = 1e-9) => Near(a[0], b[0], within) && Near(a[1], b[1], within) && Near(a[2], b[2], within);
        List<double[]> floor = new() { new double[] { 0, 0, 0 }, new double[] { 10, 0, 0 }, new double[] { 0, 10, 0 } };
        HeightMeasure.Measured? above = HeightMeasure.Of(HeightMeasure.Plane, floor.Append(new double[] { 3, 4, 7.5 }).ToList(), out string problem);
        HeightMeasure.Measured? below = HeightMeasure.Of(HeightMeasure.Plane, floor.Append(new double[] { 3, 4, -2 }).ToList(), out _);
        Check("height: a point 7.5 above a plane through three points is 7.5 from it, its foot square below it; one 2 below is 2 from it (the side does not count)",
            above != null && problem.Length == 0 && Near(above.Height, 7.5) && Same(above.Foot, new double[] { 3, 4, 0 }) && Near(Math.Abs(above.Direction[2]), 1)
            && below != null && Near(below.Height, 2) && Same(below.Foot, new double[] { 3, 4, 0 }) && double.IsNaN(above.Fraction));
        // A tilted plane far from the origin, and a point 12.25 off it.
        double[] n = { 2 / 3.0, -1 / 3.0, 2 / 3.0 }, middle = { 410, -95.5, 1203 };
        List<double[]> tilted = HeightMeasure.PointsOn(middle, n, 20);
        double[] off = { middle[0] + 7 + n[0] * 12.25, middle[1] + n[1] * 12.25, middle[2] - 3.5 + n[2] * 12.25 };
        // Moved within the plane by (7, 0, -3.5) first: that move must lie in the plane, so take its part along n away.
        double along = 7 * n[0] - 3.5 * n[2];
        off = new[] { off[0] - n[0] * along, off[1] - n[1] * along, off[2] - n[2] * along };
        HeightMeasure.Measured? tiltedHeight = HeightMeasure.Of(HeightMeasure.Taken, tilted.Append(off).ToList(), out _);
        Check($"height: three points made on a plane taken from another feature lie on it, and a point 12.25 off a tilted plane far from the origin is that far (got {tiltedHeight?.Height:0.#########})",
            tilted.Count == 3 && tilted.All(p => Near((p[0] - middle[0]) * n[0] + (p[1] - middle[1]) * n[1] + (p[2] - middle[2]) * n[2], 0, 1e-9))
            && Near(Math.Sqrt(Math.Pow(tilted[1][0] - middle[0], 2) + Math.Pow(tilted[1][1] - middle[1], 2) + Math.Pow(tilted[1][2] - middle[2], 2)), 20, 1e-9)
            && tiltedHeight != null && Near(tiltedHeight.Height, 12.25, 1e-9) && Near(Math.Abs(tiltedHeight.Direction[0] * n[0] + tiltedHeight.Direction[1] * n[1] + tiltedHeight.Direction[2] * n[2]), 1, 1e-12));
        Check("height: three points on one line, or two on the same spot, make no plane, and say why",
            HeightMeasure.Of(HeightMeasure.Plane, new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 1, 1, 1 }, new double[] { 2, 2, 2 }, new double[] { 0, 5, 0 } }, out string line) == null && line == SectionPlane.OnOneLine
            && HeightMeasure.Of(HeightMeasure.Plane, new List<double[]> { new double[] { 0, 0, 0 }, new double[] { 0, 0, 0 }, new double[] { 2, 0, 0 }, new double[] { 0, 5, 0 } }, out string same) == null && same == SectionPlane.SameSpot
            && HeightMeasure.Of(HeightMeasure.Plane, floor, out _) == null);
        List<double[]> chord = new() { new double[] { 0, 0, 0 }, new double[] { 100, 0, 0 } };
        HeightMeasure.Measured? subtense = HeightMeasure.Of(HeightMeasure.Line, chord.Append(new double[] { 30, 12, 5 }).ToList(), out _);
        Check("subtense: a point's distance from a chord 100 long is square to it (13), with the chord and where the foot falls along it (0.3)",
            subtense != null && Near(subtense.Height, 13) && Near(subtense.Chord, 100) && Near(subtense.Fraction, 0.3) && Same(subtense.Foot, new double[] { 30, 0, 0 })
            && Same(subtense.Direction, new double[] { 1, 0, 0 }) && HeightMeasure.ChordCarriedOn(subtense, chord) == null);
        HeightMeasure.Measured? beyond = HeightMeasure.Of(HeightMeasure.Line, chord.Append(new double[] { 120, 5, 0 }).ToList(), out _);
        Check("subtense: past the chord's end the foot is on the line carried on (1.2 along), and the chord is drawn on to it; a chord with no length makes none",
            beyond != null && Near(beyond.Fraction, 1.2) && Near(beyond.Height, 5) && HeightMeasure.ChordCarriedOn(beyond, chord) is [var from, var to] && Same(from, chord[1]) && Same(to, new double[] { 120, 0, 0 })
            && HeightMeasure.Of(HeightMeasure.Line, new List<double[]> { new double[] { 1, 1, 1 }, new double[] { 1, 1, 1 }, new double[] { 0, 0, 0 } }, out string none) == null && none == SectionPlane.SameSpot);
        List<double[]> square = above == null ? new() : HeightMeasure.Square(above, floor.Append(new double[] { 3, 4, 7.5 }).ToList(), 50);
        List<double[]> takenSquare = tiltedHeight == null ? new() : HeightMeasure.Square(tiltedHeight, tilted.Append(off).ToList(), 50);
        Check("height: its plane is drawn as a closed square in the plane, round the three points and the foot; a taken plane's square is centred on the foot",
            square.Count == 5 && Same(square[0], square[4]) && square.All(p => Near(p[2], 0)) && square.Min(p => p[0]) < 0 && square.Max(p => p[0]) > 10 && square.Max(p => p[1]) > 10
            && takenSquare.Count == 5 && tiltedHeight != null && Same(new[] { (takenSquare[0][0] + takenSquare[2][0]) / 2, (takenSquare[0][1] + takenSquare[2][1]) / 2, (takenSquare[0][2] + takenSquare[2][2]) / 2 }, tiltedHeight.Foot, 1e-9));
        ModelSettings settings = new() { Annotations = { new Annotation { Id = "h1", Kind = AnnotationKind.Height, Name = "Height 1", Height = HeightMeasure.Line, Start = new double[] { 30, 12, 5 }, Path = chord.Append(new double[] { 30, 12, 5 }).ToList(), Study = false } } };
        string text = ModelSettingsStore.ToText(settings);
        ModelSettings back = ModelSettingsStore.FromText(text);
        Check("height: kept as its points and how it was measured, which no other kind writes; read back it measures the same and is sound",
            (text.Contains("\"height\": \"line\"") || text.Contains("\"height\":\"line\"")) && back.Annotations[0] is { Kind: AnnotationKind.Height, Height: HeightMeasure.Line } h
            && HeightMeasure.Of(h) is { } again && Near(again.Height, 13) && ModelSettingsStore.Problems(back).Count == 0
            && !ModelSettingsStore.ToText(new ModelSettings { Annotations = { new Annotation { Id = "p", Kind = AnnotationKind.Point } } }).Contains("\"height\""));
        Check("height: one with the wrong number of points for its way, or a way it does not know, is not sound",
            ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "h2", Kind = AnnotationKind.Height, Name = "Short", Height = HeightMeasure.Plane, Path = chord.Append(new double[] { 1, 1, 1 }).ToList() } } }).Count == 1
            && ModelSettingsStore.Problems(new ModelSettings { Annotations = { new Annotation { Id = "h3", Kind = AnnotationKind.Height, Name = "Odd", Height = "sideways", Path = chord.Append(new double[] { 1, 1, 1 }).ToList() } } }).Count == 1
            && HeightMeasure.Points(HeightMeasure.Line) == 3 && HeightMeasure.Points(HeightMeasure.Plane) == 4 && HeightMeasure.Points(HeightMeasure.Taken) == 4);
    }

    /// <summary>A surface laid out on a grid of (u, v), with its points and outward directions given by a function; triangles counter-clockwise seen from outside.</summary>
    private static SurfaceGraph Laid(int across, int along, Func<double, double, (double[] At, double[] Out)> place, bool wrapAcross = false)
    {
        List<float> positions = new(), normals = new();
        List<int> indices = new();
        int columns = wrapAcross ? across : across + 1;
        for (int j = 0; j <= along; j++)
            for (int i = 0; i < columns; i++)
            {
                (double[] at, double[] outward) = place((double)i / across, (double)j / along);
                positions.AddRange(at.Select(x => (float)x));
                normals.AddRange(outward.Select(x => (float)x));
            }
        for (int j = 0; j < along; j++)
            for (int i = 0; i < across; i++)
            {
                int a = j * columns + i, b = j * columns + (i + 1) % columns, c = (j + 1) * columns + (i + 1) % columns, d = (j + 1) * columns + i;
                indices.AddRange(new[] { a, b, c, a, c, d });
            }
        return new SurfaceGraph(positions.ToArray(), indices.ToArray(), normals.ToArray());
    }

    private static void Curvature()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        // A ball of radius 30, as the test ball of the app, its points from pole to pole (the poles themselves left out).
        static (double[], double[]) OnBall(double u, double v, double radius, double side)
        {
            double around = u * Math.PI * 2, up = (0.04 + v * 0.92) * Math.PI;
            double[] outward = { Math.Sin(up) * Math.Cos(around), Math.Sin(up) * Math.Sin(around), Math.Cos(up) };
            return (outward.Select(x => x * radius).ToArray(), outward.Select(x => x * side).ToArray());
        }
        SurfaceGraph ball = Laid(120, 60, (u, v) => OnBall(u, v, 30, 1), wrapAcross: true);
        double radius = SurfaceCurvature.RadiusFor(ball, SurfaceCurvature.Detail.Medium);
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        float[] onBall = SurfaceCurvature.MeanCurvature(ball, radius);
        clock.Stop();
        // Away from the two open ends, where a patch is cut off.
        List<double> middle = Enumerable.Range(0, ball.PointCount).Where(i => Math.Abs(ball.PositionOf(i)[2]) < 24).Select(i => (double)onBall[i]).ToList();
        Check($"curvature: on a ball of radius 30 it is convex, one over the radius everywhere (1/30 = 0.0333; from {middle.Min():0.0000} to {middle.Max():0.0000}, over {radius:0.0} round each point, {ball.PointCount} points in {clock.ElapsedMilliseconds} ms)",
            middle.Count > 1000 && middle.All(c => Near(c, 1.0 / 30, 1.0 / 30 * 0.03)));
        SurfaceGraph bowl = Laid(120, 60, (u, v) => OnBall(u, v, 30, -1), wrapAcross: true);
        float[] inBowl = SurfaceCurvature.MeanCurvature(bowl, radius);
        Check("curvature: seen from inside (its outward way turned in) the same ball is concave: the same size, the other sign",
            Enumerable.Range(0, bowl.PointCount).Where(i => Math.Abs(bowl.PositionOf(i)[2]) < 24).All(i => Near(inBowl[i], -1.0 / 30, 1.0 / 30 * 0.03)));
        SurfaceGraph shaft = Laid(90, 120, (u, v) =>
        {
            double around = u * Math.PI * 2;
            return (new[] { 12 * Math.Cos(around), 12 * Math.Sin(around), v * 80 }, new[] { Math.Cos(around), Math.Sin(around), 0.0 });
        }, wrapAcross: true);
        float[] onShaft = SurfaceCurvature.MeanCurvature(shaft, SurfaceCurvature.RadiusFor(shaft, SurfaceCurvature.Detail.Medium));
        List<double> shaftMiddle = Enumerable.Range(0, shaft.PointCount).Where(i => Near(shaft.PositionOf(i)[2], 40, 20)).Select(i => (double)onShaft[i]).ToList();
        Check($"curvature: round a shaft of radius 12 it is half of one over the radius, the mean of its two ways (1/24 = 0.0417; from {shaftMiddle.Min():0.0000} to {shaftMiddle.Max():0.0000})",
            shaftMiddle.All(c => Near(c, 1.0 / 24, 1.0 / 24 * 0.03)));
        SurfaceGraph flat = Laid(40, 40, (u, v) => (new[] { u * 40, v * 40, 3.0 }, new[] { 0.0, 0, 1 }));
        float[] onFlat = SurfaceCurvature.MeanCurvature(flat, SurfaceCurvature.RadiusFor(flat, SurfaceCurvature.Detail.Medium));
        SurfaceGraph saddle = Laid(60, 60, (u, v) =>
        {
            double x = (u - 0.5) * 30, y = (v - 0.5) * 30, sx = x / 40, sy = -y / 40;
            double l = Math.Sqrt(1 + sx * sx + sy * sy);
            return (new[] { x, y, (x * x - y * y) / 80 }, new[] { -sx / l, -sy / l, 1 / l });
        });
        float[] onSaddle = SurfaceCurvature.MeanCurvature(saddle, SurfaceCurvature.RadiusFor(saddle, SurfaceCurvature.Detail.Medium));
        int saddleMiddle = saddle.NearestPoint(0, 0, 0);
        Check($"curvature: a flat surface is 0, and so is the middle of a saddle, curved as much up one way as down the other ({onFlat.Where(float.IsFinite).Max(Math.Abs):0.000000}, {onSaddle[saddleMiddle]:0.000000})",
            onFlat.Count(float.IsFinite) > onFlat.Length * 0.9 && onFlat.Where(float.IsFinite).All(c => Near(c, 0, 1e-6)) && Near(onSaddle[saddleMiddle], 0, 0.0005));
        // A bump on a flat sheet: looked at finely its top is sharply convex and its foot concave; broadly, both are softened.
        SurfaceGraph bumped = Laid(200, 200, (u, v) =>
        {
            double x = (u - 0.5) * 100, y = (v - 0.5) * 100, h = 3 * Math.Exp(-(x * x + y * y) / 18);
            double gx = -2 * x / 18 * h, gy = -2 * y / 18 * h, l = Math.Sqrt(1 + gx * gx + gy * gy);
            return (new[] { x, y, h }, new[] { -gx / l, -gy / l, 1 / l });
        });
        double fine = SurfaceCurvature.RadiusFor(bumped, SurfaceCurvature.Detail.Fine), broad = SurfaceCurvature.RadiusFor(bumped, SurfaceCurvature.Detail.Broad);
        float[] bumpFine = SurfaceCurvature.MeanCurvature(bumped, fine), bumpBroad = SurfaceCurvature.MeanCurvature(bumped, broad);
        int top = bumped.NearestPoint(0, 0, 3), foot = bumped.NearestPoint(6, 0, 0.4);
        // The top of the bump, 3 high with a bell of width 3: as curved as a ball of radius 3.
        // Measured over a patch, the very top is softened a little: a ball of radius a little over 3.
        Check($"curvature: on a bump, fine detail finds its top convex (as a ball of radius {1 / bumpFine[top]:0.00}; 3 at its very top) and its foot concave; broad detail softens the top ({bumpBroad[top]:0.000} to {bumpFine[top]:0.000}, over {broad:0.0} round each point, {fine:0.0} finely)",
            1 / bumpFine[top] >= 3 && 1 / bumpFine[top] < 3.6 && bumpFine[foot] < 0 && bumpBroad[top] > 0 && bumpBroad[top] < bumpFine[top] * 0.9 && broad > fine * 2);
        Check("curvature: the level of detail is a share of the scan's size (one, two and a half and six in a hundred of its box's diagonal), never under four times the usual distance between neighbouring points",
            Near(SurfaceCurvature.ShareOf(SurfaceCurvature.Detail.Fine), 0.01, 1e-12) && Near(SurfaceCurvature.ShareOf(SurfaceCurvature.Detail.Medium), 0.025, 1e-12) && Near(SurfaceCurvature.ShareOf(SurfaceCurvature.Detail.Broad), 0.06, 1e-12)
            && Near(fine, 4 * SurfaceCurvature.UsualEdge(bumped), 1e-9) && Near(SurfaceCurvature.UsualEdge(flat), 1, 1e-6)
            && Near(SurfaceCurvature.RadiusFor(bumped, SurfaceCurvature.Detail.Broad), 0.06 * Math.Sqrt(100 * 100 + 100 * 100 + Math.Pow(bumped.PositionOf(top)[2] - Enumerable.Range(0, bumped.PointCount).Min(i => bumped.PositionOf(i)[2]), 2)), 1e-6));
        (float[] sheetPoints, int[] sheetTriangles) = Sheet(4);
        SurfaceGraph sheet = new(sheetPoints, sheetTriangles);
        float[] numbered = Enumerable.Range(0, sheet.PointCount).Select(i => (float)i).ToArray();
        float[] perVertex = SurfaceCurvature.ForVertices(sheet, numbered, 4, 8);
        Check("curvature: given for each vertex of a part of the model as it came, vertices at one place share their point's value",
            sheet.VertexCount == 64 && perVertex.Length == 8 && Enumerable.Range(0, 8).All(k => perVertex[k] == sheet.PointOfVertex(4 + k))
            && sheet.PointOfVertex(1) == sheet.PointOfVertex(4) && SurfaceCurvature.ForVertices(sheet, numbered, 62, 4) is [_, _, var past, _] && float.IsNaN(past));
        float[] spread = Enumerable.Range(1, 100).Select(i => (float)(i % 2 == 0 ? i : -i)).Append(float.NaN).ToArray();
        Check($"curvature: the colour scale spans what 95 in a hundred points do not pass, either way, leaving out points with no value ({SurfaceCurvature.RangeOf(spread)}); nothing gives 0",
            SurfaceCurvature.RangeOf(spread) == 96 && SurfaceCurvature.RangeOf(new[] { float.NaN }) == 0 && SurfaceCurvature.RangeOf(Array.Empty<float>()) == 0);
        Check("curvature: a patch with too few points gives no value",
            SurfaceCurvature.MeanCurvature(new SurfaceGraph(new float[] { 0, 0, 0, 1, 0, 0, 0, 1, 0 }, new[] { 0, 1, 2 }), 5) is [var one, _, _] && float.IsNaN(one));
    }

    /// <summary>A closed box, each face a grid of squares of about the given step, its points' outward directions those of their faces (averaged where faces meet).</summary>
    private static SurfaceGraph ClosedBox(double sx, double sy, double sz, double step)
    {
        List<float> positions = new(), normals = new();
        List<int> indices = new();
        void Face(double[] origin, double[] u, double[] v, double[] outward)
        {
            double lu = Math.Sqrt(u.Sum(x => x * x)), lv = Math.Sqrt(v.Sum(x => x * x));
            int nu = Math.Max(1, (int)Math.Round(lu / step)), nv = Math.Max(1, (int)Math.Round(lv / step));
            int first = positions.Count / 3;
            for (int j = 0; j <= nv; j++)
                for (int i = 0; i <= nu; i++)
                {
                    for (int axis = 0; axis < 3; axis++) positions.Add((float)(origin[axis] + u[axis] * i / nu + v[axis] * j / nv));
                    normals.AddRange(outward.Select(x => (float)x));
                }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = first + j * (nu + 1) + i, b = a + 1, c = a + nu + 2, d = a + nu + 1;
                    indices.AddRange(new[] { a, b, c, a, c, d });
                }
        }
        Face(new[] { 0.0, 0, 0 }, new[] { sx, 0, 0 }, new[] { 0, sy, 0.0 }, new[] { 0, 0, -1.0 });
        Face(new[] { 0, 0, sz }, new[] { sx, 0, 0 }, new[] { 0, sy, 0.0 }, new[] { 0, 0, 1.0 });
        Face(new[] { 0.0, 0, 0 }, new[] { 0, sy, 0.0 }, new[] { 0, 0, sz }, new[] { -1.0, 0, 0 });
        Face(new[] { sx, 0, 0 }, new[] { 0, sy, 0.0 }, new[] { 0, 0, sz }, new[] { 1.0, 0, 0 });
        Face(new[] { 0.0, 0, 0 }, new[] { sx, 0, 0 }, new[] { 0, 0, sz }, new[] { 0, -1.0, 0 });
        Face(new[] { 0, sy, 0.0 }, new[] { sx, 0, 0 }, new[] { 0, 0, sz }, new[] { 0, 1.0, 0 });
        return new SurfaceGraph(positions.ToArray(), indices.ToArray(), normals.ToArray());
    }

    private static void Thickness()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        // A plate 40 by 30, 2 thick, as a bone's thin blade.
        SurfaceGraph plate = ClosedBox(40, 30, 2, 1);
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        float[] across = SurfaceThickness.Of(plate);
        clock.Stop();
        List<int> faces = Enumerable.Range(0, plate.PointCount).Where(i => plate.PositionOf(i) is var at && at[0] > 2 && at[0] < 38 && at[1] > 2 && at[1] < 28).ToList();
        Check($"thickness: on a plate 2 thick, every point of its two broad faces (away from the edges) is 2 thick ({faces.Count} points, from {faces.Min(i => across[i]):0.0000} to {faces.Max(i => across[i]):0.0000}, {plate.PointCount} points in {clock.ElapsedMilliseconds} ms)",
            faces.Count > 1500 && faces.All(i => Near(across[i], 2, 1e-4)));
        SurfaceGraph block = ClosedBox(40, 30, 12, 1);
        float[] throughBlock = SurfaceThickness.Of(block);
        List<int> ends = Enumerable.Range(0, block.PointCount).Where(i => block.PositionOf(i) is var at && (at[0] < 1e-6 || at[0] > 40 - 1e-6) && at[1] > 3 && at[1] < 27 && at[2] > 3 && at[2] < 9).ToList();
        Check($"thickness: on a block's ends, straight in goes its whole length (40; {ends.Count} points)", ends.Count > 100 && ends.All(i => Near(throughBlock[i], 40, 1e-3)));
        SurfaceGraph ball = Laid(120, 60, (u, v) =>
        {
            double around = u * Math.PI * 2, up = (0.04 + v * 0.92) * Math.PI;
            double[] outward = { Math.Sin(up) * Math.Cos(around), Math.Sin(up) * Math.Sin(around), Math.Cos(up) };
            return (outward.Select(x => x * 30).ToArray(), outward);
        }, wrapAcross: true);
        float[] throughBall = SurfaceThickness.Of(ball);
        List<int> band = Enumerable.Range(0, ball.PointCount).Where(i => Math.Abs(ball.PositionOf(i)[2]) < 20).ToList();
        Check($"thickness: through a ball of radius 30 it is the ball's breadth, 60 ({band.Min(i => throughBall[i]):0.000} to {band.Max(i => throughBall[i]):0.000}): a surface scan has no inside surface, so it is through the whole bone",
            band.All(i => Near(throughBall[i], 60, 0.1)));
        float[] onSheet = SurfaceThickness.Of(Laid(20, 20, (u, v) => (new[] { u * 20, v * 20, 0.0 }, new[] { 0.0, 0, 1 })));
        SurfaceGraph inside = Laid(120, 60, (u, v) =>
        {
            double around = u * Math.PI * 2, up = (0.04 + v * 0.92) * Math.PI;
            double[] outward = { Math.Sin(up) * Math.Cos(around), Math.Sin(up) * Math.Sin(around), Math.Cos(up) };
            return (outward.Select(x => x * 30).ToArray(), outward.Select(x => -x).ToArray());
        }, wrapAcross: true);
        float[] turned = SurfaceThickness.Of(inside);
        Check("thickness: an open sheet, whose other side is nowhere, has no thickness; nor has a ball whose outward way is turned in (the line meets nothing, or a face turned toward it)",
            onSheet.All(float.IsNaN) && turned.All(float.IsNaN));
        Check($"thickness: the colour scale runs from nothing to what 95 in a hundred points do not pass ({SurfaceThickness.RangeOf(Enumerable.Range(1, 100).Select(i => (float)i).Append(float.NaN).ToArray())})",
            SurfaceThickness.RangeOf(Enumerable.Range(1, 100).Select(i => (float)i).Append(float.NaN).ToArray()) == 96 && SurfaceThickness.RangeOf(new[] { float.NaN }) == 0);

        string folder = Path.Combine(Path.GetTempPath(), "bones-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string name = MapStore.FileName("hip_bone r/1", "curvature-medium", 4, 2);
            float[] kept = { 1.5f, float.NaN, -0.25f, 3e-5f };
            bool saved = MapStore.Save(folder, name, kept);
            float[]? back = MapStore.Load(folder, name, 4);
            Check($"maps kept: a map is kept as a file named for its scan, map, surface and version ({name}), read back the same, NaN included",
                saved && name == $"hip_bone_r_1.curvature-medium.4.2.v{MapStore.Version}.map" && back != null && back.Length == 4 && back[0] == 1.5f && float.IsNaN(back[1]) && back[2] == -0.25f && back[3] == 3e-5f
                && !File.Exists(Path.Combine(folder, name + ".part")));
            File.WriteAllBytes(Path.Combine(folder, "damaged.map"), new byte[] { 1, 2, 3 });
            Check("maps kept: one for another number of points, a damaged one, one not there, or no folder at all is not used",
                MapStore.Load(folder, name, 5) == null && MapStore.Load(folder, "damaged.map", 4) == null && MapStore.Load(folder, "none.map", 4) == null && MapStore.Load("", name, 4) == null && !MapStore.Save("", name, kept));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
    }

    private static void SpinAxes()
    {
        static bool Near(double a, double b, double within) => Math.Abs(a - b) <= within;
        // Points through a block 40 long, 12 broad and 4 deep, turned so its axes are not the scan's own x, y and z.
        List<float> points = new();
        double turn = 0.5, tip = 0.3;
        for (int i = 0; i <= 40; i++)
            for (int j = 0; j <= 12; j++)
                for (int k = 0; k <= 4; k++)
                {
                    double x = i - 20, y = j - 6, z = k - 2;
                    double x1 = x * Math.Cos(turn) - y * Math.Sin(turn), y1 = x * Math.Sin(turn) + y * Math.Cos(turn);
                    double y2 = y1 * Math.Cos(tip) - z * Math.Sin(tip), z2 = y1 * Math.Sin(tip) + z * Math.Cos(tip);
                    points.AddRange(new[] { (float)(x1 + 5), (float)(y2 - 3), (float)(z2 + 7) });
                }
        (double[] middle, double[][] axes, double[] spread) = PrincipalAxes.Of(points.ToArray());
        double[] longWay = { Math.Cos(turn), Math.Sin(turn) * Math.Cos(tip), Math.Sin(turn) * Math.Sin(tip) };
        double along = Math.Abs(axes[0][0] * longWay[0] + axes[0][1] * longWay[1] + axes[0][2] * longWay[2]);
        double square = Math.Abs(axes[0][0] * axes[1][0] + axes[0][1] * axes[1][1] + axes[0][2] * axes[1][2]) + Math.Abs(axes[1][0] * axes[2][0] + axes[1][1] * axes[2][1] + axes[1][2] * axes[2][2]);
        Check($"spin axes: a block's three axes are found, its length first, then breadth, then depth, square to one another, about its middle ({along:0.000000} along its length; spreads {spread[0]:0.00}, {spread[1]:0.00}, {spread[2]:0.00})",
            along > 0.999999 && square < 1e-9 && spread[0] > spread[1] && spread[1] > spread[2] && Near(middle[0], 5, 1e-6) && Near(middle[1], -3, 1e-6) && Near(middle[2], 7, 1e-6)
            && axes.All(a => Near(Math.Sqrt(a.Sum(x => x * x)), 1, 1e-9)) && axes.All(a => a.OrderByDescending(Math.Abs).First() > 0));
        (_, double[][] sampled, _) = PrincipalAxes.Of(points.ToArray(), step: 7);
        Check("spin axes: taking every seventh point finds the same long axis", Math.Abs(sampled[0][0] * axes[0][0] + sampled[0][1] * axes[0][1] + sampled[0][2] * axes[0][2]) > 0.9999);
    }

    private static void WholeScans()
    {
        static bool Near(double a, double b, double within = 1e-6) => Math.Abs(a - b) <= within;
        // A closed block 10 by 20 by 30, far from the origin.
        List<float> p = new();
        List<int> t = new();
        AddBox(p, t, 500, -300, 900, 510, -280, 930);
        ScanFigures block = ScanFigures.Of(new SurfaceGraph(p.ToArray(), t.ToArray()), null);
        double diagonal = Math.Sqrt(10 * 10 + 20 * 20 + 30 * 30);
        double meanEdge = (4 * 10 + 4 * 20 + 4 * 30 + 2 * Math.Sqrt(500) + 2 * Math.Sqrt(1000) + 2 * Math.Sqrt(1300)) / 18;
        Check($"whole scan: a closed block 10 x 20 x 30 has its volume (6000; got {block.Volume:0.###}), its area (2200; got {block.Area:0.###}), 12 triangles on 8 points, in one piece, closed",
            block.Closed && Near(block.Volume, 6000, 1e-2) && Near(block.Area, 2200, 1e-2) && block.Triangles == 12 && block.Points == 8 && block.Pieces == 1
            && block.OpenEdges == 0 && block.CrowdedEdges == 0 && block.TurnedEdges == 0 && block.Collapsed == 0);
        Check($"whole scan: its greatest length is the block's diagonal ({diagonal:0.###}; got {block.GreatestLength:0.###}), and the neighbouring points are {meanEdge:0.###} apart on average (got {block.MeanEdge:0.###}), 10 to {Math.Sqrt(1300):0.###}",
            Near(block.GreatestLength, diagonal, 1e-3) && block.GreatestBreadth > 0 && block.GreatestBreadth <= block.GreatestLength + 1e-9 && block.Across > 0 && block.Across <= block.GreatestBreadth + 1e-6
            && Near(block.MeanEdge, meanEdge, 1e-3) && Near(block.ShortestEdge, 10, 1e-3) && Near(block.LongestEdge, Math.Sqrt(1300), 1e-3) && block.AlongBody == null);
        ScanFigures setUp = ScanFigures.Of(new SurfaceGraph(p.ToArray(), t.ToArray()), new ModelOrientation { Right = new double[] { 1, 0, 0 }, Anterior = new double[] { 0, 1, 0 }, Superior = new double[] { 0, 0, 1 } });
        Check("whole scan: once its views are set up, its size along the body's directions: top to bottom 30, side to side 10, front to back 20",
            setUp.AlongBody is { } body && Near(body.TopToBottom, 30, 1e-3) && Near(body.SideToSide, 10, 1e-3) && Near(body.FrontToBack, 20, 1e-3));
        List<float> two = new(p);
        List<int> twoT = new(t);
        AddBox(two, twoT, 0, 0, 0, 10, 10, 10);
        ScanFigures pair = ScanFigures.Of(new SurfaceGraph(two.ToArray(), twoT.ToArray()), null);
        Check("whole scan: two closed blocks apart are two pieces, and both count in the volume (7000)", pair.Pieces == 2 && pair.Closed && Near(pair.Volume, 7000, 1e-2) && pair.Triangles == 24);
        ScanFigures open = ScanFigures.Of(new SurfaceGraph(p.ToArray(), t.Skip(6).ToArray()), null);
        Check("whole scan: a block with one face left off is open: its four rim edges border one triangle each, and it gives no volume",
            !open.Closed && open.OpenEdges == 4 && double.IsNaN(open.Volume) && open.Triangles == 10 && Near(open.Area, 2000, 1e-2));
        int[] flipped = t.ToArray();
        (flipped[1], flipped[2]) = (flipped[2], flipped[1]);
        ScanFigures turned = ScanFigures.Of(new SurfaceGraph(p.ToArray(), flipped), null);
        Check("whole scan: with one triangle turned the other way round, three edges lie between triangles facing opposite ways, and there is no volume",
            turned.Closed && turned.TurnedEdges == 3 && double.IsNaN(turned.Volume));
        // One more triangle on an edge the block already has, and one collapsed to a line.
        List<int> extra = new(t);
        extra.AddRange(new[] { t[0], t[1], 2 });
        List<float> withExtra = new(p);
        withExtra.AddRange(new[] { 505f, -290f, 960f });
        extra[^1] = withExtra.Count / 3 - 1;
        extra.AddRange(new[] { t[0], t[0], t[1] });
        ScanFigures crowded = ScanFigures.Of(new SurfaceGraph(withExtra.ToArray(), extra.ToArray()), null);
        Check("whole scan: a third triangle on one of its edges makes that edge crowded (and two open), and a triangle collapsed to a line is counted and left out",
            crowded.CrowdedEdges == 1 && crowded.OpenEdges == 2 && !crowded.Closed && double.IsNaN(crowded.Volume) && crowded.Collapsed == 1 && crowded.Triangles == 13);
        bool unconfirmed = Measure.ScaleUnconfirmed;
        double scale = Measure.ModelScale;
        LengthUnit unit = Measure.Unit;
        try
        {
            Measure.ScaleUnconfirmed = false;
            Measure.ModelScale = 1;
            Measure.Unit = LengthUnit.Millimetres;
            List<(string Heading, List<string> Lines)> words = block.Lines();
            List<string> openWords = open.Lines()[1].Lines;
            Check("whole scan: in words, under Size, Surface and Fineness: the volume in mm³ and cm³, closed, 12 triangles, 8 points, and where the body's directions wait on set-up",
                words.Select(w => w.Heading).SequenceEqual(new[] { "Size", "Surface", "Fineness" }) && words[1].Lines.Contains("Volume: 6,000 mm\u00b3 (6.0 cm\u00b3)")
                && words[1].Lines.Contains("In one piece.") && words[2].Lines[0] == "12 triangles, 8 points" && words[2].Lines.Contains("Closed: every edge joins two triangles.")
                && words[0].Lines.Contains("Along the body's directions: once its views are set up.") && words[0].Lines[0] == "Greatest length: " + Measure.Show(block.GreatestLength)
                && openWords.Any(l => l.StartsWith("Volume: not given. The scan is open (4 edges border one triangle only")) && open.Lines()[2].Lines.Contains("Open edges: 4")
                && pair.Lines()[1].Lines.Contains("In 2 separate pieces; every piece counts in these figures.") && turned.Lines()[1].Lines.Any(l => l.Contains("do not all face the same way")));
            Check("whole scan: volumes shown: mm³ with cm³ beside from a thousand, whole cm³ from a hundred thousand; in³ in inches",
                Measure.ShowVolume(456) == "456 mm\u00b3" && Measure.ShowVolume(6000) == "6,000 mm\u00b3 (6.0 cm\u00b3)" && Measure.ShowVolume(152340) == "152,340 mm\u00b3 (152 cm\u00b3)"
                && Measure.ShowVolume(16387.064, LengthUnit.Inches) == "1.00 in\u00b3" && Measure.ShowVolume(3.2) == "3.20 mm\u00b3");
            Measure.ModelScale = 10;
            Measure.ScaleUnconfirmed = true;
            Check("whole scan: a volume follows a corrected scale cubed, and is marked while the scale is not confirmed",
                Measure.ShowVolume(6) == "6,000 mm\u00b3 (6.0 cm\u00b3)" + Measure.UnconfirmedMark);
        }
        finally
        {
            Measure.ScaleUnconfirmed = unconfirmed;
            Measure.ModelScale = scale;
            Measure.Unit = unit;
        }
    }

    private static void MeasurementTables()
    {
        static bool Near(double a, double b, double within = 1e-6) => Math.Abs(a - b) <= within;
        // A flat plate ten millimetres square, 11 points a side.
        List<float> positions = new();
        List<int> indices = new();
        for (int y = 0; y <= 10; y++)
            for (int x = 0; x <= 10; x++) { positions.Add(x); positions.Add(y); positions.Add(0); }
        for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
            {
                int a = y * 11 + x;
                indices.AddRange(new[] { a, a + 1, a + 12, a, a + 12, a + 11 });
            }
        SurfaceGraph plate = new(positions.ToArray(), indices.ToArray());
        Annotation distance = new() { Id = "d", Kind = AnnotationKind.Distance, Name = "Width, front", Path = { new double[] { 0, 0, 0 }, new double[] { 3, 4, 0 }, new double[] { 3, 10, 0 } } };
        List<MeasurementTable.Figure> steps = MeasurementTable.FiguresOf(distance, null);
        Check("table: a distance's figures are its overall length first, then straight from first to last and each step, as lengths",
            steps.Select(f => f.What).SequenceEqual(new[] { "overall", "straight from first to last", "point 1 to 2", "point 2 to 3" }) && Near(steps[0].Value, 11) && Near(steps[1].Value, Math.Sqrt(109))
            && Near(steps[2].Value, 5) && Near(steps[3].Value, 6) && steps.All(f => f.Unit == MeasurementTable.Length));
        Annotation corner = new() { Id = "c", Kind = AnnotationKind.Angle, Name = "Corner", Path = { new double[] { 3, 0, 0 }, new double[] { 0, 0, 0 }, new double[] { 0, 4, 0 } } };
        Annotation subtense = new() { Id = "s", Kind = AnnotationKind.Height, Name = "Subtense", Height = HeightMeasure.Line, Path = { new double[] { 0, 0, 0 }, new double[] { 10, 0, 0 }, new double[] { 3, 4, 0 } } };
        Annotation circle = new() { Id = "f", Kind = AnnotationKind.Fit, Name = "Rim", Fit = FitMeasure.Circle, Path = { new double[] { 5, 0, 0 }, new double[] { 0, 5, 0 }, new double[] { -5, 0, 0 }, new double[] { 0, -5, 0 } } };
        Annotation polygon = new() { Id = "p", Kind = AnnotationKind.Polygon, Name = "Facet", Path = { new double[] { 0, 0, 0 }, new double[] { 4, 0, 0 }, new double[] { 4, 3, 0 } } };
        Check("table: an angle gives degrees and its arms; a subtense its chord and where its foot falls, in per cent; a circle its diameter, radius, fit and spots; a polygon its area and perimeter",
            MeasurementTable.FiguresOf(corner, null) is [{ What: "angle", Unit: MeasurementTable.Angle } angle, { What: "arm 1" } arm, _] && Near(angle.Value, 90) && Near(arm.Value, 3)
            && MeasurementTable.FiguresOf(subtense, null) is [{ What: "subtense" } sub, { What: "chord" } chord, { Unit: MeasurementTable.Percent } foot] && Near(sub.Value, 4) && Near(chord.Value, 10) && Near(foot.Value, 30)
            && MeasurementTable.FiguresOf(circle, null) is [{ What: "diameter" } diameter, { What: "radius" }, _, _, { What: "spots", Value: 4, Unit: MeasurementTable.Count }] && Near(diameter.Value, 10)
            && MeasurementTable.FiguresOf(polygon, null) is [{ Unit: MeasurementTable.Area } facet, { Unit: MeasurementTable.Length } round] && Near(facet.Value, 6) && Near(round.Value, 12));
        Annotation painted = new() { Id = "b", Kind = AnnotationKind.Brush, Name = "Attachment", Painted = { 0, plate.PointCount }, PaintedOf = plate.PointCount };
        Annotation area = new() { Id = "a", Kind = AnnotationKind.Area, Name = "Fossa", Start = new double[] { 5, 5, 0 }, Radius = 2 };
        Annotation section = new() { Id = "x", Kind = AnnotationKind.Section, Name = "Section 1", Section = SectionPlane.Of(SectionKind.Free, new double[] { 1, 0, 0 }, 5.5)!.ToWord() };
        Check("table: kinds worked out from the surface give their figures with it (paint, an area, a section cutting a line across the plate), and none or only what needs no surface without it",
            MeasurementTable.FiguresOf(painted, plate) is [{ What: "surface painted" } paint] && Near(paint.Value, 100, 1e-3)
            && MeasurementTable.FiguresOf(area, plate).Select(f => f.What).SequenceEqual(new[] { "surface covered", "reach along the surface" })
            && MeasurementTable.FiguresOf(section, plate) is { Count: 2 } cut && cut[0].What == "length of line cut" && Near(cut[0].Value, 10, 1e-3) && cut[1] is { What: "lines that do not close", Value: 1 }
            && MeasurementTable.FiguresOf(painted, null).Count == 0 && MeasurementTable.FiguresOf(area, null).Count == 1 && MeasurementTable.FiguresOf(section, null).Count == 0
            && MeasurementTable.FiguresOf(new Annotation { Kind = AnnotationKind.Point }, plate).Count == 0);
        Check("table: each feature's kind in words",
            MeasurementTable.KindOf(circle) == "fit: circle" && MeasurementTable.KindOf(subtense) == "height: subtense" && MeasurementTable.KindOf(corner) == "angle"
            && MeasurementTable.KindOf(new Annotation { Kind = AnnotationKind.Angle, Path = { new double[3], new double[3], new double[3], new double[3] } }) == "angle between two lines"
            && MeasurementTable.KindOf(new Annotation { Kind = AnnotationKind.Fit, Fit = FitMeasure.Sphere, Painted = { 0, 3 } }) == "fit: sphere, to paint" && MeasurementTable.KindOf(painted) == "painted area");
        Check("table: each kind of feature falls in one of the table's groups (lengths, angles, fitted shapes, areas, points), every group has a kind, and the groups are in the order shown",
            MeasurementTable.Groups.SequenceEqual(new[] { "Lengths", "Angles", "Fitted shapes", "Areas", "Points" })
            && System.Enum.GetValues<AnnotationKind>().All(k => MeasurementTable.Groups.Contains(MeasurementTable.GroupOf(k)))
            && MeasurementTable.Groups.All(g => System.Enum.GetValues<AnnotationKind>().Any(k => MeasurementTable.GroupOf(k) == g))
            && MeasurementTable.GroupOf(AnnotationKind.Distance) == "Lengths" && MeasurementTable.GroupOf(AnnotationKind.Line) == "Lengths" && MeasurementTable.GroupOf(AnnotationKind.Height) == "Lengths"
            && MeasurementTable.GroupOf(AnnotationKind.Angle) == "Angles" && MeasurementTable.GroupOf(AnnotationKind.Fit) == "Fitted shapes"
            && MeasurementTable.GroupOf(AnnotationKind.Brush) == "Areas" && MeasurementTable.GroupOf(AnnotationKind.Section) == "Areas" && MeasurementTable.GroupOf(AnnotationKind.Point) == "Points");
        ModelOrientation turned = new() { Right = new double[] { 0, 1, 0 }, Anterior = new double[] { 0, 0, 1 }, Superior = new double[] { 1, 0, 0 } };
        Check("table: a position in the scan's anatomical frame is how far it is toward the right, the front and the top; without set-up, the scan's own x, y, z",
            MeasurementTable.InFrame(new double[] { 7, 2, -3 }, turned).SequenceEqual(new double[] { 2, -3, 7 }) && MeasurementTable.AxesOf(turned) == "right, anterior, superior"
            && MeasurementTable.InFrame(new double[] { 7, 2, -3 }, null).SequenceEqual(new double[] { 7, 2, -3 }) && MeasurementTable.AxesOf(null) == "the scan's own x, y, z");
        Annotation point = new() { Id = "t", Kind = AnnotationKind.Point, Name = "Nutrient foramen", Note = "Says \"look here\"", Start = new double[] { 7, 2, -3 } };
        string csv = MeasurementTable.Csv("Humerus, left", new[] { point, distance, polygon }, null, turned, 10, false);
        string[] rows = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Check("table: as a CSV file, a row for each figure and one for each point's position, in millimetres (the scale applied, areas squared) and in the anatomical frame, with the scale's state",
            rows[0] == "scan,feature,kind,figure,value,unit,x_mm,y_mm,z_mm,axes,scale,note" && rows.Length == 1 + 1 + 4 + 2
            && rows[1] == "\"Humerus, left\",Nutrient foramen,point,position,,mm,20,-30,70,\"right, anterior, superior\",not confirmed,\"Says \"\"look here\"\"\""
            && rows[2] == "\"Humerus, left\",\"Width, front\",distance,overall,110,mm,,,,\"right, anterior, superior\",not confirmed,"
            && rows[6] == "\"Humerus, left\",Facet,polygon,area of the outline,600,mm2,,,,\"right, anterior, superior\",not confirmed,"
            && rows[7].Contains(",round the outline,120,mm,"));
        Check("table: in the CSV file a field holding a comma, a quote or a line break is quoted, its quotes doubled; others are left plain",
            MeasurementTable.Field("plain") == "plain" && MeasurementTable.Field("a,b") == "\"a,b\"" && MeasurementTable.Field("say \"x\"") == "\"say \"\"x\"\"\"" && MeasurementTable.Field("two\nlines") == "\"two\nlines\"");
    }

    private static void Boards()
    {
        static bool Near(double a, double b, double within = 1e-9) => Math.Abs(a - b) <= within;
        // A block 10 by 20 by 30.
        List<float> p = new();
        List<int> t = new();
        AddBox(p, t, 0, 0, 0, 10, 20, 30);
        SurfaceGraph block = new(p.ToArray(), t.ToArray());
        double diagonal = Math.Sqrt(10 * 10 + 20 * 20 + 30 * 30);
        Annotation? along = BoardMeasure.Measure(block, BoardMeasure.Superior, new double[] { 0, 0, 5 });
        Check("board: closed on a block along its height, the plates are 30 apart, and touch its bottom and its top",
            along != null && Near(BoardMeasure.LengthOf(along), 30) && along.Kind == AnnotationKind.Board && along.Path.Count == 2
            && Near(along.Path[0][2], 0) && Near(along.Path[1][2], 30) && !along.Study);
        Check("board: across it, 10 and 20; the direction's sign and length do not matter",
            Near(BoardMeasure.LengthOf(BoardMeasure.Measure(block, BoardMeasure.Right, new double[] { -3, 0, 0 })!), 10)
            && Near(BoardMeasure.LengthOf(BoardMeasure.Measure(block, BoardMeasure.Anterior, new double[] { 0, 1, 0 })!), 20));
        double[]? longest = BoardMeasure.GreatestLengthAxis(block);
        Annotation? greatest = longest == null ? null : BoardMeasure.Measure(block, BoardMeasure.Greatest, longest);
        Check($"board: its greatest length is the block's diagonal ({diagonal:0.###}; got {(greatest == null ? 0 : BoardMeasure.LengthOf(greatest)):0.###})",
            greatest != null && Near(BoardMeasure.LengthOf(greatest), diagonal, 1e-6));
        // The greatest breadth square to that diagonal, worked out the long way: every pair of corners, seen along the diagonal.
        double[][] corners = Enumerable.Range(0, block.PointCount).Select(block.PositionOf).ToArray();
        double Seen(double[] a, double[] b, double[] axis)
        {
            double[] d = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
            double alongAxis = d[0] * axis[0] + d[1] * axis[1] + d[2] * axis[2];
            return Math.Sqrt(Math.Max(0, d[0] * d[0] + d[1] * d[1] + d[2] * d[2] - alongAxis * alongAxis));
        }
        double widest = longest == null ? 0 : corners.SelectMany(a => corners.Select(b => Seen(a, b, longest))).Max();
        double[]? breadthAxis = longest == null ? null : BoardMeasure.GreatestBreadthAxis(block, longest);
        Annotation? breadth = breadthAxis == null ? null : BoardMeasure.Measure(block, BoardMeasure.Breadth, breadthAxis);
        Check($"board: its greatest breadth square to that is the widest it is seen along it ({widest:0.###}; got {(breadth == null ? 0 : BoardMeasure.LengthOf(breadth)):0.###}), square to the length",
            breadth != null && breadthAxis != null && Near(BoardMeasure.LengthOf(breadth), widest, 1e-6)
            && Near(breadthAxis[0] * longest![0] + breadthAxis[1] * longest[1] + breadthAxis[2] * longest[2], 0, 1e-9));

        // A cloud of points on a lumpy, stretched shape: the farthest pair is the same as found by trying every pair.
        Random random = new(7);
        List<float> cloud = new();
        for (int i = 0; i < 1500; i++)
        {
            double z = random.NextDouble() * 2 - 1, a = random.NextDouble() * Math.PI * 2, r = Math.Sqrt(1 - z * z), bump = 1 + 0.15 * Math.Sin(5 * a) * Math.Cos(3 * z);
            cloud.AddRange(new[] { (float)(r * Math.Cos(a) * 40 * bump), (float)(r * Math.Sin(a) * 17 * bump), (float)(z * 9 * bump) });
        }
        float[] points = cloud.ToArray();
        double Far(int i, int j) => Math.Sqrt(Math.Pow(points[i * 3] - points[j * 3], 2) + Math.Pow(points[i * 3 + 1] - points[j * 3 + 1], 2) + Math.Pow(points[i * 3 + 2] - points[j * 3 + 2], 2));
        double everyPair = 0;
        for (int i = 0; i < 1500; i++) for (int j = i + 1; j < 1500; j++) everyPair = Math.Max(everyPair, Far(i, j));
        (int fa, int fb) = BoardMeasure.Farthest(points, null);
        Check($"board: on a lumpy shape the two points farthest apart are found, as trying every pair finds them ({everyPair:0.####}; got {Far(fa, fb):0.####})",
            Near(Far(fa, fb), everyPair, 1e-9));

        Check("board: its direction and how it was chosen are kept as one word, read back made one long; anything else is not a board",
            BoardMeasure.FromWord(BoardMeasure.Word(BoardMeasure.Line, new double[] { 0, 0, 2 })) is { Way: BoardMeasure.Line } w && Near(w.Axis[2], 1)
            && BoardMeasure.FromWord("sideways;0;0;1") == null && BoardMeasure.FromWord("line;0;0;0") == null && BoardMeasure.FromWord("line;0;x;1") == null && BoardMeasure.FromWord(null) == null);
        Check("board: the plates lie square to the direction, each through the point it touches",
            along != null && BoardMeasure.Plates(along) is { } plates && Near(plates.Low[2], 0) && Near(plates.High[2], 30) && Near(plates.Low[0], plates.High[0]) && Near(plates.Low[1], plates.High[1]));
        ModelSettings settings = new();
        settings.Annotations.Add(along!);
        along!.Id = "b1";
        along.Name = "Top to bottom";
        settings.Annotations.Add(new Annotation { Id = "p1", Kind = AnnotationKind.Point, Name = "Spot", Start = new double[] { 1, 1, 1 } });
        string text = ModelSettingsStore.ToText(settings);
        ModelSettings back = ModelSettingsStore.FromText(text);
        Check("board: saved by its kind with its word, which no other kind writes; read back, the same reading, and sound",
            text.Contains("\"board\"") && text.Split("\"board\":").Length == 2 && back.Annotations[0] is { Kind: AnnotationKind.Board } b && Near(BoardMeasure.LengthOf(b), 30)
            && back.Annotations[1].Board == null && ModelSettingsStore.Problems(back).Count == 0);
        back.Annotations[0].Board = "line;0;0;0";
        Check("board: one whose word cannot be read is not sound", ModelSettingsStore.Problems(back).Any(x => x.Contains("Top to bottom")));
    }

    private static void Angles()
    {
        static bool Near(double a, double b, double within = 1e-9) => Math.Abs(a - b) <= within;
        double[] corner = { 1, 2, 3 };
        double[] Off(double x, double y, double z) => new[] { corner[0] + x, corner[1] + y, corner[2] + z };
        Check("angle: the angle at the middle of three points, between the arms to the first and the third",
            Near(Measure.Angle(new[] { Off(5, 0, 0), corner, Off(0, 7, 0) }), 90) && Near(Measure.Angle(new[] { Off(5, 0, 0), corner, Off(-2, 0, 0) }), 180)
            && Near(Measure.Angle(new[] { Off(5, 0, 0), corner, Off(1, 0, 0) }), 0) && Near(Measure.Angle(new[] { Off(3, 0, 0), corner, Off(1, 1, 0) }), 45));
        Check("angle: the arms' lengths and the order they are picked in do not change it; it is measured in three dimensions",
            Near(Measure.Angle(new[] { Off(0, 7, 0), corner, Off(50, 0, 0) }), 90) && Near(Measure.Angle(new[] { Off(1, 0, 0), corner, Off(0, 1, 1) }), 90)
            && Near(Measure.Angle(new[] { Off(1, 1, 0), corner, Off(1, 1, Math.Sqrt(2) * Math.Sqrt(3)) }), 60, 1e-9));
        Check("angle: it is sound close to a straight line and close to nothing, where a cosine alone is not",
            Near(Measure.Angle(new[] { Off(1, 0, 0), corner, Off(-1, 1e-6, 0) }), 180 - 1e-6 * 180 / Math.PI, 1e-9)
            && Near(Measure.Angle(new[] { Off(1, 0, 0), corner, Off(1, 1e-6, 0) }), 1e-6 * 180 / Math.PI, 1e-9));
        Check("angle: an arm with no length, or anything but three or four points, gives no angle",
            double.IsNaN(Measure.Angle(new[] { corner, corner, Off(1, 0, 0) })) && double.IsNaN(Measure.Angle(new[] { Off(1, 0, 0), corner }))
            && double.IsNaN(Measure.Angle(new[] { Off(1, 0, 0), corner, Off(0, 1, 0), Off(0, 0, 1), Off(2, 2, 2) })));
        Check("angle: between two lines, the first from point 1 to 2 and the other from 3 to 4, which need not meet; turning one round gives the rest of 180",
            Near(Measure.Angle(new[] { Off(0, 0, 0), Off(10, 0, 0), Off(3, 5, 7), Off(3, 9, 7) }), 90)
            && Near(Measure.Angle(new[] { Off(0, 0, 0), Off(10, 0, 0), Off(0, 5, 9), Off(4, 9, 9) }), 45)
            && Near(Measure.Angle(new[] { Off(0, 0, 0), Off(10, 0, 0), Off(4, 9, 9), Off(0, 5, 9) }), 135)
            && double.IsNaN(Measure.Angle(new[] { Off(0, 0, 0), Off(10, 0, 0), Off(3, 3, 3), Off(3, 3, 3) })));
        bool unconfirmed = Measure.ScaleUnconfirmed;
        Measure.ScaleUnconfirmed = true;
        string shown = Measure.ShowAngle(126.43);
        Measure.ScaleUnconfirmed = unconfirmed;
        Check("angle: shown to a tenth of a degree, and never marked for a scale not confirmed, since no scale changes it",
            shown == "126.4\u00b0" && Measure.ShowAngle(90) == "90.0\u00b0" && Measure.ShowAngle(double.NaN) == "\u2013");
        ModelSettings settings = new();
        settings.Annotations.Add(new Annotation { Id = "g1", Kind = AnnotationKind.Angle, Name = "Gonial angle", Start = Off(5, 0, 0), Path = { Off(5, 0, 0), corner, Off(0, 7, 0) }, Study = false });
        string text = ModelSettingsStore.ToText(settings);
        ModelSettings back = ModelSettingsStore.FromText(text);
        Check("angle: a feature of its own kind, kept by its word, read back with its three points",
            text.Contains("\"kind\": \"angle\"") || text.Contains("\"kind\":\"angle\""));
        Check("angle: read back, it is the same three points, and it is sound",
            back.Annotations is [{ Kind: AnnotationKind.Angle, Path.Count: 3 } g] && Near(Measure.Angle(g.Path), 90) && ModelSettingsStore.Problems(back).Count == 0);
        settings.Annotations[0].Path.Add(Off(1, 1, 1));
        Check("angle: one of four points, two lines, is sound", ModelSettingsStore.Problems(settings).Count == 0);
        settings.Annotations[0].Path.RemoveRange(2, 2);
        Check("angle: one with other than three or four points is not sound", ModelSettingsStore.Problems(settings).Any(p => p.Contains("Gonial angle")));
    }

    private static void Measuring()
    {
        double[][] run = { new double[] { 0, 0, 0 }, new double[] { 3, 4, 0 }, new double[] { 3, 4, 12 } };
        Check("measure: each step of a run of points is its straight-line length, and the whole is their sum",
            Measure.Steps(run).SequenceEqual(new[] { 5.0, 12.0 }) && Measure.Length(run) == 17.0);
        Check("measure: a closed run adds the step back to the start", Math.Abs(Measure.Length(run, closed: true) - 30.0) < 1e-9);
        double[][] square = { new double[] { 0, 0, 5 }, new double[] { 10, 0, 5 }, new double[] { 10, 10, 5 }, new double[] { 0, 10, 5 } };
        Check("measure: a 10 by 10 square has an area of 100, whichever way round it is walked",
            Math.Abs(Measure.PolygonArea(square) - 100) < 1e-9 && Math.Abs(Measure.PolygonArea(square.Reverse().ToArray()) - 100) < 1e-9);
        double[][] tilted = { new double[] { 0, 0, 0 }, new double[] { 4, 0, 3 }, new double[] { 4, 6, 3 }, new double[] { 0, 6, 0 } };
        Check("measure: a tilted 5 by 6 rectangle has an area of 30", Math.Abs(Measure.PolygonArea(tilted) - 30) < 1e-9);
        Check("measure: an L-shaped outline is measured correctly (not as its bounding box)",
            Math.Abs(Measure.PolygonArea(new[] { new double[] { 0, 0, 0 }, new double[] { 4, 0, 0 }, new double[] { 4, 2, 0 }, new double[] { 2, 2, 0 }, new double[] { 2, 4, 0 }, new double[] { 0, 4, 0 } }) - 12) < 1e-9);
        Check("measure: fewer than three points enclose nothing", Measure.PolygonArea(run.Take(2).ToArray()) == 0);
        Check("measure: lengths and areas are written with sensible precision",
            Measure.Millimetres(0.4249) == "0.42 mm" && Measure.Millimetres(12.34) == "12.3 mm" && Measure.Millimetres(153.6) == "154 mm"
            && Measure.SquareMillimetres(1250.4) == "1,250 mm\u00b2" && Measure.SquareMillimetres(3.2) == "3.20 mm\u00b2");
        Check("ruler: marks step by 1, 2, 5, 10… and stay at least the asked number of pixels apart",
            Measure.RulerStep(0.1, 60) == 10 && Measure.RulerStep(0.2, 60) == 20 && Measure.RulerStep(0.05, 60) == 5
            && Measure.RulerStep(0.02, 60) == 2 && Measure.RulerStep(0.9, 60) == 100 && Math.Abs(Measure.RulerStep(0.004, 60) - 0.5) < 1e-12
            && Measure.RulerStep(0, 60) == 1);

        List<int> runs = Measure.ToRuns(new[] { 7, 3, 4, 5, 9, 10, 4 });
        Check("brush: painted points are stored as runs", runs.SequenceEqual(new[] { 3, 3, 7, 1, 9, 2 }));
        Check("brush: runs read back to the same points, and a run past the end of the scan is cut off",
            Measure.FromRuns(runs, 100).OrderBy(p => p).SequenceEqual(new[] { 3, 4, 5, 7, 9, 10 })
            && Measure.FromRuns(runs, 10).OrderBy(p => p).SequenceEqual(new[] { 3, 4, 5, 7, 9 })
            && Measure.FromRuns(new[] { -4, 2, 5 }, 100).Count == 0);

        // A flat 10 by 10 sheet of 1 mm squares: 11 x 11 points, 200 triangles.
        List<float> positions = new();
        List<int> indices = new();
        for (int y = 0; y <= 10; y++)
            for (int x = 0; x <= 10; x++) { positions.Add(x); positions.Add(y); positions.Add(0); }
        for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
            {
                int a = y * 11 + x;
                indices.AddRange(new[] { a, a + 1, a + 12, a, a + 12, a + 11 });
            }
        SurfaceGraph sheet = new(positions.ToArray(), indices.ToArray());
        int middle = sheet.NearestPoint(5, 5, 0);
        List<int> reach = sheet.Reach(middle, 2.0);
        Check("brush: a stroke takes in the points within its reach along the surface, the centre included",
            reach.Contains(middle) && reach.Contains(sheet.NearestPoint(7, 5, 0)) && !reach.Contains(sheet.NearestPoint(8, 5, 0)) && sheet.Reach(middle, 0).Count == 1);
        HashSet<int> painted = new(reach);
        painted.UnionWith(sheet.Reach(sheet.NearestPoint(6, 5, 0), 2.0));
        double twoStrokes = sheet.AreaOf(sheet.TrianglesAmong(painted));
        painted.ExceptWith(sheet.Reach(sheet.NearestPoint(6, 5, 0), 2.0));
        Check("brush: two overlapping strokes paint one joined patch, and unpainting takes surface away again",
            twoStrokes > sheet.AreaOf(sheet.TrianglesAmong(reach)) && sheet.AreaOf(sheet.TrianglesAmong(painted)) < twoStrokes);
        Check("brush: painting every point covers the whole sheet, 100 square millimetres",
            Math.Abs(sheet.AreaOf(sheet.TrianglesAmong(Enumerable.Range(0, sheet.PointCount))) - 100) < 1e-6);

        ModelSettings settings = new();
        settings.Annotations.Add(new Annotation { Id = "a1", Kind = AnnotationKind.Brush, Painted = runs, PaintedOf = 121, Label = new double[] { 1, 2, 3 } });
        settings.Annotations.Add(new Annotation { Id = "a2", Kind = AnnotationKind.Distance, Path = run.ToList() });
        settings.Annotations.Add(new Annotation { Id = "a3", Kind = AnnotationKind.Polygon, Path = square.ToList() });
        Check("settings: a brush, a distance and a polygon are sound without a stop point", ModelSettingsStore.Problems(settings).Count == 0);
        string folder = Path.Combine(Path.GetTempPath(), "bones-measure-" + Guid.NewGuid().ToString("N"));
        string file = Path.Combine(folder, ModelSettingsStore.FileName);
        ModelSettingsStore.Save(file, settings);
        ModelSettings back = ModelSettingsStore.Load(file, out string problem);
        Check("settings: paint, measurements and a label's place are saved and read back",
            problem.Length == 0 && back.Annotations.Count == 3 && back.Annotations[0].Painted.SequenceEqual(runs) && back.Annotations[0].PaintedOf == 121
            && back.Annotations[0].Label.SequenceEqual(new double[] { 1, 2, 3 }) && back.Annotations[1].Kind == AnnotationKind.Distance
            && back.Annotations[2].Path.Count == 4 && back.Annotations[1].Label.Length == 0);
        Directory.Delete(folder, true);
        settings.Annotations.Add(new Annotation { Id = "a4", Kind = AnnotationKind.Polygon, Path = run.Take(2).ToList() });
        Check("settings: a polygon of two points is reported as unusable", ModelSettingsStore.Problems(settings).Count == 1);
    }

    private static void Surface()
    {
        (float[] positions, int[] indices) = Sheet(10);
        SurfaceGraph sheet = new(positions, indices);
        Check("surface: vertices at the same place are one point (121 points for a 10 by 10 sheet of separate squares)",
            sheet.PointCount == 121 && sheet.TriangleCount == 200);

        int corner = sheet.NearestPoint(0.1, -0.2, 0.3), far = sheet.NearestPoint(10.2, 9.9, -0.1), middle = sheet.NearestPoint(5.1, 4.9, 0);
        Check("surface: the point nearest a picked position is found",
            Same(sheet.PositionOf(corner), new double[] { 0, 0, 0 }) && Same(sheet.PositionOf(far), new double[] { 10, 10, 0 }) && Same(sheet.PositionOf(middle), new double[] { 5, 5, 0 }));
        Check("surface: a position far outside the model still finds the nearest point", Same(sheet.PositionOf(sheet.NearestPoint(500, 500, 500)), new double[] { 10, 10, 0 }));
        Check("surface: normals point out of counter-clockwise triangles", Same(sheet.NormalOf(middle), new double[] { 0, 0, 1 }));

        List<int> path = sheet.ShortestPath(corner, far);
        Check("surface: the shortest way across the sheet runs along the diagonals (10 steps, length 10 x root 2)",
            path.Count == 11 && path[0] == corner && path[^1] == far && Math.Abs(sheet.LengthOf(path) - 10 * Math.Sqrt(2)) < 1e-6);
        Check("surface: a path from a point to itself is that point", sheet.ShortestPath(middle, middle).SequenceEqual(new[] { middle }));
        Check("surface: every step of a path is an edge of the surface",
            Enumerable.Range(1, path.Count - 1).All(i => sheet.LengthOf(new[] { path[i - 1], path[i] }) < 1.5));

        List<int> patch = sheet.Patch(middle, 1.5);
        Check("surface: the patch around a point is the triangles within reach along the surface (the 6 that meet at the middle of a sheet)", patch.Count == 6);
        Check("surface: a patch reaching the whole sheet takes every triangle", sheet.Patch(middle, 100).Count == 200);
        Check("surface: a patch with no reach is empty", sheet.Patch(middle, 0).Count == 0);

        // Two sheets, one a hair above the other and not joined: a thin bone's two faces.
        List<float> twoP = new(positions);
        List<int> twoI = new(indices);
        int offset = positions.Length / 3;
        for (int i = 0; i < positions.Length; i += 3) { twoP.Add(positions[i]); twoP.Add(positions[i + 1]); twoP.Add(0.05f); }
        twoI.AddRange(indices.Select(i => i + offset));
        SurfaceGraph two = new(twoP.ToArray(), twoI.ToArray());
        int lower = two.NearestPoint(5, 5, 0), upper = two.NearestPoint(5, 5, 0.05);
        Check("surface: a patch stays on its own face of a thin bone", lower != upper && two.Patch(lower, 1.5).Count == 6 && two.Patch(lower, 1.5).All(t => t < 200));
        Check("surface: there is no path between pieces that do not touch", two.ShortestPath(lower, upper).Count == 0 && two.SurfaceDistance(lower, upper) < 0);

        // A path has to go round a hole, not across it: remove the middle of the sheet.
        (float[] hp, int[] hi) = Sheet(10);
        List<int> kept = new();
        for (int t = 0; t < hi.Length; t += 6)
        {
            int square = t / 6, x = square % 10, y = square / 10;
            if (x >= 2 && x < 8 && y >= 4 && y < 6) continue;
            kept.AddRange(hi.Skip(t).Take(6));
        }
        SurfaceGraph holed = new(hp, kept.ToArray());
        int below = holed.NearestPoint(5, 4, 0), above = holed.NearestPoint(5, 6, 0);
        double round = holed.SurfaceDistance(below, above);
        Check($"surface: a path goes round a hole, not across it (2 apart in a straight line, {round:0.00} along the surface)", round > 6 && round < 12);

        // The model's own normals are used when given (the engine stores triangles the other way round).
        float[] given = new float[positions.Length];
        for (int i = 0; i < given.Length; i += 3) given[i + 2] = -1f;
        Check("surface: the model's own normals are used when it has them", Same(new SurfaceGraph(positions, indices, given).NormalOf(0), new double[] { 0, 0, -1 }));
        Check("surface: an empty model is handled", new SurfaceGraph(Array.Empty<float>(), Array.Empty<int>()).NearestPoint(0, 0, 0) == -1);
    }

    /// <summary>A closed box as twelve triangles, each face with corners of its own (as scans come from a file).</summary>
    private static void AddBox(List<float> positions, List<int> indices, double x0, double y0, double z0, double x1, double y1, double z1)
    {
        double[][] corners =
        {
            new[] { x0, y0, z0 }, new[] { x1, y0, z0 }, new[] { x1, y1, z0 }, new[] { x0, y1, z0 },
            new[] { x0, y0, z1 }, new[] { x1, y0, z1 }, new[] { x1, y1, z1 }, new[] { x0, y1, z1 },
        };
        int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 2, 3, 7, 6 }, new[] { 1, 2, 6, 5 }, new[] { 3, 0, 4, 7 } };
        foreach (int[] face in faces)
        {
            int first = positions.Count / 3;
            foreach (int corner in face)
                foreach (double value in corners[corner]) positions.Add((float)value);
            indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }
    }

    /// <summary>A closed rod of many sides along z, to stand for a round shaft.</summary>
    private static void AddRod(List<float> positions, List<int> indices, double radius, double z0, double z1, int sides)
    {
        int first = positions.Count / 3;
        for (int i = 0; i < sides; i++)
        {
            double turn = 2 * Math.PI * i / sides;
            float x = (float)(radius * Math.Cos(turn)), y = (float)(radius * Math.Sin(turn));
            positions.AddRange(new[] { x, y, (float)z0, x, y, (float)z1 });
        }
        positions.AddRange(new[] { 0f, 0f, (float)z0, 0f, 0f, (float)z1 });
        int low = first + sides * 2, high = low + 1;
        for (int i = 0; i < sides; i++)
        {
            int a = first + i * 2, b = first + ((i + 1) % sides) * 2;
            indices.AddRange(new[] { a, b, b + 1, a, b + 1, a + 1, low, b, a, high, a + 1, b + 1 });
        }
    }

    private static void OutlineFiles()
    {
        // A block 10 by 20 by 30 with a square hole 4 by 4 through it along z, and a lone open square beside it.
        List<float> p = new();
        List<int> t = new();
        AddBox(p, t, 0, 0, 0, 10, 20, 30);
        SectionPlane across = SectionPlane.Of(SectionKind.Transverse, new double[] { 0, 0, 1 }, 12)!;
        SectionOutline block = new SectionCutter(p.ToArray(), t.ToArray()).Cut(across);
        string csv = SectionExport.Csv(block, across, 2);
        string[] rows = csv.TrimEnd('\n').Split('\n');
        Check($"outline file: the CSV has a heading and one row per point ({rows.Length - 1} of {block.Loops.Sum(l => l.PointCount)})",
            rows[0] == "line,kind,point,x_mm,y_mm,z_mm,across_mm,up_mm" && rows.Length - 1 == block.Loops.Sum(l => l.PointCount) && rows.Skip(1).All(r => r.Split(',').Length == 8)
            && rows.Skip(1).All(r => r.StartsWith("1,outside,")));
        Check("outline file: its lengths are in millimetres (the scan's units times 2 here), on the plane",
            rows.Skip(1).All(r => r.Split(',')[5] == "24") && rows.Skip(1).Any(r => r.Split(',')[3] == "20") && rows.Skip(1).Any(r => r.Split(',')[4] == "40")
            && !rows.Skip(1).Any(r => r.Split(',')[3] == "10"));
        string svg = SectionExport.Svg(block, across, 2, new[] { "Test block & <hole>", "Section: transverse" });
        // Across the drawing runs the block's y (40 mm at 2 mm a unit), up the page its x (20 mm); the page is never narrower than 120 mm, for the caption.
        double width = SectionExport.LeastWidth;
        Check($"outline file: the SVG is drawn at true size, in millimetres, on a page at least {width} mm wide (a section 40 by 20 mm)",
            svg.StartsWith("<?xml") && svg.Contains($"width=\"{width}mm\"") && svg.Contains($"viewBox=\"0 0 {width} ") && svg.Contains("fill-rule=\"evenodd\"")
            && svg.Contains("<path id=\"bone\"") && svg.TrimEnd().EndsWith("</svg>"));
        Check("outline file: it carries a 10 mm bar and its caption, the caption made safe for the file",
            svg.Contains("10 mm</text>") && svg.Contains("Test block &amp; &lt;hole&gt;") && svg.Contains("Section: transverse</text>") && !svg.Contains("<hole>"));
        System.Xml.Linq.XDocument read = System.Xml.Linq.XDocument.Parse(svg);
        string wide = SectionExport.Svg(block, across, 10, new[] { "x" });
        string longCaption = SectionExport.Svg(block, across, 2, new[] { "Title", string.Join(" ", Enumerable.Repeat("licence", 40)) });
        int longest = System.Text.RegularExpressions.Regex.Matches(longCaption, ">([^<]*)</text>").Max(m => m.Groups[1].Value.Length);
        Check($"outline file: a section wider than the least page widens it, and a long line of the caption is broken to fit (longest {longest} letters)",
            wide.Contains("width=\"216mm\"") && longest <= (SectionExport.LeastWidth - 2 * SectionExport.Margin) / (3 * 0.56) + 1 && longCaption.Split("licence").Length == 41
            && SectionExport.Wrap("one two three", 7).SequenceEqual(new[] { "one two", "three" }) && SectionExport.Wrap("", 5).SequenceEqual(new[] { "" }) && SectionExport.Wrap("enormously", 3).SequenceEqual(new[] { "enormously" }));
        Check("outline file: the drawing reads as sound XML", read.Root?.Name.LocalName == "svg");
        string dxf = SectionExport.Dxf(block, across, 2, new[] { "Test block · hole", "Section: transverse" });
        string[] pairs = dxf.Split('\n');
        List<(string Code, string Value)> groups = new();
        for (int i = 0; i + 1 < pairs.Length; i += 2) groups.Add((pairs[i], pairs[i + 1]));
        List<double> xs = groups.Where((g, i) => g.Code == "10" && i > 0 && groups.Take(i).Last(h => h.Code == "0").Value == "VERTEX").Select(g => double.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        List<double> ys = groups.Where((g, i) => g.Code == "20" && i > 0 && groups.Take(i).Last(h => h.Code == "0").Value == "VERTEX").Select(g => double.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Check($"outline file: the DXF is the R12 kind in millimetres, a closed polyline on BONE_OUTSIDE at true size (40 by 20 mm: {xs.Max() - xs.Min()} by {ys.Max() - ys.Min()}), a 10 mm bar and the caption in plain letters, and it ends with EOF",
            groups.Any(g => g.Code == "1" && g.Value == "AC1009") && groups.Any(g => g.Code == "70" && g.Value == "4") && groups.Count(g => g.Code == "0" && g.Value == "POLYLINE") == 1
            && groups.Any(g => g.Code == "8" && g.Value == "BONE_OUTSIDE") && Math.Abs(xs.Max() - xs.Min() - 40) < 1e-6 && Math.Abs(ys.Max() - ys.Min() - 20) < 1e-6 && xs.Min() == 0 && ys.Min() == 0
            && groups.Count(g => g.Code == "0" && g.Value == "LINE") == 3 && groups.Any(g => g.Code == "1" && g.Value == "Test block - hole") && groups.Last().Value == "EOF" && dxf.All(c => c < 127));

        List<double[]> ring = new() { new double[] { 0, 0, 0, 10, 0, 0, 10, 10, 0, 0, 10, 0 }, new double[] { 3, 3, 0, 3, 7, 0, 7, 7, 0, 7, 3, 0 } };
        SectionOutline hollow = new()
        {
            Loops = new List<SectionLoop>
            {
                new() { Points = ring[0], Closed = true, Depth = 0 },
                new() { Points = ring[1], Closed = true, Depth = 1 },
                new() { Points = new double[] { 20, 0, 0, 25, 0, 0, 25, 5, 0 }, Closed = false },
            },
        };
        string hollowCsv = SectionExport.Csv(hollow, across, 1), hollowSvg = SectionExport.Svg(hollow, across, 1, Array.Empty<string>());
        string hollowDxf = SectionExport.Dxf(hollow, across, 1, Array.Empty<string>());
        Check("outline file: in the DXF too, the hollow and the open run are on layers of their own, the open one not closed",
            hollowDxf.Contains("8\nBONE_OUTSIDE\n") && hollowDxf.Contains("8\nBONE_HOLLOW\n") && hollowDxf.Contains("8\nBONE_OPEN\n66\n1\n70\n0\n")
            && System.Text.RegularExpressions.Regex.Matches(hollowDxf, "POLYLINE").Count == 3);
        // Two pixels across and two down: red, green on top; blue, white see-through below.
        byte[] dib = ClipboardPicture.Dib(2, 2, new byte[] { 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 0 });
        Check("clipboard picture: a 40-byte heading (2 by 2, 32 bits, not compressed), then the rows from the bottom up, blue-green-red-alpha",
            dib.Length == 40 + 16 && BitConverter.ToInt32(dib, 0) == 40 && BitConverter.ToInt32(dib, 4) == 2 && BitConverter.ToInt32(dib, 8) == 2 && BitConverter.ToInt16(dib, 14) == 32 && BitConverter.ToInt32(dib, 16) == 0
            && dib.Skip(40).Take(4).SequenceEqual(new byte[] { 255, 0, 0, 255 }) && dib.Skip(44).Take(4).SequenceEqual(new byte[] { 255, 255, 255, 0 })
            && dib.Skip(48).Take(4).SequenceEqual(new byte[] { 0, 0, 255, 255 }) && dib.Skip(52).Take(4).SequenceEqual(new byte[] { 0, 255, 0, 255 }));
        bool refused = false;
        try { ClipboardPicture.Dib(3, 3, new byte[4]); } catch (ArgumentException) { refused = true; }
        Check("clipboard picture: pixels that do not match the size are refused", refused);
        List<Annotation> landmarkFeatures = new()
        {
            new Annotation { Kind = AnnotationKind.Point, Name = "Nasion", Start = new double[] { 1, 2, 3 }, Colour = "#ff0000", Note = "midline, \"deepest\"" },
            new Annotation { Kind = AnnotationKind.Distance, Name = "Length", Start = new double[] { 0, 0, 0 }, Stop = new double[] { 1, 0, 0 } },
            new Annotation { Kind = AnnotationKind.Point, Name = "Bregma, top", Start = new double[] { -0.5, 0, 10 } },
        };
        List<Annotation> landmarks = LandmarkExport.PointsOf(landmarkFeatures);
        string[] landmarkRows = LandmarkExport.Csv(landmarks, 2).TrimEnd('\n').Split('\n');
        string[] fcsv = LandmarkExport.Fcsv(landmarks, 2).TrimEnd('\n').Split('\n');
        Check("landmarks: only the points are written; the CSV has a heading, places in millimetres, and quotes what holds a comma or a quote",
            landmarks.Count == 2 && landmarkRows.Length == 3 && landmarkRows[0] == "number,name,x_mm,y_mm,z_mm,colour,note"
            && landmarkRows[1] == "1,Nasion,2,4,6,#ff0000,\"midline, \"\"deepest\"\"\"" && landmarkRows[2].StartsWith("2,\"Bregma, top\",-1,0,20,"));
        Check("landmarks: the Slicer markups file has its three heading lines and one row of 14 fields per point, its commas kept out of the names",
            fcsv.Length == 5 && fcsv[0] == "# Markups fiducial file version = 4.11" && fcsv[1] == "# CoordinateSystem = RAS" && fcsv[2].StartsWith("# columns = id,x,y,z,")
            && fcsv.Skip(3).All(r => r.Split(',').Length == 14) && fcsv[3].StartsWith("vtkMRMLMarkupsFiducialNode_0,2,4,6,0,0,0,1,1,1,0,Nasion,midline; \"deepest\",")
            && fcsv[4].Contains(",Bregma; top,"));

        Check("outline file: hollows and open runs are told apart in both files",
            hollowCsv.Contains("\n2,hollow,1,") && hollowCsv.Contains("\n3,open,3,") && hollowSvg.Split("<path").Length == 2 && hollowSvg.Contains("<polyline class=\"open\""));
        Check("outline file: with nothing cut, the drawing is still a sound file", System.Xml.Linq.XDocument.Parse(SectionExport.Svg(new SectionOutline(), across, 1, new[] { "x" })).Root != null
            && SectionExport.Csv(new SectionOutline(), across, 1) == "line,kind,point,x_mm,y_mm,z_mm,across_mm,up_mm\n");
    }

    private static void ThreePointPlanes()
    {
        static bool Near(double a, double b, double within = 1e-9) => Math.Abs(a - b) <= within;
        static double On(SectionPlane plane, double[] p) => plane.Beyond(p[0], p[1], p[2]);
        double[] a = { 0, 0, 5 }, b = { 10, 0, 5 }, c = { 0, 20, 5 };
        SectionPlane? flat = SectionPlane.Through(a, b, c, new double[] { 0, 0, 1 }, out string problem);
        Check("three points: three spots at one height give the level plane through them, of its own kind",
            flat != null && problem.Length == 0 && flat.Kind == SectionKind.ThreePoints && Near(Math.Abs(flat.Axis[2]), 1) && Near(On(flat, a), 0) && Near(On(flat, b), 0) && Near(On(flat, c), 0));
        Check("three points: the cut face is turned toward the side given as the viewer's",
            flat != null && Near(flat.FaceDirection[2], 1) && !flat.CutsAway(3, 3, 4) && flat.CutsAway(3, 3, 6)
            && SectionPlane.Through(a, b, c, new double[] { 0, 0, -1 }, out _) is { } other && Near(other.FaceDirection[2], -1) && other.CutsAway(3, 3, 4));
        Check("three points: the order they are picked in does not change the plane, only which way its axis points",
            SectionPlane.Through(c, b, a, new double[] { 0, 0, 1 }, out _) is { } reversed && Near(reversed.FaceDirection[2], 1) && Near(On(reversed, a), 0) && !reversed.CutsAway(3, 3, 4));
        double[] p = { 3, -2, 7 }, q = { -4, 9, 1.5 }, r = { 12, 6, -8 };
        SectionPlane? tilted = SectionPlane.Through(p, q, r, null, out _);
        Check("three points: any three spots not on one line give a plane through all three",
            tilted != null && Near(On(tilted, p), 0, 1e-9) && Near(On(tilted, q), 0, 1e-9) && Near(On(tilted, r), 0, 1e-9)
            && Near(tilted.Axis[0] * tilted.Axis[0] + tilted.Axis[1] * tilted.Axis[1] + tilted.Axis[2] * tilted.Axis[2], 1));
        Check("three points: two the same spot settle no plane, and say so",
            SectionPlane.Through(a, a, c, null, out string same) == null && same == SectionPlane.SameSpot
            && SectionPlane.Through(a, b, new double[] { 0, 0, 5 }, null, out string same2) == null && same2 == SectionPlane.SameSpot
            && SectionPlane.Through(a, a, a, null, out string all) == null && all == SectionPlane.SameSpot);
        Check("three points: three on one line settle no plane, and say so",
            SectionPlane.Through(a, b, new double[] { 25, 0, 5 }, null, out string line) == null && line == SectionPlane.OnOneLine);
        Check("three points: so do three almost on one line (the third a hair off it), but not three plainly off it",
            SectionPlane.Through(a, b, new double[] { 5, 0.02, 5 }, null, out string almost) == null && almost == SectionPlane.OnOneLine
            && SectionPlane.Through(a, b, new double[] { 5, 0.2, 5 }, null, out string off) != null && off.Length == 0);
        Check("three points: a spot that is not a number settles nothing",
            SectionPlane.Through(a, b, new[] { double.NaN, 0, 0 }, null, out string nan) == null && nan.Length > 0
            && SectionPlane.Through(new double[] { 1, 2 }, b, c, null, out _) == null);
        Check("three points: its word keeps its kind, and an older reader that does not know the kind takes it as a free plane",
            flat != null && SectionPlane.FromWord(flat.ToWord()) is { Kind: SectionKind.ThreePoints } back && back.Equals(flat)
            && SectionPlane.FromWord("somethingnew;0;0;1;5;near;0") is { Kind: SectionKind.Free });
        Check("three points: it can be moved, flipped, made a slab and a box like any other plane, keeping its kind",
            flat != null && flat.MovedTo(8).Kind == SectionKind.ThreePoints && flat.Flipped().Kind == SectionKind.ThreePoints
            && flat.AsSlab(2).IsSlab && flat.AsSlab(2).AsBox(new double[] { 1, 0, 0 }, 0, 10, 0, 20) is { IsBox: true, Kind: SectionKind.ThreePoints });

        // On a block 10 by 20 by 30, three spots on its sides at one level cut the same outline as the level plane there.
        List<float> points = new();
        List<int> triangles = new();
        AddBox(points, triangles, 0, 0, 0, 10, 20, 30);
        SectionCutter block = new(points.ToArray(), triangles.ToArray());
        SectionPlane? level = SectionPlane.Through(new double[] { 0, 4, 12 }, new double[] { 10, 15, 12 }, new double[] { 6, 20, 12 }, new double[] { 0, 0, 1 }, out _);
        SectionOutline? cut = level == null ? null : block.Cut(level.Axis, level.At);
        Check($"three points: picked on a block's sides at one level, the plane cuts the block's whole level outline (area 200; got {cut?.Area:0.###})",
            cut is { Closed: true, Pieces: 1 } && Near(cut.Area, 200, 1e-6));
        // A slanting plane through a spot on each of three faces that meet at a corner cuts the corner off: a triangle.
        SectionPlane? slant = SectionPlane.Through(new double[] { 4, 0, 26 }, new double[] { 0, 8, 26 }, new double[] { 4, 8, 30 }, null, out _);
        SectionOutline? corner = slant == null ? null : block.Cut(slant.Axis, slant.At);
        double cornerArea = TriangleArea(new double[] { 0, 0, 22 }, new double[] { 8, 0, 30 }, new double[] { 0, 16, 30 });
        Check($"three points: a spot on each of three faces meeting at a corner gives the slanting plane that cuts that corner off ({corner?.Area:0.###} against {cornerArea:0.###})",
            corner is { Closed: true, Pieces: 1 } && Near(corner.Area, cornerArea, 1e-6));
    }

    private static double TriangleArea(double[] a, double[] b, double[] c)
    {
        double[] ab = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, ac = { c[0] - a[0], c[1] - a[1], c[2] - a[2] };
        double x = ab[1] * ac[2] - ab[2] * ac[1], y = ab[2] * ac[0] - ab[0] * ac[2], z = ab[0] * ac[1] - ab[1] * ac[0];
        return Math.Sqrt(x * x + y * y + z * z) / 2;
    }

    private static void SlabsAndBoxes()
    {
        static bool Near(double a, double b, double within = 1e-9) => Math.Abs(a - b) <= within;
        double[] up = { 0, 0, 1 };
        SectionPlane slab = SectionPlane.Of(SectionKind.Transverse, up, 15, false, 5)!;
        Check("slab: a plane with a thickness keeps only that much behind it",
            slab.IsSlab && !slab.IsBox && !slab.CutsAway(5, 10, 12) && slab.CutsAway(5, 10, 16) && slab.CutsAway(5, 10, 9) && slab.AlongAxis == (10, 15));
        SectionPlane flipped = slab.Flipped();
        Check("slab: flipped, it keeps the same part, its other face now the cut face",
            flipped.KeepBeyond && Near(flipped.At, 10) && !flipped.CutsAway(5, 10, 12) && flipped.CutsAway(5, 10, 16) && flipped.CutsAway(5, 10, 9) && flipped.Flipped().Equals(slab));
        Check("slab: a plane alone flips to the other side, as before",
            SectionPlane.Of(SectionKind.Transverse, up, 15)!.Flipped() is { KeepBeyond: true, At: 15 } f && f.CutsAway(5, 10, 12) && !f.CutsAway(5, 10, 16));
        SectionPlane box = slab.AsBox(new double[] { 1, 0, 1 }, 2, 8, 15, 5)!;
        Check("box: its direction across is turned square to the plane's, and the third direction is square to both",
            box.IsBox && Same(box.Across!, new double[] { 1, 0, 0 }) && Same(box.Up, new double[] { 0, 1, 0 }) && box.UpLow == 5 && box.UpHigh == 15);
        Check("box: only what is inside it is kept",
            !box.CutsAway(5, 10, 12) && box.CutsAway(1, 10, 12) && box.CutsAway(9, 10, 12) && box.CutsAway(5, 4, 12) && box.CutsAway(5, 16, 12) && box.CutsAway(5, 10, 16) && box.CutsAway(5, 10, 9));
        Check("box: how far a point lies outside it", Near(box.Outside(9, 10, 12), 1) && Near(box.Outside(5, 10, 12), -2) && Near(box.Outside(5, 18, 12), 3));
        Check("box: flipped, it keeps the same part", box.Flipped() is { IsBox: true } fb && !fb.CutsAway(5, 10, 12) && fb.CutsAway(1, 10, 12) && fb.CutsAway(5, 10, 9) && fb.Flipped().Equals(box));
        Check("box: a box has to be a slab, have a direction across and some width; else none or the slab",
            SectionPlane.Of(SectionKind.Transverse, up, 15)!.AsBox(new double[] { 1, 0, 0 }, 0, 1, 0, 1) == null
            && !slab.AsBox(new double[] { 0, 0, 2 }, 0, 1, 0, 1)!.IsBox && !slab.AsBox(new double[] { 1, 0, 0 }, 3, 3, 0, 1)!.IsBox
            && slab.AsBox(new double[] { 1, 0, 0 }, 8, 2, 1, 0) is { IsBox: true, AcrossLow: 2, AcrossHigh: 8, UpLow: 0, UpHigh: 1 });
        Check("box: back to a slab, and to the plane alone",
            box.AsSlab(5).Equals(slab) && box.WithThickness(7) is { IsBox: true, Thickness: 7 } && box.AsPlane().Equals(SectionPlane.Of(SectionKind.Transverse, up, 15)) && slab.WithThickness(0).Thickness == 0);
        string word = box.ToWord();
        Check($"box: kept in a bookmark's word and read back the same ({word})", word.Contains(";box;") && SectionPlane.FromWord(word) is { } read && read.Equals(box) && SectionPlane.Kept(word) == word);
        Check("box: a slab's word has no box in it, and a box whose sides cannot be read is read as its slab",
            !slab.ToWord().Contains("box") && SectionPlane.FromWord(slab.ToWord())!.Equals(slab)
            && SectionPlane.FromWord(word.Replace(";box;1;", ";box;one;")) is { IsBox: false, Thickness: 5 });
        Check("box: a box and its slab are not the same, and have different hashes", !box.Equals(slab) && box.GetHashCode() != slab.GetHashCode());

        // Two ends, kept outside (2026-12-10): what lies between the ends is the part left undrawn.
        SectionPlane outside = slab.KeepingOutside(true), boxOutside = box.KeepingOutside(true);
        Check("two ends, kept outside: between the ends is cut away and both sides of them are kept; a plane alone has no outside",
            outside.KeepsOutside && outside.CutsAway(0, 0, 12) && !outside.CutsAway(0, 0, 16) && !outside.CutsAway(0, 0, 9)
            && !slab.CutsAway(0, 0, 12) && slab.CutsAway(0, 0, 16) && slab.CutsAway(0, 0, 9)
            && !SectionPlane.Of(SectionKind.Transverse, up, 15)!.KeepingOutside(true).KeepsOutside && !outside.AsPlane().KeepsOutside);
        Check("two ends, kept outside: a box kept outside leaves only the box undrawn",
            boxOutside.CutsAway(5, 10, 12) && !boxOutside.CutsAway(1, 10, 12) && !boxOutside.CutsAway(5, 10, 9) && boxOutside.IsBox);
        Check($"two ends, kept outside: kept in its word and read back the same ({outside.ToWord()}); between and outside are not the same; flipping, a new thickness and a box keep it",
            outside.ToWord().EndsWith(";outside") && SectionPlane.FromWord(outside.ToWord()) is { KeepsOutside: true } readOutside && readOutside.Equals(outside)
            && SectionPlane.FromWord(boxOutside.ToWord()) is { KeepsOutside: true, IsBox: true } readBox && readBox.Equals(boxOutside)
            && !slab.ToWord().Contains("outside") && !outside.Equals(slab) && outside.KeepingOutside(false).Equals(slab)
            && outside.Flipped().KeepsOutside && outside.WithThickness(7).KeepsOutside && outside.AsBox(new double[] { 1, 0, 0 }, 2, 8, 0, 1) is { KeepsOutside: true, IsBox: true });

        List<SectionFace> none = SectionFace.Of(SectionPlane.Of(SectionKind.Transverse, up, 15)!), two = SectionFace.Of(slab), six = SectionFace.Of(box);
        Check("faces: a plane alone has none; a slab its cut face and its far face, open at the sides",
            none.Count == 0 && two.Count == 2 && Same(two[0].Normal, up) && Near(two[0].At, 15) && Same(two[1].Normal, new double[] { 0, 0, -1 }) && Near(two[1].At, -10) && !two[0].Bounded);
        Check("faces: flipped, the slab's cut face is the other one",
            SectionFace.Of(flipped) is { Count: 2 } ff && Same(ff[0].Normal, new double[] { 0, 0, -1 }) && Near(ff[0].At, -10) && Same(ff[1].Normal, up) && Near(ff[1].At, 15));
        Check("faces: a box has six, each bounded by the others, each lying on the box",
            six.Count == 6 && six.All(f => f.Bounded) && Near(six[2].At, 8) && Near(six[3].At, -2) && Near(six[4].At, 15) && Near(six[5].At, -5)
            && Near(six[2].ULow, 10) && Near(six[2].UHigh, 15) && Near(six[0].ULow, 2) && Near(six[0].VHigh, 15)
            && six.All(f => Near(box.Outside(f.Normal[0] * f.At + f.U[0] * (f.ULow + f.UHigh) / 2 + f.V[0] * (f.VLow + f.VHigh) / 2,
                f.Normal[1] * f.At + f.U[1] * (f.ULow + f.UHigh) / 2 + f.V[1] * (f.VLow + f.VHigh) / 2,
                f.Normal[2] * f.At + f.U[2] * (f.ULow + f.UHigh) / 2 + f.V[2] * (f.VLow + f.VHigh) / 2), 0, 1e-9)));

        // The picture of a face: where it lies in bone.
        List<float> p = new();
        List<int> t = new();
        AddBox(p, t, 0, 0, 0, 10, 20, 30);
        SectionOutline cut = new SectionCutter(p.ToArray(), t.ToArray()).Cut(up, 12);
        List<double[]> flat = SectionMask.Flat(cut, new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 });
        byte[] cells = SectionMask.Fill(flat, -5, 15, -5, 25, 40, 60);
        Check($"mask: a 10 by 20 block, in cells half a unit across, fills 800 of them ({cells.Count(c => c == 255)})",
            flat.Count == 1 && cells.Length == 2400 && cells.Count(c => c == 255) == 800 && cells.All(c => c is 0 or 255)
            && cells[30 * 40 + 20] == 255 && cells[0] == 0 && cells[(5 * 2 + 10) * 40 + 9] == 0 && cells[(5 * 2 + 10) * 40 + 10] == 255);
        Check("mask: its reach is the block's", SectionMask.Reach(flat) is var r && Near(r.XLow, 0) && Near(r.XHigh, 10) && Near(r.YLow, 0) && Near(r.YHigh, 20));
        List<double[]> ring = new() { new double[] { 0, 0, 10, 0, 10, 10, 0, 10 }, new double[] { 3, 3, 3, 7, 7, 7, 7, 3 } };
        byte[] ringCells = SectionMask.Fill(ring, 0, 10, 0, 10, 20, 20);
        Check($"mask: a hollow is left empty (84 of 100 filled: {ringCells.Count(c => c == 255) / 4.0})",
            ringCells.Count(c => c == 255) == 336 && SectionMask.Inside(ring, 1, 1) && !SectionMask.Inside(ring, 5, 5) && !SectionMask.Inside(ring, 11, 5));
        Check("mask: a stretch with no width, or nothing to fill, gives empty cells",
            SectionMask.Fill(ring, 3, 3, 0, 10, 4, 4).All(c => c == 0) && SectionMask.Fill(new List<double[]>(), 0, 1, 0, 1, 4, 4).All(c => c == 0) && SectionMask.Fill(ring, 0, 10, 0, 10, 0, 5).Length == 0
            && double.IsNaN(SectionMask.Reach(new List<double[]>()).XLow));
    }

    private static void Sections()
    {
        static bool Near(double a, double b, double within = 1e-6) => Math.Abs(a - b) <= within;
        double[] up = { 0, 0, 1 };

        // A block 10 by 20 by 30.
        List<float> p = new();
        List<int> t = new();
        AddBox(p, t, 0, 0, 0, 10, 20, 30);
        SectionCutter block = new(p.ToArray(), t.ToArray());
        Check("section: corners at the same place are one point (8 for a block whose faces each have their own)", block.PointCount == 8 && block.TriangleCount == 12);
        SectionOutline across = block.Cut(up, 15);
        Check("section: a plane across a block cuts one closed outline", across.Closed && across.Loops.Count == 1 && across.Pieces == 1 && across.Hollows == 0);
        Check($"section: its length round and its area are the block's (60 and 200; got {across.Perimeter:0.###} and {across.Area:0.###})",
            Near(across.Perimeter, 60) && Near(across.Area, 200) && Near(across.TotalArea, 200) && Near(across.HollowArea, 0));
        Check($"section: greatest breadth is the diagonal, least is the short side ({across.GreatestBreadth:0.###} and {across.LeastBreadth:0.###})",
            Near(across.GreatestBreadth, Math.Sqrt(500)) && Near(across.LeastBreadth, 10));
        Check("section: the middle of the area is the middle of the block at that level", Same(across.Centroid, new double[] { 5, 10, 15 }));
        Check($"section: second moments of a 10 by 20 rectangle (6666.67 and 1666.67; got {across.GreatestMoment:0.##} and {across.LeastMoment:0.##})",
            Near(across.GreatestMoment, 10 * 20.0 * 20 * 20 / 12, 1e-6) && Near(across.LeastMoment, 20 * 10.0 * 10 * 10 / 12, 1e-6));
        Check("section: the block resists bending most about its short direction (the x axis here)",
            Near(Math.Abs(across.GreatestMomentAxis[0]), 1) && Near(across.GreatestMomentAxis[1], 0) && Near(across.GreatestMomentAxis[2], 0));
        Check("section: every point of the outline lies on the plane", across.Loops.All(l => Enumerable.Range(0, l.PointCount).All(i => Near(l.Points[i * 3 + 2], 15))));
        Check("section: a plane that misses the block cuts nothing", block.Cut(up, 31).Empty && block.Cut(up, -1).Empty && !block.Cut(up, 31).Closed);
        // Points exactly on the plane count as beyond it: on the block's near end the plane has nothing before it, on its far end the whole block.
        Check("section: a plane lying exactly on an end face gives nothing or that face's whole outline, never a broken line",
            block.Cut(up, 0).Empty && block.Cut(up, 30).Closed && Near(block.Cut(up, 30).Area, 200));
        SectionOutline justIn = block.Cut(up, 1e-7);
        Check("section: a hair inside the face it cuts the whole outline", justIn.Closed && Near(justIn.Area, 200, 1e-3));

        // A plane through corners and along the diagonals of faces: every point it meets is exactly on it.
        double root = Math.Sqrt(0.5);
        SectionOutline diagonal = block.Cut(new[] { root, -root, 0 }, 0);
        Check($"section: a plane exactly through corners still closes (area {diagonal.Area:0.###}, expected {Math.Sqrt(200) * 30:0.###})",
            diagonal.Closed && diagonal.Pieces == 1 && Near(diagonal.Area, Math.Sqrt(200) * 30, 1e-6) && Near(diagonal.Perimeter, 2 * (Math.Sqrt(200) + 30), 1e-6));
        SectionOutline tilted = block.Cut(new[] { 0, Math.Sin(0.3), Math.Cos(0.3) }, 14);
        Check("section: a tilted plane cuts a longer outline of the same width", tilted.Closed && Near(tilted.Area, 200 / Math.Cos(0.3), 1e-6) && Near(tilted.LeastBreadth, 10, 1e-6));

        (double low, double high) = block.Extent(up);
        Check("section: how far the model reaches along a direction", Near(low, 0) && Near(high, 30) && Near(block.Extent(new double[] { 1, 0, 0 }).High, 10));
        double[] longWay = block.LongAxis();
        Check("section: the longest direction of the block is found, and points the same way each time", Same(longWay, up));
        Check("section: the middle of the points", Same(block.Middle, new double[] { 5, 10, 15 }));

        // A block with a hollow inside: bone round a cavity.
        AddBox(p, t, 2, 2, 5, 8, 12, 25);
        SectionCutter hollow = new(p.ToArray(), t.ToArray());
        SectionOutline ring = hollow.Cut(up, 15);
        Check("section: a hollow is a loop inside the outer one", ring.Closed && ring.Loops.Count == 2 && ring.Pieces == 1 && ring.Hollows == 1
            && ring.Loops[0].Depth == 0 && ring.Loops[1].Depth == 1);
        Check($"section: bone area is the total less the hollow (200 - 60 = 140; got {ring.Area:0.###}), with both lengths round",
            Near(ring.Area, 140) && Near(ring.TotalArea, 200) && Near(ring.HollowArea, 60) && Near(ring.Perimeter, 60) && Near(ring.InnerPerimeter, 32));
        Check("section: breadths are taken across the outside", Near(ring.GreatestBreadth, Math.Sqrt(500)) && Near(ring.LeastBreadth, 10));
        // Outer 10 by 20 about its middle (5,10); the hollow 6 by 10 about (5,7), three off the middle in y.
        double hollowAboutX = 6 * 10.0 * 10 * 10 / 12, outerAboutX = 10 * 20.0 * 20 * 20 / 12;
        double middleY = (200 * 10.0 - 60 * 7.0) / 140;
        double aboutX = outerAboutX + 200 * (10 - middleY) * (10 - middleY) - hollowAboutX - 60 * (7 - middleY) * (7 - middleY);
        Check($"section: the hollow is taken off the second moments, and moves the middle ({ring.GreatestMoment:0.##}, expected {aboutX:0.##})",
            Near(ring.GreatestMoment, aboutX, 1e-6) && Near(ring.Centroid[1], middleY, 1e-9) && Near(ring.Centroid[0], 5, 1e-9));
        Check("section: above the hollow the block is solid again", hollow.Cut(up, 27).Hollows == 0 && Near(hollow.Cut(up, 27).Area, 200));

        // Two blocks side by side: two pieces.
        List<float> p2 = new();
        List<int> t2 = new();
        AddBox(p2, t2, 0, 0, 0, 10, 20, 30);
        AddBox(p2, t2, 20, 0, 0, 24, 4, 30);
        SectionOutline two = new SectionCutter(p2.ToArray(), t2.ToArray()).Cut(up, 10);
        Check("section: two bones side by side are two pieces, measured together, with breadths from the larger",
            two.Closed && two.Pieces == 2 && Near(two.Area, 216) && Near(two.Perimeter, 76) && Near(two.LeastBreadth, 10) && two.Loops[0].Area > two.Loops[1].Area);

        // A round rod of radius 5: the figures of a circle, as nearly as 720 sides give them.
        List<float> rp = new();
        List<int> rt = new();
        AddRod(rp, rt, 5, -40, 60, 720);
        SectionCutter rod = new(rp.ToArray(), rt.ToArray());
        SectionOutline circle = rod.Cut(up, 3.3);
        Check($"section: a round shaft gives a circle's figures (round {circle.Perimeter:0.####}, area {circle.Area:0.####}, breadths {circle.GreatestBreadth:0.####} and {circle.LeastBreadth:0.####})",
            circle.Closed && Near(circle.Perimeter, 2 * Math.PI * 5, 1e-3) && Near(circle.Area, Math.PI * 25, 1e-3) && Near(circle.GreatestBreadth, 10, 1e-3) && Near(circle.LeastBreadth, 10, 1e-3));
        Check($"section: and a circle's second moment both ways (pi r^4 / 4 = {Math.PI * 625 / 4:0.###}; got {circle.GreatestMoment:0.###} and {circle.LeastMoment:0.###})",
            Near(circle.GreatestMoment, Math.PI * 625 / 4, 0.02) && Near(circle.LeastMoment, Math.PI * 625 / 4, 0.02));
        Check("section: the rod's long direction is its shaft", Same(rod.LongAxis(), up));
        SectionOutline lengthwise = rod.Cut(new double[] { 1, 0, 0 }, 0);
        Check($"section: cut lengthwise through its middle, the rod is a 10 by 100 rectangle (area {lengthwise.Area:0.###})",
            lengthwise.Closed && lengthwise.Pieces == 1 && Near(lengthwise.Area, 1000, 1e-6) && Near(lengthwise.LeastBreadth, 10, 1e-6));

        // A sheet with nothing behind it: a scan of one face only. The plane cuts a line that does not close.
        (float[] sp, int[] si) = Sheet(10);
        SectionOutline open = new SectionCutter(sp, si).Cut(new double[] { 1, 0, 0 }, 4.5);
        Check($"section: an open surface gives an open line, with its length and no area (length {open.LineLength:0.###})",
            !open.Closed && open.Loops.Count == 1 && !open.Loops[0].Closed && Near(open.LineLength, 10) && open.Area == 0 && open.Pieces == 0 && open.Perimeter == 0);
        Check("section: an empty model cuts nothing", new SectionCutter(Array.Empty<float>(), Array.Empty<int>()).Cut(up, 0).Empty);

        // Figures where only some of the lines close: given for those that do, and said so.
        LengthUnit unitBefore = Measure.Unit;
        double scaleBefore = Measure.ModelScale;
        bool unconfirmedBefore = Measure.ScaleUnconfirmed;
        Measure.Unit = LengthUnit.Millimetres; Measure.ModelScale = 1; Measure.ScaleUnconfirmed = false;
        Check("section: every line closed is not partly closed, and counts no open line", !across.PartlyClosed && across.OpenRuns == 0 && across.OpenLength == 0);
        Check("section: no line closed is not partly closed either", !open.PartlyClosed && open.OpenRuns == 1 && Near(open.OpenLength, 10));
        // A block beside a sheet with nothing behind it: one line closes and one does not.
        List<float> mp = new();
        List<int> mt = new();
        AddBox(mp, mt, 0, 0, 0, 10, 20, 30);
        int sheetFirst = mp.Count / 3;
        for (int i = 0; i < sp.Length; i += 3) { mp.Add(sp[i] + 20); mp.Add(sp[i + 1]); mp.Add(sp[i + 2]); }
        foreach (int i in si) mt.Add(sheetFirst + i);
        double[] alongY = { 0, 1, 0 };
        SectionOutline mixed = new SectionCutter(mp.ToArray(), mt.ToArray()).Cut(alongY, 4.5);
        Check($"section: a closed block beside an open sheet gives the block's figures and counts the open line (area {mixed.Area:0.###}, round {mixed.Perimeter:0.###}, open {mixed.OpenLength:0.###} of {mixed.LineLength:0.###})",
            !mixed.Closed && mixed.PartlyClosed && mixed.OpenRuns == 1 && mixed.Pieces == 1 && mixed.Hollows == 0 && Near(mixed.Area, 300) && Near(mixed.Perimeter, 80)
            && Near(mixed.OpenLength, 10) && Near(mixed.LineLength, 90) && Near(mixed.GreatestBreadth, Math.Sqrt(1000)) && Near(mixed.LeastBreadth, 10));
        Check("section: closed outlines come first in the list, open lines after", mixed.Loops.Count == 2 && mixed.Loops[0].Closed && !mixed.Loops[1].Closed);
        List<string> mixedLines = SectionFigures.Lines(mixed);
        Check($"section: its figures are given under a warning that one line does not close ({string.Join(" | ", mixedLines)})",
            mixedLines[0] == "1 line does not close: the scan's surface" && mixedLines.Contains("closed outlines only; where a line is")
            && mixedLines.Contains("Open lines: " + Measure.Show(10) + " of " + Measure.Show(90) + " cut") && mixedLines.Contains("Area of bone: " + Measure.ShowArea(300)) && mixedLines.Contains("Round the outside: " + Measure.Show(80))
            && !mixedLines.Any(l => l.Contains("no area")));
        // Two sheets beside the block: the warning counts both.
        int secondFirst = mp.Count / 3;
        for (int i = 0; i < sp.Length; i += 3) { mp.Add(sp[i] + 40); mp.Add(sp[i + 1]); mp.Add(sp[i + 2]); }
        foreach (int i in si) mt.Add(secondFirst + i);
        SectionOutline twoOpen = new SectionCutter(mp.ToArray(), mt.ToArray()).Cut(alongY, 4.5);
        Check("section: two open lines are counted as two", twoOpen.PartlyClosed && twoOpen.OpenRuns == 2 && Near(twoOpen.OpenLength, 20) && Near(twoOpen.Area, 300)
            && SectionFigures.Lines(twoOpen)[0] == "2 lines do not close: the scan's surface");
        // A block with its top face missing: across it the line still closes; through the gap none does, and no area is given.
        List<float> lp = new();
        List<int> lt = new();
        AddBox(lp, lt, 0, 0, 0, 10, 20, 30);
        lt.RemoveRange(6, 6);
        SectionCutter lidless = new(lp.ToArray(), lt.ToArray());
        SectionOutline belowGap = lidless.Cut(up, 15), throughGap = lidless.Cut(new double[] { 1, 0, 0 }, 5);
        Check("section: a block with a face missing still gives a closed outline where the plane misses the gap", belowGap.Closed && !belowGap.PartlyClosed && Near(belowGap.Area, 200));
        List<string> gapLines = SectionFigures.Lines(throughGap);
        Check($"section: through the gap no line closes, so the length of line and no area, in the words used before ({string.Join(" | ", gapLines)})",
            !throughGap.Closed && !throughGap.PartlyClosed && throughGap.OpenRuns == 1 && throughGap.Pieces == 0 && throughGap.Area == 0 && Near(throughGap.LineLength, 80)
            && gapLines.SequenceEqual(new[] { "The scan's surface is open here:", "the outline does not close, so no area", "Line cut: " + Measure.Show(80) }));
        // The limit the warning speaks of: a closed hollow inside a piece whose own line is open is counted as bone.
        AddBox(lp, lt, 3, 5, 5, 7, 15, 25);
        SectionOutline hollowInOpen = new SectionCutter(lp.ToArray(), lt.ToArray()).Cut(new double[] { 1, 0, 0 }, 5);
        Check($"section: a closed hollow inside an open outline is counted as bone, which the warning says (area {hollowInOpen.Area:0.###})",
            hollowInOpen.PartlyClosed && hollowInOpen.OpenRuns == 1 && hollowInOpen.Pieces == 1 && hollowInOpen.Hollows == 0 && Near(hollowInOpen.Area, 200)
            && SectionFigures.Lines(hollowInOpen).Contains("open, a hollow can be counted as bone."));
        Check("section: figures where every line closes carry no warning, and the plane that misses says so",
            !SectionFigures.Lines(across).Any(l => l.Contains("close")) && SectionFigures.Lines(across)[0] == "Round the outside: " + Measure.Show(60)
            && SectionFigures.Lines(block.Cut(up, 31)).SequenceEqual(new[] { "The plane does not meet the scan here" }));
        Check($"section: a second moment is shown in the unit ({SectionFigures.Fourth(2000)}, {SectionFigures.Fourth(12.5)})",
            SectionFigures.Fourth(2000) == "2,000 mm\u2074" && SectionFigures.Fourth(12.5) == "12.5 mm\u2074");
        Measure.Unit = unitBefore; Measure.ModelScale = scaleBefore; Measure.ScaleUnconfirmed = unconfirmedBefore;

        // ---- A section kept as a feature of the scan: the plane is kept, the outline is cut from the scan each time.
        List<float> solidPoints = new();
        List<int> solidCorners = new();
        AddBox(solidPoints, solidCorners, 0, 0, 0, 10, 20, 30);
        SurfaceGraph blockSurface = new(solidPoints.ToArray(), solidCorners.ToArray());
        SectionOutline fromSurface = SectionCutter.Of(blockSurface).Cut(up, 15);
        Check("section feature: a cutter made from the surface prepared for features cuts the same outline as one made from the scan",
            fromSurface.Closed && fromSurface.Pieces == 1 && Near(fromSurface.Area, 200) && Near(fromSurface.Perimeter, 60));
        Check("section feature: the middle of a closed outline is the middle of its area; of an open line, the mean of its points",
            Same(across.Middle(), new double[] { 5, 10, 15 }) && Near(open.Middle()[0], 4.5) && Near(open.Middle()[2], 0) && new SectionOutline().Middle().All(v => v == 0));
        string midshaftWord = SectionPlane.Of(SectionKind.Transverse, up, 15)!.ToWord();
        Annotation keptSection = new() { Id = "s1", Kind = AnnotationKind.Section, Name = "Midshaft", Colour = "#3fb6ff", Section = midshaftWord, Start = across.Middle(), Study = false };
        ModelSettings withSection = new();
        withSection.Annotations.Add(keptSection);
        ModelSettings readBack = ModelSettingsStore.FromText(ModelSettingsStore.ToText(withSection));
        Check("section feature: it is saved with the scan's settings and read back, its plane as it was",
            readBack.Annotations.Count == 1 && readBack.Annotations[0].Kind == AnnotationKind.Section && readBack.Annotations[0].Section == midshaftWord
            && SectionPlane.FromWord(readBack.Annotations[0].Section) is { At: 15 } && ModelSettingsStore.Problems(readBack).Count == 0);
        readBack.Annotations[0].Section = "not a plane";
        Check("section feature: one whose plane cannot be read is reported, not drawn as something else", ModelSettingsStore.Problems(readBack).Any(problem => problem.Contains("Midshaft")));
        ModelSettings older = ModelSettingsStore.FromText("{\"annotations\":[{\"id\":\"a1\",\"kind\":\"point\",\"name\":\"Old point\",\"start\":[1,2,3]}]}");
        Check("section feature: settings saved before sections could be kept still read, with no plane on their features", older.Annotations.Count == 1 && older.Annotations[0].Section == "" && older.Annotations[0].Kind == AnnotationKind.Point);
        string sectionFolder = Path.Combine(Path.GetTempPath(), "bones-section-feature-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sectionFolder);
        try
        {
            Bones.Core.Import.ScanMesh blockMesh = new() { Positions = solidPoints.ToArray(), Indices = solidCorners.ToArray() };
            Bones.Core.Import.MeshOps.ComputeNormals(blockMesh);
            string blockFile = Path.Combine(sectionFolder, "display.glb");
            Bones.Core.Import.GlbWriter.Write(blockFile, blockMesh, "block");
            Bones.Core.Import.ScanMesh blockBefore = Bones.Core.Import.ScanReader.Read(blockFile);
            GlbAnnotations.Write(blockFile, new List<Annotation> { keptSection }, blockSurface, 18.0);
            string sectionData = GlbAnnotations.DataIn(blockFile).FirstOrDefault() ?? "";
            Check($"section feature: in the model file it is named, with its plane and the outline's figures as data ({sectionData})",
                GlbAnnotations.NamesIn(blockFile).SequenceEqual(new[] { "Midshaft" }) && sectionData.Contains("\"kind\":\"section\"") && sectionData.Contains("\"plane_distance\":15")
                && sectionData.Contains("\"plane_direction\":[0,0,1]") && sectionData.Contains("\"area\":200") && sectionData.Contains("\"perimeter\":60") && sectionData.Contains("\"outline_closed\":true")
                && !sectionData.Contains("open_lines") && !sectionData.Contains("hollow"));
            Bones.Core.Import.ScanMesh blockAfter = Bones.Core.Import.ScanReader.Read(blockFile);
            Check("section feature: the outline is written beside the scan as lines, and the scan itself is unchanged",
                blockAfter.Positions.SequenceEqual(blockBefore.Positions) && blockAfter.Indices.SequenceEqual(blockBefore.Indices) && new FileInfo(blockFile).Length > 0
                && GlbAnnotations.StampIn(blockFile) == GlbAnnotations.StampOf(new List<Annotation> { keptSection }));
            GlbAnnotations.Write(blockFile, new List<Annotation> { keptSection }, null, 18.0);
            string withoutSurface = GlbAnnotations.DataIn(blockFile).FirstOrDefault() ?? "";
            Check("section feature: without the scan's surface the plane is still written, and no figure is made up", withoutSurface.Contains("\"plane_distance\":15") && !withoutSurface.Contains("\"area\""));
            Annotation missing = new() { Id = "s2", Kind = AnnotationKind.Section, Name = "Above the block", Section = SectionPlane.Of(SectionKind.Transverse, up, 40)!.ToWord() };
            GlbAnnotations.Write(blockFile, new List<Annotation> { missing }, blockSurface, 18.0);
            Check("section feature: a plane that misses the scan is written as a mark with its plane, and no figures", GlbAnnotations.NamesIn(blockFile).Count == 1 && !(GlbAnnotations.DataIn(blockFile).FirstOrDefault() ?? "").Contains("line_cut"));
        }
        finally
        {
            Directory.Delete(sectionFolder, recursive: true);
        }

        // The plane itself: which side is kept, flipping, a slab, and its word for a bookmark.
        SectionPlane plane = SectionPlane.Of(SectionKind.Transverse, new double[] { 0, 0, 2 }, 15)!;
        Check("section plane: its direction is made one long", Same(plane.Axis, up) && plane.Kind == SectionKind.Transverse);
        Check("section plane: the near side is kept and the far side cut away", !plane.CutsAway(0, 0, 14.9) && plane.CutsAway(0, 0, 15.1) && Same(plane.FaceDirection, up));
        SectionPlane flipped = plane.Flipped();
        Check("section plane: flipped, it keeps the other side, at the same place", flipped.CutsAway(0, 0, 14.9) && !flipped.CutsAway(0, 0, 15.1) && flipped.At == 15
            && Same(flipped.FaceDirection, new double[] { 0, 0, -1 }) && flipped.Flipped().Equals(plane));
        SectionPlane slab = plane with { Thickness = 4 };
        Check("section plane: a slab keeps only its thickness, and flipped it keeps the same part from its other face", !slab.CutsAway(0, 0, 12) && slab.CutsAway(0, 0, 10.9) && slab.CutsAway(0, 0, 15.1)
            && !slab.Flipped().CutsAway(0, 0, 12) && slab.Flipped().CutsAway(0, 0, 10.9) && slab.Flipped().CutsAway(0, 0, 15.1) && slab.Flipped().At == 11);
        Check("section plane: the outline does not depend on the side kept", Near(block.Cut(flipped).Area, 200) && Near(block.Cut(slab).Area, 200));
        SectionPlane odd = SectionPlane.Of(SectionKind.FacingView, new[] { 0.123456789012345, -0.7, 0.31 }, -3.0000000001, true, 2.5)!;
        Check("section plane: its word reads back exactly", SectionPlane.FromWord(odd.ToWord())!.Equals(odd) && SectionPlane.FromWord(plane.ToWord())!.Equals(plane)
            && plane.ToWord() == "transverse;0;0;1;15;near;0");
        Check("section plane: a word that is not a plane gives none", SectionPlane.FromWord("") == null && SectionPlane.FromWord("transverse;0;0;0;15;near;0") == null
            && SectionPlane.FromWord("transverse;a;0;1;15;near;0") == null && SectionPlane.FromWord("transverse;0;0;1;15;sideways;0") == null && SectionPlane.FromWord("transverse;0;0;1") == null
            && SectionPlane.Kept("nonsense") == "" && SectionPlane.Kept(null) == "");
        Check("section plane: a kind this version does not know is read as a free plane", SectionPlane.FromWord("oblique;0;0;1;15;near;0")!.Kind == SectionKind.Free);
        Check("section plane: no plane without a direction", SectionPlane.Of(SectionKind.Free, new double[] { 0, 0, 0 }, 1) == null && SectionPlane.Of(SectionKind.Free, new[] { double.NaN, 0, 1 }, 1) == null);
    }

    private static bool Throws(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return true; }
        return false;
    }
}
