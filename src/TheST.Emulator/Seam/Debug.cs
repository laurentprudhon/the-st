using System.Buffers;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using TheST.Emulator.Debugger;
using TheST.Emulator.Host;
using TheST.Machine;

namespace TheST.Emulator.Seam;

/// <summary>
/// The seam's debug verbs (#431, <c>design/analysis-toolchain.md</c> §8): five commands in the
/// existing command form, each a request of the same shape as <c>pause</c> or <c>run-ticks</c>
/// and each refusal a named error in the envelope, never a thrown exception across the seam.
///
/// <para><b>One teachable rule: a condition pause and the host pause are two states.</b>
/// <c>debug-break</c> arms an engine condition (the machine's own <c>Breaks</c> catalogue) that
/// holds the engine at a batch boundary (<see cref="MachineHost.ConditionPaused"/>);
/// <c>pause</c>/<c>resume</c> are the host loop's (<see cref="MachineHost.HostPaused"/>).
/// <c>resume</c> releases both; <c>debug-break-clear</c> drops the condition and its pause.</para>
///
/// <para><b>One teachable rule: a poke is a host write while the machine is stopped</b>
/// (<c>design/system-control-unit.md</c> §2) — accepted between two batches only, so it carries no
/// record and no instant; while the machine runs the answer is a refusal naming the reason.</para>
/// </summary>
public sealed partial class CommandSet
{
    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // =========================================================================================
    // debug-break / debug-break-clear
    // =========================================================================================

    /// <summary>
    /// <c>debug-break &lt;descriptor&gt;</c> — the closed set <c>time:&lt;instant&gt;</c>,
    /// <c>chip:&lt;i&gt;:&lt;n&gt;</c>, <c>pc:&lt;addr&gt;</c>, <c>mem:&lt;addr&gt;</c>,
    /// <c>record:&lt;wire&gt;</c>; answers the paused state and the instant.
    /// </summary>
    CommandResult DebugBreak(string? argument)
    {
        TheST.Machine.Machine? machine = _host.Machine;
        if (machine is null)
        {
            return CommandResult.Refused("debug-break: the machine is off");
        }

        string text = argument ?? "";
        if (!TryParseBreakDescriptor(machine, text, out BreakCondition? condition, out string? refusal))
        {
            return CommandResult.Refused(refusal!);
        }

        _host.ArmBreak(condition!, text);
        return CommandResult.Done(Json(writer =>
        {
            writer.WriteString("armed", text);
            WriteDebugState(writer);
        }));
    }

    /// <summary><c>debug-break-clear</c> — drops the armed condition and its pause; answers the paused state.</summary>
    CommandResult DebugBreakClear()
    {
        _host.ClearBreak();
        return CommandResult.Done(Json(writer =>
        {
            writer.WriteNull("armed");
            WriteDebugState(writer);
        }));
    }

    void WriteDebugState(Utf8JsonWriter writer)
    {
        TheST.Machine.Machine? machine = _host.Machine;
        writer.WriteBoolean("powered", machine is not null);
        writer.WriteBoolean("paused", _host.HostPaused);
        writer.WriteBoolean("conditionPaused", _host.ConditionPaused);
        writer.WriteNumber("machineTime", _host.MachineTime);
        writer.WriteNumber("frames", _host.FramesRun);
        writer.WriteNumber("instructions", _host.Instructions);
    }

    /// <summary>
    /// The closed set of break descriptors. Each names one <see cref="Breaks"/> factory; a descriptor
    /// outside it, or one whose argument is malformed or out of range, is refused with its reason.
    /// </summary>
    internal static bool TryParseBreakDescriptor(
        TheST.Machine.Machine machine, string text, out BreakCondition? condition, out string? refusal)
    {
        condition = null;
        refusal = null;
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        string kind = colon < 0 ? text : text[..colon];
        string value = colon < 0 ? "" : text[(colon + 1)..];
        switch (kind)
        {
            case "time":
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long instant) || instant < 0)
                {
                    refusal = $"debug-break: 'time:{value}' is not a non-negative instant (decimal machine ticks)";
                    return false;
                }

                condition = Breaks.AtTime(instant);
                return true;

            case "chip":
            {
                string[] parts = value.Split(':');
                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int chip) ||
                    !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long steps) ||
                    steps <= 0)
                {
                    refusal = $"debug-break: 'chip:{value}' is not 'chip:<index>:<steps>' with positive steps";
                    return false;
                }

                if (chip < 0 || chip >= machine.Engine.Chips.Count)
                {
                    refusal = $"debug-break: chip {chip} is not one of the machine's {machine.Engine.Chips.Count} chips (0…{machine.Engine.Chips.Count - 1})";
                    return false;
                }

                condition = Breaks.ChipRuns(machine, chip, steps);
                return true;
            }

            case "pc":
                if (!TryParseHex(value, out uint pc))
                {
                    refusal = $"debug-break: 'pc:{value}' is not a hexadecimal address";
                    return false;
                }

                condition = Breaks.AtPc(pc);
                return true;

            case "mem":
                if (!TryParseHex(value, out uint address))
                {
                    refusal = $"debug-break: 'mem:{value}' is not a hexadecimal address";
                    return false;
                }

                if (address >= 0x40_0000)
                {
                    refusal = $"debug-break: 'mem:{value}' is outside the RAM window $000000–$3FFFFF";
                    return false;
                }

                condition = Breaks.MemoryChanges(machine, address, 1);
                return true;

            case "record":
            {
                Channel? channel = ResolveChannel(value);
                if (channel is null)
                {
                    refusal = $"debug-break: 'record:{value}' is not a wire or channel of the machine";
                    return false;
                }

                condition = Breaks.Record(machine, channel.Value);
                return true;
            }

            default:
                refusal = $"debug-break: '{text}' is not one of time:<instant>, chip:<i>:<n>, pc:<addr>, mem:<addr>, record:<wire>";
                return false;
        }
    }

    /// <summary>A wire or internal channel by its own name (or its catalogue field's name), case-insensitive.</summary>
    static Channel? ResolveChannel(string name)
    {
        if (name.Length == 0)
        {
            return null;
        }

        foreach (Type type in new[] { typeof(Wires), typeof(Channels) })
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.FieldType != typeof(Channel) || field.GetValue(null) is not Channel channel)
                {
                    continue;
                }

                if (string.Equals(channel.Name, name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return channel;
                }
            }
        }

        return null;
    }

    // =========================================================================================
    // debug-mem / debug-poke / debug-disasm
    // =========================================================================================

    /// <summary><c>debug-mem &lt;addr&gt;:&lt;len&gt;</c> — the bytes and each cell's history.</summary>
    CommandResult DebugMem(string? argument)
    {
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            return CommandResult.Refused("debug-mem: the machine is off");
        }

        if (!TryParseRange(argument, 1, 256, out uint address, out int length, out string? refusal))
        {
            return CommandResult.Refused($"debug-mem: {refusal}");
        }

        if (address + (uint)length > 0x40_0000)
        {
            return CommandResult.Refused($"debug-mem: '${address:X6}'+{length} is outside the RAM window $000000–$3FFFFF");
        }

        MemoryView memory = debugger.Memory;
        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
        {
            bytes[index] = memory.Byte(address + (uint)index);
        }

        return CommandResult.Done(Json(writer =>
        {
            writer.WriteNumber("address", address);
            writer.WriteNumber("length", length);
            writer.WriteString("bytes", Convert.ToHexString(bytes).ToLowerInvariant());
            writer.WriteStartArray("cells");
            for (int index = 0; index < length; index++)
            {
                CellHistory cell = memory.Cell(address + (uint)index);
                writer.WriteStartObject();
                writer.WriteNumber("address", cell.Address);
                writer.WriteNumber("value", cell.Value);
                writer.WriteNumber("setAt", cell.SetAt);
                writer.WriteNumber("previous", cell.Previous);
                writer.WriteNumber("previousSetAt", cell.PreviousSetAt);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }));
    }

    /// <summary>
    /// <c>debug-poke &lt;addr&gt;:&lt;hexbytes&gt;</c> — the settled host write of
    /// <c>design/system-control-unit.md</c> §2: accepted only while the machine is stopped (the host
    /// pause or a condition pause), refused with the reason while it runs.
    /// </summary>
    CommandResult DebugPoke(string? argument)
    {
        TheST.Machine.Machine? machine = _host.Machine;
        if (machine is null)
        {
            return CommandResult.Refused("debug-poke: the machine is off");
        }

        if (!_host.HostPaused && !_host.ConditionPaused)
        {
            return CommandResult.Refused("debug-poke: the machine is running — pause it or set a break first");
        }

        string text = argument ?? "";
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == text.Length - 1 || !TryParseHex(text[..colon], out uint address))
        {
            return CommandResult.Refused($"debug-poke: '{text}' is not '<addr>:<hexbytes>'");
        }

        string hex = text[(colon + 1)..];
        byte[] bytes;
        try
        {
            bytes = Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            return CommandResult.Refused($"debug-poke: '{hex}' is not an even run of hexadecimal digits");
        }

        if (bytes.Length == 0)
        {
            return CommandResult.Refused("debug-poke: no bytes to write");
        }

        if (address >= 0x10_0000 || address + (uint)bytes.Length > 0x10_0000)
        {
            return CommandResult.Refused($"debug-poke: '${address:X6}'+{bytes.Length} is outside the machine's RAM");
        }

        machine.PokeBytes(address, bytes);
        return CommandResult.Done(Json(writer =>
        {
            writer.WriteNumber("address", address);
            writer.WriteNumber("length", bytes.Length);
            writer.WriteString("bytes", Convert.ToHexString(bytes).ToLowerInvariant());
        }));
    }

    /// <summary><c>debug-disasm &lt;addr&gt;:&lt;count&gt;</c> — the next instructions' text, addresses and words.</summary>
    CommandResult DebugDisasm(string? argument)
    {
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            return CommandResult.Refused("debug-disasm: the machine is off");
        }

        if (!TryParseRange(argument, 1, 256, out uint address, out int count, out string? refusal))
        {
            return CommandResult.Refused($"debug-disasm: {refusal}");
        }

        MachineView view = _host.Machine!.View;
        var rows = new List<DecodedInstruction>();
        uint at = address;
        for (int index = 0; index < count; index++)
        {
            DecodedInstruction decoded = InstructionText.Format(view, at);
            rows.Add(decoded);
            int length = decoded.Words.Length * 2;
            if (length <= 0)
            {
                break;
            }

            at = unchecked(at + (uint)length);
        }

        return CommandResult.Done(Json(writer =>
        {
            writer.WriteNumber("address", address);
            writer.WriteNumber("count", rows.Count);
            writer.WriteStartArray("instructions");
            foreach (DecodedInstruction row in rows)
            {
                writer.WriteStartObject();
                writer.WriteNumber("address", row.Address);
                writer.WriteStartArray("words");
                foreach (ushort word in row.Words)
                {
                    writer.WriteStringValue(word.ToString("X4", CultureInfo.InvariantCulture));
                }

                writer.WriteEndArray();
                writer.WriteString("text", row.Text);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }));
    }

    // =========================================================================================
    // parsing helpers
    // =========================================================================================

    /// <summary>Parse <c>&lt;hexaddr&gt;:&lt;decimal len&gt;</c> with the length bound to [1, maxLength].</summary>
    internal static bool TryParseRange(string? text, int maxLength, int maxAllowed, out uint address, out int length, out string? refusal)
    {
        address = 0;
        length = 0;
        refusal = null;
        string value = text ?? "";
        int colon = value.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == value.Length - 1)
        {
            refusal = $"'{value}' is not '<addr>:<len>'";
            return false;
        }

        if (!TryParseHex(value[..colon], out address))
        {
            refusal = $"'{value[..colon]}' is not a hexadecimal address";
            return false;
        }

        if (!int.TryParse(value[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out length) ||
            length < 1 || length > maxAllowed)
        {
            refusal = $"'{value[(colon + 1)..]}' is not a count in 1…{maxAllowed}";
            return false;
        }

        _ = maxLength;
        return true;
    }

    /// <summary>A hexadecimal address with or without <c>0x</c> or <c>$</c>.</summary>
    internal static bool TryParseHex(string text, out uint value)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..]
            : text.StartsWith('$') ? text[1..]
            : text;
        value = 0;
        return digits.Length > 0 && digits.Length <= 8 &&
               uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>One deterministic JSON object: explicit member order, invariant formats, no host facts.</summary>
    internal static string Json(Action<Utf8JsonWriter> body)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Utf8.GetString(buffer.WrittenSpan);
    }
}
