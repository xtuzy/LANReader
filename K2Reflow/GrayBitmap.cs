using SkiaSharp;

namespace K2Reflow;

/// <summary>
/// 高性能 8-bit 灰度像素缓冲区，封装 SkiaSharp 位图读取与投影轮廓分析。
/// </summary>
internal sealed class GrayBitmap
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }

    public GrayBitmap(int width, int height, byte[] pixels)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>
    /// 从任意 SKBitmap 转换为 8-bit 灰度缓冲区（标准 BT.601 亮度权重）。
    /// </summary>
    public static GrayBitmap FromSKBitmap(SKBitmap source)
    {
        int w = source.Width;
        int h = source.Height;
        byte[] gray = new byte[w * h];

        if (source.ColorType == SKColorType.Gray8)
        {
            var span = source.GetPixelSpan();
            int rowBytes = source.RowBytes;
            for (int y = 0; y < h; y++)
            {
                span.Slice(y * rowBytes, w).CopyTo(gray.AsSpan(y * w, w));
            }
            return new GrayBitmap(w, h, gray);
        }

        // 统一转为 Bgra8888 / Rgba8888 以便快速 Span 访问
        SKBitmap rgba = source.ColorType == SKColorType.Bgra8888 || source.ColorType == SKColorType.Rgba8888
            ? source
            : source.Copy(SKColorType.Bgra8888);

        try
        {
            bool isBgra = rgba.ColorType == SKColorType.Bgra8888;
            var span = rgba.GetPixelSpan();
            int rowBytes = rgba.RowBytes;

            for (int y = 0; y < h; y++)
            {
                int srcRow = y * rowBytes;
                int dstRow = y * w;
                for (int x = 0; x < w; x++)
                {
                    int idx = srcRow + (x << 2);
                    byte b = isBgra ? span[idx] : span[idx + 2];
                    byte g = span[idx + 1];
                    byte r = isBgra ? span[idx + 2] : span[idx];
                    byte a = span[idx + 3];

                    // 透明像素按白底混合
                    if (a < 255)
                    {
                        int alpha = a;
                        int inv = 255 - alpha;
                        r = (byte)((r * alpha + 255 * inv) / 255);
                        g = (byte)((g * alpha + 255 * inv) / 255);
                        b = (byte)((b * alpha + 255 * inv) / 255);
                    }

                    gray[dstRow + x] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
                }
            }
        }
        finally
        {
            if (!ReferenceEquals(rgba, source))
            {
                rgba.Dispose();
            }
        }

        return new GrayBitmap(w, h, gray);
    }

    public byte GetPixel(int x, int y) => Pixels[y * Width + x];

    /// <summary>
    /// 计算矩形区域内每一行的墨迹像素数量（水平投影）。
    /// </summary>
    public int[] ComputeHorizontalProjection(RectI rect, byte whiteThreshold)
    {
        int[] proj = new int[rect.Height];
        for (int dy = 0; dy < rect.Height; dy++)
        {
            int rowStart = (rect.Y + dy) * Width + rect.X;
            int count = 0;
            for (int dx = 0; dx < rect.Width; dx++)
            {
                if (Pixels[rowStart + dx] < whiteThreshold)
                {
                    count++;
                }
            }
            proj[dy] = count;
        }
        return proj;
    }

    /// <summary>
    /// 计算矩形区域内每一列的墨迹像素数量（垂直投影）。
    /// </summary>
    public int[] ComputeVerticalProjection(RectI rect, byte whiteThreshold)
    {
        int[] proj = new int[rect.Width];
        for (int dy = 0; dy < rect.Height; dy++)
        {
            int rowStart = (rect.Y + dy) * Width + rect.X;
            for (int dx = 0; dx < rect.Width; dx++)
            {
                if (Pixels[rowStart + dx] < whiteThreshold)
                {
                    proj[dx]++;
                }
            }
        }
        return proj;
    }

    /// <summary>
    /// 擦除贯穿多行/高占比的垂直分割线（对应 k2pdfopt 的 -evl）。
    /// </summary>
    public void EraseVerticalLines(byte whiteThreshold, int minLineHeightRatioPercent = 35, int maxLineWidthPx = 6)
    {
        int minHeight = Math.Max(20, Height * minLineHeightRatioPercent / 100);
        var vertProj = ComputeVerticalProjection(new RectI(0, 0, Width, Height), whiteThreshold);

        int x = 0;
        while (x < Width)
        {
            if (vertProj[x] >= minHeight)
            {
                int startX = x;
                while (x < Width && vertProj[x] >= minHeight)
                {
                    x++;
                }
                int runWidth = x - startX;
                if (runWidth <= maxLineWidthPx)
                {
                    // 检查该列条带内是否确实存在连续垂直黑线
                    for (int lx = startX; lx < x; lx++)
                    {
                        int maxRun = 0;
                        int curRun = 0;
                        for (int y = 0; y < Height; y++)
                        {
                            if (Pixels[y * Width + lx] < whiteThreshold)
                            {
                                curRun++;
                                if (curRun > maxRun) maxRun = curRun;
                            }
                            else
                            {
                                curRun = 0;
                            }
                        }

                        if (maxRun >= minHeight)
                        {
                            for (int y = 0; y < Height; y++)
                            {
                                Pixels[y * Width + lx] = 255;
                            }
                        }
                    }
                }
            }
            else
            {
                x++;
            }
        }
    }

    /// <summary>
    /// 通过水平投影方差最大化估计扫描页面倾斜角度（对应 -as）。
    /// </summary>
    public double EstimateSkewAngle(byte whiteThreshold, double maxDegrees = 4.0)
    {
        if (Width < 32 || Height < 32 || maxDegrees <= 0)
        {
            return 0.0;
        }

        // 下采样以加速角度搜索
        int step = Math.Max(1, Math.Min(Width, Height) / 400);
        int sw = Width / step;
        int sh = Height / step;
        var darkPoints = new List<(int x, int y)>(sw * sh / 10);

        for (int y = 0; y < Height; y += step)
        {
            int row = y * Width;
            for (int x = 0; x < Width; x += step)
            {
                if (Pixels[row + x] < whiteThreshold)
                {
                    darkPoints.Add((x / step, y / step));
                }
            }
        }

        if (darkPoints.Count < 20)
        {
            return 0.0;
        }

        double bestAngle = 0.0;
        double bestScore = EvaluateHorizontalProjectionVariance(darkPoints, 0.0, sh);

        // 粗搜（0.25 度步长）
        for (double deg = -maxDegrees; deg <= maxDegrees; deg += 0.25)
        {
            if (Math.Abs(deg) < 1e-6) continue;
            double score = EvaluateHorizontalProjectionVariance(darkPoints, deg, sh);
            if (score > bestScore)
            {
                bestScore = score;
                bestAngle = deg;
            }
        }

        // 精搜（0.05 度步长）
        double center = bestAngle;
        for (double deg = center - 0.25; deg <= center + 0.25; deg += 0.05)
        {
            double score = EvaluateHorizontalProjectionVariance(darkPoints, deg, sh);
            if (score > bestScore)
            {
                bestScore = score;
                bestAngle = deg;
            }
        }

        return Math.Abs(bestAngle) < 0.08 ? 0.0 : bestAngle;
    }

    private static double EvaluateHorizontalProjectionVariance(List<(int x, int y)> points, double degrees, int height)
    {
        double rad = degrees * Math.PI / 180.0;
        double sin = Math.Sin(rad);
        double cos = Math.Cos(rad);

        int[] hist = new int[height + 40];
        int offset = 20;

        foreach (var (x, y) in points)
        {
            int ry = (int)Math.Round(x * sin + y * cos) + offset;
            if ((uint)ry < (uint)hist.Length)
            {
                hist[ry]++;
            }
        }

        double sumSq = 0;
        for (int i = 0; i < hist.Length; i++)
        {
            double v = hist[i];
            sumSq += v * v;
        }
        return sumSq;
    }

    /// <summary>
    /// 使用 SkiaSharp 对源图像按给定角度进行旋转纠偏（白底填充）。
    /// </summary>
    public static SKBitmap RotateBitmap(SKBitmap source, double degrees)
    {
        var rotated = new SKBitmap(source.Width, source.Height, source.ColorType, source.AlphaType);
        using var canvas = new SKCanvas(rotated);
        canvas.Clear(SKColors.White);
        canvas.Translate(source.Width / 2f, source.Height / 2f);
        canvas.RotateDegrees((float)degrees);
        canvas.Translate(-source.Width / 2f, -source.Height / 2f);
        using var paint = new SKPaint
        {
            IsAntialias = true,
            FilterQuality = SKFilterQuality.High
        };
        canvas.DrawBitmap(source, 0, 0, paint);
        return rotated;
    }
}
