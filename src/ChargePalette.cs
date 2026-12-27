using System;
using System.Linq;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

public sealed class ChargePalette
{
    public int[] stops = {16, 37, 58, 79, 100};
    public int mask = 31;
    // The original RGB spectrum remains readable in saved 5.3–5.5 files.
    public bool warm;
    static readonly int[,] WarmColors = {
        {63,0,0}, {63,24,0}, {63,54,0}, {32,63,0}, {0,63,0}
    };

    static readonly int[,] Colors = {
        {63, 0, 0}, {63, 0, 63}, {0, 0, 63}, {0, 63, 63}, {0, 63, 0}
    };

    // The R5 calibration uses packed 8-bit RGB, unlike the 6-bit custom stops.
    public static int BlueRed(int percent) {
        if(percent<0 || percent>100)throw new ArgumentOutOfRangeException(nameof(percent));
        if(percent>=95)return 0x0000ff;
        if(percent<=15)return 0xff0000;
        if(percent>=50)return ((128*(95-percent)+22)/45 << 16) | 255;
        int r=128+(127*(50-percent)+17)/35, b=(255*(percent-15)+17)/35;
        return (r<<16)|b;
    }

    // Keep the integer arithmetic identical to HS2 Fade. Critical flashes
    // bypass dimming, so the warning remains visible below the last steady step.
    public static int BlueRed(int percent, bool fadeHs) {
        if (!fadeHs || percent <= 5) return BlueRed(percent);
        if (percent > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        int total = 77 + (178 * (percent - 6) + 47) / 94;
        int red = Math.Min(total, (94 * (100 - percent) + 42) / 85);
        return (red << 16) | (total - red);
    }

    public bool Valid()
    {
        if (stops == null || stops.Length != 5 || mask < 0 || mask > 31) return false;
        int previous = 15;
        foreach (int p in stops)
        {
            if (p <= previous || p > 100) return false;
            previous = p;
        }
        return true;
    }

    static void Check(bool valid)
    {
        if (!valid) throw new InvalidOperationException(
            "Проверьте пять возрастающих порогов от 16 до 100 % и маску диапазонов от 0 до 31.");
    }

    // Validate the untyped WebView payload before any automatic type conversion.
    public static ChargePalette Parse(object data)
    {
        var m = data as Map;
        Check(m != null && m.Keys.Any(k=>k=="mask") && m.Keys.Any(k=>k=="stops") &&
            (m.Count == 2 || m.Count == 3 && m.Keys.Any(k=>k=="warm") && m["warm"] is bool));
        var array = m["stops"] as object[];
        Check(m["mask"] is int && array != null && array.Length == 5 && array.All(v => v is int));
        var result = new ChargePalette {stops = array.Cast<int>().ToArray(), mask = (int)m["mask"], warm = m.Count==3 && (bool)m["warm"]};
        Check(result.Valid());
        return result;
    }

    public int[] Rgb(int percent)
    {
        if (percent < 0 || percent > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (percent <= 15) return new[] {255, 0, 0}; // stock warning, outside the 6-bit palette
        Check(Valid());
        var map=warm ? WarmColors : Colors;
        int i = 0;
        while (i < 4 && percent >= stops[i + 1]) i++;
        if ((mask & (1 << i)) == 0) return new int[3];
        if (i == 4 || percent <= stops[i])
            return new[] {map[i, 0], map[i, 1], map[i, 2]};

        int span = stops[i + 1] - stops[i], offset = percent - stops[i];
        var channels = new int[3];
        for (int c = 0; c < 3; c++)
        {
            // Nonnegative weights keep descending half-steps rounded upward.
            int weighted = map[i, c] * (span - offset) + map[i + 1, c] * offset;
            channels[c] = (weighted + span / 2) / span;
        }
        return channels;
    }

    public string ToJson()
    {
        var value = new ChargePalette {stops = stops?.ToArray(), mask = mask, warm=warm};
        Check(value.Valid());
        var rgb = Enumerable.Range(0, 101).Select(value.Rgb).ToArray();
        return new JavaScriptSerializer().Serialize(new {
            format = "r5-ultra-rgb/1", value.stops, value.mask, rgb
        });
    }
}
