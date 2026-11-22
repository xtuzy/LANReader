using K2PdfOpt.Core;

namespace K2PdfOpt.Analysis;

/// <summary>Python k2pdfopt.bmpregion.py port. Names follow the source pipeline where practical.</summary>
public static class bmpregion
{
    public static BitmapRegion bmpregion_init(byte[,] bmp8, int dpi, int bgcolor = 250)
        => new(bmp8, dpi, bgcolor);

    public static BitmapRegion bmpregion_copy(BitmapRegion region, bool copyTextRows = false)
    {
        var clone = new BitmapRegion(region.Bmp8, region.Dpi, region.BgColor)
        {
            C1 = region.C1, C2 = region.C2, R1 = region.R1, R2 = region.R2,
            BBox = region.BBox
        };
        if (copyTextRows) foreach (var row in region.TextRows.TextRow) clone.TextRows.TextRow.Add(row.Clone());
        return clone;
    }

    private static int trim_to(int[] count, int i1, int i2, double gaplen, int dpi, double defectSizePts)
    {
        int igaplen = Math.Max(1, (int)(gaplen * dpi / 72.0));
        int clevel = 0;
        int dlevel = (int)(Math.Pow(defectSizePts * dpi / 72.0, 2) * Math.PI / 4.0 + .5);
        int direction = i2 > i1 ? 1 : -1;
        int defectStart = -1, lastDefect = -1, dcount = 0, i = i1;
        while (i != i2)
        {
            if (count[i] <= clevel) { dcount = 0; i += direction; continue; }
            if (dcount == 0)
            {
                if (defectStart >= 0) lastDefect = defectStart;
                defectStart = i;
            }
            dcount += count[i];
            if (dcount >= dlevel)
            {
                if (lastDefect >= 0 && Math.Abs(defectStart - lastDefect) <= igaplen) return lastDefect;
                return defectStart;
            }
            i += direction;
        }
        if (defectStart < 0) return i1;
        if (lastDefect < 0) return defectStart;
        return Math.Abs(defectStart - lastDefect) <= igaplen ? lastDefect : defectStart;
    }

    public static TextRow bmpregion_calc_bbox(BitmapRegion region, K2PdfOptSettings settings, bool calcTextParams = false)
    {
        int h = region.Height, w = region.Width;
        if (!(0 <= region.C1 && region.C1 <= region.C2 && region.C2 < w && 0 <= region.R1 && region.R1 <= region.R2 && region.R2 < h))
            throw new ArgumentException($"Invalid region bounds ({region.C1},{region.R1})-({region.C2},{region.R2}) for {w}x{h}");
        var bbox = new TextRow(region.C1, region.R1, region.C2, region.R2);
        region.BBox = bbox;
        region.RowCount = new int[h]; region.ColCount = new int[w];
        for (int y = region.R1; y <= region.R2; y++) for (int x = region.C1; x <= region.C2; x++)
        {
            if (region.Bmp8[y, x] < region.BgColor) { region.RowCount[y]++; region.ColCount[x]++; }
        }
        double leftGap = settings.SrcLeftToRight ? 2.0 : 4.0;
        double rightGap = settings.SrcLeftToRight ? 4.0 : 2.0;
        bbox.C1 = trim_to(region.ColCount, bbox.C1, bbox.C2, leftGap, region.Dpi, settings.DefectSizePts);
        bbox.C2 = trim_to(region.ColCount, bbox.C2, bbox.C1, rightGap, region.Dpi, settings.DefectSizePts);
        bbox.R1 = trim_to(region.RowCount, bbox.R1, bbox.R2, 4.0, region.Dpi, settings.DefectSizePts);
        bbox.R2 = trim_to(region.RowCount, bbox.R2, bbox.R1, 4.0, region.Dpi, settings.DefectSizePts);
        return bbox;
    }

    public static void bmpregion_trim_margins(BitmapRegion region, K2PdfOptSettings settings, int flags)
    {
        var bbox = bmpregion_calc_bbox(region, settings, (flags & 0x10) != 0);
        if ((flags & 1) != 0) region.C1 = bbox.C1;
        if ((flags & 2) != 0) region.C2 = bbox.C2;
        if ((flags & 4) != 0) region.R1 = bbox.R1;
        if ((flags & 8) != 0) region.R2 = bbox.R2;
    }

    public static (int[] RowThreshold, int RhMeanPixels) bmpregion_fill_row_threshold_array(
        BitmapRegion region, K2PdfOptSettings settings, bool dynamicAperture = false)
    {
        if (region.RowCount is null) bmpregion_calc_bbox(region, settings, false);
        int apertureMax = Math.Max(2, (int)(region.Dpi / 72.0 + .5));
        int aperture = apertureMax, rhMeanPixels = 0, ntr = 0, dtrc = 0;
        var result = new int[region.R2 - region.R1 + 1];
        for (int y = region.R1; y <= region.R2; y++)
        {
            if (dynamicAperture) aperture = Math.Max(2, Math.Min(apertureMax, (int)(dtrc / 13.7 + .5)));
            int i1 = Math.Max(region.R1, y - aperture / 2);
            int i2 = Math.Min(region.R2, i1 + aperture - 1);
            int pt = Math.Max(1, (int)((i2 - i1 + 1) * settings.GtrIn * region.Dpi + .5));
            long total = 0;
            for (int yy = i1; yy <= i2; yy++) total += region.RowCount![yy];
            int value = (int)(10 * total / pt);
            result[y - region.R1] = value;
            if (value <= 40)
            {
                if (dtrc > 0) { rhMeanPixels += dtrc; ntr++; }
                dtrc = 0;
            }
            else dtrc++;
        }
        if (dtrc > 0) { rhMeanPixels += dtrc; ntr++; }
        if (ntr > 0) rhMeanPixels /= ntr;
        return (result, rhMeanPixels);
    }

    public static void textrows_compute_row_gaps(List<TextRow> rows, int regionBottom)
    {
        if (rows.Count == 0) return;
        rows[0].RowHeight = rows.Count > 1 ? rows[1].R1 - rows[0].R1 : rows[0].R2 - rows[0].R1;
        for (int i = 0; i < rows.Count - 1; i++)
        {
            var row = rows[i]; var next = rows[i + 1];
            int baseline = row.RowBase != 0 ? row.RowBase : row.R2;
            row.Gap = next.R1 - baseline - 1;
            row.GapBlank = next.R1 - row.R2 - 1;
        }
        for (int i = 1; i < rows.Count; i++)
        {
            int currentBase = rows[i].RowBase != 0 ? rows[i].RowBase : rows[i].R2;
            int previousBase = rows[i - 1].RowBase != 0 ? rows[i - 1].RowBase : rows[i - 1].R2;
            rows[i].RowHeight = currentBase - previousBase;
        }
        var last = rows[^1]; int lastBase = last.RowBase != 0 ? last.RowBase : last.R2;
        last.Gap = Math.Max(0, regionBottom - lastBase); last.GapBlank = 0;
    }

    public static List<TextRow> textrows_remove_defects(List<TextRow> rows, int defectSizeThreshold)
        => rows.Where(row => !(row.Height <= defectSizeThreshold && row.Width <= defectSizeThreshold)).ToList();

    public static string textrow_determine_type(BitmapRegion region, TextRow row, int minFigureArea = 0)
    {
        int width = row.Width, height = row.Height;
        if (height <= 3 && width >= Math.Max(20, region.Width / 4)) return "rule";
        if (minFigureArea > 0 && width * height >= minFigureArea) return "figure_candidate";
        return "textline";
    }

    public sealed class TextRowAnalysis
    {
        public int[] RowThreshold { get; init; } = [];
        public int RhMeanPixels { get; init; }
        public int RhMinPix { get; init; }
        public int BrcMin { get; init; }
        public List<TextRow> Rows { get; init; } = [];
    }

    public static TextRowAnalysis bmpregion_find_textrows(BitmapRegion region, K2PdfOptSettings settings,
        bool dynamicAperture = false, bool removeSmallRows = false, double minrowgap = -1.0,
        bool joinFigureCaptions = false)
    {
        bool anyInk = false;
        for (int y = region.R1; y <= region.R2 && !anyInk; y++) for (int x = region.C1; x <= region.C2; x++)
            if (region.Bmp8[y, x] < region.BgColor) { anyInk = true; break; }
        if (!anyInk) { region.TextRows.Clear(); return new TextRowAnalysis { RowThreshold = new int[region.R2 - region.R1 + 1], RhMinPix = 1, BrcMin = (int)(settings.MaxVerticalGapInches * region.Dpi) }; }

        if (settings.SrcTrim) bmpregion_trim_margins(region, settings, 0x0F);
        if (region.C2 <= region.C1 || region.R2 <= region.R1)
        { region.TextRows.Clear(); return new TextRowAnalysis { RhMinPix = 1, BrcMin = (int)(settings.MaxVerticalGapInches * region.Dpi) }; }

        var newregion = bmpregion_copy(region, false);
        int brcMin = (int)(settings.MaxVerticalGapInches * region.Dpi);
        var (rowthresh, rhmeanPixels) = bmpregion_fill_row_threshold_array(region, settings, dynamicAperture);
        int rhminPix = Math.Max(1, (int)Math.Max(.04 * region.Dpi, Math.Min(.13 * region.Dpi, rhmeanPixels / 3.0)));
        var rows = new List<TextRow>();
        int dtrc = 0, trc = 0, brc = 0, i = region.R1;
        newregion.R1 = region.R1;
        while (i <= region.R2 + 1)
        {
            int value = i <= region.R2 ? rowthresh[i - region.R1] : 0;
            if (i > region.R2 || value <= 10)
            {
                trc = 0; brc++;
                if (dtrc == 0 && i <= region.R2)
                {
                    if (brc > brcMin) newregion.R1++;
                    i++; continue;
                }
                if (dtrc + brc >= rhminPix || i > region.R2)
                {
                    if (dtrc < region.Dpi * .02) dtrc = (int)(region.Dpi * .02);
                    if (dtrc < 2) dtrc = 2;
                    if (i <= region.R2)
                    {
                        int i0 = i, iopt = i, scanI = i;
                        while (scanI <= region.R2 && scanI - i0 < dtrc)
                        {
                            int v = rowthresh[scanI - region.R1];
                            if (v < rowthresh[iopt - region.R1]) { iopt = scanI; if (v == 0) break; }
                            if (v > 100) break;
                            scanI++;
                        }
                        if (scanI > region.R2 && rowthresh[iopt - region.R1] > 0) i = region.R2;
                        else i = iopt;
                    }
                    newregion.R2 = i - 1;
                    if (newregion.R2 > newregion.R1)
                    {
                        var candidate = bmpregion_copy(region, false);
                        candidate.C1 = region.C1; candidate.C2 = region.C2;
                        candidate.R1 = newregion.R1; candidate.R2 = newregion.R2;
                        var b = bmpregion_calc_bbox(candidate, settings, true);
                        rows.Add(new TextRow(b.C1, b.R1, b.C2, b.R2) { RowBase = b.R2, Type = "textline" });
                    }
                    newregion.R1 = i; dtrc = trc = 0; brc = 1;
                }
            }
            else { dtrc++; trc++; brc = 0; }
            i++;
        }
        textrows_compute_row_gaps(rows, region.R2);
        int defectThreshold = (int)(settings.DefectSizePts / 72.0 * region.Dpi + .5);
        rows = textrows_remove_defects(rows, defectThreshold);
        textrows_compute_row_gaps(rows, region.R2);
        foreach (var row in rows) row.Type = textrow_determine_type(region, row);
        region.TextRows.Clear(); region.TextRows.TextRow.AddRange(rows);
        return new TextRowAnalysis { RowThreshold = rowthresh, RhMeanPixels = rhmeanPixels, RhMinPix = rhminPix, BrcMin = brcMin, Rows = rows };
    }
}
