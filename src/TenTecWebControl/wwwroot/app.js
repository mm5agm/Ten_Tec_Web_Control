// Ten-Tec Web Control page. Polls the app for the radio's state and sends settings.
// Nothing here keys the radio. The page can only unlock transmit, so that WSJT-X can.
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

async function post(url, body, method = 'POST') {
  const r = await fetch(url, { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body ?? {}) });
  if (!r.ok) { alert(await r.text()); return null; }
  return r;
}

// Show settings from the app, but keep any value the user is still changing: a reply can be
// older than the last click. The settings named in fresh are always taken from the app.
function adopt(settings, fresh = []) {
  const was = state.settings;
  for (const k in settings) if (busy(k) && !fresh.includes(k)) settings[k] = was[k];
  state.settings = settings;
}

// Send a change and show the radio's settings that come back straight away.
async function set(patch) {
  for (const k in patch) delete quick[k];     // this is newer than anything still waiting in setQuick
  const r = await post('/api/settings', patch);
  if (r && state) { adopt(await r.json(), Object.keys(patch)); render(); }
}

// For controls that change quickly (wheel, sliders, repeated clicks): show the new values at once
// and send the latest ones at most every 80 ms, so no step is lost however slow the reply is.
let quick = {}, quickTimer = null;
function setQuick(patch) {
  for (const k in patch) { state.settings[k] = patch[k]; touch(k); }
  Object.assign(quick, patch);
  render();
  quickTimer ??= setTimeout(sendQuick, 80);
}
function sendQuick() {
  clearTimeout(quickTimer);
  const p = quick; quick = {}; quickTimer = null;
  if (Object.keys(p).length) return post('/api/settings', p);
}

// Tuning steps from the wheel, knob or buttons are gathered and sent together.
let pendingSteps = 0, tuneTimer = null;
function tune(steps) {
  pendingSteps += steps;
  if (tuneTimer) return;
  tuneTimer = setTimeout(sendTune, 60);
}
async function sendTune() {
  clearTimeout(tuneTimer);
  const n = pendingSteps; pendingSteps = 0; tuneTimer = null;
  if (!n) return;
  const r = await post('/api/tune', { steps: n });
  if (r && state) { adopt(await r.json(), ['frequencyHz']); render(); }
}

// Mouse wheel over one digit of the frequency changes that digit (like YWC).
const tuneHz = delta => setQuick({ frequencyHz: Math.max(100000, Math.min(30000000, state.settings.frequencyHz + delta)) });

// Which digit of the frequency box is under the mouse, as its value in Hz (1, 10 ... 10 000 000), or null.
let measure = null;
function digitPlace(input, clientX) {
  const st = getComputedStyle(input);
  measure ??= document.createElement('canvas').getContext('2d');
  measure.font = `${st.fontStyle} ${st.fontWeight} ${st.fontSize} ${st.fontFamily}`;
  const spacing = parseFloat(st.letterSpacing) || 0;
  const text = input.value;
  let x = clientX - input.getBoundingClientRect().left - parseFloat(st.borderLeftWidth) - parseFloat(st.paddingLeft) + input.scrollLeft;
  for (let i = 0; i < text.length; i++) {
    x -= measure.measureText(/\d/.test(text[i]) ? '0' : text[i]).width + spacing;   // the digits are drawn equally wide
    if (x < 0) {
      if (!/\d/.test(text[i])) return null;
      return 10 ** (text.slice(i + 1).replace(/\D/g, '').length);
    }
  }
  return null;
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
  volume: { max: LEVEL_MAX.volume, text: v => v + '%' },
  rfGain: { max: LEVEL_MAX.rfGain, text: v => v + '%' },
  squelch: { max: LEVEL_MAX.squelch, text: v => v === 0 ? 'off' : 'S' + v },
  noiseBlanker: { max: LEVEL_MAX.noiseBlanker, text: v => v === 0 ? 'off' : String(v) },
};

function setLevel(key, v) {
  setQuick({ [key]: Math.max(0, Math.min(LEVELS[key].max, Math.round(v))) });
}

// RIT offset, in 10 Hz steps up to 9.99 kHz each way (RxSettings.MaxRitHz).
const ritText = hz => (hz > 0 ? '+' : hz < 0 ? '−' : '') + Math.abs(hz) + ' Hz';
// Moving the offset also switches RIT on; otherwise the number would change but not the receiver.
const moveRit = dir => setQuick({ rit: true, ritHz: Math.max(-9990, Math.min(9990, state.settings.ritHz + 10 * dir)) });

const nextIn = (list, value, dir) => {
  const i = list.indexOf(value);
  return list[Math.max(0, Math.min(list.length - 1, (i < 0 ? 0 : i) + dir))];
};

// Band buttons go back to where you last were on that band (the app's band stack).
async function pickBand(name) {
  delete quick.frequencyHz;
  const r = await post('/api/band', { name });
  if (r && state) { state.settings = await r.json(); render(); }
}

// ---- VFO A and B ----
// Anything still waiting to be sent belongs to the VFO being left, so it goes first.
let vfoChanges = 0;                 // so poll() can drop a reply that is older than the change
async function changeVfo(url, body) {
  await sendQuick();
  await sendTune();
  if (!await post(url, body)) return;
  vfoChanges++;
  state = await (await fetch('/api/state')).json();
  render();
}

// ---- Memories ----
async function recallMemory(id) {
  delete quick.frequencyHz;
  const r = await post(`/api/memories/${id}/recall`);
  if (r && state) { state.settings = await r.json(); render(); }
}
async function saveMemory() {
  const name = prompt('Name for this memory (leave it blank to use the frequency):', '');
  if (name === null) return;
  const r = await post('/api/memories', { name });
  if (r) state.memories = [...state.memories, await r.json()], render();
}
async function renameMemory(id) {
  const m = state.memories.find(x => x.id === id);
  const name = m && prompt('New name:', m.name);
  if (name == null) return;
  if (await post(`/api/memories/${id}`, { name }, 'PUT')) refreshMemories();
}
async function deleteMemory(id) {
  const m = state.memories.find(x => x.id === id);
  if (!m || !confirm(`Delete memory "${m.name}"?`)) return;
  if (await post(`/api/memories/${id}`, null, 'DELETE')) refreshMemories();
}
async function refreshMemories() {
  state.memories = await (await fetch('/api/memories')).json();
  render();
}

function memoriesListHtml(s) {
  if (!state.memories.length) return '<li class="mem-empty dim">None yet. Tune to a station, then Save current.</li>';
  return state.memories.map(m => {
    const here = m.frequencyHz === s.frequencyHz && m.mode === s.mode;
    const what = `${formatMHz(m.frequencyHz)} ${m.mode} ${filterText(m.filterHz)}`;
    return `<li class="${here ? 'active' : ''}">
      <button class="mem-go" data-mem-recall="${m.id}" title="Go to ${esc(m.name)}: ${what}">
        <span class="mem-name">${esc(m.name)}</span><span class="mem-what">${what}</span></button>
      <button class="mem-btn" data-mem-rename="${m.id}" aria-label="Rename ${esc(m.name)}" title="Rename">✎</button>
      <button class="mem-btn" data-mem-delete="${m.id}" aria-label="Delete ${esc(m.name)}" title="Delete">×</button>
    </li>`;
  }).join('');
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
  else if (d.ritMove) moveRit(+d.ritMove);
  else if ('ritClear' in d) setQuick({ ritHz: 0 });
  else if (d.key) pressKey(d.key);
  else if (d.vfo) changeVfo('/api/vfo', { name: d.vfo });
  else if ('vfoCopy' in d) changeVfo('/api/vfo/copy');
  else if ('memSave' in d) saveMemory();
  else if (d.memRecall) recallMemory(+d.memRecall);
  else if (d.memRename) renameMemory(+d.memRename);
  else if (d.memDelete) deleteMemory(+d.memDelete);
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
  } else if (e.target.closest('[data-rit-wheel]')) {
    e.preventDefault();
    moveRit(up);
  } else if ('freq' in e.target.dataset && document.activeElement !== e.target
    && digitPlace(e.target, e.clientX) !== null) {
    e.preventDefault();
    tuneHz(up * digitPlace(e.target, e.clientX));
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

// ---- Transmit strip: the same in every view ----

const UNLOCK_WARNING = `Unlock transmit?

After this, WSJT-X or any other program connected to the CAT port can make the radio transmit.

This has only been tested with a simulated radio, never a real Pegasus. Use a dummy load and low power, watch the radio, and be ready to switch it off.`;

let txQuick = {}, txTimer = null;
function setTransmit(patch) {
  for (const k in patch) { state.transmit.settings[k] = patch[k]; touch('tx.' + k); }
  Object.assign(txQuick, patch);
  renderTransmit();
  txTimer ??= setTimeout(() => { const p = txQuick; txQuick = {}; txTimer = null; post('/api/transmit/settings', p); }, 80);
}

function buildTransmit() {
  $('txUnlock').onclick = () => {
    if (state?.transmit.unlocked) post('/api/transmit/stop');
    else if (confirm(UNLOCK_WARNING)) post('/api/transmit/unlock', { confirm: true });
  };
  $('txStop').onclick = () => post('/api/transmit/stop');
  $('txPower').oninput = e => setTransmit({ powerPercent: +e.target.value });
  $('txAudio').oninput = e => setTransmit({ audioGain: +e.target.value });
  $('catNetwork').onchange = e => {
    if (e.target.checked && !confirm('Allow any device on your network to use the CAT port? While transmit is unlocked it could key the radio.')) e.target.checked = false;
    else setTransmit({ allowNetwork: e.target.checked });
  };
}

function renderTransmit() {
  const t = state.transmit, c = state.cat, tx = t.settings;
  $('txStrip').className = 'tx' + (t.keyed ? ' keyed' : t.unlocked ? ' unlocked' : '');
  $('txUnlock').textContent = t.unlocked ? 'Lock transmit' : 'Unlock transmit';
  $('txUnlock').disabled = !t.unlocked && state.stage !== 'Radio';
  $('txState').textContent = t.keyed ? `TRANSMITTING ${t.seconds} s, ${t.forward} W forward, ${t.reflected} W reflected`
    : !t.unlocked ? 'Transmit locked'
    : t.blocked ? 'Can’t transmit here: ' + t.blocked
    : `Ready to transmit on ${formatMHz(t.frequencyHz)}${t.split ? ' (split)' : ''}`;
  $('txPower').value = tx.powerPercent;
  $('txPowerText').textContent = tx.powerPercent + '%';
  $('txAudio').value = tx.audioGain;
  $('txAudioText').textContent = tx.audioGain;
  $('catNetwork').checked = tx.allowNetwork;
  $('catState').textContent = !c ? '' : !c.listening ? 'WSJT-X port: ' + (c.problem || 'starting')
    : `WSJT-X port ${c.port}: ${c.clients === 0 ? 'nothing' : c.clients === 1 ? '1 program' : c.clients + ' programs'} connected`;
}

// ---- Choosing a view and a display colour; kept in this browser ----

function showView(name) {
  if (!VIEWS[name]) name = 'standard';
  document.body.dataset.view = name;
  $('viewPick').value = name;
  view.innerHTML = VIEWS[name].html();
  view.querySelectorAll('[data-segs]').forEach(el => { el.innerHTML = '<i></i>'.repeat(15); });
  $('colours').hidden = !VIEWS[name].lcd;
  store.put('layout', name);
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

const esc = t => String(t).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/"/g, '&quot;');

// Dial needle and peak mark. The peak holds for 1.5 s, then falls back to the needle.
let peak = 0, peakAt = 0;
function drawDial() {
  const f = dialFraction(state.stage === 'Radio' ? state.sUnits : null), now = Date.now();
  if (f >= peak || now - peakAt > 1500) { peak = f; peakAt = now; }
  view.querySelectorAll('[data-needle]').forEach(el => { el.style.transform = `rotate(${dialAngle(f)}deg)`; });
  view.querySelectorAll('[data-peak]').forEach(el => { el.style.transform = `rotate(${dialAngle(peak)}deg)`; });
}

function render() {
  const s = state.settings;
  const connected = state.stage === 'Radio';
  $('stage').textContent = state.status;
  $('stage').className = 'stage ' + state.stage;
  $('connect').disabled = state.stage === 'Starting' || state.stage === 'Monitor' || connected;
  $('disconnect').disabled = state.stage === 'Disconnected';
  view.classList.toggle('offline', !connected);
  const voice = s.mode === 'AM' || s.mode === 'FM';
  // NR and notch work in SSB and CW only (guide p21).
  const usable = k => !(voice && (k === 'noiseReduction' || k === 'autoNotch'));
  const agcName = (AGCS.find(a => a[0] === s.agc) || AGCS[1])[1];

  const shows = {
    mode: s.mode, filter: s.filterHz, step: stepText(s.stepHz), sLabel: state.sLabel, ritHz: ritText(s.ritHz),
    agcTag: 'AGC-' + agcName[0], agcLong: 'AGC ' + agcName.toUpperCase(),
    entry: entry ? entry + '_' : state.keypadEntry ? '302: ' + state.keypadEntry : 'MHz',
  };
  const other = state.otherVfo;
  shows.vfo = state.vfo;
  shows['vfo' + state.vfo] = `${formatMHz(s.frequencyHz)} ${s.mode}`;
  shows['vfo' + (state.vfo === 'A' ? 'B' : 'A')] = `${formatMHz(other.frequencyHz)} ${other.mode}`;
  shows.vfoCopy = state.vfo === 'A' ? 'Copy A to B' : 'Copy B to A';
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
  on('[data-vfo]', d => d.vfo === state.vfo);
  on('[data-mode]', d => d.mode === s.mode);
  on('[data-step]', d => +d.step === s.stepHz);
  on('[data-filter]', d => +d.filter === s.filterHz);
  on('[data-agc]', d => +d.agc === s.agc);
  on('[data-toggle]', d => !!s[d.toggle] && usable(d.toggle));
  on('[data-band]', d => { const b = BANDS.find(x => x[0] === d.band); return b && s.frequencyHz >= b[3] && s.frequencyHz <= b[4]; });
  view.querySelectorAll('[data-toggle="noiseReduction"], [data-toggle="autoNotch"]').forEach(b => { b.disabled = voice; });
  view.querySelectorAll('[data-tag]').forEach(t => {
    const k = t.dataset.tag;
    t.classList.toggle('on', k === 'noiseBlanker' ? s.noiseBlanker > 0 : !!s[k] && usable(k));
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
  drawDial();

  view.querySelectorAll('[data-mem-list]').forEach(el => {
    const html = memoriesListHtml(s);
    if (el.dataset.last !== html) { el.innerHTML = html; el.dataset.last = html; }
  });

  renderTransmit();
  $('keypad302').textContent = state.keypadEntry ? '302 keypad: ' + state.keypadEntry : '';
  $('messages').innerHTML = state.messages.map(m => `<li>${esc(m)}</li>`).join('');
}

async function poll() {
  try {
    const changes = vfoChanges;
    const now = await (await fetch('/api/state')).json();
    if (changes === vfoChanges) {
      // Keep values the user has just changed until the app has caught up.
      const was = state;
      state = now;
      if (was) {
        const s = state.settings; state.settings = was.settings; adopt(s);
        const tx = state.transmit.settings;
        for (const k in tx) if (busy('tx.' + k)) tx[k] = was.transmit.settings[k];
      }
      render();
    }
  } catch {
    $('stage').textContent = 'The app is not running';
    $('stage').className = 'stage Error';
  }
  setTimeout(poll, 300);
}

// A view can also be chosen in the address: /?view=standard, panel, modern or mixed.
// The choice is kept as "layout"; up to v0.1.0-pre5 it was "view", so everyone sees Standard once.
buildHeader();
buildTransmit();
showColour(store.get('colour', 'Amber'));
fetch('/api/bands').then(r => r.json()).catch(() => []).then(bands => {
  BANDS = bands.map(b => [b.name, b.startHz, b.mode, b.lowHz, b.highHz]);
  showView(new URLSearchParams(location.search).get('view') || store.get('layout', 'standard'));
});
fetch('/api/version').then(r => r.text()).then(v => { $('version').textContent = v.replace(/"/g, ''); });
fetch('/api/state').then(r => r.json()).then(s => { state = s; render(); return loadPorts(); }).then(poll);
$('port').onfocus = loadPorts;
