// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Library;
using Bones.Import;
using Bones.Library;
using Godot;

namespace Bones;

/// <summary>
/// The self-test for model folders, a person's own scans, assigning a
/// scan to its bone, and the sources page. Everything is done in a
/// temporary folder: neither the real pack nor the person's own scans
/// are touched.
/// </summary>
public partial class Main
{
    private async Task ReadingDone()
    {
        for (int i = 0; i < 1200 && _reading != null; i++) await ToSignal(GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        await Frames(2);
    }

    private TreeItem? FindRow(string startsWith)
    {
        TreeItem? Find(TreeItem? item)
        {
            for (; item != null; item = item.GetNext())
            {
                if (item.GetText(0).StartsWith(startsWith)) return item;
                if (Find(item.GetFirstChild()) is { } below) return below;
            }
            return null;
        }
        return Find(_tree.GetRoot()?.GetFirstChild());
    }

    private async Task RunLibrarySelfTest(System.Action<string, bool> Check)
    {
        if (_pack == null)
        {
            Check("model folders: a pack is loaded", false);
            return;
        }
        string realRecords = File.ReadAllText(Path.Combine(_packDirectory, "specimens.json"));
        ContentPack realPack = _pack;
        string project = Path.Combine(Path.GetTempPath(), "bones-selftest-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            string packCopy = ImportFixtures.CopyPackRecords(realPack, project);
            string copyRecords = File.ReadAllText(Path.Combine(packCopy, "specimens.json"));
            string store = Path.Combine(project, "my-scans");
            string ball = ImportFixtures.WriteDenseBall(Path.Combine(project, "shapes"), 40, 30f, out _);
            string first = Path.Combine(project, "my folders", "first"), second = Path.Combine(project, "another place");
            void Put(string folder, string relative)
            {
                string path = Path.Combine(folder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.Copy(ball, path, overwrite: true);
            }
            Put(first, "Femur_L.ply");
            Put(first, "mystery scan.ply");
            Put(first, Path.Combine("spine", "atlas c1", "model.ply"));
            Put(second, "RightHumerus.ply");
            File.WriteAllText(Path.Combine(first, "notes.txt"), "not a scan");

            // ---- A student: no content-building rights.
            _authoringOverride = false;
            _ownStoreOverride = store;
            _notesFolderOverride = Path.Combine(project, "notes");
            LoadLibrary();
            LoadPack(packCopy);
            Check("model folders: a fresh start has no folders, no scans of the person's own and no Unknown bones section",
                _library.Folders.Count == 0 && !_pack!.OwnScans.Any() && FindRow("Unknown bones") == null);

            OpenModelFolders();
            await Frames(3);
            Check("model folders: the window opens, says there are no folders yet, and hides the content builders' choices from a student",
                _foldersWindow.Visible && _foldersWindow.RowCount == 1 && !_foldersWindow.ForBuilders);
            await Snapshot("folders-1-empty");

            // ---- One folder, without the folders inside it.
            _foldersWindow.SetChoices(includeSubfolders: false);
            Check("model folders: a folder is added and reading starts on its own", _foldersWindow.AddFolder(first) && _reading != null && _library.Folders.Count == 1);
            Check("model folders: the same folder is not added twice, nor is something that is not a folder", !_foldersWindow.AddFolder(first) && !_foldersWindow.AddFolder(Path.Combine(project, "not there")));
            await ReadingDone();
            Specimen? femur = _pack!.OwnScans.FirstOrDefault(s => s.Bone == "femur_l");
            Specimen? mystery = _pack.OwnScans.FirstOrDefault(s => s.Bone == ContentPack.UnknownBoneId);
            Check($"model folders: the two scan files in the folder itself were read ({_lastReading})",
                _pack.OwnScans.Count() == 2 && _lastReading.StartsWith("2 new scans read") && _lastReading.Contains("1 under Unknown bones"));
            Check("model folders: a file named for a bone is filed under that bone; one that is not waits under Unknown bones",
                femur != null && mystery != null && FindRow("Unknown bones  (1)") != null);
            Check("model folders: the scans are the person's own, kept outside the pack, whose records are unchanged",
                File.ReadAllText(Path.Combine(packCopy, "specimens.json")) == copyRecords && File.Exists(Path.Combine(store, "specimens.json"))
                && File.Exists(Path.Combine(store, ModelLibrary.FileName)) && _panelTitle.Text.Contains("2 of your own"));
            Check("model folders: the person's files are left exactly as they were", new FileInfo(Path.Combine(first, "Femur_L.ply")).Length == new FileInfo(ball).Length);

            // ---- The same folder with the folders inside it; a second folder somewhere else.
            _foldersWindow.RemoveFolder(first);
            Check("model folders: a folder taken off the list leaves its scans in place", _library.Folders.Count == 0 && _pack.OwnScans.Count() == 2);
            _foldersWindow.SetChoices(includeSubfolders: true);
            _foldersWindow.AddFolder(first);
            await ReadingDone();
            Check($"model folders: with the folders inside it included, only the file not read before is read, and its bone comes from its folder's name ({_lastReading})",
                _lastReading.StartsWith("1 new scan read") && _pack!.OwnScans.Count() == 3 && _pack.OwnScans.Any(s => s.Bone == "c1_atlas"));
            _foldersWindow.AddFolder(second);
            await ReadingDone();
            Check("model folders: a second folder in another place is read as well", _library.Folders.Count == 2 && _pack!.OwnScans.Any(s => s.Bone == "humerus_r"));
            StartReadingFolders();
            await ReadingDone();
            Check($"model folders: reading again finds nothing new ({_lastReading})", _lastReading == "Nothing new in the folders." && _pack!.OwnScans.Count() == 4);
            OpenModelFolders();
            await Frames(3);
            await Snapshot("folders-2-read");
            _foldersWindow.Hide();

            // ---- A person's own scan is theirs to set up and mark.
            femur = _pack!.OwnScans.First(s => s.Bone == "femur_l");
            SelectInList(femur.Id);
            await Frames(3);
            Check("own scans: a student's own scan shows, and is theirs to set up, mark and remove",
                _subject != null && _modelPanel.Model is { IsOwn: true, Authoring: true } && _statusLabel.Text.Contains("For your own use"));
            Check("own scans: a scan from the pack is still not the student's to change", !IsAuthoring() && !_pack.IsOwn(realPack.Specimens[0]));

            // ---- R-20, the data part: the person's own text over the collection's, and renaming their own scan.
            _editsFileOverride = Path.Combine(project, PersonalEdits.FileName);
            _mapStoreOverride = Path.Combine(project, "maps");
            LoadEdits();
            string standardTitle = _titleLabel.Text;
            Check("own text: with nothing written, the title is the collection's", standardTitle.StartsWith("Femur (left)") && _edits.Count == 0);
            Check("own text: a scan's own title shows in place of its name, and is kept in the person's data folder",
                SetOwnText(EditSubject.Scan, femur.Id, PersonalEdits.Title, "My femur, lab 3") == "" && _titleLabel.Text == "My femur, lab 3"
                && PersonalEdits.Load(_editsFileOverride, out _).Show(EditSubject.Scan, femur.Id, PersonalEdits.Title, "") == "My femur, lab 3");
            Check("own text: a bone's own name shows in the bone list; its standard name is kept",
                SetOwnText(EditSubject.Bone, "femur_l", PersonalEdits.Name, "Thigh bone (L)") == "" && FindRow("Thigh bone (L)") != null && FindRow("Femur (left)") == null
                && _pack!.StandardDisplayName(_pack.BoneById("femur_l")!) == "Femur (left)");
            Check("own text: with the scan's title put back, its title is the bone's own name",
                PutBackOwnText(EditSubject.Scan, femur.Id, PersonalEdits.Title) && _titleLabel.Text.StartsWith("Thigh bone (L)"));
            Check("own text: putting back can be taken back", UndoOwnText() && _titleLabel.Text == "My femur, lab 3" && PutBackOwnText(EditSubject.Scan, femur.Id, PersonalEdits.Title));
            PutBackOwnText(EditSubject.Bone, "femur_l", PersonalEdits.Name);
            Check("own text: everything put back, the window shows what the collection gives", _titleLabel.Text == standardTitle && FindRow("Femur (left)") != null && _edits.Count == 0);

            string femurFile = Path.Combine(first, "Femur_L.ply"), femurRenamed = Path.Combine(first, "Femur from the lab.ply");
            _marks.Rate(femur.Id, 3);
            SetOwnText(EditSubject.Scan, femur.Id, PersonalEdits.Note, "Week 3 lab");
            Bookmark femurMark = _bookmarks.Add("Femur, head", femur.Id, new double[] { 0, 0, 0, 1 }, 300, new double[] { 0, 0, 0 });
            Check("rename: a scan of the collection is not renamed", RenameOwnScan(realPack.Specimens[0].Id, "anything").Contains("Only your own"));
            Check("rename: a name already in the folder is refused, and nothing moves", RenameOwnScan(femur.Id, "mystery scan").Contains("already a file") && File.Exists(femurFile));
            string renamed = RenameOwnScan(femur.Id, "Femur from the lab");
            await Frames(3);
            Specimen? afterRename = _pack!.OwnScans.FirstOrDefault(s => s.Provenance.Source == "Your own scan: Femur from the lab.ply");
            Check($"rename: one of the person's own scans is renamed, its file on disk too ({renamed})", renamed == "" && afterRename != null && afterRename.Id != femur.Id
                && File.Exists(femurRenamed) && !File.Exists(femurFile) && ScanById(femur.Id) == null);
            Check("rename: the scan stays on show under its new id, with its rating, bookmark and note", afterRename != null && _specimenOnShow?.Id == afterRename.Id && _subject != null
                && _marks.RatingOf(afterRename.Id) == 3 && femurMark.Scan == afterRename.Id && _edits.NoteOf(EditSubject.Scan, afterRename.Id) == "Week 3 lab" && _lastScan == afterRename.Id
                && _statusLabel.Text.Contains("Femur from the lab.ply"));
            StartReadingFolders();
            await ReadingDone();
            Check($"rename: reading the folders again finds nothing new: the file is known by its new name ({_lastReading})", _lastReading == "Nothing new in the folders." && _pack!.OwnScans.Count() == 4);
            string undone = UndoRename();
            await Frames(3);
            Check($"rename: taken back, the file, the id and everything on it are as before ({undone})", undone == "" && File.Exists(femurFile) && !File.Exists(femurRenamed)
                && ScanById(femur.Id) != null && _marks.RatingOf(femur.Id) == 3 && femurMark.Scan == femur.Id && _specimenOnShow?.Id == femur.Id
                && _edits.NoteOf(EditSubject.Scan, femur.Id) == "Week 3 lab" && UndoRename().Contains("no rename"));
            _bookmarks.Remove(femurMark.Id);
            _marks.Rate(femur.Id, 0);
            PutBackOwnText(EditSubject.Scan, femur.Id, PersonalEdits.Note);
            _editsFileOverride = null;
            _mapStoreOverride = null;
            LoadEdits();
            LoadPack(packCopy);
            SelectInList(femur.Id);
            await Frames(3);

            // ---- Assigning an unknown scan to its bone.
            mystery = _pack.OwnScans.First(s => s.Bone == ContentPack.UnknownBoneId);
            SelectInList(mystery.Id);
            await Frames(3);
            Check("unknown bones: an unknown scan shows under the name Unknown bone", _subject != null && _modelPanel.Model?.BoneName == "Unknown bone");
            OpenAssign();
            await Frames(3);
            Check("unknown bones: the assign window lists every bone", _assignWindow.Visible && _assignWindow.Listed.Count == _pack.Bones.Count);
            _assignWindow.Search = "patella";
            Check("unknown bones: typing shortens the list", _assignWindow.Listed.SequenceEqual(new[] { "patella_l", "patella_r" }) || _assignWindow.Listed.OrderBy(b => b).SequenceEqual(new[] { "patella_l", "patella_r" }));
            await Frames(2);
            await Snapshot("assign-1-search");
            // On the map (G4-uses): a click on the right kneecap chooses it, its side from where it was clicked.
            if (_assignWindow.MapShown)
            {
                for (int i = 0; i < 900 && !_assignWindow.Figure.HasShapes; i++) await Frames(1);
                await Frames(3);
                string onMap = _assignWindow.Figure.FrontOf("patella_r") is { } kneecapAt ? _assignWindow.Figure.ClickAt(kneecapAt) : "";
                await Frames(2);
                Check($"unknown bones: on the whole skeleton beside the list, a click on the right kneecap chooses it, its side from the map; the window names the scan by its file ({onMap}; {_assignWindow.SideLine}; {_assignWindow.Heading})",
                    onMap == "patella_r" && _assignWindow.Chosen == "patella_r" && _assignWindow.SideLine == "side from the map: right"
                    && _assignWindow.Heading == "Assign \u201cmystery scan.ply\u201d to a bone");
                await Snapshot("assign-2-map");
            }
            Check("unknown bones: choosing a bone files the scan under it", _assignWindow.Choose("patella_r"));
            await Frames(3);
            Check("unknown bones: the scan is now with its bone, on show, and the Unknown bones section has gone",
                _pack!.OwnScans.Any(s => s.Id == mystery.Id && s.Bone == "patella_r") && FindRow("Unknown bones") == null
                && _modelPanel.Model?.Specimen.Id == mystery.Id && _modelPanel.Model.Bone.Id == "patella_r" && !_assignWindow.Visible);

            // ---- Removing one of the person's own scans.
            string question = _modelPanel.RemoveQuestion();
            Check("own scans: the question before removing says the original file is not touched", question.Contains("Your original file stays where it is"));
            _modelPanel.AskToRemove();
            _modelPanel.AnswerRemoveQuestion(true);
            await Frames(3);
            Check("own scans: the scan has gone from the app; the file it came from is still there",
                _pack!.OwnScans.All(s => s.Id != mystery.Id) && File.Exists(Path.Combine(first, "mystery scan.ply")) && !Directory.Exists(Path.Combine(store, "specimens", mystery.Id)));
            StartReadingFolders();
            await ReadingDone();
            Check("own scans: a removed scan is not read straight back in", _pack!.OwnScans.Count() == 3 && _library.Files.Any(f => f.State == "removed"));

            // ---- Sources and licences.
            List<string> opened = new();
            _sourcesWindow.OpenLink = opened.Add;
            OpenSources();
            await Frames(3);
            SourceList sources = SourceList.Of(_pack);
            Check("sources: the page lists every scan in the pack with a link to its page and its licence",
                _sourcesWindow.Visible && sources.Scans.Count == realPack.Specimens.Count
                && sources.Scans.All(e => e.PageUrl.Length > 0 && _sourcesWindow.Links.Contains(e.PageUrl) && e.LicenceUrl.Length > 0 && _sourcesWindow.Links.Contains(e.LicenceUrl)));
            Check("sources: it names the places the scans came from, for finding more, and lists the person's own scans apart",
                sources.Places.Count > 0 && sources.Places.All(p => _sourcesWindow.Links.Contains(p.Address)) && sources.Own.Count == 3);
            LinkButton? link = _sourcesWindow.FindChildren("*", "LinkButton", true, false).OfType<LinkButton>().FirstOrDefault();
            link?.EmitSignal(BaseButton.SignalName.Pressed);
            Check("sources: pressing a link opens its address", link != null && opened.Count == 1 && opened[0] == _sourcesWindow.Links[0]);
            // ---- Each part of the page folds away by its heading, and the page opens again as it was left.
            bool partsThere = _sourcesWindow.HeadingOf("collection") != null && _sourcesWindow.HeadingOf("more") != null && _sourcesWindow.HeadingOf("own") != null
                && !_sourcesWindow.IsFolded("collection") && !_sourcesWindow.IsFolded("more") && !_sourcesWindow.IsFolded("own");
            _sourcesWindow.HeadingOf("collection")?.EmitSignal(BaseButton.SignalName.Pressed);
            _sourcesWindow.HeadingOf("own")?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            bool twoFolded = _sourcesWindow.IsFolded("collection") && !_sourcesWindow.IsFolded("more") && _sourcesWindow.IsFolded("own")
                && link != null && !link.IsVisibleInTree() && (_sourcesWindow.HeadingOf("collection")?.Text.StartsWith("+") ?? false);
            await Snapshot("sources-2-parts-folded");
            _sourcesWindow.Hide();
            OpenSources();
            await Frames(2);
            bool keptFolded = _sourcesWindow.IsFolded("collection") && !_sourcesWindow.IsFolded("more") && _sourcesWindow.IsFolded("own");
            _sourcesWindow.HeadingOf("collection")?.EmitSignal(BaseButton.SignalName.Pressed);
            _sourcesWindow.SetFolded("own", false);
            await Frames(2);
            Check($"sources: each part of the page folds away by its heading and comes back, and the page opens as it was left (parts {partsThere}, folded {twoFolded}, kept {keptFolded})",
                partsThere && twoFolded && keptFolded && !_sourcesWindow.IsFolded("collection") && !_sourcesWindow.IsFolded("own"));
            await Snapshot("sources-1-page");

            // ---- The sites under "Finding more scans" (D-091): a person's own list, and hiding the collection's.
            _sitesFileOverride = Path.Combine(project, SiteFile.OwnFileName);
            string packSites = Path.Combine(packCopy, SiteFile.PackFileName);
            OpenSources();
            await Frames(2);
            int sitesAtStart = _sourcesWindow.SiteRows.Count;
            bool fromScans = sitesAtStart > 0 && _sourcesWindow.SiteRows.All(r => r.Shipped && r.FromScans) && _sourcesWindow.FindChild("SiteButtons", true, false) is HBoxContainer;
            _sourcesWindow.AskForNewSite();
            await Frames(2);
            bool editorOpen = _sourcesWindow.SiteEditor.Visible;
            _sourcesWindow.SiteEditor.Type(new Site { Name = "MorphoSource", Address = "morphosource.org", About = "CT scans of bone; check each scan's licence." });
            await Snapshot("sources-3-add-a-site");
            string addProblem = _sourcesWindow.SiteEditor.Save();
            await Frames(2);
            bool addedOwn = addProblem == "" && !_sourcesWindow.SiteEditor.Visible && _sourcesWindow.SiteRows.Count == sitesAtStart + 1
                && _sourcesWindow.SiteRows.Any(r => r.Key == "morphosource.org" && r.Own && !r.Shipped) && File.Exists(_sitesFileOverride) && !File.Exists(packSites)
                && _sourcesWindow.Links.Contains("https://morphosource.org");
            _sourcesWindow.AskForNewSite();
            _sourcesWindow.SiteEditor.Type(new Site { Name = "Again", Address = "https://www.morphosource.org/x" });
            string twice = _sourcesWindow.SiteEditor.Save();
            bool refusedTwice = twice.Contains("already on the list") && _sourcesWindow.SiteEditor.Visible && _sourcesWindow.SiteEditor.Problem == twice;
            _sourcesWindow.SiteEditor.Hide();
            Check($"sites (D-091): a person adds a site to their own list in a small window, kept on their computer, not in the collection; the same site is not added twice (from the scans {fromScans}, window {editorOpen}, added {addedOwn}, twice {refusedTwice})",
                fromScans && editorOpen && addedOwn && refusedTwice);

            string shipped = _sourcesWindow.SiteRows.First(r => r.FromScans).Key, shippedAddress = _sourcesWindow.SiteRows.First(r => r.FromScans).Address;
            _sourcesWindow.ShowPart("more");
            await Frames(4);
            Button? siteMore = _sourcesWindow.FindChild("Site " + shipped.Replace('.', '_'), true, false)?.FindChild("SiteMore", true, false) as Button;
            siteMore?.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(2);
            PopupMenu siteMenu = _sourcesWindow.SiteMenu;
            bool LineDisabled(int id) => siteMenu.GetItemIndex(id) >= 0 && siteMenu.IsItemDisabled(siteMenu.GetItemIndex(id));
            bool studentMenu = siteMore != null && siteMenu.Visible && _sourcesWindow.SiteMenuKey == shipped && LineDisabled(SourcesWindow.SiteChange) && LineDisabled(SourcesWindow.SiteRemove)
                && !LineDisabled(SourcesWindow.SiteHide) && !LineDisabled(SourcesWindow.SiteOpen) && siteMenu.GetItemText(siteMenu.GetItemIndex(SourcesWindow.SiteHide)) == "Hide it";
            await Snapshot("sources-4-site-menu");
            siteMenu.Hide();
            _sourcesWindow.SiteChosen(SourcesWindow.SiteOpen);
            bool openedSite = opened.Count > 0 && opened[^1] == shippedAddress;
            _sourcesWindow.SiteChosen(SourcesWindow.SiteHide);
            await Frames(2);
            bool hiddenAway = _sourcesWindow.SiteRows.Single(r => r.Key == shipped).Hidden && !_sourcesWindow.Links.Contains(shippedAddress)
                && _sourcesWindow.FindChild("ShowHiddenSites", true, false) is CheckBox;
            if (_sourcesWindow.FindChild("ShowHiddenSites", true, false) is CheckBox showHidden) showHidden.ButtonPressed = true;
            await Frames(3);
            bool listedHidden = _sourcesWindow.ShowHiddenSites && _sourcesWindow.Links.Contains(shippedAddress);
            Control? shippedRow = _sourcesWindow.FindChild("Site " + shipped.Replace('.', '_'), true, false) as Control;
            shippedRow?.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = new Vector2(20, 10) });
            await Frames(2);
            bool rightClicked = siteMenu.Visible && siteMenu.GetItemText(siteMenu.GetItemIndex(SourcesWindow.SiteHide)) == "Show it again";
            siteMenu.Hide();
            _sourcesWindow.SiteChosen(SourcesWindow.SiteHide);
            await Frames(3);
            bool shownAgain = !_sourcesWindow.SiteRows.Any(r => r.Hidden) && _sourcesWindow.Links.Contains(shippedAddress) && _sourcesWindow.FindChild("ShowHiddenSites", true, false) == null;
            Check($"sites (D-091): one of the collection's sites can be opened and hidden on this computer, not changed or removed; hidden sites can be listed and shown again, by ⋯ or a right-click (menu {studentMenu}, opened {openedSite}, hidden {hiddenAway}, listed {listedHidden}, right-click {rightClicked}, shown {shownAgain})",
                studentMenu && openedSite && hiddenAway && listedHidden && rightClicked && shownAgain);

            _sourcesWindow.OpenSiteMenu("morphosource.org", Vector2.Zero);
            siteMenu.Hide();
            _sourcesWindow.SiteChosen(SourcesWindow.SiteChange);
            await Frames(2);
            _sourcesWindow.SiteEditor.Type(new Site { Name = "MorphoSource (Duke)", Address = "https://www.morphosource.org/", About = "" });
            string changeProblem = _sourcesWindow.SiteEditor.Save();
            await Frames(2);
            bool changedOwn = changeProblem == "" && _sourcesWindow.SiteRows.Single(r => r.Key == "morphosource.org").Name == "MorphoSource (Duke)" && File.ReadAllText(_sitesFileOverride).Contains("MorphoSource (Duke)");
            _sourcesWindow.OpenSiteMenu("morphosource.org", Vector2.Zero);
            siteMenu.Hide();
            _sourcesWindow.SiteChosen(SourcesWindow.SiteRemove);
            await Frames(2);
            bool removedOwn = _sourcesWindow.SiteRows.All(r => r.Key != "morphosource.org") && !File.ReadAllText(_sitesFileOverride).Contains("morphosource");
            Check($"sites (D-091): a person changes and removes a site of their own (changed {changedOwn}, removed {removedOwn})", changedOwn && removedOwn);

            // Someone building the collection: what they add goes into the collection's list.
            _authoringOverride = true;
            OpenSources();
            await Frames(2);
            _sourcesWindow.AskForNewSite();
            _sourcesWindow.SiteEditor.Type(new Site { Name = "Digital Morphology", Address = "https://digimorph.org/", About = "CT scans of specimens." });
            string builderProblem = _sourcesWindow.SiteEditor.Save();
            await Frames(2);
            _sourcesWindow.OpenSiteMenu(shipped, Vector2.Zero);
            bool builderMenu = !LineDisabled(SourcesWindow.SiteChange) && LineDisabled(SourcesWindow.SiteRemove);
            siteMenu.Hide();
            Check($"sites (D-091): someone building the collection adds to the collection's list, kept with the pack, and may change its sites ({builderProblem})",
                builderProblem == "" && File.Exists(packSites) && File.ReadAllText(packSites).Contains("digimorph.org") && _sourcesWindow.SiteRows.Single(r => r.Key == "digimorph.org").Shipped && builderMenu);
            _authoringOverride = false;
            OpenSources();
            await Frames(2);

            // ---- The engine's, its libraries' and .NET's notices, which must travel with the app.
            bool foldedAtFirst = _sourcesWindow.IsFolded("engine") && _sourcesWindow.NoticesShown == "";
            _sourcesWindow.ShowPart("engine");
            await Frames(3);
            string notices = _sourcesWindow.NoticesShown;
            await Snapshot("sources-5-notices");
            Check($"sources: the engine's licence, each part inside it with its copyright and licence, those licences in full, and .NET's licence and notices are on the page, folded at first ({notices.Length:N0} characters)",
                foldedAtFirst && notices.Contains("Godot Engine") && notices.Contains("Licence: Expat") && notices.Contains("FreeType") && notices.Contains("--- Apache-2.0 ---")
                && notices.Contains("Copyright (c) .NET Foundation and Contributors") && notices.Contains(".NET Runtime uses third-party libraries") && !notices.Contains("is missing from this copy"));
            _sourcesWindow.SetFolded("engine", true);

            // ---- Where the names come from (TA2), and the review scheduler's licence (D-246).
            _sourcesWindow.ShowPart("names");
            await Frames(3);
            await Snapshot("sources-6-names");
            string names = _sourcesWindow.TextOf("names"), review = _sourcesWindow.TextOf("review");
            Check("sources: the names of bones and landmarks are credited to Terminologia Anatomica 2 (FIPAT, 2019; its terms in the public domain), with its page; the review scheduler's MIT licence, from py-fsrs, is on the page in full",
                _sourcesWindow.HeadingOf("names") != null && !_sourcesWindow.IsFolded("names") && names.Contains("Terminologia Anatomica") && names.Contains("public domain")
                && names.Contains(SourcesWindow.Ta2Citation) && _sourcesWindow.Links.Contains(SourcesWindow.Ta2Page)
                && _sourcesWindow.HeadingOf("review") != null && review.Contains("py-fsrs") && review.Contains("Copyright (c) 2022 Open Spaced Repetition")
                && review.Contains("Permission is hereby granted") && !review.Contains("is missing from this copy")
                && _sourcesWindow.Links.Contains(SourcesWindow.FsrsPage) && _sourcesWindow.Links.Contains(SourcesWindow.FsrsLicencePage));
            // The generic skeleton's credit (D-265): the line its licence asks for, the changes made, its pages.
            _sourcesWindow.ShowPart("skeleton");
            await Frames(3);
            await Snapshot("sources-7-skeleton");
            string skeletonWords = _sourcesWindow.TextOf("skeleton");
            Check("sources: the whole skeleton is credited as its licence asks (BodyParts3D, CC BY 4.0), said not to be bone and never a scan, with the changes made to it and its pages",
                realPack.Skeleton is { } generic && _sourcesWindow.HeadingOf("skeleton") != null && skeletonWords.Contains(generic.Credit) && skeletonWords.Contains("not made from bone")
                && skeletonWords.Contains("never listed, studied or measured as a scan") && skeletonWords.Contains("Changed for Bones:") && skeletonWords.Contains("sacrococcygeal joint")
                && _sourcesWindow.Links.Contains(generic.SourcePage) && _sourcesWindow.Links.Contains(generic.LicencePage));
            // The type's line, once on About Bones, is on this page.
            Check("sources: the type the app uses is credited here, Inter by Rasmus Andersson and its licence in full (the line About Bones once had)",
                _sourcesWindow.HeadingOf("type") != null && _sourcesWindow.TextOf("type").Contains("Rasmus Andersson") && _sourcesWindow.TextOf("type").Contains("Open Font Licence")
                && !AboutBonesText().Contains("Rasmus"));
            _sitesFileOverride = null;
            _sourcesWindow.Hide();

            // ---- Help › Licence and usage… and About Bones: the terms in plain words, the authors, and the licence in full.
            OpenLicence();
            await Frames(3);
            LicenceWindow licence = _licenceWindow!;
            licence.OpenLink = opened.Add;
            string terms = licence.PageText;
            bool plainWords = licence.Visible && licence.Headings.Contains("You may") && licence.Headings.Contains("You may not") && licence.Headings.Contains("The licence in full")
                && terms.Contains("Sell Bones, or any part of it") && terms.Contains(Authorship.LicenceName) && terms.Contains("Original authors: " + Authorship.OriginalAuthors)
                && terms.Contains("first and in full") && terms.Contains("beneath them") && terms.Contains("permission in writing") && terms.Contains("not a medical device")
                && terms.Contains("publish its source") && !terms.Contains("license it on other terms");
            bool othersCovered = terms.Contains("CC BY 4.0") && terms.Contains("BodyParts3D") && terms.Contains("Inter") && terms.Contains("py-fsrs") && terms.Contains("Godot");
            bool fullText = licence.LicenceFound && licence.FullText.Contains("Attribution-NonCommercial-ShareAlike 4.0 International Public License")
                && licence.FullText.Contains(Authorship.OriginalAuthors) && licence.FullText.Contains("NonCommercial means not primarily intended for");
            bool licenceLinks = licence.Links.Contains(Authorship.LicencePage) && licence.Links.Contains(Authorship.LicenceCodePage);
            await Snapshot("licence-1-page");
            Check($"licence: Help › Licence and usage… puts the terms in plain words (free for noncommercial use, never sold in whole or in part), names the original authors first and how every copy must credit them, lists what others made under their own licences, and shows the licence in full (words {plainWords}, others {othersCovered}, full {fullText}, links {licenceLinks})",
                plainWords && othersCovered && fullText && licenceLinks);
            licence.Hide();
            OpenAboutBones();
            await Frames(3);
            string aboutWords = _aboutBones?.GetNode<Label>("Words").Text ?? "";
            await Snapshot("about-1-authors");
            _aboutBones?.Hide();
            Check("about: About Bones always names the original authors, first, in full; the contributing authors' list comes beneath them (none yet); the licence in a line",
                aboutWords.Contains("Original authors\n" + Authorship.OriginalAuthors) && aboutWords.IndexOf(Authorship.OriginalAuthors, System.StringComparison.Ordinal) < aboutWords.IndexOf("Licence and usage", System.StringComparison.Ordinal)
                && !aboutWords.Contains("Contributing authors") && aboutWords.Contains(Authorship.CopyrightLine) && aboutWords.Contains("may not be sold"));
            await Frames(1);

            // ---- Managing scans: colours, ratings, setting aside, verifying, and removing for good.
            _marksFileOverride = Path.Combine(project, "scan-marks.json");
            LoadMarks();
            Put(first, "cervical vertebra.ply");
            Put(first, "patella.ply");
            Put(first, "odd thing.ply");
            Put(first, Path.Combine("Lab A", "tibia left.ply"));
            StartReadingFolders();
            await ReadingDone();
            Specimen Own(string fileName) => _pack!.OwnScans.First(s => s.Provenance.Source.EndsWith(fileName));
            Specimen neck = Own("cervical vertebra.ply"), kneecap = Own("patella.ply"), oddThing = Own("odd thing.ply"), tibia = Own("tibia left.ply");
            TreeItem? neckRow = RowWith(SpecimenPrefix + neck.Id), kneecapRow = RowWith(SpecimenPrefix + kneecap.Id), oddRow = RowWith(SpecimenPrefix + oddThing.Id);
            Check("verify: a scan named only 'cervical vertebra' waits under 'Verify' among the cervical vertebrae, not under Unknown bones",
                neck.Bone == ContentPack.UnknownBoneId && neckRow?.GetParent().GetText(0) == "Verify  (1)" && neckRow.GetParent().GetParent().GetText(0).StartsWith("Cervical vertebrae")
                && neckRow.GetTooltipText(0).Contains("one of the cervical vertebrae"));
            Check("verify: a bone of unknown side waits under 'Verify' in the smallest region that holds both sides; a scan with no bone in its name waits under Unknown bones",
                kneecapRow?.GetParent().GetText(0) == "Verify  (1)" && kneecapRow.GetParent().GetParent().GetMetadata(0).AsString() == GroupPrefix + _pack!.NearestGroup(new[] { "patella_l", "patella_r" })
                && oddRow?.GetParent().GetText(0) == "Unknown bones  (1)");
            for (TreeItem? above = neckRow; above != null; above = above.GetParent()) above.Collapsed = false;
            if (neckRow != null) _tree.ScrollToItem(neckRow);
            await Frames(3);
            await Snapshot("manage-1-verify");

            Check("colours: where a scan is from is the folder it sits in under its model folder, and each source has a colour of its own",
                SourceOf(tibia) == "Lab A" && SourceOf(neck) == "first" && SourceOf(Own("RightHumerus.ply")) == "another place"
                && ScanMarks.IsColour(_marks.SourceColour("Lab A")) && _marks.SourceColour("Lab A") != _marks.SourceColour("first")
                && _marks.SourceColour("first") != _marks.SourceColour("another place") && File.Exists(_marksFileOverride));
            Check("colours: the bone list shows a scan's colours beside it", RowWith("tibia_l")?.GetIcon(0) != null && neckRow?.GetIcon(0) != null && RowWith("femur_r")?.GetIcon(0) == null);

            List<(int Id, string Text, bool Available)> ownMenu = ScanMenuNow(tibia.Id), packMenu = ScanMenuNow(realPack.Specimens[0].Id);
            Check("manage: the menu for one of the person's scans offers showing, bookmarking, rating, colour codes, assigning, scale, its file, ignoring and removing",
                new[] { "Show it", "Bookmark it", "Rating", "Colour codes", "Assign to a bone…", "Units and scale…", "About this scan…", "Sources and licences…", "Show its file in its folder", "Ignore it", "Remove…" }
                    .All(text => ownMenu.Any(m => m.Text == text && m.Available)));
            Check("manage: a student may rate, colour and ignore a scan of the collection, but not assign or remove it",
                packMenu.Any(m => m.Id == ScanRating && m.Available) && packMenu.Any(m => m.Id == ScanIgnore && m.Available) && packMenu.Any(m => m.Id == ScanAssign && !m.Available)
                && packMenu.Any(m => m.Id == ScanRemove && !m.Available) && !RemoveScan(realPack.Specimens[0].Id, deleteOriginal: false) && _pack.Specimens.Any(s => s.Id == realPack.Specimens[0].Id));

            // The menu is opened by a right-click on the row; nothing is shown or read for it.
            string shownBefore = _specimenOnShow?.Id ?? "";
            if (RowWith("tibia_l") is { } tibiaRow)
            {
                for (TreeItem? above = tibiaRow.GetParent(); above != null; above = above.GetParent()) above.Collapsed = false;
                _tree.ScrollToItem(tibiaRow);
                await Frames(3);
                Rect2 area = _tree.GetItemAreaRect(tibiaRow, 0);
                Vector2 local = area.Position + new Vector2(Mathf.Min(area.Size.X / 2f, 90f), area.Size.Y / 2f);
                if (_tree.GetItemAtPosition(local) != tibiaRow) local -= _tree.GetScroll();
                Vector2 at = _tree.GlobalPosition + local;
                foreach (bool pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Right : 0 }, inLocalCoords: true);
                await Frames(3);
            }
            bool menuOpened = _scanMenu.Visible && _menuScan == tibia.Id && (_specimenOnShow?.Id ?? "") == shownBefore;
            await Snapshot("manage-2-menu");
            _scanMenu.Hide();
            await Frames(2);
            Check("manage: a right-click on a bone's row opens the menu for its scan, without showing the scan", menuOpened);

            _menuScan = tibia.Id;
            MenuChosen(ScanRate + 4);
            await Frames(2);
            Check("rating: a scan rated four stars shows them in the list, and the bookmarks gain a group of four-star scans",
                _marks.RatingOf(tibia.Id) == 4 && RowWith("tibia_l")?.GetIcon(1) != null
                && _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.StarsPrefix + "4" && g.Scans.SequenceEqual(new[] { tibia.Id })));
            SelectInList(neck.Id);
            await Frames(3);
            _tree.GrabFocus();
            _tree.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Key2, Pressed = true });
            await Frames(3);
            Check("rating: with a scan chosen in the list, a number key from 1 to 5 rates it and 0 takes the rating away", _marks.RatingOf(neck.Id) == 2 && RateScan(neck.Id, 0) && _marks.RatingOf(neck.Id) == 0);

            OpenColourCodes();
            await Frames(3);
            ColourCode fracture = _coloursWindow.AddCode("Fracture", "#ff0000");
            Check("colours: the colour codes window lists every source, and codes of the person's own can be made in it",
                _coloursWindow.Visible && _coloursWindow.SourcesListed.Contains("Lab A") && _coloursWindow.SourcesListed.Contains("first") && _coloursWindow.CodesListed == 1 && _marks.Find(fracture.Id) != null);
            FillScanMenu(_scanMenu, _scanRating, _scanCodes, tibia.Id, forList: true);
            _menuScan = tibia.Id;
            MenuChosen(ScanCode + 0);
            await Frames(2);
            Check("colours: a code put on a scan from its menu is kept, and the bookmarks gain a group for the code, in its colour",
                _marks.Has(tibia.Id, fracture.Id) && AutoGroupsNow().Any(g => g.Id == ScanGroups.CodePrefix + fracture.Id && g.Colour == "#ff0000" && g.Rows.Count == 1 && g.Rows[0].ScanId == tibia.Id)
                && MarksOf(tibia).Count == 2);
            Check("colours: a source's colour changed in the window is the colour of its group in the bookmarks and of its scans in the bone list",
                _coloursWindow.SetSourceColour("Lab A", "#00ff00") && AutoGroupsNow().First(g => g.Id == ScanGroups.SourcePrefix + "Lab A").Colour == "#00ff00"
                && MarksOf(tibia)[0].Colour == "#00ff00" && ScanMarks.Load(_marksFileOverride, out _).SourceColour("Lab A") == "#00ff00");
            await Snapshot("manage-3-colour-codes");
            _coloursWindow.Hide();

            // ---- Several scans chosen at once in the bone list (D-105), with real clicks.
            async Task ClickRow(TreeItem row, MouseButton button, bool control = false, bool shift = false)
            {
                for (TreeItem? above = row.GetParent(); above != null; above = above.GetParent()) above.Collapsed = false;
                _tree.ScrollToItem(row);
                await Frames(3);
                Rect2 area = _tree.GetItemAreaRect(row, 0);
                Vector2 local = area.Position + new Vector2(Mathf.Min(area.Size.X / 2f, 90f), area.Size.Y / 2f);
                if (_tree.GetItemAtPosition(local) != row) local -= _tree.GetScroll();
                Vector2 at = _tree.GlobalPosition + local;
                foreach (bool pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton
                    {
                        ButtonIndex = button, Pressed = pressed, CtrlPressed = control, ShiftPressed = shift, Position = at, GlobalPosition = at,
                        ButtonMask = pressed ? (button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left) : 0,
                    }, inLocalCoords: true);
                await Frames(3);
            }
            bool Tinted(string rowId) => RowWith(rowId) is { } tintedRow && tintedRow.GetCustomBgColor(0) == Bones.Ui.Look.Selected;
            string neckRowId = SpecimenPrefix + neck.Id, oddRowId = SpecimenPrefix + oddThing.Id, kneecapRowId = SpecimenPrefix + kneecap.Id;
            Specimen[] severalThree = { tibia, neck, oddThing };
            SelectInList(tibia.Id);
            await ScanShown();
            await Frames(3);
            await ClickRow(RowWith(neckRowId)!, MouseButton.Left, control: true);
            await ClickRow(RowWith(oddRowId)!, MouseButton.Left, control: true);
            List<string> chosenThree = ListChosenScans();
            Check($"several: Ctrl+click on two more scans chooses all three, tinted as the chosen row is, and shows nothing new (chosen {string.Join(", ", chosenThree)})",
                chosenThree.Count == 3 && severalThree.All(s => chosenThree.Contains(s.Id)) && _specimenOnShow?.Id == tibia.Id && Tinted(neckRowId) && Tinted(oddRowId) && !Tinted("tibia_l"));
            await ClickRow(RowWith(neckRowId)!, MouseButton.Right);
            bool severalMenu = _scanMenu.Visible && _menuScan.Length == 0 && _menuScans.Count == 3 && _scanMenu.GetItemText(0) == "3 scans chosen"
                && _scanMenu.GetItemIndex(ScanShow) < 0 && _scanMenu.GetItemIndex(ScanAssign) < 0 && _scanMenu.GetItemIndex(ScanRating) > 0 && _scanMenu.GetItemIndex(ScanCodes) > 0
                && _scanMenu.GetItemIndex(SeveralIgnore) > 0 && _scanMenu.GetItemIndex(ScanRemove) > 0 && !_scanMenu.IsItemDisabled(_scanMenu.GetItemIndex(ScanRemove)) && _scanMenu.GetItemIndex(ListShowIgnored) > 0;
            await Snapshot("manage-3b-several");
            _scanMenu.Hide();
            await Frames(2);
            Check("several: a right-click on one of them opens the menu for all three (rating, colour codes, ignoring, removing; Show it and Assign stay for one), showing nothing", severalMenu && _specimenOnShow?.Id == tibia.Id);
            MenuChosen(ScanRate + 3);
            await Frames(2);
            Check("several: a rating chosen there is given to all three, and they stay chosen when the list is drawn again",
                severalThree.All(s => _marks.RatingOf(s.Id) == 3) && ListChosenScans().Count == 3 && Tinted(oddRowId) && _scanMenu.GetItemIndex(ScanRating) >= 0);
            FillSeveralMenu(_scanMenu, _scanRating, _scanCodes, _menuScans);
            bool sharedRating = _scanMenu.GetItemText(_scanMenu.GetItemIndex(ScanRating)) == "Rating  (3 of 5, all)" && _scanRating.IsItemChecked(_scanRating.GetItemIndex(ScanRate + 3));
            int fractureLine = _scanCodes.GetItemIndex(ScanCode + 0);
            bool oneHasIt = fractureLine >= 0 && !_scanCodes.IsItemChecked(fractureLine) && _scanCodes.GetItemText(fractureLine) == "Fracture  (1 of 3)";
            MenuChosen(ScanCode + 0);
            await Frames(2);
            bool allHaveIt = severalThree.All(s => _marks.Has(s.Id, fracture.Id));
            FillSeveralMenu(_scanMenu, _scanRating, _scanCodes, _menuScans);
            bool tickedForAll = _scanCodes.IsItemChecked(_scanCodes.GetItemIndex(ScanCode + 0));
            MenuChosen(ScanCode + 0);
            await Frames(2);
            Check($"several: the menu says the rating they share; a colour code carried by one of them is put on all three, and taken off all three when all carry it (shared {sharedRating}, one {oneHasIt}, all {allHaveIt}, ticked {tickedForAll})",
                sharedRating && oneHasIt && allHaveIt && tickedForAll && severalThree.All(s => !_marks.Has(s.Id, fracture.Id)));
            _tree.GrabFocus();
            _tree.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Key5, Pressed = true });
            await Frames(3);
            bool keyRatedAll = severalThree.All(s => _marks.RatingOf(s.Id) == 5);
            _tree.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Key0, Pressed = true });
            await Frames(3);
            Check("several: with them chosen, a number key rates all three and 0 takes their ratings away", keyRatedAll && severalThree.All(s => _marks.RatingOf(s.Id) == 0));
            FillSeveralMenu(_scanMenu, _scanRating, _scanCodes, _menuScans);
            bool ignoreOffered = _scanMenu.GetItemIndex(SeveralIgnore) > 0 && _scanMenu.GetItemIndex(SeveralStopIgnoring) < 0;
            MenuChosen(SeveralIgnore);
            await Frames(2);
            bool allSetAside = severalThree.All(s => _marks.IsIgnored(s.Id)) && RowWith(oddRowId) == null && RowWith(neckRowId) == null && ListChosenScans().Count == 0;
            MenuChosen(SeveralStopIgnoring);
            await Frames(2);
            Check($"several: set aside together they leave the list and are no longer chosen; brought back together they are listed again (offered {ignoreOffered}, aside {allSetAside})",
                ignoreOffered && allSetAside && severalThree.All(s => !_marks.IsIgnored(s.Id)) && RowWith(oddRowId) != null && RowWith(neckRowId) != null);
            await ClickRow(RowWith(neckRowId)!, MouseButton.Left, control: true);
            await ClickRow(RowWith(oddRowId)!, MouseButton.Left, control: true);
            bool chosenAgain = ListChosenScans().Count == 3;
            await ClickRow(RowWith(oddRowId)!, MouseButton.Left, control: true);
            bool oddTakenOut = ListChosenScans().Count == 2 && !ListChosenScans().Contains(oddThing.Id) && !Tinted(oddRowId);
            await ClickRow(RowWith(kneecapRowId)!, MouseButton.Left);
            await ScanShown();
            await Frames(3);
            Check($"several: Ctrl+click on one already chosen takes it out; a plain click shows a scan and chooses it alone, the others let go (again {chosenAgain}, out {oddTakenOut})",
                chosenAgain && oddTakenOut && _specimenOnShow?.Id == kneecap.Id && ListChosenScans().SequenceEqual(new[] { kneecap.Id }) && !Tinted(neckRowId) && !Tinted("tibia_l"));
            await ClickRow(RowWith(oddRowId)!, MouseButton.Left, shift: true);
            List<string> range = ListChosenScans();
            Check($"several: Shift+click chooses every scan from the last one clicked to this one, as the list shows them, showing nothing new (chosen {string.Join(", ", range)})",
                range.Count >= 3 && range.Contains(oddThing.Id) && range.Contains(neck.Id) && range.Contains(kneecap.Id) && !range.Contains(tibia.Id) && _specimenOnShow?.Id == kneecap.Id && Tinted(oddRowId));
            _tree.EmitSignal(Control.SignalName.GuiInput, new InputEventKey { Keycode = Key.Escape, Pressed = true });
            await Frames(3);
            Check("several: Escape lets them go, the scan on show's row still chosen", _listChosen.Count == 0 && ListChosenScans().SequenceEqual(new[] { kneecap.Id }) && !Tinted(oddRowId));
            // Put back as the checks after these expect: the four-star tibia with its code, the neck on show.
            _marks.Rate(tibia.Id, 4);
            _marks.Assign(tibia.Id, fracture.Id, true);
            MarksChanged();
            SelectInList(neck.Id);
            await ScanShown();
            await Frames(3);

            Check("groups: the bookmarks list a group for unknown bones, one of scans to verify, and one for each source",
                _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.UnknownId && g.Scans.SequenceEqual(new[] { oddThing.Id }))
                && _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.VerifyId && g.Scans.Count == 2)
                && _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.SourcePrefix + "Lab A") && _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.SourcePrefix + "another place"));
            _bookmarksPanel.SetAutoGroupOpen(ScanGroups.SourcePrefix + "Lab A", true);
            _bookmarksPanel.SetAutoGroupOpen(ScanGroups.VerifyId, true);
            await Frames(2);
            Check("groups: a scan in one of the app's groups is shown at a click", _bookmarksPanel.ChooseAutoScan(ScanGroups.SourcePrefix + "Lab A", tibia.Id));
            await ScanShown();
            await Frames(3);
            Check("groups: and the scan is then on show and chosen in the bone list", _specimenOnShow?.Id == tibia.Id && _tree.GetSelected()?.GetMetadata(0).AsString() == "tibia_l");
            await Snapshot("manage-4-groups");

            // Setting a scan aside.
            Check("ignore: a scan set aside leaves the bone list and every group, and its bone shows as having no scan on show",
                SetIgnored(tibia.Id, true) && RowWith("tibia_l")?.GetIcon(0) == null && ScanShownFor("tibia_l") == null
                && _bookmarksPanel.AutoGroupsListed.All(g => !g.Scans.Contains(tibia.Id)) && _pack.Specimens.Any(s => s.Id == tibia.Id));
            SetViewPart(ViewPartNamed("Ignored scans"), true);
            await Frames(2);
            Check("ignore: with ignored scans on show it is listed again, dimmed, and in a group of ignored scans",
                _showIgnored && RowWith("tibia_l")?.GetIcon(0) != null && ScanShownFor("tibia_l")?.Id == tibia.Id
                && _bookmarksPanel.AutoGroupsListed.Any(g => g.Group == ScanGroups.IgnoredId && g.Scans.SequenceEqual(new[] { tibia.Id })));
            Check("ignore: it can be brought back, and nothing of it was lost",
                ScanMenuNow(tibia.Id).Any(m => m.Id == ScanIgnore && m.Text == "Stop ignoring it") && SetIgnored(tibia.Id, false) && _marks.RatingOf(tibia.Id) == 4 && _marks.Has(tibia.Id, fracture.Id));
            SetViewPart(ViewPartNamed("Ignored scans"), false);

            // The whole skeleton is the bone list's first row: part of the app, shown from it, with nothing of it to rate, set aside or remove.
            await Frames(2);
            TreeItem? firstRow = _tree.GetRoot()?.GetFirstChild();
            List<(int Id, string Text, bool Available)> wholeMenu = ScanMenuNow(SkeletonEntry);
            bool wholeFirst = firstRow != null && firstRow.GetMetadata(0).AsString() == SkeletonEntry && firstRow.GetText(0) == SkeletonRowName
                && wholeMenu.Count == 1 && wholeMenu[0].Id == ScanShow && wholeMenu[0].Available;
            FillScanMenu(_scanMenu, _scanRating, _scanCodes, SkeletonEntry, forList: true);
            bool wholeMenuDrawn = _scanMenu.GetItemText(0) == SkeletonRowName && _scanMenu.GetItemIndex(ScanIgnore) < 0 && _scanMenu.GetItemIndex(ScanRemove) < 0
                && _scanMenu.GetItemIndex(ScanRating) < 0 && _scanMenu.GetItemIndex(ListShowIgnored) > 0;
            _menuScan = SkeletonEntry;
            MenuChosen(ScanShow);
            await Frames(3);
            bool wholeShown = _mapOnShow && _specimenOnShow == null && _tree.GetSelected()?.GetMetadata(0).AsString() == SkeletonEntry;
            OnBoneListInput(new InputEventKey { Pressed = true, Keycode = Key.Delete });
            await Frames(2);
            bool deleteKept = RowWith(SkeletonEntry) != null && _mapOnShow && !_marks.IsIgnored(SkeletonEntry);
            bool noSample = !ScansLines().Any(l => l.Text.Contains("ample")) && FindRow("Sample") == null;
            Check($"whole skeleton: the bone list's first row, its menu showing it and nothing to rate, ignore or remove; chosen, it shows the whole skeleton; Delete leaves it; no sample scan anywhere (first {wholeFirst}, menu {wholeMenuDrawn}, shown {wholeShown}, kept {deleteKept}, no sample {noSample})",
                wholeFirst && wholeMenuDrawn && wholeShown && deleteKept && noSample);
            // How Bones opens: every group of the list closed, the whole skeleton on show, its row chosen.
            Dictionary<string, bool> openBefore = new(_listOpen);
            SelectInList(tibia.Id);
            await ScanShown();
            await Frames(2);
            bool openLastWas = _openLastAtStart;
            _openLastAtStart = false;
            StartOnWholeSkeleton();
            await Frames(3);
            List<TreeItem> groups = RowsWithRows();
            bool startClosed = groups.Count > 0 && groups.All(r => r.Collapsed);
            bool startOnMap = _mapOnShow && _specimenOnShow == null && _tree.GetSelected()?.GetMetadata(0).AsString() == SkeletonEntry;
            FillBoneList();
            await Frames(2);
            bool staysClosed = RowsWithRows().All(r => r.Collapsed);
            await Snapshot("start-1-whole-skeleton");
            _openLastAtStart = openLastWas;
            Check($"start: Bones opens on the whole skeleton with its row chosen, every group of the bone list closed, and they stay closed when the list is filled again ({groups.Count} groups; closed {startClosed}, map {startOnMap}, kept {staysClosed})",
                startClosed && startOnMap && staysClosed);
            _listOpen.Clear();
            foreach ((string key, bool open) in openBefore) _listOpen[key] = open;
            FillBoneList();
            SelectInList(tibia.Id);
            await ScanShown();
            await Frames(2);

            // Settling a scan that waits to be verified.
            OpenAssignFor(neck);
            await Frames(3);
            Check("verify: assigning starts from what the scan's name says: the cervical vertebrae are listed",
                _assignWindow.Visible && _assignWindow.Search == "cervical" && _assignWindow.Listed.Contains("c4") && _assignWindow.Listed.Count < 12);
            _assignWindow.Choose("c4");
            await Frames(3);
            Check("verify: once assigned the scan is with its bone, and the 'Verify' group among the cervical vertebrae has gone",
                _pack!.OwnScans.Any(s => s.Id == neck.Id && s.Bone == "c4") && RowWith(VerifyPrefix + "cervical") == null && RowWith("c4")?.GetIcon(0) != null);

            // Removing, with and without deleting the original file.
            string oddFile = Path.Combine(first, "odd thing.ply"), kneecapFile = Path.Combine(first, "patella.ply");
            int filesBefore = Directory.GetFiles(first, "*", SearchOption.AllDirectories).Length;
            AskToRemoveScan(oddThing.Id);
            Check("remove: for one of the person's scans the question offers to delete the original file too, and names it",
                RemoveQuestionNow == (oddThing.Id, true) && _removeOriginal.Text.Contains(oddFile) && RemoveScanQuestion(oddThing).Contains("unless you tick the box"));
            Check("remove: removed with the box ticked and the second question answered, the scan goes and its original file is deleted for good; no other file is touched",
                RemoveScan(oddThing.Id, deleteOriginal: true) && _pack!.OwnScans.All(s => s.Id != oddThing.Id) && !File.Exists(oddFile)
                && Directory.GetFiles(first, "*", SearchOption.AllDirectories).Length == filesBefore - 1 && _lastRemoval.Contains("deleted for good") && _library.Files.All(f => f.Scan != oddThing.Id));
            Check("remove: removed without the box ticked, the scan goes and the original file stays",
                RemoveScan(kneecap.Id, deleteOriginal: false) && _pack!.OwnScans.All(s => s.Id != kneecap.Id) && File.Exists(kneecapFile) && _lastRemoval.Contains("was not touched"));
            Check("remove: what was marked on a removed scan goes with it, and the scan on show stays on show", _marks.RatingOf(oddThing.Id) == 0 && _specimenOnShow?.Id == neck.Id && _subject != null && _tree.GetSelected()?.GetMetadata(0).AsString() == "c4");
            StartReadingFolders();
            await ReadingDone();
            Check("remove: neither scan is read back in", _pack!.OwnScans.All(s => s.Id != oddThing.Id && !s.Provenance.Source.EndsWith("patella.ply") && !s.Provenance.Source.EndsWith("odd thing.ply")));

            // Removing several at once (D-105): asked once, naming how many; the pack read again once.
            Put(first, "scapula left.ply");
            Put(first, "clavicle left.ply");
            StartReadingFolders();
            await ReadingDone();
            Specimen shoulderBlade = Own("scapula left.ply"), collarBone = Own("clavicle left.ply");
            TreeItem? RowOf(Specimen scan) => RowWith(SpecimenPrefix + scan.Id) ?? RowWith(scan.Bone);
            string shoulderFile = Path.Combine(first, "scapula left.ply"), collarFile = Path.Combine(first, "clavicle left.ply");
            await ClickRow(RowOf(shoulderBlade)!, MouseButton.Left);
            await ScanShown();
            await Frames(3);
            await ClickRow(RowOf(collarBone)!, MouseButton.Left, control: true);
            await ClickRow(RowOf(collarBone)!, MouseButton.Right);
            bool twoInMenu = _scanMenu.Visible && _menuScans.Count == 2 && _scanMenu.GetItemText(_scanMenu.GetItemIndex(ScanRemove)) == "Remove 2 scans…";
            _scanMenu.Hide();
            await Frames(2);
            MenuChosen(ScanRemove);
            Check($"remove: two of the person's scans chosen together are asked about once, naming both and how many, with their two original files offered (menu {twoInMenu}, asked {RemoveManyQuestionNow})",
                twoInMenu && RemoveManyQuestionNow == (2, 2) && _removeScanDialog.DialogText.StartsWith("Remove these 2 scans?") && _removeScanDialog.DialogText.Contains("scapula left.ply")
                && _removeScanDialog.DialogText.Contains("clavicle left.ply") && _removeOriginal.Text.Contains("2 original files") && _removeScanDialog.OkButtonText == "Remove 2 scans");
            Check($"remove: removed together without the box ticked, both go and their files stay; the scan on show among them is put away ({_lastRemoval})",
                RemoveScans(_removingMany.ToList(), deleteOriginal: false) == 2 && _pack!.OwnScans.All(s => s.Id != shoulderBlade.Id && s.Id != collarBone.Id)
                && File.Exists(shoulderFile) && File.Exists(collarFile) && _lastRemoval == "2 scans were removed. Your original files were not touched." && _subject == null && _removingMany.Count == 0);
            StartReadingFolders();
            await ReadingDone();
            Check("remove: neither of the two is read back in", _pack!.OwnScans.All(s => !s.Provenance.Source.EndsWith("scapula left.ply") && !s.Provenance.Source.EndsWith("clavicle left.ply")));
            SelectInList(neck.Id);
            await ScanShown();
            await Frames(3);
            _marksFileOverride = null;
            LoadMarks();

            // ---- Someone building the content: a folder that feeds the pack.
            _authoringOverride = true;
            string forPack = Path.Combine(project, "for the pack");
            Put(forPack, Path.Combine("human-vomer", "Vomer.ply"));
            Put(forPack, Path.Combine("odd-bone", "Thing.ply"));
            File.WriteAllText(Path.Combine(forPack, "credits.txt"),
                "\"Human vomer\" (https://example.org/models/vomer) by Example Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n"
                + "\"Odd bone\" (https://example.org/models/odd) by Example Author is licensed under Creative Commons Attribution (http://creativecommons.org/licenses/by/4.0/).\n");
            OpenModelFolders();
            await Frames(2);
            _foldersWindow.SetChoices(includeSubfolders: true, forPack: true, realBone: true, method: "Surface scan");
            _foldersWindow.AddFolder(forPack);
            await ReadingDone();
            List<Specimen> inPack = SpecimenStore.Read(packCopy);
            Check("pack folder: a scan with a settled bone and a credit line that allows it goes into the pack, flagged for review",
                inPack.Count == realPack.Specimens.Count + SpecimenStore.Read(realPack.Directory).Count(s => s.Generic) + 1 && inPack.Any(s => s.Bone == "vomer" && s.Provenance.PageUrl == "https://example.org/models/vomer" && s.Review.Length > 0));
            Specimen? odd = _pack!.OwnScans.FirstOrDefault(s => s.Bone == ContentPack.UnknownBoneId);
            Check("pack folder: a scan whose bone is not settled waits under Unknown bones instead", odd != null && FindRow("Unknown bones  (1)") != null);
            await Snapshot("folders-3-builder");
            _foldersWindow.Hide();
            if (odd != null)
            {
                SelectInList(odd.Id);
                await Frames(3);
                OnAssigned(odd.Id, "hyoid");
                await Frames(3);
                inPack = SpecimenStore.Read(packCopy);
                Check("pack folder: once assigned, that scan moves into the pack and its personal copy is put away",
                    inPack.Any(s => s.Bone == "hyoid") && _pack!.OwnScans.All(s => s.Id != odd.Id) && FindRow("Unknown bones") == null
                    && _modelPanel.Model is { IsOwn: false } && _modelPanel.Model.Bone.Id == "hyoid");
            }

            // ---- A model still in the archive it was downloaded as: unpacked beside the archive, then read.
            {
                string zipFolder = Path.Combine(project, "zipped downloads"), zipMaking = Path.Combine(project, "zip-making");
                Directory.CreateDirectory(zipFolder);
                Directory.CreateDirectory(Path.Combine(zipMaking, "source"));
                File.Copy(ball, Path.Combine(zipMaking, "source", "sternum.ply"), overwrite: true);
                File.WriteAllText(Path.Combine(zipMaking, "readme.txt"), "about this model");
                string sternumZip = Path.Combine(zipFolder, "sternum scan.zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(zipMaking, sternumZip);
                File.WriteAllText(Path.Combine(zipFolder, "not an archive.zip"), "plain words");
                int ownBefore = _pack!.OwnScans.Count();
                _foldersWindow.SetChoices(includeSubfolders: false);
                bool zipFolderAdded = _foldersWindow.AddFolder(zipFolder);
                await ReadingDone();
                await Frames(2);
                Specimen? fromZip = _pack!.OwnScans.FirstOrDefault(s => s.Provenance.Source.EndsWith("sternum.ply"));
                Check($"model folders: a model in a .zip is unpacked into a folder beside the archive and read from there, without the folders inside being asked for ({_lastReading}; added {zipFolderAdded}, bone {fromZip?.Bone}, own {_pack.OwnScans.Count() - ownBefore} more)",
                    zipFolderAdded && File.Exists(Path.Combine(zipFolder, "sternum scan", "source", "sternum.ply")) && File.Exists(sternumZip)
                    && fromZip is { Bone: "sternum" } && _pack.OwnScans.Count() == ownBefore + 1 && ScanById(fromZip.Id) != null && Listed(fromZip));
                Check("model folders: an archive that cannot be unpacked is counted as failed with its reason, and the rest are still read",
                    _library.Files.Any(f => f.State == "failed" && f.File.EndsWith("not an archive.zip") && f.Note.Contains("could not be unpacked")) && _lastReading.Contains("1 could not be read"));
                StartReadingFolders();
                await ReadingDone();
                Check($"model folders: read again, the archive's scan is not read twice and the failed archive is not counted again ({_lastReading})", _pack!.OwnScans.Count() == ownBefore + 1 && _lastReading == "Nothing new in the folders.");
            }
        }
        finally
        {
            _foldersWindow.Hide();
            _assignWindow.Hide();
            _sourcesWindow.Hide();
            _sourcesWindow.OpenLink = address => OS.ShellOpen(address);
            _authoringOverride = null;
            _ownStoreOverride = null;
            _notesFolderOverride = null;
            _marksFileOverride = null;
            _sitesFileOverride = null;
            _editsFileOverride = null;
            _mapStoreOverride = null;
            _showIgnored = false;
            LoadMarks();
            LoadEdits();
            _coloursWindow.Hide();
            _scanMenu.Hide();
            LoadLibrary();
            try { Directory.Delete(project, recursive: true); }
            catch (IOException) { }
        }

        LoadPack();
        ShowTestShape();
        Check("model folders self-test: the real pack was not touched, and no folders or scans of the person's own are left behind",
            File.ReadAllText(Path.Combine(_packDirectory, "specimens.json")) == realRecords && _library.Folders.Count == 0 && !_pack!.OwnScans.Any());

        await GenericModelsSelfTest(Check);
    }
}
