// Click a spot: a small menu opens there. That menu replaces right-click.
(function () {
  const { $, state: S, btn, map, actions: A } = GL;
  let tab = 'events', menu = null, list;
  A.tab = t => { tab = t; if (t !== 'place') S.area = null; S.sel = S.ev = null; menu = null; GL.change(); };
  const select = A.select, place = A.place, back = A.back;
  A.select = id => { const c = GL.find(id); if (S.sel === id) return back(); menu = null; tab = c.kind === 'chests' ? 'chests' : 'events'; select(id); };
  A.place = (x, z) => { menu = null; tab = 'place'; place(x, z); };
  A.back = () => { menu = null; if (tab === 'place') tab = 'events'; back(); };
  A.menuHere = () => A.place(menu.x, menu.z);
  A.menuCenter = () => { map.focus(menu.x, menu.z); menu = null; GL.change(); };
  A.menuClose = () => { menu = null; GL.change(); };
  GL.onLoad = () => { menu = null; if (tab === 'place') tab = 'events'; };

  function side() {
    let head = '', body = '';
    if (S.sel && tab !== 'players' && tab !== 'place') {
      const c = GL.find(S.sel);
      head = `<div class="pair">${btn('back', 'Back to list')}${btn('here', 'Who was here?', 'primary')}</div><h3>${GL.esc(GL.title(c))}</h3><small>${GL.when(c)}. ${GL.esc(GL.sure(c))}</small><small>${GL.explain(c)}</small>`;
      body = GL.pieces(c);
    } else if (tab === 'events') {
      head = `<div class="pair">${GL.check('show:destroyed', S.show.destroyed, 'Destroyed', '#F0625A')}${GL.check('show:built', S.show.built, 'Built', '#63C98B')}</div>`;
      const l = GL.cases().filter(c => c.kind !== 'chests');
      body = l.length ? l.map(GL.row).join('') : GL.empty();
    } else if (tab === 'chests') {
      const l = GL.cases().filter(c => c.kind === 'chests').sort((a, b) => b.look - a.look);
      head = '<p>Items taken from other players\' chests. Emptied and broken chests come first.</p>';
      body = l.length ? l.map(GL.row).join('') : '<p class="empty">Nobody took from others\' chests in this time.</p>';
    } else if (tab === 'players') {
      head = `<div class="pair">${btn('everyone', 'Show everyone')}</div>`;
      body = GL.data.players.map(p => {
        const n = k => GL.cases('all').filter(c => c.p === p.id && c.kind === k).reduce((a, c) => a + c.n, 0);
        return `<div class="pl"><div class="grow">${GL.check('vis:' + p.id, S.vis[p.id], `<b>${p.name}</b><small>${n('destroyed')} destroyed, ${n('built')} built</small><small>${p.platform}</small>`, p.color)}</div>${btn('only:' + p.id, 'Only')}</div>`;
      }).join('');
    } else if (!S.area) body = '<p class="empty">Click a spot on the map, then choose "Who was here?".</p>';
    else {
      head = `<h3>Who was here?</h3><small>X ${Math.round(S.area.x)}, Z ${Math.round(S.area.z)}, ${GL.hm(S.start)} to ${GL.hm(S.end)}</small>${GL.radius()}<div class="pair">${btn('copy', 'Copy report', 'primary')}${btn('back', 'Back to events')}</div>`;
      body = GL.placeBody();
    }
    $('.head').innerHTML = head; list(body, tab + S.sel);
  }

  GL.boot({
    title: 'Side tabs',
    html: `<div class="top"></div><div class="mapwrap"><div class="m"></div><div class="zoom">${btn('zoom:in', '+', '', 'aria-label="Zoom in"')}${btn('zoom:out', '−', '', 'aria-label="Zoom out"')}${btn('zoom:fit', 'All', '', 'aria-label="Show everything"')}</div><div class="popbox"></div></div>
      <div class="side"><div class="tabs" role="tablist"></div><div class="head"></div><div class="l"></div></div><div class="bottom"></div>`,
    setup() {
      map.mount($('.m')); GL.timeline($('.bottom')); list = GL.scroller($('.l'));
      map.onClick = p => { menu = p; S.playing = false; GL.change(); };
      GL.on('change', () => {
        $('.top').innerHTML = `<h1>Grief Log</h1>${btn('picker', 'Time: ' + GL.presetName())}${S.preset ? btn('range:' + S.preset, 'Refresh') : ''}<span class="end">${GL.end()}</span>`;
        $('.tabs').innerHTML = [['events', 'Events'], ['chests', 'Chests'], ['players', 'Players'], ['place', 'Place']].map(t => `<button role="tab" aria-selected="${tab === t[0]}" data-do="tab:${t[0]}">${t[1]}</button>`).join('');
        side();
      });
      GL.on('tick', () => {
        const box = $('.popbox');
        if (!menu) { box.innerHTML = ''; return; }
        const x = map.sx(menu.x), y = map.sy(menu.z), h = menu.hit;
        const html = `<i class="spot"></i><div class="pop">${h ? `<b>${GL.esc(h.e && h.e.piece ? h.e.piece + (h.e.type === 'D' ? ' destroyed at ' : ' built at ') + GL.hms(h.e.t) : GL.title(h.c))}</b>${btn('select:' + h.c.id, 'Open this event')}` : ''}${btn('menuHere', 'Who was here?', 'primary')}${btn('menuCenter', 'Zoom to this spot')}${btn('menuClose', 'Cancel')}</div>`;
        if (box.dataset.h !== html || !box.firstChild) { box.innerHTML = html; box.dataset.h = html; }
        const pop = $('.pop', box), s = $('.spot', box), w = 286, ph = pop.offsetHeight;
        s.style.left = x + 'px'; s.style.top = y + 'px';
        pop.style.left = (x + 20 + w > map.w - 74 ? Math.max(8, x - w - 20) : Math.max(8, x + 20)) + 'px';
        pop.style.top = Math.max(8, Math.min(map.h - ph - 8, y - 30)) + 'px';
      });
    }
  });
})();
