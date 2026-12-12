// the-st — the drives' own noise (#233's follow-up, the owner's ask of 2026-12-12).
//
// A real 1040 STE's speaker never carried the floppy: the block is the PSG/DMA mix and the drive is
// mechanics. So this is the *page's* sound, played from four samples at the moments the Emulator reports —
// a disk going in or out, the spindle's two edges, a head step and a multi-track seek.
//
// The four samples are Steem SSE's (`3rdparty/DriveSound`, sampled by Stefan jL) and are distributed under
// the GPLv3, not this project's Apache licence: see NOTICE. The moments are the reference's own
// (`steem/floppy_drive.cpp`: `drive_startup` one-shot when the motor comes on, `drive_spin` looped while it
// turns, `drive_click` per track step, `drive_seek` through a multi-track seek).
//
// One gain node, fed by the same volume slider the machine's sound follows: `volume 0` is silence for
// everything, and the drive never outshouts the machine (a 0.6 ceiling).

const CEILING = 0.6;

export class DriveSounds {
  constructor(context) {
    this.context = context;
    this.volume = 1;
    this.gain = context.createGain();
    this.gain.gain.value = CEILING;
    this.gain.connect(context.destination);

    this.samples = new Map();
    this.spins = [null, null];
    this.loaded = false;
    this.muted = false;
  }

  // Four small files, decoded once. A missing one costs that sound and nothing else.
  async load() {
    const names = ['startup', 'spin', 'click', 'seek'];
    await Promise.all(names.map(async (name) => {
      try {
        const response = await fetch(`drive/drive_${name}.wav`);
        if (!response.ok) {
          return;
        }
        this.samples.set(name, await this.context.decodeAudioData(await response.arrayBuffer()));
      } catch (failure) {
        console.warn(`the-st: the ${name} sample did not load (${failure.message})`);
      }
    }));
    this.loaded = this.samples.size > 0;
  }

  setVolume(value) {
    this.volume = value;
    this.gain.gain.value = CEILING * value;
  }

  play(name, { loop = false, gain = 1, rate = 1 } = {}) {
    const buffer = this.samples.get(name);
    if (!buffer) {
      return null;
    }

    const source = this.context.createBufferSource();
    source.buffer = buffer;
    source.loop = loop;
    source.playbackRate.value = rate;

    const voice = this.context.createGain();
    voice.gain.value = gain;

    source.connect(voice).connect(this.gain);
    source.start();
    return source;
  }

  // One event from the Emulator: `{ drive, kind, tracks }`. **The state wins over the event** (#274): while
  // the page has decided there is no machine to hear, nothing starts — a `motor-on` that arrives for a dead
  // machine must not arm the loop the state is about to stop.
  sound(event) {
    if (this.muted) {
      return;
    }

    switch (event.kind) {
      case 'insert':
        // The lever's clunk: a real drive has no sample for it, and the click is the sound of its mechanism.
        this.play('click', { gain: 0.9 });
        break;

      case 'eject':
        this.play('click', { gain: 0.7, rate: 0.85 });
        break;

      case 'motor-on':
        this.play('startup');
        this.spin(event.drive, true);
        break;

      case 'motor-off':
        this.spin(event.drive, false);
        break;

      case 'step':
        // Steem scales the step's volume by the step; one track is one click.
        this.play('click', { gain: 0.55 });
        break;

      case 'seek':
        // A jump of more than one track is a rattle, not a click — and a longer jump rattles faster.
        this.play('seek', { gain: 0.6, rate: 1 + Math.min(event.tracks, 40) / 80 });
        break;

      default:
        break;
    }
  }

  spin(drive, turning) {
    if (drive !== 0 && drive !== 1) {
      return;
    }

    const current = this.spins[drive];
    if (turning && !current) {
      this.spins[drive] = this.play('spin', { loop: true, gain: 0.4 });
    } else if (!turning && current) {
      try {
        current.stop();
      } catch (failure) {
        // already stopped
      }
      this.spins[drive] = null;
    }
  }

  // **Silence is the state's, not an event's** (#274). `motor-off` is the polite stop — it arrives from a
  // machine that is alive to send it — and this is the guarantee: every loop stopped, the drive gain at 0,
  // nothing started until `wake()`. A machine that is powered off publishes no frame at all
  // (`MachineHost.Tick` returns before staging one), so the detector never computes the edge that would
  // have stopped the spindle: the page's last `motor-on` would loop for the life of the tab.
  silence() {
    this.muted = true;
    for (let drive = 0; drive < this.spins.length; drive++) {
      this.spin(drive, false);
    }
    this.gain.gain.value = 0;
  }

  // The machine is back: the drive gain follows the slider again. No loop resumes by itself — a fresh
  // `motor-on` is what starts one, and the state has to think the drive is turning before it says so.
  wake() {
    this.muted = false;
    this.gain.gain.value = CEILING * this.volume;
  }
}
