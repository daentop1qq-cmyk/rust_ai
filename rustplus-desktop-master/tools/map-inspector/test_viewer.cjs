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
  .replace('__PATHS__', JSON.stringify([{kind:'Road',points:[[0,2,0],[20,2,20]]}]))
  .replace('__BIOMES__', Buffer.alloc(193 * 193 * 5, 42).toString('base64'));
const js = html.match(/<script>([\s\S]*?)<\/script>/)[1];
let lastMatrix, lastVertices, heatPixels, shaders=[];
let drawn = 0, waterDraws = 0, lastCount = 0, markerDraws = 0, lineDraws = 0, playerDraws = 0, callbacks = {};
const gl = new Proxy({
  LINES: 1, POINTS: 2,
  getShaderParameter: () => true, getProgramParameter: () => true,
  getAttribLocation: () => 1, getUniformLocation: () => ({}),
  createShader: () => ({}), createProgram: () => ({}), createBuffer: () => ({}),
  drawElements: (_mode, count) => { if (drawn === waterDraws) { drawn++; lastCount = count; } else { waterDraws++; assert.equal(count, 192 * 192 * 6); } },
  drawArrays: (mode, _start, count) => { if(mode === 1) { lineDraws++; assert.equal(count, 2); } else if(count === 1) playerDraws++; else { markerDraws++; assert.equal(count, 2); } },
  shaderSource: (_shader, src) => shaders.push(src),
  texImage2D: (_target, _level, _format, w, _height, _border, _format2, _type, data) => {if(w === 512) heatPixels=Array.from(data);},
  bufferSubData: (_target, _offset, data) => { lastVertices = Array.from(data); },
  uniformMatrix4fv: (_location, _transpose, values) => { assert(values.every(Number.isFinite)); lastMatrix = Array.from(values); },
}, { get(target, prop) { return prop in target ? target[prop] : (() => {}); } });
const canvas = {clientWidth: 800, clientHeight: 600, getContext: () => gl,
  addEventListener: (name, cb) => callbacks[name] = cb, setPointerCapture() {}};
const error = {textContent: ''};
const hostMessages=[];
const window = {devicePixelRatio: 1, addEventListener(name, cb) {callbacks['window:'+name]=cb;}, chrome: {webview: {addEventListener(name, cb) { callbacks['webview:' + name] = cb; }, postMessage(message) {hostMessages.push(message.type);}}}};
const markers = { checked: true, addEventListener(name, cb) { callbacks['markers:' + name] = cb; }};
const markerCount = {textContent: ''};
const water = { checked: true, addEventListener(name, cb) { callbacks['water:' + name] = cb; }};
const toggle = name => ({checked: name !== 'Powerline', addEventListener(event, cb) { callbacks[name+':'+event]=cb; }});
const biomes = toggle('biomes');
const playerCount = {textContent: ''};
const topView = toggle('topView'); topView.checked = false;
const heatFile = {files: [], addEventListener(name, cb) {callbacks['heatFile:'+name]=cb;}};
const heatLayer = {value:'', disabled:true, options:[], addEventListener(name, cb) {callbacks['heatLayer:'+name]=cb;}, replaceChildren() {this.options=[];}, appendChild(option) {this.options.push(option);}};
const heatStatus = {textContent:''}, heatDensityValue = {textContent:''};
const heatDensity = {value:'50', addEventListener(name, cb) {callbacks['heatDensity:'+name]=cb;}};
const elements = {map: canvas, error, heatFile, heatLayer, heatStatus, heatDensity, heatDensityValue, topView, markers, markerCount, water, biomes, players:toggle('players'), playerCount, Road:toggle('Road'), Rail:toggle('Rail'), River:toggle('River'), Powerline:toggle('Powerline')};
vm.runInNewContext(js, {document: {getElementById: name => elements[name], createElement: () => ({})}, window,
  atob, Float32Array, Uint16Array, Uint32Array, Math, Error});
assert.equal(error.textContent, '');
assert.deepEqual(hostMessages,['local-viewer-ready']);
callbacks['window:error']();
assert.equal(hostMessages.at(-1),'local-viewer-error');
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
biomes.checked = false; callbacks['biomes:change']();
assert.equal(drawn, 5);
assert.equal(waterDraws, 5);
callbacks['webview:message']({data:{type:'players', players:[[2250,2250],[9999,0],['bad',10]]}});
assert.equal(playerCount.textContent, '1');
assert.equal(playerDraws, 1);
callbacks['webview:message']({data:{type:'players', players:[]}});
assert.equal(playerCount.textContent, '0');
assert.equal(playerDraws, 1);
topView.checked = true; callbacks['topView:change']();
assert(lastMatrix[0] > 0); // east points right
assert(lastMatrix[9] > 0); // north points up
assert(lastMatrix[6] < 0); // higher elevations are closer
const topMatrix = lastMatrix.slice();
callbacks.pointerdown({clientX: 10, clientY: 10, pointerId: 1});
callbacks.pointermove({clientX: 100, clientY: 100});
assert.deepEqual(lastMatrix, topMatrix);
topView.checked = false; callbacks['topView:change']();
assert.notDeepEqual(lastMatrix, topMatrix);
(async()=>{
 const grid = Buffer.alloc(512*512); grid.fill(200, 0, 512); // northern edge
 const json = JSON.stringify({heatmaps:{ores:grid.toString('base64'),bad:'invalid'}});
 heatFile.files=[{size:json.length, text:async()=>json}];
 await callbacks['heatFile:change']();
 assert.equal(heatLayer.disabled,false);
 assert.deepEqual(heatLayer.options.map(o=>o.value),['','ores']);
 heatLayer.value='ores'; callbacks['heatLayer:change']();
 // First texture row is north; UV maps positive Z to the first row.
 assert(heatPixels[3] > 0);
 assert.equal(heatPixels[(511*512)*4+3],0);
 assert(shaders.some(s=>s.includes('.5-pos.z')));
 heatDensity.value='90'; callbacks['heatDensity:change']();
 assert.equal(heatDensityValue.textContent,'90%');
 assert(heatPixels[3] > 0);
 heatDensity.value='50'; callbacks['heatDensity:change']();
 assert.equal(heatDensityValue.textContent,'50%');
 heatLayer.value=''; callbacks['heatLayer:change']();
 heatFile.files=[{size:129*1024*1024,text:async()=>{throw Error('must not read')}}];
 await callbacks['heatFile:change']();
 assert.match(heatStatus.textContent,/128/);
 console.log('Local terrain viewer smoke test passed');
})().catch(e=>{console.error(e);process.exitCode=1;});
