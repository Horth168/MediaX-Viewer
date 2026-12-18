# Changelog

## 1.0.0 (2026-12-18)

First release.

- A native WPF viewer for 12 image, 10 video and 9 audio formats (32 extensions in total, counting AIF).
- HEIC/HEIF and AVIF through ImageMagick/libheif; video and audio through the bundled libVLC 3.0.24 (FFmpeg), with GPU decoding.
- Photo viewer (zoom, pan, rotate, EXIF, animated GIF/WebP), video and music player, info panel.
- Folder browsing with a virtualized thumbnail strip, disk thumbnail cache and sorting.
- One reused window; selecting several files in Explorer opens them as one set.
- Dark/Light/Windows theme and settings.
- Inno Setup installer (per-user by default) that registers Open with / Default apps without changing existing defaults; portable ZIP.
