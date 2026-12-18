# Testing MediaX Viewer

## Automated tests (`dotnet test`, also run in CI on `windows-latest`)

`tests/MediaXViewer.Tests` has 89 tests. They decode **real files** with the same code paths the app uses:

| Area | What is checked |
|------|-----------------|
| Formats | All 32 extensions map to the right kind; no duplicates; the installer registers exactly that list |
| Folder browsing | Natural sort, sort modes, hidden/system files skipped, 3,000-file folder scan time |
| Opening | One file → its folder; several files → that selection; folders; missing/unsupported paths; files arriving one per process merge into one selection |
| Settings | Save/load round trip; a corrupt settings file falls back to defaults |
| Images | JPG, PNG, BMP, TIF, TIFF, WEBP, GIF, AVIF generated and decoded; a real HEIC sample (libheif's `example.heic`); EXIF orientation 6 is rotated; animated GIF frame delays; largest ICO frame; 96 MP image downscaled; corrupt and missing files fail gracefully; EXIF camera metadata |
| Video | MP4, MOV, M4V, 3GP, MKV, AVI (MPEG-4), MPG (MPEG-2), MPEG (MPEG-1), WMV (WMV2) generated and then parsed, measured and thumbnailed; H.264 + AAC MP4 encoded by Windows Media Foundation; HEVC encoded by Windows (skipped if the HEVC encoder isn't installed); corrupt video files |
| Audio | WAV, OGG, OPUS, M4A (AAC), WMA, FLAC duration, codec and channel detection |

Last local run (Windows 10 22H2, build 19045): **88 passed, 1 skipped**. The skipped test is the HEVC encode, because Windows on the test machine has no HEVC Video Extensions encoder.

## Manual Windows integration tests

These were run by hand on **Windows 10 Enterprise 22H2 (19045), x64**, using the installer built by `build.ps1`.

| # | Scenario | Result |
|---|----------|--------|
| 1 | Silent per-user install (`/CURRENTUSER`): files, Start Menu shortcut, uninstaller | ✅ Pass |
| 2 | Registry: ProgIDs, `Applications\MediaXViewer.exe`, Capabilities (32 types), RegisteredApplications, App Paths, OpenWithProgids | ✅ Pass |
| 3 | Existing defaults untouched (the existing `.heic` default stayed the same) | ✅ Pass |
| 4 | MediaX Viewer listed as a recommended **Open with** handler for .heic .mov .jpg .png .mp4 .mp3 (`SHAssocEnumHandlers`) | ✅ Pass |
| 5 | Open with (shell handler invoke) on a HEIC, MOV, JPG, MP4 and M4A, from a cold start and with the app already running | ✅ Pass: the file opens and the running window is reused |
| 6 | Four files opened at the same time, as Explorer does for a multi-selection | ✅ Pass: one window, a 4-file selection |
| 7 | Folder navigation, thumbnail strip including video thumbnails, sorting | ✅ Pass |
| 8 | HEIC photo display; MOV and H.264 MP4 playback; M4A audio with info panel | ✅ Pass |
| 9 | Fullscreen video (F11/Esc), Settings window, Light/Dark following Windows | ✅ Pass |
| 10 | Silent uninstall: app folder, ProgIDs, Open-with entries, capabilities, App Paths and Start Menu removed; the cache/log/settings folder emptied; media files unchanged (hashes compared); other apps' defaults unchanged | ✅ Pass |

## Not tested yet (please help!)

- **Windows 11.** Only Windows 10 was available. The Windows 11 Default apps page (`ms-settings:defaultapps?registeredAppUser=…`) is used on build 22621+ but hasn't been checked.
- **Choosing MediaX Viewer as the default in Settings, then double-clicking.** Windows requires the user to make this choice by hand, and the test session couldn't click through Windows' own dialogs. The registration it relies on (Capabilities + RegisteredApplications) was verified.
- **A real right-click → Open with in File Explorer by a person.** The same shell handler was invoked programmatically (test 5).
- **A real iPhone HEVC (10-bit, HDR/Dolby Vision) MOV.** No sample or HEVC encoder was available. HEVC decoding comes from the bundled libVLC/libavcodec.
- **"All users" (administrator) install.**
- **Very large real collections** (tens of thousands of files) and long 4K videos. Only a 3,000-file synthetic folder scan was measured.
- **High-DPI multi-monitor setups, touch and pen input.**

## Manual checklist for a release

1. Install `MediaXViewer-Setup.exe` (default options).
2. Right-click a `.heic` → Open with → MediaX Viewer. The photo shows and the info panel has camera data.
3. Right-click an iPhone `.mov` → Open with → MediaX Viewer. It plays with sound, seek works, and fullscreen works.
4. Open a `.jpg`, `.png`, `.mp4` and `.mp3`.
5. Settings → Default apps → MediaX Viewer → set `.heic` and `.mov` → double-click opens MediaX Viewer.
6. Select 3–4 files in Explorer → Enter. One window opens with only those files.
7. Open a folder with 1,000+ photos. Scrolling the thumbnail strip stays smooth, and ← → is instant.
8. Open a corrupt or zero-byte file. A friendly error appears and the app doesn't crash.
9. Uninstall. Your media files are still there, and the other apps' defaults are unchanged.
