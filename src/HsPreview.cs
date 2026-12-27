using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

// HS2 keeps its DPI indication visible for about three seconds after a
// physical stage change. This preview never sends an artificial trigger.
internal static class HsPreview
{
    const int TimeoutMs = 120000;

    static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    internal static void Run(MouseHardware.ILink link, string lampFile, int profile,
        int[] expectedColors, int startStage, int percent, ManualResetEventSlim stop,
        Func<bool> conflict, Action<string,int,int,string> report, bool fadeHs = false)
    {
        Check(link != null && !link.Wired, "Для проверки отсоедините кабель от мыши и выберите 2,4 ГГц.");
        Check(profile >= 1 && profile <= 3 && startStage >= 1 && startStage <= 6 &&
              expectedColors != null && expectedColors.Length == 6 &&
              expectedColors.All(c => c >= 0 && c <= 0xffffff), "Обновите данные профиля, ступени и цветов DPI.");
        Check(percent >= -1 && percent <= 100, "Выберите заряд от 0 до 100 % или общий тест.");
        Check(!string.IsNullOrWhiteSpace(lampFile) && stop != null && conflict != null && report != null,
              "Не заданы параметры проверки подсветки.");
        Check(!File.Exists(lampFile), "Сначала верните исходные цвета DPI в разделе «Аккумулятор».");
        var test = new Preview(link, profile, expectedColors, startStage, stop, conflict, report);
        test.Execute(lampFile, percent, fadeHs);
    }

    // Both Lamp and the stage restoration use this narrow write gate.
    // The caller owns the physical link throughout the operation.
    sealed class Preview : MouseHardware.ILink
    {
        readonly MouseHardware.ILink raw;
        readonly byte slot, start;
        readonly int[] original;
        readonly ManualResetEventSlim stop;
        readonly Func<bool> conflict;
        readonly Action<string,int,int,string> report;
        readonly MouseHardware.Session session;
        readonly Stopwatch clock = new Stopwatch();
        Lamp lamp;
        byte next;
        byte[] table, permitted;
        bool restoring, triggered, showing;
        int confirmed = -1, attempted = -1;

        internal Preview(MouseHardware.ILink raw, int profile, int[] colors, int stage,
            ManualResetEventSlim stop, Func<bool> conflict, Action<string,int,int,string> report)
        {
            this.raw = raw;
            slot = (byte)profile;
            start = (byte)stage;
            original = (int[])colors.Clone();
            this.stop = stop;
            this.conflict = conflict;
            this.report = report;
            session = new MouseHardware.Session(this);
        }

        public bool Wired => raw.Wired;
        public void Dispose() { }

        static byte[] Palette(byte slot, int[] colors)
        {
            byte[] data = new byte[19];
            data[0] = slot;
            for (int i = 0; i < 6; i++)
                for (int j = 0; j < 3; j++) data[1 + i * 3 + j] = (byte)(colors[i] >> (16 - j * 8));
            return MouseHardware.Frame(2, 1, 19, data);
        }

        public byte[] Exchange(byte[] q)
        {
            Check(!Wired && q != null && q.Length == 65 && q[0] == 0 && q[3] == 2,
                  "Требуется радиосвязь с мышью.");
            if (q[6] < 128)
            {
                Check(triggered && permitted != null && permitted.SequenceEqual(q), "Команда за пределами проверки DPI.");
                permitted = null; // Never retry a write, including a lost acknowledgement.
                if (!restoring)
                {
                    CheckRunning();
                    Check(clock.ElapsedMilliseconds < 2770, "Окно индикации DPI уже заканчивается.");
                    Check(Stage() == next, "Ступень DPI изменена во время показа.");
                    CancelIfRequested();
                    attempted = (q[8] << 16) | (q[9] << 8) | q[10];
                }
            }
            return raw.Exchange(q);
        }

        void CancelIfRequested()
        {
            if (stop.IsSet) throw new OperationCanceledException("Проверка подсветки отменена.");
        }

        void CheckRunning()
        {
            CancelIfRequested();
            Check(!conflict(), "Обнаружена другая программа управления мышью. Закройте её и повторите проверку.");
        }

        byte[] Read(byte group, byte command, int n, params byte[] args)
        {
            var q = MouseHardware.Frame(group, command, n, args);
            var r = Exchange(q) ?? Exchange(q);
            Check(r != null && r.Length == 65 && r[0] == 0 && r[1] == 0xa1 && r[3] == 2 &&
                  r[5] == group && r[6] == command && (args.Length == 0 || r[7] == args[0]) &&
                  (r[4] == n || (group == 1 && command == 0x81 && (r[4] == 26 || r[4] == 2 + 4 * r[8]))),
                  "Не удалось подтвердить ответ R5 по радио.");
            return r;
        }

        byte Stage()
        {
            byte stage = Read(1, 0x82, 2, slot)[8];
            Check(stage >= 1 && stage <= 6, "Мышь вернула неизвестную ступень DPI.");
            return stage;
        }

        byte[] DpiTable()
        {
            var r = Read(1, 0x81, 10, slot, 6);
            int count = r[8];
            Check(count >= 2 && count <= 6 && start <= count, "Для теста нужны как минимум две ступени DPI.");
            return r.Skip(7).Take(2 + count * 4).ToArray();
        }

        void SameProfile()
        {
            Check(Read(0, 0x85, 1)[7] == slot, "Профиль изменился. Верните профиль " + slot + " и проверьте настройки.");
        }

        void Battery(byte expectedStage)
        {
            int actual = lamp.Battery(out bool charging, out int stage);
            Check(!charging && actual > 15, "Тест доступен на аккумуляторе при фактическом заряде выше 15 %.");
            Check(stage == expectedStage, "Ступень DPI изменилась. Обновите показания.");
        }

        internal void Execute(string file, int percent, bool fadeHs)
        {
            CheckRunning();
            lamp = new Lamp(this, file, slot);
            Battery(start);
            table = DpiTable();
            next = (byte)(start == table[1] ? 1 : start + 1);
            Check(session.Binding(slot, 20) == "dpiUp", "Нижняя кнопка должна переключать DPI на следующую ступень.");
            lamp.Begin(original);
            CheckRunning();
            SameProfile();
            Check(Stage() == start, "Ступень изменилась до начала теста. Обновите показания.");
            report("waiting", percent, -1, "Нажмите нижнюю кнопку DPI один раз. Ожидается переход со ступени " +
                start + " на " + next + ". Для запуска есть две минуты.");
            var waiting = Stopwatch.StartNew();
            long poll = 1000;
            while (true)
            {
                if (stop.Wait(40)) CancelIfRequested();
                if (waiting.ElapsedMilliseconds >= TimeoutMs)
                    throw new TimeoutException("Время ожидания нажатия DPI истекло. Запустите проверку ещё раз.");
                byte current = Stage();
                if (current != start)
                {
                    Check(current == next, "Выбрана другая ступень DPI. Тест остановлен без записи.");
                    triggered = true;
                    clock.Restart();
                    break;
                }
                if (waiting.ElapsedMilliseconds >= poll)
                {
                    CheckRunning();
                    SameProfile();
                    poll = waiting.ElapsedMilliseconds + 1000;
                }
            }

            try
            {
                CheckRunning();
                if (waiting.ElapsedMilliseconds >= TimeoutMs)
                    throw new TimeoutException("Переход DPI получен слишком поздно. Запустите проверку ещё раз.");
                Battery(next);
                Check(!File.Exists(file) && DpiTable().SequenceEqual(table),
                      "Настройки DPI изменились во время ожидания.");
                Play(percent, fadeHs);
            }
            finally
            {
                restoring = true;
                permitted = null;
                try { report("restore", percent, -1, "Возвращаю исходные цвета и ступень DPI."); }
                finally { Restore(file); }
            }
            CancelIfRequested();
        }

        void WaitFor(int offset)
        {
            int remaining = offset - (int)clock.ElapsedMilliseconds;
            if (remaining > 0) stop.Wait(remaining);
            CancelIfRequested();
        }

        void Play(int percent, bool fadeHs)
        {
            int[] values = percent == -1 ? new[] {100, 50, 5, 5, 5, 5} :
                Lamp.Low(percent) ? Enumerable.Repeat(percent, 6).ToArray() : new[] {percent};
            int[] times = percent == -1 ? new[] {0, 400, 800, 1300, 1800, 2300} :
                new[] {0, 500, 1000, 1500, 2000, 2500};
            int[] rgb = values.Select((p, i) => Lamp.Signal(p, Lamp.BlueRed(p, fadeHs), i % 2 == 1)).ToArray();
            for (int i = 0; i < values.Length; i++)
            {
                WaitFor(times[i]);
                Check(clock.ElapsedMilliseconds <= times[i] + 240, "Связь слишком медленная для синхронного показа.");
                permitted = Palette(slot, Enumerable.Repeat(rgb[i], 6).ToArray());
                showing = true;
                lamp.Show(rgb[i], rgb);
                permitted = null;
                confirmed = rgb[i];
                report("show", values[i], confirmed, confirmed == 0 ? "Пауза между вспышками" :
                    "Пример заряда " + values[i] + " % · #" + confirmed.ToString("X6"));
            }
            WaitFor(3080);
        }

        int[] Colors()
        {
            var live = session.DpiColors(slot);
            Check(live != null && live.Length == 6, "Не удалось сверить цвета DPI.");
            return live;
        }

        void Restore(string file)
        {
            SameProfile();
            var live = Colors();
            Check(live.SequenceEqual(original) || live.All(c => c == attempted) || live.All(c => c == confirmed),
                  "Палитра DPI изменена извне. Проверьте цвета и ступень " + start + " в профиле " + slot + ".");
            if (showing)
            {
                permitted = Palette(slot, original);
                try { lamp.Restore(); }
                catch (Exception ex) when (ex is IOException || ex is InvalidOperationException)
                {
                    // A missing acknowledgement can follow a successful restore.
                    // A second pass may clear the journal, but may not write again.
                    if (permitted != null || !Colors().SequenceEqual(original)) throw;
                    lamp.Restore();
                }
                finally { permitted = null; }
            }
            Check(Colors().SequenceEqual(original) && !File.Exists(file), "Не удалось подтвердить возврат цветов DPI.");
            Check(DpiTable().SequenceEqual(table), "Список DPI изменился. Проверьте ступень вручную.");
            SameProfile();
            byte current = Stage();
            if (current == next)
            {
                var q = MouseHardware.Frame(1, 2, 2, slot, start);
                permitted = (byte[])q.Clone();
                byte[] r = null;
                try { r = Exchange(q); }
                catch (IOException) { /* Verify the result below, never repeat a stage command. */ }
                bool ack = r != null && r.Length == 65 && r[0] == 0 && r[1] == 0xa1 && r[3] == 2 &&
                           r[5] == 1 && r[6] == 2;
                Check(ack || Stage() == start, "Нет подтверждения возврата ступени DPI. Проверьте ступень " + start + ".");
            }
            else Check(current == start, "Выбрана другая ступень DPI. Она оставлена без изменений.");
            SameProfile();
            Check(Stage() == start && Colors().SequenceEqual(original), "Не удалось подтвердить исходную ступень и цвета DPI.");
        }
    }
}
