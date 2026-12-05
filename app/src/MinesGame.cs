// Zapret (C#) — логика сапёра без интерфейса (её же проверяет тест)
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZapretCS
{
    class MinesGame
    {
        public readonly int W, H, N;
        public readonly bool[] Mine;
        public readonly int[] State, Cnt;   // State: 0 закрыта, 1 открыта, 2 флажок
        public int Opened, Flags, Hit = -1;
        public bool Started, Over, Won;
        readonly Random rnd;

        public MinesGame(int w, int h, int n, int seed = 0)
        {
            W = w; H = h; N = n;
            Mine = new bool[w * h]; State = new int[w * h]; Cnt = new int[w * h];
            rnd = seed == 0 ? new Random() : new Random(seed);
        }

        public IEnumerable<int> Around(int i)
        {
            int x = i % W, y = i / W;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < W && ny < H) yield return ny * W + nx;
                }
        }

        // мины ставятся при первом нажатии: эта клетка и её соседи всегда пустые
        void Place(int first)
        {
            var safe = new HashSet<int>(Around(first)) { first };
            var free = Enumerable.Range(0, W * H).Where(i => !safe.Contains(i)).ToList();
            int n = Math.Min(N, free.Count);
            for (int k = 0; k < n; k++) { int j = rnd.Next(k, free.Count); int t = free[k]; free[k] = free[j]; free[j] = t; Mine[free[k]] = true; }
            for (int i = 0; i < Mine.Length; i++) Cnt[i] = Around(i).Count(j => Mine[j]);
            Started = true;
        }

        public int MinesTotal { get { return Mine.Count(m => m); } }

        // нажатие левой кнопкой: открыть клетку, а по открытой цифре — соседей, если флажков вокруг столько же
        public void Click(int i)
        {
            if (Over || i < 0 || i >= Mine.Length || State[i] == 2) return;
            if (!Started) Place(i);
            if (State[i] == 1)
            {
                if (Cnt[i] == 0 || Around(i).Count(j => State[j] == 2) != Cnt[i]) return;
                foreach (var j in Around(i).ToList()) if (State[j] == 0) { Open(j); if (Over) return; }
            }
            else Open(i);
            if (!Over && Opened == W * H - MinesTotal) { Over = true; Won = true; }
        }

        void Open(int start)
        {
            if (Mine[start]) { Over = true; Hit = start; return; }
            var stack = new Stack<int>(); stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (State[i] != 0 || Mine[i]) continue;
                State[i] = 1; Opened++;
                if (Cnt[i] == 0) foreach (var j in Around(i)) if (State[j] == 0) stack.Push(j);
            }
        }

        public void Flag(int i)
        {
            if (Over || i < 0 || i >= Mine.Length || State[i] == 1) return;
            if (State[i] == 0) { State[i] = 2; Flags++; } else { State[i] = 0; Flags--; }
        }

        // очки за победу: чем сложнее уровень и быстрее время, тем больше (то же считает сервер)
        static readonly int[] Base = { 100, 300, 1000 }, Par = { 30, 120, 360 };
        public static int Points(int lvl, long ms)
        {
            double k = Par[lvl] * 1000.0 / Math.Max(1, ms);
            return (int)Math.Round(Base[lvl] * Math.Min(3.0, Math.Max(0.25, k)), MidpointRounding.AwayFromZero);
        }
    }
}
