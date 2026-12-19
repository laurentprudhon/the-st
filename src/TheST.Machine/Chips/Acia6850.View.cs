namespace TheST.Machine.Chips;

/// <summary><see cref="IAciaView"/> over the ACIA's live control, receive/transmit and IRQ state.</summary>
public sealed partial class Acia6850 : IAciaView
{
    byte IAciaView.ControlRegister => _control;
    bool IAciaView.Pending => _pending;
    byte IAciaView.PendingByte => _pendingByte;
    long IAciaView.PendingAt => _pendingAt;
}
