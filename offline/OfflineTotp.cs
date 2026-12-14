using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace KeanTotpOffline
{
    internal static class Totp
    {
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        internal const int Period = 30;

        internal static byte[] Decode(string input)
        {
            if (input.Length > 512)
                throw new FormatException();
            var result = new List<byte>();
            int remainder = 0, bits = 0, symbols = 0, padding = 0;
            foreach (char character in input)
            {
                if (char.IsWhiteSpace(character))
                    continue;
                if (character == '=')
                {
                    padding++;
                    continue;
                }
                char symbol = character >= 'a' && character <= 'z'
                    ? (char)(character - 'a' + 'A') : character;
                int digit = Alphabet.IndexOf(symbol);
                if (digit < 0 || padding > 0)
                    throw new FormatException();
                symbols++;
                remainder = (remainder << 5) | digit;
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    result.Add((byte)(remainder >> bits));
                    remainder &= (1 << bits) - 1;
                }
            }
            int tail = symbols % 8;
            if (tail == 1 || tail == 3 || tail == 6 || remainder != 0 ||
                (padding > 0 && (tail == 0 || padding != 8 - tail)) ||
                result.Count < 10 || result.Count > 128)
                throw new FormatException();
            byte[] key = result.ToArray();
            for (int i = 0; i < result.Count; i++)
                result[i] = 0;
            return key;
        }

        internal static string AtCounter(byte[] key, long counter, bool eightDigits)
        {
            var message = new byte[8];
            for (int index = message.Length - 1; index >= 0; index--)
            {
                message[index] = (byte)(counter & 255);
                counter >>= 8;
            }
            using (var hmac = new HMACSHA1(key))
            {
                byte[] hash = hmac.ComputeHash(message);
                int offset = hash[hash.Length - 1] & 15;
                int value = ((hash[offset] & 127) << 24) |
                    (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
                return (value % (eightDigits ? 100000000 : 1000000))
                    .ToString(eightDigits ? "D8" : "D6", CultureInfo.InvariantCulture);
            }
        }
    }

    internal sealed class SeedStore
    {
        private readonly string path;

        internal SeedStore(string directory)
        {
            path = Path.Combine(directory, "seed.dpapi");
        }

        internal byte[] Load()
        {
            byte[] encrypted;
            try
            {
                using (FileStream stream = File.OpenRead(path))
                {
                    if (stream.Length < 1 || stream.Length > 4096)
                        throw new InvalidDataException();
                    using (var reader = new BinaryReader(stream))
                        encrypted = reader.ReadBytes((int)stream.Length);
                }
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }

            byte[] key = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            if (key.Length < 10 || key.Length > 128)
            {
                Array.Clear(key, 0, key.Length);
                throw new InvalidDataException();
            }
            return key;
        }

        internal void Save(byte[] key)
        {
            byte[] encrypted = ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser);
            string directory = Path.GetDirectoryName(path);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    stream.Write(encrypted, 0, encrypted.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        internal void Remove() { File.Delete(path); }
    }

    internal sealed class MainWindow : Form
    {
        private readonly SeedStore store;
        private readonly Timer timer = new Timer { Interval = 200 };
        private readonly Label code = new Label();
        private readonly Label status = new Label();
        private readonly ProgressBar remaining = new ProgressBar { Maximum = Totp.Period };
        private readonly Button remove = new Button { Text = "清除种子", AutoSize = true };
        private readonly Label notice = new Label();
        private byte[] key;
        private long lastCounter = -1;

        internal MainWindow(SeedStore seedStore)
        {
            store = seedStore;
            Text = "Kean TOTP · 离线验证码";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(540, 345);
            MinimumSize = new Size(540, 390);
            BackColor = Color.FromArgb(244, 248, 250);
            ForeColor = Color.FromArgb(24, 53, 69);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(22)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 8; i++)
                layout.RowStyles.Add(new RowStyle(i == 6 ? SizeType.Percent : SizeType.AutoSize,
                    i == 6 ? 100 : 0));
            Controls.Add(layout);

            var title = new Label { Text = "离线验证码", AutoSize = true,
                Font = new Font(Font.FontFamily, 18, FontStyle.Bold) };
            layout.Controls.Add(title, 0, 0);
            layout.Controls.Add(new Label { Text = "标准 TOTP · SHA-1 · 6 位 · 30 秒",
                AutoSize = true, Margin = new Padding(3, 4, 3, 12) }, 0, 1);

            code.Font = new Font("Consolas", 40, FontStyle.Bold);
            code.Dock = DockStyle.Top;
            code.Height = 74;
            code.TextAlign = ContentAlignment.MiddleCenter;
            code.BackColor = Color.FromArgb(221, 239, 239);
            layout.Controls.Add(code, 0, 2);

            status.AutoSize = true;
            status.Margin = new Padding(3, 8, 3, 5);
            layout.Controls.Add(status, 0, 3);
            remaining.Dock = DockStyle.Top;
            remaining.Height = 12;
            layout.Controls.Add(remaining, 0, 4);

            var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top,
                Margin = new Padding(0, 13, 0, 8) };
            var configure = new Button { Text = "设置种子", AutoSize = true };
            var topmost = new CheckBox { Text = "窗口置顶", AutoSize = true, Padding = new Padding(8, 5, 0, 0) };
            configure.Click += delegate { Configure(); };
            remove.Click += delegate { RemoveSeed(); };
            topmost.CheckedChanged += delegate { TopMost = topmost.Checked; };
            actions.Controls.AddRange(new Control[] { configure, remove, topmost });
            layout.Controls.Add(actions, 0, 5);

            notice.Dock = DockStyle.Fill;
            layout.Controls.Add(notice, 0, 6);
            layout.Controls.Add(new Label { Text = "原作者：方木金 fangmujin",
                AutoSize = true }, 0, 7);

            try { key = store.Load(); }
            catch (Exception error)
            {
                if (!IsStoreError(error)) throw;
                notice.Text = "无法读取现有种子。可以重新设置或清除本地种子。";
            }
            UpdateCode();
            timer.Tick += delegate { UpdateCode(); };
            timer.Start();
        }

        private static bool IsStoreError(Exception error)
        {
            return error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                error is CryptographicException;
        }

        private void UpdateCode()
        {
            remove.Enabled = key != null || notice.Text.Length > 0;
            if (key == null)
            {
                code.Text = "------";
                remaining.Value = 0;
                status.Text = "请先设置标准 Base32 种子";
                return;
            }
            long seconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (seconds < 0)
            {
                lastCounter = -1;
                code.Text = "------";
                remaining.Value = 0;
                status.Text = "请检查 Windows 日期和时间";
                return;
            }
            long counter = seconds / Totp.Period;
            if (lastCounter != counter)
            {
                code.Text = Totp.AtCounter(key, counter, false);
                lastCounter = counter;
            }
            int left = Totp.Period - (int)(seconds % Totp.Period);
            remaining.Value = left;
            status.Text = "剩余 " + left + " 秒 · 请手动输入当前验证码";
        }

        private void Configure()
        {
            using (var dialog = new Form { Text = "设置种子", Font = Font, AutoScaleMode = AutoScaleMode.Font,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(445, 146),
                FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
                ShowInTaskbar = false, TopMost = TopMost })
            {
                var label = new Label { Text = "输入组织允许使用的标准 Base32 TOTP 种子",
                    AutoSize = true, Location = new Point(15, 16) };
                var input = new TextBox { UseSystemPasswordChar = true, MaxLength = 512,
                    Location = new Point(18, 47), Width = 405 };
                var save = new Button { Text = "保存", Location = new Point(249, 96), AutoSize = true };
                var cancel = new Button { Text = "取消", Location = new Point(339, 96),
                    AutoSize = true, DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { label, input, save, cancel });
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                save.Click += delegate
                {
                    byte[] replacement;
                    try { replacement = Totp.Decode(input.Text); }
                    catch (FormatException)
                    {
                        MessageBox.Show(dialog, "种子格式无效。请输入有效的 Base32 种子（至少 16 个有效字符）。",
                            "无法保存", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    try { store.Save(replacement); }
                    catch (Exception error)
                    {
                        if (!IsStoreError(error)) throw;
                        Array.Clear(replacement, 0, replacement.Length);
                        MessageBox.Show(dialog, "Windows 无法加密或写入种子。请检查当前用户的应用数据目录。",
                            "无法保存", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    ReplaceKey(replacement);
                    input.Clear();
                    dialog.DialogResult = DialogResult.OK;
                };
                dialog.ShowDialog(this);
            }
        }

        private void RemoveSeed()
        {
            if (MessageBox.Show(this, "清除本程序保存的种子？再次使用时需要重新输入。", "清除种子",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                != DialogResult.OK)
                return;
            try { store.Remove(); }
            catch (Exception error)
            {
                if (!IsStoreError(error)) throw;
                MessageBox.Show(this, "Windows 无法删除本地种子。", "清除失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            ReplaceKey(null);
        }

        private void ReplaceKey(byte[] replacement)
        {
            if (key != null)
                Array.Clear(key, 0, key.Length);
            key = replacement;
            lastCounter = -1;
            notice.Text = "";
            UpdateCode();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                if (key != null)
                    Array.Clear(key, 0, key.Length);
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        internal static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var instance = new Mutex(false, @"Local\KeanTotpOffline-" +
                System.Security.Principal.WindowsIdentity.GetCurrent().User.Value))
            {
                bool acquired;
                try { acquired = instance.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    MessageBox.Show("Kean TOTP 已经在运行。", "Kean TOTP");
                    return 0;
                }
                try
                {
                    string directory = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "KeanTotpOffline");
                    Application.Run(new MainWindow(new SeedStore(directory)));
                    return 0;
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
