# Snap Quest Photo Print

Windows desktop application for arranging and outputting photo prints at explicit physical sizes. The first runnable milestone covers image import, per-image size/quantity, crop and rotation, automatic multi-page layout, quality preflight, actual-size PDF, native Windows print submission, local SQLite jobs, and calibration proof export.

## Build and run

- Windows 10 1809 or later / Windows 11, x64.
- Current compiled milestone targets .NET 8 and needs the .NET 8 Desktop Runtime. **.NET 8 reached end of support on November 10, 2026.** Move the production branch to .NET 10 LTS (supported through November 14, 2028) before shop deployment. This build environment only has .NET 7–9 SDKs and no network package restore, so the supported .NET 10 SDK could not be installed here. See [Microsoft's .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy).
- Build: `dotnet restore SnapQuestPhotoPrint.csproj --ignore-failed-sources` then `dotnet build SnapQuestPhotoPrint.csproj -c Release`.
- Run the executable from `bin\Release\net8.0-windows\`.
- Use `scripts\build.ps1` to build/publish and optionally compile the Inno Setup installer when Inno Setup 6 is installed.

The app is offline-first. Jobs, custom size presets, and recent paper/printer selections are stored in `%LOCALAPPDATA%\SnapQuest\PhotoPrint\snapquest.db` using Windows' inbox `winsqlite3.dll`. Source images are not copied or edited; keep their paths available or relink them before output.

## Operator workflow

1. Drag photos into the left panel or choose **Add photos**. Unsupported or damaged images are reported individually; other files continue importing.
2. Set a finished preset, or type width and height. Select each item's own preset when a sheet needs mixed sizes. Enter quantities per image.
3. Choose **Crop / rotate** to position the fill crop, zoom, rotate, or fit the full image with borders.
4. Review the paper preview, sheet count, errors, and PPI warnings. Geometry errors block output; low-resolution warnings can be acknowledged.
5. Save the job if it will be reused. Export PDF for an explicit page-size proof, or choose **Print…** and check the selected driver, stock, and scaling before confirming submission.
6. Print the calibration proof at **Actual size / 100%** and measure the horizontal and vertical references. Hardware verification is still pending until measured on the shop printer.

## Verification commands

```powershell
dotnet run --project SnapQuestPhotoPrint.csproj -- --verify-geometry .\outputs\geometry-checks.json
dotnet run --project SnapQuestPhotoPrint.csproj -- --verify-export .\outputs
pdfinfo .\outputs\mixed-size-proof.pdf
```

`--verify-export` checks JPEG decode, crop/layout output, mixed-size placements, exact A4 PDF `MediaBox`, and calibration PDF creation. It does not submit physical prints.

## Current milestone boundary

Fixed-position template editing, shared continuous cut guides, verified printer profiles with stored X/Y correction and second-proof state, adjustable ID head guides, full exposure/contrast controls, and signed/self-contained runtime packaging are not in this milestone. The native print UI requests exact paper size, but the final scaling and borderless expansion are still driver-controlled and are not claimed as verified. WebP decoding depends on an installed Windows Imaging Component codec.

## PDF output and licensing

To keep builds runnable offline, the first milestone uses a small in-project PDF 1.4 writer. It writes exact `MediaBox` dimensions, embeds cropped JPEG image streams, and draws vector cut marks. It has no third-party PDF dependency or added commercial license. This is intentionally narrow; before shipping broadly, replace or independently review it against a maintained commercial-use library (PDFsharp is MIT licensed) and add a fuller PDF conformance test suite.
