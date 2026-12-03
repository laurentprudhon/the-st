# The LMC1992 on the STE — the datasheet, read, and what Hatari makes of it

*Ticket #155 (`wayfinder:research`, part of #1). Source of truth: the National Semiconductor
LMC1992 datasheet [1]; the STE side from ST Magazine n°44 [2]; the model under test is Hatari's
`dmaSnd.c` / `sound.c` [3]. Labels: `documented`, `inferred`, `unknown`, `disputed`. Everything
marked `documented` is a quotation or a direct reading of a source listed at the end; every number
marked `inferred` is arithmetic I did here, and the arithmetic is shown.*

---

## TL;DR

- **The frame is 11 bits, and the part has no read path at all.** `10` + 3 function bits + 6 data
  bits, MSB first, data valid on the rising CLOCK edge, latched when ENABLE goes high. The
  datasheet says a stream can be *any* length and only the **last nine bits** before ENABLE count.
  `$FF8922`/`$FF8924` being readable is the **Shifter's** business, not the LMC1992's — the part
  has no DATA OUT pin. `documented` [1][5]
- **Eight functions, not six.** Input select (0), bass (1), treble (2), volume (3), right front
  fader (4), left front fader (5), right rear fader (6), left rear fader (7). Atari's
  "right volume"/"left volume" are the two **front faders**; 6 and 7 exist and are unused because
  only the front outputs are wired to the RCA jacks. `documented` [1][2]
- **Volume: 6 bits, 2 dB per step, code 0 = −80 dB, code 40 = 0 dB, codes 41–63 undefined.**
  Absolute gain at the 0 dB setting is **−1.0 dB**, not 0. Faders: 5 bits, 2 dB per step,
  0 = −40 dB, 20 = 0 dB. The famous "mute" is a **recipe**, not a code: volume at −80 dB *and*
  the selector set to OPEN gives 100 dB. `documented` [1]
- **Tone: one shelf per band, two capacitors per channel, two breakpoints per band.** With the
  datasheet's 8.2 nF: bass **118.3 Hz** (inflection) / **700.7 Hz** (turnover); treble
  **8.44 kHz** / **1.37 kHz**; ±12 dB in 2 dB steps, 13 levels. `documented` [1]
- **The STE does not use 8.2 nF — it uses 6.8 nF**, which moves every tone breakpoint up by
  8.2/6.8 = **1.206×**: bass 142.6 Hz / 845 Hz, treble 10.18 kHz / 1.65 kHz. Corroborated twice:
  the datasheet's own 0.0068 µF row ("2 dB steps take place at 130 Hz and 11.2 kHz") and the
  article's "35 to 10 000 Hz" bandwidth. `documented` [1][2], `inferred` (the 1.206× arithmetic)
- **Hatari models the 8.2 nF numbers** (118.2763 Hz, 8438.756 Hz), which are the datasheet's
  **inflection** frequencies, but calls them "turnover". The number is right for the wrong
  capacitor; the name is wrong by 6×. Net effect on a real STE: Hatari's tone corners are **17 %
  low**. `documented` [3], `inferred` (the comparison)
- **The mixing register on the STE only gates the PSG.** The YM2149 is selector input 1; the DMA
  DACs are summed **after** the selector, at the SELECT OUT → SELECT IN node, so the DMA path is
  never selected, only attenuated. Hatari's model is structurally correct here. `documented` [2]
- **1 Mbit/s vs 500 kHz.** The Shifter clocks the frame at 1 Mbit/s; the datasheet's maximum is
  500 kHz. The machine wins (it works); the datasheet limit is simply exceeded. `documented`
  [1][5], `disputed` (the datasheet's own clock row is self-contradictory — "1.0 typ / 0.5 max")

---

## 1. The part, on this board

`documented` U508, "IC LMC1992 28P", Atari part `C398058-001`, 28-pin DIP [4]. The datasheet's
ordering code is **LMC1992CCN**, package **N28B**, and its pinout is [1]:

| Pin | Datasheet | Board inventory §3.14 | Match |
|---|---|---|---|
| 1 | DATA | (Microwire — inventory states this in prose for pins 1–3, not per pin) | ✓ |
| 2 | CLOCK | — | ✓ |
| 3 | ENABLE (active low) | — | ✓ |
| 9 / 21 | SELECT IN L / R | `LSI` / `RSI` | ✓ |
| 10 / 20 | TONE IN L / R | `LTI` / `RTI` | ✓ |
| 11 / 19 | TONE OUT L / R | `LTO` / `RTO` | ✓ |
| 12 / 18 | OP AMP OUT L / R | `LAO` / `RAO` | ✓ |
| 15 | GROUND | — | ✓ |
| 27 | BYPASS (10 µF) | — | ✓ |
| 28 | V+ (6–12 V) | — | ✓ |

`documented` The eight inventory pins are exactly the datasheet's pins 9–12 and 18–21 with the
datasheet's own functional names abbreviated — that is an independent confirmation that the board
carries this part, not a look-alike. `documented` The four inputs (pins 4–7, 23–26) are **not**
extracted in the inventory, so the board's actual input wiring has to come from the article (§6).

`documented` Signal order inside the part, from the pin descriptions: inputs → selector →
SELECT OUT → (external loop) → SELECT IN → **tone amplifier** → OP AMP OUT → **volume
attenuators** → front/rear faders → outputs. "OP AMP OUT … Internally, this output is applied to
the volume attenuators." [1]

`documented` Only two of the four outputs are used on the STE: "it has four exits (front and rear)
of which only two are used (front) to go directly on the RCA connectors" [2]. That is why 6 and 7
are dead registers here.

---

## 2. The Microwire frame (question 5)

`documented` Quoting the Pin Description, verbatim [1]:

> "This is the serial data input for communications sent by a controller. The data rate has a
> maximum frequency of 500 kHz. The LMC1992 requires 11 bits of data to control or change a
> function: the first two bits, a 1 and 0, select the LMC1992, the next three bits select a
> function, and the final six bits set the function to a desired value. The data must be valid on
> the rising edge of the CLOCK input signal."

> "This input accepts a logic low signal when a controller is addressing the LMC1992. When ENABLE
> is active, the LMC1992 responds to input signals present on the DATA and CLOCK inputs."

`documented` And on framing, from the serial-interface section [1]:

> "A controller's data stream can be any length; once the correct device address is received by the
> LMC1992, any number of data bits can be sent; the last nine bits occurring before ENABLE goes high
> are used by the LMC1992."

> "When ENABLE goes high, any further serial data is ignored and the contents of the shift register
> is transferred to the data latches. Only when information is received by the data latches do any
> function or setting changes take place."

> "Proper data interpretation and operation is ensured when ENABLE makes its falling transition
> during the time when CLOCK is low. Erroneous operation will result if the ENABLE signal makes its
> falling transition at any other time."

### The bit layout

| Bits | Field | Value on the STE |
|---|---|---|
| 10 (2 bits) | device address | `10` — "The LMC1992 uses a unique address of 1,0" [1] |
| 9–7 (3 bits) | function | 0–7, Table I below |
| 6–1 (6 bits) | data | function-dependent |
| — | terminator | ENABLE low→high latches |

`documented` Three consequences that matter to a model:

1. **There is no read-back.** The part has DATA, CLOCK and ENABLE as inputs only; its only outputs
   are analog. A command can never be read out of the LMC1992. `$FF8922` and `$FF8924` are readable
   because they are **GST Shifter** registers holding the shift word and the rotating mask [5]; the
   mask rotation (`$07FF` → transfer complete) has no counterpart in the datasheet at all. [1][5]
2. **Surplus bits are harmless.** The part takes the last nine bits before ENABLE rises, so a
   16-bit shift word with seven leading bits of padding is legal — the "any number of data bits"
   sentence is the licence. `documented` [1]
3. **The latch is atomic.** Nothing changes until ENABLE goes high. A model that applies a
   register write *while* shifting is wrong in a way that a model applying it at the end is not.

### Timing: 1 Mbit/s against a 500 kHz part

`documented` The Shifter shifts one bit per eight `SCLK` ticks at 8 MHz, i.e. **1 Mbit/s**, gated by
the mask written to `$FF8924`; with Atari's `$07FF` mask eleven clocks leave the package and a
transfer takes ≈11 µs [5]. `documented` The datasheet's maximum data rate is **500 kHz**, and its
electrical table prints `Clock Frequency 1.0 typ / 0.5 MHz (max)` [1] — a row that contradicts
itself, since typical cannot exceed maximum. `inferred` The pin description (500 kHz max) is the
only self-consistent reading, so the STE runs this part at **twice** its rated clock. `disputed`
Nothing in either source says which is wrong; the machine is evidence that the part tolerates it.
A scope on `MWK` settles it in one capture (§8, F5).

---

## 3. The register map (question 1)

`documented` Table I, reproduced with the bit columns the OCR preserves [1]. "Not shown is the 2-bit
device address (10). These two bits of information must precede the final nine bits used as the
data word. The first three of these nine bits is the function address."

| A2A1A0 | Atari's number | Function | Data bits | Documented code points |
|---|---|---|---|---|
| 0 0 0 | 0 | **Input Select** | `X X 0 d d d` | OPEN `XX0000`, IN1 `XX0001`, IN2 `XX0010`, IN3 `XX0011`, IN4 `XX0100` |
| 0 0 1 | 1 | **Bass** | `X X d d d d` | −12 dB `XX0000`, flat `XX0110`, +12 dB `XX1100` |
| 0 1 0 | 2 | **Treble** | `X X d d d d` | −12 dB `XX0000`, flat `XX0110`, +12 dB `XX1100` |
| 0 1 1 | 3 | **Volume** (master) | `d d d d d d` | −80 dB `000000`, −40 dB `010100`, 0 dB `10100X` |
| 1 0 0 | 4 | **Right Front Fader** | `X d d d d d` | −40 dB `X00000`, −20 dB `X01010`, 0 dB `X1010X` |
| 1 0 1 | 5 | **Left Front Fader** | `X d d d d d` | −40 dB `X00000`, −20 dB `X01010`, 0 dB `X1010X` |
| 1 1 0 | 6 | Right Rear Fader | `X d d d d d` | as above |
| 1 1 1 | 7 | Left Rear Fader | `X d d d d d` | as above |

`documented` Table I notes: "All attenuators 2 dB/step. Tone controls 2 dB/step @ 100 Hz and
10 kHz. Use of data that deviates from the values shown in the table may result in erroneous
results." [1]

`inferred` Atari's register numbers *are* the datasheet's function codes, 0–5, unchanged — which is
why "4" and "5" are the front faders and not, say, a balance pair. The "right volume"/"left volume"
labels are Atari's, the functions are National's.

`documented` The data fields are **narrower than six bits** for every function except volume: two
"don't care" bits in the tone and fader rows, and the selector's value occupies only `D2..D0` with
`D3` fixed at 0. `documented`
"If neglected, erroneous or unknown results will occur" [1] — so the don't-care bits must still be
clocked, they just do not change the setting.

---

## 4. Volume: steps, mute, and how master and channel combine (question 2)

### Numbers

| Property | Value | Source |
|---|---|---|
| Master volume | 6 bits, 64 codes, **2 dB/step**, code 0 = −80 dB, code 40 (`101000`) = 0 dB | [1] |
| Absolute gain at "0 dB" | **−1.0 dB typ, −1.5 dB max** | [1] |
| Volume step accuracy | 2.0 dB typ, 0.7 dB min, 4.3 dB max (over −60…0 dB) | [1] |
| Faders (each of four) | 5 bits, 32 codes, **2 dB/step**, code 0 = −40 dB, code 20 = 0 dB | [1] |
| Fader step accuracy | 2.0 dB typ, 1.0 dB min, 4.5 dB max (over −40…0 dB) | [1] |
| Tracking, channel to channel | ±0.5 dB typ, ±1.0 dB max | [1] |
| Power-up state | "Volume and fader are at minimum and tone controls are flat" | [1] |
| Mute | volume −80 dB **plus** selector OPEN → **100 dB** | [1] |
| THD at 0 dB | 0.15 % typ at 0.3 Vrms in | [1] |

`documented` The mute sentence in full: "A mute function with attenuation of 100 dB is possible
with the volume control set to −80 dB and the INPUT select code set to `01000XX0000` (open
circuit)." [1] `inferred` So mute is **two registers**, and a model that only writes volume code 0
gets −80 dB, not −100 dB. There is no single "mute" bit.

`inferred` Composition is a **cascade**, i.e. the dB add: the part's own path is volume
attenuators → front/rear faders (§1), so a channel's total attenuation is master + that channel's
fader, and the four faders are what a programmer would use as balance. The datasheet never writes
the sum down; it only says the faders are independent and that a balance control is emulated by
moving front and rear together [1]. `unknown` Whether the two attenuator banks are literally in
series on the die or are switched taps of one ladder is not stated.

### Code table, with Hatari's table beside it

Hatari stores master volume as a 64-entry table of gains ×65536 and the faders as a 32-entry
table [3]. Both are `pow(10, dB/20)*65536`, so they land on the datasheet's ladder except at the
bottom, where integer rounding bites:

| Code | Datasheet | Hatari master | Hatari dB | Δ |
|---|---|---|---|---|
| 0 | −80.0 dB | 7 | −79.43 | +0.57 |
| 1 | −78.0 dB | 8 | −78.27 | −0.27 |
| 10 | −60.0 dB | 66 | −59.94 | +0.06 |
| 20 | −40.0 dB | 655 | −40.00 | 0.00 |
| 30 | −20.0 dB | 6554 | −20.00 | 0.00 |
| 39 | −2.0 dB | 52057 | −2.00 | 0.00 |
| 40 | 0 dB (−1.0 dB absolute) | 65535 | −0.0001 | +1.0 (missing insertion loss) |
| 41–63 | undefined | 65535 | 0.00 | — |

| Fader code | Datasheet | Hatari (32-entry table) |
|---|---|---|
| 0 | −40 dB | 655 (−40.00 dB) |
| 10 | −20 dB | 6554 (−20.00 dB) |
| 19 | −2 dB | 52057 (−2.00 dB) |
| 20 | 0 dB | 65535 (0.00 dB) |
| 21–31 | undefined | 65535 |

`documented` Hatari's cold reset writes master = 7 (−79.4 dB), left/right = 655 (−40 dB),
bass = treble = 6 (flat), mixing = 0 [3] — which is the datasheet's power-up state to within
0.6 dB. `documented` It also deliberately does **not** reset Microwire on a warm reset, "Microwire
has no reset signal, it will keep its values on warm reset" [3], which matches the part (there is
no reset pin in the pinout [1]).

---

## 5. Bass and treble (question 3)

### What the datasheet specifies

`documented` [1]:

> "The tone controls use just two external capacitors for each stereo channel. Each has a corner
> frequency determined by the value of C2 and C3 (Figure 4) and internal resistors in the feedback
> loop of the internal tone amplifier."

> "The frequency where a tone control begins to deviate from a flat response will be referred to as
> the turn-over frequency. … The inflection points (the frequencies where the boost or cut is
> within 3 dB of the final value) are for treble and bass …"

The four formulas, with `C = C2 = C3`:

| Name | Formula | C = 8.2 nF | C = 6.8 nF (STE) |
|---|---|---|---|
| Treble turn-over | 1 / (2π·C·14.2 kΩ) | 1366.8 Hz | 1648.2 Hz |
| Treble inflection | 1 / (2π·C·2.3 kΩ) | **8438.8 Hz** | **10176.1 Hz** |
| Bass turn-over (max boost) | 1 / (2π·C·27.7 kΩ) | 700.7 Hz | 845.0 Hz |
| Bass inflection | 1 / (2π·C·164.1 kΩ) | **118.3 Hz** | **142.6 Hz** |

| Property | Value |
|---|---|
| Gain range | ±12 dB typ, ±10.0 dB min (bass at 100 Hz, treble at 10 kHz) |
| Step size | 2.0 dB typ, 1.0 min, 3.0 max |
| Tracking error | ±0.1 typ, ±1.0 max |
| Levels | 13 (code 0 = −12 dB, 6 = flat, 12 = +12 dB), codes 13–15 undefined |
| Mid-band gain | set by the **ratio C3/C2**; C2 = 2·C3 gives +6 dB at 1 kHz with the controls "flat" |

`documented` The capacitor table in the datasheet's own words: "With C2 = C3 = 0.0082, 2 dB steps
are achieved at 100 Hz and 10 kHz. Changing C2 and C3 to 0.01 µF shifts the 2 dB per step frequency
to 72 Hz and 8.3 kHz. … With C2 = C3 = **0.0068 µF** the 2 dB steps take place at **130 Hz and
11.2 kHz**." [1]

### Which capacitors the STE has

`documented` "For the STE it is the value of **0.0068 µF** which is used, giving a bandwidth from
35 to 10 000 Hz" — and the article's neighbouring rows are the same formula at other values
(0.0047 µF → 15 kHz, 0.0033 µF → 20 kHz) [2]. `inferred` Those bandwidth numbers *are*
1/(2πC·2.3 kΩ) to within a few percent (14.7 kHz, 21.0 kHz), so the article is quoting the
datasheet's treble inflection formula with the board's capacitor. That makes 6.8 nF corroborated
by two independent routes rather than asserted once:

- datasheet formula at 6.8 nF → 10.18 kHz; article says 10 kHz; datasheet's own 0.0068 µF row
  says 11.2 kHz (that row measures "2 dB per step", a slightly different criterion).
- the "35 Hz" end does **not** correspond to any datasheet corner (bass inflection at 6.8 nF is
  142.6 Hz); it is the output coupling/anti-alias high-pass, not a tone breakpoint. `unknown`
  which component sets it.

### First order, or not?

`documented` Each band is built round **one** internal amplifier with **two** capacitors: Figure 4
puts C2 between SELECT IN and TONE IN (pins 9→10, 21→20) and C3 between OP AMP OUT and TONE OUT
(pins 12→11, 18→19), with internal resistors in the amplifier's feedback loop setting the gain, and
the datasheet gives **two** named breakpoints per band — turnover and inflection — 5.9× apart, plus a
mid-band gain set by C3/C2 [1].

`inferred` Those four numbers do not close as a single one-pole shelf, and the datasheet never
claims they should. A one-pole shelf's two corners are separated by exactly its gain ratio — 4:1 for
12 dB — while the published pair is 5.9:1, which is 15.4 dB. Either the network is steeper than one
pole, or the two frequencies are approximations to one shelf's shape. `unknown` which: the
typical-performance curves that would decide it ("Bass/Treble Tone Control Response") are page
images with no numbers in them.

`documented` Hatari models it the simple way: one first-order section per band, cascaded into a
single biquad — "A first order bass filter is multiplied with a first order treble filter to make a
single second order IIR shelf filter" [3]. `inferred` Its bass curve is nonetheless close to a
straight line drawn between the datasheet's two breakpoints, so the simplification is defensible as
a shape; the corner *value* is the part that is wrong (see "Hatari's tone model", below):

| f | Hatari bass, +12 dB (fc = 118.28 Hz) | Straight line (118 Hz, 9 dB) → (701 Hz, 1.5 dB) |
|---|---|---|
| 100 Hz | +9.85 dB | +9.71 dB |
| 118 Hz | +9.26 dB | +9.01 dB |
| 200 Hz | +6.85 dB | +6.79 dB |
| 300 Hz | +4.77 dB | +5.08 dB |
| 500 Hz | +2.52 dB | +2.92 dB |
| 701 Hz | +1.50 dB | +1.50 dB |

`inferred` (Both columns are mine; the right one interpolates the datasheet's own definition — 9 dB
at the inflection, 1.5 dB at the turnover. The figure labelled "Bass Tone Control Response" shows
exactly this shape, but as a scan it yields no numbers.)

### Hatari's tone model, quoted

`documented` [3]:

```
Bass turnover = 118.276Hz    (8.2nF on LM1992 bass)
Treble turnover = 8438.756Hz (8.2nF on LM1992 treble)
...
This filter sounds exactly as the Atari TT or STE.
```

Three separate problems in five lines:

1. **The name is wrong.** 118.276 Hz is the datasheet's **inflection** point
   (1/(2π·8.2 nF·164.1 kΩ) = 118.28 Hz); the **turnover** is 700.7 Hz. Same for treble:
   8438.756 Hz is the inflection; the turnover is 1366.8 Hz. The number is the datasheet's, the
   label is not. `inferred` (arithmetic against the datasheet formulas)
2. **The capacitor is wrong.** 8.2 nF is the datasheet's *evaluation circuit*; the STE has
   6.8 nF [2]. Every corner is therefore 1.206× too low. `inferred`
3. **"Sounds exactly as the Atari TT or STE" is an assertion, not a measurement** — it is T3
   emulator-derived and there is no capture behind it in the tree. `disputed`

What the 1.206× costs, computed with Hatari's own shelf code at 44.1 kHz:

| Measurement | Hatari (8.2 nF) | STE (6.8 nF) | Error |
|---|---|---|---|
| Frequency where bass +12 dB reaches **half** its boost (6 dB) | 236 Hz | 284 Hz | −17 % |
| Frequency where treble +12 dB reaches 6 dB | 4.65 kHz | 5.87 kHz | −21 % |
| Bass gain at 100 Hz, +12 dB set | +9.85 dB | +10.40 dB | −0.55 dB |
| Bass gain at 200 Hz | +6.85 dB | +7.79 dB | −0.94 dB |
| Treble gain at 8.4 kHz, +12 dB set | +9.23 dB | +8.15 dB | +1.08 dB |
| Treble gain at 10 kHz | +10.05 dB | +9.16 dB | +0.89 dB |

`inferred` And against the datasheet's guaranteed window: at the ±12 dB setting the part must make
**±10 dB minimum at 100 Hz and 10 kHz**. Hatari makes 9.85 dB at 100 Hz — 0.15 dB *outside* the
guaranteed minimum, and 2.15 dB below the typical. That is the honest way to say "Hatari's tone
range is a little shy": it is calibrated to the datasheet's lower breakpoint rather than to its
measurement frequency.

---

## 6. The mixing register: which sources, at what level (question 4)

### What the datasheet says

`documented` Function 000 selects **one of four stereo inputs, or nothing**: `OPEN`, `INPUT1`,
`INPUT2`, `INPUT3`, `INPUT4` [1]. The selector is a switch, not a mixer: one pair passes. All four
inputs are line-level and the part's "maximum gain is 0 dB" (general description; the electrical
table measures −1.0 dB at the 0 dB setting) [1]. `documented` The selected pair leaves on SELECT
OUT and returns on SELECT IN, which is where the tone amplifier picks it up [1].

### What the STE does with it

`documented` [2], in the article's own words:

> "The circuit allows the selection by software of four stereo sources (input X), but **only the
> first entry is used for the YM-2149**. This entry is selected by the system at starting time of
> the STE and if you select another entry the YM-2149 sound will not be heard anymore. Officially
> it is the entry 2 which must be selected to cut the sound of the YM-2149, whereas entry 3 is
> reserved (the entry 4 is not even mentioned!)."

> "You can find the signal of the selected entry (YM-2149) on pins SELECT OUT. The signal is
> **mixed with the output of MF004 filters**, the result being amplified, then reinjected by SELECT
> IN pins. It is from there that the other registers (volume and tonality) act on the sound
> signal."

`inferred` That sentence is the whole architecture, and it is why the register is called "mixing"
when the chip contains no mixer: the **DMA sound joins the PSG after the selector**. Therefore

| Register 0 = | PSG (YM2149) | DMA L/R | Note |
|---|---|---|---|
| 0 (`OPEN`) | **cut** | passes | the datasheet's mute partner; "100 dB with volume −80" |
| 1 (`INPUT1`) | **passes** | passes | the STE's normal state, set at boot |
| 2 (`INPUT2`) | **cut** | passes | Atari's documented way to silence the PSG |
| 3 (`INPUT3`) | cut (reserved) | passes | "entry 3 is reserved" |
| 4 (`INPUT4`) | not mentioned | passes | "not even mentioned" |

`inferred` Relative level: the DMA sum enters at the SELECT IN node, i.e. **after** the selector and
**before** the tone amplifier, so it gets the same tone and volume treatment as the PSG but no
selector attenuation. The **relative level of PSG to DMA is not in the datasheet and not in the
article** — it is set by the two source circuits (YM2149 output level vs DAC0802 full scale and
the LF347 stages), not by any LMC1992 register. `unknown` The number, and no register can change
it.

### Hatari's model

`documented` [3]: `microwire.mixing = cmd & 0x3`; `case 1` **adds** the YM samples to the DMA
samples; every other value **replaces** the mix with DMA only (`default:` covers 0, 2 and 3). So
Hatari's table is: 0 → DMA only, 1 → DMA + PSG, 2 → DMA only, 3 → DMA only.

`inferred` That matches the article row for row (0 = open, 2 = cut, 3 = reserved) and gets the DMA
path's independence from the selector right, which is the part a naive model gets wrong. Two
details are Hatari's own:

- `cmd & 0x3` **truncates the selector field to two bits**. The datasheet's value is three bits wide
  (0–4, `OPEN`…`INPUT4`) in the low end of a six-bit field [1]. On the STE code 4 is "not even
  mentioned" [2], so nothing is lost, but the mask is not the datasheet's field width.
- The DMA level is scaled by **3/4** relative to the YM ("DMA sound is 3/4 level of YM sound",
  `-((256*3/4)/4)/4`) [3], i.e. −2.50 dB. There is no datasheet or article source for 3/4; it is a
  T3 calibration against what the emulator author heard. `unknown` which side is right; the
  datasheet has no notion of "DMA".

`documented` Hatari also **negates** the DMA samples: "Multiply DMA sound by −1 because the LMC1992
inverts the signal (YM sign is +1 :: −1(op-amp) * −1(Lmc1992))" [3]. `unknown` The datasheet says
nothing about the polarity of the tone amplifier; its Figure 4 is drawn as an inverting stage, but
the *net* polarity of the STE's two source paths is a circuit fact, not a datasheet one. This one
matters: if PSG and DMA arrive with opposite polarity, a mono sum of the two partially cancels
(§8, F4).

---

## 7. Every datasheet value against Hatari (question 6)

`documented` = in the datasheet or the article. "Winner" is which side a model should follow, and why.

| # | Item | Datasheet / article | Hatari | Difference | Winner |
|---|---|---|---|---|---|
| 1 | Frame length | 11 bits (2+3+6) | shifts **16**, decodes a mask run ≥ 11 | none observable: surplus bits are legal | datasheet, no behaviour change |
| 2 | Device address | `10` | requires top 2 bits of the run = `10` (l.1114, 1131) | equal | — |
| 3 | Bit order | MSB first | MSB first | equal | — |
| 4 | Clock edge | data valid on **rising** CLOCK | no edge model; one shift per 8 CPU cycles | timing only | datasheet (unobservable) |
| 5 | Latch point | ENABLE low→high, atomic | after 16 rotations | equal in effect | — |
| 6 | Surplus bits | last 9 before ENABLE count | top-2-of-run must be `10`, rest ignored | equal for real masks | — |
| 7 | Clock rate | **500 kHz max** (EC row says "1.0 typ / 0.5 max") | 1 Mbit/s (8 cycles/bit, l.1076) | 2× | **machine** (STE is 1 Mbit/s [5]); datasheet row is `disputed` |
| 8 | Read-back | **none** — no data-out pin | `$FF8922`/`$FF8924` readable | not an LMC feature at all | Shifter's registers are the readable ones |
| 9 | Function field | 3 bits, 0–7 | `(cmd>>6)&0x7` (l.1138), but only 0–5 handled; 6/7 logged and ignored | 6/7 dropped | datasheet (harmless: no rear jacks) |
| 10 | Volume field | 6 bits, 2 dB/step, 0 = −80, 40 = 0 | 64-entry table, 40 codes + clamp | equal | — |
| 11 | Volume at code 0 | −80.0 dB | −79.43 dB | +0.57 dB | datasheet |
| 12 | Absolute gain at 0 dB | **−1.0 dB** typ / −1.5 max | −0.0001 dB | +1.0 dB | datasheet |
| 13 | Codes 41–63 | undefined | clamped to 0 dB | none observable | either |
| 14 | Fader field | 5 bits, 2 dB/step, 0 = −40, 20 = 0 | 32-entry table + clamp | equal | — |
| 15 | Volume + fader | series (inferred from the signal path) | `left_gain = leftVolume*master` (l.1162) | dB add, as inferred | agree |
| 16 | Mute | −80 dB **+ OPEN** = 100 dB | −79.4 dB; no 100 dB path | ~21 dB | datasheet |
| 17 | Power-up | vol & fader min, tone flat | 7 / 655 / 655, bass = treble = 6, mixing 0 (l.268) | 0.6 dB | agree |
| 18 | Tone levels | 13, 2 dB/step | `TONE_STEPS 13`, table 0…12 then clamp | code 13–15 clamped (undefined in datasheet) | agree |
| 19 | Tone range | ±12 dB typ (±10 min) | asymptote ±11.9 dB | 0.1 dB | agree |
| 20 | ±12 dB **at 100 Hz / 10 kHz** | required by the EC table | +9.85 / +10.05 dB | at the guaranteed minimum | datasheet |
| 21 | Bass inflection | 118.3 Hz @ 8.2 nF | fc = **118.2763** | exact | datasheet (they copied it) |
| 22 | Bass **turnover** | 700.7 Hz @ 8.2 nF | comment calls 118.276 Hz "turnover" | 5.9× / naming | datasheet |
| 23 | Treble inflection | 8438.8 Hz @ 8.2 nF | fc = **8438.756** | exact | datasheet |
| 24 | Treble **turnover** | 1366.8 Hz @ 8.2 nF | comment calls 8438.756 Hz "turnover" | 6.2× / naming | datasheet |
| 25 | Tone capacitors | **6.8 nF on the STE** [2] | 8.2 nF (datasheet eval circuit) | every corner 1.206× low | datasheet + article |
| 26 | Tone shape | two breakpoints (5.9× apart) + C3/C2 mid-band gain; not reducible to one pole without contradiction | one first-order section per band, cascaded | close to a straight line between the breakpoints | `unknown` which shape is closer; the corner values (row 25) are the measured problem |
| 27 | Mixing map | 0 open, 1 IN1, 2 IN2, 3 IN3, 4 IN4 | 0/2/3 → DMA only, 1 → DMA+PSG | matches 0–3; IN4 dropped | agree on the STE |
| 28 | DMA level vs PSG | not specified anywhere | −2.50 dB (3/4) | T3 calibration | `unknown` |
| 29 | Path polarity | not specified | DMA negated | not specified | `unknown` |
| 30 | Treble at low host rates | analog, rate-free | `fc_tt` clamped to 0.4·Fs (l.1435) when Fs < ~21 kHz | corner becomes host-rate-dependent; `dB_adjusted` stays 2.0, so the `dB_adjusted` line is inert | datasheet (no clamp; irrelevant at 44.1/48 kHz) |

`inferred` Row 30 is worth spelling out because it looks like a bug and is not one: when
`fc_tt > 0.4*Fs` the code sets `fc_tt = 0.4*Fs` and then computes
`dB_adjusted = 2.0 * 0.4*Fs/fc_tt`, which is exactly 2.0 because `fc_tt` was just assigned that
value — the line is inert, but the corner still moves. At an 8 kHz host rate the treble corner
becomes 3.2 kHz instead of 8.44 kHz and the whole treble band is squeezed into the top octave. At
44.1 or 48 kHz the condition never fires (0.4·Fs is 17.6 / 19.2 kHz, both above 8.44 kHz), so this
row does not touch the default configuration — which is why it is `documented` code plus `inferred`
algebra, not a defect claim.

---

## 8. The falsifier (question 7)

One recording settles everything the two sources disagree about. The assumptions: a 1040STE with the
stock 6.8 nF tone capacitors [2], the RCA jacks, a 24-bit/48 kHz capture, and a signal generator or a
DMA test tone of known level.

**F1 — the decisive one: the tone corners are 17–21 % low.** Play a full-scale sine (DMA at
50 066 Hz mono, or a PSG tone with the envelope flat) and sweep 1–15 kHz with **treble = +12 dB**,
master and both faders at 0 dB, bass at 0 dB, mixing = 1. Find the frequency where the output is
**+6.0 dB** above the 1 kHz reference. Predictions:

| Model | −6 dB point of the treble shelf |
|---|---|
| Hatari today (8.2 nF corner) | **4.65 kHz** |
| Hatari's model re-tuned to the STE's 6.8 nF | **5.87 kHz** |
| One-pole fit through the datasheet's own breakpoints (1.37 / 8.44 kHz) | **3.4 kHz** |

A measured −6 dB point at 5.9 kHz says the model's capacitor is wrong and the article's is right; at
4.6 kHz it says the article's capacitor is wrong; at 3.4 kHz it says the datasheet's two breakpoints
describe a steeper network than any one-pole shelf, and both models are the wrong shape. The three
are far outside one another, and the same sweep with **bass = +12 dB** gives 236 Hz / 284 Hz / 288 Hz
respectively. This is the cheapest falsifier in the study: one sweep, one number, three hypotheses.

**F2 — the volume ladder, absolute.** Feed a known 1 kHz level, set master to code 40 and both
faders to 20. The datasheet guarantees **−1.0 dB** insertion loss (±0.5), the model gives
−0.0001 dB. Then step master down one code at a time to 0 and check 2.00 dB ±0.7 per step and
−80.0 ±5 at the bottom. A part that measures −79.4 dB at code 0 and 0.0 dB at code 40 is Hatari's
table, not National's.

**F3 — mute is two registers.** With the PSG playing and DMA silent, write volume = 0 (−80 dB) and
selector = OPEN. Expect **100 dB** of attenuation. Then write volume = 0 only, selector = INPUT1,
and expect 80 dB. A model with a one-register mute fails the second test; one with no open-input
code fails the first.

**F4 — polarity.** Play PSG and DMA at the same level, in phase, and sum L+R in software (or
listen in mono). If the sum *cancels* by ~20 dB, the two paths have opposite polarity and Hatari's
negation of the DMA samples is right; if it *adds*, Hatari is inverting a channel that the hardware
does not invert. This tests row 29, which no document covers.

**F5 — the clock.** Scope `MWK` (U401 pin 31 → U508 pin 2) during one `$07FF` transfer. 11 clocks at
1 MHz (1 µs period) confirms the machine's rate; 500 kHz confirms the datasheet's limit and means
the Shifter divides differently than the reconstruction says.

`inferred` F1 is the falsifier the ticket asks for: it is a *recording of a real STE*, it needs no
scope, and its three outcomes are pre-computed above.

---

## 9. What stays unknown

1. **The tone capacitors' schematic value.** 6.8 nF is the article's statement [2]; no net in
   `design/board-inventory.md` names C2/C3 (they are on pins 9–12 / 18–21, which the inventory does
   extract, but the passive is not). A photo of the board or the parts list settles it.
2. **Which pin the DMA/MF004 sum enters.** The article puts the sum at SELECT OUT → SELECT IN [2];
   the exact injection point (and whether it is AC-coupled there) is not in the record.
3. **The relative PSG/DMA level.** Not in the datasheet, not in the article, and Hatari's 3/4 is a
   calibration, not a derivation.
4. **The path polarity**, and therefore whether a mono sum of PSG and DMA cancels.
5. **1 Mbit/s vs 500 kHz.** The machine is documented at 1 Mbit/s [5], the part at 500 kHz max [1];
   nobody has published a capture of `MWK`.
6. **Codes 2 and 3 of the selector on real hardware.** The article says 2 cuts the PSG and 3 is
   reserved [2]; Hatari treats both as DMA-only. Consistent, unverified.

---

## 10. Sources

1. **National Semiconductor, LMC1992 — "Digitally-Controlled Stereo Tone and Volume Circuit with
   Four-Channel Input-Selector", document TL/H/10789.** Quoted from the scan in *National
   Semiconductor Application Specific Analog Products Databook 1995*, PDF pages 286–297 (pp. 1–12
   of the datasheet): <https://archive.org/download/NationalSemiconductor-ApplicationSpecificAnalogProductsDatabook1995OCR/NationalSemiconductor-ApplicationSpecificAnalogProductsDatabook1995OCR.pdf>.
   The standalone PDFs that the search engines index are dead: `farnell.com/datasheets/33122.pdf`
   returns 404 and `cs.utah.edu/.../LMC1992.pdf` returns 404 (both checked 2026-12-03). Sections
   used: General Description, Features, Electrical Characteristics, Pin Description, General
   Information, "Audio Mute", "Tone Control Response" (Figure 4 formulas), Table I, "Serial Data
   Format". The OCR of the same pages (searchable text) is at
   <https://archive.org/stream/NationalSemiconductor-ApplicationSpecificAnalogProductsDatabook1995OCR/NationalSemiconductor-ApplicationSpecificAnalogProductsDatabook1995OCR_djvu.txt>.
2. **"The Atari STE Hardware", ST Magazine n°44, September 1990** (HardmaSTer), English
   translation by DrCoolZic, <http://info-coach.fr/atari/hardware/STE-HW.php> — §"The GST Shifter"
   (the 11-bit message, the `$07FF` example, the four-input selector, the 6.8 nF tone capacitors,
   the four-outputs-two-used note).
3. **Hatari**, vendored read-only at `the-st/hatari/src/dmaSnd.c` and `sound.c`: the file header
   comment (l.41–93), `TONE_STEPS` (l.115), the volume tables (l.189–213), `DmaSnd_Reset` (l.245),
   `DmaSnd_Bass_Shelf`/`DmaSnd_Treble_Shelf` (l.1378–1418), `DmaSnd_Init_Bass_and_Treble_Tables`
   (l.1420), `DmaSnd_Set_Tone_Level` (l.1363), `DmaSnd_Apply_LMC` (l.699),
   `DmaSnd_InterruptHandler_Microwire` (l.1047), the Microwire read/write handlers (l.1188–1264).
4. **`the-st/design/board-inventory.md`** §3.14 (U508), §4 (nets `SNDCS`, `SNDIR`, `MWE`/`MWD`/
   `MWK`, `AUDIO L/R`).
5. **`the-st/research/gst-shifter-implementation.md`** §4.6 (one Microwire transfer) and
   **`the-st/research/ste-super-hires.md`** §3 (the 11-bit message; `$FF8922`/`$FF8924` as the
   Shifter's registers).
6. **`the-st/design/subsystems-spec.md`** §1, Sound row (`$FF8922`/`$FF8924` externally
   accessible; the Microwire controller owned by Sound, its pins on U401).

*No repo file was modified for this study; the numbers in the "inferred" rows were computed with
Hatari's own shelf coefficients and the datasheet's formulas.*
