"""Verify PMB geometry survives export and the calibrated plan stays fixed."""
import json
import struct
from pathlib import Path

root = Path(__file__).resolve().parents[1]
evidence = root / 'Evidence/pmb-refinement'
data = (root / 'Assets/Campus/Models/campus.glb').read_bytes()
size = struct.unpack_from('<I', data, 12)[0]
gltf = json.loads(data[20:20 + size])
names = {node.get('name') for node in gltf['nodes']}
assert {'PMB stone piers', 'PMB glazing mullions'} <= names
before = json.loads((evidence / 'baseline-info.json').read_text(encoding='utf-8'))
after = json.loads((root / 'Assets/Campus/Data/export-info.json').read_text(encoding='utf-8'))
for key in ['polys', 'marks', 'paths', 'trees', 'hull', 'gates']:
    assert before['world'].get(key) == after['world'].get(key), key
review = json.loads((evidence / 'runtime-check.json').read_text(encoding='utf-8'))
assert not review['errors']
assert all(review['controls'].values())
for result in review['results']:
    assert result['ready']
    if result['name'].startswith('after'):
        assert result['pmb']['bays'] == 5
        assert result['pmb']['addedDrawCalls'] == 3
assert after['triangles'] < before['triangles'] * 1.1
result = {'planUnchanged': True, 'pmbMeshesExported': True,
          'runtimeErrors': 0, 'controlsPassed': True,
          'triangles': after['triangles'], 'glbBytes': len(data),
          'dimensionsMeasured': False, 'unitySceneRebuilt': False,
          'headsetTested': False}
(evidence / 'validation.json').write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
print(json.dumps(result, indent=2))
