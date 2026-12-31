using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace StormwatchPack
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                byte[] footer = new byte[32];
                using (var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < 32) return 1;
                    fs.Seek(-32, SeekOrigin.End);
                    fs.Read(footer, 0, 32);
                }
                string magic = Encoding.ASCII.GetString(footer, 0, 8);
                if (magic != "SWPACK02") { MessageBox.Show("封裝檔損壞。", "破浪救援 Stormwatch SAR"); return 2; }
                long payloadStart = BitConverter.ToInt64(footer, 8);
                long manifestOffset = BitConverter.ToInt64(footer, 16);
                long manifestLength = BitConverter.ToInt64(footer, 24);

                byte[] manBytes = new byte[manifestLength];
                using (var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    fs.Seek(manifestOffset, SeekOrigin.Begin);
                    int got = 0;
                    while (got < manBytes.Length) got += fs.Read(manBytes, got, manBytes.Length - got);
                }
                string[] lines = Encoding.UTF8.GetString(manBytes).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);

                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StormwatchSAR", "payload_v33");
                string ok = Path.Combine(dir, ".ok");
                string target = Path.Combine(dir, "StormwatchSAR.exe");
                if (!File.Exists(ok) || !File.Exists(target))
                {
                    if (Directory.Exists(dir))
                    {
                        try { Directory.Delete(dir, true); } catch { }
                    }
                    Directory.CreateDirectory(dir);
                    using (var src = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        src.Seek(payloadStart, SeekOrigin.Begin);
                        foreach (string line in lines)
                        {
                            string[] p = line.Split('\t');
                            if (p.Length < 2) continue;
                            string rel = p[0];
                            long size = long.Parse(p[1]);
                            string outPath = Path.Combine(dir, rel.Replace('/', '\\'));
                            Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                            using (var dst = new FileStream(outPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                            {
                                byte[] buf = new byte[1 << 20];
                                long remain = size;
                                while (remain > 0)
                                {
                                    int want = (int)Math.Min(buf.Length, remain);
                                    int n = src.Read(buf, 0, want);
                                    if (n <= 0) break;
                                    dst.Write(buf, 0, n);
                                    remain -= n;
                                }
                            }
                        }
                    }
                    File.WriteAllText(ok, "ok");
                }

                var psi = new ProcessStartInfo(target, string.Join(" ", QuoteArgs(args)));
                psi.WorkingDirectory = dir;
                psi.UseShellExecute = false;
                Process.Start(psi);
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show("啟動失敗：" + ex.Message, "破浪救援 Stormwatch SAR");
                return 3;
            }
        }

        static string[] QuoteArgs(string[] args)
        {
            var r = new string[args.Length];
            for (int i = 0; i < args.Length; i++)
                r[i] = args[i].Contains(" ") ? "\"" + args[i] + "\"" : args[i];
            return r;
        }
    }
}
