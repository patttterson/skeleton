using System;
using System.Buffers;

record Pose(byte[] Pixels, int X, int Y, int W, int H)
{
    public static Pose Crop(byte[] pixels, int width, int height)
    {
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels[(y * width + x) * 4 + 3] != 0)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = y;
                }
        if (right < 0) return new(new byte[4], 0, 0, 1, 1);
        int w = right - left + 1, h = bottom - top + 1;
        var crop = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            Buffer.BlockCopy(pixels, ((top + y) * width + left) * 4, crop, y * w * 4, w * 4);
        return new(crop, left, top, w, h);
    }
}

class Placed
{
    readonly Pose pose;
    readonly double scale, left, top;
    public readonly int X, Y, W, H;

    public Placed(Pose pose, double scale, double x, double y, int screenW, int screenH)
    {
        this.pose = pose;
        this.scale = scale;
        left = x + pose.X * scale;
        top = y + pose.Y * scale;
        X = Math.Clamp((int)Math.Floor(left), 0, screenW - 1);
        Y = Math.Clamp((int)Math.Floor(top), 0, screenH - 1);
        W = Math.Max(1, Math.Min(screenW, (int)Math.Ceiling(left + pose.W * scale)) - X);
        H = Math.Max(1, Math.Min(screenH, (int)Math.Ceiling(top + pose.H * scale)) - Y);
    }

    public byte[] Render()
    {
        var output = ArrayPool<byte>.Shared.Rent(W * H * 4);
        var src = pose.Pixels;
        var columns = new (int a, int b, int t)[W];
        for (int x = 0; x < W; x++)
        {
            var (a, b, t) = Sample((X + x + 0.5 - left) / scale - 0.5, pose.W);
            columns[x] = (a * 4, b * 4, t);
        }
        for (int y = 0; y < H; y++)
        {
            var (ya, yb, yt) = Sample((Y + y + 0.5 - top) / scale - 0.5, pose.H);
            var rowA = src.AsSpan(ya * pose.W * 4, pose.W * 4);
            var rowB = src.AsSpan(yb * pose.W * 4, pose.W * 4);
            var row = output.AsSpan(y * W * 4, W * 4);
            for (int x = 0; x < W; x++)
            {
                var (a, b, t) = columns[x];
                for (int c = 0; c < 4; c++)
                {
                    var up = rowA[a + c] * (256 - t) + rowA[b + c] * t;
                    var down = rowB[a + c] * (256 - t) + rowB[b + c] * t;
                    row[x * 4 + c] = (byte)((up * (256 - yt) + down * yt + 32768) >> 16);
                }
            }
        }
        return output;

        static (int, int, int) Sample(double p, int size)
        {
            p = Math.Clamp(p, 0, size - 1);
            var i = (int)p;
            return (i, Math.Min(i + 1, size - 1), (int)((p - i) * 256));
        }
    }
}
