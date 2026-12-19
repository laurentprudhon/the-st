namespace TheST.Machine;

/// <summary>
/// The base chip's debugger-only bookkeeping: its slot in the engine's run counters, so the
/// machine view can index a chip's run count without the chip exposing anything to the bus.
/// </summary>
public abstract partial class Chip
{
    /// <summary>The chip's slot in <see cref="Engine.Chips"/> — set once by <see cref="Engine.Add"/>.</summary>
    internal int EngineIndex { get; set; } = -1;
}
