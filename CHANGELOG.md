# Changelog

## 1.0.2 (2026-12-18)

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
