# Changelog

## 1.0.0 — 2026-12-12

First public build of Atlas Media Studio for netsecatlas.com.

- Ten tools: video convert, video compress, trim and merge, audio extract, audio convert, GIF, image convert, image compress and resize, subtitles, and media info / metadata strip
- .NET 10 (`net10.0` class library and tests, `net10.0-windows` WPF app)
- ImageSharp 2.1.11 (Apache-2.0) for still images
- LGPL FFmpeg download (BtbN win64). Encoders used by the app are OpenH264, VP9, SVT-AV1, MPEG-4, AAC, Opus, Vorbis, FLAC, PCM, and LAME
- One-click presets including YouTube 1080p, YouTube 720p, Web-optimized MP4, Archive AV1, Discord-ready 720p, WhatsApp / Discord 25 MB, Email 10 MB, Web-optimized WebP, and Lossless Trim
- Windows GitHub Actions workflow that tests, publishes `AtlasMediaStudio.exe`, runs `--self-test`, and uploads `AtlasMediaStudio-win-x64`
