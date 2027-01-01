import { Terminal } from './lib/xterm.mjs';
import { ImageAddon } from './lib/addon-image.mjs';
import { WebglAddon } from './lib/addon-webgl.mjs';
import * as careers from './careers.js';
import { KEYS, KEYS_IN, KEYS_OUT, DRAWN, CELLS, SIZE } from './shared.js';

const COLUMNS = 160;
const ROWS = 51;
const $ = id => document.getElementById(id);

/** Covers the game with a message, and a button when there is something to press. */
function cover(message, label, action) {
  $('cover').hidden = false;
  $('message').textContent = message;
  $('progress').hidden = true;
  $('hint').hidden = true;
  $('action').hidden = !label;
  if (label) {
    $('action').textContent = label;
    $('action').onclick = action;
    $('action').focus();
  }
}

const press = (message, label) => new Promise(resolve => cover(message, label, resolve));
const reload = () => location.reload();

/** Shared memory needs the service worker's headers, which a page only gets once it is loaded through it. */
async function isolate() {
  if (crossOriginIsolated) {
    sessionStorage.removeItem('isolating');
    return true;
  }
  if (!navigator.serviceWorker || sessionStorage.getItem('isolating')) return false;
  await navigator.serviceWorker.register('service-worker.js');
  await navigator.serviceWorker.ready;
  sessionStorage.setItem('isolating', 'yes');
  reload();
  return new Promise(() => {});
}

/** Holds a lock while the page is open, so two tabs never write the same career. */
const onlyTab = () => new Promise(resolve => {
  navigator.locks.request('paddock-master', { ifAvailable: true }, lock => {
    resolve(lock !== null);
    return lock && new Promise(() => {});
  });
});

async function createTerminal() {
  await Promise.all(['400 16px "Paddock Mono"', '700 16px "Paddock Mono"'].map(font => document.fonts.load(font, 'A\u28ff')));
  const terminal = new Terminal({
    cols: COLUMNS,
    rows: ROWS,
    scrollback: 0,
    convertEol: true,
    fontFamily: '"Paddock Mono", monospace',
    fontSize: 12,
    theme: { background: '#000000' },
    allowProposedApi: true,
    // The game asks how large a cell is before it draws a race in pixels.
    windowOptions: { getWinSizePixels: true, getCellSizePixels: true },
  });
  terminal.loadAddon(new ImageAddon());
  terminal.open($('terminal'));
  try {
    const webgl = new WebglAddon();
    webgl.onContextLoss(() => webgl.dispose());
    terminal.loadAddon(webgl);
  } catch {
    // Without WebGL the terminal draws more slowly, but it works.
  }
  return terminal;
}

/** The largest text that shows the whole game. */
function fit(terminal) {
  const screen = terminal.element.querySelector('.xterm-screen');
  const before = terminal.options.fontSize;
  let size = Math.floor(2 * Math.min(innerWidth / COLUMNS / 0.6, innerHeight / ROWS / 1.32)) / 2 + 1;
  do {
    size -= 0.5;
    terminal.options.fontSize = size;
  } while (size > 4 && (screen.offsetWidth > innerWidth || screen.offsetHeight > innerHeight));
  return size !== before;
}

// ConsoleKey numbers for keys that are more than a character.
const NAMED = {
  Backspace: 8, Tab: 9, Enter: 13, Escape: 27, PageUp: 33, PageDown: 34, End: 35, Home: 36,
  ArrowLeft: 37, ArrowUp: 38, ArrowRight: 39, ArrowDown: 40, Insert: 45, Delete: 46,
  F1: 112, F2: 113, F3: 114, F4: 115, F6: 117,
};
const HAS_CHARACTER = new Set(['Backspace', 'Tab', 'Enter', 'Escape']);

/** A key press as the game reads it, or null when it is the browser's. */
function encode(event) {
  const typed = [...event.key].length === 1 && event.key.length === 1;
  if (event.metaKey || (!event.getModifierState('AltGraph') && (event.ctrlKey || event.altKey))) return null;
  const shift = event.shiftKey ? 2 << 24 : 0;
  if (!typed) {
    const key = NAMED[event.key];
    return key ? shift | key << 16 | (HAS_CHARACTER.has(event.key) ? key : 0) : null;
  }
  const upper = event.key.toUpperCase();
  const key = /^[A-Z0-9 ]$/.test(upper) ? upper.charCodeAt(0) : { '+': 187, '-': 189, ',': 188, '.': 190 }[event.key] ?? 0;
  return shift | key << 16 | event.key.charCodeAt(0);
}

async function play() {
  if (matchMedia('(pointer: coarse) and (hover: none)').matches) {
    await press('The game needs a keyboard and a large screen. Open this page on a computer to play.', 'Try it here anyway');
    cover('Loading the game…');
    $('progress').hidden = false;
  }
  if (!await isolate()) {
    sessionStorage.removeItem('isolating');
    return cover('This browser would not let the game start. Update it, leave private browsing, or try Chrome, Edge, Firefox or Safari.', 'Try again', reload);
  }
  if (!await onlyTab()) return cover('Paddock Master is already open in another tab. Close that tab first.', 'Try again', reload);

  const warn = message => { $('warning').textContent = message; $('warning').hidden = false; };
  let files = [];
  try {
    files = await careers.load();
    navigator.storage?.persist?.();
  } catch {
    warn('This browser does not let the page save. Your career will be lost when you close the tab.');
  }

  const terminal = await createTerminal();
  fit(terminal);
  const shared = new SharedArrayBuffer(SIZE);
  const memory = new Int32Array(shared);

  let resized;
  addEventListener('resize', () => {
    clearTimeout(resized);
    resized = setTimeout(() => { if (fit(terminal)) Atomics.add(memory, CELLS, 1); }, 150);
  });

  const send = key => {
    const at = Atomics.load(memory, KEYS_IN);
    if (((at - Atomics.load(memory, KEYS_OUT)) | 0) >= 256) return;
    Atomics.store(memory, KEYS + (at & 255), key);
    Atomics.store(memory, KEYS_IN, (at + 1) | 0);
    Atomics.notify(memory, KEYS_IN);
  };
  let running = false;
  addEventListener('keydown', event => {
    const key = running && !event.isComposing ? encode(event) : null;
    if (key === null) return;
    event.preventDefault();
    event.stopPropagation();
    send(key);
  }, { capture: true });
  // The terminal's own answers, pasted text and composed letters.
  terminal.onData(text => {
    for (let index = 0; running && index < text.length; index++) {
      const code = text.charCodeAt(index);
      if (code === 27) send(27 << 16 | 27);
      else if (code >= 32 && code !== 127) send(code);
    }
  });
  addEventListener('beforeunload', event => { if (running) event.preventDefault(); });

  const worker = new Worker('game-worker.js', { type: 'module' });
  const end = (message, label) => {
    running = false;
    worker.terminate();
    cover(message, label, reload);
  };
  // Writes happen one after another, so the newest save is the one that stays.
  let saving = Promise.resolve();
  const save = write => {
    saving = saving.then(write).catch(() => warn('The last save could not be kept. The browser may be out of space.'));
  };
  worker.onerror = event => end(`The game could not start: ${event.message ?? 'unknown error'}`, 'Try again');
  worker.onmessage = async ({ data }) => {
    switch (data.type) {
      case 'write':
        terminal.write(data.text, () => {
          Atomics.add(memory, DRAWN, 1);
          Atomics.notify(memory, DRAWN);
        });
        break;
      case 'store': save(() => careers.store(data.file)); break;
      case 'forget': save(() => careers.forget(data.path)); break;
      case 'progress': $('progress').value = data.loaded / data.total; break;
      case 'started':
        $('cover').hidden = true;
        running = true;
        terminal.focus();
        break;
      case 'exit':
        await saving;
        end('Thanks for playing. Your careers are saved in this browser.', 'Play again');
        break;
      case 'failed':
        console.error(data.message);
        end('The game stopped working. Your last save is safe.', 'Start again');
        break;
    }
  };
  worker.postMessage({ shared, files });
}

play().catch(error => {
  console.error(error);
  cover(`The game could not start: ${error.message}`, 'Try again', reload);
});
