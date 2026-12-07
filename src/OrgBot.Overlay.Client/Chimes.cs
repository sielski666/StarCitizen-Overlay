namespace OrgBot.Overlay.Client;

/// <summary>
/// The overlay's own notification sounds, made in code (no sound files to ship): a bright two-note "ding-ding" when
/// someone @mentions you, and a single softer note for messages in 🔔 channels, so you can tell them apart by ear.
/// </summary>
public static class Chimes
{
    public const int SampleRate = 44100;

    /// <summary>Two rising notes (A5 then D6), soft-edged: somebody wants you.</summary>
    public static byte[] Mention { get; } = Wav([(880.0, 0.00, 0.40, 0.42), (1174.7, 0.13, 0.55, 0.42)], 0.75);

    /// <summary>One lower, quieter note (E5): something new in a channel you're watching.</summary>
    public static byte[] Bell { get; } = Wav([(659.3, 0.00, 0.45, 0.40)], 0.50);

    /// <summary>
    /// A 16-bit mono WAV of bell-like notes: (frequency Hz, start s, ring time s, loudness 0-1). Each note has a
    /// quick fade-in (no click), a touch of its octave for warmth, and dies away exponentially.
    /// </summary>
    public static byte[] Wav(IReadOnlyList<(double Hz, double Start, double Ring, double Volume)> notes, double seconds)
    {
        var count = (int)(SampleRate * seconds);
        var mix = new double[count];
        foreach (var (hz, start, ring, volume) in notes)
        {
            var from = (int)(start * SampleRate);
            for (var i = from; i < count; i++)
            {
                var t = (double)(i - from) / SampleRate;
                var attack = Math.Min(1, t / 0.012); // a gentle start: a hard one sounds like a click
                var decay = Math.Exp(-t * 5.0 / ring);
                mix[i] += volume * attack * decay * (Math.Sin(2 * Math.PI * hz * t) + 0.08 * Math.Sin(4 * Math.PI * hz * t)) / 1.08;
            }
        }

        // Fade the very end so it never stops on a click.
        var tail = Math.Min(count, SampleRate / 50);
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
