namespace TheST.Machine.Chips;

/// <summary><see cref="IBlitterView"/> over the Blitter's live register file and transfer in flight.</summary>
public sealed partial class Blitter : IBlitterView
{
    ushort IBlitterView.SourceXIncrement => _sourceXIncrement;
    ushort IBlitterView.SourceYIncrement => _sourceYIncrement;
    uint IBlitterView.SourceAddress => _sourceAddress;
    ushort IBlitterView.EndMask1 => _endMask1;
    ushort IBlitterView.EndMask2 => _endMask2;
    ushort IBlitterView.EndMask3 => _endMask3;
    ushort IBlitterView.DestXIncrement => _destXIncrement;
    ushort IBlitterView.DestYIncrement => _destYIncrement;
    uint IBlitterView.DestAddress => _destAddress;
    int IBlitterView.XCount => _xCount;
    int IBlitterView.YCount => _yCount;
    byte IBlitterView.Hop => _hop;
    byte IBlitterView.Lop => _lop;
    byte IBlitterView.Control => _control;
    int IBlitterView.LineNumber => _lineNumber;
    bool IBlitterView.Paused => _paused;
    byte IBlitterView.SkewByte => _skewByte;
    bool IBlitterView.Armed => _armed;
    bool IBlitterView.Requesting => _requesting;
    bool IBlitterView.Owning => _owning;
    bool IBlitterView.WordStarted => _wordStarted;
    int IBlitterView.Edges => _edges;
    ushort IBlitterView.BusWord => _busWord;
    ushort IBlitterView.Halftone(int index) => _halftone[index & 15];
}
