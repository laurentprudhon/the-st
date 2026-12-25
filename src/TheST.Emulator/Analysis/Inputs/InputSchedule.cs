using System.Globalization;
using TheST.Machine.Chips;

namespace TheST.Emulator.Analysis.Inputs;

/// <summary>What one raw IKBD injection posts: a keyboard matrix cell or a stick port's record.</summary>
public enum RawInjectionKind
{
    /// <summary>A keyboard matrix cell closed at its make and opened at its break (<c>Controllers.Press</c>/<c>Release</c>).</summary>
    Scancode,

    /// <summary>A stick port's four switches and trigger (<c>Controllers.Stick</c>) — the record the IKBD sends.</summary>
    Stick,
}

/// <summary>
/// One raw IKBD injection on the machine's frame clock: a scancode (its make cell, closed at
/// <see cref="DownFrame"/> and opened at <see cref="UpFrame"/>) or a stick record (a port plus the
/// record byte <see cref="Value"/> — bit 0 up, bit 1 down, bit 2 left, bit 3 right, bit 7 trigger —
/// held from <see cref="DownFrame"/> and released to all-false at <see cref="UpFrame"/>).
/// The grammar is the CLI's: <c>MAKE:DOWN:UP</c> and <c>PORT:LEVELS:DOWN:UP</c>; the byte fields
/// are hex (<c>0x</c>, <c>$</c> or bare) and the frames decimal. Every refusal names its field.
/// </summary>
public sealed record RawInjection(RawInjectionKind Kind, byte Value, int Port, int DownFrame, int UpFrame)
{
    /// <summary>The instant the injection goes down: <c>DownFrame x Ticks.Frame</c>.</summary>
    public long DownInstant(long frameTicks) => DownFrame * frameTicks;

    /// <summary>The instant the injection is released: <c>UpFrame x Ticks.Frame</c>.</summary>
    public long UpInstant(long frameTicks) => UpFrame * frameTicks;

    /// <summary>Parse <c>MAKE:DOWN:UP</c> — a make byte <c>0x00..0x7F</c> and two frames inside <c>[0, frames)</c>.</summary>
    public static RawInjection ParseScancode(string text, int frames)
    {
        string[] fields = Fields(text, "scancode", 3);
        byte make = HexByte(fields[0], "scancode make");
        if (make > 0x7F)
        {
            throw new ArgumentException(
                $"--scancode make 0x{make.ToString("X2", CultureInfo.InvariantCulture)} is above 0x7F: bit 7 is the break, which the release posts");
        }

        int down = FrameInt(fields[1], "scancode down", text, frames);
        int up = FrameInt(fields[2], "scancode up", text, frames);
        if (down >= up)
        {
            throw new ArgumentException($"--scancode '{text}' has down frame {down} not below its up frame {up}");
        }

        return new RawInjection(RawInjectionKind.Scancode, make, -1, down, up);
    }

    /// <summary>Parse <c>PORT:LEVELS:DOWN:UP</c> — port 0 or 1, the record byte <c>0x00..0xFF</c> and two frames inside <c>[0, frames)</c>.</summary>
    public static RawInjection ParseStick(string text, int frames)
    {
        string[] fields = Fields(text, "stick", 4);
        if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int port))
        {
            throw new ArgumentException($"--stick port '{fields[0]}' is not a decimal port number");
        }

        if (port is < 0 or > 1)
        {
            throw new ArgumentException($"--stick port {port} is outside 0..1: the IKBD carries two ports");
        }

        byte levels = HexByte(fields[1], "stick levels");
        if ((levels & 0x70) != 0)
        {
            throw new ArgumentException(
                $"--stick levels 0x{levels.ToString("X2", CultureInfo.InvariantCulture)} sets bits 4-6: the record carries bits 0-3 (up, down, left, right) and bit 7 (trigger)");
        }

        int down = FrameInt(fields[2], "stick down", text, frames);
        int up = FrameInt(fields[3], "stick up", text, frames);
        if (down >= up)
        {
            throw new ArgumentException($"--stick '{text}' has down frame {down} not below its up frame {up}");
        }

        return new RawInjection(RawInjectionKind.Stick, levels, port, down, up);
    }

    /// <summary>
    /// Post one end of the injection through the machine's own raw path at <paramref name="instant"/>:
    /// a scancode closes (<c>Controllers.Press</c>) or opens (<c>Controllers.Release</c>) its matrix
    /// cell; a stick offers its four levels and trigger (<c>Controllers.Stick</c>) or releases them
    /// all. No resolver and no character path is involved.
    /// </summary>
    public void Post(Controllers controllers, long instant, bool down)
    {
        ArgumentNullException.ThrowIfNull(controllers);

        if (Kind == RawInjectionKind.Scancode)
        {
            if (down)
            {
                controllers.Press(Value, instant);
            }
            else
            {
                controllers.Release(Value, instant);
            }

            return;
        }

        if (down)
        {
            controllers.Stick(
                Port,
                (Value & Controllers.Up) != 0,
                (Value & Controllers.Down) != 0,
                (Value & Controllers.Left) != 0,
                (Value & Controllers.Right) != 0,
                (Value & Controllers.Trigger) != 0,
                instant);
        }
        else
        {
            controllers.Stick(Port, false, false, false, false, false, instant);
        }
    }

    static string[] Fields(string text, string option, int count)
    {
        string[] fields = text.Split(':');
        if (fields.Length != count || Array.Exists(fields, field => field.Length == 0))
        {
            throw new ArgumentException(
                $"--{option} '{text}' is not {(option == "scancode" ? "MAKE:DOWN:UP" : "PORT:LEVELS:DOWN:UP")}");
        }

        return fields;
    }

    static byte HexByte(string text, string field)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        if (!byte.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte value))
        {
            throw new ArgumentException($"{field} '{text}' is not a hexadecimal byte");
        }

        return value;
    }

    static int FrameInt(string text, string field, string optionText, int frames)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int frame))
        {
            throw new ArgumentException($"{field} '{text}' is not a decimal frame number");
        }

        if (frame < 0 || frame >= frames)
        {
            throw new ArgumentException($"{field} {frame} of '{optionText}' is outside [0, {frames}): --frames is {frames}");
        }

        return frame;
    }
}
