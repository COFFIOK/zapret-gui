// Zapret (C#) — один запускатель внешних программ (curl, warp-cli, sc, netsh, schtasks, msiexec…):
// без окна, с тайм-аутом, принудительным завершением зависшей программы и записью сбоев в журнал
using System;
using System.Diagnostics;
using System.Text;

namespace ZapretCS
{
    static class Proc
    {
        public const int TimedOut = int.MinValue;   // код «не уложилась во время и была остановлена»
        public const int NotStarted = -1;           // код «не удалось запустить»

        public sealed class Result
        {
            public int Code = NotStarted;
            public string Out = "", Err = "";
            public bool Ok => Code == 0;
            public bool TimedOut => Code == Proc.TimedOut;
            public string All => (Out + "\n" + Err).Trim();
        }

        // запуск и ожидание. started — вызывается сразу после старта (например, чтобы «Остановить» могло прервать процесс)
        public static Result Run(string exe, string args, int timeoutMs, string workDir = null, Encoding encoding = null,
                                 Action<Process> started = null, Action<Process> finished = null, bool log = true)
        {
            var r = new Result();
            var psi = new ProcessStartInfo(exe, args ?? "")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            if (workDir != null) psi.WorkingDirectory = workDir;
            if (encoding != null) { psi.StandardOutputEncoding = encoding; psi.StandardErrorEncoding = encoding; }
            var outSb = new StringBuilder(); var errSb = new StringBuilder();
            Process p = null;
            try
            {
                p = new Process { StartInfo = psi };
                p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (outSb) outSb.AppendLine(e.Data); };
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (errSb) errSb.AppendLine(e.Data); };
                p.Start();
                started?.Invoke(p);
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    r.Code = TimedOut;
                    if (log) Log.Write($"run {Short(exe)}: не уложился в {timeoutMs / 1000.0:0.#} с — остановлен");
                }
                else
                {
                    p.WaitForExit();   // дочитать вывод
                    r.Code = p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                r.Code = NotStarted;
                if (log) Log.Write($"run {Short(exe)}: {ex.Message}");
            }
            finally
            {
                if (p != null) { finished?.Invoke(p); p.Dispose(); }
            }
            lock (outSb) r.Out = outSb.ToString().Trim();
            lock (errSb) r.Err = errSb.ToString().Trim();
            return r;
        }

        // запуск без ожидания (служба, фоновая программа); false — не запустилась
        public static bool Start(string exe, string args, string workDir = null)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args ?? "") { UseShellExecute = false, CreateNoWindow = true };
                if (workDir != null) psi.WorkingDirectory = workDir;
                using (Process.Start(psi)) { }
                return true;
            }
            catch (Exception ex) { Log.Write($"start {Short(exe)}: {ex.Message}"); return false; }
        }

        static string Short(string exe) => System.IO.Path.GetFileName(exe);
    }
}
