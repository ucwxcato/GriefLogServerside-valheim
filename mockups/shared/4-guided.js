// The window asks what you want to know, one step at a time. The map only appears with an answer.
(function () {
  const { $, state: S, btn, map, actions: A } = GL;
  let step = 'time', goal = null, who = null, at = 0, list;
  const GOALS = { destroyed: ['Something was destroyed', 'Find out who was behind it'], chests: ['Items are missing', 'See who took from chests'], place: ['Check a place', 'See everyone who was there'], player: ['Follow a player', 'See where they went and what they did'] };
  const matches = () => GL.cases('all').filter(c => goal === 'player' ? c.p === who || !c.p && c.near.includes(who)
    : goal === 'chests' ? c.kind === 'chests' && (!who || c.owners.includes(who))
      : c.kind === 'destroyed' && !c.own && c.conf !== 'server' && (!who || c.owners.includes(who))).sort((a, b) => goal === 'player' ? a.first - b.first : b.look - a.look || b.first - a.first);
  const only = id => GL.data.players.forEach(p => S.vis[p.id] = !id || p.id === id);
  const whole = () => { S.start = S.from; S.end = S.play = S.to; S.tl = 'full'; S.sel = S.ev = S.area = null; S.playing = false; };
  const show = () => { $('.ask').hidden = step === 'answer'; $('.ans').hidden = step !== 'answer'; };
  const go = s => { step = s; whole(); only(goal === 'player' && s === 'answer' ? who : 0); show(); if (s === 'answer') map.fit(); GL.change(); };
  A.goto = go;
  A.time = h => { step = 'goal'; goal = who = null; A.range(h); };
  A.goal = g => { goal = g; who = null; if (g === 'place') go('answer'); else go('who'); };
  A.who = id => { who = +id || null; go('answer'); if (goal !== 'player') match(0); };
  function match(i) {
    const l = matches(); if (!l.length) return;
    at = (i + l.length) % l.length; const c = l[at];
    S.sel = c.id; S.ev = null; S.area = null; S.tl = 'case'; S.playing = false; S.start = Math.max(S.from, c.first - 5 * GL.M); S.end = Math.min(S.to, c.last + 5 * GL.M); S.play = c.last;
    map.focus(c.x, c.z); GL.change();
  }
  A.match = d => match(at + +d);
  const select = A.select;
  A.select = id => goal === 'player' ? select(id) : match(matches().findIndex(c => c.id === id));
  A.back = () => { if (S.area && goal !== 'place') { S.area = null; GL.change(); } else if (goal === 'player' && S.sel) { S.sel = null; map.fit(); GL.change(); } else go(goal === 'place' || step !== 'answer' ? 'goal' : 'who'); };
  A.home = A.back;
  GL.onLoad = () => { if (step !== 'time') go('goal'); };
  // Coming from another view: go straight to the event or place that was open there.
  GL.onRestore = (c, area) => {
    GL.keepVis = { ...S.vis }; only(0); step = 'goal';
    if (area) { goal = 'place'; go('answer'); A.place(area.x, area.z); return; }
    if (c && c.kind === 'chests') goal = 'chests'; else if (c && c.kind === 'destroyed' && !c.own && c.conf !== 'server') goal = 'destroyed'; else if (c && c.p) { goal = 'player'; who = c.p; }
    if (!goal) { go('goal'); return; }
    go('answer'); A.select(c.id);
  };

  const tile = (act, t, s, d) => `<button class="tile" data-do="${act}"><b>${d || ''}${t}</b><small>${s}</small></button>`;
  function ask() {
    let h;
    if (step === 'time') h = '<h2>When did it happen?</h2><p>Not sure? Choose a longer time. You can change it later.</p><div class="tiles">' + tile('time:1', 'In the last hour', 'Since 21:00') + tile('time:6', 'In the last 6 hours', 'Since 16:00') + tile('time:24', 'In the last 24 hours', 'Since yesterday, 22:00') + tile('time:168', 'In the last 7 days', 'Since Dec 21') + tile('picker', 'I know the exact time', 'Set a start and an end') + '</div>';
    else if (step === 'goal') h = S.loading ? '<h2>Loading events from the server...</h2>' : '<h2>What do you want to find out?</h2><p>' + GL.presetName() + '</p><div class="tiles">' + Object.entries(GOALS).map(([k, v]) => tile('goal:' + k, v[0], v[1])).join('') + '</div>';
    else {
      const pl = GL.data.players, n = id => { who = id; const k = matches().length; who = null; return k; };
      h = goal === 'player' ? '<h2>Which player?</h2><p>You will see their path on the map and everything they did.</p>' : goal === 'chests' ? '<h2>Whose chests?</h2><p>Choose the owner of the chests.</p>' : '<h2>Whose building?</h2><p>Choose the player who lost something.</p>';
      h += '<div class="tiles">' + (goal === 'player' ? '' : tile('who:0', 'Anyone', GL.plural(n(null), 'case'), '')) + pl.map(p => tile('who:' + p.id, p.name, goal === 'player' ? GL.plural(n(p.id), 'event') : n(p.id) ? GL.plural(n(p.id), 'case') : 'Nothing found', goal === 'player' ? GL.dot(p.id) : '')).join('') + '</div>';
    }
    $('.ask').innerHTML = h;
  }
  function answer() {
    let head, body, key = goal + S.sel;
    if (S.area) {
      head = `<h2>Who was here?</h2>${GL.radius()}<div class="two">${btn('copy', 'Copy report', 'primary')}${goal === 'place' ? '' : btn('back', 'Back to the case')}</div>`; body = GL.placeBody(); key = 'area';
    } else if (goal === 'place') { head = '<h2>Click the place on the map</h2>'; body = '<p class="empty">Drag to move the map. Use + and − to zoom.</p>'; }
    else {
      const l = matches();
      if (!l.length) { head = `<h2>${goal === 'chests' ? 'No chests were touched' : goal === 'player' ? 'No events for this player' : 'Nothing was destroyed'}</h2>`; body = '<p class="empty">Try a longer time, or choose someone else.</p>' + btn('goto:time', 'Change the time'); }
      else if (goal === 'player' && !S.sel) { head = `<h2>${GL.name(who)}</h2><small>${GL.player(who).platform}</small><small>${GL.plural(l.length, 'event')}, oldest first. Press Play to follow them.</small>`; body = l.map(GL.row).join(''); }
      else {
        const c = GL.find(S.sel) || l[0];
        head = (goal === 'player' ? btn('back', 'All of their events') : `<div class="count">${btn('match:-1', 'Previous')}<b>Case ${at + 1} of ${l.length}</b>${btn('match:1', 'Next')}</div>`)
          + `<h2>${GL.esc(GL.title(c))}</h2><span>${GL.when(c)}</span>${c.kind === 'built' ? '' : `<p><b>${GL.esc(GL.sure(c))}</b></p><small>${GL.explain(c)}</small>`}` + btn('here', 'Who was here?', 'primary');
        body = GL.pieces(c);
      }
    }
    $('.head').innerHTML = head; list(body, key);
  }

  GL.boot({
    title: 'Guided',
    html: `<div class="crumbs"></div><div class="ask"></div><div class="ans" hidden><div class="left"><div class="head"></div><div class="l"></div></div><div class="mapwrap"><div class="m"></div><div class="banner"></div><div class="zoom">${btn('zoom:in', '+', '', 'aria-label="Zoom in"')}${btn('zoom:out', '−', '', 'aria-label="Zoom out"')}${btn('zoom:fit', 'All', '', 'aria-label="Show everything"')}</div></div><div class="bottom"></div></div>`,
    setup() {
      map.mount($('.m')); GL.timeline($('.bottom')); list = GL.scroller($('.l'));
      map.onClick = p => p.hit && !p.hit.e && goal !== 'place' && matches().includes(p.hit.c) ? A.select(p.hit.c.id) : A.place(p.x, p.z);
      GL.on('change', () => {
        show();
        const c = [];
        if (step !== 'time') c.push(btn('goto:time', '<small>When</small>' + GL.presetName()));
        if (goal && step !== 'time' && step !== 'goal') c.push(btn('goto:goal', '<small>What</small>' + GOALS[goal][0]));
        if (step === 'answer' && goal !== 'place') c.push(btn('goto:who', '<small>Who</small>' + (who ? GL.name(who).split(' ')[0] : 'Anyone')));
        $('.crumbs').innerHTML = `<h1>Grief Log</h1>${c.join('')}<span class="end">${GL.end()}</span>`;
        $('.banner').hidden = !(goal === 'place' && !S.area); $('.banner').textContent = 'Click the place you want to check';
        if (step === 'answer') answer(); else ask();
      });
    }
  });
})();
