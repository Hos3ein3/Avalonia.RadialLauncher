using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>Draws the navigation sounds in code (no audio files to ship): a few short tones per sound, mixed into a 16-bit mono WAV.</summary>
public static class NavigationSoundSynth
{
    /// <param name="F0">Start frequency (Hz).</param>
    /// <param name="F1">End frequency; different from F0 = a glide.</param>
    /// <param name="Ms">Length in milliseconds.</param>
    /// <param name="Amp">Loudness 0..1 (kept low: these play very often).</param>
    /// <param name="StartMs">Delay before this tone starts.</param>
    public readonly record struct Tone(double F0, double F1, int Ms, double Amp, bool Square = false, int AttackMs = 0, int StartMs = 0);

    public static (Tone[] Hover, Tone[] Click)? Recipe(string id) => id switch
    {
        "soft" => (new[] { new Tone(780, 780, 16, 0.14) }, new[] { new Tone(560, 560, 28, 0.22) }),
        "tick" => (new[] { new Tone(2200, 2200, 7, 0.16) }, new[] { new Tone(1500, 1500, 14, 0.24), new Tone(3000, 3000, 6, 0.08) }),
        "pop" => (new[] { new Tone(500, 900, 28, 0.18) }, new[] { new Tone(350, 800, 45, 0.26) }),
        "bell" => (new[] { new Tone(1320, 1320, 70, 0.12), new Tone(1980, 1980, 70, 0.06) },
                   new[] { new Tone(880, 880, 160, 0.2), new Tone(1320, 1320, 160, 0.1), new Tone(1760, 1760, 160, 0.06) }),
        "blip" => (new[] { new Tone(880, 880, 18, 0.08, Square: true) },
                   new[] { new Tone(660, 660, 30, 0.1, Square: true), new Tone(990, 990, 36, 0.1, Square: true, StartMs: 30) }),
        "wood" => (new[] { new Tone(520, 430, 20, 0.2) }, new[] { new Tone(300, 240, 45, 0.3), new Tone(600, 480, 25, 0.1) }),
        "ps" => (new[] { new Tone(1046.5, 1046.5, 45, 0.09, AttackMs: 10), new Tone(1568, 1568, 45, 0.05, AttackMs: 10) },
                 new[] { new Tone(784, 784, 110, 0.14, AttackMs: 8), new Tone(1174.7, 1174.7, 110, 0.09, AttackMs: 8) }),
        "xbox" => (new[] { new Tone(260, 180, 28, 0.24) }, new[] { new Tone(330, 330, 70, 0.22), new Tone(495, 495, 70, 0.1, StartMs: 25) }),
        _ => null
    };

    /// <summary>The WAV of a profile's hover or click sound; null for the silent profile.</summary>
    public static byte[]? Wav(string id, bool click)
    {
        if (id == NavigationSounds.Off || Recipe(id) is not { } r)
            return null;
        return Mix(click ? r.Click : r.Hover);
    }

    public static byte[] Mix(IReadOnlyList<Tone> tones)
    {
        const int rate = 22050;
        var total = tones.Max(t => t.StartMs + t.Ms) * rate / 1000;
        var samples = new double[total];
        foreach (var t in tones)
        {
            var start = t.StartMs * rate / 1000;
            var n = t.Ms * rate / 1000;
            var attack = Math.Max(1, t.AttackMs * rate / 1000);
            double phase = 0;
            for (var i = 0; i < n && start + i < total; i++)
            {
                var f = t.F0 + ((t.F1 - t.F0) * i / n);
                phase += 2 * Math.PI * f / rate;
                var wave = t.Square ? (Math.Sin(phase) >= 0 ? 1.0 : -1.0) : Math.Sin(phase);
                var env = (1.0 - (i / (double)n)) * Math.Min(1.0, i / (double)attack);
                samples[start + i] += wave * t.Amp * env;
            }
        }

        var dataSize = total * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8); bw.Write(36 + dataSize); bw.Write("WAVE"u8);
        bw.Write("fmt "u8); bw.Write(16); bw.Write((short)1); bw.Write((short)1); bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write("data"u8); bw.Write(dataSize);
        foreach (var s in samples)
            bw.Write((short)(Math.Clamp(s, -1, 1) * short.MaxValue));
        return ms.ToArray();
    }
}
