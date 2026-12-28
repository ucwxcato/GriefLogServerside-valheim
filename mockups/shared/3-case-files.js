// Start with a list of plain sentences. Opening one shows the proof, and who was there, without a map click.
(function () {
  const { $, state: S, btn, map, actions: A } = GL;
  let page = 'home', homeList, text, full = false;
  const window5 = c => { S.start = Math.max(S.from, c.first - 5 * GL.M); S.end = Math.min(S.to, c.last + 5 * GL.M); };
  A.home = () => { page = 'home'; S.sel = S.ev = S.area = null; S.playing = false; S.start = S.from; S.end = S.play = S.to; S.tl = 'full'; GL.change(); };
  A.select = id => {
    const c = GL.find(id); page = 'case'; full = false; S.tl = 'case'; S.ev = null; S.sel = id; S.playing = false;
    S.start = S.from; S.end = S.to; window5(c); S.play = c.last; S.area = { x: c.x, z: c.z }; show(); map.size(); map.focus(c.x, c.z); map.reveal(c.x, c.z); GL.change();
  };
  A.next = () => { const l = order(); A.select(l[(l.findIndex(c => c.id === S.sel) + 1) % l.length].id); };
  A.lookup = () => { A.home(); page = 'place'; show(); map.fit(); GL.change(); };
  A.full = () => { full = !full; GL.change(); };
  A.back = A.home; GL.onReset = () => { if (page === 'case') page = 'home'; S.tl = 'full'; };
  const order = () => { const a = [S.start, S.end]; S.start = S.from; S.end = S.to; const l = GL.cases().slice(); [S.start, S.end] = a; return l.sort((a, b) => b.look - a.look || (a.kind === 'built') - (b.kind === 'built') || b.first - a.first); };
  const show = () => { $('.home').hidden = page !== 'home'; $('.file').hidden = page === 'home'; };
  const card = (c, minor) => `<button class="case ${minor ? 'minor' : ''}" data-do="select:${c.id}">${GL.mark(c)}<span class="grow"><b>${GL.esc(GL.title(c))}</b>${minor ? '' : `<small>${GL.esc(GL.sure(c))}</small>`}</span><time>${GL.when(c)}</time><span class="open">Open</span></button>`;

  function home() {
    $('.chips').innerHTML = '<span>Players:</span>' + btn('everyone', 'Everyone', GL.data.players.every(p => S.vis[p.id]) ? 'on' : '')
      + GL.data.players.map(p => btn('only:' + p.id, GL.dot(p.id) + p.name.split(' ')[0], S.vis[p.id] && !GL.data.players.every(q => S.vis[q.id]) ? 'on' : '')).join('');
    const l = order(), a = l.filter(c => c.look), b = l.filter(c => !c.look && c.kind !== 'built'), d = l.filter(c => c.kind === 'built');
    homeList(!l.length ? GL.empty() : (a.length ? '<h2>Check these first</h2>' + a.map(c => card(c)).join('') : '<h2>Nothing looks serious in this time</h2>')
      + (b.length ? '<h2>Smaller things</h2>' + b.map(c => card(c, 1)).join('') : '') + (d.length ? '<h2>Built</h2>' + d.map(c => card(c, 1)).join('') : ''), 'home');
  }
  function file() {
    if (page === 'place') {
      text(S.area ? `<h2>Who was here?</h2><small>${GL.presetName()}</small>${GL.radius()}<div class="two">${btn('copy', 'Copy report', 'primary')}</div>${GL.placeBody()}` : '<h2>Look up a place</h2><p class="lead">Click a spot on the map. The players who were there are listed here.</p>', 'place');
      return;
    }
    const c = GL.find(S.sel), all = c.kind === 'chests' ? c.uses.length : c.n, short = !full && all > 6;
    let l = GL.pieces(c); if (short) l = l.split('</button>').slice(0, 5).join('</button>') + '</button>';
    text(`<h2>${GL.esc(GL.title(c))}</h2><p class="lead">${GL.when(c)}, over ${GL.dur(Math.max(1000, c.last - c.first))}</p>
      ${c.kind === 'built' ? '' : `<h3>How sure is this?</h3><p>${GL.esc(GL.sure(c))}</p><small>${GL.explain(c)}</small>`}
      <div class="two">${btn('copy', 'Copy report', 'primary')}${btn('next', 'Next case')}</div>
      <h3>Who was here at the time?</h3>${GL.placeBody()}${GL.radius()}
      <h3>${c.kind === 'chests' ? 'Chests' : 'Pieces'}</h3>${l}${short ? btn('full', 'Show all ' + all) : ''}`, S.sel + full);
  }

  GL.boot({
    title: 'Case files',
    html: `<div class="top"></div><div class="home"><div class="chips"></div><div class="hl"></div></div>
      <div class="file" hidden><div class="text"><div class="tx"></div></div><div class="mapwrap"><div class="m"></div><div class="banner"></div><div class="zoom">${btn('zoom:in', '+', '', 'aria-label="Zoom in"')}${btn('zoom:out', '−', '', 'aria-label="Zoom out"')}${btn('zoom:fit', 'All', '', 'aria-label="Show everything"')}</div></div><div class="bottom"></div></div>`,
    setup() {
      map.mount($('.m')); GL.timeline($('.bottom')); homeList = GL.scroller($('.hl')); text = GL.scroller($('.tx'));
      map.onClick = p => page === 'case' && p.hit && p.hit.e && p.hit.e.piece && p.hit.c.id === S.sel ? A.event(p.hit.e.i) : A.place(p.x, p.z);
      GL.on('change', () => {
        show();
        $('.top').innerHTML = page === 'home'
          ? `<h1>Grief Log</h1>${btn('picker', GL.presetName())}${btn('lookup', 'Look up a place')}<span class="grow"></span>${btn('close', 'Close')}`
          : `${btn('home', 'Back to all cases', 'primary')}<span class="grow"></span>${page === 'place' ? btn('picker', GL.presetName()) : ''}${btn('close', 'Close')}`;
        $('.banner').textContent = page === 'place' ? 'Click a spot on the map' : 'Press Play to watch it happen. Click the map to move the circle.';
        if (page === 'home') home(); else file();
      });
    }
  });
})();
