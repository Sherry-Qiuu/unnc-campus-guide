import { spawn } from 'node:child_process';
import { readFile, writeFile, mkdir, rm, copyFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const source = process.argv[2];
if (!source) throw new Error('Usage: node Tools/export-campus.mjs <source project>');
const temp = path.join(root, '_work', 'tmp', 'export');
const profile = path.join(temp, 'edge-profile');
await mkdir(profile, {recursive: true});
const exporterPath = path.join(root, 'Tools', 'Vendor', 'GLTFExporter.r157.js');
let exporter = await readFile(exporterPath, 'utf8');
exporter = exporter.replace(/^import \{([\s\S]*?)\} from 'three';/, 'const {$1} = THREE;')
  .replace(/import \{ decompress \} from .*?;/, "const decompress = () => {throw new Error('Compressed textures are not supported by this export path');};")
  .replace(/export \{ GLTFExporter \};/, 'window.GLTFExporter = GLTFExporter;');
let html = await readFile(path.join(source, 'index.html'), 'utf8');
const bridge = `
window.exportCampus = async function () {
  scene.updateMatrixWorld(true);
  const out = new THREE.Scene();
  out.name = 'UNNC Campus';
  const sectors = new Map();
  const vertexColors = new THREE.Color();
  const matrix = new THREE.Matrix4();
  const point = new THREE.Vector3();
  let meshCount = 0, triangles = 0;
  const materialCopies = new Map();
  function copyMaterial(original, tinted) {
    const key = original.uuid + (tinted ? '_vertex' : '');
    if (!materialCopies.has(key)) {
      let m = original.clone();
      m.name = 'CampusMaterial_' + key;
      m.onBeforeCompile = () => {};
      if (m.map && m.map.image) m.map.needsUpdate = true;
      if (tinted) m.vertexColors = true;
      m.emissiveIntensity = 0;
      materialCopies.set(key, m);
    }
    return materialCopies.get(key);
  }
  function destination(mesh, category) {
    const bounds = new THREE.Box3().setFromObject(mesh);
    bounds.getCenter(point);
    let label;
    if (category === 'Building') {
      let best = null, distance = Infinity;
      for (const mark of WORLD.marks) {
        const d = Math.hypot(point.x - mark.x, point.z - mark.z);
        if (d < distance) { best = mark; distance = d; }
      }
      label = 'Building_' + String(best?.id || 0).padStart(2, '0');
    } else {
      const size = category === 'Vegetation' ? 64 : 128;
      label = category + '_' + Math.floor((point.x + W / 2) / size) + '_' + Math.floor((point.z + H / 2) / size);
    }
    if (!sectors.has(label)) {
      const group = new THREE.Group(); group.name = label;
      out.add(group); sectors.set(label, group);
    }
    return sectors.get(label);
  }
  function addMesh(original, transform, tint, category) {
    const geometry = original.geometry.clone();
    geometry.applyMatrix4(transform);
    // glTF has no non-indexed draw-range field for material groups. Without an
    // explicit index, each exported primitive would draw the complete extrusion,
    // causing its cap material to cover the facade after import into Unity.
    if (!geometry.index && Array.isArray(original.material) && original.material.length > 1) {
      const indices = new Uint32Array(geometry.getAttribute('position').count);
      for (let i = 0; i < indices.length; i++) indices[i] = i;
      geometry.setIndex(new THREE.BufferAttribute(indices, 1));
    }
    geometry.deleteAttribute('tangent');
    if (geometry.getAttribute('color') && geometry.getAttribute('color').itemSize !== 3) geometry.deleteAttribute('color');
    if (tint) {
      const colors = new Float32Array(geometry.getAttribute('position').count * 3);
      for (let i = 0; i < colors.length; i += 3) {colors[i] = tint.r; colors[i + 1] = tint.g; colors[i + 2] = tint.b;}
      geometry.setAttribute('color', new THREE.BufferAttribute(colors, 3));
    }
    const originalMaterials = Array.isArray(original.material) ? original.material : [original.material];
    const materials = originalMaterials.map(m => copyMaterial(m, !!tint));
    const mesh = new THREE.Mesh(geometry, Array.isArray(original.material) ? materials : materials[0]);
    mesh.name = original.name || category + '_mesh_' + meshCount++;
    triangles += (geometry.index ? geometry.index.count : geometry.attributes.position.count) / 3;
    destination(mesh, category).add(mesh);
  }
  for (const top of scene.children) {
    if (top === sky || top === water || top === ground || top.isLight || top.isCamera) continue;
    const building = top === buildingGroup || top === TRENT.group;
    top.traverse(obj => {
      if (!obj.isMesh || !obj.visible || !obj.geometry?.getAttribute('position')) return;
      const materials = Array.isArray(obj.material) ? obj.material : [obj.material];
      if (materials.some(m => m.isShaderMaterial || m.isRawShaderMaterial)) return;
      if (obj.isInstancedMesh) {
        for (let i = 0; i < obj.count; i++) {
          obj.getMatrixAt(i, matrix);
          matrix.premultiply(obj.matrixWorld);
          if (Math.abs(matrix.determinant()) < 1e-8) continue;
          let tint = null;
          if (obj.instanceColor) {obj.getColorAt(i, vertexColors); tint = vertexColors;}
          addMesh(obj, matrix, tint, 'Vegetation');
        }
      } else addMesh(obj, obj.matrixWorld, null, building ? 'Building' : 'Props');
    });
  }
  // Use the deformed ground mesh with its baked base map, without browser shader patches.
  const terrain = new THREE.Mesh(ground.geometry.clone(), new THREE.MeshStandardMaterial({
    map: groundTex, roughness: 1, color: 0xffffff
  }));
  terrain.geometry.applyMatrix4(ground.matrixWorld);
  terrain.name = 'Terrain'; out.add(terrain);
  // Build only wet cells; exporting the browser's full alpha-clipped water plane would flood the campus.
  const positions = [], step = 3;
  for (let x = -W / 2; x < W / 2; x += step) for (let z = -H / 2; z < H / 2; z += step) {
    if (wetAt(x + step / 2, z + step / 2) < 0.52) continue;
    const a = [x, WATER_LEVEL, z], b = [Math.min(W / 2, x + step), WATER_LEVEL, z];
    const c = [b[0], WATER_LEVEL, Math.min(H / 2, z + step)], d = [x, WATER_LEVEL, c[2]];
    positions.push(...a, ...c, ...b, ...a, ...d, ...c);
  }
  const waterGeo = new THREE.BufferGeometry();
  waterGeo.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
  waterGeo.computeVertexNormals();
  const surface = new THREE.Mesh(waterGeo, new THREE.MeshStandardMaterial({color: 0x376e72, roughness: 0.35}));
  surface.name = 'Water'; out.add(surface);
  out.updateMatrixWorld(true);
  const binary = await new GLTFExporter().parseAsync(out, {binary: true, onlyVisible: true, maxTextureSize: 1024});
  window.exportBinary = new Uint8Array(binary);
  window.exportInfo = {meshes: meshCount, triangles, groups: [...sectors.keys()], bytes: binary.byteLength, world: WORLD};
  return {bytes: binary.byteLength, meshes: meshCount, triangles, groups: sectors.size};
};
`;
html = html.replace('(function init() {', bridge + '\n(function init() {');
html = html.replace('(function () {', () => exporter + '\n(function () {');
if (!html.includes('window.GLTFExporter')) throw new Error('Failed to inject exporter');
await writeFile(path.join(temp, 'export.html'), html);
const port = 9351;
const edge = path.join(process.env['ProgramFiles(x86)'], 'Microsoft/Edge/Application/msedge.exe');
const child = spawn(edge, ['--headless=new', '--no-first-run', '--no-default-browser-check', '--disable-extensions',
  '--disable-background-networking', '--remote-debugging-port=' + port, '--user-data-dir=' + profile, 'about:blank'],
  {windowsHide: true, stdio: 'ignore', env: {...process.env, TEMP: profile, TMP: profile}});
const delay = ms => new Promise(resolve => setTimeout(resolve, ms));
let ws;
try {
  let target;
  for (let i = 0; i < 60; i++) {
    try {target = (await (await fetch('http://127.0.0.1:' + port + '/json/list')).json()).find(t => t.type === 'page');} catch {}
    if (target) break; await delay(300);
  }
  if (!target) throw new Error('Edge export session failed to start');
  ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {ws.onopen = resolve; ws.onerror = reject;});
  let next = 0; const pending = new Map();
  ws.onmessage = e => {
    const message = JSON.parse(e.data);
    if (!message.id) {if (message.method === 'Runtime.exceptionThrown') console.error(JSON.stringify(message.params)); return;}
    const p = pending.get(message.id); if (!p) return; pending.delete(message.id);
    message.error ? p.reject(new Error(JSON.stringify(message.error))) : p.resolve(message.result);
  };
  const call = (method, params = {}) => new Promise((resolve, reject) => {
    const id = ++next; pending.set(id, {resolve, reject}); ws.send(JSON.stringify({id, method, params}));
    setTimeout(() => {if (pending.delete(id)) reject(new Error('Timeout: ' + method));}, 180000).unref();
  });
  await call('Runtime.enable');
  const url = pathToFileURL(path.join(temp, 'export.html')); url.search = '?auto=1&lo=1&aerial=0,650,510,0,0,-50';
  await call('Page.navigate', {url: url.href}); await delay(9000);
  const result = await call('Runtime.evaluate', {expression: 'exportCampus()', awaitPromise: true, returnByValue: true});
  if (result.exceptionDetails) throw new Error(JSON.stringify(result.exceptionDetails));
  console.log('EXPORTED', result.result.value);
  const parts = [];
  for (let offset = 0; offset < result.result.value.bytes; offset += 512 * 1024) {
    const part = await call('Runtime.evaluate', {expression: `(() => {let s='';for(const n of exportBinary.subarray(${offset},${offset + 512 * 1024}))s+=String.fromCharCode(n);return btoa(s)})()`, returnByValue: true});
    parts.push(Buffer.from(part.result.value, 'base64'));
  }
  await writeFile(path.join(root, 'Assets/Campus/Models/campus.glb'), Buffer.concat(parts));
  const info = await call('Runtime.evaluate', {expression: 'exportInfo', returnByValue: true});
  await writeFile(path.join(root, 'Assets/Campus/Data/export-info.json'), JSON.stringify(info.result.value, null, 2));
  const bridges = info.result.value.world.paths.filter(p => p.br && !p.h)
    .map(p => ({points: p.p.map(q => ({x: -q[0], y: q[1]}))}));
  await writeFile(path.join(root, 'Assets/Campus/Data/bridges.json'), JSON.stringify({bridges}, null, 2));
  await copyFile(path.join(source, 'assets/map.jpg'), path.join(root, 'Assets/Campus/Textures/campus-map.jpg'));
  await copyFile(path.join(source, 'assets/water_small.png'), path.join(root, 'Assets/Campus/Textures/water-mask.png'));
  await call('Browser.close').catch(() => {});
} finally {
  ws?.close(); await delay(1000); if (child.exitCode === null) child.kill();
  if (path.dirname(profile) === temp) await rm(profile, {recursive: true, force: true, maxRetries: 12, retryDelay: 500});
}
