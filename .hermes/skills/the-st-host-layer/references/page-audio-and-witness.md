# The page's sound, and the two instruments that see it

Depth for a host ticket that touches the sound path (`TheST.Emulator/Audio/`, the frame message, `ui/`). The
always-on rules are in SKILL.md; this file is the numbers, the two witnesses, and the traps in the instruments
that found the bugs no harness row could.

## 1. The shape, one line a stage

`Sound.Block` (16-bit stereo, one entry a PSG tick, 250 000 entries a second) → `BlockResampler` at the page's
rate → master gain, applied where a sample enters the resampler's ring → the frame's PCM on the wire (version 2)
→ the page's worklet ring → the device.

| figure | value |
|---|---|
| a colour block | 5 008 entries (641 024 ticks ÷ 128) |
| the same block, resampled | 962 samples at 48 000 Hz, 884 at 44 100 (blocks alternate one lower: the 32.32 phase carries) |
| the worklet ring's depth | 3 × (rate/50) + 128 → **3 008 / 2 774 output samples** (three nominal frames + a quantum) |
| the ring's target fill | half the depth — 1 504 / 1 387; a pushed frame sawtooths it by 962 / 884 samples |
| the servo | fractional cursor (linear interpolation), rate 1 + clamp(fill − target) × 10⁻⁵, clamped to ±0.1 % |
| headroom at the walls | ~1 023 samples (~21 ms) either side at 48 000 Hz |
| the frame message | 42-byte header, then rects (8 B each), payload, PCM (4 B a sample) |
| a still screen with sound | 3 886 B at 44 100 Hz (42 + 4 × 961) against 954 240 B for a full picture |
| the device's own count | `n × frameTicks × rate ÷ 32 000 000` samples after n frames |

## 2. The ring's rules

- **Depth** is three nominal frames plus one device quantum, in output samples, held at **half fill** by a
  ±0.1 % **rate servo** on a fractional read cursor. Never the block's entry count. One frame plus a quantum
  (the first version, 1 088 / 1 010) leaves 2.6 ms of jitter headroom — less than a browser's delivery jitter
  and the host timer's drift, so the fill repeatedly hits both walls (thousands of counted drops an hour, and
  every drop is a click: sampled PSG level-DAC music is loud and dense, so it sounds like a loud parasite).
- **Starved**: a quantum the ring cannot fill is zeros plus one underrun, and the handler returns — the audio
  thread may not wait for the socket.
- **Overflow**: the oldest samples go, exactly the overflow, counted as one overrun; the samples not yet played
  are kept, so latency never grows past the depth and never collapses below it.
- **One statement, one transcription**: a C# ring type in the Emulator states the rule so the harness can grade
  it headlessly, and `ui/audio-worklet.js` transcribes it. Keep the two in step; the page's status line draws
  what the worklet measured (underruns, overruns, occupancy, depth), never a number the main thread invented.
- **A loop's stop condition is the machine's state, not an event that may never arrive.** The drives' motor
  sample loops until `motor-off` — and that edge is computed from *published frames*, so a machine that is
  powered off, or a socket that closed, never sends it: the spindle plays for ever. Stop every loop and mute the
  drive gain on `status.power === 'off'` and on a lost socket, and keep `motor-off` as the ordinary path rather
  than the only one. The same reading covers "the sound still comes while the machine is off": the first suspect
  is a page loop, the second a pump that published a block for a dead machine (which `Tick`'s `false` should
  make impossible — prove which one he heard before filing).

## 3. The rate, and when the resampler is rebuilt

The first `hello` carries a **guess** (48 000), because a context's real `sampleRate` exists only after a
gesture. The page creates the `AudioContext` at the first pointer/key gesture, reads `context.sampleRate`, and
re-hellos; the shell compares the session's rate with the resampler's *every frame* and re-creates the resampler
on a change (the phase resets — treat it as the page's starting click, not a defect). Per-connection ownership
is what makes this work: one session per connection means two pages at 44 100 and 48 000 are two steps, and the
rest of the process (the machine, the command set, the geometry's drawing area) stays shared.

## 4. Witness 1 — the page's own frame stream

No harness row sees what the shell writes. Inject a recorder *before* the page's script runs, then navigate:

```python
src = """(() => {
  window.__frames = [];
  const add = WebSocket.prototype.addEventListener;
  WebSocket.prototype.addEventListener = function (type, listener, options) {
    if (type === 'message' && typeof listener === 'function') {
      const wrapped = function (event) {
        if (event.data instanceof ArrayBuffer) {
          const v = new DataView(event.data);
          const rects = v.getUint16(32, true), payload = v.getUint32(34, true), pcm = v.getUint32(38, true);
          let peak = 0; const base = 42 + rects * 8 + payload;
          for (let at = base; at + 1 < base + pcm * 4; at += 2) {
            const s = Math.abs(v.getInt16(at, true)); if (s > peak) peak = s;
          }
          window.__frames.push({ version: v.getUint16(4, true), rects, payload, pcm,
                                 bytes: event.data.byteLength, peak });
        }
        return listener.call(this, event);
      };
      return add.call(this, type, wrapped, options);
    }
    return add.call(this, type, listener, options);
  };
})()"""
cdp('Page.addScriptToEvaluateOnNewDocument', source=src)
goto_url(page_url)   # then js('JSON.stringify(window.__frames.slice(0, 4))')
```

What a healthy page prints: `{version: 2, rects: 1, payload: 954240, pcm: 962}` for a frame that changed, then
`{rects: 0, payload: 0, pcm: 961, bytes: 3886}` for every idle frame. **`peak` separates "the transport works"
from "the machine is making a sound"**: on an idle guest every word is 0, which is not a defect.

Traps: the registered scripts **accumulate** — every reload runs every script you ever added, so several
recorders fire at once and their arrays disagree; keep one, or key each on a distinct `window.__name`. And a
**second WebSocket to `/seam` is not a frame witness**: the mailbox is one slot for the process, so the page's
pump takes the frames and the second connection sees a fraction (in one run, none).

## 5. Witness 2 — the worklet's counters

Subclass the node before the page's script runs, and read the stats the worklet posts:

```python
src = """(() => {
  window.__stats = [];
  const RealNode = window.AudioWorkletNode;
  window.AudioWorkletNode = class extends RealNode {
    constructor(context, name, options) {
      super(context, name, options);
      window.__node = this;
      this.port.addEventListener('message', (event) => window.__stats.push(event.data));
      this.port.start();
    }
  };
})()"""
```

`addEventListener` + `start()`, **not** `onmessage`: the page assigns its own `onmessage` after the constructor
returns, so a capture set there is silently replaced. Then `js('JSON.stringify(window.__stats.slice(-2))')`.

Reading it: `pushed = played + ring + dropped` must close within the fractional cursor's one-sample carry, and
`received` should track the frame count (one push a frame, `rejected` 0). With the servo and the host's absolute
pacing a headless Chromium page drains cleanly: no new underruns and zero overruns over tens of seconds of
music, the fill oscillating around the target. **If instead the counters climb steadily, suspect the host's
pacing or the ring's depth — measure frame arrivals on the wire before blaming the page or the machine.** The
initial warm-up quanta before the first frame arrives count a few underruns once; they do not grow.
Smoothness and pitch on a real device are the owner's listening row, never a container's counters.

**A synthetic gesture consumes the page's one-shot unlock.** `window.addEventListener('pointerdown', startAudio,
{ once: true })` fires for a dispatched `PointerEvent` too: it creates a `suspended` `AudioContext`, removes the
listener, and every later real click then does nothing while the status bar stays `audio —`. In a headless probe,
reload the page and make the *first* gesture a real `Input.dispatchMouseEvent` mousePressed/mouseReleased on the
canvas (however tiny its CSS size — the click still lands); the context then resumes and `#status-audio` shows the
ring depth and counters. That depth (`ring N/2774` at 44 100 Hz against an old `…/1088`) is also the quickest
way to tell which `audio-worklet.js` a browser actually loaded after a server restart.

## 6. The bugs these two instruments found

1. A span built from a returned *sample* count carried half a frame (`pcm 442` where 44 100 Hz means 884), and
   every harness row stayed green: the pump is the shell's.
2. A carried phase clamped at zero at each block boundary lost a half-sample a frame (108 samples a minute at
   48 000 Hz), so the page's ring starved every ~70 s while every single-block arithmetic row passed.
3. The shell paced its frames on a `PeriodicTimer`, so each 2–7 ms tick was added to the period: 49.594 fps
   against the raster's 49.92 and 47 627 samples/s against 48 000. Together with a 1 088-sample ring that is
   why every sound crackled and sampled music was mangled; absolute `Stopwatch` deadlines (49.924 fps) plus a
   3 008-sample servo-held jitter buffer took the live page to zero overruns and no new underruns.

## 7. Witness 3 — the drives' loops, as the audio graph sees them

A loop that plays too long is invisible both on the wire (its samples come from a `BufferSource`, not from a
frame) and in the status bar. Wrap the sources and watch the two calls:

```python
src = """(() => {
  window.__audio = [];
  const proto = AudioBufferSourceNode.prototype, start = proto.start, stop = proto.stop;
  proto.start = function (...a) { window.__audio.push({ev: 'start', loop: this.loop, at: Math.round(performance.now())}); return start.apply(this, a); };
  proto.stop  = function (...a) { window.__audio.push({ev: 'stop',  loop: this.loop, at: Math.round(performance.now())}); return stop.apply(this, a); };
  window.__probe = 'audio';
})();"""
cdp('Page.addScriptToEvaluateOnNewDocument', source=src)
goto_url(page_url)
```

One entry per call with `loop` and a timestamp is the whole instrument: a `motor-on` shows a `start` with
`loop: true`, `motor-off` — or the page's own `silence()` — shows its `stop`, and the gap between them is the
reading. It is what separates "the loop never stopped" from "the loop stopped late", and it needs no audio
device to be audible.

Three traps:

- **Prove the injection ran before believing a quiet log.** A document-start script that throws on any one
  statement leaves no trace at all, and the empty array then reads as "the page did nothing". Keep a
  `window.__probe = '<name>'` in the same script and read it after navigating; only then trust the arrays.
  (Touching `AudioContext.prototype` at document-start is one statement that does throw where the node
  prototypes are fine.)
- **A doubled log is the injection, not the page.** Every registration accumulates across reloads (see §4), so
  one `start` shows twice and the counts lie while the *shape* is right: read the sequence, not the tally, and
  register once per run.
- **Drive the machine, not just the page.** The sources only start if the guest asks for them: a disk in the
  drive (the host's `disk-insert`) makes TOS spin the motor and read the boot sector, which is where the
  `motor-on` and its loop come from. A page with no disk in it has no loop to watch.
