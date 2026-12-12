// the-st — the page (ADR 0020, `design/host-layer.md` §2, §3, §8).
//
// The page owns a small interface and nothing else: it says `hello`, sends `post`, `command` and
// `projection`, and draws what `frame` gives it. It never names the machine, never reads a chip and never
// holds a clock — the frame's time is the backend's number, shipped with the frame.
//
// Two drawing rules live here because they are presentation and not the machine's:
//   * the crop and the line doubling of §5 — one `drawImage` from the offscreen buffer at the integer
//     zoom, with `imageSmoothingEnabled = false`, so no pixel is ever resampled;
//   * `putImageData` per rect into the offscreen buffer, 1:1 — `putImageData` ignores the canvas
//     transform, which is exactly why the zoom is a `drawImage` and not a `scale`.

import { DriveSounds } from './drive-sound.js';

const MAGIC = 'TSTF';
const HEADER = 42;
const RECT = 8;

const canvas = document.getElementById('screen');
const context = canvas.getContext('2d', { alpha: false });
const offscreen = document.createElement('canvas');
const source = offscreen.getContext('2d', { alpha: false });

let socket = null;
let geometry = null;          // the screen-geometry projection, as the server answered it
let raster = null;            // { columns, rows } of the buffer the page holds
let frameCount = 0;
let frameMs = 0;
let lastFrameAt = 0;
let greeted = false;
let machineState = 'off';   // off | running | paused — the projection's word, and the bar's
let nextId = 1;
const pending = new Map();

// The page's audio (§7, #233). The rate is a guess until an `AudioContext` exists — the browser tells
// the truth only once one does, and one needs a gesture — so the first hello says 48 000 and the page
// re-hellos at the context's own rate: the server builds a resampler per connection, at that rate.
let audioRate = 48000;
const audio = { context: null, node: null, ready: false };

// The drives' own noise (#233's follow-up): four samples the Emulator's events trigger. It shares the
// machine's `AudioContext` and follows the same volume slider; see `ui/drive-sound.js`.
let driveSounds = null;

const query = new URLSearchParams(location.search);
const token = query.get('token') ?? '';

// ---- the seam ----------------------------------------------------------------------------------

function connect() {
  const scheme = location.protocol === 'https:' ? 'wss' : 'ws';
  const url = `${scheme}://${location.host}/seam${token ? `?token=${encodeURIComponent(token)}` : ''}`;
  socket = new WebSocket(url);
  socket.binaryType = 'arraybuffer';

  socket.addEventListener('open', () => {
    // The socket's own extensions, reported rather than assumed: §3's claim is that the wire is
    // deflated, and an empty string here means every frame crosses three times too big. It is the
    // console's line, not the status bar's (#265).
    console.log(`the-st: wire ${socket.extensions || 'none'}`);
    hello();
    greeted = true;
  });

  socket.addEventListener('message', (event) => {
    if (event.data instanceof ArrayBuffer) {
      drawFrame(event.data);
      return;
    }
    receive(JSON.parse(event.data));
  });

  socket.addEventListener('close', () => {
    greeted = false;
    syncDrives();                    // a closed seam is "no machine": every loop stops (#274)
    note('the seam is closed — reconnecting');
    setTimeout(connect, 2000);
  });

  socket.addEventListener('error', () => socket.close());
}

function send(message) {
  if (socket && socket.readyState === WebSocket.OPEN) {
    socket.send(JSON.stringify(message));
  }
}

// One `hello`: the page's own facts at connect — the rate its audio context runs at (a guess until one
// exists), the drawing area the geometry answers for, and the extensions the socket negotiated. It is
// sent again on a resize and when the real rate arrives: the server's rate is per connection (§2.3, §7).
function hello() {
  send({
    type: 'hello',
    id: nextId++,
    audioRate,
    width: Math.max(320, Math.floor(window.innerWidth * 0.8)),
    height: Math.max(240, Math.floor(window.innerHeight * 0.6)),
    extensions: socket && socket.extensions ? socket.extensions : ''
  });
}

// One `post`: the page's input, as the seam takes it (`design/host-layer.md` §2.1). The session is the
// only clock that matters — `at` is this page's own number and is kept for the log, never used to stamp
// a machine event (`design/input-path.md` §7).
function post(events) {
  if (events.length > 0) {
    send({ type: 'post', id: nextId++, events });
  }
}

function receive(message) {
  switch (message.type) {
    case 'welcome': {
      // The welcome names the shell's version and its tube; the tube has its own selector now (#260), so the
      // bar keeps only the version and the selector is set from the `status` projection.
      document.getElementById('status-version').textContent = message.version;
      const monitor = document.getElementById('monitor');
      if (monitor && message.monitor) {
        monitor.value = message.monitor;
      }
      askGeometry();
      askProjections();
      break;
    }

    case 'projection-answer':
      if (pending.has(message.id)) {
        pending.get(message.id)(message);
        pending.delete(message.id);
      }
      break;

    case 'command-answer':
      if (pending.has(message.id)) {
        pending.get(message.id)(message);
        pending.delete(message.id);
      }
      if (!message.ok) {
        note(`refused: ${message.error}`);
      }
      askProjections();
      break;

    case 'upload-ack':
      if (pending.has(message.id)) {
        pending.get(message.id)(message);
        pending.delete(message.id);
      }
      break;

    case 'drive-sound':
      if (driveSounds) {
        for (const sound of message.sounds ?? []) {
          driveSounds.sound(sound);
        }
      }
      break;

    case 'error':
      note(`seam: ${message.error}`);
      break;

    case 'post-ack':
    default:
      break;
  }
}

function projection(kind) {
  return new Promise((resolve) => {
    const id = nextId++;
    pending.set(id, resolve);
    send({ type: 'projection', id, kind });
    setTimeout(() => {
      if (pending.delete(id)) {
        resolve(null);
      }
    }, 3000);
  });
}

function command(name, argument) {
  const id = nextId++;
  pending.set(id, (answer) => {
    if (answer.ok && answer.value) {
      applyCommand(name, answer.value);
    }
  });
  send({ type: 'command', id, name, arg: argument === undefined || argument === null ? null : String(argument) });
}

// What a verb's answer changes on the page. The two sockets (#232) and the two drives (#234): there is
// one pad, so choosing a socket unplugs the other, and a mount's answer *is* the drive-views object the
// page draws — the page mirrors the seam rather than deciding (ADR 0017 §3.7: the socket is session
// state, and so is the disk in a drive).
function applyCommand(name, value) {
  if (name === 'disk-insert' || name === 'disk-eject') {
    showDrives(value);
    return;
  }

  if (name !== 'port0' && name !== 'port1') {
    return;
  }

  const port0 = document.querySelector('select[data-command="port0"]');
  const port1 = document.querySelector('select[data-command="port1"]');
  if (port0 && value.port0) {
    port0.value = value.port0;
  }
  if (port1 && value.port1) {
    port1.value = value.port1;
  }
  // (the `pad unplugged` sentence is gone: the two selects are the whole truth — #261 owns the host's pads)
}

// ---- the projections ----------------------------------------------------------------------------

async function askGeometry() {
  const answer = await projection('screen-geometry');
  if (!answer || !answer.value) {
    return;
  }
  geometry = answer.value;
  layout();
}

async function askProjections() {
  const status = await projection('status');
  if (status && status.value) {
    showStatus(status.value);
  }

  const identity = await projection('machine-identity');
  if (identity && identity.value) {
    // **The machine, not its plumbing** (#265): the OS, its version and its language in place of the image's
    // file name. The seam answers all three; a tree that describes no image answers an em dash for each.
    document.getElementById('status-version').textContent = identity.value.emulator;
    document.getElementById('status-model').textContent = identity.value.model;
    document.getElementById('status-image').textContent =
      `${identity.value.os} ${identity.value.osVersion} · ${identity.value.language}`;
  }

  const drives = await projection('drive-views');
  if (drives && drives.value) {
    showDrives(drives.value);
  }

  const store = await projection('store');
  if (store && store.value) {
    showStore(store.value);
  }
}

// One column per position the image's table names (`keyboard-table`, `the-st/keyboard-table/2`): the
// unshifted character the key prints, and — where the shifted column prints a different one — that
// character above it. The grouping is the image's, so a French image draws its own keyboard.
async function askKeyboard() {
  const answer = await projection('keyboard-table');
  if (!answer || !answer.value || !answer.value.rows || answer.value.rows.length === 0) {
    return;
  }
  const keys = document.getElementById('keys');
  keys.replaceChildren(...answer.value.rows.map((row) => {
    const cell = document.createElement('span');
    const hasShift = row.shift !== null;
    cell.className = `key${hasShift ? ' shift' : ''}${row.plain === ' ' ? ' space' : ''}`;
    if (row.plain !== null) {
      cell.append(row.plain === ' ' ? '␣' : label(row.plain));
    }
    if (hasShift) {
      const alternative = document.createElement('b');
      alternative.textContent = label(row.shift);
      cell.append(alternative);
    }
    cell.title = `position ${row.position} (${row.block}) — ${answer.value.layout}: ` +
      `${row.plain === null ? 'shift only' : label(row.plain)}` +
      (hasShift ? ` / Shift ${label(row.shift)}` : '');
    return cell;
  }));
}

// A character as a key's legend: a control key has no glyph, and the table's own names are the ones the
// machine's keyboard carries.
function label(character) {
  switch (character) {
    case '\r': return '⏎';
    case '\t': return '⇥';
    case '\b': return '⌫';
    default: return character;
  }
}

// ---- the frame ----------------------------------------------------------------------------------

function drawFrame(buffer) {
  const view = new DataView(buffer);
  const magic = String.fromCharCode(view.getUint8(0), view.getUint8(1), view.getUint8(2), view.getUint8(3));
  if (magic !== MAGIC || view.getUint16(4, true) !== 2) {
    note(`bad frame: magic '${magic}', version ${view.getUint16(4, true)}`);
    return;
  }

  const columns = view.getUint16(8, true);
  const rows = view.getUint16(10, true);
  const rects = view.getUint16(32, true);
  frameMs = view.getFloat64(24, true);
  frameCount = view.getUint32(12, true);
  lastFrameAt = performance.now();     // the drives' sound lives and dies with this clock (#274)
  syncDrives();

  if (!raster || raster.columns !== columns || raster.rows !== rows) {
    raster = { columns, rows };
    offscreen.width = columns;
    offscreen.height = rows;
    setWaiting('');
  }

  let at = HEADER + (rects * RECT);
  const pictureEnd = HEADER + (rects * RECT) + view.getUint32(34, true);

  // The PCM rides after the picture (§3.1), and it is handed to the worklet **before** the pixels are
  // drawn: the ring is the one deadline on this page, and a blit is milliseconds it would spend starving.
  // A still screen sends no rectangle and its sound still arrives, so `rects` may be 0 here.
  feedAudio(buffer, pictureEnd, view.getUint32(38, true));

  for (let index = 0; index < rects; index++) {
    const base = HEADER + (index * RECT);
    const x = view.getUint16(base, true);
    const y = view.getUint16(base + 2, true);
    const width = view.getUint16(base + 4, true);
    const height = view.getUint16(base + 6, true);
    const length = width * height * 4;
    if (at + length > pictureEnd) {
      note('bad frame: a rect overruns the payload');
      return;
    }

    // One `putImageData` per rect, straight into the buffer the machine committed — no transform, no
    // scaling, because `putImageData` writes device pixels 1:1.
    const pixels = new ImageData(new Uint8ClampedArray(buffer, at, length), width, height);
    source.putImageData(pixels, x, y);
    at += length;
  }

  present();
  showFrame();
}

function present() {
  if (!geometry || !raster) {
    return;
  }

  const zoom = geometry.zoom;
  const width = geometry.window.width * zoom;
  const height = geometry.window.height * zoom;
  if (canvas.width !== width || canvas.height !== height) {
    canvas.width = width;
    canvas.height = height;
    canvas.style.width = `${width}px`;
    canvas.style.height = `${height}px`;
  }

  context.imageSmoothingEnabled = false;
  context.clearRect(0, 0, width, height);

  // §5's two drawing rules in one call: the crop is the projection's source rect, and the zoom is the
  // destination's multiple. Colour rows double on the way because the source rect holds half of them.
  context.drawImage(
    offscreen,
    geometry.source.x, geometry.source.y, geometry.source.width, geometry.source.height,
    0, 0, width, height
  );
}

function layout() {
  if (!geometry) {
    return;
  }
  present();
}

// ---- the sound (§7, #233) ------------------------------------------------------------------------
//
// The Emulator resamples the machine's block, applies the master gain and ships the samples with the
// frame; this page plays them from a ring its own `AudioWorklet` owns. Nothing here scales a sample —
// the gain is the Emulator's (ADR 0018 §2) — and nothing here waits: a starved ring is silence plus a
// counter, never a stall of the picture or of the machine.
//
// The context is created at the first gesture, because the browser will not run one before that, and it
// is created at its own `sampleRate` — the one number this page could not know earlier. `audioRate`
// becomes that rate and the page re-hellos, so the server's resampler is built for this device instead
// of for the 48 000 guess (§2.3).

function startAudio() {
  if (audio.context) {
    if (audio.context.state === 'suspended') {
      audio.context.resume();
    }
    return;
  }

  const Context = window.AudioContext || window.webkitAudioContext;
  if (!Context) {
    note('no AudioContext — the machine is silent');
    return;
  }

  const context = new Context();
  const rate = context.sampleRate;
  audio.context = context;

  context.audioWorklet.addModule('audio-worklet.js').then(() => {
    const node = new AudioWorkletNode(context, 'the-st-ring', {
      numberOfInputs: 0,
      numberOfOutputs: 1,
      outputChannelCount: [2]
    });
    node.port.onmessage = (event) => showAudio(event.data);
    node.connect(context.destination);
    audio.node = node;
    audio.ready = true;
    context.resume();

    driveSounds = new DriveSounds(context);
    driveSounds.setVolume(Number(document.getElementById('volume')?.value ?? 100) / 100);
    driveSounds.load();
    drivesSilent = true;             // nothing has started, and the state decides when it may
    syncDrives();

    if (rate !== audioRate) {
      audioRate = rate;
      if (greeted) {
        hello();
      }
    }
  }).catch((failure) => note(`audio: ${failure.message}`));
}

// One frame's PCM, handed to the worklet as a transferable `Int16Array`. The wire is 16-bit, so nothing
// is converted here but the copy: the worklet divides by 32 768 on its own thread, where the multiply
// costs nothing and this thread's per-frame work stays a copy and a post.
function feedAudio(buffer, at, samples) {
  if (!audio.ready || samples === 0) {
    return;
  }

  const pcm = new Int16Array(samples * 2);
  pcm.set(new Int16Array(buffer, at, samples * 2));
  audio.node.port.postMessage({ pcm }, [pcm.buffer]);
}

// The worklet's own reading — its ring, its underruns, its overruns. Two counters, one cause: this is
// the page's half of a frame the mailbox dropped, and the server's resampler counts the other half.
function showAudio(stats) {
  const cell = document.getElementById('status-audio');
  if (!cell) {
    return;
  }

  cell.textContent = `audio ${stats.underruns} underrun(s) · ring ${stats.ring}/${stats.depth}` +
    (stats.overruns > 0 ? ` · ${stats.overruns} overrun(s)` : '');
}

// **The drives' voice belongs to the machine's state, not to an event** (#274). His report was two
// sentences with one cause: "the drive motor sample plays, but then never stops", and "while the machine
// is powered off, the sound seems to still be coming to the page". The spindle's loop was stopped only by
// `motor-off`, and the edge that would send it is computed from published frames — a machine that is off
// publishes none (`MachineHost.Tick` returns before staging one), so the last thing the page ever heard
// was `motor-on`.
//
// Three states mean "no machine", and each is one the page already knows: the `status` projection's
// `power`, a closed seam, and no frame for a second (a paused machine publishes none either, and a
// spindle turns only while its machine does). One boolean, so a 500 ms poll cannot flap the audio graph.
let drivesSilent = true;

function syncDrives() {
  if (!driveSounds) {
    return;
  }

  const alive = greeted && machineState !== 'off' && (performance.now() - lastFrameAt) < 1000;
  if (alive === !drivesSilent) {
    return;
  }

  drivesSilent = !alive;
  if (alive) {
    driveSounds.wake();
  } else {
    driveSounds.silence();
  }
}

// The first gesture, once: a click or a key. Both are gestures the browser accepts, and one is enough.
window.addEventListener('pointerdown', startAudio, { once: true });
window.addEventListener('keydown', startAudio, { once: true });

// ---- the panels ---------------------------------------------------------------------------------

function showFrame() {
  const period = geometry ? geometry.framePeriodMs ?? 20.032 : 20.032;
  const cell = document.getElementById('status-frame');
  const ratio = period > 0 ? (frameMs / period) * 100 : 0;
  cell.textContent = `frame ${frameMs.toFixed(1)} ms / ${period.toFixed(1)} ms (${ratio.toFixed(0)} %) · picture ${frameCount}`;
  cell.classList.toggle('over', ratio >= 90);
  cell.classList.toggle('good', ratio < 60);
}

// **One state, and everything follows it** (#260). `off`, `running`, `paused` is the page's whole model of
// the machine: the badge, the two toggles' labels and arguments, the monitor's enabled-ness, the picture's
// overlay and the drive lamp of the bar all read from it, so a click and the projection can never disagree
// for longer than one answer.
function showStatus(status) {
  const state = !status || status.power !== 'on' ? 'off' : (status.paused ? 'paused' : 'running');
  const changed = state !== machineState;
  machineState = state;

  const badge = document.getElementById('state');
  badge.textContent = state;
  badge.dataset.state = state;

  // The case's power lens (#268): `status.power` is the whole input — the page decides no colour,
  // `style.css`'s table does, and the lamp goes dark the moment the machine is off.
  document.querySelector('.lamp[data-lamp="power"]')?.classList.toggle('on', status.power === 'on');

  const power = document.getElementById('power-toggle');
  power.textContent = state === 'off' ? 'power on' : 'power off';
  power.dataset.arg = state === 'off' ? 'on' : 'off';

  const pause = document.getElementById('pause-toggle');
  pause.textContent = state === 'paused' ? 'resume' : 'pause';
  pause.dataset.command = state === 'paused' ? 'resume' : 'pause';
  pause.disabled = state === 'off';

  const monitor = document.getElementById('monitor');
  if (monitor && !monitor.matches(':focus')) {
    monitor.value = status.monitor ?? monitor.value;
  }
  if (monitor) {
    monitor.disabled = state !== 'off';
  }

  document.getElementById('status-resolution').textContent = status.resolution ?? '—';
  document.getElementById('status-disk').textContent =
    state === 'off' ? 'off'
      : state === 'paused' ? 'paused'
        : `running · ${status.dropped} dropped`;
  if (status.pictureFrame !== undefined) {
    document.getElementById('status-track').textContent =
      `frame ${status.pictureFrame} · ${status.instructions} instructions`;
  }

  setWaiting(state === 'off' ? 'waiting for the machine…' : state === 'paused' ? 'paused' : '');

  // The drives follow the same state (#274): `off` is silence now, and the frame watchdog covers the rest.
  syncDrives();

  // A machine that has just been powered off leaves a picture of a machine that no longer exists: the
  // screen goes black, and the waiting line says why (#260).
  if (changed && state === 'off') {
    blank();
  }

  if (frameMs === 0 && status.frameMs) {
    frameMs = status.frameMs;
    showFrame();
  }
}

// The screen and the buffer the rects land in, both black — one state, no stale picture.
function blank() {
  raster = null;
  frameCount = 0;
  frameMs = 0;
  showFrame();
  source.clearRect(0, 0, offscreen.width, offscreen.height);
  context.fillStyle = '#000';
  context.fillRect(0, 0, canvas.width, canvas.height);
}

function showDrives(drives) {
  for (const drive of drives.drives ?? []) {
    const section = document.querySelector(`.drive[data-drive="${drive.index}"]`);
    if (!section) {
      continue;
    }

    // The case's drive lens (#268) follows the **motor line**, not the access hint: `motorOn` is the
    // drive selected and spinning, which is what the real lens is wired to. `activity` is #255's
    // recent-seek hint for the sound, and a lamp lit by it blinks on seeks the motor is not part of.
    const lamp = document.querySelector(`.lamp[data-lamp="${drive.index === 0 ? 'a' : 'b'}"]`);
    if (lamp) {
      lamp.classList.toggle('on', drive.motorOn === true);
    }

    const cell = section.querySelector('.disk');
    const present = drive.present;
    cell.textContent = present
      ? `${drive.blank ? 'blank' : 'disk'} · track ${drive.track}${drive.writeProtected ? ' · protected' : ''}`
      : 'empty';
    cell.classList.toggle('empty', !present);
  }
}

// ---- the spool (#234) ----------------------------------------------------------------------------
//
// The store's listing is a projection (`store`), so the page never holds a directory and never names a
// path: a row's `handle` is the content hash the verbs take, `name` is display, and `insertedIn` is the
// drive that holds it. The selects are rebuilt only when the listing's own signature changes, so a
// poll every 500 ms does not close a menu under the user's hand.

const CHUNK = 48 * 1024;         // the seam's chunk: 48 KiB of bytes, 64 KiB of base64
let storeSignature = '';

function showStore(store) {
  const entries = store.entries ?? [];
  const signature = JSON.stringify(entries.map((entry) => [entry.handle, entry.name, entry.insertedIn, entry.error]));
  if (signature === storeSignature) {
    return;
  }
  storeSignature = signature;

  for (const select of document.querySelectorAll('select.insert')) {
    const index = Number(select.dataset.drive);
    const options = [new Option('— empty —', '')];
    let held = null;

    for (const entry of entries) {
      if (!entry.handle) {
        const broken = new Option(`${entry.name} — unreadable`, '');
        broken.disabled = true;
        options.push(broken);
        continue;
      }

      const elsewhere = entry.insertedIn !== null && entry.insertedIn !== index;
      const option = new Option(
        elsewhere ? `${entry.name} — in ${entry.insertedIn === 0 ? 'A' : 'B'}` : entry.name,
        entry.handle);
      option.disabled = elsewhere;   // one file, one store: two drives on it would fight over the flush
      options.push(option);
      if (entry.insertedIn === index) {
        held = entry;
      }
    }

    select.replaceChildren(...options);
    select.value = held ? held.handle : '';
    select.title = entries.length === 0
      ? 'the store is empty — add a disk beside it'
      : `${entries.length} disk${entries.length === 1 ? '' : 's'} in the store`;
  }
}

// What the picker hands the seam: the file's bytes in chunks, base64, one text message each. The page
// owns the loop and its progress line; the server owns the bound, the hash and the entry.
async function uploadDisk(file) {
  const line = document.getElementById('upload-line');
  line.classList.remove('failed');
  const id = nextId++;
  const total = file.size;
  if (total === 0) {
    line.textContent = `${file.name} is empty`;
    line.classList.add('failed');
    return;
  }

  line.textContent = `uploading ${file.name}…`;
  for (let offset = 0; offset < total; offset += CHUNK) {
    const bytes = new Uint8Array(await file.slice(offset, offset + CHUNK).arrayBuffer());
    const answer = await new Promise((resolve) => {
      pending.set(id, resolve);
      send({ type: 'upload', id, name: file.name, offset, total, data: base64(bytes) });
      setTimeout(() => {
        if (pending.delete(id)) {
          resolve(null);
        }
      }, 30000);
    });

    if (!answer) {
      line.textContent = `uploading ${file.name} — no answer from the seam`;
      line.classList.add('failed');
      return;
    }

    if (answer.error) {
      line.textContent = answer.error;
      line.classList.add('failed');
      return;
    }

    if (answer.complete) {
      line.textContent = `${answer.entry.name} — ${answer.entry.format}, ${answer.entry.bytes} bytes`;
      await askProjections();
      return;
    }

    line.textContent = `uploading ${file.name} — ${Math.round((answer.received / total) * 100)} %`;
  }
}

// `btoa` takes a binary string; a 48 KiB chunk is spread in pieces so no argument list is ever huge.
function base64(bytes) {
  let text = '';
  for (let at = 0; at < bytes.length; at += 0x8000) {
    text += String.fromCharCode(...bytes.subarray(at, at + 0x8000));
  }
  return btoa(text);
}

const picker = document.getElementById('disk-file');
picker.addEventListener('change', () => {
  const file = picker.files && picker.files[0];
  if (file) {
    uploadDisk(file);
  }
  picker.value = '';               // the same file picked twice is still an upload
});

// A drive's selector is a verb: a handle mounts that entry, the empty row ejects. The answer is the
// drive-views object, and the next `store` ask carries the new `insertedIn` — the page decides nothing.
for (const select of document.querySelectorAll('select.insert')) {
  select.addEventListener('change', () => {
    const index = select.dataset.drive;
    if (select.value === '') {
      command('disk-eject', index);
    } else {
      command('disk-insert', `${index}:${select.value}`);
    }
  });
}

// **The bar's one fault cell** (#265): the wire's negotiation is the shell's (printed at hello, and in the
// console here), so this cell is empty when nothing is wrong and red when something is.
function note(text) {
  const cell = document.getElementById('status-note');
  if (cell) {
    cell.textContent = text;
  }
}

// **The picture's own word** (#260): `waiting for the machine…` while it is off, `paused` while the loop is
// held, nothing while it runs. The page draws what the machine's state says, not a timer's guess.
function setWaiting(text) {
  const overlay = document.getElementById('waiting');
  overlay.textContent = text || '';
  overlay.style.display = text ? 'flex' : 'none';
}

// ---- the controls -------------------------------------------------------------------------------

for (const button of document.querySelectorAll('button[data-command]')) {
  button.addEventListener('click', () => command(button.dataset.command, button.dataset.arg));
}

for (const select of document.querySelectorAll('select[data-command]')) {
  select.addEventListener('change', () => command(select.dataset.command, select.value));
}

// A new tube is a new raster: the geometry is asked again once the machine has restarted with it.
const monitorSelect = document.getElementById('monitor');
if (monitorSelect) {
  monitorSelect.addEventListener('change', () => setTimeout(askGeometry, 400));
}

// **The chrome's one scale** (#259): `--ui-scale` sizes the bars, the drives and the keyboard, and is
// remembered. The canvas is outside it — the picture never scales.
const scaleSelect = document.getElementById('ui-scale');
if (scaleSelect) {
  const stored = localStorage.getItem('the-st/ui-scale');
  if (stored) {
    scaleSelect.value = stored;
  }
  const applyScale = () => document.documentElement.style.setProperty('--ui-scale', scaleSelect.value);
  scaleSelect.addEventListener('change', () => {
    localStorage.setItem('the-st/ui-scale', scaleSelect.value);
    applyScale();
  });
  applyScale();
}

const volume = document.getElementById('volume');
volume.addEventListener('input', () => {
  document.getElementById('volume-value').textContent = volume.value;
  if (driveSounds) {
    driveSounds.setVolume(Number(volume.value) / 100);
  }
});
volume.addEventListener('change', () => command('volume', volume.value));

// ---- the input ----------------------------------------------------------------------------------
//
// The page sends what a human did and nothing about how the machine is built (`design/host-layer.md`
// §6): a keystroke is the character the browser resolved (`event.key`), never a position; a pointer's
// motion is in host pixels, and the session divides by the mode's own scale; the pad is a mask of four
// switches and a trigger. Every name here is a `post` event kind; nothing here names a scancode.

// The control keys whose character the seam types: the browser names them, the machine has a key for
/// each, and ADR 0017 §3.1's table carries them.
const CONTROL_KEYS = new Map([
  ['Enter', '\r'],
  ['Tab', '\t'],
  ['Backspace', '\b'],
  ['Escape', '\u001b'],
]);

// The character a keystroke delivers, or null for a key that carries none (an arrow, an F-key, a
/// modifier): those have their own positions on the machine, and a position is not what this seam carries
/// in V1 — the table is per character (ADR 0017 §3.1).
function characterOf(event) {
  if (CONTROL_KEYS.has(event.key)) {
    return CONTROL_KEYS.get(event.key);
  }

  if (event.metaKey) {
    return null;                     // the host's own shortcuts are the host's
  }

  const points = Array.from(event.key);
  return points.length === 1 ? points[0] : null;
}

function modifiersOf(event) {
  return (event.shiftKey ? 1 : 0) | (event.ctrlKey ? 2 : 0) | (event.altKey ? 4 : 0);
}

function keyEvent(event, down) {
  if (event.repeat) {
    return;                          // the machine's own repeat is the machine's (ADR 0017 §3.3)
  }

  // Escape releases the capture and is not typed while it does: the capture's own way out is the host's
  // control, and a machine that saw an Escape pressed to leave the screen would be a page fighting itself.
  if (capturing && event.key === 'Escape') {
    setCapture(false);
    event.preventDefault();
    return;
  }

  const character = characterOf(event);
  if (character === null) {
    return;
  }

  event.preventDefault();
  post([{
    kind: down ? 'key-down' : 'key-up',
    character,
    block: event.location === 3 ? 1 : 0,
    held: modifiersOf(event),
    at: performance.now()
  }]);
}

window.addEventListener('keydown', (event) => keyEvent(event, true));
window.addEventListener('keyup', (event) => keyEvent(event, false));

// **The pointer is locked, and the page owns only what the lock gives it** (#272, §6). `movementX/Y`
// arrive only while the element holds the physical pointer, and a 750 × 556 canvas is crossed by one
// diagonal of a hand's movement — so the page asks the browser for the Pointer Lock API on the first
// click (the gesture a lock requires), and the lock is what keeps the motion arriving past the canvas'
// edge. It hides the host's cursor too, which makes #263's `cursor: none` a fallback rather than the
// mechanism.
//
// Capture also arms on the first `pointerdown` or `pointermove` over the canvas, never only on the
// transition: a page that loads — or a machine that is power-cycled — with the host's cursor already on
// the picture never gets a `pointerenter`, and that is exactly the state reported as "the mouse is not
// captured any more, even if I refresh the page".
//
// Escape hands the cursor back, and `pointerlockchange` to null ends capture wherever the lock went — a
// lost tab focus, a refusal, the user pressing Escape — so the page never believes it has the pointer
// when the browser has taken it back. Capture that also swallowed the browser's own shortcuts would make
// the page unusable, and the pointer is not the keyboard (the brief's trap 7).
let capturing = false;
let buttons = 0;

// Capture is the mouse's, and only while it is plugged: a pad in port 0 displaces it (ADR 0017 §3.7's
// amendment), and the session would take the motion and act on none of it.
function mousePlugged() {
  const select = document.querySelector('select[data-command="port0"]');
  return !select || select.value === 'mouse';
}

function setCapture(capturingNow) {
  capturing = capturingNow;
  document.body.classList.toggle('capturing', capturing);

  // The page gives the lock back exactly when it stops believing it has the pointer.
  if (!capturing && document.pointerLockElement === canvas) {
    document.exitPointerLock();
  }
}

// The lock is asked for on a gesture, and a refusal is the *unlocked* state — never a half-captured one, and
// never the loss of the pointer the page already had: a browser that refuses the lock (a hidden document, a
// lost gesture) leaves the picture following the cursor as it did before #272. `requestPointerLock` answers a
// promise in the newest browsers and nothing in the older ones, so a refusal is answered only when it is
// thrown or awaited.
function lockPointer() {
  if (document.pointerLockElement === canvas || !canvas.requestPointerLock) {
    return;
  }

  try {
    const request = canvas.requestPointerLock();
    if (request && typeof request.catch === 'function') {
      request.catch(() => {});       // refused: no lock, and `pointerlockchange` never comes
    }
  } catch (failure) {
    // a browser that throws instead of refusing — the same state: no lock, the pointer as it was
  }
}

canvas.addEventListener('pointerenter', () => setCapture(mousePlugged()));

// The first move over the picture arms the page: a page that loads with the cursor already inside gets
// no entry event, and a refresh or a power cycle leaves the cursor exactly there.
canvas.addEventListener('pointermove', () => {
  if (mousePlugged()) {
    setCapture(true);
  }
});

// A click is the gesture the browser accepts a lock request from, and the one the announcement names.
canvas.addEventListener('pointerdown', () => {
  if (!mousePlugged()) {
    return;
  }
  setCapture(true);
  lockPointer();
});

// The physical cursor leaving ends capture — unless the lock holds it, which is the case the lock exists
// for: a locked pointer has no edge to leave from.
canvas.addEventListener('pointerleave', () => {
  if (document.pointerLockElement !== canvas) {
    setCapture(false);
  }
});

// The browser is the lock's owner: whatever it decides, the page's state follows it. A *refused* request
// changes nothing here — `pointerlockchange` fires only for a lock that was held, and a refusal leaves the
// page exactly as unlocked as it was.
document.addEventListener('pointerlockchange', () => {
  setCapture(document.pointerLockElement === canvas);
});

window.addEventListener('pointermove', (event) => {
  if (!capturing) {
    return;
  }

  // `movementX/Y` are CSS pixels and the canvas is drawn at its own zoom with no CSS scaling, so one
  // movement unit is one host pixel of the window. `dy` grows downward on both machines, which is
  // `$10`'s default origin (ADR 0017 §3.4's correction of 2026-12-02).
  post([{
    kind: 'pointer',
    dx: Math.round(event.movementX),
    dy: Math.round(event.movementY),
    button: buttons,
    at: performance.now()
  }]);
});

window.addEventListener('pointerdown', (event) => {
  if (!capturing) {
    return;
  }

  buttons = (event.button === 0 ? 0x02 : 0) | (event.button === 2 ? 0x01 : 0);
  post([{ kind: 'pointer', dx: 0, dy: 0, button: buttons, at: performance.now() }]);
  event.preventDefault();
});

window.addEventListener('pointerup', () => {
  if (buttons !== 0) {
    buttons = 0;
    post([{ kind: 'pointer', dx: 0, dy: 0, button: 0, at: performance.now() }]);
  }
});

// Losing focus sends the break: every key the host is holding is released on the machine, and no Shift
// is left latched (ADR 0017 §3.3's last rule, §6).
window.addEventListener('blur', () => {
  setCapture(false);
  post([{ kind: 'blur', at: performance.now() }]);
});

window.addEventListener('resize', () => {
  hello();
  askGeometry();
});

// The status projections are pulled at a human's rate (§2: the frame is the only pushed projection) — and
// the drive's silence is checked on the same beat, because the one state that has no message is a machine
// that has stopped publishing (powered off, paused, or dead): a second without a frame is "no machine"
// (#274).
setInterval(() => {
  if (greeted) {
    askProjections();
  }
  syncDrives();
}, 500);
setTimeout(askKeyboard, 1200);

connect();
