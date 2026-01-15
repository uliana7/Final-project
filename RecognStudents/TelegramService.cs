using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace AForge.WindowsForms
{
    public class TelegramService : IDisposable
    {
        private readonly TelegramBotClient client;
        private readonly AIMLService aiml;
        private readonly CancellationTokenSource cts = new CancellationTokenSource();

        private readonly MagicEye _eye = new MagicEye();
        private BaseNetwork _net;
        private bool _netReady;

        private readonly int[] _structure = new int[] { Symbols.SensorsCount, 200, 80, Symbols.ClassesCount };

        public string Username { get; }

        public TelegramService(string token, AIMLService aimlService)
        {
            aiml = aimlService;

            client = new TelegramBotClient(token, cancellationToken: cts.Token);

            try
            {
                Username = "AIML_TG_BOT";
            }
            catch
            {
                Username = "AIML_TG_BOT";
            }

            client.OnMessage += OnMessage;
            client.OnError += OnError;
            Task.Run(() => TrainNetwork());
        }

        private void TrainNetwork()
        {
            try
            {
                DataSetUtils.BuildCacheIfMissing();

                bool[] useClasses = Enumerable.Repeat(true, Symbols.ClassesCount).ToArray();

                SamplesSet train, test;
                DataSetUtils.LoadSamplesSplit(
                    0, useClasses, 0.85, 0, 123,
                    out train, out test);

                StudentNetwork student = new StudentNetwork(_structure);
                student.LearningRate = 0.08;
                student.TrainOnDataSet(train, 60, 0.02, false);

                _net = student;
                _netReady = true;
            }
            catch
            {
                _net = null;
                _netReady = false;
            }
        }

        private async Task OnMessage(Message msg, UpdateType type)
        {
            if (msg == null) return;

            var chatId = msg.Chat.Id;
            var username = msg.From?.FirstName ?? string.Empty;

            try
            {
                if (msg.Photo != null && msg.Photo.Length > 0)
                {
                    string reply = await RecognizePhoto(msg, username);
                    await client.SendMessage(chatId: msg.Chat, text: reply, cancellationToken: cts.Token);
                    return;
                }

                if (msg.Document != null &&
                    msg.Document.MimeType != null &&
                    msg.Document.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    string reply = await RecognizeDocument(msg, username);
                    await client.SendMessage(chatId: msg.Chat, text: reply, cancellationToken: cts.Token);
                    return;
                }

                if (msg.Text != null)
                {
                    var normalized = NormalizeIncomingText(msg.Text);
                    var reply = aiml.Reply(chatId, username, normalized);
                    await client.SendMessage(chatId: msg.Chat, text: reply, cancellationToken: cts.Token);
                    return;
                }
            }
            catch
            {
                try
                {
                    await client.SendMessage(chatId: msg.Chat, text: "Что-то пошло не так", cancellationToken: cts.Token);
                }
                catch { }
            }
        }

        private async Task<string> RecognizePhoto(Message msg, string username)
        {
            if (!_netReady || _net == null)
                return "Я ещё учусь распознавать символы… попробуй чуть позже";

            var best = msg.Photo.OrderByDescending(p => p.FileSize).First();

            var file = await client.GetFile(best.FileId, cts.Token);
            return await RecognizeByFilePath(file.FilePath, msg.Chat.Id, username);
        }

        private async Task<string> RecognizeDocument(Message msg, string username)
        {
            if (!_netReady || _net == null)
                return "Я ещё учусь распознавать символы… попробуй чуть позже";

            var file = await client.GetFile(msg.Document.FileId, cts.Token);
            return await RecognizeByFilePath(file.FilePath, msg.Chat.Id, username);
        }

        private async Task<string> RecognizeByFilePath(string filePath, long chatId, string username)
        {
            if (string.IsNullOrEmpty(filePath))
                return "Не получилось скачать картинку :(";

            using (var ms = new MemoryStream())
            {
                await client.DownloadFile(filePath, ms, cts.Token);
                ms.Position = 0;

                using (var bmp = new Bitmap(ms))
                {
                    var res = RecognizeToPhraseAndLastObject(bmp);

                    if (!string.IsNullOrWhiteSpace(res.lastObject))
                        aiml.SetPredicate(chatId, username, "last_object", res.lastObject);

                    if (!string.IsNullOrWhiteSpace(res.lastObject))
                        return res.phrase + "\n\nРассказать подробнее?";

                    return res.phrase;
                }
            }
        }


        private (string phrase, string lastObject) RecognizeToPhraseAndLastObject(Bitmap bmp)
        {
            bool ok = _eye.ProcessImage(bmp);
            double[] sensors = _eye.lastSensors;

            if (!ok || sensors == null)
                return ("Я не вижу символ на фото, увы... Попробуй ближе и ровнее.", "");

            double[] outp = _net.ComputeRaw(sensors);

            int best = 0;
            double bestVal = outp[0];
            for (int i = 1; i < outp.Length; i++)
            {
                if (outp[i] > bestVal)
                {
                    bestVal = outp[i];
                    best = i;
                }
            }

            string label = Symbols.ClassNames[best];
            string phrase = RecognitionPhrases.FromLabel(label);

            string last = MapLabelToLastObject(label, phrase);

            return (phrase, last);
        }

        private static string MapLabelToLastObject(string label, string phrase)
        {
            string s = ((label ?? "") + " " + (phrase ?? "")).ToUpperInvariant();

            if (s.Contains("НЕ СТИР"))
                return "NOWASH";

            if (s.Contains("СТИР"))
                return "WASH";

            if (s.Contains("СУШ") && s.Contains("ЗАПРЕЩ"))
                return "NODRY";

            if (s.Contains("СУШ"))
                return "DRY";

            if (s.Contains("ОТБЕЛ") && s.Contains("ЗАПРЕЩ"))
                return "NOBLEACH";

            if (s.Contains("ОТБЕЛ"))
                return "BLEACH";

            return "";
        }


        private static string NormalizeIncomingText(string text)
        {
            if (text == null) return "";

            text = text.Trim();

            text = text.Replace('ё', 'е').Replace('Ё', 'Е');

            var sb = new StringBuilder(text.Length);
            bool wasSpace = false;
            foreach (char ch in text)
            {
                if (char.IsWhiteSpace(ch))
                {
                    if (!wasSpace)
                    {
                        sb.Append(' ');
                        wasSpace = true;
                    }
                }
                else
                {
                    sb.Append(ch);
                    wasSpace = false;
                }
            }

            return sb.ToString().Trim();
        }

        private Task OnError(Exception exception, HandleErrorSource source)
        {
            Console.WriteLine("Telegram error (" + source + "): " + exception);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            client.OnMessage -= OnMessage;
            client.OnError -= OnError;

            cts.Cancel();
            cts.Dispose();
        }
    }
}
