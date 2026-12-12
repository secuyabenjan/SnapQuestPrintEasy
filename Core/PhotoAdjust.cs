namespace SnapQuestPhotoPrint.Core;

/// <summary>Light and colour changes for one photo. Zero everywhere leaves the photo as it is; the source file is never changed.</summary>
public sealed record PhotoAdjust
{
    /// <summary>Camera stops, −2 to 2.</summary>
    public double Exposure { get; init; }
    /// <summary>−100 to 100, as are contrast and saturation.</summary>
    public double Brightness { get; init; }
    public double Contrast { get; init; }
    public double Saturation { get; init; }
    /// <summary>Set by Auto levels: the source tones (0–255) that become pure black and pure white.</summary>
    public int BlackPoint { get; init; }
    public int WhitePoint { get; init; } = 255;

    [System.Text.Json.Serialization.JsonIgnore] public bool HasLevels => BlackPoint > 0 || WhitePoint < 255;
    [System.Text.Json.Serialization.JsonIgnore] public bool IsNone => this == new PhotoAdjust();

    /// <summary>The tone curve for each channel value, before saturation. Results are 0–255.</summary>
    public double[] Curve()
    {
        var curve = new double[256]; double gain = Math.Pow(2, Math.Clamp(Exposure, -2, 2)), contrast = Math.Clamp(Contrast, -100, 100);
        double slope = contrast >= 0 ? 1 + contrast / 50 : 1 + contrast / 100, range = Math.Max(1, WhitePoint - BlackPoint);
        for (int i = 0; i < 256; i++)
        {
            double v = Math.Clamp((i - BlackPoint) / range, 0, 1);
            if (gain != 1) v = ToScreen(Math.Min(1, ToLight(v) * gain));
            v = (v + Math.Clamp(Brightness, -100, 100) / 200 - .5) * slope + .5;
            curve[i] = Math.Clamp(v, 0, 1) * 255;
        }
        return curve;
    }
    // Exposure works on light, as a camera does, so shadows and highlights keep their natural look.
    private static double ToLight(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
    private static double ToScreen(double v) => v <= .0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - .055;

    /// <summary>Adjusts premultiplied BGRA pixels and places them on white, so transparent areas and fit borders stay white.</summary>
    public void Apply(byte[] px)
    {
        bool none = IsNone; var curve = Curve(); double saturation = 1 + Math.Clamp(Saturation, -100, 100) / 100;
        Parallel.For(0, (px.Length + 65535) / 65536, block =>
        {
            int end = Math.Min(px.Length, (block + 1) * 65536);
            for (int i = block * 65536; i < end; i += 4)
            {
                int a = px[i + 3];
                if (a == 255 && none) continue;
                if (a == 0) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 255; continue; }
                double b = curve[Math.Min(255, px[i] * 255 / a)], g = curve[Math.Min(255, px[i + 1] * 255 / a)], r = curve[Math.Min(255, px[i + 2] * 255 / a)];
                double grey = .2126 * r + .7152 * g + .0722 * b, alpha = a / 255d, white = 255 - a;
                px[i] = Mix(b); px[i + 1] = Mix(g); px[i + 2] = Mix(r); px[i + 3] = 255;
                byte Mix(double v) => (byte)Math.Round(Math.Clamp(grey + (v - grey) * saturation, 0, 255) * alpha + white);
            }
        });
    }

    /// <summary>Black and white points that stretch the visible photo, ignoring the most extreme 0.5% at each end.</summary>
    public static (int Black, int White) AutoLevels(byte[] px)
    {
        var count = new long[256]; long total = 0;
        for (int i = 0; i < px.Length; i += 4) if (px[i + 3] == 255) { count[(int)(.2126 * px[i + 2] + .7152 * px[i + 1] + .0722 * px[i])]++; total++; }
        if (total == 0) return (0, 255);
        long skip = total / 200, seen = 0; int black = 0, white = 255;
        while (black < 255 && (seen += count[black]) <= skip) black++;
        seen = 0; while (white > 0 && (seen += count[white]) <= skip) white--;
        // An almost flat picture has no tones to stretch; forcing it would only add noise.
        return white - black < 25 ? (0, 255) : (black, white);
    }
}
