// Shared by all mockups: state, map, timeline, scrollbars, time picker and the page around the game.
(function () {
  const GL = window.GL, D = GL.data, H = 3600e3, M = 60e3;
  const $ = (s, r) => (r || document).querySelector(s);
  const pad = n => String(n).padStart(2, '0');
  const esc = s => String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
  const mon = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
  const hm = t => { const d = new Date(t); return pad(d.getUTCHours()) + ':' + pad(d.getUTCMinutes()); };
  const hms = t => hm(t) + ':' + pad(new Date(t).getUTCSeconds());
  const day = t => { const d = new Date(t); return mon[d.getUTCMonth()] + ' ' + d.getUTCDate(); };
  const dur = ms => { const s = Math.round(ms / 1e3); return s < 60 ? s + ' s' : s < 3600 ? Math.round(s / 60) + ' min' : Math.floor(s / 3600) + ' h ' + Math.round(s % 3600 / 60) + ' min'; };
  const plural = (n, w) => n + ' ' + w + (n === 1 ? '' : 's');
  const player = id => D.players.find(p => p.id === id);
  const name = id => id ? player(id).name : 'Unknown';
  const color = id => id ? player(id).color : '#A3ADB8';
  const CONF = {
    confirmed: 'The server saw this player hit or remove the piece just before it was destroyed.',
    likely: 'This was the only player nearby. A monster or a collapse is still possible.',
    unclear: "The server can't tell who did it. Check who was nearby.",
    server: 'The server itself removed the piece.'
  };

  /* ---------- state ---------- */
  const S = GL.state = {
    preset: 6, from: D.NOW - 6 * H, to: D.NOW, start: D.NOW - 6 * H, end: D.NOW, play: D.NOW, playing: false, speed: 60,
    vis: {}, show: { destroyed: true, built: true, chests: true, own: true },
    sel: null, ev: null, area: null, radius: 60, picker: false, pick: null, loading: false, tl: 'full'
  };
  D.players.forEach(p => S.vis[p.id] = true);
  const listeners = { change: [], tick: [] };
  GL.on = (n, f) => listeners[n].push(f);
  const fire = n => listeners[n].forEach(f => f());
  let casesCache = null;
  const change = GL.change = () => { casesCache = null; fire('change'); fire('tick'); };
  const tick = GL.tick = () => fire('tick');

  /* ---------- cases: a burst, a single event, or one player's chest use in one base ---------- */
  function allCases() {
    const out = [], open = {};
    for (const e of D.events) {
      if (e.t < S.from || e.t > S.to) continue;
      const own = e.type === 'D' && e.p && e.p === e.b, key = e.type + e.p + own;
      let c = open[key];
      const l = c && c.events[c.events.length - 1];
      if (!c || e.conf === 'server' || e.t - l.t > M || Math.hypot(e.x - l.x, e.z - l.z) > 60) {
        c = open[key] = { id: 'e' + e.i, kind: e.type === 'D' ? 'destroyed' : 'built', p: e.p, own, events: [], uses: [] };
        out.push(c);
      }
      c.events.push(e);
    }
    const order = ['confirmed', 'likely', 'unclear', 'server'];
    for (const c of out) {
      c.n = c.events.length; c.first = c.events[0].t; c.last = c.events[c.n - 1].t;
      c.x = c.events.reduce((a, e) => a + e.x, 0) / c.n; c.z = c.events.reduce((a, e) => a + e.z, 0) / c.n;
      // The least certain piece decides, so a group never looks surer than its parts.
      c.conf = c.kind === 'built' ? '' : order[Math.max(...c.events.map(e => order.indexOf(e.conf)))];
      c.confirmed = c.events.filter(e => e.conf === 'confirmed').length;
      c.owners = [...new Set(c.events.map(e => e.b))];
      c.near = [...new Set(c.events.flatMap(e => e.near))];
      c.look = c.kind === 'destroyed' && !c.own && c.conf !== 'server' && c.n >= 5;
    }
    const groups = [];
    for (const u of D.uses) {
      if (u.t < S.from || u.t > S.to) continue;
      let c = groups.find(g => g.p === u.p && Math.hypot(g.x - u.x, g.z - u.z) < 30);
      if (!c) groups.push(c = { id: 'c' + D.uses.indexOf(u), kind: 'chests', p: u.p, x: u.x, z: u.z, events: [], uses: [], owners: [u.b], near: [u.p], conf: '' });
      c.uses.push(u);
    }
    for (const c of groups) {
      c.uses.sort((a, b) => a.t - b.t);
      c.first = c.uses[0].t; c.last = c.uses[c.uses.length - 1].t;
      c.emptied = c.uses.filter(u => u.emptied).length; c.broke = c.uses.filter(u => u.broken).length;
      c.taken = c.uses.filter(u => !u.broken).reduce((a, u) => a + sum(u.items), 0);
      c.spilled = c.uses.filter(u => u.broken).reduce((a, u) => a + sum(u.items), 0);
      c.n = c.uses.length; c.shares = c.uses.every(u => u.shares); c.look = !c.shares && c.emptied + c.broke > 0;
    }
    return out.concat(groups).sort((a, b) => a.first - b.first);
  }
  const sum = o => Object.values(o).reduce((a, b) => a + b, 0);
  const items = o => Object.entries(o).map(([k, n]) => n + ' ' + k).join(', ');
  const visible = c => S.show[c.kind] && (S.show.own || !c.own) && (c.p ? S.vis[c.p] : !c.near.length || c.near.some(id => S.vis[id]));
  /** Everything loaded that passes the filters. */
  GL.cases = opt => {
    casesCache = casesCache || allCases();
    return opt === 'all' ? casesCache : casesCache.filter(c => visible(c) && c.last >= S.start && c.first <= S.end);
  };
  GL.find = id => GL.cases('all').find(c => c.id === id);

  /** Plain sentence. "Probably" for likely, no name when unclear. */
  GL.title = c => {
    const who = c.p ? name(c.p) : '', whose = c.owners.length === 1 ? name(c.owners[0]) + "'s" : c.owners.length + " players'";
    if (c.kind === 'built') return who + ' built ' + (c.n === 1 ? '1 ' + c.events[0].piece.toLowerCase() : c.n + ' pieces');
    if (c.kind === 'chests') {
      if (!c.look) return who + ' took ' + c.taken + ' items from ' + whose + ' ' + (c.n === 1 ? 'chest' : 'chests');
      const parts = [];
      if (c.emptied) parts.push('emptied ' + c.emptied + ' of ' + whose + ' chests');
      if (c.broke) parts.push('broke ' + c.broke + (c.emptied ? '' : ' of ' + whose + ' chests'));
      return who + ' ' + parts.join(' and ');
    }
    const what = c.n === 1 ? whose + ' ' + c.events[0].piece.toLowerCase() : c.n + ' of ' + whose + ' pieces';
    if (c.conf === 'server') return 'The server removed ' + what;
    if (c.own) return who + ' destroyed ' + c.n + ' own pieces';
    if (!c.p) return what + (c.n === 1 ? ' was' : ' were') + ' destroyed, culprit unclear';
    return who + (c.conf === 'likely' ? ' probably destroyed ' : ' destroyed ') + what;
  };
  GL.sure = c => {
    if (c.kind === 'built') return '';
    if (c.kind === 'chests') return c.shares ? 'Also stores items here, so probably shared' : 'Seen by the server. Friends may share chests';
    if (c.own) return 'Own pieces, probably rebuilding';
    if (c.conf === 'likely' && c.confirmed) return 'Likely. ' + c.confirmed + ' of ' + c.n + ' confirmed';
    if (c.conf === 'unclear') return 'Unclear. Nearby: ' + c.near.map(name).join(', ');
    return c.conf[0].toUpperCase() + c.conf.slice(1);
  };
  GL.explain = c => c.kind === 'chests' ? (c.shares ? 'This player also puts items in the same chest.' : 'Taking items is not proof of theft. Ask before you ban.')
    : c.kind === 'built' ? '' : c.conf === 'likely' && c.confirmed ? 'For ' + c.confirmed + ' pieces the server saw the hit. For the rest, this was the only player nearby.' : CONF[c.conf];
  GL.when = c => (D.NOW - c.first > 22 * H ? day(c.first) + ', ' : '') + hm(c.first) + (hm(c.first) === hm(c.last) ? '' : ' to ' + hm(c.last));

  /* ---------- tracks ---------- */
  const posAt = (id, t) => {
    let last = null;
    for (const seg of D.tracks[id]) {
      if (!seg.length || seg[0].t > t) continue;
      let lo = 0, hi = seg.length - 1;
      while (lo < hi) { const m = (lo + hi + 1) >> 1; if (seg[m].t <= t) lo = m; else hi = m - 1; }
      if (!last || seg[lo].t > last.t) last = seg[lo];
    }
    return last && last.t >= S.from ? { x: last.x, z: last.z, online: t - last.t < 20000 } : null;
  };
  /** Time spans in which a player was inside the circle. */
  GL.spans = (id, a) => {
    const out = [];
    for (const seg of D.tracks[id]) {
      let cur = null;
      for (const p of seg) {
        const dist = Math.hypot(p.x - a.x, p.z - a.z);
        if (p.t < S.start || p.t > S.end || dist > S.radius) { cur = null; continue; }
        if (!cur) out.push(cur = { a: p.t, b: p.t, d: dist });
        cur.b = p.t; cur.d = Math.min(cur.d, dist);
      }
    }
    return out;
  };
  GL.visits = a => D.players.map(p => {
    const sp = GL.spans(p.id, a), inside = o => Math.hypot(o.x - a.x, o.z - a.z) <= S.radius && o.t >= S.start && o.t <= S.end;
    const ev = D.events.filter(e => e.p === p.id && inside(e)), us = D.uses.filter(u => u.p === p.id && u.b !== p.id && inside(u));
    return {
      p, spans: sp, first: sp.length && sp[0].a, last: sp.length && sp[sp.length - 1].b, total: sp.reduce((n, s) => n + s.b - s.a, 0),
      closest: sp.length ? Math.round(Math.min(...sp.map(s => s.d))) : 0, uses: us,
      destroyed: ev.filter(e => e.type === 'D').length, confirmed: ev.filter(e => e.conf === 'confirmed').length, built: ev.filter(e => e.type === 'B').length
    };
  }).filter(v => v.spans.length || v.destroyed || v.built || v.uses.length)
    .sort((a, b) => b.destroyed + b.uses.length - a.destroyed - a.uses.length || b.total - a.total);
  GL.unclearAt = a => D.events.filter(e => e.type === 'D' && e.conf === 'unclear' && e.t >= S.start && e.t <= S.end && Math.hypot(e.x - a.x, e.z - a.z) <= S.radius).length;
  GL.did = v => {
    const l = [];
    if (v.destroyed) l.push('destroyed ' + v.destroyed + (v.confirmed === v.destroyed ? '' : v.confirmed ? ' (' + v.confirmed + ' confirmed)' : ' (likely)'));
    if (v.built) l.push('built ' + v.built);
    const em = v.uses.filter(u => u.emptied).length, br = v.uses.filter(u => u.broken).length, tk = v.uses.length - em - br;
    if (em) l.push('emptied ' + plural(em, 'chest'));
    if (br) l.push('broke ' + plural(br, 'chest'));
    if (tk) l.push('took from ' + plural(tk, 'chest'));
    const s = l.join(', ');
    return s ? s[0].toUpperCase() + s.slice(1) : 'Did nothing that is recorded';
  };

  function reportText() {
    const a = S.area || S.sel && GL.find(S.sel), at = { x: a.x, z: a.z };
    let s = 'GRIEF LOG REPORT\nWorld: ' + D.world + '\nPlace: X ' + Math.round(at.x) + ', Z ' + Math.round(at.z) + ' (within ' + S.radius + ' m)\nTime: ' + day(S.start) + ' ' + hms(S.start) + ' to ' + day(S.end) + ' ' + hms(S.end) + '\n\nPLAYERS\n';
    for (const v of GL.visits(at)) s += v.p.name + ' (' + v.p.platform + ')\n  ' + (v.spans.length ? hm(v.first) + ' to ' + hm(v.last) + ', ' + dur(v.total) + ' in total' : 'Not seen inside the circle') + '\n  ' + GL.did(v) + '\n';
    const un = GL.unclearAt(at);
    if (un) s += '\n' + un + ' more pieces were destroyed here, culprit unclear.\n';
    return s;
  }

  /* ---------- actions, called from data-do="name:argument" ---------- */
  const A = GL.actions = {
    range: h => { S.preset = +h; load(D.NOW - h * H, D.NOW); },
    load: () => { S.preset = 0; load(S.pick.from, S.pick.to); },
    picker: () => { S.picker = !S.picker; S.pick = { from: S.from, to: S.to }; change(); },
    step: a => {
      const [f, d] = a.split(','), p = S.pick;
      p[f] = Math.min(D.NOW, p[f] + d * M);
      if (p.from >= p.to) { if (f === 'from') p.to = Math.min(D.NOW, p.from + 10 * M); if (p.from >= p.to) p.from = p.to - 10 * M; }
      change();
    },
    now: () => { S.pick.to = D.NOW; change(); },
    play: () => {
      S.playing = !S.playing;
      if (S.playing && S.play >= S.end) S.play = S.start;
      change();
    },
    speed: () => { const l = [10, 60, 300]; S.speed = l[(l.indexOf(S.speed) + 1) % l.length]; change(); },
    jump: d => {
      const list = GL.cases().slice().sort((a, b) => a.last - b.last);
      const c = d > 0 ? list.find(q => q.last > S.play + 500) : list.reverse().find(q => q.last < S.play - 500);
      if (c) A.select(c.id); else toast(d > 0 ? 'That was the last event' : 'That was the first event');
    },
    select: id => {
      const c = GL.find(id);
      if (!c) return;
      S.sel = id; S.ev = null; S.area = null; S.playing = false; S.play = Math.min(S.end, c.last);
      map.focus(c.x, c.z); change();
    },
    back: () => { S.sel = null; S.ev = null; S.area = null; change(); },
    event: i => { const e = D.events[i]; S.ev = +i; S.play = e.t; S.playing = false; map.focus(e.x, e.z); change(); },
    chest: i => { const u = D.uses[i]; S.play = u.t; S.playing = false; map.focus(u.x, u.z); change(); },
    here: () => { const c = GL.find(S.sel); A.place(c.x, c.z); },
    place: (x, z) => { S.area = { x, z }; S.playing = false; map.reveal(x, z); change(); },
    radius: d => { S.radius = Math.max(20, Math.min(200, S.radius + +d)); change(); },
    vis: id => { S.vis[id] = !S.vis[id]; change(); },
    only: id => { D.players.forEach(p => S.vis[p.id] = p.id === +id); change(); },
    everyone: () => { D.players.forEach(p => S.vis[p.id] = true); change(); },
    show: k => { S.show[k] = !S.show[k]; change(); },
    zoom: d => { if (d === 'fit') map.fit(); else map.zoom(d === 'in' ? 1 / 1.6 : 1.6); tick(); },
    trim: () => { S.start = S.from; S.end = S.to; change(); },
    copy: () => {
      const text = reportText(), done = () => toast('Report copied');
      const old = () => { const a = document.createElement('textarea'); a.value = text; document.body.append(a); a.select(); document.execCommand('copy'); a.remove(); done(); };
      if (navigator.clipboard) navigator.clipboard.writeText(text).then(done, old); else old();
    },
    close: () => { $('.window').hidden = true; $('.closed').hidden = false; S.playing = false; },
    reopen: () => { $('.window').hidden = false; $('.closed').hidden = true; change(); }
  };
  function load(from, to) {
    S.loading = true; S.picker = false; S.playing = false; S.sel = S.ev = S.area = null; if (GL.onReset) GL.onReset(); change();
    setTimeout(() => {
      // Something may have been clicked while loading.
      if (GL.onReset) GL.onReset();
      Object.assign(S, { sel: null, ev: null, area: null, loading: false, from, to, start: from, end: to, play: to });
      casesCache = null; map.fit(); if (GL.onLoad) GL.onLoad(); change();
    }, 350);
  }
  let toastTimer;
  const toast = GL.toast = t => { const el = $('.toast'); el.textContent = t; el.hidden = false; clearTimeout(toastTimer); toastTimer = setTimeout(() => el.hidden = true, 2200); };

  /* ---------- small pieces of HTML ---------- */
  const btn = (act, text, cls, extra) => `<button class="btn ${cls || ''}" data-do="${act}" ${extra || ''}>${text}</button>`;
  const check = (act, on, text, col) => `<button class="check" role="checkbox" aria-checked="${!!on}" data-do="${act}"><i style="--c:${col || 'var(--text)'}"></i><span>${text}</span></button>`;
  const dot = id => `<i class="dot" style="background:${color(id)}"></i>`;
  const KIND = { destroyed: 'cross', built: 'square', chests: 'diamond' };
  const mark = c => `<i class="mark ${KIND[c.kind]} ${c.look && c.kind === 'chests' ? 'bad' : ''}"></i>`;
  const row = c => `<button class="row ${S.sel === c.id ? 'on' : ''}" data-t="${c.first}" data-do="select:${c.id}">${mark(c)}<span class="grow"><b>${esc(GL.title(c))}</b><small>${esc(GL.sure(c))}</small></span><time>${GL.when(c).replace(/ to .*/, '')}</time></button>`;
  const presetName = () => S.preset ? { 1: 'Last hour', 6: 'Last 6 hours', 24: 'Last 24 hours', 168: 'Last 7 days' }[S.preset] : day(S.from) + ' ' + hm(S.from) + ' to ' + (day(S.to) === day(S.from) ? '' : day(S.to) + ' ') + hm(S.to);
  const presets = cls => [[1, 'Last hour'], [6, 'Last 6 hours'], [24, 'Last 24 hours'], [168, 'Last 7 days']].map(p => btn('range:' + p[0], p[1], (cls || '') + (S.preset === p[0] ? ' on' : ''))).join('');
  const visitRow = v => `<div class="visit">${dot(v.p.id)}<div class="grow"><b>${esc(v.p.name)}</b><span class="${v.destroyed || v.uses.some(u => u.emptied || u.broken) ? 'bad' : ''}">${GL.did(v)}</span>
    <small>${v.spans.length ? 'Here ' + hm(v.first) + ' to ' + hm(v.last) + ', ' + dur(v.total) + ' in total' : 'Not seen inside the circle'}</small><small>${v.p.platform}</small></div></div>`;
  const placeBody = () => {
    const l = GL.visits(S.area), un = GL.unclearAt(S.area);
    return (un ? `<p class="note">${plural(un, 'piece')} destroyed here with an unclear culprit. Compare the times below.</p>` : '') + (l.length ? l.map(visitRow).join('') : '<p class="empty">Nobody was recorded here. Try a bigger circle or a longer time.</p>');
  };
  const radius = () => `<div class="radius"><span>Circle</span>${btn('radius:-20', '−', 'sq', 'aria-label="Smaller circle"')}<b>${S.radius} m</b>${btn('radius:20', '+', 'sq', 'aria-label="Bigger circle"')}</div>`;
  const pieces = c => c.kind === 'chests'
    ? c.uses.map(u => `<button class="row sub" data-t="${u.t}" data-do="chest:${D.uses.indexOf(u)}"><i class="mark diamond ${u.emptied || u.broken ? 'bad' : ''}"></i><span class="grow"><b>${esc(name(u.b))}'s ${u.kind.toLowerCase()}</b><small>${u.broken ? 'Broken, held ' : u.emptied ? 'Emptied, took ' : 'Took '}${items(u.items)}</small></span><time>${hm(u.t)}</time></button>`).join('')
    : c.events.map(e => `<button class="row sub ${S.ev === e.i ? 'on' : ''}" data-t="${e.t}" data-do="event:${e.i}"><i class="mark ${e.type === 'D' ? 'cross' : 'square'}"></i><span class="grow"><b>${e.piece}</b>${e.conf ? `<small>${e.conf[0].toUpperCase() + e.conf.slice(1)}</small>` : ''}</span><time>${hms(e.t)}</time></button>`).join('');
  const empty = () => S.loading ? '<p class="empty">Loading events from the server...</p>'
    : GL.cases('all').length ? '<p class="empty">Everything is hidden by your filters.</p>' + btn('everyone', 'Show all players')
      : '<p class="empty">Nothing was recorded in this time.</p>' + btn('range:168', 'Load the last 7 days');
  Object.assign(GL, { $, esc, hm, hms, day, dur, plural, player, name, color, items, sum, btn, check, dot, mark, row, presets, presetName, visitRow, placeBody, radius, pieces, empty, posAt, H, M });

  /* ---------- world map picture ---------- */
  const WORLD = { x: 1240, z: -820, size: 5200, px: 1200 };
  function paintWorld() {
    const n = WORLD.px, c = document.createElement('canvas'); c.width = c.height = n;
    const hash = (x, y) => { const s = Math.sin(x * 127.1 + y * 311.7) * 43758.5453; return s - Math.floor(s); };
    const noise = (x, y) => { const a = Math.floor(x), b = Math.floor(y), u = x - a, v = y - b, f = t => t * t * (3 - 2 * t), fu = f(u), fv = f(v); return (hash(a, b) * (1 - fu) + hash(a + 1, b) * fu) * (1 - fv) + (hash(a, b + 1) * (1 - fu) + hash(a + 1, b + 1) * fu) * fv; };
    const fbm = (x, y) => noise(x, y) * .55 + noise(x * 2.1 + 9, y * 2.1) * .28 + noise(x * 4.3, y * 4.3 + 5) * .17;
    const h = new Float32Array(n * n), b = new Float32Array(n * n);
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) {
      const x = WORLD.x + (i / n - .5) * WORLD.size, z = WORLD.z + (.5 - j / n) * WORLD.size, r = Math.hypot((x - 1200) / 760, (z + 790) / 560);
      let v = fbm(x / 520 + 40, z / 520 + 40) - .47 + Math.max(0, .3 - r * .24);
      v -= Math.max(0, .55 - Math.hypot(x - 1640, z + 1130) / 330);
      h[j * n + i] = v; b[j * n + i] = fbm(x / 700 + 90, z / 700 + 12);
    }
    const g = c.getContext('2d'), im = g.createImageData(n, n), mix = (a, q, k) => a.map((v, i) => v + (q[i] - v) * k);
    for (let j = 0; j < n; j++) for (let i = 0; i < n; i++) {
      const k = j * n + i, v = h[k]; let col;
      if (v < 0) col = mix([51, 73, 90], [28, 42, 55], Math.min(1, -v * 6));
      else {
        const s = v - h[Math.max(0, j - 1) * n + Math.max(0, i - 1)], q = b[k];
        col = v > .34 ? [168, 176, 184] : q > .56 ? [70, 96, 74] : q < .36 ? [107, 93, 76] : [104, 126, 82];
        const l = Math.max(.72, Math.min(1.18, .95 + s * 14)); col = col.map(w => w * l);
      }
      im.data.set([col[0], col[1], col[2], 255], k * 4);
    }
    g.putImageData(im, 0, 0);
    return c;
  }

  /* ---------- map ---------- */
  const map = GL.map = {
    x: 1240, z: -820, mpp: 1.4, pad: { l: 0, t: 0, r: 0, b: 0 }, w: 1, h: 1, badges: [], onClick: null, follow: 0,
    mount(el) {
      this.el = el; el.classList.add('map');
      el.innerHTML = '<canvas aria-label="Map"></canvas>';
      this.c = $('canvas', el); this.g = this.c.getContext('2d'); this.world = paintWorld();
      drag(this.c, {
        start: () => ({ x: this.x, z: this.z }),
        move: (p, s) => { this.x = s.from.x - s.dx * this.mpp; this.z = s.from.z + s.dy * this.mpp; this.clamp(); this.follow = 0; this.draw(); },
        click: p => { if (this.onClick) this.onClick({ ...this.toWorld(p.x, p.y), sx: p.x, sy: p.y, hit: this.hit(p.x, p.y) }); }
      });
      this.c.addEventListener('wheel', e => { if (GL.leftOnly) return; e.preventDefault();
        const p = this.mouse(e), a = this.toWorld(p.x, p.y); this.zoom(e.deltaY > 0 ? 1.15 : 1 / 1.15);
        const b = this.toWorld(p.x, p.y); this.x += a.x - b.x; this.z += a.z - b.z; this.clamp(); this.draw();
      }, { passive: false });
      this.c.addEventListener('contextmenu', e => { e.preventDefault(); const p = this.mouse(e); if (this.onRight) this.onRight(this.toWorld(p.x, p.y)); });
    },
    mouse(e) { const r = this.c.getBoundingClientRect(); return { x: (e.clientX - r.left) / GL.scale, y: (e.clientY - r.top) / GL.scale }; },
    cx() { return (this.pad.l + this.w - this.pad.r) / 2; },
    cy() { return (this.pad.t + this.h - this.pad.b) / 2; },
    sx(x) { return this.cx() + (x - this.x) / this.mpp; },
    sy(z) { return this.cy() - (z - this.z) / this.mpp; },
    toWorld(sx, sy) { return { x: this.x + (sx - this.cx()) * this.mpp, z: this.z - (sy - this.cy()) * this.mpp }; },
    clamp() { const r = 1500; this.x = Math.max(WORLD.x - r, Math.min(WORLD.x + r, this.x)); this.z = Math.max(WORLD.z - r, Math.min(WORLD.z + r, this.z)); },
    zoom(k) { this.mpp = Math.max(.06, Math.min(3, this.mpp * k)); this.draw(); },
    focus(x, z) { this.x = x; this.z = z; this.mpp = Math.min(this.mpp, .3); },
    reveal(x, z) {
      const a = this.sx(x), b = this.sy(z), m = 70, p = this.pad;
      if (a < p.l + m || a > this.w - p.r - m || b < p.t + m || b > this.h - p.b - m) { this.x = x; this.z = z; }
      const need = S.radius * 2.6 / Math.max(80, Math.min(this.w - p.l - p.r, this.h - p.t - p.b));
      if (this.mpp < need) { this.mpp = need; this.x = x; this.z = z; }
    },
    fit() {
      if (!this.el) return;
      this.size();
      let a = 1e9, b = -1e9, c = 1e9, d = -1e9;
      const inc = p => { if (p.t < S.from || p.t > S.to) return; a = Math.min(a, p.x); b = Math.max(b, p.x); c = Math.min(c, p.z); d = Math.max(d, p.z); };
      D.players.forEach(p => S.vis[p.id] && D.tracks[p.id].forEach(s => s.forEach(inc)));
      D.events.forEach(inc);
      if (a > b) { a = 900; b = 1600; c = -1100; d = -500; }
      this.x = (a + b) / 2; this.z = (c + d) / 2;
      this.mpp = Math.min(3, Math.max((b - a) / Math.max(50, this.w - this.pad.l - this.pad.r), (d - c) / Math.max(50, this.h - this.pad.t - this.pad.b)) * 1.18);
    },
    size() {
      this.w = this.el.clientWidth || 1; this.h = this.el.clientHeight || 1;
      const k = GL.scale * (window.devicePixelRatio || 1), w = Math.round(this.w * k), h = Math.round(this.h * k);
      if (this.c.width !== w || this.c.height !== h) { this.c.width = w; this.c.height = h; }
      this.k = k;
    },
    hit(px, py) {
      let best = 24, found = null;
      for (const b of this.badges) { const d = Math.hypot(b.x - px, b.y - py); if (d < best) { best = d; found = { c: b.c }; } }
      if (found || this.mpp > .55) return found;
      best = 16;
      for (const c of GL.cases()) for (const e of c.events.concat(c.uses)) {
        if (e.t > S.play) continue;
        const d = Math.hypot(this.sx(e.x) - px, this.sy(e.z) - py);
        if (d < best || found && d <= best && c.kind !== 'built') { best = d; found = { c, e }; }
      }
      return found;
    },
    draw() {
      if (!this.el || !this.el.clientWidth) return;
      this.size();
      const g = this.g, w = this.w, h = this.h;
      g.setTransform(this.k, 0, 0, this.k, 0, 0);
      g.fillStyle = '#1C2A37'; g.fillRect(0, 0, w, h);
      const s = WORLD.size / this.mpp; g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
      g.drawImage(this.world, this.sx(WORLD.x) - s / 2, this.sy(WORLD.z) - s / 2, s, s);
      g.lineJoin = g.lineCap = 'round';
      const trail = (id, a, b, passes) => {
        g.beginPath();
        for (const seg of D.tracks[id]) { let pen = false; for (const p of seg) { if (p.t < a || p.t > b) continue; const x = this.sx(p.x), y = this.sy(p.z); pen ? g.lineTo(x, y) : g.moveTo(x, y); pen = true; } }
        for (const [lw, col, al] of passes) { g.lineWidth = lw; g.strokeStyle = col; g.globalAlpha = al; g.stroke(); }
        g.globalAlpha = 1;
      };
      for (const p of D.players) if (S.vis[p.id]) { trail(p.id, S.play, S.end, [[1.3, p.color, .5]]); trail(p.id, S.start, S.play, [[5, '#14181C', .9], [2.6, p.color, 1]]); }
      const cases = GL.cases(), close = this.mpp <= .55;
      this.badges = [];
      if (close) for (const kind of ['built', 'destroyed', 'chests']) for (const c of cases) if (c.kind === kind) for (const e of c.events.concat(c.uses)) {
        if (e.t < S.start || e.t > S.play) continue;
        const x = this.sx(e.x), y = this.sy(e.z), r = Math.max(4, Math.min(9, .8 / this.mpp));
        if (kind === 'built') { g.fillStyle = '#14181C'; g.fillRect(x - r, y - r, 2 * r, 2 * r); g.fillStyle = '#63C98B'; g.fillRect(x - r + 1.5, y - r + 1.5, 2 * r - 3, 2 * r - 3); }
        else if (kind === 'destroyed') for (const [lw, col] of [[r * .95 + 2, '#14181C'], [r * .5 + 1, '#F0625A']]) { g.lineWidth = lw; g.strokeStyle = col; g.beginPath(); g.moveTo(x - r, y - r); g.lineTo(x + r, y + r); g.moveTo(x + r, y - r); g.lineTo(x - r, y + r); g.stroke(); }
        else diamond(g, x, y, 11, e.emptied || e.broken);
        if (S.ev === e.i && kind !== 'chests') { g.strokeStyle = '#fff'; g.lineWidth = 3; g.beginPath(); g.arc(x, y, 16, 0, 7); g.stroke(); }
      }
      if (S.area) {
        const r = S.radius / this.mpp, x = this.sx(S.area.x), y = this.sy(S.area.z);
        g.fillStyle = 'rgba(255,255,255,.10)'; g.beginPath(); g.arc(x, y, r, 0, 7); g.fill();
        g.strokeStyle = '#14181C'; g.lineWidth = 5; g.stroke(); g.strokeStyle = '#fff'; g.lineWidth = 2.5; g.stroke();
      }
      g.textAlign = 'center'; g.textBaseline = 'middle';
      const names = [];
      for (const p of D.players) {
        const q = S.vis[p.id] && this.pos(p.id); if (!q) continue;
        const x = this.sx(q.x), y = this.sy(q.z);
        if (x < 0 || y < 0 || x > w || y > h) continue;
        for (const [r, col] of [[10, '#14181C'], [8.5, '#fff'], [6.5, p.color]]) { g.fillStyle = col; g.beginPath(); g.arc(x, y, r, 0, 7); g.fill(); }
        names.push([p, x, y, q.online]);
      }
      g.font = '700 15px Arial, sans-serif';
      for (const [p, x, y, online] of names) {
        const t = p.name.split(' ')[0] + (online ? '' : ' (offline)'), tw = g.measureText(t).width + 14, bx = Math.max(2, Math.min(w - tw - 2, x - tw / 2));
        g.fillStyle = 'rgba(20,23,28,.9)'; g.fillRect(bx, y - 37, tw, 23); g.fillStyle = '#fff'; g.fillText(t, bx + tw / 2, y - 25);
      }
      // Far out, each case is one numbered badge that is easy to click. Badges that would overlap move aside.
      if (!close) for (const c of cases.filter(c => c.kind !== 'built').sort((a, b) => b.look - a.look || b.n - a.n)) {
        if (c.first > S.play) continue;
        let x = this.sx(c.x), y = this.sy(c.z);
        for (let i = 0; i < 6; i++) { const o = this.badges.find(b => Math.hypot(b.x - x, b.y - y) < 36); if (!o) break; x = o.x + 37; y = o.y; }
        this.badges.push({ x, y, c });
        const R = c.look ? 17 : 13;
        if (c.kind === 'chests') { diamond(g, x, y, R + 4, c.look); }
        else { g.fillStyle = '#14181C'; g.beginPath(); g.arc(x, y, R + 2.5, 0, 7); g.fill(); g.fillStyle = c.look ? '#F0625A' : '#A3ADB8'; g.beginPath(); g.arc(x, y, R, 0, 7); g.fill(); }
        g.fillStyle = '#14181C'; g.font = '700 15px Arial, sans-serif'; g.fillText(c.n, x, y + 1);
        if (S.sel === c.id) { g.strokeStyle = '#fff'; g.lineWidth = 3; g.beginPath(); g.arc(x, y, R + 7, 0, 7); g.stroke(); }
      }
      const steps = [1000, 500, 200, 100, 50, 20, 10, 5], m = steps.find(v => v / this.mpp <= 130) || 5, bw = m / this.mpp, bx = this.pad.l + 14, by = h - this.pad.b - 14;
      g.fillStyle = 'rgba(20,23,28,.85)'; g.fillRect(bx - 6, by - 26, Math.max(bw, 48) + 12, 34);
      g.fillStyle = '#fff'; g.fillRect(bx, by, bw, 2); g.fillRect(bx, by - 5, 2, 5); g.fillRect(bx + bw - 2, by - 5, 2, 5); g.textAlign = 'left'; g.font = '14px Arial, sans-serif'; g.fillText(m + ' m', bx, by - 14);
    },
    pos(id) { return posAt(id, S.play); }
  };
  function diamond(g, x, y, r, bad) {
    for (const [q, col] of [[r + 2.5, '#14181C'], [r, '#F4F6F8'], ...(bad ? [[r - 3.5, '#F0625A']] : [])]) { g.fillStyle = col; g.beginPath(); g.moveTo(x, y - q); g.lineTo(x + q, y); g.lineTo(x, y + q); g.lineTo(x - q, y); g.fill(); }
  }

  /** Left button only. A press that moves less than 6 px is a click. */
  function drag(el, o) {
    el.addEventListener('pointerdown', e => {
      if (e.button !== 0) return;
      const r = el.getBoundingClientRect(), k = GL.scale, p = q => ({ x: (q.clientX - r.left) / k, y: (q.clientY - r.top) / k });
      const a = p(e), s = { from: o.start && o.start(a), dx: 0, dy: 0 }; let moved = false;
      el.setPointerCapture(e.pointerId);
      const mv = q => { const b = p(q); s.dx = b.x - a.x; s.dy = b.y - a.y; if (!moved && Math.hypot(s.dx, s.dy) < 6) return; moved = true; o.move && o.move(b, s); };
      const up = q => { el.removeEventListener('pointermove', mv); el.removeEventListener('pointerup', up); el.removeEventListener('pointercancel', up); if (!moved && q.type === 'pointerup' && o.click) o.click(a); if (o.end) o.end(); };
      el.addEventListener('pointermove', mv); el.addEventListener('pointerup', up); el.addEventListener('pointercancel', up);
    });
  }
  GL.drag = drag;

  /* ---------- timeline ---------- */
  GL.timeline = el => {
    el.classList.add('tl');
    el.innerHTML = '<div class="tl-ctl"></div><div class="tl-main"><canvas aria-label="Timeline"></canvas><div class="tl-lab"><span></span><b></b><span></span></div></div>';
    const c = $('canvas', el), g = c.getContext('2d'), [la, mid, lb] = el.querySelectorAll('.tl-lab > *');
    const dom = () => S.tl === 'case' ? [S.start, S.end] : [S.from, S.to];
    const W = () => c.clientWidth, X = t => { const [a, b] = dom(); return 12 + (t - a) / (b - a) * (W() - 24); }, T = x => { const [a, b] = dom(); return a + Math.max(0, Math.min(1, (x - 12) / (W() - 24))) * (b - a); };
    let grab;
    const move = x => {
      const t = T(x), gap = (S.to - S.from) / 200;
      if (grab === 'start') S.start = Math.min(t, S.end - gap); else if (grab === 'end') S.end = Math.max(t, S.start + gap); else S.play = t;
      S.play = Math.max(S.start, Math.min(S.end, S.play)); S.playing = false; tick();
    };
    drag(c, {
      start: p => { const a = Math.abs(p.x - X(S.start)), b = Math.abs(p.x - X(S.end)); grab = S.tl !== 'case' && p.y > 16 && Math.min(a, b) < 16 ? (a < b ? 'start' : 'end') : 'play'; return p; },
      move: p => move(p.x), click: p => { if (grab === 'play') move(p.x); }, end: () => change()
    });
    GL.on('change', () => {
      $('.tl-ctl', el).innerHTML = btn('play', S.playing ? 'Pause' : 'Play', 'wide') + btn('speed', 'Speed ' + S.speed + 'x', 'wide', 'title="Change the speed"') + (S.tl === 'case' ? '' : btn('jump:-1', 'Previous') + btn('jump:1', 'Next'));
    });
    GL.on('tick', () => {
      if (!c.clientWidth) return;
      const k = GL.scale * (window.devicePixelRatio || 1), w = W(), h = c.clientHeight, css = getComputedStyle(el);
      c.width = Math.round(w * k); c.height = Math.round(h * k); g.setTransform(k, 0, 0, k, 0, 0);
      const y = 16, bh = h - y - 2, a = X(S.start), b = X(S.end);
      g.fillStyle = css.getPropertyValue('--field'); g.fillRect(12, y, w - 24, bh); g.fillStyle = css.getPropertyValue('--raise'); g.fillRect(a, y, b - a, bh);
      const [d0, d1] = dom();
      for (const q of GL.cases('all')) {
        if (!visible(q) || q.last < d0 || q.first > d1) continue;
        const x = X(Math.max(d0, q.first)), x2 = X(Math.min(d1, q.last)), lane = q.kind === 'built' ? 1 : 0;
        g.globalAlpha = q.last < S.start || q.first > S.end ? .3 : 1;
        g.fillStyle = q.kind === 'built' ? '#63C98B' : q.kind === 'chests' ? '#F4F6F8' : '#F0625A';
        g.fillRect(x, y + 3 + lane * (bh / 2), Math.max(4, x2 - x), q.kind === 'chests' ? 5 : bh / 2 - 6);
      }
      g.globalAlpha = 1;
      if (S.tl !== 'case') for (const x of [a, b]) { g.fillStyle = '#fff'; g.fillRect(x - 6, y - 2, 12, bh + 4); g.fillStyle = '#333'; g.fillRect(x - 1, y + bh / 2 - 7, 2, 14); }
      const p = X(S.play), ac = css.getPropertyValue('--accent'); g.fillStyle = ac; g.fillRect(p - 1.5, 6, 3, h - 6); g.fillRect(p - 9, 0, 18, 14);
      const st = t => (D.NOW - S.from > 22 * H ? day(t) + ' ' : '') + hm(t);
      la.textContent = st(S.start); mid.textContent = hms(S.play); lb.textContent = st(S.end);
    });
  };

  /* ---------- lists with buttons and a scrollbar that can be dragged ---------- */
  GL.scroller = el => {
    el.classList.add('sc');
    el.innerHTML = `<div class="sc-body"></div><div class="sc-bar"><button aria-label="Scroll up"><i class="up"></i></button><div class="sc-track"><div class="sc-thumb"></div></div><button aria-label="Scroll down"><i class="down"></i></button></div>`;
    const body = $('.sc-body', el), bar = $('.sc-bar', el), track = $('.sc-track', el), th = $('.sc-thumb', el), [up, down] = bar.querySelectorAll('button');
    const upd = () => {
      const over = body.scrollHeight - body.clientHeight; el.classList.toggle('has', over > 1);
      const t = track.clientHeight, h = Math.max(44, t * body.clientHeight / body.scrollHeight);
      th.style.height = h + 'px'; th.style.top = (over > 0 ? body.scrollTop / over * (t - h) : 0) + 'px';
    };
    up.onclick = () => { body.scrollTop -= body.clientHeight * .8; upd(); }; down.onclick = () => { body.scrollTop += body.clientHeight * .8; upd(); };
    drag(track, {
      start: () => body.scrollTop,
      move: (p, s) => { body.scrollTop = s.from + s.dy / (track.clientHeight - th.clientHeight) * (body.scrollHeight - body.clientHeight); },
      click: p => { body.scrollTop += (p.y < th.offsetTop ? -1 : 1) * body.clientHeight * .8; }
    });
    body.addEventListener('scroll', upd);
    body.addEventListener('wheel', e => { if (GL.leftOnly) e.preventDefault(); }, { passive: false });
    let key;
    return (html, k) => { const top = k === key ? body.scrollTop : 0; key = k; body.innerHTML = html; body.scrollTop = top; upd(); };
  };

  /* ---------- time picker without typing ---------- */
  const pickerHtml = () => {
    const f = (k, l) => `<div class="pick-row"><b>${l}</b>${btn(`step:${k},-1440`, '− day')}${btn(`step:${k},-60`, '− 1 h')}${btn(`step:${k},-10`, '− 10 min')}<output>${day(S.pick[k])}<strong>${hm(S.pick[k])}</strong></output>${btn(`step:${k},10`, '+ 10 min')}${btn(`step:${k},60`, '+ 1 h')}${btn(`step:${k},1440`, '+ day')}</div>`;
    return `<div class="sheet" role="dialog" aria-label="Choose a time"><header><h2>Which time do you want to see?</h2>${btn('picker', 'Cancel')}</header><div class="quick">${presets('big')}</div><h3>Or set an exact time</h3>${f('from', 'From')}${f('to', 'To')}<footer>${btn('now', 'Set To to now')}${btn('load', 'Load this time', 'primary')}</footer></div>`;
  };

  /* ---------- page around the game ---------- */
  const PAGES = [['1-side-tabs', 'Side tabs'], ['4-guided', 'Guided'], ['5-player-lanes', 'Player lanes']];
  // The combined window: opened from grieflog.html, with a switch between three of the views.
  const app = GL.app = new URLSearchParams(location.search).has('app');
  const VIEWS = [['1-side-tabs', 'Side tabs'], ['4-guided', 'Guided'], ['5-player-lanes', 'Player lanes']];
  const isDeck = () => localStorage.getItem('gl-size') !== 'desktop';
  let title = '';
  /** View switch (in the combined window) and Close. */
  GL.end = () => (app ? `<span class="views" role="group" aria-label="View">${VIEWS.filter(v => v[1] !== 'Player lanes' || !isDeck()).map(v => btn('view:' + v[0], v[1], v[1] === title ? 'on' : '')).join('')}</span>` : '') + btn('close', 'Close');
  A.view = f => {
    if (f === (PAGES.find(p => p[1] === title) || [])[0]) return;
    const st = { preset: S.preset, from: S.from, to: S.to, play: S.play, sel: S.sel, area: S.area, radius: S.radius, vis: GL.keepVis || S.vis, show: S.show };
    location.href = f + '.html?app=1#' + encodeURIComponent(JSON.stringify(st));
  };
  function restore() {
    let st; try { st = JSON.parse(decodeURIComponent(location.hash.slice(1))); } catch (e) { return; }
    const { sel, area, play } = st; delete st.sel; delete st.area;
    Object.assign(S, st, { start: st.from, end: st.to });
    casesCache = null; map.fit(); change();
    if (GL.onRestore) GL.onRestore(sel && GL.find(sel), area);
    else if (area) A.place(area.x, area.z); else if (sel && GL.find(sel)) A.select(sel);
    if (!sel || area) { S.play = Math.max(S.start, Math.min(S.end, play)); change(); }
  }

  GL.chooser = () => {
    const pic = (c, n) => `<span class="pic ${c}" aria-hidden="true">${n}</span>`;
    const one = (f, name, text, p, off) => `<button class="choice" data-do="view:${f}" ${off ? 'disabled style="opacity:.5;cursor:default"' : ''}>${p}<b>${name}</b><span>${text}</span></button>`;
    GL.boot({
      title: 'Choose a view', chooser: true, html: '<div class="console">&gt; grieflog</div><div class="chooser"></div>',
      setup() {
        A.view = f => { if (f === '5-player-lanes') localStorage.setItem('gl-size', 'desktop'); location.href = f + '.html?app=1'; };
        GL.on('change', () => {
          $('.chooser').innerHTML = `<header><h2>Which view do you want?</h2>${btn('close', 'Close')}</header><div class="choices">`
            + one('1-side-tabs', 'Side tabs', 'Map and event list next to each other.', pic('p1', '<i class="m"></i><i></i><i class="w"></i>'))
            + one('4-guided', 'Guided', 'Answer a few questions and get to the right event. Good if you are new to this.', pic('p4', '<i class="w a"></i><i></i><i></i><i></i><i></i>'))
            + one('5-player-lanes', 'Player lanes', isDeck() ? 'PC only. It needs a scroll wheel and right-click.' : 'Everything on one screen, with a timeline for each player. PC only.', pic('p5', '<i class="m"></i><i></i><i class="w l1"></i><i class="w l2"></i><i class="w l3"></i><i class="w l4"></i>'), isDeck())
            + '</div><p>You can change the view at any time, with the buttons at the top.</p>';
        });
      }
    });
  };

  GL.boot = o => {
    title = o.title; GL.leftOnly = !o.pc;
    document.title = o.title + ', Grief Log mockup';
    const combined = app || o.chooser;
    const links = combined ? '<a href="grieflog.html">Type grieflog again</a>' : PAGES.map((p, i) => `<a href="${p[0]}.html" ${p[1] === o.title ? 'aria-current="page"' : ''}>${p[0][0]}. ${p[1]}</a>`).join('');
    document.body.innerHTML = `<nav class="harness"><a href="index.html">All mockups</a><span class="links">${links}</span>
      <span class="opts">${o.pc ? '<span>PC only, 1920 x 1080. Scroll wheel and right-click work.</span>' : `<label>Screen <select id="size"><option value="deck">Steam Deck, 1280 x 800</option><option value="desktop">Desktop, 1920 x 1080</option></select></label>${o.chooser ? '' : '<label><input type="checkbox" id="left" checked> No scroll wheel</label>'}`}</span></nav>
      <main class="area"><div class="fitbox"><div class="game"><div class="window ${o.cls || ''}">${o.html}</div><div class="overlay" hidden></div><div class="toast" role="status" hidden></div><div class="closed" hidden><p>The Grief Log window is closed.</p>${btn('reopen', combined ? 'Type grieflog again' : 'Open it again', 'primary')}</div></div></div></main>`;
    const game = $('.game'), size = $('#size'), left = $('#left'), overlay = $('.overlay');
    if (size) size.value = isDeck() ? 'deck' : 'desktop';
    const layout = refit => {
      const d = !o.pc && size.value === 'deck', w = o.pc ? 1920 : d ? 1280 : 1600, h = o.pc ? 1080 : d ? 800 : 900, a = $('.area');
      GL.scale = Math.max(.3, Math.min((a.clientWidth - 16) / w, (a.clientHeight - 16) / h, 1.35));
      game.className = 'game ' + (d ? 'deck' : 'desktop') + (o.pc ? ' pc' : '') + (combined ? ' app' : '');
      game.style.width = w + 'px'; game.style.height = h + 'px'; game.style.transform = `scale(${GL.scale})`;
      $('.fitbox').style.width = w * GL.scale + 'px'; $('.fitbox').style.height = h * GL.scale + 'px';
      if (refit) map.fit();
      change();
    };
    if (size) size.onchange = () => { localStorage.setItem('gl-size', size.value); layout(true); };
    if (left) left.onchange = e => GL.leftOnly = e.target.checked;
    if (combined) A.reopen = () => { location.href = 'grieflog.html'; };
    addEventListener('resize', () => layout(false));
    game.addEventListener('contextmenu', e => e.preventDefault());
    game.addEventListener('click', e => {
      const b = e.target.closest('[data-do]'); if (!b || b.disabled) return;
      const s = b.dataset.do, i = s.indexOf(':'), n = i < 0 ? s : s.slice(0, i); A[n](i < 0 ? undefined : s.slice(i + 1));
      if (!b.isConnected) { const again = [...game.querySelectorAll('[data-do]')].find(q => q.dataset.do === s); if (again) again.focus({ preventScroll: true }); }
    });
    addEventListener('keydown', e => { if (e.key === 'Escape') { if (S.picker) A.picker(); else if (S.area || S.sel) (A.home || A.back)(); } });
    o.setup();
    GL.on('change', () => { overlay.hidden = !S.picker; overlay.innerHTML = S.picker ? pickerHtml() : ''; });
    GL.on('tick', () => { map.draw(); game.querySelectorAll('[data-t]').forEach(r => r.classList.toggle('future', +r.dataset.t > S.play)); });
    layout(false); map.fit(); change();
    if (app && location.hash.length > 1) restore();
    let last = 0;
    requestAnimationFrame(function step(n) {
      if (S.playing) { S.play = Math.min(S.end, S.play + (n - last) * S.speed); if (S.play >= S.end) { S.playing = false; change(); } else tick(); }
      last = n; requestAnimationFrame(step);
    });
  };
})();
