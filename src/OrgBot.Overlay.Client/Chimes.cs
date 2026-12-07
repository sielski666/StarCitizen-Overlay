namespace OrgBot.Overlay.Client;

/// <summary>
/// The overlay's own notification sounds, made in code (no sound files to ship). They're soft, rounded "marimba" notes
/// in the style of a desktop notification rather than a beep: a pure tone with a faint woody overtone that fades fast,
/// an eased start, and a short echo for space. @mentions get two rising notes, 🔔 channels one lower note, so you can
/// tell them apart by ear.
/// </summary>
public static class Chimes
{
    public const int SampleRate = 44100;

    /// <summary>Two rising notes (E5 then A5): somebody wants you.</summary>
    public static byte[] Mention { get; } = Wav([(659.3, 0.00, 0.50, 0.30), (880.0, 0.12, 0.70, 0.30)], 1.0);

    /// <summary>One low, quieter note (C5): something new in a channel you're watching.</summary>
    public static byte[] Bell { get; } = Wav([(523.3, 0.00, 0.65, 0.26)], 0.9);

    /// <summary>
    /// A 16-bit mono WAV of soft notes: (frequency Hz, start s, ring time s, loudness 0-1).
    /// </summary>
    public static byte[] Wav(IReadOnlyList<(double Hz, double Start, double Ring, double Volume)> notes, double seconds)
    {
        var count = (int)(SampleRate * seconds);
        var dry = new double[count];
        foreach (var (hz, start, ring, volume) in notes)
        {
            var from = (int)(start * SampleRate);
            for (var i = from; i < count; i++)
            {
                var t = (double)(i - from) / SampleRate;
                var attack = t >= 0.010 ? 1 : Math.Pow(Math.Sin(Math.PI / 2 * t / 0.010), 2); // eased, never a click
                var body = Math.Sin(2 * Math.PI * hz * t) * Math.Exp(-t * 4.5 / ring);
                var wood = 0.10 * Math.Sin(2 * Math.PI * hz * 4 * t) * Math.Exp(-t * 30);      // the soft "tok" of a mallet
                dry[i] += volume * attack * (body + wood);
            }
        }

        // A short, quiet echo makes it sound like a room rather than a speaker.
        var mix = new double[count];
        var delay = (int)(0.055 * SampleRate);
        for (var i = 0; i < count; i++)
        {
            mix[i] = dry[i] + (i >= delay ? 0.18 * dry[i - delay] : 0) + (i >= 2 * delay ? 0.06 * dry[i - 2 * delay] : 0);
        }

        // Fade the very end so it never stops on a click.
        var tail = Math.Min(count, SampleRate / 20);
        for (var i = 0; i < tail; i++)
        {
            mix[count - 1 - i] *= (double)i / tail;
        }
        using var stream = new MemoryStream(44 + count * 2);
        using var w = new BinaryWriter(stream);
        w.Write("RIFF"u8);
        w.Write(36 + count * 2);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);              // format chunk size
        w.Write((short)1);        // PCM
        w.Write((short)1);        // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);  // bytes per second
        w.Write((short)2);        // bytes per sample
        w.Write((short)16);       // bits per sample
        w.Write("data"u8);
        w.Write(count * 2);
        foreach (var sample in mix)
        {
            w.Write((short)Math.Round(Math.Clamp(sample, -1, 1) * short.MaxValue));
        }

        w.Flush();
        return stream.ToArray();
    }
}
