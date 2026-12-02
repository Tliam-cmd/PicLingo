'use strict';
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const yaml = require('js-yaml');
const { message } = require('./release-signature.cjs');

// Private key is read only from the build environment; the client bundles only the public key.
async function sign(directory, privateKey) {
  const key = crypto.createPrivateKey(privateKey);
  if (key.asymmetricKeyType !== 'ed25519') throw new Error('Release private key must be Ed25519');
  const metadata = path.join(directory, 'latest.yml');
  const info = yaml.load(fs.readFileSync(metadata, 'utf8'));
  if (!Array.isArray(info.files) || !info.files.length) throw new Error('Update manifest is missing files');
  for (const file of info.files) {
    if (!/^[A-Za-z0-9_.-]+\.exe$/.test(file.url)) throw new Error('Invalid update file name');
    const artifact = path.join(directory, file.url);
    const hash = crypto.createHash('sha512');
    for await (const chunk of fs.createReadStream(artifact)) hash.update(chunk);
    if (hash.digest('base64') !== file.sha512 || fs.statSync(artifact).size !== file.size) throw new Error('Release file mismatch with update manifest');
    file.piclingoSignature = crypto.sign(null, message(info.version, file, 'win32', 'x64'), key).toString('base64');
  }
  fs.writeFileSync(metadata + '.tmp', yaml.dump(info, { lineWidth: -1 }));
  fs.renameSync(metadata + '.tmp', metadata);
}
if (require.main === module) {
  const key = process.env.PICLINGO_UPDATE_PRIVATE_KEY || (process.env.PICLINGO_UPDATE_PRIVATE_KEY_FILE && fs.readFileSync(process.env.PICLINGO_UPDATE_PRIVATE_KEY_FILE, 'utf8'));
  if (!process.argv[2] || !key) throw new Error('Release directory and PICLINGO_UPDATE_PRIVATE_KEY or PICLINGO_UPDATE_PRIVATE_KEY_FILE are required');
  sign(path.resolve(process.argv[2]), key).catch(error => { console.error(error.message); process.exitCode = 1; });
}
module.exports = { sign };

