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

// PMB entrance proportions follow assets/photos/pmb.jpg; dimensions are estimated.
function addPmbPhotoEntrance(poly) {
  const center = centroid(poly.p);
  let edge = null;
  for (let i = 0; i < poly.p.length; i++) {
    const a = poly.p[i], b = poly.p[(i + 1) % poly.p.length];
    const length = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (length < 20) continue;
    const mx = (a[0] + b[0]) / 2, mz = (a[1] + b[1]) / 2;
    let nx = -(b[1] - a[1]) / length, nz = (b[0] - a[0]) / length;
    if (pointInPoly(mx + nx * 0.3, mz + nz * 0.3, poly.p)) { nx = -nx; nz = -nz; }
    const score = nx * (-45.2 - center[0]) + nz * (-209.9 - center[1]);
    if (!edge || score > edge.score) edge = {mx, mz, nx, nz, length, score};
  }
  if (!edge) { addEntrance(poly); return; }
  const group = new THREE.Group();
  group.name = 'PMB photo entrance';
  group.position.set(edge.mx, 0, edge.mz);
  group.rotation.y = Math.atan2(edge.nx, edge.nz);
  const width = Math.min(28, edge.length - 3), height = Math.min(17.8, poly.h - 1);
  const stone = new THREE.MeshStandardMaterial({color: 0xb9b6a5, roughness: 0.86});
  const metal = new THREE.MeshStandardMaterial({color: 0x283c43, roughness: 0.48, metalness: 0.3});
  const glass = new THREE.MeshStandardMaterial({color: 0x476773, roughness: 0.23, metalness: 0.3});
  const masonry = [], frames = [];
  const box = (list, x, y, z, w, h, d) => list.push({x, y, z, w, h, d});
  // Facade relief stays close to the calibrated footprint edge.
  box(masonry, 0, 0.16, -0.27, width, 0.2, 0.54);
  box(masonry, 0, height - 0.5, -0.26, width, 0.5, 0.56);
  const bay = width / 5;
  for (let i = 0; i <= 5; i++) {
    box(masonry, -width / 2 + i * bay, 0.36, -0.24, 0.48, height - 0.86, 0.72);
  }
  const glazing = new THREE.Mesh(new THREE.PlaneGeometry(width - 0.2, height - 0.85), glass);
  glazing.position.set(0, (height - 0.85) / 2 + 0.36, 0.025); group.add(glazing);
  for (let i = 0; i <= 20; i++) {
    box(frames, -width / 2 + i * width / 20, 0.36, 0.045, 0.065, height - 0.86, 0.08);
  }
  for (let i = 0; i <= 12; i++) {
    box(frames, 0, 0.36 + i * (height - 0.86) / 12, 0.045, width, 0.065, 0.08);
  }
  // The stone transom and darker door frames identify the central entrance.
  box(masonry, 0, 4.8, -0.1, bay * 2, 0.32, 0.36);
  for (const x of [-bay, 0, bay]) box(frames, x, 0.36, 0.09, 0.11, 4.44, 0.11);
  for (const x of [-0.2, 0.2]) box(frames, x, 1.15, 0.18, 0.045, 0.55, 0.08);
  for (const [specs, material, name] of [[masonry, stone, 'PMB stone piers'], [frames, metal, 'PMB glazing mullions']]) {
    const mesh = new THREE.Mesh(boxesGeometry(specs), material);
    mesh.name = name; mesh.castShadow = mesh.receiveShadow = true; group.add(mesh);
  }
  buildingGroup.add(group);
  ENTRANCES.push([edge.mx + edge.nx * 4, edge.mz + edge.nz * 4]);
  window.pmbRefinement = {building: 2, reference: 'assets/photos/pmb.jpg', measured: false,
    bays: 5, width, height, addedDrawCalls: 3, center: [edge.mx, edge.mz], normal: [edge.nx, edge.nz]};
}
