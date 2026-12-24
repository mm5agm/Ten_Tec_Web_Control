// Ten-Tec Web Control: the page layouts ("views"), as HTML templates.
// They hold no logic. app.js finds the controls by their data- attributes,
// so every view drives the radio the same way:
//   data-mode, data-band, data-step, data-filter, data-agc   pick a value
//   data-toggle="noiseReduction|autoNotch|attenuator"        on/off
//   data-tune="-1|1"        tune by steps      data-wheel     mouse wheel tunes
//   data-rit-move="-1|1", data-rit-clear, data-rit-wheel     the RIT offset
//   data-knob / data-slider = a setting name   data-show      text filled in
//   data-vfo="A|B", data-vfo-copy      VFO A and B
//   data-dial      the S-meter dial              data-mem-*     the memory list
'use strict';

const MODES = ['LSB', 'USB', 'CW', 'AM', 'FM'];
// The Pegasus's filters (guide table 3), widest first.
const FILTERS = [8000, 6000, 5700, 5400, 5100, 4800, 4500, 4200, 3900, 3600, 3300, 3000, 2850, 2700, 2550, 2400,
  2250, 2100, 1950, 1800, 1650, 1500, 1350, 1200, 1050, 900, 750, 675, 600, 525, 450, 375, 330, 300];
// The quick filter buttons. Every width is still in the "More" list.
const QUICK_FILTERS = { LSB: [1800, 2100, 2400, 2700], USB: [1800, 2100, 2400, 2700], CW: [300, 525, 750, 1200],
  AM: [4200, 5100, 6000, 8000], FM: [6000, 8000] };
const STEPS = [10, 50, 100, 500, 1000, 2500, 5000, 10000];
// Band buttons: name, start frequency, mode, band edges (for lighting the button).
// Filled from the app (/api/bands, Bands.cs) before a view is drawn.
let BANDS = [];
const LEVEL_MAX = { volume: 100, rfGain: 100, squelch: 19, noiseBlanker: 7 };
const AGCS = [[1, 'Slow'], [2, 'Med'], [3, 'Fast']];
// Display colours for the LCD (every view but Modern).
const COLOURS = {
  Amber: { bg: '#e2a03a', ink: '#2a1802', hot: '#7a1d06', accent: '#f0a830' },
  Green: { bg: '#9fd86b', ink: '#142a06', hot: '#6b0f0f', accent: '#7fd65a' },
  Blue: { bg: '#1d4f8f', ink: '#e8f2ff', hot: '#ffb0a0', accent: '#4ea1ff' },
  White: { bg: '#e6eaee', ink: '#14181c', hot: '#a3140a', accent: '#d0d8e0' },
  Red: { bg: '#1a0505', ink: '#ff5040', hot: '#ffd0c0', accent: '#ff5a48' },
};

const stepText = s => s >= 1000 ? (s / 1000) + ' kHz' : s + ' Hz';
const filterText = w => w >= 1000 ? (w / 1000) + 'k' : String(w);

// The amber (or chosen colour) display. Standard leaves out its bar meter, because the dial is beside it.
function lcdHtml(withMeter = true) {
  return `
  <div class="lcd" data-wheel>
    <div class="lcd-top">
      <span>VFO <span data-show="vfo"></span></span>
      <span class="lcd-mode" data-show="mode"></span>
      <span>BW <span data-show="filter"></span></span>
      <span>STEP <span data-show="step"></span></span>
      <span class="grow"></span>
      <span class="tag on" data-show="agcTag"></span>
      <span class="tag" data-tag="rit">RIT <span data-show="ritHz"></span></span>
      <span class="tag" data-tag="noiseBlanker">NB</span>
      <span class="tag" data-tag="noiseReduction">NR</span>
      <span class="tag" data-tag="autoNotch">NTCH</span>
      <span class="tag" data-tag="attenuator">ATT</span>
    </div>
    <div class="lcd-freq">
      <input class="freq" data-freq inputmode="decimal" spellcheck="false" aria-label="Frequency"
        title="Type a frequency in MHz or kHz, then Enter. Scroll the mouse wheel over the display to tune.">
      <span class="lcd-unit">MHz</span>
    </div>${withMeter ? `
    <div class="lcd-meter" title="S-meter">
      <div class="segs" data-segs></div>
      <div class="scale"><span>S 1</span><span>3</span><span>5</span><span>7</span><span>9</span><span>+20</span><span>+40</span><span>+60 dB</span></div>
    </div>` : ''}
  </div>`;
}

// The S-meter dial. S0-S9 take the left 60 % of the arc, S9 to +60 dB the rest (6 dB per S unit above S9).
const DIAL = { cx: 110, cy: 118, r: 92, sweep: 100 };
function dialFraction(s) {
  if (s == null || !isFinite(s)) return 0;
  return s <= 9 ? Math.max(0, s) / 9 * 0.6 : 0.6 + Math.min(10, s - 9) / 10 * 0.4;
}
const dialAngle = f => -DIAL.sweep / 2 + f * DIAL.sweep;
function dialPoint(f, r) {
  const a = dialAngle(f) * Math.PI / 180;
  return [DIAL.cx + r * Math.sin(a), DIAL.cy - r * Math.cos(a)];
}
function dialHtml() {
  const { cx, cy, r } = DIAL;
  const arc = (f0, f1, cls) => {
    const [x0, y0] = dialPoint(f0, r), [x1, y1] = dialPoint(f1, r);
    return `<path class="${cls}" d="M${x0.toFixed(1)} ${y0.toFixed(1)} A${r} ${r} 0 0 1 ${x1.toFixed(1)} ${y1.toFixed(1)}"/>`;
  };
  const marks = [[1, '1'], [3, '3'], [5, '5'], [7, '7'], [9, '9'], [9 + 20 / 6, '+20'], [9 + 40 / 6, '+40'], [19, '+60']];
  const ticks = marks.map(([s, label]) => {
    const f = dialFraction(s), [x0, y0] = dialPoint(f, r - 2), [x1, y1] = dialPoint(f, r + 8), [tx, ty] = dialPoint(f, r + 20);
    const hot = s > 9 ? ' hot' : '';
    return `<line class="tick${hot}" x1="${x0.toFixed(1)}" y1="${y0.toFixed(1)}" x2="${x1.toFixed(1)}" y2="${y1.toFixed(1)}"/>` +
      `<text class="tick-label${hot}" x="${tx.toFixed(1)}" y="${ty.toFixed(1)}">${label}</text>`;
  }).join('');
  return `
  <div class="dial" title="S-meter. The small mark shows the peak of the last second or two.">
    <svg viewBox="0 0 220 132" role="img" aria-label="S-meter">
      ${arc(0, 0.6, 'scale-arc')}${arc(0.6, 1, 'scale-arc hot')}${ticks}
      <text class="dial-s" x="14" y="124">S</text>
      <g data-peak style="transform-origin:${cx}px ${cy}px"><path class="peak" d="M${cx - 4} ${cy - r - 4} L${cx + 4} ${cy - r - 4} L${cx} ${cy - r + 6}Z"/></g>
      <g data-needle class="needle-turn" style="transform-origin:${cx}px ${cy}px"><line class="needle" x1="${cx}" y1="${cy}" x2="${cx}" y2="${cy - r + 4}"/></g>
      <circle class="hub" cx="${cx}" cy="${cy}" r="7"/>
    </svg>
    <span class="dial-read" data-show="sLabel"></span>
  </div>`;
}

// The memory list. The app keeps the memories (the Pegasus has none); app.js fills the list.
function memoriesHtml() {
  return `
  <div class="mem">
    <div class="mem-top">
      <span class="cap">MEMORIES</span>
      <button class="chip mem-save" data-mem-save title="Save the frequency, mode and filter as a new memory">+ Save current</button>
    </div>
    <ol class="mem-list" data-mem-list></ol>
  </div>`;
}

// RIT: moves the receive frequency only; the dial frequency stays put.
function ritHtml(button) {
  return `
      <div class="rit-row" data-rit-wheel>
        ${button}
        <button class="sq" data-rit-move="-1" aria-label="RIT down 10 Hz" title="RIT down 10 Hz">−</button>
        <span class="rit-value" data-show="ritHz" title="Scroll the mouse wheel here: 10 Hz a notch"></span>
        <button class="sq" data-rit-move="1" aria-label="RIT up 10 Hz" title="RIT up 10 Hz">+</button>
        <button class="chip" data-rit-clear title="Set the RIT offset back to zero">Clear</button>
      </div>`;
}

const ledButton = (attr, value, label) =>
  `<button class="ledbtn" ${attr}="${value}"><span class="led"></span>${label}</button>`;

function knobHtml(key, label, help) {
  return `
  <div class="knob-wrap">
    <button class="knob small" data-knob="${key}" aria-label="${label}: ${help}" title="${help}">
      <span class="knob-turn"><span class="knob-pointer"></span></span>
    </button>
    <span class="knob-label">${label}</span>
    <span class="knob-value" data-show="${key}"></span>
  </div>`;
}

const KEYPAD = ['F1', 'F2', 'CLR', '1', '2', '3', '4', '5', '6', '7', '8', '9', '.', '0', 'ENT'];
const keypadHtml = () => `
      <div class="lcd-small" data-show="entry"></div>
      <div class="keys">${KEYPAD.map(k => `<button class="key${k.length > 1 ? ' fn' : ''}${k === 'ENT' ? ' ent' : ''}" data-key="${k}">${k}</button>`).join('')}</div>
      <span class="pa-help">Type MHz, then ENT. F1 changes the step, F2 the mode. The same keys as the 302 keypad.</span>`;

const chip = (attr, value, label) => `<button class="chip" ${attr}="${value}">${label}</button>`;
const slider = (key, label) => `
    <label class="slide"><span class="slide-top"><span>${label}</span><span class="dim" data-show="${key}"></span></span>
      <input type="range" min="0" max="${LEVEL_MAX[key]}" data-slider="${key}"></label>`;
const modeAndFilterHtml = () => `
          <span class="cap">MODE</span>
          <div class="chips">${MODES.map(m => chip('data-mode', m, m)).join('')}</div>
          <span class="cap">FILTER</span>
          <div class="chips" data-quickfilters></div>
          <label class="more dim">More <select data-filter-list aria-label="Filter width">
            ${FILTERS.map(f => `<option value="${f}">${f} Hz</option>`).join('')}</select></label>`;
const bandsHtml = () => `
          <span class="cap">BAND</span>
          <div class="chips bands">${BANDS.map(b => chip('data-band', b[0], b[0] + ' m')).join('')}</div>`;
const slidersHtml = () => `
        <span class="cap">AUDIO AND GAIN</span>
        ${slider('volume', 'Volume')}
        ${slider('rfGain', 'RF gain')}
        ${slider('squelch', 'Squelch')}
        ${slider('noiseBlanker', 'Noise blanker')}`;
const agcAndDspHtml = () => `
        <span class="cap">AGC</span>
        <div class="chips">${AGCS.map(a => chip('data-agc', a[0], a[1])).join('')}</div>
        <span class="cap">DSP</span>
        <div class="chips">
          ${chip('data-toggle', 'noiseReduction', 'NR')}
          ${chip('data-toggle', 'autoNotch', 'Notch')}
          ${chip('data-toggle', 'attenuator', 'ATT')}
        </div>`;
const stepsHtml = () => STEPS.map(s => chip('data-step', s, stepText(s))).join('');
const lcdStepRow = () => `
      <div class="step-row">
        <button class="sq" data-tune="-1" aria-label="Tune down one step" title="Tune down one step">‹</button>
        <span class="dim">Step</span>${stepsHtml()}
        <button class="sq" data-tune="1" aria-label="Tune up one step" title="Tune up one step">›</button>
      </div>`;

// The default: the parts of the other three that people liked. LCD with the S-meter dial beside it,
// VFO A and B, buttons, sliders, the number keypad and the memories. No knobs.
function standardView() {
  const vfo = n => `<button class="chip vfo" data-vfo="${n}" title="Use VFO ${n}"><b>${n}</b><span data-show="vfo${n}"></span></button>`;
  return `
  <div class="std">
    <section class="card std-top">
      <div class="std-display">${lcdHtml(false)}${dialHtml()}</div>
      <div class="std-row">
        <div class="vfos">${vfo('A')}${vfo('B')}
          <button class="chip" data-vfo-copy title="Copy the VFO in use to the other one"><span data-show="vfoCopy"></span></button></div>
        ${ritHtml(chip('data-toggle', 'rit', 'RIT'))}
      </div>${lcdStepRow()}
    </section>
    <div class="std-cards">
      <section class="card">${modeAndFilterHtml()}${bandsHtml()}</section>
      <section class="card">${slidersHtml()}${agcAndDspHtml()}</section>
      <section class="card std-keys"><span class="cap">KEYPAD</span>${keypadHtml()}</section>
      <section class="card">${memoriesHtml()}</section>
    </div>
  </div>`;
}

// A: like the front of a radio. LCD, lit buttons, a tuning knob, small knobs, a keypad.
function panelView() {
  const knobHelp = 'click the left half to turn it down, the right half to turn it up, or use the mouse wheel';
  return `
  <div class="pa">
    <div class="pa-left">
      ${lcdHtml()}
      <div class="pa-row">${MODES.map(m => ledButton('data-mode', m, m)).join('')}</div>
      <div class="pa-row">${BANDS.map(b => ledButton('data-band', b[0], b[0] + ' m')).join('')}</div>
      <div class="pa-row">
        <button class="ledbtn on" data-agc-cycle><span class="led"></span><span data-show="agcLong"></span></button>
        ${ledButton('data-toggle', 'noiseReduction', 'NR')}
        ${ledButton('data-toggle', 'autoNotch', 'NOTCH')}
        ${ledButton('data-toggle', 'attenuator', 'ATT')}
        <span class="pa-pair">
          <button class="sq" data-filter-move="-1" aria-label="Narrower filter" title="Narrower filter">−</button>
          <span class="pa-cap">FILTER</span>
          <button class="sq" data-filter-move="1" aria-label="Wider filter" title="Wider filter">+</button>
        </span>
      </div>
      ${ritHtml(ledButton('data-toggle', 'rit', 'RIT'))}
    </div>

    <div class="pa-mid">
      <button class="knob main" data-mainknob aria-label="Tuning knob: drag it round, click the left half to tune down or the right half to tune up, or use the mouse wheel"
        title="Drag round, click a half, or use the mouse wheel">
        <span class="knob-turn"><span class="knob-dimple"></span></span>
      </button>
      <span class="pa-cap">MAIN TUNING</span>
      <span class="pa-pair">
        <button class="sq" data-step-move="-1" aria-label="Smaller step" title="Smaller step">−</button>
        <span class="pa-step">STEP <span data-show="step"></span></span>
        <button class="sq" data-step-move="1" aria-label="Bigger step" title="Bigger step">+</button>
      </span>
      <div class="pa-knobs">
        ${knobHtml('volume', 'AF GAIN', knobHelp)}
        ${knobHtml('rfGain', 'RF GAIN', knobHelp)}
        ${knobHtml('squelch', 'SQUELCH', knobHelp)}
        ${knobHtml('noiseBlanker', 'BLANKER', knobHelp)}
      </div>
    </div>

    <div class="pa-right">
      ${dialHtml()}
      <span class="pa-cap">KEYPAD</span>${keypadHtml()}
    </div>

    <div class="pa-mem">${memoriesHtml()}</div>
  </div>`;
}

// B (modern) and C (mixed): cards and sliders. Mixed swaps B's plain frequency for the LCD.
function cardsView(withLcd) {
  const display = withLcd ? `
      ${lcdHtml()}${lcdStepRow()}` : `
      <div class="big-row">
        <button class="sq big" data-tune="-1" aria-label="Tune down one step" title="Tune down one step">‹</button>
        <span class="big-freq" data-wheel>
          <input class="freq" data-freq inputmode="decimal" spellcheck="false" aria-label="Frequency"
            title="Type a frequency in MHz or kHz, then Enter. Scroll the mouse wheel over it to tune.">
          <span class="dim">MHz</span>
        </span>
        <button class="sq big" data-tune="1" aria-label="Tune up one step" title="Tune up one step">›</button>
      </div>
      <div class="meter-row" title="S-meter">
        <span class="s-label" data-show="sLabel"></span>
        <div class="sbar"><div class="sbar-fill" data-bar></div></div>
        <span class="dim"><span data-show="mode"></span> · <span data-show="filter"></span> Hz</span>
      </div>
      <div class="step-row"><span class="dim">Step</span>${stepsHtml()}</div>`;
  return `
  <div class="cards">
    <div class="cards-main">
      <section class="card">${display}${ritHtml(chip('data-toggle', 'rit', 'RIT'))}</section>
      <div class="cards-row">
        <section class="card fixed">${modeAndFilterHtml()}</section>
        <section class="card grow">${bandsHtml()}</section>
      </div>
    </div>
    <aside class="cards-side">
      <section class="card">${dialHtml()}</section>
      <section class="card">${slidersHtml()}</section>
      <section class="card">${agcAndDspHtml()}</section>
      <section class="card">${memoriesHtml()}</section>
    </aside>
  </div>`;
}

const VIEWS = {
  standard: { name: 'Standard', lcd: true, html: standardView },
  panel: { name: 'Front panel', lcd: true, html: panelView },
  modern: { name: 'Modern', lcd: false, html: () => cardsView(false) },
  mixed: { name: 'Mixed', lcd: true, html: () => cardsView(true) },
};
