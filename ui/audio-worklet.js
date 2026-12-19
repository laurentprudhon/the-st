// the-st — the page's ring (`design/host-layer.md` §7, #233; jitter buffer and servo, #416).
//
// The Emulator resamples the machine's 250 kHz block to this context's rate and ships it with the
// frame. This processor owns the ring those samples are played from, on the device's own thread, so
// that a socket callback never touches the audio clock and the audio clock never waits for a socket.
//
// Three rules, all counted (`PcmRing` in the Emulator states them once; this is their transcription):
//   * the ring is a jitter buffer of three nominal frames plus one quantum (3 008 samples at 48 000,
//     2 774 at 44 100), steered to half fill by a tiny rate servo: the read cursor is fractional
//     (linear interpolation between two samples) and advances by 1 ± 0.1 %, following the device's
//     clock and the browser's delivery jitter — #416 measured a one-frame ring losing thousands of
//     samples an hour against 1–10 ms of delivery jitter;
//   * a starved ring writes ZEROS for the whole quantum, counts one underrun and returns — silence,
//     never a stall and never a click, because this thread may not wait for the main thread;
//   * a full ring drops its OLDEST samples for the newest and counts one overrun, so a page that fell
//     behind resynchronises to now instead of growing its latency past the depth.
//
// The depth is NOT the block's 5 008 entries — those are 250 kHz entries, and a ring sized from them
// would be 5.2 frames deep, 104 ms of latency where ADR 0018 §1 allows one.

const QUANTUM = 128;
const NOMINAL_FRAMES_PER_SECOND = 50;
const DEPTH_FRAMES = 3;
const SERVO_GAIN_PER_SAMPLE = 1e-5;
const SERVO_MAX_OFFSET = 0.001;

class TheSTRing extends AudioWorkletProcessor {
  constructor() {
    super();

    this.depth = (DEPTH_FRAMES * Math.floor(sampleRate / NOMINAL_FRAMES_PER_SECOND)) + QUANTUM;
    this.target = this.depth / 2;
    this.ring = new Float32Array(this.depth * 2);
    this.start = 0;
    this.count = 0;
    this.cursor = 0;          // fractional read cursor, in samples from `start`

    this.underruns = 0;
    this.overruns = 0;
    this.dropped = 0;
    this.played = 0;
    this.pushed = 0;
    this.quanta = 0;

    // The main thread posts one frame's PCM a frame. A malformed one must not kill the audio thread,
    // so the handler catches: the quantum is silence either way, and the ring's counters stay honest.
    this.received = 0;
    this.rejected = 0;
    this.port.onmessage = (event) => {
      this.received += 1;
      try {
        this.push(event.data.pcm);
      } catch (failure) {
        this.rejected += 1;
      }
    };
  }

  // One frame's PCM: interleaved 16-bit stereo, as the wire carried it. A frame deeper than the ring
  // keeps its newest samples; a full ring drops its oldest to make room.
  push(pcm) {
    if (!pcm || pcm.length === 0) {
      return;
    }

    let samples = pcm.length >> 1;

    if (samples > this.depth) {
      pcm = pcm.subarray((samples - this.depth) * 2);
      samples = this.depth;
    }

    const room = this.depth - this.count;
    if (samples > room) {
      const dropped = samples - room;
      this.start = (this.start + dropped) % this.depth;
      this.count -= dropped;
      this.cursor = Math.max(0, this.cursor - dropped);
      this.dropped += dropped;
      this.overruns += 1;
    }

    let slot = (this.start + this.count) % this.depth;
    for (let index = 0; index < samples; index++) {
      this.ring[slot * 2] = pcm[index * 2] / 32768;
      this.ring[(slot * 2) + 1] = pcm[(index * 2) + 1] / 32768;
      slot = (slot + 1) % this.depth;
    }

    this.count += samples;
    this.pushed += samples;
  }

  process(inputs, outputs) {
    const channels = outputs[0];
    const left = channels[0];
    const right = channels.length > 1 ? channels[1] : null;
    const frames = left.length;

    const error = this.count - this.target;
    const rateOffset = Math.max(-SERVO_MAX_OFFSET, Math.min(SERVO_MAX_OFFSET, error * SERVO_GAIN_PER_SAMPLE));
    const rate = 1 + rateOffset;

    let cursor = this.cursor;
    let filled = 0;

    while (filled < frames) {
      if (cursor >= this.count) {
        break;
      }

      const index = Math.floor(cursor);
      const slot = (this.start + index) % this.depth;
      let l = this.ring[slot * 2];
      let r = this.ring[(slot * 2) + 1];

      if (index + 1 < this.count) {
        const fraction = cursor - index;
        const nextSlot = (this.start + index + 1) % this.depth;
        l += (this.ring[nextSlot * 2] - l) * fraction;
        r += (this.ring[(nextSlot * 2) + 1] - r) * fraction;
      }

      left[filled] = l;
      if (right) {
        right[filled] = r;
      }
      filled += 1;
      cursor += rate;
    }

    // A quantum the ring could not fill is silence — counted, not waited for.
    let starved = false;
    for (let index = filled; index < frames; index++) {
      left[index] = 0;
      if (right) {
        right[index] = 0;
      }
      starved = true;
    }

    let consumed = Math.floor(cursor);
    if (consumed > this.count) {
      consumed = this.count;
    }
    if (consumed < 0) {
      consumed = 0;
    }

    this.start = (this.start + consumed) % this.depth;
    this.count -= consumed;
    this.cursor = this.count === 0 ? 0 : cursor - consumed;
    this.played += filled;

    if (starved) {
      this.underruns += 1;
    }

    // The status bar's reading, every ~85 ms (32 quanta) — the page draws what this thread measured,
    // never a number it worked out for itself.
    this.quanta += 1;
    if (this.quanta >= 32) {
      this.quanta = 0;
      this.port.postMessage({
        underruns: this.underruns,
        overruns: this.overruns,
        dropped: this.dropped,
        ring: this.count,
        depth: this.depth,
        played: this.played,
        pushed: this.pushed,
        received: this.received,
        rejected: this.rejected
      });
    }

    return true;
  }
}

registerProcessor('the-st-ring', TheSTRing);
