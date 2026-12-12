# Snap Quest Photo Print — Quick Shop Guide

**Make a job.** Drag JPEG, PNG, TIFF, or supported WebP images into the left panel. Each row holds its own finished-size preset and copy count, so one sheet can contain different jobs. Use **Crop / rotate** to adjust the fill, zoom, rotation, or choose **Fit** to retain the full frame with white borders.

**Choose photo sizes and copies.** Set the common finished size first, then use each row for exceptions. Changing the common size updates every photo. Set copies to zero to skip a photo.

**Set spacing and finish.** Page margin is the minimum distance from the sheet edge to the photo. Photo gap sets the space between columns and rows. Both stay in millimetres even when photo sizes use inches. Cut marks extend into these spaces and need at least 4.5 mm margin and 9 mm gap. Turn them off to use smaller values, including zero. **Print photo border** adds a 0.2 mm black line just inside each trim edge. It is off by default.

**Cut faster with shared lines.** Tick **Shared cut lines** when all photos are the same size. Photos touch each other, and long lines in the margins show where to cut, so one cut separates two photos. If sizes are mixed and do not line up, the app tells you under **Preflight**. Untick it to go back to corner marks.

**Review the sheet.** Choose paper size and portrait or landscape above the preview. For custom stock, open **Custom photo and paper sizes…**, enter a unique paper name and dimensions, and check **Save paper only**. Paper changes preserve finished sizes. The preview shows the first sheet. The dashed margin guide does not print. Check the sheet count and preflight panel. Extra copies flow to more sheets. Small margins can fall outside the printer’s printable area.

Saved jobs retain the sheet and finish settings. Older jobs start with 5 mm margin and 9 mm gap. Review the sheet count before reprinting.

**Brighten or correct a photo.** Click **Crop / rotate**. Try **Auto levels** first for dull photos, then fine-tune with the sliders. **Reset light and colour** puts everything back. Your original file never changes.

**Check an ID photo.** Guides appear in **Crop / rotate** for ID sizes.

1. Zoom and move the photo so the face meets the **Top of head**, **Eyes** and **Chin** lines. Keep the nose on the dashed centre line.
2. Drag the lines to fit the face exactly. The app shows the head and eye measurements and says whether to zoom or move.
3. If the office uses different rules, change the allowed sizes. The app remembers them for that photo size.

The guides never print. Always check the current rules for the document.

**Use a template.** Under **Layout**, choose a template instead of **Auto arrange**. Photos go into the numbered slots in order and continue on more sheets if needed. The template sets the paper, photo sizes, spacing, cut marks and border, so those controls turn grey. Use **Crop / rotate** to adjust a photo inside its slot.

**Make a template.** Click **Edit templates…**, then **New template**.

1. Enter a name and choose the paper.
2. Choose a photo size. Click **Fill sheet** for an even grid, or **Add one slot** to place photos one at a time.
3. Drag a slot to move it, or type exact millimetres. Arrow keys move it 0.5 mm, or 5 mm with Shift.
4. Fix anything shown in red, then click **Save and use**.

A saved job keeps the template as it was when you saved the job. To use a newer version in an old job, choose **Auto arrange**, then choose the template again.

**Check quality.** PPI warnings mean the source crop may look soft at the chosen size. Geometry errors mean an item cannot fit with the current margins/marks; change the size, paper, or cut-mark setting. Save reusable jobs with **Save job**. **Open job** can reopen or duplicate a saved job.

**Export or print.** Export PDFs at the displayed paper dimensions. In the PDF viewer, choose the matching paper and **Actual size / 100%**; turn off Fit/Shrink to page. For direct printing, inspect the Windows driver dialog and confirm matching paper and 100% scaling. The app cannot verify driver expansion or borderless behavior. Print one proof and measure it before a production batch. The app never automatically retries an uncertain print submission.

**Calibrate a printer.** Do this once for each printer, paper size, orientation and borderless setting.

1. Choose your printer, then **Printer profiles and calibration…**. Check the details and click **Save profile**.
2. Click **Print proof…** at Actual size / 100%. Use the same driver settings as your real prints.
3. Measure the two bars, and the corner mark from the left and top paper edges. Enter the four readings in millimetres and click **Save measurements**.
4. Print again. The new sheet says **CHECK PROOF**. Measure it and enter its readings.
5. If everything is within 0.5 mm, the profile is **Verified**. If not, the app adjusts the corrections and asks for another check proof.

**Use a profile.** Pick it under **Printer profile**. The app remembers it for that printer and warns if it is not verified or does not match the sheet. Leave **Use printer corrections in PDF** off unless you will print that PDF on the same printer.

*The app keeps originals untouched. Jobs and settings are local; source files must remain at their saved paths. If a source is missing, output is blocked until it is restored.*
