# k2pdfopt v2.55 source mapping and fidelity status

Reference: Debian Sources `k2pdfopt 2.55+ds-3.1`, especially `k2proc.c`, `bmpregion.c`, `textrows.c`, `wrapbmp.c`, and `k2pdfopt.h`.

## Image-analysis functions

| Upstream function / structure | Python implementation | Status |
|---|---|---|
| `bmpregion_init` | `k2pdfopt.bmpregion.bmpregion_init` | Image/region initialization; Python data model differs |
| `bmpregion_copy` | `bmpregion_copy` | Geometry and image reference copied; native cache/lifetime semantics differ |
| `bmpregion_calc_bbox` | `bmpregion_calc_bbox` | Pixel projection and margin trim subset; not every upstream bbox metric |
| `bmpregion_trim_margins` | `bmpregion_trim_margins` | Flags and trim direction implemented; upstream internals not all represented |
| `bmpregion_fill_row_threshold_array` | `bmpregion_fill_row_threshold_array` | Main aperture/count/threshold loop ported closely |
| `bmpregion_find_textrows` | `bmpregion_find_textrows` | Main row scan structure ported; figure-caption state and some edge branches differ |
| `textrows_compute_row_gaps` | `textrows_compute_row_gaps` | Baseline-based gap bookkeeping implemented; relies on estimated rowbase |
| `textrows_remove_defects` | `textrows_remove_defects` | Direct condition port: remove only if both width and height are within threshold |
| `textrow_determine_type` | `textrow_determine_type` | Conservative heuristic only; not equivalent to `region_is_figure` and full settings |
| `textrows_find_doubles` | — | Not implemented |
| `textrows_remove_small_rows` | — | Not implemented; requires full TEXTROW font metrics and settings |
| `bmpregion_one_row_find_textwords` | `segment_line_units` + gap retention | Not faithful; no exact `count_text_row_pixels` / `get_word_gap_threshold` / gap histogram logic |
| `multiline_params_calculate` | `k2pdfopt.multiline.multiline_params_calculate` | Geometry-based estimates, not line-for-line port |
| `bmpregion_analyze_justification_and_line_spacing` | Partial in `reflow_page` | Not equivalent; no full `MULTILINE_PARAMS` decisions |
| `bmpregion_one_row_wrap_and_add` | Unit generation/composition in `reflow_page` | Simplified image-unit flow, not exact row/word/marking flow |
| `wrapbmp_add` | `_paginate_units` | Width-aware image placement only; upstream spacing, justification, hyphenation, maps differ |
| `wrapbmp_flush` | `_paginate_units` line/page flush | Simplified line/page flush; upstream baseline/rowheight/gap/region state differs |
| `bmpregion_find_multicolumn_divider` and recursive region handling | — | Not implemented |
| Figure/image region preservation and source mapping | — | Not implemented |

## Upstream high-level call order (image processing only)

The order is conditional/recursive, not one fixed straight-line chain:

1. Initialize/copy a `BMPREGION` for a source page or subregion.
2. `bmpregion_add()` trims the region and may split columns / vertical regions.
3. `bmpregion_find_textrows()` identifies candidate text rows.
4. `textrows_remove_defects()` runs; optional `textrows_find_doubles()` may split merged rows; gaps are recomputed.
5. Optional small-row removal first calls `textrow_determine_type()`.
6. Rows are classified with `textrow_determine_type()`.
7. `bmpregion_analyze_justification_and_line_spacing()` calls `multiline_params_calculate()`.
8. For each text row, `bmpregion_one_row_wrap_and_add()` calls `bmpregion_one_row_find_textwords()`.
9. Each detected word region is passed to `wrapbmp_add()`; line overflow and explicit boundaries call `wrapbmp_flush()`.
10. Region/page boundaries, figures, and recursive column breaks can flush or divert to atomic-region handling.

## Fixed regression sample

`testdata/chinese_scan_page.png` is the uploaded scan page supplied during this conversation. The final run detects 18 candidate lines and produces a 1200x1600 output page. This is a regression sample, not proof of equivalence across arbitrary scans.

## Test status

`pytest -q`: 9 tests pass in the authoring environment. This verifies Python behavior only; it does not compare outputs against a compiled upstream k2pdfopt executable.

## C# improvements added after the initial conversion

| Area | C# implementation | Behavior |
|---|---|---|
| Glyph segmentation | `Layout/reflow.cs:segment_line_units` | Horizontal strokes are retained; projection gaps are merged conservatively |
| Baseline analysis | `Analysis/multiline.cs` | Estimates row baseline from substantial ink rows and populates `TextRow` metrics |
| Baseline placement | `Layout/reflow.cs:paginate_units` | Aligns source glyphs to a common output baseline while retaining signed vertical offsets |
| Paragraph starts | `Analysis/multiline.cs` + `Layout/reflow.cs:RunCore` | Detects indentation, centered lines and large vertical gaps |
| Paragraph flush | `Layout/reflow.cs:ParagraphBreak` | Flushes before new paragraphs and after short final lines / centered headings |
| Segmentation diagnostics | `Utils/ImageUtils.cs:SaveSegmentOverlay` | Writes `04_segmented_units.png` with green unit boxes |


## Latest C# reflow corrections

- `LayoutUnit.BaselineOffset` was replaced by signed `BottomOffset` and `SourceRowHeight`.
- `ReflowPage.paginate_units` anchors each glyph crop to the fixed output row bottom.
- `RunCore` expands each threshold-derived ink rectangle by 2 pixels before cropping grayscale and calculates the gap between padded rectangles.
- `ImageUtils.Resize` now honors `cubic=true` using Catmull-Rom cubic interpolation.
- `ImageUtils.ExpandBox` was added for bounded grayscale crop padding.
