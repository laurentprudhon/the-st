namespace TheST.Machine.Chips;

/// <summary><see cref="IControllersView"/> over the IKBD's live matrix, pointer, stick, buffers and ACIAs.</summary>
public sealed partial class Controllers : IControllersView
{
    bool IControllersView.AbsoluteMode => _absoluteMode;
    bool IControllersView.KeycodeMode => _keycodeMode;
    int IControllersView.Column => _column;
    byte IControllersView.InputLines => SampleColumn(_column);
    int IControllersView.CommandBufferMissing => _missing;
    bool IControllersView.InputFull => _inputFull;
    int IControllersView.DrainLeft => _drainLeft;
    int IControllersView.DataLeft => _dataLeft;
    long IControllersView.MonitorAt => _monitorAt;
    long IControllersView.MonitorTicks => _monitorTicks;
    IAciaView IControllersView.Keyboard => Keyboard;
    IAciaView IControllersView.Midi => Midi;
}
