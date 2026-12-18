# Photo converter in MediaX Viewer — design

Date: 2026-12-18 · Ships in: MediaX Viewer v1.1.0 (also carries the untagged 1.0.2 stale-registration fix)

## Intent

People in Cambodia take photos on iPhones (HEIC) and want to send them from a Windows PC on Telegram.
HEIC often can't be opened by the recipient, and paid or ad-filled converters are the usual answer.
MediaX Viewer already decodes HEIC for free, so it should also convert, in as few clicks as possible.

Success: select a pile of iPhone photos in File Explorer → right-click → "Convert to JPG" → a folder opens
with JPGs ready to drag into Telegram. No questions asked, no ads, no upload, nothing leaves the PC.

## Goals

- Explorer right-click **"Convert to JPG"** on HEIC/HEIF photos: converts instantly with the Telegram preset, no dialog.
- Works for one photo or a large selection (dozens to hundreds) in one go.
- A **Convert** button in the viewer opens a settings window for the less common cases (other format/size/quality, keep location).
- Output defaults tuned for Telegram (below). Original files are never modified, moved or deleted.

## Non-goals

- Video conversion (MOV → MP4). Separate, larger feature; maybe later.
- Editing (crop, filters), uploading, or sending to Telegram directly.
- Converting *to* HEIC.

## Anti-goals (would be a failure even if it works)

- Touching, overwriting or deleting an original photo, ever.
- Leaking the photo's GPS location by default.
- Changing the user's default apps or UserChoice, or leaving registry entries behind after uninstall.
- Sending photos anywhere over the network.
- Silently overwriting an existing file in the output folder.

## The Telegram preset (instant right-click defaults)

| Setting | Value | Why |
|---|---|---|
| Format | JPG | Opens everywhere; Telegram previews it |
| Size | longest side 2560 px; never upscale smaller photos | Telegram's own HD photo limit; less upload time |
| Quality | 85 | Visually clean, ~0.8–1.5 MB per iPhone photo |
| Orientation | applied to the pixels, tag reset to normal | Photos are upright on every app |
| Colour | converted to sRGB (iPhone shoots Display P3) | Colours look the same on all screens |
| Metadata | only date taken + camera make/model are written; everything else dropped (GPS, XMP, Apple MakerNotes, other EXIF) | Location can hide in XMP/MakerNotes too, so allow-list, not block-list *(my call)* |
| File date | the new file's modified date = date taken (falls back to the original's modified date) | Explorer and Telegram sort by it *(my call)* |
| Output folder | `Converted` folder next to the originals | Easy to find; originals untouched |
| Name | same base name + `.jpg`; on clash `IMG_1234 (2).jpg` | Never overwrite |
| When done | the `Converted` folder opens in Explorer with the new files selected | Drag straight into Telegram |

## Approaches considered

1. **Right-click converts instantly with the preset; viewer toolbar button opens a settings window.** — **Chosen.**
   Fastest for the common case; full control still available inside the app.
2. Both entry points always show a settings window. More control, but an extra screen on the most frequent task.
3. A right-click submenu with several presets. No window, but long menus, and Windows 11 hides them under "Show more options" anyway.

Also decided: this is a feature of MediaX Viewer, not a separate app (same repo, same installer, v1.1.0).

## How it behaves

**Only photos already on the PC (decided by the owner).** Photos browsed straight from a plugged-in iPhone (MTP),
or in a folder the app can't write to, are not converted: the progress window says
"Copy the photos to your PC first" (Khmer-friendly plain wording) and nothing else happens. Converting straight from
the phone is a possible later feature.

**Right-click flow.** The whole Explorer selection must reach **one** conversion job, reliably for hundreds of files,
whatever the "reuse window" setting is and whether or not a viewer window is open. The existing 2.5 s
open-request merge and one-connection pipe are not enough for this. *(My call: the builder picks the mechanism — e.g. a
shell DropTarget/ExecuteCommand handler that receives the full selection, or a dedicated convert channel that batches
launches — and proves it with a test that sends 200 files.)* Convert requests never open or change a viewer window. No viewer window opens; a small progress
window shows "Converting 12 of 40…" with Cancel, then closes and the `Converted` folder opens.
Files that fail (corrupt, unsupported) are skipped; the progress window ends with "38 converted, 2 skipped" and a way
to see which and why. Cancel stops after the current file and keeps what is already done.

**Viewer flow.** A Convert button in the toolbar (and a shortcut) applies to the current photo, or to all photos in
the strip when chosen. It opens the Convert window: format (JPG / PNG), size (Telegram 2560 / Full size / custom long side),
quality (JPG only), "Remove location" (on), output folder. Last-used choices are remembered in settings.
The right-click preset itself stays fixed (not changed by the window) — my call, so the instant action is predictable.

**Which files get the right-click item.** HEIC and HEIF. *(My call: AVIF and WebP also confuse Windows users and are already
decoded by the app, so they get it too; JPG/PNG do not, since "Convert to JPG" on a JPG reads oddly. Builder may revisit.)*
In a mixed selection, files of other types are left alone and not counted as "skipped". *(My call.)*

**Registration.** The verb is registered under `Software\Classes\SystemFileAssociations\<ext>\shell\MediaXViewer.ConvertJpg`
(HKA root in the installer; HKCU in the portable "register" path). This adds a menu item without changing which app opens
the file and without touching UserChoice. `MultiSelectModel = Player` so the item shows for large selections.
Uninstall and the existing stale-registration cleanup remove these keys too.

## Constraints

- .NET 8 WPF, x64, existing Magick.NET-Q8 (libheif) decoder and the existing `ImageLoader` orientation logic.
- Must work in both the installer (per-user and all-users) and portable ZIP registration paths.
- Existing tests keep passing; new behaviour gets tests (preset output size, no GPS/XMP/MakerNotes in output,
  date taken kept and set as file date, never overwrite, originals unchanged by hash, registry add/remove,
  a 200-file selection becomes one job, read-only/phone location gives the "copy first" message).
- Windows 10 and 11. On Windows 11 the item appears under "Show more options" (classic menu); a top-level Windows 11
  menu item needs a packaged app/COM handler and is out of scope for v1.1.0.

## Left to the builder

- Exact UI layout of the Convert and progress windows (follow the existing theme styles).
- How the single-instance path tells a "convert" request apart from an "open" request.
- Parallelism of conversion (keep memory sane for 48 MP photos).
- Exact keyboard shortcut for Convert.
