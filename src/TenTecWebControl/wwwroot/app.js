// Ten-Tec Web Control page. Polls the app for the radio's state and sends only
// receive settings. Nothing here can make the radio transmit.
// The layouts are in views.js; this file drives whichever one is showing.
'use strict';

const $ = id => document.getElementById(id);
const view = $('view');
const store = {
  get: (k, d) => { try { return localStorage.getItem('ttwc.' + k) ?? d; } catch { return d; } },
  put: (k, v) => { try { localStorage.setItem('ttwc.' + k, v); } catch { } },
};

let state = null;
let entry = '';                     // Front panel keypad entry
let knobTurns = 0;                  // main tuning knob, for drawing it
const busyUntil = {};               // setting -> time; don't overwrite a control the user is moving
const touch = k => { busyUntil[k] = Date.now() + 1500; };
const busy = k => (busyUntil[k] || 0) > Date.now();

async function post(url, body) {
  const r = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body ?? {}) });
  if (!r.ok) { alert(await r.text()); return null; }
  return r;
}

// Send a change and show the radio's settings that come back straight away.
async function set(patch) {
  const r = await post('/api/settings', patch);
  if (r && state) { state.settings = await r.json(); render(); }
}

// Tuning steps from the wheel, knob or buttons are gathered and sent together.
let pendingSteps = 0, tuneTimer = null;
function tune(steps) {
  pendingSteps += steps;
  if (tuneTimer) return;
  tuneTimer = setTimeout(async () => {
    const n = pendingSteps; pendingSteps = 0; tuneTimer = null;
    if (!n) return;
    const r = await post('/api/tune', { steps: n });
    if (r && state) { state.settings = await r.json(); render(); }
  }, 60);
}

function formatMHz(hz) {
  const s = (hz / 1e6).toFixed(6);       // 14.074000
  const [mhz, frac] = s.split('.');
  return `${mhz}.${frac.slice(0, 3)}.${frac.slice(3)}`;
}

// Accepts 14.074, 14.074.000, 14074 (kHz) or 14074000 (Hz).
function parseFreq(text) {
  const t = text.trim().replace(/,/g, '.');
  const parts = t.split('.');
  let v = parts.length > 2 ? parseFloat(parts[0] + '.' + parts.slice(1).join('')) : parseFloat(t);
  if (!isFinite(v) || v <= 0) return null;
  if (v < 100) v *= 1e6; else if (v < 100000) v *= 1e3;
  return Math.round(v);
}

// Range of each knob or slider, and how its value is shown.
const LEVELS = {
  volume: { max: 100, text: v => v + '%' },
  rfGain: { max: 100, text: v => v + '%' },
  squelch: { max: 19, text: v => v === 0 ? 'off' : 'S' + v },
  noiseBlanker: { max: 7, text: v => v === 0 ? 'off' : String(v) },
};

function setLevel(key, v) {
  v = Math.max(0, Math.min(LEVELS[key].max, Math.round(v)));
  touch(key);
  state.settings[key] = v;
  render();
  set({ [key]: v });
}

const nextIn = (list, value, dir) => {
  const i = list.indexOf(value);
  return list[Math.max(0, Math.min(list.length - 1, (i < 0 ? 0 : i) + dir))];
};

function pickBand(name) {
  const b = BANDS.find(x => x[0] === name);
  if (b) set({ mode: b[2] }).then(() => set({ frequencyHz: b[1] }));
}

// The on-screen keypad works like the radio's own 302 keypad (PegasusRadio.Keypad):
// the entry is always MHz, F1 steps through the steps, F2 through the modes in the radio's order.
const F2_MODES = ['AM', 'USB', 'LSB', 'CW', 'FM'];
function pressKey(k) {
  const s = state.settings;
  if (k === 'F1') set({ stepHz: STEPS[(STEPS.indexOf(s.stepHz) + 1) % STEPS.length] });
  else if (k === 'F2') set({ mode: F2_MODES[(F2_MODES.indexOf(s.mode) + 1) % F2_MODES.length] });
  else if (k === 'CLR') entry = '';
  else if (k === 'ENT') {
    const hz = Math.round(parseFloat(entry) * 1e6);
    entry = '';
    if (hz >= 100000 && hz <= 30000000) set({ frequencyHz: hz });
  }
  else if (k === '.' && entry.includes('.')) return;
  else if (entry.length < 10) entry += k;
  render();
}

// One click handler for every view.
view.addEventListener('click', e => {
  const b = e.target.closest('button');
  if (!b || b.disabled || !state) return;
  const d = b.dataset, s = state.settings;
  if (d.mode) set({ mode: d.mode });
  else if (d.band) pickBand(d.band);
  else if (d.step) set({ stepHz: +d.step });
  else if (d.filter) set({ filterHz: +d.filter });
  else if (d.agc) set({ agc: +d.agc });
  else if ('agcCycle' in d) set({ agc: s.agc % 3 + 1 });
  else if (d.toggle) set({ [d.toggle]: !s[d.toggle] });
  else if (d.tune) tune(+d.tune);
  else if (d.stepMove) set({ stepHz: nextIn(STEPS, s.stepHz, +d.stepMove) });
  else if (d.filterMove) set({ filterHz: nextIn(FILTERS, s.filterHz, -d.filterMove) });   // FILTERS is widest first
  else if (d.key) pressKey(d.key);
  else if (d.knob) {
    const r = b.getBoundingClientRect(), L = LEVELS[d.knob];
    setLevel(d.knob, s[d.knob] + (e.clientX < r.left + r.width / 2 ? -1 : 1) * Math.ceil(L.max / 10));
  }
});

view.addEventListener('wheel', e => {
  if (!state) return;
  const up = e.deltaY < 0 ? 1 : -1;
  const knob = e.target.closest('[data-knob]');
  if (knob) {
    e.preventDefault();
    const k = knob.dataset.knob;
    setLevel(k, state.settings[k] + up * Math.ceil(LEVELS[k].max / 20));
  } else if (e.target.closest('[data-wheel], [data-mainknob]')) {
    e.preventDefault();
    if (e.target.closest('[data-mainknob]')) knobTurns += up;
    tune(up);
  }
}, { passive: false });

view.addEventListener('input', e => {
  const k = e.target.dataset.slider;
  if (k) setLevel(k, +e.target.value);
});

view.addEventListener('change', e => {
  if ('filterList' in e.target.dataset) set({ filterHz: +e.target.value });
});

// Frequency box: type and press Enter.
view.addEventListener('focusin', e => { if ('freq' in e.target.dataset) e.target.select(); });
view.addEventListener('keydown', e => {
  if (!('freq' in e.target.dataset)) return;
  if (e.key === 'Enter') {
    const hz = parseFreq(e.target.value);
    if (hz) set({ frequencyHz: hz });
    e.target.blur();
  } else if (e.key === 'Escape') e.target.blur();
});

// Main tuning knob (Front panel): drag it round; a click without dragging tunes one step.
const DEGREES_PER_STEP = 15;
let drag = null;
view.addEventListener('pointerdown', e => {
  const k = e.target.closest('[data-mainknob]');
  if (!k) return;
  const r = k.getBoundingClientRect();
  const cx = r.left + r.width / 2, cy = r.top + r.height / 2;
  drag = { k, cx, cy, last: Math.atan2(e.clientY - cy, e.clientX - cx), sum: 0, moved: false, left: e.clientX < cx };
  k.setPointerCapture(e.pointerId);
  e.preventDefault();
});
view.addEventListener('pointermove', e => {
  if (!drag) return;
  const a = Math.atan2(e.clientY - drag.cy, e.clientX - drag.cx);
  let da = (a - drag.last) * 180 / Math.PI;
  if (da > 180) da -= 360; else if (da < -180) da += 360;
  drag.last = a;
  drag.sum += da;
  while (Math.abs(drag.sum) >= DEGREES_PER_STEP) {
    const dir = Math.sign(drag.sum);
    drag.sum -= dir * DEGREES_PER_STEP;
    drag.moved = true;
    knobTurns += dir;
    tune(dir);
  }
  drawKnob();
});
view.addEventListener('pointerup', () => {
  if (!drag) return;
  if (!drag.moved) { const dir = drag.left ? -1 : 1; knobTurns += dir; tune(dir); drawKnob(); }
  drag = null;
});
view.addEventListener('pointercancel', () => { drag = null; });

function drawKnob() {
  const t = view.querySelector('[data-mainknob] .knob-turn');
  if (t) t.style.transform = `rotate(${knobTurns * DEGREES_PER_STEP}deg)`;
}

// ---- Choosing a view and a display colour; kept in this browser ----

function showView(name) {
  if (!VIEWS[name]) name = 'mixed';
  document.body.dataset.view = name;
  $('viewPick').value = name;
  view.innerHTML = VIEWS[name].html();
  view.querySelectorAll('[data-segs]').forEach(el => { el.innerHTML = '<i></i>'.repeat(15); });
  $('colours').hidden = !VIEWS[name].lcd;
  store.put('view', name);
  if (state) render();
}

function showColour(name) {
  if (!COLOURS[name]) name = 'Amber';
  const c = COLOURS[name], st = document.body.style;
  st.setProperty('--lcd-bg', c.bg);
  st.setProperty('--lcd-ink', c.ink);
  st.setProperty('--lcd-hot', c.hot);
  st.setProperty('--lcd-accent', c.accent);
  document.body.dataset.colour = name;
  $('colours').querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed', b.dataset.colour === name));
  store.put('colour', name);
}

function buildHeader() {
  $('colours').innerHTML = '<span class="dim">Display</span>' + Object.entries(COLOURS).map(([n, c]) =>
    `<button class="swatch" data-colour="${n}" title="${n}" aria-label="${n} display" style="--sw:${c.bg};--ring:${c.ink}"><span></span></button>`).join('');
  $('colours').onclick = e => { const b = e.target.closest('[data-colour]'); if (b) showColour(b.dataset.colour); };
  $('viewPick').onchange = e => showView(e.target.value);
  $('connect').onclick = () => post('/api/connect', { port: $('port').value });
  $('disconnect').onclick = () => post('/api/disconnect');
}

async function loadPorts() {
  const ports = await (await fetch('/api/ports')).json();
  const sel = $('port');
  const keep = sel.value || (state && state.port);
  sel.innerHTML = ports.map(p => `<option>${p}</option>`).join('');
  if (keep && ports.includes(keep)) sel.value = keep;
}

// S-meter as a fraction of full scale (15 segments: S1-S9 then +10 to +60 dB).
function meterFraction(s) {
  if (s == null) return 0;
  const seg = s <= 9 ? s : 9 + (s - 9) * 0.6;
  return Math.max(0, Math.min(1, seg / 15));
}

const esc = t => String(t).replace(/&/g, '&amp;').replace(/</g, '&lt;');

function render() {
  const s = state.settings;
  const connected = state.stage === 'Radio';
  $('stage').textContent = state.status;
  $('stage').className = 'stage ' + state.stage;
  $('connect').disabled = state.stage === 'Starting' || state.stage === 'Monitor' || connected;
  $('disconnect').disabled = state.stage === 'Disconnected';
  view.classList.toggle('offline', !connected);
  const voice = s.mode === 'AM' || s.mode === 'FM';
  const agcName = (AGCS.find(a => a[0] === s.agc) || AGCS[1])[1];

  const shows = {
    mode: s.mode, filter: s.filterHz, step: stepText(s.stepHz), sLabel: state.sLabel,
    agcTag: 'AGC-' + agcName[0], agcLong: 'AGC ' + agcName.toUpperCase(),
    entry: entry ? entry + '_' : state.keypadEntry ? '302: ' + state.keypadEntry : 'MHz',
  };
  for (const k in LEVELS) shows[k] = LEVELS[k].text(s[k]);
  view.querySelectorAll('[data-show]').forEach(el => { const v = shows[el.dataset.show]; if (v !== undefined && el.textContent !== String(v)) el.textContent = v; });

  view.querySelectorAll('[data-freq]').forEach(el => { if (document.activeElement !== el) el.value = formatMHz(s.frequencyHz); });

  const frac = meterFraction(state.sUnits);
  view.querySelectorAll('[data-bar]').forEach(el => { el.style.width = (frac * 100) + '%'; });
  view.querySelectorAll('[data-segs]').forEach(el => {
    const lit = Math.round(frac * 15);
    [...el.children].forEach((seg, i) => { seg.className = (i < lit ? 'lit' : '') + (i >= 9 ? ' hot' : ''); });
  });

  const on = (sel, test) => view.querySelectorAll(sel).forEach(b => b.classList.toggle('active', test(b.dataset)));
  on('[data-mode]', d => d.mode === s.mode);
  on('[data-step]', d => +d.step === s.stepHz);
  on('[data-filter]', d => +d.filter === s.filterHz);
  on('[data-agc]', d => +d.agc === s.agc);
  on('[data-toggle]', d => !!s[d.toggle] && !(voice && d.toggle !== 'attenuator'));
  on('[data-band]', d => { const b = BANDS.find(x => x[0] === d.band); return b && s.frequencyHz >= b[3] && s.frequencyHz <= b[4]; });
  // NR and notch work in SSB and CW only (guide p21).
  view.querySelectorAll('[data-toggle="noiseReduction"], [data-toggle="autoNotch"]').forEach(b => { b.disabled = voice; });
  view.querySelectorAll('[data-tag]').forEach(t => {
    const k = t.dataset.tag;
    t.classList.toggle('on', k === 'noiseBlanker' ? s.noiseBlanker > 0 : !!s[k] && !(voice && k !== 'attenuator'));
  });

  view.querySelectorAll('[data-quickfilters]').forEach(el => {
    if (el.dataset.forMode !== s.mode) {
      el.dataset.forMode = s.mode;
      el.innerHTML = QUICK_FILTERS[s.mode].map(w => `<button class="chip" data-filter="${w}">${filterText(w)}</button>`).join('');
      on('[data-filter]', d => +d.filter === s.filterHz);
    }
  });
  view.querySelectorAll('[data-filter-list]').forEach(el => { if (document.activeElement !== el) el.value = s.filterHz; });

  for (const k in LEVELS) {
    if (busy(k)) continue;
    view.querySelectorAll(`[data-slider="${k}"]`).forEach(el => { el.value = s[k]; });
  }
  // Small knobs: always drawn from the value, so they follow a click at once.
  view.querySelectorAll('[data-knob]').forEach(el => {
    const k = el.dataset.knob;
    el.querySelector('.knob-turn').style.transform = `rotate(${-135 + s[k] / LEVELS[k].max * 270}deg)`;
  });
  drawKnob();

  $('keypad302').textContent = state.keypadEntry ? '302 keypad: ' + state.keypadEntry : '';
  $('messages').innerHTML = state.messages.map(m => `<li>${esc(m)}</li>`).join('');
}

async function poll() {
  try {
    state = await (await fetch('/api/state')).json();
    render();
  } catch {
    $('stage').textContent = 'The app is not running';
    $('stage').className = 'stage Error';
  }
  setTimeout(poll, 300);
}

// A view can also be chosen in the address: /?view=panel, modern or mixed.
buildHeader();
showColour(store.get('colour', 'Amber'));
showView(new URLSearchParams(location.search).get('view') || store.get('view', 'mixed'));
fetch('/api/version').then(r => r.text()).then(v => { $('version').textContent = v.replace(/"/g, ''); });
fetch('/api/state').then(r => r.json()).then(s => { state = s; render(); return loadPorts(); }).then(poll);
$('port').onfocus = loadPorts;
