// Zapret (C#) — 8-битные звуки сапёра: синтезируются в памяти, без файлов · by COFFIOK
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZapretCS
{
    static class MinesSound
    {
        const int Rate = 22050;
        static byte[] click, open, flag, unflag, boom, win, badge;
        static readonly System.Collections.Generic.Dictionary<byte[], IntPtr> pinned = new System.Collections.Generic.Dictionary<byte[], IntPtr>();

        // звук прямо из памяти через winmm: без файлов и без задержки на загрузку
        [DllImport("winmm.dll", SetLastError = true)] static extern bool PlaySound(IntPtr sound, IntPtr mod, uint flags);
        const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;

        // ноты: частота (0 — пауза) и длительность в мс; square — «квадратная» волна как в старых приставках
        static byte[] Notes(double vol, bool square, params double[] fd)
        {
            var pcm = new MemoryStream();
            for (int n = 0; n + 1 < fd.Length; n += 2)
            {
                double f = fd[n]; int len = (int)(Rate * fd[n + 1] / 1000);
                for (int i = 0; i < len; i++)
                {
                    double env = Math.Min(1, i / (Rate * 0.004)) * (1 - (double)i / len * 0.6);   // мягкая атака, лёгкое затухание
                    double v = 0;
                    if (f > 0) { double ph = (i * f / Rate) % 1; v = square ? (ph < 0.5 ? 1 : -1) : Math.Sin(ph * 2 * Math.PI); }
                    pcm.WriteByte((byte)(128 + v * env * vol * 127));
                }
            }
            return Wav(pcm.ToArray());
        }

        // взрыв: шум с затуханием и низкий гул
        static byte[] MakeBoom()
        {
            int len = Rate * 7 / 10; var rnd = new Random(7); var data = new byte[len]; double last = 0;
            for (int i = 0; i < len; i++)
            {
                double t = (double)i / len, env = Math.Pow(1 - t, 2.2);
                if (i % 3 == 0) last = rnd.NextDouble() * 2 - 1;                 // шум с «зерном», как у 8-бит
                double rumble = ((i * (70 - 40 * t) / Rate) % 1) < 0.5 ? 1 : -1;
                data[i] = (byte)(128 + (last * 0.7 + rumble * 0.3) * env * 0.55 * 127);
            }
            return Wav(data);
        }

        static byte[] Wav(byte[] pcm)
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms, Encoding.ASCII);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + pcm.Length); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate); w.Write((short)1); w.Write((short)8);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(pcm.Length); w.Write(pcm); w.Flush();
            return ms.ToArray();
        }

        static void Init()
        {
            if (click != null) return;
            click = Notes(0.25, true, 880, 22);
            open = Notes(0.22, true, 660, 28, 990, 34);
            flag = Notes(0.25, true, 523, 40, 784, 55);
            unflag = Notes(0.22, true, 784, 35, 523, 45);
            boom = MakeBoom();
            win = Notes(0.25, true, 523, 90, 659, 90, 784, 90, 1047, 220);
            badge = Notes(0.22, false, 784, 70, 1047, 70, 1319, 70, 1568, 70, 0, 40, 1568, 200);
        }

        public static bool On;
        public static void Click() { Play(c => click); }
        public static void Open() { Play(c => open); }
        public static void Flag(bool set) { Play(c => set ? flag : unflag); }
        public static void Boom() { Play(c => boom); }
        public static void Win() { Play(c => win); }
        public static void Badge() { Play(c => badge); }

        static void Play(Func<int, byte[]> pick)
        {
            if (!On) return;
            try
            {
                Init();
                var data = pick(0);
                IntPtr ptr;
                // массив закрепляем в памяти навсегда: звук играет асинхронно, сборщик мусора не должен его сдвинуть
                if (!pinned.TryGetValue(data, out ptr)) { ptr = GCHandle.Alloc(data, GCHandleType.Pinned).AddrOfPinnedObject(); pinned[data] = ptr; }
                PlaySound(ptr, IntPtr.Zero, SND_ASYNC | SND_MEMORY | SND_NODEFAULT);
            }
            catch (Exception ex) { Log.Write("mines sound: " + ex.Message); }
        }
    }
}
