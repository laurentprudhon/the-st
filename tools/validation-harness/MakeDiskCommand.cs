using System.Globalization;
using TheST.Machine.Chips;

namespace TheST.Harness;

/// <summary>
/// <c>make-disk</c> — a fresh ST-format <c>.st</c> for the boot's drive, written from the layout's own
/// table so the file and the model cannot disagree about what a formatted disk is.
///
/// <para>
/// It exists because #125's acceptance needs a <b>media</b> with nothing to boot: TOS reads the boot
/// sector through the DMA, finds the signature and the checksum it wants missing, and goes on to the
/// desktop — which is the only way one run proves both halves (the transfer works, and the desktop is
/// still reached). A game image would prove the transfer and then run the game.
/// </para>
///
/// <para>
/// The payload is <see cref="DiskLayout.Payload"/> — a formula, not a vendored byte — so every sector
/// differs from its neighbours and a leak between sectors shows up as a mismatched page rather than
/// as a plausible zero.
/// </para>
/// </summary>
internal static class MakeDiskCommand
{
    internal static int Run(string[] args)
    {
        int tracks = 80;
        int sides = 2;
        int sectorsPerTrack = 9;
        string? path = null;

        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--tracks":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out tracks) || tracks is < 1 or > 82)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                case "--sides":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out sides) || sides is < 1 or > 2)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                case "--sectors":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out sectorsPerTrack) || sectorsPerTrack is < 1 or > 11)
                    {
                        return Program.Unknown(args[Math.Max(index - 1, 0)]);
                    }

                    break;

                default:
                    if (path is not null)
                    {
                        return Program.Unknown(args[index]);
                    }

                    path = args[index];
                    break;
            }
        }

        if (path is null)
        {
            return Program.Usage();
        }

        var image = new byte[tracks * sides * sectorsPerTrack * DiskLayout.DataBytes];
        int at = 0;
        for (int track = 0; track < tracks; track++)
        {
            for (int side = 0; side < sides; side++)
            {
                for (int sector = 1; sector <= sectorsPerTrack; sector++)
                {
                    for (int index = 0; index < DiskLayout.DataBytes; index++)
                    {
                        image[at++] = DiskLayout.Payload(sector, index);
                    }
                }
            }
        }

        File.WriteAllBytes(path, image);
        Console.WriteLine($"wrote {path} — {image.Length.ToString("N0", CultureInfo.InvariantCulture)} bytes, "
            + $"{tracks} tracks × {sides} side(s) × {sectorsPerTrack} sectors × {DiskLayout.DataBytes} bytes");
        return 0;
    }
}
