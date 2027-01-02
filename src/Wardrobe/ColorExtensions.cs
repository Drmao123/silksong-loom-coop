using UnityEngine;

namespace SilksongWardrobe.Extensions;

public static class ColorExtensions {
    public static void HueSaturationStepsToColor(this Color from, Color to, out float h, out float s) {
        from.RGBToHSL(out float fromH, out float fromS, out _);
        to.RGBToHSL(out float toH, out float toS, out _);
        h = (toH - fromH) % 1.0f;
        s = toS / fromS;
    }
    
    private static void RGBToHSL(this Color color, out float h, out float s, out float l) {
        float max = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
        float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
        l = (max + min) / 2f;

        if (Mathf.Approximately(max, min)) {
            h = 0f;
            s = 0f;
        }
        else {
            float d = max - min;
            s = l > 0.5f ? d / (2f - max - min) : d / (max + min);

            if (Mathf.Approximately(max, color.r))
                h = (color.g - color.b) / d + (color.g < color.b ? 6f : 0f);
            else if (Mathf.Approximately(max, color.g))
                h = (color.b - color.r) / d + 2f;
            else
                h = (color.r - color.g) / d + 4f;

            h /= 6f;
        }
    }
}