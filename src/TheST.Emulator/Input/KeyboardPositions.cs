using System.Collections.Immutable;

namespace TheST.Emulator.Input;

/// <summary>Which of the machine's two key blocks a position sits in.</summary>
public enum KeyBlock
{
    /// <summary>The main block — letters, the number row, the modifiers, the arrows, Help, Undo.</summary>
    Main,

    /// <summary>The numeric keypad — eighteen positions, and no `=` among them.</summary>
    Keypad,
}

/// <summary>
/// The position → block table: a fact about the machine's keyboard that the layout data does not carry,
/// because the data says only what a position <i>prints</i>.
/// </summary>
/// <para>
/// <b>The witness is Hatari's key switch, arm by arm</b> — <c>hatari/src/sdl/keymap.c:100-260</c>, the
/// <c>Keymap_SymbolicToStScanCode_default</c> switch that names every ST position by the SDL key that
/// types it. Its keypad arms (<c>:199-218</c>) are eighteen: <c>KP_0..KP_9</c> → <c>$70,$6D,$6E,$6F,
/// $6A,$6B,$6C,$67,$68,$69</c>, <c>KP_PERIOD $71</c>, <c>KP_LEFTPAREN $63</c>, <c>KP_RIGHTPAREN $64</c>,
/// <c>KP_DIVIDE $65</c>, <c>KP_MULTIPLY $66</c>, <c>KP_MINUS $4A</c>, <c>KP_PLUS $4E</c>, <c>KP_ENTER $72</c>.
/// </para>
/// <para>
/// <b>The nineteenth arm is the trap: <c>SDLK_KP_EQUALS → $61</c> is not a keypad position.</b> <c>$61</c>
/// is Undo in the main block (ADR 0017 §3.5: Help <c>$62</c>, Undo <c>$61</c>), and the ST's keypad has no
/// `=` key at all — Hatari is naming the host's key there, not the machine's. Filing <c>$61</c> under the
/// keypad would make Undo answer as the keypad's `=`, so it stays in the main block and the keypad holds
/// exactly eighteen positions.
/// </para>
/// <para>
/// <b>95 positions, not the design's 94.</b> The switch names 95 scan codes — 77 main + 18 keypad — and
/// <c>research/ikbd-implementation.md</c> §6.1's 2026-12-02 correction says why the count is 95: the ROM's
/// scan table is 91 bytes (78 character keys, the ten function keys, Help, Undo, Caps) plus the four
/// modifier keys on the scan's own path (<c>CTRL $1D</c>, <c>LSHIFT $2A</c>, <c>ALT $38</c>,
/// <c>RSHIFT $36</c>) is 95 populated matrix cells. The design's "94 entries" is the documented key count;
/// the measured 95 is what the switch and the matrix agree on, and a position the table does not carry is
/// main by default, which is the safe answer for every character key.
/// </para>
public static class KeyboardPositions
{
    /// <summary>Every position the machine's keyboard carries: 77 in the main block, 18 on the keypad.</summary>
    public const int Count = 95;

    static readonly ImmutableArray<int> Keypad = ImmutableArray.Create(
        0x67, 0x68, 0x69, 0x6A, 0x6B, 0x6C, 0x6D, 0x6E, 0x6F, 0x70,   // 7 8 9 4 5 6 1 2 3 0
        0x71,                                                          // .          (KP_PERIOD)
        0x72,                                                          // Return     (KP_ENTER)
        0x63, 0x64,                                                    // ( )        (KP_LEFTPAREN, KP_RIGHTPAREN)
        0x65, 0x66,                                                    // / *        (KP_DIVIDE, KP_MULTIPLY)
        0x4A, 0x4E);                                                   // - +        (KP_MINUS, KP_PLUS)

    /// <summary>The keypad's eighteen positions, in the switch's order.</summary>
    public static ImmutableArray<int> KeypadPositions => Keypad;

    /// <summary>The main block's 77 positions: everything the switch names that is not on the keypad.</summary>
    public static int MainCount => Count - Keypad.Length;

    /// <summary>
    /// The block a position sits in. Anything outside 0–127 — or a position the switch does not name —
    /// is main: the resolver's block only chooses between two positions that print the same character,
    /// and main is where all but eighteen of them live.
    /// </summary>
    public static KeyBlock BlockOf(int position) => Keypad.Contains(position) ? KeyBlock.Keypad : KeyBlock.Main;
}
