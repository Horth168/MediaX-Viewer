# MediaX Viewer

A fast, native Windows 10/11 viewer for **photos, videos and music**. Double-click a file in File Explorer, or right-click it and choose **Open with → MediaX Viewer**, and it opens in a clean, modern window. iPhone **HEIC** photos and **MOV** videos work out of the box, with no codec packs and no other media player needed.

![MediaX Viewer: browsing photos, then right-click › Convert to JPG on 40 iPhone photos](docs/screenshots/demo.gif)

**[⬇ Download MediaXViewer-Setup.exe](https://github.com/Horth168/MediaX-Viewer/releases/latest)**: free, no account, no ads. Windows 10 and 11.

## Features

**Photos**: fit to window or 100 %, zoom with the mouse wheel / `+` `-` `0` `1`, drag to pan, double-click to toggle fit and 100 %, rotate, animated GIF/WebP playback, automatic EXIF orientation, and an info panel with resolution, file size, camera, lens, exposure, date taken and GPS.

![Photo viewer with the info panel and thumbnail strip](docs/screenshots/photo-viewer.jpg)

**Videos**: play/pause, a seek bar, ±10 s, volume and mute, speeds from 0.25× to 2×, loop, fullscreen with auto-hiding controls, and details for codec (H.264, HEVC…), resolution (4K…), frame rate and audio. Hardware-accelerated decoding is used when the GPU supports it.

**Music**: play/pause, timeline, volume, speed, album art, title/artist/album tags and codec details. With autoplay on, the next track starts when one ends.

**Browsing**: opening one file lets you step through every photo, video and song in that folder (arrow keys, `PageUp`/`PageDown`, `Home`/`End`). There's a virtualized thumbnail strip with a disk cache, sorting by name (natural order), date, type or size, and drag and drop of files or folders. Selecting several files in Explorer and pressing Enter opens just those files in one window.

**Convert photos**: select HEIC, HEIF, AVIF or WebP photos in File Explorer, right-click and choose **Convert to JPG**. You get Telegram-ready JPGs (longest side 2560 px, quality 85) in a `Converted` folder next to the originals, which opens when it's done. It works for one photo or hundreds at once, and never changes or overwrites your originals. In the viewer, the **Convert** button (`Ctrl+E`) opens a window for JPG or PNG, other sizes and quality, and the output folder.

- **Windows 11:** the item is under **Show more options** in the right-click menu.
- **Photos on a plugged-in iPhone** can't be converted directly. Copy them to the PC first, then convert.
- **Location is removed by default.** The copies keep only the date taken and the camera make and model. You can choose to keep location in the Convert window.
- **Transparent photos** (some WebP files) get a white background in the JPG.
- **Portable ZIP:** the right-click item appears once you use **Settings → Windows integration → Register for my account (portable)**. If you registered a 1.0.x portable copy and unzip 1.1.0 into the same folder, the item is added by itself when it starts.

![Convert window](docs/screenshots/convert-window.png)

**Windows integration**: Open with, Default apps, a single reused window, Light/Dark/Windows theme, a remembered window size, and an optional "Browse with MediaX Viewer" folder menu entry.

**Settings**: theme, default zoom, autoplay, thumbnail strip, wrap-around and same-kind navigation, window reuse, clearing the thumbnail cache, a Default apps shortcut, codec and format details, and About.

![Settings](docs/screenshots/settings.png)

Everything runs locally. There's no account, internet connection, telemetry, upload or web component.

## Supported formats

| Kind | Extensions | Decoder |
|------|------------|---------|
| Images | JPG, JPEG, PNG, BMP, TIFF, TIF, ICO | Windows Imaging Component |
| Images | HEIC, HEIF, AVIF, WEBP, GIF (animated) | ImageMagick via Magick.NET (includes libheif + libde265 for HEIC) |
| Video | MOV, MP4, M4V, MKV, AVI, WMV, WEBM, MPEG, MPG, 3GP | libVLC 3 (FFmpeg/libavcodec) |
| Audio | MP3, WAV, FLAC, AAC, M4A, OGG, WMA, OPUS, AIFF, AIF | libVLC 3 (FFmpeg/libavcodec) |

Common codecs include H.264/AVC, H.265/HEVC (including iPhone footage), VP8/VP9, AV1, MPEG-1/2/4, WMV, AAC, MP3, FLAC, Opus, Vorbis, ALAC, PCM and WMA.

## Install

1. Download **`MediaXViewer-Setup.exe`** from the [latest release](https://github.com/Horth168/MediaX-Viewer/releases/latest).
2. Run it. It installs for your account by default with no administrator prompt (you can choose "all users" in the first dialog). The installer isn't code-signed yet, so if SmartScreen appears, choose **More info → Run anyway**.
3. Optional tasks: a desktop shortcut, and a "Browse with MediaX Viewer" entry on folders.

There's also a **portable ZIP**. Unzip it anywhere and run `MediaXViewer.exe`. To add a portable copy to Open with, use **Settings → Windows integration → Register for my account (portable)**.

Requirements: Windows 10 or Windows 11, 64-bit (x64). The .NET runtime is bundled.

### Updating from an older version

**You don't need to uninstall first.** Close MediaX Viewer and run the new `MediaXViewer-Setup.exe`. It updates the copy you have in the same folder, and keeps your settings and default apps.

- **If you installed for all users** (in `C:\Program Files`), Setup skips the "for me / all users" question and updates that copy. Windows asks for permission; choose **Yes**.
- **Portable ZIP:** unzip the new version over the old folder.

## Step-by-step guide

<p align="center"><img src="docs/howto/how-to.gif" width="320" alt="How-to: install MediaX Viewer, then right-click › Convert to JPG (Khmer + English)" /></p>

The animation above plays every step (57 s, Khmer + English); a [version with music](docs/howto/MediaXViewer-HowTo.mp4) can be downloaded. Each picture below is one step: the mouse pointer shows what to click.

### 1. Install

1. Download and double-click **`MediaXViewer-Setup.exe`**. On a new PC, choose **Install for me only** if Setup asks.
2. Choose **I accept the agreement**, then click **Next**.
3. Keep the folder and click **Next**.
4. Click **Next** on the extra options.
5. Click **Install**.
6. Click **Finish**.

<p>
<img src="docs/howto/step-01.jpg" width="160" alt="Step 1: double-click MediaXViewer-Setup.exe" />
<img src="docs/howto/step-02.jpg" width="160" alt="Step 2: I accept the agreement, then Next" />
<img src="docs/howto/step-03.jpg" width="160" alt="Step 3: keep the folder, click Next" />
<img src="docs/howto/step-04.jpg" width="160" alt="Step 4: click Next" />
<img src="docs/howto/step-05.jpg" width="160" alt="Step 5: click Install" />
<img src="docs/howto/step-06.jpg" width="160" alt="Step 6: click Finish" />
</p>

### 2. Convert HEIC photos to JPG (right-click)

7. Copy the photos from your iPhone to the PC, open the folder and press **Ctrl + A** to select them all (or select just the ones you want).
8. Right-click the selection and choose **Convert to JPG**. On Windows 11 it's under **Show more options**.
9. Wait a moment while it converts.
10. The **Converted** folder opens with your JPGs, ready to send on Telegram.

<p>
<img src="docs/howto/step-07.jpg" width="200" alt="Step 7: press Ctrl + A to select the photos" />
<img src="docs/howto/step-08.jpg" width="200" alt="Step 8: right-click, Convert to JPG" />
<img src="docs/howto/step-09.jpg" width="200" alt="Step 9: wait while it converts" />
<img src="docs/howto/step-10.jpg" width="200" alt="Step 10: the JPGs are in the Converted folder" />
</p>

### 3. Convert inside the viewer (more choices)

11. Open a photo in MediaX Viewer and click the **Convert** button in the toolbar (or press **Ctrl+E**).
12. Choose JPG or PNG, the size, the quality, whether to remove the location, where to save, and **This photo** or **All photos in this folder**. Then click **Convert**. Your choices are remembered for next time.

<p>
<img src="docs/howto/step-11.jpg" width="200" alt="Step 11: click the Convert button" />
<img src="docs/howto/step-12.jpg" width="200" alt="Step 12: pick format and size, click Convert" />
</p>

If you close the viewer while a conversion is running, it asks first, then finishes the current photo so no file is left half-written.

### Uninstall

Go to **Settings → Apps → MediaX Viewer → Uninstall** (or Control Panel). This removes the program, its registrations (including the **Convert to JPG** right-click item), its thumbnail cache, logs and settings. Your photos, videos and music are never touched, and neither are other apps' file associations.

## Making MediaX Viewer the default app

Windows protects your default-app choices. An app can't change them silently, and MediaX Viewer never tries to. The installer only *registers* the app, so it shows up in Open with and Default apps. You confirm the default yourself:

**Windows 11**
1. Open **Settings → Apps → Default apps** (the last installer page and MediaX Viewer's Settings both have a shortcut).
2. Search for **MediaX Viewer** and open it.
3. Click each type you want (for example `.heic`, `.mov`, `.jpg`, `.png`, `.mp4`, `.mp3`) and choose **MediaX Viewer**.

**Windows 10**
1. Open **Settings → Apps → Default apps → Choose default apps by file type**.
2. Find `.heic`, `.mov`, `.jpg`, `.png`, `.mp4`, `.mp3`… and pick **MediaX Viewer** for each.

**For a single type, from File Explorer:** right-click a file → **Open with → Choose another app** → **MediaX Viewer** → tick **Always use this app to open .xxx files** → OK.

After that, double-clicking those files opens MediaX Viewer.

## Keyboard shortcuts

| Keys | Action |
|------|--------|
| `←` `→` / `PageUp` `PageDown` / `Home` `End` | Previous / next / first / last file |
| `Space` or `K` | Play / pause |
| `J` / `L`, `Ctrl+←` / `Ctrl+→` | Back / forward 10 s |
| `↑` `↓`, `M` | Volume, mute |
| `+` `-` `0` `1` | Zoom in / out / fit / 100 % |
| `Ctrl+R` / `Ctrl+L` | Rotate right / left |
| `F`, `F11`, `Alt+Enter` / `Esc` | Fullscreen / leave fullscreen |
| `I` / `T` | Info panel / thumbnail strip |
| `Ctrl+O` / `Ctrl+Shift+O` | Open files / open folder |
| `Ctrl+E` | Convert photos |
| `Ctrl+,` | Settings |

## Codec notes and limitations

- **HEVC (H.265)** video uses the GPU decoder (D3D11VA/DXVA2) when there is one, or falls back to software decoding. Smooth 4K HEVC playback in software needs a reasonably modern CPU.
- **HDR / Dolby Vision** iPhone videos haven't been tested with a real 10-bit HDR sample yet. HDR colours may look washed out compared with the phone.
- **Very large images** (over 80 megapixels) are shown downscaled to save memory. The info panel shows the original size.
- **DRM-protected** files (for example purchased iTunes videos) can't be played.
- **x64 only** for now. There is no ARM64 or 32-bit build.
- See [docs/TESTING.md](docs/TESTING.md) for exactly what has and hasn't been tested.

## Build from source

You need Windows 10/11 x64, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and, for the installer, [Inno Setup 7](https://jrsoftware.org/isinfo.php).

```powershell
git clone https://github.com/Horth168/MediaX-Viewer.git
cd MediaX-Viewer
dotnet test                                    # unit + decoder tests
dotnet run --project src/MediaXViewer          # run the app (Debug)
powershell -ExecutionPolicy Bypass -File build.ps1 -Version 1.1.0   # tests, publish, ZIP, installer -> artifacts\
```

`build.ps1` finds `ISCC.exe` through `-Iscc`, `%ISCC%` or the standard install locations. The HEIC decode test needs a real HEIC file. Point `MEDIAX_SAMPLES` at a folder that contains libheif's [`example.heic`](https://github.com/strukturag/libheif/raw/master/examples/example.heic) (CI does this automatically).

### Project layout

```
src/MediaXViewer/        WPF app (Core, Imaging, Media, Controls, Services, Themes)
tests/MediaXViewer.Tests xUnit tests (formats, folder scanning, photo conversion, decoding real images/video/audio)
installer/               Inno Setup script + file-association generator
assets/                  App icon (generated by assets/generate-icon.ps1)
docs/                    Testing checklist, release notes, screenshots
.github/workflows/       Windows CI: build, test, installer, release on tags
```

## Reporting bugs

Please [open an issue](https://github.com/Horth168/MediaX-Viewer/issues/new) (or use **Settings → About → Report a bug**) and include:
- your Windows version and MediaX Viewer version (Settings → About),
- the file type and, if possible, where the file came from (for example "iPhone 15 video, 4K HDR"),
- what you expected and what happened,
- the log file, from **Settings → About → Open log folder** (`%LOCALAPPDATA%\MediaXViewer\logs\mediax.log`).

Please don't attach private photos or videos to public issues.

## License

MediaX Viewer is MIT-licensed (see [LICENSE](LICENSE)). It bundles third-party components under their own licenses (libVLC and LibVLCSharp under LGPL 2.1+, ImageMagick under the ImageMagick license, libheif/libde265 under LGPL 3, TagLib# under LGPL 2.1, MetadataExtractor under Apache 2.0, and the .NET runtime under MIT). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
