'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const verify = require('../packaging/verify-signature.cjs');
test('Windows signature check uses literal paths so special characters are never executed', { skip: process.platform !== 'win32' }, async t => {
  const directory = fs.mkdtempSync(path.join(os.tmpdir(), 'piclingo-signature-'));
  t.after(() => fs.rmSync(directory, { recursive: true, force: true }));
  const file = path.join(directory, "sample space & quote ' $(literal).exe");
  fs.writeFileSync(file, 'non-executable audit fixture');
  const failure = await verify(['expected publisher'], file);
  assert.match(failure, /Invalid Authenticode status/);
  assert.deepEqual(fs.readdirSync(directory), [path.basename(file)]);
});
