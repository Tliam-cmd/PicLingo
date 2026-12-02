'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { FileAccess, request, inspect, settings } = require('../security.cjs');
test('Rejects logs operation and unauthorized paths while allowing authorized files', t => {
  const folder = fs.mkdtempSync(path.join(os.tmpdir(), 'psd-security-'));
  t.after(() => fs.rmSync(folder, { recursive: true, force: true }));
  const file = path.join(folder, 'sample with spaces.psd'); fs.writeFileSync(file, 'test');
  const access = new FileAccess();
  assert.throws(() => request({ operation: 'logs', destination: file }, access), Error);
  assert.throws(() => request({ operation: 'inspect', files: [file] }, access), Error);
  const real = access.authorize(file, 'psd');
  assert.equal(request({ operation: 'inspect', files: [real] }, access).files[0], real);
  assert.throws(() => request({ operation: 'inspect', files: [real], destination: file }, access), Error);
});
test('Rejects oversized requests and unsafe settings', () => {
  assert.throws(() => inspect({ value: 'x'.repeat(3 * 1024 ** 2) }), /8MB/i);
  assert.throws(() => inspect(JSON.parse('{"__proto__":{}}')), Error);
  assert.throws(() => settings({ photoshop: { windows_progid: 'WScript.Shell' } }), /COM/i);
  assert.throws(() => settings({ photoshop: { mac_application: '/tmp/a.app' } }), Error);
  settings({ photoshop: { windows_progid: 'Photoshop.Application', mac_application: '/Applications/Adobe Photoshop 2024/Adobe Photoshop 2024.app' } });
});
