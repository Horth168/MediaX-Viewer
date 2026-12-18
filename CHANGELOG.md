# Changelog

## 1.1.0 (2026-12-18)

- **New: Convert to JPG.** Select HEIC, HEIF, AVIF or WebP photos in File Explorer, right-click and choose **Convert to JPG**. The copies are made with the Telegram preset (JPG, longest side 2560 px, never enlarged, quality 85, upright, sRGB) in a `Converted` folder next to the originals, which then opens with the new files selected. Works for one photo or hundreds in a single run. Originals are never changed, and an existing file is never overwritten (a clash becomes `IMG_1234 (2).jpg`).
- **Location is removed by default.** Only the date taken and the camera make and model are kept; GPS and all other metadata are dropped. The copy's file date is the date taken.
- **New: Convert window in the viewer** (toolbar button or `Ctrl+E`) for the current photo or all photos in the strip: JPG or PNG, Telegram / full / custom size, quality, keep or remove location, and output folder. Your last choices are remembered.
- Photos on a plugged-in iPhone can't be converted directly: MediaX Viewer asks you to copy them to the PC first.
- On Windows 11 the item appears under **Show more options**. It doesn't change which app opens a file or your default apps, and uninstalling removes it completely (no empty registry keys are left behind).
- Portable ZIP: the item appears after **Settings → Windows integration → Register for my account (portable)**. If you registered a 1.0.x portable copy and unzip 1.1.0 into the same folder, the item is added by itself when it starts.
- Transparent areas (for example in WebP stickers) become white in the JPG instead of black. PNG output keeps transparency.
- Closing the viewer while a conversion is running asks first. If you choose to stop, the file being written is finished before MediaX Viewer closes, so no half-written file is left.
- If the folder chosen in the Convert window can't be written to, MediaX Viewer says so and asks you to choose another folder.
- Includes the 1.0.2 fix below. 1.0.2 was not released separately.
- Fixed (from 1.0.2): MediaX Viewer showed a blank icon in **Settings → Default apps**, and double-clicking files could try to start a deleted copy. This happened after the portable ZIP was registered and later deleted, and MediaX Viewer was then installed with the installer: the old per-user registration overrode the installed one. MediaX Viewer now removes its own registrations that point to a `MediaXViewer.exe` that no longer exists. It does this when it starts, and the installer starts it by default. Default-app choices are not changed.

## 1.0.2 (not released separately)

- Fixed: MediaX Viewer showed a blank icon in **Settings → Default apps**, and double-clicking files could try to start a deleted copy. This happened after the portable ZIP was registered and later deleted, and MediaX Viewer was then installed with the installer: the old per-user registration overrode the installed one. MediaX Viewer now removes its own registrations that point to a `MediaXViewer.exe` that no longer exists. It does this when it starts, and the installer starts it by default. Default-app choices are not changed.

## 1.0.1 (2026-12-18)

- **Different File Explorer icons for photos, videos and music.** Files opened with MediaX Viewer used to show the app icon, so HEIC photos and MOV videos looked identical. Photos now show a green PHOTO icon, videos a red VIDEO icon and music an orange AUDIO icon.
- A portable copy registered through Settings updates these icons by itself the next time it starts. Your default-app choices are kept.

## 1.0.0 (2026-12-18)

First release.

- A native WPF viewer for 12 image, 10 video and 9 audio formats (32 extensions in total, counting AIF).
- HEIC/HEIF and AVIF through ImageMagick/libheif; video and audio through the bundled libVLC 3.0.24 (FFmpeg), with GPU decoding.
- Photo viewer (zoom, pan, rotate, EXIF, animated GIF/WebP), video and music player, info panel.
- Folder browsing with a virtualized thumbnail strip, disk thumbnail cache and sorting.
- One reused window; selecting several files in Explorer opens them as one set.
- Dark/Light/Windows theme and settings.
- Inno Setup installer (per-user by default) that registers Open with / Default apps without changing existing defaults; portable ZIP.
