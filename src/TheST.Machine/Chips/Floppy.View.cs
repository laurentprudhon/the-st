namespace TheST.Machine.Chips;

/// <summary><see cref="IFloppyView"/> over the WD1772's live registers, command state and status.</summary>
public sealed partial class Floppy : IFloppyView
{
    byte IFloppyView.CommandRegister => _register[0];
    byte IFloppyView.DataRegister => _register[3];
    bool IFloppyView.Density => _density;
    bool IFloppyView.MotorOn => _motor;
    bool IFloppyView.Outwards => _directionOutwards;
    bool IFloppyView.Writing => _writing;
    bool IFloppyView.RawTrackWrite => _rawTrackWrite;
    int IFloppyView.TransferBytes => _transferBytes;
    int IFloppyView.TransferDataBytes => _transferDataBytes;
}
