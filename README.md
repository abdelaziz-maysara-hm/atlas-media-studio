# Atlas Media Studio

Free, lightweight Windows desktop toolkit for the media jobs people actually search for. Version 1.0 is a .NET 10 WPF app from [netsecatlas.com](https://netsecatlas.com): ten tools, no ads, no accounts, and no FFmpeg binaries in git.

## Tools

| Tool | What it does |
| --- | --- |
| Video Format Converter | MP4, MKV, AVI, MOV, WebM. One-click presets: YouTube 1080p, YouTube 720p, Web-optimized MP4, Archive AV1, Discord-ready 720p. |
| Video Compressor | Target size from duration (WhatsApp / Discord 25 MB, Email 10 MB) or VP9 CRF presets: Small, Balanced, High Quality. |
| Video Trimmer & Merger | Lossless Trim (stream copy) and frame-accurate VP9 trim. Lossless Merge and Compatible Merge. |
| Audio Extractor | Video to MP3, WAV, FLAC, M4A, OGG, or AAC, with bitrate presets. |
| Audio Format Converter | Batch convert the same audio formats. |
| Video to GIF Maker | Palette-optimized GIF with FPS, width, and an optional clip range. |
| Batch Image Converter | PNG, JPEG, WebP, BMP, TIFF, ICO via ImageSharp. Web-optimized WebP is the default. |
| Batch Image Compressor & Resizer | Quality, max width/height (aspect kept), or a target kilobyte size. |
| Subtitle Burner & Extractor | Burn SRT/ASS/SSA/VTT into a VP9 WebM, or extract text tracks to SRT. |
| Media Info & Metadata Stripper | Codecs, resolution, duration, tags, EXIF, and GPS. Strip writes a clean copy. |

Every tool has drag-and-drop, a batch queue where that makes sense, a progress percent, cancel, a status line, and **Open output folder**. Switching tools does not reset the sidebar scroll position.

Image output is rewritten from pixels, so EXIF and GPS do not come along. Video and audio strip removes container tags and chapters. Encoder captions stored inside an H.264 bitstream are not rewritten.

## FFmpeg

The app does not ship `ffmpeg.exe` or `ffprobe.exe`. It looks in this order:

1. The folder that contains `AtlasMediaStudio.exe`
2. An `ffmpeg` folder next to the executable
3. `%LocalAppData%\AtlasMediaStudio\ffmpeg`
4. `PATH`

**Download FFmpeg** fetches the BtbN **LGPL** Windows x64 build (not the GPL build):

- Primary: `ffmpeg-master-latest-win64-lgpl.zip`
- Fallback: `ffmpeg-n8.1-latest-win64-lgpl-8.1.zip`

That build includes OpenH264, SVT-AV1, VP9, Opus, Vorbis, and LAME. It does **not** include GPL encoders such as x264 or x265. Presets are written for those LGPL encoders:

- H.264 is OpenH264, bitrate-based (YouTube 1080p is 8 Mbps, the WhatsApp / Discord 25 MB preset calculates bitrate from duration).
- VP9 is libvpx, including two-pass for the Email 10 MB preset.
- AV1 is SVT-AV1.
- MP3 is LAME, which BtbN builds into the LGPL variant.

Image tools do not need FFmpeg.

## Build and test

Requires the .NET 10 SDK.

```bash
dotnet restore AtlasMediaStudio.slnx
dotnet build AtlasMediaStudio.slnx -c Release
dotnet test AtlasMediaStudio.slnx -c Release
```

On Linux, the WPF project cross-compiles with `EnableWindowsTargeting=true` (already set in the app project). Integration tests run when `ffmpeg` and `ffprobe` are on `PATH`. They generate short samples with the native MPEG-4 encoder, then exercise convert, compress, trim, merge, audio, GIF, subtitles, and metadata stripping for real.

Publish a single-file Windows x64 app:

```bash
dotnet publish src/AtlasMediaStudio.App/AtlasMediaStudio.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

Headless checks, used by Windows CI before anyone launches the GUI:

```text
AtlasMediaStudio.exe --version
AtlasMediaStudio.exe --self-test
```

`--self-test` exits 0 after checking presets, command builders, subtitle escaping, and a real ImageSharp convert/resize/strip. It does not open a window.

GitHub Actions (`.github/workflows/build-windows.yml`) runs on `windows-latest` for push, pull request, and `workflow_dispatch`. It restores, builds, tests, publishes `AtlasMediaStudio.exe`, runs `--version` and `--self-test`, and uploads the artifact `AtlasMediaStudio-win-x64`.

## Layout

- `src/AtlasMediaStudio.Core` — command builders, bitrate math, FFmpeg locate/install, image pipeline, batch runner, self-test. No WPF.
- `src/AtlasMediaStudio.App` — .NET 10 WPF UI (`net10.0-windows`).
- `tests/AtlasMediaStudio.Tests` — xUnit coverage for every tool's logic plus real FFmpeg runs when the binaries are present.

Core types the UI calls: `StudioEngine` for video and audio, `ImageEngine` for still images.

## Theme

Fluent-inspired dark theme by default, with a light mode toggle. The choice is stored in `%LocalAppData%\AtlasMediaStudio\settings.json`.

## License

The application is MIT. Third-party terms are in `THIRD-PARTY-LICENSES.md`. FFmpeg is downloaded separately and is not linked into the executable.
