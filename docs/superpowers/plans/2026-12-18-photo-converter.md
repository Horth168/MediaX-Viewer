# Photo Converter Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add an Explorer right-click "Convert to JPG" (instant, Telegram preset) and an in-viewer Convert window to MediaX Viewer, shipped as v1.1.0.

**Architecture:** A UI-free conversion core (`Conversion/`) does decode → orient → sRGB → resize → metadata allow-list → write, and a batch job runs it over many files. Explorer delivers the whole selection to one process through a shell **DropTarget** verb backed by an out-of-process COM class in `MediaXViewer.exe -Embedding` (no per-file launches, independent of the single-instance pipe). WPF windows show progress (right-click) or options (viewer button).

**Tech Stack:** .NET 8 WPF x64, Magick.NET-Q8-x64 15.1.2 (libheif), built-in COM interop, xUnit + Xunit.SkippableFact, Inno Setup 7.

**Spec:** `docs/superpowers/specs/2026-12-18-photo-converter-design.md`

## Global Constraints

- Version 1.1.0 / FileVersion 1.1.0.0 (csproj, `installer/MediaXViewer.iss` `MyAppVersion`, `build.ps1`, `.github/workflows/build.yml` non-tag version).
- Telegram preset: JPG, longest side 2560 px, never upscale, quality 85, orientation applied and reset, converted to sRGB, metadata = only DateTimeOriginal + Make + Model, file modified date = date taken (fallback: source's modified date), output folder `Converted` next to the source, clash name `IMG_1234 (2).jpg`.
- Originals are never modified, moved or deleted; an existing output file is never overwritten.
- Right-click item text: `Convert to JPG`; on `.heic .heif .avif .webp` only; registered under `Software\Classes\SystemFileAssociations\<ext>\shell\MediaXViewer.ConvertJpg`, `MultiSelectModel` = `Player`.
- Never touch a file type's default value or `UserChoice`. Uninstall, `UnregisterForCurrentUser` and the stale-registration cleanup remove every key this feature adds.
- Not-on-PC / unwritable message (exact copy): `Copy the photos to your PC first, then try again.`
- Nothing is sent over the network.

## Review Focus

1. A photo with no EXIF date (screenshot, saved from a chat) → converts; file date falls back to the source's modified date; no crash. *(Task 1 test)*
2. A corrupt or 0-byte HEIC inside a selection → that file is skipped with a reason, all others convert. *(Task 2 test)*
3. Converting the same selection twice → second run writes `(2)` names, first outputs untouched. *(Task 2 test)*
4. A selection spanning two folders (Explorer search results) → each file lands in a `Converted` folder next to itself; at most 3 folders are opened afterwards. *(Task 2 test, Task 4 behaviour)*
5. Khmer / Unicode and very long file names → converted, name preserved. *(Task 1 test)*

---

### Task 1: Conversion core

**Files:**
- Create: `src/MediaXViewer/Conversion/ConvertOptions.cs`, `src/MediaXViewer/Conversion/OutputNaming.cs`, `src/MediaXViewer/Conversion/PhotoConverter.cs`
- Test: `tests/MediaXViewer.Tests/ConversionTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  namespace MediaXViewer.Conversion;
  public enum OutputFormat { Jpeg, Png }
  public sealed record ConvertOptions(OutputFormat Format, int? MaxLongSide, int Quality, bool RemoveLocation, string? OutputFolder)
  {
      public const string DefaultFolderName = "Converted";
      public static ConvertOptions Telegram { get; } = new(OutputFormat.Jpeg, 2560, 85, true, null);
      public string Extension => Format == OutputFormat.Png ? ".png" : ".jpg";
  }
  public static class OutputNaming { public static string UniquePath(string folder, string baseName, string extension); }
  public sealed record ConvertResult(string Source, string? Output, string? Error) { public bool Ok => Error is null; }
  public static class PhotoConverter { public static ConvertResult Convert(string source, ConvertOptions options, string outputFolder, CancellationToken ct = default); }
  ```

Test inputs are JPEGs written with Magick.NET (it cannot encode HEIC); the pipeline is format-independent after decode. One extra test uses the real HEIC sample from `MEDIAX_SAMPLES` like `ImagingTests.Decodes_heic_with_libheif` (skip when absent and `CI` is not `true`, fail on CI).
Helper in the test file: `static string MakePhoto(TempFolder tmp, string name, int w, int h, ushort orientation = 1, bool withGps = true, bool withXmp = true, bool displayP3 = false, string? dateTaken = "2026:03:14 09:26:53")` — writes EXIF Make `Apple`, Model `iPhone 15`, the given orientation/date, GPS lat/long when asked, an XMP packet containing `exif:GPSLatitude` when asked, and a Display P3 ICC profile when asked (use the profile bytes from a Magick.NET built-in if available, otherwise assert only the sRGB-tagging behaviour).

- [ ] **Step 1: Write the failing tests** in `ConversionTests.cs`:
  - `Telegram_preset_resizes_long_side_to_2560`: 4032×3024 → output 2560×1920, `.jpg`, in `<src dir>\Converted`.
  - `Never_upscales_small_photos`: 1200×900 → 1200×900.
  - `Applies_orientation_and_resets_tag`: 400×300 with orientation 6 → output 300×400, EXIF orientation absent or 1.
  - `Removes_gps_xmp_and_keeps_date_and_camera`: output has no GPS IFD values, no XMP profile, `DateTimeOriginal == "2026:03:14 09:26:53"`, Make `Apple`, Model `iPhone 15`.
  - `Keep_location_option_keeps_gps`: `RemoveLocation=false` → GPS latitude still present.
  - `File_date_is_date_taken`: `File.GetLastWriteTime(output) == new DateTime(2026,3,14,9,26,53)`.
  - `No_exif_date_falls_back_to_source_modified_time` *(Review Focus 1)*: `dateTaken: null`, source mtime set to 2025-01-02 03:04:05 → output mtime equals it.
  - `Jpeg_quality_is_85`: `new MagickImage(output).Quality == 85`.
  - `Display_p3_is_converted_to_srgb`: input tagged Display P3 → output `ColorSpace == sRGB` and its ICC profile is absent or sRGB (description contains "sRGB").
  - `Unique_path_adds_counter`: with `a.jpg` and `a (2).jpg` present → `UniquePath(dir,"a",".jpg")` ends with `a (3).jpg`.
  - `Original_is_unchanged`: SHA-256 of the source before == after.
  - `Khmer_and_long_names_are_kept` *(Review Focus 5)*: source `.jpg` whose base name is Khmer text padded to 180 characters (e.g. `រូបថត_ថ្ងៃខួបកំណើត_` repeated) → output base name equals source base name.
  - `Converts_real_heic_sample` (SkippableFact): `example.heic` → JPG decodes, long side ≤ 2560.
- [ ] **Step 2: Run** `dotnet test tests/MediaXViewer.Tests --filter FullyQualifiedName~ConversionTests` → FAIL (types missing).
- [ ] **Step 3: Implement** `ConvertOptions`, `OutputNaming.UniquePath` (`base.ext`, then `base (2).ext`, `base (3).ext`…, using `FileMode.CreateNew` semantics at write time to avoid races: write to the chosen path with `CreateNew` and retry with the next counter on `IOException` "exists"), and `PhotoConverter.Convert`:
  order = read with `MagickImage` → read DateTimeOriginal/Make/Model from `GetExifProfile()` before changes → `AutoOrient()` → if an ICC profile is present and not sRGB, `TransformColorSpace(<Magick.NET sRGB ColorProfile>)` → resize with `MagickGeometry(max,max){ Greater = true }` when `MaxLongSide` set → if `RemoveLocation`: `Strip()` then attach a new `ExifProfile` with only the three values; else keep EXIF/XMP but set Orientation = TopLeft → `Quality = options.Quality` (JPEG) → write via `OutputNaming` → `File.SetLastWriteTime`. Returns `ConvertResult` with `Error` = short message on any exception (never throws except `OperationCanceledException`). Creates `outputFolder` if missing.
- [ ] **Step 4: Run** the same filter → all PASS (HEIC sample test may skip locally).
- [ ] **Step 5: Commit** `git add src/MediaXViewer/Conversion tests/MediaXViewer.Tests/ConversionTests.cs` · `git commit -m "Add photo conversion core"`

### Task 2: Batch job

**Files:**
- Create: `src/MediaXViewer/Conversion/ConvertJob.cs`
- Test: `tests/MediaXViewer.Tests/ConversionTests.cs` (new class `ConvertJobTests`)

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  ```csharp
  public sealed record ConvertProgress(int Done, int Total, string CurrentFile);
  public sealed record ConvertSummary(IReadOnlyList<ConvertResult> Results, bool Cancelled, string? BlockedMessage)
  {
      public int Converted => Results.Count(r => r.Ok);
      public int Skipped => Results.Count(r => !r.Ok);
      public IReadOnlyList<string> OutputFolders { get; init; } = [];
      public IReadOnlyList<string> Outputs => Results.Where(r => r.Ok).Select(r => r.Output!).ToList();
  }
  public static class ConvertJob
  {
      public const string NotOnPcMessage = "Copy the photos to your PC first, then try again.";
      public static readonly string[] VerbExtensions = [".heic", ".heif", ".avif", ".webp"];
      public static bool IsVerbType(string path);
      public static string OutputFolderFor(string source, ConvertOptions options);
      public static Task<ConvertSummary> RunAsync(IReadOnlyList<string> files, ConvertOptions options,
          IProgress<ConvertProgress>? progress, CancellationToken ct);
  }
  ```

- [ ] **Step 1: Write the failing tests** (`ConvertJobTests`):
  - `Converts_all_and_reports_progress`: 5 photos → `Converted == 5`, last progress `Done == 5, Total == 5`.
  - `Bad_file_is_skipped_others_convert` *(RF 2)*: 3 good + a 0-byte `bad.heic` + a random-bytes `broken.heic` → `Converted == 3`, `Skipped == 2`, each skipped `Error` non-empty.
  - `Second_run_never_overwrites` *(RF 3)*: run twice on `a.jpg` → outputs `a.jpg` and `a (2).jpg`; first output's hash unchanged.
  - `Two_folders_get_their_own_Converted` *(RF 4)*: files in `x\` and `y\` → outputs in `x\Converted` and `y\Converted`; `OutputFolders` has both.
  - `Cancel_keeps_finished_files`: cancel after first progress → `Cancelled == true`, finished outputs exist, no partial file (no 0-byte `.jpg` in `Converted`).
  - `Unwritable_folder_is_blocked`: source folder made read-only via ACL deny-write for current user (restore in `finally`) → `BlockedMessage == NotOnPcMessage`, no output.
  - `Missing_path_is_blocked`: path that is not an existing file system file (e.g. `::{20D04FE0…}\iPhone\DCIM\IMG_1.HEIC`) → `BlockedMessage == NotOnPcMessage`.
  - `Only_verb_types_from_explorer`: `IsVerbType("a.HEIC") == true`, `IsVerbType("a.jpg") == false`.
- [ ] **Step 2: Run** `--filter FullyQualifiedName~ConvertJobTests` → FAIL.
- [ ] **Step 3: Implement** `ConvertJob`. Pre-check: any input that is not an existing file, or whose output folder cannot be created / written (try creating `Converted` and a temp probe file, delete it) → summary with `BlockedMessage = NotOnPcMessage` and no conversion for those; if *all* are blocked return early. Convert with `Parallel.ForEachAsync`, `MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4)`; set `MagickNET`/`ResourceLimits.Memory` so 4 × 48 MP stays under ~2 GB. Results keep input order.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `git commit -m "Add batch photo conversion job"`

### Task 3: Explorer registration (portable + installer + cleanup)

**Files:**
- Modify: `src/MediaXViewer/Services/WindowsIntegration.cs` (`RegisterForCurrentUser`, `Unregister`)
- Modify: `installer/MediaXViewer.iss` (`[Registry]`)
- Test: `tests/MediaXViewer.Tests/CoreTests.cs` (registry tests use a scratch hive key like the existing `Portable_registration_…` test)

**Interfaces:**
- Produces:
  ```csharp
  public const string ConvertVerb = "MediaXViewer.ConvertJpg";
  public static readonly Guid ConvertDropTargetClsid = new("6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94");
  internal static void RegisterConvertVerb(RegistryKey root, string exe);   // root = HKCU or a test key
  internal static void UnregisterConvertVerb(RegistryKey root);
  ```
  Keys written under `root`:
  - `Software\Classes\SystemFileAssociations\<ext>\shell\MediaXViewer.ConvertJpg`: `(default)="Convert to JPG"`, `Icon="\"<exe>\",0"`, `MultiSelectModel="Player"`; subkey `DropTarget`: `CLSID="{6B1E8F3A-9C2D-4E7B-A5F1-3D8C0E2B7A94}"` — for each `ConvertJob.VerbExtensions`.
  - `Software\Classes\CLSID\{6B1E8F3A-…}`: `(default)="MediaX Viewer Convert"`; subkey `LocalServer32`: `(default)="\"<exe>\" -Embedding"`.

- [ ] **Step 1: Write the failing tests**:
  - `Convert_verb_is_registered_for_heic_family_only`: after `RegisterConvertVerb(testKey, exe)` the four verb keys exist with the values above; `.jpg` has none; `.heic` `(default)` and any `UserChoice` under the test key are untouched/absent.
  - `Convert_verb_is_removed_with_registration`: after `UnregisterConvertVerb` no verb or CLSID key remains, and other values under `SystemFileAssociations\.heic\shell` (a dummy sibling verb the test adds) survive.
  - `Stale_registration_cleanup_removes_convert_verb`: extend the existing stale test: register with a missing exe → `RemoveStaleRegistration` returns true and convert keys are gone.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement** both methods; call `RegisterConvertVerb(cu, exe)` from `RegisterForCurrentUser` and `UnregisterConvertVerb(cu)` from `Unregister`. Add the same keys to `MediaXViewer.iss` with `Root: HKA` and `Flags: uninsdeletekey` on the verb and CLSID keys (use `{app}\{#MyAppExe}`).
- [ ] **Step 4: Run** all tests → PASS. Build installer via `build.ps1` and confirm ISCC compiles.
- [ ] **Step 5: Commit** `git commit -m "Register Convert to JPG Explorer verb"`

### Task 4: DropTarget COM server, startup dispatch and progress window

**Files:**
- Create: `src/MediaXViewer/Conversion/ConvertDropTarget.cs` (COM `IDropTarget` + class factory + `CoRegisterClassObject`)
- Create: `src/MediaXViewer/Conversion/ConvertProgressWindow.xaml(.cs)`
- Create: `src/MediaXViewer/Conversion/ExplorerReveal.cs`
- Modify: `src/MediaXViewer/App.xaml.cs` (dispatch before `AppSettings.Load()` / single-instance)
- Test: `tests/MediaXViewer.Tests/ConversionTests.cs` (class `DropTargetTests`)

**Interfaces:**
- Consumes: `ConvertJob.RunAsync`, `ConvertSummary`, `WindowsIntegration.ConvertDropTargetClsid`.
- Produces:
  ```csharp
  internal static class ConvertDropTarget
  {
      // Reads CF_HDROP from a COM IDataObject; returns null when the data has no file-system paths (phone/MTP items).
      internal static IReadOnlyList<string>? ReadFileDrop(System.Runtime.InteropServices.ComTypes.IDataObject data);
      // Registers the class object (REGCLS_SINGLEUSE) and returns a task completing with the dropped files,
      // or null after 30 s without a Drop.
      internal static Task<IReadOnlyList<string>?> ServeOnceAsync();
  }
  internal static class ExplorerReveal { public static void ShowInFolders(IReadOnlyList<string> outputs, int maxFolders = 3); } // SHOpenFolderAndSelectItems
  ```
  Startup dispatch in `App.OnStartup` (before settings/single-instance): `-Embedding` or `/Embedding` → `ServeOnceAsync()` → run job with `ConvertOptions.Telegram` in a `ConvertProgressWindow`; `--convert <files…>` → same window directly (used by tests and as a manual fallback). Neither path creates `MainWindow`; the app shuts down when the progress window closes.
  `ConvertProgressWindow`: themed with existing styles; shows "Converting {Done} of {Total}…", progress bar, Cancel. On finish: if all converted → reveal outputs and close; if any skipped → stays open with "{Converted} converted, {Skipped} skipped" and a "Show details" expander listing file name + error, plus "Open folder" and "Close"; if `BlockedMessage` → shows it with "Close".

- [ ] **Step 1: Write the failing tests**:
  - `Reads_two_hundred_files_from_one_drop`: build `new System.Windows.DataObject(DataFormats.FileDrop, paths[200])`, cast to COM `IDataObject`, `ReadFileDrop` returns the same 200 paths in order.
  - `Drop_without_file_paths_returns_null`: a `DataObject` with only text → `null` (→ caller shows `NotOnPcMessage`).
  - `Convert_switch_runs_without_main_window` (process test): start built `MediaXViewer.exe --convert <2 photos>`; it exits within 60 s with code 0; both JPGs exist in `Converted`. Set env `MEDIAX_NO_REVEAL=1` so `ExplorerReveal` does nothing in tests.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.** COM: `[ComVisible(true)]` class implementing a `[ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(InterfaceIsIUnknown)] IDropTarget` (DragEnter/DragOver set `*pdwEffect = DROPEFFECT_COPY`, Drop reads files and completes the task); class factory implementing `IClassFactory`; `CoRegisterClassObject(clsid, factory, CLSCTX_LOCAL_SERVER, REGCLS_SINGLEUSE, out cookie)` on the STA UI thread; `CoRevokeClassObject` on exit. `ReadFileDrop`: `GetData(FORMATETC{cfFormat=CF_HDROP(15), tymed=TYMED_HGLOBAL})` → `DragQueryFile`; catch `COMException` → null. Call `AllowSetForegroundWindow` is not needed; activate the progress window on show.
- [ ] **Step 4: Run** all tests → PASS.
- [ ] **Step 5: Explorer check (real shell, scripted).** Build, register the portable build for current user (`RegisterForCurrentUser` via Settings or a test hook), in a scratch folder put 3 copies of `MEDIAX_SAMPLES\example.heic` plus 197 `.webp` files written by Magick (both are verb types). In PowerShell: `$f=(New-Object -Com Shell.Application).NameSpace($dir); $items=$f.Items(); $items.Filter(0x40,'*.*'); $items.InvokeVerbEx('MediaXViewer.ConvertJpg')`. Expect: exactly **one** `MediaXViewer` process appears, 200 files in `$dir\Converted`, Explorer opens the folder. Then unregister and confirm the keys are gone and the `.heic` default/UserChoice values are identical to a before-snapshot.
- [ ] **Step 6: Commit** `git commit -m "Convert Explorer selections in one process via DropTarget"`

### Task 5: Convert button and window in the viewer

**Files:**
- Create: `src/MediaXViewer/Conversion/ConvertWindow.xaml(.cs)`
- Modify: `src/MediaXViewer/MainWindow.xaml(.cs)` (toolbar button next to rotate, shortcut **Ctrl+E**), `src/MediaXViewer/Core/AppSettings.cs`
- Test: `tests/MediaXViewer.Tests/CoreTests.cs` (`SettingsTests`)

**Interfaces:**
- Consumes: `ConvertOptions`, `ConvertJob.RunAsync`, `ConvertProgressWindow`.
- Produces: `AppSettings.Convert` of type `ConvertSettings { OutputFormat Format = Jpeg; int? MaxLongSide = 2560; int Quality = 85; bool RemoveLocation = true; string? OutputFolder = null; bool AllPhotos = false; ConvertOptions ToOptions(); }`.

Window fields: Format (JPG / PNG), Size (Telegram 2560 / Full size / Custom long side numeric 320–16384), Quality slider 50–100 (disabled for PNG), "Remove location" checkbox, Output folder ("Next to the photos (Converted)" or a chosen folder via `OpenFolderDialog`), scope ("This photo" / "All photos in this folder" — photos only, videos/audio excluded), Convert / Cancel. Button and shortcut are disabled when the current item is not an image.

- [ ] **Step 1: Write the failing tests**: `Convert_settings_default_to_telegram_preset` (`new AppSettings().Convert.ToOptions() == ConvertOptions.Telegram`), `Convert_settings_round_trip` (save/load keeps PNG + full size + RemoveLocation=false).
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement** settings, window and toolbar/shortcut wiring; remember last choices on Convert; the Explorer verb always uses `ConvertOptions.Telegram`, never these settings.
- [ ] **Step 4: Run** all tests → PASS; launch the app on sample photos, open Convert (button and Ctrl+E), convert "All photos" as PNG full size, confirm outputs and that the viewer keeps working.
- [ ] **Step 5: Commit** `git commit -m "Add Convert window to the viewer"`

### Task 6: Version 1.1.0, docs and release build

**Files:**
- Modify: `src/MediaXViewer/MediaXViewer.csproj`, `installer/MediaXViewer.iss`, `build.ps1`, `.github/workflows/build.yml` (versions → 1.1.0), `README.md` (Convert section + screenshot), `CHANGELOG.md` (1.1.0 entry that also lists the 1.0.2 stale-registration fix, noting 1.0.2 was not released separately), `docs/TESTING.md` (new tests + manual Explorer check)
- Create: `docs/release-notes/v1.1.0.md` (from `template.md`)

- [ ] **Step 1:** Bump versions; write docs. README must state: Windows 11 shows the item under "Show more options"; phone-connected photos must be copied first; location is removed by default.
- [ ] **Step 2:** `./build.ps1 -Version 1.1.0` → Release build, all tests pass (only the known HEVC skip), installer and ZIP produced.
- [ ] **Step 3:** Install the built Setup.exe per-user silently; repeat Task 4 Step 5 against the installed copy (HKA/HKCU keys from the installer); uninstall; confirm verb + CLSID keys removed and `.heic` defaults/UserChoice unchanged; media hashes unchanged.
- [ ] **Step 4: Commit** `git commit -m "Release 1.1.0: photo converter"`; push `main`; wait for CI green; ask the owner before tagging `v1.1.0` (tag triggers the public release).
