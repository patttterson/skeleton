using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

static class Sound
{
    const int Rate = 44100;
    static readonly int[] Landings = [6, 15, 24];
    static readonly List<float[]> clips = Load();
    static int last = -1;

    public static bool Any => clips.Count > 0;

    public static void Run(IReadOnlyList<int> frames, double fps, double volume)
    {
        if (Any && volume > 0) _ = Play(Mix(frames, fps, volume));
    }

    public static short[] Mix(IReadOnlyList<int> frames, double fps, double volume)
    {
        var offscreen = Math.Max(1, frames.Count - 6) / fps;
        var mix = new float[(int)(Rate * (frames.Count / fps + clips.Max(c => c.Length) / (double)Rate)) * 2];
        for (int i = 0; i < frames.Count; i++)
        {
            if (!Landings.Contains(frames[i])) continue;
            var clip = Next();
            var start = (int)(i / fps * Rate);
            for (int j = 0; j < clip.Length && (start + j) * 2 + 1 < mix.Length; j++)
            {
                var x = 1 - Math.Pow(Math.Min(1, (start + j) / (double)Rate / offscreen), 1.3);
                mix[(start + j) * 2] += (float)(clip[j] * Math.Cos(x * Math.PI / 2));
                mix[(start + j) * 2 + 1] += (float)(clip[j] * Math.Sin(x * Math.PI / 2));
            }
        }
        return mix.Select(v => (short)(Math.Clamp(v * volume, -1, 1) * short.MaxValue)).ToArray();
    }

    static float[] Next()
    {
        var i = clips.Count == 1 || last < 0 ? Random.Shared.Next(clips.Count) : (last + Random.Shared.Next(1, clips.Count)) % clips.Count;
        return clips[last = i];
    }

    static List<float[]> Load()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "sounds");
        var own = Directory.Exists(dir) ? Read(Directory.GetFiles(dir, "*.wav"), File.OpenRead) : [];
        if (own.Count > 0) return own;
        var exe = typeof(Sound).Assembly;
        return Read(exe.GetManifestResourceNames().Where(n => n.EndsWith(".wav")), n => exe.GetManifestResourceStream(n)!);
    }

    static List<float[]> Read(IEnumerable<string> names, Func<string, Stream> open)
    {
        var list = new List<float[]>();
        foreach (var name in names)
        {
            try { list.Add(ReadWav(open(name))); }
            catch (Exception e) { Console.WriteLine($"skeleton: skipped {Path.GetFileName(name)}: {e.Message}"); }
        }
        return list;
    }

    static float[] ReadWav(Stream file)
    {
        using var r = new BinaryReader(file);
        if (new string(r.ReadChars(4)) != "RIFF") throw new Exception("not a wav file");
        r.BaseStream.Position = 12;
        int channels = 0, rate = 0, bits = 0;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            var id = new string(r.ReadChars(4));
            var size = r.ReadUInt32();
            var next = r.BaseStream.Position + size + size % 2;
            if (id == "fmt ")
            {
                r.ReadUInt16();
                channels = r.ReadUInt16();
                rate = r.ReadInt32();
                r.ReadBytes(6);
                bits = r.ReadUInt16();
            }
            else if (id == "data")
            {
                if (bits != 16 || channels == 0) throw new Exception("needs to be a 16-bit wav");
                var data = r.ReadBytes((int)size);
                var mono = new float[data.Length / 2 / channels];
                for (int i = 0; i < mono.Length; i++)
                    for (int c = 0; c < channels; c++)
                        mono[i] += BitConverter.ToInt16(data, (i * channels + c) * 2) / 32768f / channels;
                if (mono.Length == 0) throw new Exception("empty");
                return Resample(mono, rate);
            }
            r.BaseStream.Position = next;
        }
        throw new Exception("no audio in it");
    }

    static float[] Resample(float[] a, int rate)
    {
        if (rate == Rate) return a;
        var b = new float[(int)((long)a.Length * Rate / rate)];
        for (int i = 0; i < b.Length; i++)
        {
            var p = (double)i * rate / Rate;
            var k = Math.Min((int)p, a.Length - 1);
            b[i] = (float)(a[k] + (a[Math.Min(k + 1, a.Length - 1)] - a[k]) * (p - k));
        }
        return b;
    }

    static async Task Play(short[] pcm)
    {
        await Task.Yield();
        var format = new WAVEFORMATEX { tag = 1, channels = 2, rate = Rate, bytesPerSec = Rate * 4, align = 4, bits = 16 };
        var error = waveOutOpen(out var device, -1, ref format, IntPtr.Zero, IntPtr.Zero, 0);
        if (error != 0) { Console.WriteLine($"skeleton: can't play sound (error {error})"); return; }
        var data = Marshal.AllocHGlobal(pcm.Length * 2);
        var header = Marshal.AllocHGlobal(Marshal.SizeOf<WAVEHDR>());
        Marshal.Copy(pcm, 0, data, pcm.Length);
        Marshal.StructureToPtr(new WAVEHDR { data = data, length = (uint)pcm.Length * 2 }, header, false);
        waveOutPrepareHeader(device, header, Marshal.SizeOf<WAVEHDR>());
        waveOutWrite(device, header, Marshal.SizeOf<WAVEHDR>());
        await Task.Delay(pcm.Length * 500 / Rate + 1000);
        waveOutReset(device);
        waveOutUnprepareHeader(device, header, Marshal.SizeOf<WAVEHDR>());
        waveOutClose(device);
        Marshal.FreeHGlobal(header);
        Marshal.FreeHGlobal(data);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct WAVEFORMATEX { public ushort tag, channels; public int rate, bytesPerSec; public ushort align, bits, extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct WAVEHDR { public IntPtr data; public uint length, recorded; public IntPtr user; public uint flags, loops; public IntPtr next, reserved; }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr device, int id, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr device);
}
