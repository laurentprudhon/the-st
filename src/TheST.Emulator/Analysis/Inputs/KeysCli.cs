using System.Globalization;
using TheST.Emulator.Analysis.Inputs;
using TheST.Emulator.Debugger;
using TheST.Emulator.Input;
using TheST.Emulator.Media;
using TheST.Machine;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // keys — the input map: the keyboard ACIA ledger with its reading PCs, vector installs and
    // deterministic injection through the host's existing input path (#430 S5 A4); with
    // --floppy it mounts a disk image in drive 0 before Start, and the raw schedule posts
    // scancodes and stick records on the frame clock (#490, the S4 input instrument)
    // =========================================================================================

    static JsonOut KeysVerb(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("keys needs a ROM image: keys <rom> [--floppy <image>] [--frames N] [--type <text> --type-frame F --layouts <file> --layout <id>|--image <name>] [--scancode MAKE:DOWN:UP]... [--stick PORT:LEVELS:DOWN:UP]...");
        }

        string romPath = arguments[0];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        var rawArguments = new List<(string Name, string Text)>();
        for (int index = 1; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal) || index + 1 >= arguments.Count)
            {
                throw new ArgumentException($"keys argument '{argument}' needs a --name value");
            }

            string name = argument[2..];
            if (name is "scancode" or "stick")
            {
                // Repeatable, kept in argument order: the raw schedule the machine posts frame by frame.
                rawArguments.Add((name, arguments[++index]));
                continue;
            }

            if (name is not ("frames" or "type" or "type-frame" or "layouts" or "layout" or "image" or "floppy"))
            {
                throw new ArgumentException($"unknown keys option '--{name}'");
            }

            options[name] = arguments[++index];
        }

        int frames = KeyInt(options, "frames", 100);
        if (frames <= 0)
        {
            throw new ArgumentException($"--frames must be positive: {frames}");
        }

        long frameTicks = TheST.Machine.Ticks.Frame;
        long endInstant = frames * frameTicks;

        var raw = new List<RawInjection>(rawArguments.Count);
        foreach ((string rawName, string rawText) in rawArguments)
        {
            raw.Add(rawName == "scancode" ? RawInjection.ParseScancode(rawText, frames) : RawInjection.ParseStick(rawText, frames));
        }

        KeyResolver? resolver = null;
        var planned = new List<(InjectedKey Key, int Index)>();
        int typeFrame = 0;
        if (options.TryGetValue("type", out string? text))
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("--type needs a character to type");
            }

            typeFrame = KeyInt(options, "type-frame", Math.Max(1, frames / 2));
            string layoutsPath = options.TryGetValue("layouts", out string? layoutsOption)
                ? layoutsOption
                : "research/keyboard-layouts.json";
            if (!File.Exists(layoutsPath))
            {
                throw new FileNotFoundException($"no keyboard layouts at {layoutsPath}; pass --layouts <file>");
            }

            KeyboardLayouts tables = KeyboardLayouts.Load(layoutsPath);
            KeyboardLayout layout;
            if (options.TryGetValue("layout", out string? layoutId))
            {
                layout = tables.Layout(layoutId);
            }
            else if (options.TryGetValue("image", out string? imageName))
            {
                layout = tables.LayoutOf(imageName);
            }
            else
            {
                throw new ArgumentException("--type needs --layout <id> or --image <name> to pick the image's own table");
            }

            resolver = new KeyResolver(tables, layout.Id);

            int index = 0;
            for (int position = 0; position < text.Length;)
            {
                int character = char.ConvertToUtf32(text, position);
                position += char.IsSurrogatePair(text, position) ? 2 : 1;
                InjectedKey key = KeyInjection.Resolve(resolver, character);
                planned.Add((key, index));
                index++;
            }

            if (planned.Count > 0 && typeFrame + (planned.Count * 2) > frames)
            {
                throw new ArgumentException($"--type '{text}' typed from frame {typeFrame} needs at least {typeFrame + (planned.Count * 2)} frames; --frames is {frames}");
            }
        }

        var machine = new TheST.Machine.Machine(TheST.Machine.Monitor.Colour);
        machine.LoadRom(File.ReadAllBytes(romPath));
        if (options.TryGetValue("floppy", out string? floppyPath))
        {
            // The mount ReplayProbe makes: the image in drive 0 before the machine starts.
            if (!File.Exists(floppyPath))
            {
                throw new FileNotFoundException($"no floppy image at {floppyPath}");
            }

            LoadedImage mounted = DiskImageLoader.Open(floppyPath);
            machine.Disk.Drive(0).Insert(mounted.Media, 0);
        }

        machine.Start();
        var debugger = new MachineDebugger(machine.Engine, machine.View);

        // The schedule: each typed character's down/up pair (two frames apart from typeFrame) and
        // each raw injection's down/up pair, ordered by instant with the argument order breaking a
        // tie; every end is posted at its own frame — the resolver's bytes for --type, the
        // controllers' own Press/Release and Stick for the raw schedule.
        var events = new List<ScheduledEvent>();
        for (int index = 0; index < planned.Count; index++)
        {
            events.Add(new ScheduledEvent((typeFrame + (index * 2)) * frameTicks, events.Count, ScheduledKind.TypeDown, index));
            events.Add(new ScheduledEvent((typeFrame + (index * 2) + 1) * frameTicks, events.Count, ScheduledKind.TypeUp, index));
        }

        for (int index = 0; index < raw.Count; index++)
        {
            RawInjection injection = raw[index];
            events.Add(new ScheduledEvent(injection.DownInstant(frameTicks), events.Count, ScheduledKind.RawDown, index));
            events.Add(new ScheduledEvent(injection.UpInstant(frameTicks), events.Count, ScheduledKind.RawUp, index));
        }

        events.Sort((left, right) => left.Instant != right.Instant
            ? left.Instant.CompareTo(right.Instant)
            : left.Order.CompareTo(right.Order));

        var downBytes = new int[planned.Count];
        var upBytes = new int[planned.Count];
        foreach (ScheduledEvent scheduled in events)
        {
            debugger.RunTo(scheduled.Instant);
            switch (scheduled.Kind)
            {
                case ScheduledKind.TypeDown:
                case ScheduledKind.TypeUp:
                    if (resolver is null)
                    {
                        throw new InvalidOperationException("the typing schedule needs a resolved key");
                    }

                    InjectedKey key = planned[scheduled.Index].Key;
                    var stroke = new KeyStroke(key.Character, KeyBlock.Main, key.Character, HeldModifiers.None);
                    if (scheduled.Kind == ScheduledKind.TypeDown)
                    {
                        downBytes[scheduled.Index] = KeyInjection.Post(resolver, machine.Controllers, stroke, scheduled.Instant, down: true);
                    }
                    else
                    {
                        upBytes[scheduled.Index] = KeyInjection.Post(resolver, machine.Controllers, stroke, scheduled.Instant, down: false);
                    }

                    break;

                case ScheduledKind.RawDown:
                    raw[scheduled.Index].Post(machine.Controllers, scheduled.Instant, down: true);
                    break;

                case ScheduledKind.RawUp:
                    raw[scheduled.Index].Post(machine.Controllers, scheduled.Instant, down: false);
                    break;
            }
        }

        debugger.RunTo(endInstant);

        InputKeyMap map = InputKeyMap.FromLedger(debugger.Input.Ledger);

        var json = new JsonOut();
        json.BeginObject();
        json.Prop("ok", true).Prop("verb", "keys");
        json.Prop("frames", frames)
            .Prop("frameTicks", frameTicks)
            .Prop("reached", machine.Engine.MachineTime);

        json.BeginObject("ledger");
        json.BeginArray("bytes");
        foreach (InputMapByte entry in map.Bytes)
        {
            json.BeginObject();
            json.Prop("receivedAt", entry.ReceivedAt).Prop("value", (int)entry.Value);
            if (entry.ReadAt is { } readAt)
            {
                json.Prop("readAt", readAt);
            }
            else
            {
                json.PropNull("readAt");
            }

            if (entry.ReadingPc is { } readingPc)
            {
                json.Prop("readingPc", Hex(readingPc));
            }
            else
            {
                json.PropNull("readingPc");
            }

            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("reads");
        foreach (InputMapRead read in map.Reads)
        {
            json.BeginObject();
            json.Prop("at", read.Instant).Prop("pc", Hex(read.Pc));
            if (read.Value is { } value)
            {
                json.Prop("value", (int)value);
            }
            else
            {
                json.PropNull("value");
            }

            json.EndObject();
        }

        json.EndArray();

        json.BeginArray("vectors");
        foreach (InputMapVector install in map.Vectors)
        {
            json.BeginObject();
            json.Prop("at", install.Instant).Prop("address", Hex(install.Address))
                .Prop("value", install.Value).Prop("pc", Hex(install.Pc)).Prop("bytes", install.Bytes);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();

        json.BeginObject("map");
        json.Prop("bytes", map.Bytes.Length);
        json.BeginArray("handlers");
        foreach (InputHandlerPc handler in map.Handlers)
        {
            json.BeginObject();
            json.Prop("pc", Hex(handler.Pc)).Prop("bytes", handler.BytesRead)
                .Prop("firstAt", handler.FirstReadAt).Prop("lastAt", handler.LastReadAt);
            json.BeginArray("values");
            foreach (byte value in handler.Values)
            {
                json.Value((int)value);
            }

            json.EndArray();
            json.EndObject();
        }

        json.EndArray();
        json.Prop("vectors", map.Vectors.Length);
        json.EndObject();

        json.BeginArray("injected");
        for (int index = 0; index < planned.Count; index++)
        {
            InjectedKey key = planned[index].Key;
            json.BeginObject();
            json.Prop("character", key.Character)
                .Prop("position", key.Position)
                .Prop("make", (int)key.Make)
                .Prop("break", (int)key.Break)
                .Prop("needsShift", key.NeedsShift)
                .Prop("source", key.Source.ToString().ToLowerInvariant())
                .Prop("frame", typeFrame + (index * 2))
                .Prop("upFrame", typeFrame + (index * 2) + 1)
                .Prop("downBytes", downBytes[index])
                .Prop("upBytes", upBytes[index]);
            json.EndObject();
        }

        // The raw schedule's rows, in argument order: what was posted, not a resolved character.
        foreach (RawInjection injection in raw)
        {
            json.BeginObject();
            json.Prop("kind", injection.Kind == RawInjectionKind.Scancode ? "scancode" : "stick");
            if (injection.Kind == RawInjectionKind.Scancode)
            {
                json.Prop("make", (int)injection.Value);
            }
            else
            {
                json.Prop("port", injection.Port).Prop("levels", (int)injection.Value);
            }

            json.Prop("downFrame", injection.DownFrame).Prop("upFrame", injection.UpFrame);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    enum ScheduledKind
    {
        TypeDown,
        TypeUp,
        RawDown,
        RawUp,
    }

    readonly record struct ScheduledEvent(long Instant, int Order, ScheduledKind Kind, int Index);

    static int KeyInt(Dictionary<string, string> options, string name, int fallback)
    {
        if (!options.TryGetValue(name, out string? text))
        {
            return fallback;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            throw new ArgumentException($"--{name} '{text}' is not a decimal number");
        }

        return value;
    }
}
