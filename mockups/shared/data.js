// Made-up players and events. Nothing here comes from a real server.
(function () {
  const DAY = Date.UTC(2026, 11, 28), NOW = DAY + 22 * 3600e3;
  const at = (s, day) => { const p = s.split(':').map(Number); return DAY + (day || 0) * 864e5 + (p[0] * 3600 + p[1] * 60 + (p[2] || 0)) * 1e3; };
  let seed = 7;
  const rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };

  const players = [
    { id: 1, name: 'Bjorn', platform: 'Steam_7656119800000001', color: '#4FC3F7' },
    { id: 2, name: 'Astrid', platform: 'Steam_7656119800000002', color: '#FFB74D' },
    { id: 3, name: 'Leif', platform: 'Steam_7656119800000003', color: '#BA9BFF' },
    { id: 4, name: 'Sigrun the Unreasonably Long Named', platform: 'Xbox_7656119800000004', color: '#FFF176' },
    { id: 5, name: 'Tove', platform: 'Steam_7656119800000005', color: '#F48FB1' }
  ];

  // Waypoints: time, x, z. A '-' starts a new session, so nothing is drawn across time offline.
  const routes = {
    1: [['20:10', 930, -1130, -1], ['20:22', 1010, -1040, -1], '-', ['20:02', 830, -1090], ['20:09', 1130, -960], ['20:13', 1196, -812], ['20:24', 1206, -790], ['20:31', 1300, -905], ['20:52', 1390, -960], ['21:02', 1462, -985], ['21:08', 1470, -1000], ['21:20', 1330, -1130], ['21:48', 980, -1180]],
    2: [['18:03', 1000, -720], ['18:14', 1190, -800], ['19:11', 1210, -795], ['19:24', 1290, -690], ['19:47', 1150, -520], ['19:58', 1020, -560]],
    3: [['18:40', 1560, -780], ['19:20', 1490, -960], ['19:38', 1478, -1004], ['20:05', 1484, -1012], ['20:20', 1570, -860], ['20:28', 1640, -760]],
    4: [['18:20', 1330, -612], ['19:02', 1336, -608], ['19:30', 1440, -800], ['20:40', 1476, -1000], ['20:47', 1470, -1006], ['21:10', 1400, -760], ['21:55', 1328, -615]],
    5: [['18:55', 1040, -560], ['19:52', 1046, -566], ['20:30', 1180, -640], ['20:58', 1430, -960], ['21:07', 1500, -1030], ['21:25', 1420, -860], ['21:58', 1060, -580]]
  };
  const tracks = {};
  for (const id in routes) {
    const segs = [[]];
    let prev = null, wx = 0, wz = 0;
    for (const w of routes[id]) {
      if (w === '-') { segs.push([]); prev = null; continue; }
      const cur = { t: at(w[0], w[3]), x: w[1], z: w[2] };
      if (prev) for (let t = prev.t; t < cur.t; t += 8000) {
        const k = (t - prev.t) / (cur.t - prev.t), near = Math.hypot(cur.x - prev.x, cur.z - prev.z) < 40;
        wx = wx * .97 + (rnd() - .5) * (near ? 3 : 7); wz = wz * .97 + (rnd() - .5) * (near ? 3 : 7);
        segs[segs.length - 1].push({ t, x: prev.x + (cur.x - prev.x) * k + wx, z: prev.z + (cur.z - prev.z) * k + wz });
      }
      prev = cur;
    }
    tracks[id] = segs;
  }

  const events = [];
  const add = (t, type, p, b, piece, x, z, conf, near) => events.push({ t, type, p, b, piece, x, z, conf: conf || '', near: near || [] });
  const grid = i => [1185 + (i % 16) * 2, -810 + Math.floor(i / 16) * 2];
  const wood = ['Wood wall', 'Wood floor', 'Wood beam', '26° wood roof', 'Wood door', 'Stone wall'];
  for (let i = 0; i < 160; i++) { const g = grid(i); add(at('18:15') + i * 20000, 'B', 2, 2, wood[i % 6], g[0], g[1]); }
  for (let i = 0; i < 62; i++) { const g = grid(i); add(at('20:14') + i * 7600, 'D', 1, 2, wood[i % 6], g[0], g[1], i % 3 ? 'confirmed' : 'likely', [1]); }
  for (let i = 0; i < 22; i++) add(at('19:40') + i * 45000, 'B', 3, 3, i % 2 ? 'Wood pole' : 'Wood floor', 1470 + (i % 6) * 2, -1012 + Math.floor(i / 6) * 2);
  for (let i = 0; i < 14; i++) add(at('21:04') + i * 13000, 'D', 0, 3, i % 2 ? 'Wood pole' : 'Wood floor', 1470 + (i % 6) * 2, -1012 + Math.floor(i / 6) * 2, 'unclear', [1, 5]);
  for (let i = 0; i < 34; i++) add(at('19:00') + i * 50000, 'B', 5, 5, i % 3 ? 'Fence' : 'Wood gate', 1030 + (i % 9) * 2.4, -572 + Math.floor(i / 9) * 5);
  for (let i = 0; i < 9; i++) add(at('19:34') + i * 6000, 'D', 5, 5, 'Fence', 1030 + i * 2.4, -572, 'confirmed', [5]);
  for (let i = 0; i < 8; i++) add(at('20:16', -1) + i * 9000, 'D', 1, 3, 'Stake wall', 965 + i * 2, -1085 + (i % 2) * 2, 'likely', [1]);
  add(at('21:12:20'), 'D', 5, 4, 'Wood torch', 1424, -880, 'likely', [5]);
  add(at('18:33:10'), 'D', 0, 2, 'Bonfire', 1218, -786, 'server', []);
  add(at('18:41:05'), 'B', 4, 4, 'Workbench', 1332, -608);
  events.sort((a, b) => a.t - b.t);
  events.forEach((e, i) => e.i = i);

  const uses = [
    { t: at('20:16:40'), p: 1, b: 2, kind: 'Chest', x: 1196, z: -798, emptied: true, items: { Coins: 180, 'Scrap iron': 30, 'Iron sword (level 3)': 1 } },
    { t: at('20:17:10'), p: 1, b: 2, kind: 'Black metal chest', x: 1204, z: -798, emptied: true, items: { 'Black metal': 40, Silver: 24 } },
    { t: at('20:18:20'), p: 1, b: 2, kind: 'Wood chest', x: 1200, z: -791, broken: true, conf: 'confirmed', items: { 'Fine wood': 100 } },
    { t: at('20:44:15'), p: 4, b: 3, kind: 'Chest', x: 1474, z: -1004, shares: true, items: { Resin: 12, 'Deer hide': 6 } },
    { t: at('19:26:00'), p: 2, b: 4, kind: 'Chest', x: 1331, z: -612, shares: true, items: { Honey: 5 } }
  ];

  const T = window.GL = window.GL || {};
  T.data = { players, tracks, events, uses, DAY, NOW, world: 'Midgard' };
})();
