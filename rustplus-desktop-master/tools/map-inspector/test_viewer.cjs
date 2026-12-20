// Headless smoke test for the local viewer's initialization, mesh and controls; no browser/GPU required.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const html = fs.readFileSync(path.join(__dirname, '../../src/RustPlusDesktop/Assets/LocalMap3D/viewer.html'), 'utf8')
  .replaceAll('__SIZE__', '4500').replaceAll('__RESOLUTION__', '193')
  .replace('__HEIGHTS__', Buffer.alloc(193 * 193 * 2).toString('base64'))
  .replace('__MONUMENTS__', '[[10,20,30],[-10,0,20]]')
  .replace('__WATER__', Buffer.from(new Uint16Array(193 * 193).fill(20000).buffer).toString('base64'))
  .replace('__PATHS__', JSON.stringify([{kind:'Road',points:[[0,2,0],[20,2,20]]}]));
const js = html.match(/<script>([\s\S]*?)<\/script>/)[1];
let drawn = 0, waterDraws = 0, lastCount = 0, markerDraws = 0, lineDraws = 0, callbacks = {};
const gl = new Proxy({
  LINES: 1, POINTS: 2,
  getShaderParameter: () => true, getProgramParameter: () => true,
  getAttribLocation: () => 1, getUniformLocation: () => ({}),
  createShader: () => ({}), createProgram: () => ({}), createBuffer: () => ({}),
  drawElements: (_mode, count) => { if (drawn === waterDraws) { drawn++; lastCount = count; } else { waterDraws++; assert.equal(count, 192 * 192 * 6); } },
  drawArrays: (mode, _start, count) => { if(mode === 1) lineDraws++; else markerDraws++; assert.equal(count, 2); },
  uniformMatrix4fv: (_location, _transpose, values) => assert(values.every(Number.isFinite)),
}, { get(target, prop) { return prop in target ? target[prop] : (() => {}); } });
const canvas = {clientWidth: 800, clientHeight: 600, getContext: () => gl,
  addEventListener: (name, cb) => callbacks[name] = cb, setPointerCapture() {}};
const error = {textContent: ''};
const window = {devicePixelRatio: 1, addEventListener() {}};
const markers = { checked: true, addEventListener(name, cb) { callbacks['markers:' + name] = cb; }};
const markerCount = {textContent: ''};
const water = { checked: true, addEventListener(name, cb) { callbacks['water:' + name] = cb; }};
const toggle = name => ({checked: name !== 'Powerline', addEventListener(event, cb) { callbacks[name+':'+event]=cb; }});
const elements = {map: canvas, error, markers, markerCount, water, Road:toggle('Road'), Rail:toggle('Rail'), River:toggle('River'), Powerline:toggle('Powerline')};
vm.runInNewContext(js, {document: {getElementById: name => elements[name]}, window,
  atob: text => Buffer.from(text, 'base64').toString('binary'), Float32Array, Uint16Array, Math, Error});
assert.equal(error.textContent, '');
assert.equal(drawn, 1);
assert.equal(lastCount, 192 * 192 * 6);
assert.equal(markerCount.textContent, '2');
assert.equal(markerDraws, 1);
assert.equal(lineDraws, 1);
assert.equal(waterDraws, 1);
callbacks.pointerdown({clientX: 10, clientY: 10, pointerId: 1});
callbacks.pointermove({clientX: 20, clientY: 30});
callbacks.pointerup({});
callbacks.wheel({deltaY: 10, preventDefault() {}});
assert.equal(drawn, 3);
markers.checked = false; callbacks['markers:change']();
assert.equal(drawn, 4);
assert.equal(markerDraws, 3);
assert.equal(waterDraws, 4);
assert.equal(lineDraws, 4);
console.log('Local terrain viewer smoke test passed');
