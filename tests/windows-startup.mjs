// Launch the packaged Windows app and inspect its first screen through WebView2.
import { spawn } from 'node:child_process';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';

const profile = await mkdtemp(join(tmpdir(), 'chaoslock-ui-'));
const port = 19222; // isolated Windows CI runner, loopback only
const app = spawn('./Chaoslock-preview.exe', [], { env: { ...process.env,
  WEBVIEW2_USER_DATA_FOLDER: profile,
  WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS: '--remote-debugging-port=' + port,
} });
const exited = new Promise(resolve => app.once('exit', resolve));
let socket;
try {
  let page;
  const deadline = Date.now() + 90000;
  while (Date.now() < deadline && !page && app.exitCode === null) {
    try {
      const targets = await (await fetch('http://127.0.0.1:' + port + '/json/list', {signal: AbortSignal.timeout(2000)})).json();
      page = targets.find(t => t.type === 'page' && new URL(t.url).hostname === '127.0.0.1' && new URL(t.url).pathname === '/');
    } catch { /* WebView2 may still be starting. */ }
    if (!page) await delay(250);
  }
  if (!page) throw new Error('WebView2 did not open the local Chaoslock panel');
  socket = new WebSocket(page.webSocketDebuggerUrl);
  const snapshot = new Promise((resolve, reject) => {
    socket.onopen = () => socket.send(JSON.stringify({ id: 1, method: 'Runtime.evaluate', params: {
      expression: '(' + readStartup.toString() + ')()', awaitPromise: true, returnByValue: true,
    } }));
    socket.onerror = () => reject(new Error('Could not connect to the WebView2 inspector'));
    socket.onclose = () => reject(new Error('WebView2 closed before returning the startup state'));
    socket.onmessage = event => {
      const msg = JSON.parse(event.data);
      if (msg.id !== 1) return;
      if (msg.error || msg.result?.exceptionDetails) reject(new Error('Could not read the startup state'));
      else resolve(msg.result.result.value);
    };
  });
  const result = await Promise.race([snapshot, delay(25000, null, {ref: false})]);
  if (!result?.ready) throw new Error('Incomplete Windows startup: ' + JSON.stringify(result));
  console.log('Windows startup:', result);
} finally {
  socket?.close();
  app.kill();
  await exited;
  await rm(profile, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 });
}

// Runs in the actual desktop window. Wait for the Rust backend's initial messages.
async function readStartup() {
  let state;
  const deadline = Date.now() + 15000;
  do {
    const expected = window.ChaosBuiltinModes || [];
    const cards = [...document.querySelectorAll('#modeGrid .mode b')].map(el => el.textContent);
    const versions = document.querySelector('#versions')?.textContent ?? '';
    const players = Number(document.querySelector('#roomPlayers')?.value);
    const ready = expected.length >= 10 && expected.every(m => cards.includes(m.title)) &&
      /程序 v\d.*插件 v\d/.test(versions) && players > 0;
    state = { ready, cards, versions, players };
    if (ready) break;
    await new Promise(resolve => setTimeout(resolve, 200));
  } while (Date.now() < deadline);
  return state;
}
