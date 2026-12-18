# Third-party notices

MediaX Viewer is MIT-licensed. It redistributes the following unmodified third-party
components. Their licenses apply to those components only.

| Component | Used for | License | Source |
|---|---|---|---|
| **libVLC 3.0** (VideoLAN.LibVLC.Windows NuGet) — includes FFmpeg libavcodec/libavformat, dav1d, libde265 and other codec libraries | Video and audio decoding/playback | GNU LGPL 2.1 or later (libVLC core and modules) | https://www.videolan.org/vlc/libvlc.html · https://code.videolan.org/videolan/vlc |
| **LibVLCSharp** | .NET bindings for libVLC | GNU LGPL 2.1 or later | https://code.videolan.org/videolan/LibVLCSharp |
| **ImageMagick** (via Magick.NET) — includes libheif, libde265, libaom, libwebp, libjpeg-turbo, libpng, libtiff, zlib and others | HEIC/HEIF, AVIF, WebP, animated GIF decoding | ImageMagick License (Apache 2.0 style); libheif and libde265 are GNU LGPL 3.0 | https://imagemagick.org · https://github.com/dlemstra/Magick.NET · https://github.com/strukturag/libheif |
| **Magick.NET** | .NET bindings for ImageMagick | Apache License 2.0 | https://github.com/dlemstra/Magick.NET |
| **MetadataExtractor** | EXIF / camera metadata | Apache License 2.0 | https://github.com/drewnoakes/metadata-extractor-dotnet |
| **TagLib#** (TagLibSharp) | Audio tags and album artwork | GNU LGPL 2.1 | https://github.com/mono/taglib-sharp |
| **.NET 8 runtime** (self-contained) | Application runtime | MIT | https://github.com/dotnet/runtime |

## LGPL compliance

The LGPL-licensed libraries (libVLC and its plugins, LibVLCSharp, TagLib#, libheif, libde265)
are shipped as separate, dynamically loaded DLL files in the installation folder. You may
replace them with modified versions of the same libraries. Their complete source code is
available from the URLs above; for the exact versions used see `src/MediaXViewer/MediaXViewer.csproj`
(LibVLCSharp 3.10.2, VideoLAN.LibVLC.Windows 3.0.24, Magick.NET-Q8-x64 15.1.2,
MetadataExtractor 2.10.0, TagLibSharp 2.3.0).

## Patents and codecs

Some media formats (for example HEVC/H.265, H.264 and AAC) may be covered by patents in some
countries. MediaX Viewer uses open-source decoder implementations distributed by the VideoLAN
and ImageMagick projects. It is your responsibility to make sure that your use complies with
the laws that apply to you.

The full license texts of the bundled libraries are included in their respective source
distributions linked above. The GNU LGPL 2.1 text is available at
https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html and the LGPL 3.0 text at
https://www.gnu.org/licenses/lgpl-3.0.html.
