// SPDX-License-Identifier: CC-BY-NC-SA-4.0
// Bones. Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski (original authors) and the contributing authors in app/CONTRIBUTORS.txt.
// Free for noncommercial use; not to be sold, in whole or in part. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bones.Core;
using Bones.Core.Import;
using Bones.Core.Import.Sources;
using Godot;

namespace Bones.Import;

/// <summary>
/// A four-step form for adding a scan to the content pack: the file, which
/// bone it is, where it came from, and a final check. Nothing is written to
/// the pack until the last step, and an import that fails leaves the pack as
/// it was.
///
/// The first step can start from a model's page address: the page's own
/// record then fills in the title, author and licence, and the downloaded
/// archive is found, filed under downloads/ and unpacked.
/// </summary>
public partial class ImportWizard : Control
{
    /// <summary>Raised after a scan has been added, with the new specimen's id.</summary>
    public event Action<string>? Imported;
    /// <summary>Raised when the form is closed, whether or not anything was imported.</summary>
    public event Action? Closed;

    private static readonly string[] StepTitles = { "The scan file", "Which bone", "Where it came from", "Check and import" };
    private static readonly string[] LicenceChoices = { "CC BY 4.0", "CC0 / public domain", "CC BY-SA 4.0", "Other (type it below)" };
    private static readonly string[] MethodChoices = { "CT", "micro-CT", "Laser scan", "Structured-light scan", "Photogrammetry", "Other (describe it below)" };
    private static readonly (string Label, string Unit)[] UnitChoices = { ("Millimetres", "mm"), ("Centimetres", "cm"), ("Metres", "m"), ("Inches", "in") };

    private ContentPack _pack = null!;
    private string _packDirectory = "";
    private readonly IImportServices _services = new EngineImportServices();

    private int _step;
    private ScanFacts? _facts;
    private string _scanFile = "";
    private string _textureFile = "";
    private bool _textureDeclined;
    private Task<ScanFacts>? _inspecting;
    private Task<SourceRecord>? _lookingUp;
    private Task<(string Archive, ExtractResult Result)>? _unpacking;
    /// <summary>A converted copy being fetched through the source's download service.</summary>
    private Task<string>? _downloading;
    /// <summary>The file fetched through the download service, while it is the one in use; otherwise empty.</summary>
    private string _convertedCopy = "";
    private SourceRecord? _record;
    private PageReading? _reading;
    private Task<byte[]>? _fetchingPicture;
    private string _recordProblem = "";
    private string _archive = "";
    private string _archiveNote = "";
    private string _downloadHint = "";
    private List<string> _scanChoices = new();
    private Task<ImportOutcome>? _importing;
    private volatile string _stage = "";
    private string _lastImportedId = "";
    private bool _building;

    private Label _title = null!;
    private readonly List<Control> _pages = new();
    private Label _problems = null!;
    private Button _back = null!, _next = null!, _cancel = null!;

    // Step 1
    private Label _scanPath = null!, _scanFacts = null!, _texturePath = null!, _recordText = null!, _recordCaution = null!;
    private TextureRect _picture = null!;
    private LineEdit _address = null!;
    private Button _lookUp = null!, _openPage = null!, _useDownload = null!, _fetchCopy = null!;
    private LineEdit _token = null!;
    private CheckBox _rememberToken = null!;
    private Control _serviceBox = null!;
    private OptionButton _scanChoice = null!;
    private Button _chooseTexture = null!, _noTexture = null!;
    private FileDialog _scanDialog = null!, _textureDialog = null!;
    // Step 2
    private LineEdit _boneFilter = null!, _age = null!, _condition = null!, _individual = null!;
    private ItemList _boneList = null!;
    private Label _pageBone = null!;
    private OptionButton _kind = null!;
    private string _boneId = "";
    // Step 3
    private TextEdit _credit = null!;
    private LineEdit _source = null!, _pageUrl = null!, _licenceOther = null!, _methodDetail = null!, _downloaded = null!;
    private OptionButton _licence = null!, _method = null!, _units = null!;
    private Label _unitsNote = null!;
    private CheckBox _unitsChecked = null!;
    private StatedUnits _statedUnits = StatedUnits.None;
    /// <summary>What the form says about the file's units, and whether the "checked" box is ticked. For checking.</summary>
    public string UnitsNote => _unitsNote.Text;
    public string UnitsChosen => UnitChoices[Math.Clamp(_units.Selected, 0, UnitChoices.Length - 1)].Unit;
    private CheckBox _writtenPermission = null!;
    private Label _licenceNote = null!;
    // Step 4
    private Label _summary = null!, _progress = null!;
    private TextEdit _review = null!;
    private CheckBox _realBone = null!, _licenceConfirmed = null!;
    private Label _realEvidence = null!, _licenceEvidence = null!;
    // Result
    private Control _resultPage = null!;
    private Label _resultText = null!;
    private Button _showBone = null!, _another = null!;

    public bool IsBusy => _inspecting != null || _importing != null || _lookingUp != null || _unpacking != null || _downloading != null;
    /// <summary>True when the scan in use is the source's converted copy, fetched through its download service.</summary>
    public bool UsesConvertedCopy => _convertedCopy.Length > 0;
    /// <summary>What the form says beside the page's record when something needs attention.</summary>
    public string RecordCaution => _recordCaution.Text;
    /// <summary>For the self-test: where the API token is remembered, in place of the person's own settings.</summary>
    public string? TokenFileForTesting { get; set; }
    public ScanFacts? Facts => _facts;
    /// <summary>What the source page's own record says, once it has been looked up.</summary>
    public SourceRecord? Record => _record;
    /// <summary>What was recognised in the page's title and tags: the bone, the side, the kind of specimen.</summary>
    public PageReading? Reading => _reading;
    /// <summary>True once the page's own picture of the model is showing.</summary>
    public bool ShowsPicture => _picture.Visible && _picture.Texture != null;
    public string BoneId => _boneId;
    public string ScanFile => _scanFile;
    /// <summary>Whether the scan file has the triangle count the page gives; null when there is nothing to compare.</summary>
    public bool? FileMatchesPage => MatchesPage();

    /// <summary>For the self-test: stands in for the internet.</summary>
    public System.Net.Http.HttpMessageHandler? WebForTesting { get; set; }
    /// <summary>For the self-test: stands in for the person's Downloads folder.</summary>
    public string? BrowserDownloadsForTesting { get; set; }
    public ImportOutcome? LastOutcome { get; private set; }

    public override void _Ready()
    {
        Visible = false;
        // Fill the whole window and take every click, so nothing behind can be touched.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        BuildInterface();
    }

    /// <summary>Show the form, starting from an empty first step.</summary>
    public void Open(ContentPack pack, string packDirectory, string preselectedBoneId = "")
    {
        _pack = pack;
        _packDirectory = packDirectory;
        ResetFields();
        _boneId = pack.BoneById(preselectedBoneId) != null ? preselectedBoneId : "";
        FillBoneList();
        GoTo(0);
        Visible = true;
    }

    public void Close()
    {
        if (_importing != null) return;   // Never abandon a half-written import.
        Visible = false;
        Closed?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_inspecting is { IsCompleted: true } inspecting)
        {
            _inspecting = null;
            if (inspecting.IsCompletedSuccessfully) OnInspected(inspecting.Result);
            else OnInspectFailed(inspecting.Exception?.GetBaseException().Message ?? "The file could not be read.");
        }

        if (_lookingUp is { IsCompleted: true } lookingUp)
        {
            _lookingUp = null;
            if (lookingUp.IsCompletedSuccessfully) OnLookedUp(lookingUp.Result);
            else OnLookUpFailed(lookingUp.Exception?.GetBaseException().Message ?? "The page could not be read.");
        }

        if (_fetchingPicture is { IsCompleted: true } fetching)
        {
            _fetchingPicture = null;
            // The picture only helps a person see that it is the right model; without it nothing is lost.
            if (fetching.IsCompletedSuccessfully) ShowPicture(fetching.Result);
        }

        if (_downloading != null)
        {
            _scanFacts.Text = _stage.Length > 0 ? _stage + "…" : "Downloading…";
            if (_downloading.IsCompleted)
            {
                Task<string> downloading = _downloading;
                _downloading = null;
                if (downloading.IsCompletedSuccessfully)
                {
                    ChooseScan(downloading.Result);
                    _convertedCopy = downloading.Result;
                    Refresh();
                }
                else
                {
                    _scanFacts.Text = "";
                    _downloadHint = downloading.Exception?.GetBaseException().Message ?? "The file could not be fetched.";
                    Refresh();
                }
            }
        }

        if (_unpacking != null)
        {
            _scanFacts.Text = _stage.Length > 0 ? _stage + "…" : "Unpacking…";
            if (_unpacking.IsCompleted)
            {
                Task<(string Archive, ExtractResult Result)> unpacking = _unpacking;
                _unpacking = null;
                if (unpacking.IsCompletedSuccessfully) OnUnpacked(unpacking.Result.Archive, unpacking.Result.Result);
                else OnInspectFailed(unpacking.Exception?.GetBaseException().Message ?? "The archive could not be unpacked.");
            }
        }

        if (_importing != null)
        {
            _progress.Text = _stage.Length > 0 ? _stage + "…" : "Working…";
            if (_importing.IsCompleted)
            {
                Task<ImportOutcome> importing = _importing;
                _importing = null;
                OnImportFinished(importing.IsCompletedSuccessfully
                    ? importing.Result
                    : new ImportOutcome { Ok = false, Error = importing.Exception?.GetBaseException().Message ?? "The import failed." });
            }
        }
    }

    // ---- Step 1: the file ----------------------------------------------------

    // -- Starting from a page address

    /// <summary>Read the source page's own record for this address and fill the form from it.</summary>
    public void LookUp(string address)
    {
        if (_lookingUp != null) return;
        _address.Text = address.Trim();
        _record = null;
        _reading = null;
        _fetchingPicture = null;
        _picture.Texture = null;
        _picture.Visible = false;
        _recordProblem = "";
        _downloadHint = "";
        _recordText.Text = "Reading the page…";
        System.Net.Http.HttpMessageHandler? web = WebForTesting;
        string wanted = _address.Text;
        _lookingUp = Task.Run(async () => await SketchfabSource.LookUpAsync(wanted, web));
        Refresh();
    }

    private void OnLookedUp(SourceRecord record)
    {
        _record = record;
        if (record.CreditLine.Length > 0)
        {
            _credit.Text = record.CreditLine;
            FillFromCredit(onlyEmptyFields: false);
        }
        else
        {
            _source.Text = record.Author.Length > 0 ? $"{record.Author}, \"{record.Title}\"" : record.Title;
            _pageUrl.Text = record.PageUrl;
        }
        if (record.SuggestedMethod.Length > 0)
        {
            int method = Array.FindIndex(MethodChoices, m => m.Equals(record.SuggestedMethod, StringComparison.OrdinalIgnoreCase));
            if (method >= 0)
            {
                _method.Selected = method;
                _methodDetail.Text = "named on the page: " + record.SuggestedMethodBasis;
            }
        }
        ApplyReading(PageReading.Read(_pack, record));

        if (record.ThumbnailUrl.Length > 0)
        {
            System.Net.Http.HttpMessageHandler? web = WebForTesting;
            string address = record.ThumbnailUrl;
            _fetchingPicture = Task.Run(async () => await SketchfabSource.FetchPictureAsync(address, web));
        }
        Refresh();
    }

    /// <summary>
    /// Fill the "which bone" step from what the page's title and tags say.
    /// Only what the page states is filled in; what it leaves open goes into
    /// the note for the anatomist.
    /// </summary>
    private void ApplyReading(PageReading reading)
    {
        _reading = reading;
        _building = true;
        _boneFilter.Text = "";
        // A bone the page settles is filled in; otherwise a choice already made is left alone.
        if (reading.BoneId.Length > 0) _boneId = reading.BoneId;

        _kind.Selected = (int)reading.Kind;
        if (reading.Age.Length > 0) _age.Text = reading.Age;

        List<string> notes = _review.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        foreach (string note in reading.ReviewNotes)
            if (!notes.Contains(note)) notes.Add(note);
        _review.Text = string.Join("\n", notes);
        _building = false;
        FillBoneList();
    }

    private void ShowPicture(byte[] bytes)
    {
        if (bytes.Length < 4) return;
        Image image = new();
        // The file says what it is in its first bytes; the address is not relied on.
        Error read = bytes[0] == 0xFF && bytes[1] == 0xD8 ? image.LoadJpgFromBuffer(bytes)
            : bytes[0] == 0x89 && bytes[1] == 0x50 ? image.LoadPngFromBuffer(bytes)
            : bytes[0] == 0x52 && bytes[1] == 0x49 ? image.LoadWebpFromBuffer(bytes)
            : Error.FileUnrecognized;
        if (read != Error.Ok || image.GetWidth() == 0) return;
        _picture.Texture = ImageTexture.CreateFromImage(image);
        _picture.Visible = true;
    }

    private void OnLookUpFailed(string message)
    {
        _record = null;
        _recordProblem = message;
        Refresh();
    }

    /// <summary>Where the browser saves downloads on this computer.</summary>
    private string BrowserDownloads() => BrowserDownloadsForTesting
        ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Downloads");

    /// <summary>
    /// Find the archive downloaded from the page that was looked up: first in
    /// the project's downloads folder, then where the browser saves files.
    /// </summary>
    public bool UseDownloadedArchive()
    {
        if (_record == null || IsBusy) return false;
        string root = DownloadsFolder.Root(_packDirectory);
        string found = DownloadsFolder.FindArchive(_record.Slug, new[] { DownloadsFolder.AuthorFolder(root, _record.Author), BrowserDownloads() });
        if (found.Length == 0)
        {
            _downloadHint = $"No file named {_record.Slug}.zip was found yet. Press \"Open the download page\", download the original format there, then press this again. "
                + "Or choose the file yourself below.";
            Refresh();
            return false;
        }
        ChooseScan(found);
        return true;
    }

    // -- The source's download service

    /// <summary>Where the API token is remembered on this computer. Test runs never touch the person's own.</summary>
    private string TokenFile()
    {
        if (TokenFileForTesting != null) return TokenFileForTesting;
        string[] arguments = OS.GetCmdlineUserArgs();
        return Array.IndexOf(arguments, "--selftest") >= 0 || arguments.Any(a => a.StartsWith("--screenshots=")) ? "" : "user://sketchfab.cfg";
    }

    /// <summary>Put a remembered token back in its field. It is kept in the app's own settings folder on this computer, never in the project.</summary>
    private void LoadToken()
    {
        string file = TokenFile();
        ConfigFile settings = new();
        string token = file.Length > 0 && settings.Load(file) == Error.Ok ? settings.GetValue("sketchfab", "api_token", "").AsString() : "";
        _token.Text = token;
        _rememberToken.SetPressedNoSignal(token.Length > 0);
    }

    /// <summary>Remember the token if asked to, and forget a remembered one if not.</summary>
    private void KeepOrForgetToken()
    {
        string file = TokenFile();
        if (file.Length == 0) return;
        ConfigFile settings = new();
        bool had = settings.Load(file) == Error.Ok && settings.GetValue("sketchfab", "api_token", "").AsString().Length > 0;
        string token = _rememberToken.ButtonPressed ? _token.Text.Trim() : "";
        if (token.Length == 0 && !had) return;
        settings.SetValue("sketchfab", "api_token", token);
        settings.Save(file);
    }

    /// <summary>Put an API token in the form, as a person would by typing it, and say whether to remember it.</summary>
    public void SetToken(string token, bool remember)
    {
        _token.Text = token;
        _rememberToken.ButtonPressed = remember;
        KeepOrForgetToken();
        Refresh();
    }

    /// <summary>
    /// Fetch the looked-up model through the source's download service,
    /// signed in with the person's own API token. What comes is the site's
    /// converted copy (GLB, or glTF in a zip), not the author's original
    /// file; the scan's record says so. The file is kept with the author's
    /// other downloads and then used like any other.
    /// </summary>
    public bool FetchConvertedCopy()
    {
        if (_record == null || IsBusy || _token.Text.Trim().Length == 0) return false;
        KeepOrForgetToken();
        string token = _token.Text.Trim(), uid = _record.Uid, slug = _record.Slug;
        string root = DownloadsFolder.Root(_packDirectory);
        string folder = DownloadsFolder.AuthorFolder(root, _record.Author);
        System.Net.Http.HttpMessageHandler? web = WebForTesting;
        _downloadHint = "";
        _stage = "Asking the download service";
        _downloading = Task.Run(async () =>
        {
            DownloadOffer offer = await SketchfabSource.RequestDownloadAsync(uid, token, web);
            return await SketchfabSource.DownloadAsync(offer, folder, slug, stage => _stage = stage, web);
        });
        Refresh();
        return true;
    }

    // -- The file

    /// <summary>
    /// Use this scan file, or this downloaded archive. An archive is filed
    /// under the project's downloads folder (when its page is known) and
    /// unpacked, including an archive inside it; the scan found inside is used.
    /// </summary>
    public void ChooseScan(string path)
    {
        _scanChoices = new List<string>();
        _archive = "";
        _archiveNote = "";
        _downloadHint = "";
        _convertedCopy = "";
        if (!ArchiveExtractor.IsArchive(path))
        {
            UseScanFile(path);
            return;
        }

        _scanFile = "";
        _facts = null;
        _scanPath.Text = path;
        _stage = "Unpacking";
        string root = DownloadsFolder.Root(_packDirectory);
        string author = _record?.Author ?? "";
        _unpacking = Task.Run(() =>
        {
            // With the page known, the archive is kept with that author's other downloads.
            string archive = author.Length > 0 ? DownloadsFolder.Place(path, root, DownloadsFolder.AuthorFolder(root, author)) : path;
            return (archive, ArchiveExtractor.Extract(archive, stage => _stage = stage));
        });
        Refresh();
    }

    private void OnUnpacked(string archive, ExtractResult result)
    {
        _archive = archive;
        _scanChoices = result.ScanFiles;
        string where = ShortPath(result.Folder);
        _archiveNote = (result.FilesWritten > 0 ? $"Unpacked into {where}." : $"Already unpacked in {where}.")
            + (result.FilesKept > 0 ? $" {result.FilesKept} file{(result.FilesKept == 1 ? "" : "s")} already there differ from the archive's and were left as they are." : "");
        if (result.ScanFiles.Count == 0)
        {
            string holds = result.OtherKinds.Count > 0 ? " It holds: " + string.Join(", ", result.OtherKinds) + "." : "";
            _scanPath.Text = ShortPath(archive) + "\n" + _archiveNote;
            OnInspectFailed($"No scan file (OBJ, PLY, STL, GLB or glTF) was found in this archive.{holds}");
            return;
        }
        _scanChoice.Clear();
        foreach (string file in result.ScanFiles)
            _scanChoice.AddItem($"{Path.GetFileName(file)}   ({new FileInfo(file).Length / 1048576.0:0.0} MB)");
        _scanChoice.Selected = 0;
        UseScanFile(result.ScanFiles[0]);
    }

    /// <summary>A path inside the project is shown from the project folder down; others in full.</summary>
    private string ShortPath(string path)
    {
        string project = Path.GetFullPath(Path.Combine(_packDirectory, "..", ".."));
        string relative = Path.GetRelativePath(project, path);
        return relative.StartsWith("..") || Path.IsPathRooted(relative) ? path : relative;
    }

    private void UseScanFile(string path)
    {
        _scanFile = path;
        _facts = null;
        _textureFile = "";
        _textureDeclined = false;
        _scanPath.Text = ShortPath(path) + (_archiveNote.Length > 0 ? "\n" + _archiveNote : "");
        _scanFacts.Text = "Reading the file…";
        _texturePath.Text = "";
        _inspecting = Task.Run(() => ImportPipeline.Inspect(path));
        Refresh();
    }

    private void OnInspected(ScanFacts facts)
    {
        _facts = facts;
        // Does the file itself say which units it uses? Most do not.
        _statedUnits = UnitsInFile.Find(_scanFile);
        _textureFile = facts.TexturePath;
        if (facts.CreditLine.Length > 0 && _credit.Text.Trim().Length == 0)
        {
            _credit.Text = facts.CreditLine;
            FillFromCredit(onlyEmptyFields: true);
        }
        // A credit line found beside the scan names its page: offer it for the look-up.
        if (_record == null && _address.Text.Trim().Length == 0)
        {
            string page = CreditLine.Parse(_credit.Text).PageUrl;
            if (SketchfabSource.IsSketchfabAddress(page)) _address.Text = page;
        }
        FillUnits();
        Refresh();
    }

    private void OnInspectFailed(string message)
    {
        _facts = null;
        _scanFacts.Text = (_scanFile.Length > 0 ? "This file could not be read. " : "") + message;
        Refresh();
    }

    /// <summary>What the scan file holds, and whether it is the file the page describes.</summary>
    private void DescribeScan()
    {
        if (_facts == null || _inspecting != null || _unpacking != null) return;
        if (_facts.Triangles == 0)
        {
            _scanFacts.Text = "This file has points but no triangles. A point cloud has to be turned into a surface before it can be imported.";
            return;
        }
        string reduce = _facts.Triangles > ImportPipeline.DisplayTriangleBudget
            ? $" It is denser than can be shown smoothly, so it will be reduced to about {ImportPipeline.DisplayTriangleBudget:N0} triangles for display. No point is moved, and the distance from the original is measured and recorded."
            : "";
        string normals = _facts.HasNormals ? "" : " The file has no surface normals; they will be worked out from the triangles.";
        _scanFacts.Text = $"{_facts.Triangles:N0} triangles, {_facts.Points:N0} points.{PageMatch()}{reduce}{normals}";
    }

    /// <summary>True, false, or null when there is nothing to compare: does the file have the page's triangle count?</summary>
    private bool? MatchesPage() =>
        _record == null || _facts == null || _record.Triangles <= 0 || _facts.Triangles <= 0 ? null : _record.Triangles == _facts.Triangles;

    private string PageMatch() => MatchesPage() switch
    {
        true => " This is the file the page describes: the triangle counts are the same.",
        false => $" CHECK: the page gives {_record!.Triangles:N0} triangles, so this may be a different version or a converted copy of the model.",
        _ => "",
    };

    private string SourceCheck()
    {
        if (_record == null) return "";
        string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return MatchesPage() switch
        {
            true => $"Checked against {_record.Site}'s record for the page on {today}: {_record.Triangles:N0} triangles on the page and in the file.",
            false => $"{_record.Site}'s record for the page, read on {today}, gives {_record.Triangles:N0} triangles; the file imported has {_facts!.Triangles:N0}.",
            _ => $"Licence and credit read from {_record.Site}'s record for the page on {today}.",
        } + " " + _record.Details(today) + SideSentence();
    }

    /// <summary>True when the bone chosen is the one the page names, with the side the page states.</summary>
    private bool SideIsFromPage => _reading is { SideStated: true, BoneId.Length: > 0 } && _reading.BoneId == _boneId;

    private string SideSentence() => SideIsFromPage ? " The side of the body is as the page's title states it." : "";

    private void DescribeRecord()
    {
        _lookUp.Disabled = _lookingUp != null || _address.Text.Trim().Length == 0;
        _openPage.Visible = _record != null;
        _useDownload.Visible = _record != null;
        _serviceBox.Visible = _record != null;
        _fetchCopy.Disabled = _record == null || !_record.Downloadable || IsBusy || _token.Text.Trim().Length == 0;
        _fetchCopy.TooltipText = Bones.Ui.Tips.Text(_token.Text.Trim().Length == 0
            ? "Enter your Sketchfab API token first"
            : "Fetch Sketchfab's converted copy of this model (GLB, or glTF in a zip) through its download service, file it under downloads and use it. This is not the author's original file");
        _scanChoice.Visible = _scanChoices.Count > 1;

        List<string> cautions = new();
        if (_lookingUp != null)
        {
            _recordText.Text = "Reading the page…";
        }
        else if (_record == null)
        {
            _recordText.Text = "";
            if (_recordProblem.Length > 0) cautions.Add(_recordProblem);
        }
        else
        {
            string licence = _record.Licence.Length > 0 ? _record.Licence : "none on record";
            string description = _record.Description.Length > 320 ? _record.Description[..320] + "…" : _record.Description;
            string points = _record.Points > 0 ? $", {_record.Points:N0} points" : "";
            string published = _record.Published.Length > 0 ? $"  Published {_record.Published}." : "";
            string tags = _record.Tags.Count > 0 ? "\nTags: " + string.Join(", ", _record.Tags.Take(14)) + (_record.Tags.Count > 14 ? ", …" : "") : "";
            _recordText.Text = $"\"{_record.Title}\" by {_record.Author}.  Licence: {licence}.  {_record.Triangles:N0} triangles{points}.{published}\n"
                + (description.Length > 0 ? $"The page says: {description}" : "The page has no description.") + tags
                + (_reading != null ? "\n" + _reading.Summary : "");

            (bool allowed, string message) = ImportRules.CheckLicence(_record.Licence, false);
            if (!allowed) cautions.Add(message);
            // A page that says "not a real bone" is listed with the problems at the foot of the form.
            if (_record.NotRealWording.Length == 0 && !_record.SaysReal)
                cautions.Add("The page does not say that this is a real bone. Find out before importing.");
            if (!_record.Downloadable) cautions.Add("The page does not offer this model for download.");
        }
        if (_downloadHint.Length > 0) cautions.Add(_downloadHint);
        _recordText.Visible = _recordText.Text.Length > 0;
        _recordCaution.Text = string.Join("\n", cautions);
        _recordCaution.Visible = cautions.Count > 0;
    }

    public void ChooseTexture(string path)
    {
        _textureFile = path;
        _textureDeclined = false;
        Refresh();
    }

    private void DeclineTexture()
    {
        _textureFile = "";
        _textureDeclined = true;
        Refresh();
    }

    private void DescribeTexture()
    {
        if (_facts == null || _facts.Triangles == 0)
        {
            _texturePath.Text = "";
        }
        else if (!_facts.HasTextureCoordinates)
        {
            _texturePath.Text = _facts.HasPointColours
                ? "Colour: stored per point in the scan file."
                : "Colour: none. This scan will be shown in a plain neutral tone.";
        }
        else if (_textureFile.Length > 0)
        {
            _texturePath.Text = "Colour image: " + ShortPath(_textureFile);
        }
        else
        {
            _texturePath.Text = _textureDeclined
                ? "Colour image: none. The scan will be shown without its colour."
                : "Colour image: not found beside the scan. Choose it, or continue without colour.";
        }
        bool canHaveTexture = _facts is { HasTextureCoordinates: true, Triangles: > 0 };
        _chooseTexture.Visible = canHaveTexture;
        _noTexture.Visible = canHaveTexture && !_textureDeclined;
    }

    // ---- Step 2: which bone --------------------------------------------------

    private void FillBoneList()
    {
        string filter = _boneFilter.Text.Trim();
        _boneList.Clear();
        // With nothing typed, the bones that fit the page's title come first.
        List<string> fits = filter.Length == 0 && _reading != null ? _reading.Candidates : new List<string>();
        IEnumerable<Bone> bones = fits.Count == 0 ? _pack.Bones
            : _pack.Bones.Where(b => fits.Contains(b.Id)).Concat(_pack.Bones.Where(b => !fits.Contains(b.Id)));
        foreach (Bone bone in bones)
        {
            string name = _pack.BoneDisplayName(bone);
            if (filter.Length > 0
                && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                && !bone.Latin.Contains(filter, StringComparison.OrdinalIgnoreCase)
                && !bone.Id.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;

            int scans = _pack.SpecimensOf(bone.Id).Count;
            string have = scans == 0 ? "" : scans == 1 ? "   (1 scan already)" : $"   ({scans} scans already)";
            string latin = bone.Latin.Length > 0 ? $"   {bone.Latin}" : "";
            string fit = fits.Contains(bone.Id) ? "   ← fits the page's title" : "";
            int index = _boneList.AddItem(name + latin + have + fit);
            _boneList.SetItemMetadata(index, bone.Id);
            if (bone.Id == _boneId)
            {
                _boneList.Select(index);
                _boneList.EnsureCurrentIsVisible();
            }
        }
    }

    // ---- Step 3: where it came from ------------------------------------------

    private void FillFromCredit(bool onlyEmptyFields)
    {
        CreditLine line = CreditLine.Parse(_credit.Text);
        if (line.Author.Length > 0 && (!onlyEmptyFields || _source.Text.Trim().Length == 0))
            _source.Text = line.Title.Length > 0 ? $"{line.Author}, \"{line.Title}\"" : line.Author;
        if (line.PageUrl.Length > 0 && (!onlyEmptyFields || _pageUrl.Text.Trim().Length == 0))
            _pageUrl.Text = line.PageUrl;
        if (line.Licence.Length > 0) SetLicence(line.Licence);
        Refresh();
    }

    private void SetLicence(string licence)
    {
        int known = Array.FindIndex(LicenceChoices, c => c.Equals(licence, StringComparison.OrdinalIgnoreCase)
            || (licence.Equals("CC0", StringComparison.OrdinalIgnoreCase) && c.StartsWith("CC0")));
        if (known >= 0 && known < LicenceChoices.Length - 1)
        {
            _licence.Selected = known;
            _licenceOther.Text = "";
        }
        else
        {
            _licence.Selected = LicenceChoices.Length - 1;
            _licenceOther.Text = licence;
        }
    }

    private string CurrentLicence() =>
        _licence.Selected == LicenceChoices.Length - 1 ? _licenceOther.Text.Trim() : LicenceChoices[_licence.Selected];

    private string CurrentMethod()
    {
        string detail = _methodDetail.Text.Trim();
        if (_method.Selected == MethodChoices.Length - 1) return detail;
        string choice = MethodChoices[_method.Selected];
        return detail.Length > 0 ? $"{choice} ({detail})" : choice;
    }

    private void FillUnits()
    {
        int keep = _units.Selected;
        _units.Clear();
        double largest = _facts?.LargestDimension ?? 0;
        List<int> plausible = new();
        for (int i = 0; i < UnitChoices.Length; i++)
        {
            double mm = largest * ImportRules.MillimetresPer(UnitChoices[i].Unit);
            _units.AddItem(largest > 0 ? $"{UnitChoices[i].Label}: the longest side would be {FormatLength(mm)}" : UnitChoices[i].Label);
            // The longest human bone is about half a metre; the smallest ear bone a few millimetres.
            if (mm is >= 2 and <= 600) plausible.Add(i);
        }
        _units.Selected = plausible.Count == 1 ? plausible[0] : Math.Max(keep, 0);
        // Units the file states for itself are offered first, when they give a size a bone could have.
        int stated = Array.FindIndex(UnitChoices, u => u.Unit == _statedUnits.Units);
        bool believable = stated >= 0 && ModelScale.Believable(largest * ImportRules.MillimetresPer(_statedUnits.Units));
        if (believable) _units.Selected = stated;
        if (_unitsNote == null) return;
        _unitsNote.Text = _facts == null ? "Scan files rarely say which units they use. Pick the one that gives the bone its real size."
            : believable ? $"The file states its units: {_statedUnits.Where}. Chosen for you; change it only if the size is wrong."
            : stated >= 0 ? $"The file states its units ({_statedUnits.Where}), but that gives a size no bone has. Pick the one that gives the bone its real size."
            : "This file does not say which units it uses. Pick the one that gives the bone its real size. Unless you tick the box below, the rulers and every measurement of this scan will carry a warning until its units are confirmed.";
    }

    private static string FormatLength(double mm) =>
        mm >= 1000 ? $"{(mm / 1000).ToString("0.##", CultureInfo.InvariantCulture)} m"
        : mm >= 10 ? $"{mm.ToString("0", CultureInfo.InvariantCulture)} mm"
        : $"{mm.ToString("0.###", CultureInfo.InvariantCulture)} mm";

    // ---- The request ---------------------------------------------------------

    /// <summary>Everything entered so far, as the importer wants it.</summary>
    public ImportRequest BuildRequest() => new()
    {
        ScanFile = _scanFile,
        TextureFile = _facts is { HasTextureCoordinates: true } ? _textureFile : "",
        BoneId = _boneId,
        Kind = (SpecimenKind)Math.Max(_kind.Selected, 0),
        Age = _age.Text,
        Condition = _condition.Text,
        Individual = _individual.Text,
        Source = _source.Text,
        PageUrl = _pageUrl.Text,
        Licence = CurrentLicence(),
        HasWrittenPermission = _writtenPermission.ButtonPressed && _licence.Selected == LicenceChoices.Length - 1,
        LicenceConfirmed = _licenceConfirmed.ButtonPressed,
        RealBoneConfirmed = _realBone.ButtonPressed,
        Attribution = _credit.Text.Trim(),
        Method = CurrentMethod(),
        Units = UnitChoices[Math.Clamp(_units.Selected, 0, UnitChoices.Length - 1)].Unit,
        UnitsChecked = _unitsChecked.ButtonPressed,
        ReviewNote = _review.Text.Trim(),
        Downloaded = _downloaded.Text.Trim(),
        SourceCheck = SourceCheck(),
        FileNote = _convertedCopy.Length > 0
            ? $"The file is {_record?.Site ?? "the source"}'s own converted copy of the model in glTF form ({Path.GetFileName(_convertedCopy)}), fetched through its download service; the author's original file was not used."
            : "",
    };

    /// <summary>Put a prepared set of answers into the form (the scan file must be chosen first).</summary>
    public void Fill(ImportRequest request)
    {
        _building = true;
        if (request.TextureFile.Length > 0) _textureFile = request.TextureFile;
        _boneId = request.BoneId;
        _kind.Selected = (int)request.Kind;
        _age.Text = request.Age;
        _condition.Text = request.Condition;
        _individual.Text = request.Individual;
        _credit.Text = request.Attribution;
        _source.Text = request.Source;
        _pageUrl.Text = request.PageUrl;
        SetLicence(request.Licence);
        _writtenPermission.ButtonPressed = request.HasWrittenPermission;
        int method = Array.FindIndex(MethodChoices, m => m.Equals(request.Method, StringComparison.OrdinalIgnoreCase));
        _method.Selected = method >= 0 ? method : MethodChoices.Length - 1;
        _methodDetail.Text = method >= 0 ? "" : request.Method;
        int unit = Array.FindIndex(UnitChoices, u => u.Unit == request.Units);
        if (unit >= 0) _units.Selected = unit;
        _downloaded.Text = request.Downloaded;
        _review.Text = request.ReviewNote;
        _realBone.ButtonPressed = request.RealBoneConfirmed;
        _unitsChecked.ButtonPressed = request.UnitsChecked;
        _licenceConfirmed.ButtonPressed = request.LicenceConfirmed;
        _building = false;
        FillBoneList();
        Refresh();
    }

    /// <summary>What still stops this step from being finished, in plain words.</summary>
    private List<string> ProblemsForStep(int step)
    {
        List<string> problems = new();
        ImportRequest request = BuildRequest();
        switch (step)
        {
            case 0:
                if (_lookingUp != null) problems.Add("Reading the page…");
                else if (_unpacking != null) problems.Add("Unpacking the archive…");
                else if (_scanFile.Length == 0) problems.Add("Choose the scan file, or the archive it was downloaded in.");
                else if (_inspecting != null) problems.Add("Reading the file…");
                else if (_facts == null || _facts.Triangles == 0) problems.Add("This file cannot be imported. Choose another.");
                else if (_facts.HasTextureCoordinates && _textureFile.Length == 0 && !_textureDeclined)
                    problems.Add("Choose the colour image, or choose to continue without colour.");
                if (_record is { NotRealWording.Length: > 0 }) problems.Add(NotRealProblem());
                break;
            case 1:
                if (_pack.BoneById(_boneId) == null) problems.Add("Choose which bone this is.");
                if (request.Kind == SpecimenKind.Juvenile && request.Age.Trim().Length == 0)
                    problems.Add("A juvenile specimen needs the age or age range the source states.");
                if (request.Kind == SpecimenKind.Pathological && request.Condition.Trim().Length == 0)
                    problems.Add("A pathological specimen needs the condition the source states.");
                break;
            case 2:
                if (request.Attribution.Length == 0) problems.Add("Paste the credit line from the source page.");
                if (request.Source.Trim().Length == 0) problems.Add("Say where the scan came from.");
                (bool allowed, string message) = ImportRules.CheckLicence(request.Licence, request.HasWrittenPermission);
                if (!allowed) problems.Add(message);
                if (request.Method.Length == 0) problems.Add("Say how the bone was scanned.");
                break;
            default:
                problems.AddRange(ImportRules.Problems(request, _pack));
                if (_record is { NotRealWording.Length: > 0 }) problems.Add(NotRealProblem());
                break;
        }
        return problems;
    }

    private string NotRealProblem() =>
        $"The source page says this is not a real bone (\"{_record!.NotRealWording}\"). It cannot be imported.";

    // ---- Moving between steps ------------------------------------------------

    /// <summary>Show one of the four steps (0 to 3) without checking the earlier ones.</summary>
    public void GoTo(int step)
    {
        _step = Math.Clamp(step, 0, StepTitles.Length - 1);
        if (_step == 1) FillBoneList();
        _resultPage.Visible = false;
        for (int i = 0; i < _pages.Count; i++) _pages[i].Visible = i == _step;
        Refresh();
    }

    private void Refresh()
    {
        if (_building || _pack == null) return;
        bool showingResult = _resultPage.Visible;
        bool importing = _importing != null;

        _title.Text = showingResult ? "Import a scan" : $"Import a scan: step {_step + 1} of {StepTitles.Length}. {StepTitles[_step]}";
        DescribeRecord();
        DescribeScan();
        DescribeTexture();

        (bool _, string licenceMessage) = ImportRules.CheckLicence(CurrentLicence(), _writtenPermission.ButtonPressed);
        (bool licenceAllowed, _) = ImportRules.CheckLicence(CurrentLicence(), _writtenPermission.ButtonPressed);
        // A refusal is listed with the other problems below; only a caution is shown beside the field.
        _licenceNote.Text = licenceMessage;
        _licenceNote.Visible = licenceAllowed && licenceMessage.Length > 0;
        bool otherLicence = _licence.Selected == LicenceChoices.Length - 1;
        _licenceOther.Visible = otherLicence;
        // The listed licences need no permission, so the question is only asked for others.
        _writtenPermission.Visible = otherLicence;

        DescribePageHints();
        if (_step == StepTitles.Length - 1 && !showingResult) _summary.Text = DescribeRequest();

        List<string> problems = showingResult ? new List<string>() : ProblemsForStep(_step);
        _problems.Text = string.Join("\n", problems);
        _problems.Visible = problems.Count > 0 && !importing;

        _back.Visible = !showingResult && _step > 0;
        _back.Disabled = importing;
        _next.Visible = !showingResult;
        _next.Text = _step == StepTitles.Length - 1 ? "Import" : "Next";
        _next.Disabled = problems.Count > 0 || importing;
        _cancel.Text = showingResult ? "Close" : "Cancel";
        _cancel.Disabled = importing;
        _progress.Visible = importing;
    }

    /// <summary>Beside the questions a person answers, show what the source page says about each.</summary>
    private void DescribePageHints()
    {
        List<string> bone = new();
        if (_reading != null)
        {
            bone.Add("From the page: " + _reading.Summary);
            if (_reading.Kind == SpecimenKind.Juvenile) bone.Add("The page's title or tags mark this as a juvenile specimen; the age is in the page's own words. Correct it if the page gives a fuller age.");
            if (_reading.ConditionWord.Length > 0)
                bone.Add($"The page's title mentions \"{_reading.ConditionWord}\". Enter the condition as the page states it, or change the kind if the bone is typical.");
        }
        _pageBone.Text = string.Join("\n", bone);
        _pageBone.Visible = bone.Count > 0;

        if (_record == null)
        {
            _realEvidence.Visible = false;
            _licenceEvidence.Visible = false;
            return;
        }
        _realEvidence.Text = _record.NotRealWording.Length > 0 ? $"The page says: \"{_record.NotRealWording}\""
            : _record.RealWording.Length > 0 ? $"The page says: \"{_record.RealWording}\""
            : "The page does not say whether the bone is real. Find out before ticking this.";
        _realEvidence.Visible = true;

        string name = _record.LicenceFullName.Length > 0 && !_record.LicenceFullName.Equals(_record.Licence, StringComparison.OrdinalIgnoreCase)
            ? $"{_record.Licence} ({_record.LicenceFullName})" : _record.Licence;
        string terms = _record.LicenceRequirements.Length > 220 ? _record.LicenceRequirements[..220] + "…" : _record.LicenceRequirements;
        _licenceEvidence.Text = _record.Licence.Length == 0 ? "The page's record names no licence."
            : CurrentLicence().Equals(_record.Licence, StringComparison.OrdinalIgnoreCase) || (_record.Licence == "CC0" && CurrentLicence().StartsWith("CC0"))
                ? $"The page's record gives the licence as {name}." + (terms.Length > 0 ? $" Its terms, as the site puts them: {terms}" : "")
                : $"CHECK: the page's record gives the licence as {name}, and the form says {CurrentLicence()}.";
        _licenceEvidence.Visible = true;
    }

    private string DescribeRequest()
    {
        ImportRequest r = BuildRequest();
        Bone? bone = _pack.BoneById(r.BoneId);
        string kind = r.Kind switch
        {
            SpecimenKind.Juvenile => $"Juvenile, {(r.Age.Trim().Length > 0 ? r.Age.Trim() : "age not given")}",
            SpecimenKind.Pathological => $"Pathological: {(r.Condition.Trim().Length > 0 ? r.Condition.Trim() : "condition not given")}",
            _ => "Reference (typical adult)",
        };
        double mm = (_facts?.LargestDimension ?? 0) * ImportRules.MillimetresPer(r.Units);
        string colour = r.TextureFile.Length > 0 ? Path.GetFileName(r.TextureFile)
            : _facts is { HasPointColours: true, HasTextureCoordinates: false } ? "per point, from the scan file" : "none";
        return $"Scan file: {Path.GetFileName(r.ScanFile)}  ({_facts?.Triangles ?? 0:N0} triangles)\n"
             + $"Colour: {colour}\n"
             + $"Bone: {(bone != null ? _pack.BoneDisplayName(bone) : "not chosen")}\n"
             + $"Kind: {kind}\n"
             + $"Source: {r.Source.Trim()}\n"
             + $"Licence: {r.Licence}{(r.HasWrittenPermission ? " (written permission held)" : "")}\n"
             + $"Scanned by: {r.Method}\n"
             + $"Size once in millimetres: longest side {FormatLength(mm)}\n"
             + "Scale: " + (ModelScale.AtImport(_statedUnits, r.Units, r.UnitsChecked, mm) is { Confirmed: true } settled
                 ? (settled.ConfirmedBy == ModelScale.ByFile ? "confirmed by the file" : "checked by you")
                 : "NOT CONFIRMED. The rulers and measurements of this scan will carry a warning until its units are confirmed")
             + (_record == null ? "" : "\n" + (MatchesPage() switch
             {
                 true => $"Source page: this is the file it describes ({_record.Triangles:N0} triangles)",
                 false => $"Source page: CHECK, it gives {_record.Triangles:N0} triangles and this file has {_facts?.Triangles ?? 0:N0}",
                 _ => "Source page: read, but there is no triangle count to compare",
             }) + (_record.SaysReal ? "; it says the bone is real" : "; it does not say the bone is real")
               + (SideIsFromPage ? "; it states the side" : _pack.BoneById(_boneId) is { Side: not Bones.Core.Side.Midline } ? "; it does not state the side" : ""));
    }

    private void OnNext()
    {
        if (ProblemsForStep(_step).Count > 0) return;
        if (_step < StepTitles.Length - 1) GoTo(_step + 1);
        else StartImport();
    }

    // ---- Importing -----------------------------------------------------------

    /// <summary>Start the import with what is in the form. Does nothing if something is still missing.</summary>
    public bool StartImport()
    {
        if (_importing != null) return false;
        ImportRequest request = BuildRequest();
        if (ImportRules.Problems(request, _pack).Count > 0 || ProblemsForStep(StepTitles.Length - 1).Count > 0) return false;

        _stage = "Starting";
        string directory = _packDirectory;
        IImportServices services = _services;
        _importing = Task.Run(() => ImportPipeline.Run(request, directory, services, stage => _stage = stage));
        Refresh();
        return true;
    }

    private void OnImportFinished(ImportOutcome outcome)
    {
        LastOutcome = outcome;
        if (!outcome.Ok)
        {
            Refresh();
            _problems.Text = "The import did not go through, and nothing was added. " + outcome.Error;
            _problems.Visible = true;
            return;
        }

        // Keep the credit with the download, in the author's credits file, as well as in the scan's record.
        try
        {
            string root = DownloadsFolder.Root(_packDirectory);
            string authorFolder = DownloadsFolder.AuthorFolderOf(root, _scanFile);
            string credit = _credit.Text.Trim();
            if (authorFolder.Length > 0 && DownloadsFolder.AddCredit(authorFolder, credit, CreditLine.Parse(credit).PageUrl))
                outcome.Summary.Add($"Credit line added to {ShortPath(Path.Combine(authorFolder, DownloadsFolder.CreditsFileName))}.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            outcome.Summary.Add("The credit line could not be added to the author's credits file. It is in the scan's record.");
        }

        // When the page's title states the side, record that with the model, where the study modes look for it.
        if (SideIsFromPage)
        {
            try
            {
                string settingsPath = Path.Combine(_packDirectory, "specimens", outcome.SpecimenId, ModelSettingsStore.FileName);
                ModelSettings settings = ModelSettingsStore.Load(settingsPath, out string problem);
                if (problem.Length == 0 && settings.SideBasis.Length == 0)
                {
                    settings.SideBasis = SideBasis.StatedBySource;
                    ModelSettingsStore.Save(settingsPath, settings);
                    outcome.Summary.Add("Side of the body: recorded as stated by the source.");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                outcome.Summary.Add("How the side was settled could not be recorded. Set it on the model's Set up page.");
            }
        }

        _lastImportedId = outcome.SpecimenId;
        Bone? bone = _pack.BoneById(outcome.BoneId);
        _resultText.Text = $"Added: {(bone != null ? _pack.BoneDisplayName(bone) : outcome.BoneId)}\n\n"
            + string.Join("\n", outcome.Summary.Select(line => "•  " + line));
        foreach (Control page in _pages) page.Visible = false;
        _resultPage.Visible = true;
        Refresh();
        Imported?.Invoke(outcome.SpecimenId);
    }

    /// <summary>The pack was read again after an import; use the new one from here on.</summary>
    public void UsePack(ContentPack pack) => _pack = pack;

    private void ResetFields()
    {
        _building = true;
        _scanFile = "";
        _textureFile = "";
        _textureDeclined = false;
        _facts = null;
        _boneId = "";
        _record = null;
        _reading = null;
        _fetchingPicture = null;
        _picture.Texture = null;
        _picture.Visible = false;
        _recordProblem = "";
        _archive = "";
        _archiveNote = "";
        _downloadHint = "";
        _convertedCopy = "";
        _scanChoices = new List<string>();
        _address.Text = "";
        _recordText.Text = "";
        _scanChoice.Clear();
        LastOutcome = null;
        _scanPath.Text = "No file chosen yet.";
        _scanFacts.Text = "";
        _texturePath.Text = "";
        _boneFilter.Text = "";
        _kind.Selected = 0;
        foreach (LineEdit field in new[] { _age, _condition, _individual, _source, _pageUrl, _licenceOther, _methodDetail }) field.Text = "";
        _credit.Text = "";
        _review.Text = "";
        _licence.Selected = 0;
        _method.Selected = 0;
        _writtenPermission.ButtonPressed = false;
        _realBone.ButtonPressed = false;
        _licenceConfirmed.ButtonPressed = false;
        _unitsChecked.ButtonPressed = false;
        _statedUnits = StatedUnits.None;
        _downloaded.Text = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        _building = false;
        FillUnits();
    }

    // ---- Building the form ---------------------------------------------------

    private const int FontSize = 17;
    private const float RowHeight = 44f;

    private void BuildInterface()
    {
        ColorRect dim = new() { Color = Bones.Ui.Look.Shade, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        MarginContainer outer = new();
        foreach (string side in new[] { "margin_left", "margin_right" }) outer.AddThemeConstantOverride(side, 120);
        foreach (string side in new[] { "margin_top", "margin_bottom" }) outer.AddThemeConstantOverride(side, 28);
        AddChild(outer);
        outer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        // A solid background: the bone list and the 3D view must not show through the form.
        StyleBoxFlat background = new()
        {
            BgColor = Bones.Ui.Look.Panel,
            BorderColor = Bones.Ui.Look.FieldLine,
        };
        background.SetBorderWidthAll(1);
        background.SetCornerRadiusAll(12);
        PanelContainer panel = new();
        panel.AddThemeStyleboxOverride("panel", background);
        outer.AddChild(panel);
        MarginContainer inner = new();
        foreach (string side in new[] { "margin_left", "margin_top", "margin_right", "margin_bottom" }) inner.AddThemeConstantOverride(side, 24);
        panel.AddChild(inner);

        VBoxContainer column = new();
        column.AddThemeConstantOverride("separation", 14);
        inner.AddChild(column);

        _title = NewLabel("", 24);
        column.AddChild(_title);

        ScrollContainer scroll = new()
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        column.AddChild(scroll);
        VBoxContainer body = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        scroll.AddChild(body);

        _pages.Add(BuildFilePage());
        _pages.Add(BuildBonePage());
        _pages.Add(BuildSourcePage());
        _pages.Add(BuildCheckPage());
        _resultPage = BuildResultPage();
        foreach (Control page in _pages) body.AddChild(page);
        body.AddChild(_resultPage);

        _problems = NewLabel("", FontSize);
        _problems.AddThemeColorOverride("font_color", Bones.Ui.Look.Warning);
        column.AddChild(_problems);

        HBoxContainer buttons = new();
        buttons.AddThemeConstantOverride("separation", 12);
        column.AddChild(buttons);
        _cancel = NewButton("Cancel", Close);
        buttons.AddChild(_cancel);
        buttons.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _back = NewButton("Back", () => GoTo(_step - 1));
        buttons.AddChild(_back);
        _next = NewButton("Next", OnNext);
        buttons.AddChild(_next);

        _scanDialog = NewFileDialog("Choose the scan file or the downloaded archive",
            new[] { "*.obj, *.ply, *.stl, *.glb, *.gltf, *.zip ; Scan files and archives (OBJ, PLY, STL, GLB, glTF, ZIP)" });
        _scanDialog.FileSelected += ChooseScan;
        _textureDialog = NewFileDialog("Choose the colour image", new[] { "*.png, *.jpg, *.jpeg, *.bmp, *.tga, *.webp ; Images" });
        _textureDialog.FileSelected += ChooseTexture;
    }

    private Control BuildFilePage()
    {
        VBoxContainer page = NewPage();
        page.AddChild(NewLabel("Start from the model's page: paste its address, and the bone, the side, the credit, the licence and the scanning method are filled in "
            + "from the site's own record wherever the page states them. Or go straight to a file below.", FontSize));

        HBoxContainer addressRow = new();
        addressRow.AddThemeConstantOverride("separation", 12);
        page.AddChild(addressRow);
        _address = NewLineEdit("Page address, for example https://sketchfab.com/3d-models/…");
        _address.TooltipText = Bones.Ui.Tips.Text("The address of the scan's page on Sketchfab. Look up then reads the page's own record and fills in what it states");
        _address.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _address.TextSubmitted += LookUp;
        addressRow.AddChild(_address);
        _lookUp = NewButton("Look up", () => LookUp(_address.Text));
        addressRow.AddChild(_lookUp);

        HBoxContainer recordRow = new();
        recordRow.AddThemeConstantOverride("separation", 16);
        page.AddChild(recordRow);
        _picture = new TextureRect
        {
            CustomMinimumSize = new Vector2(224f, 126f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = SizeFlags.ShrinkBegin,
            Visible = false,
            TooltipText = Bones.Ui.Tips.Text("The page's own picture of the model"),
        };
        recordRow.AddChild(_picture);
        VBoxContainer recordColumn = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        recordRow.AddChild(recordColumn);
        _recordText = NewLabel("", FontSize);
        recordColumn.AddChild(_recordText);
        _recordCaution = NewLabel("", FontSize);
        _recordCaution.AddThemeColorOverride("font_color", Bones.Ui.Look.Warning);
        recordColumn.AddChild(_recordCaution);

        HBoxContainer pageRow = new();
        pageRow.AddThemeConstantOverride("separation", 12);
        page.AddChild(pageRow);
        _openPage = NewButton("Open the download page", () => { if (_record != null) OS.ShellOpen(_record.PageUrl); }, wide: true);
        pageRow.AddChild(_openPage);
        _useDownload = NewButton("Use the downloaded archive", () => UseDownloadedArchive(), wide: true);
        pageRow.AddChild(_useDownload);

        // Sketchfab's download service: its converted copy, for a signed-in account.
        VBoxContainer service = new();
        service.AddThemeConstantOverride("separation", 8);
        _serviceBox = service;
        page.AddChild(service);
        service.AddChild(NewLabel("Or let the app fetch the file. Sketchfab's download service gives its own converted copy (GLB or glTF), not the author's original file, "
            + "and only to a signed-in account: enter your Sketchfab API token (on your account's Password & API settings page). The scan's record will say that the converted copy was used.", 15));
        HBoxContainer tokenRow = new();
        tokenRow.AddThemeConstantOverride("separation", 12);
        service.AddChild(tokenRow);
        _token = NewLineEdit("Sketchfab API token");
        _token.Secret = true;
        _token.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _token.TooltipText = Bones.Ui.Tips.Text("Your own Sketchfab API token. It is sent only to Sketchfab's download service, and is shown as dots");
        tokenRow.AddChild(_token);
        _rememberToken = NewCheckBox("Remember on this computer");
        _rememberToken.AutowrapMode = TextServer.AutowrapMode.Off;
        _rememberToken.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _rememberToken.TooltipText = Bones.Ui.Tips.Text("Keep the token in this app's settings folder on this computer (as plain text), so it need not be typed again. It is never put in the project or the pack. Untick to forget it");
        _rememberToken.Toggled += _ => KeepOrForgetToken();
        tokenRow.AddChild(_rememberToken);
        _fetchCopy = NewButton("Download the converted copy", () => FetchConvertedCopy(), wide: true);
        tokenRow.AddChild(_fetchCopy);
        LoadToken();

        page.AddChild(new HSeparator());
        page.AddChild(NewLabel("OBJ, PLY, STL, GLB and glTF files can be read. A .zip is unpacked first, including a zip inside it. The original file is never changed.", FontSize));
        page.AddChild(NewButton("Choose a scan file or archive…", () => ShowDialog(_scanDialog, _scanFile.Length > 0 ? _scanFile : _archive), wide: true));
        _scanPath = NewLabel("", FontSize);
        page.AddChild(_scanPath);
        _scanChoice = NewOptions(Array.Empty<string>());
        _scanChoice.TooltipText = Bones.Ui.Tips.Text("The scan files found in the archive. Choose the one to import");
        _scanChoice.ItemSelected += index =>
        {
            if (index >= 0 && index < _scanChoices.Count && !IsBusy) UseScanFile(_scanChoices[(int)index]);
        };
        page.AddChild(_scanChoice);
        _scanFacts = NewLabel("", FontSize);
        page.AddChild(_scanFacts);

        page.AddChild(new HSeparator());
        _texturePath = NewLabel("", FontSize);
        page.AddChild(_texturePath);
        HBoxContainer row = new();
        row.AddThemeConstantOverride("separation", 12);
        page.AddChild(row);
        _chooseTexture = NewButton("Choose colour image…", () => ShowDialog(_textureDialog, _textureFile.Length > 0 ? _textureFile : _scanFile), wide: true);
        row.AddChild(_chooseTexture);
        _noTexture = NewButton("Continue without colour", DeclineTexture, wide: true);
        row.AddChild(_noTexture);
        return page;
    }

    private Control BuildBonePage()
    {
        VBoxContainer page = NewPage();
        page.AddChild(NewLabel("Which bone is this? Type part of the name to shorten the list. Left and right are separate entries.", FontSize));
        _pageBone = NewLabel("", FontSize);
        _pageBone.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        _pageBone.Visible = false;
        page.AddChild(_pageBone);
        _boneFilter = NewLineEdit("Type to search, for example: femur, C1, incisor");
        _boneFilter.TooltipText = Bones.Ui.Tips.Text("Type part of a bone's name to shorten the list below");
        _boneFilter.TextChanged += _ => FillBoneList();
        page.AddChild(_boneFilter);

        _boneList = new ItemList { CustomMinimumSize = new Vector2(0f, 300f), SizeFlagsVertical = SizeFlags.ExpandFill };
        _boneList.TooltipText = Bones.Ui.Tips.Text("Choose the bone this scan is of. Left and right are separate entries");
        Bones.Ui.Look.FontSize(_boneList, FontSize);
        _boneList.AddThemeConstantOverride("v_separation", 10);
        _boneList.ItemSelected += index =>
        {
            _boneId = _boneList.GetItemMetadata((int)index).AsString();
            Refresh();
        };
        page.AddChild(_boneList);

        GridContainer form = NewForm();
        page.AddChild(form);
        _kind = NewOptions(new[] { "Reference (typical adult)", "Juvenile", "Pathological" });
        _kind.TooltipText = Bones.Ui.Tips.Text("Reference: a typical adult bone. Juvenile: not fully grown. Pathological: shows a condition");
        AddRow(form, "Kind of specimen", _kind);
        _age = NewLineEdit("As the source states it, for example: about 8 years. Leave empty if not stated.");
        _age.TooltipText = Bones.Ui.Tips.Text("The individual's age as the source states it. Leave empty if the source does not say");
        AddRow(form, "Age", _age);
        _condition = NewLineEdit("The diagnosis as the source states it. Leave empty for a typical bone.");
        _condition.TooltipText = Bones.Ui.Tips.Text("For a pathological specimen, the diagnosis as the source states it");
        AddRow(form, "Condition", _condition);
        _individual = NewLineEdit("The same wording for every scan from one person. Leave empty if unknown.");
        _individual.TooltipText = Bones.Ui.Tips.Text("Who the bone is from. Use the same wording for every scan from one person, so they can be shown together");
        AddRow(form, "Individual", _individual);
        return page;
    }

    private Control BuildSourcePage()
    {
        VBoxContainer page = NewPage();
        page.AddChild(NewLabel("Paste the credit line exactly as the source page gives it. It is shown to students on the credits page and must stay with the scan.", FontSize));
        _credit = NewTextEdit("\"Title\" (page address) by Author is licensed under …", 76f);
        _credit.TooltipText = Bones.Ui.Tips.Text("The credit line exactly as the source page gives it. It stays with the scan and is shown on the credits page");
        _credit.TextChanged += Refresh;
        page.AddChild(_credit);
        page.AddChild(NewButton("Fill in the fields below from the credit line", () => FillFromCredit(onlyEmptyFields: false), wide: true));

        GridContainer form = NewForm();
        page.AddChild(form);
        _source = NewLineEdit("Who made the scan, and the collection it is from");
        _source.TooltipText = Bones.Ui.Tips.Text("Who made the scan, and the collection it belongs to");
        AddRow(form, "Source", _source);
        _pageUrl = NewLineEdit("The address of the page the scan was downloaded from");
        _pageUrl.TooltipText = Bones.Ui.Tips.Text("The address of the page the scan was downloaded from");
        AddRow(form, "Page address", _pageUrl);

        _licence = NewOptions(LicenceChoices);
        _licence.TooltipText = Bones.Ui.Tips.Text("The licence the source page gives. Non-commercial and no-changes licences cannot be used without written permission");
        AddRow(form, "Licence", _licence);
        _licenceOther = NewLineEdit("The licence exactly as the page names it");
        _licenceOther.TooltipText = Bones.Ui.Tips.Text("For a licence not in the list: its name exactly as the page gives it");
        AddRow(form, "", _licenceOther);
        _writtenPermission = NewCheckBox("I hold written permission from the owner to sell and to change this scan");
        _writtenPermission.TooltipText = Bones.Ui.Tips.Text("Tick only if the owner has agreed in writing that the scan may be sold as part of an app and may be changed");
        AddRow(form, "", _writtenPermission);
        _licenceNote = NewLabel("", FontSize);
        _licenceNote.AddThemeColorOverride("font_color", Bones.Ui.Look.Warning);
        AddRow(form, "", _licenceNote);

        _method = NewOptions(MethodChoices);
        _method.TooltipText = Bones.Ui.Tips.Text("How the bone was scanned: surface scan, CT or micro-CT");
        AddRow(form, "Scanned by", _method);
        _methodDetail = NewLineEdit("Scanner and settings, if the source gives them");
        _methodDetail.TooltipText = Bones.Ui.Tips.Text("The scanner and its settings, if the source gives them");
        AddRow(form, "", _methodDetail);

        _units = NewOptions(UnitChoices.Select(u => u.Label).ToArray());
        _units.TooltipText = Bones.Ui.Tips.Text("The units the file's measurements are in. The scan is stored in millimetres");
        AddRow(form, "Units in the file", _units);
        _unitsNote = NewLabel("Scan files rarely say which units they use. Pick the one that gives the bone its real size.", 15);
        AddRow(form, "", _unitsNote);
        _unitsChecked = NewCheckBox("I have checked that these units give the bone its real size");
        _unitsChecked.TooltipText = Bones.Ui.Tips.Text("Tick this once you have compared the size shown with the real bone or with figures the source gives. Left unticked, and with nothing in the file to say, the scan's scale is recorded as not confirmed: the rulers change colour and measurements are marked until someone confirms it");
        AddRow(form, "", _unitsChecked);
        _downloaded = NewLineEdit("Year-month-day, for example 2026-11-28");
        _downloaded.TooltipText = Bones.Ui.Tips.Text("The day the file was downloaded, as year-month-day");
        AddRow(form, "Date downloaded", _downloaded);
        return page;
    }

    private Control BuildCheckPage()
    {
        VBoxContainer page = NewPage();
        _summary = NewLabel("", FontSize);
        page.AddChild(_summary);
        page.AddChild(new HSeparator());

        page.AddChild(NewLabel("Anything an anatomist still has to confirm, such as a side the source does not state. Students see this note beside the scan until it is cleared.", FontSize));
        _review = NewTextEdit("Leave empty if there is nothing to confirm.", 80f);
        _review.TooltipText = Bones.Ui.Tips.Text("A note for the anatomist: anything still to be confirmed, such as a side the source does not state");
        page.AddChild(_review);

        _realBone = NewCheckBox("This is a scan of a real bone: not a cast, a model, a drawing or a generated shape");
        _realBone.TooltipText = Bones.Ui.Tips.Text("Your own statement that this is a scan of a real bone. It is never ticked for you");
        page.AddChild(_realBone);
        _realEvidence = NewLabel("", 15);
        _realEvidence.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        _realEvidence.Visible = false;
        page.AddChild(_realEvidence);
        _licenceConfirmed = NewCheckBox("I have read the licence on the source page: it allows this scan to be sold as part of an app, and to be changed");
        _licenceConfirmed.TooltipText = Bones.Ui.Tips.Text("Your own statement that you have read the licence and it allows sale and changes. It is never ticked for you");
        page.AddChild(_licenceConfirmed);
        _licenceEvidence = NewLabel("", 15);
        _licenceEvidence.AddThemeColorOverride("font_color", Bones.Ui.Look.Accent);
        _licenceEvidence.Visible = false;
        page.AddChild(_licenceEvidence);

        _progress = NewLabel("", FontSize);
        page.AddChild(_progress);
        return page;
    }

    private Control BuildResultPage()
    {
        VBoxContainer page = NewPage();
        page.Visible = false;
        _resultText = NewLabel("", FontSize);
        page.AddChild(_resultText);
        HBoxContainer row = new();
        row.AddThemeConstantOverride("separation", 12);
        page.AddChild(row);
        _showBone = NewButton("Show the bone", Close, wide: true);
        row.AddChild(_showBone);
        _another = NewButton("Import another scan", () => Open(_pack, _packDirectory), wide: true);
        row.AddChild(_another);
        return page;
    }

    private void ShowDialog(FileDialog dialog, string near)
    {
        try
        {
            string? folder = near.Length > 0 ? Path.GetDirectoryName(near) : Path.GetFullPath(Path.Combine(_packDirectory, "..", "..", "downloads"));
            if (folder != null && Directory.Exists(folder)) dialog.CurrentDir = folder;
        }
        catch (ArgumentException)
        {
            // Fall back to wherever the dialog last was.
        }
        dialog.PopupCentered(new Vector2I(1100, 700));
    }

    private FileDialog NewFileDialog(string title, string[] filters)
    {
        FileDialog dialog = new()
        {
            Title = title,
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
            Filters = filters,
        };
        AddChild(dialog);
        return dialog;
    }

    private static VBoxContainer NewPage()
    {
        VBoxContainer page = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 12);
        return page;
    }

    private static GridContainer NewForm()
    {
        GridContainer form = new() { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        form.AddThemeConstantOverride("h_separation", 16);
        form.AddThemeConstantOverride("v_separation", 8);
        return form;
    }

    private static void AddRow(GridContainer form, string label, Control field)
    {
        Label name = NewLabel(label, FontSize);
        name.AutowrapMode = TextServer.AutowrapMode.Off;
        name.SizeFlagsHorizontal = SizeFlags.Fill;
        form.AddChild(name);
        field.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        form.AddChild(field);
        // A hidden field takes its label with it.
        field.VisibilityChanged += () => name.Visible = field.Visible;
    }

    private static Label NewLabel(string text, int size)
    {
        Label label = new()
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        Bones.Ui.Look.FontSize(label, size);
        return label;
    }

    private static readonly Dictionary<string, string> ButtonTips = new()
    {
        ["Cancel"] = "Close this form without importing anything",
        ["Back"] = "Go back a step. What you have entered is kept",
        ["Next"] = "Go on to the next step. It stays off until this step is complete",
        ["Look up"] = "Read the model's own record from the site and fill in everything the page states",
        ["Open the download page"] = "Open the model's page in your browser, to download the original file there",
        ["Use the downloaded archive"] = "Find the file you downloaded, file it under downloads, unpack it and choose the scan inside",
        ["Choose a scan file or archive…"] = "Pick an OBJ, PLY, STL, GLB or glTF file, or the .zip it came in",
        ["Download the converted copy"] = "Fetch Sketchfab's converted copy of this model through its download service",
        ["Choose colour image…"] = "Pick the picture that holds the scan's surface colour",
        ["Continue without colour"] = "Import the shape only. The bone is then shown in a neutral tone",
        ["Fill in the fields below from the credit line"] = "Read the author, page address and licence out of the credit line above",
        ["Show the bone"] = "Close this form and show the scan that was just added",
        ["Import another scan"] = "Start again with a new scan",
    };

    private Button NewButton(string text, Action onPressed, bool wide = false)
    {
        Button button = new() { Text = text, CustomMinimumSize = new Vector2(wide ? 260f : 140f, 52f), TooltipText = Bones.Ui.Tips.Text(ButtonTips.GetValueOrDefault(text, "")) };
        Bones.Ui.Look.FontSize(button, FontSize);
        button.Pressed += onPressed;
        return button;
    }

    private LineEdit NewLineEdit(string placeholder)
    {
        LineEdit edit = new() { PlaceholderText = placeholder, CustomMinimumSize = new Vector2(0f, RowHeight) };
        Bones.Ui.Look.FontSize(edit, FontSize);
        edit.TextChanged += _ => Refresh();
        return edit;
    }

    private static TextEdit NewTextEdit(string placeholder, float height)
    {
        TextEdit edit = new()
        {
            PlaceholderText = placeholder,
            CustomMinimumSize = new Vector2(0f, height),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
        };
        Bones.Ui.Look.FontSize(edit, FontSize);
        return edit;
    }

    private OptionButton NewOptions(string[] choices)
    {
        OptionButton options = new() { CustomMinimumSize = new Vector2(0f, RowHeight) };
        Bones.Ui.Look.FontSize(options, FontSize);
        Bones.Ui.Look.FontSize(options.GetPopup(), FontSize);
        options.GetPopup().AddThemeConstantOverride("v_separation", 14);
        foreach (string choice in choices) options.AddItem(choice);
        options.ItemSelected += _ => Refresh();
        return options;
    }

    private static ImageTexture? _tickOff, _tickOn;

    /// <summary>A 28-pixel tick box drawn in code: an outline when empty, filled with a tick when chosen.</summary>
    private static ImageTexture TickBox(bool ticked)
    {
        if (ticked && _tickOn != null) return _tickOn;
        if (!ticked && _tickOff != null) return _tickOff;

        const int size = 28, border = 2;
        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        Color edge = ticked ? Bones.Ui.Look.Accent : Bones.Ui.Look.Quiet;
        Color fill = ticked ? Bones.Ui.Look.Accent : new Color(0f, 0f, 0f, 0f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool onEdge = x < border || y < border || x >= size - border || y >= size - border;
                image.SetPixel(x, y, onEdge ? edge : fill);
            }
        if (ticked)
        {
            // Two strokes of a tick, three pixels thick.
            void Stroke(int x0, int y0, int x1, int y1)
            {
                int steps = System.Math.Max(System.Math.Abs(x1 - x0), System.Math.Abs(y1 - y0));
                for (int i = 0; i <= steps; i++)
                {
                    int x = x0 + (x1 - x0) * i / steps, y = y0 + (y1 - y0) * i / steps;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            image.SetPixel(x + dx, y + dy, Bones.Ui.Look.Window);
                }
            }
            Stroke(7, 14, 12, 20);
            Stroke(12, 20, 21, 8);
        }
        ImageTexture texture = ImageTexture.CreateFromImage(image);
        if (ticked) _tickOn = texture; else _tickOff = texture;
        return texture;
    }

    private CheckBox NewCheckBox(string text)
    {
        CheckBox box = new()
        {
            Text = text,
            CustomMinimumSize = new Vector2(0f, RowHeight),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        Bones.Ui.Look.FontSize(box, FontSize);
        box.AddThemeConstantOverride("h_separation", 12);
        // The stock tick box is dark on dark; these are drawn to be seen and big enough to tap.
        box.AddThemeIconOverride("unchecked", TickBox(false));
        box.AddThemeIconOverride("checked", TickBox(true));
        box.Toggled += _ => Refresh();
        return box;
    }
}
