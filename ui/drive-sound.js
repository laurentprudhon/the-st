// the-st — the drives' own noise (#233's follow-up, the owner's ask of 2026-12-12).
//
// A real 1040 STE's speaker never carried the floppy: the block is the PSG/DMA mix and the drive is
// mechanics. So this is the *page's* sound, played from four samples at the moments the Emulator reports —
// a disk going in or out, the spindle's two edges, a head step and a multi-track seek.
//
// The four samples are Steem SSE's (`3rdparty/DriveSound`, sampled by Stefan jL) and are distributed under
// the GPLv3, not this project's Apache licence: see NOTICE. The moments are the reference's own
// (`steem/floppy_drive.cpp`): `drive_startup` one-shot when the motor comes on, `drive_spin` looped while it
// turns, `drive_click` per track step, `drive_seek` through a multi-track seek — and, since #419, the
// reference's own voice rules too:
//   * **one voice per drive and sample.** Steem keeps one fixed buffer per sound and restarts it; it never
//     layers copies. The page used to create a fresh BufferSource per event, so the four-to-eight seeks of a
//     recalibration played four-to-eight overlapping copies of the full 0.84 s rattle — the loud parasite of
//     the 2026-12-19 sitting;
//   * **the rattle is a loop, not a one-shot.** Steem's `drive_seek` loops for as long as the carriage moves
//     (`DSBPLAY_LOOPING`, frequency from the step rate, stopped at the end of the command). The page keeps one
//     looping seek voice per drive, re-pitched with the distance, and stops it about 6 ms a track after the
//     last seek event; a step ends the loop and clicks, as the reference's end-of-seek click does;
//   * **the whirr is the disk's.** Steem's START needs `bDiskInDrive` and MOTOR needs `!Empty()`: an empty
//     drive's probe clicks, but there is no medium for it to spin up.
//
// One gain node, fed by the same volume slider the machine's sound follows: `volume 0` is silence for
// everything, and the drive never outshouts the machine (a 0.6 ceiling).

const CEILING = 0.6;

export class DriveSounds {
  constructor(context, version = '') {
    this.context = context;
    this.version = version;
    this.volume = 1;
    this.gain = context.createGain();
    this.gain.gain.value = CEILING;
    this.gain.connect(context.destination);

    this.samples = new Map();
    this.spins = [null, null];
    this.seeks = [null, null];
    this.voices = new Map();        // `${drive}:${sample}` → the one live voice of that sound
    this.present = [false, false];  // what `drive-views` last said each drive holds
    this.loaded = false;
    this.muted = false;
  }

  // Four small files, decoded once. A missing one costs that sound and nothing else.
  async load() {
    const names = ['startup', 'spin', 'click', 'seek'];
    const suffix = this.version === '' ? '' : `?v=${encodeURIComponent(this.version)}`;   // #420
    await Promise.all(names.map(async (name) => {
      try {
        const response = await fetch(`drive/drive_${name}.wav${suffix}`);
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

  // A drive holding a disk or not, from the `drive-views` projection: the spindle's whirr is the disk's.
  setPresent(drive, present) {
    if (drive === 0 || drive === 1) {
      this.present[drive] = present === true;
    }
  }

  play(name, { loop = false, gain = 1, rate = 1, drive = 0 } = {}) {
    const buffer = this.samples.get(name);
    if (!buffer) {
      return null;
    }

    // One voice per drive and sample (#419): starting a sound that is already playing restarts it from the
    // start, as the reference's fixed buffer does, and never stacks a second copy on top of the first.
    const key = `${drive}:${name}`;
    const previous = this.voices.get(key);
    if (previous) {
      try {
        previous.stop();
      } catch (failure) {
        // not started, or already ended
      }
    }

    const source = this.context.createBufferSource();
    source.buffer = buffer;
    source.loop = loop;
    source.playbackRate.value = rate;

    const voice = this.context.createGain();
    voice.gain.value = gain;

    source.connect(voice).connect(this.gain);
    source.onended = () => {
      if (this.voices.get(key) === source) {
        this.voices.delete(key);
      }
    };
    this.voices.set(key, source);
    source.start();
    return source;
  }

  // The carriage's rattle: one looping voice per drive, like Steem's SEEK buffer (#419). The detector
  // answers a seek as the head's move across one frame, so a multi-track seek arrives as a few events a frame
  // apart; this keeps the loop running, re-pitches it with the distance, and puts its stop about 6 ms a
  // track ahead (a 3 ms step plus settle) — the loop ends when the head has arrived.
  seek(drive, tracks) {
    if (drive !== 0 && drive !== 1) {
      return;
    }

    const distance = Math.min(Math.max(Math.abs(tracks), 1), 40);
    const rate = 1 + distance / 80;
    const hold = Math.max(0.025, Math.min(0.5, distance * 0.006));

    let voice = this.seeks[drive];
    if (!voice) {
      voice = this.play('seek', { loop: true, gain: 0.6, rate, drive });
      if (!voice) {
        return;
      }
      this.seeks[drive] = voice;
      voice.addEventListener('ended', () => {
        if (this.seeks[drive] === voice) {
          this.seeks[drive] = null;
        }
      });
    } else {
      voice.playbackRate.setValueAtTime(rate, this.context.currentTime);
    }

    try {
      voice.stop(this.context.currentTime + hold);
    } catch (failure) {
      // ended under us: the next seek event starts a fresh loop
    }
  }

  stopSeek(drive) {
    if (drive !== 0 && drive !== 1) {
      return;
    }

    const voice = this.seeks[drive];
    if (voice) {
      try {
        voice.stop();
      } catch (failure) {
        // already stopped
      }
      this.seeks[drive] = null;
    }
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
        this.play('click', { drive: event.drive, gain: 0.9 });
        break;

      case 'eject':
        this.play('click', { drive: event.drive, gain: 0.7, rate: 0.85 });
        break;

      case 'motor-on':
        // No disk, no spin-up: the reference gates START on `bDiskInDrive` and MOTOR on `!Empty()`.
        if (this.present[event.drive]) {
          this.play('startup', { drive: event.drive });
          this.spin(event.drive, true);
        }
        break;

      case 'motor-off':
        this.stopSeek(event.drive);
        this.spin(event.drive, false);
        break;

      case 'step':
        // The end of a seek is a click too: the loop stops and the stepper sounds once (Steem's
        // `SoundStop(SEEK)` + `SoundStep(TRUE)`).
        this.stopSeek(event.drive);
        this.play('click', { drive: event.drive, gain: 0.55 });
        break;

      case 'seek':
        this.seek(event.drive, event.tracks);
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
      this.spins[drive] = this.play('spin', { loop: true, gain: 0.4, drive });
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
      this.stopSeek(drive);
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
