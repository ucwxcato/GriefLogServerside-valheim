// PC only. Right-click asks "who was here?", the wheel zooms the map and the lanes, hovering explains.
(function () {
  const { $, state: S, btn, map, actions: A, data: D } = GL;
  let events, detail, view = null, blocks = [], cv, tip;
  const TOP = 26, LH = 35;
  const select = A.select, back = A.back;
  A.select = id => { if (S.sel === id) return back(); const c = GL.find(id); if (view && c && (c.last < view[0] || c.first > view[1])) view = null; select(id); };
  A.whole = () => { view = null; GL.change(); };
  GL.onReset = () => { view = null; };
  const W = () => cv.clientWidth, dom = () => view || [S.from, S.to];
  const X = t => { const [a, b] = dom(); return 8 + (t - a) / (b - a) * (W() - 20); }, T = x => { const [a, b] = dom(); return a + Math.max(0, Math.min(1, (x - 8) / (W() - 20))) * (b - a); };
  const setView = (a, w) => { const full = S.to - S.from; view = w >= full ? null : [Math.max(S.from, Math.min(S.to - w, a)), 0]; if (view) view[1] = view[0] + w; };

  function lanes() {
    const w = W(), h = cv.clientHeight, k = GL.scale * (window.devicePixelRatio || 1), g = cv.getContext('2d'), css = getComputedStyle(cv); if (!w) return;
    cv.width = Math.round(w * k); cv.height = Math.round(h * k); g.setTransform(k, 0, 0, k, 0, 0);
    const [a, b] = dom(), span = b - a, v = n => css.getPropertyValue(n);
    g.font = '14px Arial, sans-serif'; g.textBaseline = 'middle'; g.textAlign = 'center';
    for (let i = 0; i < 6; i++) { g.fillStyle = v(i % 2 ? '--field' : '--panel'); g.fillRect(0, TOP + i * LH, w, LH); }
    const st = [1, 5, 10, 30, 60, 120, 360, 1440].map(m => m * GL.M).find(s => span / s <= 14) || 864e5;
    for (let t = Math.ceil(a / st) * st; t <= b; t += st) { const x = X(t); g.fillStyle = v('--line'); g.fillRect(x, 20, 1, h); g.fillStyle = v('--mute'); g.fillText(st >= 864e5 ? GL.day(t) : GL.hm(t), Math.max(22, Math.min(w - 22, x)), 11); }
    g.save(); g.beginPath(); g.rect(0, TOP, w, h); g.clip();
    blocks = [];
    D.players.forEach((p, i) => {
      const y = TOP + i * LH, al = S.vis[p.id] ? 1 : .25;
      g.fillStyle = p.color; g.globalAlpha = al * (S.area ? .35 : .6);
      for (const seg of D.tracks[p.id]) if (seg.length) { const x = X(seg[0].t); g.fillRect(x, y + 15, Math.max(2, X(seg[seg.length - 1].t) - x), 4); }
      g.globalAlpha = al * .8;
      if (S.area) for (const s of GL.spans(p.id, S.area)) g.fillRect(X(s.a), y + 2, Math.max(3, X(s.b) - X(s.a)), LH - 4);
    });
    g.globalAlpha = 1;
    for (const c of GL.cases().sort((q, r) => (r.kind === 'built') - (q.kind === 'built'))) {
      const i = c.p ? D.players.findIndex(p => p.id === c.p) : 5, chest = c.kind === 'chests', y = TOP + i * LH + (chest ? 20 : 3), bh = chest ? 12 : 16;
      const x = X(c.first), bw = Math.max(c.look ? 22 : 6, X(c.last) - x); if (x > w || x + bw < 0) continue;
      g.fillStyle = '#12161a'; g.fillRect(x - 1.5, y - 1.5, bw + 3, bh + 3);
      g.fillStyle = c.kind === 'built' ? '#63C98B' : chest ? '#F4F6F8' : c.look ? '#F0625A' : '#c98d88'; g.fillRect(x, y, bw, bh);
      if (S.sel === c.id) { g.strokeStyle = '#fff'; g.lineWidth = 2; g.strokeRect(x - 2, y - 2, bw + 4, bh + 4); }
      if (bw > 21) { g.fillStyle = '#14181c'; g.font = '700 13px Arial, sans-serif'; g.fillText(c.n, Math.max(x, 0) + (Math.min(x + bw, w) - Math.max(x, 0)) / 2, y + bh / 2 + 1); }
      blocks.push({ x, y, w: bw, h: bh, c });
    }
    g.restore();
    const px = X(S.play); if (S.play >= a && S.play <= b) { g.fillStyle = v('--accent'); g.fillRect(px - 1, 8, 2, h); g.fillRect(px - 6, 2, 12, 13); }
  }
  const at = (x, y) => { let best = 5, f = null; for (const b of blocks) { const d = Math.hypot(Math.max(b.x - x, 0, x - b.x - b.w), Math.max(b.y - y, 0, y - b.y - b.h)); if (d < best || d === best && b.c.kind !== 'built') { best = d; f = b.c; } } return f; };

  function show(e, html) {
    tip.hidden = !html; if (!html) return; tip.innerHTML = html;
    const w = $('.window').getBoundingClientRect(), x = (e.clientX - w.left) / GL.scale, y = (e.clientY - w.top) / GL.scale, W2 = w.width / GL.scale, H2 = w.height / GL.scale;
    tip.style.left = (x + 16 + tip.offsetWidth > W2 ? x - tip.offsetWidth - 12 : x + 16) + 'px'; tip.style.top = Math.min(H2 - tip.offsetHeight - 6, y + 16) + 'px';
  }
  const about = c => `<b>${GL.esc(GL.title(c))}</b>${GL.when(c)}${c.kind === 'built' ? '' : '<br>' + GL.esc(GL.sure(c))}`;

  function left() {
    const l = GL.cases().sort((a, b) => b.look - a.look || a.first - b.first);
    $('.ev .head').innerHTML = `<div class="title"><h2>Events</h2><small>${l.length}</small></div><div class="kinds">${GL.check('show:destroyed', S.show.destroyed, 'Destroyed', '#F0625A')}${GL.check('show:built', S.show.built, 'Built', '#63C98B')}${GL.check('show:chests', S.show.chests, 'Chests', '#F4F6F8')}</div>`;
    events(l.length ? l.map(GL.row).join('') : GL.empty(), 'l');
  }
  function right() {
    let head, body; const c = S.sel && GL.find(S.sel);
    if (S.area) { head = `<div class="title"><h2>Who was here?</h2>${GL.radius()}</div><small>X ${Math.round(S.area.x)}, Z ${Math.round(S.area.z)}. The lanes light up while a player was there.</small><div class="two">${btn('copy', 'Copy report', 'primary')}${btn('back', 'Close')}</div>`; body = GL.placeBody(); }
    else if (c) { head = `<h2>${GL.esc(GL.title(c))}</h2><small>${GL.when(c)}. ${GL.esc(GL.sure(c))}</small><small>${GL.explain(c)}</small><div class="two">${btn('here', 'Who was here?', 'primary')}${btn('back', 'Close')}</div>`; body = GL.pieces(c); }
    else {
      const n = (p, k) => GL.cases('all').filter(q => q.p === p.id && q.kind === k).reduce((a, q) => a + q.n, 0);
      head = '<h2>Players</h2><small>Click an event for details, or right-click the map to see who was there.</small>';
      body = D.players.map(p => `<div class="pinfo">${GL.dot(p.id)}<div class="grow">${p.name}<small>${n(p, 'destroyed')} destroyed, ${n(p, 'built')} built</small><small>${p.platform}</small></div></div>`).join('');
    }
    $('.de .head').innerHTML = head; detail(body, (S.area ? 'a' : '') + S.sel);
  }

  GL.boot({
    title: 'Player lanes', pc: true,
    html: `<div class="top"></div><div class="col ev"><div class="head"></div><div class="l"></div></div><div class="mapwrap"><div class="m"></div></div><div class="col de"><div class="head"></div><div class="l"></div></div><div class="ctl"></div><div class="lanes"><div class="names"></div><div><canvas aria-label="Player lanes"></canvas></div></div><div class="tip" hidden></div>`,
    setup() {
      map.mount($('.m')); events = GL.scroller($('.ev .l')); detail = GL.scroller($('.de .l')); cv = $('.lanes canvas'); tip = $('.tip');
      map.onClick = p => p.hit ? (S.sel === p.hit.c.id && p.hit.e && p.hit.e.piece ? A.event(p.hit.e.i) : S.sel !== p.hit.c.id && A.select(p.hit.c.id)) : (S.sel || S.area) && A.back();
      map.onRight = p => A.place(p.x, p.z);
      map.c.addEventListener('pointermove', e => {
        const p = map.mouse(e), h = e.buttons ? null : map.hit(p.x, p.y);
        show(e, h && (h.e && h.e.piece ? `<b>${h.e.piece}</b>${h.e.type === 'D' ? 'Destroyed' : 'Built'} at ${GL.hms(h.e.t)}${h.e.p ? ' by ' + GL.esc(GL.name(h.e.p)) : ''}${h.e.conf ? '<br>' + h.e.conf[0].toUpperCase() + h.e.conf.slice(1) : ''}${h.e.type === 'D' ? '<br>Built by ' + GL.esc(GL.name(h.e.b)) : ''}` : about(h.c)));
      });
      const pos = e => { const r = cv.getBoundingClientRect(); return [(e.clientX - r.left) / GL.scale, (e.clientY - r.top) / GL.scale]; };
      cv.addEventListener('pointermove', e => { const [x, y] = pos(e), c = e.buttons ? null : at(x, y); show(e, c ? about(c) : GL.hms(T(x))); });
      for (const el of [map.c, cv]) el.addEventListener('pointerleave', e => show(e, ''));
      const seek = x => { S.play = Math.max(S.start, Math.min(S.end, T(x))); S.playing = false; GL.tick(); };
      GL.drag(cv, { move: p => seek(p.x), end: () => GL.change(), click: p => { const c = at(p.x, p.y); if (c) { if (S.sel !== c.id) A.select(c.id); } else seek(p.x); } });
      cv.addEventListener('wheel', e => {
        e.preventDefault(); const [a, b] = dom(), w = b - a, d = Math.sign(e.deltaY || e.deltaX);
        if (e.shiftKey) setView(a + d * w * .12, w);
        else { const x = pos(e)[0], t = T(x), n = Math.max(3 * GL.M, w * (d > 0 ? 1.25 : .8)); setView(t - (t - a) / w * n, n); }
        GL.change();
      }, { passive: false });
      addEventListener('keydown', e => {
        if (S.picker || e.target.closest('.harness')) return;
        if (e.key === ' ') { e.preventDefault(); A.play(); } else if (e.key === 'ArrowLeft') A.jump(-1); else if (e.key === 'ArrowRight') A.jump(1);
      });
      GL.on('change', () => {
        $('.top').innerHTML = `<h1>Grief Log</h1>${[[1, '1 h'], [6, '6 h'], [24, '24 h'], [168, '7 d']].map(p => btn('range:' + p[0], p[1], S.preset === p[0] ? 'on' : '')).join('')}${btn('picker', S.preset ? 'Exact time' : GL.presetName(), S.preset ? '' : 'on')}<span class="end">${GL.end()}</span>`;
        $('.ctl').innerHTML = `${btn('play', S.playing ? 'Pause' : 'Play')}${btn('speed', 'Speed ' + S.speed + 'x')}${btn('jump:-1', 'Previous event')}${btn('jump:1', 'Next event')}<strong></strong><span class="end">${view ? 'Shift and scroll to move in time' + btn('whole', 'Show the whole time') : 'Scroll on the lanes to zoom in on a moment'}</span>`;
        $('.names').innerHTML = D.players.map(p => `<div><span class="grow">${GL.check('vis:' + p.id, S.vis[p.id], p.name, p.color)}</span>${btn('only:' + p.id, 'Only')}</div>`).join('') + `<p><span class="grow">Culprit unclear</span>${D.players.every(p => S.vis[p.id]) ? '' : btn('everyone', 'Show everyone')}</p>`;
        left(); right();
      });
      GL.on('tick', () => { if (view && S.playing && S.play > view[1]) setView(S.play, view[1] - view[0]); $('.ctl strong').textContent = GL.hms(S.play); lanes(); });
    }
  });
})();
