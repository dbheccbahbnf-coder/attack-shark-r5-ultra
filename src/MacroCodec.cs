using System;
using System.Collections;
using System.Collections.Generic;
using Step = System.Collections.Generic.Dictionary<string, object>;

// DriverCore 2.0.7.9 macro stream, without the separate ID, binding or transport header.
// This class only translates data. It neither records nor synthesizes input.
public static class MacroCodec
{
    // Editor limits per pass. These are not estimates of available mouse memory.
    public const int MaxSteps = 256;
    public const int MaxDelayMs = 60000;
    public const int MaxDurationMs = 60000;
    public const int MaxBytes = MaxSteps * 3;

    const byte Mouse = 0x01, KeyDown = 0x02, KeyUp = 0x03;
    const byte ModDown = 0x09, ModUp = 0x0A, Wheel = 0x10;
    const byte Wait8 = 0x20, Wait16 = 0x21;

    static void Require(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    static bool RegularKey(int usage)
    {
        return (usage >= 4 && usage <= 49) || (usage >= 51 && usage <= 99);
    }

    static void Action(List<byte> stream, byte op, int value)
    {
        stream.Add(op);
        stream.Add(checked((byte)value));
    }

    public static byte[] Encode(object steps)
    {
        IList list = steps as IList;
        Require(list != null && list.Count > 0 && list.Count <= MaxSteps,
            "В макросе должно быть от 1 до 256 шагов.");
        var stream = new List<byte>(list.Count * 2);
        var keys = new HashSet<int>();
        int mouse = 0, held = 0, duration = 0;
        bool action = false;
        for (int i = 0; i < list.Count; i++)
        {
            Step item = list[i] as Step;
            string at = "Шаг " + (i + 1) + ". ";
            Require(item != null && item.ContainsKey("kind") && item.ContainsKey("code") &&
                    item["kind"] is string && item["code"] is int, at + "Неверный формат команды.");
            string kind = (string)item["kind"];
            int code = (int)item["code"];
            object value;
            bool hasDown = item.TryGetValue("down", out value);
            Require(item.Count == (hasDown ? 3 : 2), at + "В команде есть лишние поля.");
            Require(hasDown ? value is bool : (kind == "delay" || kind == "wheel"),
                at + "Укажите нажатие или отпускание.");
            bool down = hasDown && (bool)value;
            switch (kind)
            {
                case "key":
                    bool modifier = code >= 224 && code <= 231;
                    Require(modifier || RegularKey(code), at + "Код клавиши не поддерживается.");
                    Require(down ? keys.Add(code) : keys.Remove(code),
                        at + (down ? "Клавиша уже нажата." : "Клавиша не была нажата."));
                    if (modifier)
                        Action(stream, down ? ModDown : ModUp, 1 << (code - 224));
                    else
                    {
                        held += down ? 1 : -1;
                        Require(held <= 6, at + "Одновременно можно нажать до 6 клавиш без учёта модификаторов.");
                        Action(stream, down ? KeyDown : KeyUp, code);
                    }
                    action = true;
                    break;
                case "mouse":
                    // The release opcode carries no button ID. Never overlap mouse presses.
                    Require(code >= 1 && code <= 5, at + "Выберите кнопку мыши от 1 до 5.");
                    Require(down ? mouse == 0 : mouse == code,
                        at + (down ? "Отпустите предыдущую кнопку мыши." : "Эта кнопка мыши не нажата."));
                    mouse = down ? code : 0;
                    Action(stream, Mouse, mouse);
                    action = true;
                    break;
                case "wheel":
                    Require(!down && (code == 1 || code == -1), at + "Укажите одно деление вверх или вниз.");
                    Action(stream, Wheel, code == 1 ? 1 : 255);
                    action = true;
                    break;
                case "delay":
                    Require(!down && code > 0 && code <= MaxDelayMs, at + "Пауза должна быть от 1 до 60 000 мс.");
                    duration += code;
                    Require(duration <= MaxDurationMs, "Сумма пауз за один проход не должна превышать 60 секунд.");
                    if (code <= 255) Action(stream, Wait8, code);
                    else
                    {
                        Action(stream, Wait16, code >> 8);
                        stream.Add((byte)(code & 255));
                    }
                    break;
                default: throw new InvalidOperationException(at + "Неизвестный тип команды.");
            }
        }
        Require(action, "Добавьте действие с клавиатурой, кнопкой мыши или колесом.");
        Require(keys.Count == 0 && mouse == 0, "В конце макроса отпустите все клавиши и кнопки мыши.");
        return stream.ToArray();
    }

    public static object[] Decode(byte[] data)
    {
        Require(data != null && data.Length >= 2 && data.Length <= MaxBytes,
            "Размер макроса не поддерживается редактором.");
        var steps = new List<object>(data.Length / 2);
        int mouse = 0;
        for (int pos = 0; pos < data.Length; )
        {
            Require(steps.Count < MaxSteps, "Редактор поддерживает не более 256 шагов.");
            Require(data.Length - pos >= 2, "Оборванная команда макроса.");
            byte op = data[pos++];
            int code = data[pos++];
            bool down = false;
            string kind;
            switch (op)
            {
                case Mouse:
                    kind = "mouse";
                    down = code != 0;
                    if (down) mouse = code;
                    else { code = mouse; mouse = 0; }
                    break;
                case KeyDown: case KeyUp:
                    kind = "key";
                    down = op == KeyDown;
                    Require(RegularKey(code), "Неизвестная клавиша в макросе.");
                    break;
                case ModDown: case ModUp:
                    kind = "key";
                    down = op == ModDown;
                    Require(code != 0 && (code & (code - 1)) == 0, "Неизвестная маска модификатора.");
                    int mask = code;
                    code = 224;
                    while (mask > 1) { code++; mask >>= 1; }
                    break;
                case Wheel:
                    kind = "wheel";
                    if (code == 255) code = -1;
                    break;
                case Wait8: case Wait16:
                    kind = "delay";
                    if (op == Wait16)
                    {
                        Require(pos < data.Length && code != 0, "Некорректная длинная пауза.");
                        code = (code << 8) | data[pos++];
                    }
                    break;
                default: throw new InvalidOperationException("Макрос содержит неподдерживаемую команду.");
            }
            steps.Add(new Step { { "kind", kind }, { "code", code }, { "down", down } });
        }
        // Validate the same balanced state machine for native data and editor input.
        // Unknown/ambiguous streams must never be silently rewritten or partially imported.
        object[] result = steps.ToArray();
        Encode(result);
        return result;
    }
}
