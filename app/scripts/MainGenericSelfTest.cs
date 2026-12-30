// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Study;
using Bones.Data;
using Bones.View;
using Godot;

namespace Bones;

/// <summary>
/// Self-test of the collection's generic models (D-300, D-315): BodyParts3D's
/// model of each bone and tooth, listed under its bone after the real scans,
/// always called generic, and never left out: counted in the panel and in the
/// list, coloured on the whole skeleton, opened from it where a bone has no
/// real scan, and studied as the real scans are. The other checks run on the
/// collection's real scans alone.
/// </summary>
public partial class Main
{
    /// <summary>The self-test's older checks were written for a collection of real scans only: they run with the generic models hidden.</summary>
    private bool _genericHiddenForChecks;

    private async Task GenericModelsSelfTest(System.Action<string, bool> Check)
    {
        bool wasHidden = _genericHiddenForChecks;
        _genericHiddenForChecks = false;
        try
        {
            LoadPack();
            FillBoneListNow();
            await Frames(2);
            ContentPack pack = _pack!;
            List<Specimen> generic = pack.Specimens.Where(s => s.Generic).ToList();
            int modelled = pack.Bones.Count(b => pack.SpecimensOf(b.Id).Count > 0), real = pack.Bones.Count(b => pack.HasRealScan(b.Id));
            string heading = _leftDock.Subtitle.Text, region = RowWith(GroupPrefix + "skeleton")?.GetText(0) ?? "";
            int inRegion = pack.BonesInGroup("skeleton").Count(b => pack.SpecimensOf(b.Id).Count > 0);
            Check($"generic models: the collection carries BodyParts3D's model of each bone and tooth ({generic.Count}), and they count: the Skeleton panel says \"{heading}\", pointed at how many have a real scan ({real}), and a region its own (\"{region}\")",
                generic.Count >= 200 && modelled > 220 && pack.BonesWithModel() == modelled && pack.BonesScannedInPack() == real && heading.StartsWith($"{modelled} of {pack.Bones.Count} bones")
                && _leftDock.Subtitle.TooltipText.Contains($"Real scans of {real}, and BodyParts3D's generic models of ") && region.EndsWith($"({inRegion}/{pack.BonesInGroup("skeleton").Count})") && inRegion > 190);

            // The bone list: a bone with a real scan lists it first, then its generic model; one with only the generic model opens it from its own row.
            TreeItem? humerus = RowWith("humerus_l");
            List<string> under = new();
            for (TreeItem? child = humerus?.GetFirstChild(); child != null; child = child.GetNext()) under.Add(child.GetText(0));
            TreeItem? femur = RowWith("femur_r");
            Check($"generic models: in the bone list a bone's real scan comes first and its generic model after, called generic ({string.Join(" | ", under)})",
                under.Count == 2 && under[0].Contains("Andreas Kontny") && under[1].StartsWith("generic model, not bone") && under[1].Contains("BodyParts3D")
                && femur != null && femur.GetChildCount() == 0);

            // The whole skeleton as the way to every bone: a click opens the real scan where there is one, else the generic model.
            ShowWholeSkeleton("femur_r");
            await Frames(2);
            bool mapCard = _mapOnShow && _mapChosen == "femur_r";
            (int has, int with, int none, int missing) = SkeletonMap.Counts(pack, s => _marks.IsIgnored(s.Id));
            string legend = _wholeLegendText!.Text;
            _mapChosen = "";
            ColourWholeSkeleton();
            Color ColourOf(string bone) => (_mapMeshes[bone].MaterialOverride as StandardMaterial3D)?.AlbedoColor ?? Colors.Black;
            bool coloured = ColourOf("femur_r") == SkeletonLook.Bone && ColourOf("humerus_l") == SkeletonLook.Ivory && ColourOf("coccyx") == SkeletonLook.Grey;
            await Snapshot("generic-0-map");
            OpenFromMap("femur_r");
            await ScanShown();
            await ViewSettled();
            bool femurOpened = _specimenOnShow?.Id == "femur_r_bp3d" && !_mapOnShow && _subject != null && _statusLabel.Text.Contains("generic model, not bone");
            await Snapshot("generic-1-femur-from-the-map");
            ShowWholeSkeleton("humerus_l");
            await Frames(2);
            OpenFromMap("humerus_l");
            await ScanShown();
            await Frames(2);
            bool humerusOpened = _specimenOnShow?.Id == "humerus_l_kontny";
            ShowWholeSkeleton("coccyx");
            await Frames(2);
            OpenFromMap("coccyx");
            await Frames(2);
            bool coccyxRow = _specimenOnShow == null || _specimenOnShow.Bone != "coccyx";
            string[] opens = new[] { "humerus_l", "femur_r", "coccyx" }.Select(b => OpenItsWords(MapScanToOpen(b))).ToArray();
            Check($"generic models: from the whole skeleton a bone opens its real scan where it has one (the humerus), else its generic model (the femur), shown as generic; a bone with neither opens its row (the coccyx); the menu's line says which ({string.Join(" | ", opens)})",
                mapCard && femurOpened && humerusOpened && coccyxRow && opens.SequenceEqual(new[] { "Open its scan", "Open its generic model", "Open its scan" }) && MapScanToOpen("coccyx") == null);
            Check($"generic models: the whole skeleton counts them and gives them a colour of their own, beside the real scans ({legend.Replace('\n', ' ')}; coloured {coloured})",
                coloured && has == real && with == modelled - real && has + with + none + missing == pack.Bones.Count
                && legend.Contains($"Real scan   {has}") && legend.Contains($"Generic model   {with}") && legend.Contains($"Neither yet   {none}") && legend.Contains($"Not in the map   {missing}"));

            // Startup: the whole skeleton, its row first in the list, with the generic models there.
            StartOnWholeSkeleton();
            await Frames(3);
            bool start = _mapOnShow && _tree.GetRoot()?.GetFirstChild()?.GetMetadata(0).AsString() == SkeletonEntry;
            await Snapshot("generic-2-start");
            Check("generic models: Bones still opens on the whole skeleton, its row first in the bone list", start);

            // The list's filter: a bone with a generic model alone is kept, one with nothing is not.
            _boneFilters.On = BoneFilterScanned;
            FillBoneListNow();
            await Frames(2);
            bool kept = RowWith("femur_r") != null && RowWith("humerus_l") != null && RowWith("coccyx") == null && _boneFilters.ButtonAt(BoneFilterScanned).Text.StartsWith("With a model");
            _boneFilters.On = BoneFilterAll;
            FillBoneListNow();
            await Frames(2);
            Check("generic models: With a model, over the bone list, keeps every bone that has a real scan or a generic model", kept && RowWith("coccyx") != null);

            // Marks on them: a long bone of few and large triangles, and a flat one.
            await MarkSurfaceSelfTest(Check, "metatarsal_1_r_bp3d");
            await MarkSurfaceSelfTest(Check, "scapula_r_bp3d");

            await GenericStudySelfTest(Check, pack, modelled);

            // The windows that count a source's models, and the credits.
            OpenColourCodes();
            await Frames(2);
            string counted = _coloursWindow.CountListed("BodyParts3D"), scans = _coloursWindow.CountListed("UNCG Imaging Lab");
            _coloursWindow.Hide();
            Check($"generic models: the Colour codes window counts a source's generic models by that name, not as scans (BodyParts3D: {counted}; UNCG Imaging Lab: {scans})",
                counted == $"{generic.Count} generic models" && scans == "2 scans");

            OpenSources();
            await Frames(2);
            bool credited = _sourcesWindow.HeadingOf("collection")?.Text.Contains($"({pack.Specimens.Count(s => !s.Generic && !pack.IsOwn(s))})") == true
                && _sourcesWindow.TextOf("skeleton").Contains($"({generic.Count})") && _sourcesWindow.TextOf("skeleton").Contains("not scans of real bone");
            _sourcesWindow.Hide();
            Check("generic models: Sources and licences lists the real scans apart, and credits the generic models with the whole skeleton (BodyParts3D, CC BY 4.0)", credited);
        }
        finally
        {
            _genericHiddenForChecks = wasHidden;
            LoadPack();
            FillBoneListNow();
            ShowTestShape();
        }
    }

    /// <summary>Study on the generic models (D-315): the planner offers every bone that has one, and a question on one is asked, said to be generic, and marked as any other.</summary>
    private async Task GenericStudySelfTest(System.Action<string, bool> Check, ContentPack pack, int modelled)
    {
        string folder = Path.Combine(Path.GetTempPath(), "bones-generic-study-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        (string? folderWas, string? dayWas) = (_studyFolderOverride, _studyDayOverride);
        try
        {
            _studyFolderOverride = folder;
            _studyDayOverride = "2026-12-28";
            _studyReadyMadeOverride = Path.Combine(PackLocator.PacksDirectory(), "human-adult");
            _studyLoaded = false;
            _studyReview = null;
            _sessionSeedOverride = 7;

            List<StudyScanSource> sources = StudyScanSources();
            Check($"generic models: study draws on every one of them, and on the real scans ({sources.Count} in all)",
                sources.Count == pack.Specimens.Count(s => pack.BoneById(s.Bone) != null) && sources.Count(s => s.Specimen.Generic) == pack.Specimens.Count(s => s.Generic));

            // The planner: the outline counts the bones there is something to ask about; one bone says what there is of it.
            SetLeftShown(LeftStudy, true);
            await Frames(2);
            OpenPlan();
            await PlanCounted();
            string Count(string row) => _planOutline.GetNodeOrNull<HBoxContainer>("Row_" + row)?.GetNode<Label>("Count").Text ?? "(no row)";
            int bones = pack.BonesInGroup("skeleton").Count(b => pack.SpecimensOf(b.Id).Count > 0);
            string whole = Count("skeleton"), teeth = Count("dentition"), line = _planMapLine?.Text ?? "", detail = _planDetail.Text;
            await Snapshot("generic-3-planner");
            _planFind.Text = "femur";
            FillPlanOutline();
            string femur = Count("bone_femur");
            _planFind.Text = "humerus";
            FillPlanOutline();
            string humerus = Count("bone_humerus");
            _planFind.Text = "";
            FillPlanOutline();
            Check($"generic models: the planner counts them: the skeleton {whole}, the teeth {teeth}; the femur {femur}, the humerus {humerus}; \"{line}\"; a session is drawn {detail}",
                whole == $"{bones} bones" && teeth.EndsWith(" teeth") && femur == "2 generic" && humerus == "1 scan, 2 generic" && line.EndsWith($"{modelled} with a model") && detail.Contains("generic models"));
            ClosePlan();
            await Frames(2);

            // A question on a bone that has only its generic models.
            StudyOptions options = new() { Length = 1 };
            options.Regions.Add("femur");
            options.Choice(StudyKinds.Side).On = false;
            // Started from the whole skeleton, as Bones opens, with the right edge open but for the map.
            _rightDock.Collapsed = false;
            ShowWholeSkeleton();
            await Frames(2);
            bool foldedForMap = _mapOnShow && _rightDock.Collapsed;
            StartStudySession(options, "The femur");
            await SessionReady();
            bool folded = _rightDock.Collapsed;
            _rightDock.Collapsed = false;
            await Frames(2);
            bool foldedAgain = _rightDock.Collapsed && _lastNotice.Contains("until you answer");
            bool asked = _session?.Current is { Kind: QuestionKind.NameBone } question && pack.Specimens.First(s => s.Id == question.SpecimenId) is { Generic: true } && _specimenOnShow?.Id == question.SpecimenId;
            string title = _titleLabel.Text, status = _statusLabel.Text;
            bool plainBall = !_gizmo.EndsAreNamed;
            await Snapshot("generic-4-question");
            bool right = false;
            if (_session?.Current != null)
            {
                SessionTestAnswer(true);
                await Frames(2);
                right = _session?.LastAnswer is { Right: true };
            }
            string after = _statusLabel.Text;
            Check($"generic models: a session asks about one as about a scan, saying that it is generic and hiding its name, and the ball's names for its directions, until it is answered (\"{title}\"); then it is named, with where it is from",
                asked && plainBall && _gizmo.EndsAreNamed && title.Contains("A generic model, not bone") && !title.Contains("emur") && status == "" && right && after.Contains("generic model, not bone"));
            _rightDock.Collapsed = false;
            await Frames(2);
            bool openOnceAnswered = !_rightDock.Collapsed;
            EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            Check($"study: a session started from the whole skeleton keeps the right edge folded, as it lists the bone's landmarks; opened before the answer it folds again and says why; it opens once the question is answered, and is open again at the end ({foldedForMap}, {folded}, {foldedAgain}, {openOnceAnswered}, {!_rightDock.Collapsed})",
                foldedForMap && folded && foldedAgain && openOnceAnswered && !_rightDock.Collapsed);

            // Its side asked: the names on the ball, the named views and Display's direction marks would tell it.
            StudyOptions Only(params string[] kinds)
            {
                StudyOptions only = new() { Length = 0 };
                only.Regions.Add("femur");
                foreach (StudyKind kind in StudyKinds.All) only.Choice(kind.Id).On = kinds.Contains(kind.Id);
                return only;
            }
            bool TellsSide(string words) => words.Contains("left", System.StringComparison.OrdinalIgnoreCase) || words.Contains("right", System.StringComparison.OrdinalIgnoreCase);
            bool marksWere = _directionMarksShown;
            SetDirectionMarks(true);
            StartStudySession(Only(StudyKinds.Side), "Its side");
            await SessionReady();
            bool sideAsked = _session?.Current is { Kind: QuestionKind.SideOfBone };
            bool keptBack = !_gizmo.EndsAreNamed && !_directionMarks.Visible && !TellsSide(_titleLabel.Text) && _statusLabel.Text == "";
            bool fromFront = OrientationOnShow() is { } sits && new Basis(_rig.OrientationGoal).Z.Dot(V(AnatomicalFrame.ViewOf(sits, BodyDirection.Anterior).From)) > 0.99f;
            await Snapshot("generic-5-side");
            if (_session?.Current != null) SessionTestAnswer(true);
            await Frames(2);
            bool given = _session?.LastAnswer is { Right: true } && _gizmo.EndsAreNamed && _directionMarks.Visible;
            EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            Check($"generic models: a bone's side can be asked on one, seen from the front; the ball, the named views and the direction marks keep back what would tell it, and have it again once it is answered (asked {sideAsked}, kept back {keptBack}, from the front {fromFront}, given back {given})",
                sideAsked && keptBack && fromFront && given);

            // Put in position, then its side asked on the same bone: the marks are the front and the top alone until it is told, and the title does not tell it.
            StartStudySession(Only(StudyKinds.Orient, StudyKinds.Side), "In position");
            await SessionReady();
            bool orient = _session?.Current is { Kind: QuestionKind.OrientBone };
            if (orient) SessionOrientDone();
            await Frames(3);
            bool two = SessionThen() is { Kind: QuestionKind.SideOfBone } && _directionMarks.Visible && _directionMarks.Count == 2 && !_gizmo.EndsAreNamed;
            string then = _titleLabel.Text;
            await Snapshot("generic-6-then-side");
            if (SessionThen() is { } next) SessionThenChoice(next.Correct);
            await Frames(3);
            bool three = _session?.LastAnswer is { Right: true, Question.Kind: QuestionKind.SideOfBone } && _directionMarks.Visible && _directionMarks.Count == 3 && _gizmo.EndsAreNamed;
            EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            SetDirectionMarks(marksWere);
            await Frames(2);
            Check($"generic models: one is put in position, and its side asked after, with nothing on the view or in the title telling it (\"{then}\"); told, the third mark comes (position {orient}, two marks {two}, three {three})",
                orient && two && three && then.Contains("generic model, not bone") && then.EndsWith("its side stays hidden until you answer") && !TellsSide(then));

            // A bone with no side: its name keeps its capitals inside the sentence, and the title speaks of how it sits.
            StudyOptions vertebra = Only(StudyKinds.Orient);
            vertebra.Regions.Clear();
            vertebra.Regions.Add("t3");
            StartStudySession(vertebra, "A vertebra");
            await SessionReady();
            (string prompt, string sitting) = (_session?.Current?.Prompt ?? "", _titleLabel.Text);
            EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            Check($"generic models: a vertebra put in position is called by its name, and has no side to hide (\"{prompt}\"; \"{sitting}\")",
                prompt == "Put this T3 vertebra in anatomical position" && sitting.EndsWith("how it sits is hidden until you answer"));

            // Compare after a miss: the bone chosen beside the one asked about, its generic model called so.
            StartStudySession(Only(StudyKinds.Bone), "A miss");
            await SessionReady();
            SessionName("tibia");
            await Frames(2);
            string told = _sessionVerdict.Text + " " + _sessionAdvice.Text;
            SessionCompare();
            await Frames(2);
            string beside = _side?.RightWords ?? "";
            if (_side is { FromMiss: true }) SessionCompare();
            EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            await Frames(2);
            Check($"generic models: a miss names both bones (\"{told}\"), and Compare calls the generic model beside it by that name (\"{beside}\")",
                told == "Not quite: it is the femur. That is the tibia." && beside.StartsWith("Tibia") && beside.Contains("its generic model: Tibia"));

            // Put in position, traced, painted and labelled on one whose triangles are large: the answers a scan of real bone takes.
            _sessionSeedOverride = null;
            await SessionAnswersOnBoneSelfTest((what, ok) => Check("on a generic model: " + what, ok), "metatarsal_1_r_bp3d");
            _sessionSeedOverride = 7;

            // An exam paper drawn from everything: its first page counts what its stations are on by name, and a station on a generic model says so.
            OpenPaperFirst(new StudyPaper { Name = "Everything", Draw = StationDraw.Afresh, Count = 12 });
            for (int i = 0; i < 2400 && _paperMade == null; i++) await Frames(1);
            await Frames(2);
            int on = _paperMade?.Questions.Select(q => q.SpecimenId).Distinct().Count(id => ScanById(id) is { Generic: true }) ?? 0;
            string stations = _paperFirstStations.Text;
            StartPaper();
            await SessionReady();
            bool said = _session?.Current is { } station && ScanById(station.SpecimenId) is { Generic: var isGeneric } && _titleLabel.Text.Contains("A generic model, not bone") == isGeneric && _rightDock.Collapsed;
            if (StudySessionOn) EndStudySession(toTheEnd: false);
            await Frames(2);
            Check($"generic models: an exam paper has stations on them, and says so ({stations}; a station's title {said})",
                stations.StartsWith("12, on ") && stations.EndsWith(on == 1 ? "1 generic model" : $"{on} generic models") && on > 0 && said && !PaperOn);
        }
        finally
        {
            if (StudySessionOn) EndStudySession();
            if (_sessionEndOn) SessionEndBack();
            ClosePlan();
            _sessionSeedOverride = null;
            _sessionOver = null;
            _sessionOverRecord = null;
            _studyFolderOverride = folderWas;
            _studyDayOverride = dayWas;
            _studyReadyMadeOverride = null;
            _studyLoaded = false;
            _studyReview = null;
            _studyStale = true;
            StartLeftAsStarted();
            await Frames(2);
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
        }
    }
}
