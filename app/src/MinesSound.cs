// Zapret (C#) — звуки сапёра: синтезируются в памяти (16 бит, 44 кГц), без файлов · by COFFIOK
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ZapretCS
{
    static class MinesSound
    {
        const int Rate = 44100;
        static byte[] click, open, flag, unflag, bomb, win, badge;
        static readonly Dictionary<byte[], IntPtr> pinned = new Dictionary<byte[], IntPtr>();

        // звук прямо из памяти через winmm: без файлов и без задержки на загрузку
        [DllImport("winmm.dll", SetLastError = true)] static extern bool PlaySound(IntPtr sound, IntPtr mod, uint flags);
        const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4;

        static double[] Buf(double ms) { return new double[(int)(Rate * ms / 1000)]; }
        static double Tri(double ph) { ph %= 1; return ph < 0.5 ? 4 * ph - 1 : 3 - 4 * ph; }

        // мягкий тон: треугольная волна, плавная атака и затухание (не «пищит», как квадратная)
        static void Tone(double[] b, double atMs, double f, double ms, double vol, double slideTo = 0)
        {
            int s = (int)(Rate * atMs / 1000), n = (int)(Rate * ms / 1000); double ph = 0;
            for (int i = 0; i < n && s + i < b.Length; i++)
            {
                double t = (double)i / n, ff = slideTo > 0 ? f + (slideTo - f) * t : f;
                ph += ff / Rate;
                double env = Math.Min(1, i / (Rate * 0.003)) * Math.Pow(1 - t, 1.5);
                b[s + i] += Tri(ph) * env * vol;
            }
        }

        // щелчок клетки: короткий «тик» — щелчок шума и низкий стук, как у мышки
        public static double[] MakeClick()
        {
            var b = Buf(45); var r = new Random(3); double lp = 0;
            for (int i = 0; i < b.Length; i++)
            {
                double t = i / (double)Rate;
                lp += (r.NextDouble() * 2 - 1 - lp) * 0.35;
                b[i] = lp * Math.Exp(-t * 260) * 0.55 + Math.Sin(2 * Math.PI * 170 * t) * Math.Exp(-t * 90) * 0.35;
            }
            return b;
        }

        // открылась целая область: щелчок и мягкое «вжух» вверх
        public static double[] MakeOpen()
        {
            var b = MakeClick(); Array.Resize(ref b, (int)(Rate * 0.16));
            Tone(b, 10, 420, 140, 0.22, 980);
            return b;
        }

        // бомба: писк всё чаще (пока мина мигает), и через 0,72 с — взрыв (когда окно разлетается)
        public static double[] MakeBomb()
        {
            var b = Buf(720 + 1500);
            foreach (var at in new[] { 0, 240, 420, 560, 660 }) Tone(b, at, 1480, 55, 0.28);
            var r = new Random(11); double lp = 0, lp2 = 0, ph = 0;
            int s = (int)(Rate * 0.72);
            for (int i = 0; s + i < b.Length; i++)
            {
                double t = i / (double)Rate;
                // гул: низкий тон, который проседает 110 → 30 Гц
                ph += (30 + 80 * Math.Exp(-t * 6)) / Rate;
                double thump = Math.Sin(2 * Math.PI * ph) * Math.Exp(-t * 3.2) * 0.9;
                // грохот: шум, сглаженный в раскатистое «бум», и резкий треск в самом начале
                double nz = r.NextDouble() * 2 - 1;
                lp += (nz - lp) * (0.02 + 0.25 * Math.Exp(-t * 9));
                lp2 += (lp - lp2) * 0.3;
                double rumble = lp2 * Math.Exp(-t * 2.2) * 2.2;
                double crack = nz * Math.Exp(-t * 40) * 0.6;
                b[s + i] += thump + rumble + crack;
            }
            return b;
        }

        // мелодия: пары «частота, длительность в мс»
        public static double[] Notes(double vol, params double[] fd)
        {
            double total = 0; for (int i = 1; i < fd.Length; i += 2) total += fd[i];
            var b = Buf(total + 250); double at = 0;
            for (int i = 0; i + 1 < fd.Length; i += 2) { if (fd[i] > 0) Tone(b, at, fd[i], fd[i + 1] * 1.6, vol); at += fd[i + 1]; }
            return b;
        }

        public static byte[] Wav(double[] x)
        {
            double peak = 0; foreach (var v in x) peak = Math.Max(peak, Math.Abs(v));
            double k = peak > 0.95 ? 0.95 / peak : 1;
            var ms = new MemoryStream(); var w = new BinaryWriter(ms, Encoding.ASCII);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + x.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(x.Length * 2);
            foreach (var v in x) w.Write((short)Math.Round(Math.Max(-1, Math.Min(1, v * k)) * 32000));
            w.Flush();
            return ms.ToArray();
        }

        static void Init()
        {
            if (click != null) return;
            click = Wav(MakeClick());
            open = Wav(MakeOpen());
            flag = Wav(Notes(0.3, 660, 45, 990, 70));
            unflag = Wav(Notes(0.26, 880, 40, 587, 60));
            bomb = Wav(MakeBomb());
            win = Wav(Notes(0.3, 523, 90, 659, 90, 784, 90, 1047, 260));
            badge = Wav(Notes(0.26, 784, 70, 1047, 70, 1319, 70, 1568, 220));
        }

        public static bool On;
        public static void Click() { Play(() => click); }
        public static void Open() { Play(() => open); }
        public static void Flag(bool set) { Play(() => set ? flag : unflag); }
        // писк бомбы и взрыв — одним звуком, взрыв ровно через 0,72 с
        public static void Bomb() { Play(() => bomb); }
        public static void Win() { Play(() => win); }
        public static void Badge() { Play(() => badge); }

        static void Play(Func<byte[]> pick)
        {
            if (!On) return;
            try
            {
                Init();
                var data = pick();
                IntPtr ptr;
                // массив закрепляем в памяти навсегда: звук играет асинхронно, сборщик мусора не должен его сдвинуть
                if (!pinned.TryGetValue(data, out ptr)) { ptr = GCHandle.Alloc(data, GCHandleType.Pinned).AddrOfPinnedObject(); pinned[data] = ptr; }
                PlaySound(ptr, IntPtr.Zero, SND_ASYNC | SND_MEMORY | SND_NODEFAULT);
            }
            catch (Exception ex) { Log.Write("mines sound: " + ex.Message); }
        }
    }
}
