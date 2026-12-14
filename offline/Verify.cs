using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace KeanTotpOffline
{
    internal static class Verify
    {
        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException(description);
        }

        [STAThread]
        internal static void Main()
        {
            byte[] key = Encoding.ASCII.GetBytes("12345678901234567890");
            var times = new long[] { 59, 1111111109, 1111111111, 1234567890, 2000000000, 20000000000 };
            var expected = new[] { "94287082", "07081804", "14050471", "89005924", "69279037", "65353130" };
            for (int i = 0; i < times.Length; i++)
            {
                Check(Totp.AtCounter(key, times[i] / Totp.Period, true) == expected[i], "RFC 6238 SHA-1");
                Check(Totp.AtCounter(key, times[i] / Totp.Period, false) == expected[i].Substring(2), "Six digits");
            }
            Check(Totp.Decode("gezdgnbv gy3tqojq gezdgnbv gy3tqojq").SequenceEqual(key), "Base32");
            Check(Totp.Decode("MZXW6YTBOJTG633CMFZAAAA=").Length == 14, "Base32 padding");
            foreach (string invalid in new[] { "", "GEZD!GNBVGY3TQOJQ", "GEZD=GNBVGY3TQOJQ", "GEZD GNBV GY3T QOJQ=", "GEZDGNBVGY3TQOJQA" })
            {
                try { Totp.Decode(invalid); }
                catch (FormatException) { continue; }
                throw new InvalidOperationException("Invalid Base32 was accepted.");
            }
            string directory = Path.Combine(Path.GetTempPath(), "kean-test-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "seed.dpapi");
            var store = new SeedStore(directory);
            try
            {
                Check(store.Load() == null, "First run");
                store.Save(key);
                Check(store.Load().SequenceEqual(key), "DPAPI round trip");
                Check(!File.ReadAllBytes(path).SequenceEqual(key), "Encrypted on disk");
                byte[] replacement = new byte[20];
                replacement[0] = 42;
                store.Save(replacement);
                Check(store.Load().SequenceEqual(replacement), "Atomic replacement");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var window = new MainWindow(store))
                    Check(window.Controls.Count > 0, "WinForms construction");
                File.WriteAllText(path, "corrupt");
                using (var window = new MainWindow(store))
                    Check(window.Controls.Count > 0, "Corrupt seed startup");
                store.Remove();
                Check(store.Load() == null, "Remove");
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
                if (Directory.Exists(directory)) Directory.Delete(directory);
            }
            Console.WriteLine("RFC 6238, Base32, DPAPI, and WinForms smoke checks passed.");
        }
    }
}
