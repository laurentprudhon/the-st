namespace TheST.Machine.Chips;

/// <summary>
/// The drive's debugger-only surface (design/analysis-toolchain.md §4.1): the live view and a track
/// by number, so Layer 2's disk view can read the medium's bytes and protection flags beside a
/// sector without holding a Machine type.
/// </summary>
public sealed partial class DiskDrive
{
    DriveView IDriveView.View(long now) => View(now);

    TrackMap? IDriveView.Track(int track, int side) => _media?.GetTrack(track, side);
}
