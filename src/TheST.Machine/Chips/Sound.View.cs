namespace TheST.Machine.Chips;

/// <summary><see cref="ISoundView"/> over the Sound chip's live PSG, envelope, requester and FIFO state.</summary>
public sealed partial class Sound : ISoundView
{
    int ISoundView.EnvelopeCount => _envelopeCount;
    ushort ISoundView.MicrowireWord => _mwWord;
    ushort ISoundView.MicrowireMask => _mwMask;
}
