namespace TheST.Machine.Chips;

/// <summary><see cref="ITimersView"/> over the MFP's live counters, expiries, lines and IRQ state.</summary>
public sealed partial class TimersAndEvents : ITimersView
{
    int ITimersView.TimerA => _aCounter;
    int ITimersView.TimerB => _bCounter;
    int ITimersView.TimerC => _cCounter;
    int ITimersView.TimerD => _dCounter;
    long ITimersView.AExpiry => _aExpiry;
    long ITimersView.AEdge => NextTaiEdge;
    long ITimersView.BExpiry => _bExpiry;
    long ITimersView.CExpiry => _cExpiry;
    long ITimersView.DExpiry => _dExpiry;
    long ITimersView.ARemainder => _aRemainder;
    long ITimersView.CRemainder => _cRemainder;
    byte ITimersView.Lines => LineLevels();
    ushort ITimersView.Pending => _pending;
    ushort ITimersView.Enabled => _enabled;
    ushort ITimersView.Masked => _masked;
    ushort ITimersView.InService => _inService;
    bool ITimersView.Irq => _irqAsserted;
}
