// Clawd's own 8-bit sound effects, synthesised in memory (square / triangle / sine / noise).
using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;

static class Sfx
{
    public static readonly string[] Names = { "done", "ask", "levelup", "bell", "nudge", "chirp", "kick", "eat", "jump", "pop" };
    public static readonly string[] Labels = { "خلص", "سؤال / موافقة", "ليفل جديد", "مؤقت التركيز", "تنبيه", "كبسة", "ضربة طابة", "أكل", "نطّة", "طلّة" };

    const int Rate = 22050;
    const int Square = 0, Tri = 1, Sine = 2, Noise = 3;
    static readonly Dictionary<string, SoundPlayer> cache = new Dictionary<string, SoundPlayer>();
    static int cachedVolume = -1;
    static readonly Random rnd = new Random(7);

    /// Plays a sound by name, honouring the user's pack and volume.
    public static void Play(Config c, string name)
    {
        try
        {
            if (c.Muted) return;
            if (c.SoundPack == 1)
            {
                switch (name)
                {
                    case "ask": SystemSounds.Exclamation.Play(); break;
                    case "done": case "levelup": case "bell": case "nudge": SystemSounds.Asterisk.Play(); break;
                }
                return;
            }
            if (c.SoundPack == 2) return;
            if (cachedVolume != c.Volume) { cache.Clear(); cachedVolume = c.Volume; }
            SoundPlayer sp;
            if (!cache.TryGetValue(name, out sp))
            {
                byte[] wav = Build(name, new[] { 0.10, 0.20, 0.34 }[Math.Max(0, Math.Min(2, c.Volume))]);
                if (wav == null) return;
                sp = new SoundPlayer(new MemoryStream(wav));
                sp.Load();
                cache[name] = sp;
            }
            sp.Play();
        }
        catch { }
    }

    static byte[] Build(string name, double vol)
    {
        List<short> b = new List<short>();
        switch (name)
        {
            case "done":    // bright rising arpeggio
                Tone(b, 523, 523, 70, Square, vol); Tone(b, 659, 659, 70, Square, vol);
                Tone(b, 784, 784, 70, Square, vol); Tone(b, 1047, 1047, 190, Square, vol);
                break;
            case "ask":     // ding-ding-dong
                Tone(b, 880, 880, 95, Tri, vol * 1.4); Rest(b, 45);
                Tone(b, 880, 880, 95, Tri, vol * 1.4); Tone(b, 1319, 1319, 150, Tri, vol * 1.4);
                break;
            case "levelup": // little fanfare
                foreach (int f in new[] { 392, 523, 659, 784, 1047 }) Tone(b, f, f, 60, Square, vol);
                Tone(b, 1319, 1319, 260, Square, vol);
                break;
            case "bell":    // soft bell
                Tone(b, 1568, 1568, 420, Sine, vol * 1.6); Tone(b, 2093, 2093, 320, Sine, vol * 1.2);
                break;
            case "nudge":
                Tone(b, 988, 988, 70, Tri, vol * 1.3); Tone(b, 1319, 1319, 100, Tri, vol * 1.3);
                break;
            case "chirp":
                Tone(b, 700, 1400, 70, Square, vol * 0.7);
                break;
            case "kick":
                Tone(b, 0, 0, 25, Noise, vol * 0.8); Tone(b, 240, 110, 70, Square, vol * 0.8);
                break;
            case "eat":
                for (int i = 0; i < 3; i++) { Tone(b, 0, 0, 35, Noise, vol * 0.6); Rest(b, 45); }
                break;
            case "jump":
                Tone(b, 300, 820, 95, Square, vol * 0.6);
                break;
            case "pop":
                Tone(b, 600, 1250, 55, Sine, vol * 1.4);
                break;
            default: return null;
        }
        Rest(b, 20);
        return Wav(b);
    }

    static void Rest(List<short> b, int ms) { int n = Rate * ms / 1000; for (int i = 0; i < n; i++) b.Add(0); }

    static void Tone(List<short> b, double f0, double f1, int ms, int wave, double vol)
    {
        int n = Rate * ms / 1000;
        int att = Rate * 4 / 1000;
        double phase = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)n;
            double f = f0 + (f1 - f0) * t;
            phase += f / Rate;
            phase -= Math.Floor(phase);
            double v;
            switch (wave)
            {
                case Square: v = phase < 0.5 ? 1 : -1; break;
                case Tri: v = 4 * Math.Abs(phase - 0.5) - 1; break;
                case Sine: v = Math.Sin(phase * 2 * Math.PI); break;
                default: v = rnd.NextDouble() * 2 - 1; break;
            }
            double env = Math.Min(1.0, i / (double)Math.Max(1, att)) * Math.Pow(1 - t, wave == Sine ? 1.6 : 0.5);
            b.Add((short)Math.Max(-32767, Math.Min(32767, v * env * vol * 32767)));
        }
    }

    static byte[] Wav(List<short> s)
    {
        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(ms))
        {
            int data = s.Count * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
            foreach (short v in s) w.Write(v);
            w.Flush();
            return ms.ToArray();
        }
    }
}
