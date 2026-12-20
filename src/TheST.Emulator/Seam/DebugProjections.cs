using System.Globalization;
using TheST.Emulator.Analysis.ReverseC;
using TheST.Emulator.Debugger;
using TheST.Emulator.Host;
using TheST.Machine;

namespace TheST.Emulator.Seam;

/// <summary>
/// The seam's debugger projections (<c>design/analysis-toolchain.md</c> §8): five pure functions of
/// one machine instant, asked by kind — <c>debug-state</c>, <c>debug-cpu</c>, <c>debug-mem</c>,
/// <c>debug-disk</c>, <c>debug-input</c>.
///
/// <para><b>One teachable rule: a projection never mutates the machine and never reads a clock.</b>
/// Each answers from the live views and the ledgers the host's observer captured at batch
/// boundaries; asking twice at one instant answers the same, and a projection for a machine that is
/// off answers <c>{"power":"off"}</c> rather than inventing registers.</para>
///
/// <para><b>One teachable rule: no <c>TheST.Machine</c> type crosses the seam.</b> Every value here
/// is written from the Emulator's own views (<see cref="CpuView"/>, <see cref="MemoryView"/>,
/// <see cref="DiskView"/>, <see cref="InputView"/>) into JSON through <c>Utf8JsonWriter</c>.</para>
/// </summary>
public sealed partial class ProjectionSource
{
    /// <summary>The last rows of a ledger a projection includes, the newest last.</summary>
    public const int DebugLedgerRows = 16;

    /// <summary>
    /// The reversible C project of the booted operating system, when the shell has one that matches the
    /// image (its <see cref="EmutosProject.SourceSha256"/> equals the ROM's own SHA-256): the
    /// <c>debug-emutos</c> projection resolves a PC through it. Null when no project matches — the
    /// projection answers <c>emutos: null</c> rather than inventing a line.
    /// </summary>
    public EmutosProject? Emutos { get; set; }

    /// <summary>
    /// <c>debug-emutos [addr]</c>: the PC (or an explicit hexadecimal address) resolved into the
    /// reversible C project — the function name, the statement's line in <c>src/statements.c</c>,
    /// the statement's address and text. A PC that is not a placed statement (RAM, data) answers
    /// <c>emutos: null</c>; a malformed argument is a named error; no host path is ever named.
    /// </summary>
    public bool TryDebugEmutosJson(string? argument, out string? value, out string? error)
    {
        value = null;
        error = null;
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            value = Write(writer => writer.WriteString("power", "off"));
            return true;
        }

        uint address = debugger.Cpu.PC;
        if (!string.IsNullOrEmpty(argument))
        {
            if (!CommandSet.TryParseHex(argument, out address))
            {
                error = $"debug-emutos: '{argument}' is not a hexadecimal address";
                return false;
            }
        }

        EmutosStatement? statement = Emutos?.Containing(address);
        value = Write(writer =>
        {
            writer.WriteString("power", "on");
            writer.WriteNumber("address", address);
            writer.WriteBoolean("loaded", Emutos is not null);
            if (statement is null)
            {
                writer.WriteNull("emutos");
                return;
            }

            writer.WriteStartObject("emutos");
            writer.WriteString("function", statement.Function);
            writer.WriteNumber("entry", statement.FunctionEntry);
            writer.WriteNumber("line", statement.Line);
            writer.WriteNumber("address", statement.Address);
            writer.WriteNumber("bytes", statement.Length);
            writer.WriteString("statement", statement.Text);
            writer.WriteEndObject();
        });
        return true;
    }

    /// <summary>`debug-state`: powered, the host pause, the condition pause, where it stopped, the time and the frames.</summary>
    public string DebugStateJson()
    {
        TheST.Machine.Machine? machine = _host.Machine;
        return Write(writer =>
        {
            writer.WriteString("power", machine is null ? "off" : "on");
            writer.WriteBoolean("paused", _host.HostPaused);
            writer.WriteBoolean("conditionPaused", _host.ConditionPaused);
            writer.WriteNumber("machineTime", _host.MachineTime);
            writer.WriteNumber("frames", _host.FramesRun);
            writer.WriteNumber("instructions", _host.Instructions);
            if (_host.ArmedBreak is { } armed)
            {
                writer.WriteString("armed", armed);
            }
            else
            {
                writer.WriteNull("armed");
            }

            if (machine is null)
            {
                writer.WriteNull("pc");
            }
            else
            {
                writer.WriteNumber("pc", machine.View.Cpu.PC);
            }
        });
    }

    /// <summary>`debug-cpu`: the registers, SR and flags, PC, the next instruction (text + words), the stack top.</summary>
    public string DebugCpuJson()
    {
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            return Write(writer => writer.WriteString("power", "off"));
        }

        CpuView cpu = debugger.Cpu;
        DecodedInstruction next = cpu.NextInstruction;
        return Write(writer =>
        {
            writer.WriteString("power", "on");
            writer.WriteNumber("d0", cpu.D0);
            writer.WriteNumber("d1", cpu.D1);
            writer.WriteNumber("d2", cpu.D2);
            writer.WriteNumber("d3", cpu.D3);
            writer.WriteNumber("d4", cpu.D4);
            writer.WriteNumber("d5", cpu.D5);
            writer.WriteNumber("d6", cpu.D6);
            writer.WriteNumber("d7", cpu.D7);
            writer.WriteNumber("a0", cpu.A0);
            writer.WriteNumber("a1", cpu.A1);
            writer.WriteNumber("a2", cpu.A2);
            writer.WriteNumber("a3", cpu.A3);
            writer.WriteNumber("a4", cpu.A4);
            writer.WriteNumber("a5", cpu.A5);
            writer.WriteNumber("a6", cpu.A6);
            writer.WriteNumber("sp", cpu.A7);
            writer.WriteNumber("usp", cpu.USP);
            writer.WriteNumber("ssp", cpu.SSP);
            writer.WriteNumber("pc", cpu.PC);
            writer.WriteNumber("sr", cpu.SR);
            writer.WriteString("flags", cpu.Codes.Text);
            writer.WriteBoolean("supervisor", cpu.Supervisor);
            writer.WriteNumber("interruptMask", cpu.InterruptMask);
            writer.WriteBoolean("stopped", cpu.Stopped);
            writer.WriteBoolean("halted", cpu.Halted);
            writer.WriteNumber("instructions", cpu.Instructions);

            writer.WriteStartObject("next");
            writer.WriteNumber("address", next.Address);
            writer.WriteStartArray("words");
            foreach (ushort word in next.Words)
            {
                writer.WriteStringValue(word.ToString("X4", CultureInfo.InvariantCulture));
            }

            writer.WriteEndArray();
            writer.WriteString("text", next.Text);
            writer.WriteEndObject();

            writer.WriteStartArray("stack");
            foreach (uint value in cpu.Stack(8))
            {
                writer.WriteNumberValue(value);
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>
    /// `debug-mem`: a window around an address — the bytes, the big-endian words and each cell's
    /// history. The argument is <c>&lt;addr&gt;</c> or <c>&lt;addr&gt;:[len]</c> (ram); absent, the
    /// window is 64 bytes at the current PC.
    /// </summary>
    public bool TryDebugMemJson(string? argument, out string? value, out string? error)
    {
        value = null;
        error = null;
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            value = Write(writer => writer.WriteString("power", "off"));
            return true;
        }

        uint address;
        int length = 64;
        if (string.IsNullOrEmpty(argument))
        {
            address = debugger.Cpu.PC & ~1u;
        }
        else
        {
            string text = argument;
            int colon = text.IndexOf(':', StringComparison.Ordinal);
            string addressText = colon < 0 ? text : text[..colon];
            if (!CommandSet.TryParseHex(addressText, out address))
            {
                error = $"debug-mem: '{addressText}' is not a hexadecimal address";
                return false;
            }

            if (colon >= 0)
            {
                string lengthText = text[(colon + 1)..];
                if (!int.TryParse(lengthText, NumberStyles.Integer, CultureInfo.InvariantCulture, out length) ||
                    length < 1 || length > 256)
                {
                    error = $"debug-mem: '{lengthText}' is not a byte count in 1…256";
                    return false;
                }
            }
        }

        if (address + (uint)length > 0x100_0000)
        {
            error = $"debug-mem: '${address:X6}'+{length} is outside the 24-bit address space";
            return false;
        }

        // RAM through the memory view (which carries the cell history); ROM and the rest through the
        // side-effect-free system map, where a cell has no history (setAt −1).
        MemoryView memory = debugger.Memory;
        bool ram = address + (uint)length <= 0x40_0000;
        var bytes = new byte[length];
        for (int index = 0; index < length; index++)
        {
            bytes[index] = ram ? memory.Byte(address + (uint)index) : memory.SystemByte(address + (uint)index);
        }

        value = Write(writer =>
        {
            writer.WriteString("power", "on");
            writer.WriteNumber("address", address);
            writer.WriteNumber("length", length);
            writer.WriteString("bytes", Convert.ToHexString(bytes).ToLowerInvariant());
            writer.WriteStartArray("words");
            for (int index = 0; index + 1 < length; index += 2)
            {
                writer.WriteStringValue((((ushort)bytes[index] << 8) | bytes[index + 1]).ToString("X4", CultureInfo.InvariantCulture));
            }

            writer.WriteEndArray();
            writer.WriteStartArray("cells");
            for (int index = 0; index < length; index++)
            {
                writer.WriteStartObject();
                writer.WriteNumber("address", address + (uint)index);
                if (ram)
                {
                    CellHistory cell = memory.Cell(address + (uint)index);
                    writer.WriteNumber("value", cell.Value);
                    writer.WriteNumber("setAt", cell.SetAt);
                    writer.WriteNumber("previous", cell.Previous);
                    writer.WriteNumber("previousSetAt", cell.PreviousSetAt);
                }
                else
                {
                    writer.WriteNumber("value", bytes[index]);
                    writer.WriteNumber("setAt", -1);
                    writer.WriteNumber("previous", 0);
                    writer.WriteNumber("previousSetAt", -1);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
        return true;
    }

    /// <summary>`debug-disk`: the FDC's registers, the DMA, both drives and the last rows of the sector ledger.</summary>
    public string DebugDiskJson()
    {
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            return Write(writer => writer.WriteString("power", "off"));
        }

        DiskView disk = debugger.Disk;
        FdcState fdc = disk.Fdc;
        DiskState state = disk.State;
        return Write(writer =>
        {
            writer.WriteString("power", "on");
            writer.WriteStartObject("fdc");
            writer.WriteNumber("command", fdc.Command);
            writer.WriteNumber("track", fdc.Track);
            writer.WriteNumber("sector", fdc.Sector);
            writer.WriteNumber("data", fdc.Data);
            writer.WriteNumber("status", fdc.Status);
            writer.WriteBoolean("running", fdc.Running);
            writer.WriteBoolean("interruptRequest", fdc.InterruptRequest);
            writer.WriteBoolean("driveSelected", fdc.DriveSelected);
            writer.WriteBoolean("density", fdc.Density);
            writer.WriteBoolean("motorOn", fdc.MotorOn);
            writer.WriteBoolean("outwards", fdc.Outwards);
            writer.WriteBoolean("writing", fdc.Writing);
            writer.WriteBoolean("rawTrackWrite", fdc.RawTrackWrite);
            writer.WriteNumber("transferBytes", fdc.TransferBytes);
            writer.WriteNumber("transferDataBytes", fdc.TransferDataBytes);
            writer.WriteNumber("commands", fdc.Commands);
            writer.WriteNumber("interrupts", fdc.Interrupts);
            writer.WriteEndObject();

            writer.WriteStartObject("dma");
            writer.WriteNumber("mode", state.Mode);
            writer.WriteNumber("sectorCount", state.SectorCount);
            writer.WriteNumber("bytesInSector", state.BytesInSector);
            writer.WriteNumber("address", state.DmaAddress);
            writer.WriteBoolean("write", state.DmaWrite);
            writer.WriteNumber("selectedDrive", state.SelectedDrive);
            writer.WriteNumber("lastWindow", state.LastWindow);
            writer.WriteBoolean("error", state.DmaError);
            writer.WriteEndObject();

            writer.WriteStartArray("drives");
            WriteDrive(writer, 0, state.Drive0);
            WriteDrive(writer, 1, state.Drive1);
            writer.WriteEndArray();

            var rows = disk.Ledger.Rows;
            writer.WriteNumber("ledgerRows", rows.Length);
            writer.WriteStartArray("ledger");
            int from = Math.Max(0, rows.Length - DebugLedgerRows);
            for (int index = from; index < rows.Length; index++)
            {
                SectorReadRow row = rows[index];
                writer.WriteStartObject();
                writer.WriteNumber("instant", row.Instant);
                writer.WriteNumber("track", row.Track);
                writer.WriteNumber("side", row.Side);
                writer.WriteNumber("sector", row.Sector);
                writer.WriteNumber("dmaAddress", row.DmaAddress);
                writer.WriteNumber("pc", row.Pc);
                writer.WriteNumber("drive", row.Drive);
                writer.WriteNumber("command", row.Command);
                writer.WriteBoolean("multiple", row.Multiple);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    static void WriteDrive(System.Text.Json.Utf8JsonWriter writer, int index, DriveState drive)
    {
        writer.WriteStartObject();
        writer.WriteNumber("index", index);
        writer.WriteBoolean("present", drive.Present);
        writer.WriteBoolean("writeProtected", drive.WriteProtected);
        writer.WriteBoolean("motorOn", drive.MotorOn);
        writer.WriteBoolean("ready", drive.Ready);
        writer.WriteNumber("track", drive.Track);
        writer.WriteNumber("side", drive.Side);
        writer.WriteBoolean("headLoaded", drive.HeadLoaded);
        writer.WriteNumber("bytePosition", drive.BytePosition);
        writer.WriteNumber("trackLength", drive.TrackLength);
        writer.WriteNumber("sectorUnderHead", drive.SectorUnderHead);
        writer.WriteNumber("rotationDegrees", drive.RotationDegrees);
        writer.WriteNumber("rpm", drive.Rpm);
        writer.WriteBoolean("writeGate", drive.WriteGate);
        writer.WriteString("activity", drive.Activity.ToString().ToLowerInvariant());
        writer.WriteEndObject();
    }

    /// <summary>`debug-input`: the last keyboard ACIA bytes with their instants and reading PCs, and the installed vectors.</summary>
    public string DebugInputJson()
    {
        MachineDebugger? debugger = _host.Debugger;
        if (debugger is null)
        {
            return Write(writer => writer.WriteString("power", "off"));
        }

        InputView input = debugger.Input;
        var bytes = input.Bytes;
        var vectors = input.Vectors;
        return Write(writer =>
        {
            writer.WriteString("power", "on");
            writer.WriteStartObject("acia");
            writer.WriteNumber("controlRegister", input.ControlRegister);
            writer.WriteNumber("divisor", input.Divisor);
            writer.WriteBoolean("programmed", input.Programmed);
            writer.WriteNumber("received", input.Received);
            writer.WriteBoolean("receiveFull", input.ReceiveFull);
            writer.WriteBoolean("receiving", input.Receiving);
            writer.WriteBoolean("irqAsserted", input.IrqAsserted);
            writer.WriteBoolean("pending", input.Pending);
            writer.WriteNumber("pendingByte", input.PendingByte);
            writer.WriteNumber("pendingAt", input.PendingAt);
            writer.WriteBoolean("transmitterEmpty", input.TransmitterEmpty);
            writer.WriteEndObject();

            writer.WriteNumber("bytesReceived", bytes.Length);
            writer.WriteStartArray("bytes");
            for (int index = Math.Max(0, bytes.Length - DebugLedgerRows); index < bytes.Length; index++)
            {
                InputByte entry = bytes[index];
                writer.WriteStartObject();
                writer.WriteNumber("receivedAt", entry.ReceivedAt);
                writer.WriteNumber("value", entry.Value);
                if (entry.ReadAt is { } readAt)
                {
                    writer.WriteNumber("readAt", readAt);
                }
                else
                {
                    writer.WriteNull("readAt");
                }

                if (entry.ReadingPc is { } readingPc)
                {
                    writer.WriteNumber("readingPc", readingPc);
                }
                else
                {
                    writer.WriteNull("readingPc");
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteNumber("vectorCount", vectors.Length);
            writer.WriteStartArray("vectors");
            for (int index = Math.Max(0, vectors.Length - DebugLedgerRows); index < vectors.Length; index++)
            {
                VectorInstall install = vectors[index];
                writer.WriteStartObject();
                writer.WriteNumber("instant", install.Instant);
                writer.WriteNumber("address", install.Address);
                writer.WriteNumber("value", install.Value);
                writer.WriteNumber("pc", install.Pc);
                writer.WriteNumber("bytes", install.Bytes);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }
}
