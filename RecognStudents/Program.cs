using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace AForge.WindowsForms
{
    static class Program
    {
        private static TelegramService _tg;

        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveMissingAssembly;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var form = new MainForm();
            form.Shown += (s, e) =>
            {
                try
                {
                    var aiml = new AIMLService();
                    string my_tok = LoadBotToken();
                    _tg = new TelegramService(my_tok, aiml);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(
                        "Бот не запустился, но камера работает.\n\n" + ex.Message,
                        "Telegram/AIML error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            };

            form.FormClosed += (s, e) =>
            {
                try { _tg?.Dispose(); } catch { }
            };

            Application.Run(form);
        }

        private static string LoadBotToken()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string path = Path.Combine(baseDir, "MyToken.txt");

            if (!File.Exists(path))
                throw new FileNotFoundException(
                    "Файл bot_token.txt с токеном Telegram-бота не найден", path);

            string token = File.ReadAllText(path).Trim();

            if (string.IsNullOrWhiteSpace(token))
                throw new Exception("Файл bot_token.txt пустой");

            return token;
        }


        private static Assembly ResolveMissingAssembly(object sender, ResolveEventArgs args)
        {
            try
            {
                string asmName = new AssemblyName(args.Name).Name + ".dll";
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;

                string[] probes = new string[]
                {
                    baseDir,
                    Path.GetFullPath(Path.Combine(baseDir, "..")),
                    Path.GetFullPath(Path.Combine(baseDir, "..", "..")),
                    Path.Combine(baseDir, "AForge"),
                    Path.Combine(Path.GetFullPath(Path.Combine(baseDir, "..")), "AForge"),
                };

                foreach (string dir in probes)
                {
                    if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) continue;
                    string cand = Path.Combine(dir, asmName);
                    if (File.Exists(cand))
                        return Assembly.LoadFrom(cand);
                }
            }
            catch { }
            return null;
        }
    }
}
