# Snap Quest Photo Print

Windows desktop application for arranging and outputting photo prints at explicit physical sizes. The first runnable milestone covers image import, per-image size/quantity, crop and rotation, automatic multi-page layout, fixed-position sheet templates, quality preflight, actual-size PDF, native Windows print submission, local SQLite jobs, and printer profiles with two-proof calibration.

## Build and run

- Windows 10 1809 or later / Windows 11, x64.
- Targets .NET 10 LTS (supported through November 14, 2028). Building needs the .NET 10 SDK; running needs the .NET 10 Desktop Runtime. See [Microsoft's .NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy).
- Build: `dotnet restore SnapQuestPhotoPrint.csproj --ignore-failed-sources` then `dotnet build SnapQuestPhotoPrint.csproj -c Release`.
- Run the executable from `bin\Release\net10.0-windows\`.
- Use `scripts\build.ps1` to build/publish and optionally compile the Inno Setup installer when Inno Setup 6 is installed.

The app is offline-first. Jobs, custom size presets, and recent paper/printer selections are stored in `%LOCALAPPDATA%\SnapQuest\PhotoPrint\snapquest.db` using Windows' inbox `winsqlite3.dll`. Source images are not copied or edited; keep their paths available or relink them before output.

## Operator workflow

1. Drag photos into the left panel or choose **Add photos**. Unsupported or damaged images are reported individually; other files continue importing.
2. Set a finished preset, or type width and height. Select each item's own preset when a sheet needs mixed sizes. Enter quantities per image.
3. Choose **Crop / rotate** to position the crop, zoom, rotate, fit the full image with borders, adjust light and colour, or check an ID photo against head guides.
4. Review the paper preview, sheet count, errors, and PPI warnings. Geometry errors block output; low-resolution warnings can be acknowledged.
5. Save the job if it will be reused. Export PDF for an explicit page-size proof, or choose **Print…** and check the selected driver, stock, and scaling before confirming submission.
6. Calibrate each printer once per paper, orientation and finish (see below). Hardware verification is still pending until measured on the shop printer.

## Printer profiles

**Printer profiles and calibration…** stores one profile per printer, paper, orientation and borderless setting. The first proof prints without corrections. Four ruler readings (two 100 mm bars and a corner mark 10 mm from the left and top edges) set the size and position corrections: `scale = expected ÷ measured` and `shift = expected − measured × scale`. The check proof prints with corrections. The profile becomes **Verified** only when all four readings are within ±0.5 mm; otherwise the remaining error is added to the corrections and another check proof is needed.

Corrections apply to direct printing only when the printer, paper size and orientation match the profile. They never change the job, the preview, or preflight geometry. PDFs stay exact unless **Use printer corrections in PDF** is ticked.

## Photo adjustments and ID guides

**Crop / rotate** also has exposure (±2 stops, applied to light rather than screen values), brightness, contrast, saturation and **Auto levels**, which stretches the visible crop to full black and white. Settings are saved per photo with the job and applied in the crop pipeline, so preview, PDF and direct printing match. Source files are never changed.

ID guides appear automatically for 1 × 1 in, 2 × 2 in and 35 × 45 mm photos, and can be shown for any size. Ranges for head height and eye position are editable and remembered per photo size. Starting values are 25–35 mm head and 28–35 mm eyes for 2 × 2 in, and 32–36 mm head with eyes 50–70% up for 35 × 45 mm. Check them against the current rules of the office that will accept the photo. There is no face detection: the operator places the lines. Guides are never printed or exported.

## Shared cut lines

With **Cut marks** on, **Shared cut lines** replaces the marks at each photo corner with one line per cut, drawn from the paper edge to 1.5 mm short of the photos. Photos can then touch, so one cut separates two of them. It works in **Auto arrange** and in templates, and needs a 4.5 mm margin. Every cut must run straight across the sheet without crossing a photo. If the photos do not line up, preflight says so and corner marks print instead when there is a 9 mm gap; otherwise no cut marks print.

## Sheet templates

Choose **Auto arrange** or a template under **Layout**. **Edit templates…** opens the editor: pick the paper, add slots or fill the sheet with a grid, then drag, nudge or type exact positions in millimetres. Templates cannot be saved while slots overlap, leave the paper, or lack room for cut marks.

Photos fill slots in number order, honouring copy counts and continuing onto extra sheets. Each photo is cropped to its slot, so per-photo sizes, margin and gap are ignored in this mode. Preview, PDF and direct printing use the slot positions exactly. A job keeps its own copy of the template, so later edits do not change saved jobs. Two examples are added the first time the app runs: 6 ID photos on 4 × 6 in stock (needs borderless printing) and 8 calling cards on A4.

## Verification commands

```powershell
dotnet run --project SnapQuestPhotoPrint.csproj -- --verify-geometry .\outputs\geometry-checks.json
dotnet run --project SnapQuestPhotoPrint.csproj -- --verify-export .\outputs
dotnet run --project SnapQuestPhotoPrint.csproj -- --verify-ui .\outputs
pdfinfo .\outputs\mixed-size-proof.pdf
```

`--verify-export` checks JPEG decode, crop/layout output, mixed-size placements, exact A4 PDF `MediaBox`, and calibration PDF creation. It does not submit physical prints. `--verify-ui` drives the real windows with a temporary database and saves pictures of them. `scripts\verify.ps1` runs all three.

## Current milestone boundary

Signed and self-contained runtime packaging is not in this milestone. The native print UI requests exact paper size, but the final scaling and borderless expansion are still driver-controlled and are not claimed as verified. WebP decoding depends on an installed Windows Imaging Component codec.

## PDF output and licensing

To keep builds runnable offline, the first milestone uses a small in-project PDF 1.4 writer. It writes exact `MediaBox` dimensions, embeds cropped JPEG image streams, and draws vector cut marks. It has no third-party PDF dependency or added commercial license. This is intentionally narrow; before shipping broadly, replace or independently review it against a maintained commercial-use library (PDFsharp is MIT licensed) and add a fuller PDF conformance test suite.
