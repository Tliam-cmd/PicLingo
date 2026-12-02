'use strict';
const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { object } = require('../security.cjs');
const releaseSignature = require('./release-signature.cjs');
const INTERVAL = 4 * 60 * 60 * 1000;
function newer(candidate, current) {
  const parse = value => /^v?(\d+)\.(\d+)\.(\d+)$/.exec(value)?.slice(1).map(Number);
  const next = parse(candidate), installed = parse(current);
  if (!next || !installed) return false;
  for (let i = 0; i < 3; i++) if (next[i] !== installed[i]) return next[i] > installed[i];
  return false;
}
function configuration(input, automatic) {
  if (typeof input === 'string') input = { provider: 'github', repository: input.trim(), automatic };
  object(input, 'Update settings');
  if (typeof input.automatic !== 'boolean') throw new Error('Invalid automatic check setting');
  if (input.provider === 'github') {
    const repository = String(input.repository || '').trim();
    if (repository && !/^[a-z\d_.-]{1,100}\/[a-z\d_.-]{1,100}$/i.test(repository)) throw new Error('Repository must be in owner/repo format');
    return { provider: 'github', repository, automatic: input.automatic };
  }
  if (input.provider === 'generic') {
    const raw = String(input.url || '').trim();
    if (!raw) return { provider: 'generic', url: '', automatic: input.automatic };
    if (raw.length > 2048) throw new Error('Update URL is too long');
    const url = new URL(raw);
    if (url.protocol !== 'https:' || url.username || url.password || url.hash || url.search) throw new Error('Update feed must be an HTTPS directory URL without credentials');
    return { provider: 'generic', url: url.href.endsWith('/') ? url.href : url.href + '/', automatic: input.automatic };
  }
  throw new Error('Invalid update provider');
}
class Updates {
  constructor({ directory, version, policy = {}, packaged = false, send = () => {}, busy = () => false, dispose = async () => {}, factory, clock = globalThis }) {
    Object.assign(this, { directory, version, policy, packaged, send, busy, dispose, factory, clock });
    fs.mkdirSync(directory, { recursive: true });
    this.state = { phase: 'idle', message: 'Ready', progress: 0, notes: '' };
    this.updater = null; this.checking = false; this.downloading = false; this.installing = false;
    this.pendingFromLaunch = this.deferredVersion();
  }
  log(level, message) {
    try {
      const file = path.join(this.directory, 'update.log');
      if (fs.existsSync(file) && fs.statSync(file).size > 2 * 1024 ** 2) fs.renameSync(file, file + '.1');
      const safe = String(message).replace(/(token|password|authorization)([=: ]+)\S+/gi, '$1$2[redacted]').replace(/https:\/\/\S+/g, text => { try { const url = new URL(text); return url.origin + url.pathname; } catch { return '[URL]'; } });
      fs.appendFileSync(file, `${new Date().toISOString()} ${level} ${safe}\n`);
    } catch { /* Logging failures must not interrupt user tasks. */ }
  }
  publish(value) { this.state = { ...this.state, ...value }; this.send(this.state); }
  error(error) { this.installing = false; this.log('error', error.stack || error.message || error); this.publish({ phase: 'error', message: error.message || String(error) }); }
  settings() {
    const defaults = this.policy.defaultFeed || { provider: 'github', repository: '', automatic: true };
    try {
      const value = JSON.parse(fs.readFileSync(path.join(this.directory, 'settings.json'), 'utf8'));
      const saved = configuration(value.provider ? value : { provider: 'github', ...value });
      // Fall back to the built-in feed if a legacy config saved an empty address, while keeping the user's automatic check preference.
      return saved.repository || saved.url ? saved : configuration({ ...defaults, automatic: saved.automatic });
    } catch { return configuration(defaults); }
  }
  configure(input, automatic) {
    if (this.downloading || this.checking || this.installing) throw new Error('Please wait for the current update operation to finish before changing the update feed');
    const value = configuration(input, automatic);
    fs.writeFileSync(path.join(this.directory, 'settings.json.tmp'), JSON.stringify(value));
    fs.renameSync(path.join(this.directory, 'settings.json.tmp'), path.join(this.directory, 'settings.json'));
    if (this.updater?.setFeedURL) {
      this.updater.closeServerIfExists?.();
      const options = this.provider();
      if (options) this.updater.setFeedURL(options);
    } else { this.updater?.removeAllListeners(); this.updater = null; }
    this.publish({ phase: 'idle', message: 'Update feed saved', notes: '', progress: 0 });
    return value;
  }
  provider() {
    const value = this.settings();
    if (value.provider === 'generic') return value.url ? { provider: 'generic', url: value.url } : null;
    if (!value.repository) return null;
    const [owner, repo] = value.repository.split('/');
    return { provider: 'github', owner, repo, private: false };
  }
  requireSignature() {
    if (process.platform === 'win32' && this.policy.updatePublicKey) return;
    if (!this.policy.signed || (process.platform === 'win32' && !this.policy.publisherName)) throw new Error('This build is not configured with an official release signature; automatic installation is disabled. Please use a signed release.');
  }
  releaseFile() {
    return this.downloadInfo?.files?.find(item => process.platform === 'win32' ? /\.exe$/i.test(new URL(item.url, 'https://update.invalid/').pathname) : /\.zip$/i.test(new URL(item.url, 'https://update.invalid/').pathname));
  }
  engine() {
    if (this.updater) return this.updater;
    const options = this.provider();
    if (!options) return null;
    if (!this.packaged && !this.factory) throw new Error('Automatic updates are disabled in development mode');
    const updater = this.factory ? this.factory(options) : new (require('electron-updater')[process.platform === 'darwin' ? 'MacUpdater' : 'NsisUpdater'])(options);
    updater.autoDownload = false; updater.autoInstallOnAppQuit = false; updater.allowDowngrade = false; updater.allowPrerelease = false; updater.disableWebInstaller = true;
    if (updater.httpExecutor) {
      const createRequest = updater.httpExecutor.createRequest.bind(updater.httpExecutor);
      updater.httpExecutor.createRequest = (options, callback) => {
        if (options.protocol !== 'https:') throw new Error('Update requests and redirects must use HTTPS');
        return createRequest(options, callback);
      };
    }
    updater.logger = Object.fromEntries(['info','warn','error','debug'].map(level => [level, (...args) => this.log(level, args.join(' '))]));
    if (process.platform === 'win32' && this.policy.publisherName) {
      // Pin the publisher identity from local release policy so changing download feeds still enforces the same identity check.
      updater.configOnDisk = { value: Promise.resolve({ publisherName: this.policy.publisherName }) };
      if (!this.factory) updater.verifyUpdateCodeSignature = require('./verify-signature.cjs');
    }
    if (process.platform === 'win32' && this.policy.updatePublicKey) {
      // Verify the release signature via the custom NSIS verification hook to prevent unverified installations.
      updater.configOnDisk = { value: Promise.resolve({ publisherName: 'PicLingo Ed25519' }) };
      updater.verifyUpdateCodeSignature = async (_publishers, file) => {
        try {
          await releaseSignature.verifyFile(this.policy.updatePublicKey, this.downloadInfo.version, this.releaseFile(), file);
          if (this.policy.signed && this.policy.publisherName) return require('./verify-signature.cjs')([this.policy.publisherName], file);
          return null;
        } catch (error) { return error.message; }
      };
    }
    updater.on('error', error => this.error(error));
    updater.on('update-available', info => {
      const notes = typeof info.releaseNotes === 'string' ? info.releaseNotes : (info.releaseNotes || []).map(item => item.note || '').join('\n');
      this.publish({ phase: 'available', version: info.version, message: 'Version ' + info.version + ' available', notes: notes.slice(0, 20000) });
    });
    updater.on('update-not-available', () => this.publish({ phase: 'idle', message: 'You are on the latest version' }));
    updater.on('download-progress', progress => this.publish({ phase: 'downloading', message: 'Downloading in background', progress: Math.min(100, Math.max(0, progress.percent)), transferred: progress.transferred, total: progress.total }));
    updater.on('update-downloaded', info => {
      this.publish({ phase: 'downloaded', version: info.version, message: 'Download complete; restart to update', progress: 100 });
      this.log('info', 'Update downloaded and verified: ' + info.version);
    });
    this.updater = updater;
    return updater;
  }
  async check() {
    if (this.checking || this.downloading || this.installing) return { ...this.state, message: 'Update in progress' };
    if (!this.provider()) return { configured: false, message: 'Update feed is not configured' };
    this.checking = true;
    const pending = this.pendingFromLaunch;
    this.pendingFromLaunch = null;
    try {
      this.publish({ phase: 'checking', message: 'Checking for updates' }); this.log('info', 'Checking for updates');
      const result = await this.engine().checkForUpdates();
      if (result && newer(result.updateInfo.version, this.version)) {
        this.downloadInfo = result.updateInfo;
        if (process.platform === 'win32' && this.policy.updatePublicKey) releaseSignature.verify(this.policy.updatePublicKey, this.downloadInfo.version, this.releaseFile());
        this.requireSignature(); await this.download();
        if (pending === result.updateInfo.version && !this.busy()) await this.install();
      }
      return { configured: true, available: this.state.phase === 'downloaded', ...this.state };
    } catch (error) { this.error(error); return { configured: true, available: false, ...this.state }; }
    finally { this.checking = false; }
  }
  async download() {
    if (this.downloading) throw new Error('Update is already downloading');
    this.requireSignature(); this.downloading = true;
    try { await this.engine().downloadUpdate(); }
    catch (error) { this.error(error); throw error; }
    finally { this.downloading = false; }
  }
  deferredVersion() { try { return JSON.parse(fs.readFileSync(path.join(this.directory, 'deferred.json'), 'utf8')).version; } catch { return null; } }
  defer() {
    if (this.state.phase !== 'downloaded') throw new Error('Update is not ready');
    fs.writeFileSync(path.join(this.directory, 'deferred.json'), JSON.stringify({ version: this.state.version }));
    this.publish({ message: 'Scheduled to update on next launch' }); return this.state;
  }
  async install() {
    this.requireSignature();
    if (this.state.phase !== 'downloaded' || this.installing) throw new Error('Update is not ready');
    if (this.busy()) throw new Error('Please wait for the current image or PSD task to finish');
    this.installing = true;
    try {
      const engine = this.engine();
      const file = engine.downloadedUpdateHelper?.file;
      const info = this.downloadInfo?.files?.find(item => process.platform === 'win32' ? /\.exe$/i.test(new URL(item.url, 'https://update.invalid/').pathname) : /\.zip$/i.test(new URL(item.url, 'https://update.invalid/').pathname));
      if (!file || !info?.sha512) throw new Error('Update cache or digest information is missing; please check for updates again');
      const hash = crypto.createHash('sha512');
      for await (const chunk of fs.createReadStream(file)) hash.update(chunk);
      if (hash.digest('base64') !== info.sha512) throw new Error('Update cache SHA512 verification failed');
      if (process.platform === 'win32') {
        const failure = await engine.verifySignature(file);
        if (failure) throw new Error(failure);
      }
      if (this.busy()) throw new Error('Please wait for the current task to finish');
      await this.dispose();
      fs.rmSync(path.join(this.directory, 'deferred.json'), { force: true });
      this.log('info', 'Starting installation of verified update'); this.engine().quitAndInstall(true, true);
      return { started: true };
    } catch (error) { this.installing = false; this.error(error); throw error; }
  }
  start() {
    const check = () => { if (this.settings().automatic) void this.check().catch(error => this.error(error)); };
    this.delay = this.clock.setTimeout(check, 30000); this.delay?.unref?.();
    this.interval = this.clock.setInterval(check, INTERVAL); this.interval?.unref?.();
  }
  stop() { this.clock.clearTimeout(this.delay); this.clock.clearInterval(this.interval); }
}
module.exports = { Updates, newer, configuration, INTERVAL };

