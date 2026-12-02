'use strict';
const crypto = require('node:crypto');
const fs = require('node:fs');

// Fixed field order binds version, platform, architecture, and payload digest together to prevent cross-platform manifest reuse.
function message(version, file, platform = process.platform, arch = process.arch) {
  if (!/^\d+\.\d+\.\d+$/.test(version) || !/^[A-Za-z0-9+/]{86}==$/.test(file.sha512 || '')) throw new Error('Invalid update signature metadata');
  return Buffer.from(JSON.stringify({ schema: 1, version, platform, arch, sha512: file.sha512 }));
}
function verify(publicKey, version, file, platform, arch) {
  const key = crypto.createPublicKey(publicKey);
  if (key.asymmetricKeyType !== 'ed25519') throw new Error('Update public key must be Ed25519');
  if (!/^[A-Za-z0-9+/]{86}==$/.test(file.piclingoSignature || '') || !crypto.verify(null, message(version, file, platform, arch), key, Buffer.from(file.piclingoSignature, 'base64'))) throw new Error('Invalid update release signature; please wait for the publisher to fix it');
}
async function verifyFile(publicKey, version, info, file) {
  verify(publicKey, version, info);
  const hash = crypto.createHash('sha512');
  for await (const chunk of fs.createReadStream(file)) hash.update(chunk);
  if (hash.digest('base64') !== info.sha512) throw new Error('Update cache SHA512 verification failed');
}
module.exports = { message, verify, verifyFile };

