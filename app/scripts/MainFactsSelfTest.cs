// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Ui;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of the Facts part of the right edge (Stage 10, piece 10c;
/// S7-facts, S7-bone): the part and its place, "None yet" while there are no
/// facts, a landmark's facts when its mark is chosen (the collection's by
/// kind, the key of an attachment, the sources' line), one's own added,
/// changed and removed in the window Add a fact (kept in a file of their
/// own), a mark that is no landmark, the bone's facts with no mark chosen,
/// and the ⋯ menu with Sources of the facts; then, in author mode (10c-2,
/// S7-write), the collection's facts written: AUTHOR MODE on the title
/// line, + Add a fact to the collection…, the window with its source needed,
/// where it is drawn and who checked it, Change… and a right-click on a
/// fact, and Remove asked once. Run in the model part on the made-up ball
/// filed as the sternum. The collection's facts are put in memory only, or
/// written into a scratch facts file in a temporary folder, never into the
/// pack, and one's own into a file there too; all is put back at the end.
/// </summary>
public partial class Main
{
    private async Task FactsSelfTest(System.Action<string, bool> Check)
    {
        if (_subject == null || _pack == null || _modelPanel.Model is not { } model) return;
        // The student's Facts first: author mode's comes at the end (10c-2).
        bool? authoringBefore = _authoringOverride;
        string? collectionFileBefore = _collectionFactsFileOverride;
        _authoringOverride = false;
        _rightDock.Collapsed = false;
        _factsPart.Open = true;
        _modelPanel.Select("");
        ScrollContainer partsScroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        RefreshFacts();
        await Frames(2);
        partsScroll.EnsureControlVisible(_factsPart);
        await Frames(2);

        IReadOnlyList<Fact> packFacts = _pack.Facts;
        FactsFile ownBefore = _ownFacts;
        string? overrideBefore = _ownFactsFileOverride;
        string folder = Path.Combine(Path.GetTempPath(), "bones-selftest-facts-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        _ownFactsFileOverride = Path.Combine(folder, FactsFile.OwnFileName);
        _ownFacts = new FactsFile { Own = true };
        string stem = ContentPack.StemOf(model.Bone);
        string boneName = FactLookup.BoneNameOfStem(_pack, stem);
        Annotation? mark = _modelPanel.AllAnnotations().FirstOrDefault(a => LandmarkChecklist.MarkingKinds.Contains(a.Kind));
        string nameBefore = mark?.Name ?? "";
        bool studyBefore = mark?.Study ?? false;
        T? In<T>(string name) where T : class => _factsBody.FindChild(name, true, false) as T;
        // For the pictures: the parts scrolled so that Facts' heading is at the top.
        async Task FactsInView()
        {
            await Frames(1);
            partsScroll.ScrollVertical = (int)_factsPart.Position.Y;
            await Frames(2);
        }
        List<string> Headings() => _factsBody.GetChildren().OfType<Label>().Where(l => l.Name.ToString().StartsWith("Heading_")).Select(l => l.Text).ToList();
        List<string> Lines() => _factsBody.GetChildren().OfType<Control>().Where(c => c.Name.ToString().StartsWith("CollectionLine")).Select(c => (c.FindChild("Words", false, false) as Label)?.Text ?? "").ToList();
        try
        {
            // ---- The part (S7-facts).
            List<string> order = RightPartsInOrder();
            Check($"facts: a part of the right edge after the landmark checklist, open as the app first starts, NEW beside its name and its menu (⋯) at the end ({string.Join(",", order)})",
                order.IndexOf("facts") == order.IndexOf("checklist") + 1 && RightPartsOpenAtStart.Contains("facts") && _factsPart.Title == "Facts"
                && _factsPart.Heading.GetParent().FindChild("New", false, false) is Label { Text: "NEW" } tag && tag.GetIndex() == _factsPart.Heading.GetIndex() + 1
                && _factsMenuButton.Text == "⋯" && _factsMenuButton.TooltipText.Length > 0 && _factsMenuButton.GetIndex() == _factsMenuButton.GetParent().GetChildCount() - 1
                && _factsPart.Tip.Length > 0);

            // ---- None yet: the collection has none, and the person none.
            Check($"facts: with no mark chosen and no facts, the bone's name, \"no mark chosen\", FROM THE COLLECTION \"None yet\" saying the team writes them, YOURS \"None yet.\", + Add a fact… and Learn this bone; folded, \"none yet\" ({In<Label>("FactsTitle")?.Text}; \"{In<Label>("CollectionNone")?.Text}\")",
                _pack.Facts.Count == 0 && In<Label>("FactsTitle")?.Text == boneName && (In<Label>("FactsAbout")?.Text.Contains("no mark chosen") ?? false)
                && In<Label>("FromTheCollection") != null && In<Label>("CollectionNone")?.Text == "None yet. The team writes the collection's facts in author mode, each with its source."
                && In<Label>("YoursNone")?.Text == "None yet." && In<Button>("AddOwnFact") is { Text: "+ Add a fact…" } && In<Button>("FactsLearn") is { Text: "Learn this bone" }
                && _factsPart.Quiet == "none yet");

            // ---- The collection's facts, in memory only, and a mark named as a landmark of the bone.
            Landmark? landmark = LandmarkChecklist.Listed(_pack, model.Bone).FirstOrDefault(l => l.Id.EndsWith(".jugular_notch")) ?? LandmarkChecklist.Listed(_pack, model.Bone).FirstOrDefault();
            Check($"facts: the test's bone has a listed landmark ({landmark?.En}) and a mark to name for it ({mark?.Name})", landmark != null && mark != null);
            if (landmark == null || mark == null) return;
            Fact origin = new() { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Attaches, What = "Sternocleidomastoid", Role = FactRoles.Origin, Where = "sternal head", Source = "Test source", Drawn = FactDrawing.OnLandmark };
            Fact felt = new() { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Felt, Text = "the dip at the root of the neck, between the clavicles.", Source = "Test source" };
            Fact kind = new() { Bone = stem, Kind = FactKinds.KindOfBone, What = "Flat bone", Source = "Other source", CheckedBy = "A. Anatomist", CheckedOn = "2026-12-09" };
            Fact meets = new() { Bone = stem, Kind = FactKinds.Meets, Meets = "clavicle", Joint = "sternoclavicular joint", Source = "Test source" };
            FactsFile made = new();
            foreach (Fact f in new[] { origin, felt, kind, meets }) made.Add(f);
            _pack.Facts = made.Facts.ToList();
            mark.Name = landmark.En;
            _modelPanel.Select(mark.Id);
            await Frames(3);
            List<string> headings = Headings(), lines = Lines();
            Control? first = _factsBody.FindChild("CollectionLine0", false, false) as Control;
            ColorRect? key = first?.FindChild("Key", true, false) as ColorRect;
            string sources = In<Label>("SourcesWords")?.Text ?? "";
            await FactsInView();
            await Snapshot("facts-1-landmark");
            Check($"facts: the mark chosen, named as a landmark, shows the landmark's facts from the collection by kind ({string.Join(", ", headings)}: {string.Join(" | ", lines)})",
                In<Label>("FactsTitle")?.Text == landmark.En && (In<Label>("FactsAbout")?.Text.EndsWith("the mark chosen") ?? false)
                && headings.SequenceEqual(new[] { "ATTACHES HERE", "FELT THROUGH THE SKIN" })
                && lines.SequenceEqual(new[] { "Sternocleidomastoid · origin · sternal head", "The dip at the root of the neck, between the clavicles." }));
            Check($"facts: an origin has its red key, each line its source as its tip, the sources' line under them with Sources…; folded, how many (\"{sources}\"; \"{_factsPart.Quiet}\")",
                key != null && key.Color.IsEqualApprox(OriginColour) && (first?.FindChild("Words", false, false) as Label)?.TooltipText.Contains("Test source · not yet checked by an anatomist") == true
                && sources == "Written by the team in author mode, each with its source: Test source · not yet checked by an anatomist ·" && In<Button>("SourcesButton") is { Text: "Sources…" }
                && _factsPart.Quiet == "2");

            // ---- One's own fact, in the window Add a fact.
            In<Button>("AddOwnFact")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool opened = _factWindow.Visible && _factWindow.Title == "Add a fact about " + landmark.En && _factSave.Text == "Add" && !_factRemove.Visible
                && _factKindBoxes.Single(b => b.Kind == FactKinds.Attaches).Box.ButtonPressed && !_factKindBoxes.Single(b => b.Kind == FactKinds.Grows).Box.Visible
                && !_factKindBoxes.Single(b => b.Kind == FactKinds.KindOfBone).Box.Visible && _factRole.Visible && !_factJoint.Visible && _factAsk.ButtonPressed;
            await Snapshot("facts-2-add-window");
            _factWhat.Text = "sterno";
            OfferFactNames();
            List<string> offered = _factOffered.GetChildren().OfType<Button>().Select(b => b.Text).ToList();
            _factWhat.Text = "";
            string problem = SaveFactWindow();
            Check($"facts: + Add a fact… opens the window on the landmark (\"{_factWindow.Title}\"), its kinds without the bone's own two, Attaches here chosen with origin or insertion; the collection's names offered as one types ({string.Join(", ", offered)}); nothing named is refused, saying why (\"{problem}\")",
                opened && offered.SequenceEqual(new[] { "Sternocleidomastoid" }) && problem == "This fact says something attaches but not what (a muscle or a ligament)." && _factWindow.Visible && _ownFacts.Facts.Count == 0);
            _factKindBoxes.Single(b => b.Kind == FactKinds.Note).Box.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            bool noteFields = !_factWhatRow.Visible && !_factRole.Visible && _factTextLabel.Text == "IN MY WORDS";
            string empty = SaveFactWindow();
            _factText.Text = "Mine: level with T2.";
            _factSource.Text = "Lecture 2";
            string saved = SaveFactWindow();
            await Frames(3);
            string file = File.Exists(_ownFactsFileOverride) ? File.ReadAllText(_ownFactsFileOverride) : "";
            PanelContainer? own = In<PanelContainer>("Own0");
            string ownWords = (own?.FindChild("Words", true, false) as Label)?.Text ?? "", ownAbout = (own?.FindChild("About", true, false) as Label)?.Text ?? "";
            await FactsInView();
            await Snapshot("facts-3-yours");
            Check($"facts: a note of my own needs its words (\"{empty}\"); added, it is kept in one's own file with its source and ask, shown under YOURS (\"{ownWords}\", \"{ownAbout}\"); folded, \"{_factsPart.Quiet}\"",
                noteFields && empty == "Write it in your words." && saved == "" && !_factWindow.Visible && _ownFacts.Facts.Count == 1 && _ownFacts.Facts[0].Landmark == landmark.Id
                && file.Contains("Mine: level with T2.") && file.Contains("\"ask\": true") && file.Contains("Lecture 2") && ownWords == "“Mine: level with T2.”"
                && ownAbout == "a note of my own · asked in sessions ·" && In<Label>("YoursNone") == null && _factsPart.Quiet == "2 · 1 yours");

            // Change… opens it again filled in; the change is kept in its place; Remove takes it away.
            (own?.FindChild("Change", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool changing = _factWindow.Visible && _factWindow.Title == "Change a fact about " + landmark.En && _factRemove.Visible && _factSave.Text == "Keep the change"
                && _factText.Text == "Mine: level with T2." && _factKindBoxes.Single(b => b.Kind == FactKinds.Note).Box.ButtonPressed;
            _factText.Text = "Mine: level with the disc between T2 and T3.";
            _factAsk.ButtonPressed = false;
            string kept = SaveFactWindow();
            await Frames(2);
            string changedAbout = (In<PanelContainer>("Own0")?.FindChild("About", true, false) as Label)?.Text ?? "";
            Check($"facts: Change… opens the window filled in, with Remove; the change is kept in its place with its id (\"{changedAbout}\")",
                changing && kept == "" && _ownFacts.Facts.Count == 1 && _ownFacts.Facts[0].Text == "Mine: level with the disc between T2 and T3." && !_ownFacts.Facts[0].Ask
                && changedAbout == "a note of my own · not asked in sessions ·" && File.ReadAllText(_ownFactsFileOverride).Contains("between T2 and T3"));
            (In<PanelContainer>("Own0")?.FindChild("Change", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            _factRemove.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            Check("facts: Remove takes one's own fact away, from the part and the file",
                !_factWindow.Visible && _ownFacts.Facts.Count == 0 && In<Label>("YoursNone") != null && !File.ReadAllText(_ownFactsFileOverride).Contains("between T2"));

            // ---- A mark that is no landmark: the bone's facts, saying so.
            mark.Name = "Test tubercle of mine";
            await Frames(2);
            Check($"facts: a mark whose name is no landmark of the bone shows the bone's facts, with a line saying so (\"{In<Label>("FactsAside")?.Text}\")",
                In<Label>("FactsTitle")?.Text == boneName && (In<Label>("FactsAside")?.Text.StartsWith("“Test tubercle of mine” is not one of the") ?? false));

            // ---- No mark chosen: the bone's facts (S7-bone).
            _modelPanel.Select("");
            await Frames(2);
            headings = Headings();
            lines = Lines();
            int listed = LandmarkChecklist.Listed(_pack, model.Bone).Count;
            await FactsInView();
            await Snapshot("facts-4-bone");
            Check($"facts: with no mark chosen, the bone's facts: what kind of bone, what it meets, and on this bone, its count of attachments followed by Show them on the bone ({string.Join(", ", headings)}: {string.Join(" | ", lines)})",
                In<Label>("FactsTitle")?.Text == boneName && In<Label>("FactsAside") == null
                && headings.SequenceEqual(new[] { "WHAT KIND OF BONE", "MEETS", "ON THIS BONE" })
                && lines.SequenceEqual(new[] { "Flat bone", "Clavicle, at the sternoclavicular joint", "1 attachment (1 origin) ·", $"Facts for 1 of its {listed} landmarks" })
                && In<Button>("ShowAttachments") is { Text: "Show them on the bone" }
                && (In<Label>("SourcesWords")?.Text.Contains("1 of 3 checked by an anatomist") ?? false));

            // ---- The ⋯ menu and Sources of the facts.
            OpenFactsMenu(_factsMenuButton);
            await Frames(1);
            PopupMenu? dots = _factsMenu != null && IsInstanceValid(_factsMenu) ? _factsMenu : null;
            List<string> menuLines = dots == null ? new List<string>() : Enumerable.Range(0, dots.ItemCount).Select(dots.GetItemText).Where(t => t.Length > 0).ToList();
            dots?.Hide();
            OpenFactSources();
            await Frames(2);
            string sourcesText = _factSources?.DialogText ?? "";
            bool sourcesShown = _factSources is { Visible: true };
            _factSources?.Hide();
            Check($"facts: its ⋯ menu offers a fact of one's own and the sources ({string.Join(", ", menuLines)}); Sources of the facts lists each with its count and checks",
                menuLines.SequenceEqual(new[] { "Add a fact of my own…", "Sources of the facts…" }) && sourcesShown
                && sourcesText.Contains("The collection's 4 facts cite:") && sourcesText.Contains("• Test source: 3 facts, none checked by an anatomist") && sourcesText.Contains("• Other source: 1 fact, 1 checked by an anatomist"));
            // The bone's window offers its own two kinds as well.
            OpenFactWindow(null, aboutTheBone: true);
            await Frames(2);
            bool boneKinds = _factWindow.Title == "Add a fact about the " + boneName.ToLowerInvariant() && _factKindBoxes.All(b => b.Box.Visible)
                && _factKindBoxes.Single(b => b.Kind == FactKinds.KindOfBone).Box.ButtonPressed && _factOffered.GetChildren().OfType<Button>().Count() == 5;
            _factWindow.Hide();
            Check("facts: a fact about the bone offers every kind, what kind of bone first with its five kinds offered", boneKinds);

            await FactsElsewhereSelfTest(Check, landmark, mark);
            await AttachmentsSelfTest(Check, landmark, mark);
            await BeyondNamesSelfTest(Check, landmark, mark);
            await FactsAuthorSelfTest(Check, folder, landmark, mark, Lines);
        }
        finally
        {
            _factWindow.Hide();
            _factRemoveAsk?.Hide();
            _authoringOverride = authoringBefore;
            _collectionFactsFileOverride = collectionFileBefore;
            _pack.Facts = packFacts;
            if (mark != null)
            {
                mark.Name = nameBefore;
                mark.Study = studyBefore;
            }
            _ownFacts = ownBefore;
            _ownFactsFileOverride = overrideBefore;
            try { Directory.Delete(folder, true); } catch (IOException) { }
            _modelPanel.Select("");
            RefreshFacts();
        }
        await Frames(2);
        Check("facts: the collection's facts and the mark's name are put back as they were",
            _pack.Facts.Count == packFacts.Count && (mark == null || mark.Name == nameBefore) && _factsPart.Quiet == FactSheets.Of(_pack, _ownFacts.Facts, model.Bone, model.Specimen.Id, null).Summary
            && _authoringOverride == authoringBefore && _collectionFactsFileOverride == collectionFileBefore);
    }

    /// <summary>
    /// The collection's facts written in author mode (10c-2, S7-write), into
    /// a scratch facts file in the test's temporary folder, never the pack's.
    /// </summary>
    private async Task FactsAuthorSelfTest(System.Action<string, bool> Check, string folder, Landmark landmark, Annotation mark, System.Func<List<string>> Lines)
    {
        if (_pack == null || _modelPanel.Model is not { } model) return;
        string path = Path.Combine(folder, FactsFile.FileName);
        File.WriteAllText(path, "{\n  \"facts\": []\n}\n");
        _collectionFactsFileOverride = path;
        _pack.Facts = new List<Fact>();
        _authoringOverride = true;
        mark.Name = landmark.En;
        _modelPanel.Select(mark.Id);
        await Frames(3);
        T? In<T>(string name) where T : class => _factsBody.FindChild(name, true, false) as T;
        string stem = ContentPack.StemOf(model.Bone);

        // ---- The part in author mode.
        Check($"facts, author mode: AUTHOR MODE on the title line; FROM THE COLLECTION \"· you are writing them\", \"None yet\", + Add a fact to the collection… and the note under it (\"{In<Label>("CollectionNone")?.Text}\")",
            _authorTag is { Visible: true, Text: "AUTHOR MODE" } && _authorTag.TooltipText.Length > 0 && In<Label>("YouAreWriting")?.Text == "· you are writing them"
            && In<Label>("CollectionNone")?.Text == "None yet: each fact you add to the collection needs its source."
            && In<Button>("AddCollectionFact") is { Text: "+ Add a fact to the collection…" } add && add.TooltipText.Length > 0
            && (In<Label>("WritingNote")?.Text.StartsWith("Written into the pack's facts file; everyone with the collection sees them.") ?? false)
            && In<Button>("AddOwnFact") != null);
        OpenFactsMenu(_factsMenuButton);
        await Frames(1);
        PopupMenu? dots = _factsMenu != null && IsInstanceValid(_factsMenu) ? _factsMenu : null;
        List<string> menuLines = dots == null ? new List<string>() : Enumerable.Range(0, dots.ItemCount).Select(dots.GetItemText).Where(t => t.Length > 0).ToList();
        dots?.Hide();
        Check($"facts, author mode: its ⋯ menu as S7-write draws it ({string.Join(", ", menuLines)})",
            menuLines.SequenceEqual(new[] { "Add a fact about the bone…", "Add a fact to the collection…", "Add a fact of my own…", "Sources of the facts…" }));

        // ---- The window Add a fact to the collection.
        In<Button>("AddCollectionFact")?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        CheckBox Drawn(string way) => _factDrawnBoxes.Single(b => b.Drawn == way).Box;
        bool window = _factWindow.Visible && _factWindow.Title == "Add a fact to the collection: " + landmark.En
            && _factWindowAbout.Text.EndsWith("· the collection's, written into the pack · left and right share it")
            && _factKindBoxes.Single(b => b.Kind == FactKinds.Note).Box.Text == "A note" && !_factKindBoxes.Single(b => b.Kind == FactKinds.Grows).Box.Visible
            && !_factAsk.Visible && _factDrawn.Visible && Drawn(FactDrawing.OnLandmark) is { Visible: true, ButtonPressed: true } && _factWhere.Visible
            && _factCheckedRow.Visible && _factSourceLabel.Text == "WHERE IT CAME FROM (NEEDED)" && _factSave.Text == "Add to the collection" && !_factRemove.Visible
            && _factKeptWhere.Text.StartsWith("Written into the pack's facts file");
        Drawn(FactDrawing.Painted).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        bool painted = _factDrawnChoice == FactDrawing.Painted && _factPainted.Visible == (_factPaintedChoices.Count > 0) && _factPaintedNone.Visible == (_factPaintedChoices.Count == 0);
        Drawn(FactDrawing.OnLandmark).EmitSignal(BaseButton.SignalName.Pressed);
        _factWhat.Text = "Sternocleidomastoid";
        _factRole.Selected = 1;
        _factWhere.Text = "sternal head";
        _factCheckedBy.Text = "A. Anatomist";
        await Frames(1);
        await Snapshot("facts-5-collection-window");
        string fileBefore = File.ReadAllText(path);
        string noSource = SaveFactWindow();
        Check($"facts, author mode: + Add a fact to the collection… opens the window on the landmark (\"{_factWindow.Title}\"): what kind, where on it, where it is drawn (painted offers this scan's painted areas, or says there are none), its source needed and who checked it; with no source it is refused, saying so, nothing written (\"{noSource}\")",
            window && painted && noSource == "Say where it came from: each of the collection's facts needs its source." && _factWindow.Visible && File.ReadAllText(path) == fileBefore && _pack.Facts.Count == 0);
        _factSource.Text = "Test anatomy, the sternum";
        string added = SaveFactWindow();
        await Frames(3);
        string file = File.ReadAllText(path);
        string id = stem + "." + landmark.Id[(landmark.Id.LastIndexOf('.') + 1)..] + ".attaches.sternocleidomastoid";
        List<string> lines = Lines();
        Control? row = _factsBody.FindChild("CollectionLine0", false, false) as Control;
        await Snapshot("facts-6-written");
        Check($"facts, author mode: Add to the collection writes the fact into the facts file with its id, source and who checked it (today when no date is given), and Facts shows it with Change… ({string.Join(" | ", lines)})",
            added == "" && !_factWindow.Visible && _pack.Facts.Count == 1 && _pack.Facts[0].Id == id && file.Contains($"\"id\": \"{id}\"") && file.Contains("\"source\": \"Test anatomy, the sternum\"")
            && file.Contains($"\"checkedOn\": \"{System.DateTime.Today:yyyy-MM-dd}\"") && file.Contains("\"drawn\": \"landmark\"") && !file.Contains("\"ask\"")
            && lines.SequenceEqual(new[] { "Sternocleidomastoid · origin · sternal head" }) && row?.FindChild("Change", false, false) is Button { Text: "Change…" });

        // ---- A right-click on the fact: Change…, Remove, Checked by an anatomist….
        row?.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = new Vector2(10f, 6f) });
        await Frames(1);
        PopupMenu? lineMenu = _factLineMenu != null && IsInstanceValid(_factLineMenu) ? _factLineMenu : null;
        List<string> lineLines = lineMenu == null ? new List<string>() : Enumerable.Range(0, lineMenu.ItemCount).Select(lineMenu.GetItemText).ToList();
        bool lineMenuShown = lineMenu is { Visible: true };
        lineMenu?.Hide();
        Check($"facts, author mode: a right-click on one of the collection's facts offers Change…, Remove, Checked by an anatomist… ({string.Join(", ", lineLines)})",
            lineMenuShown && lineLines.SequenceEqual(new[] { "Change…", "Remove", "Checked by an anatomist…" }));

        // ---- Change… opens it filled in; the change is kept in its place with its id.
        (row?.FindChild("Change", false, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool filled = _factWindow.Visible && _factWindow.Title == "Change a fact of the collection: " + landmark.En && _factSave.Text == "Keep the change" && _factRemove.Visible
            && _factWhat.Text == "Sternocleidomastoid" && _factRole.Selected == 1 && _factWhere.Text == "sternal head" && _factSource.Text == "Test anatomy, the sternum"
            && _factCheckedBy.Text == "A. Anatomist" && _factCheckedOn.Text == System.DateTime.Today.ToString("yyyy-MM-dd");
        _factWhere.Text = "sternal head, the front of the manubrium";
        _factCheckedOn.Text = "2026-12-01";
        string changed = SaveFactWindow();
        await Frames(2);
        file = File.ReadAllText(path);
        Check($"facts, author mode: Change… opens the window filled in, with Remove; the change is written in its place with its id (\"{changed}\"; {string.Join(" | ", Lines())})",
            filled && changed == "" && _pack.Facts.Count == 1 && _pack.Facts[0].Id == id && file.Contains("the front of the manubrium") && file.Contains("\"checkedOn\": \"2026-12-01\"")
            && Lines().SequenceEqual(new[] { "Sternocleidomastoid · origin · sternal head, the front of the manubrium" }));

        // ---- Remove, asked once.
        row = _factsBody.FindChild("CollectionLine0", false, false) as Control;
        (row?.FindChild("Change", false, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        _factRemove.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(2);
        bool asked = _factRemoveAsk is { Visible: true } && _factRemoveAsk.DialogText.StartsWith("Remove this fact from the collection?") && _pack.Facts.Count == 1;
        _factRemoveAsk?.EmitSignal(AcceptDialog.SignalName.Confirmed);
        _factRemoveAsk?.Hide();
        await Frames(3);
        Check("facts, author mode: Remove asks once, then takes the fact out of the facts file and the part",
            asked && !_factWindow.Visible && _pack.Facts.Count == 0 && !File.ReadAllText(path).Contains(id) && In<Label>("CollectionNone") != null);

        // ---- Out of author mode: none of it.
        _authoringOverride = false;
        await Frames(2);
        OpenFactWindow(null, aboutTheBone: false, collection: true);
        bool refused = !_factWindow.Visible;
        Check("facts, author mode: out of author mode, no AUTHOR MODE tag, no + Add a fact to the collection…, and its window does not open",
            _authorTag is { Visible: false } && In<Button>("AddCollectionFact") == null && In<Label>("YouAreWriting") == null && refused);
    }

    /// <summary>
    /// Facts from elsewhere (10c-3, S7-facts): a mark's right-click Facts…
    /// and Add a fact… (and Add a fact to the collection… in author mode),
    /// Test me on this landmark under Facts, and the landmark's facts under a
    /// step's note in Learn this bone and after an answer in a session. The
    /// collection's facts are those the student checks put in memory; one's
    /// own is added in memory and taken away; the session's results are kept
    /// apart and dropped.
    /// </summary>
    private async Task FactsElsewhereSelfTest(System.Action<string, bool> Check, Landmark landmark, Annotation mark)
    {
        if (_pack == null || _modelPanel.Model is not { } model) return;
        T? In<T>(string name) where T : class => _factsBody.FindChild(name, true, false) as T;
        string stem = ContentPack.StemOf(model.Bone);
        mark.Name = landmark.En;
        mark.Study = true;
        Fact mine = _ownFacts.Add(new Fact { Bone = stem, Landmark = landmark.Id, Kind = FactKinds.Note, Text = "Mine: felt at the top of the sternum.", Own = true, Ask = true });
        ScrollContainer partsScroll = _modelPanel.Parts.GetParent<ScrollContainer>();
        System.Func<List<StudyScan>, List<StudyScan>>? scansBefore = _sessionScansOverride;
        StudyProgress progressBefore = _studyProgress;
        StudyOptions? lastBefore = _studyFile.Last?.Copy();
        // Learn this bone and the session open the Study panel: the left edge is put back as it was.
        int leftPageBefore = _leftPage;
        bool leftFoldedBefore = _leftDock.Collapsed;
        List<string> BriefLines(VBoxContainer box) => box.GetChildren().OfType<Control>()
            .Select(c => c is Label label ? label.Text : (c.FindChild("Words", false, false) as Label)?.Text ?? "").ToList();
        try
        {
            // ---- A mark's right-click: Facts… and Add a fact…, after the measurements, before Add to a paper and hiding.
            _modelPanel.Select("");
            _factsPart.Open = false;
            partsScroll.ScrollVertical = 0;
            await Frames(2);
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(2);
            List<BarLine> lines = _bar.LinesOf(_featureMenu).ToList();
            int facts = lines.FindIndex(l => l.Id == BarMarkFacts), add = lines.FindIndex(l => l.Id == BarMarkAddFact), hide = lines.FindIndex(l => l.Id == BarFeature + Bones.Model.ModelPanel.MenuShowHide);
            await Snapshot("facts-7-mark-menu");
            _modelPanel.CloseMenu();
            Check($"facts, a mark's right-click: Facts… and Add a fact… after a gap, before hiding it, each with its tip, no line for the collection out of author mode ({string.Join(" | ", lines.Select(l => l.Text))})",
                facts > 0 && add == facts + 1 && lines[facts - 1].Kind == LineKind.Gap && hide > add && lines[facts].Text == "Facts…" && lines[add].Text == "Add a fact…"
                && lines[facts].Tip.Contains(landmark.En.ToLowerInvariant()) && lines[add].Tip.StartsWith("Add a fact of your own about the " + landmark.En.ToLowerInvariant())
                && lines.All(l => l.Id != BarMarkAddCollectionFact)
                && MarkFactLines(new Annotation { Id = "m1", Kind = AnnotationKind.Distance, Name = landmark.En }).Count == 0);

            // Facts…: the right edge and Facts opened on the mark, its heading brought into view.
            _modelPanel.Select("");
            BarChosen(BarMarkFacts);
            await Frames(4);
            Rect2 room = partsScroll.GetGlobalRect(), heading = _factsPart.GetGlobalRect();
            Check($"facts, a mark's right-click: Facts… opens Facts, chooses the mark and brings Facts' heading into view (\"{In<Label>("FactsTitle")?.Text}\")",
                !_rightDock.Collapsed && _factsPart.Open && _modelPanel.SelectedId == mark.Id && In<Label>("FactsTitle")?.Text == landmark.En
                && heading.Position.Y >= room.Position.Y - 1f && heading.Position.Y < room.End.Y - 20f);

            // Add a fact…: the window on the landmark, as + Add a fact… opens it.
            _modelPanel.Select("");
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(1);
            _modelPanel.CloseMenu();
            BarChosen(BarMarkAddFact);
            await Frames(2);
            bool window = _factWindow.Visible && _factWindow.Title == "Add a fact about " + landmark.En && _modelPanel.SelectedId == mark.Id && !_factForCollection;
            _factWindow.Hide();
            // In author mode, Add a fact to the collection… too; it opens the collection's window (nothing is written).
            _authoringOverride = true;
            _modelPanel.OpenMenu(mark.Id, new Vector2(400f, 300f));
            await Frames(2);
            List<BarLine> authorLines = _bar.LinesOf(_featureMenu).ToList();
            _modelPanel.CloseMenu();
            int collectionLine = authorLines.FindIndex(l => l.Id == BarMarkAddCollectionFact);
            BarChosen(BarMarkAddCollectionFact);
            await Frames(2);
            bool collectionWindow = _factWindow.Visible && _factWindow.Title == "Add a fact to the collection: " + landmark.En && _factForCollection;
            _factWindow.Hide();
            _authoringOverride = false;
            await Frames(2);
            Check($"facts, a mark's right-click: Add a fact… opens the window Add a fact on the landmark; in author mode Add a fact to the collection… follows it and opens the collection's window ({string.Join(" | ", authorLines.Skip(System.Math.Max(0, collectionLine - 2)).Take(3).Select(l => l.Text))})",
                window && collectionLine > 0 && authorLines[collectionLine - 1].Id == BarMarkAddFact && authorLines[collectionLine].Text == "Add a fact to the collection…" && collectionWindow);

            // ---- Test me on this landmark, under Facts: there with a landmark chosen; greyed, saying why, when its mark is not asked about; not there with no mark.
            _modelPanel.Select(mark.Id);
            RefreshFacts();
            await Frames(2);
            Button? test = In<Button>("FactsTestMe");
            bool there = test is { Text: "Test me on this landmark", Disabled: false } && test.TooltipText.Contains("A session on the " + landmark.En.ToLowerInvariant())
                && test.GetParent() is HFlowContainer row && row.Name == "FactsButtons" && row.FindChild("FactsLearn", false, false) is Button learnButton && learnButton.GetIndex() == test.GetIndex() + 1;
            mark.Study = false;
            await Frames(2);
            bool greyed = In<Button>("FactsTestMe") is { Disabled: true } off && off.TooltipText.Contains("not asked about in study sessions");
            mark.Study = true;
            _modelPanel.Select("");
            await Frames(2);
            bool none = In<Button>("FactsTestMe") == null && In<Button>("FactsLearn") != null;
            Check("facts: Test me on this landmark stands before Learn this bone with a landmark chosen; greyed, saying why, when its mark is not asked about in sessions; not there with no mark chosen",
                there && greyed && none);

            // ---- Learn this bone: the landmark's step shows its facts under its note; a step with none shows none.
            StartLearn();
            await Frames(3);
            int step = _learnSteps?.FindIndex(s => s.MarkId == mark.Id) ?? -1;
            int other = -1;
            if (_learnSteps != null)
                for (int i = 0; i < _learnSteps.Count && other < 0; i++)
                {
                    Annotation? of = _modelPanel.AllAnnotations().FirstOrDefault(a => a.Id == _learnSteps[i].MarkId);
                    if (i != step && FactSheets.WithMark(_pack, _ownFacts.Facts, model.Bone, model.Specimen.Id, of) == null) other = i;
                }
            if (step >= 0) LearnGoTo(step);
            await Frames(3);
            List<string> learnLines = BriefLines(_learnFacts);
            bool underNote = _learnFacts.GetParent() == _learnStepBox && _learnFacts.GetIndex() == _learnNote.GetIndex() + 1;
            await Snapshot("facts-8-learn");
            bool otherNone = true;
            if (other >= 0)
            {
                LearnGoTo(other);
                await Frames(2);
                otherNone = !_learnFacts.Visible;
            }
            LeaveLearn();
            await Frames(2);
            Check($"facts, Learn this bone: the landmark's step shows its facts under its note: the collection's by kind, then yours; a step with none shows none ({string.Join(" | ", learnLines)}; another step {(other >= 0 ? "tried" : "none to try")})",
                step >= 0 && underNote && learnLines.SequenceEqual(new[] { "FACTS", "ATTACHES HERE", "Sternocleidomastoid · origin · sternal head", "FELT THROUGH THE SKIN",
                    "The dip at the root of the neck, between the clavicles.", "YOURS", "\u201cMine: felt at the top of the sternum.\u201d" }) && otherNone);

            // ---- Test me on this landmark: a session on it alone, on this scan; after an answer, its facts.
            List<Annotation> live = _modelPanel.AllAnnotations().ToList();
            string scanId = model.Specimen.Id;
            // The session reads the scans' marks from their files: the mark renamed in memory is given to it.
            _sessionScansOverride = scans => scans.Select(s => s.Specimen.Id != scanId ? s : new StudyScan
            {
                Specimen = s.Specimen, Bone = s.Bone, SideBasis = s.SideBasis, Features = live, Own = s.Own, Rating = s.Rating, Codes = s.Codes, SetUp = s.SetUp, Labels = s.Labels,
            }).ToList();
            _studyProgress = new StudyProgress();
            _modelPanel.Select(mark.Id);
            RefreshFacts();
            await Frames(2);
            In<Button>("FactsTestMe")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(1);
            await SessionReady();
            List<Question> asked = _session?.Questions.ToList() ?? new List<Question>();
            // Its questions from the facts join it now that a session asks them (10e-1): what attaches here, and whose origin, the sternocleidomastoid's alone on it.
            Check($"facts: Test me on this landmark starts a session on it alone, on this scan: its name by Climb, then finding it, then its questions from the facts ({string.Join(", ", asked.Select(q => q.Kind))})",
                StudySessionOn && _sessionName == "Test me on this landmark" && asked.Count >= 1 && asked.All(q => q.SpecimenId == scanId && q.FeatureIds.Contains(mark.Id))
                && asked[0].Kind == QuestionKind.NameFeature && asked[0].Climbs
                && asked.Select(q => q.Kind).All(k => k is QuestionKind.NameFeature or QuestionKind.FindFeature or QuestionKind.AttachesHere or QuestionKind.WhoseAttachment)
                && asked.Any(q => q.Kind == QuestionKind.AttachesHere) && _session is { MarksAsItGoes: true });
            if (_session is { Current: not null })
            {
                SessionTestAnswer(false);
                await Frames(3);
                ShowSessionWords();
                await Frames(2);
                List<string> answerLines = BriefLines(_sessionFacts);
                await Snapshot("facts-9-after-an-answer");
                Check($"facts, after an answer: the landmark's facts under the verdict and its note ({string.Join(" | ", answerLines)})",
                    _sessionFeedback.Visible && _sessionFacts.IsVisibleInTree() && _sessionFacts.GetParent() == _sessionFeedback && _sessionFacts.GetIndex() == _sessionNote.GetIndex() + 1
                    && answerLines.Count == 7 && answerLines[0] == "FACTS" && answerLines[2] == "Sternocleidomastoid · origin · sternal head");
            }
        }
        finally
        {
            if (StudySessionOn) EndStudySession();
            await Frames(3);
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            if (LearnOn) LeaveLearn();
            _factWindow.Hide();
            _sessionScansOverride = scansBefore;
            _studyProgress = progressBefore;
            _studyFile.Last = lastBefore;
            _authoringOverride = false;
            _ownFacts.Remove(mine.Id);
            _rightDock.Collapsed = false;
            _factsPart.Open = true;
            _modelPanel.Select("");
            _leftPage = leftPageBefore;
            _leftDock.Collapsed = leftFoldedBefore;
            ApplyLeftPage();
            WindowChanged();
            RefreshFacts();
            await Frames(2);
        }
    }
}
