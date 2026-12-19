namespace TheST.Machine.Chips;

/// <summary><see cref="IVideoView"/> over the Shifter's live state (§3.2, owner's ruling 2026-12-19).</summary>
public sealed partial class Video : IVideoView
{
    int IVideoView.TicksPerPixel => PixelTicks(Mode);
    long IVideoView.NextPixelTick => _nextPixelTick;
    bool IVideoView.ClockRunning => _clockRunning;
    bool IVideoView.De => _deLevel;
    int IVideoView.Line => _lineNumber;
    long IVideoView.LineStart => _lineStartTick;
    int IVideoView.PixelCounter => _pixelCounter;
    int IVideoView.PixelBit => _pixelBit;
}
