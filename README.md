BONES

Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski
Original authors: David Szarenski, Kaitlyn Szarenski
Contributing authors: see app/CONTRIBUTORS.txt

Licence: CC BY-NC-SA 4.0, with the authors' notice in LICENSE.txt.
Bones is free. It is NOT FOR SALE, in whole or in part.


CONTENTS

   1. What Bones is
   2. Licence: what you may and may not do
   3. Using Bones
   4. What you need to build it (all free)
   5. Getting the source and running it
   6. Running the tests
   7. Making a Windows build to give away
   8. How the source is laid out
   9. How to: common jobs for developers
  10. Contributing
  11. Credits and the licences of others' work
  12. No warranty


---------------------------------------------------------------------------
1. WHAT BONES IS
---------------------------------------------------------------------------

Bones is a Windows desktop application for pre-medical and medical students
learning the human skeleton. Its core is BodyParts3D, a reference model made
from one adult's MRI: a generic model of 227 of the 238 bones and teeth, each
to look at, mark, measure and study. Beside them it has real 3D scans of real
bone (a surface scan, CT or micro-CT), each credited to its source. The app
always says which is which: a bone's real scans come first, and a generic
model is always called generic. The whole skeleton, used as a map to find any
bone, comes from the same reference model and is labelled "a map, not bone".

![The main window of Bones: the skeleton map and the bone list on the left, a real scan of a humerus in the middle, the display settings and the landmark checklist on the right](app/help/pictures/window-whole.png)

*The main window, with a real scan of a humerus open.*

With Bones a student can:

  - start from the whole skeleton and click any bone to open its model or
    its real scans, or browse every bone and tooth by region in the list;
  - turn, zoom and light a bone freely, with a gyro ball, named anatomical
    views (anterior, posterior, superior and so on) and a movable light;
  - mark points, lines, areas and painted regions on a bone, name them, and
    measure distances, areas, angles, heights and fitted shapes, in
    millimetres or inches, with the scan's scale confirmed;
  - slice through a bone, see curvature and thickness colour maps, and
    compare scans side by side or in extra view panels;
  - keep bookmarks, ratings and colour codes, and save pictures and copies
    of a scan with its features;
  - study: "which bone is this?", landmarks and features, typed or chosen
    answers, practice sessions built to the student's own plan, spaced
    review, exam papers and results shown on the skeleton;
  - add their own scans for personal use, from folders on their computer.

![Planning a study session: which bones to study, which questions to ask, how each is shown and how the session runs](app/help/pictures/plan-whole.png)

*Planning a study session: what to study, what to ask, and how it runs.*

Bones runs on Windows 10 or 11 (64-bit) with a mouse, keyboard or touch
screen, and is built to run at 30 frames a second or better on an ordinary
student laptop.


---------------------------------------------------------------------------
2. LICENCE: WHAT YOU MAY AND MAY NOT DO
---------------------------------------------------------------------------

Bones is licensed under the Creative Commons Attribution-NonCommercial-
ShareAlike 4.0 International licence (CC BY-NC-SA 4.0), together with the
authors' notice at the top of LICENSE.txt. LICENSE.txt is the legal text;
this section is a summary of it and does not replace it. The same terms are
in the app under Help > Licence and usage.

Bones is free and source-available. Because commercial use is not allowed,
it is not "open source" in the sense of the Open Source Initiative.

YOU MAY
  - use Bones to study, teach and research, on your own or at a school,
    college, university, hospital or library;
  - copy it and give it to others, free of charge;
  - change it, and share your changes, on these same terms.

YOU MAY NOT
  - sell Bones, or any part of it that its authors made (its program, code,
    help, data, or what they added to the scans), alone or inside anything
    else;
  - charge for a copy of it, for access to it, or for a service that offers
    it, or use it or anything adapted from it primarily for commercial
    advantage or payment;
  - remove or change the authors' names, the copyright notice or the
    licence, or share Bones or a changed version under any other terms;
  - suggest that the authors endorse you or what you made from it.

YOU MUST, when you share Bones or anything adapted from it
  - name the original authors exactly as "David Szarenski, Kaitlyn
    Szarenski", first and in full, in its About window (or, where it has
    none, on the first page of its documentation);
  - list anyone else who contributed beneath them, as contributing authors,
    never above them or in their place;
  - keep LICENSE.txt, the copyright notice and the credit lines of the
    scans and other third-party parts;
  - say what you changed, and share it under CC BY-NC-SA 4.0.

PLEASE (a request, not a condition)
  - if you share a changed version, publish its source with it, and offer
    your improvements back to the project, so that every student gets them.

Every source file starts with a short notice that names the licence and the
authors (SPDX-License-Identifier: CC-BY-NC-SA-4.0), so that any part copied
away carries its terms with it.

Parts made by others (section 11) keep their own licences. Nothing in
LICENSE.txt limits what those licences allow.

Anything the licence does not allow, selling above all, needs the original authors' written permission. Under the licence, the
rights it gives end automatically for anyone who breaks its terms.


---------------------------------------------------------------------------
3. USING BONES
---------------------------------------------------------------------------

Installing a build
  Bones comes as two downloads: Bones-<version>-windows.zip (the program)
  and Bones-<version>-scans.zip (the bone list and the scans).
  1. Unzip Bones-<version>-windows.zip into a folder of your own. It holds
     a folder "Bones" with Bones.exe in it.
  2. Open Bones-<version>-scans.zip and put its "packs" folder into that
     "Bones" folder, beside Bones.exe.
  3. Run Bones.exe. Windows may say "Windows protected your PC", because
     the program is not signed: choose More info, then Run anyway. There is nothing to install and nothing is sent over the
     internet, except when you import a scan from a web page yourself.

Getting about
  - Bones opens on the whole skeleton, with the bone list's groups closed.
    Click a bone on the skeleton to see its scans and its generic model;
    double-click it to open the first of them (a real scan where there is
    one). "The whole skeleton", the first row of the bone list (or
    Scans > The whole skeleton, Ctrl+0), brings you back at any time.
  - Mouse: drag to turn the bone, right-drag to slide it, wheel to zoom.
    Right-click the view for the scan's own menu; the bar at the top
    (Scans, Bookmarks, Display, Help) holds the application's menus.
  - Touch: one finger turns; two fingers slide, pinch and twist.
  - Keys: arrows turn (Shift slides), + and - zoom, Q and E roll, Home goes
    back to the starting view, Ctrl+F finds a bone, a scan, a bookmark or
    any menu option.

Learning Bones
  - Help > Tutorial... has 28 short lessons, done in Bones itself on the
    scans. Each step says what to do and ticks itself when you have done
    it. Take them in order or start with any one; a lesson you leave is
    carried on where you left it. Bones offers the tutorial once, the
    first time it opens.
  - Help > Help topics... explains every part of the app and can be
    searched. Point at anything and press F1 to read about it.
  - Help > Keys and mouse lists every control. Every button and menu line
    has a tooltip; Help > Tooltips turns them all on or off.

Your own scans
  - Scans > Model folders... adds folders on your computer. Bones reads the
    scans in them (glTF/GLB, OBJ, PLY, STL; zip files too) and files them
    under their bones; those it cannot place wait under "Unknown bones" to
    be assigned from their right-click menu.
  - Your own scans, marks, bookmarks, study results and layout stay on your
    computer, in %APPDATA%\Bones. Nothing you do changes the scans that
    come with the app.

Preferences
  - Display > Preferences... sets units, how scans open, colours, keys,
    tooltips, performance and more. Under "Opening scans" you can choose to
    open on the scan you looked at last instead of the whole skeleton.

Where the scans come from
  - Help > Sources and licences lists every scan with its source, licence
    and credit line, and sites where more scans can be found.


---------------------------------------------------------------------------
4. WHAT YOU NEED TO BUILD IT (ALL FREE)
---------------------------------------------------------------------------

None of these tools is part of this source. Download each from its own
site:

  - Windows 10 or 11, 64-bit (to run Bones and to make its Windows build;
    the source also builds and its tests run on Linux).
  - Godot Engine 4.7.2 stable, .NET edition ("Godot Engine - .NET"):
    https://godotengine.org/download
  - The Godot 4.7.2 .NET export templates (only to make a Windows build):
    in Godot, Editor > Manage Export Templates > Download and Install.
  - The .NET 8 SDK: https://dotnet.microsoft.com/download
  - Git: https://git-scm.com
  - Python 3, only for the .py helper scripts in tools/ (none of them is
    needed to run, build or publish Bones), with the packages they use:
    numpy, trimesh, scipy, matplotlib, pillow and fast-simplification
    (pip install numpy trimesh scipy matplotlib pillow fast-simplification).
    tools/ta2 also uses pdftotext, from Poppler.
  - Any code editor you like (Visual Studio, Visual Studio Code, Rider).


---------------------------------------------------------------------------
5. GETTING THE SOURCE AND RUNNING IT
---------------------------------------------------------------------------

  1. Clone the repository:
         git clone <the repository's address>
  2. Build the C# once (from the repository's folder):
         dotnet build app/Bones.csproj
  3. Open app/project.godot in Godot 4.7.2 .NET. The first time, Godot
     imports the scans and fonts; this takes a minute or two.
  4. Press Run (F5). Bones opens on the whole skeleton.

  From a command line instead:
         godot --path app

  Note: run from the Godot editor, Bones is in its authoring mode, meant
  for the people who prepare the collection. In that mode, changing a
  scan's features or settings writes them into the pack's own files under
  packs/human-adult/. Commit those changes only on purpose. A Windows
  build is never in authoring mode.


---------------------------------------------------------------------------
6. RUNNING THE TESTS
---------------------------------------------------------------------------

Run both before every commit; both must pass.

  The core tests (data, pack, measuring, study; no engine needed):
         dotnet run --project core.tests
     It ends with "ALL TESTS PASSED". It also checks that every source file
     carries its licence notice and that the licence text in the app and in
     LICENSE.txt are the same.

  The app's own self-test (the whole window, driven by code):
         godot --headless --path app -- --selftest
     It ends with "SELFTEST OK". One part at a time:
         godot --headless --path app -- --selftest --selftest-only=model
     (the parts are model, import, library, viewpanels and study). With a
     window and pictures of each step:
         godot --path app --resolution 1600x900 -- --selftest --screenshots=<folder>

  The self-test works on temporary copies: it never changes the pack or
  your own data.


---------------------------------------------------------------------------
7. MAKING A WINDOWS BUILD TO GIVE AWAY
---------------------------------------------------------------------------

  1. Install the Godot 4.7.2 .NET export templates (section 4).
  2. Tell the scripts where Godot is, once, then open a new command window:
         setx BONES_GODOT_DIR "C:\path\to\Godot_v4.7.2-stable_mono_win64"
     (tools\export\export-windows.cmd and
     tools\help-pictures\make-help-pictures.cmd both use it.)
  3. Run:
         tools\export\export-windows.cmd            (the build for students)
         tools\export\export-windows.cmd debug      (a build that reports more)
     The build goes to build\windows (or build\windows-debug), with the
     packs folder beside Bones.exe.
  4. The build for students is then packed into the two downloads given
     away, in build\: Bones-<version>-windows.zip (the program, with
     LICENSE.txt and readme.txt) and Bones-<version>-scans.zip (the packs
     folder). Two downloads keep each one under 100 MB. To pack again
     without building, run
         dotnet run --project tools/publish -- zips
     The version in the names is app/project.godot's config/version; change
     it there and in app/export_presets.cfg (file and product version)
     for each new version.

  The build carries the licence, the authors, the list of contributing
  authors and the licences and notices of Godot, .NET, the type and the
  scheduler; they are shown under Help. The program's file properties
  carry the copyright line. A build may be given away free of charge only.


---------------------------------------------------------------------------
8. HOW THE SOURCE IS LAID OUT
---------------------------------------------------------------------------

  app/              The Godot project (C#). app/scripts/Main*.cs are one
                    partial class, Main, the window; app/scripts/ui,
                    view, model, import, library and data hold the parts it
                    is built from. app/help holds the help topics and
                    their pictures, app/help/lessons the tutorial's
                    lessons, app/fonts the type, app/licences the
                    licences that travel with a build,
                    app/CONTRIBUTORS.txt the contributing authors.
  core/             Everything that does not need the engine: the data
                    model, the pack's loader and validator, measuring,
                    slicing, colour maps, importing, the study mode.
  core.tests/       The core's tests (dotnet run --project core.tests).
  packs/            The content packs. packs/human-adult/ holds the bone
                    list (bones.json, groups.json), the landmark catalogue
                    (landmarks.json), facts, study sessions, the whole
                    skeleton (skeleton/), and the scans and generic models
                    (specimens/; the generic ones end in _bp3d), with their
                    records in specimens.json.
  tools/            Helper scripts: the Windows build (export), the help's
                    pictures (help-pictures), the app's icon (icon), the
                    whole skeleton from BodyParts3D (bp3d), the landmark
                    catalogue from Terminologia Anatomica (ta2), checking,
                    converting and cleaning scans (scans), the jobs done
                    before publishing (publish, a small .NET program), and
                    the first bone list (packgen).
  LICENSE.txt       The licence and the authors' notice.
  readme.txt        This file.


---------------------------------------------------------------------------
9. HOW TO: COMMON JOBS FOR DEVELOPERS
---------------------------------------------------------------------------

Add a scan to the collection that ships with Bones
  1. Check the scan's licence: it must allow copies to be shared and
     changed (CC BY 4.0, CC BY-SA 4.0, CC0 and the like). The import
     wizard refuses non-commercial and no-derivatives licences. Real bone
     only: no casts, no models, nothing generated.
  2. Run Bones from the Godot editor and choose Scans > Import a scan....
     Paste the scan's page address (Sketchfab pages are read for you; a
     Sketchfab download needs your own API token, entered in the wizard)
     or choose a file. The wizard asks you to confirm that it is real bone
     and that its licence allows commercial use and changes: the collection
     takes only such scans, so that every scan's licence fits Bones's own.
  3. The scan, its record and its credit line go into
     packs/human-adult/. Set up its views and side from its right-click
     menu, then run the tests.

Add or correct a landmark name
  Edit tools/ta2/reading.json and run
      python tools/ta2/ta2.py enter tools/ta2/out packs/human-adult/bones.json tools/ta2/reading.json packs/human-adult/landmarks.json
  The rows in tools/ta2/out are made from Terminologia Anatomica 2's PDF
  (FIPAT), which is not part of this source: download it from FIPAT and
  make them with ta2.py's "rows" step first.

Remake the whole skeleton
  tools/bp3d/skeleton.py builds packs/human-adult/skeleton/skeleton.glb
  from BodyParts3D's files (download them from the Database Center for Life
  Science). The changes it makes are listed in skeleton.json and credited
  in the app.

Keep the collection's scan files as they came (before every publish)
  Run from the Godot editor, Bones writes a block of a scan's details, and
  any marks made on it, into the scan's display.glb when it is shown. The
  published collection holds only what came with each scan, so before
  publishing run:
      tools\scans\clean-pack-scans.cmd            (lists what it finds)
      tools\scans\clean-pack-scans.cmd --clean    (takes it out)
  or, on any system, dotnet run --project tools/publish -- scans --clean.
  It keeps every bone's mesh and colour byte for byte and copies what it
  replaces to build/scan-clean-backup/. The core tests fail while any of
  the collection's scan files holds such things.

Remake the help's pictures or the icon
  tools\help-pictures\make-help-pictures.cmd runs the app's picture mode
  for every help topic (add a topic's name for its pictures only). The icon
  is drawn by tools/icon/make_icon.py, and only has to be drawn again when
  that script is changed: python tools/icon/make_icon.py app/icon.png
  writes app/icon.png and, beside it, app/icon.ico, the icon Windows shows
  for Bones.exe, on the window's title bar and on the taskbar.

Write a help topic or a lesson
  A topic is a text file in app/help: its title, where it is found, then
  its parts, always in the same order (What it is ... Related). A picture
  is one line with its caption and a recipe, which tells the picture mode
  what to show. A lesson is a text file in app/help/lessons: each step
  says what to do, what the app looks for to tick it ("Done when:"), what
  to draw a ring round ("Point at:") and which topics say more ("More:").
  The contents.txt in each folder puts them in order. The core tests read
  every one and say what is wrong with it; the self-test does every step
  of every lesson.

Rules the code keeps
  - Real bone only. The app never invents a bone's shape; aids drawn on
    the view are plainly not bone and are never saved into a scan.
  - Nothing a person has worked on is ever overwritten; the app never
    deletes a person's files without asking.
  - Every control and menu line has a tooltip, given through
    Bones.Ui.Tips.Text(...); the core tests check it.
  - Every control and menu line leads to a help topic (F1), and what a
    topic explains to a student is used in a lesson; the tests check both.
  - Long work runs off the main thread, so the window keeps 30 fps.
  - Every new source file starts with the licence notice the others carry.
  - Both test runs pass before a change is committed.


---------------------------------------------------------------------------
10. CONTRIBUTING
---------------------------------------------------------------------------

Contributions are welcome: fixes, scans with a suitable licence, landmark
corrections, help topics and translations.

  - Contributions are accepted on the same terms everyone gets (LICENSE.txt,
    Part A, section 4): your contribution is shared under CC BY-NC-SA 4.0,
    and you confirm it is yours to share.
  - Add your name, on a line of its own, at the end of app/CONTRIBUTORS.txt
    in your first contribution. About Bones lists contributing authors
    beneath the original authors, who are always named first.
  - Keep to the rules in section 9, add tests for what you change, and run
    both test runs before you ask for your change to be taken in.


---------------------------------------------------------------------------
11. CREDITS AND THE LICENCES OF OTHERS' WORK
---------------------------------------------------------------------------

These parts were made by others and keep their own licences:

  Scans of real bone (packs/human-adult/specimens/), each CC BY 4.0:
    - "Humerus" by Andreas Kontny, 3D-scan collection of human bones,
      Department of Anatomy and Cell Biology, Medical University Varna
      (https://skfb.ly/pxGDw)
    - "Zygomatic bone (micro-CT)" by Edgars Edelmers
      (https://skfb.ly/owxqG)
    - "Right Os Coxa" by UNCG Imaging Lab (creator: Cory Henderson),
      University of North Carolina at Greensboro
      (https://sketchfab.com/3d-models/right-os-coxa-b3e2f2548d1a4dfc87a58958402abb90)
    - "Second Left Rib" by UNCG Imaging Lab
      (https://sketchfab.com/3d-models/second-left-rib-6d4c1e0e0bc042ec8c36d3ec16ccaf62)
    Each scan's full credit line is in packs/human-adult/specimens.json
    and in the app under Help > Sources and licences.

  The whole skeleton (packs/human-adult/skeleton/) and the generic model of
    each bone and tooth (packs/human-adult/specimens/*_bp3d*/): BodyParts3D,
    release 4.0, (c) The Database Center for Life Science, licensed under CC
    Attribution 4.0 International
    (https://dbarchive.biosciencedbc.jp/en/bodyparts3d/download.html).
    The changes made to the whole skeleton are listed in skeleton.json; the
    generic models are BodyParts3D's own meshes, converted to glTF.

  The type: Inter, by Rasmus Andersson and the Inter Project Authors,
    SIL Open Font License 1.1 (app/fonts/Inter-LICENSE.txt).

  The review scheduler: a port of py-fsrs by Open Spaced Repetition, MIT
    licence (app/licences/fsrs-LICENSE.txt).

  The names of bones and landmarks: Terminologia Anatomica, 2nd edition,
    FIPAT, 2019. FIPAT places its terms in the public domain; no part of
    the publication itself is included.

  Made with the Godot Engine (MIT licence, https://godotengine.org) and
  .NET (MIT licence, https://dotnet.microsoft.com). Neither is included in
  this source; a build carries their licences and notices
  (app/licences/dotnet-*.txt, and Godot's own, shown under Help > Sources
  and licences).


---------------------------------------------------------------------------
12. NO WARRANTY
---------------------------------------------------------------------------

Bones is a study aid, offered as it is, without warranty of any kind (see
the licence's section 5). 


Copyright (c) 2026 David Szarenski and Kaitlyn Szarenski.
Bones is free and not for sale. See LICENSE.txt.
