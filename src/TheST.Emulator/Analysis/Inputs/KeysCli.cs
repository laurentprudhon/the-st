using System.Collections.Immutable;
using System.Globalization;
using TheST.Emulator.Analysis.Inputs;
using TheST.Emulator.Debugger;
using TheST.Emulator.Input;
using TheST.Machine;

namespace TheST.Emulator.Analysis;

public static partial class Cli
{
    // =========================================================================================
    // keys — the input map: the keyboard ACIA ledger with its reading PCs, vector installs and
    // deterministic injection through the host's existing input path (#430 S5 A4)
    // =========================================================================================

    static JsonOut KeysVerb(List<string> arguments)
    {
        if (arguments.Count == 0 || arguments[0].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException("keys needs a ROM image: keys <rom> [--frames N] [--type <text> --type-frame F --layouts <file> --layout <id>|--image <name>]");
        }

        string romPath = arguments[0];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int index = 1; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal) || index + 1 >= arguments.Count)
            {
                throw new ArgumentException($"keys argument '{argument}' needs a --name value");
            }

            string name = argument[2..];
            if (name is not ("frames" or "type" or "type-frame" or "layouts" or "layout" or "image"))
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
        machine.Start();
        var debugger = new MachineDebugger(machine.Engine, machine.View);

        var injected = ImmutableArray.CreateBuilder<InjectionRow>();
        if (resolver is not null)
        {
            // Run to the first typing frame before anything is posted, then each character down/up
            // two frames apart (the host's own path: KeyResolver -> Controllers.Press/Release).
            debugger.RunTo(planned.Count > 0 ? typeFrame * frameTicks : endInstant);
            foreach ((InjectedKey key, int index) in planned)
            {
                long downInstant = (typeFrame + (index * 2)) * frameTicks;
                debugger.RunTo(downInstant);
                var stroke = new KeyStroke(key.Character, KeyBlock.Main, key.Character, HeldModifiers.None);
                int downBytes = KeyInjection.Post(resolver, machine.Controllers, stroke, downInstant, down: true);

                long upInstant = (typeFrame + (index * 2) + 1) * frameTicks;
                debugger.RunTo(upInstant);
                int upBytes = KeyInjection.Post(resolver, machine.Controllers, stroke, upInstant, down: false);

                injected.Add(new InjectionRow(
                    key,
                    Frame: typeFrame + (index * 2),
                    UpFrame: typeFrame + (index * 2) + 1,
                    DownBytes: downBytes,
                    UpBytes: upBytes));
            }

            debugger.RunTo(endInstant);
        }
        else
        {
            debugger.RunTo(endInstant);
        }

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
        foreach (InjectionRow row in injected)
        {
            json.BeginObject();
            json.Prop("character", row.Key.Character)
                .Prop("position", row.Key.Position)
                .Prop("make", (int)row.Key.Make)
                .Prop("break", (int)row.Key.Break)
                .Prop("needsShift", row.Key.NeedsShift)
                .Prop("source", row.Key.Source.ToString().ToLowerInvariant())
                .Prop("frame", row.Frame)
                .Prop("upFrame", row.UpFrame)
                .Prop("downBytes", row.DownBytes)
                .Prop("upBytes", row.UpBytes);
            json.EndObject();
        }

        json.EndArray();
        json.EndObject();
        return json;
    }

    readonly record struct InjectionRow(InjectedKey Key, int Frame, int UpFrame, int DownBytes, int UpBytes);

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
