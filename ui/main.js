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

const MAGIC = 'TSTF';
const HEADER = 38;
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
let nextId = 1;
const pending = new Map();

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
    // deflated, and an empty string here means every frame crosses three times too big.
    setWire(socket.extensions || 'none');
    send({
      type: 'hello',
      id: nextId++,
      audioRate: 48000,
      width: Math.max(320, Math.floor(window.innerWidth * 0.8)),
      height: Math.max(240, Math.floor(window.innerHeight * 0.6)),
      extensions: socket.extensions || ''
    });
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
    setWire('closed — reconnect in 2 s');
    setTimeout(connect, 2000);
  });

  socket.addEventListener('error', () => socket.close());
}

function send(message) {
  if (socket && socket.readyState === WebSocket.OPEN) {
    socket.send(JSON.stringify(message));
  }
}

function receive(message) {
  switch (message.type) {
    case 'welcome':
      document.getElementById('status-version').textContent = message.version;
      document.getElementById('status-monitor').textContent = message.monitor;
      askGeometry();
      askProjections();
      break;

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
        setWire(`refused: ${message.error}`);
      }
      askProjections();
      break;

    case 'error':
      setWire(`seam: ${message.error}`);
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
    document.getElementById('status-version').textContent = identity.value.emulator;
    document.getElementById('status-model').textContent = identity.value.model;
    document.getElementById('status-image').textContent = identity.value.image;
  }

  const drives = await projection('drive-views');
  if (drives && drives.value) {
    showDrives(drives.value);
  }
}

async function askKeyboard() {
  const answer = await projection('keyboard-table');
  if (!answer || !answer.value || !answer.value.rows || answer.value.rows.length === 0) {
    return;
  }
  const keys = document.getElementById('keys');
  keys.replaceChildren(...answer.value.rows.map((row) => {
    const cell = document.createElement('span');
    cell.className = `key${row.shift ? ' shift' : ''}${row.character === ' ' ? ' space' : ''}`;
    cell.textContent = row.character === ' ' ? '␣' : row.character;
    cell.title = `position ${row.position}${row.shift ? ', Shift' : ''} (${answer.value.layout})`;
    return cell;
  }));
}

// ---- the frame ----------------------------------------------------------------------------------

function drawFrame(buffer) {
  const view = new DataView(buffer);
  const magic = String.fromCharCode(view.getUint8(0), view.getUint8(1), view.getUint8(2), view.getUint8(3));
  if (magic !== MAGIC || view.getUint16(4, true) !== 1) {
    setWire(`bad frame: magic '${magic}', version ${view.getUint16(4, true)}`);
    return;
  }

  const columns = view.getUint16(8, true);
  const rows = view.getUint16(10, true);
  const rects = view.getUint16(32, true);
  frameMs = view.getFloat64(24, true);
  frameCount = view.getUint32(12, true);

  if (!raster || raster.columns !== columns || raster.rows !== rows) {
    raster = { columns, rows };
    offscreen.width = columns;
    offscreen.height = rows;
    setWaiting(false);
  }

  let at = HEADER + (rects * RECT);
  const total = HEADER + (rects * RECT) + view.getUint32(34, true);
  for (let index = 0; index < rects; index++) {
    const base = HEADER + (index * RECT);
    const x = view.getUint16(base, true);
    const y = view.getUint16(base + 2, true);
    const width = view.getUint16(base + 4, true);
    const height = view.getUint16(base + 6, true);
    const length = width * height * 4;
    if (at + length > total) {
      setWire('bad frame: a rect overruns the payload');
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

// ---- the panels ---------------------------------------------------------------------------------

function showFrame() {
  const period = geometry ? geometry.framePeriodMs ?? 20.032 : 20.032;
  const cell = document.getElementById('status-frame');
  const ratio = period > 0 ? (frameMs / period) * 100 : 0;
  cell.textContent = `frame ${frameMs.toFixed(2)} ms / ${period.toFixed(3)} ms (${ratio.toFixed(0)} %) · picture ${frameCount}`;
  cell.classList.toggle('over', ratio >= 90);
  cell.classList.toggle('good', ratio < 60);
}

function showStatus(status) {
  document.getElementById('status-monitor').textContent = status.monitor;
  document.getElementById('status-disk').textContent =
    status.paused ? 'paused' : (status.power === 'on' ? `running · ${status.dropped} dropped` : 'off');
  if (status.pictureFrame !== undefined) {
    document.getElementById('status-track').textContent =
      `frame ${status.pictureFrame} · ${status.instructions} instructions`;
  }
  if (frameMs === 0 && status.frameMs) {
    frameMs = status.frameMs;
    showFrame();
  }
}

function showDrives(drives) {
  for (const drive of drives.drives ?? []) {
    const section = document.querySelector(`.drive[data-drive="${drive.index}"]`);
    if (!section) {
      continue;
    }
    const cell = section.querySelector('.disk');
    const present = drive.present;
    cell.textContent = present
      ? `${drive.blank ? 'blank' : 'disk'} · track ${drive.track}${drive.writeProtected ? ' · protected' : ''}`
      : 'empty';
    cell.classList.toggle('empty', !present);
  }
}

function setWire(text) {
  document.getElementById('status-wire').textContent = `wire ${text}`;
}

function setWaiting(waiting) {
  document.getElementById('waiting').style.display = waiting ? 'flex' : 'none';
}

// ---- the controls -------------------------------------------------------------------------------

for (const button of document.querySelectorAll('button[data-command]')) {
  button.addEventListener('click', () => command(button.dataset.command, button.dataset.arg));
}

for (const radio of document.querySelectorAll('input[name="monitor"]')) {
  radio.addEventListener('change', () => {
    command('monitor', radio.value);
    setTimeout(askGeometry, 400);
  });
}

const volume = document.getElementById('volume');
volume.addEventListener('input', () => {
  document.getElementById('volume-value').textContent = volume.value;
});
volume.addEventListener('change', () => command('volume', volume.value));

window.addEventListener('resize', () => {
  send({
    type: 'hello',
    id: nextId++,
    audioRate: 48000,
    width: Math.max(320, Math.floor(window.innerWidth * 0.8)),
    height: Math.max(240, Math.floor(window.innerHeight * 0.6)),
    extensions: socket && socket.extensions ? socket.extensions : ''
  });
  askGeometry();
});

// The status projections are pulled at a human's rate (§2: the frame is the only pushed projection).
setInterval(() => {
  if (greeted) {
    askProjections();
  }
}, 500);
setTimeout(askKeyboard, 1200);

connect();
