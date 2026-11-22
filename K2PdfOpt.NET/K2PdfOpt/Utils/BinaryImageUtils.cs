namespace K2PdfOpt.Utils;

public sealed record Component(int Label, int X, int Y, int Width, int Height, int Area);
public sealed record ComponentsResult(int[,] Labels, IReadOnlyList<Component> Components);

/// <summary>Small dependency-free binary morphology and connected-components helpers.</summary>
public static class BinaryImageUtils
{
    public static byte[,] Threshold(byte[,] gray, int threshold)
    {
        int h = gray.GetLength(0), w = gray.GetLength(1);
        var result = new byte[h, w];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) result[y, x] = gray[y, x] < threshold ? (byte)1 : (byte)0;
        return result;
    }

    public static byte[,] Opening(byte[,] source, int kernelWidth, int kernelHeight)
        => Dilate(Erode(source, kernelWidth, kernelHeight), kernelWidth, kernelHeight);

    public static byte[,] Erode(byte[,] source, int kw, int kh)
    {
        int h = source.GetLength(0), w = source.GetLength(1);
        var result = new byte[h, w];
        int left = (kw - 1) / 2, right = kw - left - 1;
        int top = (kh - 1) / 2, bottom = kh - top - 1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool all = true;
            for (int ky = -top; ky <= bottom && all; ky++) for (int kx = -left; kx <= right; kx++)
            {
                int yy = y + ky, xx = x + kx;
                // OpenCV's morphology default border value behaves as foreground for erosion.
                if ((uint)yy >= (uint)h || (uint)xx >= (uint)w) continue;
                if (source[yy, xx] == 0) { all = false; break; }
            }
            result[y, x] = all ? (byte)1 : (byte)0;
        }
        return result;
    }

    public static byte[,] Dilate(byte[,] source, int kw, int kh)
    {
        int h = source.GetLength(0), w = source.GetLength(1);
        var result = new byte[h, w];
        int left = (kw - 1) / 2, right = kw - left - 1;
        int top = (kh - 1) / 2, bottom = kh - top - 1;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool any = false;
            for (int ky = -top; ky <= bottom && !any; ky++) for (int kx = -left; kx <= right; kx++)
            {
                int yy = y + ky, xx = x + kx;
                if ((uint)yy < (uint)h && (uint)xx < (uint)w && source[yy, xx] != 0) { any = true; break; }
            }
            result[y, x] = any ? (byte)1 : (byte)0;
        }
        return result;
    }

    public static ComponentsResult ConnectedComponents(byte[,] binary, bool eightConnected = true)
    {
        int h = binary.GetLength(0), w = binary.GetLength(1);
        var labels = new int[h, w];
        var components = new List<Component>();
        var queue = new Queue<int>();
        int label = 0;
        int[] dx = eightConnected ? [-1, 0, 1, -1, 1, -1, 0, 1] : [0, -1, 1, 0];
        int[] dy = eightConnected ? [-1, -1, -1, 0, 0, 1, 1, 1] : [-1, 0, 0, 1];
        for (int sy = 0; sy < h; sy++) for (int sx = 0; sx < w; sx++)
        {
            if (binary[sy, sx] == 0 || labels[sy, sx] != 0) continue;
            label++;
            labels[sy, sx] = label;
            queue.Enqueue(sy * w + sx);
            int minX = sx, maxX = sx, minY = sy, maxY = sy, area = 0;
            while (queue.Count > 0)
            {
                int p = queue.Dequeue(), y = p / w, x = p % w;
                area++; minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                for (int k = 0; k < dx.Length; k++)
                {
                    int xx = x + dx[k], yy = y + dy[k];
                    if ((uint)xx >= (uint)w || (uint)yy >= (uint)h || binary[yy, xx] == 0 || labels[yy, xx] != 0) continue;
                    labels[yy, xx] = label; queue.Enqueue(yy * w + xx);
                }
            }
            components.Add(new Component(label, minX, minY, maxX - minX + 1, maxY - minY + 1, area));
        }
        return new ComponentsResult(labels, components);
    }

    public static byte[,] RemoveComponents(byte[,] source, Func<Component, bool> keep)
    {
        var cc = ConnectedComponents(source);
        int h = source.GetLength(0), w = source.GetLength(1);
        var keepLabels = new bool[cc.Components.Count + 1];
        foreach (var c in cc.Components) keepLabels[c.Label] = keep(c);
        var result = new byte[h, w];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int l = cc.Labels[y, x];
            if (l > 0 && keepLabels[l]) result[y, x] = 1;
        }
        return result;
    }
}
