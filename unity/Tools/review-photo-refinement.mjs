import { spawn } from 'node:child_process';
import { mkdir, writeFile, rm } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const root = path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/(\w:)/, '$1')), '..');
const profile = path.join(root, '_work', 'tmp', 'photo-review', 'profile');
const shots = path.join(root, 'Evidence', 'photo-refinement');
await mkdir(profile, {recursive: true});
await mkdir(shots, {recursive: true});
const edge = path.join(process.env['ProgramFiles(x86)'], 'Microsoft/Edge/Application/msedge.exe');
const port = 9347;
const child = spawn(edge, ['--headless=new', '--no-first-run', '--no-default-browser-check',
  '--disable-extensions', '--disable-background-networking', '--hide-scrollbars',
  `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`, 'about:blank'], {
  windowsHide: true, stdio: 'ignore', env: {...process.env, TEMP: profile, TMP: profile}
});
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
let ws;
try {
  let target;
  for (let i = 0; i < 60; i++) {
    try {
      const targets = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
      target = targets.find(t => t.type === 'page');
      if (target) break;
    } catch {}
    await delay(300);
  }
  if (!target) throw new Error('Headless Edge did not start');
  ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {ws.onopen = resolve; ws.onerror = reject;});
  let id = 0;
  const pending = new Map(), errors = [];
  ws.onmessage = event => {
    const data = JSON.parse(event.data);
    if (data.method === 'Runtime.exceptionThrown') errors.push(data.params.exceptionDetails);
    if (data.id && pending.has(data.id)) {
      const {resolve, reject} = pending.get(data.id); pending.delete(data.id);
      if (data.error) reject(new Error(JSON.stringify(data.error))); else resolve(data.result);
    }
  };
  const call = (method, params = {}) => new Promise((resolve, reject) => {
    const key = ++id; pending.set(key, {resolve, reject});
    ws.send(JSON.stringify({id: key, method, params}));
    setTimeout(() => {if (pending.delete(key)) reject(new Error(`CDP timeout: ${method}`));}, 25000).unref();
  });
  await call('Runtime.enable'); await call('Page.enable');
  await call('Emulation.setDeviceMetricsOverride', {width: 1440, height: 900, deviceScaleFactor: 1, mobile: false});
  const results = [];
  const before = path.join(root, 'Evidence/photo-refinement/baseline/2026-12-17');
  const after = path.join(root, 'Source/CampusWeb');
  const captures = [
    ['before-trent-lake', before, '-265,52,-350,-152,19,-259'],
    ['after-trent-lake', after, '-265,52,-350,-152,19,-259'],
    ['before-trent-park', before, '-90,28,-165,-180,16,-247'],
    ['after-trent-park', after, '-90,28,-165,-180,16,-247'],
    ['before-ieb', before, '-290,34,240,-186,8,177'],
    ['after-ieb', after, '-290,34,240,-186,8,177'],
    ['after-overview', after, '0,650,510,0,0,-50']
  ];
  for (const [name, folder, view] of captures) {
    const uri = pathToFileURL(path.join(folder, 'index.html'));
    uri.search = `?auto=1&inspect=1&lo=1&aerial=${view}&t=10`;
    await call('Page.navigate', {url: uri.href});
    await delay(7000);
    const status = await call('Runtime.evaluate', {
      expression: '({title:document.title,ready:!!window.campusReview, data:window.campusReview?.snapshot()})', returnByValue: true
    });
    const shot = await call('Page.captureScreenshot', {format: 'png'});
    await writeFile(path.join(shots, `${name}.png`), Buffer.from(shot.data, 'base64'));
    results.push({name, ...status.result.value});
    console.log(name, JSON.stringify(status.result.value?.data?.clockFaces || status.result.value?.ready));
  }
  const controls = await call('Runtime.evaluate', {
    expression: `(() => {
      const press = code => {
        dispatchEvent(new KeyboardEvent('keydown', {code}));
        dispatchEvent(new KeyboardEvent('keyup', {code}));
      };
      press('KeyM'); const map = document.getElementById('bigmap').classList.contains('on');
      press('Escape'); const mapClosed = !document.getElementById('bigmap').classList.contains('on');
      press('KeyP'); const album = document.getElementById('album').classList.contains('on');
      press('Escape'); const albumClosed = !document.getElementById('album').classList.contains('on');
      return {map, mapClosed, album, albumClosed};
    })()`, returnByValue: true
  });
  if (!Object.values(controls.result.value).every(Boolean)) throw new Error('Controls failed');
  await writeFile(path.join(shots, 'runtime-check.json'), JSON.stringify({results, controls: controls.result.value, errors}, null, 2));
  console.log('Runtime exceptions:', errors.length);
  if (errors.length) process.exitCode = 1;
  await call('Browser.close').catch(() => {});
} finally {
  ws?.close();
  await delay(1000);
  if (child.exitCode === null) child.kill();
  // The exact disposable profile is inside this review workspace.
  if (path.dirname(profile) === path.join(root, '_work', 'tmp', 'photo-review')) {
    await rm(profile, {recursive: true, force: true, maxRetries: 10, retryDelay: 500});
  }
}
