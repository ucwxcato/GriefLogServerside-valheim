// One click anywhere asks "who was here?" straight away.
(function () {
  const { $, state: S, btn, map, actions: A } = GL;
  let open = null, list;
  const sync = () => { map.pad = { l: 0, t: 60, r: open ? 452 : 0, b: 104 }; };
  const place = A.place, select = A.select;
  A.drawer = d => { open = open === d ? null : d; S.area = S.sel = S.ev = null; sync(); GL.change(); };
  A.shut = () => { open = null; S.area = S.sel = S.ev = null; sync(); GL.change(); };
  A.place = (x, z) => { open = 'place'; sync(); place(x, z); };
  A.select = id => { open = 'events'; sync(); select(id); };
  A.back = () => { S.sel = S.ev = S.area = null; if (open === 'place') open = null; sync(); GL.change(); };
  GL.onReset = () => { open = null; sync(); };

  function drawer() {
    const el = $('.drawer'); el.hidden = !open; if (!open) return;
    let head, body;
    const top = (t, sub) => `<div class="t"><div class="grow"><h2>${t}</h2>${sub ? `<small>${sub}</small>` : ''}</div>${btn('shut', 'Close')}</div>`;
    if (open === 'place') {
      head = top('Who was here?', GL.hm(S.start) + ' to ' + GL.hm(S.end) + ', ' + GL.plural(GL.visits(S.area).length, 'player')) + GL.radius() + btn('copy', 'Copy report', 'primary');
      body = GL.placeBody();
    } else if (open === 'events' && S.sel) {
      const c = GL.find(S.sel);
      head = top(GL.esc(GL.title(c)), GL.when(c) + '. ' + GL.esc(GL.sure(c))) + `<small>${GL.explain(c)}</small><div class="two">${btn('back', 'All events')}${btn('here', 'Who was here?', 'primary')}</div>`;
      body = GL.pieces(c);
    } else if (open === 'events') {
      const l = GL.cases().sort((a, b) => b.look - a.look || a.first - b.first);
      head = top('Events', 'The most serious ones come first'); body = l.length ? l.map(GL.row).join('') : GL.empty();
    } else {
      head = top('Show on the map');
      body = GL.check('show:destroyed', S.show.destroyed, 'Destroyed pieces', '#F0625A') + GL.check('show:built', S.show.built, 'Built pieces', '#63C98B') + GL.check('show:chests', S.show.chests, 'Chests', '#F4F6F8')
        + GL.data.players.map(p => `<div class="pl"><div class="grow">${GL.check('vis:' + p.id, S.vis[p.id], p.name, p.color)}</div>${btn('only:' + p.id, 'Only')}</div>`).join('') + '<div class="dh">' + btn('everyone', 'Show everyone') + '</div>';
    }
    $('.dh').innerHTML = head; list(body, open + S.sel);
  }

  GL.boot({
    title: 'Big map',
    html: `<div class="m"></div><div class="bar"></div><div class="zoom">${btn('zoom:in', '+', '', 'aria-label="Zoom in"')}${btn('zoom:out', '−', '', 'aria-label="Zoom out"')}${btn('zoom:fit', 'All', '', 'aria-label="Show everything"')}</div>
      <p class="hint">Click any place to see who was there. Click a number to see what happened.</p><div class="drawer" hidden><div class="dh"></div><div class="l"></div></div><div class="bottom"></div>`,
    setup() {
      map.mount($('.m')); GL.timeline($('.bottom')); list = GL.scroller($('.l')); sync();
      // Close up, every click asks about the place. Far out, a numbered badge opens its event.
      map.onClick = p => p.hit && !p.hit.e ? A.select(p.hit.c.id) : A.place(p.x, p.z);
      GL.on('change', () => {
        const n = GL.cases().filter(c => c.look).length;
        $('.bar').innerHTML = btn('picker', GL.presetName()) + btn('drawer:events', n ? `Events, ${n} to check` : 'Events', open === 'events' ? 'on' : '') + btn('drawer:show', 'Players and filters', open === 'show' ? 'on' : '') + `<span class="end">${btn('close', 'Close Grief Log')}</span>`;
        $('.hint').hidden = !!open; drawer();
      });
    }
  });
})();
