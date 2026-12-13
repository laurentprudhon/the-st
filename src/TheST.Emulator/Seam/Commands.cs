using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using TheST.Emulator.Host;
using TheST.Emulator.Media;
using TheST.Emulator.View;

namespace TheST.Emulator.Seam;

/// <summary>One of the two DB9 sockets, as V1's selectors name it (`design/host-layer.md` §6, ADR 0017 §3.7 amended).</summary>
public enum PortDevice
{
    /// <summary>Nothing plugged in — an empty port answers its registers' idle state.</summary>
    None,

    /// <summary>The mouse. Only port 0 may hold it, and only it makes capture worth anything.</summary>
    Mouse,

    /// <summary>The one pad: its four directions and its first fire button.</summary>
    Joystick
}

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
/// does, it does to the <see cref="MachineHost"/> or to the two sockets below.</para>
///
/// <para><b>One teachable rule: a verb whose mechanism has not landed refuses by name, never pretends.</b>
/// The two disk verbs are #234's; until they land the answer is <c>ok:false</c> with the ticket's number
/// in it, so the page's greyed controls and the log agree with the tree. A verb that silently accepted an
/// input nobody reads would be a seam that lies.</para>
///
/// <para><b>The sockets are session state, not configuration</b> (ADR 0017 §3.7): one machine, one pad,
/// and plugging it somewhere is the same act as reaching behind the machine. There is therefore one pad:
/// <c>port0 joystick</c> and <c>port1 joystick</c> cannot both hold, and the second selection unplugs the
/// first — which is why <see cref="Port0"/> and <see cref="Port1"/> are two faces of one
/// <see cref="Pad"/> value rather than two independent fields.</para>
/// </summary>
public sealed class CommandSet
{
    readonly MachineHost _host;
    readonly ProjectionSource _projections;

    // The refrigerated image: the bytes the next `power on` boots. Mutable since #295 — the page's own
    // selector is what changes it, and the machine is off whenever it does.
    ReadOnlyMemory<byte> _image;

    public CommandSet(
        MachineHost host,
        ProjectionSource projections,
        ReadOnlyMemory<byte> image,
        SpoolStore? spool = null,
        BootImageCatalogue? bootImages = null)
    {
        _host = host;
        _projections = projections;
        _image = image;
        Spool = spool;
        BootImages = bootImages;

        // One wiring point: a shell that hands the set a spool gets the listing as a projection and the
        // two disk verbs together, so a page cannot hold a store the verbs do not write. The images are
        // the same rule twice (#295): the catalogue is the projection's and the verb's one object.
        _projections.Spool = spool;
        _projections.BootImages = bootImages;
    }

    /// <summary>The store the disk verbs act on (#234), or null in a shell with no filesystem.</summary>
    public SpoolStore? Spool { get; }

    /// <summary>The four start-up images (#295), or null in a seam that offers none.</summary>
    public BootImageCatalogue? BootImages { get; }

    /// <summary>The master gain the page's slider sets, 0…100 — applied to the PCM by #233's block (§7).</summary>
    public int Volume { get; private set; } = 100;

    /// <summary>What is plugged into the first socket: the mouse by default, or the pad, or nothing.</summary>
    public PortDevice Port0 { get; private set; } = PortDevice.Mouse;

    /// <summary>What is plugged into the second socket: the pad by default is <i>nothing</i>, per the page's selectors.</summary>
    public PortDevice Port1 { get; private set; } = PortDevice.None;

    /// <summary>Where the one pad is: 0 or 1, or −1 for no pad at all.</summary>
    public int Pad => Port0 == PortDevice.Joystick ? 0 : Port1 == PortDevice.Joystick ? 1 : -1;

    /// <summary>Whether the mouse is plugged in — capture and the pointer's counts apply only while it is (§6).</summary>
    public bool MousePlugged => Port0 == PortDevice.Mouse;

    /// <summary>The twelve names, in the contract's order.</summary>
    public static ImmutableArray<string> Names { get; } =
    [
        "power", "pause", "resume", "reset", "step-instruction", "run-ticks",
        "monitor", "boot-image", "port0", "port1", "volume", "disk-insert", "disk-eject"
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
                // §4: reset is the machine's own `/RESET` input. Since #239 the wire has a host driver
                // (the machine's reset network), so this is a warm reset — the machine stays, its RAM
                // stays, and the guest re-enters at the ROM's vectors. `Restart` is the cold one and
                // belongs to `power`, not here.
                if (!_host.IsPoweredOn)
                {
                    return CommandResult.Refused("reset: the machine is off");
                }

                if (!_host.Reset())
                {
                    return CommandResult.Refused("reset: the machine is paused — resume it first");
                }

                return CommandResult.Done("{\"reset\":\"warm\"}");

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

            case "boot-image":
                return BootImage_(argument);

            case "port0":
                return Port(0, argument);

            case "port1":
                return Port(1, argument);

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
                return DiskInsert(argument);

            case "disk-eject":
                return DiskEject(argument);

            default:
                return CommandResult.Refused($"'{name}' is not one of the seam's commands");
        }
    }

    /// <summary>
    /// <para>Inserts one of the store's entries into a drive (`design/host-layer.md` §9, #234): the
    /// argument is one string, <c>"&lt;drive&gt;:&lt;entry&gt;"</c>, and the entry is named by its content
    /// hash's handle — never a path, because a page never names a host path (ADR 0016).</para>
    ///
    /// <para>The answer is the drive's own <c>drive-views</c> object, so the page needs no second question:
    /// a mount bumps the media version and puts the carriage at track 0 in the same sample the page reads.</para>
    /// </summary>
    CommandResult DiskInsert(string? argument)
    {
        if (Spool is null)
        {
            return CommandResult.Refused("disk-insert: this seam has no store");
        }

        if (!_host.IsPoweredOn)
        {
            return CommandResult.Refused("disk-insert: the machine is off");
        }

        string text = argument ?? "";
        int colon = text.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == text.Length - 1)
        {
            return CommandResult.Refused($"disk-insert: '{text}' is not '<drive>:<entry>'");
        }

        if (!int.TryParse(text[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out int drive)
            || drive is < 0 or > 1)
        {
            return CommandResult.Refused($"disk-insert: '{text[..colon]}' is not a drive (0 or 1)");
        }

        string handle = text[(colon + 1)..];
        SpoolEntry? entry = Spool.Find(handle);
        if (entry is null)
        {
            return CommandResult.Refused($"disk-insert: no entry '{handle}' in the store");
        }

        // One file, one store: two drives over the same file would each flush their own copy of it, and
        // the last one to leave would win. The other drive's eject is one verb away.
        for (int other = 0; other < 2; other++)
        {
            if (other != drive && string.Equals(_host.StorePathOf(other), entry.Path, StringComparison.Ordinal))
            {
                return CommandResult.Refused(
                    $"disk-insert: '{entry.Handle}' is in drive {other} — eject it there first");
            }
        }

        LoadedImage image;
        try
        {
            image = Spool.Open(entry);
        }
        catch (ImageLoadException failure)
        {
            return CommandResult.Refused($"disk-insert: '{entry.Handle}' does not load: {failure.Message}");
        }

        if (!_host.Insert(drive, image))
        {
            return CommandResult.Refused("disk-insert: the machine is off");
        }

        return CommandResult.Done(_projections.DriveViewsJson());
    }

    /// <summary>
    /// Ejects a drive (`design/host-layer.md` §9): the store is synced and flushed before the media is
    /// dropped — a title's last sector is in the spool and nowhere else. The answer is the drive's own
    /// <c>drive-views</c> object.
    /// </summary>
    CommandResult DiskEject(string? argument)
    {
        if (!int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out int drive)
            || drive is < 0 or > 1)
        {
            return CommandResult.Refused($"disk-eject: '{argument}' is not a drive (0 or 1)");
        }

        if (!_host.Eject(drive))
        {
            return CommandResult.Refused("disk-eject: the machine is off");
        }

        return CommandResult.Done(_projections.DriveViewsJson());
    }

    /// <summary>
    /// One socket's selector (§6, ADR 0017 §3.7 amended). Port 0 holds the mouse, the pad or nothing;
    /// port 1 holds the pad or nothing. Plugging the pad into either socket unplugs it from the other,
    /// because there is one pad — and the mouse stays in port 0 unless the pad takes its place.
    /// </summary>
    CommandResult Port(int socket, string? argument)
    {
        PortDevice device = argument switch
        {
            "mouse" when socket == 0 => PortDevice.Mouse,
            "joystick" => PortDevice.Joystick,
            "none" => PortDevice.None,
            _ => (PortDevice)(-1)
        };

        if ((int)device < 0)
        {
            return CommandResult.Refused(socket == 0
                ? $"port0: '{argument}' is not 'mouse', 'joystick' or 'none'"
                : $"port1: '{argument}' is not 'joystick' or 'none'");
        }

        if (socket == 0)
        {
            Port0 = device;
            if (device == PortDevice.Joystick && Port1 == PortDevice.Joystick)
            {
                Port1 = PortDevice.None;
            }
        }
        else
        {
            Port1 = device;
            if (device == PortDevice.Joystick && Port0 == PortDevice.Joystick)
            {
                Port0 = PortDevice.None;
            }
        }

        return CommandResult.Done(
            $"{{\"port0\":{JsonSerializer.Serialize(NameOf(Port0))}," +
            $"\"port1\":{JsonSerializer.Serialize(NameOf(Port1))}," +
            $"\"pad\":{(Pad < 0 ? "null" : Pad.ToString(CultureInfo.InvariantCulture))}}}");
    }

    /// <summary>A socket's device, on the wire and in the log.</summary>
    public static string NameOf(PortDevice device) => device switch
    {
        PortDevice.Mouse => "mouse",
        PortDevice.Joystick => "joystick",
        _ => "none"
    };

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

    /// <summary>
    /// The operating system the next `power on` boots (#295). **A start-up input**, which is the tube's rule
    /// one word further: refused while the machine is on, recorded while it is off, and used by `PowerOn`.
    /// <c>reset</c> is not this verb — a warm reset stays on the bytes the machine booted.
    /// </summary>
    CommandResult BootImage_(string? argument)
    {
        if (BootImages is null)
        {
            return CommandResult.Refused("boot-image: this seam offers no images");
        }

        if (_host.IsPoweredOn)
        {
            return CommandResult.Refused("boot-image: a start-up input — chosen while the machine is off");
        }

        if (!BootImages.Select(argument ?? string.Empty, out string refusal))
        {
            return CommandResult.Refused(refusal);
        }

        BootImage chosen = BootImages.Current!;
        _image = chosen.Bytes!;
        _projections.Describe(chosen);
        return CommandResult.Done(_projections.ImagesJson());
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
        return CommandResult.Done($"{{\"monitor\":{JsonSerializer.Serialize(MachineIdentity.MonitorName(monitor))}," +
                                  $"\"framePeriodMs\":{Math.Round(_host.FramePeriodMs, 4).ToString(CultureInfo.InvariantCulture)}}}");
    }
}
