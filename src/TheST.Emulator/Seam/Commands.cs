using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.View;

namespace TheST.Emulator.Seam;

/// <summary>What a command answered: whether it ran, its own JSON value, and why it did not (`design/host-layer.md` §2).</summary>
public readonly record struct CommandResult(bool Ok, string? Value, string? Error)
{
    /// <summary>Ran, with a JSON object of what changed.</summary>
    public static CommandResult Done(string value) => new(true, value, null);

    /// <summary>Refused — the verb exists and its owner has not landed it yet, or the argument is not one it takes.</summary>
    public static CommandResult Refused(string error) => new(false, null, error);

    /// <summary>Ran, and its answer is one object of two members.</summary>
    public static CommandResult Note(string name, object value) =>
        new(true, $"{{\"{name}\":{JsonSerializer.Serialize(value)}}}", null);
}

/// <summary>
/// <para>The seam's command set (`design/host-layer.md` §2): the twelve verbs the page may send, each
/// answered with what it changed. The dispatch is one switch and no state of its own — everything a verb
/// does, it does to the <see cref="MachineHost"/>.</para>
///
/// <para><b>One teachable rule: a verb whose mechanism has not landed refuses by name, never pretends.</b>
/// `port0`/`port1` are #232's and the two disk verbs are #234's; until those land the answer is
/// <c>ok:false</c> with the ticket's number in it, so the page's greyed controls and the log agree with
/// the tree. A verb that silently accepted an input nobody reads would be a seam that lies.</para>
/// </summary>
public sealed class CommandSet
{
    readonly MachineHost _host;
    readonly ProjectionSource _projections;
    readonly ReadOnlyMemory<byte> _image;

    public CommandSet(MachineHost host, ProjectionSource projections, ReadOnlyMemory<byte> image)
    {
        _host = host;
        _projections = projections;
        _image = image;
    }

    /// <summary>The master gain the page's slider sets, 0…100 — applied to the PCM by #233's block (§7).</summary>
    public int Volume { get; private set; } = 100;

    /// <summary>The twelve names, in the contract's order.</summary>
    public static ImmutableArray<string> Names { get; } =
    [
        "power", "pause", "resume", "reset", "step-instruction", "run-ticks",
        "monitor", "port0", "port1", "volume", "disk-insert", "disk-eject"
    ];

    /// <summary>Runs one verb, by the contract's name.</summary>
    public CommandResult Run(string name, string? argument)
    {
        switch (name)
        {
            case "power":
                return Power(argument);

            case "pause":
                _host.Pause();
                return CommandResult.Note("paused", true);

            case "resume":
                _host.Resume();
                return CommandResult.Note("paused", false);

            case "reset":
                // §4: reset is the machine's own `/RESET` input, and the tree has no host driver for it —
                // #101 built the wire and the CPU's instruction is its only writer. V1 restarts the machine
                // and the record names the gap.
                if (!_host.IsPoweredOn)
                {
                    return CommandResult.Refused("reset: the machine is off");
                }

                _host.Restart(_image.Span);
                return CommandResult.Done("{\"reset\":\"restart\"}");

            case "step-instruction":
            {
                if (!_host.IsPoweredOn)
                {
                    return CommandResult.Refused("step-instruction: the machine is off");
                }

                long ticks = _host.StepInstruction();
                return CommandResult.Done(
                    $"{{\"ticks\":{ticks},\"instructions\":{_host.Instructions}}}");
            }

            case "run-ticks":
            {
                if (!_host.IsPoweredOn)
                {
                    return CommandResult.Refused("run-ticks: the machine is off");
                }

                if (!long.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks)
                    || ticks <= 0)
                {
                    return CommandResult.Refused($"run-ticks: '{argument}' is not a positive tick count");
                }

                _host.RunTicks(ticks);
                return CommandResult.Done($"{{\"ticks\":{ticks},\"machineTime\":{_host.MachineTime}}}");
            }

            case "monitor":
                return Monitor(argument);

            case "port0":
            case "port1":
                return CommandResult.Refused($"{name}: #232 owns the pointer and the sticks' ports");

            case "volume":
            {
                if (!int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out int gain)
                    || gain < 0 || gain > 100)
                {
                    return CommandResult.Refused($"volume: '{argument}' is not 0…100");
                }

                Volume = gain;
                return CommandResult.Done($"{{\"volume\":{gain},\"applied\":\"#233\"}}");
            }

            case "disk-insert":
            case "disk-eject":
                return CommandResult.Refused($"{name}: #234 owns the spool and the drives");

            default:
                return CommandResult.Refused($"'{name}' is not one of the seam's commands");
        }
    }

    CommandResult Power(string? argument)
    {
        switch (argument)
        {
            case "on":
                if (_host.IsPoweredOn)
                {
                    return CommandResult.Refused("power: the machine is already on");
                }

                _host.PowerOn(_image.Span, _host.Monitor);
                return CommandResult.Done("{\"power\":\"on\"}");

            case "off":
                if (!_host.IsPoweredOn)
                {
                    return CommandResult.Refused("power: the machine is already off");
                }

                _host.PowerOff();
                return CommandResult.Done("{\"power\":\"off\"}");

            default:
                return CommandResult.Refused($"power: '{argument}' is neither 'on' nor 'off'");
        }
    }

    CommandResult Monitor(string? argument)
    {
        FrameMonitor monitor = argument switch
        {
            "colour" or "color" => FrameMonitor.Colour,
            "mono" => FrameMonitor.Mono,
            _ => (FrameMonitor)(-1)
        };

        if ((int)monitor < 0)
        {
            return CommandResult.Refused($"monitor: '{argument}' is neither 'colour' nor 'mono'");
        }

        _host.SetMonitor(monitor, _image.Span);
        _projections.LastFrameMs = null;
        return CommandResult.Done($"{{{Quoted("monitor", MachineIdentity.MonitorName(monitor))}," +
                                  $"\"framePeriodMs\":{Math.Round(_host.FramePeriodMs, 4).ToString(CultureInfo.InvariantCulture)}}}");
    }

    static string Quoted(string name, string value) =>
        $"{JsonSerializer.Serialize(name)}:{JsonSerializer.Serialize(value)}";
}
