namespace TheST.Machine;

/// <summary>
/// What the processor is doing, for the page's status cell — **three answers the machine can give**
/// (#254). It is the one field the page used to derive for itself, by watching `pictureFrame` climb
/// while `instructions` stood still: the raster keeps ticking on a machine whose guest has died, so
/// "a picture was published" is evidence about the video chip and nothing at all about the part.
///
/// <para>
/// The window is the judge and the latches only name what the judge found: over the window a reader
/// names, an instruction either retired or it did not. If it did, the part's two latches say whether
/// it is parked (`STOP`, `HALT`) or working; if it did not, no latch excuses it. That order is the
/// whole rule, and it is what keeps an idle desktop apart from a dead one — an idle guest retires
/// instructions, because every VBL wakes it to run the handler, while the guest `#278` left at
/// `$e0080c` retired none for the rest of the run <i>with its `STOP` latch set</i>, having re-entered
/// the `STOP` wait inside the handler it never finished. A rule that asked the latch first would have
/// called that machine `stopped` and the page would have had nothing to say.
/// </para>
/// </summary>
public enum CpuActivity
{
    /// <summary>Instructions retired over the window, and no latch holds: the guest's program is executing.</summary>
    Running,

    /// <summary>
    /// Instructions retired over the window, and the part is parked at its end — a `STOP` it executed
    /// itself, or the `HALT` pin. Either way it is <i>waiting</i> for an input (an interrupt above its
    /// mask; a reset, on `HALT`) and its last window shows it alive: the guest that is merely idle.
    /// </summary>
    Stopped,

    /// <summary>
    /// Not one instruction retired over the window, whatever the latches say: the part is inside an
    /// instruction whose bus access never completed (the state `#278` reproduced at `$e0080c`), or held
    /// on `HALT` from before the window began. Nothing in the machine will move it — a `STOP` latch set
    /// this way is a `STOP` the part re-entered without ever leaving the exception it was in.
    /// </summary>
    Stuck,
}

/// <summary>
/// The rule behind <see cref="CpuActivity"/>, in one place so the harness's liveness row and the page's
/// status cell cannot disagree: **the counter first, the latches second**. A frame is 640 000 ticks and
/// a live guest retires thousands of instructions in one; a part that retires none over a whole window
/// is dead to its program, and no latch can make that an idleness.
/// </summary>
public static class CpuActivityRule
{
    /// <summary>
    /// The three facts, in the rule's own order: whether an instruction retired over the window, the
    /// `STOP` latch as it stands, and the `HALT` pin.
    /// </summary>
    public static CpuActivity Of(bool retiredSomething, bool stopped, bool halted) =>
        !retiredSomething ? CpuActivity.Stuck
        : stopped || halted ? CpuActivity.Stopped
        : CpuActivity.Running;
}
