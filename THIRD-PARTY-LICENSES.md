# Third-party licenses

Atlas Media Studio itself is MIT. See `LICENSE`. The pieces below are not part of that grant.

## SixLabors.ImageSharp 2.1.11

- Copyright © Six Labors and contributors
- License: Apache-2.0
- https://www.nuget.org/packages/SixLabors.ImageSharp/2.1.11
- https://www.apache.org/licenses/LICENSE-2.0

Pinned to 2.1.11 so image processing stays on Apache-2.0. ImageSharp 3.x is published under the Six Labors Split License, which this project does not use.

NuGet audit reports later advisories whose patched releases are 3.2+ / 4.1.2+ (split license), including:

- GHSA-gwg2-r3hj-4w44 (moderate, ICC CLUT allocation)
- GHSA-j3p4-wp97-rph4 (high, HistogramEqualization on a hostile HalfVector4 TIFF)
- GHSA-j9gm-c75j-xc9q and GHSA-jjfr-hcj7-qf5w (high, CCITT T4/T6 buffer writes)
- GHSA-wmxv-xphr-5c9g (moderate, BigTIFF IFD loop)

The app does not call HistogramEqualization. It refuses images above 80 megapixels. TIFF files the app writes are full-color, not 1-bit fax. Opening a malicious TIFF can still reach the decoder. That is the tradeoff of the Apache-2.0 pin.

## FFmpeg (downloaded, not compiled into the app)

The in-app downloader fetches a BtbN **LGPL** Windows x64 build:

- https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl.zip
- Fallback: https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-n8.1-latest-win64-lgpl-8.1.zip

FFmpeg is LGPL-2.1-or-later for this build. It is a separate program. Atlas Media Studio starts it with an argument list and does not link it. GPL-only libraries (libx264, libx265, libxvid) are not in that zip.

Libraries that build typically includes, under their own terms:

- OpenH264 — BSD, Cisco
- libvpx — BSD
- SVT-AV1 — BSD-2-Clause-Patent
- LAME — LGPL
- libopus, libvorbis, libass — BSD / ISC-style as shipped by BtbN

The zip also contains FFmpeg's own `LICENSE` and source offer. Read that file next to the downloaded binaries.

## CommunityToolkit.Mvvm 8.4.0

- Copyright © .NET Foundation and Contributors
- MIT
- https://www.nuget.org/packages/CommunityToolkit.Mvvm

## xUnit and the test SDK

Used only by `tests/AtlasMediaStudio.Tests`, not shipped in `AtlasMediaStudio.exe`.

- xUnit — Apache-2.0, Copyright © .NET Foundation and contributors — https://github.com/xunit/xunit
- Microsoft.NET.Test.Sdk — MIT, Copyright © Microsoft

## .NET 10

The runtime distributed inside the self-contained Windows publish is covered by the .NET license (MIT). https://github.com/dotnet/runtime
