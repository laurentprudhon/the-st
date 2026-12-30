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
const HEADER = 42;
const RECT = 8;

// **The page's own version** (#420): the shell hashes every file under `ui/` and writes the twelve hex
// digits into the HTML it serves (`no-cache`), so every script, worklet and WAV is fetched at `?v=<hash>`.
// A new build is a new URL — a browser may keep each file for a year and can never pair yesterday's
// main.js or audio-worklet.js with today's page.
const UI_VERSION = document.querySelector('meta[name="the-st-ui"]')?.content ?? '';
const versioned = (path) => (UI_VERSION === '' ? path : `${path}?v=${encodeURIComponent(UI_VERSION)}`);

const canvas = document.getElementById('screen');
const context = canvas.getContext('2d', { alpha: false });
const offscreen = document.createElement('canvas');
const source = offscreen.getContext('2d', { alpha: false });

let socket = null;
let geometry = null;          // the screen-geometry projection, as the server answered it
let displayScaleX = 1;         // CSS pixels per canvas pixel, the page's fitted scale (#321)
let displayScaleY = 1;
let pointerCarryX = 0;         // fractional host pixels the fitted scale carries between pointer events
let pointerCarryY = 0;
let keyboardOpen = true;       // the keyboard panel's own state (#321)
let keyboardAuto = true;       // follows the window's vertical space until the toggle is used
let keyboardBodyHeight = 0;    // measured while the keyboard body is visible
let keyboardHeadHeight = 0;
let drivesColumnWidth = 0;     // the column's own width, measured while it is beside the picture
let raster = null;            // { columns, rows } of the buffer the page holds
let frameCount = 0;
let framesDrawn = 0;       // frames this page painted, in message order (#315's recorder)
let framesSkipped = 0;     // messages it could not paint — each one a base the server thinks it has
let resyncAsked = false;   // one full-raster request outstanding (#315), cleared by a paint that lands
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
    for (const socket of [0, 1]) {
      if (padPort[socket] !== null && ports[socket] !== 'joystick') {
        command(`port${socket}`, 'joystick');   // a pad bound before the socket opened (#421)
      }
    }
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

// What a verb's answer changes on the page. The two sockets (#232, #311) and the two drives (#234): each
// socket holds its own device, and a mount's answer *is* the drive-views object the page draws — the page
// mirrors the seam rather than deciding (ADR 0017 §3.7: the socket is session state, and so is the disk
// in a drive).
function applyCommand(name, value) {
  if (name === 'disk-insert' || name === 'disk-eject') {
    showDrives(value);
    return;
  }

  if (name === 'boot-image') {
    // #308: the shell re-picked the keyboard table for the new image, so the panel asks again — a French
    // image's AZERTY caps replace the English one's, and the host column follows.
    setTimeout(askKeyboard, 300);
    return;
  }

  if (name !== 'port0' && name !== 'port1') {
    return;
  }

  // The seam's own answer is the state: each socket keeps what it answered, and the page draws both lists
  // from that rather than from what it asked for.
  ports[0] = value.port0 ?? ports[0];
  ports[1] = value.port1 ?? ports[1];
  if (ports[0] !== 'joystick') {
    padPort[0] = null;
  }
  if (ports[1] !== 'joystick') {
    padPort[1] = null;
  }
  drawPads();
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

  const images = await projection('images');
  if (images && images.value) {
    showBootImages(images.value);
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

// **The panel is the machine's keyboard, not a list of characters** (#264). Two facts meet here and
// neither can supply the other:
//
//   * the **places** are the keyboard's — six rows of slots from `grid` (`research/keyboard-rows.json`,
//     `the-st/keyboard-rows/1`): the matrix's own order is not the keyboard's, because the keypad's run
//     is column-major and the function row, Help, Undo and the modifiers print nothing at all;
//   * the **legends** are the image's — `rows[]`, one entry per position the loaded image prints at.
//
// So the page draws one grid and hangs the image's characters on it: a French image draws its own
// legends in the same slots. A key whose cap carries a word (`name`) shows the word; a key with no name
// shows what its position prints. Beneath it, in grey, the **host's** own key that produces that
// character — the point of the panel being a legend and not a picture.

// The browser's own layout, code → key: `getLayoutMap()` where the browser has it, and every real
// keystroke fills in what it types where it does not. This is the only place the page asks the host
// about its own keyboard, and nothing here names a scancode.
let hostKeys = new Map();

// What the owner's own typing has taught the page: character → code. `getLayoutMap` carries the
// unshifted keys only, so a shifted character (`#` is Shift+3 on a UK host) has no entry until the
// owner types it — which is the one mapping a page can trust without guessing.
const typedKeys = new Map();

// The four control characters and the space bar: their host key is named, and it is named the same on
// every keyboard, so these are stated rather than discovered.
const HOST_CONTROLS = new Map([
  ['\r', 'enter'], ['\t', 'tab'], ['\b', 'backspace'], ['\u001b', 'esc'], ['\u241b', 'esc'], [' ', 'space'],
]);

async function loadHostKeys() {
  if (!navigator.keyboard || typeof navigator.keyboard.getLayoutMap !== 'function') {
    return;
  }
  try {
    hostKeys = await navigator.keyboard.getLayoutMap();
  } catch (failure) {
    hostKeys = new Map();            // refused (an insecure context, a restricted frame): no grey line
  }
}

// The host key's own label, from a `KeyboardEvent.code`: the letter, the digit, or the keycap's own
// punctuation. The table is the **host's** vocabulary (the browser's `code` names), which is why it
// lives on the page and not in the machine: nothing here is a scancode, and a code the table does not
// know is drawn as its own name rather than as a guess.
const HOST_CODES = new Map([
  ['Minus', '-'], ['Equal', '='], ['BracketLeft', '['], ['BracketRight', ']'],
  ['Semicolon', ';'], ['Quote', "'"], ['Backquote', '`'], ['Backslash', '\\'],
  ['Comma', ','], ['Period', '.'], ['Slash', '/'], ['IntlBackslash', '\\'], ['IntlRo', '\\'],
  ['Space', 'space'], ['Enter', '\u23CE'], ['NumpadEnter', '\u23CE'], ['Tab', '\u21E5'],
  ['Backspace', '\u232B'], ['Escape', 'esc'], ['Delete', 'del'], ['Insert', 'ins'],
  ['Home', 'home'], ['End', 'end'], ['PageUp', 'pgup'], ['PageDown', 'pgdn'],
  ['ControlLeft', 'ctrl'], ['ControlRight', 'ctrl'], ['ShiftLeft', 'shift'], ['ShiftRight', 'shift'],
  ['AltLeft', 'alt'], ['AltRight', 'alt'], ['CapsLock', 'caps'], ['ContextMenu', 'menu'],
  ['ArrowUp', '\u2191'], ['ArrowDown', '\u2193'], ['ArrowLeft', '\u2190'], ['ArrowRight', '\u2192'],
]);

function hostLabel(code) {
  if (code.startsWith('Key') && code.length === 4) {
    return code.slice(3);
  }
  if (code.startsWith('Digit') && code.length === 6) {
    return code.slice(5);
  }
  if (code.startsWith('Numpad') && code.length === 7) {
    return code.slice(6);
  }
  return HOST_CODES.get(code) ?? code;
}

// The host key that types a character, or null when the browser has not said. `/` and a shifted
// character are the same code to `getLayoutMap`, so the caller passes which column it is asking for.
function hostKeyFor(character) {
  if (typeof character !== 'string' || character === '') {
    return null;
  }
  if (typedKeys.has(character)) {
    return hostLabel(typedKeys.get(character));
  }
  for (const [code, key] of hostKeys) {
    if (key === character) {
      return hostLabel(code);
    }
  }
  return HOST_CONTROLS.get(character) ?? null;
}

async function askKeyboard() {
  await loadHostKeys();
  const answer = await projection('keyboard-table');
  if (!answer || !answer.value) {
    return;
  }
  drawKeyboard(answer.value);
}

let keyboardTable = null;
let keyboardRedraw = 0;

function drawKeyboard(table) {
  keyboardTable = table;
  const keys = document.getElementById('keys');
  const grid = table.grid;

  if (!grid || !Array.isArray(grid.rows) || grid.rows.length === 0) {
    // One drawing path: a shell with no grid file says so, rather than drawing a second keyboard.
    const line = document.createElement('p');
    line.className = 'keyboard-note';
    line.textContent = 'the keyboard\'s grid did not load — start the shell with --keyboard-rows';
    keys.replaceChildren(line);
    layout();
    return;
  }

  const legends = new Map((table.rows ?? []).map((row) => [row.position, row]));
  keys.replaceChildren(...grid.rows.map((row) => drawRow(row, legends, table.layout)));
  layout();
}

function drawRow(row, legends, layoutName) {
  const line = document.createElement('div');
  line.className = 'krow';

  let cursor = 0;
  for (const slot of row.slots) {
    // The grid's own axis: a gap between the main block, the cursor cluster and the keypad is drawn as
    // the empty space the keyboard has there, not as a gap the page invented.
    if (slot.left > cursor) {
      const spacer = document.createElement('span');
      spacer.className = 'kspace';
      spacer.style.width = `calc(var(--key-unit) * ${slot.left - cursor})`;
      line.append(spacer);
    }

    line.append(drawKey(slot, legends.get(slot.position), layoutName));
    cursor = slot.left + slot.width;
  }

  return line;
}

function drawKey(slot, legend, layoutName) {
  const key = document.createElement('span');
  key.className = `key k-${slot.class}${slot.name === undefined ? '' : ' named'}`;
  key.style.width = `calc(var(--key-unit) * ${slot.width})`;

  const plain = legend && legend.plain !== null ? label(legend.plain) : null;
  const shift = legend && legend.shift !== null ? label(legend.shift) : null;

  // The ST's own line: the key's word where its cap carries one, else what its position prints.
  const main = slot.name ?? plain ?? shift ?? '';

  if (shift !== null && shift !== plain) {
    const alternative = document.createElement('small');
    alternative.className = 'alt';
    alternative.textContent = shift;
    key.append(alternative);
  }

  const face = document.createElement('b');
  face.className = 'st';
  face.textContent = main;
  key.append(face);

  // The host key that produces it, in grey: the browser's own mapping, and nothing at all where the
  // browser has not said. A grey guess is worse than no grey line — the panel would then teach a
  // keystroke that types the wrong character.
  //
  // **One legend when they agree** (#308, the owner's rule: "host key NOT printed when identical"). The
  // cap prints up to two glyphs — the plain column and, where they differ, the shifted one — and the
  // host line is drawn only when it names a key the cap has *not* already printed. Comparing against the
  // plain column alone printed `A` twice on every shifted letter (`a / A` with a grey `A` beside it); the
  // set is the cap's own printing, so a key whose two columns already say it stays quiet.
  const wanted = slot.name === undefined ? (legend && legend.plain !== null ? legend.plain : null) : null;
  const host = wanted === null ? null : hostKeyFor(wanted);

  // A control key's cap already prints its own glyph (␛ ⏎ ⇥ ⌫ ␣) and `HOST_CONTROLS` names that very key,
  // so the grey line said the same thing twice — and `backspace` is wider than the key it sits on (#308's
  // "spaced" half: the words spilled over their neighbours). One legend when they agree covers this too.
  const saysItself = host !== null && HOST_CONTROLS.get(wanted) === host;

  const printed = new Set([main, plain, shift]
    .filter((text) => text !== null && text !== '')
    .map((text) => String(text).toUpperCase()));
  if (host !== null && !saysItself && !printed.has(host.toUpperCase())) {
    const grey = document.createElement('span');
    grey.className = 'host';
    grey.textContent = host;
    key.append(grey);
  }

  key.title = `position ${slot.position} (${slot.class}) — ${layoutName ?? '—'}: ` +
    (slot.name ? `${slot.name}, ` : '') +
    `${legend && legend.plain !== null ? label(legend.plain) : 'shift only'}` +
    (shift !== null && shift !== plain ? ` / Shift ${shift}` : '');
  return key;
}

// A character as a key's legend: a control key has no glyph, and the table's own names are the ones the
// machine's keyboard carries.
function label(character) {
  switch (character) {
    case '\r': return '⏎';
    case '\t': return '⇥';
    case '\b': return '⌫';
    case ' ': return '␣';
    default: return character;
  }
}

// ---- the frame ----------------------------------------------------------------------------------

function drawFrame(buffer) {
  // A message the page cannot draw is a frame the **server has already committed** (#315): the diff is
  // against what was sent, so skipping one here leaves this buffer one frame behind and every later
  // message a patch on a stale base — coherent again only on a reload, whose first frame is a full
  // raster. So a failure asks for that full raster instead of waiting for the owner to reload: `hello`
  // is the page saying "treat me as new", the seam resyncs this connection's encoder, and the next
  // message carries the whole picture. One request outstanding at a time, cleared by a paint that
  // landed — a systematic fault must not become a loop of 954 240-byte messages.
  try {
    paintFrame(buffer);
    framesDrawn++;
    resyncAsked = false;
  } catch (error) {
    framesSkipped++;
    note(`bad frame: ${error && error.message ? error.message : error}`);
    if (!resyncAsked) {
      resyncAsked = true;
      hello();
    }
  }
}

function paintFrame(buffer) {
  const view = new DataView(buffer);
  const magic = String.fromCharCode(view.getUint8(0), view.getUint8(1), view.getUint8(2), view.getUint8(3));
  if (magic !== MAGIC || view.getUint16(4, true) !== 2) {
    throw new Error(`magic '${magic}', version ${view.getUint16(4, true)}`);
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
      throw new Error('a rect overruns the payload');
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

// **The page fits the window it is given** (#321). The geometry projection still chooses the device's
// integer zoom and its window (§5); this function only fits the page: the picture is CSS-scaled as a
// whole (a fractional, filtered scale when the fit is not an integer multiple, so it takes the
// available vertical or horizontal space instead of leaving the window), the driver column goes under
// the picture when there is not enough horizontal space (its two drives sharing one line), and the
// keyboard auto-collapses when there is not enough vertical space (the toggle can still override it).
function layout() {
  if (!geometry) {
    return;
  }

  const main = document.getElementById('main-area');
  const drives = document.getElementById('drives');
  const keyboard = document.getElementById('keyboard-table');
  const keyboardBody = document.getElementById('keyboard-body');
  const command = document.getElementById('command-bar');
  const status = document.getElementById('status-bar');
  const nativeW = geometry.device?.width ?? geometry.window.width * geometry.zoom;
  const nativeH = geometry.device?.height ?? geometry.window.height * geometry.zoom;
  const rectW = (element) => element.getBoundingClientRect().width;
  const rectH = (element) => element.getBoundingClientRect().height;

  // The column's own width is measured while it is beside the picture; once it is below, the aside is
  // 100 % wide and would not answer that question a second time.
  const wasBelow = main.classList.contains('drives-below');
  if (!wasBelow) {
    drivesColumnWidth = rectW(drives);
  }
  const column = drivesColumnWidth || 176;
  const pad = 12;                          // #main-area's own padding
  const gap = 12;                          // #main-area's gap between the picture and the column
  const below = (main.clientWidth - (2 * pad)) < (nativeW + gap + column);
  if (below !== wasBelow) {
    main.classList.toggle('drives-below', below);
  }

  // The keyboard costs its heading row always, its body only while open; the body's height is remembered
  // from the last open pass, so a resize while collapsed can still decide whether it fits.
  if (keyboardOpen) {
    keyboardBodyHeight = rectH(keyboardBody);
    keyboardHeadHeight = rectH(keyboard) - keyboardBodyHeight;
  }
  const screenPad = (2 * pad) + 2;         // main padding and #screen-frame's 1 px border each side
  const drivesBelowHeight = below ? rectH(drives) : 0;
  const verticalWithKeyboard = window.innerHeight - rectH(command) - rectH(status)
    - keyboardHeadHeight - keyboardBodyHeight - screenPad
    - (below ? gap + drivesBelowHeight : 0);
  if (keyboardAuto) {
    const fits = verticalWithKeyboard >= nativeH;
    if (fits !== keyboardOpen) {
      keyboardOpen = fits;
      syncKeyboard();
    }
  }

  // The main area's own box after the bars and the keyboard have taken theirs.
  const mainW = main.clientWidth - (2 * pad);
  const mainH = main.clientHeight - (2 * pad);
  const availW = Math.max(1, (below ? mainW : mainW - gap - rectW(drives)) - 2);
  const availH = Math.max(1, mainH - (below ? gap + rectH(drives) : 0) - 2);

  // #603: a face cell is not square — the Display rectangle is the monitor's display size, so a
  // cell is mmPerColumn wide and mmPerRow tall (colour 0.3375 × 0.33037, mono 0.328125 × 0.29332).
  // The fit is uniform in millimetres: the canvas' CSS box scales both axes by the same mm scale,
  // so the picture keeps the monitor's own pixel aspect (0.844 low, 0.422 medium, 1.010 mono) and
  // the offscreen buffer (device pixels, 1:1) is untouched.
  const mmX = geometry.cell?.mmPerColumn ?? 1;
  const mmY = geometry.cell?.mmPerRow ?? 1;
  const physicalW = nativeW * mmX;
  const physicalH = nativeH * mmY;
  const scale = Math.max(1e-9, Math.min(availW / physicalW, availH / physicalH));
  const displayW = Math.max(1, Math.floor(physicalW * scale));
  const displayH = Math.max(1, Math.floor(physicalH * scale));

  canvas.style.width = `${displayW}px`;
  canvas.style.height = `${displayH}px`;
  // Exact integer device pixels on both axes keep hard pixels — with a non-square cell the two
  // axes need their own integer (displayW / nativeW = mmX × scale, displayH / nativeH = mmY × scale).
  const integerFit = displayW % nativeW === 0 && displayH % nativeH === 0;
  canvas.style.imageRendering = integerFit ? 'pixelated' : 'auto';
  displayScaleX = displayW / nativeW;
  displayScaleY = displayH / nativeH;

  present();
}

function syncKeyboard() {
  const keyboard = document.getElementById('keyboard-table');
  const toggle = document.getElementById('keyboard-toggle');
  keyboard.classList.toggle('collapsed', !keyboardOpen);
  if (toggle) {
    toggle.textContent = keyboardOpen ? 'hide' : 'show';
    toggle.setAttribute('aria-expanded', String(keyboardOpen));
    toggle.title = keyboardOpen
      ? "hide the keyboard to give the picture the window's vertical space"
      : 'show the keyboard again';
  }
}

// ---- the recorder's door (#315's A1) -------------------------------------------------------------
//
// **The page is a module, so nothing in it is reachable from outside** — which is why #315's first
// sitting could not read the canvas at all, and why the owner's observation could not be pinned from
// a browser console. This is the one door: a function on `window`, inert unless called, that answers
// for the last frame this page drew — its frame number, a digest of the offscreen buffer it drew
// into, and the two counts that separate "painted wrongly" from "never painted".
//
// The **offscreen** buffer is what to compare, never the visible canvas: `putImageData` writes device
// pixels 1:1, while the canvas is a crop of them at an integer zoom (§5's two drawing rules), so the
// same machine frame is two different pictures there. The digest is FNV-1a over the RGBA bytes —
// cheap, no dependency, and two buffers that differ in one pixel differ in the digest.
function theStCanvas() {
  if (!raster) {
    return { frame: null, drawn: framesDrawn, skipped: framesSkipped, digest: null };
  }

  const data = source.getImageData(0, 0, offscreen.width, offscreen.height).data;
  let digest = 0x811c9dc5;
  for (let index = 0; index < data.length; index++) {
    digest ^= data[index];
    digest = Math.imul(digest, 0x01000193) >>> 0;
  }

  return {
    frame: frameCount,
    drawn: framesDrawn,
    skipped: framesSkipped,
    asked: resyncAsked ? 1 : 0,
    columns: raster.columns,
    rows: raster.rows,
    bytes: data.length,
    digest: digest.toString(16).padStart(8, '0')
  };
}

window.theStCanvas = theStCanvas;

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

  context.audioWorklet.addModule(versioned('audio-worklet.js')).then(async () => {
    // Loaded here rather than by a static import: a static `import … from './drive-sound.js'` cannot carry
    // the version query (#420), and the drive sounds are only needed once there is an audio context.
    const { DriveSounds } = await import(versioned('./drive-sound.js'));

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

    driveSounds = new DriveSounds(context, UI_VERSION);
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

// **The operating system's list is the seam's** (#295): one option per entry, its label the OS and the
// language, an entry the shell could not vouch for `disabled` with its reason in the `title`, and the
// `current` id selected — so a page that reloads mid-session shows the machine's image, not the first one.
function showBootImages(images) {
  const select = document.getElementById('boot-image');
  if (!select || !Array.isArray(images.images)) {
    return;
  }

  const wanted = images.current ?? '';
  const signature = JSON.stringify(images.images.map((image) => [image.id, image.available, image.reason]));
  if (select.dataset.signature !== signature) {
    select.replaceChildren();
    for (const image of images.images) {
      const option = document.createElement('option');
      option.value = image.id;
      option.textContent = `${image.os} ${image.version} · ${image.language}`;
      option.disabled = !image.available;
      option.title = image.reason ?? `${image.os} ${image.version}, ${image.language}`;
      select.append(option);
    }
    select.dataset.signature = signature;
  }

  // Not while the owner is looking at the list: the projection re-answers after every command, and a
  // selection that jumps back under the pointer reads as a refusal that never came.
  if (!select.matches(':focus')) {
    select.value = wanted;
  }
  select.title = select.selectedOptions[0]?.title
    ?? 'the operating system — a start-up input, chosen while the machine is off';
}

// **The bar is a glance, not a ledger** (#322): the instruction counter is abbreviated from a thousand,
// and the exact value stays in the projection's `status.instructions`. One rule, so the cell's width
// stops growing with the guest's work and the bar's height stays a constant of the page.
function formatInstructions(count) {
  if (count >= 1_000_000_000) {
    return `${(count / 1_000_000_000).toFixed(1)} G`;
  }
  if (count >= 1_000_000) {
    return `${(count / 1_000_000).toFixed(1)} M`;
  }
  if (count >= 1_000) {
    return `${(count / 1_000).toFixed(1)} k`;
  }
  return String(count);
}

// **One state, and everything follows it** (#260). `off`, `running`, `paused` is the page's whole model of
// the machine: the badge, the two toggles' labels and arguments, the monitor's enabled-ness, the picture's
// overlay and the drive lamp of the bar all read from it, so a click and the projection can never disagree
// for longer than one answer.
function showStatus(status) {
  const state = !status || status.power !== 'on' ? 'off' : (status.paused ? 'paused' : 'running');
  const changed = state !== machineState;
  machineState = state;

  // A machine that is off or paused has nothing to take the pointer: the capture a click armed (and
  // the Pointer Lock it asked for) is released, or the cursor stays hidden and the drive selects
  // cannot be reached while the machine is stopped.
  if (state !== 'running' && capturing) {
    setCapture(false);
  }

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

  // The image is the same kind of input (#295): chosen while the machine is off, and its chosen entry is
  // not a status fact — the identity projection's OS cells are what names the image the machine booted.
  const bootImage = document.getElementById('boot-image');
  if (bootImage) {
    bootImage.disabled = state !== 'off';
  }

  document.getElementById('status-resolution').textContent = status.resolution ?? '—';
  document.getElementById('status-disk').textContent =
    state === 'off' ? 'off'
      : state === 'paused' ? 'paused'
        : `running · ${status.dropped} dropped`;
  if (status.pictureFrame !== undefined) {
    // **The picture counter is the video chip's, the CPU's answer is its own** (#254). A guest that has
    // stopped — or died inside an instruction — keeps the picture climbing, so the frame cell alone cannot
    // say whether the machine is alive; `status.cpu` is the three words the machine can answer, and the
    // track says which one it is instead of leaving the reader to infer it from a frozen instruction count.
    // #324: with the machine off there is no part to answer, so the projection carries no `cpu` — the cell
    // says only what exists instead of inventing a `running` CPU for a machine that is not powered.
    const count = formatInstructions(status.instructions);
    const cell = document.getElementById('status-track');
    cell.textContent = status.cpu === undefined
      ? `frame ${status.pictureFrame} · ${count} instructions`
      : `frame ${status.pictureFrame} · ${count} instructions · cpu ${status.cpu}`;
    if (status.cpu === undefined) {
      delete cell.dataset.cpu;
    } else {
      cell.dataset.cpu = status.cpu;
    }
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

// #319: the readout's action words — the seam's `latchedActivity` vocabulary as the page says it. `off`
// is the machine-off branch (the page shows the pending label there instead).
const DRIVE_ACTIONS = {
  idle: 'idle',
  seek: 'seeking',
  read: 'reading',
  write: 'writing',
  format: 'formatting',
  off: 'off'
};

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
    if (driveSounds) {
      driveSounds.setPresent(drive.index, present === true);   // an empty drive has nothing to spin up (#419)
    }
    const action = DRIVE_ACTIONS[drive.latchedActivity] ?? drive.latchedActivity ?? 'idle';

    // **A disk in a socket with the machine off is a disk in the drive** (#310): the medium is the host's
    // and the next `power on` reads it, so the cell says which of the two states it is — never `empty`
    // over a disk the owner has just inserted. **When the machine is on, the full disk status replaces the
    // medium label** (#319): the track, the sector under the head and the latched action, so the one line
    // under the drive is the whole of what the drive is doing.
    cell.textContent = !present
      ? 'empty'
      : drive.pending
        ? `${drive.blank ? 'blank' : 'disk'} · in the drive, read at power on`
        : `${drive.blank ? 'blank' : 'disk'} · track ${drive.track}`
          + ` · side ${drive.side ?? 0}`
          + `${drive.writeProtected ? ' · protected' : ''}`
          + ` · sector ${drive.sector ?? 0} · ${action}`;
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
const heldHandles = ['', ''];

function showStore(store) {
  const entries = store.entries ?? [];
  const signature = JSON.stringify(entries.map((entry) => [entry.handle, entry.name, entry.insertedIn, entry.error]));
  if (signature === storeSignature) {
    return;
  }
  storeSignature = signature;

  for (const select of document.querySelectorAll('select.insert')) {
    const index = Number(select.dataset.drive);
    // **— empty — is a placeholder, not a verb** (#331): the eject is its own explicit button, never
    // a choice in the list — selecting the empty row must not silently eject the disk.
    const empty = new Option('— empty —', '');
    empty.disabled = true;
    const options = [empty];
    let held = null;

    for (const entry of entries) {
      if (!entry.handle) {
        const broken = new Option(`${entry.name} — unreadable`, '');
        broken.disabled = true;
        options.push(broken);
        continue;
      }

      // #331: one file, one store — a disk sitting in the other drive is ejected from that drive
      // first (an explicit action), so its option is disabled here; the label says where it sits.
      const elsewhere = entry.insertedIn !== null && entry.insertedIn !== index;
      const option = new Option(
        elsewhere ? `${entry.name} — in ${entry.insertedIn === 0 ? 'A' : 'B'}` : entry.name,
        entry.handle);
      option.disabled = elsewhere;
      options.push(option);
      if (entry.insertedIn === index) {
        held = entry;
      }
    }

    select.replaceChildren(...options);
    select.value = held ? held.handle : '';
    heldHandles[index] = held ? held.handle : '';
    select.title = entries.length === 0
      ? 'the store is empty — add a disk beside it'
      : `${entries.length} disk${entries.length === 1 ? '' : 's'} in the store`;

    // The eject button is the one explicit way out of the socket: live only while the drive holds a disk.
    const eject = document.querySelector(`button.eject[data-drive="${index}"]`);
    if (eject) {
      eject.disabled = !held;
    }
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
      // #334: a TOS 1.62 image takes the same upload and lands in the operating-system selector,
      // never in a drive's list — the seam reads the signature, the page just says where it went.
      line.textContent = answer.entry.format === 'tos'
        ? `${answer.entry.name} — TOS 1.62 image, in the operating-system selector`
        : `${answer.entry.name} — ${answer.entry.format}, ${answer.entry.bytes} bytes`;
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

// A drive's selector inserts: a handle mounts that entry in this drive. **The eject is its own
// explicit button** (#331) — the list's empty row is a placeholder and sends nothing; a disk the
// other drive holds is disabled in this list and is ejected from its own drive first. The answer is
// the drive-views object, and the next `store` ask carries the new `insertedIn` — the page decides nothing.
for (const select of document.querySelectorAll('select.insert')) {
  select.addEventListener('change', () => {
    const index = Number(select.dataset.drive);
    if (select.value === '') {
      select.value = heldHandles[index] || '';
      return;
    }
    command('disk-insert', `${index}:${select.value}`);
  });
}

for (const eject of document.querySelectorAll('button.eject')) {
  eject.addEventListener('click', () => {
    command('disk-eject', eject.dataset.drive);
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

// ---- the pads (#261, #307, #311) ---------------------------------------------------------------
//
// The sockets' lists are the **host's** own devices, not a vocabulary: one option per connected
// gamepad, labelled with the name the browser reports, so two identical pads are two choices. Three
// rules, and each one is a fact of something other than this page:
//
//   * the option's `value` stays the verb's word (`mouse` / `joystick` / `none`, `Commands.Port`) — the
//     device is the *label*, and a device id sent as a value earns a refusal that reads like a page bug;
//   * **one device, one socket**: a pad is a physical thing and cannot be in two DB9 sockets, so the
//     device a socket holds is **absent** from the other's list. That is arithmetic on the page's own
//     binding, not a limit of the machine — since #311 both sockets hold a pad of their own, and the
//     IKBD reads both sticks (`$FE` port 0, `$FF` port 1);
//   * **the browser hides a pad until a button is pressed in the document** (Chrome's arming rule, told
//     to the owner by his own test: "it works if I click on a button while in the page"). An empty list
//     therefore does not mean "no pad", and the panel says so in words — that is #307's fix, a sentence
//     rather than a page that looks broken.
//
// The binding (`padPort`) is the page's, not the wire's: the wire carries `joystick` and the socket's
// number, never a device id.

// The seam's word for each socket, as its answers carry it.
const ports = { 0: 'mouse', 1: 'none' };

// Which device each socket holds, by the browser's index — a pad's `id` is stable and its index is not,
// so the index is re-read on every event and is only ever used within one answer.
const padPort = { 0: null, 1: null };

// The browser indices the page has already answered for (#421): only a pad the page has not seen is picked
// up on port 1 by itself, so a socket the owner deliberately sent to `none` stays there.
const knownPads = new Set();

let pads = [];

// The name a human reads: the browser appends `(Vendor: 045e Product: 028e)`, which is the same length as
// some device names and twice the width of the bar.
function padLabel(gamepad) {
  const name = String(gamepad.id ?? '').replace(/\s*\([^)]*\)\s*$/, '').trim();
  return name === '' ? `gamepad ${gamepad.index}` : name;
}

function readPads() {
  const list = [];
  const found = navigator.getGamepads ? navigator.getGamepads() : [];
  for (const gamepad of found) {
    if (gamepad && gamepad.connected !== false) {
      list.push({ index: gamepad.index, label: padLabel(gamepad) });
    }
  }
  return list;
}

// Both lists, from the state. Rebuilt whole on every change — a pad plugged in mid-session changes the
// options, and `replaceChildren` is cheaper than reconciling one.
function drawPads() {
  drawPort(0, true);
  drawPort(1, false);
}

function drawPort(socket, leadsWithMouse) {
  const select = document.querySelector(`select[data-command="port${socket}"]`);
  if (!select) {
    return;
  }

  const other = padPort[1 - socket];
  const mine = padPort[socket];
  const options = [];

  if (leadsWithMouse) {
    options.push({ value: 'mouse', label: 'mouse', index: null });
  }
  options.push({ value: 'none', label: 'none', index: null });
  for (const pad of pads) {
    if (pad.index === other) {
      continue;                      // the other socket holds it: absent here, not disabled
    }
    options.push({ value: 'joystick', label: pad.label, index: pad.index });
  }

  // A socket the seam calls `joystick` holds the device the page bound to it; a binding whose device has
  // gone is `null` and the seam has already been told (see `refreshPads`).
  const chosen = ports[socket] === 'joystick'
    ? options.find((option) => option.value === 'joystick' && (mine === null || option.index === mine))
    : options.find((option) => option.value === ports[socket]);

  select.replaceChildren(...options.map((option) => {
    const element = document.createElement('option');
    element.value = option.value;
    element.textContent = option.label;
    if (option.index !== null) {
      element.dataset.index = String(option.index);
    }
    element.selected = chosen !== undefined && option === chosen;
    return element;
  }));
  select.disabled = options.length === 1;
}

// The host's devices changed: re-read the list, and let a device that left take its socket with it —
// silently, because the bar's two lists *are* the truth (§3.7) and a `pad unplugged` sentence beside them
// was the redundancy #261 removed.
function refreshPads() {
  pads = readPads();

  const fresh = pads.filter((pad) => !knownPads.has(pad.index));
  for (const pad of pads) {
    knownPads.add(pad.index);
  }
  for (const known of [...knownPads]) {
    if (!pads.some((pad) => pad.index === known)) {
      knownPads.delete(known);
    }
  }

  for (const socket of [0, 1]) {
    const bound = padPort[socket];
    if (bound !== null && !pads.some((pad) => pad.index === bound)) {
      padPort[socket] = null;
      if (ports[socket] === 'joystick') {
        // The seam is told the socket is empty; its answer redraws both lists (`applyCommand`).
        command(`port${socket}`, 'none');
        return;
      }
    }
  }

  // A socket the seam calls `joystick` with no binding yet (a page that loaded with the machine already
  // holding a pad) takes the first free device, so the list shows a name rather than nothing.
  for (const socket of [0, 1]) {
    if (ports[socket] === 'joystick' && padPort[socket] === null) {
      const free = pads.find((pad) => pad.index !== padPort[1 - socket]);
      padPort[socket] = free ? free.index : null;
    }
  }

  // **A pad that appears takes port 1 on its own** (#421, the owner's proposal of 2026-12-19): port 1's
  // default is `none` and port 0's is the mouse, so a newly detected device — Chrome exposes one on its
  // first button press inside the document — is bound to port 1 and the verb is sent, never left for the
  // owner to choose in the dropdown. Only an index the page has not seen before is bound: a `none` he chose
  // deliberately is not overridden by a later refresh, and a second pad is listed for port 0 rather than
  // displacing the first.
  if (ports[1] !== 'joystick') {
    const pad = fresh.find((candidate) => candidate.index !== padPort[0] && candidate.index !== padPort[1]);
    if (pad) {
      padPort[1] = pad.index;
      command('port1', 'joystick');
    }
  }

  drawPads();                        // a pad's index can move under a stable id, so the lists are rebuilt
}

for (const socket of [0, 1]) {
  const select = document.querySelector(`select[data-command="port${socket}"]`);
  if (!select) {
    continue;
  }
  select.addEventListener('change', () => {
    const chosen = select.selectedOptions[0];
    padPort[socket] = chosen && chosen.dataset.index !== undefined ? Number(chosen.dataset.index) : null;
    command(`port${socket}`, select.value);
  });
}

window.addEventListener('gamepadconnected', refreshPads);
window.addEventListener('gamepaddisconnected', refreshPads);

// The chip's sticks: four switches and a trigger each, posted **on change** and for whichever socket
// holds a pad — two pads are two ports since #311 (`SeamSession.Stick` routes the event by its `port`,
// and the chip reports it on `$FE` or `$FF`). A d-pad is the axes at their ends or buttons 12–15, because
// both shapes are on the shelves; nothing here names a scancode.
const stickLevels = { 0: null, 1: null };

function stickLevelsOf(gamepad) {
  const axes = gamepad.axes ?? [];
  const buttons = gamepad.buttons ?? [];
  const pressed = (index) => buttons[index] !== undefined && buttons[index].pressed;
  return (axes[1] < -0.5 || pressed(12) ? 0x01 : 0) |
    (axes[1] > 0.5 || pressed(13) ? 0x02 : 0) |
    (axes[0] < -0.5 || pressed(14) ? 0x04 : 0) |
    (axes[0] > 0.5 || pressed(15) ? 0x08 : 0) |
    (pressed(0) ? 0x80 : 0);
}

function pollStick() {
  requestAnimationFrame(pollStick);
  for (const socket of [0, 1]) {
    if (!greeted || ports[socket] !== 'joystick' || padPort[socket] === null) {
      stickLevels[socket] = null;
      continue;
    }

    const gamepad = (navigator.getGamepads ? navigator.getGamepads() : [])[padPort[socket]];
    if (!gamepad) {
      continue;                      // the device went; `refreshPads` will unplug its socket
    }

    const levels = stickLevelsOf(gamepad);
    if (levels !== stickLevels[socket]) {
      stickLevels[socket] = levels;
      post([{ kind: 'stick', port: socket, levels, at: performance.now() }]);
    }
  }
}

// ---- the controls -------------------------------------------------------------------------------

for (const button of document.querySelectorAll('button[data-command]')) {
  button.addEventListener('click', () => command(button.dataset.command, button.dataset.arg));
}

// The two port selects are the pads' own (`drawPort`): their options are rebuilt on every change, so a
// generic `command(select.value)` would lose the device behind the word.
for (const select of document.querySelectorAll('select[data-command]:not([data-command="port0"]):not([data-command="port1"])')) {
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
  const applyScale = () => {
    document.documentElement.style.setProperty('--ui-scale', scaleSelect.value);
    layout();
  };
  scaleSelect.addEventListener('change', () => {
    localStorage.setItem('the-st/ui-scale', scaleSelect.value);
    applyScale();
  });
  applyScale();
}

// **The keyboard's collapse is the owner's to override** (#321): the fitter collapses it automatically
// when the window has not enough vertical space, and this toggle takes the choice over from then on.
const keyboardToggle = document.getElementById('keyboard-toggle');
if (keyboardToggle) {
  keyboardToggle.addEventListener('click', () => {
    keyboardAuto = false;
    keyboardOpen = !keyboardOpen;
    syncKeyboard();
    layout();
  });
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
// §6): a keystroke is the character the browser resolved (`event.key`) and the place the key sits on
// the machine's own keyboard — the position the keyboard table the panel draws already names (#685),
// never a scancode of our own; a pointer's motion is in host pixels, and the session divides by the
// mode's own scale; the pad is a mask of four switches and a trigger. Every name here is a `post`
// event kind.

// The control keys whose character the seam types: the browser names them, the machine has a key for
/// each, and ADR 0017 §3.1's table carries them.
const CONTROL_KEYS = new Map([
  ['Enter', '\r'],
  ['Tab', '\t'],
  ['Backspace', '\b'],
  ['Escape', '\u001b'],
]);

// The keys the host names in `event.key` that carry no character, and the cap the keyboard grid prints
// on each: the three modifiers, the arrows, the function row, Help, Undo, Delete, Insert, Clr Home and
// Caps Lock (#685, #707). They travel as keys by position — the machine's own key at the slot the grid
// draws — so the browser's spelling (`ArrowUp`, `Home`, `CapsLock`) is mapped to the grid's label.
// Caps Lock is a `modifier` on the grid but not a held modifier here: it travels as its own make/break
// pair and the machine's IKBD owns its state.
const KEY_SLOTS = new Map([
  ['Shift', 'Shift'],
  ['Control', 'Control'],
  ['Alt', 'Alternate'],
  ['ArrowUp', '↑'],
  ['ArrowDown', '↓'],
  ['ArrowLeft', '←'],
  ['ArrowRight', '→'],
  ['F1', 'F1'],
  ['F2', 'F2'],
  ['F3', 'F3'],
  ['F4', 'F4'],
  ['F5', 'F5'],
  ['F6', 'F6'],
  ['F7', 'F7'],
  ['F8', 'F8'],
  ['F9', 'F9'],
  ['F10', 'F10'],
  ['Help', 'Help'],
  ['Undo', 'Undo'],
  ['Delete', 'Delete'],
  ['Insert', 'Insert'],
  ['Home', 'Clr Home'],
  ['CapsLock', 'Caps Lock'],
]);

// The character a keystroke delivers, or null for a key that carries none (an arrow, an F-key, a
/// modifier). A no-character key still goes by position below when the grid names it; a key with
/// neither — and one whose key has no place in the image's table — is dropped rather than guessed.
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

// The character in the image's own columns, at the event's block first and the main block second,
// unshifted before shifted — the resolver's order (`design/input-path.md` §6 step 3).
function tablePosition(character, block) {
  if (typeof character !== 'string' || character === '' || !keyboardTable || !Array.isArray(keyboardTable.rows)) {
    return null;
  }

  for (const column of ['plain', 'shift']) {
    for (const wanted of [block, 'main']) {
      const row = keyboardTable.rows.find((entry) => entry.block === wanted && entry[column] === character);
      if (row) {
        return row.position;
      }
    }
  }

  return null;
}

// The host key's own machine position, read from the table the panel already draws (#685): the host
// key's unshifted character where the browser named it (`getLayoutMap`), else the character the event
// carried; a key with no character takes the grid's own slot by its cap's label — the two Shifts
// picked by the host's location, left first and right second in reading order.
function positionOf(event) {
  if (KEY_SLOTS.has(event.key)) {
    if (!keyboardTable || !keyboardTable.grid || !Array.isArray(keyboardTable.grid.rows)) {
      return null;
    }

    const name = KEY_SLOTS.get(event.key);
    const positions = [];
    for (const row of keyboardTable.grid.rows) {
      for (const slot of row.slots ?? []) {
        if (slot.name === name) {
          positions.push(slot.position);
        }
      }
    }

    if (positions.length === 0) {
      return null;
    }

    return positions.length === 2 ? positions[event.location === 2 ? 1 : 0] : positions[0];
  }

  const block = event.location === 3 ? 'keypad' : 'main';
  const candidates = [];
  if (hostKeys instanceof Map && typeof event.code === 'string' && hostKeys.has(event.code)) {
    candidates.push(hostKeys.get(event.code));
  }

  if (typeof event.key === 'string' && Array.from(event.key).length === 1) {
    candidates.push(event.key);
  }

  for (const candidate of candidates) {
    const position = tablePosition(candidate, block);
    if (position !== null) {
      return position;
    }
  }

  return null;
}

// Every real keystroke teaches the panel one more code → key pair (#264): a browser with no
// `getLayoutMap` (Firefox) then fills its grey line in as the owner types, and one that has it is
// confirmed rather than assumed. A change redraws the panel once, after the burst.
function learnHostKey(event) {
  if (!event || typeof event.code !== 'string' || typeof event.key !== 'string' || event.key.length !== 1) {
    return;
  }
  if (typedKeys.get(event.key) === event.code) {
    return;
  }
  typedKeys.set(event.key, event.code);
  clearTimeout(keyboardRedraw);
  keyboardRedraw = setTimeout(() => {
    if (keyboardTable) {
      drawKeyboard(keyboardTable);
    }
  }, 400);
}

function keyEvent(event, down) {
  if (event.repeat) {
    return;                          // the machine's own repeat is the machine's (ADR 0017 §3.3)
  }

  learnHostKey(event);

  // Escape releases the capture and is not typed while it does: the capture's own way out is the host's
  // control, and a machine that saw an Escape pressed to leave the screen would be a page fighting itself.
  if (capturing && event.key === 'Escape') {
    setCapture(false);
    event.preventDefault();
    return;
  }

  const character = characterOf(event);
  const position = positionOf(event);
  const block = event.location === 3 ? 1 : 0;
  const held = modifiersOf(event);

  if (character === null) {
    // A no-character key is a key with a place of its own (#685, #707): posted by the grid's slot, the
    // machine sees the key the host pressed — the modifiers, the arrows, the function row, Help, Undo,
    // Delete, Insert, Clr Home and Caps Lock alike. A key with neither a character nor a place in the
    // grid (one the grid does not name, or a host shortcut) is dropped rather than guessed.
    if (!KEY_SLOTS.has(event.key) || position === null) {
      return;
    }

    event.preventDefault();
    post([{
      kind: down ? 'key-down' : 'key-up',
      position,
      block,
      held,
      at: performance.now()
    }]);
    return;
  }

  event.preventDefault();
  const stroke = {
    kind: down ? 'key-down' : 'key-up',
    character,
    block,
    held,
    at: performance.now()
  };
  if (position !== null) {
    stroke.position = position;   // the host key's own identity, across a modifier change mid-stroke
  }

  post([stroke]);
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

// **The page's arming** (#309): the mouse is plugged and the pointer is over the picture. One function,
// called from every gesture that can mean "the owner wants the pointer here" — the entry, a movement, the
// click that also asks for the lock.
function arm() {
  if (mousePlugged() && machineState === 'running') {
    setCapture(true);
  }
}

canvas.addEventListener('pointerenter', arm);

// The first move over the picture arms the page: a page that loads with the cursor already inside gets
// no entry event, and a refresh or a power cycle leaves the cursor exactly there.
canvas.addEventListener('pointermove', arm);

// A click is the gesture the browser accepts a lock request from, and the one the announcement names.
// **Only while the machine runs** (#331): the `showStatus` release hands the pointer back when the
// machine stops, and a `pointerdown` that re-armed and re-locked it while off or paused left the cursor
// hidden over the picture and the drive selects unreachable until Escape.
canvas.addEventListener('pointerdown', () => {
  if (!mousePlugged() || machineState !== 'running') {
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

// Whether the host's pointer is over the picture. The arming asks this instead of trusting an event's
// target, because the target is the browser's to choose and it changes when a lock ends: after Escape the
// next movement arrives on the document, not on the canvas, so a page that armed only from the canvas'
// own `pointermove` stayed un-armed for ever — the owner's "it works once and cannot be re-armed" (#309).
function overCanvas(event) {
  const box = canvas.getBoundingClientRect();
  return event.clientX >= box.left && event.clientX <= box.right
    && event.clientY >= box.top && event.clientY <= box.bottom;
}

window.addEventListener('pointermove', (event) => {
  // **The arming is the page's, and it is independent of the lock** (#309): a movement over the picture
  // arms capture whatever the event's target is — the canvas while unlocked, the document after a lock
  // has ended, the canvas again while locked. A refused or lost lock therefore costs the lock, never the
  // pointer.
  if (!capturing && overCanvas(event)) {
    arm();
  }

  if (!capturing) {
    return;
  }

  // `movementX/Y` are CSS pixels and the canvas is CSS-scaled as a whole to fit the page (#321), so a
  // CSS pixel is `1 / displayScale` host pixels of the picture. The fractional host pixels are carried
  // across events here, before the seam's own count accumulator divides by the mode's scale. `dy` grows
  // downward on both machines, which is `$10`'s default origin (ADR 0017 §3.4's correction of 2026-12-02).
  pointerCarryX += event.movementX / displayScaleX;
  pointerCarryY += event.movementY / displayScaleY;
  const dx = Math.trunc(pointerCarryX);
  const dy = Math.trunc(pointerCarryY);
  pointerCarryX -= dx;
  pointerCarryY -= dy;
  post([{
    kind: 'pointer',
    dx,
    dy,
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
  layout();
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

refreshPads();                       // the sockets' lists exist before the seam answers (#261)
pollStick();

connect();
