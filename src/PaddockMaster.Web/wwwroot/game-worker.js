// Runs the game beside the page. The game waits for keys the way a terminal
// program does; only a worker may wait like that, on memory it shares with
// the page. See shared.js for what the memory holds.
import { dotnet } from './_framework/dotnet.js';
import { KEYS, KEYS_IN, KEYS_OUT, DRAWN, CELLS, NEVER, FRAMES_AHEAD } from './shared.js';

self.onmessage = async ({ data: { shared, files } }) => {
  const memory = new Int32Array(shared);
  let sent = 0;
  let cells = Atomics.load(memory, CELLS);
  const keyAvailable = () => Atomics.load(memory, KEYS_IN) !== Atomics.load(memory, KEYS_OUT);

  const browser = {
    write(text) {
      postMessage({ type: 'write', text });
      sent = (sent + 1) | 0;
      // Let the page catch up instead of piling up frames.
      for (let drawn; ((sent - (drawn = Atomics.load(memory, DRAWN))) | 0) > FRAMES_AHEAD;) {
        if (Atomics.wait(memory, DRAWN, drawn, 1000) === 'timed-out') break;
      }
    },
    keyAvailable,
    readKey() {
      const at = Atomics.load(memory, KEYS_OUT);
      while (!keyAvailable()) Atomics.wait(memory, KEYS_IN, at);
      const key = Atomics.load(memory, KEYS + (at & 255));
      Atomics.store(memory, KEYS_OUT, (at + 1) | 0);
      return key;
    },
    sleep: milliseconds => { Atomics.wait(memory, NEVER, 0, milliseconds); },
    cellsChanged() {
      const before = cells;
      cells = Atomics.load(memory, CELLS);
      return cells !== before;
    },
    storedCount: () => files.length,
    storedPath: index => files[index].path,
    storedText: index => files[index].text,
    storedTime: index => files[index].time,
    store: (path, text, time) => postMessage({ type: 'store', file: { path, text, time } }),
    forget: path => postMessage({ type: 'forget', path }),
  };

  try {
    const { setModuleImports, getConfig, runMain } = await dotnet
      .withModuleConfig({
        onDownloadResourceProgress: (loaded, total) => postMessage({ type: 'progress', loaded, total }),
      })
      .withEnvironmentVariable('TERM', 'xterm-256color')
      .withEnvironmentVariable('COLORTERM', 'truecolor')
      .create();
    setModuleImports('browser', browser);
    postMessage({ type: 'started' });
    postMessage({ type: 'exit', code: await runMain(getConfig().mainAssemblyName, ['--saves', '/paddock/saves']) });
  } catch (error) {
    postMessage({ type: 'failed', message: String(error?.stack ?? error) });
  }
};
