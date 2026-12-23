// Ten-Tec Web Control, stage 1 page. Polls the app for the radio's state and
// sends only receive settings. Nothing here can make the radio transmit.
'use strict';

const $ = id => document.getElementById(id);
const MODES = ['USB', 'LSB', 'CW', 'AM', 'FM'];
const FILTERS = [8000, 6000, 5700, 5400, 5100, 4800, 4500, 4200, 3900, 3600, 3300, 3000, 2850, 2700, 2550, 2400,
  2250, 2100, 1950, 1800, 1650, 1500, 1350, 1200, 1050, 900, 750, 675, 600, 525, 450, 375, 330, 300];
// Band buttons: name, start frequency, mode.
const BANDS = [['160', 1840000, 'LSB'], ['80', 3700000, 'LSB'], ['60', 5357000, 'USB'], ['40', 7100000, 'LSB'],
  ['30', 10120000, 'CW'], ['20', 14200000, 'USB'], ['17', 18110000, 'USB'], ['15', 21200000, 'USB'],
  ['12', 24940000, 'USB'], ['10', 28500000, 'USB']];

let state = null;
const busyUntil = {};               // element id -> time; don't overwrite a control the user is moving
const touch = id => { busyUntil[id] = Date.now() + 1500; };
const busy = id => (busyUntil[id] || 0) > Date.now();

async function post(url, body) {
  const r = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body ?? {}) });
  if (!r.ok) alert(await r.text());
  return r;
}
const set = patch => post('/api/settings', patch);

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

function build() {
  $('modes').innerHTML = MODES.map(m => `<button data-mode="${m}">${m}</button>`).join('');
  $('filter').innerHTML = FILTERS.map(f => `<option value="${f}">${f >= 1000 ? (f / 1000) + ' kHz' : f + ' Hz'}</option>`).join('');
  $('bands').innerHTML = BANDS.map(b => `<button data-band="${b[0]}">${b[0]}m</button>`).join('');

  $('connect').onclick = () => post('/api/connect', { port: $('port').value });
  $('disconnect').onclick = () => post('/api/disconnect');

  document.querySelectorAll('[data-steps]').forEach(b => b.onclick = () => post('/api/tune', { steps: +b.dataset.steps }));
  $('step').onchange = e => set({ stepHz: +e.target.value });
  $('modes').onclick = e => { const m = e.target.dataset.mode; if (m) set({ mode: m }); };
  $('filter').onchange = e => set({ filterHz: +e.target.value });
  $('bands').onclick = e => {
    const b = BANDS.find(x => x[0] === e.target.dataset.band);
    if (b) set({ mode: b[2] }).then(() => set({ frequencyHz: b[1] }));
  };
  $('agc').onclick = e => { const a = e.target.dataset.agc; if (a) set({ agc: +a }); };
  $('nr').onclick = () => set({ noiseReduction: !state.settings.noiseReduction });
  $('an').onclick = () => set({ autoNotch: !state.settings.autoNotch });
  $('att').onclick = () => set({ attenuator: !state.settings.attenuator });

  for (const [id, key] of [['volume', 'volume'], ['rfGain', 'rfGain'], ['squelch', 'squelch'], ['nb', 'noiseBlanker']]) {
    const el = $(id);
    el.oninput = () => { touch(id); el.nextElementSibling.value = el.value; set({ [key]: +el.value }); };
  }

  const freq = $('freq');
  freq.onfocus = () => freq.select();
  freq.onkeydown = e => {
    if (e.key === 'Enter') {
      const hz = parseFreq(freq.value);
      if (hz) set({ frequencyHz: hz });
      freq.blur();
    } else if (e.key === 'Escape') freq.blur();
  };
  freq.onwheel = e => { e.preventDefault(); post('/api/tune', { steps: e.deltaY < 0 ? 1 : -1 }); };
}

async function loadPorts() {
  const ports = await (await fetch('/api/ports')).json();
  const sel = $('port');
  const keep = sel.value || (state && state.port);
  sel.innerHTML = ports.map(p => `<option>${p}</option>`).join('');
  if (keep && ports.includes(keep)) sel.value = keep;
}

function sWidth(s) {
  if (s == null) return 0;
  return s <= 9 ? s / 9 * 56 : Math.min(100, 56 + (s - 9) / 10 * 44);
}

function render() {
  const s = state.settings;
  const connected = state.stage === 'Radio';
  $('stage').textContent = state.status;
  $('stage').className = 'stage ' + state.stage;
  $('connect').disabled = state.stage === 'Starting' || state.stage === 'Monitor' || connected;
  $('disconnect').disabled = state.stage === 'Disconnected';
  document.querySelector('.panel').classList.toggle('offline', !connected);

  if (document.activeElement !== $('freq')) $('freq').value = formatMHz(s.frequencyHz);
  $('modeShow').textContent = s.mode;
  $('meterFill').style.width = sWidth(state.sUnits) + '%';
  $('sLabel').textContent = state.sLabel;

  $('step').value = s.stepHz;
  $('filter').value = s.filterHz;
  document.querySelectorAll('[data-mode]').forEach(b => b.classList.toggle('active', b.dataset.mode === s.mode));
  document.querySelectorAll('[data-agc]').forEach(b => b.classList.toggle('active', +b.dataset.agc === s.agc));
  $('nr').classList.toggle('active', s.noiseReduction);
  $('an').classList.toggle('active', s.autoNotch);
  $('att').classList.toggle('active', s.attenuator);
  // NR and notch work in SSB and CW only (guide p21).
  $('nr').disabled = $('an').disabled = s.mode === 'AM' || s.mode === 'FM';

  for (const [id, v] of [['volume', s.volume], ['rfGain', s.rfGain], ['squelch', s.squelch], ['nb', s.noiseBlanker]]) {
    if (busy(id)) continue;
    $(id).value = v;
    $(id).nextElementSibling.value = id === 'squelch' && v === 0 ? 'off' : id === 'nb' && v === 0 ? 'off' : v;
  }

  $('keypad').textContent = state.keypadEntry ? '302: ' + state.keypadEntry : '';
  $('messages').innerHTML = state.messages.map(m => `<li>${m.replace(/&/g, '&amp;').replace(/</g, '&lt;')}</li>`).join('');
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

build();
fetch('/api/version').then(r => r.text()).then(v => { $('version').textContent = v.replace(/"/g, ''); });
fetch('/api/state').then(r => r.json()).then(s => { state = s; return loadPorts(); }).then(poll);
$('port').onfocus = loadPorts;
