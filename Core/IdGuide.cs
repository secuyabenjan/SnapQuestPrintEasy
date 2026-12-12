namespace SnapQuestPhotoPrint.Core;

/// <summary>Allowed head size and eye position for one photo size, as percentages of photo height. Shown on screen only, never printed.</summary>
public sealed record IdGuide(double HeadMin, double HeadMax, double EyeMin, double EyeMax, bool Show)
{
    /// <summary>Where the three lines sit, in millimetres up from the bottom edge.</summary>
    public sealed record Lines(double Top, double Eyes, double Chin);

    private static bool Is(double w, double h, double wantW, double wantH) => Math.Abs(w - wantW) < .1 && Math.Abs(h - wantH) < .1;
    public static bool IsIdSize(double w, double h) => Is(w, h, 25.4, 25.4) || Is(w, h, 50.8, 50.8) || Is(w, h, 35, 45);
    public static string Key(double w, double h) => FormattableString.Invariant($"{w:0.#}x{h:0.#}");

    /// <summary>Common passport starting values. 35 × 45 mm: head 32–36 mm, eyes 50–70% up. Others follow 2 × 2 in: head 25–35 mm, eyes 28–35 mm up.</summary>
    public static IdGuide Standard(double w, double h) => Is(w, h, 35, 45)
        ? new(32 / .45, 36 / .45, 50, 70, true)
        : new(25 / .508, 35 / .508, 28 / .508, 35 / .508, IsIdSize(w, h));

    public bool IsValid => new[] { HeadMin, HeadMax, EyeMin, EyeMax }.All(v => v is > 0 and < 100) && HeadMin < HeadMax && EyeMin < EyeMax;

    public Lines Start(double h)
    {
        double top = .92 * h, chin = Math.Max(0, top - (HeadMin + HeadMax) / 200 * h);
        return new(top, Math.Clamp((top + chin) / 2, EyeMin / 100 * h, EyeMax / 100 * h), chin);
    }

    /// <summary>Compares lines the operator placed on the face with the allowed ranges. There is no face detection.</summary>
    public (bool Ok, string Text) Check(Lines at, double h)
    {
        double head = at.Top - at.Chin, min = HeadMin / 100 * h, max = HeadMax / 100 * h, low = EyeMin / 100 * h, high = EyeMax / 100 * h; const double near = .05;
        string size = $"Head {head:0.0} mm (allowed {min:0.#}–{max:0.#})", eyes = $"Eyes {at.Eyes:0.0} mm from bottom (allowed {low:0.#}–{high:0.#})";
        bool headOk = head >= min - near && head <= max + near, eyesOk = at.Eyes >= low - near && at.Eyes <= high + near;
        return (headOk && eyesOk, $"{(headOk ? "✓" : "!")} {size}{(headOk ? "" : head < min ? ". Zoom in." : ". Zoom out.")}\n{(eyesOk ? "✓" : "!")} {eyes}{(eyesOk ? "" : at.Eyes < low ? ". Move the photo up." : ". Move the photo down.")}");
    }
}
