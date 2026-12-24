
/* ==========================================================================
   宁诺一天 —— 基于校方校园地图矢量化重建的可漫游校园
   坐标系：X 向东，Z 向南，原点在校园中心，单位米
   ========================================================================== */
(function () {
'use strict';

const WORLD = JSON.parse(document.getElementById('worldData').textContent);
const W = WORLD.w, H = WORLD.h;

/* ------------------------------------------------------------------ setup */
const canvas = document.getElementById('c');
// 截图/调试用 ?still 或 ?lo 时降到最低开销（无头软件渲染太慢）
const LOWFX = /[?&](still|lo)=/.test(location.search);
const renderer = new THREE.WebGLRenderer({ canvas, antialias: !LOWFX, powerPreference: 'high-performance' });
renderer.setPixelRatio(LOWFX ? 1 : Math.min(window.devicePixelRatio || 1, 2));
renderer.setSize(innerWidth, innerHeight, false);
const NOFX = LOWFX && !/[?&]shadow=1/.test(location.search);
renderer.shadowMap.enabled = !NOFX;
renderer.shadowMap.type = LOWFX ? THREE.BasicShadowMap : THREE.PCFSoftShadowMap;
if ('outputColorSpace' in renderer) renderer.outputColorSpace = THREE.SRGBColorSpace;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.02;

const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(63, innerWidth / innerHeight, 0.1, 3000);

/* ------- 静态碰撞：把建筑多边形塞进网格，供玩家和摆件查询 ------- */
const COL = { cells: new Map(), size: 24 };
let photoTrentFrame = null;
function cellKey(i, j) { return i + ',' + j; }
for (const p of WORLD.polys) {
  let x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9;
  for (const [x, z] of p.p) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z; }
  const i0 = Math.floor(x0 / COL.size), i1 = Math.floor(x1 / COL.size);
  const j0 = Math.floor(z0 / COL.size), j1 = Math.floor(z1 / COL.size);
  for (let i = i0; i <= i1; i++) for (let j = j0; j <= j1; j++) {
    const k = cellKey(i, j);
    if (!COL.cells.has(k)) COL.cells.set(k, []);
    COL.cells.get(k).push(p.p);
  }
}
function pointInPoly(x, z, pts) {
  let inside = false;
  for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) {
    const xi = pts[i][0], zi = pts[i][1], xj = pts[j][0], zj = pts[j][1];
    if (((zi > z) !== (zj > z)) && (x < ((xj - xi) * (z - zi)) / (zj - zi) + xi)) inside = !inside;
  }
  return inside;
}
function blockedStatic(x, z, r) {
  r = r || 0.45;
  const list = COL.cells.get(cellKey(Math.floor(x / COL.size), Math.floor(z / COL.size)));
  if (!list) return false;
  for (const p of list) {
    if (photoTrentFrame && p === photoTrentFrame.polygon &&
        Math.abs((x - photoTrentFrame.cx) * photoTrentFrame.ux +
          (z - photoTrentFrame.cz) * photoTrentFrame.uz) < 3.6 - r) continue;
    if (pointInPoly(x, z, p)) return true;
    if (r && (pointInPoly(x + r, z, p) || pointInPoly(x - r, z, p) ||
      pointInPoly(x, z + r, p) || pointInPoly(x, z - r, p))) return true;
  }
  return false;
}


/** 生成一块写字的面板（用于校名、指示牌） */
let CJK_FONT = '"PingFang SC","Microsoft YaHei","Source Han Sans SC","Noto Sans CJK SC",sans-serif';
function makeTextPlane(cn, en, wm, hm, opts) {
  opts = opts || {};
  const PX = 90;
  const cv = document.createElement('canvas');
  cv.width = Math.round(wm * PX); cv.height = Math.round(hm * PX);
  const g = cv.getContext('2d');
  g.fillStyle = opts.bg || '#cfc9bd';
  g.fillRect(0, 0, cv.width, cv.height);
  if (opts.border !== false) {
    g.strokeStyle = 'rgba(0,0,0,.18)'; g.lineWidth = 4;
    g.strokeRect(3, 3, cv.width - 6, cv.height - 6);
  }
  g.fillStyle = opts.fg || '#3b3a36';
  g.textAlign = 'center'; g.textBaseline = 'middle';
  if (en) {
    g.font = '600 ' + Math.round(cv.height * 0.42) + 'px ' + CJK_FONT;
    g.fillText(cn, cv.width / 2, cv.height * 0.40);
    g.font = '500 ' + Math.round(cv.height * 0.11) + 'px ' + CJK_FONT;
    g.globalAlpha = 0.75;
    g.fillText(en, cv.width / 2, cv.height * 0.76);
    g.globalAlpha = 1;
  } else {
    g.font = '600 ' + Math.round(cv.height * 0.44) + 'px ' + CJK_FONT;
    g.fillText(cn, cv.width / 2, cv.height * 0.52);
  }
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  const mat = new THREE.MeshStandardMaterial({ map: t, roughness: 0.85 });
  return new THREE.Mesh(new THREE.PlaneGeometry(wm, hm), mat);
}


/* --------------------------------------------------------------- 主题色板 */
const PAL = {
  dayTop: 0x8cb6da, dayBot: 0xd6dde0,
  nightTop: 0x0a1524, nightBot: 0x22344a,
  duskTop: 0x2f4668, duskBot: 0xe2a173,
  haze: 0xb9c9d2
};

/* ------------------------------------------------------------------- 天空 */
const skyUni = {
  top: { value: new THREE.Color(PAL.dayTop) },
  bot: { value: new THREE.Color(PAL.dayBot) },
  off: { value: 0.0 }
};
const sky = new THREE.Mesh(
  new THREE.SphereGeometry(1600, 32, 16),
  new THREE.ShaderMaterial({
    uniforms: skyUni, side: THREE.BackSide, depthWrite: false,
    vertexShader: 'varying float vY; void main(){ vY = normalize(position).y; gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }',
    fragmentShader: 'varying float vY; uniform vec3 top; uniform vec3 bot; void main(){ float k = clamp(vY*1.15+0.14, 0.0, 1.0); vec3 c = mix(bot, top, pow(k,0.85)); gl_FragColor = vec4(c,1.0); }'
  })
);
sky.frustumCulled = false;
scene.add(sky);

/* 云：一张程序化的絮状贴图，铺在一个大圆环面上，随天气缓慢转动 */
(function clouds() {
  const N = 512, cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d');
  g.clearRect(0, 0, N, N);
  for (let i = 0; i < 210; i++) {
    const x = Math.random() * N, y = Math.random() * N;
    const r = 14 + Math.random() * 56;
    const grd = g.createRadialGradient(x, y, 0, x, y, r);
    const a = 0.10 + Math.random() * 0.30;
    grd.addColorStop(0, 'rgba(255,255,255,' + a.toFixed(3) + ')');
    grd.addColorStop(0.55, 'rgba(255,255,255,' + (a * 0.45).toFixed(3) + ')');
    grd.addColorStop(1, 'rgba(255,255,255,0)');
    g.fillStyle = grd;
    g.beginPath(); g.arc(x, y, r, 0, 7); g.fill();
  }
  const tex = new THREE.CanvasTexture(cv);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  if ('colorSpace' in tex) tex.colorSpace = THREE.SRGBColorSpace;
  const mat = new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, side: THREE.BackSide,
    uniforms: { map: { value: tex }, uOp: { value: 1.0 }, uTint: { value: new THREE.Color(0xf3f6f8) } },
    vertexShader: [
      'varying vec2 vUv; varying float vY;',
      'void main(){ vUv = uv; vY = normalize(position).y;',
      '  gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }'
    ].join('\n'),
    fragmentShader: [
      'uniform sampler2D map; uniform float uOp; uniform vec3 uTint;',
      'varying vec2 vUv; varying float vY;',
      'void main(){ vec4 t = texture2D(map, vUv);',
      '  float fade = smoothstep(-0.02, 0.34, vY);',   // 靠近地平线渐隐，避免出现硬边
      '  gl_FragColor = vec4(uTint, t.a * fade * uOp); }'
    ].join('\n')
  });
  const ring = new THREE.Mesh(new THREE.SphereGeometry(1450, 40, 14, 0, Math.PI * 2, 0, Math.PI * 0.56), mat);
  ring.frustumCulled = false;
  ring.rotation.z = 0.1;
  scene.add(ring);
  window.__clouds = ring;
})();

scene.fog = new THREE.Fog(PAL.haze, 430, 1900);

/* ------------------------------------------------------------------ 光照 */
const hemi = new THREE.HemisphereLight(0xbcd6ea, 0x4a4a3a, 0.75);
scene.add(hemi);
const ambient = new THREE.AmbientLight(0xffffff, 0.16);
scene.add(ambient);
const sun = new THREE.DirectionalLight(0xfff2dd, 2.1);
sun.castShadow = true;
sun.shadow.mapSize.set(LOWFX ? 768 : 2048, LOWFX ? 768 : 2048);
sun.shadow.camera.near = 1;
sun.shadow.camera.far = 520;
sun.shadow.bias = -0.0006;
sun.shadow.normalBias = 0.6;
const SH = 190;
sun.shadow.camera.left = -SH; sun.shadow.camera.right = SH;
sun.shadow.camera.top = SH; sun.shadow.camera.bottom = -SH;
scene.add(sun);
scene.add(sun.target);
sun.shadow.camera.updateProjectionMatrix();

/* --------------------------------------------------------------- 贴图加载 */
const loader = new THREE.TextureLoader();
function tex(src, srgb) {
  const t = loader.load(src);
  if (srgb && 'colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = renderer.capabilities.getMaxAnisotropy ? Math.min(8, renderer.capabilities.getMaxAnisotropy()) : 4;
  return t;
}
const groundTex = tex(TEX.ground, true);
const waterTex = tex(TEX.water, false);
const pmaskTex = tex(TEX.pmask, false);   // 铺装掩膜（3 px/m）

/* ------------------------------------------------------------------ 地面 */
/* 地面不再铺一堆多边形网格，而是由一张着色器直接算：
   铺装掩膜 → 石材大板；其余 → 草地。这样没有接缝、没有碎片三角形、
   也不会出现「铺装比草地暗一块亮一块」的拼贴感 —— 之前地面看着乱，
   一半原因就是地图上每条描边在铺装之间留下了 0.4 m 的缝。 */
/* 一张可平铺的细节图：R = 草叶高频，G = 苔痕中频，B = 斑块低频。 */
function makeGroundDetail() {
  const N = 512, cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d');
  g.fillStyle = 'rgb(140,132,140)'; g.fillRect(0, 0, N, N);

  const wrapDraw = (fn) => {
    for (const ox of [-N, 0, N]) for (const oy of [-N, 0, N]) fn(ox, oy);
  };
  // 低频斑块（B 通道）
  for (let i = 0; i < 44; i++) {
    const x = Math.random() * N, y = Math.random() * N;
    const r = 26 + Math.random() * 74;
    const v = 90 + Math.random() * 100;
    wrapDraw((ox, oy) => {
      if (x + ox < -r || x + ox > N + r || y + oy < -r || y + oy > N + r) return;
      const gr = g.createRadialGradient(x + ox, y + oy, 0, x + ox, y + oy, r);
      gr.addColorStop(0, 'rgba(0,0,' + (v | 0) + ',.5)');
      gr.addColorStop(1, 'rgba(0,0,' + (v | 0) + ',0)');
      g.fillStyle = gr;
      g.beginPath(); g.arc(x + ox, y + oy, r, 0, Math.PI * 2); g.fill();
    });
  }
  // 中频苔痕（G 通道）
  for (let i = 0; i < 420; i++) {
    const x = Math.random() * N, y = Math.random() * N;
    const r = 5 + Math.random() * 17;
    const v = 96 + Math.random() * 88;
    wrapDraw((ox, oy) => {
      if (x + ox < -r || x + ox > N + r || y + oy < -r || y + oy > N + r) return;
      const gr = g.createRadialGradient(x + ox, y + oy, 0, x + ox, y + oy, r);
      gr.addColorStop(0, 'rgba(0,' + (v | 0) + ',0,.34)');
      gr.addColorStop(1, 'rgba(0,' + (v | 0) + ',0,0)');
      g.fillStyle = gr;
      g.beginPath(); g.arc(x + ox, y + oy, r, 0, Math.PI * 2); g.fill();
    });
  }
  // 高频草叶（R 通道）
  for (let i = 0; i < 11000; i++) {
    const x = Math.random() * N, y = Math.random() * N;
    const h = 2.5 + Math.random() * 6.5;
    const lean = (Math.random() - 0.5) * 2.6;
    const v = 104 + Math.random() * 112;
    g.strokeStyle = 'rgba(' + (v | 0) + ',' + (v | 0) + ',' + (v | 0) + ',.55)';
    g.lineWidth = 0.7 + Math.random() * 0.9;
    wrapDraw((ox, oy) => {
      const bx = x + ox, by = y + oy;
      if (bx < -6 || bx > N + 6 || by < -6 || by > N + 6) return;
      g.beginPath(); g.moveTo(bx, by); g.lineTo(bx + lean, by - h); g.stroke();
    });
  }
  const t = new THREE.CanvasTexture(cv);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.anisotropy = 4;
  return t;
}
const detailTex = makeGroundDetail();

/* 石材铺装大板：一张图 2.7 m（3 列 x 6 行 → 0.9 x 0.45 m 错缝） */
const STONE_TILE = 2.7;
function makeStoneTex() {
  const N = 512, cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d');
  const cw = N / 3, chh = N / 6;
  g.fillStyle = '#6f6b5f'; g.fillRect(0, 0, N, N);                 // 板缝
  for (let row = 0; row < 6; row++) {
    const off = (row % 2) * cw * 0.5;
    for (let col = -1; col < 4; col++) {
      const x = col * cw + off, y = row * chh;
      // 色差要克制：差太多就成迷彩拼贴了
      const t = 0.955 + Math.random() * 0.09;
      const w = Math.random() * 3;
      g.fillStyle = 'rgb(' + Math.round(182 * t + w) + ',' + Math.round(176 * t + w) + ',' +
        Math.round(162 * t + w) + ')';
      g.fillRect(x + 1.5, y + 1.5, cw - 3, chh - 3);
      // 板面颗粒
      for (let i = 0; i < 40; i++) {
        const v = 140 + Math.random() * 70;
        g.fillStyle = 'rgba(' + (v | 0) + ',' + ((v - 5) | 0) + ',' + ((v - 15) | 0) + ',.16)';
        g.fillRect(x + 2 + Math.random() * (cw - 7), y + 2 + Math.random() * (chh - 7), 1.7, 1.7);
      }
    }
  }
  const t = new THREE.CanvasTexture(cv);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.anisotropy = 8;
  return t;
}
const stoneTex = makeStoneTex();

const groundMat = new THREE.MeshStandardMaterial({ map: groundTex, roughness: 0.97, metalness: 0.0 });
groundMat.onBeforeCompile = sh => {
  sh.uniforms.detail = { value: detailTex };
  sh.uniforms.stone = { value: stoneTex };
  sh.uniforms.pmask = { value: pmaskTex };
  sh.vertexShader = 'varying vec3 vWpos;\n' + sh.vertexShader.replace(
    '#include <begin_vertex>',
    '#include <begin_vertex>\n vWpos = (modelMatrix * vec4(position,1.0)).xyz;');
  sh.fragmentShader = [
    'uniform sampler2D detail;',
    'uniform sampler2D stone;',
    'uniform sampler2D pmask;',
    'varying vec3 vWpos;',
    ''                       // 末尾必须留一个换行：three 的片元源码以 #define 开头
  ].join('\n') + sh.fragmentShader.replace('#include <map_fragment>', [
    '#include <map_fragment>',
    'vec2 wp = vWpos.xz;',
    // ---- 草：三种尺度叠加，脚下一米内有草叶，远处有明暗斑
    'float f1 = texture2D(detail, wp * 1.11).r;',
    'float f2 = texture2D(detail, wp * 0.217).g;',
    'float f3 = texture2D(detail, wp * 0.031).b;',
    'vec3 lawn = diffuseColor.rgb * (1.0 + (f1 - 0.5) * 0.42 + (f2 - 0.5) * 0.22 + (f3 - 0.5) * 0.13);',
    'lawn.g *= 1.0 + (f1 - 0.5) * 0.34 + (f2 - 0.5) * 0.10;',
    // ---- 石：贴图是 sRGB，自定义采样不走 three 的转换，这里手动转线性
    'vec3 st = texture2D(stone, wp / 2.7).rgb;',
    'st *= vec3(0.82, 0.79, 0.74);',
    'st *= 1.0 + (texture2D(detail, wp * 0.0115).b - 0.5) * 0.30;',
    'st *= 1.0 + (texture2D(detail, wp * 0.047).g - 0.5) * 0.16;',
    'st *= 1.0 + (texture2D(detail, wp * 0.31).r - 0.5) * 0.05;',
    // ---- 按掩膜混合；窄窄一条过渡让边像切割出来的，不像糊的
    'float pm = texture2D(pmask, vMapUv).r;',
    'float sm = smoothstep(0.34, 0.46, pm);',
    // 铺装靠边的一圈压暗一点，等于给路缘石留了一道影
    'float pu = texture2D(pmask, vMapUv + vec2(0.0004, 0.0)).r;',
    'float pv2 = texture2D(pmask, vMapUv + vec2(0.0, 0.00037)).r;',
    'float pEdge = max(abs(pm - pu), abs(pm - pv2));',
    'st *= 1.0 - clamp(pEdge * 1.9, 0.0, 0.16) * step(0.45, pm);',
    'diffuseColor.rgb = mix(lawn, st, sm);'
  ].join('\n'));
};
/* 地形不是一个平面：湖泊与河道的位置把网格压下去，做出真正的河床和岸坡。
   这样水面是落在坑里的，不是铺在地面上的一块蓝色贴纸。 */
const WATER_LEVEL = -1.05;   // 水面比步道低一米多，跟实景照片一致
const BED_DEPTH = 3.40;      // 河床再往下挖：中间水深约 2.4 m
const BANK_M0 = 0.48;        // 岸坡起点（湿区掩膜值）—— 紧贴岸线，水面就不会露不出来
const BANK_M1 = 0.70;        // 岸坡落到底（河底）
// 世界任意点相对基准面的高度（湖/河挖下去的那部分为负）
function groundHeight(x, z) {
  const m = wetAt(x, z);
  if (m <= BANK_M0) return 0;
  const t = Math.min(1, (m - BANK_M0) / (BANK_M1 - BANK_M0));
  return -BED_DEPTH * t * t * (3 - 2 * t);
}
const GSEG_W = LOWFX ? 168 : 384;
const GSEG_H = Math.round(GSEG_W * H / W);
const groundGeo = new THREE.PlaneGeometry(W, H, GSEG_W, GSEG_H);
const ground = new THREE.Mesh(groundGeo, groundMat);
ground.rotation.x = -Math.PI / 2;
ground.receiveShadow = true;
scene.add(ground);

/* 用湖沼掩膜（和 water 贴图同一张）当高度图：
   先做一个模糊版本当岸坡过渡，再把区域内顶点向下压。 */
function carveBasin(img) {
  const NW = 1024, NH = Math.max(8, Math.round(NW * H / W));
  const cv = document.createElement('canvas');
  cv.width = NW; cv.height = NH;
  const c = cv.getContext('2d', { willReadFrequently: true });
  c.fillStyle = '#000'; c.fillRect(0, 0, NW, NH);
  // 模糊半径就是岸坡的柔化宽度：约 1.6 m，坡就立起来了
  c.filter = 'blur(' + Math.max(1, Math.round(NW / W * 1.6)) + 'px)';
  c.drawImage(img, 0, 0, NW, NH);
  c.filter = 'none';
  const d = c.getImageData(0, 0, NW, NH).data;
  window.__WF = { d, NW, NH };
  const pos = groundGeo.attributes.position, uv = groundGeo.attributes.uv;
  for (let i = 0; i < pos.count; i++) {
    const u = uv.getX(i), v = uv.getY(i);
    const mx = Math.min(NW - 1, Math.max(0, (u * (NW - 1)) | 0));
    const my = Math.min(NH - 1, Math.max(0, ((1 - v) * (NH - 1)) | 0));
    const m = d[((my * NW + mx) << 2)] / 255;
    if (m <= BANK_M0) continue;
    const t = Math.min(1, (m - BANK_M0) / (BANK_M1 - BANK_M0));
    const sm = t * t * (3 - 2 * t);
    pos.setZ(i, -BED_DEPTH * sm);
  }
  pos.needsUpdate = true;
  groundGeo.computeVertexNormals();
  groundGeo.computeBoundingSphere();
}
(function loadMasks() {
  // three 的 onLoad 给的是 texture，不是 image
  const imgOf = t => t && (t.image || (t.source && t.source.data));
  let need = 2;
  const ready = () => {
    if (--need > 0) return;
    try { plantTrees(); } catch (e) { console.warn('trees', e); }
    try { streetKit(); } catch (e) { console.warn('lamps', e); }
    try { buildPaths(); } catch (e) { console.warn('paths', e); }
    try { buildShore(); } catch (e) { console.warn('shore', e); }
    try { buildLiving(); } catch (e) { console.warn('living', e); }
  };
  new THREE.TextureLoader().load(TEX.water, t => {
    const img = imgOf(t);
    if (img && img.width) { try { carveBasin(img); } catch (e) { console.warn('basin', e); } }
    ready();
  });
  new THREE.TextureLoader().load(TEX.paved, t => {
    const img = imgOf(t);
    if (img && img.width) { try { loadPaved(img); } catch (e) { console.warn('paved', e); } }
    ready();
  });
})();

// 校园外的城市地面（压在河床之下，避免从湖底穿出来）
const outer = new THREE.Mesh(
  new THREE.PlaneGeometry(2600, 2600),
  new THREE.MeshStandardMaterial({ color: 0x5b5a53, roughness: 1 })
);
outer.rotation.x = -Math.PI / 2;
outer.position.y = WATER_LEVEL - 0.12;
outer.receiveShadow = true;
scene.add(outer);


/* ------------------------------------------------------------------ 路网
   路面几何直接来自官方平面图的矢量线稿：tools/map_roads.py 把 PDF 里每一条
   路缘线抽出来、栅格化、连通域分割，还原成「图上真实存在的铺装面」，
   再按面宽分成车行道（沥青）和人行铺装（石材）。这里只是把它们铺成实体网格，
   所以玩家脚下的路，和平面图上的路是同一条。 */
function wetAt(x, z) {
  const wf = window.__WF;
  if (!wf) return 0;
  const u = ((x / W + 0.5) * (wf.NW - 1)) | 0;
  const v = ((z / H + 0.5) * (wf.NH - 1)) | 0;
  if (u < 0 || v < 0 || u >= wf.NW || v >= wf.NH) return 0;
  return wf.d[((v * wf.NW + u) << 2)] / 255;
}

/* 铺装掩膜：判断某点是不是落在路面上（树种不种得上、桥面在不在脚下都靠它） */
function loadPaved(img) {
  const NW = 900, NH = Math.round(NW * H / W);
  const cv = document.createElement('canvas');
  cv.width = NW; cv.height = NH;
  const c = cv.getContext('2d', { willReadFrequently: true });
  c.fillStyle = '#000'; c.fillRect(0, 0, NW, NH);
  c.drawImage(img, 0, 0, NW, NH);
  window.__PV = { d: c.getImageData(0, 0, NW, NH).data, NW, NH };
}
function pavedAt(x, z) {
  const pv = window.__PV;
  if (!pv) return 0;
  const u = ((x / W + 0.5) * (pv.NW - 1)) | 0;
  const v = ((z / H + 0.5) * (pv.NH - 1)) | 0;
  if (u < 0 || v < 0 || u >= pv.NW || v >= pv.NH) return 0;
  return pv.d[((v * pv.NW + u) << 2)] / 255;
}

const DECK_Y = 0.10;                     // 桥面标高（铺装现在是平的，桥只高一点点）
const BRIDGE_POLYS = [];                 // 过河点轮廓（map_roads.py 从图上推出来的）
function deckAt(x, z) {
  for (let i = 0; i < BRIDGE_POLYS.length; i++) if (pointInPoly(x, z, BRIDGE_POLYS[i])) return true;
  return false;
}
/* 玩家脚下的高度：有铺装的地方就踩在铺装上（桥上是桥面），
   没有铺装才回到地形。这样既不会掉进河床，也不会陷在路下面。 */
function surfaceHeight(x, z) {
  if (deckAt(x, z)) return DECK_Y;
  if (pavedAt(x, z) > 0.35) return 0.06;
  return groundHeight(x, z);
}

function buildPaths() {
  if (window.__paths || /[?&]nopath=1/.test(location.search)) return;
  window.__paths = true;
  // 地面铺装已经由着色器画（见 groundMat），这里只造「浮在水上的东西」：
  // 桥面、桥板、桥墩、栏杆。多边形数量从 500+ 降到 5，接缝问题彻底消失。
  const P = (WORLD.paths || []).filter(p => p.br && !p.h);
  if (!P.length) return;

  const deckMat = new THREE.MeshStandardMaterial({ color: 0x9a9384, roughness: 0.94, side: THREE.DoubleSide });
  const railMat = new THREE.MeshStandardMaterial({ color: 0x6d7168, roughness: 0.55, metalness: 0.3 });
  const vecs = pts => pts.map(q => new THREE.Vector2(q[0], -q[1]));

  for (const o of P) {
    const shape = new THREE.Shape(vecs(o.p));
    BRIDGE_POLYS.push(o.p);
    const bb = { x0: 1e9, x1: -1e9, z0: 1e9, z1: -1e9 };
    for (const q of o.p) {
      if (q[0] < bb.x0) bb.x0 = q[0];
      if (q[0] > bb.x1) bb.x1 = q[0];
      if (q[1] < bb.z0) bb.z0 = q[1];
      if (q[1] > bb.z1) bb.z1 = q[1];
    }
    // 桥板：顶面 + 侧板一次挤出
    const slab = new THREE.ExtrudeGeometry(shape, { depth: 0.42, bevelEnabled: false });
    const sm = new THREE.Mesh(slab, deckMat);
    sm.rotation.x = -Math.PI / 2;
    sm.position.y = DECK_Y - 0.42;
    sm.castShadow = sm.receiveShadow = true;
    scene.add(sm);
    // 桥墩
    for (const f of [0.3, 0.7]) {
      const pier = new THREE.Mesh(new THREE.BoxGeometry(
        Math.min(1.6, (bb.x1 - bb.x0) * 0.18), 3.2,
        Math.min(4.0, (bb.z1 - bb.z0) * 0.6)), deckMat);
      pier.position.set(bb.x0 + (bb.x1 - bb.x0) * f, DECK_Y - 0.42 - 1.6, (bb.z0 + bb.z1) / 2);
      scene.add(pier);
    }
    // 只在水上那一段装栏杆
    const ring = o.p;
    for (let i = 0; i < ring.length; i++) {
      const a = ring[i], b = ring[(i + 1) % ring.length];
      const L = Math.hypot(b[0] - a[0], b[1] - a[1]);
      if (L < 1.5 || L > 42) continue;
      const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
      if (wetAt(mx, mz) < 0.30) continue;
      const r = new THREE.Mesh(new THREE.BoxGeometry(L, 0.95, 0.09), railMat);
      r.position.set(mx, DECK_Y + 0.48, mz);
      r.rotation.y = -Math.atan2(b[1] - a[1], b[0] - a[0]);
      r.castShadow = true;
      scene.add(r);
    }
  }
}

/* ------------------------------------------------------------------ 驳岸
   实景里湖不是「地里积水」，是砌了石驳岸的水道：步道 → 压顶石 → 石墙 → 水面。
   这里沿水面轮廓砌压顶、挡墙；临铺装的一侧再加一道石栏板，
   所以人走到水边是站在栏板后面，下不去。 */
function buildShore() {
  if (window.__shore) return;
  window.__shore = true;
  const R = WORLD.shore || [];
  if (!R.length) return;
  const TOP = 0.02;
  const WALL_BOT = WATER_LEVEL - 0.5;
  const wallPos = [], parPos = [];
  const balusters = [];
  // 沿 a→b 架一根方料
  const beam = (arr, x0, z0, x1, z1, y0, y1, th) => {
    const ddx = x1 - x0, ddz = z1 - z0, LL = Math.hypot(ddx, ddz) || 1e-3;
    const ux = ddx / LL, uz = ddz / LL, mx2 = -uz, mz2 = ux, hh = th / 2;
    const P = (s2, o, y) => [x0 + ux * s2 + mx2 * o, y, z0 + uz * s2 + mz2 * o];
    const A = P(0, -hh, y0), B = P(LL, -hh, y0), C = P(LL, hh, y0), D = P(0, hh, y0);
    const E = P(0, -hh, y1), F = P(LL, -hh, y1), G = P(LL, hh, y1), H = P(0, hh, y1);
    const tri = (p, q, r) => arr.push(p[0], p[1], p[2], q[0], q[1], q[2], r[0], r[1], r[2]);
    tri(A, B, C); tri(A, C, D);
    tri(E, F, G); tri(E, G, H);
    tri(A, B, F); tri(A, F, E);
    tri(D, C, G); tri(D, G, H);
    tri(A, D, H); tri(A, H, E);
    tri(B, C, G); tri(B, G, F);
  };
  const tri = (arr, a, b, c) => {
    arr.push(a[0], a[1], a[2], b[0], b[1], b[2], c[0], c[1], c[2]);
  };
  const quad = (arr, a, b, c, d) => { tri(arr, a, b, c); tri(arr, a, c, d); };

  for (const ring of R) {
    for (let i = 0; i < ring.length; i++) {
      const a = ring[i], b = ring[(i + 1) % ring.length];
      const dx = b[0] - a[0], dz = b[1] - a[1];
      const L = Math.hypot(dx, dz);
      if (L < 0.6) continue;
      let nx = dz / L, nz = -dx / L;
      const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
      // 法线指向陆地一侧（湿区掩膜更小的一边）
      if (wetAt(mx + nx * 1.0, mz + nz * 1.0) > wetAt(mx - nx * 1.0, mz - nz * 1.0)) {
        nx = -nx; nz = -nz;
      }
      // 挡墙：从压顶一直砌到水面以下
      quad(wallPos, [a[0], TOP, a[1]], [b[0], TOP, b[1]],
        [b[0], WALL_BOT, b[1]], [a[0], WALL_BOT, a[1]]);
      // 压顶：往陆地一侧铺 30 cm，把铺装和草地的缝盖住
      const O = 1.15;   // 岸边一条 1.15 m 宽的压顶石带，盖住铺装和水之间的缝
      quad(wallPos, [a[0], TOP + 0.008, a[1]], [b[0], TOP + 0.008, b[1]],
        [b[0] + nx * O, TOP + 0.008, b[1] + nz * O], [a[0] + nx * O, TOP + 0.008, a[1] + nz * O]);

      // 临铺装的地方才装栏板（草地护岸不装，跟实景一致）
      if (pavedAt(mx + nx * 1.2, mz + nz * 1.2) < 0.25) continue;
      let nearBridge = false;
      for (let t = -1; t <= 1 && !nearBridge; t++) {
        for (let s2 = 0; s2 <= 3; s2++) {
          const qx = mx + nx * (0.4 + s2 * 1.3) + (dx / L) * t * 2.6;
          const qz = mz + nz * (0.4 + s2 * 1.3) + (dz / L) * t * 2.6;
          if (deckAt(qx, qz)) { nearBridge = true; break; }
        }
      }
      if (nearBridge) continue;
      // 石栏杆：底下一条基座、上面一条扶手，中间立柱 —— 跟实景照片里的
      // 那一圈石栏板一个做法，不是一堵墙，水从缝隙里能看见
      beam(parPos, a[0] + nx * 0.58, a[1] + nz * 0.58, b[0] + nx * 0.58, b[1] + nz * 0.58,
        TOP, TOP + 0.12, 0.30);                       // 基座
      beam(parPos, a[0] + nx * 0.58, a[1] + nz * 0.58, b[0] + nx * 0.58, b[1] + nz * 0.58,
        TOP + 0.80, TOP + 0.93, 0.26);                // 扶手
      // 立柱：沿这一段按 0.34 m 间距排
      const n = Math.max(1, Math.round(L / 0.34));
      for (let j = 0; j < n; j++) {
        const s0 = (j + 0.5) / n;
        balusters.push([a[0] + dx * s0 + nx * 0.58, a[1] + dz * s0 + nz * 0.58,
          Math.atan2(dz, dx)]);
      }
    }
  }

  const add = (arr, mat) => {
    if (!arr.length) return;
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(arr, 3));
    g.computeVertexNormals();
    const m = new THREE.Mesh(g, mat);
    m.castShadow = true; m.receiveShadow = true;
    scene.add(m);
  };
  add(wallPos, new THREE.MeshStandardMaterial({
    color: 0xb3ab99, roughness: 0.95, side: THREE.DoubleSide
  }));
  const stoneMat = new THREE.MeshStandardMaterial({
    color: 0xc0b9a7, roughness: 0.9, side: THREE.DoubleSide
  });
  add(parPos, stoneMat);

  if (balusters.length) {
    const g = new THREE.CylinderGeometry(0.062, 0.082, 0.68, 6);
    const inst = new THREE.InstancedMesh(g, stoneMat, balusters.length);
    const dum = new THREE.Object3D();
    for (let i = 0; i < balusters.length; i++) {
      const q = balusters[i];
      dum.position.set(q[0], TOP + 0.46, q[1]);
      dum.rotation.set(0, -q[2], 0);
      dum.updateMatrix();
      inst.setMatrixAt(i, dum.matrix);
    }
    inst.instanceMatrix.needsUpdate = true;
    inst.castShadow = false;
    scene.add(inst);
  }
}

/* ------------------------------------------------------------------ 水面 */
const waterUniform = { value: 0 };
const waterMat = new THREE.MeshStandardMaterial({
  color: 0x3a5450, roughness: 0.46, metalness: 0.0,
  alphaMap: waterTex, transparent: true, opacity: 1.0, alphaTest: 0.05,
  depthWrite: true
});
// 水面细碎波纹：轻微扰动法线，让湖面不是一块塑料
waterMat.onBeforeCompile = sh => {
  sh.uniforms.uTime = waterUniform;
  sh.vertexShader = 'varying vec2 vWp;\n' + sh.vertexShader.replace(
    '#include <begin_vertex>',
    '#include <begin_vertex>\n vWp = (modelMatrix * vec4(position,1.0)).xz;');
  sh.fragmentShader = 'uniform float uTime;\nvarying vec2 vWp;\n' + sh.fragmentShader.replace(
    '#include <normal_fragment_maps>',
    '#include <normal_fragment_maps>\n' +
    'float r1 = sin(vWp.x*0.42 + uTime*0.9) * cos(vWp.y*0.33 - uTime*0.7);\n' +
    'float r2 = sin((vWp.x+vWp.y)*0.9 - uTime*1.2);\n' +
    'normal = normalize(normal + vec3(r1*0.03, 0.0, r2*0.03));');
  // 掠射角反一层天光：远看整条河是亮的，近看是深的
  sh.fragmentShader = sh.fragmentShader.replace(
    '#include <emissivemap_fragment>',
    '#include <emissivemap_fragment>\n' +
    'float fres = pow(1.0 - clamp(dot(normalize(vViewPosition), normal), 0.0, 1.0), 4.0);\n' +
    'totalEmissiveRadiance += vec3(0.30, 0.38, 0.44) * fres * 0.65;');
};
const water = new THREE.Mesh(new THREE.PlaneGeometry(W, H), waterMat);
water.rotation.x = -Math.PI / 2;
water.position.y = WATER_LEVEL;
scene.add(water);

/* ============================================================== 建筑外立面
   配色直接取自宁诺实景照片（钟楼墙体 rgb(166,166,149)、檐口白 rgb(212,218,198)、
   玻璃 rgb(30,38,42)），再用「横向石材分层 + 深色横向窗带」重建校园的立面语言。 */
// Exterior refinements use approved local photographs, not the search categories.
// Dimensions are visual estimates; the calibrated building polygons stay fixed.
function makePhotoFacade(key, style, px) {
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(style.module * px);
  canvas.height = Math.round(style.storey * px);
  const ctx = canvas.getContext('2d'), w = canvas.width, h = canvas.height;
  const emission = document.createElement('canvas');
  emission.width = w; emission.height = h;
  const light = emission.getContext('2d');
  light.fillStyle = '#000'; light.fillRect(0, 0, w, h);
  if (key === 'trent') {
    ctx.fillStyle = '#cbc8b7'; ctx.fillRect(0, 0, w, h);
    for (let row = 0; row < 10; row++) {
      const y = row * h / 10;
      ctx.strokeStyle = 'rgba(78,76,67,.15)'; ctx.lineWidth = 0.7;
      ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(w, y);
      for (let x = (row % 2) * w / 4; x < w; x += w / 2) {
        ctx.moveTo(x, y); ctx.lineTo(x, y + h / 10);
      }
      ctx.stroke();
    }
    const x = w * 0.22, y = h * 0.16, ww = w * 0.56, hh = h * 0.61;
    ctx.fillStyle = '#9b9889'; ctx.fillRect(x - 7, y - 7, ww + 14, hh + 14);
    ctx.fillStyle = '#dedbcc'; ctx.fillRect(x - 4, y - 4, ww + 8, hh + 8);
    const glass = ctx.createLinearGradient(0, y, 0, y + hh);
    glass.addColorStop(0, '#142731'); glass.addColorStop(0.45, '#55717d');
    glass.addColorStop(0.7, '#30434a'); glass.addColorStop(1, '#1d3038');
    ctx.fillStyle = glass; ctx.fillRect(x, y, ww, hh);
    ctx.fillStyle = '#293337';
    ctx.fillRect(x + ww / 2 - 2, y, 4, hh);
    ctx.fillRect(x, y + hh * 0.32, ww, 3);
    ctx.fillRect(x, y + hh * 0.70, ww, 3);
    ctx.fillStyle = '#e4dfce'; ctx.fillRect(x - 8, y + hh + 3, ww + 16, 5);
    ctx.fillStyle = 'rgba(55,53,44,.22)'; ctx.fillRect(x - 7, y + hh + 8, ww + 14, 3);
    light.fillStyle = '#392e1c'; light.fillRect(x, y, ww, hh);
  } else {
    const glass = ctx.createLinearGradient(0, 0, w, h);
    glass.addColorStop(0, '#578397'); glass.addColorStop(0.4, '#23495c');
    glass.addColorStop(0.7, '#6b929f'); glass.addColorStop(1, '#345868');
    ctx.fillStyle = glass; ctx.fillRect(0, 0, w, h);
    ctx.fillStyle = '#bfc9c8';
    for (let x = 0; x < w; x += w / 3) ctx.fillRect(x, 0, 3, h);
    ctx.fillStyle = '#253b43'; ctx.fillRect(0, h * 0.48, w, 2);
    ctx.fillRect(0, h - 4, w, 4);
    // Fine horizontal framing replaces the generic heavy laboratory spandrel.
    light.fillStyle = '#192a32'; light.fillRect(0, 0, w, h);
  }
  const map = new THREE.CanvasTexture(canvas), emis = new THREE.CanvasTexture(emission);
  map.colorSpace = emis.colorSpace = THREE.SRGBColorSpace;
  map.wrapS = map.wrapT = emis.wrapS = emis.wrapT = THREE.RepeatWrapping;
  map.anisotropy = emis.anisotropy = 8;
  return {map, emis, module: style.module, storey: style.storey};
}

function clipPhotoPolygon(points, limit, keepLeft) {
  const result = [];
  for (let i = 0; i < points.length; i++) {
    const a = points[i], b = points[(i + 1) % points.length];
    const insideA = keepLeft ? a[0] <= limit : a[0] >= limit;
    const insideB = keepLeft ? b[0] <= limit : b[0] >= limit;
    if (insideA) result.push(a);
    if (insideA !== insideB) {
      const t = (limit - a[0]) / (b[0] - a[0]);
      result.push([limit, a[1] + t * (b[1] - a[1])]);
    }
  }
  return result;
}

function addTrentPhotoShell(poly, height) {
  // Keep the original perimeter while opening the central ground-level passage.
  for (const [edge, left] of [[-3.6, true], [3.6, false]]) {
    const local = clipPhotoPolygon(TRENT.body, edge, left);
    const world = local.map(([x, z]) => TRENT.toWorld(x, z));
    buildingGroup.add(extrudeWall(world, 0, 6.9, 'trent'));
  }
  buildingGroup.add(extrudeWall(poly.p, 6.9, height, 'trent'));
}

function addTrentPhotoTower(group, stone, trim, dark, roof) {
  const boxes = [], trims = [], darks = [];
  const add = (list, w, h, d, x, y, z) => list.push({w, h, d, x, y, z});
  const tiers = [
    {w: 9.8, y: 14.4, h: 3.0},
    {w: 6.4, y: 17.4, h: 8.8},
    {w: 6.9, y: 26.2, h: 7.0},
    {w: 6.4, y: 33.2, h: 4.0}
  ];
  for (const tier of tiers) {
    add(boxes, tier.w, tier.h, tier.w, 0, tier.y, 0);
    add(trims, tier.w + 0.8, 0.35, tier.w + 0.8, 0, tier.y + tier.h - 0.35, 0);
  }
  for (const [nx, nz, yaw] of [[0, -1, Math.PI], [0, 1, 0], [-1, 0, -Math.PI / 2], [1, 0, Math.PI / 2]]) {
    const face = new THREE.Group(); face.rotation.y = yaw;
    face.position.set(nx * 3.48, 0, nz * 3.48);
    const pane = (w, h, x, y, z, material) => {
      const mesh = new THREE.Mesh(new THREE.PlaneGeometry(w, h), material);
      mesh.position.set(x, y, z); face.add(mesh); return mesh;
    };
    // Circular geometry avoids the black square surrounding the former clock plane.
    const clock = new THREE.Mesh(new THREE.CircleGeometry(1.04, 32), clockMat);
    clock.position.set(0, 29.8, 0.045); face.add(clock);
    const rim = new THREE.Mesh(new THREE.TorusGeometry(1.09, 0.065, 5, 32), trim);
    rim.position.copy(clock.position); face.add(rim);
    pane(0.85, 1.8, 0, 21.4, -0.22, dark);
    pane(1.65, 2.3, 0, 27.9, 0.01, dark);
    // Slender pilasters frame the clock bay; the upper stage has a small slit window.
    for (const x of [-2.6, 2.6]) {
      const pilaster = new THREE.Mesh(new THREE.BoxGeometry(0.55, 6.7, 0.3), trim);
      pilaster.position.set(x, 29.55, 0.1); face.add(pilaster);
    }
    pane(0.9, 1.25, 0, 35.05, -0.2, dark);
    const pediment = new THREE.Shape();
    pediment.moveTo(-3.85, 32.8); pediment.lineTo(3.85, 32.8);
    pediment.lineTo(0, 34.15); pediment.closePath();
    const cap = new THREE.Mesh(new THREE.ExtrudeGeometry(pediment, {depth: 0.22, bevelEnabled: false}), stone);
    cap.position.z = 0.15; face.add(cap);
    for (let i = 0; i < 7; i++) {
      const bar = new THREE.Mesh(new THREE.BoxGeometry(0.055, 0.65, 0.08), trim);
      bar.position.set(-1.1 + i * 2.2 / 6, 26.45, 0.3); face.add(bar);
    }
    const rail = new THREE.Mesh(new THREE.BoxGeometry(2.5, 0.10, 0.5), trim);
    rail.position.set(0, 26.8, 0.22); face.add(rail);
    group.add(face);
  }
  add(trims, 8.1, 0.45, 8.1, 0, 37.2, 0);
  const hip = new THREE.Mesh(new THREE.CylinderGeometry(0.15, 5.55, 1.0, 4), roof);
  hip.rotation.y = Math.PI / 4; hip.position.set(0, 38.15, 0); group.add(hip);
  add(darks, 0.10, 3.0, 0.10, 0, 38.6, 0);
  add(darks, 2.2, 0.09, 0.09, 0.2, 40.3, 0);
  add(darks, 0.08, 0.85, 0.08, 0, 40.0, 0);
  for (const [parts, material, name] of [[boxes, stone, 'Trent stone tower'],
    [trims, trim, 'Trent cornices'], [darks, dark, 'Trent weather vane']]) {
    const mesh = new THREE.Mesh(boxesGeometry(parts), material); mesh.name = name;
    mesh.castShadow = mesh.receiveShadow = true; group.add(mesh);
  }
}

function addTrentParkGateway(group, stone, trim, dark) {
  const crossings = [];
  // The central courtyard edge is recessed. Align the entrance with the two
  // side piers, otherwise the existing wing walls would bury its slit windows.
  for (const sampleX of [-7.1, 0, 7.1]) for (let i = 0; i < TRENT.body.length; i++) {
    const a = TRENT.body[i], b = TRENT.body[(i + 1) % TRENT.body.length];
    if ((a[0] <= sampleX && b[0] > sampleX) || (b[0] <= sampleX && a[0] > sampleX))
      crossings.push(a[1] + (b[1] - a[1]) * (sampleX - a[0]) / (b[0] - a[0]));
  }
  const z = Math.max(...crossings);
  const gateway = new THREE.Group(); gateway.name = 'Trent teaching-side gateway';
  gateway.position.z = z;
  const stoneParts = [], trimParts = [];
  for (const x of [-7.1, 7.1]) {
    stoneParts.push({w: 4.2, h: 17.1, d: 4.4, x, y: 0, z: 0.8});
    trimParts.push({w: 5.0, h: 0.35, d: 5.1, x, y: 17.1, z: 0.8});
    trimParts.push({w: 4.5, h: 0.3, d: 4.8, x, y: 4.5, z: 0.8});
    const slit = new THREE.Mesh(new THREE.PlaneGeometry(1.25, 9.3), dark);
    slit.position.set(x, 9.6, 3.02); gateway.add(slit);
    for (let row = 0; row < 5; row++) {
      const bar = new THREE.Mesh(new THREE.BoxGeometry(1.6, 0.09, 0.15), trim);
      bar.position.set(x, 5.5 + row * 1.8, 3.11); gateway.add(bar);
    }
  }
  stoneParts.push({w: 9.2, h: 3.4, d: 3.2, x: 0, y: 6.9, z: 1.4});
  trimParts.push({w: 9.8, h: 0.45, d: 3.6, x: 0, y: 10.3, z: 1.4});
  // Repeated side piers give the entrance a real recess rather than a flat door decal.
  for (const x of [-3.95, 3.95]) for (let d = 0; d < 4; d++)
    stoneParts.push({w: 0.65, h: 6.9, d: 0.65, x, y: 0, z: -d * 2.0});
  for (const [parts, material] of [[stoneParts, stone], [trimParts, trim]]) {
    const mesh = new THREE.Mesh(boxesGeometry(parts), material);
    mesh.castShadow = mesh.receiveShadow = true; gateway.add(mesh);
  }
  group.add(gateway);
}

function addIebPhotoDetails(poly, height) {
  const group = new THREE.Group(); group.name = 'IEB photograph-based exterior';
  const metal = new THREE.MeshStandardMaterial({color: 0xd3d9d4, roughness: 0.65, metalness: 0.2});
  const green = new THREE.MeshStandardMaterial({color: 0x293f2a, roughness: 1});
  const [cx, cz] = centroid(poly.p);
  for (let i = 0; i < poly.p.length; i++) {
    const a = poly.p[i], b = poly.p[(i + 1) % poly.p.length];
    const dx = b[0] - a[0], dz = b[1] - a[1], length = Math.hypot(dx, dz);
    if (length < 1) continue;
    const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
    let nx = -dz / length, nz = dx / length;
    if (pointInPoly(mx + nx * 0.1, mz + nz * 0.1, poly.p)) {nx = -nx; nz = -nz;}
    const direction = nx * (mx - cx) + nz * (mz - cz);
    const count = Math.max(1, Math.round(length / 2.6));
    for (let j = 0; j < count; j++) {
      const t = (j + 0.5) / count, px = a[0] + dx * t, pz = a[1] + dz * t;
      // Outer faces carry planted strips; inner faces use light projecting fins.
      const planted = direction > 12 && j % 3 === 1;
      const screen = new THREE.Mesh(new THREE.BoxGeometry(planted ? 0.62 : 0.18,
        height - 4.3, planted ? 0.22 : 0.7), planted ? green : metal);
      screen.position.set(px + nx * 0.18, 4.3 + (height - 4.3) / 2, pz + nz * 0.18);
      screen.rotation.y = Math.atan2(-dz, dx); group.add(screen);
    }
    for (const y of [4.3, height + 0.08]) {
      const band = new THREE.Mesh(new THREE.BoxGeometry(length, 0.23, 0.28), metal);
      band.position.set(mx + nx * 0.18, y, mz + nz * 0.18);
      band.rotation.y = Math.atan2(-dz, dx); group.add(band);
    }
  }
  group.traverse(obj => {if (obj.isMesh) obj.castShadow = obj.receiveShadow = true;});
  buildingGroup.add(group);
}

function photoClockFaces() {
  const faces = [];
  TRENT.group.updateMatrixWorld(true);
  TRENT.group.traverse(mesh => {
    if (mesh.material !== clockMat) return;
    const orientation = mesh.getWorldQuaternion(new THREE.Quaternion());
    faces.push({normal: new THREE.Vector3(0, 0, 1).applyQuaternion(orientation).toArray(),
      position: mesh.getWorldPosition(new THREE.Vector3()).toArray()});
  });
  return faces;
}

function addTrentPhotoRoof(group, perimeter, height, inside) {
  const canvas = document.createElement('canvas'); canvas.width = 128; canvas.height = 128;
  const ctx = canvas.getContext('2d');
  ctx.fillStyle = '#253540'; ctx.fillRect(0, 0, 128, 128);
  ctx.strokeStyle = '#85969b'; ctx.lineWidth = 1;
  for (let i = 0; i <= 6; i++) {
    ctx.beginPath(); ctx.moveTo(i * 128 / 6, 0); ctx.lineTo(i * 128 / 6, 128); ctx.stroke();
    ctx.beginPath(); ctx.moveTo(0, i * 128 / 6); ctx.lineTo(128, i * 128 / 6); ctx.stroke();
  }
  const map = new THREE.CanvasTexture(canvas); map.colorSpace = THREE.SRGBColorSpace;
  const material = new THREE.MeshStandardMaterial({map, roughness: 0.45, metalness: 0.15});
  const minX = Math.min(...perimeter.map(p => p[0])), maxX = Math.max(...perimeter.map(p => p[0]));
  const minZ = Math.min(...perimeter.map(p => p[1])), maxZ = Math.max(...perimeter.map(p => p[1]));
  for (let x = minX + 5; x < maxX - 4; x += 9) for (let z = minZ + 4; z < maxZ - 4; z += 8) {
    if (Math.abs(x) < 13 && z < 10) continue;
    if (![[-3,-2],[-3,2],[3,-2],[3,2]].every(p => inside(x + p[0], z + p[1]))) continue;
    const panel = new THREE.Mesh(new THREE.BoxGeometry(5.4, 0.13, 3.6), material);
    panel.name = 'Trent roof solar array'; panel.position.set(x, height + 0.65, z);
    group.add(panel);
  }
}

const STYLES = {
  trent:   { wall: 0xcbc8b7, band: 0xa5a28d, trim: 0xdfe0d0, glass: 0x1e262a, bays: 1, module: 4.6, storey: 4.8, green: false, base: 0xb6b19f, roof: 0x85847b },
  ieb:     { wall: 0xc9d2d3, band: 0x2b3a41, trim: 0xd7dedb, glass: 0x345868, bays: 3, module: 4.8, storey: 4.6, green: false, base: 0x607e89, roof: 0x888d86 },
  lab:     { wall: 0xd3d2cc, band: 0x2b3a41, trim: 0xe4e3dc, glass: 0x1b2a33, bays: 3, module: 6.4, storey: 4.2, green: true,  base: 0xa5a296, roof: 0x8d8a83, curtain: true },
  library: { wall: 0xd6d5ce, band: 0xc2c1b9, trim: 0xeeede6, glass: 0x35525e, bays: 2, module: 7.4, storey: 4.6, green: false, base: 0xb0afa8, roof: 0x86837c },
  portico: { wall: 0xcdc9ba, band: 0xb7b3a2, trim: 0xe6e3d8, glass: 0x243a41, bays: 3, module: 6.8, storey: 4.5, green: true,  base: 0xa09b8e, roof: 0x8a877f },
  brick:   { wall: 0x94705b, band: 0x7f5f4c, trim: 0xc9bda9, glass: 0x20282e, bays: 3, module: 4.4, storey: 4.0, green: false, base: 0x7a5c49, roof: 0x6e625b },
  dorm:    { wall: 0xcfc4b0, band: 0xb8a992, trim: 0xe6ddcb, glass: 0x252f35, bays: 4, module: 5.2, storey: 3.2, green: false, base: 0xb2ac9e, roof: 0x8f8c85, accent: 0xa2623f },
  tower:   { wall: 0x9a5b45, band: 0x874c39, trim: 0xd8d4c8, glass: 0x3d5866, bays: 3, module: 5.4, storey: 3.2, green: false, base: 0x8e8a80, roof: 0x8b8781 },
  hall:    { wall: 0xcac4b6, band: 0xb5afa0, trim: 0xe2ded1, glass: 0x2b3d44, bays: 2, module: 8.0, storey: 5.6, green: false, base: 0xaea89a, roof: 0x84817a },
  arena:   { wall: 0xc0bbae, band: 0xaba699, trim: 0xdcd8cb, glass: 0x222f36, bays: 3, module: 9.0, storey: 6.2, green: false, base: 0xa5a093, roof: 0x807d76 },
  house:   { wall: 0xbdb29f, band: 0xa79d8b, trim: 0xd8cebb, glass: 0x252d33, bays: 1, module: 4.8, storey: 3.4, green: false, base: 0x9a9080, roof: 0x6b5f52 },
  svc:     { wall: 0xbcb7aa, band: 0xa7a295, trim: 0xdad6c9, glass: 0x2b3d44, bays: 2, module: 7.0, storey: 4.6, green: false, base: 0x9e998c, roof: 0x85827b },
  podium:  { wall: 0xa8a396, band: 0x94907f, trim: 0xd2cfc0, glass: 0x1c2429, bays: 2, module: 8.0, storey: 4.3, green: false, base: 0x94907f, roof: 0x6b6a63 }
};

const hex = n => '#' + n.toString(16).padStart(6, '0');

/** 生成一张「一个开间 × 一层」的立面贴图，同时生成自发光窗户图。
 *  立面语言参照实景：石材横向分缝 → 窗下裙板 → 深色横向窗带 → 顶部檐线 */
function makeFacade(key) {
  const s = STYLES[key];
  const PX = 64;
  if (key === 'trent' || key === 'ieb') return makePhotoFacade(key, s, PX);
  const w = Math.round(s.module * PX), h = Math.round(s.storey * PX);
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  const g = cv.getContext('2d');
  const ev = document.createElement('canvas'); ev.width = w; ev.height = h;
  const ge = ev.getContext('2d');
  ge.fillStyle = '#000'; ge.fillRect(0, 0, w, h);
  g.fillStyle = hex(s.wall); g.fillRect(0, 0, w, h);

  // ---- 1. 石材横向分层（0.52 m 一层，明暗交错，做出宁诺那种「条石」感）
  const ch = 0.52 * PX;
  const cw = hex(s.wall), cb = hex(s.band);
  for (let y = 0, i = 0; y < h; y += ch, i++) {
    if (i % 2 === 0) {
      g.fillStyle = 'rgba(0,0,0,.055)';
      g.fillRect(0, y, w, ch);
    }
    g.fillStyle = 'rgba(0,0,0,.13)'; g.fillRect(0, y, w, 1);
    g.fillStyle = 'rgba(255,255,255,.16)'; g.fillRect(0, y + 1, w, 1);
  }
  // 砖立面改画砖缝
  if (key === 'brick') {
    g.fillStyle = cb; g.fillRect(0, 0, w, h);
    for (let y = 0, i = 0; y < h; y += 0.078 * PX, i++) {
      g.fillStyle = 'rgba(255,255,255,.10)'; g.fillRect(0, y, w, 1);
      const off = (i % 2) * 0.12 * PX;
      for (let x = off; x < w; x += 0.24 * PX) {
        g.fillStyle = 'rgba(255,255,255,.055)'; g.fillRect(x, y, 1, 0.078 * PX);
      }
    }
  }

  // ---- 宿舍塔楼：红砖竖垛 + 通高玻璃条 + 每层阳台栏板（对照 res23 实景）
  if (key === 'tower') {
    const bays = s.bays, bw2 = w / bays;
    g.fillStyle = hex(s.wall); g.fillRect(0, 0, w, h);
    for (let y = 0, i = 0; y < h; y += 0.075 * PX, i++) {
      g.fillStyle = 'rgba(255,255,255,.075)'; g.fillRect(0, y, w, 1);
      const off = (i % 2) * 0.12 * PX;
      for (let x = off; x < w; x += 0.24 * PX) {
        g.fillStyle = 'rgba(0,0,0,.05)'; g.fillRect(x, y, 1, 0.075 * PX);
      }
    }
    for (let i = 0; i < bays; i++) {
      const x = i * bw2;
      g.fillStyle = hex(s.trim);
      g.fillRect(x + bw2 * 0.04, 0, bw2 * 0.12, h);
      g.fillStyle = 'rgba(0,0,0,.16)';
      g.fillRect(x + bw2 * 0.16, 0, Math.max(1.5, bw2 * 0.012), h);
      const gx = x + bw2 * 0.20, gw = bw2 * 0.72;
      const lg = g.createLinearGradient(gx, 0, gx, h);
      lg.addColorStop(0, '#20303a');
      lg.addColorStop(0.35, hex(s.glass));
      lg.addColorStop(0.62, '#6b8494');
      lg.addColorStop(1, '#25333c');
      g.fillStyle = lg;
      g.fillRect(gx, h * 0.12, gw, h * 0.66);
      g.fillStyle = hex(s.trim);
      g.fillRect(gx, h * 0.12, gw, Math.max(2, h * 0.016));
      g.fillRect(gx, h * 0.78 - Math.max(2, h * 0.016), gw, Math.max(2, h * 0.016));
      g.fillStyle = 'rgba(226,224,214,.5)';
      for (let m = 1; m < 3; m++) g.fillRect(gx + gw * m / 3, h * 0.12, 1.6, h * 0.66);
      g.fillStyle = hex(s.trim); g.fillRect(gx, h * 0.79, gw, h * 0.055);
      g.fillStyle = 'rgba(0,0,0,.22)'; g.fillRect(gx, h * 0.845, gw, Math.max(2, h * 0.012));
      g.fillStyle = 'rgba(40,44,46,.5)';
      g.fillRect(gx + gw * 0.62, h * 0.60, gw * 0.22, h * 0.12);
      ge.fillStyle = 'rgba(255,' + (204 + Math.random() * 40 | 0) + ',' + (150 + Math.random() * 60 | 0) + ',' + (0.22 + Math.random() * 0.42).toFixed(2) + ')';
      ge.fillRect(gx, h * 0.12, gw, h * 0.66);
    }
    g.fillStyle = 'rgba(0,0,0,.22)'; g.fillRect(0, 0, w, Math.max(2, h * 0.02));
    g.fillStyle = 'rgba(255,255,255,.28)'; g.fillRect(0, Math.max(2, h * 0.02), w, Math.max(1, h * 0.01));
    const rt2 = new THREE.CanvasTexture(cv), et2 = new THREE.CanvasTexture(ev);
    if ('colorSpace' in rt2) rt2.colorSpace = THREE.SRGBColorSpace;
    if ('colorSpace' in et2) et2.colorSpace = THREE.SRGBColorSpace;
    rt2.wrapS = rt2.wrapT = THREE.RepeatWrapping;
    et2.wrapS = et2.wrapT = THREE.RepeatWrapping;
    rt2.anisotropy = et2.anisotropy = 8;
    return { map: rt2, emis: et2, module: s.module, storey: s.storey };
  }

  const n = s.bays;
  const padX = s.module * 0.085 * PX;
  const gap = s.module * 0.055 * PX;
  const bw = (w - padX * 2 - gap * (n - 1)) / n;
  const top = h * 0.215, bot = h * 0.80;

  // ---- 2. 窗下裙板：比墙体略深，宽度与窗同，形成横向节奏
  for (let i = 0; i < n; i++) {
    const x = padX + i * (bw + gap);
    g.fillStyle = 'rgba(0,0,0,.055)';
    g.fillRect(x, bot, bw, h * 0.155);
    g.fillStyle = 'rgba(255,255,255,.10)';
    g.fillRect(x, bot, bw, 1);
  }

  // ---- 3a. 玻璃幕墙（理工学院各楼都是这种白框玻璃盒子）
  if (s.curtain) {
    const gy0 = h * 0.06, gy1 = h * 0.96;
    g.fillStyle = hex(s.band); g.fillRect(0, gy1 - h * 0.10, w, h * 0.10);
    const cg = g.createLinearGradient(0, gy0, 0, gy1);
    cg.addColorStop(0, '#16232b');
    cg.addColorStop(0.35, '#2b424e');
    cg.addColorStop(0.55, '#54707c');
    cg.addColorStop(1, '#1d2b33');
    g.fillStyle = cg; g.fillRect(0, gy0, w, gy1 - gy0);
    ge.fillStyle = 'rgba(190,214,232,.34)'; ge.fillRect(0, gy0, w, gy1 - gy0);
    // 白色竖挺 + 横挺
    g.fillStyle = hex(s.trim);
    for (let x = 0; x < w; x += 0.85 * PX) g.fillRect(x, gy0, Math.max(2, 0.06 * PX), gy1 - gy0);
    g.fillRect(0, gy0, w, Math.max(3, 0.08 * PX));
    g.fillRect(0, gy0 + (gy1 - gy0) * 0.62, w, Math.max(3, 0.07 * PX));
    g.fillRect(0, gy1 - Math.max(3, 0.09 * PX), w, Math.max(3, 0.09 * PX));
    // 每层一小段实墙裙板
    g.fillStyle = hex(s.band);
    g.fillRect(0, gy0, w, h * 0.035);
    const rt0 = new THREE.CanvasTexture(cv), et0 = new THREE.CanvasTexture(ev);
    if ('colorSpace' in rt0) rt0.colorSpace = THREE.SRGBColorSpace;
    if ('colorSpace' in et0) et0.colorSpace = THREE.SRGBColorSpace;
    rt0.wrapS = rt0.wrapT = THREE.RepeatWrapping;
    et0.wrapS = et0.wrapT = THREE.RepeatWrapping;
    rt0.anisotropy = et0.anisotropy = 8;
    return { map: rt0, emis: et0, module: s.module, storey: s.storey };
  }

  // ---- 3. 窗带
  for (let i = 0; i < n; i++) {
    const x = padX + i * (bw + gap);
    // 洞口上部深挑檐投影
    g.fillStyle = 'rgba(0,0,0,.34)';
    g.fillRect(x - 1, top - h * 0.045, bw + 2, h * 0.045);
    g.fillStyle = 'rgba(0,0,0,.5)';
    g.fillRect(x - 2, top - 2, bw + 4, 2);
    // 玻璃
    const gg = g.createLinearGradient(x, top, x, bot);
    gg.addColorStop(0, '#0d1518');
    gg.addColorStop(0.30, hex(s.glass));
    gg.addColorStop(0.62, '#4b6169');
    gg.addColorStop(1, hex(s.glass));
    g.fillStyle = gg;
    g.fillRect(x, top, bw, bot - top);
    // 窗框：浅色细边 + 中竖梃 + 一道横梃
    g.fillStyle = hex(s.trim);
    g.fillRect(x, top, bw, Math.max(2, h * 0.012));
    g.fillRect(x, bot - Math.max(2, h * 0.014), bw, Math.max(2, h * 0.014));
    g.fillRect(x, top, Math.max(1.5, w * 0.006), bot - top);
    g.fillRect(x + bw - Math.max(1.5, w * 0.006), top, Math.max(1.5, w * 0.006), bot - top);
    g.fillStyle = 'rgba(226,224,214,.62)';
    const mull = key === 'dorm' ? 2 : (bw > 1.6 * PX ? 2 : 1);
    for (let m = 1; m <= mull; m++) g.fillRect(x + (bw * m) / (mull + 1) - 1, top, 2, bot - top);
    g.fillRect(x, top + (bot - top) * 0.56, bw, 1.6);
    // 窗台外挑 + 压顶
    g.fillStyle = hex(s.trim);
    g.fillRect(x - 3, bot, bw + 6, Math.max(3, h * 0.019));
    g.fillStyle = 'rgba(0,0,0,.22)';
    g.fillRect(x - 3, bot + Math.max(3, h * 0.019), bw + 6, Math.max(1, h * 0.008));
    // 自发光
    const lit = 0.26 + Math.random() * 0.5;
    ge.fillStyle = 'rgba(255,' + (206 + Math.random() * 36 | 0) + ',' + (146 + Math.random() * 62 | 0) + ',' + lit.toFixed(2) + ')';
    ge.fillRect(x, top, bw, bot - top);
  }

  // ---- 4. 壁柱：开间之间的浅色竖向石材，边上一道暗影
  for (let i = 0; i <= n; i++) {
    const x = i === 0 ? 0 : (i === n ? w - gap * 0.6 : padX + i * (bw + gap) - gap);
    if (i > 0 && i < n) {
      g.fillStyle = 'rgba(255,255,255,.20)'; g.fillRect(x + gap * 0.6, 0, Math.max(1.4, w * 0.006), h);
      g.fillStyle = 'rgba(0,0,0,.11)'; g.fillRect(x + gap, 0, Math.max(1.2, w * 0.005), h);
    }
  }

  // ---- 5. 楼层檐线
  g.fillStyle = 'rgba(0,0,0,.20)'; g.fillRect(0, 0, w, Math.max(2, h * 0.014));
  g.fillStyle = 'rgba(255,255,255,.34)'; g.fillRect(0, Math.max(2, h * 0.014), w, Math.max(1, h * 0.008));

  // ---- 6. 宿舍的色带 / 实验楼的层间金属带
  if (key === 'dorm' && s.accent) {
    g.fillStyle = hex(s.accent); g.globalAlpha = 0.55;
    g.fillRect(0, h * 0.006, w, Math.max(2, h * 0.016)); g.globalAlpha = 1;
  }
  if (key === 'lab' || key === 'library') {
    g.fillStyle = 'rgba(98,98,94,.34)'; g.fillRect(0, h * 0.955, w, h * 0.024);
  }

  const rt = new THREE.CanvasTexture(cv);
  const et = new THREE.CanvasTexture(ev);
  if ('colorSpace' in rt) rt.colorSpace = THREE.SRGBColorSpace;
  if ('colorSpace' in et) et.colorSpace = THREE.SRGBColorSpace;
  rt.wrapS = rt.wrapT = THREE.RepeatWrapping;
  et.wrapS = et.wrapT = THREE.RepeatWrapping;
  rt.anisotropy = et.anisotropy = 8;
  return { map: rt, emis: et, module: s.module, storey: s.storey };
}

const FACADE = {};
['trent', 'ieb', 'lab', 'library', 'portico', 'brick', 'dorm', 'tower', 'hall', 'arena', 'house', 'svc', 'podium'].forEach(k => { FACADE[k] = makeFacade(k); });

const roofMats = {};
function roofMat(c) {
  if (!roofMats[c]) roofMats[c] = new THREE.MeshStandardMaterial({ color: c, roughness: 0.94, metalness: 0 });
  return roofMats[c];
}
const greenRoofMats = {};
function greenRoofMat() {
  if (!greenRoofMats.g) greenRoofMats.g = new THREE.MeshStandardMaterial({ color: 0x6b7b47, roughness: 1 });
  return greenRoofMats.g;
}

const facadeMats = {};
function facadeMat(key) {
  if (!facadeMats[key]) {
    const f = FACADE[key], s = STYLES[key];
    facadeMats[key] = new THREE.MeshStandardMaterial({
      map: f.map, emissiveMap: f.emis, emissive: 0xffffff, emissiveIntensity: 0,
      roughness: 0.88, metalness: 0.02
    });
    facadeMats[key].userData.tile = { u: s.module, v: s.storey };
  }
  return facadeMats[key];
}

/** 按世界坐标缩放的 UV：ExtrudeGeometry 用米做 UV，因此 repeat = 1/模数 */
function applyTileUV(geo, tile) {
  const m = new THREE.Matrix4().makeScale(1 / tile.u, 1 / tile.v, 1);
  geo.applyMatrix4(m);
}

/* ------------------------------------------------------- 建筑几何构建 */
const buildingGroup = new THREE.Group();
scene.add(buildingGroup);

function centroid(pts) {
  let x = 0, z = 0;
  for (const p of pts) { x += p[0]; z += p[1]; }
  return [x / pts.length, z / pts.length];
}

function shapeFrom(pts, inset) {
  const sh = new THREE.Shape();
  let use = pts;
  if (inset && inset !== 1) {
    const [cx, cz] = centroid(pts);
    use = pts.map(p => [cx + (p[0] - cx) * inset, cz + (p[1] - cz) * inset]);
  }
  // THREE.Shape 在 XY 平面，这里让 Y = -Z，旋转 -90° 后正好回到世界 Z
  sh.moveTo(use[0][0], -use[0][1]);
  for (let i = 1; i < use.length; i++) sh.lineTo(use[i][0], -use[i][1]);
  sh.closePath();
  return sh;
}

const ROOF_INFO = [];   // 供 minimap 绘制

/* 多边形外扩：每条边沿外法线平移 d，再求相邻偏移线的交点。
   做压顶、勒脚这类「沿轮廓走一圈」的构件必须用它 ——
   早先按形心等比缩放（inset=1.006）是错的：180 m 长的楼一端会多出半米，
   而 10 m 见方的小楼几乎不动，同一套参数在不同体量上完全不是一个意思。 */
function offsetPoly(pts, d) {
  // 先去掉重复点：零长度边没有法线，会让偏移线方向变成 (0,0)
  const P = [];
  for (const q of pts) {
    const last = P[P.length - 1];
    if (!last || Math.hypot(q[0] - last[0], q[1] - last[1]) > 1e-3) P.push(q);
  }
  if (P.length > 2) {
    const a = P[0], b = P[P.length - 1];
    if (Math.hypot(a[0] - b[0], a[1] - b[1]) < 1e-3) P.pop();
  }
  const n = P.length;
  const [cx, cz] = centroid(P);
  const lines = [];
  for (let i = 0; i < n; i++) {
    const a = P[i], b = P[(i + 1) % n];
    let ex = b[0] - a[0], ez = b[1] - a[1];
    const L = Math.hypot(ex, ez) || 1;
    ex /= L; ez /= L;
    let nx = ez, nz = -ex;
    const mx = (a[0] + b[0]) / 2 - cx, mz = (a[1] + b[1]) / 2 - cz;
    if (nx * mx + nz * mz < 0) { nx = -nx; nz = -nz; }
    lines.push({ px: a[0] + nx * d, pz: a[1] + nz * d, dx: ex, dz: ez });
  }
  const out = [];
  const lim = 3 * Math.abs(d) + 0.05;      // 斜接上限：尖角处不能飞出去
  for (let i = 0; i < n; i++) {
    const L1 = lines[(i - 1 + n) % n], L2 = lines[i];
    const den = L1.dx * L2.dz - L1.dz * L2.dx;
    let qx, qz;
    if (Math.abs(den) < 1e-6) { qx = L2.px; qz = L2.pz; }
    else {
      const t = ((L2.px - L1.px) * L2.dz - (L2.pz - L1.pz) * L2.dx) / den;
      qx = L1.px + L1.dx * t; qz = L1.pz + L1.dz * t;
    }
    const vx = P[i][0], vz = P[i][1];
    const dx = qx - vx, dz = qz - vz, L = Math.hypot(dx, dz);
    if (L > lim) { qx = vx + dx / L * lim; qz = vz + dz / L * lim; }
    out.push([qx, qz]);
  }
  return out;
}

/* 带洞的平面：外圈 + 内圈（同一个坐标映射，Y = -Z） */
function shapeRing(outer, inner) {
  const sh = new THREE.Shape();
  sh.moveTo(outer[0][0], -outer[0][1]);
  for (let i = 1; i < outer.length; i++) sh.lineTo(outer[i][0], -outer[i][1]);
  sh.closePath();
  const hole = new THREE.Path();
  hole.moveTo(inner[0][0], -inner[0][1]);
  for (let i = 1; i < inner.length; i++) hole.lineTo(inner[i][0], -inner[i][1]);
  hole.closePath();
  sh.holes.push(hole);
  return sh;
}


function extrudeWall(pts, y0, y1, key) {
  const s = STYLES[key];
  const geo = new THREE.ExtrudeGeometry(shapeFrom(pts), { depth: y1 - y0, bevelEnabled: false, curveSegments: 1 });
  const uv = geo.attributes.uv;
  for (let i = 0; i < uv.count; i++) {
    const offset = key === 'trent' || key === 'ieb' ? y0 + 1 : 0;
    uv.setXY(i, uv.getX(i) / s.module, (uv.getY(i) - offset) / s.storey);
  }
  uv.needsUpdate = true;
  const mesh = new THREE.Mesh(geo, [roofMat(s.base), facadeMat(key)]);
  mesh.rotation.x = -Math.PI / 2;
  mesh.position.y = y0;
  mesh.castShadow = true;
  mesh.receiveShadow = true;
  return mesh;
}


/* ---------------------------------------------------------------- 入口
   原来所有楼都是没有门的光盒子，走进去像一片废墟。这里给每栋楼开一个
   能看懂的入口：挑最长的那条边当主立面，正中做一个退进门洞 ——
   石材门套 + 双扇玻璃门（门厅暖光）+ 雨篷 + 门前踏步 + 楼名铭牌。 */
const doorCanvas = (function () {
  const W = 168, H = 210;
  const cv = document.createElement('canvas'); cv.width = W; cv.height = H;
  const g = cv.getContext('2d');
  g.fillStyle = '#0b0e10'; g.fillRect(0, 0, W, H);
  // 门厅内部：由下往上的暖光
  const grd = g.createLinearGradient(0, H, 0, H * 0.10);
  grd.addColorStop(0, 'rgba(255,198,132,.86)');
  grd.addColorStop(0.42, 'rgba(196,150,98,.52)');
  grd.addColorStop(1, 'rgba(46,44,40,.10)');
  g.fillStyle = grd; g.fillRect(6, 6, W - 12, H - 6);
  // 门厅里的一点点家具剪影，让门不是一块亮片
  g.fillStyle = 'rgba(30,26,22,.45)';
  g.fillRect(W * 0.18, H * 0.52, W * 0.16, H * 0.26);
  g.fillRect(W * 0.66, H * 0.55, W * 0.18, H * 0.22);

  // 两扇门：左 0.06–0.49，右 0.51–0.94
  const leaves = [[0.055, 0.49], [0.51, 0.945]];
  for (const [x0, x1] of leaves) {
    const lx = W * x0, lw = W * (x1 - x0);
    const lg = g.createLinearGradient(lx, 0, lx + lw, H);
    lg.addColorStop(0, 'rgba(126,150,158,.55)');
    lg.addColorStop(0.45, 'rgba(72,94,102,.40)');
    lg.addColorStop(1, 'rgba(140,158,162,.52)');
    g.fillStyle = lg; g.fillRect(lx, H * 0.10, lw, H * 0.86);
    // 门框
    g.strokeStyle = '#1d2021'; g.lineWidth = 7;
    g.strokeRect(lx, H * 0.10, lw, H * 0.86);
    // 把手
    g.fillStyle = '#c9c2ad';
    g.fillRect(lx + (x0 < 0.3 ? lw - 12 : 7), H * 0.52, 5, H * 0.10);
    // 踢脚板
    g.fillStyle = 'rgba(24,26,26,.85)';
    g.fillRect(lx + 4, H * 0.90, lw - 8, H * 0.055);
  }
  // 上方横亮子
  g.fillStyle = 'rgba(120,144,150,.35)';
  g.fillRect(W * 0.055, H * 0.025, W * 0.89, H * 0.055);
  g.strokeStyle = '#1d2021'; g.lineWidth = 5;
  g.strokeRect(W * 0.055, H * 0.025, W * 0.89, H * 0.055);
  // 门中缝
  g.fillStyle = '#101314'; g.fillRect(W * 0.492, H * 0.10, W * 0.016, H * 0.90);
  return cv;
})();
const doorTex = new THREE.CanvasTexture(doorCanvas);
if ('colorSpace' in doorTex) doorTex.colorSpace = THREE.SRGBColorSpace;
doorTex.anisotropy = 8;
const doorMat = new THREE.MeshStandardMaterial({
  map: doorTex, emissiveMap: doorTex, emissive: 0xffc98a,
  emissiveIntensity: 0.55, roughness: 0.22, metalness: 0.18
});
const portalStone = new THREE.MeshStandardMaterial({ color: 0xc8c4b4, roughness: 0.86, metalness: 0.02 });
const portalStoneD = new THREE.MeshStandardMaterial({ color: 0xa6a190, roughness: 0.9 });
const canopyMat = new THREE.MeshStandardMaterial({ color: 0x2f3437, roughness: 0.55, metalness: 0.45 });
const lobbyGlowMat = new THREE.MeshBasicMaterial({ color: 0xffd7a2 });
// 所有门套/雨篷/踏步共用同一套几何体，靠 scale 变形 —— 几百个盒子也不会拖慢渲染
const UNIT_BOX = new THREE.BoxGeometry(1, 1, 1);
const UNIT_PLANE = new THREE.PlaneGeometry(1, 1);


/* 把一组盒子合成一个 BufferGeometry：门的十几个构件只占 1 个 draw call */
function boxesGeometry(specs) {
  const pos = [], nor = [];
  const face = (c, n) => {
    for (const i of [0, 1, 2, 0, 2, 3]) { pos.push(c[i][0], c[i][1], c[i][2]); nor.push(n[0], n[1], n[2]); }
  };
  for (const s of specs) {
    const w = s.w, h = s.h, d = s.d, x = s.x, y = s.y, z = s.z;
    const x0 = x - w / 2, x1 = x + w / 2;
    const y0 = y, y1 = y + h;
    const z0 = z - d / 2, z1 = z + d / 2;
    face([[x1, y0, z1], [x1, y0, z0], [x1, y1, z0], [x1, y1, z1]], [1, 0, 0]);
    face([[x0, y0, z0], [x0, y0, z1], [x0, y1, z1], [x0, y1, z0]], [-1, 0, 0]);
    face([[x0, y1, z1], [x1, y1, z1], [x1, y1, z0], [x0, y1, z0]], [0, 1, 0]);
    face([[x0, y0, z0], [x1, y0, z0], [x1, y0, z1], [x0, y0, z1]], [0, -1, 0]);
    face([[x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1]], [0, 0, 1]);
    face([[x1, y0, z0], [x0, y0, z0], [x0, y1, z0], [x1, y1, z0]], [0, 0, -1]);
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(nor, 3));
  return g;
}

const nearestMark = (x, z) => {
  let best = null, bd = 46;
  for (const m of WORLD.marks) {
    const d = Math.hypot(m.x - x, m.z - z);
    if (d < bd) { bd = d; best = m; }
  }
  return best;
};

function addEntrance(poly) {
  const pts = poly.p;
  if (!pts || pts.length < 3) return;
  let bi = -1, bl = 0;
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i], b = pts[(i + 1) % pts.length];
    const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (l > bl) { bl = l; bi = i; }
  }
  if (bi < 0 || bl < 8) return;

  const a = pts[bi], b = pts[(bi + 1) % pts.length];
  const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
  const ux = (b[0] - a[0]) / bl, uz = (b[1] - a[1]) / bl;
  let nx = -uz, nz = ux;
  const [cx, cz] = centroid(pts);
  // 法线朝外
  const dOut = Math.hypot(mx + nx * 4 - cx, mz + nz * 4 - cz);
  const dIn = Math.hypot(mx - nx * 4 - cx, mz - nz * 4 - cz);
  if (dOut < dIn) { nx = -nx; nz = -nz; }
  // 门口别开在水里
  if (wetAt(mx + nx * 7, mz + nz * 7) > 0.28) return;

  const w = Math.min(4.6, Math.max(3.0, bl * 0.12));
  const H = 3.05;
  const g = new THREE.Group();
  g.position.set(mx, 0, mz);
  g.rotation.y = Math.atan2(nx, nz);

  const dark = [], light = [], glowS = [];
  // 门洞：墙里凹进去的一块暗面
  dark.push({ w: w + 1.1, h: H + 0.55, d: 0.9, x: 0, y: 0, z: -0.62 });
  // 门套：两侧壁柱 + 柱顶石 + 过梁 + 压顶
  for (const sgn of [-1, 1]) {
    light.push({ w: 0.55, h: H + 0.62, d: 0.62, x: sgn * (w / 2 + 0.27), y: 0, z: 0.10 });
    light.push({ w: 0.72, h: 0.16, d: 0.78, x: sgn * (w / 2 + 0.27), y: H + 0.62, z: 0.10 });
  }
  light.push({ w: w + 1.1, h: 0.40, d: 0.62, x: 0, y: H + 0.22, z: 0.10 });
  light.push({ w: w + 1.5, h: 0.22, d: 0.72, x: 0, y: H + 0.62, z: 0.10 });
  // 雨篷下两盏筒灯
  for (const sgn of [-1, 1]) {
    glowS.push({ w: 0.42, h: 0.06, d: 0.42, x: sgn * (w / 2 - 0.25), y: H + 0.80, z: 1.15 });
  }

  const mDark = new THREE.Mesh(boxesGeometry(dark), canopyMat);
  mDark.receiveShadow = true; g.add(mDark);
  const mLight = new THREE.Mesh(boxesGeometry(light), portalStone);
  mLight.castShadow = mLight.receiveShadow = true; g.add(mLight);
  const mGlow = new THREE.Mesh(boxesGeometry(glowS), lobbyGlowMat);
  g.add(mGlow);

  // 门板
  const leaf = new THREE.Mesh(UNIT_PLANE, doorMat);
  leaf.scale.set(w, H, 1);
  leaf.position.set(0, H / 2, 0.09);
  g.add(leaf);

  // 门板两侧的通高侧窗
  for (const sgn of [-1, 1]) {
    const side = new THREE.Mesh(UNIT_PLANE, doorMat);
    side.scale.set(0.9, H * 0.82, 1);
    side.position.set(sgn * (w / 2 + 0.78), H * 0.45, 0.09);
    g.add(side);
  }

  // 雨篷 + 踏步：只在中等以上体量做。
  // 2.6 m 的出挑放在 5 m 见方的小门房上，平面就比地图轮廓多出三成 ——
  // 那种小房子按实景本来也只有一樘门，不做雨篷。
  let area2 = 0;
  for (let i = 0; i < pts.length; i++) {
    const p0 = pts[i], p1 = pts[(i + 1) % pts.length];
    area2 += p0[0] * p1[1] - p1[0] * p0[1];
  }
  const SMALL = Math.abs(area2) / 2 < 400;
  if (!SMALL) {
    const cw = w + 2.6;
    const canopy = new THREE.Mesh(UNIT_BOX, canopyMat);
    canopy.scale.set(cw, 0.20, 2.2);
    canopy.position.set(0, H + 0.96, 0.85);
    canopy.castShadow = true; canopy.receiveShadow = true;
    g.add(canopy);
    const fascia = new THREE.Mesh(UNIT_BOX, portalStone);
    fascia.scale.set(cw, 0.30, 0.10);
    fascia.position.set(0, H + 1.21, 1.92);
    g.add(fascia);

    // 门前踏步 + 平台
    const steps = new THREE.Mesh(boxesGeometry([
      { w: w + 1.9, h: 0.14, d: 1.15, x: 0, y: 0, z: 0.95 },
      { w: w + 2.5, h: 0.10, d: 1.9, x: 0, y: 0, z: 1.55 }
    ]), portalStoneD);
    steps.receiveShadow = true;
    g.add(steps);
  }

  // 楼名铭牌
  const mk = nearestMark(mx, mz);
  if (mk) {
    const plate = makeTextPlane(mk.zh, mk.en || '', Math.min(5.4, w + 1.2), 0.44,
      { bg: 'rgba(20,22,24,0.92)', fg: '#efe9da', border: false });
    plate.position.set(0, H + 1.45, 0.62);
    g.add(plate);
  }
  buildingGroup.add(g);
  ENTRANCES.push([mx + nx * 1.2, mz + nz * 1.2]);
}
const ENTRANCES = [];
// 底层店面 / 门厅要在铺装掩膜读完之后再做（要用 pavedAt 判断朝向），先排队
const DEFERRED_FRONTS = [];


// The library entrance is a tall colonnade, not the generic small canopy.
// Dimensions are visual estimates from assets/photos/library.jpg.
function addLibraryEntrance(poly) {
  const [cx, cz] = centroid(poly.p);
  const toward = [-45.2 - cx, -209.9 - cz];
  let chosen = null;
  for (let i = 0; i < poly.p.length; i++) {
    const a = poly.p[i], b = poly.p[(i + 1) % poly.p.length];
    const length = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (length < 16) continue;
    const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
    let nx = -(b[1] - a[1]) / length, nz = (b[0] - a[0]) / length;
    if (pointInPoly(mx + nx * 0.3, mz + nz * 0.3, poly.p)) {
      nx = -nx; nz = -nz;
    }
    const score = (nx * toward[0] + nz * toward[1]) * Math.sqrt(length);
    if (!chosen || score > chosen.score) chosen = { mx, mz, nx, nz, length, score };
  }
  if (!chosen) { addEntrance(poly); return; }
  const e = chosen, width = Math.min(32, e.length - 2.0);
  const g = new THREE.Group();
  g.name = 'Library colonnade - reference photo';
  g.position.set(e.mx, 0, e.mz);
  g.rotation.y = Math.atan2(e.nx, e.nz);
  const stone = new THREE.MeshStandardMaterial({color: 0xd7d6cc, roughness: 0.88});
  const glass = new THREE.MeshStandardMaterial({
    map: doorTex, color: 0x91b7c9, roughness: 0.24, metalness: 0.25
  });
  const parts = [
    {w: width, h: 0.55, d: 3.6, x: 0, y: 7.1, z: 1.25},
    {w: width, h: 0.3, d: 0.35, x: 0, y: 7.65, z: 3.0}
  ];
  for (let i = 0; i < 5; i++) {
    const step = new THREE.Mesh(new THREE.BoxGeometry(width - i * 0.3, 0.12, 0.52), stone);
    step.position.set(0, 0.06 + i * 0.12, 4.35 - i * 0.52);
    step.receiveShadow = true; g.add(step);
  }
  for (let i = 0; i < 6; i++) {
    const x = -width / 2 + 1.2 + i * (width - 2.4) / 5;
    const column = new THREE.Mesh(new THREE.CylinderGeometry(0.34, 0.38, 6.5, 12), stone);
    column.position.set(x, 3.85, 2.6);
    column.castShadow = column.receiveShadow = true; g.add(column);
    parts.push({w: 0.9, h: 0.14, d: 0.9, x, y: 0.55, z: 2.6});
  }
  const beam = new THREE.Mesh(boxesGeometry(parts), stone);
  beam.castShadow = beam.receiveShadow = true; g.add(beam);
  const door = new THREE.Mesh(new THREE.PlaneGeometry(10.4, 5.4), glass);
  door.position.set(0, 3.3, 0.08); g.add(door);
  const plaque = makeTextPlane('图书馆 · LIBRARY', 'Li Dak Sum Yip Yio Chin Kenneth Li Library',
    width - 1.0, 0.7, {bg: '#d7d6cc', fg: '#203543', border: false});
  plaque.position.set(0, 7.35, 3.08); g.add(plaque);
  buildingGroup.add(g);
  ENTRANCES.push([e.mx + e.nx * 5, e.mz + e.nz * 5]);
}

function addBuilding(poly) {
  // 钟楼（Trent Building）的体量现在也走这条：平面直接就是 PDF 里的原始填充路径
  // （119 个顶点，180.7 × 71.1 m 的「工」字），不再用对称矩形拼。
  // trentDetail() 只负责塔楼、门廊、檐口这些构件。
  let key = STYLES[poly.s] ? poly.s : (poly.k === 'res' ? 'dorm' : poly.k === 'svc' ? 'svc' : 'lab');
  if (poly.n === 30) key = 'ieb';
  if (poly.n === 8) key = 'brick';                       // 食堂：红砖（对照 canteen.jpg）
  if (key === 'dorm' && poly.h > 30) key = 'tower';      // 高层宿舍：红砖竖垛 + 玻璃条
  const s = STYLES[key];
  const height = Math.max(7, poly.h);
  // 钟楼是整块条石立面，不做深色勒脚段
  const POD = poly.s === 'trent' ? 0 : (height > 12 ? 4.3 : 0);

  if (poly.n === 1) addTrentPhotoShell(poly, height);
  else {
    if (POD > 0) buildingGroup.add(extrudeWall(poly.p, 0, POD, key === 'ieb' ? 'ieb' : 'podium'));
    buildingGroup.add(extrudeWall(poly.p, POD, height, key));
  }
  if (poly.n === 30) addIebPhotoDetails(poly, height);

  // 屋面：平面**严格等于**轮廓，不再按形心缩 6%。
  // 缩过之后从空中看，每栋楼顶上都会出现一圈 2~5 m 的「没有屋面的墙顶」，
  // 和地图轮廓对不上。这里铺满整个轮廓，只内缩 4 cm 避免和墙面共面打架。
  const capGeo = new THREE.ExtrudeGeometry(shapeFrom(offsetPoly(poly.p, -0.04)), { depth: 0.5, bevelEnabled: false, curveSegments: 1 });
  const capMesh = new THREE.Mesh(capGeo, s.green ? greenRoofMat() : roofMat(s.roof || 0x8e8b84));
  capMesh.rotation.x = -Math.PI / 2;
  capMesh.position.y = height - 0.02;
  capMesh.receiveShadow = true;
  buildingGroup.add(capMesh);

  ROOF_INFO.push({ p: poly.p, h: height, k: whichClass(poly) });
  if (poly.n === 8) { DEFERRED_FRONTS.push({ p: poly, kind: 'canteen' }); return; }
  if (poly.k === 'res') {
    // 实景里只有高街两侧那几栋十几层的学生公寓底层有店；
    // 教师宾馆、小别墅、报告厅那类低保体块不做店面，按普通楼开个门就行。
    const pcx = centroid(poly.p)[0];
    if (poly.h < 18 || pcx < 200) { addEntrance(poly); return; }
    DEFERRED_FRONTS.push({ p: poly, kind: 'dorm' });
    return;
  }
  if (poly.n === 6) addLibraryEntrance(poly);
  else if (poly.s !== 'trent') addEntrance(poly);
}

function whichClass(poly) {
  // 用于小地图配色
  if (poly.s === 'trent') return 'trent';
  if (poly.n === 21) return 'arena';
  if (poly.n === 6) return 'lib';
  return poly.k;
}

/* Trent Building（行政楼 / 钟楼）是全校唯一的地标级体量，单独标注风格与高度，
   其余体块沿用地图提取的多边形。 */
function bboxArea(p) {
  let x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9;
  for (const q of p.p) { x0 = Math.min(x0, q[0]); x1 = Math.max(x1, q[0]); z0 = Math.min(z0, q[1]); z1 = Math.max(z1, q[1]); }
  return (x1 - x0) * (z1 - z0);
}
const TRENT_POLY = WORLD.polys.find(p => p.n === 1);
if (!TRENT_POLY) throw new Error('Missing calibrated TRENT footprint');
TRENT_POLY.s = 'trent';
// 这个轮廓是地图上 A/B 两区合并出来的，一端带附属，本身就不对称。
// The PDF footprint remains authoritative for the main building shell.
TRENT_POLY.h = 14.4;
const TRENT_FRONT = [[-168, -261], [-160, -254], [-176, -268]];

// 东侧宿舍区是十几层的高层塔楼（对照实景照片），按位置抬高体量
WORLD.polys.forEach(p => {
  if (p.k === 'res' && p.s !== 'house' && p.s !== 'hotel') {
    const [cx, cz] = centroid(p.p);
    if (cx > 190) p.h = 52 + ((cx * 7 + cz * 13) % 11);
    else if (cx > 100) p.h = Math.max(p.h, 26);
  }
});

/* 钟楼钟面：跟着游戏内时间走（宁诺的钟其实比整点快一分钟，这里也照做） */
const clockCv = document.createElement('canvas');
clockCv.width = clockCv.height = 256;
const clockTex = new THREE.CanvasTexture(clockCv);
if ('colorSpace' in clockTex) clockTex.colorSpace = THREE.SRGBColorSpace;
const clockMat = new THREE.MeshStandardMaterial({
  map: clockTex, roughness: 0.55, metalness: 0.05,
  emissive: 0xfff0cc, emissiveMap: clockTex, emissiveIntensity: 0.0
});
function drawClock(hours) {
  const g = clockCv.getContext('2d'), R = 128;
  g.clearRect(0, 0, 256, 256);
  g.fillStyle = '#262e32'; g.beginPath(); g.arc(R, R, 118, 0, 7); g.fill();
  g.strokeStyle = '#d8d3bf'; g.lineWidth = 7; g.beginPath(); g.arc(R, R, 114, 0, 7); g.stroke();
  for (let i = 0; i < 60; i++) {
    const a = (i / 60) * Math.PI * 2 - Math.PI / 2;
    const big = i % 5 === 0;
    const r0 = big ? 84 : 98, r1 = 108;
    g.strokeStyle = big ? '#e4dfc9' : 'rgba(228,223,201,.65)';
    g.lineWidth = big ? 8 : 3.5;
    g.beginPath();
    g.moveTo(R + Math.cos(a) * r0, R + Math.sin(a) * r0);
    g.lineTo(R + Math.cos(a) * r1, R + Math.sin(a) * r1);
    g.stroke();
  }
  const hh = ((hours + 1 / 60) % 12) / 12, mm = (hours % 1);
  const hA = hh * Math.PI * 2 - Math.PI / 2, mA = mm * Math.PI * 2 - Math.PI / 2;
  g.strokeStyle = '#f1ead3'; g.lineCap = 'round';
  g.lineWidth = 12; g.beginPath(); g.moveTo(R, R); g.lineTo(R + Math.cos(hA) * 56, R + Math.sin(hA) * 56); g.stroke();
  g.lineWidth = 8; g.beginPath(); g.moveTo(R, R); g.lineTo(R + Math.cos(mA) * 86, R + Math.sin(mA) * 86); g.stroke();
  g.fillStyle = '#f1ead3'; g.beginPath(); g.arc(R, R, 9, 0, 7); g.fill();
  clockTex.needsUpdate = true;
}
drawClock(9.0);

/* ============================================================ 钟楼（Trent Building）
   实景：一栋 170 m 长的四层条石大楼，中央四柱门廊 + 方形钟塔，塔顶金属风向标。
   按照片比例搭建，塔体藏青色石面，屋顶深灰。 */
const TRENT = (function () {
  /* 主轴的取法：地图轮廓里最长的那条直边（39 m）就是长立面的走向，
     比手写两个端点可靠 —— 之前手写的 A/B 中点在轮廓里偏西 22 m，
     塔楼因此整个歪到一头去了。 */
  const P = TRENT_POLY.p;
  let bi = 0, bl = 0;
  for (let i = 0; i < P.length; i++) {
    const a = P[i], b = P[(i + 1) % P.length];
    const d = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (d > bl) { bl = d; bi = i; }
  }
  const a0 = P[bi], b0 = P[(bi + 1) % P.length];
  const ux = (b0[0] - a0[0]) / bl, uz = (b0[1] - a0[1]) / bl;
  const nx = uz, nz = -ux;                   // 指向湖（西北向）

  // 所有点投到长轴上，取投影范围的**中点**当塔中心 —— 这样两翼一定等长
  let sLo = 1e9, sHi = -1e9, tHi = -1e9;
  for (const q of P) {
    const sp = q[0] * ux + q[1] * uz;
    const tp = q[0] * nx + q[1] * nz;
    if (sp < sLo) sLo = sp;
    if (sp > sHi) sHi = sp;
    if (tp > tHi) tHi = tp;
  }
  const sMid = (sLo + sHi) / 2;
  const L = sHi - sLo;                 // 180.7 m，与 PDF 轮廓一致
  // 立面直接落在轮廓的临湖边（不再人为退 4.6 m）—— 轮廓本身就是建筑边界
  const cx = sMid * ux + (tHi - 10) * nx;   // 塔中心：长轴中点、自临湖立面退进 10 m
  const cz = sMid * uz + (tHi - 10) * nz;

  const g = new THREE.Group();
  g.position.set(cx, 0, cz);
  g.rotation.y = Math.atan2(-uz, ux);        // 局部 +X → u，局部 +Z → 楼内
  scene.add(g);

  /* 平面 = PDF 的原始填充路径换到局部系（x 沿长轴、z 指向楼内，临湖立面 z=-10）。
     塔楼、门廊、檐口都以这个真实轮廓为基准，不再假设 176 × 24 的对称矩形。 */
  const LH = Math.round(L);
  const body = P.map(([x, z]) => [
    x * ux + z * uz - sMid,
    tHi - 10 - (x * nx + z * nz)
  ]);
  const toWorld = (x, z) => [cx + x * ux - z * nx, cz + x * uz - z * nz];

  return { group: g, cx, cz, yaw: g.rotation.y, ux, uz, nx, nz, L, LH, body, toWorld };
})();

WORLD.polys.forEach(addBuilding);
photoTrentFrame = {...TRENT, polygon: TRENT_POLY.p};
window.photoRefinement = {
  version: 1, trentHeight: TRENT_POLY.h, passageWidth: 7.2,
  sourceCenter: {x: TRENT.cx, y: 0, z: TRENT.cz},
  sourceAxis: {x: TRENT.ux, y: 0, z: TRENT.uz},
  sourceNormal: {x: TRENT.nx, y: 0, z: TRENT.nz},
  refinedBuildings: [1, 30],
  referenceFiles: ['photos/trent_lake.jpg', 'photos/trent_front.jpg',
    'ref/en_50.jpg', 'ref/teach_21.jpg', 'ref/en_51.jpg', 'ref/canteen_16.jpg', 'photos/ieb.jpg'],
  excludedFiles: ['ref/en_18.jpg', 'ref/dorm_72.jpg'],
  interiorReferencesUsed: false
};

/* 主楼平面就是地图上的原始轮廓，碰撞体由 WORLD.polys 直接生成，
   不再需要把旧轮廓摘掉换新平面。 */

(function trentDetail() {
  const g = TRENT.group;
  const S = STYLES.trent;
  const ashlar = document.createElement('canvas');
  ashlar.width = 256; ashlar.height = 512;
  const stoneCtx = ashlar.getContext('2d');
  stoneCtx.fillStyle = '#b6b4a6'; stoneCtx.fillRect(0, 0, 256, 512);
  for (let row = 0; row < 16; row++) {
    const yy = row * 32;
    stoneCtx.strokeStyle = '#8d8c81'; stoneCtx.lineWidth = 1.1;
    stoneCtx.beginPath(); stoneCtx.moveTo(0, yy); stoneCtx.lineTo(256, yy);
    for (let xx = (row % 2) * 32; xx < 256; xx += 64) {
      stoneCtx.moveTo(xx, yy); stoneCtx.lineTo(xx, yy + 32);
    }
    stoneCtx.stroke();
  }
  const ashlarTex = new THREE.CanvasTexture(ashlar);
  ashlarTex.colorSpace = THREE.SRGBColorSpace;
  const stone = new THREE.MeshStandardMaterial({
    map: ashlarTex, bumpMap: ashlarTex, bumpScale: 0.035,
    color: 0xe5e3d8, roughness: 0.9, metalness: 0.02
  });
  const stoneD = new THREE.MeshStandardMaterial({ color: 0x93917f, roughness: 0.92 });
  const trimM = new THREE.MeshStandardMaterial({ color: 0xcfd2bf, roughness: 0.85 });
  const dark = new THREE.MeshStandardMaterial({ color: 0x2a3136, roughness: 0.45, metalness: 0.1 });
  const slate = new THREE.MeshStandardMaterial({ color: 0x4a4b4e, roughness: 0.9 });

  const box = (w, h, d, mat, x, y, z) => {
    const m = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), mat);
    m.position.set(x, y + h / 2, z);
    m.castShadow = true; m.receiveShadow = true;
    g.add(m); return m;
  };
  // 石柱
  const col = (r, h, x, y, z) => {
    const m = new THREE.Mesh(new THREE.CylinderGeometry(r, r * 1.06, h, 12), stone);
    m.position.set(x, y + h / 2, z);
    m.castShadow = true; g.add(m); return m;
  };

  const FACADE = -10;                 // 面向湖的立面局部 z
  const H = 14.4;

  /* ---- 主体 ----
     平面不再是对称矩形，直接用 PDF 里那条 119 顶点的原始填充路径
     （180.7 m 长、71.1 m 深，「工」字 + 两个朝南的开口内院）。
     墙体由 addBuilding() 拉伸，这里只管勒脚和檐口。 */
  const L = TRENT.LH;

  // 檐口 / 勒脚：沿真实外轮廓收一圈，外扩用 offsetPoly（等比缩放会跑偏）
  const rimAt = (y, h, mat, grow) => {
    const outer = offsetPoly(TRENT.body, grow);
    const geo = new THREE.ExtrudeGeometry(shapeRing(outer, TRENT.body), {
      depth: h, bevelEnabled: false, curveSegments: 1
    });
    const m = new THREE.Mesh(geo, mat);
    m.rotation.x = -Math.PI / 2;
    m.position.y = y;
    m.castShadow = true; m.receiveShadow = true;
    g.add(m);
  };
  // A continuous solid plinth would close the new ground-level passage.

  // 屋面设备：只放在轮廓内部（避开两个内院）
  const inLocal = (x, z) => {
    let c = false;
    const P = TRENT.body;
    for (let i = 0, j = P.length - 1; i < P.length; j = i++) {
      const xi = P[i][0], zi = P[i][1], xj = P[j][0], zj = P[j][1];
      if (((zi > z) !== (zj > z)) && (x < (xj - xi) * (z - zi) / (zj - zi) + xi)) c = !c;
    }
    return c;
  };
  addTrentPhotoRoof(g, TRENT.body, H, inLocal);

  /* ---- 门廊：站在轮廓那个 18 × 3.7 m 凸出的外皮上
     地图轮廓在临湖立面正中有一个 18 m 宽、3.7 m 深的凸出 —— 那就是门廊的平面。
     所以门廊的檐口不能越过它，柱子也只能贴着外皮站。
     门洞的「进深」用一块比墙暗一档的面板做出来（和普通楼入口同一套做法），
     不然墙体是实心拉伸的，柱子会整根埋进墙里。 */
  const P_W = 17.0, P_D = 3.4;
  const FACE = FACADE;                                     // 凸出体量的外皮
  const PZ = FACE + P_D / 2;
  const CL = 8.6;
  const COLX = [-6.2, -2.07, 2.07, 6.2];
  for (const x of COLX) col(0.52, CL, x, 1.2, FACE - 0.38);
  for (const x of COLX) {
    box(1.3, 0.38, 1.3, trimM, x, 1.2, FACE - 0.38);
    box(1.25, 0.48, 1.25, trimM, x, 1.2 + CL - 0.48, FACE - 0.38);
  }
  // 檐部 + 压顶：只探出外皮 0.6 m
  box(P_W, 1.9, 2.2, trimM, 0, 1.2 + CL, FACE + 0.4);
  box(P_W + 0.5, 0.5, 2.7, stone, 0, 1.2 + CL + 1.9, FACE + 0.35);
  // 三级踏步：落在轮廓外，是室外地坪的一部分
  for (let i = 0; i < 3; i++) {
    box(P_W - 1.0, 0.16 * (3 - i), 1.0, stone, 0, 0, FACE - 0.55 - i * 1.0);
  }

  /* ---- 正门：门廊后的一片通高玻璃门 + 两侧侧门 */
  /* ---- 正门：退到门廊内侧那道墙上（实景里门就在柱廊后面），
     门廊只留柱子，不再把整樘门挂到轮廓外面的最外皮 */


  /* ---- 中央山墙体块（承托塔身）：前沿与门廊内墙齐平 */
  const pedimentShape = new THREE.Shape();
  pedimentShape.moveTo(-8.7, 12.1);
  pedimentShape.lineTo(8.7, 12.1);
  pedimentShape.lineTo(0, 14.4);
  pedimentShape.closePath();
  const pediment = new THREE.Mesh(new THREE.ExtrudeGeometry(pedimentShape, {
    depth: 1.1, bevelEnabled: false
  }), stone);
  pediment.position.z = FACE - 0.65;
  pediment.castShadow = true;
  g.add(pediment);
  box(18.2, 0.35, 1.4, trimM, 0, 11.8, FACE);

  addTrentPhotoTower(g, stone, trimM, dark, slate);
  addTrentParkGateway(g, stone, trimM, dark);

})();


/* ---------------------------------------------------- 屋顶设备 / 排气机组 */
(function roofKit() {
  const box = new THREE.BoxGeometry(1, 1, 1);
  const mat = new THREE.MeshStandardMaterial({ color: 0xb9b6ae, roughness: 0.85 });
  // 固定种子：同一次构建每次打开都是同一套机组，截图可比对
  let seed = 20251206;
  const rnd = () => ((seed = (seed * 1103515245 + 12345) & 0x7fffffff) / 0x7fffffff);
  const distEdge = (p, x, z) => {
    let best = 1e9;
    for (let i = 0; i < p.length; i++) {
      const a = p[i], b = p[(i + 1) % p.length];
      const dx = b[0] - a[0], dz = b[1] - a[1];
      const L2 = dx * dx + dz * dz || 1;
      let t = ((x - a[0]) * dx + (z - a[1]) * dz) / L2;
      t = Math.max(0, Math.min(1, t));
      const ex = a[0] + dx * t - x, ez = a[1] + dz * t - z;
      const d = Math.hypot(ex, ez);
      if (d < best) best = d;
    }
    return best;
  };
  for (const r of ROOF_INFO) {
    if (r.k === 'trent') continue;
    let x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9;
    for (const q of r.p) {
      if (q[0] < x0) x0 = q[0]; if (q[0] > x1) x1 = q[0];
      if (q[1] < z0) z0 = q[1]; if (q[1] > z1) z1 = q[1];
    }
    const n = Math.min(3, 1 + Math.floor(rnd() * 2.4));
    for (let i = 0; i < n; i++) {
      // 只往轮廓里、且离边至少 3.2 m 的地方放 —— 以前按形心 ±12 m 随机撒，
      // 小楼上会撒到楼外面变成悬空的箱子
      let px = 0, pz = 0, ok = false;
      for (let k = 0; k < 40; k++) {
        px = x0 + rnd() * (x1 - x0);
        pz = z0 + rnd() * (z1 - z0);
        if (pointInPoly(px, pz, r.p) && distEdge(r.p, px, pz) > 3.2) { ok = true; break; }
      }
      if (!ok) continue;
      const m = new THREE.Mesh(box, mat);
      m.position.set(px, r.h + 1.1, pz);
      m.scale.set(1.6 + rnd() * 2.0, 1.2 + rnd() * 1.2, 1.6 + rnd() * 1.8);
      m.castShadow = true;
      buildingGroup.add(m);
    }
  }
})();

/* ================================================================== 树木 */
function plantTrees() {
  if (window.__planted) return;
  window.__planted = true;
  if (!WORLD.trees || !WORLD.trees.length) return;
  // 树太密会把校园糊成一片森林：按稳定伪随机的比例疏伐，避开出生点、门口和路面
  const sv = WORLD.gates[0];
  // 门口、门廊、雨篷下面不能长树
  const clear = ENTRANCES.concat(TRENT_FRONT);
  const T = WORLD.trees.filter((t, i) => {
    const r = ((Math.sin(i * 12.9898) * 43758.5453) % 1 + 1) % 1;
    if (r > 0.66) return false;
    if (pavedAt(t[0], t[1]) > 0.15) return false;
    if (inSite(t[0], t[1])) return false;          // 工地里不长树
    if (Math.hypot(t[0] - (sv.x + 26), t[1] - (sv.z + 4)) < 17) return false;
    for (const c of clear) if (Math.hypot(t[0] - c[0], t[1] - c[1]) < 13) return false;
    return true;
  });
  const trunkGeo = new THREE.CylinderGeometry(0.16, 0.26, 1, 5, 1);
  trunkGeo.translate(0, 0.5, 0);
  const trunkMat = new THREE.MeshStandardMaterial({ color: 0x4a3b2e, roughness: 1 });
  const canopyGeo = new THREE.IcosahedronGeometry(1, 1);
  const canopyMat = new THREE.MeshStandardMaterial({ roughness: 0.96, flatShading: true });

  const trunks = new THREE.InstancedMesh(trunkGeo, trunkMat, T.length);
  const blobs = new THREE.InstancedMesh(canopyGeo, canopyMat, T.length * 2);
  trunks.castShadow = true;
  blobs.castShadow = true;
  blobs.receiveShadow = true;

  const m4 = new THREE.Matrix4(), q = new THREE.Quaternion(), v = new THREE.Vector3(), sc = new THREE.Vector3();
  const col = new THREE.Color();
  const greens = [0x5c7a38, 0x668541, 0x4e6b30, 0x749447, 0x496428, 0x7d9b50];
  let bi = 0;
  for (let i = 0; i < T.length; i++) {
    const [x, z, s] = T[i];
    const gh = groundHeight(x, z);
    if (gh < -0.25) { continue; }          // 水里不种树
    const th = (5.4 + Math.random() * 3.8) * s;
    const cr = (1.55 + Math.random() * 0.95) * s;
    q.setFromAxisAngle(new THREE.Vector3(0, 1, 0), Math.random() * 6.28);
    m4.compose(v.set(x, gh, z), q, sc.set(1, th, 1));
    trunks.setMatrixAt(i, m4);

    // 主树冠
    q.setFromEuler(new THREE.Euler(Math.random() * 0.4, Math.random() * 6.28, Math.random() * 0.4));
    m4.compose(v.set(x, gh + th * 0.92 + cr * 0.62, z), q, sc.set(cr, cr * 1.30, cr));
    blobs.setMatrixAt(bi, m4);
    col.setHex(greens[(Math.random() * greens.length) | 0]);
    blobs.setColorAt(bi, col);
    bi++;
    // 副树冠（让轮廓不呆板）
    const cr2 = cr * (0.55 + Math.random() * 0.3);
    q.setFromEuler(new THREE.Euler(Math.random(), Math.random() * 6.28, Math.random()));
    m4.compose(v.set(x + (Math.random() - 0.5) * cr * 0.7, gh + th * 0.86 + cr * 0.05, z + (Math.random() - 0.5) * cr * 0.7),
      q, sc.set(cr2, cr2 * 1.25, cr2));
    blobs.setMatrixAt(bi, m4);
    col.setHex(greens[(Math.random() * greens.length) | 0]);
    blobs.setColorAt(bi, col);
    bi++;
  }
  trunks.instanceMatrix.needsUpdate = true;
  blobs.instanceMatrix.needsUpdate = true;
  if (blobs.instanceColor) blobs.instanceColor.needsUpdate = true;
  scene.add(trunks); scene.add(blobs);
}

/* ================================================================ 运动场 */
(function sportsGround() {
  const t = WORLD.track;
  if (!t) return;
  const g = new THREE.Group();
  // 跑道：椭圆环
  const outerW = t.w / 2, outerD = t.d / 2;
  const trackShape = new THREE.Shape();
  trackShape.absellipse(0, 0, outerW, outerD, 0, Math.PI * 2, false, 0);
  const hole = new THREE.Path();
  hole.absellipse(0, 0, outerW - 10.5, outerD - 10.5, 0, Math.PI * 2, true, 0);
  trackShape.holes.push(hole);
  const tg = new THREE.ShapeGeometry(trackShape, 48);
  const tm = new THREE.Mesh(tg, new THREE.MeshStandardMaterial({ color: 0x8f4a3a, roughness: 0.95 }));
  tm.rotation.x = -Math.PI / 2;
  tm.position.set(t.x, 0.12, t.z);
  tm.receiveShadow = true;
  g.add(tm);
  // 内场草地
  const inner = new THREE.Mesh(
    new THREE.CircleGeometry(1, 40),
    new THREE.MeshStandardMaterial({ color: 0x53702f, roughness: 1 })
  );
  inner.geometry = new THREE.ShapeGeometry((function () {
    const s = new THREE.Shape();
    s.absellipse(0, 0, outerW - 10.5, outerD - 10.5, 0, Math.PI * 2, false, 0);
    return s;
  })(), 40);
  inner.rotation.x = -Math.PI / 2;
  inner.position.set(t.x, 0.1, t.z);
  inner.receiveShadow = true;
  g.add(inner);
  // 跑道分道线
  for (let i = 1; i <= 8; i++) {
    const r = (10.5 * i) / 8;
    const ring = new THREE.Mesh(
      new THREE.ShapeGeometry((function () {
        const s = new THREE.Shape();
        s.absellipse(0, 0, outerW - 10.5 + r, outerD - 10.5 + r, 0, Math.PI * 2, false, 0);
        const p = new THREE.Path();
        p.absellipse(0, 0, outerW - 10.5 + r - 0.35, outerD - 10.5 + r - 0.35, 0, Math.PI * 2, true, 0);
        s.holes.push(p);
        return s;
      })(), 48),
      new THREE.MeshBasicMaterial({ color: 0xe8e4da, transparent: true, opacity: 0.55 })
    );
    ring.rotation.x = -Math.PI / 2;
    ring.position.set(t.x, 0.135, t.z);
    g.add(ring);
  }
  // 球门
  const postMat = new THREE.MeshStandardMaterial({ color: 0xe9e6df, roughness: 0.6 });
  const postGeo = new THREE.CylinderGeometry(0.12, 0.12, 2.44, 6);
  [-1, 1].forEach(sx => {
    const goal = new THREE.Group();
    [-3.66, 3.66].forEach(pz => {
      const p = new THREE.Mesh(postGeo, postMat);
      p.position.set(0, 1.22, pz);
      p.castShadow = true;
      goal.add(p);
    });
    const bar = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.12, 7.32, 6), postMat);
    bar.rotation.x = Math.PI / 2;
    bar.position.set(0, 2.44, 0);
    goal.add(bar);
    goal.position.set(t.x + sx * (t.w / 2 - 22), 0.1, t.z);
    g.add(goal);
  });
  scene.add(g);
})();

(function gates() {
  const stone = new THREE.MeshStandardMaterial({ color: 0xcfc9bd, roughness: 0.9 });
  const dark = new THREE.MeshStandardMaterial({ color: 0x3a3d40, roughness: 0.7, metalness: 0.3 });
  const glass = new THREE.MeshStandardMaterial({ color: 0x2b3a42, roughness: 0.15, metalness: 0.6 });
  for (const gt of WORLD.gates) {
    const grp = new THREE.Group();
    grp.position.set(gt.x, 0, gt.z);
    // 门卫室
    const hut = new THREE.Mesh(new THREE.BoxGeometry(4.6, 3.4, 4.2), stone);
    hut.position.set(0, 1.7, 0);
    hut.castShadow = hut.receiveShadow = true;
    grp.add(hut);
    const win = new THREE.Mesh(new THREE.BoxGeometry(4.7, 1.3, 4.3), glass);
    win.position.set(0, 2.3, 0);
    grp.add(win);
    const roof = new THREE.Mesh(new THREE.BoxGeometry(5.4, 0.34, 5.0), dark);
    roof.position.set(0, 3.6, 0);
    roof.castShadow = true;
    grp.add(roof);
    // 道闸
    const arm = new THREE.Mesh(new THREE.BoxGeometry(0.16, 0.16, 9), new THREE.MeshStandardMaterial({ color: 0xd8543a, roughness: 0.6 }));
    arm.position.set(-4.2, 1.05, 4.6);
    grp.add(arm);
    const post = new THREE.Mesh(new THREE.BoxGeometry(0.5, 1.2, 0.5), dark);
    post.position.set(-4.2, 0.6, 0.2);
    grp.add(post);
    scene.add(grp);
  }

  // 一号门：校名石墙
  const g1 = WORLD.gates[0];
  const wall = new THREE.Mesh(new THREE.BoxGeometry(1.6, 4.6, 26), stone);
  wall.position.set(g1.x + 9, 2.3, g1.z - 12);
  wall.castShadow = wall.receiveShadow = true;
  scene.add(wall);
  const plate = makeTextPlane('宁波诺丁汉大学', 'UNIVERSITY OF NOTTINGHAM NINGBO CHINA', 22, 3.4);
  plate.position.set(g1.x + 9.85, 2.5, g1.z - 12);
  plate.rotation.y = Math.PI / 2;
  scene.add(plate);
})();

/* ==================================================== 室外球场（篮球 / 网球）
   尺寸按官方地图量：体育馆（21）东侧一排 5 片室外篮球场，24 × 14.05 m，
   间距 1.3 m，外圈弧形围网；西侧 2 片网球场，台面 21 × 18 m。 */
const courtGroup = new THREE.Group();
scene.add(courtGroup);

const metalMat = new THREE.MeshStandardMaterial({ color: 0x565b5d, roughness: 0.52, metalness: 0.6 });
const netLineMat = new THREE.LineBasicMaterial({ color: 0xe4e2d8, transparent: true, opacity: 0.8 });

/* 围网：菱形网片用 alphaMap 做镂空，一张贴图铺满所有网片 */
const chainTex = (function () {
  const N = 128, cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d');
  g.fillStyle = '#000'; g.fillRect(0, 0, N, N);
  g.strokeStyle = '#fff'; g.lineWidth = 3.4; g.lineCap = 'round';
  for (let i = -N; i < N * 2; i += 21) {
    g.beginPath(); g.moveTo(i, 0); g.lineTo(i + N, N); g.stroke();
    g.beginPath(); g.moveTo(i, N); g.lineTo(i + N, 0); g.stroke();
  }
  const t = new THREE.CanvasTexture(cv);
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  return t;
})();
const chainMat = new THREE.MeshStandardMaterial({
  color: 0x9ba19c, alphaMap: chainTex, transparent: true, alphaTest: 0.34,
  side: THREE.DoubleSide, roughness: 0.72, metalness: 0.35, depthWrite: false
});

/** 一段围网：网片 + 立柱 + 上横杆 */
function fenceRun(ax, az, bx, bz, h, parent) {
  const dx = bx - ax, dz = bz - az, L = Math.hypot(dx, dz);
  if (L < 0.6) return;
  const geo = new THREE.PlaneGeometry(L, h);
  const uv = geo.attributes.uv;
  for (let i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * L / 1.15, uv.getY(i) * h / 1.15);
  const m = new THREE.Mesh(geo, chainMat);
  m.position.set((ax + bx) / 2, h / 2, (az + bz) / 2);
  m.rotation.y = Math.atan2(-dz, dx);
  (parent || courtGroup).add(m);

  const n = Math.max(1, Math.round(L / 3.2));
  const postGeo = new THREE.CylinderGeometry(0.055, 0.055, h + 0.14, 6);
  for (let i = 0; i <= n; i++) {
    const t = i / n;
    const p = new THREE.Mesh(postGeo, metalMat);
    p.position.set(ax + dx * t, (h + 0.14) / 2, az + dz * t);
    (parent || courtGroup).add(p);
  }
  const rail = new THREE.Mesh(new THREE.CylinderGeometry(0.045, 0.045, L, 5), metalMat);
  rail.position.set((ax + bx) / 2, h - 0.05, (az + bz) / 2);
  rail.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0),
    new THREE.Vector3(dx / L, 0, dz / L));
  (parent || courtGroup).add(rail);
}

/* 球场台面：一块画好白线的塑胶面层 */
function makeCourtTex(kind, wm, hm) {
  const PX = 44;
  const cv = document.createElement('canvas');
  cv.width = Math.round(wm * PX); cv.height = Math.round(hm * PX);
  const g = cv.getContext('2d');
  g.fillStyle = kind === 'bball' ? '#31585a' : '#3f6449';
  g.fillRect(0, 0, cv.width, cv.height);
  for (let i = 0; i < 12000; i++) {
    const v = Math.random() * 46 | 0;
    g.fillStyle = 'rgba(' + v + ',' + (v + 4) + ',' + (v + 2) + ',.085)';
    const s = 1 + Math.random() * 3;
    g.fillRect(Math.random() * cv.width, Math.random() * cv.height, s, s);
  }
  // 外圈稍微深一点，像是场地收边
  g.strokeStyle = 'rgba(24,34,32,.30)'; g.lineWidth = 26;
  g.strokeRect(13, 13, cv.width - 26, cv.height - 26);

  g.setTransform(PX, 0, 0, PX, 0, 0);
  g.strokeStyle = 'rgba(240,238,228,.94)';
  g.lineWidth = 0.055;
  const cy = hm / 2;
  if (kind === 'bball') {
    g.strokeRect(0.6, 0.6, wm - 1.2, hm - 1.2);
    g.beginPath(); g.moveTo(wm / 2, 0.6); g.lineTo(wm / 2, hm - 0.6); g.stroke();
    g.beginPath(); g.arc(wm / 2, cy, 1.8, 0, 7); g.stroke();
    for (const s of [0, 1]) {
      const bx = s ? wm - 0.6 : 0.6;           // 底线
      const dir = s ? -1 : 1;
      // 禁区
      g.strokeRect(Math.min(bx, bx + dir * 5.8), cy - 2.45, 5.8, 4.9);
      // 罚球圈
      g.beginPath(); g.arc(bx + dir * 5.8, cy, 1.8, 0, 7); g.stroke();
      // 三分弧
      g.beginPath();
      g.arc(bx + dir * 1.575, cy, 6.75, s ? Math.PI / 2 : -Math.PI / 2, s ? Math.PI * 1.5 : Math.PI / 2);
      g.stroke();
      // 篮下限制区
      g.beginPath(); g.arc(bx + dir * 1.575, cy, 1.25, s ? Math.PI / 2 : -Math.PI / 2, s ? Math.PI * 1.5 : Math.PI / 2);
      g.stroke();
    }
  } else {
    /* 网球场按真实尺寸画：双打 23.77 × 10.97 m，居中留出缓冲区。
       发球线距网 6.40 m，中线把发球区一分为二，端线外还有 5.5 m 跑动区。 */
    const CW = 23.77, CH = 10.97;
    const cx0 = (wm - CW) / 2, cz0 = (hm - CH) / 2;
    const cxm = wm / 2, czm = hm / 2;
    // 双打边线
    g.strokeRect(cx0, cz0, CW, CH);
    // 单打边线（距双打边线各 1.37 m）
    g.beginPath();
    g.moveTo(cx0, cz0 + 1.37); g.lineTo(cx0 + CW, cz0 + 1.37);
    g.moveTo(cx0, cz0 + CH - 1.37); g.lineTo(cx0 + CW, cz0 + CH - 1.37);
    g.stroke();
    // 发球线 + 中线
    g.beginPath();
    g.moveTo(cxm - 6.40, cz0 + 1.37); g.lineTo(cxm - 6.40, cz0 + CH - 1.37);
    g.moveTo(cxm + 6.40, cz0 + 1.37); g.lineTo(cxm + 6.40, cz0 + CH - 1.37);
    g.moveTo(cxm - 6.40, czm); g.lineTo(cxm + 6.40, czm);
    g.stroke();
    // 中点标记
    g.beginPath(); g.moveTo(cxm - 0.13, cz0); g.lineTo(cxm + 0.13, cz0);
    g.moveTo(cxm - 0.13, cz0 + CH); g.lineTo(cxm + 0.13, cz0 + CH); g.stroke();
  }
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 8;
  return t;
}
const courtTexB = makeCourtTex('bball', 24, 14.05);
const courtTexT = makeCourtTex('tennis', 30, 19);
const courtMatB = new THREE.MeshStandardMaterial({ map: courtTexB, roughness: 0.9 });
const courtMatT = new THREE.MeshStandardMaterial({ map: courtTexT, roughness: 0.9 });

/* 篮板贴图：白板 + 红色方框 */
const boardTex = (function () {
  const cv = document.createElement('canvas'); cv.width = 256; cv.height = 150;
  const g = cv.getContext('2d');
  g.fillStyle = '#eae8de'; g.fillRect(0, 0, 256, 150);
  g.strokeStyle = '#d24a34'; g.lineWidth = 7;
  g.strokeRect(6, 6, 244, 138);
  g.strokeRect(96, 72, 64, 52);
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  return t;
})();
const boardMat = new THREE.MeshStandardMaterial({ map: boardTex, roughness: 0.7 });

function makeHoop() {
  const g = new THREE.Group();      // 本地：篮板朝 -X，立柱在 +X
  const post = new THREE.Mesh(new THREE.CylinderGeometry(0.075, 0.095, 3.3, 8), metalMat);
  post.position.set(0.62, 1.65, 0);
  g.add(post);
  const arm = new THREE.Mesh(new THREE.BoxGeometry(0.72, 0.08, 0.08), metalMat);
  arm.position.set(0.30, 3.28, 0);
  g.add(arm);
  const board = new THREE.Mesh(new THREE.BoxGeometry(0.06, 1.05, 1.8), boardMat);
  board.position.set(-0.05, 3.30, 0);
  board.castShadow = true;
  g.add(board);
  const ring = new THREE.Mesh(new THREE.TorusGeometry(0.225, 0.017, 6, 18),
    new THREE.MeshStandardMaterial({ color: 0xd0522f, roughness: 0.45, metalness: 0.6 }));
  ring.rotation.x = Math.PI / 2;
  ring.position.set(-0.40, 3.05, 0);
  g.add(ring);
  const netGeo = new THREE.CylinderGeometry(0.225, 0.145, 0.42, 10, 1, true);
  const net = new THREE.LineSegments(new THREE.WireframeGeometry(netGeo), netLineMat);
  net.position.set(-0.40, 2.83, 0);
  g.add(net);
  return g;
}

(function outdoorCourts() {
  /* ---------------- 5 片室外篮球场（体育馆东侧） ---------------- */
  const BB_W = 24, BB_D = 14.05, GAP = 1.3;
  const totalZ = BB_D * 5 + GAP * 4;
  const grp = new THREE.Group();
  grp.position.set(305, 0, 148 + totalZ / 2);
  grp.rotation.y = -0.055;          // 地图上这一排略微斜一点
  courtGroup.add(grp);

  const hoopL = makeHoop();
  for (let i = 0; i < 5; i++) {
    const cz = -totalZ / 2 + BB_D / 2 + i * (BB_D + GAP);
    const p = new THREE.Mesh(new THREE.PlaneGeometry(BB_W, BB_D), courtMatB);
    p.rotation.x = -Math.PI / 2;
    p.position.set(0, 0.035, cz);
    p.receiveShadow = true;
    grp.add(p);
    // 两端篮架
    for (const sx of [-1, 1]) {
      const h = makeHoop();
      h.position.set(sx * (BB_W / 2 - 0.15), 0, cz);
      h.rotation.y = sx > 0 ? Math.PI : 0;
      grp.add(h);
    }
  }
  // 围网：八边形环（西边紧贴体育馆外墙，只留 1.2 m）
  const fx0 = -BB_W / 2 - 1.2, fx1 = BB_W / 2 + 3.2;
  const fz0 = -totalZ / 2 - 2.6, fz1 = totalZ / 2 + 2.6, ch = 6;
  const ring = [
    [fx0 + ch, fz0], [fx1 - ch, fz0], [fx1, fz0 + ch], [fx1, fz1 - ch],
    [fx1 - ch, fz1], [fx0 + ch, fz1], [fx0, fz1 - ch], [fx0, fz0 + ch]
  ];
  for (let i = 0; i < ring.length; i++) {
    const a = ring[i], b = ring[(i + 1) % ring.length];
    fenceRun(a[0], a[1], b[0], b[1], 4.0, grp);
  }
  // 场地灯柱：四角
  const lampPost = new THREE.CylinderGeometry(0.11, 0.16, 9.5, 8);
  const lampHead = new THREE.BoxGeometry(1.15, 0.16, 0.55);
  const headMat = new THREE.MeshStandardMaterial({ color: 0xdedbd0, roughness: 0.5, emissive: 0xfff2d0, emissiveIntensity: 0.15 });
  for (const [lx, lz] of [[fx0 - 0.8, fz0 - 0.8], [fx1 + 0.8, fz1 + 0.8], [fx0 - 0.8, fz1 + 0.8], [fx1 + 0.8, fz0 - 0.8]]) {
    const p = new THREE.Mesh(lampPost, metalMat);
    p.position.set(lx, 4.75, lz);
    grp.add(p);
    const hd = new THREE.Mesh(lampHead, headMat);
    hd.position.set(lx, 9.5, lz);
    hd.rotation.y = Math.atan2(-lz, -lx);
    grp.add(hd);
  }

  /* ---------------- 2 片网球场（体育馆西南侧） ---------------- */
  const tgrp = new THREE.Group();
  tgrp.position.set(181, 0, 197);
  tgrp.rotation.y = -0.07;
  courtGroup.add(tgrp);
  const TC_W = 30, TC_D = 19;
  for (const [ox, oz] of [[-15.6, -5.2], [15.6, 5.2]]) {
    const p = new THREE.Mesh(new THREE.PlaneGeometry(TC_W, TC_D), courtMatT);
    p.rotation.x = -Math.PI / 2;
    p.position.set(ox, 0.035, oz);
    p.receiveShadow = true;
    tgrp.add(p);
    // 球网：两根柱 + 网片 + 白带（网长 12.8 m，比场地两侧各出 0.9 m）
    const NETW = 12.8;
    for (const sz of [-1, 1]) {
      const post = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 1.07, 6), metalMat);
      post.position.set(ox, 0.53, oz + sz * NETW / 2);
      tgrp.add(post);
    }
    const netGeo = new THREE.PlaneGeometry(NETW, 0.92);
    const netMat = new THREE.MeshStandardMaterial({
      color: 0x2a2e2c, alphaMap: chainTex, transparent: true, alphaTest: 0.2,
      side: THREE.DoubleSide, roughness: 0.9
    });
    const net = new THREE.Mesh(netGeo, netMat);
    net.position.set(ox, 0.52, oz);
    net.rotation.y = Math.PI / 2;
    tgrp.add(net);
    // 网顶白带
    const band = new THREE.Mesh(new THREE.BoxGeometry(0.06, 0.07, NETW),
      new THREE.MeshStandardMaterial({ color: 0xe8e6dc, roughness: 0.8 }));
    band.position.set(ox, 0.98, oz);
    tgrp.add(band);
  }
  // 场边长椅（两张，靠着场边坐着看球）
  const benchMat = new THREE.MeshStandardMaterial({ color: 0x7d5a3c, roughness: 0.85 });
  for (const [bx, bz] of [[-31, 2], [31, -2]]) {
    const seat = new THREE.Mesh(new THREE.BoxGeometry(0.45, 0.07, 1.9), benchMat);
    seat.position.set(181 + bx, 0.45, 197 + bz);
    courtGroup.add(seat);
    for (const sz of [-0.75, 0.75]) {
      const leg = new THREE.Mesh(new THREE.BoxGeometry(0.42, 0.44, 0.07), metalMat);
      leg.position.set(181 + bx, 0.22, 197 + bz + sz);
      courtGroup.add(leg);
    }
  }
})();

/* 体育馆西立面：壁球馆（真实位置在体育馆里，这里把四片场地做成彩色玻璃高窗 + 馆名） */
(function squashFacade() {
  const hall = WORLD.polys.find(p => p.n === 21);
  if (!hall) return;
  const pts = hall.p;
  let bi = -1, bd = 1e9;
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i], b = pts[(i + 1) % pts.length];
    const L = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (L < 6) continue;
    const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
    const nx = -(b[1] - a[1]) / L, nz = (b[0] - a[0]) / L;
    const [cx, cz] = centroid(pts);
    const sgn = (Math.hypot(mx + nx * 3 - cx, mz + nz * 3 - cz) <
      Math.hypot(mx - nx * 3 - cx, mz - nz * 3 - cz)) ? -1 : 1;
    const ox = nx * sgn, oz = nz * sgn;
    if (ox > -0.55) continue;                     // 只找朝西的立面
    const score = Math.abs(oz * L) - bd;
    if (score > 0) { bd = Math.abs(oz * L); bi = i; }
  }
  if (bi < 0) return;
  const a = pts[bi], b = pts[(bi + 1) % pts.length];
  const L = Math.hypot(b[0] - a[0], b[1] - a[1]);
  const ux = (b[0] - a[0]) / L, uz = (b[1] - a[1]) / L;
  const nx = -uz, nz = ux;
  const [cx, cz] = centroid(pts);
  const midx = (a[0] + b[0]) / 2, midz = (a[1] + b[1]) / 2;
  const out = (Math.hypot(midx + nx * 3 - cx, midz + nz * 3 - cz) >
    Math.hypot(midx - nx * 3 - cx, midz - nz * 3 - cz)) ? 1 : -1;

  const g = new THREE.Group();
  g.position.set(midx + nx * out * 0.14, 0, midz + nz * out * 0.14);
  g.rotation.y = Math.atan2(nx * out, nz * out);
  const span = Math.min(L * 0.82, 30);
  // 四片场地的彩色玻璃带（深青，带一点点室内光）
  const glass = new THREE.MeshStandardMaterial({
    color: 0x27454b, roughness: 0.16, metalness: 0.35,
    emissive: 0x1d3b3a, emissiveIntensity: 0.5
  });
  const wall = new THREE.Mesh(boxesGeometry([
    { w: span, h: 3.2, d: 0.16, x: 0, y: 0.55, z: 0 }
  ]), glass);
  g.add(wall);
  // 竖向石柱分隔 + 腰线
  const frame = [];
  for (let i = 0; i <= 4; i++) {
    frame.push({ w: 0.42, h: 3.5, d: 0.34, x: -span / 2 + (span / 4) * i, y: 0.4, z: 0.06 });
  }
  frame.push({ w: span + 0.5, h: 0.34, d: 0.36, x: 0, y: 3.72, z: 0.06 });
  frame.push({ w: span + 0.5, h: 0.26, d: 0.36, x: 0, y: 0.32, z: 0.06 });
  g.add(new THREE.Mesh(boxesGeometry(frame), portalStone));

  const sign = makeTextPlane('壁球馆 · 4 片场地', 'SQUASH COURTS', Math.min(9.2, span * 0.55), 0.86,
    { bg: '#1d3a3c', fg: '#eef1e6', border: false });
  sign.position.set(0, 4.62, 0.2);
  g.add(sign);
  // 入口门 + 雨篷
  const door = new THREE.Mesh(UNIT_PLANE, doorMat);
  door.scale.set(2.2, 2.5, 1);
  door.position.set(span * 0.33, 1.3, 0.12);
  g.add(door);
  const can = new THREE.Mesh(UNIT_BOX, canopyMat);
  can.scale.set(4.2, 0.18, 1.9);
  can.position.set(span * 0.33, 3.05, 0.95);
  g.add(can);
  scene.add(g);
})();

/* ============================================================ 在建工地
   官方地图上两处空地标着 "Under construction"：诺丁汉河东岸那一大片，
   还有新教学楼南侧靠鄞州大道的一块。工地按真实做法围起来：硬质围挡、
   大门、门卫、工程概况牌、安全标语、塔吊、活动板房、材料堆场、半成品框架。 */
function addCollider(ax, az, bx, bz, w) {
  const dx = bx - ax, dz = bz - az, L = Math.hypot(dx, dz) || 1;
  const nx = -dz / L * (w / 2), nz = dx / L * (w / 2);
  const pts = [[ax + nx, az + nz], [bx + nx, bz + nz], [bx - nx, bz - nz], [ax - nx, az - nz]];
  let x0 = 1e9, x1 = -1e9, z0 = 1e9, z1 = -1e9;
  for (const p of pts) {
    x0 = Math.min(x0, p[0]); x1 = Math.max(x1, p[0]);
    z0 = Math.min(z0, p[1]); z1 = Math.max(z1, p[1]);
  }
  const i0 = Math.floor(x0 / COL.size), i1 = Math.floor(x1 / COL.size);
  const j0 = Math.floor(z0 / COL.size), j1 = Math.floor(z1 / COL.size);
  for (let i = i0; i <= i1; i++) for (let j = j0; j <= j1; j++) {
    const k = cellKey(i, j);
    if (!COL.cells.has(k)) COL.cells.set(k, []);
    COL.cells.get(k).push(pts);
  }
}

/* 围挡面板贴图：浅灰蓝彩钢板 + 白色压顶带 + 红色安全标语，6 m 一节 */
const hoardTex = (function () {
  const W = 512, H = 208;
  const cv = document.createElement('canvas'); cv.width = W; cv.height = H;
  const g = cv.getContext('2d');
  g.fillStyle = '#c9d2d4'; g.fillRect(0, 0, W, H);
  // 竖向瓦楞
  for (let x = 0; x < W; x += 16) {
    g.fillStyle = 'rgba(255,255,255,.34)'; g.fillRect(x, 0, 7, H);
    g.fillStyle = 'rgba(40,60,64,.14)'; g.fillRect(x + 11, 0, 4, H);
  }
  g.fillStyle = '#eceae2'; g.fillRect(0, 0, W, H * 0.14);
  g.fillStyle = 'rgba(0,0,0,.12)'; g.fillRect(0, H * 0.14, W, 3);
  g.fillStyle = '#b8442f';
  g.font = '700 52px ' + CJK_FONT;
  g.textAlign = 'center'; g.textBaseline = 'middle';
  g.fillText('安全第一 · 文明施工', W / 2, H * 0.55);
  g.fillStyle = 'rgba(40,52,56,.55)';
  g.font = '500 20px ' + CJK_FONT;
  g.fillText('UNNC CAMPUS WORKS', W / 2, H * 0.79);
  g.fillStyle = 'rgba(0,0,0,.18)'; g.fillRect(0, H - 10, W, 10);
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  t.wrapS = THREE.RepeatWrapping; t.anisotropy = 8;
  return t;
})();
const hoardMat = new THREE.MeshStandardMaterial({ map: hoardTex, roughness: 0.78, metalness: 0.12, side: THREE.DoubleSide });
const siteDark = new THREE.MeshStandardMaterial({ color: 0x3c4245, roughness: 0.7, metalness: 0.25 });
const concreteMat = new THREE.MeshStandardMaterial({ color: 0xa9a59a, roughness: 0.95 });
const concDark = new THREE.MeshStandardMaterial({ color: 0x8e8a7f, roughness: 0.95 });
const rustMat = new THREE.MeshStandardMaterial({ color: 0x8d5a3c, roughness: 0.9 });
const orangeMat = new THREE.MeshStandardMaterial({ color: 0xd4542a, roughness: 0.75 });
const warnMat = new THREE.MeshStandardMaterial({ color: 0xe0c33a, roughness: 0.8 });

/** 围挡：一段 2.5 m 高的彩钢围挡 + 压顶 + H 型钢立柱 */
function hoardRun(ax, az, bx, bz, parent) {
  const dx = bx - ax, dz = bz - az, L = Math.hypot(dx, dz);
  if (L < 0.8) return;
  const H = 2.5;
  const geo = new THREE.PlaneGeometry(L, H);
  const uv = geo.attributes.uv;
  for (let i = 0; i < uv.count; i++) uv.setXY(i, uv.getX(i) * L / 6, uv.getY(i));
  const m = new THREE.Mesh(geo, hoardMat);
  m.position.set((ax + bx) / 2, H / 2, (az + bz) / 2);
  m.rotation.y = Math.atan2(-dz, dx);
  m.castShadow = true; m.receiveShadow = true;
  parent.add(m);
  // 压顶
  const cap = new THREE.Mesh(new THREE.BoxGeometry(L, 0.12, 0.16), siteDark);
  cap.position.set((ax + bx) / 2, H + 0.05, (az + bz) / 2);
  cap.quaternion.setFromUnitVectors(new THREE.Vector3(1, 0, 0), new THREE.Vector3(dx / L, 0, dz / L));
  parent.add(cap);
  // 立柱
  const n = Math.max(1, Math.round(L / 6));
  for (let i = 0; i <= n; i++) {
    const t = i / n;
    const p = new THREE.Mesh(new THREE.BoxGeometry(0.14, H + 0.16, 0.22), siteDark);
    p.position.set(ax + dx * t, (H + 0.16) / 2, az + dz * t);
    parent.add(p);
  }
  addCollider(ax, az, bx, bz, 0.5);
}

/** 塔吊：塔身格构 + 回转 + 起重臂 + 平衡臂 + 小车吊钩 */
function towerCrane(x, z, h, rot) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  const mw = 0.95;
  const cols = [];
  for (const sx of [-1, 1]) for (const sz of [-1, 1]) {
    const c = new THREE.Mesh(new THREE.BoxGeometry(0.14, h, 0.14), warnMat);
    c.position.set(sx * mw, h / 2, sz * mw);
    g.add(c);
  }
  // 横撑（每 3 m 一道 X 撑，用斜杆近似）
  const braceGeo = new THREE.BoxGeometry(0.07, 1, 0.07);
  for (let y = 1.5; y < h; y += 3) {
    for (const sz of [-1, 1]) {
      const b = new THREE.Mesh(braceGeo, warnMat);
      b.position.set(0, y, sz * mw);
      b.scale.y = mw * 2.9;
      b.rotation.z = Math.PI / 2;
      g.add(b);
    }
    for (const sx of [-1, 1]) {
      const b = new THREE.Mesh(braceGeo, warnMat);
      b.position.set(sx * mw, y, 0);
      b.scale.y = mw * 2.9;
      b.rotation.x = Math.PI / 2;
      g.add(b);
    }
  }
  // 回转平台 + 驾驶室
  const slew = new THREE.Mesh(new THREE.CylinderGeometry(1.5, 1.5, 0.5, 10), siteDark);
  slew.position.y = h;
  g.add(slew);
  const cab = new THREE.Mesh(new THREE.BoxGeometry(1.5, 1.7, 1.5), new THREE.MeshStandardMaterial({ color: 0xdfe3dd, roughness: 0.5 }));
  cab.position.set(1.7, h + 1.1, 0);
  g.add(cab);
  const cabGlass = new THREE.Mesh(new THREE.BoxGeometry(1.2, 1.0, 1.56), new THREE.MeshStandardMaterial({ color: 0x1e2b30, roughness: 0.15, metalness: 0.5 }));
  cabGlass.position.set(1.75, h + 1.35, 0);
  g.add(cabGlass);
  // 起重臂（朝 -X）与平衡臂（朝 +X）
  const jib = new THREE.Mesh(new THREE.BoxGeometry(30, 0.9, 1.0), warnMat);
  jib.position.set(-15, h + 0.55, 0);
  g.add(jib);
  const jibTip = new THREE.Mesh(new THREE.BoxGeometry(30, 0.08, 0.08), siteDark);
  jibTip.position.set(-15, h + 1.05, 0.45);
  g.add(jibTip);
  const cjib = new THREE.Mesh(new THREE.BoxGeometry(11, 1.0, 1.1), warnMat);
  cjib.position.set(5.5, h + 0.55, 0);
  g.add(cjib);
  const counter = new THREE.Mesh(new THREE.BoxGeometry(3.4, 1.7, 1.8), concreteMat);
  counter.position.set(9.4, h + 0.4, 0);
  g.add(counter);
  // 塔尖拉索
  const apex = new THREE.Mesh(new THREE.ConeGeometry(1.1, 5, 4), warnMat);
  apex.position.set(0, h + 2.9, 0);
  g.add(apex);
  // 小车 + 吊钩
  const trolley = new THREE.Mesh(new THREE.BoxGeometry(1.2, 0.4, 1.3), siteDark);
  trolley.position.set(-13, h + 0.15, 0);
  g.add(trolley);
  const cable = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, 14, 4), siteDark);
  cable.position.set(-13, h - 6.7, 0);
  g.add(cable);
  const hook = new THREE.Mesh(new THREE.BoxGeometry(0.5, 1.1, 0.5), orangeMat);
  hook.position.set(-13, h - 14.2, 0);
  g.add(hook);
  return g;
}

/** 板房（活动房）：彩钢墙 + 一排窗 + 门 + 屋顶 */
function containerOffice(x, z, w, d, rot, storeys, parent) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  for (let s = 0; s < storeys; s++) {
    const body = new THREE.Mesh(new THREE.BoxGeometry(w, 2.6, d),
      new THREE.MeshStandardMaterial({ color: 0xdcdcd2, roughness: 0.72, metalness: 0.1 }));
    body.position.y = 0.15 + s * 2.7 + 1.3;
    body.castShadow = body.receiveShadow = true;
    g.add(body);
    // 窗
    for (let i = 0; i < Math.floor(w / 2.6); i++) {
      const win = new THREE.Mesh(UNIT_PLANE, new THREE.MeshStandardMaterial({ color: 0x35474e, roughness: 0.2, metalness: 0.4 }));
      win.scale.set(1.5, 1.05, 1);
      win.position.set(-w / 2 + 1.6 + i * 2.6, 0.15 + s * 2.7 + 1.75, d / 2 + 0.02);
      g.add(win);
    }
    // 屋顶挑檐
    const roof = new THREE.Mesh(new THREE.BoxGeometry(w + 0.5, 0.14, d + 0.5), siteDark);
    roof.position.y = 0.15 + s * 2.7 + 2.65;
    g.add(roof);
    // 楼梯（仅二层）
    if (s === 1) {
      const stair = new THREE.Mesh(new THREE.BoxGeometry(1.1, 2.7, 3.2), siteDark);
      stair.position.set(w / 2 + 0.55, 1.5, 0);
      stair.rotation.x = 0.42;
      g.add(stair);
    }
  }
  const door = new THREE.Mesh(UNIT_PLANE, new THREE.MeshStandardMaterial({ color: 0x5a6a62, roughness: 0.6 }));
  door.scale.set(0.95, 2.0, 1);
  door.position.set(w / 2 - 1.2, 1.15, d / 2 + 0.03);
  g.add(door);
  parent.add(g);
}

/** 半成品框架：柱 + 楼板 + 外脚手架 */
function halfBuiltFrame(x, z, nx, nz, bay, rot, parent) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  const H = 3.6;
  for (let s = 0; s < 2; s++) {
    for (let i = 0; i < nx; i++) for (let j = 0; j < nz; j++) {
      const c = new THREE.Mesh(new THREE.BoxGeometry(0.42, H, 0.42), concreteMat);
      c.position.set(i * bay - (nx - 1) * bay / 2, s * H + H / 2, j * bay - (nz - 1) * bay / 2);
      c.castShadow = true;
      g.add(c);
    }
    // 楼板（二层只做一半，做出「正在浇筑」的样子）
    const slabW = (nx - 1) * bay + 1.2, slabD = ((nz - 1) * bay + 1.2) * (s === 1 ? 0.55 : 1);
    const slab = new THREE.Mesh(new THREE.BoxGeometry(slabW, 0.24, slabD), concDark);
    slab.position.set(0, s * H + H + 0.12, s === 1 ? -slabD * 0.22 : 0);
    slab.castShadow = slab.receiveShadow = true;
    g.add(slab);
  }
  // 脚手架：外侧立杆 + 横杆
  const poles = [];
  const pGeo = new THREE.CylinderGeometry(0.045, 0.045, 7.4, 5);
  for (let i = 0; i < nx + 1; i++) for (let y = 0; y < 4; y++) {
    const p = { x: i * bay - (nx - 1) * bay / 2 - bay / 2, z: -(nz - 1) * bay / 2 - bay / 2 };
    const m = new THREE.Mesh(pGeo, metalMat);
    m.position.set(p.x, 3.7, p.z);
    g.add(m);
  }
  for (let y = 1; y < 7.5; y += 1.8) {
    const r = new THREE.Mesh(new THREE.BoxGeometry((nx) * bay + 0.4, 0.06, 0.06), metalMat);
    r.position.set(0, y, -(nz - 1) * bay / 2 - bay / 2);
    g.add(r);
  }
  parent.add(g);
}

/** 材料堆场：钢筋捆 / 管桩 / 砖垛 / 沙堆 / 水泥袋 */
function materialYard(x, z, rot, parent) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  // 钢筋捆
  for (let i = 0; i < 5; i++) {
    const b = new THREE.Mesh(new THREE.BoxGeometry(6, 0.5, 0.9), rustMat);
    b.position.set(0, 0.3 + i * 0.26, i * 1.05);
    b.rotation.y = 0.03 * i;
    g.add(b);
  }
  // 管桩
  for (let i = 0; i < 3; i++) for (let j = 0; j < 3 - i; j++) {
    const p = new THREE.Mesh(new THREE.CylinderGeometry(0.28, 0.28, 5, 8), concDark);
    p.rotation.z = Math.PI / 2;
    p.position.set(9 + i * 0.58, 0.3 + j * 0.52, j * 0.05 - i * 0.3);
    g.add(p);
  }
  // 砖垛
  for (let i = 0; i < 3; i++) {
    const b = new THREE.Mesh(new THREE.BoxGeometry(1.6, 0.9, 1.2), new THREE.MeshStandardMaterial({ color: 0x9a6a52, roughness: 0.95 }));
    b.position.set(-8, 0.45, i * 2.2);
    g.add(b);
  }
  // 沙堆
  const sand = new THREE.Mesh(new THREE.ConeGeometry(3.2, 1.5, 12), new THREE.MeshStandardMaterial({ color: 0xc0ac86, roughness: 1 }));
  sand.position.set(-14, 0.75, 4);
  g.add(sand);
  // 水泥袋
  for (let i = 0; i < 6; i++) {
    const s = new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.28, 0.55), new THREE.MeshStandardMaterial({ color: 0xb8b0a0, roughness: 0.95 }));
    s.position.set(-14 + (i % 3) * 1.0, 0.15 + Math.floor(i / 3) * 0.3, 9);
    g.add(s);
  }
  parent.add(g);
}

/** 工地地面：把围挡里那块草皮整片换成裸土 + 碎石 + 车辙 */
const dirtTex = (function () {
  const W = 512, cv = document.createElement('canvas'); cv.width = cv.height = W;
  const g = cv.getContext('2d');
  g.fillStyle = '#8c8171'; g.fillRect(0, 0, W, W);
  for (let i = 0; i < 5200; i++) {
    const v = 96 + Math.random() * 70 | 0;
    g.fillStyle = 'rgba(' + v + ',' + (v - 6) + ',' + (v - 16) + ',' + (0.05 + Math.random() * 0.22) + ')';
    const s = 1 + Math.random() * 7;
    g.fillRect(Math.random() * W, Math.random() * W, s, s);
  }
  // 几道压实的车辙
  for (let k = 0; k < 5; k++) {
    const y = Math.random() * W;
    g.strokeStyle = 'rgba(96,88,76,.22)';
    g.lineWidth = 14 + Math.random() * 12;
    g.beginPath(); g.moveTo(0, y);
    g.bezierCurveTo(W * 0.3, y + (Math.random() - 0.5) * 70, W * 0.7, y + (Math.random() - 0.5) * 70, W, y + (Math.random() - 0.5) * 40);
    g.stroke();
  }
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.repeat.set(0.06, 0.06);
  t.anisotropy = 8;
  return t;
})();
const dirtMat = new THREE.MeshStandardMaterial({ map: dirtTex, roughness: 1 });

function siteGround(pts, parent) {
  const shape = new THREE.Shape(pts.map(p => new THREE.Vector2(p[0], -p[1])));
  const geo = new THREE.ShapeGeometry(shape);
  const m = new THREE.Mesh(geo, dirtMat);
  m.rotation.x = -Math.PI / 2;
  m.position.y = 0.035;
  m.receiveShadow = true;
  parent.add(m);
}

/** 一个工地：围挡 + 大门 + 门卫 + 牌子 + 塔吊 + 板房 + 堆场 + 框架 */
function buildSite(poly, opt) {
  const g = new THREE.Group();
  scene.add(g);
  const pts = poly;
  siteGround(pts, g);
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i], b = pts[(i + 1) % pts.length];
    if (opt.gap && opt.gap.i === i) {
      // 大门开口：留 9 m 缺口，两侧各补一段
      const dx = b[0] - a[0], dz = b[1] - a[1], L = Math.hypot(dx, dz);
      const ux = dx / L, uz = dz / L;
      const t0 = (opt.gap.t0), t1 = (opt.gap.t1);
      hoardRun(a[0], a[1], a[0] + ux * L * t0, a[1] + uz * L * t0, g);
      hoardRun(a[0] + ux * L * t1, a[1] + uz * L * t1, b[0], b[1], g);
      gateAt(a[0] + ux * L * (t0 + t1) / 2, a[1] + uz * L * (t0 + t1) / 2, Math.atan2(-uz, ux), g);
    } else {
      hoardRun(a[0], a[1], b[0], b[1], g);
    }
  }
  if (opt.crane) g.add(towerCrane(opt.crane[0], opt.crane[1], opt.crane[2], opt.crane[3] || 0));
  for (const c of opt.containers || []) containerOffice(c[0], c[1], c[2], c[3], c[4], c[5] || 1, g);
  for (const f of opt.frames || []) halfBuiltFrame(f[0], f[1], f[2], f[3], f[4], f[5] || 0, g);
  for (const m of opt.yards || []) materialYard(m[0], m[1], m[2] || 0, g);
  // 锥桶 + 施工便道
  const coneGeo = new THREE.ConeGeometry(0.22, 0.62, 7);
  for (let i = 0; i < (opt.cones || 0); i++) {
    const c = new THREE.Mesh(coneGeo, orangeMat);
    const t = i / Math.max(1, opt.cones - 1);
    c.position.set(opt.coneLine[0] + (opt.coneLine[2] - opt.coneLine[0]) * t,
      0.31, opt.coneLine[1] + (opt.coneLine[3] - opt.coneLine[1]) * t);
    g.add(c);
  }
  // 便道：一条压实的碎石带
  if (opt.haul) {
    const a = opt.haul;
    const L = Math.hypot(a[2] - a[0], a[3] - a[1]);
    const road = new THREE.Mesh(new THREE.PlaneGeometry(L, 6.5),
      new THREE.MeshStandardMaterial({ color: 0x9b9285, roughness: 1 }));
    road.rotation.x = -Math.PI / 2;
    road.rotation.z = -Math.atan2(a[3] - a[1], a[2] - a[0]);
    road.position.set((a[0] + a[2]) / 2, 0.03, (a[1] + a[3]) / 2);
    road.receiveShadow = true;
    g.add(road);
  }
  return g;
}

/** 工地大门：两扇门 + 门头横梁 + 门卫室 + 工程概况牌 + 警示牌 */
function gateAt(x, z, rot, parent) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  parent.add(g);
  // 门柱
  for (const sx of [-1, 1]) {
    const p = new THREE.Mesh(new THREE.BoxGeometry(0.44, 3.1, 0.44), siteDark);
    p.position.set(sx * 4.1, 1.55, 0);
    g.add(p);
  }
  // 门头
  const head = new THREE.Mesh(new THREE.BoxGeometry(8.9, 0.85, 0.42), new THREE.MeshStandardMaterial({ color: 0x2f4a52, roughness: 0.7 }));
  head.position.set(0, 3.35, 0);
  g.add(head);
  const banner = makeTextPlane('文明施工 · 安全生产', 'SAFE CONSTRUCTION', 8.2, 0.62,
    { bg: '#2f4a52', fg: '#f0ece0', border: false });
  banner.position.set(0, 3.35, 0.24);
  g.add(banner);
  // 两扇门（半开）
  for (const sx of [-1, 1]) {
    const leaf = new THREE.Mesh(new THREE.BoxGeometry(4.0, 2.2, 0.08), hoardMat);
    leaf.position.set(sx * 2.0, 1.15, 0);
    leaf.rotation.y = sx * -0.55;
    g.add(leaf);
  }
  // 门卫室
  const hut = new THREE.Mesh(new THREE.BoxGeometry(3.0, 2.7, 2.4),
    new THREE.MeshStandardMaterial({ color: 0xdad8cc, roughness: 0.8 }));
  hut.position.set(-6.2, 1.35, -1.4);
  hut.castShadow = hut.receiveShadow = true;
  g.add(hut);
  const hw = new THREE.Mesh(UNIT_PLANE, new THREE.MeshStandardMaterial({ color: 0x2d3c42, roughness: 0.2, metalness: 0.4 }));
  hw.scale.set(2.0, 1.05, 1);
  hw.position.set(-6.2, 1.85, -0.18);
  g.add(hw);
  const hr = new THREE.Mesh(new THREE.BoxGeometry(3.4, 0.16, 2.8), siteDark);
  hr.position.set(-6.2, 2.78, -1.4);
  g.add(hr);
  // 工程概况牌（五牌一图那种）
  const board = new THREE.Mesh(new THREE.BoxGeometry(3.6, 2.3, 0.1), new THREE.MeshStandardMaterial({ color: 0x2b5f8a, roughness: 0.7 }));
  board.position.set(6.0, 1.45, 0.4);
  g.add(board);
  const txt = makeTextPlane('工程概况牌', 'PROJECT INFORMATION', 3.3, 0.42,
    { bg: '#2b5f8a', fg: '#ffffff', border: false });
  txt.position.set(6.0, 2.36, 0.47);
  g.add(txt);
  const rows = makeTextPlane('宁波诺丁汉大学校园扩建', '施工单位 · 宁波建工', 3.2, 0.62,
    { bg: '#f2efe4', fg: '#33383a', border: false });
  rows.position.set(6.0, 1.75, 0.47);
  g.add(rows);
  const rows2 = makeTextPlane('开工 2025.09 · 竣工 2027.06', '', 3.2, 0.5,
    { bg: '#f2efe4', fg: '#5a5f60', border: false });
  rows2.position.set(6.0, 1.15, 0.47);
  g.add(rows2);
  // 警示牌：三角黄底 + 必须戴安全帽
  const warn = makeTextPlane('当心坠物', 'DANGER', 1.1, 0.95, { bg: '#e6c334', fg: '#2a2a26', border: false });
  warn.position.set(4.6, 2.15, 0.1);
  g.add(warn);
}

/* 工地 A：诺丁汉河东岸那一大片 */
const SITE_A = [
  [169, -100], [186, -96], [186, 40], [67, 40],
  [68, 20], [77, 0], [94, -20], [119, -40], [134, -60], [150, -80]
];
/* 工地 B：新教学楼南侧、靠鄞州大道 */
const SITE_B = [[-68, 176], [-14, 176], [-14, 214], [-68, 214]];
const SITES = [SITE_A, SITE_B];

function inPoly(x, z, pts) {
  let inside = false;
  for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) {
    const xi = pts[i][0], zi = pts[i][1], xj = pts[j][0], zj = pts[j][1];
    if (((zi > z) !== (zj > z)) && (x < (xj - xi) * (z - zi) / (zj - zi) + xi)) inside = !inside;
  }
  return inside;
}
function inSite(x, z) {
  for (const s of SITES) if (inPoly(x, z, s)) return true;
  return false;
}

buildSite(SITE_A, {
  gap: { i: 1, t0: 0.28, t1: 0.62 },     // 东侧留大门（朝生活区方向）
  crane: [150, -18, 36, 1.9],
  containers: [[104, 12, 9.0, 3.2, 0.06, 2], [116, 6, 6.0, 2.8, 0.06, 1]],
  frames: [[152, 14, 4, 3, 6.4, 0.02], [176, -20, 3, 2, 6.4, 0.02]],
  yards: [[92, 24, 0.4], [166, 34, -0.2]],
  haul: [186, 12, 120, 30],
  cones: 7, coneLine: [178, -40, 178, 6]
});

/* 工地 B：新教学楼南侧、靠鄞州大道 */
buildSite(SITE_B, {
  gap: { i: 0, t0: 0.34, t1: 0.66 },
  crane: [-44, 196, 29, 0.4],
  containers: [[-60, 204, 6.0, 2.8, 0, 1]],
  frames: [[-36, 198, 3, 2, 6.0, 0]],
  yards: [[-58, 185, 0.2]],
  haul: [-41, 176, -41, 196],
  cones: 5, coneLine: [-50, 178, -32, 178]
});

/* ============================================================ 生活区配套
   实景（res23.jpg / canteen.jpg）：塔楼底层是连续的店面，招牌在 3.2–4 m 的
   横带上，玻璃门脸内透暖光；楼门是玻璃双开门 + 雨篷 + 信箱墙；街心有露天
   桌椅、遮阳伞、长椅、花箱；快递驿站有货架、包裹和绿色自提柜；食堂是
   红砖 + 圆鼓形玻璃体 + 石材门套 + 金色大字。 */

/* ---- 招牌 ---- */
const SHOP_LIST = [
  { zh: '鲜果盒子', en: 'FRUIT BOX', c: '#b34a35', t: '#fdf6e6' },
  { zh: '校园便利店', en: 'CONVENIENCE', c: '#2c6f50', t: '#f4f8ee' },
  { zh: '打印 · 复印', en: 'PRINT & COPY', c: '#3b4a52', t: '#eef1f0' },
  { zh: '面包工坊', en: 'BAKERY', c: '#a86a34', t: '#fdf4e4' },
  { zh: '奶茶铺', en: 'MILK TEA', c: '#7a4a86', t: '#f8eef8' },
  { zh: '文具书店', en: 'BOOKS', c: '#315f8a', t: '#eef4f9' },
  { zh: '理发店', en: 'HAIR SALON', c: '#8d3d4a', t: '#faeef0' },
  { zh: '手机维修', en: 'PHONE REPAIR', c: '#2f5f70', t: '#eaf4f6' },
  { zh: '咖啡', en: 'COFFEE', c: '#4a3a2e', t: '#f6ecdd' },
  { zh: '洗衣房', en: 'LAUNDRY', c: '#3c5680', t: '#eef2f8' },
  { zh: '小火锅', en: 'HOT POT', c: '#a8392c', t: '#fdeee6' },
  { zh: '炸鸡 · 汉堡', en: 'FRIED CHICKEN', c: '#b5761f', t: '#fff5df' }
];

/* 店面玻璃后面那一层：暖光天花板 + 货架 + 柜台剪影。
   之前只有一块自发光纯色，白天看就是一块橘色板子，特别假。 */
const shopInteriorTex = (function () {
  const W = 384, H = 256;
  const cv = document.createElement('canvas'); cv.width = W; cv.height = H;
  const g = cv.getContext('2d');
  const bg = g.createLinearGradient(0, 0, 0, H);
  bg.addColorStop(0, '#3a3128'); bg.addColorStop(0.55, '#241e1a'); bg.addColorStop(1, '#17130f');
  g.fillStyle = bg; g.fillRect(0, 0, W, H);
  // 天花板灯带
  for (let i = 0; i < 3; i++) {
    g.fillStyle = 'rgba(255,214,150,.85)';
    g.fillRect(30 + i * 118, 16, 84, 7);
    g.fillStyle = 'rgba(255,200,130,.14)';
    g.fillRect(18 + i * 118, 10, 108, 96);
  }
  // 后墙货架
  for (let r = 0; r < 3; r++) {
    g.fillStyle = 'rgba(150,130,104,.30)';
    g.fillRect(24, 76 + r * 36, W - 48, 5);
    for (let c = 0; c < 9; c++) {
      if (Math.random() < 0.25) continue;
      g.fillStyle = 'rgba(' + (120 + Math.random() * 90 | 0) + ',' +
        (100 + Math.random() * 70 | 0) + ',' + (80 + Math.random() * 60 | 0) + ',.55)';
      const bw = 12 + Math.random() * 16;
      g.fillRect(30 + c * 36, 76 + r * 36 - 22 + Math.random() * 6, bw, 22);
    }
  }
  // 近处柜台剪影
  g.fillStyle = 'rgba(30,24,20,.92)';
  g.fillRect(0, H - 54, W, 54);
  g.fillStyle = 'rgba(210,190,150,.10)';
  g.fillRect(0, H - 54, W, 5);
  // 门口人影
  for (let i = 0; i < 2; i++) {
    g.fillStyle = 'rgba(20,16,14,.75)';
    const x = 90 + i * 190 + Math.random() * 40;
    g.beginPath(); g.ellipse(x, H - 62, 13, 20, 0, 0, 7); g.fill();
    g.fillRect(x - 11, H - 62, 22, 50);
  }
  const t = new THREE.CanvasTexture(cv);
  if ('colorSpace' in t) t.colorSpace = THREE.SRGBColorSpace;
  t.anisotropy = 4;
  return t;
})();

const glassShopMat = new THREE.MeshStandardMaterial({
  map: shopInteriorTex, emissive: 0xffffff, emissiveMap: shopInteriorTex,
  emissiveIntensity: 0.62, roughness: 0.22, metalness: 0.30
});
/* 三档色温：便利店偏冷白、奶茶铺偏暖、洗衣房偏青，免得一排店像复制的 */
const glassShopMats = [glassShopMat];
for (const tint of [0xe8d9c6, 0xc9d6da]) {
  const m = glassShopMat.clone();
  m.color = new THREE.Color(tint);
  glassShopMats.push(m);
}
const shopGlassAt = x => glassShopMats[Math.abs(Math.round(x * 3.7)) % glassShopMats.length];
const shutterMat = new THREE.MeshStandardMaterial({ color: 0xa8aaa2, roughness: 0.62, metalness: 0.42 });
const shopFrameMat = new THREE.MeshStandardMaterial({ color: 0x2e3234, roughness: 0.5, metalness: 0.4 });
const plinthMat = new THREE.MeshStandardMaterial({ color: 0x6d6a62, roughness: 0.92 });
const warmGlowMat = new THREE.MeshBasicMaterial({ color: 0xffd9a4 });
const woodMat = new THREE.MeshStandardMaterial({ color: 0x8a6a4a, roughness: 0.86 });
const paintedMetal = new THREE.MeshStandardMaterial({ color: 0x4b5052, roughness: 0.55, metalness: 0.45 });
const hedgeMat = new THREE.MeshStandardMaterial({ color: 0x496b38, roughness: 0.98 });
const canvasMat = new THREE.MeshStandardMaterial({ color: 0xe9e2cf, roughness: 0.9, side: THREE.DoubleSide });
const tileMat = new THREE.MeshStandardMaterial({ color: 0xbdb9ac, roughness: 0.8 });

/* ---- 店门脸 -------------------------------------------------------------
   依据实景 res23.jpg（高街宿舍楼底层）：底层是一条通高玻璃门带，玻璃后退不到
   1 m，由 0.34 m 见方细柱和一道出挑的梁托住；梁上面是一条**连续的深蓝招牌带**
   （不是每间一块彩色板），带上面接浅色楼层带，再往上才是塔楼的砖垛立面。
   Health and Wellbeing Centre 那种独立深色牌，是挂在玻璃上沿的一块板。 */
const ARC_D = 0.95, ARC_H = 3.45, BAY_W = 4.3;
const FASCIA_BG = '#2c5c8e', FASCIA_FG = '#f4f8fc';
const colMatD = new THREE.MeshStandardMaterial({ color: 0xc7c1b1, roughness: 0.9 });
const fasciaMatD = new THREE.MeshStandardMaterial({ color: 0x2c5c8e, roughness: 0.72 });
const bandMatD = new THREE.MeshStandardMaterial({ color: 0xcdc5b3, roughness: 0.92 });
const brickBandMatD = new THREE.MeshStandardMaterial({ color: 0x6b3f31, roughness: 0.94 });
const ceilMatD = new THREE.MeshStandardMaterial({ color: 0x8b8880, roughness: 0.95 });

function shopBay(parent, x, w, shop, opt) {
  opt = opt || {};
  const gw = w - 0.30;
  // 通高玻璃
  const gl = new THREE.Mesh(UNIT_PLANE, shopGlassAt(x));
  gl.scale.set(gw, ARC_H - 0.30, 1);
  gl.position.set(x, (ARC_H - 0.30) / 2 + 0.16, 0.03);
  parent.add(gl);
  // 竖框：实景约 1.1 m 一格
  const nM = Math.max(2, Math.round(gw / 1.15));
  for (let i = 1; i < nM; i++) {
    const m = new THREE.Mesh(new THREE.BoxGeometry(0.05, ARC_H - 0.30, 0.10), shopFrameMat);
    m.position.set(x - gw / 2 + gw * i / nM, (ARC_H - 0.30) / 2 + 0.16, 0.06);
    parent.add(m);
  }
  // 上亮子那道横梃
  const tr = new THREE.Mesh(new THREE.BoxGeometry(gw, 0.06, 0.11), shopFrameMat);
  tr.position.set(x, 2.45, 0.06);
  parent.add(tr);
  // 门扇：每间靠一侧开一扇，玻璃后再压一道深色门框 + 竖把手
  const dx = x + gw * 0.30;
  const leaf = new THREE.Mesh(new THREE.BoxGeometry(1.02, 2.28, 0.05), shopFrameMat);
  leaf.position.set(dx, 1.28, 0.10);
  parent.add(leaf);
  const dgl = new THREE.Mesh(UNIT_PLANE, glassShopMat);
  dgl.scale.set(0.86, 2.10, 1);
  dgl.position.set(dx, 1.30, 0.135);
  parent.add(dgl);
  const hdl = new THREE.Mesh(new THREE.BoxGeometry(0.035, 0.88, 0.035), shopFrameMat);
  hdl.position.set(dx - 0.40, 1.22, 0.17);
  parent.add(hdl);
  // 门槛石
  const pl = new THREE.Mesh(new THREE.BoxGeometry(w - 0.16, 0.16, 0.22), plinthMat);
  pl.position.set(x, 0.08, 0.11);
  parent.add(pl);
  // 招牌：贴在整条蓝带上的白字，夜里自发光一点（实景招牌是内透光的）
  const sign = makeTextPlane(shop.zh, shop.en, w - 0.05, 0.70,
    { bg: FASCIA_BG, fg: FASCIA_FG, border: false });
  sign.material.emissive = new THREE.Color(0xffffff);
  sign.material.emissiveMap = sign.material.map;
  sign.material.emissiveIntensity = 0.20;
  sign.position.set(x, 4.25, ARC_D + 0.155);
  parent.add(sign);
  // 门口最多放两个箱子，桌椅一律不放
  if (opt.crates) {
    for (let i = 0; i < 2; i++) {
      const c = new THREE.Mesh(new THREE.BoxGeometry(0.48, 0.30, 0.36),
        new THREE.MeshStandardMaterial({ color: 0xa9845a, roughness: 0.95 }));
      c.position.set(x + w * 0.28 + i * 0.10, 0.15 + i * 0.30, 0.52);
      c.castShadow = true;
      parent.add(c);
    }
  }
}

/* ---- 宿舍门厅：石材门套 + 双开玻璃门 + 门上方黑底楼名牌 + 信箱墙 ---- */
function dormLobby(parent, x, w, label) {
  const frame = [
    { w: 0.40, h: 3.25, d: 0.26, x: x - (w / 2 - 0.12), y: 0, z: 0.13 },
    { w: 0.40, h: 3.25, d: 0.26, x: x + (w / 2 - 0.12), y: 0, z: 0.13 },
    { w: w - 0.06, h: 0.30, d: 0.28, x: x, y: 3.25, z: 0.13 }
  ];
  parent.add(new THREE.Mesh(boxesGeometry(frame), portalStone));
  for (const sx of [-1, 1]) {
    const d = new THREE.Mesh(UNIT_PLANE, glassShopMat);
    d.scale.set(w * 0.40, 2.80, 1);
    d.position.set(x + sx * w * 0.21, 1.42, 0.05);
    parent.add(d);
    const hd = new THREE.Mesh(new THREE.BoxGeometry(0.04, 0.62, 0.08), shopFrameMat);
    hd.position.set(x + sx * 0.15, 1.12, 0.10);
    parent.add(hd);
  }
  const mid = new THREE.Mesh(new THREE.BoxGeometry(0.08, 2.80, 0.11), shopFrameMat);
  mid.position.set(x, 1.42, 0.07);
  parent.add(mid);
  // 门上方那块黑底楼名牌
  const plate = makeTextPlane(label, 'STUDENT RESIDENCE', Math.min(3.2, w - 0.7), 0.32,
    { bg: '#20282c', fg: '#eee7d6', border: false });
  plate.position.set(x, 2.96, 0.30);
  parent.add(plate);
  // 信箱墙：靠开间一侧、退在柱廊里
  const bx = x + w * 0.5 - 0.95;
  const box = new THREE.Mesh(new THREE.BoxGeometry(1.6, 1.40, 0.26),
    new THREE.MeshStandardMaterial({ color: 0x9a9c95, roughness: 0.6, metalness: 0.35 }));
  box.position.set(bx, 1.02, 0.42);
  box.castShadow = true;
  parent.add(box);
  for (let i = 0; i < 12; i++) {
    const d = new THREE.Mesh(UNIT_PLANE,
      new THREE.MeshStandardMaterial({ color: 0x39403f, roughness: 0.5, metalness: 0.4 }));
    d.scale.set(0.32, 0.24, 1);
    d.position.set(bx - 0.54 + (i % 4) * 0.40, 1.56 - Math.floor(i / 4) * 0.33, 0.56);
    parent.add(d);
  }
}

/* ---- 单车 ---- */
function makeBike(parent, x, z, rot) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  const wheelGeo = new THREE.TorusGeometry(0.33, 0.035, 5, 14);
  for (const sx of [-0.52, 0.52]) {
    const w = new THREE.Mesh(wheelGeo, shopFrameMat);
    w.position.set(sx, 0.33, 0);
    g.add(w);
  }
  const bar = new THREE.Mesh(new THREE.BoxGeometry(0.98, 0.05, 0.05), paintedMetal);
  bar.position.set(0, 0.62, 0);
  g.add(bar);
  const seat = new THREE.Mesh(new THREE.BoxGeometry(0.24, 0.06, 0.12), shopFrameMat);
  seat.position.set(-0.22, 0.86, 0);
  g.add(seat);
  const hb = new THREE.Mesh(new THREE.BoxGeometry(0.05, 0.05, 0.5), paintedMetal);
  hb.position.set(0.48, 0.92, 0);
  g.add(hb);
  parent.add(g);
}

/* ---- 宿舍楼底层：只在朝街的那一条长边做店面 ----------------------------
   以前是每栋楼的 3 条长边全都排店，一共三十多段，等于把整个小区包了一圈商铺。
   实景里只有临街那一面有，所以这里只取评分最高的一条边。 */
const DORM_EDGES = [];
let _dormIdx = 0;

function dormFront(poly) {
  const pts = poly.p;
  const [cx, cz] = centroid(pts);
  const cand = [];
  for (let i = 0; i < pts.length; i++) {
    let a = pts[i], b = pts[(i + 1) % pts.length];
    const L = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (L < 18) continue;
    const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
    let ux = (b[0] - a[0]) / L, uz = (b[1] - a[1]) / L;
    let nx = -uz, nz = ux;
    // 法线要背离建筑中心。不能只把法线取反 —— 局部 +X 必须仍然是 a→b，
    // 否则整排店面会顺着墙「倒着」排到空地上去。正确做法是对调边两端。
    if (Math.hypot(mx + nx * 6 - cx, mz + nz * 6 - cz) <
      Math.hypot(mx - nx * 6 - cx, mz - nz * 6 - cz)) {
      const t = a; a = b; b = t;
      ux = -ux; uz = -uz; nx = -uz; nz = ux;
    }
    if (pavedAt(mx + nx * 5, mz + nz * 5) < 0.45) continue;
    if (wetAt(mx + nx * 5, mz + nz * 5) > 0.12) continue;
    if (groundHeight(mx + nx * 5, mz + nz * 5) < -0.12) continue;
    // 整条边抽查：只有一路临街的边才值得做整排店面
    let ok = 0;
    const NS = 6;
    for (let k = 1; k <= NS; k++) {
      const t = k / (NS + 1);
      const sx = a[0] + (b[0] - a[0]) * t, sz = a[1] + (b[1] - a[1]) * t;
      if (pavedAt(sx + nx * 4.5, sz + nz * 4.5) > 0.4) ok++;
    }
    if (ok / NS < 0.7) continue;
    cand.push({ a, b, L, ux, uz, nx, nz, sc: L + pavedAt(mx + nx * 5, mz + nz * 5) * 20 });
  }
  if (!cand.length) return false;
  cand.sort((p, q) => q.sc - p.sc);
  dressDormEdge(cand[0], _dormIdx++);
  return true;
}

/* ---- 沿这条边铺：柱廊 + 玻璃 + 一条连续蓝招牌带 ---- */
function dressDormEdge(e, idx) {
  const { a, b, L, ux, uz, nx, nz } = e;
  const g = new THREE.Group();
  g.position.set(a[0], 0, a[1]);
  g.rotation.y = Math.atan2(nx, nz);
  buildingGroup.add(g);
  DORM_EDGES.push({ a, b, nx, nz, L });

  const W = BAY_W;
  const usable = L - 3.0;
  const nUnit = Math.max(2, Math.floor(usable / W));
  const total = nUnit * W;
  const x0 = 1.5 + (usable - total) / 2 + W / 2;
  const lobbyAt = (idx % 2 === 0) ? Math.floor(nUnit / 2) : -1;
  const parcelAt = (idx === 1 && nUnit >= 5) ? 0 : -1;

  // 细柱（一次合并）+ 梁与蓝带 + 上面的浅色楼层带
  const cols = [];
  for (let i = 0; i <= nUnit; i++) {
    cols.push({ w: 0.34, h: ARC_H, d: 0.34, x: x0 - W / 2 + i * W, y: 0, z: ARC_D - 0.17 });
  }
  g.add(new THREE.Mesh(boxesGeometry(cols), colMatD));
  g.add(new THREE.Mesh(boxesGeometry([
    { w: total + 1.0, h: 0.40, d: ARC_D + 0.22, x: L / 2, y: ARC_H, z: ARC_D / 2 - 0.08 },
    { w: total + 1.0, h: 0.80, d: 0.10, x: L / 2, y: ARC_H + 0.40, z: ARC_D + 0.08 }
  ]), fasciaMatD));
  g.add(new THREE.Mesh(boxesGeometry([
    { w: total + 1.0, h: 0.30, d: 0.09, x: L / 2, y: ARC_H + 1.20, z: ARC_D + 0.07 }
  ]), bandMatD));
  g.add(new THREE.Mesh(boxesGeometry([
    { w: total + 1.0, h: 1.45, d: 0.08, x: L / 2, y: ARC_H + 1.50, z: ARC_D + 0.06 }
  ]), brickBandMatD));
  // 出挑梁底的那层顶棚 + 筒灯
  const ceil = new THREE.Mesh(new THREE.BoxGeometry(total + 0.9, 0.05, ARC_D - 0.16), ceilMatD);
  ceil.position.set(L / 2, ARC_H - 0.03, ARC_D / 2 - 0.06);
  g.add(ceil);
  for (let i = 0; i < nUnit; i++) {
    const lp = new THREE.Mesh(UNIT_PLANE, warmGlowMat);
    lp.scale.set(1.00, 0.11, 1);
    lp.rotation.x = Math.PI / 2;
    lp.position.set(x0 + i * W, ARC_H - 0.07, ARC_D * 0.52);
    g.add(lp);
  }
  // 各开间
  for (let i = 0; i < nUnit; i++) {
    const x = x0 + i * W;
    if (i === lobbyAt) { dormLobby(g, x, W, '学生公寓'); continue; }
    const shop = (i === parcelAt)
      ? { zh: '快递驿站', en: 'PARCEL STATION' }
      : SHOP_LIST[(i * 3 + idx * 2) % SHOP_LIST.length];
    shopBay(g, x, W, shop, { crates: (i % 4 === 1) });
    if (i === parcelAt) parcelProps(g, x);
  }
}

/* ---- 快递驿站：绿色自提柜 + 包裹堆 + 三轮车（都收在柱廊里） ---- */
function parcelProps(parent, x) {
  const locker = new THREE.Mesh(new THREE.BoxGeometry(2.0, 1.90, 0.45),
    new THREE.MeshStandardMaterial({ color: 0x2f6b46, roughness: 0.6 }));
  locker.position.set(x - 0.95, 0.95, 0.62);
  locker.castShadow = true;
  parent.add(locker);
  for (let i = 0; i < 8; i++) {
    const d = new THREE.Mesh(UNIT_PLANE,
      new THREE.MeshStandardMaterial({ color: 0x1f3d2c, roughness: 0.6 }));
    d.scale.set(0.36, 0.34, 1);
    d.position.set(x - 1.62 + (i % 4) * 0.44, 1.36 - Math.floor(i / 4) * 0.52, 0.86);
    parent.add(d);
  }
  for (let i = 0; i < 6; i++) {
    const b = new THREE.Mesh(new THREE.BoxGeometry(0.42, 0.28, 0.34),
      new THREE.MeshStandardMaterial({ color: i % 3 === 0 ? 0xb99a6c : 0xa8875f, roughness: 0.95 }));
    b.position.set(x + 0.55 + (i % 3) * 0.44, 0.14 + Math.floor(i / 3) * 0.29, 0.58 + (i % 2) * 0.16);
    b.rotation.y = (i * 0.3) % 0.5;
    b.castShadow = true;
    parent.add(b);
  }
}

/* ---- 公共厕所 ---- */
function buildToilet() {
  const spot = findClear(224, -300, 306, -232, 4.6);
  if (!spot) return;
  const [x, z] = spot;
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = -0.5;
  scene.add(g);
  const base = new THREE.Mesh(new THREE.BoxGeometry(7.6, 3.9, 5.2), tileMat);
  base.position.y = 1.95;
  base.castShadow = base.receiveShadow = true;
  g.add(base);
  // 墙裙 + 竖向分缝
  const skirt = new THREE.Mesh(new THREE.BoxGeometry(7.7, 0.9, 5.3),
    new THREE.MeshStandardMaterial({ color: 0x8d8a7f, roughness: 0.85 }));
  skirt.position.y = 0.45;
  g.add(skirt);
  // 高窗带（磨砂玻璃）
  const gw = new THREE.Mesh(new THREE.BoxGeometry(7.64, 0.5, 5.24),
    new THREE.MeshStandardMaterial({ color: 0x9fb0ac, roughness: 0.4, emissive: 0xbfd0c4, emissiveIntensity: 0.18 }));
  gw.position.y = 2.85;
  g.add(gw);
  // 平屋面挑檐
  const roof = new THREE.Mesh(new THREE.BoxGeometry(8.4, 0.26, 6.0), siteDark);
  roof.position.y = 4.02;
  roof.castShadow = true;
  g.add(roof);
  // 男女两个门
  for (const sx of [-1, 1]) {
    const door = new THREE.Mesh(UNIT_PLANE, shopFrameMat);
    door.scale.set(1.0, 2.2, 1);
    door.position.set(sx * 1.5, 1.1, 2.62);
    g.add(door);
    const sign = makeTextPlane(sx < 0 ? '男' : '女', '', 0.42, 0.42,
      { bg: '#2f6f9a', fg: '#ffffff', border: false });
    sign.position.set(sx * 1.5, 2.55, 2.64);
    g.add(sign);
  }
  const plate = makeTextPlane('公共厕所', 'PUBLIC TOILET', 3.6, 0.5,
    { bg: '#3a4a52', fg: '#f2efe4', border: false });
  plate.position.set(0, 3.5, 2.62);
  g.add(plate);
  addCollider(x - 4, z - 4, x + 4, z - 4, 0.4);
  addCollider(x - 4, z + 4, x + 4, z + 4, 0.4);
  addCollider(x - 4, z - 4, x - 4, z + 4, 0.4);
  addCollider(x + 4, z - 4, x + 4, z + 4, 0.4);
}

/* ---- 地面上的东西：只放实景里真有的 -------------------------------------
   res23.jpg：楼前是草坪，苏铁沿草地边一棵挨一棵排过去（间距不到 2 m），
   靠墙一溜电动车/摩托车，步道边是方柱灯。
   没有露天桌椅、没有遮阳伞、没有 A 字广告牌 —— 上一版是按 6 m 网格随机撒的，
   全是编的，这次整段删掉。 */
const cycadLeafMat = new THREE.MeshStandardMaterial({
  color: 0x315a35, roughness: 0.88, side: THREE.DoubleSide
});
const cycadTrunkMat = new THREE.MeshStandardMaterial({ color: 0x6d5537, roughness: 0.95 });
const bollardMat = new THREE.MeshStandardMaterial({ color: 0x22262a, roughness: 0.55, metalness: 0.4 });
const scooterMats = [0x8f9498, 0x8a3b34, 0x2f3a4a, 0xb9b3a6, 0x1f6a5a].map(c =>
  new THREE.MeshStandardMaterial({ color: c, roughness: 0.45, metalness: 0.35 }));
const scooterDark = new THREE.MeshStandardMaterial({ color: 0x2a2d30, roughness: 0.6 });
const leafGeo = new THREE.PlaneGeometry(1.35, 0.24);
const wheelGeoD = new THREE.TorusGeometry(0.23, 0.055, 5, 12);

function cycad(x, z, s) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = Math.random() * 6.28;
  scene.add(g);
  const tr = new THREE.Mesh(new THREE.CylinderGeometry(0.17 * s, 0.24 * s, 0.58 * s, 8), cycadTrunkMat);
  tr.position.y = 0.29 * s;
  tr.castShadow = true;
  g.add(tr);
  const n = 12;
  for (let i = 0; i < n; i++) {
    const fg = new THREE.Group();
    fg.rotation.y = i / n * Math.PI * 2 + (Math.random() - 0.5) * 0.16;
    fg.rotation.z = -0.26 - Math.random() * 0.14;
    g.add(fg);
    const f = new THREE.Mesh(leafGeo, cycadLeafMat);
    f.rotation.x = -Math.PI / 2;
    f.position.set(0.62 * s, 0.60 * s, 0);
    f.scale.set(s, s, 1);
    f.castShadow = true;
    fg.add(f);
  }
}

function scooter(x, z, rot) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  scene.add(g);
  g.add(new THREE.Mesh(boxesGeometry([
    { w: 1.15, h: 0.10, d: 0.34, x: 0, y: 0.26, z: 0 },          // 踏板
    { w: 0.22, h: 0.62, d: 0.40, x: 0.52, y: 0.28, z: 0 },        // 前挡板
    { w: 0.52, h: 0.13, d: 0.30, x: -0.22, y: 0.58, z: 0 },       // 座垫
    { w: 0.30, h: 0.18, d: 0.26, x: -0.34, y: 0.40, z: 0 }        // 尾箱
  ]), scooterMats[Math.abs(Math.round((x + z) * 2.3)) % scooterMats.length]));
  g.add(new THREE.Mesh(boxesGeometry([
    { w: 0.05, h: 0.05, d: 0.56, x: 0.56, y: 0.94, z: 0 },
    { w: 0.10, h: 0.30, d: 0.05, x: 0.56, y: 0.72, z: 0 }
  ]), scooterDark));
  for (const sx of [0.56, -0.52]) {
    const w = new THREE.Mesh(wheelGeoD, scooterDark);
    w.position.set(sx, 0.23, 0);
    g.add(w);
  }
}

function bollardLight(x, z, rot) {
  const g = new THREE.Group();
  g.position.set(x, 0, z);
  g.rotation.y = rot;
  scene.add(g);
  g.add(new THREE.Mesh(boxesGeometry([
    { w: 0.26, h: 3.05, d: 0.26, x: 0, y: 0, z: 0 },
    { w: 0.34, h: 0.08, d: 0.34, x: 0, y: 3.05, z: 0 }
  ]), bollardMat));
  for (const sz of [-1, 1]) {
    const slot = new THREE.Mesh(UNIT_PLANE, warmGlowMat);
    slot.scale.set(0.10, 1.30, 1);
    slot.position.set(0, 2.05, sz * 0.14);
    if (sz < 0) slot.rotation.y = Math.PI;
    g.add(slot);
  }
}

/* 沿每条临街面铺：苏铁排 + 靠墙车列 + 方柱灯 */
function streetProps() {
  for (const e of DORM_EDGES) {
    const { a, nx, nz, L } = e;
    const ux = (e.b[0] - a[0]) / L, uz = (e.b[1] - a[1]) / L;
    const at = (s, d) => [a[0] + ux * s + nx * d, a[1] + uz * s + nz * d];
    const rotY = Math.atan2(nx, nz);
    // 方柱灯：沿步道 13 m 一根
    for (let s = 3.5; s < L - 3.5; s += 13) {
      const [x, z] = at(s, 2.55);
      if (pavedAt(x, z) < 0.45 || wetAt(x, z) > 0.08 || groundHeight(x, z) < -0.12) continue;
      if (blockedStatic(x, z, 0.8)) continue;
      bollardLight(x, z, rotY);
    }
    // 苏铁：草地边上排一行，间距 1.9 m
    for (let s = 2.5; s < L - 2.5; s += 1.9) {
      const [x, z] = at(s + (Math.random() - 0.5) * 0.5, 3.9 + Math.random() * 0.7);
      if (pavedAt(x, z) > 0.35) continue;          // 只种草里
      if (wetAt(x, z) > 0.08) continue;
      if (blockedStatic(x, z, 1.1)) continue;
      cycad(x, z, 0.85 + Math.random() * 0.3);
    }
    // 靠墙一溜电动车 + 院子里的一排停车
    for (const s0 of [4.2, L - 8.4]) {
      for (let i = 0; i < 4; i++) {
        const [x, z] = at(s0 + i * 0.78, 0.95);
        if (wetAt(x, z) > 0.08 || groundHeight(x, z) < -0.12) continue;
        if (blockedStatic(x, z, 0.5)) continue;
        scooter(x, z, rotY + Math.PI / 2 + (Math.random() - 0.5) * 0.08);
      }
    }
    // 宿舍院子里那排车：靠一侧、朝着楼横着停，间距 0.8 m
    const rowS = Math.round(L * 0.32);
    for (let i = 0; i < 9; i++) {
      const [x, z] = at(rowS + i * 0.82, 5.4);
      if (pavedAt(x, z) < 0.5 || wetAt(x, z) > 0.08 || groundHeight(x, z) < -0.12) continue;
      if (blockedStatic(x, z, 0.55)) continue;
      scooter(x, z, rotY + Math.PI / 2 + (Math.random() - 0.5) * 0.05);
    }
  }
}

/* ---- 食堂：红砖 + 圆鼓玻璃体 + 石材门套 + 金色大字 ---- */
function canteenFront(poly) {
  const pts = poly.p;
  const [cx, cz] = centroid(pts);
  // 找最长的一条边当主立面
  let bi = 0, bl = 0;
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i], b = pts[(i + 1) % pts.length];
    const l = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (l > bl) { bl = l; bi = i; }
  }
  const a = pts[bi], b = pts[(bi + 1) % pts.length];
  const ux = (b[0] - a[0]) / bl, uz = (b[1] - a[1]) / bl;
  let nx = -uz, nz = ux;
  if (Math.hypot(a[0] + nx * 5 - cx, a[1] + nz * 5 - cz) <
    Math.hypot(a[0] - nx * 5 - cx, a[1] - nz * 5 - cz)) { nx = -nx; nz = -nz; }
  const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
  const g = new THREE.Group();
  g.position.set(mx, 0, mz);
  g.rotation.y = Math.atan2(nx, nz);
  buildingGroup.add(g);
  const W = Math.min(9.5, bl * 0.34);
  // 石材门套 + 深门斗
  const stone = new THREE.Mesh(boxesGeometry([
    { w: W + 2.2, h: 8.2, d: 1.4, x: 0, y: 0, z: -0.7 },
    { w: 0.9, h: 8.4, d: 1.6, x: -(W / 2 + 1.1), y: 0, z: -0.7 },
    { w: 0.9, h: 8.4, d: 1.6, x: (W / 2 + 1.1), y: 0, z: -0.7 }
  ]), portalStoneD);
  g.add(stone);
  // 玻璃幕
  const glass = new THREE.Mesh(UNIT_PLANE, glassShopMat);
  glass.scale.set(W, 7.4, 1);
  glass.position.set(0, 3.9, 0.06);
  g.add(glass);
  for (let i = 0; i <= 6; i++) {
    const m = new THREE.Mesh(new THREE.BoxGeometry(0.09, 7.4, 0.14), shopFrameMat);
    m.position.set(-W / 2 + W * i / 6, 3.9, 0.1);
    g.add(m);
  }
  for (const y of [2.0, 4.6, 6.6]) {
    const m = new THREE.Mesh(new THREE.BoxGeometry(W, 0.1, 0.14), shopFrameMat);
    m.position.set(0, y, 0.1);
    g.add(m);
  }
  // 金色大字：STUDENT RESTAURANT / 学生餐厅
  const gold = makeTextPlane('学生餐厅', 'STUDENT RESTAURANT', Math.min(14, bl * 0.6), 1.15,
    { bg: '#7d3f30', fg: '#e8c87a', border: false });
  gold.position.set(0, 9.0, 0.4);
  g.add(gold);
  // 门前踏步 + 绿篱
  const steps = new THREE.Mesh(boxesGeometry([
    { w: W + 3.4, h: 0.16, d: 1.3, x: 0, y: 0, z: 1.0 },
    { w: W + 4.6, h: 0.12, d: 2.2, x: 0, y: 0, z: 1.9 }
  ]), portalStone);
  steps.receiveShadow = true;
  g.add(steps);
  for (const sx of [-1, 1]) {
    const hedge = new THREE.Mesh(new THREE.BoxGeometry(W * 0.5, 0.8, 1.5), hedgeMat);
    hedge.position.set(sx * W * 0.46, 0.4, 3.2);
    hedge.castShadow = true;
    g.add(hedge);
  }
  // 门口单车 + 空调外机
  makeBike(g, W * 0.62, 1.6, 1.4);
  makeBike(g, W * 0.7, 1.9, 1.5);
  for (const sx of [-1, 1]) {
    const ac = new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.66, 0.34),
      new THREE.MeshStandardMaterial({ color: 0xd9d7cc, roughness: 0.6 }));
    ac.position.set(sx * (W * 0.62), 0.9, 0.3);
    g.add(ac);
  }
  // 门厅内暖光
  const glow = new THREE.Mesh(UNIT_PLANE, warmGlowMat);
  glow.scale.set(W - 1.2, 1.1, 1);
  glow.position.set(0, 8.1, 0.2);
  g.add(glow);
}

/* ---- 找一个空位：铺装上、不压建筑、不进水、地势平 ---- */
function findClear(x0, z0, x1, z1, r) {
  for (let z = z0; z <= z1; z += 2.5) {
    for (let x = x0; x <= x1; x += 2.5) {
      if (pavedAt(x, z) < 0.6) continue;
      if (wetAt(x, z) > 0.06) continue;
      if (groundHeight(x, z) < -0.1) continue;
      if (blockedStatic(x, z, r)) continue;
      return [x, z];
    }
  }
  return null;
}

/* ---- 生活区步行街：行道树（带树池）+ 路灯 -------------------------------
   宿舍楼之间那条主街在地图上是整片铺装，光秃秃一大块。真实校园里两边是
   一排行道树 + 树池 + 庭院灯，人走在树下。这里沿铺装带的边缘种，避开墙根。 */
function streetGreen() {
  if (window.__sg) return;
  window.__sg = true;
  const trunkGeo = new THREE.CylinderGeometry(0.15, 0.24, 1, 6, 1);
  trunkGeo.translate(0, 0.5, 0);
  const trunkMat = new THREE.MeshStandardMaterial({ color: 0x4c3d30, roughness: 1 });
  const canopyGeo = new THREE.IcosahedronGeometry(1, 1);
  const canopyMat = new THREE.MeshStandardMaterial({ color: 0x5f7f3c, roughness: 0.95, flatShading: true });
  const soilMat = new THREE.MeshStandardMaterial({ color: 0x463c31, roughness: 1 });
  const kerbMat = new THREE.MeshStandardMaterial({ color: 0xb0aa9c, roughness: 0.9 });
  const postMat = new THREE.MeshStandardMaterial({ color: 0x4b4f52, roughness: 0.6, metalness: 0.4 });
  const glowMat = new THREE.MeshBasicMaterial({ color: 0xffe6b8 });

  const g = new THREE.Group();
  scene.add(g);
  const taken = [];
  let nTree = 0, nLamp = 0;

  const free = (x, z) => {
    if (pavedAt(x, z) < 0.35) return false;
    if (blockedStatic(x, z, 2.6)) return false;         // 别贴着墙根种
    for (const t of taken) if (Math.hypot(t[0] - x, t[1] - z) < 7.2) return false;
    return true;
  };

  const tree = (x, z) => {
    if (!free(x, z)) return;
    taken.push([x, z]); nTree++;
    const rim = new THREE.Mesh(new THREE.BoxGeometry(1.55, 0.1, 1.55), kerbMat);
    rim.position.set(x, 0.06, z); rim.receiveShadow = true; g.add(rim);
    const soil = new THREE.Mesh(new THREE.BoxGeometry(1.18, 0.12, 1.18), soilMat);
    soil.position.set(x, 0.08, z); g.add(soil);
    const h = 5.4 + Math.random() * 2.6, cr = 1.6 + Math.random() * 0.85;
    const tr = new THREE.Mesh(trunkGeo, trunkMat);
    tr.position.set(x, 0.05, z); tr.scale.y = h; tr.castShadow = true; g.add(tr);
    const cn = new THREE.Mesh(canopyGeo, canopyMat);
    cn.position.set(x, h * 0.94 + cr * 0.55, z);
    cn.scale.set(cr, cr * 1.26, cr);
    cn.rotation.y = Math.random() * 6.28;
    cn.castShadow = true;
    g.add(cn);
  };

  const lamp = (x, z) => {
    if (!free(x, z)) return;
    taken.push([x, z]); nLamp++;
    const p = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.16, 4.4, 6), postMat);
    p.position.set(x, 2.2, z); p.castShadow = true; g.add(p);
    const arm = new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.09, 0.09), postMat);
    arm.position.set(x + 0.45, 4.35, z); g.add(arm);
    const head = new THREE.Mesh(new THREE.BoxGeometry(0.62, 0.16, 0.3), postMat);
    head.position.set(x + 0.86, 4.28, z); g.add(head);
    const bulb = new THREE.Mesh(new THREE.BoxGeometry(0.54, 0.06, 0.24), glowMat);
    bulb.position.set(x + 0.86, 4.18, z); g.add(bulb);
  };

  // 沿 z 扫：每条够宽的铺装带，两侧各内收 2.4 m 种一行
  let row = 0;
  for (let z = -338; z <= -44; z += 8.6, row++) {
    let run = null;
    for (let x = 208; x <= 386; x += 1) {
      const p = pavedAt(x, z) > 0.55;
      if (p && run === null) run = x;
      else if (!p && run !== null) {
        if (x - run >= 12) {
          tree(run + 2.4, z);
          if (row % 3 === 0) lamp(x - 2.6, z); else tree(x - 2.4, z);
        }
        run = null;
      }
    }
    if (run !== null && 386 - run >= 12) tree(run + 2.4, z);
  }
}

/* 生活区的活都要等铺装掩膜就绪（ready 回调里调） */
function buildLiving() {
  for (const d of DEFERRED_FRONTS) {
    try {
      if (d.kind === 'canteen') canteenFront(d.p);
      else if (!dormFront(d.p)) addEntrance(d.p);
    } catch (e) { console.warn('front', e); }
  }
  try { buildToilet(); } catch (e) { console.warn('toilet', e); }
  try { streetProps(); } catch (e) { console.warn('street', e); }
  0 && console.log('DBG edges=' + DORM_EDGES.map(function(e){var mx=(e.a[0]+e.b[0])/2, mz=(e.a[1]+e.b[1])/2; return Math.round(mx)+','+Math.round(mz)+' L'+Math.round(e.L)+' n'+Math.round(e.nx*100)/100+'/'+Math.round(e.nz*100)/100;}).join(' | '));
}
/* ====================================================== 路灯 / 长椅 / 标识 */
const lampMat = new THREE.MeshStandardMaterial({ color: 0x4b4f52, roughness: 0.6, metalness: 0.4 });
const lampGlow = new THREE.MeshBasicMaterial({ color: 0xffe6b8 });
const lampSprites = [];

function streetKit() {
  if (window.__lit) return;
  window.__lit = true;
  // 沿主要动线放灯柱：用建筑外轮廓做粗略避让
  const pts = [];
  for (let x = -320; x <= 320; x += 46) {
    for (let z = -350; z <= 350; z += 46) pts.push([x, z]);
  }
  const lampGeo = new THREE.CylinderGeometry(0.13, 0.18, 7.2, 6);
  const headGeo = new THREE.SphereGeometry(0.42, 8, 6);
  let placed = 0;
  const dummy = new THREE.Object3D();
  const lamps = new THREE.InstancedMesh(lampGeo, lampMat, 320);
  const heads = new THREE.InstancedMesh(headGeo, lampGlow, 320);
  for (const [x, z] of pts) {
    if (placed >= 320) break;
    if (blockedStatic(x, z, 6)) continue;
    if (pavedAt(x, z) > 0.5) continue;      // 立在铺装边缘，别杵在路中间
    if (Math.random() > 0.34) continue;
    const gy = groundHeight(x, z);
    if (gy < -0.05) continue;
    dummy.position.set(x, gy + 3.6, z);
    dummy.rotation.set(0, 0, 0);
    dummy.scale.set(1, 1, 1);
    dummy.updateMatrix();
    lamps.setMatrixAt(placed, dummy.matrix);
    dummy.position.set(x, gy + 7.3, z);
    dummy.updateMatrix();
    heads.setMatrixAt(placed, dummy.matrix);
    lampSprites.push(x, z);
    placed++;
  }
  lamps.count = placed; heads.count = placed;
  lamps.castShadow = false;
  lamps.instanceMatrix.needsUpdate = true;
  heads.instanceMatrix.needsUpdate = true;
  scene.add(lamps); scene.add(heads);
}

/* ======================================================== 交互点 / 360 展板 */
const POIS = [];
(function kiosks() {
  // 理工学院 VR 导览亭：把官方 360 全景的实景截图做成灯箱
  const anchor = WORLD.marks.find(m => m.id === 2) || { x: 0, z: 0 };
  const bx = anchor.x + 26, bz = anchor.z + 3;
  const grp = new THREE.Group();
  grp.position.set(bx, 0, bz);
  const frame = new THREE.MeshStandardMaterial({ color: 0x33383c, roughness: 0.6, metalness: 0.3 });
  const body = new THREE.Mesh(new THREE.BoxGeometry(0.9, 3.0, 6.6), frame);
  body.position.y = 1.5;
  body.castShadow = body.receiveShadow = true;
  grp.add(body);

  const panels = ['pmb', 'yangfujia', 'ieb', 'library'];
  panels.forEach((k, i) => {
    if (!PHOTOS[k]) return;
    const t = tex(PHOTOS[k], true);
    const m = new THREE.Mesh(
      new THREE.PlaneGeometry(3.0, 1.72),
      new THREE.MeshBasicMaterial({ map: t })
    );
    m.position.set(-0.47, 1.85, -2.42 + i * 1.62);
    m.rotation.y = -Math.PI / 2;
    grp.add(m);
    const glow = new THREE.PointLight(0x9fd0ff, 2.2, 7, 2);
    glow.position.set(-1.1, 1.9, -2.42 + i * 1.62);
    grp.add(glow);
  });

  const head = makeTextPlane('理工学院 VR 导览', 'FACULTY OF SCIENCE & ENGINEERING', 5.2, 0.9,
    { bg: '#22343c', fg: '#e9e4d8', border: false });
  head.position.set(-0.5, 3.15, 0);
  head.rotation.y = -Math.PI / 2;
  grp.add(head);
  scene.add(grp);

  POIS.push({ x: bx - 2, z: bz, r: 8, title: '校园实景长廊', en: 'Campus in Real Life', body: '走近按 E 看实景照片' });
})();

// 各地标作为交互点

/* ==================================================== 实景照片：校园里的「对照牌」
   每处地标在楼外立一块灯箱，上面就是那个位置的真实照片。
   走近按 E 可以看全屏实景，按 P 打开整本相册。 */
const PHOTO_IDX = {};
PHOTOMETA.forEach((m, i) => { PHOTO_IDX[m.k] = i; });
let shotOpen = -1;

function photoSpots() {
  const out = [];
  for (const m of PHOTOMETA) {
    if (!m.m) continue;
    const mark = WORLD.marks.find(q => q.id === m.m);
    if (!mark) continue;
    // 在楼外找一个不被占用的落脚点
    let bx = mark.x, bz = mark.z, best = null;
    for (let r = 24; r <= 54 && !best; r += 6) {
      for (let a = 0; a < 16; a++) {
        const th = (a / 16) * Math.PI * 2;
        const x = mark.x + Math.cos(th) * r, z = mark.z + Math.sin(th) * r;
        if (!blockedStatic(x, z, 2.4)) { best = [x, z, th]; break; }
      }
    }
    if (!best) continue;
    out.push({ key: m.k, x: best[0], z: best[1], th: best[2] + Math.PI, mark });
  }
  return out;
}

const PHOTO_SPOTS = photoSpots();
document.title = '宁诺一天 · UNNC One Day | spots ' + PHOTO_SPOTS.length;

(function plaques() {
  const post = new THREE.MeshStandardMaterial({ color: 0x2f3437, roughness: 0.6, metalness: 0.35 });
  for (const sp of PHOTO_SPOTS) {
    const g = new THREE.Group();
    g.position.set(sp.x, 0, sp.z);
    g.rotation.y = -sp.th;
    const leg = new THREE.Mesh(new THREE.BoxGeometry(0.16, 1.1, 0.16), post);
    leg.position.set(0, 0.55, 0); leg.castShadow = true; g.add(leg);
    const box = new THREE.Mesh(new THREE.BoxGeometry(2.75, 1.85, 0.14), post);
    box.position.set(0, 1.95, 0); box.castShadow = true; box.receiveShadow = true; g.add(box);
    const img = new THREE.Mesh(
      new THREE.PlaneGeometry(2.5, 1.55),
      new THREE.MeshBasicMaterial({ map: tex(PHOTOS[sp.key], true) })
    );
    img.position.set(0, 2.06, 0.075); g.add(img);
    const lbl = makeTextPlane('实景 · ' + (PHOTOMETA[PHOTO_IDX[sp.key]].zh), 'REAL VIEW  ·  PRESS E',
      2.5, 0.24, { bg: '#141a1d', fg: '#e8c9a8', border: false });
    lbl.position.set(0, 1.13, 0.078); g.add(lbl);
    const glow = new THREE.PointLight(0xffe6c0, 1.1, 6.5, 2);
    glow.position.set(0, 2.0, 0.6); g.add(glow);
    scene.add(g);
    POIS.push({
      x: sp.x, z: sp.z, r: 6.5, photo: sp.key,
      title: '查看实景 · ' + PHOTOMETA[PHOTO_IDX[sp.key]].zh,
      en: PHOTOMETA[PHOTO_IDX[sp.key]].en
    });
  }
})();

/* ---- 全屏实景 ---- */
const shotEl = document.getElementById('shot');
const shotImg = document.getElementById('shotImg');
const shotZh = document.getElementById('shotZh');
const shotNote = document.getElementById('shotNote');
const shotNav = document.getElementById('shotNav');

function showShot(i) {
  if (i < 0 || i >= PHOTOMETA.length) return;
  shotOpen = i;
  const m = PHOTOMETA[i];
  shotImg.src = PHOTOS[m.k] || '';
  shotZh.innerHTML = m.zh + '<span>' + m.en + '</span>';
  shotNote.textContent = m.note || '';
  shotNav.textContent = (i + 1) + ' / ' + PHOTOMETA.length + '   ← → 翻页   ESC 关闭';
  shotEl.classList.add('on');
  document.getElementById('album').classList.remove('on');
}
function hideShot() { shotOpen = -1; shotEl.classList.remove('on'); }
document.getElementById('shotX').onclick = hideShot;
shotEl.addEventListener('click', e => { if (e.target === shotEl) hideShot(); });

/* ---- 相册 ---- */
(function album() {
  const grid = document.getElementById('albumGrid');
  PHOTOMETA.forEach((m, i) => {
    const f = document.createElement('figure');
    const im = document.createElement('img');
    im.src = PHOTOS[m.k] || ''; im.loading = 'lazy'; im.alt = m.zh;
    const cp = document.createElement('figcaption');
    cp.textContent = m.zh + ' · ' + m.en;
    f.appendChild(im); f.appendChild(cp);
    f.onclick = () => showShot(i);
    grid.appendChild(f);
  });
})();

WORLD.marks.forEach(m => {
  POIS.push({ x: m.x, z: m.z, r: 26, title: m.zh, en: m.en, body: m.st + ' 层' });
});

/* ================================================================ 玩家 */
const player = {
  x: 0, z: 300, yaw: Math.PI, pitch: -0.02,
  vx: 0, vz: 0, speed: 0, bike: false, eye: 1.72,
  // 创造模式飞行：fy 是相机离地绝对高度（m），vy 是垂直速度
  fly: false, fy: 0, vy: 0
};
// 起点：一号门外的主干道
(function spawn() {
  const g1 = WORLD.gates[0];
  player.x = g1.x + 26;
  player.z = g1.z + 4;
  player.yaw = -Math.PI / 2;
})();

const keys = Object.create(null);
let locked = false, started = false;

let lastSpaceTap = -1e9;
addEventListener('keydown', e => {
  keys[e.code] = true;
  // 双击空格起飞/落地（Minecraft 的手感）；飞行中按住空格是上升，
  // 所以只在「按下」这一帧判定，e.repeat 的自动重复要挡掉
  if (e.code === 'Space' && started && !e.repeat) {
    const now = performance.now();
    if (now - lastSpaceTap < 340) { setFly(!player.fly); lastSpaceTap = -1e9; }
    else lastSpaceTap = now;
  }
  if (e.code === 'KeyV' && started) setFly(!player.fly);
  if (e.code === 'KeyF' && started) {
    player.bike = !player.bike;
    player.eye = player.bike ? 1.30 : 1.72;
    toast(player.bike ? '骑上自行车' : '下车步行');
  }
  if (e.code === 'KeyM') document.getElementById('bigmap').classList.toggle('on');
  if (e.code === 'KeyP' && started) {
    document.getElementById('album').classList.toggle('on');
    if (shotOpen >= 0) hideShot();
  }
  if (shotOpen >= 0) {
    if (e.code === 'ArrowRight') showShot(Math.min(PHOTOMETA.length - 1, shotOpen + 1));
    if (e.code === 'ArrowLeft') showShot(Math.max(0, shotOpen - 1));
  }
  if (e.code === 'Escape') {
    document.getElementById('bigmap').classList.remove('on');
    document.getElementById('album').classList.remove('on');
    hideShot();
  }
  if (['KeyW','KeyA','KeyS','KeyD','Space'].includes(e.code)) e.preventDefault();
});
addEventListener('keyup', e => { keys[e.code] = false; });

/* 视角：按住左键拖动就能转身 —— 边走边拖，不需要指针锁定。
   顺便支持触屏（手指拖动 = 同一个 pointer 事件）。 */
let dragging = false, lastPX = 0, lastPY = 0, dragMoved = 0;
// 走路时抬头 60°、低头 72° 就够了；飞到空中要能垂直俯视，放宽到 ±87°
function clampPitch() {
  const lim = player.fly ? 1.52 : 0;
  const lo = lim ? -lim : -1.25, hi = lim ? lim : 1.05;
  player.pitch = Math.max(lo, Math.min(hi, player.pitch));
}
const LOOK_SENS = 0.0031;

canvas.addEventListener('pointerdown', e => {
  if (!started) return;
  if (e.button !== undefined && e.button !== 0) return;
  dragging = true; dragMoved = 0;
  lastPX = e.clientX; lastPY = e.clientY;
  canvas.classList.add('drag');
  try { canvas.setPointerCapture && canvas.setPointerCapture(e.pointerId); } catch (err) { }
});

addEventListener('pointermove', e => {
  if (document.pointerLockElement === canvas) {
    player.yaw -= e.movementX * 0.0022;
    player.pitch -= e.movementY * 0.0020;
    clampPitch();
    return;
  }
  if (!dragging) return;
  const dx = e.clientX - lastPX, dy = e.clientY - lastPY;
  lastPX = e.clientX; lastPY = e.clientY;
  dragMoved += Math.abs(dx) + Math.abs(dy);
  player.yaw -= dx * LOOK_SENS;
  player.pitch -= dy * LOOK_SENS * 0.82;
  clampPitch();
});

const endDrag = () => { dragging = false; canvas.classList.remove('drag'); };
addEventListener('pointerup', endDrag);
addEventListener('pointercancel', endDrag);
addEventListener('blur', endDrag);
document.addEventListener('visibilitychange', () => { if (document.hidden) endDrag(); });

/* ================================================================ 时间 */
let clockH = 8.0;
let FREE = false;                 // 调试：自由机位（用于截图）
const Q = new URLSearchParams(location.search);
if (Q.has('t')) clockH = parseFloat(Q.get('t'));
if (Q.has('cam')) {
  const a = Q.get('cam').split(',').map(Number);
  player.x = a[0]; player.z = a[1];
  player.yaw = a[2] || 0; player.pitch = a[3] || 0;
}
if (Q.has('aerial')) FREE = true;

/* ?plan=1&half=420 —— 正交俯视（正北朝上、无透视畸变）。
   用途：把渲染结果和地图轮廓图放进同一个世界坐标系逐像素对齐，
   任何一栋楼的平面位置/朝向/尺寸偏了都能直接量出来。 */
let PLAN = null;
if (Q.has('plan')) {
  FREE = true;
  const half = parseFloat(Q.get('half') || '420');
  const asp = innerWidth / innerHeight;
  PLAN = new THREE.OrthographicCamera(-half * asp, half * asp, half, -half, 0.1, 3000);
  PLAN.position.set(0, 900, 0);
  PLAN.up.set(0, 0, -1);            // 屏幕上方 = -Z = 正北
  PLAN.lookAt(0, 0, 0);
  PLAN.updateProjectionMatrix();
  document.getElementById('hud').style.display = 'none';
}
const SPEED = 1 / 62;     // 真实 1 秒 ≈ 游戏 0.97 分钟（约 1 小时 ≈ 62 秒）
function sunAngle(t) {
  // 6:00 东升，18:30 西落
  const k = (t - 6) / 12.5;
  return Math.PI * k;
}

const skyTop = new THREE.Color(), skyBot = new THREE.Color();
const cDayTop = new THREE.Color(PAL.dayTop), cDayBot = new THREE.Color(PAL.dayBot);
const cNightTop = new THREE.Color(PAL.nightTop), cNightBot = new THREE.Color(PAL.nightBot);
const cDuskTop = new THREE.Color(PAL.duskTop), cDuskBot = new THREE.Color(PAL.duskBot);

function updateSky(t) {
  const a = sunAngle(t);
  const elev = Math.sin(a);                 // -1..1
  const day = THREE.MathUtils.clamp((elev + 0.10) / 0.32, 0, 1);
  const dusk = THREE.MathUtils.clamp(1 - Math.abs(elev) / 0.26, 0, 1);

  skyTop.copy(cNightTop).lerp(cDayTop, day);
  skyBot.copy(cNightBot).lerp(cDayBot, day);
  if (dusk > 0) {
    skyTop.lerp(cDuskTop, dusk * 0.55);
    skyBot.lerp(cDuskBot, dusk * 0.72);
  }
  skyUni.top.value.copy(skyTop);
  skyUni.bot.value.copy(skyBot);
  scene.fog.color.copy(skyBot).lerp(new THREE.Color(0xb9c9d2), 0.35);
  scene.fog.near = 430;
  scene.fog.far = 1900;

  // 太阳
  const R = 620;
  const az = -Math.PI * 0.42;               // 略偏南
  sun.position.set(Math.cos(a) * R * Math.cos(az), Math.sin(a) * R, Math.cos(a) * R * Math.sin(az));
  sun.target.position.set(player.x, 0, player.z);
  sun.target.updateMatrixWorld();
  sun.position.add(new THREE.Vector3(player.x, 0, player.z));

  const up = THREE.MathUtils.clamp(elev * 3.2, 0, 1);
  sun.intensity = 0.06 + up * 2.3;
  sun.color.setHSL(0.083, THREE.MathUtils.clamp(0.55 - up * 0.42, 0.06, 0.6), 0.52 + up * 0.32);
  hemi.intensity = 0.22 + day * 0.66 + dusk * 0.10;
  ambient.intensity = 0.07 + day * 0.15;

  // 窗光
  const night = 1 - day;
  const lit = THREE.MathUtils.clamp((night - 0.15) / 0.6, 0, 1);
  for (const k in facadeMats) facadeMats[k].emissiveIntensity = lit * 1.25;
  if (typeof doorMat !== 'undefined') doorMat.emissiveIntensity = 0.55 + lit * 1.15;
  lampGlow.color.setHSL(0.10, 0.55, 0.45 + lit * 0.45);
  // 云白天才明显，夜里压到很淡
  if (window.__clouds) {
    window.__clouds.material.uniforms.uOp.value = 0.10 + 0.90 * day;
    window.__clouds.material.uniforms.uTint.value.copy(skyBot).lerp(new THREE.Color(0xffffff), 0.55);
  }
  // 夜里把地面和路面提亮一点点，避免全黑
  groundMat.emissive = groundMat.emissive || new THREE.Color(0x000000);
  groundMat.emissiveIntensity = 1;
  renderer.toneMappingExposure = 1.02 + lit * 0.10;
}

/* ================================================================ 小地图 */
const mm = document.getElementById('mm'), mmx = mm.getContext('2d');
const bm = document.getElementById('bm'), bmx = bm.getContext('2d');
const mapImg = new Image();
mapImg.onload = () => { drawBigMap(); };
mapImg.src = TEX.map || TEX.ground;

const CLASS_COLOR = {
  acad: 'rgba(206,132,86,.92)', res: 'rgba(150,116,176,.92)', svc: 'rgba(120,132,146,.92)',
  arena: 'rgba(96,150,178,.95)', lib: 'rgba(222,170,96,.95)', trent: 'rgba(178,106,74,.95)'
};

function project(x, z, cw, ch) {
  return [(x / W + 0.5) * cw, (z / H + 0.5) * ch];
}

function drawMapBase(ctx, cw, ch, withPolys) {
  ctx.clearRect(0, 0, cw, ch);
  if (mapImg.complete && mapImg.naturalWidth) {
    ctx.drawImage(mapImg, 0, 0, cw, ch);
    ctx.fillStyle = withPolys ? 'rgba(16,20,24,.34)' : 'rgba(16,20,24,.06)';
    ctx.fillRect(0, 0, cw, ch);
  } else {
    ctx.fillStyle = '#2b3338'; ctx.fillRect(0, 0, cw, ch);
  }
  if (withPolys) for (const r of ROOF_INFO) {
    const c = CLASS_COLOR[r.k] || 'rgba(190,190,190,.9)';
    ctx.fillStyle = c;
    ctx.beginPath();
    const p0 = project(r.p[0][0], r.p[0][1], cw, ch);
    ctx.moveTo(p0[0], p0[1]);
    for (let i = 1; i < r.p.length; i++) {
      const p = project(r.p[i][0], r.p[i][1], cw, ch);
      ctx.lineTo(p[0], p[1]);
    }
    ctx.closePath(); ctx.fill();
  }
  // 跑道
  const t = WORLD.track;
  if (t) {
    const c = project(t.x, t.z, cw, ch);
    ctx.strokeStyle = 'rgba(180,86,62,.85)';
    ctx.lineWidth = Math.max(1.6, cw * 0.006);
    ctx.beginPath();
    ctx.ellipse(c[0], c[1], (t.w / 2 / W) * cw, (t.d / 2 / H) * ch, 0, 0, Math.PI * 2);
    ctx.stroke();
  }
}

let mmAcc = 0;
function drawMinimap() {
  const cw = mm.width, ch = mm.height;
  drawMapBase(mmx, cw, ch, true);
  const p = project(player.x, player.z, cw, ch);
  mmx.save();
  mmx.translate(p[0], p[1]);
  mmx.rotate(-player.yaw);
  mmx.beginPath(); mmx.arc(0, 0, 10, 0, Math.PI * 2);
  mmx.fillStyle = 'rgba(255,255,255,.9)'; mmx.fill();
  mmx.beginPath();
  mmx.moveTo(0, -9); mmx.lineTo(6.5, 8); mmx.lineTo(0, 4); mmx.lineTo(-6.5, 8);
  mmx.closePath();
  mmx.fillStyle = 'rgba(210,74,50,1)'; mmx.fill();
  mmx.restore();
  // 视野扇形
  mmx.save();
  mmx.globalAlpha = 0.16; mmx.fillStyle = '#fff';
  mmx.beginPath();
  mmx.moveTo(p[0], p[1]);
  const R = cw * 0.30;
  for (let a = -0.5; a <= 0.5; a += 0.08) {
    mmx.lineTo(p[0] - Math.sin(player.yaw + a) * R, p[1] - Math.cos(player.yaw + a) * R);
  }
  mmx.closePath(); mmx.fill();
  mmx.restore();
}

function drawBigMap() {
  const cw = bm.width, ch = bm.height;
  drawMapBase(bmx, cw, ch, false);
  // 门的标签（先画，免得盖住玩家箭头）
  bmx.font = '600 15px "PingFang SC","Microsoft YaHei",sans-serif';
  bmx.textAlign = 'center';
  for (const g of WORLD.gates) {
    const q = project(g.x, g.z, cw, ch);
    bmx.fillStyle = 'rgba(18,22,26,.82)';
    bmx.fillRect(q[0] - 22, q[1] + 10, 44, 18);
    bmx.fillStyle = '#efe9da';
    bmx.fillText('门 ' + g.id, q[0], q[1] + 24);
  }
  // 出图点：跟着朝向转的箭头（带一圈白边，压在地图上也看得清）
  const p = project(player.x, player.z, cw, ch);
  bmx.save();
  bmx.translate(p[0], p[1]); bmx.rotate(-player.yaw);
  bmx.beginPath(); bmx.arc(0, 0, 15, 0, Math.PI * 2);
  bmx.fillStyle = 'rgba(255,255,255,.92)'; bmx.fill();
  bmx.beginPath(); bmx.moveTo(0, -13); bmx.lineTo(9, 10); bmx.lineTo(0, 5); bmx.lineTo(-9, 10);
  bmx.closePath();
  bmx.fillStyle = 'rgba(206,72,48,1)'; bmx.fill();
  bmx.strokeStyle = 'rgba(255,255,255,.95)'; bmx.lineWidth = 2; bmx.stroke();
  bmx.restore();
}
setInterval(() => { if (document.getElementById('bigmap').classList.contains('on')) drawBigMap(); }, 400);

/* ================================================================ 提示 */
const toastEl = document.getElementById('toast');
let toastT = 0;
function toast(msg) {
  toastEl.textContent = msg;
  toastEl.classList.add('on');
  toastT = 2.0;
}

const promptEl = document.getElementById('prompt');
const promptTxt = document.getElementById('promptTxt');
let nearPoi = null;

/* ================================================================ 主循环 */
const clock = new THREE.Clock();
let startedAt = 0;

/* ================================================================ 飞行
   双击空格起飞，再双击落地。空中：空格上升、Shift 下降、滚轮调速。
   水平移动只跟朝向有关，俯仰不影响 —— 俯视挑毛病的时候按 W
   不会一头扎进地里，这是检查模型时最要紧的一点。 */
const FLY_STEPS = [0.35, 0.6, 1, 1.7, 2.6, 4];
const FLY_BASE = 13;              // 1× 时的水平速度 m/s
let flyIdx = 2;
const flyEl = document.getElementById('flyo');
const faltEl = document.getElementById('falt');
const fspdEl = document.getElementById('fspd');

function setFly(on) {
  if (on === player.fly) return;
  player.fly = on;
  player.vx = player.vz = player.vy = 0;
  if (on) {
    player.bike = false;
    player.eye = 1.72;
    // 从当前视高起飞，不跳变
    player.fy = Math.max(camera.position.y, surfaceHeight(player.x, player.z) + 1.72);
    flyIdx = 2;
    toast('起飞 · 空格升 / Shift 降 / 滚轮调速 · 再双击空格落地');
  } else {
    toast('落地');
  }
  clampPitch();
  flyEl.classList.toggle('on', on);
}

function moveFly(dt) {
  const fwd = (keys['KeyW'] ? 1 : 0) - (keys['KeyS'] ? 1 : 0);
  const side = (keys['KeyD'] ? 1 : 0) - (keys['KeyA'] ? 1 : 0);
  const up = (keys['Space'] ? 1 : 0) - ((keys['ShiftLeft'] || keys['ShiftRight']) ? 1 : 0);
  const m = FLY_STEPS[flyIdx];
  const sin = Math.sin(player.yaw), cos = Math.cos(player.yaw);
  let dx = -sin * fwd + cos * side;
  let dz = -cos * fwd - sin * side;
  const len = Math.hypot(dx, dz);
  if (len > 0.001) { dx /= len; dz /= len; } else { dx = dz = 0; }

  const k = Math.min(1, dt * 7.5);          // 加速度平滑，松手滑一小段
  player.vx += (dx * FLY_BASE * m - player.vx) * k;
  player.vz += (dz * FLY_BASE * m - player.vz) * k;
  player.vy += (up * FLY_BASE * 0.62 * m - player.vy) * k;

  player.x += player.vx * dt;
  player.z += player.vz * dt;
  player.fy += player.vy * dt;

  const half = 520;
  player.x = Math.max(-half, Math.min(half, player.x));
  player.z = Math.max(-half, Math.min(half, player.z));
  // 不穿地、不出大气层
  const floor = surfaceHeight(player.x, player.z) + 0.55;
  if (player.fy < floor) { player.fy = floor; player.vy = Math.max(0, player.vy); }
  if (player.fy > 420) { player.fy = 420; player.vy = Math.min(0, player.vy); }

  camera.position.set(player.x, player.fy, player.z);
  camera.rotation.set(0, 0, 0);
  camera.rotateY(player.yaw);
  camera.rotateX(player.pitch);
}

// 飞行时滚轮调速（顺带把页面滚动按住）
addEventListener('wheel', e => {
  if (!player.fly || !started) return;
  e.preventDefault();
  const next = flyIdx + (e.deltaY < 0 ? 1 : -1);
  if (next < 0 || next >= FLY_STEPS.length) return;
  flyIdx = next;
  toast('飞行速度 ×' + FLY_STEPS[flyIdx]);
}, { passive: false });

/* 能不能站在这儿：不进建筑、不下水。水面按湿区掩膜判定，
   掩膜在岸坡上还有一段过渡值，0.42 大约就是驳岸压顶的内侧。 */
function canStand(x, z) {
  if (blockedStatic(x, z)) return false;
  if (deckAt(x, z)) return true;
  return wetAt(x, z) < 0.47;
}

function movePlayer(dt) {
  if (player.fly) { moveFly(dt); return; }
  const fwd = (keys['KeyW'] ? 1 : 0) - (keys['KeyS'] ? 1 : 0);
  const side = (keys['KeyD'] ? 1 : 0) - (keys['KeyA'] ? 1 : 0);
  const sprint = keys['ShiftLeft'] || keys['ShiftRight'];
  const base = player.bike ? 9.4 : (sprint ? 6.4 : 3.35);
  const sin = Math.sin(player.yaw), cos = Math.cos(player.yaw);
  // 前方向量：yaw=0 指向 -Z
  let dx = (-sin * fwd + cos * side);
  let dz = (-cos * fwd - sin * side);
  const len = Math.hypot(dx, dz);
  if (len > 0.001) { dx /= len; dz /= len; } else { dx = dz = 0; }

  const target = base * (len > 0 ? 1 : 0);
  player.speed += (target - player.speed) * Math.min(1, dt * 9);
  if (player.speed < 0.02) player.speed = 0;

  const step = player.speed * dt;
  let nx = player.x + dx * step, nz = player.z + dz * step;
  // 分轴滑动；水面是硬边界 —— 走到驳岸栏板前就停住，下不到河道里
  if (canStand(nx, player.z)) player.x = nx;
  else if (canStand(nx, player.z + Math.sign(dz) * 0.8)) player.x = nx;
  if (canStand(player.x, nz)) player.z = nz;
  else if (canStand(player.x + Math.sign(dx) * 0.8, nz)) player.z = nz;

  // 校园外软边界
  const half = 520;
  player.x = Math.max(-half, Math.min(half, player.x));
  player.z = Math.max(-half, Math.min(half, player.z));

  // 相机
  const bob = player.bike ? 0 : Math.sin(performance.now() * 0.009 * (1 + player.speed)) * 0.035 * Math.min(1, player.speed / 3);
  camera.position.set(player.x, surfaceHeight(player.x, player.z) + player.eye + bob, player.z);
  camera.rotation.set(0, 0, 0);
  camera.rotateY(player.yaw);
  camera.rotateX(player.pitch);
  if (player.bike) camera.rotateZ(Math.sin(performance.now() * 0.004) * 0.006 * Math.min(1, player.speed / 6));
}

let clockShown = -9;
function updateHUD(dt) {
  waterUniform.value += dt;
  if (window.__clouds) window.__clouds.rotation.y += dt * 0.0032;
  clockH += dt * SPEED;
  if (clockH > 24) clockH -= 24;
  const hh = Math.floor(clockH), mi = Math.floor((clockH - hh) * 60);
  document.getElementById('tm').textContent = String(hh).padStart(2, '0') + ':' + String(mi).padStart(2, '0');
  const per = hh < 5 ? '深夜 · NIGHT' : hh < 8 ? '清晨 · EARLY' : hh < 11 ? '上午 · MORNING'
    : hh < 14 ? '中午 · NOON' : hh < 17 ? '下午 · AFTERNOON' : hh < 19.5 ? '黄昏 · DUSK'
      : hh < 22 ? '夜晚 · EVENING' : '深夜 · NIGHT';
  document.getElementById('per').textContent = per;
  if (player.fly) {
    document.getElementById('spd').textContent = Math.round(Math.hypot(player.vx, player.vz) * 3.6);
    faltEl.textContent = 'ALT ' + (player.fy - surfaceHeight(player.x, player.z)).toFixed(1) + ' m';
    fspdEl.textContent = '\u00d7' + FLY_STEPS[flyIdx];
  } else {
    document.getElementById('spd').textContent = (player.speed * 3.6).toFixed(0);
  }
  if (Math.abs(clockH - clockShown) > 0.008) { clockShown = clockH; drawClock(clockH); }

  // 交互
  let best = null, bestD = 1e9;
  for (const p of POIS) {
    const d = Math.hypot(p.x - player.x, p.z - player.z);
    if (d < p.r && d < bestD) { bestD = d; best = p; }
  }
  if (best !== nearPoi) {
    nearPoi = best;
    if (best) {
      promptTxt.textContent = best.title;
      promptEl.classList.add('on');
    } else promptEl.classList.remove('on');
  }
  if (nearPoi && keys['KeyE']) {
    keys['KeyE'] = false;
    if (nearPoi.photo) showShot(PHOTO_IDX[nearPoi.photo]);
    else toast(nearPoi.title + ' · ' + (nearPoi.en || ''));
  }

  if (toastT > 0) {
    toastT -= dt;
    if (toastT <= 0) toastEl.classList.remove('on');
  }

  mmAcc += dt;
  if (mmAcc > 0.1) { mmAcc = 0; drawMinimap(); }
}

let stillFrames = -1;   // ?still=N ：只渲染 N 帧就停（截图/调试用）
function loop() {
  if (stillFrames < 0) requestAnimationFrame(loop);
  else if (stillFrames-- > 0) requestAnimationFrame(loop);
  const dt = Math.min(0.05, clock.getDelta());
  if (started) {
    if (FREE) {
      const a = (Q.get('aerial') || '0,640,560').split(',').map(Number);
      camera.position.set(a[0], a[1], a[2]);
      camera.lookAt(a[3] || 0, a[4] || 0, a[5] || 40);
      updateHUD(dt);
    } else {
      movePlayer(dt);
      updateHUD(dt);
    }
    updateSky(FREE ? clockH : clockH);
  }
  sky.position.set(camera.position.x, 0, camera.position.z);
  if (SOLO_BLD) soloHide();
  renderer.render(scene, PLAN || camera);
}

/* ?solo=bld —— 只留建筑体量，其余全部隐藏。
   配合 ?plan=1 可以得到一张纯净的建筑平面剪影，用来和地图轮廓做逐像素比对。
   每帧重算：树木、水面这些是启动后才挂上去的，只在初始化时藏一次会漏。 */
const SOLO_BLD = Q.get('solo') === 'bld';
function soloHide() {
  for (const c of scene.children) {
    if (c.isLight || c === buildingGroup) continue;
    c.visible = false;
  }
}
if (SOLO_BLD) soloHide();

/* ================================================================ 启动 */
addEventListener('resize', () => {
  camera.aspect = innerWidth / innerHeight;
  camera.updateProjectionMatrix();
  if (PLAN) {
    const half = parseFloat(Q.get('half') || '420');
    const asp = innerWidth / innerHeight;
    PLAN.left = -half * asp; PLAN.right = half * asp;
    PLAN.top = half; PLAN.bottom = -half;
    PLAN.updateProjectionMatrix();
  }
  renderer.setSize(innerWidth, innerHeight, false);
});

if (/[?&]probe=1/.test(location.search)) {
  setTimeout(() => {
    const d = s => s.toFixed(2);
    toast('地面 ' + d(groundHeight(player.x, player.z)) + ' · 脚下 ' + d(surfaceHeight(player.x, player.z)) +
          ' · 铺装 ' + d(pavedAt(player.x, player.z)) + ' · 桥 ' + (deckAt(player.x, player.z) ? 'yes' : 'no') +
          ' · 相机 ' + d(camera.position.y));
  }, 1200);
}
// 自动化测试：一直按着 W 走 N 秒，然后报位置和脚下湿区值（用来验证下不了水）
(function autowalk() {
  const m = location.search.match(/[?&]autowalk=(\d+)/);
  if (!m) return;
  keys['KeyW'] = true;
  setTimeout(() => {
    keys['KeyW'] = false;
    console.log('WALKED x=' + player.x.toFixed(1) + ' z=' + player.z.toFixed(1) +
      ' wet=' + wetAt(player.x, player.z).toFixed(2) +
      ' paved=' + pavedAt(player.x, player.z).toFixed(2) +
      ' y=' + (camera.position.y).toFixed(2));
  }, parseInt(m[1], 10) * 1000);
})();

if (Q.has('inspect')) {
  window.campusReview = {
    snapshot: () => ({
      trent: {x: TRENT.cx, z: TRENT.cz, nx: TRENT.nx, nz: TRENT.nz},
      marks: WORLD.marks,
      buildings: WORLD.polys.map(p => ({number: p.n, style: p.s})),
      clockFaces: photoClockFaces(),
      photoRefinement: {trentHeight: TRENT_POLY.h, ieb: buildingGroup.children.some(c => c.name === 'IEB photograph-based exterior')},
      renderer: renderer.info.render,
      libraryColonnade: buildingGroup.children.some(c => c.name === 'Library colonnade - reference photo')
    })
  };
}

(function init() {
  document.getElementById('bootPhoto').style.backgroundImage = 'url(' + (PHOTOS.trent_lake || '') + ')';
  document.getElementById('bootPhoto').style.backgroundPosition = 'center 46%';
  const bar = document.querySelector('#bar i');
  const enter = document.getElementById('enter');
  let p = 0;
  const tick = setInterval(() => {
    p = Math.min(100, p + 12 + Math.random() * 18);
    bar.style.width = p + '%';
    if (p >= 100) {
      clearInterval(tick);
      setTimeout(() => { enter.classList.add('on'); }, 180);
    }
  }, 130);

  const bootGo = () => {
    const boot = document.getElementById('boot');
    boot.classList.add('gone');
    if (Q.has('auto')) { boot.style.transition = 'none'; boot.style.display = 'none'; }
    document.getElementById('hud').classList.add('on');
    started = true;
    startedAt = performance.now();
    if (Q.has('fly')) {
      setFly(true);
      if (Q.has('alt')) player.fy = parseFloat(Q.get('alt')) || player.fy;
    }
    clock.getDelta();
    setTimeout(() => {
      document.getElementById('clockHint').classList.add('on');
      setTimeout(() => document.getElementById('clockHint').classList.remove('on'), 3200);
    }, 900);
    if (!Q.has('auto') && !Q.has('fly')) {
      setTimeout(() => toast('双击空格可以飞起来 · 空中按 Shift 下降 · 滚轮调速'), 4400);
    }
  };
  setTimeout(() => { plantTrees(); streetKit(); streetGreen(); buildPaths(); buildShore(); }, 2500);
  enter.addEventListener('click', bootGo);
  if (Q.has('auto')) setTimeout(bootGo, 80);
  if (Q.has('map')) setTimeout(() => document.getElementById('bigmap').classList.add('on'), 220);
  if (Q.has('album')) setTimeout(() => document.getElementById('album').classList.add('on'), 200);
  if (Q.has('shot')) setTimeout(() => showShot(parseInt(Q.get('shot'), 10) || 0), 260);

  loop();
})();

})();
