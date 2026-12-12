# Roadmap

## v1.0

Shipped in this release:

- Video format converter with YouTube 1080p, YouTube 720p, Web-optimized MP4, Archive AV1, and Discord-ready 720p presets
- Video compressor with WhatsApp / Discord 25 MB (calculated OpenH264 bitrate), Email 10 MB (two-pass VP9), and Small / Balanced / High Quality VP9 CRF presets
- Lossless trim, frame-accurate trim, lossless merge, and compatible merge
- Audio extract and batch audio convert (MP3, WAV, FLAC, M4A, OGG, AAC)
- Palette GIF maker with FPS, width, and clip range
- Batch image convert, compress, resize, and target-kilobyte encode
- Subtitle burn and subtitle extract
- Media inspect and metadata strip for images, video, and audio
- FFmpeg/FFprobe detection and one-click download of the BtbN LGPL Windows build
- Dark and light UI, batch queues, progress, cancel, and open-output-folder
- xUnit coverage and a Windows CI artifact with `--version` / `--self-test`

## v1.1 and later

- Optional hardware encoders (NVENC, QSV, AMF) when the installed FFmpeg exposes them
- A small preview player for trim in and out points
- Subtitle timing offset and plain styling controls beyond font size
- Crop, rotate, and a still watermark
- Audio loudness normalization (EBU R128)
- HEIC and AVIF stills
- Drag-and-drop reorder on the merge queue is already there; a simple timeline is the next step
- Saved custom presets
- Localization

HEVC stays out until an LGPL-compatible encoder is part of the downloaded build. x264 and x265 are GPL and are intentionally not required.
