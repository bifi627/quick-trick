// Simulated playtest for the board runner prototype.
// Runs a set of defined player groups against the game's own rules and prints a score comparison.
// The rules are read from the <script id="sim"> block of the prototype's index.html, so this always tests the current build.
//
//   node playtest.js path/to/index.html            run all groups, compare with baseline.json if present
//   node playtest.js path/to/index.html --save     also store the results as the new baseline.json
//   node playtest.js path/to/index.html --runs=400 change the number of runs per group (default 200)
//
// These are bots with assumed human limits, not people. Use the numbers to compare builds and groups, not to predict real scores.
const fs = require('fs'), path = require('path');
const args = process.argv.slice(2), file = args.find(a => !a.startsWith('--'));
if (!file) { console.error('usage: node playtest.js path/to/index.html [--save] [--runs=N]'); process.exit(1); }
const RUNS = +(args.find(a => a.startsWith('--runs=')) || '--runs=200').split('=')[1];
eval(fs.readFileSync(file, 'utf8').match(/<script id="sim">([\s\S]*?)<\/script>/)[1]);
const { createSim, TRICKS, RAMPS, CFG } = globalThis.BoardSim;

// ---- Skill: how well the hands and eyes work. react = seconds between decisions, steer = slope widths per second,
// aim = steering error, airNoise = how far off the player's sense of remaining airtime is (0.12 = about 12%).
const SKILL = {
  novice:  { react: 0.35, steer: 1.8, aim: 0.08, airNoise: 0.25, swipe: 0.30 },
  regular: { react: 0.22, steer: 2.2, aim: 0.04, airNoise: 0.12, swipe: 0.22 },
  expert:  { react: 0.16, steer: 2.8, aim: 0.02, airNoise: 0.05, swipe: 0.16 },
  perfect: { react: 0.05, steer: 3.0, aim: 0,    airNoise: 0,    swipe: 0 }
};
// ---- Goals: what the player steers toward (positive) or away from (negative), and how wide a berth obstacles get.
const GOALS = {
  balanced: { hz: 0.06, rampW: 6,    bigRamp: 1,   coinW: 2,   heartW: 8,  railW: 3 },
  coins:    { hz: 0.08, rampW: -1.5, bigRamp: 1,   coinW: 6,   heartW: 10, railW: 2 },
  distance: { hz: 0.12, rampW: -4,   bigRamp: 1,   coinW: 0,   heartW: 10, railW: 0 },
  tricks:   { hz: 0.04, rampW: 10,   bigRamp: 1.6, coinW: 0.5, heartW: 6,  railW: 4 },
  score:    { hz: 0.05, rampW: 10,   bigRamp: 1.6, coinW: 3,   heartW: 12, railW: 5 }
};
// firstRun: true gives the soft start a player gets in their very first run.
// ---- Player groups. tricks: none | onegrab | oneflip | variety | optimal | random. margin = seconds of air kept in reserve.
const GROUPS = {
  'First-timer':        { skill: 'novice',  goals: 'balanced', tricks: 'variety', margin: 0.25, firstRun: true, note: 'New player, slow and inaccurate, plays carefully' },
  'Regular':            { skill: 'regular', goals: 'balanced', tricks: 'variety', margin: 0.18, note: 'Reference player: mixes jumps, tricks and coins' },
  'Expert':             { skill: 'expert',  goals: 'balanced', tricks: 'variety', margin: 0.10, note: 'Fast and accurate, same goals as Regular' },
  'Coin collector':     { skill: 'regular', goals: 'coins',    tricks: 'onegrab', margin: 0.50, note: 'Avoids risky tricks, chases coins' },
  'Distance cruiser':   { skill: 'regular', goals: 'distance', tricks: 'none',    margin: 1.00, note: 'Avoids ramps, never tricks, wants to get far' },
  'Risk taker':         { skill: 'regular', goals: 'tricks',   tricks: 'variety', margin: 0.00, note: 'Fills every jump to the limit' },
  'Optimizer':          { skill: 'regular', goals: 'score',    tricks: 'optimal', margin: 0.15, note: 'Plans the best-scoring chain for each jump' },
  'Multiplier farmer':  { skill: 'regular', goals: 'balanced', tricks: 'oneflip', margin: 0.20, note: 'One safe trick per jump to keep the multiplier' },
  'Random swiper':      { skill: 'novice',  goals: 'balanced', tricks: 'random',  margin: 0.00, firstRun: true, note: 'Mashes tricks with no judgment' },
  'Hands-off':          { skill: 'novice',  goals: 'balanced', tricks: 'none',    margin: 1.00, noSteer: true, note: 'No input at all: the floor' },
  'Perfect bot':        { skill: 'perfect', goals: 'score',    tricks: 'optimal', margin: 0.02, runs: 40, cap: 600, note: 'Instant, exact play: the ceiling and exploit detector' }
};

const HAZARD = new Set(['rock', 'tree', 'barrier', 'mover']), IDS = ['grab', 'spinL', 'flip'];
function rng(seed) { seed = seed >>> 0; return () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; }; }
function comboValue(names) {
  let base = 0, chain = 0, prev = null; const used = {};
  for (const n of names) { const k = used[n] = (used[n] || 0) + 1; base += (n === 'Flip' ? 600 : n === 'Spin' ? 250 : 100) * Math.pow(CFG.repeatDecay || 1, k - 1); if (n !== prev) chain++; prev = n; }
  return base * (1 + CFG.chainBonus * Math.max(0, chain - 1));
}
function bestPlan(prior, air) {
  let best = [], bv = comboValue(prior);
  (function rec(seq, used) {
    for (const id of IDS) { const d = used + TRICKS[id].dur; if (d > air || seq.length >= CFG.maxQueue) continue; const s2 = seq.concat(id), v = comboValue(prior.concat(s2.map(i => TRICKS[i].name))); if (v > bv) { bv = v; best = s2; } rec(s2, d); }
  })([], 0);
  return best;
}
// Pick where to steer: score candidate positions by what lies ahead (or, in the air, around the landing spot).
function chooseX(s, P, gauss) {
  const air = s.state === 'air', landZ = air ? s.speed * (s.air.total - s.air.t) : 0, look = s.speed * 1.4;
  let bx = s.x, bc = 1e9;
  for (let x = -0.95; x <= 0.951; x += 0.05) {
    let c = Math.abs(x - s.x) * 0.6;
    for (const o of s.objects) {
      const z0 = o.z, z1 = o.z + (o.len || 0); if (z1 <= 0) continue;
      if (air) { if (z1 < landZ - 3 || z0 > landZ + s.speed * 0.6) continue; } else if (z0 > look) continue;
      const rel = air ? Math.max(0, z0 - landZ) : Math.max(0, z0), near = 1 / (1 + rel / (s.speed * 0.45)), dx = Math.abs(o.x - x);
      if (HAZARD.has(o.type)) { if (dx < o.half + 0.055 + P.hz) c += 120 * near * (rel < s.speed * 0.9 ? 3 : 1); }
      else if (o.type === 'ramp') { if (air) continue; const a = o.air || RAMPS[o.size].air; if (dx < o.half + 0.055) c -= P.rampW * (P.rampW > 0 ? Math.pow(a, P.bigRamp) : a) * near * (dx < o.half * 0.3 ? 1 : 0.7); }
      else if (o.type === 'coin') { if (dx < 0.1) c -= P.coinW * near; }
      else if (o.type === 'heart') { if (s.hearts < CFG.hearts && dx < 0.12) c -= P.heartW * near; }
      else if (o.type === 'rail') { if (dx < 0.09) c -= P.railW * near; }
    }
    if (c < bc) { bc = c; bx = x; }
  }
  return Math.max(-1, Math.min(1, bx + gauss() * P.aim));
}
function run(G, seed) {
  const P = Object.assign({}, SKILL[G.skill], GOALS[G.goals]), cap = G.cap || 1200;
  const sim = createSim({ random: rng(seed), signature: [], freeBails: G.firstRun ? 2 : 0 }), s = sim.s, u = rng(seed * 7919 + 17);
  const gauss = () => { let t = 0; for (let i = 0; i < 6; i++) t += u(); return (t - 3) / 0.7071; };
  let t = 0, think = 0, tx = 0, est = 1, last = 'ground', swipeAt = 0, plan = null, did = false, bails = 0, crashes = 0;
  const dt = 1 / 60;
  while (s.state !== 'over' && t < cap) {
    if (s.state !== last) { if (s.state === 'air') { est = 1 + gauss() * P.airNoise; plan = null; did = false; swipeAt = t + (P.swipe ? P.react : 0); } last = s.state; }
    if (!G.noSteer && t >= think) { think = t + P.react; if (s.state !== 'grind') tx = chooseX(s, P, gauss); }
    const step = P.steer * dt, drag = G.noSteer ? 0 : Math.max(-step, Math.min(step, tx - s.x));
    if (s.state === 'air' && G.tricks !== 'none' && t >= swipeAt) {
      const b = sim.budget(), free = b.remaining * est - b.committed - G.margin; let id = null;
      if (G.tricks === 'random') id = IDS[Math.floor(u() * 3)];
      else if (G.tricks === 'onegrab') { if (!did && free > TRICKS.grab.dur) { id = 'grab'; did = true; } }
      else if (G.tricks === 'oneflip') { if (!did) { id = ['flip', 'spinL', 'grab'].find(c => TRICKS[c].dur < free) || null; if (id) did = true; } }
      else if (G.tricks === 'optimal') { if (!plan) plan = bestPlan(s.combo.tricks.map(q => q.name), (s.air.total - s.air.t) * est - G.margin); id = plan.shift() || null; }
      else { // variety: best-value trick that still seems to fit, preferring one that differs from the last
        const names = s.combo.tricks.concat(s.air.queue).map(q => q.name), prev = names[names.length - 1]; let bv = -1;
        for (const c of IDS) { if (TRICKS[c].dur >= free) continue; const k = names.filter(n => n === TRICKS[c].name).length, v = TRICKS[c].pts * Math.pow(CFG.repeatDecay || 1, k) * (TRICKS[c].name !== prev ? 1.25 : 1); if (v > bv) { bv = v; id = c; } }
      }
      if (id) { sim.trick(id); swipeAt = t + P.swipe; }
    }
    sim.step(dt, { drag });
    for (const e of s.events) { if (e.type === 'bail') bails++; else if (e.type === 'crash') crashes++; }
    s.events.length = 0; t += dt;
  }
  const st = s.stats, score = Math.floor(s.score);
  return { score, time: s.time, dist: s.dist, trick: st.trickPts, coin: st.coinPts, bails, crashes, capped: s.state !== 'over' };
}
const q = (a, p) => { const b = [...a].sort((x, y) => x - y); return b[Math.min(b.length - 1, Math.floor(p * b.length))]; };
const mean = a => a.reduce((x, y) => x + y, 0) / a.length;
const basePath = path.join(__dirname, 'baseline.json');
const old = fs.existsSync(basePath) ? JSON.parse(fs.readFileSync(basePath, 'utf8')) : null;
const out = {}, fmt = n => Math.round(n).toLocaleString('en-US');
console.log(['Group', 'Median score', 'P10', 'P90', 'Run s', 'Tricks %', 'Bails', 'Crashes', 'Never ended', 'vs baseline'].join('\t'));
for (const [name, G] of Object.entries(GROUPS)) {
  const n = G.runs || RUNS, R = []; for (let i = 1; i <= n; i++) R.push(run(G, i * 101 + 7));
  const f = k => R.map(r => r[k]), tot = mean(f('score'));
  const r = out[name] = { medianScore: q(f('score'), 0.5), p10: q(f('score'), 0.1), p90: q(f('score'), 0.9), medianTime: Math.round(q(f('time'), 0.5)),
    pctTricks: Math.round(100 * mean(f('trick')) / tot), bails: +mean(f('bails')).toFixed(1), crashes: +mean(f('crashes')).toFixed(1), neverEnded: R.filter(x => x.capped).length, runs: n };
  const prev = old && old[name], delta = prev ? ((r.medianScore / prev.medianScore - 1) * 100).toFixed(0) + '%' : 'n/a';
  console.log([name, fmt(r.medianScore), fmt(r.p10), fmt(r.p90), r.medianTime, r.pctTricks, r.bails, r.crashes, r.neverEnded + '/' + n, delta].join('\t'));
}
if (args.includes('--save')) { fs.writeFileSync(basePath, JSON.stringify(out, null, 1)); console.log('Saved as baseline.json'); }
